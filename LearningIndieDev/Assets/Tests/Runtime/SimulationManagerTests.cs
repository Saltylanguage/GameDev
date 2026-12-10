using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SaltyGame.Tests
{
    [Category("Simulation")]
    public sealed class SimulationManagerTests
    {
        [Test]
        public void LaunchRequestCopiesOrderedUpgrades()
        {
            var upgrades = new List<string> { "Trailblazer", "" };
            var request = new SimulationLaunchRequest(
                "profile-1",
                "ForestEdge",
                "rabbit",
                10100,
                upgrades,
                "ruleset-1");

            upgrades.Add("Warren");

            Assert.That(request.ProfileId, Is.EqualTo("profile-1"));
            Assert.That(request.ScenarioId, Is.EqualTo("ForestEdge"));
            Assert.That(request.PlayerSpeciesId, Is.EqualTo("rabbit"));
            Assert.That(request.Seed, Is.EqualTo(10100));
            Assert.That(request.RulesetFingerprint, Is.EqualTo("ruleset-1"));
            Assert.That(request.OrderedUpgradeIds, Is.EqualTo(new[] { "Trailblazer" }));
            Assert.That(request.OrderedUpgradeSnapshots, Is.Empty);
        }

        [Test]
        public void LaunchRequestCopiesImmutableUpgradeSnapshots()
        {
            var snapshot = new SpeciesUpgradeSnapshot(
                "launch-test",
                "Launch Test",
                "Test upgrade",
                SpeciesIds.Herbivore,
                0,
                new[]
                {
                    new SpeciesUpgradeModifier(SpeciesAttributeIds.MovementSpeed, 0.5f),
                });
            var request = new SimulationLaunchRequest(
                "profile-1",
                "ForestEdge",
                "rabbit",
                10100,
                orderedUpgradeSnapshots: new[] { snapshot });

            Assert.That(request.OrderedUpgradeSnapshots, Has.Count.EqualTo(1));
            Assert.That(request.OrderedUpgradeSnapshots[0], Is.SameAs(snapshot));
            Assert.That(request.OrderedUpgradeIds, Is.EqualTo(new[] { "launch-test" }));
        }

        [Test]
        public void LaunchRequestRejectsMismatchedUpgradeIdsAndSnapshots()
        {
            var snapshot = new SpeciesUpgradeSnapshot(
                "launch-test",
                "Launch Test",
                "Test upgrade",
                SpeciesIds.Herbivore,
                0,
                new[]
                {
                    new SpeciesUpgradeModifier(SpeciesAttributeIds.MovementSpeed, 0.5f),
                });

            Assert.Throws<System.ArgumentException>(() => new SimulationLaunchRequest(
                "profile-1",
                "ForestEdge",
                "rabbit",
                10100,
                orderedUpgradeIds: new[] { "different-id" },
                orderedUpgradeSnapshots: new[] { snapshot }));
        }

        [Test]
        public void AdvanceUsesFixedStepAndRaisesCompletionOnce()
        {
            var manager = CreateManager();
            var completionCount = 0;
            manager.RunCompleted += _ => completionCount++;

            Assert.That(manager.Start(), Is.True);
            manager.Advance(0.09f);
            Assert.That(manager.Run.Tick, Is.EqualTo(0));

            manager.Advance(0.02f);
            Assert.That(manager.Run.Tick, Is.EqualTo(1));

            manager.Advance(0.1f);
            Assert.That(manager.Run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(completionCount, Is.EqualTo(1));

            manager.Advance(1f);
            Assert.That(completionCount, Is.EqualTo(1));
        }

        [Test]
        public void ExplicitTickWindowCompletesAtConfiguredTick()
        {
            var data = new CellularSimData(
                width: 1,
                height: 1,
                startingProbabilities: new Dictionary<SpeciesId, float>(),
                speciesRules: new Dictionary<SpeciesId, SpeciesRules>(),
                runDurationSeconds: 20f,
                stepInterval: 0.1f).WithRunTicks(3, 0.1f);
            var run = new SimulationRunState(
                new Grid<SpeciesCell>(1, 1),
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: data.RunDurationSeconds);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, data));

            Assert.That(data.RunTicks, Is.EqualTo(3));
            Assert.That(data.RunDurationSeconds, Is.EqualTo(0.3f).Within(0.0001f));
            Assert.That(manager.Start(), Is.True);

            manager.Advance(0.1f);
            manager.Advance(0.1f);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Running));
            manager.Advance(0.1f);

            Assert.That(run.TargetTicks, Is.EqualTo(3));
            Assert.That(run.Tick, Is.EqualTo(3));
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
        }

        [Test]
        public void PauseStopsAdvancementUntilResume()
        {
            var manager = CreateManager(durationSeconds: 1f);

            Assert.That(manager.Start(), Is.True);
            manager.Advance(0.1f);
            Assert.That(manager.Run.Tick, Is.EqualTo(1));

            Assert.That(manager.Pause(), Is.True);
            manager.Advance(1f);
            Assert.That(manager.Run.Tick, Is.EqualTo(1));
            Assert.That(manager.Run.Status, Is.EqualTo(SimulationRunStatus.Paused));

            Assert.That(manager.Resume(), Is.True);
            manager.Advance(0.1f);
            Assert.That(manager.Run.Tick, Is.EqualTo(2));
        }

        [Test]
        public void PausedSingleTicksMatchNormalAdvancementAndDiscardFrameRemainder()
        {
            var initial = CreateContinuityFixture();
            var normalRun = new SimulationRunState(initial.Copy(), SpeciesIds.Herbivore, 42, 1f);
            var steppedRun = new SimulationRunState(initial.Copy(), SpeciesIds.Herbivore, 42, 1f);
            var normal = new SimulationManager();
            var stepped = new SimulationManager();
            normal.SetRunner(new SpeciesSimulationRunner(normalRun, SpeciesRuleDefaults.Create(), 0.1f));
            stepped.SetRunner(new SpeciesSimulationRunner(steppedRun, SpeciesRuleDefaults.Create(), 0.1f));
            Assert.That(stepped.AdvanceOneTickWhilePaused(), Is.False);
            normal.Start();
            stepped.Start();
            Assert.That(stepped.AdvanceOneTickWhilePaused(), Is.False);
            stepped.Advance(0.09f);
            stepped.Pause();
            for (var tick = 1; tick <= 5; tick++)
            {
                normal.Advance(0.1f);
                Assert.That(stepped.AdvanceOneTickWhilePaused(), Is.True);
                Assert.That(steppedRun.Tick, Is.EqualTo(tick));
                Assert.That(steppedRun.Status, Is.EqualTo(SimulationRunStatus.Paused));
                AssertGridEqual(normalRun.Cells, steppedRun.Cells);
                AssertPopulationHistoryEqual(normalRun, steppedRun);
                Assert.That(steppedRun.Metrics.GetActivity(SpeciesIds.Herbivore), Is.EqualTo(normalRun.Metrics.GetActivity(SpeciesIds.Herbivore)));
                stepped.Advance(1f);
                Assert.That(steppedRun.Tick, Is.EqualTo(tick));
            }
            stepped.Resume();
            stepped.Advance(0.02f);
            Assert.That(steppedRun.Tick, Is.EqualTo(5));
        }

        [Test]
        public void PausedSingleTickHonorsPhaseDecisionsAndRaisesCompletionOnce()
        {
            var run = new SimulationRunState(CreateContinuityFixture(), SpeciesIds.Herbivore, 42, 0.2f);
            run.ConfigureContinuousPhases(1);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, SpeciesRuleDefaults.Create(), 0.1f));
            var boundaries = 0;
            var completions = 0;
            manager.PhaseBoundaryReached += _ => boundaries++;
            manager.RunCompleted += _ => completions++;
            manager.Start();
            manager.Pause();
            Assert.That(manager.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
            Assert.That(boundaries, Is.EqualTo(1));
            Assert.That(manager.AdvanceOneTickWhilePaused(), Is.False);
            Assert.That(run.Tick, Is.EqualTo(1));
            Assert.That(manager.ContinueWithoutUpgrade(), Is.True);
            manager.Pause();
            Assert.That(manager.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(completions, Is.EqualTo(1));
            Assert.That(manager.AdvanceOneTickWhilePaused(), Is.False);
            Assert.That(completions, Is.EqualTo(1));
        }

        [Test]
        public void EndCompletesPausedRun()
        {
            var manager = CreateManager(durationSeconds: 1f);
            var completionCount = 0;
            manager.RunCompleted += _ => completionCount++;

            Assert.That(manager.Start(), Is.True);
            Assert.That(manager.Pause(), Is.True);
            Assert.That(manager.End(), Is.True);

            Assert.That(manager.Run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(completionCount, Is.EqualTo(1));
        }

        [Test]
        public void ContinuousBoundaryDiscardsFrameRemainderBeforeContinuation()
        {
            var run = new SimulationRunState(
                CreateContinuityFixture(),
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: 2f);
            run.ConfigureContinuousPhases(10);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, SpeciesRuleDefaults.Create(), 0.1f));

            Assert.That(manager.Start(), Is.True);
            manager.Advance(1.5f);

            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
            Assert.That(run.Tick, Is.EqualTo(10));
            Assert.That(manager.ContinueWithoutUpgrade(), Is.True);
            manager.Advance(0.1f);

            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(run.Tick, Is.EqualTo(11));
        }

        [Test]
        public void BoundaryUpgradeInstallsNewRulesAndContinuesTheSameRun()
        {
            var rules = SpeciesRuleDefaults.Create();
            var data = new CellularSimData(
                width: 2,
                height: 1,
                startingProbabilities: new Dictionary<SpeciesId, float>(),
                speciesRules: rules,
                runDurationSeconds: 0.4f,
                stepInterval: 0.1f).WithRunTicks(4, 0.1f);
            var run = new SimulationRunState(
                CreateContinuityFixture(),
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: data.RunDurationSeconds);
            run.ConfigureContinuousPhases(2);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, data));
            var initialFingerprint = run.RulesetFingerprint;
            var upgrade = new SpeciesUpgradeSnapshot(
                "boundary-movement",
                "Boundary Movement",
                "Live movement test",
                SpeciesIds.Herbivore,
                0,
                new[]
                {
                    new SpeciesUpgradeModifier(SpeciesAttributeIds.MovementSpeed, 0.5f),
                });
            var nextRules = new Dictionary<SpeciesId, SpeciesRules>(rules)
            {
                [SpeciesIds.Herbivore] = upgrade.Apply(rules[SpeciesIds.Herbivore]),
            };

            Assert.That(manager.Start(), Is.True);
            AdvanceTicks(manager, 2);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
            var cellsAtBoundary = run.Cells;

            Assert.That(
                manager.ContinueWithBoundaryState(nextRules, SpeciesExperimentalOptions.None, new[] { upgrade }),
                Is.True);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(run.Tick, Is.EqualTo(2));
            Assert.That(run.Cells, Is.SameAs(cellsAtBoundary));
            Assert.That(run.UpgradeLoadout, Has.Count.EqualTo(1));
            Assert.That(run.UpgradeLoadout[0], Is.SameAs(upgrade));
            Assert.That(run.RulesetFingerprint, Is.Not.EqualTo(initialFingerprint));

            AdvanceTicks(manager, 2);
            Assert.That(run.Tick, Is.EqualTo(4));
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
        }

        [Test]
        public void BoundaryPopulationUpgradeAddsOneDeterministicAnimalAndSurvivesRestart()
        {
            var cells = new Grid<SpeciesCell>(5, 1, (x, _) => x == 0
                ? new SpeciesCell(SpeciesIds.Herbivore, health: 10, energy: 24)
                : x == 1 ? SpeciesCell.Grass(10f) : SpeciesCell.Empty);
            var originalCells = cells.Copy();
            var rules = SpeciesRuleDefaults.Create();
            var run = new SimulationRunState(
                cells,
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: 0.5f);
            run.ConfigureContinuousPhases(1);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, rules, 0.1f, maxPopulation: 3));
            var upgrade = new SpeciesUpgradeSnapshot(
                SpeciesUpgradeCatalog.PopulationReinforcementId,
                "REINFORCEMENTS",
                "Add one rabbit to the next phase.",
                SpeciesIds.Herbivore,
                5,
                new SpeciesUpgradeModifier[0],
                populationToAdd: 1);

            Assert.That(manager.Start(), Is.True);
            run.Advance(run.Cells, 0.1f);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
            Assert.That(run.PhaseResults[0].ClosingPopulation.GetCount(SpeciesIds.Herbivore), Is.EqualTo(1));
            Assert.That(
                manager.ContinueWithBoundaryState(
                    rules,
                    SpeciesExperimentalOptions.None,
                    new[] { upgrade },
                    upgrade),
                Is.True);

            Assert.That(CountSpecies(run.Cells, SpeciesIds.Herbivore), Is.EqualTo(2));
            Assert.That(
                run.PopulationHistory[run.PopulationHistory.Count - 1].GetCount(SpeciesIds.Herbivore),
                Is.EqualTo(2));
            Assert.That(run.Cells.GetCell(1, 0).IsTerrainResource, Is.True);
            AssertGridEqual(originalCells, cells);

            run.Advance(run.Cells, 0.1f);
            Assert.That(run.PhaseResults, Has.Count.EqualTo(2));
            Assert.That(
                run.PhaseResults[1].OpeningPopulation.GetCount(SpeciesIds.Herbivore),
                Is.EqualTo(2));
            var restored = run.CreateCheckpoint().Restore();
            Assert.That(CountSpecies(restored.Cells, SpeciesIds.Herbivore), Is.EqualTo(2));
            Assert.That(
                restored.PopulationHistory[restored.PopulationHistory.Count - 1].GetCount(SpeciesIds.Herbivore),
                Is.EqualTo(2));

            Assert.That(manager.Restart(), Is.True);
            Assert.That(CountSpecies(run.Cells, SpeciesIds.Herbivore), Is.EqualTo(2));
            var restartSpawnIndex = FindSpeciesIndex(run.Cells, SpeciesIds.Herbivore, skipFirst: true);
            Assert.That(manager.Restart(), Is.True);
            Assert.That(
                FindSpeciesIndex(run.Cells, SpeciesIds.Herbivore, skipFirst: true),
                Is.EqualTo(restartSpawnIndex));
        }

        [Test]
        public void BoundaryPopulationPlacementIsSeededAndCapacityCheckedAtomically()
        {
            var cells = new Grid<SpeciesCell>(4, 1, (x, _) => x == 0
                ? new SpeciesCell(SpeciesIds.Herbivore, health: 10, energy: 24)
                : x == 1 ? SpeciesCell.Grass(10f) : SpeciesCell.Empty);
            var rules = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];

            Assert.That(SpeciesSimulation.TryAddBoundaryPopulation(
                cells,
                SpeciesIds.Herbivore,
                rules,
                amount: 1,
                maxPopulation: 4,
                seed: 871,
                out var first), Is.True);
            Assert.That(SpeciesSimulation.TryAddBoundaryPopulation(
                cells,
                SpeciesIds.Herbivore,
                rules,
                amount: 1,
                maxPopulation: 4,
                seed: 871,
                out var second), Is.True);
            Assert.That(FindSpeciesIndex(first, SpeciesIds.Herbivore, skipFirst: true),
                Is.EqualTo(FindSpeciesIndex(second, SpeciesIds.Herbivore, skipFirst: true)));
            Assert.That(CountSpecies(cells, SpeciesIds.Herbivore), Is.EqualTo(1));
            Assert.That(SpeciesSimulation.CanAddBoundaryPopulation(cells, amount: 1, maxPopulation: 2), Is.False);
            Assert.That(SpeciesSimulation.TryAddBoundaryPopulation(
                cells,
                SpeciesIds.Herbivore,
                rules,
                amount: 2,
                maxPopulation: 3,
                seed: 871,
                out var rejected), Is.False);
            Assert.That(rejected, Is.Null);
        }

        [Test]
        public void ContinuousRunPublishesVersionedPhaseWindowsAndUpgradeTimeline()
        {
            var data = new CellularSimData(
                width: 2,
                height: 1,
                startingProbabilities: new Dictionary<SpeciesId, float>(),
                speciesRules: SpeciesRuleDefaults.Create(),
                runDurationSeconds: 0.4f,
                stepInterval: 0.1f).WithRunTicks(4, 0.1f);
            var run = new SimulationRunState(
                CreateContinuityFixture(),
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: data.RunDurationSeconds);
            run.ConfigureContinuousPhases(2);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, data));
            var upgrade = new SpeciesUpgradeSnapshot(
                "phase-window-upgrade",
                "Phase Window Upgrade",
                "Phase window test",
                SpeciesIds.Herbivore,
                0,
                new[]
                {
                    new SpeciesUpgradeModifier(SpeciesAttributeIds.MovementSpeed, 0.5f),
                });
            var nextRules = new Dictionary<SpeciesId, SpeciesRules>(data.SpeciesRules)
            {
                [SpeciesIds.Herbivore] = upgrade.Apply(data.SpeciesRules[SpeciesIds.Herbivore]),
            };

            Assert.That(manager.Start(), Is.True);
            AdvanceTicks(manager, 2);
            Assert.That(run.PhaseResults, Has.Count.EqualTo(1));
            Assert.That(run.PhaseResults[0].PhaseIndex, Is.EqualTo(1));
            Assert.That(run.PhaseResults[0].WindowStartTickExclusive, Is.EqualTo(0));
            Assert.That(run.PhaseResults[0].WindowEndTickInclusive, Is.EqualTo(2));

            Assert.That(
                manager.ContinueWithBoundaryState(nextRules, SpeciesExperimentalOptions.None, new[] { upgrade }),
                Is.True);
            AdvanceTicks(manager, 2);

            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(run.PhaseResults, Has.Count.EqualTo(2));
            Assert.That(run.PhaseResults[1].WindowStartTickExclusive, Is.EqualTo(2));
            Assert.That(run.PhaseResults[1].WindowEndTickInclusive, Is.EqualTo(4));
            Assert.That(run.PhaseResults[1].EffectiveUpgradeLoadout, Has.Count.EqualTo(1));
            Assert.That(run.UpgradeAcquisitionTimeline, Has.Count.EqualTo(1));
            Assert.That(run.UpgradeAcquisitionTimeline[0].EffectiveTick, Is.EqualTo(2));
            Assert.That(run.UpgradeAcquisitionTimeline[0].PhaseIndex, Is.EqualTo(1));
        }

        [Test]
        public void CheckpointRoundTripPreservesBoundaryStateAndForkIsolation()
        {
            var run = new SimulationRunState(
                CreateContinuityFixture(),
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: 2f,
                targetTicks: 20);
            run.ConfigureContinuousPhases(10);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, SpeciesRuleDefaults.Create(), 0.1f));
            Assert.That(manager.Start(), Is.True);
            AdvanceTicks(manager, 10);

            var checkpoint = run.CreateCheckpoint();
            var restored = checkpoint.Restore();
            Assert.That(restored.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
            Assert.That(restored.Tick, Is.EqualTo(run.Tick));
            Assert.That(restored.PhaseIndex, Is.EqualTo(run.PhaseIndex));
            Assert.That(restored.PhaseStartTick, Is.EqualTo(run.PhaseStartTick));
            Assert.That(restored.PhaseEndTick, Is.EqualTo(run.PhaseEndTick));
            Assert.That(restored.PopulationHistory, Has.Count.EqualTo(run.PopulationHistory.Count));
            AssertGridEqual(run.Cells, restored.Cells);

            var occupied = run.Cells.Topology.PlayableCoordinates.First(point => run.Cells.GetCell(point.x, point.y).IsOccupied);
            restored.Cells.SetCell(occupied.x, occupied.y, SpeciesCell.Empty);
            Assert.That(run.Cells.GetCell(occupied.x, occupied.y).IsOccupied, Is.True);
        }

        [Test]
        public void CheckpointRunnerResumesWithTheSameTrajectory()
        {
            var data = new CellularSimData(
                width: 2,
                height: 1,
                startingProbabilities: new Dictionary<SpeciesId, float>(),
                speciesRules: SpeciesRuleDefaults.Create(),
                runDurationSeconds: 0.4f,
                stepInterval: 0.1f).WithRunTicks(4, 0.1f);
            var original = new SimulationRunState(
                CreateContinuityFixture(wrapEdges: true),
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: data.RunDurationSeconds);
            original.ConfigureContinuousPhases(2);
            var originalManager = new SimulationManager();
            originalManager.SetRunner(new SpeciesSimulationRunner(original, data));
            Assert.That(originalManager.Start(), Is.True);
            AdvanceTicks(originalManager, 2);
            var checkpoint = originalManager.Run.CreateCheckpoint();

            Assert.That(originalManager.ContinueWithoutUpgrade(), Is.True);
            AdvanceTicks(originalManager, 2);

            var resumedManager = new SimulationManager();
            resumedManager.SetRunner(SpeciesSimulationRunner.RestoreCheckpoint(checkpoint, data));
            Assert.That(resumedManager.ContinueWithoutUpgrade(), Is.True);
            AdvanceTicks(resumedManager, 2);

            Assert.That(resumedManager.Run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            AssertGridEqual(original.Cells, resumedManager.Run.Cells);
            AssertPopulationHistoryEqual(original, resumedManager.Run);
        }

        [Test]
        public void RestoreCheckpointDefaultsToOpposedRollCombat()
        {
            var parameters = typeof(SpeciesSimulationRunner)
                .GetMethod(nameof(SpeciesSimulationRunner.RestoreCheckpoint))
                .GetParameters();

            Assert.That(parameters[2].DefaultValue,
                Is.EqualTo(SpeciesCombatResolutionMode.OpposedRoll));
        }

        [Test]
        public void ContinuousRestartFromDecisionBoundaryRestoresInitialState()
        {
            var initialCells = CreateContinuityFixture();
            var run = new SimulationRunState(
                initialCells,
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: 2f);
            run.ConfigureContinuousPhases(10);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, SpeciesRuleDefaults.Create(), 0.1f));

            Assert.That(manager.Start(), Is.True);
            AdvanceTicks(manager, 10);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));

            Assert.That(manager.Restart(), Is.True);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(run.Tick, Is.EqualTo(0));
            Assert.That(run.ElapsedSeconds, Is.EqualTo(0f));
            Assert.That(run.PhaseIndex, Is.EqualTo(1));
            Assert.That(run.PhaseStartTick, Is.EqualTo(0));
            Assert.That(run.PhaseEndTick, Is.EqualTo(0));
            Assert.That(run.PopulationHistory, Has.Count.EqualTo(1));
            AssertGridEqual(initialCells, run.Cells);
        }

        [Test]
        public void BoardSnapshotCopiesCellsAndSpeciesRoles()
        {
            var grid = new Grid<SpeciesCell>(2, 1, (x, _) => x == 0
                ? SpeciesCell.Grass(3f)
                : new SpeciesCell(SpeciesIds.Herbivore, health: 4, energy: 7));
            var run = new SimulationRunState(
                grid,
                SpeciesIds.Herbivore,
                seed: 17,
                durationSeconds: 1f);

            var snapshot = SimulationBoardSnapshot.Create(
                run,
                SpeciesRuleDefaults.Create(),
                SpeciesIds.Herbivore);

            grid.SetCell(0, 0, SpeciesCell.Empty);

            Assert.That(snapshot.Width, Is.EqualTo(2));
            Assert.That(snapshot.Height, Is.EqualTo(1));
            Assert.That(snapshot.GetCell(0, 0).IsPlantResource, Is.True);
            Assert.That(snapshot.GetTerrainVertexMask(0, 0, TerrainVisualFamily.Grass), Is.EqualTo(255),
                "Vertex coverage must retain the captured grid after the live cells change.");
            Assert.That(
                TerrainTileResolver.IsValidMask(snapshot.GetCell(0, 0).TerrainVariantMask),
                Is.True);
            Assert.That(snapshot.GetCell(1, 0).Health, Is.EqualTo(4));
            Assert.That(
                snapshot.SpeciesRoles[SpeciesIds.Carnivore],
                Is.EqualTo(SpeciesRole.Carnivore));
        }

        [Test]
        public void BoardSnapshotResolvesGrassNeighborsForBareCells()
        {
            var grid = new Grid<SpeciesCell>(3, 3, (_, _) => SpeciesCell.Grass(1f));
            grid.SetCell(1, 1, SpeciesCell.Empty);
            var run = new SimulationRunState(
                grid,
                SpeciesIds.Herbivore,
                seed: 17,
                durationSeconds: 1f);

            var snapshot = SimulationBoardSnapshot.Create(
                run,
                SpeciesRuleDefaults.Create(),
                SpeciesIds.Herbivore);

            var center = snapshot.GetCell(1, 1);
            Assert.That(center.TerrainId, Is.EqualTo(TerrainIds.Bare));
            Assert.That(center.TerrainVariantMask, Is.EqualTo(TerrainTileResolver.FullMask));
        }

        static SimulationManager CreateManager(float durationSeconds = 0.2f)
        {
            var data = new CellularSimData(
                width: 1,
                height: 1,
                startingProbabilities: new Dictionary<SpeciesId, float>(),
                speciesRules: new Dictionary<SpeciesId, SpeciesRules>(),
                runDurationSeconds: durationSeconds,
                stepInterval: 0.1f);
            var run = new SimulationRunState(
                new Grid<SpeciesCell>(1, 1, (_, __) => SpeciesCell.Empty),
                SpeciesIds.Herbivore,
                seed: 42,
                durationSeconds: durationSeconds);
            var manager = new SimulationManager();
            manager.SetRunner(new SpeciesSimulationRunner(run, data));
            return manager;
        }

        static Grid<SpeciesCell> CreateContinuityFixture(bool wrapEdges = false)
        {
            return new Grid<SpeciesCell>(2, 1, (x, _) => x == 0
                ? new SpeciesCell(SpeciesIds.Herbivore, health: 10, energy: 24)
                : SpeciesCell.Grass(10f), wrapEdges);
        }

        static int CountSpecies(Grid<SpeciesCell> cells, SpeciesId species)
        {
            var count = 0;
            for (var y = 0; y < cells.Height; y++)
            {
                for (var x = 0; x < cells.Width; x++)
                {
                    if (cells.GetCell(x, y).IsCreature && cells.GetCell(x, y).SpeciesId == species)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        static int FindSpeciesIndex(Grid<SpeciesCell> cells, SpeciesId species, bool skipFirst = false)
        {
            var foundFirst = false;
            for (var y = 0; y < cells.Height; y++)
            {
                for (var x = 0; x < cells.Width; x++)
                {
                    var cell = cells.GetCell(x, y);
                    if (!cell.IsCreature || cell.SpeciesId != species)
                    {
                        continue;
                    }

                    if (skipFirst && !foundFirst)
                    {
                        foundFirst = true;
                        continue;
                    }

                    return x + y * cells.Width;
                }
            }

            return -1;
        }

        static void AdvanceTicks(SimulationManager manager, int count)
        {
            for (var index = 0; index < count; index++)
            {
                manager.Advance(0.1f);
            }
        }

        static void AssertGridEqual(Grid<SpeciesCell> expected, Grid<SpeciesCell> actual)
        {
            Assert.That(actual.Width, Is.EqualTo(expected.Width));
            Assert.That(actual.Height, Is.EqualTo(expected.Height));
            for (var y = 0; y < expected.Height; y++)
            {
                for (var x = 0; x < expected.Width; x++)
                {
                    var expectedCell = expected.GetCell(x, y);
                    var actualCell = actual.GetCell(x, y);
                    Assert.That(actualCell.IsOccupied, Is.EqualTo(expectedCell.IsOccupied));
                    Assert.That(actualCell.IsCreature, Is.EqualTo(expectedCell.IsCreature));
                    Assert.That(actualCell.IsTerrainResource, Is.EqualTo(expectedCell.IsTerrainResource));
                    Assert.That(actualCell.IsPlantResource, Is.EqualTo(expectedCell.IsPlantResource));
                    Assert.That(actualCell.IsPassable, Is.EqualTo(expectedCell.IsPassable));
                    Assert.That(actualCell.SpeciesId, Is.EqualTo(expectedCell.SpeciesId));
                    Assert.That(actualCell.ResourceSpeciesId, Is.EqualTo(expectedCell.ResourceSpeciesId));
                    Assert.That(actualCell.TerrainId, Is.EqualTo(expectedCell.TerrainId));
                    Assert.That(actualCell.EntityId, Is.EqualTo(expectedCell.EntityId));
                    Assert.That(actualCell.Health, Is.EqualTo(expectedCell.Health));
                    Assert.That(actualCell.Energy, Is.EqualTo(expectedCell.Energy));
                    Assert.That(actualCell.Age, Is.EqualTo(expectedCell.Age));
                    Assert.That(actualCell.FoodEaten, Is.EqualTo(expectedCell.FoodEaten));
                    Assert.That(actualCell.FoodReserve, Is.EqualTo(expectedCell.FoodReserve).Within(0.0001f));
                    Assert.That(actualCell.IsAlpha, Is.EqualTo(expectedCell.IsAlpha));
                    Assert.That(actualCell.TerrainEnergy, Is.EqualTo(expectedCell.TerrainEnergy).Within(0.0001f));
                    Assert.That(actualCell.MovementCost, Is.EqualTo(expectedCell.MovementCost).Within(0.0001f));
                    Assert.That(actualCell.BehaviorState, Is.EqualTo(expectedCell.BehaviorState));
                    Assert.That(actualCell.BehaviorStateTicks, Is.EqualTo(expectedCell.BehaviorStateTicks));
                    Assert.That(
                        actualCell.AttackCooldownTicksRemaining,
                        Is.EqualTo(expectedCell.AttackCooldownTicksRemaining));
                }
            }
        }

        static void AssertPopulationHistoryEqual(SimulationRunState expected, SimulationRunState actual)
        {
            Assert.That(actual.PopulationHistory, Has.Count.EqualTo(expected.PopulationHistory.Count));
            for (var index = 0; index < expected.PopulationHistory.Count; index++)
            {
                var expectedSnapshot = expected.PopulationHistory[index];
                var actualSnapshot = actual.PopulationHistory[index];
                Assert.That(actualSnapshot.Tick, Is.EqualTo(expectedSnapshot.Tick));
                Assert.That(actualSnapshot.Empty, Is.EqualTo(expectedSnapshot.Empty));
                foreach (var entry in expectedSnapshot.Counts)
                {
                    Assert.That(actualSnapshot.GetCount(entry.Key), Is.EqualTo(entry.Value));
                }
            }
        }
    }
}
