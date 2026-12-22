using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;

namespace SaltyGame.EditorTests
{
    public sealed class JourneyMapAssetTests
    {
        const string MapPath =
            "Assets/Data/ProductionData/CellularSimulation/Species/Journey/ForestEdgeJourney.asset";
        const string ScenarioPath =
            "Assets/Data/ProductionData/CellularSimulation/Scenarios/ForestEdge.asset";

        static Type GetAuthoringValidationType() => Type.GetType(
            "SaltyGame.EditorTools.JourneyAuthoringValidation, Assembly-CSharp-Editor", throwOnError: true);

        [Test]
        public void ForestEdgeResolvesTheAuthoredFoxProofWithoutChangingTheRabbitRoute()
        {
            var map = AssetDatabase.LoadAssetAtPath<JourneyMapAsset>(MapPath);
            var scenario = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(ScenarioPath);
            Assert.That(map, Is.Not.Null);
            Assert.That(scenario, Is.Not.Null);
            Assert.That(map.ResolveFor(scenario, new SpeciesId("rabbit")), Is.SameAs(map));
            var fox = map.ResolveFor(scenario, new SpeciesId("fox"));
            Assert.That(fox, Is.Not.SameAs(map));
            Assert.That(fox.AppliesTo(scenario, new SpeciesId("fox")), Is.True);
            Assert.That(fox.ValidateOverlayLayout(out var error), Is.True, error);
            Assert.That(fox.StartNode.RewardMutationIds, Is.Not.Empty);
            Assert.That(fox.StartNode.RewardMutationIds.All(SpeciesUpgradeCatalog.IsExperimentalPredatorMutationId), Is.True);
            Assert.That(map.ResolveFor(scenario, new SpeciesId("owl")).AppliesTo(scenario, new SpeciesId("owl")), Is.False);
        }

        [Test]
        public void ProductionJourneysPassOfferPreflight()
        {
            var errors = (IReadOnlyList<string>)GetAuthoringValidationType()
                .GetMethod("ProductionErrors").Invoke(null, null);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [Test]
        public void AuthoredContentBuildPreflightPassesAndReportsInvalidSpeciesAndRosterValues()
        {
            var authoring = Type.GetType("SaltyGame.EditorTools.ScenarioAuthoringValidation, Assembly-CSharp-Editor", true);
            var buildErrors = (IReadOnlyList<string>)authoring.GetMethod("BuildErrors").Invoke(null, null);
            Assert.That(buildErrors, Is.Empty, string.Join("\n", buildErrors));

            var asset = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(
                "Assets/Data/TestData/AuthoringExamples/Authoring Meadow.asset");
            var scenario = UnityEngine.Object.Instantiate(asset);
            var species = UnityEngine.Object.Instantiate(asset.Species[1].Definition);
            try
            {
                using var roster = new SerializedObject(scenario);
                var entry = roster.FindProperty("species").GetArrayElementAtIndex(1);
                entry.FindPropertyRelative("definition").objectReferenceValue = species;
                entry.FindPropertyRelative("startingPopulation").intValue = -1;
                roster.ApplyModifiedPropertiesWithoutUndo();
                using var speciesFields = new SerializedObject(species);
                speciesFields.FindProperty("movementSpeed").floatValue = -1;
                speciesFields.ApplyModifiedPropertiesWithoutUndo();

                var validate = authoring.GetMethod("Validate");
                IReadOnlyList<string> Errors() => (IReadOnlyList<string>)validate.Invoke(null, new object[] { scenario });
                Assert.That(Errors(), Has.Some.Contains("Authoring Meadow").And.Contains("Starting Population"));
                Assert.That(Errors(), Has.Some.Contains("Meadow Rabbit").And.Contains("Movement speed cannot be negative"));

                entry.FindPropertyRelative("startingPopulation").intValue = 5;
                roster.ApplyModifiedPropertiesWithoutUndo();
                speciesFields.FindProperty("movementSpeed").floatValue = 2.6f;
                speciesFields.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(Errors(), Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(scenario);
                UnityEngine.Object.DestroyImmediate(species);
            }
        }

        [Test]
        public void AuthoringPreflightIdentifiesTheBrokenOfferAndClearsAfterItIsFixed()
        {
            var production = AssetDatabase.LoadAssetAtPath<JourneyMapAsset>(MapPath);
            var map = UnityEngine.ScriptableObject.CreateInstance<JourneyMapAsset>();
            var restStop = UnityEngine.Object.Instantiate(production.GetNode("rest-stop"));
            var terrain = UnityEngine.ScriptableObject.CreateInstance<TerrainUpgradeAsset>();
            var trinket = UnityEngine.ScriptableObject.CreateInstance<TrinketDefinitionAsset>();
            try
            {
                using var mapFields = new SerializedObject(map);
                mapFields.FindProperty("startNode").objectReferenceValue = restStop;
                var nodes = mapFields.FindProperty("nodes");
                nodes.arraySize = 1;
                nodes.GetArrayElementAtIndex(0).objectReferenceValue = restStop;
                var placements = mapFields.FindProperty("nodePlacements");
                placements.arraySize = 1;
                var placement = placements.GetArrayElementAtIndex(0);
                placement.FindPropertyRelative("node").objectReferenceValue = restStop;
                mapFields.ApplyModifiedPropertiesWithoutUndo();

                using var nodeFields = new SerializedObject(restStop);
                nodeFields.FindProperty("nextNodes").arraySize = 0;
                nodeFields.FindProperty("terrainUpgrade").objectReferenceValue = terrain;
                nodeFields.FindProperty("trinketOffer").objectReferenceValue = trinket;
                nodeFields.FindProperty("additionalTrinketOffers").arraySize = 0;
                nodeFields.FindProperty("trinketPrice").intValue = 0;
                nodeFields.ApplyModifiedPropertiesWithoutUndo();

                using var terrainFields = new SerializedObject(terrain);
                terrainFields.FindProperty("upgradeId").stringValue = "test-cover";
                terrainFields.FindProperty("displayName").stringValue = "Test Cover";
                terrainFields.FindProperty("shrubCount").intValue = 0;
                terrainFields.ApplyModifiedPropertiesWithoutUndo();

                using var trinketFields = new SerializedObject(trinket);
                trinketFields.FindProperty("trinketId").stringValue = "test-wind";
                trinketFields.FindProperty("displayName").stringValue = "Test Wind";
                trinketFields.FindProperty("effect").intValue = (int)JourneyTrinketEffect.EnergyOnEscape;
                trinketFields.ApplyModifiedPropertiesWithoutUndo();

                var validate = GetAuthoringValidationType().GetMethod("Validate");
                object[] Issues() => ((IEnumerable)validate.Invoke(null, new object[] { map })).Cast<object>().ToArray();
                void CheckIssue(UnityEngine.Object asset, string expected)
                {
                    var issue = Issues().Single();
                    Assert.That(issue.GetType().GetProperty("Asset").GetValue(issue), Is.SameAs(asset));
                    Assert.That(issue.GetType().GetProperty("Message").GetValue(issue), Does.Contain(expected));
                }

                CheckIssue(terrain, "Set Shrub Count between 1 and 6");
                terrainFields.FindProperty("shrubCount").intValue = 2;
                terrainFields.ApplyModifiedPropertiesWithoutUndo();
                CheckIssue(restStop, "Set a positive price for 'Test Wind' at 'rest-stop'");
                nodeFields.FindProperty("trinketPrice").intValue = 10;
                nodeFields.FindProperty("kind").intValue = (int)JourneyNodeKind.Event;
                nodeFields.ApplyModifiedPropertiesWithoutUndo();
                CheckIssue(restStop, "belong on a Refresh node");
                nodeFields.FindProperty("kind").intValue = (int)JourneyNodeKind.Refresh;
                nodeFields.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(Issues(), Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
                UnityEngine.Object.DestroyImmediate(restStop);
                UnityEngine.Object.DestroyImmediate(terrain);
                UnityEngine.Object.DestroyImmediate(trinket);
            }
        }

        [Test]
        public void ForestEdgeJourneyHasConnectedAuthoredConditionsAndVisibleFutureNodes()
        {
            var map = AssetDatabase.LoadAssetAtPath<JourneyMapAsset>(MapPath);
            var scenario = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(ScenarioPath);
            Assert.That(map, Is.Not.Null);
            Assert.That(scenario, Is.Not.Null);
            Assert.That(map.AppliesTo(scenario, new SpeciesId("rabbit")), Is.True);
            Assert.That(map.Nodes.Count, Is.EqualTo(31));
            Assert.That(map.StartNode, Is.Not.Null);
            Assert.That(map.StartNode.Row, Is.Zero);
            Assert.That(map.ValidateOverlayLayout(out var layoutError), Is.True, layoutError);
            Assert.That(map.NodePlacements.Count, Is.EqualTo(map.Nodes.Count));
            Assert.That(map.Nodes.Sum(node => node.NextNodes.Count), Is.EqualTo(43));
            var openings = map.Nodes.Where(node => node.Row == 0).ToArray();
            Assert.That(openings, Has.Length.EqualTo(3));
            Assert.That(openings, Does.Contain(map.StartNode));
            Assert.That(openings.All(node => node.Kind == JourneyNodeKind.Reward
                && node.PlayableInPrototype), Is.True);
            Assert.That(openings.Where(node => node != map.StartNode).Select(node => node.RewardMutationIds.Count), Is.All.EqualTo(3));
            Assert.That(map.StartNode.RewardMutationIds, Is.EqualTo(new[]
            {
                SpeciesUpgradeCatalog.ThreatExposureId, SpeciesUpgradeCatalog.ToughHideId,
                SpeciesUpgradeCatalog.ReproductiveDriveId, SpeciesUpgradeCatalog.CamouflageId,
            }));
            Assert.That(openings.Select(LongestRouteFrom), Is.All.EqualTo(13));
            Assert.That(openings.SelectMany(ReachableNodesFrom).Distinct().Count(),
                Is.EqualTo(map.Nodes.Count));
            foreach (var stage in map.Nodes.GroupBy(node => node.Row))
            {
                Assert.That(stage.Select(node => node.Column).OrderBy(column => column),
                    Is.EqualTo(Enumerable.Range(0, stage.Count())),
                    $"Stage {stage.Key} has duplicate or missing lane indices.");
            }

            var ids = new HashSet<string>();
            var centers = new HashSet<UnityEngine.Vector2>();
            foreach (var node in map.Nodes)
            {
                Assert.That(node, Is.Not.Null);
                Assert.That(ids.Add(node.NodeId), Is.True, $"Duplicate node id {node.NodeId}");
                Assert.That(node.DisplayName, Is.Not.Empty);
                Assert.That(node.Description, Is.Not.Empty);
                Assert.That(map.TryGetNormalizedCenter(node, out var center), Is.True);
                Assert.That(centers.Add(center), Is.True, $"Duplicate visual position for {node.NodeId}");
                Assert.That(center.x, Is.InRange(0.04f, 0.95f));
                Assert.That(center.y, Is.InRange(0.14f, 0.79f));
                foreach (var next in node.NextNodes)
                {
                    Assert.That(next, Is.Not.Null);
                    Assert.That(map.GetNode(next.NodeId), Is.SameAs(next));
                    Assert.That(next.Row, Is.EqualTo(node.Row + 1));
                    Assert.That(map.TryGetNormalizedCenter(next, out var nextCenter), Is.True);
                    Assert.That(nextCenter.x, Is.GreaterThan(center.x),
                        $"The visual trail must advance from {node.NodeId} to {next.NodeId}.");
                }
            }

            Assert.That(centers.Max(center => center.x) - centers.Min(center => center.x),
                Is.GreaterThanOrEqualTo(0.89f));
            Assert.That(centers.Max(center => center.y) - centers.Min(center => center.y),
                Is.GreaterThanOrEqualTo(0.6f));
            foreach (var center in centers)
            {
                Assert.That(centers.Where(other => other != center)
                    .All(other => UnityEngine.Vector2.Distance(center, other) > 0.07f),
                    Is.True, $"Journey markers are crowded around {center}.");
            }

            Assert.That(openings.All(node => node.NextNodes.Count == 1), Is.True);
            var firstSimulations = openings.Select(node => node.NextNodes[0]).ToArray();
            Assert.That(firstSimulations.Distinct().Count(), Is.EqualTo(3));
            Assert.That(firstSimulations.All(node => node.Kind == JourneyNodeKind.Simulation
                && node.Row == 1 && node.PlayableInPrototype), Is.True);
            var conditions = firstSimulations.SelectMany(node => node.NextNodes).Distinct().ToArray();
            Assert.That(conditions, Has.Length.EqualTo(4));
            Assert.That(conditions.All(node => node.NextNodes.Count == 1), Is.True);
            Assert.That(conditions.Select(node => node.NextNodes[0]).Distinct().Count(), Is.EqualTo(2));
            var rules = scenario.CreateRuntimeData().SpeciesRules;
            foreach (var conditionNode in conditions)
            {
                Assert.That(firstSimulations.Any(node => map.CanChooseAfter(node, conditionNode)), Is.True);
                Assert.That(conditionNode.PlayableInPrototype, Is.True);
                if (conditionNode.Kind == JourneyNodeKind.Refresh || conditionNode.Kind == JourneyNodeKind.Event)
                {
                    Assert.DoesNotThrow(() => conditionNode.CreatePopulationEncounter());
                    continue;
                }
                Assert.That(conditionNode.Kind, Is.EqualTo(JourneyNodeKind.Condition));
                Assert.That(conditionNode.TryCreateCondition(out var condition, out var error),
                    Is.True, error);
                Assert.That(rules.ContainsKey(condition.TargetSpecies), Is.True);
                Assert.DoesNotThrow(() => condition.Apply(rules[condition.TargetSpecies]));
                Assert.That(conditionNode.NextNodes, Is.Not.Empty);
                Assert.That(conditionNode.NextNodes.All(next => next.Kind == JourneyNodeKind.Simulation
                    && next.PlayableInPrototype && next.Row == 3), Is.True);
            }

            Assert.That(map.Nodes.Count(node => node.Row > 3), Is.EqualTo(19));
            Assert.That(map.Nodes.Where(node => node.Row > 3)
                .All(node => !node.PlayableInPrototype), Is.True);
        }

        [Test]
        public void TrinketEncounterFreezesItemPricesAndSupportsOlderAssetsWithNoPrice()
        {
            var node = UnityEngine.ScriptableObject.CreateInstance<JourneyNodeAsset>();
            var legacy = UnityEngine.ScriptableObject.CreateInstance<TrinketDefinitionAsset>();
            var priced = UnityEngine.ScriptableObject.CreateInstance<TrinketDefinitionAsset>();
            try
            {
                UnityEngine.JsonUtility.FromJsonOverwrite(
                    "{\"trinketId\":\"legacy\",\"displayName\":\"Legacy\",\"effect\":1}", legacy);
                UnityEngine.JsonUtility.FromJsonOverwrite(
                    "{\"trinketId\":\"priced\",\"displayName\":\"Priced\",\"effect\":3,\"fieldDataPrice\":10}", priced);

                var serialized = new SerializedObject(node);
                serialized.FindProperty("playableInPrototype").boolValue = true;
                serialized.FindProperty("kind").intValue = (int)JourneyNodeKind.Refresh;
                serialized.FindProperty("trinketPrice").intValue = 20;
                serialized.FindProperty("trinketOffer").objectReferenceValue = legacy;
                var additional = serialized.FindProperty("additionalTrinketOffers");
                additional.arraySize = 1;
                additional.GetArrayElementAtIndex(0).objectReferenceValue = priced;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var original = node.CreatePopulationEncounter();
                UnityEngine.JsonUtility.FromJsonOverwrite("{\"fieldDataPrice\":5}", priced);
                var updated = node.CreatePopulationEncounter();

                Assert.That(original.TrinketOffers.Select(original.GetTrinketPrice), Is.EqualTo(new[] { 20, 10 }));
                Assert.That(updated.TrinketOffers.Select(updated.GetTrinketPrice), Is.EqualTo(new[] { 20, 5 }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(node);
                UnityEngine.Object.DestroyImmediate(legacy);
                UnityEngine.Object.DestroyImmediate(priced);
            }
        }

        [Test]
        public void RestStopResolvesAndFreezesInspectorAuthoredTerrainUpgrade()
        {
            var map = AssetDatabase.LoadAssetAtPath<JourneyMapAsset>(MapPath);
            var restStop = map.GetNode("rest-stop");
            var production = restStop.CreatePopulationEncounter().TerrainUpgrade;
            Assert.That(production.Id, Is.EqualTo("shelter-shrubs"));
            Assert.That(production.ShrubCount, Is.EqualTo(3));

            var upgrade = UnityEngine.ScriptableObject.CreateInstance<TerrainUpgradeAsset>();
            var node = UnityEngine.Object.Instantiate(restStop);
            try
            {
                var definition = new SerializedObject(upgrade);
                definition.FindProperty("upgradeId").stringValue = "test-shrub-patch";
                definition.FindProperty("displayName").stringValue = "Test Shrub Patch";
                definition.FindProperty("shrubCount").intValue = 2;
                definition.ApplyModifiedPropertiesWithoutUndo();
                var nodeValues = new SerializedObject(node);
                nodeValues.FindProperty("terrainUpgrade").objectReferenceValue = upgrade;
                nodeValues.ApplyModifiedPropertiesWithoutUndo();

                var frozen = node.CreatePopulationEncounter().TerrainUpgrade;
                Assert.That(frozen.Id, Is.EqualTo("test-shrub-patch"));
                Assert.That(frozen.DisplayName, Is.EqualTo("Test Shrub Patch"));
                Assert.That(frozen.ShrubCount, Is.EqualTo(2));
                definition.FindProperty("shrubCount").intValue = 4;
                definition.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(node.CreatePopulationEncounter().TerrainUpgrade.ShrubCount, Is.EqualTo(4));
                Assert.That(frozen.ShrubCount, Is.EqualTo(2));

                definition.FindProperty("shrubCount").intValue = 0;
                definition.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(upgrade.TryResolve(out _, out var error), Is.False);
                Assert.That(error, Does.Contain("Shrub Count"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(node);
                UnityEngine.Object.DestroyImmediate(upgrade);
            }
        }

        [Test]
        public void PopulationEncounterFreezesAuthoredValuesAndUsesAStableSeededRoll()
        {
            var asset = UnityEngine.ScriptableObject.CreateInstance<JourneyNodeAsset>();
            try
            {
                UnityEngine.JsonUtility.FromJsonOverwrite("{\"nodeId\":\"fixture\",\"displayName\":\"Fixture\",\"kind\":3,\"playableInPrototype\":true,\"eventGainPercent\":100}", asset);
                var frozen = asset.CreatePopulationEncounter();
                UnityEngine.JsonUtility.FromJsonOverwrite("{\"eventGainPercent\":0,\"eventPlantLoss\":8}", asset);
                Assert.That(frozen.EventAmount(123), Is.EqualTo(10));
                Assert.That(asset.CreatePopulationEncounter().EventAmount(123), Is.EqualTo(-8));
                var ordinary = new JourneyPopulationEncounter("seed-cache", "Cache", "", JourneyNodeKind.Event, 10, 10, 10, 5, 50);
                var outcomes = Enumerable.Range(0, 50).Select(ordinary.EventAmount).ToArray();
                Assert.That(outcomes, Has.Member(10));
                Assert.That(outcomes, Has.Member(-5));
                Assert.That(Enumerable.Range(0, 50).Select(ordinary.EventAmount), Is.EqualTo(outcomes));
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }

        static int LongestRouteFrom(JourneyNodeAsset node)
        {
            return 1 + (node.NextNodes.Count == 0
                ? 0
                : node.NextNodes.Max(LongestRouteFrom));
        }

        static HashSet<JourneyNodeAsset> ReachableNodesFrom(JourneyNodeAsset start)
        {
            var reached = new HashSet<JourneyNodeAsset>();
            var pending = new Stack<JourneyNodeAsset>();
            pending.Push(start);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (!reached.Add(node))
                {
                    continue;
                }

                foreach (var next in node.NextNodes)
                {
                    pending.Push(next);
                }
            }

            return reached;
        }
    }
}
