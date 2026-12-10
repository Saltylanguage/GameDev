using NUnit.Framework;
using UnityEditor;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaltyGame.EditorTests
{
    public sealed class FieldDataJourneySessionTests
    {
        const string DefinitionPath = "Assets/Data/TestData/FieldDataStarterDefinition.asset";
        const string ScenarioPath = "Assets/Data/ProductionData/CellularSimulation/Scenarios/ForestEdge.asset";

        [TestCase(true, true, true, true, 10, TestName = "PanicPiggyBankPaysOnceWhenSkippingAfterPopulationLoss")]
        [TestCase(false, true, true, true, 0, TestName = "PanicPiggyBankDoesNotPayWhenUnequipped")]
        [TestCase(true, false, true, true, 0, TestName = "PanicPiggyBankDoesNotPayAfterAStableRound")]
        [TestCase(true, true, false, true, 0, TestName = "PanicPiggyBankDoesNotPayWhenTakingTheMutation")]
        [TestCase(true, true, true, false, 0, TestName = "PanicPiggyBankDoesNotPayWhenThereIsNoMutationToGiveUp")]
        public void PanicPiggyBankOnlyRewardsTradingAwayARealMutation(
            bool equipped, bool populationDeclines, bool skip, bool hasOffer, int expectedReward)
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 3, plantCount: 0);
            var asset = AssetDatabase.LoadAssetAtPath<TrinketDefinitionAsset>("Assets/Data/TestData/PanicPiggyBank.asset");
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.TryResolve(out var trinket, out var error), Is.True, error);
            using var session = new FieldDataJourneySession(definition, manager, progression, equipped ? trinket : null);
            var rabbit = session.Run.PlayerSpeciesId;
            var pool = hasOffer
                ? new[] { SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ToughHideId).CreateSnapshot(rabbit) }
                : Array.Empty<SpeciesUpgradeSnapshot>();
            Assert.That(session.SetOrdinaryRewardPool(pool), Is.True);
            Assert.That(session.Begin(), Is.True);
            manager.Advance(0.11f);
            if (populationDeclines)
            {
                var cells = session.Run.Cells;
                var lostRabbit = cells.Topology.PlayableCoordinates.First(p => cells.GetCell(p.x, p.y).SpeciesId == rabbit);
                cells.SetCell(lostRabbit.x, lostRabbit.y, SpeciesCell.Empty);
            }
            manager.Advance(10.1f);

            var choices = session.GetCurrentRoundRewardChoices();
            var phase = session.Run.PhaseResults.Last();
            Assert.That(phase.OpeningPopulation.GetCount(rabbit), Is.EqualTo(3));
            Assert.That(phase.ClosingPopulation.GetCount(rabbit), Is.EqualTo(populationDeclines ? 2 : 3));
            var choiceId = skip ? "skip" : choices.Choices.Single().Id;
            var availableReward = equipped && populationDeclines && hasOffer ? trinket.RewardFieldData : 0;
            Assert.That(session.GetCurrentTrinketSkipReward(), Is.EqualTo(availableReward));
            var balance = session.AvailableFieldData;
            Assert.That(session.ResolveRewardChoice(choices.SourceId, choiceId, out error), Is.True, error);
            Assert.That(session.ResolveRewardChoice(choices.SourceId, choiceId, out error), Is.True, error);
            Assert.That(session.GetCurrentTrinketSkipReward(), Is.Zero);
            Assert.That(session.AvailableFieldData, Is.EqualTo(balance + expectedReward));
            Assert.That(progression.AppliedRunUpgrades.Count, Is.EqualTo(skip ? 0 : 1));
            var rewards = session.Ledger.Awards.Where(award => award.Kind == FieldDataAwardKind.TrinketReward).ToArray();
            if (expectedReward > 0)
            {
                Assert.That(rewards.Single().Identity, Does.EndWith("/panic-piggy-bank"));
                Assert.That(rewards.Single().Amount, Is.EqualTo(expectedReward));
            }
            else
            {
                Assert.That(rewards, Is.Empty);
            }
        }

        [Test]
        public void BurrowingRewardEnablesDiggingOnTheNextJourneyStep()
        {
            var (definition, manager, setupProgression) = CreateSessionParts(rabbitCount: 1, plantCount: 0);
            var rabbit = new SpeciesId("rabbit");
            var owned = new SpeciesGenomeProfile(rabbit, new[]
            {
                FieldDataPermanentProgressionDefinition.BurrowingNodeId,
                FieldDataPermanentProgressionDefinition.ExpandedBurrowsNodeId,
            });
            var profile = new ProfileSessionSnapshot(true, "burrow-test", "Burrow test", new[] { owned });
            var research = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(profile, rabbit);
            var progression = new SpeciesProgression(setupProgression.Definition, research);
            var pool = SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(rabbit, null, research);
            var run = manager.Run;
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                Assert.That(session.SetOrdinaryRewardPool(pool), Is.True);
                Assert.That(session.Begin(), Is.True);
                manager.Advance(10.1f);
                Assert.That(run.GetRabbitBurrowStateFingerprint(), Is.Null);
                var choices = session.GetCurrentRoundRewardChoices();
                var choice = choices.Choices.Single();
                Assert.That(choice.OrdinaryUpgrade.Id, Is.EqualTo(SpeciesUpgradeCatalog.BurrowingId));
                Assert.That(session.ResolveRewardChoice(choices.SourceId, choice.Id, out var error), Is.True, error);
                foreach (var cell in run.Cells.Topology.PlayableCoordinates)
                    run.Cells.SetCell(cell.x, cell.y, SpeciesCell.Empty);
                var neighbors = GridPatternTemplates.CreateMooreRange(1);
                var burrow = run.Cells.Topology.PlayableCoordinates.First(cell =>
                    run.Cells.GetPattern(cell.x, cell.y, neighbors).Count == 8);
                run.Cells.SetCell(burrow.x, burrow.y, new SpeciesCell(rabbit, energy: 48));
                Assert.That(session.Continue(), Is.True);
                manager.Advance(0.11f);
                Assert.That(run.GetRabbitBurrowStateFingerprint(), Is.Not.Null);
                Assert.That(run.Cells.GetCell(burrow.x, burrow.y).Energy, Is.EqualTo(24));
                var expanded = pool.Single(upgrade => upgrade.Id == SpeciesUpgradeCatalog.ExpandedBurrowsId);
                for (var rank = 1; rank <= SpeciesUpgradeCatalog.ExpandedBurrowsMaxLevel; rank++)
                    Assert.That(progression.TryApplyFieldDataReward(expanded), Is.True);
                Assert.That(progression.TryApplyFieldDataReward(expanded), Is.False);
            }
        }

        [Test]
        public void ReproductiveDriveIsNotOfferedOrAppliedWhenChanceIsAlreadyMaximum()
        {
            var (definition, manager, progression) = CreateSessionParts();
            var capped = SpeciesAttributeRegistry.Apply(progression.CurrentRules,
                new SpeciesUpgradeModifier(SpeciesAttributeIds.ReproductionChance, 1f));
            progression.SetRules(capped);
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId)
                .CreateSnapshot(new SpeciesId("rabbit"));
            Assert.That(progression.TryApplyFieldDataReward(upgrade), Is.False);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                Assert.That(session.SetOrdinaryRewardPool(new[] { upgrade }), Is.True);
                Assert.That(session.Begin(), Is.True);
                manager.Advance(10.1f);
                var choices = session.GetCurrentRoundRewardChoices();
                Assert.That(choices.Choices, Is.Empty);
                Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out var error), Is.True, error);
            }
        }

        [TestCase(SpeciesUpgradeCatalog.ToughHideId)]
        [TestCase(SpeciesUpgradeCatalog.EfficientDigestionId)]
        [TestCase(SpeciesUpgradeCatalog.SeedDispersalId)]
        [TestCase(SpeciesUpgradeCatalog.CrowdingToleranceId)]
        [TestCase(SpeciesUpgradeCatalog.ReproductiveDriveId)]
        [TestCase(SpeciesUpgradeCatalog.KeenSensesId)]
        public void FieldDataRabbitRewardsRespectTheirExistingLevelCaps(string upgradeId)
        {
            var (definition, manager, progression) = CreateSessionParts();
            var upgrade = SpeciesUpgradeCatalog.Create(upgradeId).CreateSnapshot(new SpeciesId("rabbit"));
            var cap = SpeciesUpgradeCatalog.GetMaxLevel(upgradeId);
            for (var level = 1; level <= cap; level++)
                Assert.That(progression.TryApplyFieldDataReward(upgrade), Is.True, "Level " + level);
            var cappedRules = progression.CurrentRules;
            Assert.That(progression.TryApplyFieldDataReward(upgrade), Is.False);
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.GetUpgradeLevel(upgradeId), Is.EqualTo(cap));
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                Assert.That(session.SetOrdinaryRewardPool(new[] { upgrade }), Is.True);
                Assert.That(session.Begin(), Is.True);
                manager.Advance(10.1f);
                var choices = session.GetCurrentRoundRewardChoices();
                Assert.That(choices.Choices, Is.Empty, "Capped skills must not be offered again.");
                var balance = session.Ledger.Balance;
                Assert.That(session.ResolveRewardChoice(choices.SourceId, "upgrade-" + upgradeId, out _), Is.False);
                Assert.That(session.Ledger.Balance, Is.EqualTo(balance));
                Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out var error), Is.True, error);
                Assert.That(session.Continue(), Is.True, "An empty pool must remain skippable.");
            }
        }

        [Test]
        public void ChoosingEveryFreeRewardKeepsRabbitSkillsAvailableAfterBothShops()
        {
            var (definition, manager, progression) = CreateSessionParts(
                rabbitCount: 1, plantCount: 0, routeSimulationCount: 3);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                var pool = SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(new SpeciesId("rabbit"), null);
                Assert.That(session.SetOrdinaryRewardPool(pool), Is.True);
                Assert.That(session.Begin(), Is.True);
                for (var round = 1; round <= 17; round++)
                {
                    manager.Advance(10.1f);
                    Assert.That(session.GlobalRound, Is.EqualTo(round));
                    var choices = session.GetCurrentRoundRewardChoices() ?? session.GetCurrentNodeRewardChoices();
                    Assert.That(choices, Is.Not.Null);
                    Assert.That(choices.Choices, Is.Not.Empty,
                        $"Round {round} must still offer Rabbit skills after choosing every earlier free reward.");
                    var beforeReward = session.Ledger.Balance;
                    Assert.That(session.ResolveRewardChoice(choices.SourceId, choices.Choices[0].Id, out var error), Is.True, error);
                    Assert.That(session.Ledger.Balance, Is.EqualTo(beforeReward), "Free mutations must not charge Field Data.");
                    Assert.That(session.Continue(), Is.True,
                        $"Round {round}, state {session.State}, run {session.Run.Status}, settlement: {session.SettlementError}");
                }
                manager.Advance(10.1f);
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
                Assert.That(progression.AppliedRunUpgrades.Count, Is.EqualTo(17));
            }
        }

        [Test]
        public void AuthoredRoutePausesAtAllShopsAndStartsEachNodeWithFreshPopulations()
        {
            var activeGenome = new GenomeSimulationSnapshot(new[]
            {
                new SpeciesGenomeSnapshot(new SpeciesId("rabbit"), new[] { "rabbit.guard" }),
            });
            var (definition, manager, progression) = CreateSessionParts(activeGenomeSnapshot: activeGenome);
            progression.AddCurrency(77);
            var run = manager.Run;
            var session = new FieldDataJourneySession(definition, manager, progression);
            var observedShop = false;
            var observedRoundDecision = false;
            session.StateChanged += changed =>
            {
                observedShop |= changed.State == FieldDataJourneyFlowState.Shop;
                observedRoundDecision |= changed.State == FieldDataJourneyFlowState.RoundDecision;
            };
            using (session)
            {
                Assert.That(session.Begin(), Is.True);
                Assert.That(session.Run, Is.SameAs(run));
                Assert.That(session.Progression, Is.SameAs(progression));

                for (var boundary = 1; boundary < 24; boundary++)
                {
                    // Leave a small timing margin: 100 repeated float subtractions of 0.1f
                    // can otherwise settle at 99 ticks when the input is exactly 10 seconds.
                    manager.Advance(10.1f);
                    Assert.That(run.Tick, Is.EqualTo(boundary * 100));
                    Assert.That(session.State, Is.EqualTo(boundary % 6 == 0
                        ? FieldDataJourneyFlowState.Shop
                        : FieldDataJourneyFlowState.RoundDecision));
                    Assert.That(session.AvailableFieldData,
                        Is.EqualTo(session.Ledger.Balance),
                        "Each settled round's Field Data is available at its decision.");
                    if (boundary % definition.RoundsPerNode == 0)
                    {
                        var pausedBoard = run.Cells;
                        var pausedHistory = run.PopulationHistory.Count;
                        var pausedGenome = run.ActiveGenomeSnapshot;
                        manager.Advance(10f);
                        Assert.That(run.Cells, Is.SameAs(pausedBoard));
                        Assert.That(run.PopulationHistory.Count, Is.EqualTo(pausedHistory));
                        Assert.That(run.ActiveGenomeSnapshot, Is.SameAs(pausedGenome));
                        Assert.That(pausedGenome.Fingerprint, Is.EqualTo(activeGenome.Fingerprint));
                    }
                    manager.Advance(10f);
                    Assert.That(run.Tick, Is.EqualTo(boundary * 100),
                        "A round decision or shop must not advance simulation time.");
                    var rabbitsBeforeNode = boundary % definition.RoundsPerNode == 0
                        ? AllCells(run.Cells).Where(cell => cell.IsCreature && cell.SpeciesId == new SpeciesId("rabbit"))
                            .ToDictionary(cell => cell.EntityId)
                        : null;
                    Assert.That(ContinueSession(session), Is.True);
                    Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Running));
                    Assert.That(session.Run, Is.SameAs(run));
                    Assert.That(manager.Run, Is.SameAs(run));
                    Assert.That(run.Seed, Is.EqualTo(10100));
                    Assert.That(run.PopulationHistory.Count, Is.EqualTo(run.Tick + 1));
                    if (boundary % definition.RoundsPerNode == 0)
                    {
                        Assert.That(run.PopulationHistory[run.Tick].GetCount(new SpeciesId("rabbit")),
                            Is.EqualTo(run.PhaseResults[boundary - 1].ClosingPopulation.GetCount(new SpeciesId("rabbit"))));
                        Assert.That(run.PopulationHistory[run.Tick].GetCount(new SpeciesId("plant")), Is.EqualTo(500));
                        var carriedRabbits = AllCells(run.Cells)
                            .Where(cell => cell.IsCreature && cell.SpeciesId == new SpeciesId("rabbit"))
                            .ToDictionary(cell => cell.EntityId);
                        Assert.That(carriedRabbits.Keys, Is.EquivalentTo(rabbitsBeforeNode.Keys));
                        foreach (var rabbit in carriedRabbits)
                        {
                            Assert.That(rabbit.Value.Age, Is.EqualTo(rabbitsBeforeNode[rabbit.Key].Age));
                            Assert.That(rabbit.Value.Energy, Is.EqualTo(rabbitsBeforeNode[rabbit.Key].Energy));
                        }
                    }
                }

                manager.Advance(10.1f);
                Assert.That(run.Tick, Is.EqualTo(2400));
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
                Assert.That(observedShop, Is.True);
                Assert.That(observedRoundDecision, Is.True);
                Assert.That(session.Continue(), Is.False);
                Assert.That(session.Begin(), Is.False);
                var unbankedBalance = session.Ledger.Balance;
                Assert.That(unbankedBalance, Is.GreaterThan(0));
                Assert.That(session.TryExitSuccessfulResults(out var discarded), Is.True);
                Assert.That(discarded, Is.EqualTo(unbankedBalance));
                Assert.That(session.Ledger.Balance, Is.Zero);
                Assert.That(progression.Currency, Is.EqualTo(77));
            }

            Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Closed));
        }

        [TestCase("rabbit")]
        [TestCase("fox")]
        public void NodeResetRestoresEveryNonplayedSpeciesAndPreservesPlayedIndividuals(string playerId)
        {
            var rabbit = new SpeciesId("rabbit");
            var deer = new SpeciesId("deer");
            var player = new SpeciesId(playerId);
            var scenario = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(ScenarioPath).CreateRuntimeData();
            var populations = new Dictionary<SpeciesId, int>(scenario.StartingPopulations)
            {
                [deer] = 7,
            };
            var data = scenario.WithSpeciesRules(deer, scenario.SpeciesRules[rabbit])
                .WithStartingPopulations(populations)
                .WithRunTicks(2, 0.1f);
            var run = new SimulationRunState(SpeciesInitialGridFactory.Create(data, 4102), player, 4102, 0.2f, 2);
            run.ConfigureContinuousPhases(1);
            var runner = new SpeciesSimulationRunner(run, data, stopOnPlayerExtinction: false);

            Assert.That(runner.AdvanceOneTick(), Is.True);
            var carried = run.PopulationHistory[run.Tick].GetCount(player);
            var oldIndividuals = AllCells(run.Cells).Where(cell => cell.IsCreature && cell.SpeciesId == player)
                .ToDictionary(cell => cell.EntityId);
            var oldRabbitIds = AllCells(run.Cells).Where(cell => cell.IsCreature && cell.SpeciesId == rabbit)
                .Select(cell => cell.EntityId).ToArray();
            var birthEventsBeforeNode = run.Metrics.BirthEvents.ToArray();
            Assert.That(runner.TryStartNextSimulationNode(2, out var error), Is.True, error);

            Assert.That(run.PopulationHistory[run.Tick].GetCount(player), Is.EqualTo(carried));
            foreach (var species in populations.Keys.Where(species => species != player))
                Assert.That(run.PopulationHistory[run.Tick].GetCount(species), Is.EqualTo(populations[species]));
            Assert.That(run.PopulationInterventions.Any(action => action.Source == "node-reset-2"
                && action.Species == player && action.Amount == 0
                && action.Seed == unchecked(4102 + 2 * 1000003)), Is.True);
            Assert.That(run.PopulationInterventions.Where(action => action.Source == "node-reset-2")
                .All(action => action.Amount == run.PopulationHistory[run.Tick].GetCount(action.Species)
                    - run.PhaseResults[0].ClosingPopulation.GetCount(action.Species)), Is.True);
            var carriedIndividuals = AllCells(run.Cells).Where(cell => cell.IsCreature && cell.SpeciesId == player)
                .ToDictionary(cell => cell.EntityId);
            Assert.That(carriedIndividuals.Keys, Is.EquivalentTo(oldIndividuals.Keys));
            foreach (var individual in carriedIndividuals)
            {
                Assert.That(individual.Value.Age, Is.EqualTo(oldIndividuals[individual.Key].Age));
                Assert.That(individual.Value.Energy, Is.EqualTo(oldIndividuals[individual.Key].Energy));
            }
            Assert.That(run.Metrics.BirthEvents, Is.EquivalentTo(birthEventsBeforeNode));
            if (player != rabbit)
                Assert.That(AllCells(run.Cells).Where(cell => cell.IsCreature && cell.SpeciesId == rabbit)
                    .All(cell => !oldRabbitIds.Contains(cell.EntityId)), Is.True);
        }

        static IEnumerable<SpeciesCell> AllCells(Grid<SpeciesCell> grid)
        {
            foreach (var position in grid.Topology.PlayableCoordinates)
                yield return grid.GetCell(position.x, position.y);
        }

        [Test]
        public void AbandonmentFailsAndDisposeUnsubscribesTheSession()
        {
            var (definition, manager, progression) = CreateSessionParts();
            progression.AddCurrency(77);
            var session = new FieldDataJourneySession(definition, manager, progression);
            Assert.That(session.Begin(), Is.True);
            manager.Advance(10.1f);
            Assert.That(session.Ledger.Balance, Is.EqualTo(20));
            Assert.That(session.Abandon(), Is.True);
            Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Failed));
            Assert.That(session.FieldDataLostOnFailure, Is.EqualTo(20));
            Assert.That(session.Ledger.Balance, Is.Zero);
            Assert.That(progression.Currency, Is.EqualTo(77));
            Assert.That(session.TryExitFailedResults(), Is.True);
            Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Closed));
            session.Dispose();
            Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Closed));
            Assert.That(session.Continue(), Is.False);
            Assert.That(session.Abandon(), Is.False);
        }

        [TestCase(1)]
        [TestCase(6)]
        public void ExtinctionAtRoundBoundariesFailsBeforeThatRoundsAward(int extinctRound)
        {
            var (definition, manager, progression) = CreateSessionParts(
                stableRabbit: false, rabbitCount: 1, plantCount: 0, extinctionAfterSteps: extinctRound);
            var session = new FieldDataJourneySession(definition, manager, progression);
            using (session)
            {
                Assert.That(session.Begin(), Is.True);
                for (var round = 1; round <= extinctRound; round++)
                {
                    manager.Advance(10.1f);
                    Assert.That(session.Run.Tick, Is.EqualTo(round * 100));
                    if (round < extinctRound)
                        Assert.That(ContinueSession(session), Is.True);
                }

                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Failed));
                Assert.That(session.Ledger.Awards.Count(award => award.Kind == FieldDataAwardKind.PopulationPayout),
                    Is.EqualTo(extinctRound - 1));
                Assert.That(session.Ledger.Awards.Any(award => award.GlobalRound == extinctRound), Is.False);
                Assert.That(session.Ledger.Awards.Count(award => award.Kind == FieldDataAwardKind.NodeClear),
                    Is.EqualTo((extinctRound - 1) / FieldDataJourneyDefinition.RoundsPerSimulation));
            }
        }

        [Test]
        public void ConstructorRejectsRunsWithTheWrongRouteLength()
        {
            var asset = AssetDatabase.LoadAssetAtPath<FieldDataJourneyDefinitionAsset>(DefinitionPath);
            Assert.That(asset.TryResolve(out var definition, out var error), Is.True, error);
            var manager = new SimulationManager();
            var scenario = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(ScenarioPath).CreateRuntimeData();
            var rabbitSpecies = new SpeciesId("rabbit");
            var shortRun = new SimulationRunState(
                SpeciesInitialGridFactory.Create(scenario, 10100), rabbitSpecies, 10100,
                600 * scenario.StepInterval, 600);
            shortRun.ConfigureContinuousPhases(100);
            manager.SetRunner(new SpeciesSimulationRunner(shortRun, scenario));
            var progression = new SpeciesProgression(new SpeciesDefinition(
                rabbitSpecies, scenario.SpeciesRules[rabbitSpecies]));

            Assert.Throws<System.ArgumentException>(() =>
                new FieldDataJourneySession(definition, manager, progression));
        }

        [Test]
        public void ReplacedRunnerCannotStartTheCapturedJourney()
        {
            var (definition, manager, progression) = CreateSessionParts();
            var session = new FieldDataJourneySession(definition, manager, progression);
            var data = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(ScenarioPath)
                .CreateRuntimeData().WithRunTicks(1800, 0.1f);
            manager.SetRunner(new SpeciesSimulationRunner(manager.Run, data));

            Assert.That(session.Begin(), Is.False);
            Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Ready));
            session.Dispose();
        }

        [Test]
        public void SignedSpeciesEffectsAreChargedOnceCappedAcrossSignsAndAppliedAtNextSimulation()
        {
            var (definition, manager, progression) = CreateSessionParts();
            var session = new FieldDataJourneySession(definition, manager, progression);
            using (session)
            {
                Assert.That(session.Begin(), Is.True);
                for (var round = 1; round <= 6; round++)
                {
                    manager.Advance(10.1f);
                    if (round < 6) Assert.That(ContinueSession(session), Is.True);
                }
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                var species = new SpeciesId("rabbit");
                Assert.That(manager.TryGetCurrentRules(species, out var before), Is.True);
                Assert.That(before.MovementSpeed, Is.Zero);

                var nodeChoice = session.GetCurrentNodeRewardChoices();
                Assert.That(session.ResolveRewardChoice(nodeChoice.SourceId, "skip", out _), Is.True);

                var ordinary = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId);
                for (var level = 0; level < SpeciesUpgradeCatalog.FasterMovementMaxLevel; level++)
                    Assert.That(progression.TryApplyFreeUpgrade(ordinary), Is.True);
                Assert.That(progression.TryApplyFreeUpgrade(ordinary), Is.False);
                var ordinaryMovement = progression.CurrentRules.MovementSpeed;

                var grid = session.Run.Cells;
                var position = grid.Topology.PlayableCoordinates.First(cell => grid.GetCell(cell.x, cell.y).IsCreature);
                var creature = grid.GetCell(position.x, position.y);
                grid.SetCell(position.x, position.y, creature.WithEntity(
                    species, creature.Health, 17, 23, 2, 3f)
                    .WithAttackCooldown(4).WithReproductionCooldown(7)
                    .WithBehaviorState(SpeciesBehaviorState.Sleeping, 3));
                var carriedRabbits = session.Run.PopulationHistory[session.Run.Tick].GetCount(species);
                var oldRabbitIds = AllCells(grid).Where(cell => cell.IsCreature && cell.SpeciesId == species)
                    .Select(cell => cell.EntityId).ToArray();

                Assert.That(session.TryBuySpeciesEffect("effect-1", "rabbit-long-stride-plus", out var first, out var error), Is.True, error);
                Assert.That(session.TryBuySpeciesEffect("effect-1", "rabbit-long-stride-plus", out var retried, out error), Is.True, error);
                Assert.That(retried, Is.SameAs(first));
                Assert.That(session.TryBuySpeciesEffect("effect-2", "rabbit-long-stride-plus", out _, out error), Is.True, error);
                Assert.That(session.TryBuySpeciesEffect("effect-3", "rabbit-long-stride-minus", out _, out error), Is.True, error);
                Assert.That(session.TryBuySpeciesEffect("effect-4", "rabbit-long-stride-minus", out _, out error), Is.False);
                Assert.That(session.SpeciesEffects.Count, Is.EqualTo(3));
                Assert.That(progression.GetUpgradeLevel(ordinary.Id),
                    Is.EqualTo(SpeciesUpgradeCatalog.FasterMovementMaxLevel),
                    "The shop family cap is separate from ordinary upgrade levels.");
                Assert.That(manager.TryGetCurrentRules(species, out var unchanged), Is.True);
                Assert.That(unchanged.MovementSpeed, Is.Zero, "Shop purchases begin at the next simulation, not during the paused shop.");
                Assert.That(ContinueSession(session), Is.True);
                Assert.That(manager.TryGetCurrentRules(species, out var applied), Is.True);
                Assert.That(applied.MovementSpeed, Is.EqualTo(ordinaryMovement + 1.5f),
                    "Two positive copies and one negative copy resolve on top of ordinary progression.");
                Assert.That(progression.CurrentRules.MovementSpeed, Is.EqualTo(ordinaryMovement),
                    "The shop layer must not mutate ordinary progression storage.");
                Assert.That(session.Run.PopulationHistory[session.Run.Tick].GetCount(species), Is.EqualTo(carriedRabbits));
                Assert.That(session.Run.PopulationHistory[session.Run.Tick].GetCount(new SpeciesId("plant")), Is.EqualTo(500));
                Assert.That(AllCells(session.Run.Cells).Where(cell => cell.IsCreature && cell.SpeciesId == species)
                    .Select(cell => cell.EntityId), Is.EquivalentTo(oldRabbitIds));
                var carriedCreature = AllCells(session.Run.Cells)
                    .Single(cell => cell.IsCreature && cell.EntityId == creature.EntityId);
                Assert.That(carriedCreature.Age, Is.EqualTo(23));
                Assert.That(carriedCreature.Energy, Is.EqualTo(17));
                Assert.That(carriedCreature.AttackCooldownTicksRemaining, Is.EqualTo(4));
                Assert.That(carriedCreature.ReproductionCooldownTicksRemaining, Is.EqualTo(7));
                Assert.That(carriedCreature.BehaviorState, Is.EqualTo(SpeciesBehaviorState.Sleeping));

                for (var round = 7; round <= 12; round++)
                {
                    manager.Advance(10.1f);
                    if (round < 12) Assert.That(ContinueSession(session), Is.True);
                }
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                Assert.That(ContinueSession(session), Is.True);
                Assert.That(manager.TryGetCurrentRules(species, out var retained), Is.True);
                Assert.That(retained.MovementSpeed, Is.EqualTo(ordinaryMovement + 1.5f),
                    "Later nodes retain the overlay without applying its amount again.");
            }

            var (nextDefinition, nextManager, nextProgression) = CreateSessionParts();
            using (var next = new FieldDataJourneySession(nextDefinition, nextManager, nextProgression))
                Assert.That(next.SpeciesEffects, Is.Empty, "A fresh journey cannot inherit shop effects.");
        }

        [Test]
        public void HeightenedSensesOffersBothLinkedMutationsTogether()
        {
            var (definition, manager, setupProgression) = CreateSessionParts();
            var rabbit = new SpeciesId("rabbit");
            var profile = new ProfileSessionSnapshot(true, "senses-offer", "Senses offer", new[]
            {
                new SpeciesGenomeProfile(rabbit, new[]
                {
                    "rabbit.guarded-burrow",
                    "rabbit.open-ground-sprint",
                    "rabbit.keen-hearing",
                }, Array.Empty<string>()),
            });
            var research = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(profile, rabbit);
            var progression = new SpeciesProgression(setupProgression.Definition, research);
            var pool = SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(rabbit, null, research);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                Assert.That(session.SetOrdinaryRewardPool(pool), Is.True);
                Assert.That(session.Begin(), Is.True);
                manager.Advance(10.1f);

                var choices = session.GetCurrentRoundRewardChoices();
                Assert.That(choices.Choices, Has.Count.EqualTo(FieldDataJourneyDefinition.FreeChoicesPerReward));
                Assert.That(choices.Choices.Select(choice => choice.OrdinaryUpgrade.Id),
                    Does.Contain(SpeciesUpgradeCatalog.LongVisionId)
                        .And.Contain(SpeciesUpgradeCatalog.KeenSensesId));
            }
        }

        [Test]
        public void RoundRewardsAreSeededFreeSpeciesChoicesWithoutIncomeModifiers()
        {
            var (definition, manager, progression) = CreateSessionParts();
            var rabbit = new SpeciesId("rabbit");
            var ordinary = SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(rabbit, null);
            var session = new FieldDataJourneySession(definition, manager, progression);
            Assert.That(session.SetOrdinaryRewardPool(ordinary), Is.True);
            using (session)
            {
                Assert.That(session.Begin(), Is.True);
                manager.Advance(10.1f);
                var choices = session.GetCurrentRoundRewardChoices();
                Assert.That(choices, Is.Not.Null);
                Assert.That(choices.Choices.Count, Is.EqualTo(3));
                Assert.That(choices.Choices.All(choice => choice.OrdinaryUpgrade != null
                    && !choice.IncomeOffer.HasValue), Is.True);
                var selected = choices.Choices[0];
                Assert.That(session.Ledger.Balance, Is.EqualTo(20));
                Assert.That(session.ResolveRewardChoice(choices.SourceId, selected.Id, out var error), Is.True, error);
                Assert.That(session.Ledger.Balance, Is.EqualTo(20), "Free reward choices must not charge Field Data.");
                Assert.That(session.ResolveRewardChoice(choices.SourceId, selected.Id, out error), Is.True, error);
                Assert.That(progression.GetUpgradeLevel(selected.OrdinaryUpgrade.Id), Is.EqualTo(1));
                Assert.That(session.CurrentIncomeExecutionOrder, Is.Empty);
                Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out _), Is.False);

                Assert.That(ContinueSession(session), Is.True);
                manager.Advance(10.1f);
                var roundTwo = session.Ledger.Awards.Single(award => award.GlobalRound == 2);
                Assert.That(roundTwo.Amount, Is.EqualTo(roundTwo.PopulationCounts[rabbit]));
                Assert.That(session.GetCurrentRoundRewardChoices().SourceId, Is.EqualTo("round-2"));
            }

            var (sameDefinition, sameManager, sameProgression) = CreateSessionParts();
            var sameSeedSession = new FieldDataJourneySession(sameDefinition, sameManager, sameProgression);
            Assert.That(sameSeedSession.SetOrdinaryRewardPool(ordinary), Is.True);
            using (sameSeedSession)
            {
                Assert.That(sameSeedSession.Begin(), Is.True);
                sameManager.Advance(10.1f);
                var repeatedChoices = sameSeedSession.GetCurrentRoundRewardChoices();
                Assert.That(repeatedChoices.Choices.Select(choice => choice.Id),
                    Is.EqualTo(session.RewardChoiceSets.First(set => set.SourceId == "round-1")
                        .Choices.Select(choice => choice.Id)));
                var ordinaryChoice = repeatedChoices.Choices.First(choice => choice.OrdinaryUpgrade != null);
                var balanceBeforeChoice = sameSeedSession.Ledger.Balance;
                Assert.That(sameSeedSession.ResolveRewardChoice(repeatedChoices.SourceId,
                    ordinaryChoice.Id, out var error), Is.True, error);
                Assert.That(sameSeedSession.Ledger.Balance, Is.EqualTo(balanceBeforeChoice));
                Assert.That(sameProgression.GetUpgradeLevel(ordinaryChoice.OrdinaryUpgrade.Id), Is.EqualTo(1));
                Assert.That(ContinueSession(sameSeedSession), Is.True);
                sameManager.Advance(10.1f);
                var laterChoices = sameSeedSession.GetCurrentRoundRewardChoices();
                Assert.That(laterChoices.Choices.Count, Is.EqualTo(3));
                Assert.That(laterChoices.Choices.All(choice => !choice.IncomeOffer.HasValue), Is.True);
            }
        }

        [Test]
        public void NoRoundOrNodeRewardGrantsIncomeAcrossTheEntireRoute()
        {
            var (definition, manager, progression) = CreateSessionParts();
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                Assert.That(session.Begin(), Is.True);
                var totalRounds = definition.RoundsPerNode * definition.RouteSimulationCount;
                for (var round = 1; round <= totalRounds; round++)
                {
                    manager.Advance(10.1f);
                    if (round == totalRounds)
                    {
                        Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
                        Assert.That(session.GetCurrentRoundRewardChoices(), Is.Null);
                        Assert.That(session.GetCurrentNodeRewardChoices(), Is.Null);
                        break;
                    }

                    var roundChoices = session.GetCurrentRoundRewardChoices();
                    var nodeChoices = session.GetCurrentNodeRewardChoices();
                    var choices = roundChoices ?? nodeChoices;
                    Assert.That(choices, Is.Not.Null);
                    Assert.That(choices.Choices, Is.Empty,
                        "An empty species pool cannot be filled with income modifiers.");
                    Assert.That(session.GetCurrentRoundRewardChoices() ?? session.GetCurrentNodeRewardChoices(),
                        Is.SameAs(choices));
                    var balanceBeforeChoice = session.Ledger.Balance;
                    Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out var error), Is.True, error);
                    Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out error), Is.True, error);
                    Assert.That(session.CurrentIncomeExecutionOrder, Is.Empty);
                    Assert.That(session.Ledger.Balance, Is.EqualTo(balanceBeforeChoice));
                    Assert.That(ContinueSession(session), Is.True);
                }

                Assert.That(session.CurrentIncomeExecutionOrder, Is.Empty);
                Assert.That(session.Ledger.Awards.First().Amount, Is.EqualTo(20),
                    "Species rewards must not rewrite a settled population payout.");
            }
        }

        [Test]
        public void ShopActionsWaitForTheNodeRewardChoice()
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 100);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                Assert.That(session.Begin(), Is.True);
                for (var round = 1; round <= 6; round++)
                {
                    manager.Advance(10.1f);
                    if (round == 1)
                    {
                        Assert.That(session.TryAddIncomeModifier(new FieldDataIncomeModifierInstance(
                            "shop-gate-a", "income-plus-one-per-rabbit", FieldDataIncomeOperation.AddPerRabbit, 1m),
                            out _), Is.True);
                    }
                    if (round < 6) Assert.That(ContinueSession(session), Is.True);
                }
                var choices = session.GetCurrentNodeRewardChoices();
                Assert.That(choices.Resolved, Is.False);
                var offer = session.GetCurrentShopVisit().Offers.First(item => !item.Locked);
                var balanceBefore = session.Ledger.Balance;
                var orderBefore = session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId).ToArray();
                Assert.That(session.TryBuyShopOffer("before-node-choice", offer.Id, out _), Is.False);
                Assert.That(session.TryBuyRandomIncomeReorder("before-node-choice-reorder", out _, out _), Is.False);
                Assert.That(session.TryCreateChosenIncomeReorderDraft(out _, out _), Is.False);
                Assert.That(session.Ledger.Balance, Is.EqualTo(balanceBefore));
                Assert.That(session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId), Is.EqualTo(orderBefore));
                Assert.That(session.GetCurrentShopVisit().ReorderPriceStep, Is.Zero);
                Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out var error), Is.True, error);
                Assert.That(session.TryBuyShopOffer("after-node-choice", offer.Id, out error), Is.True, error);
            }
        }

        [Test]
        public void ShopOffersAreDeterministicDistinctNonConflictingAndPurchasedOnce()
        {
            var (definition, manager, progression) = CreateSessionParts();
            var session = new FieldDataJourneySession(definition, manager, progression);
            using (session)
            {
                Assert.That(session.Begin(), Is.True);
                for (var round = 1; round <= 6; round++)
                {
                    manager.Advance(10.1f);
                    if (round < 6) Assert.That(ContinueSession(session), Is.True);
                }
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                var offers = session.GetCurrentShopVisit();
                Assert.That(offers, Is.Not.Null);
                var nodeChoice = session.GetCurrentNodeRewardChoices();
                Assert.That(session.ResolveRewardChoice(nodeChoice.SourceId, "skip", out _), Is.True);
                Assert.That(offers.Offers.Count, Is.EqualTo(2));
                Assert.That(session.GetCurrentShopVisit(), Is.SameAs(offers), "Re-entry must retain the original offer set.");
                Assert.That(offers.Offers.All(offer => offer.Id != "income-multiply-two"), Is.True,
                    "The ×2 income modifier is not eligible at the first shop.");
                var speciesOffers = offers.Offers.Where(offer => offer.Kind == FieldDataShopOfferKind.SpeciesEffect).ToArray();
                Assert.That(speciesOffers.GroupBy(offer => offer.FamilyId)
                    .All(group => group.Select(offer => System.Math.Sign(offer.SignedSpeciesOffer.Value.SignedAmount)).Distinct().Count() == 1), Is.True,
                    "A shop visit cannot offer both signs of one effect family.");

                var selected = offers.Offers.First(offer => !offer.Locked);
                var balanceBefore = session.Ledger.Balance;
                Assert.That(session.TryBuyShopOffer("shop-buy-1", selected.Id, out var error), Is.True, error);
                Assert.That(session.Ledger.Balance, Is.EqualTo(balanceBefore - selected.Cost));
                Assert.That(session.TryBuyShopOffer("shop-buy-1", selected.Id, out error), Is.True, error,
                    "A retry of the accepted request must not charge twice.");
                Assert.That(session.TryBuyShopOffer("shop-buy-2", selected.Id, out _), Is.False,
                    "A distinct purchase request cannot buy the same offer again.");
                Assert.That(selected.Purchased, Is.True);
                Assert.That(session.CanUsePopulationControls, Is.False,
                    "Once the player starts a shop purchase, round population controls close.");
                var second = offers.Offers.First(offer => !offer.Purchased && !offer.Locked);
                var balanceBeforeSecond = session.Ledger.Balance;
                Assert.That(session.TryBuyShopOffer("shop-buy-second", second.Id, out error), Is.True, error);
                Assert.That(session.Ledger.Balance, Is.EqualTo(balanceBeforeSecond - second.Cost));
                Assert.That(session.TryBuyShopOffer("shop-buy-1", second.Id, out _), Is.False,
                    "A request identity cannot be reused for another offer.");
                Assert.That(ContinueSession(session), Is.True);
                Assert.That(session.TryBuyShopOffer("stale-shop", selected.Id, out _), Is.False);
            }
        }

        [Test]
        public void PurchasedIncomeIsAbsentAndNextTierAppearsAtTheFollowingShop()
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 100);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                ReachFirstShop(session, manager);
                Assert.That(session.TryBuyShopOffer("plus", "income-plus-one-per-rabbit", out var error), Is.True, error);
                Assert.That(session.TryBuyShopOffer("tier1", "income-multiply-one-point-five", out error), Is.True, error);
                Assert.That(ContinueSession(session), Is.True);
                for (var round = 7; round <= 12; round++)
                {
                    manager.Advance(10.1f);
                    if (round < 12) Assert.That(ContinueSession(session), Is.True);
                }
                Assert.That(session.GetCurrentShopVisit().Offers.Select(offer => offer.Id),
                    Is.EqualTo(new[] { "income-multiply-one-point-seven-five" }));
            }
        }

        [Test]
        public void AuthoredRouteBuysEachPayoutTierAtItsOwnShop()
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 100);
            Assert.That(definition.RouteSimulationCount, Is.EqualTo(4));
            Assert.That(definition.RouteShopCount, Is.EqualTo(3));
            Assert.That(definition.Route.Count, Is.EqualTo(7));
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                Assert.That(session.Begin(), Is.True);
                AdvanceUntil(session, manager, 6);
                Assert.That(session.GetCurrentShopVisit().VisitNumber, Is.EqualTo(1));
                Assert.That(session.GetCurrentShopVisit().Offers.Select(offer => offer.Id),
                    Is.EquivalentTo(new[] { "income-plus-one-per-rabbit", "income-multiply-one-point-five" }));
                Assert.That(session.ResolveRewardChoice(session.GetCurrentNodeRewardChoices().SourceId, "skip", out var error),
                    Is.True, error);
                Assert.That(session.TryBuyShopOffer("plus", "income-plus-one-per-rabbit", out error), Is.True, error);
                Assert.That(session.TryBuyShopOffer("tier-15", "income-multiply-one-point-five", out error), Is.True, error);

                AdvanceUntil(session, manager, 12);
                Assert.That(PopulationPayout(session, 12), Is.EqualTo(300));
                Assert.That(session.GetCurrentShopVisit().VisitNumber, Is.EqualTo(2));
                Assert.That(session.GetCurrentShopVisit().Offers.Select(offer => offer.Id),
                    Is.EqualTo(new[] { "income-multiply-one-point-seven-five" }));
                Assert.That(session.ResolveRewardChoice(session.GetCurrentNodeRewardChoices().SourceId, "skip", out error),
                    Is.True, error);
                Assert.That(session.TryBuyShopOffer("tier-175", "income-multiply-one-point-seven-five", out error), Is.True, error);
                Assert.That(session.TryBuyShopOffer("tier-2-too-soon", "income-multiply-two", out _), Is.False);

                AdvanceUntil(session, manager, 18);
                Assert.That(PopulationPayout(session, 13), Is.EqualTo(350));
                Assert.That(PopulationPayout(session, 18), Is.EqualTo(350));
                Assert.That(session.GetCurrentShopVisit().VisitNumber, Is.EqualTo(3));
                Assert.That(session.GetCurrentShopVisit().Offers.Select(offer => offer.Id),
                    Is.EqualTo(new[] { "income-multiply-two" }));
                Assert.That(session.ResolveRewardChoice(session.GetCurrentNodeRewardChoices().SourceId, "skip", out error),
                    Is.True, error);
                Assert.That(session.TryBuyShopOffer("tier-2", "income-multiply-two", out error), Is.True, error);
                Assert.That(session.CurrentIncomeExecutionOrder.Select(item => item.Value), Is.EqualTo(new[] { 1m, 2m }));

                AdvanceUntil(session, manager, 24);
                Assert.That(PopulationPayout(session, 19), Is.EqualTo(400));
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
                Assert.That(session.Ledger.Awards.Count(award => award.Kind == FieldDataAwardKind.PopulationPayout),
                    Is.EqualTo(24));
                Assert.That(session.Ledger.Awards.Count(award => award.Kind == FieldDataAwardKind.NodeClear),
                    Is.EqualTo(4));
                Assert.That(session.TryExitSuccessfulResults(out var discarded), Is.True);
                Assert.That(discarded, Is.GreaterThan(0));
            }
        }


        [Test]
        public void SignedSpeciesFamiliesAreAbsentFromActiveShops()
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 100);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                ReachFirstShop(session, manager);
                Assert.That(session.GetCurrentShopVisit().Offers.All(offer => offer.Kind == FieldDataShopOfferKind.IncomeModifier), Is.True);
                Assert.That(session.TryRerollCappedShopOffer("rabbit-long-stride-plus", out _, out _), Is.False);
            }
        }


        [Test]
        public void FirstShopOffersOnlyAdditiveIncomeAndFirstPayoutTier()
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 100);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                ReachFirstShop(session, manager);
                Assert.That(session.GetCurrentShopVisit().Offers.Select(offer => offer.Id),
                    Is.EquivalentTo(new[] { "income-plus-one-per-rabbit", "income-multiply-one-point-five" }));
            }
        }


        [Test]
        public void IncomeReordersRequireTwoDistinctInstancesEvenWhenEffectsMatch()
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 100);
            using (var session = new FieldDataJourneySession(definition, manager, progression))
            {
                ReachFirstShop(session, manager);
                Assert.That(session.TryAddIncomeModifier(new FieldDataIncomeModifierInstance(
                    "copy-a", "income-plus-one-per-rabbit", FieldDataIncomeOperation.AddPerRabbit, 1m),
                    out var error, "fixture-shop"), Is.True, error);
                var balanceBefore = session.Ledger.Balance;
                Assert.That(session.TryBuyRandomIncomeReorder("too-few", out _, out _), Is.False);
                Assert.That(session.TryCreateChosenIncomeReorderDraft(out _, out _), Is.False);
                Assert.That(session.Ledger.Balance, Is.EqualTo(balanceBefore));
                Assert.That(session.GetCurrentShopVisit().ReorderPriceStep, Is.Zero);

                Assert.That(session.TryAddIncomeModifier(new FieldDataIncomeModifierInstance(
                    "copy-b", "income-multiply-one-point-five", FieldDataIncomeOperation.MultiplyPopulationPayout, 1.5m),
                    out error, "fixture-shop"), Is.True, error);
                Assert.That(session.TryBuyRandomIncomeReorder("two-matching-effects", out var receipt, out error),
                    Is.True, error);
                Assert.That(receipt.PreviousOrder, Is.EqualTo(new[] { "copy-a", "copy-b" }));
                Assert.That(receipt.NextOrder, Is.EqualTo(new[] { "copy-b", "copy-a" }));
                Assert.That(session.IncomeAcquisitionHistory.Select(item => item.InstanceId),
                    Is.EqualTo(new[] { "copy-a", "copy-b" }));
            }
        }

        [Test]
        public void IncomeReordersUseCompoundingPricesRetainHistoryAndResetAtNextShop()
        {
            var (definition, manager, progression) = CreateSessionParts(rabbitCount: 100);
            var session = new FieldDataJourneySession(definition, manager, progression);
            using (session)
            {
                Assert.That(session.Begin(), Is.True);
                manager.Advance(10.1f);
                Assert.That(session.TryAddIncomeModifier(
                    new FieldDataIncomeModifierInstance("acq-a", "income-plus-one-per-rabbit",
                        FieldDataIncomeOperation.AddPerRabbit, 1m), out var error, "round-1"), Is.True, error);
                Assert.That(session.TryAddIncomeModifier(
                    new FieldDataIncomeModifierInstance("acq-b", "income-multiply-one-point-five",
                        FieldDataIncomeOperation.MultiplyPopulationPayout, 1.5m), out error, "round-1"), Is.True, error);
                for (var round = 1; round <= 6; round++)
                {
                    if (round > 1) manager.Advance(10.1f);
                    if (round < 6) Assert.That(ContinueSession(session), Is.True);
                }
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                Assert.That(session.IncomeAcquisitionHistory.Select(item => item.InstanceId),
                    Is.EqualTo(new[] { "acq-a", "acq-b" }));

                var nodeChoice = session.GetCurrentNodeRewardChoices();
                Assert.That(session.ResolveRewardChoice(nodeChoice.SourceId, "skip", out _), Is.True);

                Assert.That(session.TryGetCurrentReorderCosts(out var randomCost, out var chosenCost, out error), Is.True, error);
                Assert.That(randomCost, Is.EqualTo(10));
                Assert.That(chosenCost, Is.EqualTo(100));
                var original = session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId).ToArray();
                Assert.That(session.TryBuyRandomIncomeReorder("reorder-random-0", out var first, out error), Is.True, error);
                Assert.That(first.Cost, Is.EqualTo(10));
                Assert.That(first.NextOrder, Is.Not.EqualTo(original));
                var afterRandomBalance = session.Ledger.Balance;
                Assert.That(session.TryBuyRandomIncomeReorder("reorder-random-0", out var retry, out error), Is.True, error);
                Assert.That(retry, Is.SameAs(first));
                Assert.That(session.Ledger.Balance, Is.EqualTo(afterRandomBalance));

                Assert.That(session.TryGetCurrentReorderCosts(out randomCost, out chosenCost, out error), Is.True, error);
                Assert.That(randomCost, Is.EqualTo(11));
                Assert.That(chosenCost, Is.EqualTo(110));
                Assert.That(session.TryCreateChosenIncomeReorderDraft(out var draft, out error), Is.True, error);
                var beforeDraftConfirmation = session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId).ToArray();
                Assert.That(draft.CurrentOrder, Is.EqualTo(beforeDraftConfirmation));
                var chosenOrder = draft.CurrentOrder.Reverse().ToArray();
                Assert.That(session.TryConfirmChosenIncomeReorder("reorder-chosen-1", chosenOrder, out var chosen, out error), Is.True, error);
                Assert.That(chosen.Cost, Is.EqualTo(110));
                Assert.That(chosen.NextOrder, Is.EqualTo(chosenOrder));
                var balanceAfterChosen = session.Ledger.Balance;
                Assert.That(session.TryConfirmChosenIncomeReorder("reorder-chosen-1", chosenOrder,
                    out var chosenRetry, out error), Is.True, error);
                Assert.That(chosenRetry, Is.SameAs(chosen));
                Assert.That(session.Ledger.Balance, Is.EqualTo(balanceAfterChosen));

                Assert.That(session.TryGetCurrentReorderCosts(out randomCost, out chosenCost, out error), Is.True, error);
                Assert.That(randomCost, Is.EqualTo(13));
                Assert.That(chosenCost, Is.EqualTo(130));
                var stepTwoOrder = session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId).ToArray();
                Assert.That(session.TryCreateChosenIncomeReorderDraft(out draft, out error), Is.True, error);
                Assert.That(session.TryConfirmChosenIncomeReorder("reorder-invalid", new[] { "missing" }, out _, out _), Is.False);
                Assert.That(session.TryGetCurrentReorderCosts(out randomCost, out _, out error), Is.True, error);
                Assert.That(randomCost, Is.EqualTo(13), "Rejected reorder attempts must not advance pricing.");
                Assert.That(session.CancelChosenIncomeReorderDraft(), Is.True);
                Assert.That(session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId), Is.EqualTo(stepTwoOrder));
                Assert.That(session.TryCreateChosenIncomeReorderDraft(out draft, out error), Is.True, error);
                Assert.That(session.TryAddIncomeModifier(new FieldDataIncomeModifierInstance(
                    "acq-c", "income-multiply-one-point-seven-five", FieldDataIncomeOperation.MultiplyPopulationPayout, 1.75m),
                    out error, "shop-1"), Is.True, error);
                Assert.That(session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId),
                    Is.EqualTo(stepTwoOrder.Select(id => id == "acq-b" ? "acq-c" : id)));
                var balanceBeforeStale = session.Ledger.Balance;
                Assert.That(session.TryConfirmChosenIncomeReorder("stale-acquisition", draft.CurrentOrder.Reverse(),
                    out _, out var staleError), Is.False);
                Assert.That(staleError, Does.Contain("stale"));
                Assert.That(session.Ledger.Balance, Is.EqualTo(balanceBeforeStale));
                Assert.That(session.CancelChosenIncomeReorderDraft(), Is.True);
                Assert.That(session.TryBuyRandomIncomeReorder("reorder-random-2", out var third, out error), Is.True, error);
                Assert.That(third.Cost, Is.EqualTo(13));

                Assert.That(session.TryGetCurrentReorderCosts(out randomCost, out chosenCost, out error), Is.True, error);
                Assert.That(randomCost, Is.EqualTo(14));
                Assert.That(chosenCost, Is.EqualTo(140));
                Assert.That(session.TryCreateChosenIncomeReorderDraft(out draft, out error), Is.True, error);
                var fourthOrder = session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId).Reverse().ToArray();
                Assert.That(session.TryConfirmChosenIncomeReorder("reorder-chosen-3", fourthOrder, out var fourth, out error), Is.True, error);
                Assert.That(fourth.Cost, Is.EqualTo(140));
                Assert.That(session.IncomeReorderHistory.Select(receipt => receipt.PriceStep), Is.EqualTo(new[] { 0, 1, 2, 3 }));
                Assert.That(session.IncomeAcquisitionHistory.Select(item => item.InstanceId),
                    Is.EqualTo(new[] { "acq-a", "acq-b", "acq-c" }));
                Assert.That(session.Ledger.Awards.First().Amount, Is.EqualTo(100));
                Assert.That(session.Ledger.Awards.First().Income.Steps, Is.Empty);

                Assert.That(ContinueSession(session), Is.True);
                for (var round = 7; round <= 12; round++)
                {
                    manager.Advance(10.1f);
                    if (round < 12) Assert.That(ContinueSession(session), Is.True);
                }
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                Assert.That(session.TryGetCurrentReorderCosts(out randomCost, out chosenCost, out error), Is.True, error);
                Assert.That(randomCost, Is.EqualTo(10));
                Assert.That(chosenCost, Is.EqualTo(100));
                var secondNodeChoice = session.GetCurrentNodeRewardChoices();
                Assert.That(session.ResolveRewardChoice(secondNodeChoice.SourceId, "skip", out _), Is.True);
                Assert.That(session.Ledger.TrySpend(session.Ledger.Balance - 9), Is.True);
                var orderBeforeRejection = session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId).ToArray();
                Assert.That(session.TryBuyRandomIncomeReorder("unaffordable-random", out _, out _), Is.False);
                Assert.That(session.TryCreateChosenIncomeReorderDraft(out draft, out error), Is.True, error);
                Assert.That(session.TryConfirmChosenIncomeReorder("unaffordable-chosen", draft.CurrentOrder.Reverse(),
                    out _, out var fundsError), Is.False);
                Assert.That(fundsError, Does.Contain("not enough Field Data"));
                Assert.That(session.Ledger.Balance, Is.EqualTo(9));
                Assert.That(session.GetCurrentShopVisit().ReorderPriceStep, Is.Zero);
                Assert.That(session.CurrentIncomeExecutionOrder.Select(item => item.InstanceId),
                    Is.EqualTo(orderBeforeRejection));
                Assert.That(session.CancelChosenIncomeReorderDraft(), Is.True);
            }
        }

        [Test]
        public void PreSettledRoundPayoutCanCompleteItsMissingNodeRewardExactlyOnce()
        {
            var (definition, manager, progression) = CreateSessionParts();
            FieldDataJourneySession session = null;
            manager.PhaseBoundaryReached += run =>
            {
                if (run.Tick != 600)
                {
                    return;
                }

                var population = run.PopulationHistory[run.PopulationHistory.Count - 1];
                Assert.That(session.Ledger.TrySettlePopulationPayout(6, 600,
                    population.Counts, new FieldDataIncomeModifierInstance[0],
                    out _, out var error), Is.True, error);
            };
            session = new FieldDataJourneySession(definition, manager, progression);
            using (session)
            {
                Assert.That(session.Begin(), Is.True);
                for (var round = 1; round <= 6; round++)
                {
                    manager.Advance(10.1f);
                    if (round < 6)
                    {
                        Assert.That(ContinueSession(session), Is.True);
                    }
                }

                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                var sixthRoundAwards = new List<FieldDataAwardReceipt>();
                foreach (var award in session.Ledger.Awards)
                {
                    if (award.GlobalRound == 6)
                    {
                        sixthRoundAwards.Add(award);
                    }
                }
                Assert.That(sixthRoundAwards.Count, Is.EqualTo(2));
                Assert.That(sixthRoundAwards.Count(award =>
                    award.Kind == FieldDataAwardKind.PopulationPayout), Is.EqualTo(1));
                Assert.That(sixthRoundAwards.Count(award =>
                    award.Kind == FieldDataAwardKind.NodeClear), Is.EqualTo(1));
                Assert.That(session.Ledger.Balance,
                    Is.EqualTo(6 * 20 + session.Definition.NodeClearFieldData));
            }
        }

        static void AdvanceUntil(FieldDataJourneySession session, SimulationManager manager, int targetRound)
        {
            var guard = 0;
            while (session.GlobalRound < targetRound)
            {
                Assert.That(guard++, Is.LessThan(targetRound + 2));
                if (session.State != FieldDataJourneyFlowState.Running)
                    Assert.That(ContinueSession(session), Is.True, "Round " + session.GlobalRound);
                var before = session.GlobalRound;
                manager.Advance(10.1f);
                Assert.That(session.GlobalRound, Is.EqualTo(before + 1));
                Assert.That(session.State, Is.Not.EqualTo(FieldDataJourneyFlowState.Failed),
                    "Stable rabbits failed at tick " + session.Run.Tick);
            }
        }

        static int PopulationPayout(FieldDataJourneySession session, int round)
        {
            return session.Ledger.Awards.Single(award =>
                award.GlobalRound == round && award.Kind == FieldDataAwardKind.PopulationPayout).Amount;
        }

        static void ReachFirstShop(FieldDataJourneySession session, SimulationManager manager)
        {
            Assert.That(session.Begin(), Is.True);
            for (var round = 1; round <= 6; round++)
            {
                manager.Advance(10.1f);
                if (round < 6) Assert.That(ContinueSession(session), Is.True);
            }
            Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
            var choices = session.GetCurrentNodeRewardChoices();
            Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out var error), Is.True, error);
        }

        static bool ContinueSession(FieldDataJourneySession session)
        {
            var roundChoices = session.GetCurrentRoundRewardChoices();
            if (roundChoices != null && !roundChoices.Resolved)
                session.ResolveRewardChoice(roundChoices.SourceId, "skip", out _);
            var nodeChoices = session.GetCurrentNodeRewardChoices();
            if (nodeChoices != null && !nodeChoices.Resolved)
                session.ResolveRewardChoice(nodeChoices.SourceId, "skip", out _);
            return session.Continue();
        }

        static (FieldDataJourneyDefinition, SimulationManager, SpeciesProgression) CreateSessionParts(
            bool stableRabbit = true,
            int rabbitCount = 20,
            int plantCount = 500,
            GenomeSimulationSnapshot activeGenomeSnapshot = null,
            int extinctionAfterSteps = 0,
            int routeSimulationCount = 0)
        {
            var definitionAsset = AssetDatabase.LoadAssetAtPath<FieldDataJourneyDefinitionAsset>(DefinitionPath);
            Assert.That(definitionAsset.TryResolve(out var definition, out var error), Is.True, error);
            if (routeSimulationCount > 0)
                definition = definition.WithSimulationCount(routeSimulationCount);
            var targetTicks = definition.RoundLength * definition.RoundsPerNode * definition.RouteSimulationCount;
            var rabbitSpecies = new SpeciesId("rabbit");
            var plantSpecies = new SpeciesId("plant");
            var defaultRabbit = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];
            var testRabbit = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: defaultRabbit.MovementPattern,
                attackPattern: defaultRabbit.AttackPattern,
                attackAmount: 0,
                blockPattern: defaultRabbit.BlockPattern,
                blockAmount: 0,
                dietPattern: defaultRabbit.DietPattern,
                dietTarget: plantSpecies,
                reproductionPattern: defaultRabbit.ReproductionPattern,
                reproductionNeighborCount: 1,
                reproductionChance: 0f,
                startingEnergy: stableRabbit ? 1000 : System.Math.Max(1, extinctionAfterSteps),
                metabolism: stableRabbit ? 0 : 1,
                role: SpeciesRole.Herbivore,
                maximumEnergy: stableRabbit ? 1000 : System.Math.Max(1, extinctionAfterSteps),
                energyLossIntervalTicks: stableRabbit ? 1 : 100);
            var data = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(ScenarioPath)
                .CreateRuntimeData()
                .WithoutSpecies(new SpeciesId("fox"))
                .WithSpeciesRules(rabbitSpecies, testRabbit)
                .WithStartingProbability(rabbitSpecies, 0f)
                .WithStartingProbability(plantSpecies, 0f)
                .WithStartingPopulations(new Dictionary<SpeciesId, int>
                {
                    [plantSpecies] = plantCount,
                    [rabbitSpecies] = rabbitCount,
                })
                .WithRunTicks(targetTicks, 0.1f);
            var run = new SimulationRunState(
                SpeciesInitialGridFactory.Create(data, 10100), rabbitSpecies, 10100,
                targetTicks * 0.1f, targetTicks, activeGenomeSnapshot);
            run.ConfigureContinuousPhases(definition.RoundLength);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, data));
            var progression = new SpeciesProgression(new SpeciesDefinition(
                rabbitSpecies, data.SpeciesRules[rabbitSpecies]));
            return (definition, manager, progression);
        }
    }
}
