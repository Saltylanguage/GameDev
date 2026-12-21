using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SaltyGame.EditorTools
{
    internal static class JourneyAuthoringValidation
    {
        const string ProductionJourneyFolder = "Assets/Data/ProductionData/CellularSimulation/Species/Journey";

        internal readonly struct Issue
        {
            public Issue(Object asset, string message)
            {
                Asset = asset;
                Message = message;
            }

            public Object Asset { get; }
            public string Message { get; }
        }

        public static IReadOnlyList<Issue> Validate(JourneyMapAsset map)
        {
            var issues = new List<Issue>();
            if (!map.ValidateOverlayLayout(out var layoutError))
                issues.Add(new Issue(map, layoutError));
            if (string.IsNullOrWhiteSpace(map.ScenarioId) || string.IsNullOrWhiteSpace(map.PlayerSpeciesId))
                issues.Add(new Issue(map, "Set Scenario Id and Player Species Id on the map."));

            var nodeIds = new HashSet<string>(StringComparer.Ordinal);
            var terrainIds = new Dictionary<string, TerrainUpgradeAsset>(StringComparer.Ordinal);
            var trinketIds = new Dictionary<string, TrinketDefinitionAsset>(StringComparer.Ordinal);
            var checkedNodes = new HashSet<JourneyNodeAsset>();
            foreach (var node in map.Nodes ?? Array.Empty<JourneyNodeAsset>())
            {
                if (node == null || !checkedNodes.Add(node)) continue;
                if (string.IsNullOrWhiteSpace(node.NodeId))
                    issues.Add(new Issue(node, "Set a stable Node Id."));
                else if (!nodeIds.Add(node.NodeId))
                    issues.Add(new Issue(node, $"Node Id '{node.NodeId}' is already used on this map. Set a unique Node Id."));
                if (string.IsNullOrWhiteSpace(node.DisplayName) || string.IsNullOrWhiteSpace(node.Description))
                    issues.Add(new Issue(node, "Set Display Name and Description so players can read this choice."));

                ValidateOffers(node, terrainIds, trinketIds, issues);
            }
            return issues;
        }

        static void ValidateOffers(JourneyNodeAsset node, Dictionary<string, TerrainUpgradeAsset> terrainIds,
            Dictionary<string, TrinketDefinitionAsset> trinketIds, List<Issue> issues)
        {
            using var fields = new SerializedObject(node);
            var terrainField = fields.FindProperty("terrainUpgrade");
            var primaryTrinket = fields.FindProperty("trinketOffer");
            var extraTrinkets = fields.FindProperty("additionalTrinketOffers");
            var hasOffers = terrainField.objectReferenceEntityIdValue != EntityId.None
                || primaryTrinket.objectReferenceEntityIdValue != EntityId.None || extraTrinkets.arraySize > 0;
            if (hasOffers && node.Kind != JourneyNodeKind.Refresh)
            {
                issues.Add(new Issue(node, "Terrain Upgrade and Trinket Offers belong on a Refresh node. Move these offers to a Rest Stop."));
                return;
            }

            var firstIssue = issues.Count;
            var terrain = terrainField.objectReferenceValue as TerrainUpgradeAsset;
            if (terrain != null)
            {
                if (terrain.TryResolve(out var resolved, out var error))
                    CheckStableId(terrainIds, resolved.Id, terrain, issues);
                else
                    issues.Add(new Issue(terrain, error));
            }
            else if (terrainField.objectReferenceEntityIdValue != EntityId.None)
                issues.Add(new Issue(node, "Terrain Upgrade references a missing asset. Assign an asset or clear the field."));

            CheckTrinket(primaryTrinket, "Trinket Offer", required: false);
            for (var index = 0; index < extraTrinkets.arraySize; index++)
                CheckTrinket(extraTrinkets.GetArrayElementAtIndex(index), $"Additional Trinket Offers item {index + 1}", required: true);

            if (node.PlayableInPrototype && issues.Count == firstIssue && (node.Kind is JourneyNodeKind.Refresh or JourneyNodeKind.Event))
            {
                try
                {
                    node.CreatePopulationEncounter();
                }
                catch (InvalidOperationException error)
                {
                    issues.Add(new Issue(node, error.Message));
                }
            }

            void CheckTrinket(SerializedProperty field, string label, bool required)
            {
                var trinket = field.objectReferenceValue as TrinketDefinitionAsset;
                if (trinket != null)
                {
                    if (trinket.TryResolve(out var resolved, out var error))
                        CheckStableId(trinketIds, resolved.Id, trinket, issues);
                    else
                        issues.Add(new Issue(trinket, error));
                }
                else if (required || field.objectReferenceEntityIdValue != EntityId.None)
                    issues.Add(new Issue(node, $"{label} has no Trinket asset. Assign an asset or remove the empty reference."));
            }
        }

        static void CheckStableId<T>(Dictionary<string, T> assets, string id, T asset, List<Issue> issues) where T : Object
        {
            if (!assets.TryGetValue(id, out var previous)) assets.Add(id, asset);
            else if (previous != asset)
                issues.Add(new Issue(asset, $"Stable ID '{id}' is also used by {previous.name}. Use a unique ID for each definition."));
        }

        public static IReadOnlyList<string> ProductionErrors()
        {
            var mapPaths = AssetDatabase.FindAssets("t:JourneyMapAsset", new[] { ProductionJourneyFolder })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            var errors = new List<string>();
            if (mapPaths.Length == 0)
                errors.Add($"No Journey map assets were found under {ProductionJourneyFolder}.");

            foreach (var path in mapPaths)
            {
                var map = AssetDatabase.LoadAssetAtPath<JourneyMapAsset>(path);
                if (map == null)
                {
                    errors.Add($"Could not load Journey map {path}.");
                    continue;
                }
                foreach (var issue in Validate(map))
                    errors.Add($"{path} → {AssetDatabase.GetAssetPath(issue.Asset)}. {issue.Message}");
            }
            return errors;
        }
    }

    [CustomEditor(typeof(JourneyMapAsset))]
    public sealed class JourneyMapAssetEditor : Editor
    {
        IReadOnlyList<JourneyAuthoringValidation.Issue> issues;

        public override void OnInspectorGUI()
        {
            if (GUILayout.Button("Validate Journey"))
                issues = JourneyAuthoringValidation.Validate((JourneyMapAsset)target);
            if (issues != null)
            {
                if (issues.Count == 0)
                    EditorGUILayout.HelpBox("Journey map and upgrade offers passed validation.", MessageType.Info);
                foreach (var issue in issues)
                {
                    EditorGUILayout.HelpBox($"{issue.Asset.name}: {issue.Message}", MessageType.Error);
                    if (GUILayout.Button($"Select {issue.Asset.name}", EditorStyles.miniButton))
                    {
                        Selection.activeObject = issue.Asset;
                        EditorGUIUtility.PingObject(issue.Asset);
                    }
                }
            }
            EditorGUILayout.Space();
            if (DrawDefaultInspector()) issues = null;
        }

        [MenuItem("Salty Game/Journey/Validate Production Journeys")]
        static void ValidateProductionJourneys()
        {
            var errors = JourneyAuthoringValidation.ProductionErrors();
            if (errors.Count == 0) Debug.Log("Production Journey maps and upgrade offers passed validation.");
            foreach (var error in errors) Debug.LogError(error);
        }
    }

    public sealed class JourneyAuthoringBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var errors = ScenarioAuthoringValidation.BuildErrors();
            if (errors.Count > 0)
                throw new BuildFailedException($"Authored content validation failed.\n{string.Join("\n", errors)}");
            Debug.Log("Authored content build preflight passed.");
        }
    }
}
