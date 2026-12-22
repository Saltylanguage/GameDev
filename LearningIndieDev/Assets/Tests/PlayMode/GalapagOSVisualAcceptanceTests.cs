using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SaltyGame.PlayModeTests
{
    [Category("Graphics")]
    public sealed class GalapagOSVisualAcceptanceTests
    {
        const string SceneName = "GalapagOSDesktopTest";
        const string DesktopCameraName = "GalapagOS Desktop Test Camera";
        const string SimulationCameraName = "GalapagOS Simulation View";
        const string CurrentDefaultSettingsKey = "SaltyGame.SpeciesSimulationPreview.DefaultSettings.v5";
        const string PreviousDefaultSettingsKey = "SaltyGame.SpeciesSimulationPreview.DefaultSettings.v4";
        const string LegacyDefaultSettingsKey = "SaltyGame.SpeciesSimulationPreview.DefaultSettings.v3";

        [UnityTest]
        public IEnumerator FieldEventsSelectAndKeepTheCorrectCreatureOrCarcass()
        {
            var output = TryGetVisualOutputDirectory();
            if (output != null)
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1920),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 1080), false);
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            var preview = runtime.SpeciesPreview;
            preview.PauseSimulation();
            var camera = GameObject.Find("Prototype Camera");
            var board = camera.GetComponent("SaltyGame.VM_SimulationBoard");
            var shell = camera.GetComponent("SaltyGame.VM_SimulationShell");
            var rabbitId = new SpeciesId("rabbit");
            var run = preview.Run;
            var cells = run.Cells;
            var rabbit = cells.Topology.PlayableCoordinates.First(cell => cells.GetCell(cell.x, cell.y).SpeciesId == rabbitId);
            var creature = cells.GetCell(rabbit.x, rabbit.y);
            var foxCell = cells.Topology.PlayableCoordinates.First(cell => cells.GetCell(cell.x, cell.y).SpeciesId == new SpeciesId("fox"));
            var fox = cells.GetCell(foxCell.x, foxCell.y);
            var carcass = cells.Topology.PlayableCoordinates.First(cell => !cells.GetCell(cell.x, cell.y).IsCreature);
            var dead = new SpeciesCell(rabbitId);
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var clear = shell.GetType().GetMethod("ClearEventReaction", instance);
            shell.GetType().GetMethod("PresentFoxHuntReaction", instance).Invoke(shell, null);
            var metrics = run.Metrics;
            var metricsType = metrics.GetType();
            var metricsTick = metricsType.GetField("currentTick", instance);
            var recordDeath = metricsType.GetMethod("RecordDeath", instance);
            metricsTick.SetValue(metrics, run.Tick + 1);
            metricsType.GetMethod("RecordBirth", instance).Invoke(metrics, new object[]
            {
                rabbitId, dead.EntityId, carcass.x, carcass.y, -1, -1, creature.EntityId, carcass.x, carcass.y,
            });
            recordDeath.Invoke(metrics, new object[]
            {
                dead, carcass.x, carcass.y, SpeciesDeathCause.Combat, 0, false, fox,
            });
            var next = cells.Copy();
            next.SetCell(carcass.x, carcass.y, next.GetCell(carcass.x, carcass.y).WithMeatResource(rabbitId, 7));
            AdvancePausedRun(run, next, preview.StepInterval);
            yield return null;

            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var window = content.FindName("SimulationWindow") as Noesis.HeaderedContentControl;
            var panel = window.Content as Noesis.FrameworkElement;
            var habitat = (Noesis.StackPanel)(content.FindName("SimulationHabitatOverview") ?? panel.FindName("SimulationHabitatOverview"));
            var feed = (Noesis.ListBox)(content.FindName("HabitatFieldUpdates") ?? panel.FindName("HabitatFieldUpdates"));
            var coverage = (Noesis.TextBlock)(content.FindName("HabitatCoverageText") ?? panel.FindName("HabitatCoverageText"));
            var habitatButton = (Noesis.Button)(content.FindName("ReturnToHabitatButton") ?? panel.FindName("ReturnToHabitatButton"));
            var carcassCard = (Noesis.Border)(content.FindName("CarcassInspectionCard") ?? panel.FindName("CarcassInspectionCard"));
            var eventDetails = (Noesis.Border)(content.FindName("SelectedFieldUpdateDetails") ?? panel.FindName("SelectedFieldUpdateDetails"));
            Assert.That(habitat.IsVisible, Is.True);
            var snapshot = (SimulationBoardSnapshot)GetProperty(board, "Snapshot");
            Assert.That(coverage.Text, Does.Contain($"{snapshot.PlayableCellCount} land tiles"));
            Assert.That(feed.Items.Count, Is.EqualTo(2), "A generic reaction must not enter the species log.");
            var deathEvent = feed.Items.Cast<object>().Single(item => Equals(GetProperty(item, "Kind"), "Death"));
            var birthEvent = feed.Items.Cast<object>().Single(item => Equals(GetProperty(item, "Kind"), "Birth"));
            Assert.That(GetProperty(deathEvent, "IsPlayerLoss"), Is.True);
            Assert.That(GetProperty(deathEvent, "TargetsRabbit"), Is.False);
            Assert.That(GetProperty(birthEvent, "TargetsRabbit"), Is.True);
            if (output != null)
                yield return CaptureCamera(output, "habitat-field-updates", camera.GetComponent<Camera>());

            var ui = Noesis.View.Find(content);
            PressKey(ui, Noesis.Key.Tab);
            yield return null;
            Assert.That(habitat.IsVisible, Is.False);
            Assert.That(GetProperty(shell, "SelectedFieldUpdate"), Is.SameAs(deathEvent));
            Assert.That(feed.SelectedItem, Is.SameAs(deathEvent));
            Assert.That(board.GetType().GetProperty("RelatedCreatureId", instance).GetValue(board), Is.EqualTo(fox.EntityId));
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.False);
            Assert.That(GetProperty(board, "InspectionText"), Does.Contain("CARCASS").And.Contain("Food 7"));
            Assert.That(carcassCard.IsVisible, Is.True);
            var deathRow = (Noesis.ListBoxItem)feed.ItemContainerGenerator.ContainerFromItem(deathEvent);
            deathRow.ApplyTemplate();
            var selectedSurface = (Noesis.Border)deathRow.Template.FindName("FieldUpdateSurface", deathRow);
            var arrow = (Noesis.Path)deathRow.Template.FindName("FieldUpdateArrow", deathRow);
            Assert.That(deathRow.IsSelected, Is.True);
            Assert.That(selectedSurface.Background, Is.SameAs(content.FindResource("Simulation.FieldDeathSurface")));
            Assert.That(((Noesis.Border)deathRow.Template.FindName("FieldUpdateLossAccent", deathRow)).IsVisible, Is.True);
            Assert.That(arrow.IsVisible, Is.True);
            Assert.That(arrow.Fill, Is.SameAs(content.FindResource("Simulation.FieldSelectionAccent")));
            Assert.That(selectedSurface.BorderBrush, Is.SameAs(arrow.Fill));
            const string reducedMotionKey = "GalapagOS.ReducedMotion";
            var hadMotionPreference = PlayerPrefs.HasKey(reducedMotionKey);
            var motionPreference = PlayerPrefs.GetInt(reducedMotionKey);
            try
            {
                PlayerPrefs.SetInt(reducedMotionKey, 0);
                var initialY = arrow.Margin.Top;
                var deadline = Time.realtimeSinceStartup + 1f;
                while (Mathf.Approximately(arrow.Margin.Top, initialY) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(arrow.Margin.Top, Is.Not.EqualTo(initialY), "The selected pixel arrow should bob.");

                PlayerPrefs.SetInt(reducedMotionKey, 1);
                yield return null;
                Assert.That(arrow.IsVisible, Is.True);
                Assert.That(arrow.Margin.Top, Is.Zero, "Reduced motion should stop the pulse and leave the marker visible.");
            }
            finally
            {
                if (hadMotionPreference) PlayerPrefs.SetInt(reducedMotionKey, motionPreference);
                else PlayerPrefs.DeleteKey(reducedMotionKey);
            }
            if (output != null)
                yield return CaptureCamera(output, "selected-death-and-carcass", camera.GetComponent<Camera>());

            PressKey(ui, Noesis.Key.Tab);
            yield return null;
            Assert.That(GetProperty(shell, "SelectedFieldUpdate"), Is.SameAs(birthEvent));
            Assert.That(GetProperty(board, "SelectedX"), Is.EqualTo(rabbit.x));
            Assert.That(GetProperty(board, "SelectedY"), Is.EqualTo(rabbit.y));
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.True);
            var ledger = (content.FindName("FieldLedgerScroll") ?? panel.FindName("FieldLedgerScroll")) as Noesis.ScrollViewer;
            var tracking = (content.FindName("TrackCreatureButton") ?? panel.FindName("TrackCreatureButton")) as Noesis.Button;
            var zoom = (content.FindName("BoardZoomControls") ?? panel.FindName("BoardZoomControls")) as Noesis.FrameworkElement;
            Assert.That(ledger, Is.Not.Null);
            Assert.That(tracking, Is.Not.Null);
            Assert.That(zoom, Is.Not.Null);
            var viewportBottom = ledger.PointToScreen(new Noesis.Point(0, ledger.ActualHeight)).Y;
            Assert.That(ledger.VerticalOffset, Is.Zero);
            Assert.That(tracking.PointToScreen(new Noesis.Point(0, tracking.ActualHeight)).Y, Is.LessThanOrEqualTo(viewportBottom));
            Assert.That(viewportBottom, Is.LessThan(zoom.PointToScreen(new Noesis.Point(0, 0)).Y));
            Assert.That(tracking.PointToScreen(new Noesis.Point(0, 0)).Y,
                Is.GreaterThanOrEqualTo(ledger.PointToScreen(new Noesis.Point(0, 0)).Y));
            ExecuteCommand(tracking.Command);
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.False);
            ExecuteCommand(tracking.Command);
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.True);

            if (output != null)
            {
                yield return CaptureCamera(output, "selected-birth-and-follow", camera.GetComponent<Camera>());
            }

            PressKey(ui, Noesis.Key.Tab);
            Assert.That(GetProperty(shell, "SelectedFieldUpdate"), Is.SameAs(deathEvent), "Tab wraps to the newest entry.");
            yield return null;
            var changed = run.Cells.Copy();
            changed.SetCell(carcass.x, carcass.y, new SpeciesCell(rabbitId));
            AdvancePausedRun(run, changed, preview.StepInterval);
            yield return null;
            Assert.That(feed.SelectedItem, Is.SameAs(deathEvent));
            Assert.That(GetProperty(board, "HasSelection"), Is.False, "A stale carcass event must not select a new occupant.");
            Assert.That(carcassCard.IsVisible, Is.False);
            metricsTick.SetValue(metrics, run.Tick + 1);
            recordDeath.Invoke(metrics, new object[]
            {
                new SpeciesCell(rabbitId), carcass.x, carcass.y, SpeciesDeathCause.Starvation, 0, false, default(SpeciesCell),
            });
            AdvancePausedRun(run, run.Cells.Copy(), preview.StepInterval);
            yield return null;
            Assert.That(feed.SelectedItem, Is.SameAs(deathEvent), "New entries must preserve the current event selection.");
            feed.SelectedIndex = 0;
            yield return null;
            Assert.That(GetProperty(feed.SelectedItem, "Message"), Does.Contain("died of starvation"));
            Assert.That(eventDetails.IsVisible, Is.True);
            Assert.That(GetProperty(board, "HasSelection"), Is.False, "An informational event should open its details without tracking an unrelated animal.");
            ExecuteCommand(habitatButton.Command);
            clear.Invoke(shell, null);
            yield return null;
            Assert.That(habitat.IsVisible, Is.True);
            Assert.That(GetProperty(board, "HasSelection"), Is.False);
            Assert.That(feed.SelectedItem, Is.Null);
            Assert.That(feed.Items.Count, Is.EqualTo(3), "Expiring a notification leaves the recent field updates in place.");

            var eventTick = run.Tick + 1;
            metricsTick.SetValue(metrics, eventTick);
            var recordCue = metricsType.GetMethod("RecordActionCue", instance);
            recordCue.Invoke(metrics, new object[]
                { SimulationActionKind.Ate, rabbit.x, rabbit.y, creature, default(SpeciesCell) });
            recordCue.Invoke(metrics, new object[]
                { SimulationActionKind.AteWhileStarving, rabbit.x, rabbit.y, creature, default(SpeciesCell) });
            var progress = run.GetType().GetProperty("CreatureProgression", instance).GetValue(run);
            var cueTicks = (IDictionary)progress.GetType().GetField("cueTicks", instance).GetValue(progress);
            cueTicks[(creature.EntityId, CreatureBoardCue.Pairing)] = eventTick;
            AdvancePausedRun(run, run.Cells.Copy(), preview.StepInterval);
            yield return null;

            var food = feed.Items.Cast<object>().Single(item => Equals(GetProperty(item, "Kind"), "Ate"));
            Assert.That(GetProperty(food, "Message"), Does.Contain("found food while starving"));
            var mating = feed.Items.Cast<object>().Single(item => Equals(GetProperty(item, "Kind"), "Mating"));
            feed.ScrollIntoView(mating);
            yield return null;
            var matingRow = (Noesis.ListBoxItem)feed.ItemContainerGenerator.ContainerFromItem(mating);
            Assert.That(matingRow, Is.Not.Null);
            matingRow.ApplyTemplate();
            var matingSurface = (Noesis.Border)matingRow.Template.FindName("FieldUpdateSurface", matingRow);
            var matingBrush = content.FindResource("Simulation.FieldMatingSurface");
            Assert.That(matingSurface.Background, Is.SameAs(matingBrush));
            if (output != null)
                yield return CaptureCamera(output, "field-update-colors", camera.GetComponent<Camera>());
            feed.SelectedItem = mating;
            yield return null;
            Assert.That(matingSurface.Background, Is.SameAs(matingBrush));
            shell.GetType().GetMethod("ResetRunActivity", instance).Invoke(shell, null);
            yield return null;
            Assert.That(feed.Items.Count, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SimulationWindowMaximizesAndRestoresWithoutResettingTheRun()
        {
            var output = TryGetVisualOutputDirectory();
            if (output != null)
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1920),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 1080), false);
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.PauseSimulation();
            var run = preview.Run;
            var tick = run.Tick;
            var camera = GameObject.Find("Prototype Camera");
            var shell = camera.GetComponent("SaltyGame.VM_SimulationShell");
            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var window = (Noesis.HeaderedContentControl)content.FindName("SimulationWindow");
            var panel = (Noesis.FrameworkElement)window.Content;
            var board = (Noesis.FrameworkElement)(content.FindName("SimulationBoard") ?? panel.FindName("SimulationBoard"));
            var topStrip = (Noesis.FrameworkElement)panel.FindName("SimulationTopStrip");
            var ledger = (Noesis.FrameworkElement)panel.FindName("FieldLedgerPanel");
            var controlBar = (Noesis.FrameworkElement)panel.FindName("SimulationControlBar");
            var surface = (Noesis.FrameworkElement)content.FindName("SimulationDesignSurface");
            window.ApplyTemplate();
            var maximize = (Noesis.Button)window.Template.FindName("MaximizeWindowButton", window);
            Assert.That(maximize, Is.Not.Null);
            Assert.That(maximize.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
            Assert.That(window.Margin.Left, Is.GreaterThan(0f));
            var boardWidth = board.ActualWidth;
            var boardHeight = board.ActualHeight;
            if (output != null)
                yield return CaptureCamera(output, "simulation-window-restored", camera.GetComponent<Camera>());

            ExecuteCommand(maximize.Command);
            yield return null;
            yield return null;
            Assert.That(GetProperty(shell, "IsWindowMaximized"), Is.EqualTo(true));
            Assert.That(window.Margin.Left, Is.Zero);
            Assert.That(window.ActualWidth, Is.EqualTo(surface.ActualWidth).Within(1f));
            Assert.That(window.ActualHeight, Is.EqualTo(surface.ActualHeight).Within(1f));
            var windowEdge = window.PointToScreen(new Noesis.Point(window.ActualWidth, window.ActualHeight));
            var viewportEdge = content.PointToScreen(new Noesis.Point(content.ActualWidth, content.ActualHeight));
            var viewportOrigin = content.PointToScreen(new Noesis.Point(0, 0));
            var boardOrigin = board.PointToScreen(new Noesis.Point(0, 0));
            var boardEdge = board.PointToScreen(new Noesis.Point(board.ActualWidth, board.ActualHeight));
            var ledgerOrigin = ledger.PointToScreen(new Noesis.Point(0, 0));
            var ledgerEdge = ledger.PointToScreen(new Noesis.Point(ledger.ActualWidth, ledger.ActualHeight));
            var controlBarOrigin = controlBar.PointToScreen(new Noesis.Point(0, 0));
            var controlBarEdge = controlBar.PointToScreen(new Noesis.Point(controlBar.ActualWidth, controlBar.ActualHeight));
            Assert.That(windowEdge.X, Is.EqualTo(viewportEdge.X).Within(2f));
            Assert.That(windowEdge.Y, Is.EqualTo(viewportEdge.Y).Within(2f));
            Assert.That(boardOrigin.X, Is.EqualTo(viewportOrigin.X).Within(2f));
            Assert.That(boardOrigin.Y, Is.EqualTo(topStrip.PointToScreen(new Noesis.Point(0, topStrip.ActualHeight)).Y).Within(2f));
            Assert.That(boardEdge.X, Is.EqualTo(ledgerOrigin.X).Within(2f));
            Assert.That(ledgerEdge.X, Is.EqualTo(viewportEdge.X).Within(2f));
            Assert.That(boardEdge.Y, Is.EqualTo(controlBarOrigin.Y).Within(2f));
            Assert.That(ledgerEdge.Y, Is.EqualTo(controlBarOrigin.Y).Within(2f));
            Assert.That(controlBarOrigin.X, Is.EqualTo(viewportOrigin.X).Within(2f));
            Assert.That(controlBarEdge.X, Is.EqualTo(viewportEdge.X).Within(2f));
            Assert.That(controlBarEdge.Y, Is.EqualTo(viewportEdge.Y).Within(2f));
            Assert.That(board.ActualWidth, Is.GreaterThan(boardWidth));
            Assert.That(board.ActualHeight, Is.GreaterThan(boardHeight));
            Assert.That(preview.Run, Is.SameAs(run));
            Assert.That(run.Tick, Is.EqualTo(tick));
            if (output != null)
                yield return CaptureCamera(output, "simulation-window-maximized", camera.GetComponent<Camera>());

            ExecuteCommand(GetProperty(shell, "ResetZoomCommand"));
            yield return null;
            var overviewOrigin = board.PointToScreen(new Noesis.Point(0, 0));
            var overviewEdge = board.PointToScreen(new Noesis.Point(board.ActualWidth, board.ActualHeight));
            Assert.That(overviewOrigin.X, Is.EqualTo(boardOrigin.X).Within(1f));
            Assert.That(overviewOrigin.Y, Is.EqualTo(boardOrigin.Y).Within(1f));
            Assert.That(overviewEdge.X, Is.EqualTo(boardEdge.X).Within(1f));
            Assert.That(overviewEdge.Y, Is.EqualTo(boardEdge.Y).Within(1f));
            Assert.That(ledger.PointToScreen(new Noesis.Point(0, 0)), Is.EqualTo(ledgerOrigin));
            Assert.That(controlBar.PointToScreen(new Noesis.Point(0, 0)), Is.EqualTo(controlBarOrigin));
            if (output != null)
                yield return CaptureCamera(output, "simulation-window-maximized-overview", camera.GetComponent<Camera>());

            ExecuteCommand(maximize.Command);
            yield return null;
            Assert.That(window.Margin.Left, Is.GreaterThan(0f));
            Assert.That(board.ActualWidth, Is.EqualTo(boardWidth).Within(1f));
            Assert.That(board.ActualHeight, Is.EqualTo(boardHeight).Within(1f));
        }

        [UnityTest]
        public IEnumerator CreatureTimingAndProgressAppearInTheRabbitInspector()
        {
            var output = TryGetVisualOutputDirectory();
            if (output != null)
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1920),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 1080), false);
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            Assert.That(preview.TryApplyContinuousPhases(true, "100", out var error), Is.True, error);
            preview.StartSimulation();
            preview.PauseSimulation();
            var camera = GameObject.Find("Prototype Camera");
            var board = camera.GetComponent("SaltyGame.VM_SimulationBoard");
            var rabbit = new SpeciesId("rabbit");
            var run = preview.Run;
            var position = run.Cells.Topology.PlayableCoordinates.First(cell => run.Cells.GetCell(cell.x, cell.y).SpeciesId == rabbit);
            var creature = run.Cells.GetCell(position.x, position.y);
            Assert.That(run.TryGetCreatureExperience(rabbit, creature.EntityId, out _), Is.True);
            foreach (var cell in run.Cells.Topology.PlayableCoordinates)
            {
                var other = run.Cells.GetCell(cell.x, cell.y);
                if (other.IsCreature && other.EntityId != creature.EntityId)
                    run.Cells.SetCell(cell.x, cell.y, other.WithoutEntity());
            }
            var mateId = new SpeciesCell(rabbit).EntityId;
            var withGestation = typeof(SpeciesCell).GetMethod("WithGestation", BindingFlags.Instance | BindingFlags.NonPublic);
            var gestationType = withGestation.GetParameters()[0].ParameterType;
            var incubation = gestationType.GetConstructors().Single().Invoke(new object[] { 13, 1, mateId, 0, 24 });
            var fed = creature.WithEntity(rabbit, creature.Health, creature.Energy, creature.Age,
                foodEaten: 1, foodReserve: creature.FoodReserve, isAlpha: creature.IsAlpha);
            run.Cells.SetCell(position.x, position.y, (SpeciesCell)withGestation.Invoke(fed, new[] { incubation }));
            var progress = typeof(SimulationRunState).GetProperty("CreatureProgression",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(run);
            progress.GetType().GetMethod("ObservePairing").Invoke(progress, new object[] { creature.EntityId, mateId });
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            yield return null;

            // Seed established relationships for the binding check. Simulation tests exercise how bonds are earned.
            var neighborId = new SpeciesCell(rabbit).EntityId;
            var parentId = new SpeciesCell(rabbit).EntityId;
            var lineage = typeof(SimulationRunState).GetMethod("GetPlayedSpeciesLineage",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(run, null);
            lineage.GetType().GetMethod("RecordPairing").Invoke(lineage, new object[] { creature.EntityId, mateId });
            lineage.GetType().GetMethod("RecordShelterDenied").Invoke(lineage, new object[] { creature.EntityId, neighborId });
            lineage.GetType().GetMethod("RecordBirth").Invoke(lineage, new object[] { creature.EntityId, parentId, 0L });

            position = run.Cells.Topology.PlayableCoordinates.Single(cell => run.Cells.GetCell(cell.x, cell.y).EntityId == creature.EntityId);
            Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board, new object[] { position.x, position.y }), Is.True);
            yield return null;

            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var panel = (Noesis.FrameworkElement)((Noesis.HeaderedContentControl)content.FindName("SimulationWindow")).Content;
            var names = GetCreatureNameLibrary(board);
            var label = (Noesis.TextBlock)(content.FindName("CreatureExperienceText") ?? panel.FindName("CreatureExperienceText"));
            var bar = (Noesis.ProgressBar)(content.FindName("CreatureExperienceProgress") ?? panel.FindName("CreatureExperienceProgress"));
            var history = (Noesis.TextBlock)(content.FindName("CreatureExperienceHistory") ?? panel.FindName("CreatureExperienceHistory"));
            var relationships = (Noesis.TextBlock)(content.FindName("CreatureRelationshipsText") ?? panel.FindName("CreatureRelationshipsText"));
            var bonds = (Noesis.Expander)(content.FindName("CreatureBondsDisclosure") ?? panel.FindName("CreatureBondsDisclosure"));
            bonds.ApplyTemplate();
            var bondDetails = (Noesis.ContentPresenter)bonds.Template.FindName("Details", bonds);
            Assert.That(bondDetails.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
            var timing = (Noesis.TextBlock)(content.FindName("CreatureTimingText") ?? panel.FindName("CreatureTimingText"));
            var timingBar = (Noesis.ProgressBar)(content.FindName("CreatureTimingProgress") ?? panel.FindName("CreatureTimingProgress"));
            Assert.That(label.Text, Does.Contain("LEVEL 1").And.Contain("2/5 XP"));
            Assert.That(bar.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
            Assert.That(history.Text, Does.Contain("First forage").And.Contain("+2 XP"));
            Assert.That(relationships.Text, Does.Contain($"Mate {names.GetName(rabbit, mateId)} · Liked")
                .And.Contain("Paired successfully"));
            Assert.That(relationships.Text, Does.Contain($"Acquaintance {names.GetName(rabbit, neighborId)} · Disliked")
                .And.Contain("Couldn't use their private burrow")
                .And.Contain($"Parent {names.GetName(rabbit, parentId)} · Neutral"));
            Assert.That(timing.Text, Is.EqualTo("Litter due in 12 ticks"));
            Assert.That(timingBar.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
            Assert.That(timingBar.Value, Is.EqualTo(0.5).Within(0.001));
            Assert.That(run.GetCreatureBoardCues(creature.EntityId), Is.EqualTo(CreatureBoardCue.Pairing));
            if (output != null)
            {
                label.BringIntoView();
                yield return null;
                yield return CaptureCamera(output, "rabbit-event-timing-inspector", camera.GetComponent<Camera>());
            }
            bonds.IsExpanded = true;
            yield return null;
            Assert.That(bondDetails.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
            if (output != null)
                yield return CaptureCamera(output, "rabbit-creature-card-bonds", camera.GetComponent<Camera>());
            Assert.That(timing.Text, Is.EqualTo("Litter due in 12 ticks"), "The paused board keeps the same timer.");
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.True);
            for (var tick = 0; tick < 4; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            yield return null;
            Assert.That(timing.Text, Is.EqualTo("Litter due in 8 ticks"));
            Assert.That(timingBar.Value, Is.EqualTo(2d / 3d).Within(0.001));

            progress.GetType().GetMethod("RecordLitter").Invoke(progress, new object[] { creature, mateId });
            for (var tick = 0; tick < 3; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            yield return null;
            Assert.That(label.Text, Does.Contain("LEVEL 2").And.Contain("6/12 XP"));
            Assert.That(bar.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
            Assert.That(bar.Value, Is.EqualTo(0.5).Within(0.001));
            Assert.That(timing.Text, Is.EqualTo("Litter due in 5 ticks"));
            Assert.That(timingBar.Visibility, Is.EqualTo(Noesis.Visibility.Visible));

            position = run.Cells.Topology.PlayableCoordinates.Single(cell =>
                run.Cells.GetCell(cell.x, cell.y).EntityId == creature.EntityId);
            var current = run.Cells.GetCell(position.x, position.y);
            var injured = current.WithEntity(rabbit, 1, current.Energy, current.Age, current.FoodEaten, current.FoodReserve);
            var shortLitter = gestationType.GetConstructors().Single().Invoke(new object[] { 3, 1, mateId, 0, 5 });
            var next = run.Cells.Copy();
            next.SetCell(position.x, position.y, (SpeciesCell)withGestation.Invoke(injured, new[] { shortLitter }));
            AdvancePausedRun(run, next, preview.StepInterval);
            yield return null;
            Assert.That(timing.Text, Is.EqualTo("Litter due in 3 ticks"));
            Assert.That(timingBar.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
            Assert.That(GetProperty(board, "CreatureHealthHearts"), Is.EqualTo(new[] { true, false }));
            if (output != null)
                yield return CaptureCamera(output, "creature-card-short-ranges", camera.GetComponent<Camera>());

            var beginTick = progress.GetType().GetMethod("BeginTick");
            var completeMating = progress.GetType().GetMethod("TryCompleteMating");
            const int half = 4;
            var courtingPartner = new SpeciesCell(rabbit, energy: 10);
            for (var elapsed = 0; elapsed <= half; elapsed++)
            {
                beginTick.Invoke(progress, new object[] { run.Tick + 1 - half + elapsed });
                Assert.That(completeMating.Invoke(progress, new object[] { creature.EntityId, courtingPartner.EntityId }), Is.False);
            }
            next = run.Cells.Copy();
            next.SetCell(position.x, position.y, (SpeciesCell)withGestation.Invoke(injured, new[] { Activator.CreateInstance(gestationType) }));
            var matePosition = next.Topology.PlayableCoordinates.First(point =>
                next.GetCell(point.x, point.y).IsPassable && !next.GetCell(point.x, point.y).IsCreature);
            next.SetCell(matePosition.x, matePosition.y, courtingPartner);
            AdvancePausedRun(run, next, preview.StepInterval);
            yield return null;
            Assert.That(timing.Text, Does.StartWith("Attraction · ").And.EndWith($"{half} ticks left"));
            Assert.That(timingBar.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
            Assert.That(timingBar.Value, Is.EqualTo(0.5d).Within(0.001));
            if (output != null)
            {
                timing.BringIntoView();
                yield return null;
                yield return CaptureCamera(output, "mating-progress-inspector", camera.GetComponent<Camera>());
            }

            progress.GetType().GetMethod("ClearBoardEvents").Invoke(progress, null);
            var foxPosition = run.Cells.Topology.PlayableCoordinates
                .Where(cell => !run.Cells.GetCell(cell.x, cell.y).IsCreature)
                .OrderBy(cell => Mathf.Abs(cell.x - position.x) + Mathf.Abs(cell.y - position.y)).First();
            var foxSpecies = new SpeciesId("fox");
            var starvingEnergy = preview.ActiveSpeciesRules[foxSpecies].StarvingEnergyThreshold;
            Assert.That(starvingEnergy, Is.GreaterThan(0));
            var fox = new SpeciesCell(foxSpecies, energy: starvingEnergy + 1);
            var foxWithCriticalHunger = fox.WithEntity(foxSpecies, fox.Health, starvingEnergy, fox.Age,
                fox.FoodEaten, fox.FoodReserve, fox.IsAlpha, entityId: fox.EntityId);
            var activity = (Noesis.TextBlock)(content.FindName("CreatureActivityText") ?? panel.FindName("CreatureActivityText"));
            var observeHunt = progress.GetType().GetMethod("ObserveHunt");
            var completeTick = progress.GetType().GetMethod("CompleteTick");
            for (var elapsed = 0; elapsed <= 6; elapsed++)
            {
                next = run.Cells.Copy();
                next.SetCell(foxPosition.x, foxPosition.y, elapsed == 3 ? foxWithCriticalHunger : fox);
                var nextTick = run.Tick + 1;
                beginTick.Invoke(progress, new object[] { nextTick });
                observeHunt.Invoke(progress, new object[] { fox.EntityId, creature.EntityId });
                completeTick.Invoke(progress, new object[] { run.Cells, next, preview.ActiveSpeciesRules, nextTick, null, null });
                AdvancePausedRun(run, next, preview.StepInterval);
                yield return null;
                if (elapsed == 0)
                {
                    Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board, new object[] { foxPosition.x, foxPosition.y }), Is.True);
                    yield return null;
                }
                if (elapsed % 3 != 0) continue;
                var (title, icon, fileName) = elapsed switch
                {
                    0 => ("Sniffing around", "Searching", "fox-sniffing"),
                    3 => ("Spotted prey!", "Alert", "fox-spotted-prey"),
                    _ => ("Preparing to strike", "Hunting", "fox-pursuit"),
                };
                Assert.That(timing.Text, Does.StartWith(title));
                var foxActivity = run.HasHabitatCoverAt(foxPosition.x, foxPosition.y) ? "Fox · In cover" : "Fox";
                Assert.That(activity.Text, Is.EqualTo(elapsed == 3 ? foxActivity + " · Starving" : foxActivity));
                Assert.That(GetProperty(board, "CreatureTimingIcon"), Is.EqualTo(icon));
                Assert.That(timingBar.Value, Is.EqualTo((double)elapsed / CreatureHuntTiming.AttackPreparationTicks).Within(0.001));
                if (output != null)
                {
                    timing.BringIntoView();
                    yield return null;
                    yield return CaptureCamera(output, fileName, camera.GetComponent<Camera>());
                }
            }

            var coveredPosition = run.Cells.Topology.PlayableCoordinates.First(point =>
                run.HasHabitatCoverAt(point.x, point.y) && !run.Cells.GetCell(point.x, point.y).IsCreature);
            next = run.Cells.Copy();
            next.SetCell(foxPosition.x, foxPosition.y, next.GetCell(foxPosition.x, foxPosition.y).WithoutEntity());
            next.SetCell(coveredPosition.x, coveredPosition.y, next.GetCell(coveredPosition.x, coveredPosition.y)
                .WithEntity(fox.SpeciesId, fox.Health, fox.Energy, fox.Age, fox.FoodEaten, fox.FoodReserve, entityId: fox.EntityId));
            AdvancePausedRun(run, next, preview.StepInterval);
            yield return null;
            Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board,
                new object[] { coveredPosition.x, coveredPosition.y }), Is.True);
            yield return null;
            Assert.That(activity.Text, Does.Contain("In cover"));
            if (output != null)
                yield return CaptureCamera(output, "creature-shrub-cover", camera.GetComponent<Camera>());
        }

        [UnityTest]
        public IEnumerator SimulationFeedbackIconsRenderAndExpireOnSimulationTicks()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            preview.StopSimulation();
            preview.StartSimulation();
            preview.PauseSimulation();
            var run = preview.Run;
            var camera = GameObject.Find("Prototype Camera");
            var boardModel = camera.GetComponent("SaltyGame.VM_SimulationBoard");
            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var panel = (Noesis.FrameworkElement)((Noesis.HeaderedContentControl)content.FindName("SimulationWindow")).Content;
            var board = (Noesis.FrameworkElement)(content.FindName("SimulationBoard") ?? panel.FindName("SimulationBoard"));
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

            var positions = new List<Vector2Int>();
            var center = new Vector2Int(run.Cells.Width / 2, run.Cells.Height / 2);
            foreach (var position in run.Cells.Topology.PlayableCoordinates.OrderBy(cell => Vector2Int.Distance(cell, center)))
            {
                var tile = run.Cells.GetCell(position.x, position.y);
                if (tile.IsCreature) run.Cells.SetCell(position.x, position.y, tile.WithoutEntity());
                if (positions.Count < 10 && positions.All(other => Vector2Int.Distance(other, position) >= 4))
                    positions.Add(position);
            }
            Assert.That(positions, Has.Count.EqualTo(10));

            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var parent = new SpeciesCell(rabbit, energy: 20).WithBehaviorState(SpeciesBehaviorState.Mating, 1);
            var child = new SpeciesCell(rabbit, energy: 12);
            SetAt(0, parent);
            SetAt(1, new SpeciesCell(fox, energy: 10).WithBehaviorState(SpeciesBehaviorState.Hunting, 1));
            SetAt(2, new SpeciesCell(rabbit, energy: 14).WithBehaviorState(SpeciesBehaviorState.Threatened, 1));
            SetAt(3, child);
            SetAt(9, new SpeciesCell(fox, energy: 10).WithBehaviorState(SpeciesBehaviorState.Hunting, 1)
                .WithTrackingTarget(child.EntityId, positions[3].x, positions[3].y, 5));

            var metrics = run.Metrics;
            var metricsType = typeof(SpeciesSimulationMetrics);
            metricsType.GetMethod("BeginTick", privateInstance).Invoke(metrics, new object[] { run.Tick + 1 });
            metricsType.GetMethod("RecordBirth", privateInstance).Invoke(metrics, new object[]
            {
                rabbit, parent.EntityId, positions[0].x, positions[0].y, -1, -1,
                child.EntityId, positions[3].x, positions[3].y,
            });
            metricsType.GetMethod("RecordDeath", privateInstance).Invoke(metrics, new object[]
            {
                new SpeciesCell(rabbit), positions[4].x, positions[4].y, SpeciesDeathCause.Combat, 0, false, default(SpeciesCell),
            });
            var record = metricsType.GetMethod("RecordActionCue", privateInstance);
            record.Invoke(metrics, new object[] { SimulationActionKind.Hit, positions[5].x, positions[5].y, parent, default(SpeciesCell) });
            record.Invoke(metrics, new object[] { SimulationActionKind.StoppedAttack, positions[6].x, positions[6].y, parent, default(SpeciesCell) });
            record.Invoke(metrics, new object[] { SimulationActionKind.Ate, positions[7].x, positions[7].y, parent, default(SpeciesCell) });
            record.Invoke(metrics, new object[] { SimulationActionKind.ReproductiveDrive, positions[8].x, positions[8].y, parent, default(SpeciesCell) });
            AdvanceFixture(4);
            yield return null;
            yield return null;

            var names = new[] { "Mating", "Searching", "Alert", "Birth", "Death", "Hit", "StoppedAttack", "Ate", "ReproductiveDrive", "Hunting" };
            Assert.That(VisibleIcons(), Is.EquivalentTo(names));
            foreach (var name in names.Concat(new[] { "Burrowing", "Escape", "LevelUp", "QuickStride" }))
                Assert.That(board.TryFindResource($"GalapagOS.Image.Simulation.Event.{name}"), Is.InstanceOf<Noesis.BitmapImage>(), name);

            var output = TryGetVisualOutputDirectory();
            if (output != null)
            {
                yield return CaptureCamera(output, "simulation-feedback-icons", camera.GetComponent<Camera>());
                var rendered = (System.Collections.IDictionary)board.GetType().GetField("feedbackImages", privateInstance).GetValue(board);
                Assert.That(rendered.Keys.Cast<object>().Select(key => key.ToString()), Is.SupersetOf(names));
            }
            Assert.That(VisibleIcons(), Is.EquivalentTo(names), "Pausing holds the board cues.");
            AdvanceFixture(9);
            yield return null;
            yield return null;
            Assert.That(VisibleIcons(), Is.EquivalentTo(new[] { "Mating", "Searching", "Alert", "Hunting" }));

            void AdvanceFixture(int ticks)
            {
                run.Resume();
                for (var i = 0; i < ticks; i++) run.Advance(run.Cells.Copy(), 0.2f);
                run.Pause();
            }

            void SetAt(int index, SpeciesCell creature) =>
                run.Cells.SetCell(positions[index].x, positions[index].y, creature);

            IEnumerable<string> VisibleIcons()
            {
                var list = (System.Collections.IEnumerable)boardModel.GetType().GetProperty("EventIcons", privateInstance).GetValue(boardModel);
                return list.Cast<object>().Select(item => GetProperty(item, "Icon").ToString()).ToArray();
            }
        }

        [UnityTest]
        public IEnumerator FixedCrossRendersAndInspectsOnlyPlayableCells()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            Assert.That(runtime, Is.Not.Null);
            var preview = runtime.SpeciesPreview;
            preview.StopSimulation();
            var originalScenarios = preview.ScenarioOptions.ToArray();
            var originalSelection = preview.SelectedScenarioIndex;
            var scenario = UnityEngine.Object.Instantiate(preview.SelectedScenario);
            try
            {
                JsonUtility.FromJsonOverwrite(
                    $"{{\"height\":40,\"mapLayout\":{{\"shape\":{(int)MapTopologyDefinition.FixedShape.Cross}}}}}", scenario);
                preview.ConfigureScenarioOptions(new[] { scenario });
                Assert.That(preview.TrySelectScenario(0, out var message), Is.True, message);
                preview.StartSimulation();
                preview.PauseSimulation();
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                yield return null;
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                yield return null;

                var camera = GameObject.Find("Prototype Camera");
                var board = camera.GetComponent("SaltyGame.VM_SimulationBoard");
                var snapshot = (SimulationBoardSnapshot)GetProperty(board, "Snapshot");
                Assert.That(snapshot.Width, Is.EqualTo(40));
                Assert.That(snapshot.Height, Is.EqualTo(40));
                Assert.That(snapshot.Tick, Is.EqualTo(preview.Run.Tick));
                Assert.That(snapshot.Tick, Is.GreaterThanOrEqualTo(2));
                Assert.That(snapshot.TryGetCell(0, 0, out _), Is.False);

                var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
                var window = content.FindName("SimulationWindow") as Noesis.HeaderedContentControl;
                var boardElement = (Noesis.UIElement)(content.FindName("SimulationBoard")
                    ?? (window?.Content as Noesis.FrameworkElement)?.FindName("SimulationBoard"));
                Assert.That(boardElement, Is.Not.Null);
                boardElement.RaiseEvent(new Noesis.KeyEventArgs(boardElement, Noesis.UIElement.KeyDownEvent,
                    Noesis.Key.Right, Noesis.KeyStates.Down));
                var selectedX = (int)GetProperty(board, "SelectedX");
                var selectedY = (int)GetProperty(board, "SelectedY");
                Assert.That(snapshot.TryGetCell(selectedX, selectedY, out _), Is.True);
                boardElement.RaiseEvent(new Noesis.KeyEventArgs(boardElement, Noesis.UIElement.KeyDownEvent,
                    Noesis.Key.Left, Noesis.KeyStates.Down));
                Assert.That(GetProperty(board, "SelectedX"), Is.EqualTo(selectedX));
                Assert.That(GetProperty(board, "SelectedY"), Is.EqualTo(selectedY));

                var selectCell = board.GetType().GetMethod("SelectCell");
                Assert.That(selectCell.Invoke(board, new object[] { 0, 0 }), Is.False);
                Assert.That(selectCell.Invoke(board, new object[] { 0, 20 }), Is.True);
                var output = TryGetVisualOutputDirectory();
                if (output != null)
                {
                    yield return CaptureCamera(output, "bev-ticket-2-wrapped-cross", camera.GetComponent<Camera>());
                }

                var trackButton = (content.FindName("TrackCreatureButton")
                    ?? (window?.Content as Noesis.FrameworkElement)?.FindName("TrackCreatureButton")) as Noesis.Button;
                Assert.That(trackButton, Is.Not.Null);
                yield return TrackSameCreatureAcrossRowSeam(preview, board, trackButton, camera.GetComponent<Camera>(), output,
                    sourceX: 0, arrivalX: snapshot.Width - 1, row: snapshot.Height / 2);
            }
            finally
            {
                preview.StopSimulation();
                preview.ConfigureScenarioOptions(originalScenarios, originalSelection);
                UnityEngine.Object.Destroy(scenario);
            }
        }

        internal static IEnumerator TrackSameCreatureAcrossRowSeam(
            SpeciesSimulationPreview preview, Component board, Noesis.Button button, Camera camera, string output,
            int sourceX, int arrivalX, int row)
        {
            var run = preview.Run;
            var initial = run.Cells.Copy(cell => cell.IsCreature ? SpeciesCell.Empty : cell);
            var rabbit = new SpeciesId("rabbit");
            var creature = new SpeciesCell(rabbit, energy: 10);
            initial.SetCell(sourceX, row, creature);
            initial.SetCell(arrivalX, row, SpeciesCell.Empty);
            AdvancePausedRun(run, initial, preview.StepInterval);
            yield return null;

            var select = board.GetType().GetMethod("SelectCell");
            Assert.That(select.Invoke(board, new object[] { arrivalX, row }), Is.True);
            Assert.That(button.Command.CanExecute(null), Is.False);
            Assert.That(select.Invoke(board, new object[] { sourceX, row }), Is.True);
            yield return null;
            Assert.That(button.Content, Is.EqualTo("Following"));
            var name = GetCreatureNameLibrary(board).GetName(rabbit, creature.EntityId);
            Assert.That(name, Is.Not.Null.And.Not.Empty);
            Assert.That(GetProperty(board, "CreatureTitle"), Is.EqualTo(name));
            if (output != null)
            {
                yield return CaptureCamera(output, "creature-tracking-before-wrap", camera);
            }

            var left = new GridPattern(new[] { Vector2Int.left });
            var empty = new GridPattern(Array.Empty<Vector2Int>());
            var rules = new Dictionary<SpeciesId, SpeciesRules>(preview.ActiveSpeciesRules)
            {
                [rabbit] = new SpeciesRules(2.7f, left, left, 0, empty, 0, left, null, empty, 0, 0f, 0),
            };
            var moved = SpeciesSimulation.Step(initial, rules, run.Seed);
            Assert.That(moved.GetCell(arrivalX, row).EntityId, Is.EqualTo(creature.EntityId));
            Assert.That(moved.GetCell(sourceX, row).IsCreature, Is.False);
            AdvancePausedRun(run, moved, preview.StepInterval);
            yield return null;

            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.True);
            Assert.That(GetProperty(board, "SelectedX"), Is.EqualTo(arrivalX));
            Assert.That(GetProperty(board, "SelectedY"), Is.EqualTo(row));
            Assert.That(GetProperty(board, "CreatureTitle"), Is.EqualTo(name));
            Assert.That(GetProperty(board, "CreatureIdentity"), Is.EqualTo($"Rabbit #{creature.EntityId}"));
            if (output != null)
            {
                yield return CaptureCamera(output, "creature-tracking-after-wrap", camera);
            }

            ExecuteCommand(button.Command);
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.False);
            Assert.That(GetProperty(board, "SelectedX"), Is.EqualTo(arrivalX));
            ExecuteCommand(button.Command);
            var replacement = moved.Copy();
            replacement.SetCell(arrivalX, row, new SpeciesCell(rabbit, energy: 10));
            AdvancePausedRun(run, replacement, preview.StepInterval);
            yield return null;
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.False);
            Assert.That(GetProperty(board, "HasSelection"), Is.False);
        }

        private static void AdvancePausedRun(SimulationRunState run, Grid<SpeciesCell> cells, float stepInterval)
        {
            run.Resume();
            run.Advance(cells, stepInterval);
            run.Pause();
        }

        [UnityTest]
        public IEnumerator SimulationHotkeysUseCurrentRunAndOptions()
        {
            var output = TryGetVisualOutputDirectory();
            if (output != null)
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1920),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 1080), false);
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;

            var preview = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>().SpeciesPreview;
            var camera = GameObject.Find("Prototype Camera");
            var shell = camera.GetComponent("SaltyGame.VM_SimulationShell");
            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var ui = Noesis.View.Find(content);
            var menu = (Noesis.Grid)content.FindName("SimulationOptions");
            var close = (Noesis.Button)content.FindName("CloseSimulationOptions");
            Assert.That(preview.State.ToString(), Is.EqualTo("Running"));

            ui.KeyDown(Noesis.Key.Space);
            Assert.That(preview.State.ToString(), Is.EqualTo("Paused"));
            ui.KeyDown(Noesis.Key.Space);
            Assert.That(preview.State.ToString(), Is.EqualTo("Paused"), "A held key must not toggle playback again.");
            ui.KeyUp(Noesis.Key.Space);

            foreach (var (key, speed, indicator) in new[]
            {
                (Noesis.Key.D4, 4f, "IsQuadSpeed"), (Noesis.Key.D3, 3f, "IsTripleSpeed"),
                (Noesis.Key.NumPad2, 2f, "IsDoubleSpeed"), (Noesis.Key.D1, 1f, "IsNormalSpeed"),
            })
            {
                PressKey(ui, key);
                Assert.That(preview.PlaybackSpeed, Is.EqualTo(speed));
                Assert.That(GetProperty(shell, indicator), Is.True);
                Assert.That(preview.State.ToString(), Is.EqualTo("Paused"));
            }

            PressKey(ui, Noesis.Key.Escape);
            Assert.That(menu.IsVisible, Is.True);
            yield return null;
            Assert.That(close.IsKeyboardFocused, Is.True);
            PressKey(ui, Noesis.Key.D4);
            Assert.That(preview.PlaybackSpeed, Is.EqualTo(1f));
            PressKey(ui, Noesis.Key.Tab);
            Assert.That(menu.IsKeyboardFocusWithin, Is.True);
            Assert.That(close.IsKeyboardFocused, Is.False);

            const string muteKey = "GalapagOS.Muted";
            var hadMutePreference = PlayerPrefs.HasKey(muteKey);
            var oldMute = PlayerPrefs.GetInt(muteKey);
            var oldVolume = AudioListener.volume;
            try
            {
                PressKey(ui, Noesis.Key.Space);
                Assert.That(PlayerPrefs.GetInt(muteKey), Is.EqualTo(1 - oldMute));
                Assert.That(AudioListener.volume, Is.EqualTo(oldMute == 0 ? 0f : PlayerPrefs.GetFloat("GalapagOS.MasterVolume", 0.8f)));
            }
            finally
            {
                if (hadMutePreference) PlayerPrefs.SetInt(muteKey, oldMute);
                else PlayerPrefs.DeleteKey(muteKey);
                PlayerPrefs.Save();
                AudioListener.volume = oldVolume;
            }

            PressKey(ui, Noesis.Key.Escape);
            Assert.That(menu.IsVisible, Is.False);
            Assert.That(preview.State.ToString(), Is.EqualTo("Paused"));

            PressKey(ui, Noesis.Key.Space);
            Assert.That(preview.State.ToString(), Is.EqualTo("Running"));
            PressKey(ui, Noesis.Key.Escape);
            Assert.That(menu.IsVisible, Is.True);
            Assert.That(preview.State.ToString(), Is.EqualTo("Paused"));
            yield return null;
            if (output != null)
                yield return CaptureCamera(output, "simulation-options", camera.GetComponent<Camera>());

            PressKey(ui, Noesis.Key.Space);
            Assert.That(menu.IsVisible, Is.False);
            Assert.That(preview.State.ToString(), Is.EqualTo("Running"));

            ExecuteCommand(GetProperty(shell, "EndCommand"));
            Assert.That(preview.State.ToString(), Is.EqualTo("Paused"));
            PressKey(ui, Noesis.Key.Space);
            Assert.That(preview.State.ToString(), Is.EqualTo("Paused"), "Space must not resume through confirmation.");
            ExecuteCommand(GetProperty(shell, "CancelEndConfirmationCommand"));
        }

        static void PressKey(Noesis.View view, Noesis.Key key)
        {
            view.KeyDown(key);
            view.KeyUp(key);
        }

        [UnityTest]
        public IEnumerator LiveBoardInspectionAndSpeedControlsUseCurrentRun()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var camera = GameObject.Find("Prototype Camera");
            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            Assert.That(runtime, Is.Not.Null);
            var preview = runtime.SpeciesPreview;
            var board = camera.GetComponent("SaltyGame.VM_SimulationBoard");
            Assert.That(board, Is.Not.Null);
            var names = GetCreatureNameLibrary(board);
            foreach (var species in new[] { "rabbit", "fox", "deer", "owl", "wolf" }.Select(id => new SpeciesId(id)))
            {
                var assigned = Enumerable.Range(1, 32).Select(id => names.GetName(species, id)).ToArray();
                Assert.That(assigned.All(name => !string.IsNullOrWhiteSpace(name)), Is.True, species.Value);
                Assert.That(assigned.Distinct().Count(), Is.GreaterThan(10), species.Value);
            }
            Assert.That(names.GetName(new SpeciesId("unknown"), 47), Is.Null);
            preview.StopSimulation();
            preview.StartSimulation();
            preview.PauseSimulation();
            yield return null;

            var snapshot = (SimulationBoardSnapshot)board.GetType().GetProperty("Snapshot").GetValue(board);
            Assert.That(snapshot, Is.Not.Null);
            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var window = (Noesis.HeaderedContentControl)content.FindName("SimulationWindow");
            var panel = (Noesis.FrameworkElement)window.Content;
            var card = (Noesis.Border)(content.FindName("CreatureCard") ?? panel.FindName("CreatureCard"));
            var inspectionText = (Noesis.TextBlock)(content.FindName("CellInspectionText") ?? panel.FindName("CellInspectionText"));
            Assert.That(card, Is.Not.Null);
            Assert.That(card.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));

            var selectCell = board.GetType().GetMethod("SelectCell");
            var terrain = preview.Run.Cells.Topology.PlayableCoordinates.First(position =>
                !snapshot.GetCell(position.x, position.y).IsCreature);
            Assert.That(selectCell.Invoke(board, new object[] { terrain.x, terrain.y }), Is.True);
            yield return null;
            Assert.That(card.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
            Assert.That(inspectionText.Text, Does.StartWith("CELL"));

            var rabbit = new SpeciesId("rabbit");
            var rabbitPosition = preview.Run.Cells.Topology.PlayableCoordinates.First(position =>
                snapshot.GetCell(position.x, position.y).SpeciesId == rabbit);
            var creature = snapshot.GetCell(rabbitPosition.x, rabbitPosition.y);
            Assert.That(selectCell.Invoke(board, new object[] { rabbitPosition.x, rabbitPosition.y }), Is.True);
            yield return null;
            var title = (Noesis.TextBlock)(content.FindName("CreatureTitle") ?? panel.FindName("CreatureTitle"));
            var portrait = (Noesis.Image)(content.FindName("CreaturePortrait") ?? panel.FindName("CreaturePortrait"));
            var health = (Noesis.ProgressBar)(content.FindName("CreatureHealthMeter") ?? panel.FindName("CreatureHealthMeter"));
            var hearts = (Noesis.ItemsControl)(content.FindName("CreatureHealthHearts") ?? panel.FindName("CreatureHealthHearts"));
            var energy = (Noesis.ProgressBar)(content.FindName("CreatureEnergyMeter") ?? panel.FindName("CreatureEnergyMeter"));
            Assert.That(card.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
            Assert.That(title.Text, Is.EqualTo(names.GetName(rabbit, creature.EntityId)));
            Assert.That(title.ToolTip, Is.EqualTo($"Rabbit #{creature.EntityId}"));
            Assert.That(portrait.Source, Is.SameAs(content.FindResource("GalapagOS.Image.Simulation.Rabbit.64")));
            Assert.That(health.Maximum, Is.EqualTo(preview.ActiveSpeciesRules[rabbit].MaximumHealth));
            Assert.That(health.Value, Is.EqualTo(creature.Health));
            Assert.That(health.IsVisible, Is.False);
            Assert.That(hearts.Items.Count, Is.EqualTo(2));
            Assert.That(energy.Maximum, Is.EqualTo(preview.ActiveSpeciesRules[rabbit].MaximumEnergy));
            Assert.That(energy.Value, Is.EqualTo(creature.Energy));
            Assert.That(energy.Visibility, Is.EqualTo(Noesis.Visibility.Visible));

            var fox = new SpeciesId("fox");
            var foxPosition = preview.Run.Cells.Topology.PlayableCoordinates.First(position =>
                snapshot.GetCell(position.x, position.y).SpeciesId == fox);
            Assert.That(selectCell.Invoke(board, new object[] { foxPosition.x, foxPosition.y }), Is.True);
            yield return null;
            var foxCell = snapshot.GetCell(foxPosition.x, foxPosition.y);
            Assert.That(title.Text, Is.EqualTo(names.GetName(fox, foxCell.EntityId)));
            Assert.That(title.ToolTip, Is.EqualTo($"Fox #{foxCell.EntityId}"));
            Assert.That(portrait.Source, Is.SameAs(content.FindResource("GalapagOS.Image.Species.Fox.64")));
            Assert.That(energy.Maximum, Is.EqualTo(preview.ActiveSpeciesRules[fox].MaximumEnergy));

            Assert.That(selectCell.Invoke(board, new object[] { terrain.x, terrain.y }), Is.True);
            yield return null;
            Assert.That(card.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));

            var shell = camera.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(shell.GetType().GetProperty("ObjectiveText").GetValue(shell), Is.EqualTo("Keep the rabbits alive."));
            var speedCommand = shell.GetType().GetProperty("SetPlaybackSpeedCommand").GetValue(shell);
            speedCommand.GetType().GetMethod("Execute").Invoke(speedCommand, new object[] { "4" });
            Assert.That(preview.PlaybackSpeed, Is.EqualTo(4f));
            Assert.That(shell.GetType().GetProperty("IsQuadSpeed").GetValue(shell), Is.True);
            speedCommand.GetType().GetMethod("Execute").Invoke(speedCommand, new object[] { "99" });
            Assert.That(preview.PlaybackSpeed, Is.EqualTo(4f));

            preview.StopSimulation();
            var rules = preview.GetSpeciesRuleEditValues(rabbit);
            rules.StartingEnergy = "3";
            rules.MaximumEnergy = "5";
            Assert.That(preview.TryApplySpeciesRuleEditValues(rabbit, rules, out var error), Is.True, error);
            preview.StartSimulation();
            preview.PauseSimulation();
            yield return null;
            Assert.That(board.GetType().GetProperty("HasSelection").GetValue(board), Is.False);
            Assert.That(board.GetType().GetProperty("InspectionText").GetValue(board),
                Is.EqualTo("Click a cell, or use Shift+Tab to focus the board and arrow keys to inspect it."));

            var shortRangeCell = preview.Run.Cells.Topology.PlayableCoordinates.First(position =>
                preview.Run.Cells.GetCell(position.x, position.y).SpeciesId == rabbit);
            Assert.That(selectCell.Invoke(board, new object[] { shortRangeCell.x, shortRangeCell.y }), Is.True);
            yield return null;
            var energyCount = (Noesis.TextBlock)(content.FindName("CreatureEnergyCount") ?? panel.FindName("CreatureEnergyCount"));
            Assert.That(energy.Maximum, Is.EqualTo(5));
            Assert.That(energy.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
            Assert.That(energyCount.Text, Is.EqualTo($"{preview.Run.Cells.GetCell(shortRangeCell.x, shortRangeCell.y).Energy}/5"));
            Assert.That(Noesis.DockPanel.GetDock(energyCount), Is.EqualTo(Noesis.Dock.Left));
        }

        internal static CreatureNameLibraryAsset GetCreatureNameLibrary(Component board)
        {
            var field = board.GetType().GetField("creatureNames", BindingFlags.Instance | BindingFlags.NonPublic);
            var library = (CreatureNameLibraryAsset)field.GetValue(board);
            Assert.That(library, Is.Not.Null);
            return library;
        }

        [UnityTest]
        public IEnumerator SettingsPersistMuteAndReducedMotion()
        {
            const string muteKey = "GalapagOS.Muted";
            const string motionKey = "GalapagOS.ReducedMotion";
            var hadMute = PlayerPrefs.HasKey(muteKey);
            var hadMotion = PlayerPrefs.HasKey(motionKey);
            var oldMute = PlayerPrefs.GetInt(muteKey);
            var oldMotion = PlayerPrefs.GetInt(motionKey);
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var desktop = GameObject.Find(DesktopCameraName).GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Settings");
                var windows = (System.Collections.IList)GetProperty(desktop, "OpenDesktopWindows");
                Assert.That(GetProperty(windows[0], "Settings"), Is.SameAs(desktop));
                ExecuteCommand(GetProperty(desktop, "ToggleMuteCommand"));
                Assert.That(PlayerPrefs.GetInt(muteKey), Is.EqualTo(oldMute == 1 ? 0 : 1));
                ExecuteCommand(GetProperty(desktop, "ToggleReducedMotionCommand"));
                Assert.That(PlayerPrefs.GetInt(motionKey), Is.EqualTo(oldMotion == 1 ? 0 : 1));
                Assert.That(GetProperty(desktop, "ReducedMotionText"),
                    Is.EqualTo(oldMotion == 1 ? "OFF" : "ON"));
                yield return SceneManager.LoadSceneAsync("MainMenu");
                yield return null;
                Assert.That(AudioListener.volume,
                    Is.EqualTo(PlayerPrefs.GetInt(muteKey) == 1 ? 0f : PlayerPrefs.GetFloat("GalapagOS.MasterVolume", 0.8f)));
            }
            finally
            {
                if (hadMute) PlayerPrefs.SetInt(muteKey, oldMute); else PlayerPrefs.DeleteKey(muteKey);
                if (hadMotion) PlayerPrefs.SetInt(motionKey, oldMotion); else PlayerPrefs.DeleteKey(motionKey);
                PlayerPrefs.Save();
                AudioListener.volume = oldMute == 1 ? 0f : PlayerPrefs.GetFloat("GalapagOS.MasterVolume", 0.8f);
            }
        }

        [UnityTest]
        public IEnumerator CamouflageOpeningChoiceShowsTheRabbitFadeAndPlaysTheWhoosh()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var camera = GameObject.Find("Prototype Camera");
            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            var preview = runtime.SpeciesPreview;
            preview.StopSimulation();
            Assert.That(preview.ChooseJourneyNode("forest-edge-start"), Is.True);
            Assert.That(preview.GetJourneyRewardOptionDisplayName(3), Does.Contain("CAMOUFLAGE"));
            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var output = TryGetVisualOutputDirectory();
            if (output != null) yield return CaptureCamera(output, "camouflage-opening-choice", camera.GetComponent<Camera>());
            var choices = (Noesis.ScrollViewer)content.FindName("JourneyRewardChoicesScroll");
            var layoutDeadline = Time.realtimeSinceStartup + 1f;
            while (choices.ExtentHeight <= 0f && Time.realtimeSinceStartup < layoutDeadline)
                yield return null;
            Assert.That(choices.ExtentHeight, Is.GreaterThan(0f));
            Assert.That(choices.ExtentHeight, Is.LessThanOrEqualTo(choices.ViewportHeight + 1f),
                "All four opening rewards should fit without scrolling.");
            Assert.That(preview.ClaimJourneyNodeReward(3), Is.True);
            Assert.That(preview.ChooseJourneyNode("first-cycle"), Is.True);
            preview.PauseSimulation();
            yield return null;

            var rabbitId = new SpeciesId("rabbit");
            var foxId = new SpeciesId("fox");
            Assert.That(preview.ActiveSpeciesRules[rabbitId].Awareness.CamouflageChance, Is.EqualTo(0.75f));
            Assert.That(preview.ActiveSpeciesRules[foxId].Awareness.CamouflageChance, Is.Zero);
            var run = preview.Run;
            var cells = run.Cells;
            var rabbit = cells.Topology.PlayableCoordinates.First(pos => cells.GetCell(pos.x, pos.y).SpeciesId == rabbitId);
            var fox = cells.Topology.PlayableCoordinates.First(pos => cells.GetCell(pos.x, pos.y).SpeciesId == foxId);
            var prey = cells.GetCell(rabbit.x, rabbit.y);
            var searcher = cells.GetCell(fox.x, fox.y);
            var window = (Noesis.HeaderedContentControl)content.FindName("SimulationWindow");
            var board = (Noesis.FrameworkElement)(content.FindName("SimulationBoard")
                ?? ((Noesis.FrameworkElement)window.Content).FindName("SimulationBoard"));
            var entries = (IList)GetProperty(camera.GetComponent("SaltyGame.VM_SimulationShell"), "RecentFieldUpdates");

            const string reducedMotionKey = "GalapagOS.ReducedMotion";
            var hadReducedMotion = PlayerPrefs.HasKey(reducedMotionKey);
            var oldReducedMotion = PlayerPrefs.GetInt(reducedMotionKey);
            var oldVolume = AudioListener.volume;
            var oldAudioPause = AudioListener.pause;
            try
            {
                PlayerPrefs.SetInt(reducedMotionKey, 0);
                AudioListener.volume = 0.8f;
                AudioListener.pause = false;
                yield return new WaitForSecondsRealtime(0.85f);

                const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
                var metrics = run.Metrics;
                metrics.GetType().GetField("currentTick", instance).SetValue(metrics, run.Tick + 1);
                metrics.GetType().GetMethod("RecordActionCue", instance).Invoke(metrics,
                    new object[] { SimulationActionKind.Camouflage, rabbit.x, rabbit.y, prey, searcher });
                AdvancePausedRun(run, cells.Copy(), preview.StepInterval);
                yield return null;

                Assert.That(entries.Cast<object>().Any(entry => Equals(GetProperty(entry, "Title"), "Camouflage")), Is.True);
                Assert.That(camera.GetComponent<AudioSource>().isPlaying, Is.True);
                var fades = (IList)board.GetType().GetField("camouflageFades", instance).GetValue(board);
                Assert.That(fades.Count, Is.EqualTo(1));
                var fade = fades[0];
                Assert.That(fade.GetType().GetField("EntityId").GetValue(fade), Is.EqualTo(prey.EntityId));
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var deadline = Time.realtimeSinceStartup + 0.5f;
                    Noesis.ImageBrush brush;
                    do
                    {
                        yield return null;
                        brush = (Noesis.ImageBrush)fade.GetType().GetField("Brush").GetValue(fade);
                    } while ((brush == null || brush.Opacity > 0.7f) && Time.realtimeSinceStartup < deadline);
                    Assert.That(brush, Is.Not.Null);
                    Assert.That(brush.Opacity, Is.LessThan(0.85f));
                    if (output != null)
                        yield return CaptureCamera(output, "camouflage-rabbit-fade", camera.GetComponent<Camera>(), settleFrames: 0);
                }

                yield return new WaitForSecondsRealtime(0.7f);
                Assert.That(fades.Count, Is.Zero);
            }
            finally
            {
                if (hadReducedMotion) PlayerPrefs.SetInt(reducedMotionKey, oldReducedMotion);
                else PlayerPrefs.DeleteKey(reducedMotionKey);
                AudioListener.volume = oldVolume;
                AudioListener.pause = oldAudioPause;
            }
        }

        [UnityTest]
        public IEnumerator SimulationAudioPaletteCreatesDistinctCuesAndTwoLoopingBeds()
        {
            var palette = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("SaltyGame.SimulationSoundPalette"))
                .FirstOrDefault(type => type != null);
            Assert.That(palette, Is.Not.Null);
            var sound = palette.Assembly.GetType("SaltyGame.SimulationSound");
            var owner = new GameObject("Audio palette check");
            var secondOwner = new GameObject("Audio burst check");
            var names = Enum.GetNames(sound);
            var clips = new List<AudioClip>(names.Length);
            var previousVolume = AudioListener.volume;
            var previousPause = AudioListener.pause;
            try
            {
                AudioListener.volume = 0f;
                palette.GetMethod("Play").Invoke(null, new[] { (object)owner, Enum.Parse(sound, "Birth") });
                Assert.That(owner.GetComponent<AudioSource>(), Is.Null, "Muted events should not queue a sound.");
                AudioListener.volume = previousVolume;
                palette.GetMethod("StartBed").Invoke(null, new object[] { owner });
                var bed = owner.transform.Find("Simulation Audio Bed");
                Assert.That(bed, Is.Not.Null);
                var loops = bed.GetComponents<AudioSource>();
                Assert.That(loops.Length, Is.EqualTo(2));
                Assert.That(loops.All(source => source.loop && source.clip != null), Is.True);
                Assert.That(loops[0].clip, Is.Not.SameAs(loops[1].clip));
                Assert.That(loops[1].clip.name, Is.EqualTo("CozyPond"));
                var createCue = palette.GetMethod("CreateCue", BindingFlags.NonPublic | BindingFlags.Static);
                foreach (var name in names)
                    clips.Add((AudioClip)createCue.Invoke(null, new[] { Enum.Parse(sound, name) }));
                Assert.That(clips.All(clip => clip != null), Is.True);
                Assert.That(clips.Select(clip => clip.name).Distinct().Count(), Is.EqualTo(names.Length));
                foreach (var name in new[] { "Birth", "Hunt", "Loss" })
                {
                    var cue = clips.Single(clip => clip.name == "Field station " + name);
                    Assert.That(cue.length, Is.InRange(0.12f, 0.35f));
                    var samples = new float[cue.samples];
                    Assert.That(cue.GetData(samples, 0), Is.True);
                    Assert.That(samples.Max(sample => Mathf.Abs(sample)), Is.InRange(0.1f, 0.30f));
                }
                AudioListener.volume = 0.8f;
                AudioListener.pause = false;
                yield return new WaitForSecondsRealtime(0.65f);
                palette.GetMethod("Play").Invoke(null, new[] { (object)owner, Enum.Parse(sound, "Birth") });
                Assert.That(owner.GetComponent<AudioSource>().isPlaying, Is.True);
                palette.GetMethod("Play").Invoke(null, new[] { (object)secondOwner, Enum.Parse(sound, "Hunt") });
                Assert.That(secondOwner.GetComponent<AudioSource>(), Is.Null,
                    "Different field sounds should also respect the spacing between cues.");
                palette.GetMethod("StopBed").Invoke(null, new object[] { owner });
            }
            finally
            {
                AudioListener.volume = previousVolume;
                AudioListener.pause = previousPause;
                foreach (var clip in clips) if (clip != null) UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(secondOwner);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [UnityTest]
        public IEnumerator FreshProfileCanChooseAnOpeningResponse()
        {
            yield return VerifyProfileResearchOpening(false);
        }

        [UnityTest]
        public IEnumerator DesktopHasAnAudioListenerAfterTheIntroChime()
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                yield return SceneManager.LoadSceneAsync("MainMenu");
                yield return null;
                var menu = GameObject.Find("Main Camera");
                var profile = menu.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                profile.CreateProfile("Desktop audio listener check");
                ExecuteCommand(GetProperty(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand"));
                var deadline = Time.realtimeSinceStartup + 5f;
                while (SceneManager.GetActiveScene().name != SceneName && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneName));
                yield return new WaitForSecondsRealtime(3f);
                var desktop = GameObject.Find(DesktopCameraName);
                var listener = desktop.GetComponent<AudioListener>();
                Assert.That(listener, Is.Not.Null);
                Assert.That(listener.enabled, Is.True);
                Assert.That(UnityEngine.Object.FindObjectsByType<AudioListener>()
                    .Count(candidate => candidate.enabled), Is.EqualTo(1));
                ExecuteCommand(GetProperty(desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop"),
                    "OpenDesktopIconCommand"), "Simulation");
                Assert.That(listener.enabled, Is.True);
                Assert.That(desktop.transform.Find("Simulation Audio Bed")?.GetComponents<AudioSource>().Length,
                    Is.EqualTo(2));
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator PlannerLaunchStartsTheSelectedSandboxSpecies()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            var desktop = GameObject.Find(DesktopCameraName);
            var preview = desktop.GetComponent<SpeciesSimulationPreview>();
            var desktopViewModel = desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            ExecuteCommand(GetProperty(desktopViewModel, "SelectPlannerScenarioCommand"), "FiveSpeciesSandbox");
            ExecuteCommand(GetProperty(desktopViewModel, "SelectPlannerSpeciesCommand"), "owl");
            ExecuteCommand(GetProperty(desktopViewModel, "LaunchPlannerCommand"));
            Assert.That(preview.SelectedScenario.name, Is.EqualTo("FiveSpeciesSandbox"));
            Assert.That(preview.PlayerSpecies.Value, Is.EqualTo("owl"));
            Assert.That(GetProperty(desktop.GetComponent("SaltyGame.VM_SimulationShell"),
                "LaunchSelectionVisibility").ToString(), Is.EqualTo("Collapsed"));
        }

        [UnityTest]
        public IEnumerator PlannerWaterRiverUsesThePreviewedSeed() => VerifyPlannerWater(WaterMapPreset.River);

        [UnityTest]
        public IEnumerator PlannerWaterIslandUsesBoundedEdges() => VerifyPlannerWater(WaterMapPreset.Island);

        static IEnumerator VerifyPlannerWater(WaterMapPreset preset)
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            var desktop = GameObject.Find(DesktopCameraName);
            var preview = desktop.GetComponent<SpeciesSimulationPreview>();
            var planner = desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            ExecuteCommand(GetProperty(planner, "OpenDesktopIconCommand"), "Expedition Planner / Launchpad");
            ExecuteCommand(GetProperty(planner, "ContinuePlannerCommand"));
            ExecuteCommand(GetProperty(planner, "ContinuePlannerCommand"));
            ExecuteCommand(GetProperty(planner, "SelectPlannerWaterCommand"), preset.ToString());
            if (preset == WaterMapPreset.Island)
            {
                Assert.That(GetProperty(planner, "CanLaunchPlannerWater"), Is.False);
                Assert.That(GetProperty(planner, "PlannerWaterStatus").ToString(), Does.Contain("bounded scenario"));
                ExecuteCommand(GetProperty(planner, "SelectPlannerScenarioCommand"), "FiveSpeciesSandbox");
            }
            planner.GetType().GetProperty("PlannerSeedText").SetValue(planner, "invalid");
            var launchCommand = GetProperty(planner, "LaunchPlannerCommand");
            Assert.That((bool)launchCommand.GetType().GetMethod("CanExecute").Invoke(launchCommand, new object[] { null }), Is.False);
            planner.GetType().GetProperty("PlannerSeedText").SetValue(planner, "10114");
            ExecuteCommand(GetProperty(planner, "RerollPlannerSeedCommand"));
            Assert.That(GetProperty(planner, "PlannerSeed"), Is.EqualTo(10115));
            if (preset == WaterMapPreset.River)
            {
                ExecuteCommand(GetProperty(planner, "AdjustPlannerRiverWidthCommand"), "1");
                planner.GetType().GetProperty("PlannerRiverVertical").SetValue(planner, true);
            }
            else ExecuteCommand(GetProperty(planner, "AdjustPlannerWaterSizeCommand"), "-5");

            var output = TryGetVisualOutputDirectory();
            if (output != null)
            {
                Assert.That(GetProperty(planner, "PlannerWaterPreview"), Is.Not.Null,
                    "Preview status: " + GetProperty(planner, "PlannerWaterStatus"));
                yield return CaptureCamera(output, "planner-water-" + preset.ToString().ToLowerInvariant(),
                    desktop.GetComponent<Camera>());
            }
            ExecuteCommand(launchCommand);
            var data = preview.SelectedScenario.CreateRuntimeData().WithLaunchWater(
                new ProceduralWaterSettings(preset, preset == WaterMapPreset.Island ? 85 : 60,
                    preset == WaterMapPreset.River ? 3 : 2, preset == WaterMapPreset.River));
            var expected = ProceduralWaterGenerator.Generate(data.Topology, data.ProceduralWater, 10115);
            Assert.That(preview.BaseSeed, Is.EqualTo(10115));
            Assert.That(preview.Run.Seed, Is.EqualTo(10115));
            Assert.That(preview.Run.Cells.WrapEdges, Is.EqualTo(preset == WaterMapPreset.River));
            foreach (var position in data.Topology.PlayableCoordinates)
            {
                var cell = preview.Run.Cells.GetCell(position.x, position.y);
                var expectedCell = expected.GetCell(position.x, position.y);
                if (expectedCell == WaterMapCell.Water) Assert.That(cell.TerrainId, Is.EqualTo(TerrainIds.Water));
                else if (expectedCell == WaterMapCell.Shore) Assert.That(cell.TerrainId, Is.EqualTo(TerrainIds.Shore));
                else Assert.That(cell.TerrainId, Is.Not.EqualTo(TerrainIds.Water).And.Not.EqualTo(TerrainIds.Shore));
            }
            if (output != null)
            {
                var shell = desktop.GetComponent("SaltyGame.VM_SimulationShell");
                var shoreTiles = shell.GetType().GetProperty("ShoreTerrainTiles", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(shell);
                Assert.That(shoreTiles, Is.Not.Null, "The packed shore family must load for the board.");
                if (preset == WaterMapPreset.River)
                    ChooseFirstForestEdgeCycle(shell);
                else if (preview.Run.Status == SimulationRunStatus.Ready)
                    preview.StartSimulation();
                preview.PauseSimulation();
                yield return null;
                yield return CaptureCamera(output, "shore-board-" + preset.ToString().ToLowerInvariant(),
                    GameObject.Find(SimulationCameraName).GetComponent<Camera>());
            }
        }

        [UnityTest]
        public IEnumerator PlannerSandboxPresentsEachSelectedSpecies()
        {
            var output = TryGetVisualOutputDirectory();
            foreach (var (speciesId, portraitKey) in new[]
            {
                ("rabbit", "GalapagOS.Image.Simulation.Rabbit.64"),
                ("fox", "GalapagOS.Image.Species.Fox.64"),
                ("owl", "GalapagOS.Image.Species.Owl.64"),
                ("deer", "GalapagOS.Image.Species.Deer.64"),
                ("wolf", "GalapagOS.Image.Species.Wolf.64"),
            })
            {
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var desktop = GameObject.Find(DesktopCameraName);
                var preview = desktop.GetComponent<SpeciesSimulationPreview>();
                var planner = desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                ExecuteCommand(GetProperty(planner, "SelectPlannerScenarioCommand"), "FiveSpeciesSandbox");
                ExecuteCommand(GetProperty(planner, "SelectPlannerSpeciesCommand"), speciesId);
                ExecuteCommand(GetProperty(planner, "LaunchPlannerCommand"));
                if (preview.Run.Status == SimulationRunStatus.Ready) preview.StartSimulation();
                preview.PauseSimulation();
                yield return null;

                var camera = GameObject.Find(SimulationCameraName);
                var board = desktop.GetComponent("SaltyGame.VM_SimulationBoard");
                var snapshot = (SimulationBoardSnapshot)GetProperty(board, "Snapshot");
                Assert.That(snapshot, Is.Not.Null, speciesId);
                var species = new SpeciesId(speciesId);
                var position = preview.Run.Cells.Topology.PlayableCoordinates.First(cell =>
                    snapshot.GetCell(cell.x, cell.y).IsCreature && snapshot.GetCell(cell.x, cell.y).SpeciesId == species);
                Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board, new object[] { position.x, position.y }), Is.True);
                yield return null;
                Assert.That(GetProperty(board, "CreatureSpeciesKey"), Is.EqualTo(speciesId));
                var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
                var window = (Noesis.HeaderedContentControl)content.FindName("SimulationWindow");
                var panel = (Noesis.FrameworkElement)window.Content;
                var portrait = (Noesis.Image)(content.FindName("CreaturePortrait") ?? panel.FindName("CreaturePortrait"));
                Assert.That(portrait.Source, Is.SameAs(content.FindResource(portraitKey)), speciesId);
                if (speciesId == "owl")
                {
                    var host = desktop.GetComponent("SaltyGame.GalapagOSDesktopNoesisHost");
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    var boardControl = host.GetType().GetField("simulationBoard", flags).GetValue(host);
                    var index = (int)boardControl.GetType().GetMethod("GetAnimalAtlasIndex", flags)
                        .Invoke(boardControl, new object[] { snapshot.GetCell(position.x, position.y) });
                    var shell = desktop.GetComponent("SaltyGame.VM_SimulationShell");
                    Assert.That(index, Is.Not.EqualTo(2), "Owl must have its own board sprite.");
                    var names = (string[])shell.GetType().GetField("AnimalSpriteNames", BindingFlags.Static | BindingFlags.NonPublic)
                        .GetValue(null);
                    Assert.That(names[index], Is.EqualTo("Animals_01_Owl"));
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    {
                        var sprites = (Array)shell.GetType().GetField("animalSprites", flags).GetValue(shell);
                        Assert.That(sprites, Is.Not.Null);
                        var owlCrop = (Noesis.CroppedBitmap)sprites.GetValue(index);
                        Assert.That(owlCrop, Is.Not.Null);
                        var atlas = (UnityEngine.U2D.SpriteAtlas)host.GetType().GetField("animalAtlas", flags).GetValue(host);
                        var owlSprite = atlas.GetSprite("Animals_01_Owl");
                        Assert.That(owlSprite, Is.Not.Null, "The animal atlas must include the Owl artwork.");
                        var rect = owlSprite.packed && owlSprite.packingMode == SpritePackingMode.Rectangle
                            ? owlSprite.textureRect : owlSprite.rect;
                        var scale = owlSprite.spriteAtlasTextureScale;
                        Assert.That(owlCrop.SourceRect, Is.EqualTo(new Noesis.Int32Rect(
                            (int)(rect.x * scale), owlSprite.texture.height - (int)((rect.y + rect.height) * scale),
                            (int)(rect.width * scale), (int)(rect.height * scale))));
                        UnityEngine.Object.Destroy(owlSprite);
                    }
                }
                if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    yield return CaptureCamera(output, "vs-a7-sandbox-" + speciesId, camera.GetComponent<Camera>());
            }
        }

        [UnityTest]
        public IEnumerator PlannerSandboxSpeciesAcceptIndependentTestInjections()
        {
            foreach (var speciesId in new[] { "rabbit", "fox", "owl", "deer", "wolf" })
            foreach (var injection in new[] { (mutation: false, genome: false), (mutation: true, genome: false),
                         (mutation: false, genome: true), (mutation: true, genome: true) })
            {
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var desktop = GameObject.Find(DesktopCameraName);
                var preview = desktop.GetComponent<SpeciesSimulationPreview>();
                var planner = desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                ExecuteCommand(GetProperty(planner, "SelectPlannerScenarioCommand"), "FiveSpeciesSandbox");
                ExecuteCommand(GetProperty(planner, "SelectPlannerSpeciesCommand"), speciesId);
                planner.GetType().GetProperty("UseTestMutation").SetValue(planner, injection.mutation);
                planner.GetType().GetProperty("UseTestGenome").SetValue(planner, injection.genome);
                ExecuteCommand(GetProperty(planner, "LaunchPlannerCommand"));

                var species = new SpeciesId(speciesId);
                Assert.That(preview.PlayerSpecies, Is.EqualTo(species), speciesId);
                Assert.That(preview.Run.PlayerSpeciesId, Is.EqualTo(species), speciesId);
                Assert.That(preview.Run.UpgradeLoadout.Any(upgrade =>
                    upgrade.TargetSpecies == species && upgrade.Id == $"test.{speciesId}.quick-step"),
                    Is.EqualTo(injection.mutation), $"{speciesId} Mutation");
                var genome = preview.ActiveGenomeSnapshot.GetSpeciesGenome(species);
                Assert.That(genome.ActiveNodeIds.Contains($"test.{speciesId}.vision"),
                    Is.EqualTo(injection.genome), $"{speciesId} Genome");
                if (preview.Run.Status == SimulationRunStatus.Ready) preview.StartSimulation();
                preview.PauseSimulation();
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True, speciesId);
            }
        }

        [UnityTest]
        public IEnumerator PlannerLaunchRunsFoxSandboxForTenTicks()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            var desktop = GameObject.Find(DesktopCameraName);
            var preview = desktop.GetComponent<SpeciesSimulationPreview>();
            var planner = desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            ExecuteCommand(GetProperty(planner, "SelectPlannerScenarioCommand"), "FiveSpeciesSandbox");
            ExecuteCommand(GetProperty(planner, "SelectPlannerSpeciesCommand"), "fox");
            ExecuteCommand(GetProperty(planner, "LaunchPlannerCommand"));
            Assert.That(preview.SelectedScenario.name, Is.EqualTo("FiveSpeciesSandbox"));
            Assert.That(preview.PlayerSpecies.Value, Is.EqualTo("fox"));
            if (preview.Run == null) preview.StartSimulation();
            Assert.That(preview.Run, Is.Not.Null);
            preview.PauseSimulation();
            var startingTick = preview.Run.Tick;
            for (var tick = 0; tick < 10; tick++)
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.Run.Tick, Is.EqualTo(startingTick + 10));
            Assert.That(preview.Run.PopulationHistory.Last().GetCount(new SpeciesId("fox")), Is.GreaterThan(0));
            var output = TryGetVisualOutputDirectory();
            if (output != null)
                yield return CaptureCamera(output, "fox-sandbox-tick-10",
                    GameObject.Find(SimulationCameraName).GetComponent<Camera>());
        }

        [UnityTest]
        public IEnumerator OwnedResearchKeepsFurtherToughHideRanksAvailable()
        {
            yield return VerifyProfileResearchOpening(true);
        }

        static IEnumerator VerifyProfileResearchOpening(bool researched)
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                yield return SceneManager.LoadSceneAsync("MainMenu");
                yield return null;
                var menu = GameObject.Find("Main Camera");
                var profile = menu.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                var id = profile.CreateProfile("GLJP research opening").ProfileId;
                ExecuteCommand(GetProperty(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand"));
                var deadline = Time.realtimeSinceStartup + 5f;
                while (SceneManager.GetActiveScene().name != SceneName && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneName));
                yield return null;
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                if (researched)
                {
                    // Research bought on the Desktop must apply without reloading the scene.
                    profile = root.GetComponent<Helper_ProfileSession>();
                    profile.AddRabbitData(20);
                    Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
                    Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.guarded-burrow", out error), Is.True, error);
                }
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                Assert.That(GetProperty(shell, "JourneyMapSummary"), Does.Contain("Foxes hunt your Rabbits"));
                var opening = preview.JourneyMap.StartNode;
                Assert.That(preview.ChooseJourneyNode(opening.NodeId), Is.True);
                Assert.That(preview.JourneyRewardOptionCount, Is.EqualTo(4));
                Assert.That(preview.GetJourneyRewardOptionDisplayName(0), Does.Contain("ESCAPE INSTINCT"));
                Assert.That(preview.GetJourneyRewardOptionDisplayName(1), Does.Contain("TOUGH HIDE"));
                Assert.That(preview.GetJourneyRewardOptionDisplayName(2), Does.Contain("REPRODUCTIVE DRIVE"));
                Assert.That(preview.GetJourneyRewardOptionDisplayName(3), Does.Contain("CAMOUFLAGE"));
                Assert.That(preview.ClaimJourneyNodeReward(1), Is.True);
                Assert.That(preview.Progression.PurchasedUpgradeCount, Is.EqualTo(1));
                Assert.That(preview.Progression.HasMutationAccess(SpeciesUpgradeCatalog.ToughHideId), Is.True);
                Assert.That(preview.Progression.CanApplyFreeUpgrade(
                    SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ToughHideId)), Is.True);
                Assert.That(preview.CanChooseJourneyNode(opening.NextNodes[0].NodeId), Is.True);
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator ReproductiveDriveResearchUnlocksOnlyItsJourneyChoice()
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                var profile = root.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                var id = profile.CreateProfile("GLJP reproduction visual").ProfileId;
                profile.AddRabbitData(60);
                Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.crowding-tolerance", out error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.reproductive-drive", out error), Is.True, error);
                preview.BindMutationResearch(profile.Current);
                typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, false);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, 10100);
                SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                var rabbit = new SpeciesId("rabbit");
                var rules = preview.GetSpeciesRuleEditValues(rabbit);
                rules.ReproductionChance = "0.5";
                Assert.That(preview.TryApplySpeciesRuleEditValues(rabbit, rules, out error), Is.True, error);
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.ReproductiveDriveId), Is.Zero);
                for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                var choices = preview.FieldDataSession.GetCurrentRoundRewardChoices();
                Assert.That(choices.Choices.Select(choice => choice.OrdinaryUpgrade.Id),
                    Does.Contain(SpeciesUpgradeCatalog.CrowdingToleranceId)
                        .And.Contain(SpeciesUpgradeCatalog.ReproductiveDriveId));
                var choice = choices.Choices.Single(choice =>
                    choice.OrdinaryUpgrade.Id == SpeciesUpgradeCatalog.ReproductiveDriveId);
                Assert.That(choice.OrdinaryUpgrade.Id, Is.EqualTo(SpeciesUpgradeCatalog.ReproductiveDriveId));
                var output = TryGetVisualOutputDirectory();
                if (output != null)
                    yield return CaptureCamera(output, "gljp-reproductive-drive-choice", GameObject.Find(SimulationCameraName).GetComponent<Camera>());
                var before = preview.Progression.CurrentRules.ReproductionChance;
                Assert.That(preview.FieldDataSession.ResolveRewardChoice(choices.SourceId, choice.Id, out error), Is.True, error);
                Assert.That(preview.Progression.CurrentRules.ReproductionChance, Is.GreaterThan(before));
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator CrowdingResearchUnlocksOnlyItsJourneyChoice()
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                var profile = root.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                var id = profile.CreateProfile("GLJP crowding visual").ProfileId;
                profile.AddRabbitData(20);
                Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.crowding-tolerance", out error), Is.True, error);
                preview.BindMutationResearch(profile.Current);
                typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, false);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, 10100);
                SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.CrowdingToleranceId), Is.Zero);
                for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                var choices = preview.FieldDataSession.GetCurrentRoundRewardChoices();
                Assert.That(choices.Choices, Has.Count.EqualTo(1));
                var choice = choices.Choices.Single();
                Assert.That(choice.OrdinaryUpgrade.Id, Is.EqualTo(SpeciesUpgradeCatalog.CrowdingToleranceId));
                var output = TryGetVisualOutputDirectory();
                if (output != null)
                    yield return CaptureCamera(output, "gljp-crowding-choice", GameObject.Find(SimulationCameraName).GetComponent<Camera>());
                var before = preview.Progression.CurrentRules.CrowdingEnergyReduction;
                Assert.That(preview.FieldDataSession.ResolveRewardChoice(choices.SourceId, choice.Id, out error), Is.True, error);
                Assert.That(preview.Progression.CurrentRules.CrowdingEnergyReduction, Is.GreaterThan(before));
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator SeedResearchUnlocksOneSeedDispersalChoiceInFieldData()
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                var profile = root.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                var id = profile.CreateProfile("GLJP seed visual").ProfileId;
                profile.AddRabbitData(150);
                Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
                foreach (var prerequisite in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing",
                             "rabbit.crowding-tolerance", "rabbit.reproductive-drive", "rabbit.escape-instinct" })
                    Assert.That(profile.TryPurchaseRabbitGenomeNode(id, prerequisite, out error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.seed-dispersal", out error), Is.True, error);
                profile.AddResearchData(FieldDataPermanentProgressionDefinition.ResetResearchDataFee);
                Assert.That(profile.TryResetGenomeLoadout(id, new SpeciesId("rabbit"), 0, out error), Is.True, error);
                Assert.That(profile.TryArrangeGenomeLoadout(id, new SpeciesId("rabbit"), 1,
                    new[] { "rabbit.seed-dispersal" }, out error), Is.True, error);
                preview.BindMutationResearch(profile.Current);
                typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, false);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 10100);
                SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.SeedDispersalId), Is.Zero);
                for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                var choices = preview.FieldDataSession.GetCurrentRoundRewardChoices();
                Assert.That(choices.Choices.Select(choice => choice.OrdinaryUpgrade.Id),
                    Does.Contain(SpeciesUpgradeCatalog.SeedDispersalId));
                var seed = choices.Choices.Single(choice => choice.OrdinaryUpgrade.Id == SpeciesUpgradeCatalog.SeedDispersalId);
                Assert.That(seed.OrdinaryUpgrade.Id, Is.EqualTo(SpeciesUpgradeCatalog.SeedDispersalId));
                var output = TryGetVisualOutputDirectory();
                if (output != null)
                    yield return CaptureCamera(output, "gljp-seed-dispersal-choice", GameObject.Find(SimulationCameraName).GetComponent<Camera>());
                Assert.That(preview.FieldDataSession.ResolveRewardChoice(choices.SourceId, seed.Id, out error), Is.True, error);
                Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.SeedDispersalId), Is.EqualTo(1));
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator LongStrideResearchAddsFasterMovementToEligibleJourneyPool()
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                var profile = root.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                var id = profile.CreateProfile("GLJP Long Stride visual").ProfileId;
                profile.AddRabbitData(60);
                Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.open-ground-sprint", out error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.keen-hearing", out error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.swift-digging", out error), Is.True, error);
                preview.BindMutationResearch(profile.Current);
                Assert.That(FieldDataPermanentProgressionDefinition.CaptureMutationResearch(profile.Current,
                    new SpeciesId("rabbit"))(SpeciesUpgradeCatalog.FasterMovementId), Is.True,
                    "Long Stride research must unlock Faster Movement as a journey Mutation.");
                typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, false);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 10102);
                SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                var poolField = typeof(FieldDataJourneySession).GetField("ordinaryRewardPool",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var pool = (List<SpeciesUpgradeSnapshot>)poolField.GetValue(preview.FieldDataSession);
                Assert.That(pool.Select(upgrade => upgrade.Id), Does.Contain(SpeciesUpgradeCatalog.FasterMovementId),
                    "Long Stride must add Faster Movement to the randomized journey reward pool.");
                var eligible = typeof(FieldDataJourneySession).GetMethod("IsOrdinaryRewardEligible",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That((bool)eligible.Invoke(preview.FieldDataSession,
                    new object[] { pool.Single(upgrade => upgrade.Id == SpeciesUpgradeCatalog.FasterMovementId) }), Is.True,
                    "Faster Movement remains eligible when the current randomized three-choice offer omits it.");
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator HeightenedSensesOffersBothMutationsInFieldData()
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                var profile = root.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                var id = profile.CreateProfile("GLJP senses visual").ProfileId;
                profile.AddRabbitData(50);
                Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.guarded-burrow", out error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.open-ground-sprint", out error), Is.True, error);
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.keen-hearing", out error), Is.True, error);
                preview.BindMutationResearch(profile.Current);
                typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, false);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 10100);
                SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                var choices = preview.FieldDataSession.GetCurrentRoundRewardChoices();
                Assert.That(choices.Choices.Select(choice => choice.OrdinaryUpgrade.Id),
                    Does.Contain(SpeciesUpgradeCatalog.LongVisionId).And.Contain(SpeciesUpgradeCatalog.KeenSensesId));
                var output = TryGetVisualOutputDirectory();
                if (output != null)
                    yield return CaptureCamera(output, "gljp-heightened-senses-choices", GameObject.Find(SimulationCameraName).GetComponent<Camera>());
                var vision = choices.Choices.Single(choice => choice.OrdinaryUpgrade.Id == SpeciesUpgradeCatalog.LongVisionId);
                Assert.That(preview.FieldDataSession.ResolveRewardChoice(choices.SourceId, vision.Id, out error), Is.True, error);
                Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.LongVisionId), Is.EqualTo(1));
            }
            finally { backup.Restore(); }
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator PanicPiggyBankFieldDataSkipShowsAndPaysTheAuthoredTrinket()
        {
            Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1920),
                GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 1080), false);
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            var root = GameObject.Find(DesktopCameraName);
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<TrinketDefinitionAsset>("Assets/Data/TestData/PanicPiggyBank.asset");
            Assert.That(asset, Is.Not.Null);
            var inspector = new UnityEditor.SerializedObject(preview);
            inspector.FindProperty("fieldDataTestTrinket").objectReferenceValue = asset;
            inspector.ApplyModifiedPropertiesWithoutUndo();

            ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
            ExecuteCommand(GetProperty(shell, "ContinueLaunchSelectionCommand"));
            Assert.That(GetProperty(shell, "FieldDataTestRouteVisibility").ToString(), Is.EqualTo("Visible"));
            UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "36", "20", "10100", "2000", "0", "2400", "0.1", "0", "0", "0", false,
                "300", "3", "0", out var error), Is.True, error);
            ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
            var rabbit = preview.PlayerSpecies;
            var rules = preview.GetSpeciesRuleEditValues(rabbit);
            rules.MovementEnabled = false;
            rules.ReproductionEnabled = false;
            rules.Metabolism = "0";
            Assert.That(preview.TryApplySpeciesRuleEditValues(rabbit, rules, out error), Is.True, error);
            ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
            Assert.That(preview.FieldDataSession.Trinket.Id, Is.EqualTo("panic-piggy-bank"));
            preview.PauseSimulation();
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            var cells = preview.Run.Cells;
            var lostRabbit = cells.Topology.PlayableCoordinates.First(p => cells.GetCell(p.x, p.y).SpeciesId == rabbit);
            cells.SetCell(lostRabbit.x, lostRabbit.y, SpeciesCell.Empty);
            for (var tick = 1; tick < FieldDataJourneyDefinition.RoundLengthTicks; tick++)
            {
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            }
            yield return null;

            var camera = GameObject.Find(SimulationCameraName).GetComponent<Camera>();
            var view = camera.GetComponent<NoesisView>().Content;
            var window = view.FindName("SimulationWindow") as Noesis.HeaderedContentControl;
            var panel = window?.Content as Noesis.FrameworkElement;
            var skip = (view.FindName("FieldDataSkipRewardButton")
                ?? panel?.FindName("FieldDataSkipRewardButton")) as Noesis.Button;
            Assert.That(skip, Is.Not.Null);
            Assert.That(skip.Content, Is.EqualTo("SKIP · +10 FD"));
            Assert.That(GetProperty(shell, "FieldDataBreakdownText").ToString(), Does.Contain("Panic Piggy Bank"));
            var output = TryGetVisualOutputDirectory();
            if (output != null)
            {
                yield return CaptureCamera(output, "panic-piggy-bank-offer", camera);
            }

            var balance = preview.FieldDataSession.AvailableFieldData;
            ExecuteCommand(GetProperty(shell, "ContinueWithoutUpgradeCommand"));
            yield return null;
            Assert.That(preview.FieldDataSession.AvailableFieldData, Is.EqualTo(balance + 10));
            Assert.That(GetProperty(shell, "FieldDataBreakdownText").ToString(), Does.Contain("Panic Piggy Bank: +10 FD awarded"));
            if (output != null)
            {
                yield return BringFieldDataElementIntoView(camera, "FieldDataIncomePanel");
                yield return CaptureCamera(output, "panic-piggy-bank-payout", camera);
            }
        }
#endif

        [UnityTest]
        public IEnumerator FieldDataRoundCapturesMutationAndUnspentRabbitAllowance()
        {
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                var profile = root.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                profile.CreateProfile("GLJP allowance visual");
                // Direct scene entry is the developer harness; bind the profile policy explicitly.
                preview.BindMutationResearch(profile.Current);
                typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, false);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 10100);
                SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                yield return null; // Let the shell refresh after the synchronous simulation steps.
                var camera = GameObject.Find(SimulationCameraName).GetComponent<Camera>();
                Assert.That(preview.FieldDataSession.GetCurrentRoundRewardChoices().Choices, Is.Empty,
                    "A fresh profile must not receive unresearched Mutations.");
                Assert.That(GetProperty(shell, "FieldDataStatusText").ToString(),
                    Does.Contain("No Mutations available").And.Contain("future journey"));
                Assert.That(GetProperty(shell, "CanContinueWithoutUpgrade"), Is.EqualTo(true));
                var output = TryGetVisualOutputDirectory();
                if (output != null) yield return CaptureCamera(output, "gljp-journey-mutation", camera);
                ExecuteCommand(GetProperty(shell, "ContinueWithoutUpgradeCommand"));
                Assert.That(GetProperty(shell, "AddRabbitsText").ToString(), Does.Contain("10 LEFT"));
                ExecuteCommand(GetProperty(shell, "AddRabbitsCommand"));
                yield return null;
                Assert.That(GetProperty(shell, "AddRabbitsText").ToString(), Does.Contain("10 LEFT"));
                Assert.That(preview.FieldDataSession.PurchasedRabbitsThisSimulation, Is.Zero);
                Assert.That(GetProperty(shell, "FieldDataStatusText").ToString(), Does.Contain("not enough Field Data"));
                if (output != null)
                {
                    yield return BringFieldDataElementIntoView(camera, "FieldDataIncomePanel");
                    yield return CaptureCamera(output, "gljp-rabbit-purchases-remaining", camera);
                }
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator FieldDataAuthoredRouteCapturesRoundShopReorderAndSuccessEvidence()
        {
            var outputDirectory = TryGetVisualOutputDirectory();
            if (outputDirectory == null)
                Assert.Ignore("Use the visual runner to retain Field Data screenshots.");
            var profileBackup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                yield return null;
                var desktopRoot = GameObject.Find(DesktopCameraName);
                var preview = desktopRoot.GetComponent<SpeciesSimulationPreview>();
                var shell = desktopRoot.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = desktopRoot.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                Assert.That(preview, Is.Not.Null);
                Assert.That(shell, Is.Not.Null);
                var profile = UnityEngine.Object.FindAnyObjectByType<Helper_ProfileSession>();
                if (profile == null) profile = new GameObject("Field Data visual profile").AddComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                profile.CreateProfile("Field Data authored visual route");
                typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, false);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 10100);
                SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
                ExecuteCommand(GetProperty(desktop, "OpenDesktopIconCommand"), "Simulation");
                ExecuteCommand(GetProperty(shell, "ContinueLaunchSelectionCommand"));
                Assert.That(GetProperty(shell, "LaunchSelectionVisibility").ToString(), Is.EqualTo("Collapsed"));
                yield return null;
                yield return null;
                var camera = GameObject.Find(SimulationCameraName).GetComponent<Camera>();
                yield return CaptureCamera(outputDirectory, "fd-01-map-entry", camera);
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
                Assert.That(preview.FieldDataSession, Is.Null);
                yield return CaptureCamera(outputDirectory, "fd-01-selected-route-preview", camera);
                ExecuteCommand(GetProperty(shell, "CloseJourneyMapCommand"));
                yield return CaptureCamera(outputDirectory, "fd-01-return-to-setup", camera);
                ExecuteCommand(GetProperty(shell, "OpenJourneyMapCommand"));
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                var retainedRun = preview.Run;
                yield return CaptureCamera(outputDirectory, "fd-02-running", camera);

                var definition = preview.FieldDataSession.Definition;
                var totalRounds = definition.RoundsPerNode * definition.RouteSimulationCount;
                for (var round = 1; round <= totalRounds; round++)
                {
                    for (var tick = 0; tick < 100; tick++)
                    {
                        var advanced = preview.AdvanceOneTickWhilePaused();
                        if (!advanced)
                        {
                            var run = preview.Run;
                            var rabbitDeaths = run.Metrics.DeathEvents.Where(death =>
                                death.IsCreature && death.Species == run.PlayerSpeciesId).ToArray();
                            var populationRows = run.PopulationHistory.Select(population => FormattableString.Invariant(
                                $"{population.Tick},{population.Plants},{population.GetCount(run.PlayerSpeciesId)},{population.GetCount(new SpeciesId("fox"))}"));
                            File.WriteAllLines(Path.Combine(outputDirectory, "authored-route-populations.csv"),
                                new[] { "tick,plants,rabbits,foxes" }.Concat(populationRows));
                            File.WriteAllLines(Path.Combine(outputDirectory, "authored-route-rabbit-deaths.csv"),
                                new[] { "tick,cause,x,y" }.Concat(rabbitDeaths.Select(death => FormattableString.Invariant(
                                    $"{death.Tick},{death.Cause},{death.X},{death.Y}"))));
                            var resourceDeaths = run.Metrics.DeathEvents.Where(death => !death.IsCreature);
                            File.WriteAllLines(Path.Combine(outputDirectory, "authored-route-resource-deaths.csv"),
                                new[] { "tick,species,cause,x,y" }.Concat(resourceDeaths.Select(death => FormattableString.Invariant(
                                    $"{death.Tick},{death.Species.Value},{death.Cause},{death.X},{death.Y}"))));
                            yield return CaptureCamera(outputDirectory, "gljp-authored-route-unexpected-stop", camera);
                        }
                        Assert.That(advanced, Is.True,
                            $"Authored seed 10100 must reach round {round}; stopped at tick {preview.Run.Tick} "
                            + $"with journey state {preview.FieldDataSession.State}.");
                    }
                    Assert.That(preview.Run, Is.SameAs(retainedRun));
                    if (round == totalRounds) break;
                    var session = preview.FieldDataSession;
                    var shopBoundary = round % definition.RoundsPerNode == 0;
                    var choices = session.GetCurrentRoundRewardChoices() ?? session.GetCurrentNodeRewardChoices();
                    Assert.That(choices, Is.Not.Null);
                    if (round == 1 || round == 2 || shopBoundary)
                        yield return CaptureCamera(outputDirectory, "fd-" + round.ToString("00") + "-reward", camera);
                    Assert.That(choices.Choices.All(choice => !choice.IncomeOffer.HasValue
                        && choice.OrdinaryUpgrade != null
                        && choice.OrdinaryUpgrade.Id != SpeciesUpgradeCatalog.StrongerAttackId), Is.True);
                    if (round == 1 || shopBoundary)
                    {
                        var stateBeforeMap = preview.State;
                        OpenFieldDataMapFromRenderedButton(camera, "FieldDataDecisionMapButton");
                        yield return CaptureCamera(outputDirectory, "fd-round-" + round + "-map", camera);
                        ExecuteCommand(GetProperty(shell, "CloseJourneyMapCommand"));
                        Assert.That(preview.State, Is.EqualTo(stateBeforeMap));
                        Assert.That(preview.Run.Tick, Is.EqualTo(round * 100));
                    }
                    ExecuteCommand(GetProperty(shell, "ContinueWithoutUpgradeCommand"));
                    if (round == 1)
                    {
                        yield return BringFieldDataElementIntoView(camera, "FieldDataIncomePanel");
                        yield return CaptureCamera(outputDirectory, "fd-03-round-actions", camera);
                    }
                    if (shopBoundary)
                    {
                        Assert.That(GetProperty(shell, "FieldDataPopulationControlsVisibility").ToString(), Is.EqualTo("Collapsed"));
                        Assert.That(GetProperty(shell, "FieldDataShopVisibility").ToString(), Is.EqualTo("Collapsed"));
                        yield return CaptureCamera(outputDirectory, "fd-node-" + (round / 6) + "-settlement", camera);
                        ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                        yield return CaptureCamera(outputDirectory, "fd-node-" + (round / 6) + "-map-to-shop", camera);
                        SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode((MonoBehaviour)shell, round / 6 * 2 - 1);
                        yield return BringFieldDataElementIntoView(camera, "FieldDataShopPanel");
                        yield return CaptureCamera(outputDirectory, "fd-shop-" + (round / 6) + "-offers", camera);
                        var visit = session.GetCurrentShopVisit();
                        var incomeShopIndex = visit.Offers.ToList().FindIndex(offer => offer.Kind == FieldDataShopOfferKind.IncomeModifier);
                        if (incomeShopIndex >= 0 && session.Ledger.Balance >= visit.Offers[incomeShopIndex].Cost)
                            ExecuteCommand(GetProperty(shell, "BuyFieldDataShopOffer" + (incomeShopIndex + 1) + "Command"));
                        yield return CaptureCamera(outputDirectory, "fd-shop-" + (round / 6) + "-purchased", camera);
                        if (session.CurrentIncomeExecutionOrder.Count >= 2)
                        {
                            var walletBeforeDraft = session.Ledger.Balance;
                            ExecuteCommand(GetProperty(shell, "StartChosenIncomeReorderCommand"));
                            Assert.That(session.ChosenReorderDraft, Is.Not.Null);
                            var rows = (IList)GetProperty(shell, "ChosenIncomeOrderItems");
                            var multiplierRow = Enumerable.Range(1, rows.Count - 1)
                                .FirstOrDefault(index => ((string)GetProperty(rows[index], "Label")).Contains("×"));
                            if (multiplierRow == 0) multiplierRow = rows.Count - 1;
                            ExecuteCommand(GetProperty(rows[multiplierRow], "MoveUpCommand"));
                            yield return BringFieldDataElementIntoView(camera, "FieldDataReorderDraftPanel");
                            yield return CaptureCamera(outputDirectory, "fd-shop-" + (round / 6) + "-chosen-preview", camera);
                            if (round == 6)
                            {
                                ExecuteCommand(GetProperty(shell, "CancelChosenIncomeReorderCommand"));
                                Assert.That(session.Ledger.Balance, Is.EqualTo(walletBeforeDraft));
                            }
                            else
                            {
                                var chosenCost = session.ChosenReorderDraft.Cost;
                                ExecuteCommand(GetProperty(shell, "ConfirmChosenIncomeReorderCommand"));
                                if (walletBeforeDraft < chosenCost)
                                {
                                    Assert.That(session.Ledger.Balance, Is.EqualTo(walletBeforeDraft));
                                    Assert.That(session.ChosenReorderDraft, Is.Not.Null);
                                    ExecuteCommand(GetProperty(shell, "CancelChosenIncomeReorderCommand"));
                                }
                                else
                                    Assert.That(session.Ledger.Balance, Is.EqualTo(walletBeforeDraft - chosenCost));
                                Assert.That(session.ChosenReorderDraft, Is.Null);
                                yield return BringFieldDataElementIntoView(camera, "FieldDataShopPanel");
                                yield return CaptureCamera(outputDirectory, "fd-shop-" + (round / 6) + "-chosen-applied", camera);
                            }
                        }
                    }
                    ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                    if (shopBoundary)
                    {
                        yield return CaptureCamera(outputDirectory, "fd-shop-" + (round / 6) + "-map-to-simulation", camera);
                        SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode((MonoBehaviour)shell, round / 6 * 2);
                    }
                    preview.PauseSimulation();
                }
                Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
                Assert.That(preview.Run.Tick, Is.EqualTo(totalRounds * definition.RoundLength));
                yield return CaptureCamera(outputDirectory, "fd-" + totalRounds + "-success", camera);
                OpenFieldDataMapFromRenderedButton(camera, "JourneyResultsMapButton");
                yield return CaptureCamera(outputDirectory, "fd-" + totalRounds + "-cleared-map", camera);
                ExecuteCommand(GetProperty(shell, "CloseJourneyMapCommand"));
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
                Assert.That((string)GetProperty(shell, "SelectedUpgradeSummaryText"), Does.Contain("income modifiers"));
                Assert.That((string)GetProperty(shell, "ResultsMessageText"), Does.Contain("Field Data remains"));
                var completedSession = preview.FieldDataSession;
                ExecuteCommand(GetProperty(shell, "PlayNextSimulationCommand"));
                Assert.That(preview.FieldDataSession, Is.SameAs(completedSession));
                yield return CaptureCamera(outputDirectory, "fd-final-node-map", camera);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 10108);
                typeof(SpeciesSimulationPreview).GetField("runNumber", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 0);
                ExecuteCommand(GetProperty(shell, "StartNewJourneyCommand"));
                SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode((MonoBehaviour)shell, 0);
                preview.PauseSimulation();
                Assert.That(completedSession.Ledger.Balance, Is.Zero);
                Assert.That(preview.FieldDataSession.Ledger.Balance, Is.Zero);
                Assert.That(preview.Run.Seed, Is.EqualTo(10108));
                while (preview.FieldDataSession.State != FieldDataJourneyFlowState.Failed && preview.Run.Tick < 600)
                {
                    if (preview.FieldDataSession.State == FieldDataJourneyFlowState.Running)
                        Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                    else
                    {
                        ExecuteCommand(GetProperty(shell, "ContinueWithoutUpgradeCommand"));
                        ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                        preview.PauseSimulation();
                    }
                }
                var restartSurvivors = preview.Run.PopulationHistory.Last().GetCount(preview.PlayerSpecies);
                if (preview.FieldDataSession.State == FieldDataJourneyFlowState.Failed)
                {
                    Assert.That(restartSurvivors, Is.Zero);
                    Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Complete));
                    yield return CaptureCamera(outputDirectory, "fd-natural-failure", camera);
                }
                else
                {
                    Assert.That(preview.Run.Tick, Is.EqualTo(600));
                    Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Shop));
                    Assert.That(restartSurvivors, Is.GreaterThan(0));
                    yield return CaptureCamera(outputDirectory, "fd-restart-first-shop", camera);
                }
            }
            finally
            {
                profileBackup.Restore();
            }
        }

        static void OpenFieldDataMapFromRenderedButton(Camera camera, string name)
        {
            var content = GetProperty(camera.GetComponent("NoesisView"), "Content");
            var button = content.GetType().GetMethod("FindName").Invoke(content, new object[] { name }) as Noesis.Button;
            Assert.That(button, Is.Not.Null);
            Assert.That(button.IsVisible && button.IsEnabled && button.ActualWidth > 0 && button.ActualHeight > 0, Is.True,
                "The map action must be visible and usable on the active panel.");
            ExecuteCommand(GetProperty(button, "Command"));
        }

        static IEnumerator BringFieldDataElementIntoView(Camera camera, string name)
        {
            yield return null;
            yield return null;
            var content = GetProperty(camera.GetComponent("NoesisView"), "Content");
            var element = content.GetType().GetMethod("FindName").Invoke(content, new object[] { name }) as Noesis.FrameworkElement;
            Assert.That(element, Is.Not.Null, "The Field Data view must expose " + name);
            element.BringIntoView();
        }

        [UnityTest]
        public IEnumerator FieldDataIncomeOnlyShopCapturesOwnedOffersAndPaidReorders()
        {
            var outputDirectory = TryGetVisualOutputDirectory();
            if (outputDirectory == null) Assert.Ignore("Use the visual runner to retain Field Data screenshots.");
            var backup = ProfilePlayerPrefsBackup.Capture();
            try
            {
                Screen.SetResolution(GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                    GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;
                yield return null;
                var root = GameObject.Find(DesktopCameraName);
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var profile = UnityEngine.Object.FindAnyObjectByType<Helper_ProfileSession>();
                if (profile == null) profile = new GameObject("Field Data fixture profile").AddComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                profile.CreateProfile("Field Data synthetic ownership fixture");
                UseRectangularScenarioFixture(preview);
                ExecuteCommand(GetProperty(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "OpenDesktopIconCommand"), "Simulation");
                ExecuteCommand(GetProperty(shell, "ContinueLaunchSelectionCommand"));
                Assert.That(GetProperty(shell, "LaunchSelectionVisibility").ToString(), Is.EqualTo("Collapsed"));
                yield return null;
                yield return null;
                Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                    "36", "20", "10100", "2000", "0", "1800", "0.2", "0", "0", "0", false,
                    "300", "10", "0", out var error), Is.True, error);
                var rabbit = new SpeciesId("rabbit");
                var rules = preview.GetSpeciesRuleEditValues(rabbit);
                rules.MovementEnabled = false;
                rules.ReproductionEnabled = false;
                rules.Metabolism = "0";
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                Assert.That(preview.TryApplySpeciesRuleEditValues(rabbit, rules, out error), Is.True, error);
                ExecuteCommand(GetProperty(shell, "StartFieldDataTestJourneyCommand"));
                preview.PauseSimulation();
                var session = preview.FieldDataSession;
                for (var round = 1; round <= 6; round++)
                {
                    for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                    ExecuteCommand(GetProperty(shell, "ContinueWithoutUpgradeCommand"));
                    if (round == 6) break;
                    ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                    preview.PauseSimulation();
                }
                // Fund the synthetic shop fixture so it can exercise both paid reorder paths.
                typeof(FieldDataJourneyLedger).GetProperty(nameof(FieldDataJourneyLedger.Balance))
                    .SetValue(session.Ledger, 1000);
                ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode((MonoBehaviour)shell, 1);
                var camera = GameObject.Find(SimulationCameraName).GetComponent<Camera>();
                var visit = session.GetCurrentShopVisit();
                Assert.That(visit.Offers, Has.Count.EqualTo(2));
                Assert.That((string)GetProperty(shell, "FieldDataShopSummaryText"), Does.Contain("2 offers · Wallet"));
                Assert.That(visit.Offers.All(offer => offer.Kind == FieldDataShopOfferKind.IncomeModifier), Is.True);
                var plusIndex = visit.Offers.ToList().FindIndex(offer => offer.Id == "income-plus-one-per-rabbit");
                var tierIndex = visit.Offers.ToList().FindIndex(offer => offer.Id == "income-multiply-one-point-five");
                Assert.That(plusIndex, Is.GreaterThanOrEqualTo(0));
                Assert.That(tierIndex, Is.GreaterThanOrEqualTo(0));
                Assert.That((string)GetProperty(shell, "FieldDataShopOffer" + (plusIndex + 1) + "Text"), Does.Contain("One-time purchase"));
                Assert.That((string)GetProperty(shell, "FieldDataShopOffer" + (tierIndex + 1) + "Text"), Does.Contain("One-time tier").And.Contain("Replaces previous tier"));
                yield return BringFieldDataElementIntoView(camera, "FieldDataShopPanel");
                var shopContent = GetProperty(camera.GetComponent("NoesisView"), "Content");
                foreach (var index in new[] { plusIndex, tierIndex })
                {
                    var reroll = shopContent.GetType().GetMethod("FindName").Invoke(shopContent,
                        new object[] { "FieldDataShopReroll" + (index + 1) }) as Noesis.Button;
                    Assert.That(reroll, Is.Not.Null);
                    Assert.That(reroll.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
                }
                yield return CaptureCamera(outputDirectory, "gljp-income-shop-offer", camera);
                foreach (var index in new[] { plusIndex, tierIndex })
                {
                    Assert.That(GetProperty(shell, "CanBuyFieldDataShopOffer" + (index + 1)), Is.EqualTo(true));
                    ExecuteCommand(GetProperty(shell, "BuyFieldDataShopOffer" + (index + 1) + "Command"));
                    Assert.That(visit.Offers[index].Purchased, Is.True);
                }
                Assert.That(session.CurrentIncomeExecutionOrder.Count, Is.EqualTo(2));
                yield return CaptureCamera(outputDirectory, "gljp-income-shop-purchased", camera);
                var beforeReroll = session.Ledger.Balance;
                ExecuteCommand(GetProperty(shell, "RandomIncomeReorderCommand"));
                Assert.That(session.Ledger.Balance, Is.EqualTo(beforeReroll - 10));
                Assert.That(session.ChosenReorderDraft, Is.Null);
                ExecuteCommand(GetProperty(shell, "StartChosenIncomeReorderCommand"));
                var rows = (IList)GetProperty(shell, "ChosenIncomeOrderItems");
                ExecuteCommand(GetProperty(rows[0], "MoveDownCommand"));
                var beforeChosen = session.Ledger.Balance;
                yield return BringFieldDataElementIntoView(camera, "FieldDataReorderDraftPanel");
                yield return CaptureCamera(outputDirectory, "fd-fixture-paid-chosen-preview", camera);
                Assert.That(GetProperty(shell, "CanConfirmChosenIncomeReorder"), Is.EqualTo(true));
                ExecuteCommand(GetProperty(shell, "ConfirmChosenIncomeReorderCommand"));
                Assert.That(session.Ledger.Balance, Is.EqualTo(beforeChosen - 110));
                Assert.That(visit.ReorderPriceStep, Is.EqualTo(2));
                yield return BringFieldDataElementIntoView(camera, "FieldDataShopPanel");
                yield return CaptureCamera(outputDirectory, "fd-fixture-paid-reorders-applied", camera);
                ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode((MonoBehaviour)shell, 2);
                preview.PauseSimulation();
                for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                ExecuteCommand(GetProperty(shell, "OpenJourneyMapCommand"));
                ExecuteCommand(GetProperty(shell, "CloseJourneyMapCommand"));
                Assert.That(session.GlobalRound, Is.EqualTo(7));
                Assert.That(session.GetCurrentRoundRewardChoices().Choices, Has.Count.EqualTo(3));
                Assert.That(GetProperty(shell, "CanPurchaseRewardOption1"), Is.EqualTo(true));
                yield return CaptureCamera(outputDirectory, "fd-round-7-after-shop-mutations", camera);
                var beforeReward = session.Ledger.Balance;
                ExecuteCommand(GetProperty(shell, "PurchaseRewardOption1Command"));
                Assert.That(session.GetCurrentRoundRewardChoices().Resolved, Is.True);
                Assert.That(session.Ledger.Balance, Is.EqualTo(beforeReward));
                Assert.That(GetProperty(shell, "CanAddRabbits"), Is.EqualTo(true));
                ExecuteCommand(GetProperty(shell, "AddRabbitsCommand"));
                Assert.That(session.Ledger.Balance, Is.EqualTo(beforeReward - 10));
                yield return BringFieldDataElementIntoView(camera, "FieldDataIncomePanel");
                yield return CaptureCamera(outputDirectory, "fd-round-7-after-shop-population-purchase", camera);

                var laterTiers = new[]
                {
                    (Id: "income-multiply-one-point-seven-five", Multiplier: 1.75m),
                    (Id: "income-multiply-two", Multiplier: 2m),
                };
                var activeMultiplier = 1.5m;
                var roundsPerNode = session.Definition.RoundsPerNode;
                Assert.That(session.Definition.RouteSimulationCount, Is.EqualTo(4));
                var totalRounds = roundsPerNode * session.Definition.RouteSimulationCount;
                ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                preview.PauseSimulation();

                for (var round = 8; round <= totalRounds; round++)
                {
                    for (var tick = 0; tick < session.Definition.RoundLength; tick++)
                        Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True, $"Could not advance round {round}.");
                    var payout = session.Ledger.Awards.Single(award =>
                        award.Kind == FieldDataAwardKind.PopulationPayout && award.GlobalRound == round);
                    Assert.That(payout.Income.Steps.Single(step =>
                        step.Operation == FieldDataIncomeOperation.MultiplyPopulationPayout).ModifierValue,
                        Is.EqualTo(activeMultiplier), $"Payout multiplier for round {round}.");
                    if (round == totalRounds) break;

                    ExecuteCommand(GetProperty(shell, "ContinueWithoutUpgradeCommand"));
                    ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                    if (round % roundsPerNode == 0)
                    {
                        var shop = round / roundsPerNode;
                        var tier = laterTiers[shop - 2];
                        SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode((MonoBehaviour)shell, shop * 2 - 1);
                        var laterOffer = session.GetCurrentShopVisit().Offers.Single();
                        Assert.That(laterOffer.Id, Is.EqualTo(tier.Id));
                        Assert.That((string)GetProperty(shell, "FieldDataShopSummaryText"), Does.Contain("1 offer · Wallet"));
                        Assert.That(GetProperty(shell, "CanBuyFieldDataShopOffer1"), Is.EqualTo(true));
                        yield return BringFieldDataElementIntoView(camera, "FieldDataShopPanel");
                        yield return CaptureCamera(outputDirectory, $"gljp-income-shop-{shop}-offer", camera);

                        var balanceBeforePurchase = session.Ledger.Balance;
                        var awardsBeforePurchase = session.Ledger.Awards.ToArray();
                        ExecuteCommand(GetProperty(shell, "BuyFieldDataShopOffer1Command"));
                        Assert.That(laterOffer.Purchased, Is.True);
                        Assert.That(session.Ledger.Balance, Is.EqualTo(balanceBeforePurchase - laterOffer.Cost));
                        Assert.That(session.Ledger.Awards, Is.EquivalentTo(awardsBeforePurchase));
                        activeMultiplier = tier.Multiplier;
                        Assert.That(session.CurrentIncomeExecutionOrder.Single(modifier =>
                            modifier.Operation == FieldDataIncomeOperation.MultiplyPopulationPayout).Value,
                            Is.EqualTo(activeMultiplier));
                        yield return CaptureCamera(outputDirectory, $"gljp-income-shop-{shop}-purchased", camera);

                        ExecuteCommand(GetProperty(shell, "ContinueJourneyCommand"));
                        SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode((MonoBehaviour)shell, shop * 2);
                    }
                    preview.PauseSimulation();
                }
                Assert.That(session.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
                yield return CaptureCamera(outputDirectory, "gljp-income-route-success", camera);
            }
            finally { backup.Restore(); }
        }

        [UnityTest]
        public IEnumerator LegacySquareGridSettingsMigrateOnStartup()
        {
            var keys = new[]
            {
                CurrentDefaultSettingsKey,
                PreviousDefaultSettingsKey,
                LegacyDefaultSettingsKey,
            };
            var hadValues = new bool[keys.Length];
            var originalValues = new string[keys.Length];
            for (var i = 0; i < keys.Length; i++)
            {
                hadValues[i] = PlayerPrefs.HasKey(keys[i]);
                originalValues[i] = PlayerPrefs.GetString(keys[i]);
            }

            try
            {
                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;

                var desktopRoot = GameObject.Find(DesktopCameraName);
                Assert.That(desktopRoot, Is.Not.Null);
                var preview = desktopRoot.GetComponent<SpeciesSimulationPreview>();
                Assert.That(preview, Is.Not.Null);
                Assert.That(((UnityEngine.Object)GetProperty(preview, "SelectedScenario")).name, Is.EqualTo("ForestEdge"));

                preview.SaveCurrentSettingsAsDefault();
                var authoredScenario = preview.SelectedScenario.CreateRuntimeData();
                var expectedWidth = authoredScenario.Width;
                var expectedHeight = authoredScenario.Height;
                var authoredSettings = PlayerPrefs.GetString(CurrentDefaultSettingsKey);
                var legacySettings = authoredSettings
                    .Replace($"\"width\":{(int)GetProperty(preview, "GridWidth")}", "\"width\":64")
                    .Replace($"\"height\":{(int)GetProperty(preview, "GridHeight")}", "\"height\":64");
                StringAssert.Contains("\"width\":64", legacySettings);
                StringAssert.Contains("\"height\":64", legacySettings);

                PlayerPrefs.SetString(PreviousDefaultSettingsKey, legacySettings);
                PlayerPrefs.DeleteKey(CurrentDefaultSettingsKey);
                PlayerPrefs.Save();

                yield return SceneManager.LoadSceneAsync(SceneName);
                yield return null;

                desktopRoot = GameObject.Find(DesktopCameraName);
                preview = desktopRoot.GetComponent<SpeciesSimulationPreview>();
                Assert.That(GetProperty(preview, "GridWidth"), Is.EqualTo(expectedWidth));
                Assert.That(GetProperty(preview, "GridHeight"), Is.EqualTo(expectedHeight));
                var migratedSettings = PlayerPrefs.GetString(CurrentDefaultSettingsKey);
                StringAssert.Contains($"\"width\":{expectedWidth}", migratedSettings);
                StringAssert.Contains($"\"height\":{expectedHeight}", migratedSettings);
            }
            finally
            {
                for (var i = 0; i < keys.Length; i++)
                {
                    if (hadValues[i])
                    {
                        PlayerPrefs.SetString(keys[i], originalValues[i]);
                    }
                    else
                    {
                        PlayerPrefs.DeleteKey(keys[i]);
                    }
                }

                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator GalapagOSDesktopHomeCapturesVisualEvidenceWithoutOpeningWindows()
        {
            Screen.SetResolution(
                GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720),
                false);
            yield return null;
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;

            var desktopRoot = GameObject.Find(DesktopCameraName);
            Assert.That(desktopRoot, Is.Not.Null);
            var desktopCamera = desktopRoot.GetComponent<Camera>();
            Assert.That(desktopCamera, Is.Not.Null);
            Assert.That(desktopCamera.enabled, Is.True);

            var viewModel = desktopRoot.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            Assert.That(viewModel, Is.Not.Null);
            Assert.That(
                GetProperty(viewModel, "LabWindowVisibility").ToString(),
                Is.EqualTo("Collapsed"),
                "The desktop home screen must start without the legacy Lab placeholder window.");
            var openWindows = (System.Collections.IList)GetProperty(viewModel, "OpenDesktopWindows");
            Assert.That(openWindows.Count, Is.Zero, "Home capture must start before any desktop app is opened.");

            var outputDirectory = TryGetVisualOutputDirectory();
            if (outputDirectory == null)
            {
                Assert.Pass("Set CELLSIM_VISUAL_OUTPUT to capture GalapagOS desktop-home evidence.");
            }

            yield return CaptureCamera(outputDirectory, "01-galapagos-desktop-home", desktopCamera);
        }

        [UnityTest]
        public IEnumerator GeneLabOfferCapturesLockedAndActiveStates()
        {
            Screen.SetResolution(
                GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720), false);
            yield return null;
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            var desktopRoot = GameObject.Find(DesktopCameraName);
            Assert.That(desktopRoot, Is.Not.Null);
            var desktop = desktopRoot.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var session = desktopRoot.GetComponent<Helper_ProfileSession>();
            Assert.That(desktop, Is.Not.Null);
            Assert.That(session, Is.Not.Null);
            session.SetPlaytimeTracking(false);
            // This visual fixture enters the permanent Gene Lab flow explicitly rather than
            // the standalone desktop's legacy POC default.
            desktop.GetType().GetMethod("BindProfileSession")?.Invoke(desktop, new object[] { session, true });
            var backup = ProfilePlayerPrefsBackup.Capture();
            session.CreateProfile("Gene Lab visual");
            var open = GetProperty(desktop, "OpenDesktopIconCommand");
            open.GetType().GetMethod("Execute")?.Invoke(open, new object[] { "Gene Lab" });
            var windows = (System.Collections.IList)GetProperty(desktop, "OpenDesktopWindows");
            Assert.That(windows.Count, Is.EqualTo(1));
            var lab = GetProperty(windows[0], "GenomeLab");
            var outputDirectory = TryGetVisualOutputDirectory();
            if (outputDirectory != null)
                yield return CaptureCamera(outputDirectory, "gene-lab-locked", desktopRoot.GetComponent<Camera>());

            session.AddRabbitData(20);
            session.AddResearchData(1);
            for (var index = 1; index <= 3; index++)
                session.RecordCompletedRun($"visual-genome-{index}");
            Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.True);
            GetProperty(lab, "PurchaseLicenseCommand").GetType().GetMethod("Execute")
                ?.Invoke(GetProperty(lab, "PurchaseLicenseCommand"), new object[] { null });
            GetProperty(lab, "PurchaseNodeCommand").GetType().GetMethod("Execute")
                ?.Invoke(GetProperty(lab, "PurchaseNodeCommand"), new object[] { null });
            Assert.That(GetProperty(windows[0], "ActiveGenomeCapacityText"), Is.EqualTo("1 / 8"));
            if (outputDirectory != null)
                yield return CaptureCamera(outputDirectory, "gene-lab-permanent-node-active", desktopRoot.GetComponent<Camera>());

            yield return SceneManager.LoadSceneAsync("MainMenu");
            backup.Restore();
        }

        [UnityTest]
        public IEnumerator GalapagOSDesktopAndSimulationCaptureGameViewEvidence()
        {
            Screen.SetResolution(
                GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280),
                GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720),
                false);
            yield return null;
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;

            var desktopRoot = GameObject.Find(DesktopCameraName);
            Assert.That(desktopRoot, Is.Not.Null);
            var viewModel = desktopRoot.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            Assert.That(viewModel, Is.Not.Null);

            var outputDirectory = TryGetVisualOutputDirectory();
            if (outputDirectory == null)
            {
                Assert.Pass("Set CELLSIM_VISUAL_OUTPUT to capture GalapagOS Game-view evidence.");
            }

            var openCommand = GetProperty(viewModel, "OpenDesktopIconCommand");
            yield return CaptureCamera(outputDirectory, "01-galapagos-desktop-home", desktopRoot.GetComponent<Camera>());

            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Field Notes" });
            var fieldNotesWindows = (System.Collections.IList)GetProperty(viewModel, "OpenDesktopWindows");
            Assert.That(fieldNotesWindows.Count, Is.EqualTo(1));
            Assert.That(GetProperty(fieldNotesWindows[0], "FieldGuideSurfaceVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That((float)GetProperty(fieldNotesWindows[0], "Width"), Is.InRange(1040f, 1510f));
            Assert.That((float)GetProperty(fieldNotesWindows[0], "Height"), Is.InRange(560f, 820f));
            yield return CaptureCamera(outputDirectory, "02-galapagos-field-notes", desktopRoot.GetComponent<Camera>());

            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Settings" });
            var openWindows = (System.Collections.IList)GetProperty(viewModel, "OpenDesktopWindows");
            Assert.That(openWindows.Count, Is.EqualTo(2));
            Assert.That(GetProperty(openWindows[1], "SettingsSurfaceVisibility").ToString(), Is.EqualTo("Visible"));
            yield return null;
            yield return null;
            yield return null;
            yield return CaptureCamera(outputDirectory, "02b-galapagos-settings", desktopRoot.GetComponent<Camera>());

            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Simulation" });
            yield return null;
            yield return null;
            yield return null;
            var simulationCamera = GameObject.Find(SimulationCameraName)?.GetComponent<Camera>();
            Assert.That(simulationCamera, Is.Not.Null);
            var preview = desktopRoot.GetComponent("SaltyGame.SpeciesSimulationPreview");
            var simulationViewModel = desktopRoot.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(simulationViewModel, Is.Not.Null);
            Assert.That(GetProperty(preview, "State").ToString(), Is.EqualTo("Ready"));
            Assert.That(GetProperty(simulationViewModel, "LaunchSelectionVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapVisibility").ToString(), Is.EqualTo("Collapsed"));
            yield return CaptureCamera(outputDirectory, "03-galapagos-species-scenario-selection", simulationCamera);
            ExecuteCommand(GetProperty(simulationViewModel, "LeaveLaunchSelectionCommand"));
            Assert.That(desktopRoot.GetComponent<Camera>().enabled, Is.True);
            ExecuteCommand(openCommand, "Simulation");
            Assert.That(GetProperty(simulationViewModel, "LaunchSelectionVisibility").ToString(), Is.EqualTo("Visible"));
            ExecuteCommand(GetProperty(simulationViewModel, "ContinueLaunchSelectionCommand"));
            Assert.That(GetProperty(simulationViewModel, "LaunchSelectionVisibility").ToString(), Is.EqualTo("Collapsed"));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapVisibility").ToString(), Is.EqualTo("Visible"));
            for (var frame = 0; frame < 10; frame++) yield return null;
            ResetJourneyHover(simulationViewModel, ((SpeciesSimulationPreview)preview).JourneyMap.StartNode.NodeId);
            yield return null;
            yield return CaptureCamera(outputDirectory, "03a-galapagos-journey-map", simulationCamera, settleFrames: 0);
            var journeyContent = GetProperty(simulationCamera.GetComponent("NoesisView"), "Content");
            var mapScroll = journeyContent.GetType().GetMethod("FindName")
                ?.Invoke(journeyContent, new object[] { "JourneyMapScroll" });
            Assert.That(mapScroll, Is.Not.Null);
            Assert.That((float)GetProperty(mapScroll, "ScrollableWidth"), Is.GreaterThan(1800f));
            var scrollViewer = (Noesis.ScrollViewer)mapScroll;
            var wheel = new Noesis.MouseWheelEventArgs(scrollViewer, Noesis.UIElement.PreviewMouseWheelEvent, -120);
            scrollViewer.RaiseEvent(wheel);
            yield return null;
            yield return null;
            Assert.That(wheel.Handled, Is.True);
            Assert.That(scrollViewer.HorizontalOffset, Is.GreaterThan(0f));
            mapScroll.GetType().GetMethod("ScrollToHorizontalOffset")?.Invoke(mapScroll, new object[] { 926.6667f });
            yield return null;
            yield return null;
            Assert.That((float)GetProperty(mapScroll, "HorizontalOffset"), Is.EqualTo(926.6667f).Within(1f));
            yield return CaptureCamera(outputDirectory, "03b-galapagos-journey-middle", simulationCamera, settleFrames: 0);
            mapScroll.GetType().GetMethod("ScrollToHorizontalOffset")?.Invoke(mapScroll,
                new[] { GetProperty(mapScroll, "ScrollableWidth") });
            yield return null;
            yield return null;
            yield return CaptureCamera(outputDirectory, "03c-galapagos-journey-right", simulationCamera, settleFrames: 0);
            ExecuteCommand(GetProperty(simulationViewModel, "CloseJourneyMapCommand"));
            ExecuteCommand(openCommand, "Simulation");
            Assert.That(GetProperty(simulationViewModel, "LaunchSelectionVisibility").ToString(), Is.EqualTo("Visible"));
            ExecuteCommand(GetProperty(simulationViewModel, "ContinueLaunchSelectionCommand"));
            yield return null;
            yield return null;
            Assert.That(scrollViewer.HorizontalOffset, Is.EqualTo(0f).Within(1f),
                "Reopening the journey should return to the available trailheads.");
            var seedfallHover = FindJourneyNode(simulationViewModel, "seedfall");
            ExecuteCommand(GetProperty(seedfallHover, "HoverCommand"));
            Assert.That(GetProperty(seedfallHover, "LabelVisibility").ToString(), Is.EqualTo("Visible"));
            yield return null;
            yield return null;
            yield return CaptureCamera(outputDirectory, "03d-galapagos-journey-node-hover", simulationCamera, settleFrames: 0);
            ExecuteCommand(GetProperty(seedfallHover, "LeaveCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "forest-edge-start"), "ChooseCommand"));
            yield return null;
            yield return CaptureCamera(outputDirectory, "03e-galapagos-first-reward", simulationCamera);
            var firstRewards = (Array)GetProperty(simulationViewModel, "JourneyRewardItems");
            ExecuteCommand(GetProperty(firstRewards.GetValue(0), "ChooseCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "first-cycle"), "ChooseCommand"));
            yield return null;
            yield return null;
            yield return null;
            yield return CaptureCamera(
                outputDirectory,
                "03-galapagos-simulation",
                simulationCamera);

            Assert.That(simulationCamera.enabled, Is.True);
            Assert.That(desktopRoot.GetComponent<Camera>().enabled, Is.False);

            Assert.That(GetProperty(preview, "State").ToString(), Is.EqualTo("Running"));
            Assert.That(GetProperty(simulationViewModel, "SettingsVisibility").ToString(), Is.EqualTo("Collapsed"));
            Assert.That(GetProperty(simulationViewModel, "RunningVisibility").ToString(), Is.EqualTo("Visible"));
            var authoredScenario = ((SpeciesSimulationPreview)preview).SelectedScenario;
            Assert.That(authoredScenario.name, Is.EqualTo("ForestEdge"));
            var authoredData = authoredScenario.CreateRuntimeData();
            Assert.That(GetProperty(GetProperty(preview, "PlayerSpecies"), "Value"), Is.EqualTo("rabbit"));
            Assert.That(GetProperty(preview, "GridWidth"), Is.EqualTo(authoredData.Width));
            Assert.That(GetProperty(preview, "GridHeight"), Is.EqualTo(authoredData.Height));

            var boardViewModel = desktopRoot.GetComponent("SaltyGame.VM_SimulationBoard");
            Assert.That(boardViewModel, Is.Not.Null);
            var snapshot = GetProperty(boardViewModel, "Snapshot");
            Assert.That(snapshot, Is.Not.Null);
            Assert.That(GetProperty(snapshot, "Width"), Is.EqualTo(authoredData.Width));
            Assert.That(GetProperty(snapshot, "Height"), Is.EqualTo(authoredData.Height));

            Assert.That(GetProperty(simulationViewModel, "HerbivorePopulation"), Is.GreaterThan(0));
            Assert.That(GetProperty(simulationViewModel, "CarnivorePopulation"), Is.GreaterThan(0));

            ((SpeciesSimulationPreview)preview).PauseSimulation();
            var clearEventReaction = simulationViewModel.GetType().GetMethod(
                "ClearEventReaction", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(clearEventReaction, Is.Not.Null);
            clearEventReaction.Invoke(simulationViewModel, null);
            Assert.That(
                GetProperty(simulationViewModel, "EventReactionVisibility").ToString(),
                Is.EqualTo("Collapsed"),
                "The baseline capture should start with the event panel hidden.");
            var host = desktopRoot.GetComponent("SaltyGame.GalapagOSDesktopNoesisHost");
            Assert.That(host, Is.Not.Null);
            var board = host
                .GetType()
                .GetField("simulationBoard", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(host);
            Assert.That(board, Is.Not.Null);
            var presentFoxReaction = simulationViewModel.GetType().GetMethod(
                "PresentFoxHuntReaction",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(presentFoxReaction, Is.Not.Null);
            var setHuntCue = board.GetType().GetMethod("SetFoxHuntCue");
            Assert.That(setHuntCue, Is.Not.Null);
            var boardSnapshot = (SimulationBoardSnapshot)snapshot;
            var foxId = new SpeciesId("fox");
            setHuntCue.Invoke(board, new object[] { 0, 0, -1 });
            yield return null;
            yield return CaptureCamera(outputDirectory, "04-fox-hunt-before", simulationCamera, settleFrames: 1);
            var foxFound = false;
            for (var y = 0; y < boardSnapshot.Height && !foxFound; y++)
            {
                for (var x = 0; x < boardSnapshot.Width; x++)
                {
                    if (boardSnapshot.GetCell(x, y).SpeciesId != foxId)
                    {
                        continue;
                    }

                    setHuntCue.Invoke(board, new object[] { x, y, boardSnapshot.Tick + 1 });
                    foxFound = true;
                    break;
                }
            }

            Assert.That(foxFound, Is.True, "Visual proof needs a Fox on the board.");
            presentFoxReaction.Invoke(simulationViewModel, null);
            Assert.That(GetProperty(simulationViewModel, "EventReactionVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(GetProperty(simulationViewModel, "EventReactionFoxVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(GetProperty(simulationViewModel, "EventReactionTitleText"), Is.EqualTo("SNEAKY PAWS!"));
            yield return CaptureCamera(outputDirectory, "05-fox-hunt-cue", simulationCamera, settleFrames: 1);

            var setMatingCue = board.GetType().GetMethod("SetMatingCue");
            Assert.That(setMatingCue, Is.Not.Null);
            var presentBirthReaction = simulationViewModel.GetType().GetMethod(
                "PresentBirthReaction",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(presentBirthReaction, Is.Not.Null);
            setMatingCue.Invoke(board, new object[] { 0, 0, 0, 0, 0, 0, -1 });
            yield return null;
            yield return CaptureCamera(outputDirectory, "06-mating-before", simulationCamera, settleFrames: 1);

            var rabbitId = new SpeciesId("rabbit");
            var rabbitFound = false;
            for (var y = 0; y < boardSnapshot.Height && !rabbitFound; y++)
            {
                for (var x = 0; x < boardSnapshot.Width; x++)
                {
                    if (boardSnapshot.GetCell(x, y).SpeciesId != rabbitId)
                    {
                        continue;
                    }

                    var mateX = x + 1 < boardSnapshot.Width ? x + 1 : x - 1;
                    var childY = y + 1 < boardSnapshot.Height ? y + 1 : y - 1;
                    setMatingCue.Invoke(board, new object[] { x, y, mateX, y, x, childY, boardSnapshot.Tick + 2 });
                    rabbitFound = true;
                    break;
                }
            }

            Assert.That(rabbitFound, Is.True, "Visual proof needs a Rabbit on the board.");
            presentBirthReaction.Invoke(simulationViewModel, new object[] { 1, false });
            Assert.That(GetProperty(simulationViewModel, "EventReactionVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(GetProperty(simulationViewModel, "EventReactionRabbitVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(GetProperty(simulationViewModel, "EventReactionTitleText"), Is.EqualTo("NEW LITTLE LIFE!"));
            yield return CaptureCamera(outputDirectory, "07-mating-cue", simulationCamera, settleFrames: 12);
        }

        [UnityTest]
        public IEnumerator JourneyReportReturnsToMapWithAvailableRoutes()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            yield return null;

            var desktopRoot = GameObject.Find(DesktopCameraName);
            var preview = desktopRoot?.GetComponent<SpeciesSimulationPreview>();
            var desktopViewModel = desktopRoot?.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var simulationViewModel = desktopRoot?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(desktopViewModel, Is.Not.Null);
            Assert.That(simulationViewModel, Is.Not.Null);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out var message), Is.True, message);

            ExecuteCommand(GetProperty(desktopViewModel, "OpenDesktopIconCommand"), "Simulation");
            Assert.That(GetProperty(simulationViewModel, "LaunchSelectionVisibility").ToString(), Is.EqualTo("Visible"));
            ExecuteCommand(GetProperty(simulationViewModel, "ContinueLaunchSelectionCommand"));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapVisibility").ToString(), Is.EqualTo("Visible"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "forest-edge-start"), "ChooseCommand"));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyNodeReward));
            var popupChoices = (Array)GetProperty(simulationViewModel, "JourneyRewardItems");
            Assert.That(popupChoices.Length, Is.EqualTo(4));
            ExecuteCommand(GetProperty(popupChoices.GetValue(0), "ChooseCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "first-cycle"), "ChooseCommand"));
            for (var phase = 1; phase <= 5; phase++)
            {
                var deadline = Time.realtimeSinceStartup + 5f;
                while (preview.State != SpeciesPreviewState.PhaseDecision
                       && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                ExecuteCommand(GetProperty(simulationViewModel, "ContinueWithoutUpgradeCommand"));
            }

            var boundaryDeadline = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.JourneyDecision
                   && Time.realtimeSinceStartup < boundaryDeadline)
            {
                yield return null;
            }
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapVisibility").ToString(), Is.EqualTo("Collapsed"));
            Assert.That(GetProperty(simulationViewModel, "ResultsVisibility").ToString(), Is.EqualTo("Visible"));
            var outputDirectory = TryGetVisualOutputDirectory();
            var simulationCamera = GameObject.Find(SimulationCameraName)?.GetComponent<Camera>();
            if (outputDirectory != null && simulationCamera != null)
            {
                yield return CaptureCamera(outputDirectory, "08-cycle-one-report", simulationCamera);
            }
            ExecuteCommand(GetProperty(simulationViewModel, "PlayNextSimulationCommand"));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapVisibility").ToString(), Is.EqualTo("Visible"));
            if (outputDirectory != null && simulationCamera != null)
            {
                yield return CaptureCamera(outputDirectory, "09-cycle-one-route-choice", simulationCamera);
            }
            var noesisView = GameObject.Find(SimulationCameraName)?.GetComponent("NoesisView");
            Assert.That(noesisView, Is.Not.Null);
            var viewContent = GetProperty(noesisView, "Content");
            var mapPanel = viewContent.GetType().GetMethod("FindName")
                ?.Invoke(viewContent, new object[] { "JourneyMapPanel" });
            Assert.That(mapPanel, Is.Not.Null);
            Assert.That(GetProperty(mapPanel, "IsVisible"), Is.EqualTo(true));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapRouteGeometry"), Is.Not.Null);
            var visibleNodes = (Array)GetProperty(simulationViewModel, "JourneyMapNodes");
            Assert.That(visibleNodes.Length, Is.EqualTo(preview.JourneyMap.Nodes.Count));
            var seedfall = FindJourneyNode(simulationViewModel, "seedfall");
            Assert.That(GetProperty(seedfall, "CanChoose"), Is.EqualTo(true));
            ExecuteCommand(GetProperty(seedfall, "HoverCommand"));
            Assert.That(GetProperty(simulationViewModel, "JourneyDetailTitle"), Is.EqualTo(GetProperty(seedfall, "Title")));
            Assert.That(GetProperty(simulationViewModel, "JourneyDetailDescription"), Is.EqualTo(GetProperty(seedfall, "Description")));
            ExecuteCommand(GetProperty(seedfall, "ChooseCommand"));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyNodeReward));
            Assert.That(GetProperty(simulationViewModel, "JourneyNodePopupVisibility").ToString(), Is.EqualTo("Visible"));
            if (outputDirectory != null && simulationCamera != null)
            {
                yield return CaptureCamera(outputDirectory, "10-habitat-condition-popup", simulationCamera);
            }
            var conditionChoices = (Array)GetProperty(simulationViewModel, "JourneyRewardItems");
            Assert.That(conditionChoices.Length, Is.EqualTo(1));
            ExecuteCommand(GetProperty(conditionChoices.GetValue(0), "ChooseCommand"));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapVisibility").ToString(), Is.EqualTo("Visible"));
            var secondSimulation = FindJourneyNode(simulationViewModel, "burrow-study");
            Assert.That(GetProperty(secondSimulation, "CanChoose"), Is.EqualTo(true));
            if (outputDirectory != null && simulationCamera != null)
            {
                yield return CaptureCamera(outputDirectory, "11-next-simulation-available", simulationCamera);
            }
            ExecuteCommand(GetProperty(secondSimulation, "ChooseCommand"));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            Assert.That(GetProperty(simulationViewModel, "JourneyMapVisibility").ToString(), Is.EqualTo("Collapsed"));
        }

        [UnityTest]
        public IEnumerator ReopeningSimulationAfterResultsStartsANewRun()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            yield return null;

            var desktopRoot = GameObject.Find(DesktopCameraName);
            Assert.That(desktopRoot, Is.Not.Null);
            var desktopViewModel = desktopRoot.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var openCommand = GetProperty(desktopViewModel, "OpenDesktopIconCommand");
            var preview = desktopRoot.GetComponent<SpeciesSimulationPreview>();
            var simulationViewModel = desktopRoot.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(preview, Is.Not.Null);
            Assert.That(simulationViewModel, Is.Not.Null);

            Assert.That(preview.TryApplyContinuousPhases(true, "1", out var phaseMessage), Is.True, phaseMessage);
            ExecuteCommand(openCommand, "Simulation");
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            ExecuteCommand(GetProperty(simulationViewModel, "ContinueLaunchSelectionCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "forest-edge-start"), "ChooseCommand"));
            var rewards = (Array)GetProperty(simulationViewModel, "JourneyRewardItems");
            ExecuteCommand(GetProperty(rewards.GetValue(0), "ChooseCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "first-cycle"), "ChooseCommand"));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));

            var completedRun = preview.Run;
            preview.EndSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            yield return null;
            ExecuteCommand(GetProperty(simulationViewModel, "ReturnToLabCommand"));

            ExecuteCommand(openCommand, "Simulation");
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(preview.Run, Is.Not.SameAs(completedRun));
            ExecuteCommand(GetProperty(simulationViewModel, "ContinueLaunchSelectionCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "forest-edge-start"), "ChooseCommand"));
            var secondRewards = (Array)GetProperty(simulationViewModel, "JourneyRewardItems");
            ExecuteCommand(GetProperty(secondRewards.GetValue(0), "ChooseCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationViewModel, "first-cycle"), "ChooseCommand"));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Running));
            var reopenedRun = preview.Run;
            ExecuteCommand(openCommand, "Simulation");
            Assert.That(preview.Run, Is.SameAs(reopenedRun), "Opening an already running simulation must not start another run.");
            Assert.That(preview.Progression.PurchasedUpgradeCount, Is.EqualTo(1));
            Assert.That(preview.Progression.Currency, Is.Zero);
            yield return null;
            Assert.That(GetProperty(simulationViewModel, "ResultsVisibility").ToString(), Is.EqualTo("Collapsed"));

            preview.EndSimulation();
            yield return null;
            ExecuteCommand(GetProperty(simulationViewModel, "OpenJourneyMapCommand"));
            var content = GetProperty(GameObject.Find(SimulationCameraName).GetComponent("NoesisView"), "Content");
            var navigation = (Noesis.ScrollViewer)content.GetType().GetMethod("FindName")
                ?.Invoke(content, new object[] { "JourneyMapScroll" });
            Assert.That(navigation, Is.Not.Null);
            yield return null;
            yield return null;
            Assert.That(navigation.ScrollableWidth, Is.GreaterThan(1800f));
            navigation.ScrollToHorizontalOffset(navigation.ScrollableWidth);
            yield return null;
            yield return null;
            Assert.That(navigation.HorizontalOffset, Is.GreaterThan(1800f));
            ExecuteCommand(GetProperty(simulationViewModel, "StartNewJourneyCommand"));
            yield return null;
            yield return null;
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(navigation.HorizontalOffset, Is.EqualTo(0f).Within(1f));
            ExecuteCommand(GetProperty(simulationViewModel, "CloseJourneyMapCommand"));
        }

        static object GetProperty(object target, string propertyName)
        {
            var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            Assert.That(property, Is.Not.Null, $"Expected property '{propertyName}'.");
            return property.GetValue(target);
        }

        static void ExecuteCommand(object command, params object[] arguments)
        {
            Assert.That(command, Is.Not.Null);
            var parameters = arguments.Length == 0 ? new object[] { null } : arguments;
            Assert.That((bool)command.GetType().GetMethod("CanExecute")?.Invoke(command, parameters), Is.True);
            command.GetType().GetMethod("Execute")?.Invoke(command, parameters);
        }

        internal static void UseRectangularScenarioFixture(SpeciesSimulationPreview preview)
        {
            var authored = preview.SelectedScenario;
            if (authored == null || authored.CreateRuntimeData().Topology is RectangularGridTopology)
                return;

            var scene = preview.gameObject.scene;
            var scenario = UnityEngine.Object.Instantiate(authored);
            scenario.name = authored.name;
            JsonUtility.FromJsonOverwrite("{\"mapLayout\":{\"shape\":0,\"explicitLayout\":false}}", scenario);
            var options = preview.ScenarioOptions.ToArray();
            var selection = preview.SelectedScenarioIndex;
            options[selection] = scenario;
            SceneManager.sceneUnloaded += ReleaseFixture;
            preview.ConfigureScenarioOptions(options, selection);

            void ReleaseFixture(Scene unloaded)
            {
                if (unloaded != scene) return;
                SceneManager.sceneUnloaded -= ReleaseFixture;
                UnityEngine.Object.Destroy(scenario);
            }
        }

        internal static void ChooseFirstForestEdgeCycle(Component simulationShell)
        {
            Assert.That(simulationShell, Is.Not.Null);
            ExecuteCommand(GetProperty(simulationShell, "ContinueLaunchSelectionCommand"));
            Assert.That(GetProperty(simulationShell, "JourneyMapVisibility").ToString(), Is.EqualTo("Visible"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationShell, "forest-edge-start"), "ChooseCommand"));
            var rewards = (Array)GetProperty(simulationShell, "JourneyRewardItems");
            ExecuteCommand(GetProperty(rewards.GetValue(0), "ChooseCommand"));
            ExecuteCommand(GetProperty(FindJourneyNode(simulationShell, "first-cycle"), "ChooseCommand"));
            Assert.That(GetProperty(simulationShell, "JourneyMapVisibility").ToString(), Is.EqualTo("Collapsed"));
        }

        static object FindJourneyNode(object simulationViewModel, string nodeId)
        {
            foreach (var node in (IEnumerable)GetProperty(simulationViewModel, "JourneyMapNodes"))
            {
                if (string.Equals((string)GetProperty(node, "NodeId"), nodeId, StringComparison.Ordinal))
                {
                    return node;
                }
            }

            Assert.Fail($"Journey node '{nodeId}' was not rendered.");
            return null;
        }

        static void ResetJourneyHover(object simulationViewModel, string startNodeId)
        {
            foreach (var node in (IEnumerable)GetProperty(simulationViewModel, "JourneyMapNodes"))
            {
                ExecuteCommand(GetProperty(node, "LeaveCommand"));
                Assert.That(GetProperty(node, "LabelVisibility").ToString(), Is.EqualTo("Collapsed"));
            }

            var start = FindJourneyNode(simulationViewModel, startNodeId);
            ExecuteCommand(GetProperty(start, "HoverCommand"));
            ExecuteCommand(GetProperty(start, "LeaveCommand"));
        }

        internal static string TryGetVisualOutputDirectory()
        {
            var configuredPath = VisualTestConfiguration.GetValue("CELLSIM_VISUAL_OUTPUT");
            if (string.IsNullOrWhiteSpace(configuredPath))
            {
                return null;
            }

            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var directory = Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(projectRoot, configuredPath);
            Directory.CreateDirectory(directory);
            return directory;
        }

        internal static IEnumerator CaptureCamera(string directory, string name, Camera camera, int settleFrames = 10)
        {
            for (var frame = 0; frame < settleFrames; frame++)
            {
                yield return null;
            }

            Assert.That(camera, Is.Not.Null, $"Visual evidence requires camera '{name}'.");
            var width = GetVisualDimension("CELLSIM_VISUAL_WIDTH", 1280);
            var height = GetVisualDimension("CELLSIM_VISUAL_HEIGHT", 720);
            var path = Path.Combine(directory, name + ".png");
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                renderTexture.Create();
                camera.targetTexture = renderTexture;
                // Let Noesis arrange against the capture target instead of the Editor Game view.
                yield return null;
                yield return null;
                camera.Render();
                RenderTexture.active = renderTexture;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(renderTexture);
            }

            Assert.That(File.Exists(path), Is.True, $"Unity did not write screenshot '{path}'.");
        }

        static int GetVisualDimension(string environmentVariable, int fallback)
        {
            return int.TryParse(VisualTestConfiguration.GetValue(environmentVariable), out var value)
                ? Mathf.Max(1, value)
                : fallback;
        }
    }
}
