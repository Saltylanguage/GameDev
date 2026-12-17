using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace SaltyGame.PlayModeTests
{
    [Category("Graphics")]
    public sealed class SpeciesPresentationPlayModeTests
    {
        ProfilePlayerPrefsBackup journeyProfileSave;

        [Test]
        public void QuickEscapeHasAPlayerFacingMutationDescription()
        {
            var describe = typeof(SpeciesSimulationPreview).GetMethod(
                "GetHerbivoreMutationDescription", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(describe, Is.Not.Null);
            Assert.That(describe.Invoke(null, new object[] { SpeciesUpgradeCatalog.QuickEscapeId }),
                Is.EqualTo("Move 0.5 faster while Threatened; ordinary movement stays the same."));
        }

        [Test]
        public void JourneyOutcomeAggregatesPhaseEvidenceAndLeadingCause()
        {
            var shellType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("SaltyGame.VM_SimulationShell"))
                .FirstOrDefault(type => type != null);
            Assert.That(shellType, Is.Not.Null);
            var summarize = shellType.GetMethod("BuildObservedOutcomeSummary",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(summarize, Is.Not.Null);
            var metrics = new SpeciesSimulationMetrics();
            var rabbit = new SpeciesId("rabbit");
            var record = typeof(SpeciesSimulationMetrics).GetMethod("Record",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var recordArgs = record.GetParameters().Select(parameter => parameter.DefaultValue).ToArray();
            recordArgs[0] = rabbit;
            recordArgs[1] = 3;
            record.Invoke(metrics, recordArgs);
            var recordDeath = typeof(SpeciesSimulationMetrics).GetMethod("RecordDeath",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var rabbitCell = new SpeciesCell(rabbit);
            recordDeath.Invoke(metrics, new object[] { rabbitCell, 0, 0, SpeciesDeathCause.Combat, 0, false, default(SpeciesCell) });
            recordDeath.Invoke(metrics, new object[] { rabbitCell, 0, 0, SpeciesDeathCause.Combat, 0, false, default(SpeciesCell) });
            recordDeath.Invoke(metrics, new object[] { rabbitCell, 0, 0, SpeciesDeathCause.Starvation, 0, false, default(SpeciesCell) });
            typeof(SpeciesSimulationMetrics).GetMethod("RecordHerbivoreEncounter",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(metrics, new object[] { rabbit });
            typeof(SpeciesSimulationMetrics).GetMethod("RecordHerbivorePreyed",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(metrics, new object[] { rabbit });

            var windows = new ISpeciesSimulationMetricsView[] { metrics };
            var summary = (string)summarize.Invoke(null, new object[] { windows, rabbit });
            Assert.That(summary, Does.Contain("RABBIT births: 3 · deaths: 3"));
            Assert.That(summary, Does.Contain("Predator attacks: 1 · killed by predators: 1"));
            Assert.That(summary, Does.Contain("Losses: 2 combat, 1 starvation.").And.Contain("Leading loss: combat."));

            var nextPhase = new SpeciesSimulationMetrics();
            recordDeath.Invoke(nextPhase, new object[] { rabbitCell, 0, 0, SpeciesDeathCause.Starvation, 0, false, default(SpeciesCell) });
            windows = new ISpeciesSimulationMetricsView[] { metrics, nextPhase };
            summary = (string)summarize.Invoke(null, new object[] { windows, rabbit });
            Assert.That(summary, Does.Contain("RABBIT births: 3 · deaths: 4"));
            Assert.That(summary, Does.Contain("Leading loss: mixed causes."));

            for (var i = 0; i < 3; i++)
                recordDeath.Invoke(nextPhase, new object[] { rabbitCell, 0, 0, SpeciesDeathCause.Dehydration, 0, false, default(SpeciesCell) });
            recordDeath.Invoke(nextPhase, new object[] { rabbitCell, 0, 0, SpeciesDeathCause.Crowding, 0, false, default(SpeciesCell) });
            recordDeath.Invoke(nextPhase, new object[] { rabbitCell, 0, 0, SpeciesDeathCause.PopulationLimit, 0, false, default(SpeciesCell) });
            summary = (string)summarize.Invoke(null, new object[] { windows, rabbit });
            Assert.That(summary, Does.Contain("Losses: 2 combat, 2 starvation, 3 dehydration, 1 crowding, 1 population limit.")
                .And.Contain("Leading loss: dehydration."));

            recordArgs[1] = 0;
            recordArgs[16] = 1;
            record.Invoke(nextPhase, recordArgs);
            summary = (string)summarize.Invoke(null, new object[] { windows, rabbit });
            Assert.That(summary, Does.Contain("Cause detail unavailable."));
            Assert.That(summary, Does.Not.Contain("Leading loss:"));
        }

        [Test]
        public void SensedDangerFieldUpdatesShareOneTenSecondCooldown()
        {
            var owner = new GameObject("Danger update timing test");
            try
            {
                const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
                var shellType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("SaltyGame.VM_SimulationShell"))
                    .First(type => type != null);
                var shell = owner.AddComponent(shellType);
                var capture = shellType.GetMethod("CaptureFieldUpdates", instance);
                var updates = (IList)shellType.GetProperty("RecentFieldUpdates").GetValue(shell);
                var rabbit = new SpeciesId("rabbit");
                var run = new SimulationRunState(new Grid<SpeciesCell>(2, 2), rabbit, 17, 1f);
                var transitions = (List<SpeciesBehaviorTransition>)typeof(SpeciesSimulationMetrics)
                    .GetField("behaviorTransitions", instance).GetValue(run.Metrics);
                var transition = typeof(SpeciesBehaviorTransition).GetConstructors(instance).Single();
                void AddThreat(SpeciesId species, int tick, long id)
                {
                    transitions.Add((SpeciesBehaviorTransition)transition.Invoke(new object[]
                    {
                        species, id, 0, 0, 0, tick, SpeciesBehaviorState.Wandering, SpeciesBehaviorState.Threatened,
                    }));
                }

                AddThreat(rabbit, 1, 10);
                AddThreat(rabbit, 1, 11);
                AddThreat(new SpeciesId("fox"), 1, 12);
                capture.Invoke(shell, new object[] { run, 0, 10d });
                Assert.That(updates.Count, Is.EqualTo(1));
                Assert.That(updates[0].GetType().GetProperty("Message").GetValue(updates[0]), Is.EqualTo("RABBIT sensed danger."));
                AddThreat(rabbit, 2, 13);
                capture.Invoke(shell, new object[] { run, 1, 19.99d });
                Assert.That(updates.Count, Is.EqualTo(1));
                capture.Invoke(shell, new object[] { run, 1, 20d });
                Assert.That(updates.Count, Is.EqualTo(2));

                shellType.GetMethod("ResetRunActivity", instance).Invoke(shell, null);
                capture.Invoke(shell, new object[] { run, 1, 21d });
                Assert.That(updates.Count, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [TestCase("rabbit", "Death", "RABBIT was killed by FOX.", "Hit", "Attack stopped", "Dodged")]
        [TestCase("fox", "Successful hunt", "FOX caught RABBIT.", "Attack landed", "Attack blocked", "Attack dodged")]
        [TestCase("deer", null, null, null, null, null)]
        public void FieldUpdatesFrameCombatForThePlayedSpecies(string player, string outcome, string outcomeMessage,
            string hit, string blocked, string dodged)
        {
            var owner = new GameObject("Field Updates perspective test");
            try
            {
                const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
                var shellType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("SaltyGame.VM_SimulationShell"))
                    .First(type => type != null);
                var shell = owner.AddComponent(shellType);
                var run = new SimulationRunState(new Grid<SpeciesCell>(2, 2), new SpeciesId(player), 17, 1f);
                var rabbit = new SpeciesCell(new SpeciesId("rabbit"));
                var fox = new SpeciesCell(new SpeciesId("fox"));
                var metrics = run.Metrics;
                var metricsType = metrics.GetType();
                var clock = metricsType.GetField("currentTick", instance);
                var action = metricsType.GetMethod("RecordActionCue", instance);
                var combat = new[] { SimulationActionKind.Hit, SimulationActionKind.StoppedAttack, SimulationActionKind.AvoidedAttack };
                for (var index = 0; index < combat.Length; index++)
                {
                    clock.SetValue(metrics, index + 1);
                    action.Invoke(metrics, new object[] { combat[index], 1, 0, rabbit, fox });
                }
                clock.SetValue(metrics, 4);
                metricsType.GetMethod("RecordDeath", instance).Invoke(metrics, new object[]
                {
                    rabbit, 1, 0, SpeciesDeathCause.Combat, 0, false, fox,
                });
                shellType.GetMethod("CaptureFieldUpdates", instance).Invoke(shell, new object[] { run, 0, 1d });
                var updates = ((IList)shellType.GetProperty("RecentFieldUpdates").GetValue(shell)).Cast<object>().ToArray();
                if (outcome == null)
                {
                    Assert.That(updates, Is.Empty);
                    return;
                }

                Assert.That(updates.Select(item => Read(item, "Title")), Is.EqualTo(new[] { outcome, dodged, blocked, hit }));
                Assert.That(Read(updates[0], "Message"), Is.EqualTo(outcomeMessage));
                Assert.That(Read(updates[0], "IsPlayerLoss"), Is.EqualTo(player == "rabbit"));
                Assert.That(updates[0].GetType().GetProperty("Target", instance).GetValue(updates[0]).ToString(), Is.EqualTo("Carcass"));
                var sounds = updates.Select(item => item.GetType().GetProperty("Sound", instance).GetValue(item)?.ToString());
                Assert.That(sounds, Is.EqualTo(new[] { player == "rabbit" ? "Loss" : "HuntSucceeded", "Escape", "Block", "Hit" }));
                Assert.That(updates[1].GetType().GetProperty("EntityId", instance).GetValue(updates[1]),
                    Is.EqualTo(player == "rabbit" ? rabbit.EntityId : fox.EntityId));

                object Read(object item, string property) => item.GetType().GetProperty(property).GetValue(item);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void SecondWindBurrowBadgeClearsOnTheNewBoardWhileItsFieldUpdateSurvives()
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var owner = new GameObject("Second Wind shelter and board transition test");
            try
            {
                var shellType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("SaltyGame.VM_SimulationShell")).First(type => type != null);
                var boardType = shellType.Assembly.GetType("SaltyGame.VM_SimulationBoard");
                var shell = owner.AddComponent(shellType);
                var board = owner.AddComponent(boardType);
                var capture = shellType.GetMethod("CaptureFieldUpdates", instance);
                var updateIcons = boardType.GetMethod("UpdateEventIcons", instance);
                var icons = boardType.GetProperty("EventIcons", instance);
                var updates = (IList)shellType.GetProperty("RecentFieldUpdates").GetValue(shell);

                var rabbit = new SpeciesId("rabbit");
                var fox = new SpeciesId("fox");
                var empty = new GridPattern(Array.Empty<Vector2Int>());
                var right = new GridPattern(new[] { Vector2Int.right });
                var rules = new Dictionary<SpeciesId, SpeciesRules>
                {
                    [fox] = new SpeciesRules(0f, empty, right, 1, empty, 0, right, rabbit, empty, 0,
                        reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Carnivore,
                        awareness: new SpeciesAwarenessRules(visionRange: 2), forageBelowEnergy: 5),
                    [rabbit] = new SpeciesRules(0f, empty, empty, 0, empty, 0, empty, null, empty, 0,
                        reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Herbivore, maximumEnergy: 20),
                };
                var cells = new Grid<SpeciesCell>(8, 7);
                var burrowOwner = new SpeciesCell(rabbit, health: 2, energy: 41);
                cells.SetCell(4, 3, burrowOwner);
                var data = new CellularSimData(8, 7, new Dictionary<SpeciesId, float> { [rabbit] = 0f, [fox] = 0f },
                    rules, 10f, 0.1f, startingPopulations: new Dictionary<SpeciesId, int> { [rabbit] = 1, [fox] = 0 },
                    topology: cells.Topology);
                var run = new SimulationRunState(cells, rabbit, 75, 10f, enableCreatureProgression: true);
                run.ConfigureContinuousPhases(9);
                Assert.That(run.TryEquipSecondWind(4), Is.True);
                var upgrades = SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(rabbit,
                    Array.Empty<SpeciesUpgradeSnapshot>(), id => id == SpeciesUpgradeCatalog.BurrowingId);
                var runner = new SpeciesSimulationRunner(run, data, upgradeLoadout: upgrades);

                Assert.That(runner.AdvanceOneTick(), Is.True); // The owner digs at four, three.
                var pursuer = new SpeciesCell(fox, energy: 1);
                run.Cells.SetCell(2, 3, pursuer);
                while (run.Tick < 8) Assert.That(runner.AdvanceOneTick(), Is.True);
                run.Cells.SetCell(2, 3, SpeciesCell.Empty);
                run.Cells.SetCell(3, 3, pursuer);
                Assert.That(runner.AdvanceOneTick(), Is.True);
                var refund = run.SecondWindRefunds.Single();
                Assert.That(refund.EscapeKind, Is.EqualTo(SecondWindEscapeKind.Burrow));
                Assert.That(refund.EnergyGained, Is.EqualTo(3));

                capture.Invoke(shell, new object[] { run, 0, 1d });
                var entry = updates.Cast<object>().Single(item => (string)Read(item, "Kind") == "SecondWind");
                Assert.That((string)Read(entry, "Message"), Does.Contain("+3 energy").And.Contain("burrow"));
                var pin = ProjectIcons().Single(item => Read(item, "Icon").ToString() == "SecondWind");
                Assert.That(Read(pin, "X"), Is.EqualTo(4));
                Assert.That(Read(pin, "Y"), Is.EqualTo(3));
                Assert.That(Read(pin, "EnergyGained"), Is.EqualTo(3));

                Assert.That(runner.TryStartNextSimulationNode(2, out var error), Is.True, error);
                Assert.That(run.ContinueWithoutUpgrade(), Is.True);
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(ProjectIcons().Any(item => Read(item, "Icon").ToString() == "SecondWind"), Is.False);
                var record = typeof(SpeciesSimulationMetrics).GetMethod("RecordActionCue", instance);
                for (var index = 0; index < 28; index++)
                    record.Invoke(run.Metrics, new object[] { SimulationActionKind.AteWhileStarving, 1, 1, burrowOwner, default(SpeciesCell) });
                capture.Invoke(shell, new object[] { run, refund.Tick, 2d });
                Assert.That(updates.Count, Is.EqualTo(24));
                Assert.That(updates, Does.Contain(entry));
                Assert.That(updates.Cast<object>().Count(item => (string)Read(item, "Kind") == "SecondWind"), Is.EqualTo(1));
                shellType.GetMethod("ResetRunActivity", instance).Invoke(shell, null);
                Assert.That(updates, Is.Empty);

                IEnumerable<object> ProjectIcons()
                {
                    var mapStart = (int)entry.GetType().GetMethod("GetMapStartTick", BindingFlags.Static | BindingFlags.NonPublic)
                        .Invoke(null, new object[] { run });
                    boardType.GetField("lastMapStartTick", instance).SetValue(board, mapStart);
                    boardType.GetField("snapshot", instance).SetValue(board, SimulationBoardSnapshot.Create(run, rules, rabbit));
                    updateIcons.Invoke(board, new object[] { run });
                    return ((IEnumerable)icons.GetValue(board)).Cast<object>();
                }

                object Read(object item, string property) => item.GetType().GetProperty(property).GetValue(item);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void RunFeedbackGroupsSkippedTicksAndPrioritizesRecordedRabbitLosses()
        {
            var owner = new GameObject("Run feedback test");
            try
            {
                var viewModelType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("SaltyGame.VM_SimulationShell"))
                    .FirstOrDefault(type => type != null);
                Assert.That(viewModelType, Is.Not.Null);
                var viewModel = owner.AddComponent(viewModelType);
                var rabbit = new SpeciesId("rabbit");
                var fox = new SpeciesId("fox");
                var run = new SimulationRunState(new Grid<SpeciesCell>(2, 2), rabbit, 17, 1f);
                typeof(SimulationRunState).GetProperty("Tick")?.GetSetMethod(true)?.Invoke(run, new object[] { 3 });
                var births = (List<SpeciesBirthEvent>)typeof(SpeciesSimulationMetrics)
                    .GetField("birthEvents", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(run.Metrics);
                var deaths = (List<SpeciesDeathEvent>)typeof(SpeciesSimulationMetrics)
                    .GetField("deathEvents", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(run.Metrics);
                var birthConstructor = typeof(SpeciesBirthEvent).GetConstructors(
                    BindingFlags.Instance | BindingFlags.NonPublic).Single();
                var deathConstructor = typeof(SpeciesDeathEvent).GetConstructors(
                    BindingFlags.Instance | BindingFlags.NonPublic).Single();
                births.Add((SpeciesBirthEvent)birthConstructor.Invoke(new object[]
                    { rabbit, 1L, 0, 0, 0, 1, 2L, 1, 0, 1 }));
                births.Add((SpeciesBirthEvent)birthConstructor.Invoke(new object[]
                    { fox, 3L, 0, 0, 0, 1, 4L, 1, 0, 2 }));
                births.Add((SpeciesBirthEvent)birthConstructor.Invoke(new object[]
                    { rabbit, 5L, 0, 0, 0, 1, 6L, 1, 0, 3 }));
                deaths.Add((SpeciesDeathEvent)deathConstructor.Invoke(new object[]
                    { rabbit, 7L, 2, 0, 0, 2, SpeciesDeathCause.Combat, true, default(SpeciesCell) }));
                deaths.Add((SpeciesDeathEvent)deathConstructor.Invoke(new object[]
                    { rabbit, 8L, 2, 0, 0, 3, SpeciesDeathCause.Starvation, true, default(SpeciesCell) }));

                var present = viewModelType.GetMethod(
                    "PresentRunActivity", BindingFlags.Instance | BindingFlags.NonPublic);
                var reset = viewModelType.GetMethod(
                    "ResetRunActivity", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(present, Is.Not.Null);
                Assert.That(reset, Is.Not.Null);
                Assert.That(present.Invoke(viewModel, new object[] { run, 0, true }), Is.False);
                Assert.That(viewModelType.GetProperty("EventReactionTitleText")?.GetValue(viewModel), Is.EqualTo("RABBITS LOST"));
                Assert.That(viewModelType.GetProperty("EventReactionMessageText")?.GetValue(viewModel),
                    Is.EqualTo("Recent Rabbit losses: 1 in combat, 1 starved, 0 other. Also 2 Rabbit and 1 Fox births."));
                viewModelType.GetField("eventReactionRemainingSeconds",
                    BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(viewModel, 1f);
                viewModelType.GetMethod("PresentBirthReaction",
                    BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(viewModel, new object[] { 1, false });
                Assert.That(viewModelType.GetProperty("EventReactionTitleText")?.GetValue(viewModel),
                    Is.EqualTo("RABBITS LOST"), "A routine birth must not replace a live loss warning.");
                Assert.That(present.Invoke(viewModel, new object[] { run, 3, false }), Is.False);
                reset.Invoke(viewModel, null);
                Assert.That(viewModelType.GetProperty("EventReactionVisibility")?.GetValue(viewModel)?.ToString(),
                    Is.EqualTo("Collapsed"));
                var history = (List<SpeciesPopulationSnapshot>)typeof(SimulationRunState)
                    .GetField("populationHistory", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(run);
                history.Add(new SpeciesPopulationSnapshot(3, new Dictionary<SpeciesId, int>(), 4));
                Assert.That(present.Invoke(viewModel, new object[] { run, 2, false }), Is.False);
                Assert.That(viewModelType.GetProperty("EventReactionTitleText")?.GetValue(viewModel),
                    Is.EqualTo("RABBITS GONE"));
                Assert.That(viewModelType.GetProperty("EventReactionMessageText")?.GetValue(viewModel),
                    Is.EqualTo("Recent Rabbit losses: 0 in combat, 1 starved, 0 other. Also 1 Rabbit and 0 Fox births."));

                reset.Invoke(viewModel, null);
                deaths.Clear();
                Assert.That(present.Invoke(viewModel, new object[] { run, 0, false }), Is.True);
                Assert.That(viewModelType.GetProperty("EventReactionTitleText")?.GetValue(viewModel),
                    Is.EqualTo("NEW ARRIVALS"));
                Assert.That(viewModelType.GetProperty("EventReactionMessageText")?.GetValue(viewModel),
                    Is.EqualTo("Recent births: 2 Rabbit and 1 Fox."));
                births.Add((SpeciesBirthEvent)birthConstructor.Invoke(new object[]
                    { rabbit, 9L, 0, 0, 0, 1, 10L, 1, 0, 4 }));
                typeof(SimulationRunState).GetProperty("Tick")?.GetSetMethod(true)?.Invoke(run, new object[] { 4 });
                Assert.That(present.Invoke(viewModel, new object[] { run, 3, false }), Is.False);
                viewModelType.GetField("eventReactionRemainingSeconds",
                    BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(viewModel, 1f);
                typeof(SimulationRunState).GetProperty("Tick")?.GetSetMethod(true)?.Invoke(run, new object[] { 5 });
                Assert.That(present.Invoke(viewModel, new object[] { run, 4, false }), Is.True);
                Assert.That(viewModelType.GetProperty("EventReactionMessageText")?.GetValue(viewModel),
                    Is.EqualTo("Recent births: 1 Rabbit and 0 Fox."));

                var deer = new SpeciesId("deer");
                births.Add((SpeciesBirthEvent)birthConstructor.Invoke(new object[]
                    { deer, 11L, 0, 0, 0, 1, 12L, 1, 0, 6 }));
                deaths.Add((SpeciesDeathEvent)deathConstructor.Invoke(new object[]
                    { fox, 13L, 2, 0, 0, 6, SpeciesDeathCause.Combat, true, default(SpeciesCell) }));
                typeof(SimulationRunState).GetProperty("Tick")?.GetSetMethod(true)?.Invoke(run, new object[] { 6 });
                present.Invoke(viewModel, new object[] { run, 5, false });
                var recent = (IList)viewModelType.GetProperty("RecentFieldUpdates").GetValue(viewModel);
                Assert.That(recent.Cast<object>().Select(item => item.GetType().GetProperty("Title").GetValue(item)),
                    Is.EqualTo(new[] { "New rabbit", "New rabbit", "New rabbit" }));

                var boardType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("SaltyGame.VM_SimulationBoard"))
                    .FirstOrDefault(type => type != null);
                Assert.That(boardType, Is.Not.Null);
                var selectBirthCues = boardType.GetMethod("SelectBirthCues",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(selectBirthCues, Is.Not.Null);
                var denseBirths = new List<SpeciesBirthEvent>();
                for (var index = 0; index < 12; index++)
                {
                    denseBirths.Add((SpeciesBirthEvent)birthConstructor.Invoke(new object[]
                        { fox, (long)index + 10, 0, 0, 0, 1, (long)index + 30, 1, 0, 3 }));
                }
                denseBirths.Add(births[0]);
                var cues = (SpeciesBirthEvent[])selectBirthCues.Invoke(null,
                    new object[] { denseBirths, 0, denseBirths.Count - 1, rabbit });
                Assert.That(cues, Has.Length.EqualTo(8));
                Assert.That(cues[0].Species, Is.EqualTo(rabbit));

                var trackedFox = new SpeciesCell(fox).WithBehaviorState(SpeciesBehaviorState.Hunting);
                var currentCells = new Grid<SpeciesCell>(2, 2);
                currentCells.SetCell(0, 0, trackedFox);
                var transitionConstructor = typeof(SpeciesBehaviorTransition).GetConstructors(
                    BindingFlags.Instance | BindingFlags.NonPublic).Single();
                var transition = (SpeciesBehaviorTransition)transitionConstructor.Invoke(new object[]
                    { fox, trackedFox.EntityId, 0, 0, 0, 3, SpeciesBehaviorState.Wandering, SpeciesBehaviorState.Hunting });
                var isCurrentHuntingFox = boardType.GetMethod("IsCurrentHuntingFox",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(isCurrentHuntingFox, Is.Not.Null);
                Assert.That(isCurrentHuntingFox.Invoke(null, new object[] { currentCells, transition }), Is.True);
                currentCells.SetCell(0, 0, default);
                currentCells.SetCell(1, 0, trackedFox);
                Assert.That(isCurrentHuntingFox.Invoke(null, new object[] { currentCells, transition }), Is.False,
                    "A skipped rendered tick must not place the cue at the Fox's later location.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [UnityTearDown]
        public IEnumerator RestoreJourneyProfileSave()
        {
            if (journeyProfileSave == null)
            {
                yield break;
            }

            foreach (var session in UnityEngine.Object.FindObjectsByType<Helper_ProfileSession>(FindObjectsSortMode.None))
            {
                session.SetPlaytimeTracking(false);
                session.enabled = false;
            }

            journeyProfileSave.Restore();
            journeyProfileSave = null;
        }

        [UnityTest]
        public IEnumerator CellularPrototypeUsesSerializedComposition()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var root = GameObject.Find("Cellular Automata Prototype");
            var camera = GameObject.Find("Prototype Camera");
            Assert.That(root, Is.Not.Null);
            Assert.That(camera, Is.Not.Null);

            Assert.That(root.GetComponent("SaltyGame.CellularAutomataPrototypeRuntime"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.SpeciesSimulationNoesisHost"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.Helper_Simulation"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.SpeciesSimulationPreview"), Is.Not.Null);
            Assert.That(camera.GetComponent<Camera>(), Is.Not.Null);
            Assert.That(camera.GetComponent("NoesisView"), Is.Not.Null);
            var viewModel = camera.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(viewModel, Is.Not.Null);
            Assert.That(camera.GetComponent("SaltyGame.VM_SimulationBoard"), Is.Not.Null);

            var canStart = viewModel.GetType().GetProperty("CanStart");
            Assert.That(canStart, Is.Not.Null);
            var preview = root.GetComponent<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(preview.SelectedScenario.name, Is.EqualTo("ForestEdge"));
            Assert.That(preview.PlayerSpecies.Value, Is.EqualTo("rabbit"));
            Assert.That(canStart.GetValue(viewModel), Is.False);
        }

        [UnityTest]
        public IEnumerator DesktopJourneyLaunchShowsMapBeforeFirstSimulation()
        {
            journeyProfileSave = ProfilePlayerPrefsBackup.Capture();
            var profileSession = UnityEngine.Object.FindAnyObjectByType<Helper_ProfileSession>();
            if (profileSession == null)
            {
                profileSession = new GameObject("Journey test profile").AddComponent<Helper_ProfileSession>();
            }

            var profileId = profileSession.CreateProfile("Journey test").ProfileId;

            var transitionObject = new GameObject("Journey launch test transition");
            var transition = transitionObject.AddComponent<Helper_SceneTransition>();
            var startingUpgrade = new SpeciesUpgradeSnapshot(
                "journey-test-starting-block",
                "Starting Block",
                "A frozen launch upgrade for the journey test.",
                new SpeciesId("rabbit"),
                0,
                new[] { new SpeciesUpgradeModifier(SpeciesAttributeIds.BlockAmount, 1f) });
            var launch = new SimulationLaunchRequest(
                profileId, "ForestEdge", "rabbit", 10100,
                orderedUpgradeSnapshots: new[] { startingUpgrade });
            Assert.That(transition.LoadSimulation(launch), Is.True);
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>()?.SpeciesPreview;
            var viewModel = GameObject.Find("Prototype Camera")?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(viewModel, Is.Not.Null);
            Assert.That(preview.JourneyActive, Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Ready));
            Assert.That(viewModel.GetType().GetProperty("JourneyMapVisibility")
                ?.GetValue(viewModel)?.ToString(), Is.EqualTo("Visible"));
            Assert.That(preview.ChooseJourneyNode("forest-edge-start"), Is.True);
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            Assert.That(preview.ChooseJourneyNode("first-cycle"), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(preview.Run.UpgradeLoadout.Any(
                upgrade => upgrade.Id == startingUpgrade.Id), Is.True);
        }

        [UnityTest]
        public IEnumerator DesktopSimulationIconIntroducesTheRabbitJourneyBeforeOpeningTheMap()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var desktopViewModel = GameObject.Find("GalapagOS Desktop Test Camera")
                ?.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var preview = UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>();
            var simulationViewModel = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(
                    FindObjectsSortMode.None)
                .FirstOrDefault(component => component.GetType().FullName == "SaltyGame.VM_SimulationShell");
            Assert.That(desktopViewModel, Is.Not.Null);
            Assert.That(preview, Is.Not.Null);
            Assert.That(simulationViewModel, Is.Not.Null);
            Assert.That(preview.JourneyActive, Is.True);

            var open = desktopViewModel.GetType().GetProperty("OpenDesktopIconCommand")
                ?.GetValue(desktopViewModel);
            Assert.That(open, Is.Not.Null);
            open.GetType().GetMethod("Execute")?.Invoke(open, new object[] { "Simulation" });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(simulationViewModel.GetType().GetProperty("LaunchSelectionVisibility")
                ?.GetValue(simulationViewModel)?.ToString(), Is.EqualTo("Visible"));
            ExecuteShellCommand(simulationViewModel, "ContinueLaunchSelectionCommand");
            Assert.That(preview.FieldDataSession, Is.Null,
                "Opening the map must preserve the existing route until the Field Data test route is explicitly selected.");
            Assert.That(simulationViewModel.GetType().GetProperty("JourneyMapVisibility")
                ?.GetValue(simulationViewModel)?.ToString(), Is.EqualTo("Visible"));
            var back = simulationViewModel.GetType().GetProperty("CloseJourneyMapCommand")
                ?.GetValue(simulationViewModel);
            back?.GetType().GetMethod("Execute")?.Invoke(back, new object[] { null });
            Assert.That(GameObject.Find("GalapagOS Desktop Test Camera")?.GetComponent<Camera>()?.enabled,
                Is.True);
            open.GetType().GetMethod("Execute")?.Invoke(open, new object[] { "Simulation" });
            ExecuteShellCommand(simulationViewModel, "ContinueLaunchSelectionCommand");
            Assert.That(simulationViewModel.GetType().GetProperty("JourneyMapVisibility")
                ?.GetValue(simulationViewModel)?.ToString(), Is.EqualTo("Visible"));
            Assert.That(preview.ChooseJourneyNode("forest-edge-start"), Is.True);
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            Assert.That(preview.ChooseJourneyNode("first-cycle"), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.FieldDataSession, Is.Null,
                "Selecting a legacy simulation node must continue through the existing route composition.");
        }

        [UnityTest]
        public IEnumerator FieldDataTestRouteOnlyAppearsInDeveloperModeBeforeFirstSimulation()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var shell = GameObject.Find("GalapagOS Desktop Test Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell") as MonoBehaviour;
            Assert.That(shell, Is.Not.Null);
            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            var visibility = shell.GetType().GetProperty("FieldDataTestRouteVisibility");
            Assert.That(visibility?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"));
            shell.GetType().GetProperty("DeveloperMode")?.SetValue(shell, true);
            Assert.That(visibility?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
        }

        [UnityTest]
        public IEnumerator FieldDataTestRouteCanBeSelectedFromTheJourneyMapBeforeFirstSimulation()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>();
            var shell = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .FirstOrDefault(component => component.GetType().FullName == "SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(shell, Is.Not.Null);
            Assert.That(preview.HasFieldDataTestJourney, Is.True);
            Assert.That(preview.JourneyMap, Is.Not.Null, "The test route is offered from the existing journey map entry.");
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            // Keep this UI/ordering fixture independent of ecology tuning and random free rewards.
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "36", "20", "10100", "2000", "0", "1800", "0.2", "0", "0", "0", false,
                "300", "10", "0", out var setupError), Is.True, setupError);
            // Exercise an exhaustible research pool; litter rank limits are not yet authored.
            Func<string, bool> research = id => id != SpeciesUpgradeCatalog.LargerMinimumLitterId
                && id != SpeciesUpgradeCatalog.LargerMaximumLitterId;
            typeof(SpeciesSimulationPreview).GetField("mutationResearch", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(preview, research);

            var shellType = shell.GetType();
            var openMap = shellType.GetProperty("OpenJourneyMapCommand")?.GetValue(shell);
            Assert.That(openMap, Is.Not.Null);
            openMap.GetType().GetMethod("Execute")?.Invoke(openMap, new object[] { null });
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            shellType.GetProperty("DeveloperMode")?.SetValue(shell, true);
            Assert.That(shellType.GetProperty("FieldDataTestRouteVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));

            var startRoute = shellType.GetProperty("StartFieldDataTestJourneyCommand")?.GetValue(shell);
            Assert.That(startRoute, Is.Not.Null);
            startRoute.GetType().GetMethod("Execute")?.Invoke(startRoute, new object[] { null });
            var stableRules = preview.GetSpeciesRuleEditValues(new SpeciesId("rabbit"));
            stableRules.MovementEnabled = false;
            stableRules.ReproductionEnabled = false;
            stableRules.Metabolism = "0";
            Assert.That(preview.TryApplySpeciesRuleEditValues(new SpeciesId("rabbit"), stableRules, out setupError), Is.True, setupError);
            Assert.That(preview.ConfiguredFieldDataJourney, Is.Not.Null);
            Assert.That(preview.FieldDataSession, Is.Null, "Selecting the route must not start the simulation.");
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Ready));
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            Assert.That(shellType.GetProperty("FieldDataTestRouteButtonText")?.GetValue(shell), Is.EqualTo("START THIS ROUTE"));
            var routeSummary = shellType.GetProperty("JourneyMapSummary")?.GetValue(shell)?.ToString();
            Assert.That(((Array)shellType.GetProperty("FieldDataRouteNodes")?.GetValue(shell)).Length, Is.EqualTo(7));
            Assert.That(shellType.GetProperty("FieldDataRouteMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            foreach (var node in new[]
            {
                "SIMULATION 1", "SHOP 1", "SIMULATION 2", "SHOP 2",
                "SIMULATION 3", "SHOP 3", "SIMULATION 4",
            })
                Assert.That(routeSummary, Does.Contain(node));
            ExecuteShellCommand(shell, "CloseJourneyMapCommand");
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"));
            Assert.That(preview.FieldDataSession, Is.Null);
            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            startRoute.GetType().GetMethod("Execute")?.Invoke(startRoute, new object[] { null });
            Assert.That(preview.FieldDataSession, Is.Not.Null);
            Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Running));
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.Zero);
            Assert.That(preview.Run.Tick, Is.Zero);
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Running));

            var runningRun = preview.Run;
            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            var mapTick = runningRun.Tick;
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Paused));
            yield return null;
            yield return null;
            Assert.That(preview.Run.Tick, Is.EqualTo(mapTick), "The map must pause a running simulation.");
            ExecuteShellCommand(shell, "CloseJourneyMapCommand");
            Assert.That(preview.Run, Is.SameAs(runningRun));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            preview.PauseSimulation();
            AssertFieldDataMapRoundTrip(shell, preview);
            for (var tick = 0; tick < 100; tick++)
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.FieldDataRoundDecision));
            AssertFieldDataMapRoundTrip(shell, preview);
            yield return null;
            var breakdown = shellType.GetProperty("FieldDataBreakdownText")?.GetValue(shell)?.ToString();
            Assert.That(breakdown, Does.Contain("All populations at settlement"));
            Assert.That(breakdown, Does.Contain("Selected population income"));
            Assert.That(breakdown, Does.Contain($"AVAILABLE {preview.FieldDataSession.Ledger.Balance} FD"));
            Assert.That(breakdown, Does.Contain($"Balance after transactions: {preview.FieldDataSession.Ledger.Balance} FD"));
            Assert.That(shellType.GetProperty("FieldDataMutationCardCaption")?.GetValue(shell), Is.EqualTo("THIS JOURNEY ONLY"));
            Assert.That(shellType.GetProperty("FieldDataPopulationControlsVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Collapsed"), "Population actions wait until the free reward is resolved.");

            ExecuteShellCommand(shell, "PurchaseRewardOption1Command");
            Assert.That(shellType.GetProperty("FieldDataPopulationControlsVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(preview.FieldDataSession.TryAddIncomeModifier(
                new FieldDataIncomeModifierInstance("ui-income-plus", "income-plus-one-per-rabbit",
                    FieldDataIncomeOperation.AddPerRabbit, 1m), out var incomeError, "ui-binding-test"), Is.True, incomeError);
            ExecuteShellCommand(shell, "ContinueJourneyCommand");
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++)
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            ExecuteShellCommand(shell, "PurchaseRewardOption1Command");
            ExecuteShellCommand(shell, "ContinueJourneyCommand");
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++)
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            ExecuteShellCommand(shell, "PurchaseRewardOption1Command");
            var retainedRun = preview.Run;

            for (var round = 4; round <= 6; round++)
            {
                if (preview.FieldDataSession.GetCurrentRoundRewardChoices()?.Resolved == false)
                    ExecuteShellCommand(shell, "PurchaseRewardOption1Command");
                ExecuteShellCommand(shell, "ContinueJourneyCommand");
                preview.PauseSimulation();
                for (var tick = 0; tick < 100; tick++)
                    Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True,
                        $"Round {round}, tick {preview.Run.Tick}, preview {preview.State}, run {preview.Run.Status}, session {preview.FieldDataSession.State}: {preview.FieldDataSession.SettlementError}");
                if (round < 6)
                    Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.FieldDataRoundDecision));
            }

            Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
            yield return null;
            Assert.That(preview.Run, Is.SameAs(retainedRun));
            Assert.That(shellType.GetProperty("FieldDataShopVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"),
                "The node reward is resolved before shop actions become available.");
            var shopWallet = preview.FieldDataSession.Ledger.Balance;
            ExecuteShellCommand(shell, "BuyFieldDataShopOffer1Command");
            ExecuteShellCommand(shell, "StartChosenIncomeReorderCommand");
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.EqualTo(shopWallet));
            Assert.That(preview.FieldDataSession.ChosenReorderDraft, Is.Null);
            ExecuteShellCommand(shell, "PurchaseRewardOption1Command");
            Assert.That(shellType.GetProperty("FieldDataPopulationControlsVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"));
            Assert.That(shellType.GetProperty("FieldDataShopVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"),
                "Resolving the node reward must keep the player at settlement until they return to the map.");
            ExecuteShellCommand(shell, "ContinueJourneyCommand");
            EnterAvailableFieldDataNode(shell, 1);
            Assert.That(shellType.GetProperty("FieldDataShopVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            Assert.That(shellType.GetProperty("FieldDataRewardChoicesVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"));
            var offers = preview.FieldDataSession.GetCurrentShopVisit().Offers;
            for (var offerIndex = 0; offerIndex < offers.Count; offerIndex++)
            {
                var offer = offers[offerIndex];
                Assert.That(shellType.GetProperty("CanRerollFieldDataShopOffer" + (offerIndex + 1))?.GetValue(shell),
                    Is.EqualTo(offer.Locked && !offer.Purchased));
                Assert.That(shellType.GetProperty("FieldDataShopOffer" + (offerIndex + 1) + "Text")?.GetValue(shell)?.ToString(),
                    Does.Contain(offer.Kind == FieldDataShopOfferKind.SpeciesEffect ? "Family owned" : "One-time"));
                Assert.That(shellType.GetProperty("FieldDataShopReroll" + (offerIndex + 1) + "Visibility")?.GetValue(shell)?.ToString(),
                    Is.EqualTo(offer.Kind == FieldDataShopOfferKind.SpeciesEffect ? "Visible" : "Collapsed"));
            }
            var payoutOfferIndex = -1;
            for (var offerIndex = 0; offerIndex < offers.Count; offerIndex++)
                if (offers[offerIndex].Id == "income-multiply-one-point-five") payoutOfferIndex = offerIndex;
            Assert.That(payoutOfferIndex, Is.GreaterThanOrEqualTo(0), "The unowned payout tier should be offered.");
            Assert.That(shellType.GetProperty("FieldDataShopOffer" + (payoutOfferIndex + 1) + "Text")?.GetValue(shell)?.ToString(), Does.Contain("FD"));
            ExecuteShellCommand(shell, "BuyFieldDataShopOffer" + (payoutOfferIndex + 1) + "Command");
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.LessThan(shopWallet));
            var walletAfterPurchase = preview.FieldDataSession.Ledger.Balance;
            ExecuteShellCommand(shell, "StartChosenIncomeReorderCommand");
            Assert.That(shellType.GetProperty("CanConfirmChosenIncomeReorder")?.GetValue(shell), Is.EqualTo(false),
                "An unchanged preview cannot be purchased.");
            var chosenItems = shellType.GetProperty("ChosenIncomeOrderItems")?.GetValue(shell) as System.Collections.IList;
            Assert.That(chosenItems, Is.Not.Null.And.Not.Empty, "The chosen reorder draft should expose each modifier as an editable row.");
            Assert.That(chosenItems.Count, Is.GreaterThanOrEqualTo(2));
            var originalFirst = GetChosenIncomeItemName(chosenItems[0]);
            var originalSecond = GetChosenIncomeItemName(chosenItems[1]);
            var firstRow = chosenItems[0];
            var firstMoveDown = firstRow.GetType().GetProperty("MoveDownCommand")?.GetValue(firstRow);
            Assert.That(firstMoveDown, Is.Not.Null);
            firstMoveDown.GetType().GetMethod("Execute")?.Invoke(firstMoveDown, new object[] { null });
            chosenItems = shellType.GetProperty("ChosenIncomeOrderItems")?.GetValue(shell) as System.Collections.IList;
            Assert.That(GetChosenIncomeItemName(chosenItems[0]), Is.EqualTo(originalSecond));
            Assert.That(GetChosenIncomeItemName(chosenItems[1]), Is.EqualTo(originalFirst));
            ExecuteShellCommand(shell, "CancelChosenIncomeReorderCommand");
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.EqualTo(walletAfterPurchase), "Cancelling an edited preview must not charge the wallet.");
            Assert.That(preview.FieldDataSession.ChosenReorderDraft, Is.Null);
            ExecuteShellCommand(shell, "ContinueWithoutUpgradeCommand");
            Assert.That(shellType.GetProperty("FieldDataPopulationControlsVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Collapsed"), "Completed-node settlement and shops must never offer population controls.");
            ExecuteShellCommand(shell, "ContinueJourneyCommand");
            EnterAvailableFieldDataNode(shell, 2);
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++)
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            ExecuteShellCommand(shell, "CloseJourneyMapCommand");
            Assert.That(preview.FieldDataSession.GlobalRound, Is.EqualTo(7));
            var roundSevenChoices = preview.FieldDataSession.GetCurrentRoundRewardChoices();
            Assert.That(roundSevenChoices.Choices, Is.Not.Empty);
            Assert.That(roundSevenChoices.Choices.All(choice => choice.OrdinaryUpgrade != null
                && choice.OrdinaryUpgrade.Id != SpeciesUpgradeCatalog.StrongerAttackId), Is.True);
            Assert.That(shellType.GetProperty("CanPurchaseRewardOption1")?.GetValue(shell), Is.EqualTo(true));
            var beforeFreeChoice = preview.FieldDataSession.Ledger.Balance;
            ExecuteShellCommand(shell, "PurchaseRewardOption1Command");
            Assert.That(roundSevenChoices.Resolved, Is.True);
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.EqualTo(beforeFreeChoice));
            var populationBefore = preview.Run.PopulationHistory.Last().GetCount(preview.PlayerSpecies);
            ExecuteShellCommand(shell, "RemoveRabbitsCommand");
            Assert.That(preview.Run.PopulationHistory.Last().GetCount(preview.PlayerSpecies), Is.EqualTo(populationBefore - 1));
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.EqualTo(beforeFreeChoice - 10));
            Assert.That(shellType.GetProperty("CanAddRabbits")?.GetValue(shell), Is.EqualTo(true));
            ExecuteShellCommand(shell, "AddRabbitsCommand");
            Assert.That(preview.Run.PopulationHistory.Last().GetCount(preview.PlayerSpecies), Is.EqualTo(populationBefore));
            var accountingSummary = shellType.GetProperty("ExperimentalHerbivoreStatLineSummary")?.GetValue(shell)?.ToString();
            Assert.That(accountingSummary, Does.Contain("ADD: " + preview.Run.GetBoundaryPopulationAdded(preview.PlayerSpecies)));
            Assert.That(accountingSummary, Does.Contain("REM: " + preview.Run.GetBoundaryPopulationRemoved(preview.PlayerSpecies)));
            Assert.That(accountingSummary, Does.Contain("Reconciled: True"));

            // An exhausted reward pool must show Skip, never disabled legacy offers.
            foreach (var reward in SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(preview.PlayerSpecies, null, research))
                while (preview.Progression.TryApplyFieldDataReward(reward)) { }
            ExecuteShellCommand(shell, "ContinueJourneyCommand");
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            ExecuteShellCommand(shell, "CloseJourneyMapCommand");
            var remainingChoices = preview.FieldDataSession.GetCurrentRoundRewardChoices().Choices;
            Assert.That(remainingChoices.Select(choice => choice.OrdinaryUpgrade?.Id ?? choice.Id), Is.Empty);
            for (var slot = 1; slot <= 3; slot++)
            {
                Assert.That(shellType.GetProperty("RewardOption" + slot + "Text").GetValue(shell), Is.Empty);
                Assert.That(shellType.GetProperty("RewardOption" + slot + "Visibility").GetValue(shell).ToString(), Is.EqualTo("Collapsed"));
            }
            Assert.That(shellType.GetProperty("FieldDataStatusText").GetValue(shell).ToString(),
                Does.Contain("No Mutations available").And.Contain("future journey"));
            Assert.That(shellType.GetProperty("CanContinueWithoutUpgrade").GetValue(shell), Is.EqualTo(true));
            ExecuteShellCommand(shell, "ContinueWithoutUpgradeCommand");
            Assert.That(shellType.GetProperty("CanContinueJourney").GetValue(shell), Is.EqualTo(true));

        }

        [UnityTest]
        public IEnumerator FieldDataAuthoredRouteReachesFirstShopAndResetsNode() =>
            ExerciseFieldDataRouteThroughResults(useAuthoredEcology: true);

        [UnityTest]
        public IEnumerator FieldDataTestRouteReachesResultsAndRestartsWithStableRabbits() =>
            ExerciseFieldDataRouteThroughResults(useAuthoredEcology: false);

        IEnumerator ExerciseFieldDataRouteThroughResults(bool useAuthoredEcology)
        {
            const int testSeed = 10100;
            journeyProfileSave = ProfilePlayerPrefsBackup.Capture();
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>();
            var profileSession = UnityEngine.Object.FindAnyObjectByType<Helper_ProfileSession>();
            if (profileSession == null)
                profileSession = new GameObject("Field Data success test profile").AddComponent<Helper_ProfileSession>();
            var shell = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .FirstOrDefault(component => component.GetType().FullName == "SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(profileSession, Is.Not.Null);
            Assert.That(shell, Is.Not.Null);
            profileSession.SetPlaytimeTracking(false);
            profileSession.CreateProfile("Field Data success boundary test");
            profileSession.AddCurrency(113);
            profileSession.UnlockFeature("field-data-success-preserved-feature");
            profileSession.UnlockSpecies(new SpeciesId("fox"));
            profileSession.UnlockGenome(new SpeciesId("fox"));
            var bankedProfileBefore = profileSession.Current;

            typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, false);
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, testSeed);
            if (useAuthoredEcology)
            {
                var authoredScenarioData = ConfigureAuthoredFieldDataScenario(preview);
                Assert.That(preview.StepInterval, Is.EqualTo(authoredScenarioData.StepInterval));
            }
            else
            {
                GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
                Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                    "36", "20", testSeed.ToString(CultureInfo.InvariantCulture), "2000", "0", "1800",
                    "0.2", "0", "0", "0", false, "300", "10", "0", out var setupError), Is.True, setupError);
            }

            var shellType = shell.GetType();
            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            ExecuteShellCommand(shell, "StartFieldDataTestJourneyCommand");
            if (!useAuthoredEcology)
            {
                var rabbit = new SpeciesId("rabbit");
                var stableRules = preview.GetSpeciesRuleEditValues(rabbit);
                stableRules.MovementEnabled = false;
                stableRules.ReproductionEnabled = false;
                stableRules.Metabolism = "0";
                Assert.That(preview.TryApplySpeciesRuleEditValues(rabbit, stableRules, out var rulesError), Is.True, rulesError);
            }
            ExecuteShellCommand(shell, "StartFieldDataTestJourneyCommand");
            Assert.That(preview.Run.Seed, Is.EqualTo(testSeed));
            var retainedRun = preview.Run;
            preview.PauseSimulation();

            const int roundsPerSimulation = FieldDataJourneyDefinition.RoundsPerSimulation;
            Assert.That(preview.FieldDataSession.Definition.RouteSimulationCount, Is.EqualTo(4));
            var totalRounds = roundsPerSimulation * preview.FieldDataSession.Definition.RouteSimulationCount;
            for (var round = 1; round <= totalRounds; round++)
            {
                for (var tick = 0; tick < FieldDataJourneyDefinition.RoundLengthTicks; tick++)
                {
                    if (preview.FieldDataSession.State == FieldDataJourneyFlowState.Failed)
                    {
                        var terminalPopulation = preview.Run.PopulationHistory.Last();
                        var firstRecentSnapshot = Math.Max(0, preview.Run.PopulationHistory.Count - 12);
                        var recentPopulationSummary = string.Join(" | ", preview.Run.PopulationHistory
                            .Skip(firstRecentSnapshot)
                            .Select(snapshot => $"{snapshot.Tick}: plants={snapshot.Plants}, "
                                + $"rabbits={snapshot.GetCount(preview.Run.PlayerSpeciesId)}, "
                                + $"foxes={snapshot.GetCount(new SpeciesId("fox"))}"));
                        var losses = string.Join(" | ", preview.Run.Metrics.DeathEvents
                            .Where(death => death.IsCreature && death.Species == preview.Run.PlayerSpeciesId)
                            .Select(death => $"{death.Tick}: {death.Cause} at {death.X},{death.Y}"));
                        var fixture = useAuthoredEcology ? "Authored ecology" : "Stable Rabbit fixture";
                        Assert.Fail($"{fixture}, seed {testSeed}, failed at tick {preview.Run.Tick} "
                            + $"(run tick {terminalPopulation.Tick}; recent populations: {recentPopulationSummary}; "
                            + $"played-species losses: {losses}; simulation status: {preview.Run.Status}).");
                    }
                    Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True,
                        $"The simulation should advance to route tick {round * FieldDataJourneyDefinition.RoundLengthTicks}.");
                }

                Assert.That(preview.Run.Tick, Is.EqualTo(round * FieldDataJourneyDefinition.RoundLengthTicks));
                AssertFieldDataMapRoundTrip(shell, preview);
                Assert.That(preview.Run, Is.SameAs(retainedRun));
                var settledAwardCount = preview.FieldDataSession.Ledger.Awards.Count;
                var shopBoundary = round < totalRounds && round % roundsPerSimulation == 0;
                var closingRabbits = shopBoundary
                    ? preview.Run.PhaseResults.Last().ClosingPopulation.GetCount(preview.PlayerSpecies) : 0;
                if (shopBoundary)
                    Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                else if (round < totalRounds)
                    Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.RoundDecision));

                if (shopBoundary)
                {
                    var shopVisit = preview.FieldDataSession.GetCurrentShopVisit();
                    Assert.That(shopVisit, Is.Not.Null);
                    Assert.That(preview.FieldDataSession.GetCurrentShopVisit(), Is.SameAs(shopVisit),
                        "Re-entering the same shop must retain its original offer set.");
                    var nodeChoices = preview.FieldDataSession.GetCurrentNodeRewardChoices();
                    Assert.That(nodeChoices, Is.Not.Null);
                    Assert.That(preview.FieldDataSession.GetCurrentNodeRewardChoices(), Is.SameAs(nodeChoices),
                        "Re-entering the node reward decision must retain its original choices.");
                    Assert.That(preview.FieldDataSession.Ledger.Awards.Count, Is.EqualTo(settledAwardCount),
                        "Reading a shop again must not settle another award.");
                }

                if (round < totalRounds)
                {
                    ExecuteShellCommand(shell, "ContinueWithoutUpgradeCommand");
                    ExecuteShellCommand(shell, "ContinueJourneyCommand");
                    if (round % roundsPerSimulation == 0)
                    {
                        var balanceBeforeMap = preview.FieldDataSession.Ledger.Balance;
                        var boundaryTick = preview.Run.Tick;
                        ExecuteShellCommand(shell, "ContinueJourneyCommand");
                        ExecuteShellCommand(shell, "CloseJourneyMapCommand");
                        Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
                        Assert.That(shellType.GetProperty("FieldDataShopVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"));
                        ExecuteShellCommand(shell, "BuyFieldDataShopOffer1Command");
                        yield return null;
                        Assert.That(preview.Run.Tick, Is.EqualTo(boundaryTick));
                        Assert.That(preview.FieldDataSession.Ledger.Balance, Is.EqualTo(balanceBeforeMap));
                        EnterAvailableFieldDataNode(shell, round / roundsPerSimulation * 2 - 1);
                        Assert.That(shellType.GetProperty("FieldDataShopVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
                        AssertFieldDataMapRoundTrip(shell, preview);
                        ExecuteShellCommand(shell, "ContinueJourneyCommand");
                        yield return null;
                        Assert.That(preview.Run.Tick, Is.EqualTo(boundaryTick));
                        Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
                        EnterAvailableFieldDataNode(shell, round / roundsPerSimulation * 2);
                    }
                    var continuedTick = preview.Run.Tick;
                    var awardsAfterContinue = preview.FieldDataSession.Ledger.Awards.Count;
                    ExecuteShellCommand(shell, "ContinueJourneyCommand");
                    Assert.That(preview.Run.Tick, Is.EqualTo(continuedTick),
                        "A repeated Continue click while the simulation is already running must not advance it.");
                    Assert.That(preview.FieldDataSession.Ledger.Awards.Count, Is.EqualTo(awardsAfterContinue),
                        "A repeated Continue click must not duplicate a settled payout.");
                    if (useAuthoredEcology && shopBoundary)
                    {
                        Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Running));
                        Assert.That(preview.Run.PopulationHistory.Last().GetCount(preview.PlayerSpecies),
                            Is.EqualTo(closingRabbits));
                        Assert.That(preview.Run.PopulationHistory.Last().GetCount(new SpeciesId("plant")),
                            Is.EqualTo(preview.PlantStartingPopulation));
                        Assert.That(preview.Run.PopulationHistory.Last().GetCount(new SpeciesId("fox")),
                            Is.EqualTo(preview.CarnivoreStartingPopulation));
                        yield break;
                    }
                    preview.PauseSimulation();
                }
            }

            yield return null;
            Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
            Assert.That(shellType.GetProperty("ResultsMessageText")?.GetValue(shell)?.ToString(),
                Does.Contain("Field Data remains").And.Not.Contain("was discarded"));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(shellType.GetProperty("JourneyResultsVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(shellType.GetProperty("JourneyResultSummaryText")?.GetValue(shell)?.ToString(),
                Does.Contain("RABBIT births:").And.Contain("Losses:"));
            Assert.That(shellType.GetProperty("SelectedUpgradeSummaryText")?.GetValue(shell)?.ToString(),
                Does.Contain("Measured introductory Mutation effects"));
            Assert.That(preview.Run.Tick, Is.EqualTo(totalRounds * FieldDataJourneyDefinition.RoundLengthTicks));
            Assert.That(shellType.GetProperty("FieldDataPopulationControlsVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Collapsed"), "Terminal results must not offer population controls.");
            Assert.That(shellType.GetProperty("PlayNextSimulationText")?.GetValue(shell)?.ToString(),
                Is.EqualTo("RETURN TO MAP"));
            var completedRun = preview.Run;
            var completedAwards = preview.FieldDataSession.Ledger.Awards.Count;
            var successfulWallet = preview.FieldDataSession.Ledger.Balance;
            ExecuteShellCommand(shell, "ContinueJourneyCommand");
            Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded),
                "A stale Continue click on successful results must not reopen or advance the completed journey.");
            Assert.That(preview.Run, Is.SameAs(completedRun));
            Assert.That(preview.FieldDataSession.Ledger.Awards.Count, Is.EqualTo(completedAwards));
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.EqualTo(successfulWallet));
            var permanentCurrencyBeforeRestart = preview.Progression.Currency;
            var successfulSession = preview.FieldDataSession;
            var awardsAtExit = successfulSession.Ledger.Awards.Count;
            ExecuteShellCommand(shell, "PlayNextSimulationCommand");
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            Assert.That(preview.Run, Is.SameAs(completedRun));
            Assert.That(successfulSession.Ledger.Balance, Is.EqualTo(successfulWallet));
            Assert.That(shellType.GetProperty("JourneyNewRunVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            ExecuteShellCommand(shell, "StartNewJourneyCommand");
            Assert.That(successfulSession.Ledger.Balance, Is.Zero);
            Assert.That(successfulSession.Ledger.Awards.Count, Is.EqualTo(awardsAtExit));
            EnterAvailableFieldDataNode(shell, 0);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.Not.SameAs(completedRun));
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.Zero);
            Assert.That(preview.Progression.Currency, Is.EqualTo(permanentCurrencyBeforeRestart));
            AssertBankedProfilePreserved(bankedProfileBefore, profileSession.Current);
        }

        [UnityTest]
        public IEnumerator FieldDataExtinctionForfeitsJourneyWalletAndRestartStartsAtZero()
        {
            const int fixtureSeed = 10100;
            journeyProfileSave = ProfilePlayerPrefsBackup.Capture();
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>();
            var profileSession = UnityEngine.Object.FindAnyObjectByType<Helper_ProfileSession>();
            if (profileSession == null)
                profileSession = new GameObject("Field Data failure test profile").AddComponent<Helper_ProfileSession>();
            var shell = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .FirstOrDefault(component => component.GetType().FullName == "SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(profileSession, Is.Not.Null);
            Assert.That(shell, Is.Not.Null);
            profileSession.SetPlaytimeTracking(false);
            profileSession.CreateProfile("Field Data failure boundary test");
            profileSession.AddCurrency(73);
            profileSession.UnlockFeature("field-data-test-preserved-feature");
            profileSession.UnlockSpecies(new SpeciesId("fox"));
            profileSession.UnlockGenome(new SpeciesId("fox"));
            var bankedProfileBefore = profileSession.Current;
            typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, false);
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, fixtureSeed);
            ConfigureAuthoredFieldDataScenario(preview);

            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            ExecuteShellCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteShellCommand(shell, "StartFieldDataTestJourneyCommand");
            Assert.That(preview.Run.Seed, Is.EqualTo(fixtureSeed), "The failure fixture must run the intended seed.");
            preview.PauseSimulation();
            var session = preview.FieldDataSession;
            var roundLength = session.Definition.RoundLength;
            var routeTickLimit = session.Definition.RouteSimulationCount
                * FieldDataJourneyDefinition.RoundsPerSimulation * roundLength;
            while (session.State != FieldDataJourneyFlowState.Failed && preview.Run.Tick < routeTickLimit)
            {
                if (session.State == FieldDataJourneyFlowState.RoundDecision || session.State == FieldDataJourneyFlowState.Shop)
                {
                    var atShop = session.State == FieldDataJourneyFlowState.Shop;
                    ExecuteShellCommand(shell, "ContinueWithoutUpgradeCommand");
                    ExecuteShellCommand(shell, "ContinueJourneyCommand");
                    if (atShop)
                    {
                        var nextSimulationNode = session.GlobalRound / FieldDataJourneyDefinition.RoundsPerSimulation * 2;
                        EnterAvailableFieldDataNode(shell, nextSimulationNode - 1);
                        ExecuteShellCommand(shell, "ContinueJourneyCommand");
                        EnterAvailableFieldDataNode(shell, nextSimulationNode);
                    }
                    preview.PauseSimulation();
                    Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Running),
                        $"The wallet fixture must resume at tick {preview.Run.Tick} before it can advance.");
                    yield return null;
                }

                if (preview.Run.Tick == roundLength && session.State == FieldDataJourneyFlowState.Running)
                {
                    Assert.That(session.Ledger.Balance, Is.GreaterThan(0));
                    var cells = preview.Run.Cells;
                    var removed = 0;
                    foreach (var position in cells.Topology.PlayableCoordinates)
                    {
                        var cell = cells.GetCell(position.x, position.y);
                        if (!cell.IsCreature || cell.SpeciesId != preview.PlayerSpecies) continue;
                        cells.SetCell(position.x, position.y, cell.WithoutEntity());
                        removed++;
                    }
                    Assert.That(removed, Is.GreaterThan(0));
                }

                var before = preview.Run.Tick;
                var advanced = preview.AdvanceOneTickWhilePaused();
                if (session.State != FieldDataJourneyFlowState.Failed)
                    Assert.That(advanced && preview.Run.Tick > before, Is.True,
                        $"The wallet fixture stopped advancing at tick {before} ({session.State}).");
            }

            var failedSession = preview.FieldDataSession;
            Assert.That(failedSession.State, Is.EqualTo(FieldDataJourneyFlowState.Failed),
                "The injected extinction must fail the journey before the next node clear.");
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(failedSession.FieldDataLostOnFailure, Is.GreaterThan(0));
            yield return null;
            Assert.That(shell.GetType().GetProperty("JourneyResultsVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(shell.GetType().GetProperty("JourneyResultSummaryText")?.GetValue(shell)?.ToString(),
                Does.Contain("RABBIT: 0").And.Contain("Whole Journey").And.Contain("Losses:"));
            Assert.That(shell.GetType().GetProperty("PlayNextSimulationText")?.GetValue(shell)?.ToString(),
                Is.EqualTo("START NEW JOURNEY"));
            Assert.That(failedSession.Ledger.Balance, Is.Zero);
            var failedRound = (failedSession.Run.Tick - 1) / roundLength + 1;
            Assert.That(failedSession.Ledger.Awards.Any(award => award.GlobalRound == failedRound), Is.False,
                "The extinction round must not settle a population payout.");
            var permanentCurrencyBeforeRestart = preview.Progression.Currency;
            var failedRun = preview.Run;
            AssertBankedProfilePreserved(bankedProfileBefore, profileSession.Current);

            ExecuteShellCommand(shell, "PlayNextSimulationCommand");
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running),
                "The results screen's Start New Journey action should close the failed session and start a fresh route.");
            Assert.That(preview.FieldDataSession, Is.Not.SameAs(failedSession));
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.Zero);
            Assert.That(preview.Progression.Currency, Is.EqualTo(permanentCurrencyBeforeRestart));
            Assert.That(preview.Run, Is.Not.SameAs(failedRun));
            AssertBankedProfilePreserved(bankedProfileBefore, profileSession.Current);
        }

        [UnityTest]
        public IEnumerator FieldDataManualAbandonmentUsesEndConfirmationAndPreservesBankedProfileState()
        {
            journeyProfileSave = ProfilePlayerPrefsBackup.Capture();
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>();
            var profileSession = UnityEngine.Object.FindAnyObjectByType<Helper_ProfileSession>();
            if (profileSession == null)
                profileSession = new GameObject("Field Data abandonment test profile").AddComponent<Helper_ProfileSession>();
            var shell = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .FirstOrDefault(component => component.GetType().FullName == "SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(profileSession, Is.Not.Null);
            Assert.That(shell, Is.Not.Null);
            profileSession.SetPlaytimeTracking(false);
            profileSession.CreateProfile("Field Data abandonment boundary test");
            profileSession.AddCurrency(91);
            profileSession.UnlockFeature("field-data-abandonment-preserved-feature");
            profileSession.UnlockSpecies(new SpeciesId("fox"));
            profileSession.UnlockGenome(new SpeciesId("fox"));
            var bankedProfileBefore = profileSession.Current;
            typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, false);
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, 10100);
            ConfigureAuthoredFieldDataScenario(preview);

            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            ExecuteShellCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteShellCommand(shell, "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++)
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            ExecuteShellCommand(shell, "ContinueWithoutUpgradeCommand");
            ExecuteShellCommand(shell, "ContinueJourneyCommand");
            preview.PauseSimulation();
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.GreaterThan(0));

            ExecuteShellCommand(shell, "EndCommand");
            Assert.That(shell.GetType().GetProperty("EndConfirmationVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Visible"));
            ExecuteShellCommand(shell, "ConfirmEndCommand");

            var abandonedSession = preview.FieldDataSession;
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(abandonedSession.State, Is.EqualTo(FieldDataJourneyFlowState.Failed));
            Assert.That(shell.GetType().GetProperty("JourneyResultsVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(shell.GetType().GetProperty("JourneyResultSummaryText")?.GetValue(shell)?.ToString(),
                Does.Contain("Whole Journey").And.Contain("RABBIT births:"));
            Assert.That(abandonedSession.FieldDataLostOnFailure, Is.GreaterThan(0));
            Assert.That(abandonedSession.Ledger.Balance, Is.Zero);
            AssertBankedProfilePreserved(bankedProfileBefore, profileSession.Current);

            ExecuteShellCommand(shell, "PlayNextSimulationCommand");
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.FieldDataSession.Ledger.Balance, Is.Zero);
            AssertBankedProfilePreserved(bankedProfileBefore, profileSession.Current);
        }

        static void AssertBankedProfilePreserved(ProfileSessionSnapshot expected, ProfileSessionSnapshot actual)
        {
            Assert.That(actual.Currency, Is.EqualTo(expected.Currency));
            Assert.That(actual.UnlockedSpeciesIds, Is.EqualTo(expected.UnlockedSpeciesIds));
            Assert.That(actual.UnlockedGenomeSpeciesIds, Is.EqualTo(expected.UnlockedGenomeSpeciesIds));
            Assert.That(actual.UnlockedFeatureIds, Is.EqualTo(expected.UnlockedFeatureIds));
            Assert.That(actual.CreateGenomeSnapshot().Fingerprint,
                Is.EqualTo(expected.CreateGenomeSnapshot().Fingerprint));
        }

        static void AssertFieldDataMapRoundTrip(MonoBehaviour shell, SpeciesSimulationPreview preview)
        {
            var run = preview.Run;
            var session = preview.FieldDataSession;
            var state = preview.State;
            var tick = run.Tick;
            var balance = session.Ledger.Balance;
            var shellType = shell.GetType();
            Assert.That(shellType.GetProperty("JourneyMapHudButtonVisibility")?.GetValue(shell)?.ToString(),
                Is.EqualTo("Visible"));
            ExecuteShellCommand(shell, "OpenJourneyMapCommand");
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            ExecuteShellCommand(shell, "CloseJourneyMapCommand");
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"));
            Assert.That(preview.State, Is.EqualTo(state));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(preview.FieldDataSession, Is.SameAs(session));
            Assert.That(run.Tick, Is.EqualTo(tick));
            Assert.That(session.Ledger.Balance, Is.EqualTo(balance));
        }

        internal static CellularSimData ConfigureAuthoredFieldDataScenario(SpeciesSimulationPreview preview)
        {
            var authoredScenarioData = preview.SelectedScenario.CreateRuntimeData();
            typeof(SpeciesSimulationPreview).GetField("width", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, authoredScenarioData.Width);
            typeof(SpeciesSimulationPreview).GetField("height", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, authoredScenarioData.Height);
            typeof(SpeciesSimulationPreview).GetField("stepInterval", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, authoredScenarioData.StepInterval);
            typeof(SpeciesSimulationPreview).GetField("startingPopulationOverrideEnabled", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(preview, false);
            return authoredScenarioData;
        }

        internal static void EnterAvailableFieldDataNode(MonoBehaviour shell, int index)
        {
            var shellType = shell.GetType();
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Visible"));
            var nodes = (Array)shellType.GetProperty("FieldDataRouteNodes").GetValue(shell);
            for (var i = 0; i < nodes.Length; i++)
                Assert.That(nodes.GetValue(i).GetType().GetProperty("CanEnter").GetValue(nodes.GetValue(i)), Is.EqualTo(i == index));
            var node = nodes.GetValue(index);
            var enter = node.GetType().GetProperty("EnterCommand").GetValue(node);
            enter.GetType().GetMethod("Execute").Invoke(enter, new object[] { null });
            Assert.That(shellType.GetProperty("JourneyMapVisibility")?.GetValue(shell)?.ToString(), Is.EqualTo("Collapsed"));
        }

        static void ExecuteShellCommand(MonoBehaviour shell, string commandName)
        {
            var command = shell.GetType().GetProperty(commandName)?.GetValue(shell);
            Assert.That(command, Is.Not.Null, commandName + " must be bound by the simulation shell.");
            command.GetType().GetMethod("Execute")?.Invoke(command, new object[] { null });
        }

        static string GetChosenIncomeItemName(object item)
        {
            var label = item.GetType().GetProperty("Label")?.GetValue(item)?.ToString() ?? string.Empty;
            var separator = label.IndexOf(". ", StringComparison.Ordinal);
            return separator < 0 ? label : label.Substring(separator + 2);
        }

        [UnityTest]
        public IEnumerator SimulationZoomCommandsChangeTheLiveBoardScale()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var camera = GameObject.Find("Prototype Camera");
            var viewModel = camera?.GetComponent("SaltyGame.VM_SimulationShell");
            var host = GameObject.Find("Cellular Automata Prototype")
                ?.GetComponent("SaltyGame.SpeciesSimulationNoesisHost");
            Assert.That(viewModel, Is.Not.Null);
            Assert.That(host, Is.Not.Null);

            var viewModelType = viewModel.GetType();
            var boardField = host.GetType().GetField("simulationBoard", BindingFlags.Instance | BindingFlags.NonPublic);
            var board = boardField?.GetValue(host);
            Assert.That(board, Is.Not.Null);
            Assert.That(viewModelType.GetProperty("BoardZoom")?.GetValue(viewModel), Is.EqualTo(1.5f));
            Assert.That(board.GetType().GetProperty("Zoom")?.GetValue(board), Is.EqualTo(1.5f));

            var zoomInCommand = viewModelType.GetProperty("ZoomInCommand")?.GetValue(viewModel);
            zoomInCommand?.GetType().GetMethod("Execute")?.Invoke(zoomInCommand, new object[] { null });
            yield return null;

            Assert.That(viewModelType.GetProperty("BoardZoom")?.GetValue(viewModel), Is.EqualTo(1.75f));
            Assert.That(board.GetType().GetProperty("Zoom")?.GetValue(board), Is.EqualTo(1.75f));

            var resetZoomCommand = viewModelType.GetProperty("ResetZoomCommand")?.GetValue(viewModel);
            resetZoomCommand?.GetType().GetMethod("Execute")?.Invoke(resetZoomCommand, new object[] { null });
            yield return null;

            Assert.That(viewModelType.GetProperty("BoardZoom")?.GetValue(viewModel), Is.EqualTo(1f));
            Assert.That(board.GetType().GetProperty("Zoom")?.GetValue(board), Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator CellularPrototypeInitializesEveryAuthoredAnimalSprite()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("Animal sprite initialization requires a graphics-capable Unity player.");
            }

            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            yield return null;

            var camera = GameObject.Find("Prototype Camera");
            var viewModel = camera?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(viewModel, Is.Not.Null, "CellularAutomataPrototype must initialize VM_SimulationShell.");

            var sprites = viewModel.GetType()
                .GetField("animalSprites", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(viewModel) as Array;
            Assert.That(sprites, Is.Not.Null, "The animal atlas must produce presentation sprites at runtime.");
            Assert.That(sprites.Length, Is.EqualTo(8), "The authored animal roster contains eight presentation slots.");

            for (var index = 0; index < sprites.Length; index++)
            {
                Assert.That(sprites.GetValue(index), Is.Not.Null, $"Animal presentation slot {index} must be initialized.");
            }
        }

        [UnityTest]
        public IEnumerator TerrainPreservesStraightBoundariesIslandsAndHoles()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Terrain topology regression requires a graphics device.");
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            yield return null;
            UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>().PauseSimulation();
            var host = GameObject.Find("Cellular Automata Prototype").GetComponent("SaltyGame.SpeciesSimulationNoesisHost");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var board = (Noesis.FrameworkElement)host.GetType().GetField("simulationBoard", flags).GetValue(host);
            var boardType = board.GetType();
            var previousSnapshot = boardType.GetField("snapshot", flags).GetValue(board);
            var previousFlourishes = boardType.GetField("forestEdgeFlourishes", flags).GetValue(board);
            var camera = GameObject.Find("Prototype Camera").GetComponent<Camera>();
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var target = new RenderTexture(Screen.width, Screen.height, 24);
            var capture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                camera.targetTexture = target;
                boardType.GetMethod("SetForestEdgeFlourishes").Invoke(board, new object[] { null });
                for (var pattern = 0; pattern < 3; pattern++)
                {
                    var grid = new Grid<SpeciesCell>(8, 8, (x, y) =>
                    {
                        var grass = pattern == 0 ? x < 4 : pattern == 1 ? x == 3 && y == 3 : x != 3 || y != 3;
                        return grass ? SpeciesCell.Grass(1f) : SpeciesCell.Empty;
                    });
                    var run = new SimulationRunState(grid, SpeciesIds.Herbivore, seed: 17, durationSeconds: 1f);
                    var snapshot = SimulationBoardSnapshot.Create(run, SpeciesRuleDefaults.Create(), SpeciesIds.Herbivore);
                    boardType.GetMethod("SetSnapshot").Invoke(board, new object[] { snapshot });
                    yield return null;
                    yield return null;
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    var evidence = System.IO.Path.Combine(Application.dataPath, "../artifacts/unity-tests/terrain-topology");
                    System.IO.Directory.CreateDirectory(evidence);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(evidence, $"pattern-{pattern}.png"), capture.EncodeToPNG());
                    var layout = new object[] { board.ActualWidth, board.ActualHeight, 0f, 0f, 0f };
                    boardType.GetMethod("GetBoardLayout", flags).Invoke(board, layout);
                    for (var y = 2; y <= 5; y++)
                    for (var x = 2; x <= 5; x++)
                    {
                        var point = board.PointToScreen(new Noesis.Point(
                            (float)layout[3] + (x + 0.5f) * (float)layout[2],
                            (float)layout[4] + (snapshot.Height - y - 0.5f) * (float)layout[2]));
                        var color = capture.GetPixel((int)point.X, target.height - 1 - (int)point.Y);
                        Assert.That(color.g > color.r + 5f / 255f, Is.EqualTo(grid.GetCell(x, y).TerrainId == TerrainIds.Grass),
                            $"Terrain center ({x},{y}) must retain its terrain in pattern {pattern}.");
                    }
                }
            }
            finally
            {
                boardType.GetMethod("SetSnapshot").Invoke(board, new[] { previousSnapshot });
                boardType.GetMethod("SetForestEdgeFlourishes").Invoke(board, new[] { previousFlourishes });
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(capture);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [UnityTest]
        public IEnumerator BurrowMarkerRendersThroughHidingAndEmergence()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Burrow marker rendering requires a graphics device.");

            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            yield return null;
            UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>().PauseSimulation();
            var host = GameObject.Find("Cellular Automata Prototype").GetComponent("SaltyGame.SpeciesSimulationNoesisHost");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var board = (Noesis.FrameworkElement)host.GetType().GetField("simulationBoard", flags).GetValue(host);
            var boardType = board.GetType();
            var previousSnapshot = boardType.GetField("snapshot", flags).GetValue(board);
            var camera = GameObject.Find("Prototype Camera").GetComponent<Camera>();
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var none = new GridPattern(Array.Empty<Vector2Int>());
            SpeciesRules StationaryRules(GridPattern attackPattern, SpeciesId? prey, SpeciesRole role) => new SpeciesRules(
                movementSpeed: 0f, movementPattern: none, attackPattern: attackPattern,
                attackAmount: prey.HasValue ? 100 : 0, blockPattern: none, blockAmount: 0,
                dietPattern: none, dietTarget: prey, reproductionPattern: none,
                reproductionNeighborCount: 0, reproductionChance: 0f, reproductionFoodRequired: 1,
                metabolism: 0, role: role);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = StationaryRules(none, null, SpeciesRole.Herbivore),
                [fox] = StationaryRules(GridPatternTemplates.CreateMooreRange(1), rabbit, SpeciesRole.Carnivore),
            };
            var grid = new Grid<SpeciesCell>(8, 8);
            var owner = new SpeciesCell(rabbit, energy: 48);
            grid.SetCell(3, 3, owner);
            var run = new SimulationRunState(grid, rabbit, seed: 17, durationSeconds: 100f);
            run.ConfigureContinuousPhases(300);
            var burrowing = SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(
                    rabbit, Array.Empty<SpeciesUpgradeSnapshot>(), id => id == SpeciesUpgradeCatalog.BurrowingId)
                .Single(upgrade => upgrade.Id == SpeciesUpgradeCatalog.BurrowingId);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f, upgradeLoadout: new[] { burrowing });
            Assert.That(runner.AdvanceOneTick(), Is.True);
            var dug = SimulationBoardSnapshot.Create(run, rules, rabbit);
            Assert.That(dug.GetCell(3, 3).EntityId, Is.EqualTo(owner.EntityId));
            run.Cells.SetCell(4, 3, new SpeciesCell(fox, energy: 100));
            Assert.That(runner.AdvanceOneTick(), Is.True);
            var hidden = SimulationBoardSnapshot.Create(run, rules, rabbit);
            Assert.That(run.HiddenRabbitCount, Is.EqualTo(1));
            Assert.That(hidden.GetCell(3, 3).IsCreature, Is.False);
            run.Cells.SetCell(4, 3, SpeciesCell.Empty);
            Assert.That(runner.AdvanceOneTick(), Is.True);
            var emerged = SimulationBoardSnapshot.Create(run, rules, rabbit);
            Assert.That(run.HiddenRabbitCount, Is.Zero);
            Assert.That(emerged.GetCell(3, 3).EntityId, Is.EqualTo(owner.EntityId));
            while (run.Tick < 201) Assert.That(runner.AdvanceOneTick(), Is.True);
            var collapsed = SimulationBoardSnapshot.Create(run, rules, rabbit);
            Assert.That(collapsed.GetCell(3, 3).EntityId, Is.EqualTo(owner.EntityId));
            var frames = new[]
            {
                (Name: "01-dug", Snapshot: dug, HasMarker: true),
                (Name: "02-hidden", Snapshot: hidden, HasMarker: true),
                (Name: "03-emerged", Snapshot: emerged, HasMarker: true),
                (Name: "04-collapsed", Snapshot: collapsed, HasMarker: false),
            };
            var target = new RenderTexture(Screen.width, Screen.height, 24);
            var capture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
                var samples = new Dictionary<string, Color>();
                foreach (var frame in frames)
                {
                    Assert.That(frame.Snapshot.HasBurrowAt(3, 3), Is.EqualTo(frame.HasMarker), frame.Name);
                    boardType.GetMethod("SetSnapshot").Invoke(board, new object[] { frame.Snapshot });
                    camera.targetTexture = target;
                    yield return null;
                    yield return null;
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();

                    var layout = new object[] { board.ActualWidth, board.ActualHeight, 0f, 0f, 0f };
                    boardType.GetMethod("GetBoardLayout", flags).Invoke(board, layout);
                    var point = board.PointToScreen(new Noesis.Point(
                        (float)layout[3] + 3.76f * (float)layout[2],
                        (float)layout[4] + (frame.Snapshot.Height - 4f + 0.74f) * (float)layout[2]));
                    samples.Add(frame.Name, capture.GetPixel((int)point.X, target.height - 1 - (int)point.Y));

                    if (output != null)
                        yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, frame.Name, camera);
                }
                var unmarked = samples["04-collapsed"];
                foreach (var frame in frames.Where(frame => frame.HasMarker))
                {
                    var color = samples[frame.Name];
                    Assert.That(color.r, Is.GreaterThan(color.g + 0.05f), frame.Name);
                    Assert.That(color.grayscale, Is.LessThan(unmarked.grayscale - 0.1f),
                        $"{frame.Name} should have a darker marker than the same point after collapse.");
                }
            }
            finally
            {
                boardType.GetMethod("SetSnapshot").Invoke(board, new[] { previousSnapshot });
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(capture);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [UnityTest]
        public IEnumerator TerrainHasNoSeamsAtFractionalZoomPanAndUiScale()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Terrain seam regression requires a graphics device.");

            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            yield return null;
            UnityEngine.Object.FindAnyObjectByType<SpeciesSimulationPreview>().PauseSimulation();
            var host = GameObject.Find("Cellular Automata Prototype")
                .GetComponent("SaltyGame.SpeciesSimulationNoesisHost");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var board = (Noesis.FrameworkElement)host.GetType().GetField("simulationBoard", flags).GetValue(host);
            var boardType = board.GetType();
            var camera = GameObject.Find("Prototype Camera").GetComponent<Camera>();
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var target = new RenderTexture(Screen.width, Screen.height, 24);
            var capture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var parent = (Noesis.FrameworkElement)board.Parent;
            var previousTransform = parent.RenderTransform;
            var previousSprites = new[] { "animalSprites", "grassTerrainTiles", "desertTerrainTiles", "waterTerrainTiles" }
                .Select(name => boardType.GetField(name, flags).GetValue(board)).ToArray();
            var previousFlourishes = boardType.GetField("forestEdgeFlourishes", flags).GetValue(board);
            var previousSnapshot = (SimulationBoardSnapshot)boardType.GetField("snapshot", flags).GetValue(board);
            try
            {
                camera.targetTexture = target;
                var grid = new Grid<SpeciesCell>(previousSnapshot.Width, previousSnapshot.Height, (_, _) => SpeciesCell.Grass(1f));
                var run = new SimulationRunState(grid, SpeciesIds.Herbivore, seed: 17, durationSeconds: 1f);
                var snapshot = SimulationBoardSnapshot.Create(run, SpeciesRuleDefaults.Create(), SpeciesIds.Herbivore);
                boardType.GetMethod("SetSnapshot").Invoke(board, new object[] { snapshot });
                texture.SetPixels32(Enumerable.Repeat(new Color32(64, 192, 64, 255), 4096).ToArray());
                texture.Apply();
                var tile = new Noesis.CroppedBitmap(new Noesis.TextureSource(texture), new Noesis.Int32Rect(0, 0, 64, 64));
                var tiles = Enumerable.Repeat(tile, 256).ToArray();
                boardType.GetMethod("SetSpriteVisuals").Invoke(board, new object[] { null, tiles, null, null });
                boardType.GetMethod("SetForestEdgeFlourishes").Invoke(board, new object[] { null });
                foreach (var zoom in new[] { 0.75f, 1.13704991f, 2f, 4f })
                {
                    boardType.GetProperty("Zoom").SetValue(board, zoom);
                    boardType.GetField("panOffsetX", flags).SetValue(board, -3.25f);
                    boardType.GetField("panOffsetY", flags).SetValue(board, 4.75f);
                    boardType.GetMethod("ApplyPanZoomTransform", flags).Invoke(board, null);
                    parent.RenderTransform = new Noesis.ScaleTransform(0.83f, 0.91f);
                    yield return null;
                    yield return null;

                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    var a = board.PointToScreen(new Noesis.Point(board.ActualWidth * 0.3f, board.ActualHeight * 0.3f));
                    var b = board.PointToScreen(new Noesis.Point(board.ActualWidth * 0.7f, board.ActualHeight * 0.7f));
                    var pixels = capture.GetPixels32();
                    var layout = new object[] { board.ActualWidth, board.ActualHeight, 0f, 0f, 0f };
                    boardType.GetMethod("GetBoardLayout", flags).Invoke(board, layout);
                    var edgeMethod = boardType.GetMethod("GetPixelAlignedEdges", flags);
                    var columns = (float[])edgeMethod.Invoke(board, new object[] { layout[3], layout[2], snapshot.Width, true });
                    var rows = (float[])edgeMethod.Invoke(board, new object[] { layout[4], layout[2], snapshot.Height, false });
                    var edgeXs = new HashSet<int>();
                    var edgeYs = new HashSet<int>();
                    var detailAreas = new List<Noesis.Rect>();
                    for (var cellY = 0; cellY < snapshot.Height; cellY++)
                    for (var cellX = 0; cellX < snapshot.Width; cellX++)
                    {
                        var cell = snapshot.GetCell(cellX, cellY);
                        var hash = unchecked((uint)cellX * 73856093u ^ (uint)cellY * 19349663u);
                        if (!((cell.IsTerrainResource && hash % 19 == 0) || (!cell.IsTerrainResource && hash % 47 == 0))) continue;
                        var centerX = (float)layout[3] + (cellX + 0.5f) * (float)layout[2];
                        var centerY = (float)layout[4] + (snapshot.Height - cellY - 0.5f) * (float)layout[2];
                        var radius = Math.Max(3f, (float)layout[2] * 0.45f);
                        var p = board.PointToScreen(new Noesis.Point(centerX - radius, centerY - radius));
                        var q = board.PointToScreen(new Noesis.Point(centerX + radius, centerY + radius));
                        detailAreas.Add(new Noesis.Rect(p.X, p.Y, q.X - p.X, q.Y - p.Y));
                    }
                    var terrainColumns = (float[])edgeMethod.Invoke(board, new object[] { (float)layout[3] - (float)layout[2] * 0.5f, layout[2], snapshot.Width + 1, true });
                    var terrainRows = (float[])edgeMethod.Invoke(board, new object[] { (float)layout[4] - (float)layout[2] * 0.5f, layout[2], snapshot.Height + 1, false });
                    foreach (var edge in columns.Concat(terrainColumns))
                    {
                        var screenX = board.PointToScreen(new Noesis.Point(edge, 0f)).X;
                        edgeXs.Add((int)Math.Floor(screenX));
                        edgeXs.Add((int)Math.Ceiling(screenX));
                    }
                    foreach (var edge in rows.Concat(terrainRows))
                    {
                        var screenY = board.PointToScreen(new Noesis.Point(0f, edge)).Y;
                        edgeYs.Add((int)Math.Floor(screenY));
                        edgeYs.Add((int)Math.Ceiling(screenY));
                    }
                    var corner = board.PointToScreen(new Noesis.Point(columns[snapshot.Width / 2], rows[snapshot.Height / 2]));
                    var sample = pixels[(target.height - 1 - (int)corner.Y - 2) * target.width + (int)corner.X + 2];
                    Assert.That(sample.g, Is.GreaterThan(sample.r + 20), "Probe must render opaque green terrain.");
                    for (var y = (int)Math.Ceiling(a.Y); y < (int)b.Y; y++)
                    for (var x = (int)Math.Ceiling(a.X); x < (int)b.X; x++)
                    {
                        // Ground details cross the shifted terrain edges; exclude their known occupied areas.
                        if (!edgeXs.Contains(x) && !edgeYs.Contains(y)) continue;
                        if (detailAreas.Any(area => area.Contains(new Noesis.Point(x, y)))) continue;
                        var pixel = pixels[(target.height - 1 - y) * target.width + x];
                        if (Math.Abs(pixel.r - sample.r) + Math.Abs(pixel.g - sample.g) + Math.Abs(pixel.b - sample.b) > 6)
                        {
                            var evidence = System.IO.Path.Combine(Application.dataPath, "../artifacts/unity-tests/terrain-seams");
                            System.IO.Directory.CreateDirectory(evidence);
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(evidence, "regression-failure.png"), capture.EncodeToPNG());
                        }
                        Assert.That(Math.Abs(pixel.r - sample.r) + Math.Abs(pixel.g - sample.g) + Math.Abs(pixel.b - sample.b),
                            Is.LessThanOrEqualTo(6), $"Terrain seam at ({x},{y}), zoom {zoom}.");
                    }
                }
            }
            finally
            {
                boardType.GetMethod("SetSnapshot").Invoke(board, new object[] { previousSnapshot });
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                parent.RenderTransform = previousTransform;
                boardType.GetMethod("SetSpriteVisuals").Invoke(board, previousSprites);
                boardType.GetMethod("SetForestEdgeFlourishes").Invoke(board, new[] { previousFlourishes });
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(capture);
            }
        }

        [UnityTest]
        public IEnumerator CellularPrototypeInitializesEveryAuthoredGrassTerrainSprite()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("Terrain sprite initialization requires a graphics-capable Unity player.");
            }

            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            yield return null;

            var camera = GameObject.Find("Prototype Camera");
            var viewModel = camera?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(viewModel, Is.Not.Null, "CellularAutomataPrototype must initialize VM_SimulationShell.");

            var grassTiles = viewModel.GetType()
                .GetField("grassTerrainTiles", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(viewModel) as Array;
            Assert.That(grassTiles, Is.Not.Null, "The terrain atlas must produce Grass presentation sprites at runtime.");
            Assert.That(grassTiles.Length, Is.EqualTo(256), "Grass presentation uses direct eight-bit mask slots.");

            foreach (var mask in TerrainTileResolver.AllValidMasks)
            {
                Assert.That(grassTiles.GetValue(mask), Is.Not.Null, $"Grass mask {mask:D3} must be initialized.");
            }

            var flourishes = viewModel.GetType()
                .GetField("forestEdgeFlourishes", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(viewModel) as Array;
            Assert.That(flourishes, Is.Not.Null, "ForestEdge must initialize the authored flourish atlas crops.");
            Assert.That(flourishes.Length, Is.EqualTo(ForestEdgeFlourishResolver.SpriteNames.Count));
            var flourishRects = new HashSet<Noesis.Int32Rect>();
            for (var index = 0; index < flourishes.Length; index++)
            {
                Assert.That(flourishes.GetValue(index), Is.Not.Null,
                    $"Flourish '{ForestEdgeFlourishResolver.SpriteNames[index]}' must be initialized.");
                Assert.That(flourishRects.Add(((Noesis.CroppedBitmap)flourishes.GetValue(index)).SourceRect), Is.True,
                    $"Flourish '{ForestEdgeFlourishResolver.SpriteNames[index]}' must resolve its own atlas crop.");
            }

            var boardViewModel = camera.GetComponent("SaltyGame.VM_SimulationBoard");
            Assert.That(boardViewModel, Is.Not.Null);
            var snapshot = boardViewModel.GetType()
                .GetProperty("Snapshot", BindingFlags.Instance | BindingFlags.Public)
                ?.GetValue(boardViewModel) as SimulationBoardSnapshot;
            Assert.That(snapshot, Is.Not.Null, "The prototype scene must provide a terrain snapshot.");
            var grassCellCount = 0;
            foreach (var cell in snapshot.Cells)
            {
                if (cell.TerrainId == TerrainIds.Grass)
                {
                    grassCellCount++;
                }
            }

            Assert.That(grassCellCount, Is.GreaterThan(0), "ForestEdge must place Grass cells for the renderer to tile.");

            var desertTiles = viewModel.GetType()
                .GetField("desertTerrainTiles", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(viewModel) as Array;
            Assert.That(desertTiles, Is.Not.Null, "Missing Desert art must not disable the terrain atlas family slots.");
        }

        [UnityTest]
        public IEnumerator SlashlineIsAvailableWithoutDeveloperModeWhileUpgradeDiagnosticsStayHidden()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            Assert.That(runtime, Is.Not.Null);
            runtime.SpeciesPreview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(runtime.SpeciesPreview);
            Assert.That(runtime.SpeciesPreview.BevExperimentalFeaturesEnabled, Is.True);
            Assert.That(runtime.SpeciesPreview.FoxAttackCooldownTicks, Is.EqualTo(0));

            var continuousSettingsApplied = runtime.SpeciesPreview.TryApplyContinuousPhases(
                enabled: false,
                phaseLengthValue: string.Empty,
                out var continuousMessage);
            Assert.That(continuousSettingsApplied, Is.True, continuousMessage);

            var applied = runtime.SpeciesPreview.TryApplyExperimentalFeatures(
                true,
                "2",
                out var message);

            Assert.That(applied, Is.True, message);
            Assert.That(runtime.SpeciesPreview.BevExperimentalFeaturesEnabled, Is.True);
            Assert.That(runtime.SpeciesPreview.FoxAttackCooldownTicks, Is.EqualTo(2));
            StringAssert.Contains("species stat lines", message);

            var settingsApplied = runtime.SpeciesPreview.TryApplyGlobalSettings(
                "36",
                "20",
                runtime.SpeciesPreview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "0.05",
                "0.01",
                runtime.SpeciesPreview.PlantProbability.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.HerbivoreProbability.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.CarnivoreProbability.ToString(CultureInfo.InvariantCulture),
                randomizeSeed: false,
                out var settingsMessage);
            Assert.That(settingsApplied, Is.True, settingsMessage);

            runtime.SpeciesPreview.StartSimulation();
            var timeout = Time.realtimeSinceStartup + 5f;
            while (runtime.SpeciesPreview.State != SpeciesPreviewState.Rewards
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(runtime.SpeciesPreview.State, Is.EqualTo(SpeciesPreviewState.Rewards));
            var viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(viewModel, Is.Not.Null);
            var summary = viewModel.GetType()
                .GetProperty("ExperimentalHerbivoreStatLineSummary")
                ?.GetValue(viewModel) as string;
            var summaryVisibility = viewModel.GetType()
                .GetProperty("ExperimentalHerbivoreStatLineSummaryVisibility")
                ?.GetValue(viewModel)
                ?.ToString();
            Assert.That(summaryVisibility, Is.EqualTo("Visible"));
            StringAssert.Contains("ADD:", summary);
            StringAssert.Contains("FPO:", summary);
            Assert.That(viewModel.GetType().GetProperty("ExperimentalUpgradeCountVisibility")
                ?.GetValue(viewModel)?.ToString(), Is.EqualTo("Collapsed"));
            var showNotesCommand = viewModel.GetType().GetProperty("ShowFieldNotesCommand")?.GetValue(viewModel);
            showNotesCommand?.GetType().GetMethod("Execute")?.Invoke(showNotesCommand, new object[] { null });
            Assert.That(viewModel.GetType().GetProperty("FieldNotesVisibility")
                ?.GetValue(viewModel)?.ToString(), Is.EqualTo("Visible"));
            var closeNotesCommand = viewModel.GetType().GetProperty("CloseFieldNotesCommand")?.GetValue(viewModel);
            closeNotesCommand?.GetType().GetMethod("Execute")?.Invoke(closeNotesCommand, new object[] { null });
            Assert.That(viewModel.GetType().GetProperty("FieldNotesVisibility")
                ?.GetValue(viewModel)?.ToString(), Is.EqualTo("Collapsed"));

            viewModel.GetType().GetProperty("DeveloperMode")?.SetValue(viewModel, true);
            summary = viewModel.GetType()
                .GetProperty("ExperimentalHerbivoreStatLineSummary")
                ?.GetValue(viewModel) as string;
            summaryVisibility = viewModel.GetType()
                .GetProperty("ExperimentalHerbivoreStatLineSummaryVisibility")
                ?.GetValue(viewModel)
                ?.ToString();
            var expectedStartingPopulation = runtime.SpeciesPreview.Run.PopulationHistory[0]
                .GetCount(runtime.SpeciesPreview.PlayerSpecies);
            StringAssert.Contains($"SPO: {expectedStartingPopulation}", summary);
            StringAssert.Contains("SPO:", summary);
            StringAssert.Contains("HPS:", summary);
            StringAssert.Contains("EHS:", summary);
            StringAssert.Contains("eAVI:", summary);
            StringAssert.Contains("predAVG:", summary);
            StringAssert.Contains("APS:", summary);
            Assert.That(summaryVisibility, Is.EqualTo("Visible"));
            Assert.That(runtime.SpeciesPreview.RewardOptionCount, Is.EqualTo(2));
            Assert.That(runtime.SpeciesPreview.GetRewardOptionId(0), Is.Not.Empty);
            Assert.That(
                runtime.SpeciesPreview.GetRewardOptionId(1),
                Is.Not.EqualTo(runtime.SpeciesPreview.GetRewardOptionId(0)));
            var thirdRewardVisibility = viewModel.GetType()
                .GetProperty("RewardOption3Visibility")
                ?.GetValue(viewModel)
                ?.ToString();
            Assert.That(thirdRewardVisibility, Is.EqualTo("Collapsed"));

            runtime.SpeciesPreview.ContinueWithoutUpgrade();
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeveloperSettingsCanSetExactStartingPopulations()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            var viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(viewModel, Is.Not.Null);
            var viewModelType = viewModel.GetType();
            viewModelType.GetProperty("DeveloperMode")?.SetValue(viewModel, true);
            viewModelType.GetProperty("PlantStartingPopulationText")?.SetValue(viewModel, "3");
            viewModelType.GetProperty("HerbivoreStartingPopulationText")?.SetValue(viewModel, "2");
            viewModelType.GetProperty("CarnivoreStartingPopulationText")?.SetValue(viewModel, "1");
            var applySettingsCommand = viewModelType.GetProperty("ApplySettingsCommand")?.GetValue(viewModel);
            applySettingsCommand?.GetType().GetMethod("Execute")?.Invoke(applySettingsCommand, new object[] { null });

            Assert.That(preview.PlantStartingPopulation, Is.EqualTo(3));
            Assert.That(preview.HerbivoreStartingPopulation, Is.EqualTo(2));
            Assert.That(preview.CarnivoreStartingPopulation, Is.EqualTo(1));
            var settingsMessage = viewModelType.GetProperty("SettingsMessage")?.GetValue(viewModel) as string;
            StringAssert.Contains("Starting populations: plant 3, herbivore 2, carnivore 1", settingsMessage);

            preview.ResetToStart();
            preview.StartSimulation();
            var openingPopulation = preview.Run.PopulationHistory[0];
            Assert.That(openingPopulation.GetCount(SpeciesIds.Plant), Is.EqualTo(3));
            Assert.That(openingPopulation.GetCount(FindSpeciesId(preview, SpeciesRole.Herbivore)), Is.EqualTo(2));
            Assert.That(openingPopulation.GetCount(FindSpeciesId(preview, SpeciesRole.Carnivore)), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator GardenersPathCanBeChosenAcrossFivePhaseDecisions()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            preview.ResetToStart();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
            Assert.That(preview.TrySetPlayerSpecies("rabbit", out var message), Is.True, message);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations("36", "20", "1", "720", "0", "6", "0.1",
                "0", "0", "0", false, "400", "15", "15", out message), Is.True, message);
            Assert.That(preview.TryApplyExperimentalFeatures(true, false, "0", out message), Is.True, message);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out message), Is.True, message);
            preview.StartSimulation();
            preview.PauseSimulation();
            var baseline = preview.ActiveSpeciesRules[preview.PlayerSpecies];
            var path = new[] { "efficient-digestion", "seed-dispersal", "efficient-digestion", "seed-dispersal", "efficient-digestion" };
            foreach (var desired in path)
            {
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                var index = -1;
                for (var option = 0; option < preview.RewardOptionCount; option++)
                    if (preview.GetRewardOptionId(option) == desired) index = option;
                Assert.That(index, Is.GreaterThanOrEqualTo(0), desired);
                var tick = preview.Run.Tick;
                var currency = preview.Progression.Currency;
                Assert.That(preview.PurchaseReward(index), Is.True);
                Assert.That(preview.Run.Tick, Is.EqualTo(tick));
                Assert.That(preview.Progression.Currency, Is.EqualTo(currency));
                preview.PauseSimulation();
            }
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.ActiveSpeciesRules[preview.PlayerSpecies].SeedDropChance,
                Is.EqualTo(baseline.SeedDropChance + 0.02f).Within(0.000001f));
            Assert.That(preview.ActiveSpeciesRules[preview.PlayerSpecies].DigestionEnergyBonus,
                Is.EqualTo(baseline.DigestionEnergyBonus + 0.3f).Within(0.000001f));
            Assert.That(preview.Run.UpgradeAcquisitionTimeline.Count, Is.EqualTo(5));
            var phasePlants = 0;
            foreach (var phase in preview.Run.PhaseResults)
                phasePlants += phase.Metrics.GetActivity(preview.PlayerSpecies).SeedDropSuccesses;
            Assert.That(phasePlants, Is.EqualTo(preview.Run.Metrics.GetActivity(preview.PlayerSpecies).SeedDropSuccesses));
        }

        [UnityTest]
        public IEnumerator TrailblazerPairCanBeChosenThroughPhaseOffers()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            preview.ResetToStart();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
            Assert.That(preview.TrySetPlayerSpecies("rabbit", out var message), Is.True, message);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "36", "20", "11100", "720", "0", "6", "0.1",
                "0", "0", "0", false, "400", "15", "10", out message), Is.True, message);
            Assert.That(preview.TryApplyExperimentalFeatures(true, false, "0", out message), Is.True, message);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out message), Is.True, message);
            preview.StartSimulation();
            preview.PauseSimulation();

            var choices = new[]
            {
                SpeciesUpgradeCatalog.FasterMovementId,
                SpeciesUpgradeCatalog.ThreatExposureId,
            };
            var expectedDescriptions = new[]
            {
                "Move faster to escape predators and reach fresh food.",
                "Avoid some Fox attacks before combat",
            };
            for (var choice = 0; choice < choices.Length; choice++)
            {
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                var index = -1;
                for (var option = 0; option < preview.RewardOptionCount; option++)
                    if (preview.GetRewardOptionId(option) == choices[choice]) index = option;
                Assert.That(index, Is.GreaterThanOrEqualTo(0), choices[choice]);
                StringAssert.Contains(expectedDescriptions[choice], preview.GetRewardOptionDisplayName(index));
                var tick = preview.Run.Tick;
                Assert.That(preview.PurchaseReward(index), Is.True);
                Assert.That(preview.Run.Tick, Is.EqualTo(tick));
                preview.PauseSimulation();
            }

            Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.FasterMovementId), Is.EqualTo(1));
            Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.ThreatExposureId), Is.EqualTo(1));
            Assert.That(preview.Run.UpgradeAcquisitionTimeline.Count, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator DeveloperSettingsRejectingPopulationCapPreservesInputAndRunSeed()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            var viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(runtime, Is.Not.Null);
            Assert.That(viewModel, Is.Not.Null);
            runtime.SpeciesPreview.StopSimulation();

            var viewModelType = viewModel.GetType();
            viewModelType.GetProperty("DeveloperMode")?.SetValue(viewModel, true);
            viewModelType.GetProperty("MaximumPopulationText")?.SetValue(viewModel, "100");
            viewModelType.GetProperty("PlantStartingPopulationText")?.SetValue(viewModel, "40");
            viewModelType.GetProperty("HerbivoreStartingPopulationText")?.SetValue(viewModel, "40");
            viewModelType.GetProperty("CarnivoreStartingPopulationText")?.SetValue(viewModel, "40");

            var runBeforeInvalidSettings = runtime.SpeciesPreview.Run;
            var runSeedBefore = runBeforeInvalidSettings.Seed;
            var applySettingsCommand = viewModelType.GetProperty("ApplySettingsCommand")?.GetValue(viewModel);
            applySettingsCommand?.GetType().GetMethod("Execute")?.Invoke(applySettingsCommand, new object[] { null });

            var settingsMessage = viewModelType.GetProperty("SettingsMessage")?.GetValue(viewModel) as string;
            StringAssert.Contains("total 120 cannot exceed maximum population 100", settingsMessage);
            Assert.That(runtime.SpeciesPreview.Run, Is.SameAs(runBeforeInvalidSettings));
            Assert.That(runtime.SpeciesPreview.Run.Seed, Is.EqualTo(runSeedBefore));
            Assert.That(viewModelType.GetProperty("PlantStartingPopulationText")?.GetValue(viewModel), Is.EqualTo("40"));
            Assert.That(viewModelType.GetProperty("HerbivoreStartingPopulationText")?.GetValue(viewModel), Is.EqualTo("40"));
            Assert.That(viewModelType.GetProperty("CarnivoreStartingPopulationText")?.GetValue(viewModel), Is.EqualTo("40"));
        }

        [UnityTest]
        public IEnumerator AuthoredStartingPopulationRejectsGridThatCannotFitIt()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            var runBefore = preview.Run;

            Assert.That(preview.TryApplyGlobalSettingsForTicks(
                "8", "8", preview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "4", "0.01", "0", "1", "0", false, out var message), Is.False);
            StringAssert.Contains("Starting populations cannot exceed the grid capacity", message);
            Assert.That(preview.Run, Is.SameAs(runBefore));
        }

        static SpeciesId FindSpeciesId(SpeciesSimulationPreview preview, SpeciesRole role)
        {
            foreach (var entry in preview.ActiveSpeciesRules)
            {
                if (entry.Value.Role == role)
                {
                    return entry.Key;
                }
            }

            Assert.Fail($"No species with role {role} is active.");
            return default;
        }

        [UnityTest]
        public IEnumerator ContinuousPhaseDecisionResumesTheSamePreviewRun()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            Assert.That(runtime, Is.Not.Null);

            var preview = runtime.SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
            var viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(viewModel, Is.Not.Null);
            var phaseSettingsApplied = preview.TryApplyContinuousPhases(
                enabled: true,
                phaseLengthValue: "2",
                out var phaseMessage);
            Assert.That(phaseSettingsApplied, Is.True, phaseMessage);

            var settingsApplied = preview.TryApplyGlobalSettingsForTicks(
                "36",
                "20",
                preview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "4",
                "0.01",
                preview.PlantProbability.ToString(CultureInfo.InvariantCulture),
                preview.HerbivoreProbability.ToString(CultureInfo.InvariantCulture),
                preview.CarnivoreProbability.ToString(CultureInfo.InvariantCulture),
                randomizeSeed: false,
                out var settingsMessage);
            Assert.That(settingsApplied, Is.True, settingsMessage);

            preview.StartSimulation();
            var run = preview.Run;

            // Pausing changes only simulation progression. The same shell and
            // board remain the active presentation while the player decides
            // when to resume.
            preview.PauseSimulation();
            yield return null;

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Paused));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(
                viewModel.GetType().GetProperty("BoardVisibility")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(
                viewModel.GetType().GetProperty("CanCloseWindow")?.GetValue(viewModel),
                Is.EqualTo(false));

            preview.ResumeSimulation();

            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.PhaseDecision
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            Assert.That(preview.RewardOptionCount, Is.EqualTo(3));
            var offeredIds = Enumerable.Range(0, preview.RewardOptionCount)
                .Select(preview.GetRewardOptionId)
                .ToArray();
            Assert.That(offeredIds.Distinct().Count(), Is.EqualTo(3));
            Assert.That(offeredIds.All(SpeciesUpgradeCatalog.IsExperimentalHerbivoreMutationId), Is.True);
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(2));
            Assert.That(run.TargetTicks, Is.EqualTo(2 * SpeciesSimulationPreview.ContinuousExpeditionPhaseCount));
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));

            Assert.That(
                viewModel.GetType().GetProperty("PhaseDecisionVisibility")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(
                viewModel.GetType().GetProperty("BoardVisibility")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(
                viewModel.GetType().GetProperty("CanCloseWindow")?.GetValue(viewModel),
                Is.EqualTo(false));

            var currencyBeforeSkip = preview.Progression.Currency;
            preview.ContinueWithoutUpgrade();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(preview.Progression.Currency, Is.EqualTo(currencyBeforeSkip));

            for (var phase = 2; phase < SpeciesSimulationPreview.ContinuousExpeditionPhaseCount; phase++)
            {
                timeout = Time.realtimeSinceStartup + 5f;
                while (preview.State != SpeciesPreviewState.PhaseDecision
                       && Time.realtimeSinceStartup < timeout)
                {
                    yield return null;
                }

                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                Assert.That(run.Tick, Is.EqualTo(phase * 2));
                preview.ContinueWithoutUpgrade();
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
                Assert.That(preview.Run, Is.SameAs(run));
            }

            timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.Results
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(2 * SpeciesSimulationPreview.ContinuousExpeditionPhaseCount));
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(
                viewModel.GetType().GetProperty("ResultsTitleText")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("Expedition complete"));
            Assert.That(
                viewModel.GetType().GetProperty("PlayNextSimulationText")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("START NEW EXPEDITION"));
            Assert.That(preview.LastExpeditionFailed, Is.False);
            var earnedCurrency = preview.Progression.Currency;
            Assert.That(earnedCurrency, Is.GreaterThan(0));
            var completedRun = preview.Run;
            preview.PlayNextSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.Not.SameAs(completedRun));
            Assert.That(preview.Progression.Currency, Is.EqualTo(earnedCurrency));
            Assert.That(preview.Progression.PurchasedUpgradeCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator EveryOpeningTrailheadCanBeginTheJourney()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            var openings = new[]
            {
                ("fern-glade-start", "canopy-cycle"),
                ("forest-edge-start", "first-cycle"),
                ("pine-verge-start", "pine-cycle"),
            };
            foreach (var (startId, simulationId) in openings)
            {
                preview.ResetToStart();
                Assert.That(preview.JourneyActive, Is.True);
                Assert.That(preview.JourneyMap.Nodes.Count(node => node.Row == 0
                    && preview.CanChooseJourneyNode(node.NodeId)), Is.EqualTo(3));
                Assert.That(preview.ChooseJourneyNode(startId), Is.True);
                Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
                Assert.That(preview.JourneyCurrentNode.NodeId, Is.EqualTo(startId));
                Assert.That(preview.CanChooseJourneyNode(simulationId), Is.True);
                Assert.That(preview.JourneyMap.Nodes.Count(node => node.Row == 0
                    && preview.CanChooseJourneyNode(node.NodeId)), Is.Zero);
                Assert.That(preview.ChooseJourneyNode(simulationId), Is.True);
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            }
        }

        [UnityTest]
        public IEnumerator JourneyNodeRewardsCarryPopulationIntoFreshBiome()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            var camera = GameObject.Find("Prototype Camera");
            var viewModel = camera.GetComponent("SaltyGame.VM_SimulationShell");
            var shellType = viewModel.GetType();
            var board = camera.GetComponent("SaltyGame.VM_SimulationBoard");
            var boardType = board.GetType();
            preview.StopSimulation();
            Assert.That(preview.WrapEdges, Is.True);
            Assert.That(preview.TryApplyContinuousPhases(true, "2", out var message), Is.True, message);
            Assert.That(preview.JourneyActive, Is.True);
            Assert.That(preview.CanChooseJourneyNode("forest-edge-start"), Is.True);
            Assert.That(preview.CanChooseJourneyNode("first-cycle"), Is.False);
            Assert.That(preview.ChooseJourneyNode("forest-edge-start"), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyNodeReward));
            Assert.That(preview.JourneyRewardOptionCount, Is.EqualTo(4));
            CollectionAssert.AreEqual(new[] { "threat-exposure", "tough-hide", "reproductive-drive", "camouflage" },
                preview.JourneyMap.StartNode.RewardMutationIds);
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(preview.PurchasedUpgradeCount, Is.EqualTo(1));
            Assert.That(preview.HasVisitedJourneyNode(preview.JourneyMap.StartNode), Is.True);
            Assert.That(preview.ChooseJourneyNode("first-cycle"), Is.True);
            var run = preview.Run;
            Assert.That(run.Cells.WrapEdges, Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(run.TargetTicks, Is.EqualTo(24));
            Assert.That(run.UpgradeLoadout.Any(upgrade => upgrade.Id == "threat-exposure"), Is.True);
            yield return null;
            var follow = viewModel.GetType().GetProperty("FollowSuggestedCreatureCommand").GetValue(viewModel);
            var invokeFollow = follow.GetType().GetMethod("Execute");
            var suggestion = boardType.GetProperty("FollowSuggestionText");
            var tracking = boardType.GetProperty("IsTrackingCreature");
            var selected = boardType.GetProperty("SelectedCell");
            var observation = shellType.GetProperty("PhaseObservationText");
            Assert.That(suggestion.GetValue(board), Does.StartWith("Follow "));
            invokeFollow.Invoke(follow, new object[] { null });
            Assert.That(tracking.GetValue(board), Is.True);

            // Seed two mortality events to verify the recap only counts the played species.
            const BindingFlags nonPublicInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            var currentMetricTick = run.Metrics.GetType().GetField("currentTick", nonPublicInstance);
            var savedMetricTick = currentMetricTick.GetValue(run.Metrics);
            currentMetricTick.SetValue(run.Metrics, 1);
            var recordDeath = run.Metrics.GetType().GetMethod("RecordDeath", nonPublicInstance);
            foreach (var species in new[] { run.PlayerSpeciesId, new SpeciesId("fox") })
                recordDeath.Invoke(run.Metrics, new object[] { new SpeciesCell(species), 0, 0,
                    SpeciesDeathCause.Dehydration, 0, false, default(SpeciesCell) });
            currentMetricTick.SetValue(run.Metrics, savedMetricTick);

            for (var phase = 1; phase <= 5; phase++)
            {
                var timeout = Time.realtimeSinceStartup + 5f;
                while (preview.State != SpeciesPreviewState.PhaseDecision && Time.realtimeSinceStartup < timeout)
                {
                    yield return null;
                }
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                if (phase == 1)
                {
                    Assert.That(observation.GetValue(viewModel),
                        Does.StartWith("This phase").And.Contain("lost in combat").And.Contain("lost to hunger")
                        .And.Contain("1 lost to dehydration"));
                    var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
                    if (output != null)
                        yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "phase-observation", camera.GetComponent<Camera>());

                    const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
                    var metrics = run.Metrics;
                    var metricTick = metrics.GetType().GetField("currentTick", instance);
                    var recordCue = metrics.GetType().GetMethod("RecordActionCue", instance);
                    var rabbit = new SpeciesCell(run.PlayerSpeciesId);
                    var fox = new SpeciesCell(new SpeciesId("fox"));
                    metricTick.SetValue(metrics, run.Tick - 1);
                    recordCue.Invoke(metrics, new object[] { SimulationActionKind.Camouflage, 0, 0, rabbit, fox });
                    metricTick.SetValue(metrics, run.Tick);
                    for (var entry = 0; entry < 25; entry++)
                        recordCue.Invoke(metrics, new object[] { SimulationActionKind.Hit, 0, 0, rabbit, fox });
                    shellType.GetMethod("CaptureFieldUpdates", instance).Invoke(viewModel,
                        new object[] { run, run.Tick - 2, Time.unscaledTimeAsDouble });
                    var updates = (IList)shellType.GetProperty("RecentFieldUpdates").GetValue(viewModel);
                    Assert.That(updates.Cast<object>().Any(update => Equals(update.GetType().GetProperty("Title").GetValue(update), "Camouflage")), Is.False);
                    Assert.That(observation.GetValue(viewModel), Does.Contain("hid from"));
                    Assert.That(preview.PurchaseReward(0), Is.True);
                }
                else
                {
                    Assert.That(observation.GetValue(viewModel), Does.Not.Contain("hid from"));
                    Assert.That(observation.GetValue(viewModel), Does.Not.Contain("lost to dehydration"));
                    preview.ContinueWithoutUpgrade();
                }
            }

            var boundary = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.JourneyDecision && Time.realtimeSinceStartup < boundary)
            {
                yield return null;
            }
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
            Assert.That(run.PhaseResults, Has.Count.EqualTo(6));
            Assert.That(run.Tick, Is.EqualTo(12));
            var mutationCount = preview.PurchasedUpgradeCount;
            Assert.That(mutationCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(viewModel.GetType().GetProperty("ResultsVisibility")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("Visible"));
            Assert.That(viewModel.GetType().GetProperty("JourneyMapVisibility")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("Collapsed"));
            Assert.That(preview.ChooseJourneyNode("burrow-study"), Is.False);

            var cells = run.Cells;
            var survivor = cells.Topology.PlayableCoordinates.First(position =>
                cells.GetCell(position.x, position.y).SpeciesId == preview.PlayerSpecies);
            Assert.That(boardType.GetMethod("SelectCell").Invoke(board, new object[] { survivor.x, survivor.y }), Is.True);
            var returningId = ((SimulationCellSnapshot)selected.GetValue(board)).EntityId;
            var closingRabbits = run.PopulationHistory.Last().GetCount(preview.PlayerSpecies);
            var historyCount = run.PopulationHistory.Count;
            var seedDropBefore = preview.ActiveSpeciesRules[new SpeciesId("plant")].SeedDropChance;
            Assert.That(preview.ChooseJourneyNode("seedfall"), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyNodeReward));
            Assert.That(preview.JourneyRewardOptionCount, Is.EqualTo(1));
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
            Assert.That(preview.PurchasedUpgradeCount, Is.EqualTo(mutationCount));
            Assert.That(preview.ActiveSpeciesRules[new SpeciesId("plant")].SeedDropChance,
                Is.EqualTo(seedDropBefore + 0.1f).Within(0.0001f));
            Assert.That(preview.ChooseJourneyNode("burrow-study"), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Cells, Is.Not.SameAs(cells));
            Assert.That(run.Cells.WrapEdges, Is.True);
            Assert.That(run.PopulationHistory.Count, Is.EqualTo(historyCount));
            Assert.That(run.PopulationHistory.Last().GetCount(preview.PlayerSpecies), Is.EqualTo(closingRabbits));
            Assert.That(run.PopulationHistory.Last().GetCount(new SpeciesId("plant")),
                Is.EqualTo(preview.PlantStartingPopulation));
            Assert.That(run.PopulationHistory.Last().GetCount(new SpeciesId("fox")),
                Is.EqualTo(preview.CarnivoreStartingPopulation));
            Assert.That(run.PhaseIndex, Is.EqualTo(7));
            Assert.That(run.UpgradeLoadout.Count(upgrade => upgrade.TargetSpecies == preview.PlayerSpecies),
                Is.GreaterThanOrEqualTo(mutationCount));
            Assert.That(run.UpgradeLoadout.Any(upgrade => upgrade.Id == "journey.seedfall"), Is.True);
            yield return null;
            Assert.That(tracking.GetValue(board), Is.False);
            Assert.That(suggestion.GetValue(board), Does.EndWith(" again"));
            invokeFollow.Invoke(follow, new object[] { null });
            Assert.That(((SimulationCellSnapshot)selected.GetValue(board)).EntityId, Is.EqualTo(returningId));

            for (var phase = 7; phase <= 11; phase++)
            {
                var timeout = Time.realtimeSinceStartup + 5f;
                while (preview.State != SpeciesPreviewState.PhaseDecision && Time.realtimeSinceStartup < timeout)
                {
                    yield return null;
                }
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                preview.ContinueWithoutUpgrade();
            }
            var finish = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.Results && Time.realtimeSinceStartup < finish)
            {
                yield return null;
            }
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(run.Tick, Is.EqualTo(24));
            Assert.That(run.PhaseResults, Has.Count.EqualTo(12));
            Assert.That(preview.PurchasedUpgradeCount, Is.EqualTo(mutationCount));
            Assert.That(preview.HasVisitedJourneyNode(preview.JourneyCurrentNode), Is.True);
            Assert.That(preview.Progression.Currency, Is.GreaterThan(0));

            var next = viewModel.GetType().GetProperty("PlayNextSimulationCommand")?.GetValue(viewModel);
            next?.GetType().GetMethod("Execute")?.Invoke(next, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(viewModel.GetType().GetProperty("JourneyMapVisibility")?.GetValue(viewModel)?.ToString(),
                Is.EqualTo("Visible"));
            var fresh = viewModel.GetType().GetProperty("StartNewJourneyCommand")?.GetValue(viewModel);
            fresh?.GetType().GetMethod("Execute")?.Invoke(fresh, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(preview.PurchasedUpgradeCount, Is.Zero);
            Assert.That(preview.Progression.Currency, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ResultsActionsStartTheNextExpedition()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            var viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(viewModel, Is.Not.Null);

            // The scene host auto-starts on load; reset to the editable Ready
            // state before configuring this focused action test.
            preview.ResetToStart();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out var phaseMessage), Is.True, phaseMessage);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "8",
                "8",
                preview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "10",
                "0.01",
                preview.PlantProbability.ToString(CultureInfo.InvariantCulture),
                preview.HerbivoreProbability.ToString(CultureInfo.InvariantCulture),
                preview.CarnivoreProbability.ToString(CultureInfo.InvariantCulture),
                randomizeSeed: false,
                "4",
                "2",
                "1",
                out var settingsMessage), Is.True, settingsMessage);

            preview.StartSimulation();
            var abandonedRun = preview.Run;
            preview.Progression.AddCurrency(20);
            Assert.That(preview.Progression.TryPurchase(SpeciesUpgradeCatalog.Create("tough-hide")), Is.True);
            preview.EndSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.LastRunEndedEarly, Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero);

            var playNextCommand = viewModel.GetType().GetProperty("PlayNextSimulationCommand")?.GetValue(viewModel);
            playNextCommand?.GetType().GetMethod("Execute")?.Invoke(playNextCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(preview.Run, Is.Not.SameAs(abandonedRun));
            Assert.That(preview.Progression.PurchasedUpgradeCount, Is.Zero);
            Assert.That(preview.Progression.Currency, Is.Zero);

            preview.EndSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));

            var resetCommand = viewModel.GetType().GetProperty("ResetCommand")?.GetValue(viewModel);
            resetCommand?.GetType().GetMethod("Execute")?.Invoke(resetCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Running));
        }

        [UnityTest]
        public IEnumerator EndConfirmationCanCancelRunningAndForfeitAtThePhaseBoundary()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            var preview = runtime.SpeciesPreview;
            var viewModel = GameObject.Find("Prototype Camera").GetComponent("SaltyGame.VM_SimulationShell");
            var viewModelType = viewModel.GetType();
            var endCommand = viewModelType.GetProperty("EndCommand")?.GetValue(viewModel);
            var confirmEndCommand = viewModelType.GetProperty("ConfirmEndCommand")?.GetValue(viewModel);
            var cancelEndConfirmationCommand = viewModelType.GetProperty("CancelEndConfirmationCommand")?.GetValue(viewModel);
            preview.StopSimulation();
            Assert.That(preview.TryApplyContinuousPhases(true, "2", out var phaseMessage), Is.True, phaseMessage);
            preview.StartSimulation();
            yield return null;
            Assert.That(
                endCommand.GetType().GetMethod("CanExecute")?.Invoke(endCommand, new object[] { null }),
                Is.EqualTo(true));
            var run = preview.Run;
            var tickBeforeConfirmation = run.Tick;

            confirmEndCommand.GetType().GetMethod("Execute")?.Invoke(confirmEndCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.SameAs(run));
            endCommand.GetType().GetMethod("Execute")?.Invoke(endCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Paused));
            Assert.That(viewModelType.GetProperty("EndConfirmationVisibility")?.GetValue(viewModel)?.ToString(), Is.EqualTo("Visible"));
            Assert.That(viewModelType.GetProperty("CanCloseWindow")?.GetValue(viewModel), Is.False);
            cancelEndConfirmationCommand.GetType().GetMethod("Execute")?.Invoke(cancelEndConfirmationCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(tickBeforeConfirmation));

            preview.PauseSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Paused));
            var pausedTick = run.Tick;
            endCommand.GetType().GetMethod("Execute")?.Invoke(endCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Paused));
            Assert.That(viewModelType.GetProperty("EndConfirmationVisibility")?.GetValue(viewModel)?.ToString(), Is.EqualTo("Visible"));
            cancelEndConfirmationCommand.GetType().GetMethod("Execute")?.Invoke(cancelEndConfirmationCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Paused));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(pausedTick));
            preview.ResumeSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));

            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.PhaseDecision
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            var decisionTick = run.Tick;
            preview.Progression.AddCurrency(7);
            var dataAtDecision = preview.Progression.Currency;
            endCommand.GetType().GetMethod("Execute")?.Invoke(endCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            Assert.That(viewModelType.GetProperty("EndConfirmationVisibility")?.GetValue(viewModel)?.ToString(), Is.EqualTo("Visible"));
            cancelEndConfirmationCommand.GetType().GetMethod("Execute")?.Invoke(cancelEndConfirmationCommand, new object[] { null });
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(decisionTick));
            Assert.That(preview.Progression.Currency, Is.EqualTo(dataAtDecision));

            endCommand.GetType().GetMethod("Execute")?.Invoke(endCommand, new object[] { null });
            confirmEndCommand.GetType().GetMethod("Execute")?.Invoke(confirmEndCommand, new object[] { null });

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(decisionTick));
            Assert.That(preview.LastRunEndedEarly, Is.True);
            Assert.That(preview.LastExpeditionFailed, Is.False);
            Assert.That(preview.Progression.Currency, Is.Zero);
            Assert.That(viewModelType.GetProperty("EndConfirmationVisibility")?.GetValue(viewModel)?.ToString(), Is.EqualTo("Collapsed"));
            Assert.That(viewModelType.GetProperty("ResultsTitleText")?.GetValue(viewModel), Is.EqualTo("Expedition ended"));
        }

        [UnityTest]
        public IEnumerator PlayerSpeciesExtinctionFailsImmediatelyWithoutRewards()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyContinuousPhases(true, "2", out var phaseMessage), Is.True, phaseMessage);

            var playerRole = preview.ActiveSpeciesRules[preview.PlayerSpecies].Role;
            var herbivores = playerRole == SpeciesRole.Herbivore ? 0 : 1;
            var carnivores = playerRole == SpeciesRole.Carnivore ? 0 : 1;
            Assert.That(
                playerRole == SpeciesRole.Herbivore || playerRole == SpeciesRole.Carnivore,
                Is.True);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "8",
                "8",
                preview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "20",
                "0.01",
                "0",
                "0",
                "0",
                randomizeSeed: false,
                "0",
                herbivores.ToString(CultureInfo.InvariantCulture),
                carnivores.ToString(CultureInfo.InvariantCulture),
                out var settingsMessage), Is.True, settingsMessage);

            preview.StartSimulation();
            preview.Progression.AddCurrency(9);
            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.Results && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.Run.Tick, Is.EqualTo(1));
            Assert.That(preview.LastExpeditionFailed, Is.True);
            Assert.That(preview.LastRunEndedEarly, Is.False);
            Assert.That(preview.Progression.Currency, Is.Zero);
            yield return null;
            var viewModel = GameObject.Find("Prototype Camera").GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(
                viewModel.GetType().GetProperty("ResultsTitleText")?.GetValue(viewModel),
                Is.EqualTo("Expedition failed"));
        }

        [UnityTest]
        public IEnumerator PhaseDecisionCanPurchaseAuthoredUpgradeAndResumeSameRun()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            Assert.That(runtime, Is.Not.Null);

            var preview = runtime.SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
            Assert.That(preview.TryApplyContinuousPhases(true, "2", out var phaseMessage), Is.True, phaseMessage);
            Assert.That(preview.TryApplyGlobalSettingsForTicks(
                "36",
                "20",
                "0",
                preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "4",
                "0.01",
                "0",
                "1",
                "0",
                randomizeSeed: false,
                out var settingsMessage), Is.True, settingsMessage);

            preview.StartSimulation();
            var run = preview.Run;
            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.PhaseDecision
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            var rewardIndex = Enumerable.Range(0, preview.RewardOptionCount)
                .First(index => preview.GetRewardOptionId(index) == SpeciesUpgradeCatalog.ToughHideId);
            Assert.That(preview.GetRewardOptionId(rewardIndex), Is.EqualTo("tough-hide"));
            StringAssert.Contains("TOUGH HIDE", preview.GetRewardOptionDisplayName(rewardIndex));
            StringAssert.Contains("Gain 2 health", preview.GetRewardOptionDisplayName(rewardIndex));
            StringAssert.DoesNotContain("TRAILBLAZER", preview.GetRewardOptionDisplayName(rewardIndex));
            StringAssert.Contains("FREE", preview.GetRewardOptionDisplayName(rewardIndex));
            StringAssert.DoesNotContain("COST", preview.GetRewardOptionDisplayName(rewardIndex));
            Assert.That(preview.Progression.TrySpend(preview.Progression.Currency), Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero);
            Assert.That(preview.CanPurchaseReward(rewardIndex), Is.True);
            var currencyAtBoundary = preview.Progression.Currency;
            var healthBefore = preview.ActiveSpeciesRules[preview.PlayerSpecies].MaximumHealth;

            Assert.That(preview.PurchaseReward(rewardIndex), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(run.Tick, Is.EqualTo(2));
            Assert.That(preview.Progression.PurchasedUpgradeCount, Is.EqualTo(1));
            Assert.That(run.UpgradeLoadout.Count, Is.EqualTo(1));
            Assert.That(
                preview.ActiveSpeciesRules[preview.PlayerSpecies].MaximumHealth,
                Is.EqualTo(healthBefore + 2));
            Assert.That(preview.Progression.Currency, Is.EqualTo(currencyAtBoundary));

            // A repeated click cannot purchase or apply the same boundary twice.
            Assert.That(preview.PurchaseReward(rewardIndex), Is.False);
            Assert.That(preview.Progression.PurchasedUpgradeCount, Is.EqualTo(1));
            Assert.That(run.UpgradeLoadout.Count, Is.EqualTo(1));

            for (var phase = 2; phase < SpeciesSimulationPreview.ContinuousExpeditionPhaseCount; phase++)
            {
                timeout = Time.realtimeSinceStartup + 5f;
                while (preview.State != SpeciesPreviewState.PhaseDecision
                       && Time.realtimeSinceStartup < timeout)
                {
                    yield return null;
                }

                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                Assert.That(run.Tick, Is.EqualTo(phase * 2));
                preview.ContinueWithoutUpgrade();
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            }

            timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.Results
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(2 * SpeciesSimulationPreview.ContinuousExpeditionPhaseCount));
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(preview.CanPurchaseReward(rewardIndex), Is.False);

            var earnedFieldData = preview.Progression.Currency;
            preview.PlayNextSimulation(startImmediately: false);
            Assert.That(preview.Progression.Currency, Is.EqualTo(earnedFieldData), "Preparing the next standalone run preserves its balance.");
            preview.StartSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(preview.Run, Is.Not.SameAs(run));
            Assert.That(preview.Progression.PurchasedUpgradeCount, Is.Zero);
            Assert.That(preview.Progression.Currency, Is.EqualTo(earnedFieldData));
        }

        [UnityTest]
        public IEnumerator CoupledResponseAppliesToTheCounterpartAtTheSameBoundary()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            var viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(viewModel, Is.Not.Null);
            var viewModelType = viewModel.GetType();
            viewModelType.GetProperty("CoupledSpeciesResponsesEnabled")?.SetValue(viewModel, true);
            StringAssert.Contains(
                "ON (EXPERIMENTAL)",
                viewModelType.GetProperty("CoupledSpeciesResponsesToggleText")?.GetValue(viewModel) as string);
            var applySettingsCommand = viewModelType.GetProperty("ApplySettingsCommand")?.GetValue(viewModel);
            applySettingsCommand?.GetType().GetMethod("Execute")?.Invoke(applySettingsCommand, new object[] { null });
            Assert.That(preview.CoupledSpeciesResponsesEnabled, Is.True);
            Assert.That(preview.TryApplyExperimentalFeatures(true, true, "0", out var message), Is.True, message);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out message), Is.True, message);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "8", "8", "0", preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "2", "0.01", "0", "1", "0", false, "0", "1", "0", out message), Is.True, message);
            preview.StartSimulation();
            preview.Progression.AddCurrency(10);
            var run = preview.Run;
            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.PhaseDecision && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            var rewardIndex = Enumerable.Range(0, preview.RewardOptionCount)
                .First(index => preview.GetRewardOptionId(index) == SpeciesUpgradeCatalog.ToughHideId);
            Assert.That(preview.GetRewardOptionId(rewardIndex), Is.EqualTo(SpeciesUpgradeCatalog.ToughHideId));
            StringAssert.Contains("Fox responds: PIERCING BITE", preview.GetRewardOptionDisplayName(rewardIndex));
            Assert.That(SpeciesUpgradeCatalog.TryGetCoupledResponse(
                preview.PlayerSpecies,
                SpeciesUpgradeCatalog.ToughHideId,
                out var carnivore,
                out _), Is.True);
            var attackModifier = preview.ActiveSpeciesRules[carnivore].AttackModifier;

            Assert.That(preview.PurchaseReward(rewardIndex), Is.True);
            Assert.That(run.UpgradeLoadout, Has.Count.EqualTo(2));
            Assert.That(run.UpgradeLoadout[0].TargetSpecies, Is.EqualTo(preview.PlayerSpecies));
            Assert.That(run.UpgradeLoadout[1].TargetSpecies, Is.EqualTo(carnivore));
            Assert.That(run.UpgradeLoadout[1].Id, Is.EqualTo(SpeciesUpgradeCatalog.PiercingBiteId));
            Assert.That(run.UpgradeAcquisitionTimeline[0].Source,
                Is.EqualTo(SimulationUpgradeAcquisition.PlayerChoiceSource));
            Assert.That(run.UpgradeAcquisitionTimeline[1].Source,
                Is.EqualTo(SimulationUpgradeAcquisition.CoupledResponseSource));
            Assert.That(run.UpgradeAcquisitionTimeline[1].TriggeringUpgradeId,
                Is.EqualTo(SpeciesUpgradeCatalog.ToughHideId));
            Assert.That(preview.ActiveSpeciesRules[carnivore].AttackModifier, Is.EqualTo(attackModifier + 1));
            StringAssert.Contains("PIERCING BITE", preview.PhaseRewardMessage);
        }

        [UnityTest]
        public IEnumerator FoxOfferKeepsBroodDriveWhenItsRabbitResponseIsNotCapped()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyExperimentalFeatures(true, true, "0", out var message), Is.True, message);
            Assert.That(preview.TrySetPlayerSpecies("fox", out message), Is.True, message);
            Assert.That(preview.TryApplyContinuousPhases(true, "2", out message), Is.True, message);
            Assert.That(preview.TryApplyGlobalSettingsForTicks(
                "36", "20", "3", preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "4", "0.01", "0", "1", "0", false, out message), Is.True, message);

            preview.StartSimulation();
            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.PhaseDecision && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            Assert.That(preview.ActiveSpeciesRules[new SpeciesId("rabbit")].ReproductionChance, Is.EqualTo(0.5f));
            Assert.That(preview.RewardOptionCount, Is.EqualTo(3));
            Assert.That(Enumerable.Range(0, preview.RewardOptionCount)
                .Select(preview.GetRewardOptionId), Does.Contain(SpeciesUpgradeCatalog.BroodDriveId));
            Assert.That(preview.CanPurchaseReward(0), Is.True);
            Assert.That(preview.PurchaseReward(0), Is.True);
        }

        [UnityTest]
        public IEnumerator TrailblazerFivePickPathWorksThroughNormalPhaseOffersAndPausedSteps()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "36", "20", "5", "720", "0", "6", "0.1", "0", "0", "0", false,
                "400", "15", "15", out var message), Is.True, message);
            Assert.That(preview.TryApplyExperimentalFeatures(true, false, "0", out message), Is.True, message);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out message), Is.True, message);
            preview.StartSimulation();
            var run = preview.Run;
            var originalRules = preview.Progression.CurrentRules;
            var picks = new[] { "faster-movement", "threat-exposure", "faster-movement", "threat-exposure", "faster-movement" };
            for (var phase = 0; phase < picks.Length; phase++)
            {
                preview.PauseSimulation();
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.False);
                var option = Enumerable.Range(0, preview.RewardOptionCount)
                    .First(index => preview.GetRewardOptionId(index) == picks[phase]);
                var currency = preview.Progression.Currency;
                Assert.That(preview.PurchaseReward(option), Is.True);
                Assert.That(preview.Progression.Currency, Is.EqualTo(currency));
                Assert.That(preview.Run, Is.SameAs(run));
                Assert.That(run.UpgradeAcquisitionTimeline[phase].EffectiveTick, Is.EqualTo(phase + 1));
            }
            Assert.That(preview.Progression.CurrentRules.MovementSpeed, Is.EqualTo(originalRules.MovementSpeed + 1.5f));
            Assert.That(preview.Progression.CurrentRules.FleeMovementSpeedBonus, Is.EqualTo(originalRules.FleeMovementSpeedBonus));
            Assert.That(preview.Progression.PreContactAvoidanceChance, Is.EqualTo(0.16f).Within(0.00001f));
            Assert.That(run.UpgradeLoadout[1].PreContactAvoidanceChanceBonus, Is.EqualTo(0.08f));
            Assert.That(run.UpgradeLoadout[1].Modifiers, Is.Empty);
            preview.PauseSimulation();
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(run.Tick, Is.EqualTo(6));
            Assert.That(run.PhaseResults, Has.Count.EqualTo(6));
        }

        [UnityTest]
        public IEnumerator ApplicableHerbivoreSkillsRetainLevelsAndAcquisitionsAcrossDecisionBoundaries()
        {
            var ids = new[] { "tough-hide", "efficient-digestion", "crowding-tolerance",
                "threat-exposure" };
            var firstOfferSeeds = new[] { 0, 1, 4, 3 };
            for (var skillIndex = 0; skillIndex < ids.Length; skillIndex++)
            {
                yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
                yield return null;
                var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
                preview.StopSimulation();
                GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
                Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
                Assert.That(preview.TryApplyExperimentalFeatures(true, "0", out var message), Is.True, message);
                Assert.That(preview.TryApplyContinuousPhases(true, "1", out message), Is.True, message);
                // The seed selects the first experimental offer deterministically.
                Assert.That(preview.TryApplyGlobalSettingsForTicks(
                    "36", "20", firstOfferSeeds[skillIndex].ToString(CultureInfo.InvariantCulture),
                    preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                    preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                    "10", "0.01", "0", "1", "0", false, out message), Is.True, message);
                preview.StartSimulation();
                var run = preview.Run;
                var originalRules = preview.Progression.CurrentRules;
                preview.Progression.AddCurrency(100);
                Assert.That(preview.Progression.CanApplyFreeUpgrade(
                    SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId)), Is.True,
                    "The approved 0.5 Rabbit baseline leaves room for Reproductive Drive.");
                var upgrade = SpeciesUpgradeCatalog.Create(ids[skillIndex]);
                // Preload one level, then exercise every in-expedition choice.
                Assert.That(preview.Progression.TryPurchase(upgrade), Is.True);
                for (var phase = 1; phase < SpeciesSimulationPreview.ContinuousExpeditionPhaseCount; phase++)
                {
                    var timeout = Time.realtimeSinceStartup + 5f;
                    while (preview.State != SpeciesPreviewState.PhaseDecision && Time.realtimeSinceStartup < timeout)
                    {
                        yield return null;
                    }
                    Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                    Assert.That(preview.RewardOptionCount, Is.EqualTo(3));
                    var offeredIds = Enumerable.Range(0, preview.RewardOptionCount)
                        .Select(preview.GetRewardOptionId)
                        .ToArray();
                    Assert.That(offeredIds.Distinct().Count(), Is.EqualTo(3));
                    Assert.That(offeredIds.All(SpeciesUpgradeCatalog.IsExperimentalHerbivoreMutationId), Is.True);
                    var rewardIndex = Enumerable.Range(0, preview.RewardOptionCount)
                        .First(index => preview.GetRewardOptionId(index) == upgrade.Id);
                    Assert.That(preview.GetRewardOptionDisplayName(rewardIndex), Does.Contain($"LV {phase + 1}"));
                    Assert.That(preview.GetRewardOptionDisplayName(rewardIndex), Does.Not.Contain("COST"));
                    Assert.That(preview.GetRewardOptionDisplayName(rewardIndex), Does.Not.Contain("DATA"));
                    Assert.That(preview.GetRewardOptionId(rewardIndex), Is.EqualTo(upgrade.Id));
                    if (upgrade.Id == SpeciesUpgradeCatalog.ToughHideId && phase > 1)
                    {
                        var completedPhase = run.PhaseResults[run.PhaseResults.Count - 1];
                        var foxId = preview.ActiveSpeciesRules.ContainsKey(new SpeciesId("fox"))
                            ? new SpeciesId("fox") : SpeciesIds.Carnivore;
                        var survivedHits = completedPhase.Metrics.GetActivity(foxId).CombatNonLethalHits;
                        StringAssert.Contains(
                            $"Fox hits survived this phase: {survivedHits}",
                            preview.PhaseRewardMessage);
                    }
                    Assert.That(preview.CanPurchaseReward(rewardIndex), Is.True);
                    var currency = preview.Progression.Currency;
                    Assert.That(preview.PurchaseReward(rewardIndex), Is.True);
                    Assert.That(preview.Run, Is.SameAs(run));
                    Assert.That(run.Tick, Is.EqualTo(phase));
                    Assert.That(preview.Progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(phase + 1));
                    Assert.That(preview.Progression.Currency, Is.EqualTo(currency));
                    Assert.That(run.UpgradeLoadout, Has.Count.EqualTo(phase + 1));
                    Assert.That(run.UpgradeAcquisitionTimeline, Has.Count.EqualTo(phase + 1));
                    Assert.That(run.UpgradeLoadout[phase].Cost, Is.Zero);
                    Assert.That(run.UpgradeAcquisitionTimeline[phase].EffectiveTick, Is.EqualTo(phase));
                    Assert.That(run.UpgradeAcquisitionTimeline[phase].Order, Is.EqualTo(phase));
                    Assert.That(preview.ActiveSpeciesRules[preview.PlayerSpecies], Is.SameAs(preview.Progression.CurrentRules));
                    if (upgrade.Id == "threat-exposure")
                    {
                        Assert.That(preview.Progression.CurrentRules.FleeMovementSpeedBonus,
                            Is.EqualTo(originalRules.FleeMovementSpeedBonus));
                        Assert.That(preview.Progression.PreContactAvoidanceChance,
                            Is.EqualTo((phase + 1) * 0.08f).Within(0.00001f));
                    }
                    Assert.That(preview.PurchaseReward(rewardIndex), Is.False, "A repeated click must not charge again.");
                }
                var finalTimeout = Time.realtimeSinceStartup + 5f;
                while (preview.State != SpeciesPreviewState.Results && Time.realtimeSinceStartup < finalTimeout)
                {
                    yield return null;
                }

                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
                Assert.That(run.Tick, Is.EqualTo(SpeciesSimulationPreview.ContinuousExpeditionPhaseCount));
                Assert.That(run.PhaseResults, Has.Count.EqualTo(SpeciesSimulationPreview.ContinuousExpeditionPhaseCount));
            }
        }

        [UnityTest]
        public IEnumerator PredatorPhaseRewardsUseAuthoredPredatorSkills()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyExperimentalFeatures(true, "0", out var message), Is.True, message);
            Assert.That(preview.TrySetPlayerSpecies("fox", out message), Is.True, message);
            Assert.That(preview.TryApplyContinuousPhases(true, "2", out message), Is.True, message);
            Assert.That(preview.TryApplyGlobalSettingsForTicks(
                "36", "20", preview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "4", "0.01", "0", "1", "0", false, out message), Is.True, message);

            preview.StartSimulation();
            preview.Progression.AddCurrency(10);
            var run = preview.Run;
            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.PhaseDecision && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            Assert.That(preview.RewardOptionCount, Is.EqualTo(3));
            Assert.That(
                preview.GetRewardOptionId(2),
                Is.EqualTo(SpeciesUpgradeCatalog.PopulationReinforcementId));
            StringAssert.Contains("+1 FOX", preview.GetRewardOptionDisplayName(2));
            StringAssert.Contains("FREE", preview.GetRewardOptionDisplayName(2));
            StringAssert.DoesNotContain("COST", preview.GetRewardOptionDisplayName(2));
            var predatorSkillIds = new[] { "relentless-pursuit", "piercing-bite", "hunt-urgency", "brood-drive" };
            for (var index = 0; index < 2; index++)
            {
                var optionId = preview.GetRewardOptionId(index);
                Assert.That(Array.IndexOf(predatorSkillIds, optionId), Is.GreaterThanOrEqualTo(0));
                StringAssert.Contains("FREE", preview.GetRewardOptionDisplayName(index));
                StringAssert.DoesNotContain("COST", preview.GetRewardOptionDisplayName(index));
                StringAssert.DoesNotContain("FASTER", preview.GetRewardOptionDisplayName(index));
                StringAssert.DoesNotContain("ATTACK", preview.GetRewardOptionDisplayName(index));
                StringAssert.DoesNotContain("BLOCK", preview.GetRewardOptionDisplayName(index));
            }

            Assert.That(preview.Progression.TrySpend(preview.Progression.Currency), Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero);
            Assert.That(preview.CanPurchaseReward(2), Is.True);
            Assert.That(preview.PurchaseReward(2), Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero);
            Assert.That(run.UpgradeLoadout, Has.Count.EqualTo(1));
            Assert.That(run.UpgradeLoadout[0].PopulationToAdd, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AuthoredMutationIsFreeAtPhaseBoundary()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            typeof(SpeciesSimulationPreview)
                .GetField("bevExperimentalFeaturesEnabled", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(preview, false);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out var message), Is.True, message);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "8", "8", preview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "4", "0.01", "0", "1", "0", false,
                "20", "10", "0", out message), Is.True, message);

            preview.StartSimulation();
            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.PhaseDecision && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            Assert.That(preview.RewardOptionCount, Is.GreaterThan(0));
            StringAssert.Contains("FREE", preview.GetRewardOptionDisplayName(0));
            StringAssert.DoesNotContain("COST", preview.GetRewardOptionDisplayName(0));
            Assert.That(preview.Progression.TrySpend(preview.Progression.Currency), Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero);
            Assert.That(preview.CanPurchaseReward(0), Is.True);
            Assert.That(preview.PurchaseReward(0), Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero);
        }

        [UnityTest]
        public IEnumerator PlayerModeUsesContinuousPhasesAndDeveloperModeCanSelectSingleRun()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            var viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(runtime, Is.Not.Null);
            Assert.That(viewModel, Is.Not.Null);
            Assert.That(runtime.SpeciesPreview.ContinuousPhasesEnabled, Is.True);

            runtime.SpeciesPreview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(runtime.SpeciesPreview);

            var continuousSettingsApplied = runtime.SpeciesPreview.TryApplyContinuousPhases(
                enabled: false,
                phaseLengthValue: string.Empty,
                out var continuousMessage);
            Assert.That(continuousSettingsApplied, Is.True, continuousMessage);
            var settingsApplied = runtime.SpeciesPreview.TryApplyGlobalSettingsForTicks(
                "36",
                "20",
                runtime.SpeciesPreview.BaseSeed.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.MaximumPopulation.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.MinimumPopulation.ToString(CultureInfo.InvariantCulture),
                "4",
                "0.01",
                runtime.SpeciesPreview.PlantProbability.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.HerbivoreProbability.ToString(CultureInfo.InvariantCulture),
                runtime.SpeciesPreview.CarnivoreProbability.ToString(CultureInfo.InvariantCulture),
                randomizeSeed: false,
                out var settingsMessage);
            Assert.That(settingsApplied, Is.True, settingsMessage);

            // Player mode reapplies the VM's continuous settings on start. Keep
            // this test's boundary short enough to observe the decision state.
            viewModel.GetType().GetProperty("RunTicksText")?.SetValue(viewModel, "40");
            viewModel.GetType().GetProperty("PhaseLengthTicksText")?.SetValue(viewModel, "4");
            viewModel.GetType().GetProperty("DeveloperMode")?.SetValue(viewModel, false);
            var playerStartCommand = viewModel.GetType().GetProperty("StartCommand")?.GetValue(viewModel);
            playerStartCommand?.GetType().GetMethod("Execute")?.Invoke(playerStartCommand, new object[] { null });

            var timeout = Time.realtimeSinceStartup + 5f;
            while (runtime.SpeciesPreview.State != SpeciesPreviewState.PhaseDecision
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(runtime.SpeciesPreview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            var phaseDecisionTitle = viewModel.GetType()
                .GetProperty("PhaseDecisionTitleText")
                ?.GetValue(viewModel) as string;
            Assert.That(phaseDecisionTitle, Is.EqualTo("PHASE 01 COMPLETE"));

            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            viewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(runtime, Is.Not.Null);
            Assert.That(viewModel, Is.Not.Null);

            runtime.SpeciesPreview.StopSimulation();
            var viewModelType = viewModel.GetType();
            viewModelType.GetProperty("DeveloperMode")?.SetValue(viewModel, true);
            viewModelType.GetProperty("RunTicksText")?.SetValue(viewModel, "4");
            viewModelType.GetProperty("PhaseLengthTicksText")?.SetValue(viewModel, "2");
            viewModelType.GetProperty("ContinuousPhasesEnabled")?.SetValue(viewModel, false);
            var applySettingsCommand = viewModelType.GetProperty("ApplySettingsCommand")?.GetValue(viewModel);
            applySettingsCommand?.GetType().GetMethod("Execute")?.Invoke(applySettingsCommand, new object[] { null });
            Assert.That(runtime.SpeciesPreview.ContinuousPhasesEnabled, Is.False);

            var startCommand = viewModelType.GetProperty("StartCommand")?.GetValue(viewModel);
            startCommand?.GetType().GetMethod("Execute")?.Invoke(startCommand, new object[] { null });
            timeout = Time.realtimeSinceStartup + 5f;
            while (runtime.SpeciesPreview.State != SpeciesPreviewState.Rewards
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(runtime.SpeciesPreview.State, Is.EqualTo(SpeciesPreviewState.Rewards));
            Assert.That(runtime.SpeciesPreview.Run.Status, Is.EqualTo(SimulationRunStatus.Complete));
        }
    }
}
