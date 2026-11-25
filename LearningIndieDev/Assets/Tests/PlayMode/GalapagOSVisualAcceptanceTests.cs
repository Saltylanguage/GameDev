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
        public IEnumerator FieldLedgerScrollReachesTrackingUnderRabbitLossCard()
        {
            yield return SceneManager.LoadSceneAsync("CellularAutomataPrototype");
            yield return null;
            var runtime = UnityEngine.Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            var preview = runtime.SpeciesPreview;
            preview.PauseSimulation();
            var camera = GameObject.Find("Prototype Camera");
            var board = camera.GetComponent("SaltyGame.VM_SimulationBoard");
            var shell = camera.GetComponent("SaltyGame.VM_SimulationShell");
            var rabbitId = new SpeciesId("rabbit");
            var cells = preview.Run.Cells;
            var rabbit = cells.Topology.PlayableCoordinates.First(cell => cells.GetCell(cell.x, cell.y).SpeciesId == rabbitId);
            Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board, new object[] { rabbit.x, rabbit.y }), Is.True);

            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            shell.GetType().GetMethod("ClearEventReaction", instance).Invoke(shell, null);
            Assert.That(shell.GetType().GetMethod("PresentEventReaction", instance).Invoke(shell, new object[]
            {
                "RABBITS LOST",
                "Recent Rabbit losses: 1 in combat, 0 starved, 0 other. Also 16 Rabbit and 0 Fox births.",
                false,
                3,
            }), Is.True);
            yield return null;

            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var window = content.FindName("SimulationWindow") as Noesis.HeaderedContentControl;
            var panel = window.Content as Noesis.FrameworkElement;
            var ledger = (content.FindName("FieldLedgerScroll") ?? panel.FindName("FieldLedgerScroll")) as Noesis.ScrollViewer;
            var tracking = (content.FindName("TrackCreatureButton") ?? panel.FindName("TrackCreatureButton")) as Noesis.Button;
            var zoom = (content.FindName("BoardZoomControls") ?? panel.FindName("BoardZoomControls")) as Noesis.FrameworkElement;
            Assert.That(ledger, Is.Not.Null);
            Assert.That(tracking, Is.Not.Null);
            Assert.That(zoom, Is.Not.Null);
            Assert.That(ledger.ScrollableHeight, Is.GreaterThan(0f));
            var viewportBottom = ledger.PointToScreen(new Noesis.Point(0, ledger.ActualHeight)).Y;
            Assert.That(tracking.PointToScreen(new Noesis.Point(0, tracking.ActualHeight)).Y, Is.GreaterThan(viewportBottom));
            Assert.That(viewportBottom, Is.LessThan(zoom.PointToScreen(new Noesis.Point(0, 0)).Y));

            ledger.RaiseEvent(new Noesis.MouseWheelEventArgs(ledger, Noesis.UIElement.MouseWheelEvent, -120));
            yield return null;
            Assert.That(ledger.VerticalOffset, Is.GreaterThan(0f));
            ledger.ScrollToVerticalOffset(ledger.ScrollableHeight);
            yield return null;
            Assert.That(tracking.PointToScreen(new Noesis.Point(0, tracking.ActualHeight)).Y, Is.LessThanOrEqualTo(viewportBottom));
            Assert.That(tracking.PointToScreen(new Noesis.Point(0, 0)).Y,
                Is.GreaterThanOrEqualTo(ledger.PointToScreen(new Noesis.Point(0, 0)).Y));
            ExecuteCommand(tracking.Command);
            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.True);

            var output = TryGetVisualOutputDirectory();
            if (output != null)
            {
                yield return CaptureCamera(output, "field-ledger-scrolled-with-event", camera.GetComponent<Camera>());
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
            ExecuteCommand(button.Command);
            yield return null;
            Assert.That(button.Content, Is.EqualTo("STOP TRACKING"));
            Assert.That(GetProperty(board, "InspectionText"), Does.Contain($"TRACKING RABBIT #{creature.EntityId}"));
            if (output != null)
            {
                yield return CaptureCamera(output, "creature-tracking-before-wrap", camera);
            }

            var left = new GridPattern(new[] { Vector2Int.left });
            var empty = new GridPattern(Array.Empty<Vector2Int>());
            var rules = new Dictionary<SpeciesId, SpeciesRules>(preview.ActiveSpeciesRules)
            {
                [rabbit] = new SpeciesRules(1f, left, left, 0, empty, 0, left, null, empty, 0, 0f, 0),
            };
            var moved = SpeciesSimulation.Step(initial, rules, run.Seed);
            Assert.That(moved.GetCell(arrivalX, row).EntityId, Is.EqualTo(creature.EntityId));
            Assert.That(moved.GetCell(sourceX, row).IsCreature, Is.False);
            AdvancePausedRun(run, moved, preview.StepInterval);
            yield return null;

            Assert.That(GetProperty(board, "IsTrackingCreature"), Is.True);
            Assert.That(GetProperty(board, "SelectedX"), Is.EqualTo(arrivalX));
            Assert.That(GetProperty(board, "SelectedY"), Is.EqualTo(row));
            Assert.That(GetProperty(board, "InspectionText"), Does.Contain($"TRACKING RABBIT #{creature.EntityId}"));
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
            preview.StopSimulation();
            preview.StartSimulation();
            preview.PauseSimulation();
            yield return null;

            var snapshot = (SimulationBoardSnapshot)board.GetType().GetProperty("Snapshot").GetValue(board);
            Assert.That(snapshot, Is.Not.Null);
            var rabbit = new SpeciesId("rabbit");
            var found = false;
            for (var y = 0; y < snapshot.Height && !found; y++)
            for (var x = 0; x < snapshot.Width && !found; x++)
            {
                var cell = snapshot.GetCell(x, y);
                if (!cell.IsCreature || cell.SpeciesId != rabbit) continue;
                Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board, new object[] { x, y }), Is.True);
                var inspection = (string)board.GetType().GetProperty("InspectionText").GetValue(board);
                Assert.That(inspection, Does.Contain("RABBIT").And.Contain("Health"));
                found = true;
            }
            Assert.That(found, Is.True);
            yield return null;
            var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
            var inspectionText = content.FindName("CellInspectionText") as Noesis.TextBlock;
            if (inspectionText == null)
            {
                var window = content.FindName("SimulationWindow") as Noesis.HeaderedContentControl;
                inspectionText = (window?.Content as Noesis.FrameworkElement)?.FindName("CellInspectionText")
                    as Noesis.TextBlock;
            }
            Assert.That(inspectionText, Is.Not.Null);
            Assert.That(inspectionText.Text, Does.Contain("RABBIT"));

            var shell = camera.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(shell.GetType().GetProperty("ObjectiveText").GetValue(shell), Does.Contain("GOAL"));
            var speedCommand = shell.GetType().GetProperty("SetPlaybackSpeedCommand").GetValue(shell);
            speedCommand.GetType().GetMethod("Execute").Invoke(speedCommand, new object[] { "4" });
            Assert.That(preview.PlaybackSpeed, Is.EqualTo(4f));
            Assert.That(shell.GetType().GetProperty("IsQuadSpeed").GetValue(shell), Is.True);
            speedCommand.GetType().GetMethod("Execute").Invoke(speedCommand, new object[] { "99" });
            Assert.That(preview.PlaybackSpeed, Is.EqualTo(4f));

            preview.StopSimulation();
            preview.StartSimulation();
            yield return null;
            Assert.That(board.GetType().GetProperty("HasSelection").GetValue(board), Is.False);
            Assert.That(board.GetType().GetProperty("InspectionText").GetValue(board),
                Is.EqualTo("Click a cell, or Tab to the board and use arrow keys to inspect it."));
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

        [Test]
        public void SimulationAudioPaletteCreatesDistinctCuesAndTwoLoopingBeds()
        {
            var palette = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("SaltyGame.SimulationSoundPalette"))
                .FirstOrDefault(type => type != null);
            Assert.That(palette, Is.Not.Null);
            var sound = palette.Assembly.GetType("SaltyGame.SimulationSound");
            var owner = new GameObject("Audio palette check");
            var clips = new AudioClip[5];
            try
            {
                palette.GetMethod("StartBed").Invoke(null, new object[] { owner });
                var bed = owner.transform.Find("Simulation Audio Bed");
                Assert.That(bed, Is.Not.Null);
                var loops = bed.GetComponents<AudioSource>();
                Assert.That(loops.Length, Is.EqualTo(2));
                Assert.That(loops.All(source => source.loop && source.clip != null), Is.True);
                Assert.That(loops[0].clip, Is.Not.SameAs(loops[1].clip));
                var createCue = palette.GetMethod("CreateCue", BindingFlags.NonPublic | BindingFlags.Static);
                var names = new[] { "Selection", "Upgrade", "Danger", "Success", "Failure" };
                for (var index = 0; index < names.Length; index++)
                    clips[index] = (AudioClip)createCue.Invoke(null, new object[] { Enum.Parse(sound, names[index]) });
                Assert.That(clips.All(clip => clip != null), Is.True);
                Assert.That(clips.Select(clip => clip.name).Distinct().Count(), Is.EqualTo(5));
                palette.GetMethod("StopBed").Invoke(null, new object[] { owner });
            }
            finally
            {
                foreach (var clip in clips) if (clip != null) UnityEngine.Object.DestroyImmediate(clip);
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
                Assert.That(preview.JourneyRewardOptionCount, Is.EqualTo(3));
                Assert.That(preview.GetJourneyRewardOptionDisplayName(0), Does.Contain("ESCAPE INSTINCT"));
                Assert.That(preview.GetJourneyRewardOptionDisplayName(1), Does.Contain("TOUGH HIDE"));
                Assert.That(preview.GetJourneyRewardOptionDisplayName(2), Does.Contain("REPRODUCTIVE DRIVE"));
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
                var nextRunNumber = (int)typeof(SpeciesSimulationPreview).GetField("runNumber", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(preview);
                typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(preview, 10108 - nextRunNumber);
                ExecuteCommand(GetProperty(shell, "PlayNextSimulationCommand"));
                Assert.That(preview.FieldDataSession, Is.SameAs(completedSession));
                yield return CaptureCamera(outputDirectory, "fd-final-node-map", camera);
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
                Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Failed));
                yield return CaptureCamera(outputDirectory, "fd-natural-failure", camera);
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
                ExecuteCommand(GetProperty(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "OpenDesktopIconCommand"), "Simulation");
                yield return null;
                yield return null;
                Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                    "36", "20", "10100", "2000", "0", "1800", "0.2", "0", "0", "0", false,
                    "300", "200", "0", out var error), Is.True, error);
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
            Assert.That(popupChoices.Length, Is.EqualTo(3));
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
