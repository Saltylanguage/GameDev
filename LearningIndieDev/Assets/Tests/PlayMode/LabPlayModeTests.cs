using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SaltyGame.PlayModeTests
{
    [Category("UI")]
    public sealed class LabPlayModeTests
    {
        const string LabScene = "Lab";
        const string MainMenuScene = "MainMenu";
        const string ViewModelType = "SaltyGame.VM_Lab";
        const int ForestEdgeSecondWindSeed = 10104;
        const int ForestEdgeSecondWindOpeningFieldData = 24;
        const int ForestEdgeSecondWindRefundTick = 621;
        const int ForestEdgeOpeningFieldData = 38;
        ProfilePlayerPrefsBackup originalProfileSave;

        [SetUp]
        public void PreserveProfileSave()
        {
            originalProfileSave = ProfilePlayerPrefsBackup.Capture();
        }

        [UnityTearDown]
        public IEnumerator RestoreProfileSave()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            foreach (var session in Object.FindObjectsByType<Helper_ProfileSession>(FindObjectsSortMode.None))
            {
                session.SetPlaytimeTracking(false);
                session.enabled = false;
            }

            originalProfileSave.Restore();
        }

        [UnityTest]
        public IEnumerator LabSceneHasOneComposedRoot()
        {
            yield return LoadLab();

            var root = FindRoot();
            Assert.That(root, Is.Not.Null);
            Assert.That(root.GetComponent("NoesisView"), Is.Not.Null);
            Assert.That(root.GetComponent(ViewModelType), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.LabNoesisHost"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.VM_Overview"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.VM_Research"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.VM_SpeciesArchive"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.VM_ExpeditionSetup"), Is.Not.Null);
            Assert.That(root.GetComponent("SaltyGame.VM_Settings"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator LabFeatureNavigationUpdatesTheUiState()
        {
            yield return LoadLab();

            var viewModel = FindViewModel();
            Assert.That(viewModel, Is.Not.Null);
            Assert.That(GetVisibility(viewModel, "OverviewVisibility"), Is.EqualTo("Visible"));

            var features = (IEnumerable)GetProperty(viewModel, "Features");
            var openedResearch = false;
            foreach (var feature in features)
            {
                if ((string)GetProperty(feature, "FeatureId") != "Research")
                {
                    continue;
                }

                Execute(GetProperty(feature, "OpenCommand"));
                openedResearch = true;
                break;
            }

            Assert.That(openedResearch, Is.True);
            Assert.That(GetVisibility(viewModel, "ResearchVisibility"), Is.EqualTo("Visible"));
            Assert.That(GetVisibility(viewModel, "OverviewVisibility"), Is.EqualTo("Collapsed"));

            Execute(GetProperty(viewModel, "BackToOverviewCommand"));
            Assert.That(GetVisibility(viewModel, "OverviewVisibility"), Is.EqualTo("Visible"));
        }

        [UnityTest]
        public IEnumerator ExpeditionLaunchStaysDisabledWithoutProfile()
        {
            PlayerPrefs.DeleteKey(Helper_ProfileSession.StoreKey);
            PlayerPrefs.Save();
            yield return LoadLab();

            var viewModel = FindViewModel();
            var launch = GetProperty(viewModel, "LaunchExpeditionCommand");
            Assert.That(CanExecute(launch), Is.False);
            Assert.That((bool)GetProperty(viewModel, "CanLaunchExpedition"), Is.False);
        }

        [UnityTest]
        public IEnumerator ExpeditionLaunchLoadsSimulationWithImmutableRequest()
        {
            PlayerPrefs.DeleteKey(Helper_ProfileSession.StoreKey);
            PlayerPrefs.Save();
            yield return LoadLab();

            var root = FindRoot();
            var profile = root.GetComponent<Helper_ProfileSession>();
            profile.CreateInitialProfile("T6 Test Profile");
            Assert.That(profile.TrySetGenomeConfiguration(
                SpeciesIds.Herbivore,
                new[] { "rabbit.guard" },
                new[] { "rabbit.guard" },
                out var genomeValidationMessage), Is.True, genomeValidationMessage);

            var viewModel = FindViewModel();
            var features = (IEnumerable)GetProperty(viewModel, "Features");
            foreach (var feature in features)
            {
                if ((string)GetProperty(feature, "FeatureId") == "ExpeditionSetup")
                {
                    Execute(GetProperty(feature, "OpenCommand"));
                    break;
                }
            }

            var launch = GetProperty(viewModel, "LaunchExpeditionCommand");
            Assert.That(CanExecute(launch), Is.True);
            Execute(launch);
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("CellularAutomataPrototype"));
            Component preview = null;
            var previewObjects = Object.FindObjectsByType<Component>(FindObjectsSortMode.None);
            foreach (var candidate in previewObjects)
            {
                if (candidate.GetType().FullName == "SaltyGame.SpeciesSimulationPreview")
                {
                    preview = candidate;
                    break;
                }
            }
            Assert.That(preview, Is.Not.Null);
            Assert.That(GetProperty(preview, "SelectedScenario"), Is.Not.Null);
            Assert.That(((UnityEngine.Object)GetProperty(preview, "SelectedScenario")).name, Is.EqualTo("ForestEdge"));
            Assert.That(GetProperty(GetProperty(preview, "PlayerSpecies"), "Value"), Is.EqualTo("rabbit"));
            Assert.That((int)GetProperty(preview, "BaseSeed"), Is.EqualTo(10100));
            Assert.That((bool)GetProperty(preview, "RandomizeSeedOnStart"), Is.False);
            var activeGenomeSnapshot = GetProperty(preview, "ActiveGenomeSnapshot");
            Assert.That(GetProperty(activeGenomeSnapshot, "Fingerprint"), Is.Not.EqualTo(string.Empty));
            var speciesGenomes = (IDictionary)GetProperty(activeGenomeSnapshot, "SpeciesGenomes");
            Assert.That(speciesGenomes.Count, Is.GreaterThanOrEqualTo(1));

            PlayerPrefs.DeleteKey(Helper_ProfileSession.StoreKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator SimulationWindowCloseIsDisabledDuringRunAndReturnsToLabAfterResults()
        {
            PlayerPrefs.DeleteKey(Helper_ProfileSession.StoreKey);
            PlayerPrefs.Save();
            yield return LoadLab();

            var root = FindRoot();
            var profile = root.GetComponent<Helper_ProfileSession>();
            profile.CreateInitialProfile("Close Policy Test Profile");

            var viewModel = FindViewModel();
            foreach (var feature in (IEnumerable)GetProperty(viewModel, "Features"))
            {
                if ((string)GetProperty(feature, "FeatureId") == "ExpeditionSetup")
                {
                    Execute(GetProperty(feature, "OpenCommand"));
                    break;
                }
            }

            Execute(GetProperty(viewModel, "LaunchExpeditionCommand"));
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("CellularAutomataPrototype"));
            var runtime = Object.FindAnyObjectByType<CellularAutomataPrototypeRuntime>();
            Assert.That(runtime, Is.Not.Null);
            var preview = runtime.SpeciesPreview;
            preview.StopSimulation();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TrySetJourneyPrototypeEnabled(false), Is.True);
            Assert.That(preview.TryApplyContinuousPhases(true, "2", out var phaseMessage), Is.True, phaseMessage);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "8",
                "8",
                preview.BaseSeed.ToString(),
                preview.MaximumPopulation.ToString(),
                preview.MinimumPopulation.ToString(),
                "4",
                "0.01",
                preview.PlantProbability.ToString(),
                preview.HerbivoreProbability.ToString(),
                preview.CarnivoreProbability.ToString(),
                randomizeSeed: false,
                "20",
                "10",
                "0",
                out var settingsMessage), Is.True, settingsMessage);

            var simulationViewModel = GameObject.Find("Prototype Camera")
                ?.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(simulationViewModel, Is.Not.Null);
            var closeCommand = GetProperty(simulationViewModel, "CloseWindowCommand");
            preview.StartSimulation();
            yield return null;

            var timeout = Time.realtimeSinceStartup + 5f;
            while (preview.State != SpeciesPreviewState.Results
                   && Time.realtimeSinceStartup < timeout)
            {
                Assert.That(GetProperty(simulationViewModel, "CanCloseWindow"), Is.EqualTo(false));
                Assert.That(CanExecute(closeCommand), Is.False);
                if (preview.State == SpeciesPreviewState.PhaseDecision)
                {
                    preview.ContinueWithoutUpgrade();
                }

                yield return null;
            }

            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            yield return null;
            Assert.That(GetProperty(simulationViewModel, "CanCloseWindow"), Is.EqualTo(true));
            Assert.That(CanExecute(closeCommand), Is.True);

            Execute(closeCommand);
            timeout = Time.realtimeSinceStartup + 5f;
            while (SceneManager.GetActiveScene().name != "Lab"
                   && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Lab"));
            PlayerPrefs.DeleteKey(Helper_ProfileSession.StoreKey);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator GalapagOSSettingsAppUsesDedicatedSettingsSurface()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var viewModel = GameObject.Find("GalapagOS Desktop Test Camera")
                ?.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            Assert.That(viewModel, Is.Not.Null);
            Assert.That(GetProperty(viewModel, "SettingsSurfaceVisibility").ToString(), Is.EqualTo("Collapsed"));

            var openCommand = GetProperty(viewModel, "OpenDesktopIconCommand");
            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Settings" });

            Assert.That(GetProperty(viewModel, "ActiveDesktopAppTitle"), Is.EqualTo("Settings"));
            Assert.That(GetProperty(viewModel, "SettingsSurfaceVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(GetProperty(viewModel, "GenericDesktopAppVisibility").ToString(), Is.EqualTo("Collapsed"));

            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Field Notes" });

            Assert.That(GetProperty(viewModel, "SettingsSurfaceVisibility").ToString(), Is.EqualTo("Collapsed"));
            Assert.That(GetProperty(viewModel, "GenericDesktopAppVisibility").ToString(), Is.EqualTo("Visible"));
        }

        [UnityTest]
        public IEnumerator GalapagOSMyCollectionAppUsesDedicatedCollectionSurface()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var viewModel = GameObject.Find("GalapagOS Desktop Test Camera")
                ?.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            Assert.That(viewModel, Is.Not.Null);

            var openCommand = GetProperty(viewModel, "OpenDesktopIconCommand");
            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "My Collection" });

            var openWindows = (IList)GetProperty(viewModel, "OpenDesktopWindows");
            Assert.That(openWindows.Count, Is.EqualTo(1));
            Assert.That(GetProperty(openWindows[0], "Title"), Is.EqualTo("My Collection"));
            Assert.That(GetProperty(openWindows[0], "SpeciesCollectionSurfaceVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(GetProperty(openWindows[0], "GenericSurfaceVisibility").ToString(), Is.EqualTo("Collapsed"));
        }

        [UnityTest]
        public IEnumerator GalapagOSDesktopAppsRemainOpenTogether()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var viewModel = GameObject.Find("GalapagOS Desktop Test Camera")
                ?.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            Assert.That(viewModel, Is.Not.Null);

            var openCommand = GetProperty(viewModel, "OpenDesktopIconCommand");
            var openWindows = (IList)GetProperty(viewModel, "OpenDesktopWindows");
            Assert.That(openWindows.Count, Is.EqualTo(0));

            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Field Notes" });
            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Gene Lab" });

            Assert.That(openWindows.Count, Is.EqualTo(2));
            Assert.That(GetProperty(openWindows[0], "Title"), Is.EqualTo("Field Notes"));
            Assert.That(GetProperty(openWindows[1], "Title"), Is.EqualTo("Gene Lab"));
            Assert.That(GetProperty(viewModel, "ActiveDesktopAppTitle"), Is.EqualTo("Gene Lab"));

            var fieldNotesWindow = openWindows[0];
            Assert.That(GetProperty(fieldNotesWindow, "FieldGuideSurfaceVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That((float)GetProperty(fieldNotesWindow, "Width"), Is.InRange(1040f, 1510f));
            Assert.That((float)GetProperty(fieldNotesWindow, "Height"), Is.InRange(560f, 820f));

            var geneLabWindow = openWindows[1];
            Assert.That((float)GetProperty(geneLabWindow, "Width"), Is.InRange(960f, 1450f));
            Assert.That((float)GetProperty(geneLabWindow, "Height"), Is.InRange(560f, 820f));
            Assert.That(GetProperty(geneLabWindow, "GenomeSpeciesNameText"), Is.EqualTo("RABBIT"));
            var profileSession = GameObject.Find("GalapagOS Desktop Test Camera")
                ?.GetComponent<Helper_ProfileSession>();
            Assert.That(profileSession, Is.Not.Null);
            profileSession.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out var activeGenome);
            Assert.That(GetProperty(geneLabWindow, "ActiveGenomeCapacityText"),
                Is.EqualTo($"{activeGenome?.CapacityUsed ?? 0} / 8"));
            Assert.That(GetProperty(geneLabWindow, "GenomeCatalogStateText"), Is.EqualTo("12 GENOME OPTIONS"));

            var genomeNodes = (IList)GetProperty(geneLabWindow, "GenomeNodes");
            Assert.That(genomeNodes.Count, Is.EqualTo(2));
            Assert.That(GetProperty(genomeNodes[0], "NodeId"), Is.EqualTo("fertile-droppings"));
            var genomeTreeSegments = (IList)GetProperty(geneLabWindow, "GenomeTreeSegments");
            Assert.That(genomeTreeSegments.Count, Is.EqualTo(3));
            Assert.That((float)GetProperty(geneLabWindow, "GenomeTreeWidth"), Is.GreaterThan(0f));
            Assert.That((float)GetProperty(geneLabWindow, "GenomeTreeHeight"), Is.GreaterThan(0f));

            var replacementNode = new SaltyGame.GenomeUpgradeNodeSnapshot(
                "rabbit.updated",
                "Updated Node",
                "Updated metadata.",
                new SaltyGame.SpeciesId("rabbit"));
            var replacementMap = new SaltyGame.SpeciesGenomeMapSnapshot(
                new SaltyGame.SpeciesId("rabbit"),
                new[] { replacementNode });
            var replacementCatalog = new SaltyGame.GenomeCatalogSnapshot(new[] { replacementMap });
            var refresh = geneLabWindow.GetType().GetMethod("RefreshGenomeCatalog");
            Assert.That(refresh, Is.Not.Null);
            refresh.Invoke(geneLabWindow, new object[] { replacementCatalog });

            genomeNodes = (IList)GetProperty(geneLabWindow, "GenomeNodes");
            Assert.That(genomeNodes.Count, Is.EqualTo(1));
            Assert.That(GetProperty(genomeNodes[0], "NodeId"), Is.EqualTo("rabbit.updated"));
            Assert.That(GetProperty(genomeNodes[0], "DisplayName"), Is.EqualTo("Updated Node"));
            Assert.That(GetProperty(geneLabWindow, "GenomeCatalogStateText"), Is.EqualTo("1 GENOME OPTION"));

            var preservedWindow = openWindows[0];
            Assert.That(preservedWindow, Is.Not.Null);
            var closeCommand = GetProperty(preservedWindow, "CloseCommand");
            closeCommand.GetType().GetMethod("Execute")?.Invoke(closeCommand, new object[] { null });

            Assert.That(openWindows.Count, Is.EqualTo(1));
            openCommand.GetType().GetMethod("Execute")?.Invoke(openCommand, new object[] { "Gene Lab" });
            Assert.That(openWindows.Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator GeneLabPlaytestOfferPurchasesPersistsAndFreezesForNextJourney()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;

            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            Assert.That(root, Is.Not.Null);
            var session = root.GetComponent<Helper_ProfileSession>();
            Assert.That(session, Is.Not.Null);
            session.SetPlaytimeTracking(false);
            session.CreateProfile("Gene Lab playtest");
            session.AddRabbitData(2);
            session.AddResearchData(1);
            for (var index = 1; index <= 3; index++)
                Assert.That(session.RecordCompletedRun($"genome-playtest-{index}"), Is.True);

            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var open = GetProperty(desktop, "OpenDesktopIconCommand");
            open.GetType().GetMethod("Execute")?.Invoke(open, new object[] { "Gene Lab" });
            var windows = (IList)GetProperty(desktop, "OpenDesktopWindows");
            Assert.That(windows.Count, Is.EqualTo(1));
            var lab = GetProperty(windows[0], "GenomeLab");
            Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.True);
            ExecuteCommand(lab, "PurchaseLicenseCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(1));
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.True);
            ExecuteCommand(lab, "PurchaseNodeCommand");
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(GetProperty(windows[0], "ActiveGenomeCapacityText"), Is.EqualTo("1 / 8"));
            Assert.That(session.Current.CreateGenomeSnapshot()
                .GetSpeciesGenome(new SpeciesId("rabbit")).HasActiveNode("fertile-droppings"), Is.True);

            session.Reload();
            Assert.That(session.Current.CreateGenomeSnapshot()
                .GetSpeciesGenome(new SpeciesId("rabbit")).HasActiveNode("fertile-droppings"), Is.True);
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            Assert.That(preview, Is.Not.Null);
            Assert.That(preview.TrySetActiveGenomeBeforeJourney(
                session.Current.CreateGenomeSnapshot(), out var reason), Is.True, reason);
            Assert.That(preview.ActiveGenomeSnapshot
                .GetSpeciesGenome(new SpeciesId("rabbit")).HasActiveNode("fertile-droppings"), Is.True);

            Assert.That(GetProperty(lab, "CanResetGenome"), Is.True);
            ExecuteCommand(lab, "ResetGenomeCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(1));
            Assert.That(session.Current.ResearchData, Is.Zero);
            Assert.That(session.Current.CreateGenomeSnapshot()
                .GetSpeciesGenome(new SpeciesId("rabbit")).HasActiveNode("fertile-droppings"), Is.False);
            Assert.That(preview.ActiveGenomeSnapshot
                .GetSpeciesGenome(new SpeciesId("rabbit")).HasActiveNode("fertile-droppings"), Is.True);
        }

        [UnityTest]
        public IEnumerator GeneLabPocSelectionAllocatesPersistsAndLaunchesTheChosenBuild()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("Gene selection POC").ProfileId;
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var naturalDigestion = root.GetComponent<SpeciesSimulationPreview>()
                .ActiveSpeciesRules[new SpeciesId("rabbit")].DigestionEnergyBonus;
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            // Preserve the explicitly legacy POC economy regression; FD2 UI has its own scene checks.
            desktop.GetType().GetMethod("BindProfileSession").Invoke(desktop, new object[] { session, false });
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            yield return null;
            var windows = (IList)GetProperty(desktop, "OpenDesktopWindows");
            var lab = GetProperty(windows[0], "GenomeLab");
            var view = root.GetComponent<NoesisView>();
            var content = view.Content;
            var camera = root.GetComponent<Camera>();
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.False);
            if (output != null)
            {
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gene-selection-01-locked", camera);
            }
            for (var index = 0; index < 3; index++)
            {
                session.RecordCompletedRun($"selection-poc-{index}");
            }
            session.AddRabbitData(1);
            session.AddResearchData(2);
            ExecuteCommand(lab, "PurchaseLicenseCommand");
            var branches = FindGeneControl<Noesis.ComboBox>(content, combo => combo.Items.Count == 4);
            Assert.That(branches, Is.Not.Null, "The branch selector must be present in the rendered XAML.");
            branches.SelectedItem = "Trailblazer";
            yield return null;
            Assert.That(GetProperty(lab, "SelectedBranch"), Is.EqualTo("Trailblazer"));
            Assert.That(((IList)GetProperty(lab, "Nodes")).Count, Is.EqualTo(4));
            SelectGeneButton(content, "poc.rabbit.long-stride");
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.False);
            Assert.That(GetProperty(lab, "ActionStatusText"), Does.Contain("Rabbit Data"));
            session.AddRabbitData(10);
            yield return null;
            SelectGeneButton(content, "poc.rabbit.long-vision");
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.False);
            Assert.That(GetProperty(lab, "ActionStatusText"), Does.Contain("Long Stride"));
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "StateText"), Is.EqualTo("REQUIRES NODE"));
            if (output != null)
            {
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gene-selection-02-prerequisite", camera);
            }
            SelectGeneButton(content, "poc.rabbit.long-stride");
            ExecuteCommand(lab, "PurchaseNodeCommand");
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "NodeId"), Is.EqualTo("poc.rabbit.long-stride"));
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "StateText"), Is.EqualTo("ACTIVE"));
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("1 / 8"));
            Assert.That(session.Current.RabbitData, Is.EqualTo(9));
            yield return null;
            var strideButton = FindGeneNodeButton(content, "poc.rabbit.long-stride");
            Assert.That(strideButton.BorderThickness.Left, Is.EqualTo(4), "The selected node must have its visual highlight.");
            SelectGeneButton(content, "poc.rabbit.long-vision");
            ExecuteCommand(lab, "PurchaseNodeCommand");
            branches.SelectedItem = "Warren";
            yield return null;
            SelectGeneButton(content, "poc.rabbit.burrows-preview");
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.False);
            Assert.That(GetProperty(lab, "NodeOfferText"), Is.EqualTo("PREVIEW ONLY"));
            Assert.That(GetProperty(lab, "ActionStatusText"), Does.Contain("not implemented"));
            if (output != null)
            {
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gene-selection-02b-preview", camera);
            }
            SelectGeneButton(content, "poc.rabbit.tough-hide");
            ExecuteCommand(lab, "PurchaseNodeCommand");
            yield return null;
            SelectGeneButton(content, "poc.rabbit.larger-litters");
            ExecuteCommand(lab, "PurchaseNodeCommand");
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("4 / 8"));
            Assert.That(((IList)GetProperty(lab, "CapacitySlots")).Cast<bool>().Count(slot => slot), Is.EqualTo(4));
            branches.SelectedItem = "Gardener";
            yield return null;
            SelectGeneButton(content, "fertile-droppings");
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.True);
            var beforeBlockedPurchase = session.Current.RabbitData;
            ExecuteCommand(lab, "PurchaseNodeCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(beforeBlockedPurchase - 1));
            if (output != null)
            {
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gene-selection-03-capacity", camera);
            }
            ExecuteCommand(lab, "ResetGenomeCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            Assert.That(session.Current.ResearchData, Is.EqualTo(1));
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("0 / 8"));
            ExecuteCommand(lab, "PurchaseNodeCommand");
            yield return null;
            SelectGeneButton(content, "poc.rabbit.efficient-digestion");
            ExecuteCommand(lab, "PurchaseNodeCommand");
            session.Reload();
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "NodeId"), Is.EqualTo("poc.rabbit.efficient-digestion"));
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("2 / 8"));
            Assert.That(session.Current.RabbitData, Is.EqualTo(8));
            if (output != null)
            {
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gene-selection-04-active-build", camera);
            }
            // Rebuild the scene as well as the session: saved POC IDs must resolve at a fresh Desktop launch.
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            yield return null;
            menu = GameObject.Find("Main Camera");
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            windows = (IList)GetProperty(desktop, "OpenDesktopWindows");
            lab = GetProperty(windows[0], "GenomeLab");
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.RabbitData, Is.EqualTo(8));
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("2 / 8"));
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            Assert.That(preview.ActiveSpeciesRules[new SpeciesId("rabbit")].DigestionEnergyBonus, Is.EqualTo(naturalDigestion + 0.25f));
            ConfigureShortRewardJourney(preview);
            StartRewardJourney(desktop, preview);
            var mutationDigestion = preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.EfficientDigestionId)
                * SpeciesUpgradeCatalog.EfficientDigestionBonusPerLevel;
            Assert.That(preview.ActiveSpeciesRules[new SpeciesId("rabbit")].DigestionEnergyBonus,
                Is.EqualTo(naturalDigestion + 0.25f + mutationDigestion));
            var frozen = preview.ActiveGenomeSnapshot.Fingerprint;
            ExecuteCommand(lab, "ResetGenomeCommand");
            Assert.That(preview.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(frozen));
            preview.EndSimulation();
            OpenDesktopApp(desktop, "Simulation");
            Assert.That(preview.ActiveSpeciesRules[new SpeciesId("rabbit")].DigestionEnergyBonus, Is.EqualTo(naturalDigestion));
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
        }

        static Noesis.Button FindGeneNodeButton(Noesis.DependencyObject content, string nodeId)
        {
            return FindGeneControl<Noesis.Button>(content, button =>
                button.DataContext?.GetType().GetProperty("NodeId")?.GetValue(button.DataContext) as string == nodeId);
        }

        static void SelectGeneButton(Noesis.DependencyObject content, string nodeId)
        {
            var button = FindGeneNodeButton(content, nodeId);
            Assert.That(button, Is.Not.Null, $"No rendered node button for '{nodeId}'.");
            Assert.That(button.Command, Is.Not.Null, "The XAML node command must be bound.");
            button.Command.Execute(button.CommandParameter);
        }

        static void AssertPermanentGeneLabNodes(object lab, bool includesGestationPreview = true)
        {
            var expected = FieldDataPermanentProgressionDefinition.CreateStarter().RabbitMap.Nodes.Select(node => node.Id);
            if (includesGestationPreview)
                expected = expected.Append("fast-gestation");
            var actual = ((IList)GetProperty(lab, "Nodes")).Cast<object>()
                .Select(node => (string)GetProperty(node, "NodeId"));
            Assert.That(actual, Is.EquivalentTo(expected));
        }

        static T FindGeneControl<T>(Noesis.DependencyObject element, System.Func<T, bool> matches) where T : Noesis.DependencyObject
        {
            if (element is T candidate && matches(candidate))
            {
                return candidate;
            }
            for (var index = 0; index < Noesis.VisualTreeHelper.GetChildrenCount(element); index++)
            {
                var child = FindGeneControl(Noesis.VisualTreeHelper.GetChild(element, index), matches);
                if (child != null)
                {
                    return child;
                }
            }
            return null;
        }

        [UnityTest]
        public IEnumerator GeneLabPopulationUpgradesPersistLaunchOnceAndLimitRefills()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            session.CreateProfile("Population Genome automation");
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            for (var i = 0; i < 3; i++) session.RecordCompletedRun($"population-fixture-{i}");
            session.AddRabbitData(7);
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            // Preserve the explicitly legacy POC economy regression; FD2 UI has its own scene checks.
            desktop.GetType().GetMethod("BindProfileSession").Invoke(desktop, new object[] { session, false });
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            var windows = (IList)GetProperty(desktop, "OpenDesktopWindows");
            var lab = GetProperty(windows[0], "GenomeLab");
            Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.True);
            ExecuteCommand(lab, "PurchaseLicenseCommand");
            var content = root.GetComponent<NoesisView>().Content;
            var branches = FindGeneControl<Noesis.ComboBox>(content, combo => combo.Items.Count == 4);
            branches.SelectedItem = "Warren";
            yield return null;
            SelectGeneButton(content, "poc.rabbit.starting-population");
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.True);
            ExecuteCommand(lab, "PurchaseNodeCommand");
            yield return null;
            SelectGeneButton(content, "poc.rabbit.population-pool");
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.True);
            ExecuteCommand(lab, "PurchaseNodeCommand");
            yield return null;
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("2 / 8"));
            session.Reload();
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "population-01-genome", root.GetComponent<Camera>());
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out var reason), Is.True, reason);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "12", "8", "10100", "0", "0", "12", "0.1", "0", "0", "0",
                false, "20", "4", "0", out reason), Is.True, reason);
            StartRewardJourney(desktop, preview);
            Assert.That(preview.Run.PopulationHistory[0].GetCount(new SpeciesId("rabbit")), Is.EqualTo(8));
            Assert.That(preview.Run.PopulationPoolCapacity, Is.EqualTo(60));
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            preview.Progression.AddCurrency(1000);
            var purchases = 0;
            while (preview.CanBuyRabbit && purchases++ < 100) Assert.That(preview.BuyRabbit(), Is.True);
            Assert.That(preview.Run.PopulationHistory[preview.Run.PopulationHistory.Count - 1].GetCount(new SpeciesId("rabbit")), Is.EqualTo(15));
            var currency = preview.Progression.Currency;
            Assert.That(preview.BuyRabbit(), Is.False);
            Assert.That(preview.Progression.Currency, Is.EqualTo(currency));
            yield return null;
            var simulationCamera = GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            Assert.That(shell, Is.Not.Null);
            ExecuteCommand(shell, "CloseJourneyMapCommand");
            yield return null;
            Assert.That(GetProperty(shell, "RabbitPurchaseText"), Does.Contain("NO ROOM FOR RABBIT"));
            var populationItems = (System.Array)GetProperty(shell, "PopulationControlItems");
            Assert.That(GetProperty(populationItems.GetValue(0), "CanChoose"), Is.EqualTo(false));
            Assert.That(GetProperty(populationItems.GetValue(0), "Description"), Does.Contain("Species population limit reached"));
            if (output != null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "population-02-rabbit-cap", simulationCamera);
            preview.ContinueWithoutUpgrade();
            Assert.That(preview.Run.PopulationHistory[preview.Run.PopulationHistory.Count - 1].GetCount(new SpeciesId("rabbit")), Is.EqualTo(15));
        }

        static void ExecuteGeneAction(Noesis.DependencyObject content, object lab, string command)
        {
            var intent = GetProperty(lab, command);
            var button = FindGeneControl<Noesis.Button>(content, candidate => object.ReferenceEquals(candidate.Command, intent));
            Assert.That(button, Is.Not.Null, "Missing bound Gene Lab control: " + command);
            Assert.That(button.IsEnabled, Is.True, "Disabled Gene Lab control: " + command);
            button.Command.Execute(button.CommandParameter);
        }

        [UnityTest]
        public IEnumerator FullLoadoutCanResearchReproductiveDriveWithoutEquippingIt()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var id = profile.CreateProfile("Full loadout research visual").ProfileId;
            profile.AddRabbitData(250);
            Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
            var fullLoadoutWithoutReproductiveDrive = new[]
            {
                "rabbit.guarded-burrow",
                FieldDataPermanentProgressionDefinition.SprintNodeId,
                "rabbit.keen-hearing",
                "rabbit.swift-digging",
                "rabbit.safe-foraging",
                "rabbit.crowding-tolerance",
                "rabbit.escape-instinct",
                FieldDataPermanentProgressionDefinition.BurrowingNodeId,
            };
            foreach (var nodeId in fullLoadoutWithoutReproductiveDrive)
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, nodeId, out error), Is.True, error);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            var nodes = ((IList)GetProperty(lab, "Nodes")).Cast<object>().ToArray();
            Assert.That(nodes.Count(node => (string)GetProperty(node, "NodeId") == "rabbit.crowding-tolerance"), Is.EqualTo(1));
            Assert.That(nodes.Any(node => (string)GetProperty(node, "NodeId") == "high-crowding"), Is.False);
            SelectGeneButton(content, "rabbit.reproductive-drive");
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("8 / 8"));
            Assert.That(GetProperty(lab, "NodeReasonText").ToString(), Does.Contain("not equipped"));
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gljp-full-loadout-research", root.GetComponent<Camera>());
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("8 / 8"));
            profile = root.GetComponent<Helper_ProfileSession>();
            Assert.That(profile.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out var genome), Is.True);
            Assert.That(genome.IsNodeUnlocked("rabbit.reproductive-drive"), Is.True);
            Assert.That(genome.IsNodeActive("rabbit.reproductive-drive"), Is.False);
        }

        [UnityTest]
        public IEnumerator SeedDispersalIsOneResearchNodeInThePermanentLab()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var id = profile.CreateProfile("Seed research visual").ProfileId;
            profile.AddRabbitData(130);
            Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
            foreach (var prerequisite in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing",
                         "rabbit.crowding-tolerance", "rabbit.reproductive-drive", "rabbit.escape-instinct" })
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, prerequisite, out error), Is.True, error);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            var nodes = ((IList)GetProperty(lab, "Nodes")).Cast<object>().ToArray();
            Assert.That(nodes.Count(node => (string)GetProperty(node, "NodeId") == "rabbit.seed-dispersal"), Is.EqualTo(1));
            Assert.That(nodes.Any(node => (string)GetProperty(node, "NodeId") == "fertile-droppings"), Is.False);
            var content = root.GetComponent<NoesisView>().Content;
            SelectGeneButton(content, "rabbit.seed-dispersal");
            Assert.That(GetProperty(lab, "NodeOfferText").ToString(), Does.Contain("30 RABBIT DATA"));
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gljp-seed-research-price", root.GetComponent<Camera>());
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("6 / 8"));
            profile = root.GetComponent<Helper_ProfileSession>();
            Assert.That(profile.Current.RabbitData, Is.Zero);
        }

        [UnityTest]
        public IEnumerator GeneLabResearchMustBeEquippedForFieldDataJourneyChoice() =>
            ResearchPurchaseFlowsIntoFieldDataJourneyChoice("rabbit.seed-dispersal", SpeciesUpgradeCatalog.SeedDispersalId);

        [UnityTest]
        public IEnumerator UnequippedBurrowingResearchDoesNotOfferBurrowingInFieldData() =>
            ResearchPurchaseFlowsIntoFieldDataJourneyChoice(FieldDataPermanentProgressionDefinition.BurrowingNodeId,
                SpeciesUpgradeCatalog.BurrowingId);

        static IEnumerator ResearchPurchaseFlowsIntoFieldDataJourneyChoice(string researchId, string mutationId)
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            profile.CreateProfile($"GLJP {mutationId} research to journey");
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();

            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            profile = root.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, false);
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, 10100);
            SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
            OpenDesktopApp(desktop, "Simulation");
            yield return null;
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.FieldDataSession.GetCurrentRoundRewardChoices().Choices, Is.Empty);
            yield return null; // Let the shell refresh after the synchronous simulation steps.
            Assert.That(GetProperty(shell, "CanContinueWithoutUpgrade"), Is.True);
            Assert.That(GetProperty(shell, "FieldDataStatusText").ToString(), Does.Contain("No Mutations available"));
            var output = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null
                ? null : GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && mutationId == SpeciesUpgradeCatalog.BurrowingId)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "01-fresh-profile-no-mutations",
                    GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>());
            ExecuteCommand(shell, "ContinueWithoutUpgradeCommand");
            Assert.That(GetProperty(shell, "CanContinueJourney"), Is.True);
            Assert.That(preview.AbandonFieldDataJourney(), Is.True);
            yield return null;
            ExecuteCommand(shell, "CloseWindowCommand");
            yield return null;

            // Fund the purchase through the fixture so this check does not require a completed route.
            profile.AddRabbitData(researchId == "rabbit.seed-dispersal" ? 130 : 20);
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            ExecuteGeneAction(content, lab, "PurchaseLicenseCommand");
            yield return null;
            if (researchId == "rabbit.seed-dispersal")
            {
                var id = profile.Current.ProfileId;
                foreach (var prerequisite in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing",
                             "rabbit.crowding-tolerance", "rabbit.reproductive-drive", "rabbit.escape-instinct" })
                    Assert.That(profile.TryPurchaseRabbitGenomeNode(id, prerequisite, out var prerequisiteError),
                        Is.True, prerequisiteError);
                yield return null;
            }
            for (var frame = 0; frame < 60 && FindGeneNodeButton(content, researchId) == null; frame++)
                yield return null;
            SelectGeneButton(content, researchId);
            yield return null;
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.True);
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            Assert.That(profile.Current.RabbitData, Is.Zero);
            Assert.That(profile.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out var genome), Is.True);
            Assert.That(genome.IsNodeUnlocked(researchId), Is.True);
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "StateText"), Is.EqualTo("OWNED · EQUIPPED"));
            Assert.That(GetProperty(lab, "ActionStatusText").ToString(), Does.Contain("Genome node equipped"));
            if (output != null && mutationId == SpeciesUpgradeCatalog.BurrowingId)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "02-burrowing-research-owned",
                    root.GetComponent<Camera>());

            if (mutationId == SpeciesUpgradeCatalog.BurrowingId)
            {
                ExecuteCommand(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "CloseCommand");
                OpenDesktopApp(desktop, "Simulation");
                yield return null;
                ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
                ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
                preview.PauseSimulation();
                for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                var equippedChoices = preview.FieldDataSession.GetCurrentRoundRewardChoices().Choices;
                Assert.That(equippedChoices.Where(choice => choice.OrdinaryUpgrade != null)
                    .Select(choice => choice.OrdinaryUpgrade.Id), Does.Contain(mutationId),
                    "Owned and equipped Gene Lab research should add its Mutation to the journey offer pool.");
                Assert.That(preview.AbandonFieldDataJourney(), Is.True);
                yield return null;
                ExecuteCommand(shell, "CloseWindowCommand");
                yield return null;
                OpenDesktopApp(desktop, "Gene Lab");
                yield return null;
                lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
                SelectGeneButton(content, researchId);
                yield return null;
            }

            profile.AddResearchData(FieldDataPermanentProgressionDefinition.ResetResearchDataFee);
            yield return null;
            ExecuteGeneAction(content, lab, "ResetGenomeCommand");
            yield return null;
            Assert.That(profile.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out genome), Is.True);
            Assert.That(genome.IsNodeUnlocked(researchId), Is.True);
            Assert.That(genome.ActiveNodeIds, Is.Empty);
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "StateText"), Is.EqualTo("OWNED · UNEQUIPPED"));
            if (output != null && mutationId == SpeciesUpgradeCatalog.BurrowingId)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "02b-burrowing-research-unequipped",
                    root.GetComponent<Camera>());

            ExecuteCommand(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "CloseCommand");
            OpenDesktopApp(desktop, "Simulation");
            yield return null;
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();
            Assert.That(preview.Progression.GetUpgradeLevel(mutationId), Is.Zero);
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            var choices = preview.FieldDataSession.GetCurrentRoundRewardChoices();
            Assert.That(choices.Choices.Where(choice => choice.OrdinaryUpgrade != null), Is.Empty,
                "Owned but unequipped Gene Lab research should not add journey Mutations to the offer pool.");
            yield return null;
            Assert.That(GetProperty(shell, "FieldDataStatusText").ToString(), Does.Contain("No Mutations available"));
        }

        [UnityTest]
        public IEnumerator ResearchAcquiredDuringFieldDataIsDeferredUntilTheNextJourney()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var id = profile.CreateProfile("GLJP frozen research").ProfileId;
            profile.AddRabbitData(130);
            Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            profile = root.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, false);
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, 10100);
            SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
            OpenDesktopApp(desktop, "Simulation");
            yield return null;
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();

            // Simulate an external profile change after launch; the open run owns its snapshot.
            foreach (var prerequisite in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing",
                         "rabbit.crowding-tolerance", "rabbit.reproductive-drive", "rabbit.escape-instinct" })
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, prerequisite, out error), Is.True, error);
            Assert.That(profile.TryPurchaseRabbitGenomeNode(id, "rabbit.seed-dispersal", out error), Is.True, error);
            profile.AddResearchData(FieldDataPermanentProgressionDefinition.ResetResearchDataFee);
            Assert.That(profile.TryResetGenomeLoadout(id, new SpeciesId("rabbit"), 0, out error), Is.True, error);
            Assert.That(profile.TryArrangeGenomeLoadout(id, new SpeciesId("rabbit"), 1,
                new[] { "rabbit.seed-dispersal" }, out error), Is.True, error);
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.FieldDataSession.GetCurrentRoundRewardChoices().Choices, Is.Empty);
            Assert.That(preview.AbandonFieldDataJourney(), Is.True);
            yield return null;
            ExecuteCommand(shell, "CloseWindowCommand");
            yield return null;
            OpenDesktopApp(desktop, "Simulation");
            yield return null;
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            var choices = preview.FieldDataSession.GetCurrentRoundRewardChoices();
            Assert.That(choices.Choices.Select(choice => choice.OrdinaryUpgrade.Id),
                Does.Contain(SpeciesUpgradeCatalog.SeedDispersalId));
        }

        [UnityTest]
        public IEnumerator EquippedBornBurrowerCanDigBeforeTheFirstJourneyReward()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var profileId = profile.CreateProfile("Born Burrower launch").ProfileId;
            profile.AddRabbitData(400);
            profile.AddResearchData(FieldDataPermanentProgressionDefinition.ResetResearchDataFee);
            Assert.That(profile.TryPurchaseRabbitGenomeLicense(profileId, out var purchaseError), Is.True, purchaseError);
            foreach (var nodeId in new[]
                     {
                         FieldDataPermanentProgressionDefinition.SprintNodeId,
                         "rabbit.keen-hearing", "rabbit.crowding-tolerance", "rabbit.reproductive-drive",
                         "rabbit.escape-instinct", "rabbit.seed-dispersal",
                         FieldDataPermanentProgressionDefinition.GestationUpgradeNodeId,
                         FieldDataPermanentProgressionDefinition.BurrowingNodeId,
                         FieldDataPermanentProgressionDefinition.SharedBurrowsNodeId,
                         FieldDataPermanentProgressionDefinition.ExpandedBurrowsNodeId,
                     })
                Assert.That(profile.TryPurchaseRabbitGenomeNode(profileId, nodeId, out purchaseError), Is.True, purchaseError);
            var rabbit = new SpeciesId("rabbit");
            Assert.That(profile.TryResetGenomeLoadout(profileId, rabbit, 0, out purchaseError), Is.True, purchaseError);
            Assert.That(profile.TryArrangeGenomeLoadout(profileId, rabbit, 1,
                new[] { FieldDataPermanentProgressionDefinition.BurrowingNodeId }, out purchaseError), Is.True, purchaseError);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();

            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            root.GetComponent<Helper_ProfileSession>().SetPlaytimeTracking(false);
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            var window = ((IList)GetProperty(desktop, "OpenDesktopWindows"))[0];
            var lab = GetProperty(window, "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            const string starterId = FieldDataPermanentProgressionDefinition.BornBurrowerNodeId;
            SelectGeneButton(content, starterId);
            yield return null;
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            var starter = GetProperty(lab, "SelectedNode");
            Assert.That(GetProperty(starter, "StateText"), Is.EqualTo("OWNED · EQUIPPED"));
            Assert.That(GetProperty(starter, "Description").ToString(),
                Does.Contain("Excludes Open-ground Sprint."));
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("2 / 8"));
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gljp-born-burrower-equipped", root.GetComponent<Camera>());

            ExecuteCommand(window, "CloseCommand");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "12", "12", "10100", "144", "0", "2400", "0.2", "0", "0", "0", false,
                "0", "1", "0", out var error), Is.True, error);
            OpenDesktopApp(desktop, "Simulation");
            yield return null;
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).HasActiveNode(starterId), Is.True);
            RemovePlayerPopulation(preview);
            preview.Run.Cells.SetCell(6, 6, new SpeciesCell(rabbit, energy: 48));
            Assert.That(preview.Progression.GetUpgradeLevel(SpeciesUpgradeCatalog.BurrowingId), Is.Zero);
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.Run.Tick, Is.EqualTo(1));
            Assert.That(SimulationBoardSnapshot.Create(preview.Run, preview.ActiveSpeciesRules, rabbit).HasBurrowAt(6, 6), Is.True);
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gljp-born-burrower-first-tick",
                    GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>());
        }

        [UnityTest]
        public IEnumerator FoundingRabbitsCanBePurchasedInGeneLabAndAddsFiveAtJourneyStart()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var id = profile.CreateProfile("Founding Rabbits visual").ProfileId;
            profile.AddRabbitData(200);
            Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
            foreach (var prerequisite in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing",
                         "rabbit.crowding-tolerance", "rabbit.reproductive-drive", "rabbit.escape-instinct",
                         "rabbit.seed-dispersal", FieldDataPermanentProgressionDefinition.GestationUpgradeNodeId })
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, prerequisite, out error), Is.True, error);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            SelectGeneButton(content, "rabbit.founding-rabbits");
            Assert.That(GetProperty(lab, "NodeOfferText").ToString(), Does.Contain("40 RABBIT DATA"));
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("8 / 8"));
            profile = root.GetComponent<Helper_ProfileSession>();
            Assert.That(profile.Current.RabbitData, Is.Zero);
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gljp-founding-rabbits", root.GetComponent<Camera>());
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            ConfigureShortRewardJourney(preview);
            StartRewardJourney(desktop, preview);
            Assert.That(preview.Run.PopulationHistory[0].GetCount(new SpeciesId("rabbit")), Is.EqualTo(8));
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            var beforeContinue = preview.Run.PopulationHistory[preview.Run.PopulationHistory.Count - 1]
                .GetCount(new SpeciesId("rabbit"));
            preview.ContinueWithoutUpgrade();
            Assert.That(preview.Run.PopulationHistory[preview.Run.PopulationHistory.Count - 1]
                .GetCount(new SpeciesId("rabbit")), Is.EqualTo(beforeContinue), "The starter gene does not refill at a phase boundary.");
        }

        [UnityTest]
        public IEnumerator PopulationReservesRanksArePurchasedInGeneLabForOneSlot()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var id = profile.CreateProfile("Population Reserves rank visual").ProfileId;
            profile.AddRabbitData(400);
            profile.AddResearchData(20);
            Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
            var reservesPath = new[]
            {
                FieldDataPermanentProgressionDefinition.SprintNodeId,
                "rabbit.keen-hearing", "rabbit.escape-instinct", "rabbit.crowding-tolerance",
                "rabbit.reproductive-drive", "rabbit.seed-dispersal",
                FieldDataPermanentProgressionDefinition.GestationUpgradeNodeId,
                FieldDataPermanentProgressionDefinition.BurrowingNodeId,
                FieldDataPermanentProgressionDefinition.SharedBurrowsNodeId,
                FieldDataPermanentProgressionDefinition.ExpandedBurrowsNodeId,
                "rabbit.guarded-burrow", "rabbit.safe-foraging",
                FieldDataPermanentProgressionDefinition.PopulationReservesNodeId,
            };
            foreach (var nodeId in reservesPath)
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, nodeId, out error), Is.True, error);
            Assert.That(profile.TryResetGenomeLoadout(id, new SpeciesId("rabbit"), 0, out error), Is.True, error);
            Assert.That(profile.TryArrangeGenomeLoadout(id, new SpeciesId("rabbit"), 1,
                new[] { FieldDataPermanentProgressionDefinition.PopulationReservesNodeId }, out error), Is.True, error);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            SelectGeneButton(content, "rabbit.warren-network");
            for (var rank = 2; rank <= 5; rank++)
            {
                yield return null;
                Assert.That(GetProperty(lab, "NodeOfferText").ToString(), Does.Contain("30 RABBIT DATA"));
                ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            }
            yield return null;
            Assert.That(GetProperty(lab, "NodeOfferText").ToString(), Does.Contain("RANK 5 / 5"));
            Assert.That(GetProperty(lab, "NodeReasonText").ToString(), Does.Contain("35 purchased Rabbits"));
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("1 / 8"));
            profile = root.GetComponent<Helper_ProfileSession>();
            Assert.That(profile.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out var genome), Is.True);
            Assert.That(genome.PopulationReservesRank, Is.EqualTo(5));
            Assert.That(profile.Current.RabbitData, Is.Zero);
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gljp-population-reserves-rank-5", root.GetComponent<Camera>());

            var preview = root.GetComponent<SpeciesSimulationPreview>();
            typeof(SpeciesSimulationPreview).GetField("randomizeSeedOnStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, false);
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, 10100);
            SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
            OpenDesktopApp(desktop, "Simulation");
            yield return null;
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            ExecuteCommand(shell, "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();
            Assert.That(preview.FieldDataSession.RabbitPurchaseAllowance, Is.EqualTo(35));
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            ExecuteCommand(shell, "ContinueWithoutUpgradeCommand");
            yield return null;
            var simulationView = GameObject.Find("GalapagOS Simulation View").GetComponent<NoesisView>();
            var messageBox = FindGeneControl<Noesis.Border>(simulationView.Content,
                border => border.Name == "FieldDataPhaseRewardMessage");
            Assert.That(messageBox, Is.Not.Null);
            Assert.That(messageBox.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
            Assert.That(GetProperty(shell, "AddRabbitsText").ToString(), Does.Contain("35 LEFT"));
            ExecuteCommand(shell, "AddRabbitsCommand");
            Assert.That(preview.FieldDataSession.PurchasedRabbitsThisSimulation, Is.Zero);
            Assert.That(GetProperty(shell, "AddRabbitsText").ToString(), Does.Contain("35 LEFT"));
            Assert.That(GetProperty(shell, "FieldDataStatusText").ToString(), Does.Contain("not enough Field Data"));
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "gljp-rank-5-journey-allowance", GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>());
            var messageField = typeof(SpeciesSimulationPreview).GetField("phaseRewardMessage", BindingFlags.Instance | BindingFlags.NonPublic);
            var refresh = shell.GetType().GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
            var originalMessage = messageField.GetValue(preview);
            messageField.SetValue(preview, "Test message");
            refresh.Invoke(shell, new object[] { true });
            yield return null;
            Assert.That(messageBox.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
            messageField.SetValue(preview, originalMessage);
        }

        [UnityTest]
        public IEnumerator FD2GeneLabPurchasesArrangesAndLaunchesTheSavedPermanentBuild()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var session = menu.GetComponent<Helper_ProfileSession>();
            var profileId = session.CreateProfile("FD2 Gene Lab UI").ProfileId;
            session.AddRabbitData(95);
            session.AddResearchData(200);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            yield return null;
            var window = ((IList)GetProperty(desktop, "OpenDesktopWindows"))[0];
            var lab = GetProperty(window, "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            AssertPermanentGeneLabNodes(lab);
            Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.True, "FD2 has no three-journey license gate.");
            Assert.That(GetProperty(lab, "LicenseReasonText").ToString(), Does.Contain("95 -> 85"));
            ExecuteGeneAction(content, lab, "PurchaseResearchCommand");
            ExecuteGeneAction(content, lab, "PurchaseLicenseCommand");
            yield return null;
            var concept = "fast-gestation";
            SelectGeneButton(content, concept);
            var conceptNode = GetProperty(lab, "SelectedNode");
            Assert.That(GetProperty(conceptNode, "IsConcept"), Is.True);
            Assert.That(GetProperty(conceptNode, "StateText"), Is.EqualTo("CONCEPT · LOCKED"));
            Assert.That(GetProperty(conceptNode, "CapacityText"), Does.Contain("RULES TBD"));
            Assert.That(GetProperty(lab, "NodeOfferText"), Is.EqualTo("CONCEPT · LOCKED"));
            Assert.That(GetProperty(lab, "NodeReasonText"), Does.Contain("preview only"));
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.False);
            var dataBeforeConceptPurchase = session.Current.RabbitData;
            ExecuteCommand(lab, "PurchaseNodeCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(dataBeforeConceptPurchase));
            var conceptOutput = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (conceptOutput != null)
            {
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(conceptOutput,
                    "genome-permanent-concept-locked", root.GetComponent<Camera>());
            }
            foreach (var (researchId, approvedCost) in new[]
                     {
                         ("rabbit.escape-instinct", 30),
                         ("rabbit.larger-litters", 40),
                     })
            {
                for (var frame = 0; frame < 60 && FindGeneNodeButton(content, researchId) == null; frame++)
                    yield return null;
                SelectGeneButton(content, researchId);
                yield return null;
                Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "IsConcept"), Is.False, researchId);
                Assert.That(GetProperty(lab, "NodeOfferText").ToString(), Does.Contain($"{approvedCost} RABBIT DATA"), researchId);
                Assert.That(GetProperty(lab, "NodeReasonText").ToString(), Does.Not.Contain("price and path are provisional"), researchId);
            }
            if (conceptOutput != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(conceptOutput,
                    "gljp-approved-catalog-unlocks", root.GetComponent<Camera>());
            SelectGeneButton(content, FieldDataPermanentProgressionDefinition.BurrowingNodeId);
            yield return null;
            Assert.That(GetProperty(lab, "NodeOfferText").ToString(), Does.Contain("10 RABBIT DATA"));
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "Description").ToString(),
                Does.Contain("journey Mutation"));
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "BiomeImpactText").ToString(),
                Does.Contain("Research and equip this Gene Lab node")
                    .And.Contain("choosing it applies only for that journey"));
            Assert.That(GetProperty(lab, "NodeReasonText").ToString(), Does.Contain("equips this Genome node"));
            if (conceptOutput != null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(conceptOutput,
                    "gljp-burrowing-research", root.GetComponent<Camera>());
            SelectGeneButton(content, FieldDataPermanentProgressionDefinition.BornBurrowerNodeId);
            yield return null;
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.False);
            Assert.That(GetProperty(lab, "NodeReasonText").ToString(), Does.Contain("Own first").And.Contain("Expanded Burrows"));
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "BranchText"), Is.EqualTo("STARTER GENE"));
            if (conceptOutput != null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(conceptOutput,
                    "gljp-born-burrower-prerequisite", root.GetComponent<Camera>());
            window.GetType().GetMethod("RefreshGenomeCatalog").Invoke(window, new object[] { GenomeCatalogSnapshot.Empty });
            AssertPermanentGeneLabNodes(lab, includesGestationPreview: false);
            yield return null;
            Assert.That(session.Current.ResearchData, Is.EqualTo(190));
            Assert.That(session.Current.RabbitData, Is.EqualTo(85));
            var ids = FieldDataPermanentProgressionDefinition.CreateStarter().RabbitMap.Nodes.Take(5).Select(node => node.Id).ToArray();
            SelectGeneButton(content, ids[3]);
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.False);
            Assert.That(GetProperty(lab, "NodeReasonText").ToString(), Does.Contain("Own first"));
            foreach (var id in ids.Take(4))
            {
                SelectGeneButton(content, id);
                yield return null;
                ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
                yield return null;
            }
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("4 / 8"));
            SelectGeneButton(content, ids[4]);
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.True);
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t11-owned-full-capacity", root.GetComponent<Camera>());
            ExecuteGeneAction(content, lab, "ResetGenomeCommand");
            yield return null;
            Assert.That(session.Current.RabbitData, Is.EqualTo(25), "Reset never refunds permanent purchases.");
            Assert.That(session.Current.ResearchData, Is.EqualTo(170));
            Assert.That(GetProperty(lab, "CanPurchaseNode"), Is.False);
            Assert.That(GetProperty(lab, "NodeReasonText").ToString(), Does.Contain("Apply your replacement"));
            var blockedPurchase = GetProperty(lab, "PurchaseNodeCommand");
            var blockedButton = FindGeneControl<Noesis.Button>(content, button => object.ReferenceEquals(button.Command, blockedPurchase));
            Assert.That(blockedButton.IsEnabled, Is.False, "Buying a new node must not consume an unfinished reset.");
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t12-reset-protects-free-selection", root.GetComponent<Camera>());
            SelectGeneButton(content, ids[0]);
            ExecuteGeneAction(content, lab, "ToggleLoadoutNodeCommand");
            yield return null;
            ExecuteGeneAction(content, lab, "ApplyLoadoutCommand");
            yield return null;
            SelectGeneButton(content, ids[4]);
            yield return null;
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            ExecuteGeneAction(content, lab, "ResetGenomeCommand");
            yield return null;
            foreach (var id in ids)
            {
                SelectGeneButton(content, id);
                yield return null;
                ExecuteGeneAction(content, lab, "ToggleLoadoutNodeCommand");
                yield return null;
            }
            Assert.That(GetProperty(lab, "CanApplyLoadout"), Is.True);
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t11-selection-over-capacity", root.GetComponent<Camera>());
                var apply = GetProperty(lab, "ApplyLoadoutCommand");
                var inspector = FindGeneControl<Noesis.ScrollViewer>(content, viewer =>
                    FindGeneControl<Noesis.Button>(viewer, button => object.ReferenceEquals(button.Command, apply)) != null);
                Assert.That(inspector, Is.Not.Null);
                inspector.ScrollToVerticalOffset(inspector.ScrollableHeight);
                yield return null;
                if (inspector.ScrollableHeight > 0) Assert.That(inspector.VerticalOffset, Is.GreaterThan(0));
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t11-capacity-explanation-scrolled", root.GetComponent<Camera>());
                inspector.ScrollToVerticalOffset(0);
                yield return null;
            }
            SelectGeneButton(content, ids[0]);
            ExecuteGeneAction(content, lab, "ToggleLoadoutNodeCommand");
            yield return null;
            session.AddResearchData(1);
            yield return null;
            Assert.That(GetProperty(lab, "SelectionText").ToString(), Does.Contain("4 / 8"), "Wallet refresh must retain the draft.");
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t11-ready-to-apply", root.GetComponent<Camera>());
            ExecuteGeneAction(content, lab, "ApplyLoadoutCommand");
            yield return null;
            Assert.That(session.Current.RabbitData, Is.EqualTo(5));
            Assert.That(session.Current.ResearchData, Is.EqualTo(151));
            Assert.That(GetProperty(lab, "CanApplyLoadout"), Is.False);
            Assert.That(GetProperty(GetProperty(lab, "SelectedNode"), "StateText"), Is.EqualTo("OWNED · UNEQUIPPED"));
            session.Reload();
            yield return null;
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("4 / 8"));
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t11-saved-loadout", root.GetComponent<Camera>());
            ExecuteCommand(window, "CloseCommand");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            window = ((IList)GetProperty(desktop, "OpenDesktopWindows"))[0];
            lab = GetProperty(window, "GenomeLab");
            Assert.That(GetProperty(lab, "ActiveGenomeCapacityText"), Is.EqualTo("4 / 8"));
            OpenDesktopApp(desktop, "Simulation");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
            Assert.That(preview.TryConfigureFieldDataTestJourney(out var error), Is.True, error);
            preview.StartSimulation();
            preview.PauseSimulation();
            var rabbit = new SpeciesId("rabbit");
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).ActiveNodeIds, Is.EqualTo(ids.Skip(1)));
            var frozen = preview.Run.ActiveGenomeSnapshot.Fingerprint;
            ExecuteCommand(lab, "ResetGenomeCommand");
            Assert.That(preview.Run.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(frozen));
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.RabbitData, Is.EqualTo(5));
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(5));
            Assert.That(genome.ActiveNodeIds, Is.Empty);
        }

        [UnityTest]
        public IEnumerator FD2GeneLabExplainsInsufficientFundsAndRejectsOldProfileCommands()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            menu.GetComponent<Helper_ProfileSession>().CreateProfile("Empty permanent UI");
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            yield return null;
            var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.False);
            Assert.That(GetProperty(lab, "LicenseReasonText").ToString(), Does.Contain("Needs 10 Rabbit Data"));
            Assert.That(GetProperty(lab, "ResearchReasonText").ToString(), Does.Contain("Needs 10 Research Data"));
            ExecuteCommand(lab, "PurchaseResearchCommand");
            Assert.That(GetProperty(lab, "ActionStatusText").ToString(), Does.Contain("Needs 10 Research Data"));
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t11-insufficient-funds", root.GetComponent<Camera>());
            session.CreateProfile("New owner");
            session.AddRabbitData(100);
            session.AddResearchData(100);
            yield return null;
            ExecuteCommand(lab, "PurchaseLicenseCommand");
            ExecuteCommand(lab, "PurchaseResearchCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(100));
            Assert.That(session.Current.ResearchData, Is.EqualTo(100));
            Assert.That(GetProperty(lab, "ActionStatusText").ToString(), Does.Contain("Reopen Gene Lab"));
        }

        [UnityTest]
        public IEnumerator FD2GeneLabSaveFailureKeepsWalletAndSelectionUntilRetrySaves()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            menu.GetComponent<Helper_ProfileSession>().CreateProfile("Real UI host");
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var storage = new ResultsStorage();
            var isolated = NewResultsProfile(storage, out var owner);
            desktop.GetType().GetMethod("BindProfileSession").Invoke(desktop, new object[] { isolated, true });
            try
            {
                OpenDesktopApp(desktop, "Gene Lab");
                yield return null;
                yield return null;
                var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
                var content = root.GetComponent<NoesisView>().Content;
                var before = isolated.Current;
                storage.FailOnSave = storage.Saves + 1;
                ExecuteGeneAction(content, lab, "ResetGenomeCommand");
                Assert.That(isolated.Current, Is.SameAs(before));
                Assert.That(GetProperty(lab, "ActionStatusText").ToString(), Does.Contain("persistence test failure"));
                var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
                if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t11-save-failure", root.GetComponent<Camera>());
                storage.FailOnSave = -1;
                ExecuteGeneAction(content, lab, "ResetGenomeCommand");
                yield return null;
                SelectGeneButton(content, FieldDataPermanentProgressionDefinition.SprintNodeId);
                ExecuteGeneAction(content, lab, "ToggleLoadoutNodeCommand");
                yield return null;
                before = isolated.Current;
                storage.FailOnSave = storage.Saves + 1;
                ExecuteGeneAction(content, lab, "ApplyLoadoutCommand");
                Assert.That(isolated.Current, Is.SameAs(before));
                Assert.That(GetProperty(lab, "SelectionText").ToString(), Does.Contain("1 / 8"));
                storage.FailOnSave = -1;
                ExecuteGeneAction(content, lab, "ApplyLoadoutCommand");
                Assert.That(isolated.Current.ResearchData, Is.EqualTo(before.ResearchData));
                isolated.Reload();
                Assert.That(isolated.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out var genome), Is.True);
                Assert.That(genome.ActiveNodeIds, Is.EqualTo(new[] { FieldDataPermanentProgressionDefinition.SprintNodeId }));
            }
            finally
            {
                desktop.GetType().GetMethod("BindProfileSession").Invoke(desktop, new object[] { root.GetComponent<Helper_ProfileSession>(), true });
                Object.Destroy(owner);
            }
        }

        [UnityTest]
        public IEnumerator FD2GeneLabRetainsLegacyRefundableAllocationsAndCanReopenPermanentControls()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            menu.GetComponent<Helper_ProfileSession>().CreateProfile("Migrated POC UI");
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            for (var i = 0; i < 3; i++) session.RecordCompletedRun("legacy-ui-" + i);
            session.AddRabbitData(4);
            session.AddResearchData(3);
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var map = ((GenomeCatalogSnapshot)GetProperty(desktop, "GenomeCatalog")).GetSpeciesMap(new SpeciesId("rabbit"));
            var node = map.GetNode("fertile-droppings");
            Assert.That(session.TryPurchaseRabbitGenomeLicense(GenomeContract.RabbitTreeLicensePrice, out var error), Is.True, error);
            Assert.That(session.TryPurchaseRabbitGenomeNode(map, node.Id, node.RabbitDataPrice, node.CapacityPoints, out error), Is.True, error);
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            yield return null;
            var window = ((IList)GetProperty(desktop, "OpenDesktopWindows"))[0];
            var lab = GetProperty(window, "GenomeLab");
            Assert.That(GetProperty(lab, "EconomyModeText").ToString(), Does.Contain("LEGACY POC"));
            Assert.That(GetProperty(lab, "PermanentControlsVisibility").ToString(), Is.EqualTo("Collapsed"));
            var balance = session.Current.RabbitData;
            ExecuteGeneAction(root.GetComponent<NoesisView>().Content, lab, "ResetGenomeCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(balance + node.RabbitDataPrice));
            Assert.That(session.Current.ResearchData, Is.EqualTo(3 - GenomeContract.RabbitResetResearchDataFee));
            ExecuteCommand(window, "CloseCommand");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            Assert.That(GetProperty(lab, "PermanentControlsVisibility").ToString(), Is.EqualTo("Visible"));
            AssertPermanentGeneLabNodes(lab);
        }

        static void ConfigurePermanentAcceptanceJourney(GameObject root)
        {
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready), "Opening the next Field Data journey must wait at the map for an explicit start.");
            ConfigureStablePermanentScenario(preview);
            Assert.That(preview.TryConfigureFieldDataTestJourney(out var error), Is.True, error);
            ExecuteCommand(root.GetComponent("SaltyGame.VM_SimulationShell"), "StartFieldDataTestJourneyCommand");
            preview.PauseSimulation();
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Paused));
            Assert.That(preview.Run.PopulationHistory[0].GetCount(new SpeciesId("rabbit")), Is.EqualTo(10));
        }

        static void ConfigureStablePermanentScenario(SpeciesSimulationPreview preview)
        {
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "36", "20", "10100", "0", "0", "1800", "0.1", "0", "0", "0", false,
                "200", "10", "0", out var error), Is.True, error);
            var rabbit = new SpeciesId("rabbit");
            var rules = preview.GetSpeciesRuleEditValues(rabbit);
            rules.MovementEnabled = false;
            rules.ReproductionEnabled = false;
            rules.Metabolism = "0";
            rules.StartingEnergy = "100";
            rules.MaximumEnergy = "100";
            Assert.That(preview.TryApplySpeciesRuleEditValues(rabbit, rules, out error), Is.True, error);
        }

        static IEnumerator CompletePermanentAcceptanceJourney(GameObject root)
        {
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = (MonoBehaviour)root.GetComponent("SaltyGame.VM_SimulationShell");
            var definition = preview.FieldDataSession.Definition;
            var totalRounds = definition.RoundsPerNode * definition.RouteSimulationCount;
            for (var round = 1; round <= totalRounds; round++)
            {
                for (var tick = 0; tick < 100; tick++)
                    Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True, $"Acceptance round {round}, tick {preview.Run.Tick}");
                Assert.That(preview.Run.PopulationHistory.Last().GetCount(new SpeciesId("rabbit")), Is.EqualTo(10));
                if (round == 1)
                    Assert.That(preview.FieldDataSession.TryAddIncomeModifier(
                        new FieldDataIncomeModifierInstance("acceptance-income", "income-plus-one-per-rabbit",
                            FieldDataIncomeOperation.AddPerRabbit, 1m), out var incomeError, "acceptance-fixture"),
                        Is.True, incomeError);
                if (round == totalRounds) break;
                ExecuteCommand(shell, "ContinueWithoutUpgradeCommand");
                ExecuteCommand(shell, "ContinueJourneyCommand");
                if (round % 6 == 0)
                {
                    SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode(shell, round / 6 * 2 - 1);
                    Assert.That(GetProperty(shell, "FieldDataShopVisibility").ToString(), Is.EqualTo("Visible"));
                    ExecuteCommand(shell, "ContinueJourneyCommand");
                    SpeciesPresentationPlayModeTests.EnterAvailableFieldDataNode(shell, round / 6 * 2);
                }
                preview.PauseSimulation();
                yield return null;
            }
            yield return null;
            Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
            Assert.That(preview.PermanentResults.IsPending, Is.False, preview.PermanentResults.Error);
            Assert.That(preview.PermanentResults.Receipt.LeftoverFieldData, Is.EqualTo(510));
            Assert.That(preview.PermanentResults.Receipt.ResearchDataBonus, Is.EqualTo(10));
        }

        static IEnumerator CapturePermanentAcceptance(GameObject root, string name, bool simulation = false)
        {
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, name,
                    simulation ? GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>() : root.GetComponent<Camera>());
        }

        static void AssertAcceptanceReceiptCannotPayAgain(Helper_ProfileSession session, SpeciesSimulationPreview preview)
        {
            var receipt = preview.PermanentResults.Receipt;
            var before = session.Current;
            Assert.That(session.TrySettleFieldDataJourney(before.ProfileId, receipt.JourneyId,
                FieldDataJourneyFlowState.Succeeded, new SpeciesId("rabbit"), 999999, out var duplicate, out var error), Is.True, error);
            Assert.That(duplicate.LeftoverFieldData, Is.EqualTo(receipt.LeftoverFieldData));
            Assert.That(session.Current, Is.SameAs(before));
            session.Reload();
            Assert.That(session.Current.RabbitData, Is.EqualTo(before.RabbitData));
            Assert.That(session.Current.ResearchData, Is.EqualTo(before.ResearchData));
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(before.CompletedRuns));
        }

        [UnityTest]
        public IEnumerator FD2AcceptanceNewProfileEarnsPurchasesResetsReloadsLaunchesAndRetainsProgressOnFailure()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("FD2 zero-wallet acceptance").ProfileId;
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.Zero);
            Assert.That(session.Current.GenomeProfiles, Is.Empty);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var nodes = FieldDataPermanentProgressionDefinition.CreateStarter().RabbitMap.Nodes;
            ConfigurePermanentAcceptanceJourney(root);
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(new SpeciesId("rabbit")).ActiveNodeIds, Is.Empty);
            yield return CompletePermanentAcceptanceJourney(root);
            Assert.That(session.Current.RabbitData, Is.EqualTo(51));
            Assert.That(session.Current.ResearchData, Is.EqualTo(10));
            yield return CapturePermanentAcceptance(root, "t12-01-first-earned-success", true);
            AssertAcceptanceReceiptCannotPayAgain(session, preview);
            ExecuteCommand(shell, "ReturnToLabCommand");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            yield return null;
            var window = ((IList)GetProperty(desktop, "OpenDesktopWindows"))[0];
            var lab = GetProperty(window, "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            ExecuteGeneAction(content, lab, "PurchaseResearchCommand");
            ExecuteGeneAction(content, lab, "PurchaseLicenseCommand");
            yield return null;
            foreach (var node in nodes.Take(3))
            {
                SelectGeneButton(content, node.Id);
                yield return null;
                ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
                yield return null;
            }
            Assert.That(session.Current.RabbitData, Is.EqualTo(1));
            Assert.That(session.Current.ResearchData, Is.Zero);
            Assert.That(GetProperty(lab, "CanResetGenome"), Is.False);
            yield return CapturePermanentAcceptance(root, "t12-02-earned-genome-purchases");
            ExecuteCommand(window, "CloseCommand");
            for (var journey = 2; journey <= 3; journey++)
            {
                ConfigurePermanentAcceptanceJourney(root);
                yield return CompletePermanentAcceptanceJourney(root);
                Assert.That(preview.PermanentResults.Receipt.ConversionResearchLevel, Is.EqualTo(1));
                Assert.That(preview.PermanentResults.Receipt.SpeciesDataDeposit, Is.EqualTo(56));
                Assert.That(session.Current.CompletedRuns, Is.EqualTo(journey));
                AssertAcceptanceReceiptCannotPayAgain(session, preview);
                ExecuteCommand(shell, "ReturnToLabCommand");
            }
            Assert.That(session.Current.RabbitData, Is.EqualTo(113));
            Assert.That(session.Current.ResearchData, Is.EqualTo(20));
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            window = ((IList)GetProperty(desktop, "OpenDesktopWindows"))[0];
            lab = GetProperty(window, "GenomeLab");
            ExecuteGeneAction(content, lab, "ResetGenomeCommand");
            yield return null;
            SelectGeneButton(content, nodes[1].Id);
            ExecuteGeneAction(content, lab, "ToggleLoadoutNodeCommand");
            yield return null;
            ExecuteGeneAction(content, lab, "ApplyLoadoutCommand");
            Assert.That(session.Current.RabbitData, Is.EqualTo(113));
            Assert.That(session.Current.ResearchData, Is.Zero);
            yield return null;
            yield return CapturePermanentAcceptance(root, "t12-03-earned-reset-and-saved-loadout");
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            menu = GameObject.Find("Main Camera");
            session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.RabbitData, Is.EqualTo(113));
            Assert.That(session.Current.ResearchData, Is.Zero);
            Assert.That(session.Current.SettlementReceipts.Count, Is.EqualTo(3));
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            preview = root.GetComponent<SpeciesSimulationPreview>();
            shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            ConfigurePermanentAcceptanceJourney(root);
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(new SpeciesId("rabbit")).ActiveNodeIds,
                Is.EqualTo(new[] { nodes[1].Id }));
            var beforeFailure = session.Current;
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            ExecuteCommand(shell, "ContinueWithoutUpgradeCommand");
            ExecuteCommand(shell, "ContinueJourneyCommand");
            preview.PauseSimulation();
            ExecuteCommand(shell, "EndCommand");
            Assert.That(GetProperty(shell, "EndConfirmationVisibility").ToString(), Is.EqualTo("Visible"));
            ExecuteCommand(shell, "ConfirmEndCommand");
            yield return null;
            Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Failed));
            Assert.That(preview.FieldDataSession.FieldDataLostOnFailure, Is.EqualTo(10));
            Assert.That(session.Current.RabbitData, Is.EqualTo(beforeFailure.RabbitData));
            Assert.That(session.Current.ResearchData, Is.EqualTo(beforeFailure.ResearchData));
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(3));
            Assert.That(session.Current.CreateGenomeSnapshot().Fingerprint, Is.EqualTo(beforeFailure.CreateGenomeSnapshot().Fingerprint));
            yield return CapturePermanentAcceptance(root, "t12-04-failure-keeps-earned-profile", true);
            ExecuteCommand(shell, "ReturnToLabCommand");
            session.Reload();
            Assert.That(session.Current.SettlementReceipts.Count, Is.EqualTo(3));
            Assert.That(session.Current.RabbitData, Is.EqualTo(113));
        }

        [UnityTest]
        public IEnumerator FD2AcceptanceVersionTwoMigrationCompletesThePermanentLoop() => PermanentMigrationAcceptance("v2");

        [UnityTest]
        public IEnumerator FD2AcceptanceLocalVersionThreeMigrationCompletesThePermanentLoop() => PermanentMigrationAcceptance("local-v3");

        [UnityTest]
        public IEnumerator FD2AcceptanceIncomingRabbitVersionThreeMigrationCompletesThePermanentLoop() => PermanentMigrationAcceptance("incoming-v3");

        static IEnumerator PermanentMigrationAcceptance(string shape)
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            foreach (var profile in Object.FindObjectsByType<Helper_ProfileSession>(FindObjectsSortMode.None))
            {
                profile.SetPlaytimeTracking(false);
                profile.enabled = false;
            }
            var balances = shape == "v2" ? @",""currency"":73"
                : shape == "local-v3" ? @",""researchData"":42,""speciesDataWallets"":[{""speciesId"":""rabbit"",""balance"":19},{""speciesId"":""fox"",""balance"":7}]"
                : @",""currency"":5,""researchData"":70,""rabbitData"":9";
            var source = @"{""version"":" + (shape == "v2" ? "2" : "3")
                + @",""profiles"":[{""id"":""migrated-acceptance"",""name"":""Migrated permanent acceptance""" + balances
                + @",""genomeProfiles"":[{""speciesId"":""rabbit"",""unlockedNodeIds"":[""rabbit.guarded-burrow""],""activeNodeIds"":[""rabbit.guarded-burrow""]},{""speciesId"":""fox"",""unlockedNodeIds"":[""fox.retained-unlock""],""activeNodeIds"":[]}],""simulationTicks"":42,""playTimeMilliseconds"":1234,""unlockedSpeciesIds"":[""rabbit"",""fox""],""unlockedGenomeSpeciesIds"":[""rabbit""],""unlockedFeatureIds"":[""gene-lab"",""retained-feature""],""completedRuns"":2,""completedRunIds"":[""legacy-one"",""legacy-two""]}],""lastLoadedProfileId"":""migrated-acceptance""}";
            if (shape == "local-v3") source = source.Replace(@",""completedRuns"":2,""completedRunIds"":[""legacy-one"",""legacy-two""]", string.Empty);
            PlayerPrefs.DeleteKey(Helper_ProfileSession.RecoveryStoreKey);
            PlayerPrefs.SetString(Helper_ProfileSession.StoreKey, source);
            PlayerPrefs.Save();
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var original = session.Current;
            Assert.That(original.ResearchData, Is.EqualTo(shape == "v2" ? 73 : shape == "local-v3" ? 42 : 75));
            Assert.That(original.RabbitData, Is.EqualTo(shape == "v2" ? 0 : shape == "local-v3" ? 19 : 9));
            Assert.That(original.SimulationTicks, Is.EqualTo(42));
            Assert.That(original.PlayTimeMilliseconds, Is.GreaterThanOrEqualTo(1234));
            Assert.That(original.CompletedRuns, Is.EqualTo(shape == "local-v3" ? 0 : 2));
            StringAssert.Contains("\"version\":10", PlayerPrefs.GetString(Helper_ProfileSession.StoreKey));
            var recovery = PlayerPrefs.GetString(Helper_ProfileSession.RecoveryStoreKey);
            Assert.That(recovery, Is.EqualTo(source));
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            ConfigurePermanentAcceptanceJourney(root);
            yield return CompletePermanentAcceptanceJourney(root);
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            Assert.That(session.Current.RabbitData, Is.EqualTo(original.RabbitData + 51));
            Assert.That(session.Current.ResearchData, Is.EqualTo(original.ResearchData + 10));
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(original.CompletedRuns + 1));
            AssertAcceptanceReceiptCannotPayAgain(session, preview);
            yield return CapturePermanentAcceptance(root, "t12-" + shape + "-migrated-success", true);
            ExecuteCommand(root.GetComponent("SaltyGame.VM_SimulationShell"), "ReturnToLabCommand");
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            OpenDesktopApp(desktop, "Gene Lab");
            yield return null;
            yield return null;
            var lab = GetProperty(((IList)GetProperty(desktop, "OpenDesktopWindows"))[0], "GenomeLab");
            var content = root.GetComponent<NoesisView>().Content;
            AssertPermanentGeneLabNodes(lab);
            ExecuteGeneAction(content, lab, "PurchaseResearchCommand");
            yield return null;
            SelectGeneButton(content, FieldDataPermanentProgressionDefinition.SprintNodeId);
            yield return null;
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            SelectGeneButton(content, "rabbit.keen-hearing");
            yield return null;
            ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
            yield return null;
            ExecuteGeneAction(content, lab, "ResetGenomeCommand");
            yield return null;
            ExecuteGeneAction(content, lab, "ToggleLoadoutNodeCommand");
            yield return null;
            ExecuteGeneAction(content, lab, "ApplyLoadoutCommand");
            yield return null;
            yield return CapturePermanentAcceptance(root, "t12-" + shape + "-migrated-loadout");
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            menu = GameObject.Find("Main Camera");
            session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            // The approved Sprint and Heightened Senses purchases spend 30 Rabbit Data total.
            Assert.That(session.Current.RabbitData, Is.EqualTo(original.RabbitData + 21));
            Assert.That(session.Current.ResearchData, Is.EqualTo(original.ResearchData - 20));
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            if (shape != "local-v3") Assert.That(session.Current.CompletedRunIds, Does.Contain("legacy-one").And.Contain("legacy-two"));
            Assert.That(session.Current.SettlementReceipts.Count, Is.EqualTo(1));
            CollectionAssert.AreEqual(original.UnlockedSpeciesIds, session.Current.UnlockedSpeciesIds);
            CollectionAssert.AreEqual(original.UnlockedFeatureIds, session.Current.UnlockedFeatureIds);
            Assert.That(session.Current.TryGetGenomeProfile(new SpeciesId("fox"), out var fox), Is.True);
            CollectionAssert.AreEqual(new[] { "fox.retained-unlock" }, fox.UnlockedNodeIds);
            session.Current.SpeciesDataWallets.TryGetValue(new SpeciesId("fox"), out var foxData);
            Assert.That(foxData, Is.EqualTo(shape == "local-v3" ? 7 : 0));
            Assert.That(PlayerPrefs.GetString(Helper_ProfileSession.RecoveryStoreKey), Is.EqualTo(recovery));
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            root = GameObject.Find("GalapagOS Desktop Test Camera");
            ConfigurePermanentAcceptanceJourney(root);
            Assert.That(root.GetComponent<SpeciesSimulationPreview>().Run.ActiveGenomeSnapshot
                .GetSpeciesGenome(new SpeciesId("rabbit")).ActiveNodeIds, Is.EqualTo(new[] { "rabbit.keen-hearing" }));
        }

        sealed class ResultsStorage : IProfileSessionStorage
        {
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            public int Saves;
            public int FailOnSave = -1;
            public bool HasKey(string key) => Values.ContainsKey(key);
            public string GetString(string key) => Values.TryGetValue(key, out var value) ? value : string.Empty;
            public void SetString(string key, string value) => Values[key] = value;
            public void DeleteKey(string key) => Values.Remove(key);
            public void Save()
            {
                Saves++;
                if (Saves == FailOnSave) throw new System.IO.IOException("Results persistence test failure.");
            }
        }

        static Helper_ProfileSession NewResultsProfile(ResultsStorage storage, out GameObject owner)
        {
            owner = new GameObject("Isolated permanent results profile");
            owner.SetActive(false);
            var session = owner.AddComponent<Helper_ProfileSession>();
            session.InitializeStorage(storage);
            session.SetPlaytimeTracking(false);
            if (!session.Current.HasLoadedProfile) SeedFD2LaunchProfile(session);
            return session;
        }

        static void RunPermanentResultsJourney(SpeciesSimulationPreview preview)
        {
            preview.PauseSimulation();
            var definition = preview.FieldDataSession.Definition;
            var totalRounds = definition.RoundsPerNode * definition.RouteSimulationCount;
            for (var round = 1; round <= totalRounds; round++)
            {
                for (var tick = 0; tick < FieldDataJourneyDefinition.RoundLengthTicks; tick++)
                    Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True, $"Round {round}, tick {preview.Run.Tick}, state {preview.State}");
                if (round == totalRounds) break;
                var session = preview.FieldDataSession;
                var choices = session.GetCurrentRoundRewardChoices() ?? session.GetCurrentNodeRewardChoices();
                if (choices != null && !choices.Resolved)
                    Assert.That(session.ResolveRewardChoice(choices.SourceId, "skip", out var error), Is.True, error);
                Assert.That(session.Continue(), Is.True);
                preview.PauseSimulation();
            }
            Assert.That(preview.FieldDataSession.State, Is.EqualTo(FieldDataJourneyFlowState.Succeeded));
        }

        [UnityTest]
        public IEnumerator FD2PermanentResultsShowSavedReceiptAndReturnToDesktopWithoutAnotherPayment()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            SeedFD2LaunchProfile(profile);
            Assert.That(profile.TryPurchaseConversionResearch(profile.Current.ProfileId, 0, out var error), Is.True, error);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            profile = root.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            ConfigureStablePermanentScenario(preview);
            Assert.That(preview.TryConfigureFieldDataTestJourney(out error), Is.True, error);
            ExecuteCommand(shell, "CloseJourneyMapCommand");
            var before = profile.Current;
            preview.StartSimulation();
            RunPermanentResultsJourney(preview);
            yield return null;
            var results = preview.PermanentResults;
            var receipt = profile.Current.SettlementReceipts.Single();
            Assert.That(results.Receipt, Is.SameAs(receipt));
            Assert.That(receipt.LeftoverFieldData, Is.EqualTo(preview.FieldDataSession.Ledger.Balance));
            Assert.That(receipt.SpeciesDataBefore, Is.EqualTo(before.RabbitData));
            Assert.That(receipt.ResearchDataBefore, Is.EqualTo(before.ResearchData));
            Assert.That(GetProperty(shell, "ResultsTitleText").ToString(), Does.Contain("settlement saved"));
            Assert.That(GetProperty(shell, "ResultsMessageText").ToString(), Does.Not.Contain("discarded"));
            Assert.That(GetProperty(shell, "PermanentSettlementDetailsText"), Is.EqualTo(results.Details));
            Assert.That(GetProperty(shell, "CanReturnToLab"), Is.EqualTo(true));
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t10-saved-results", GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>());
            ExecuteCommand(shell, "RetryPermanentSettlementCommand");
            Assert.That(profile.Current.SettlementReceipts.Count, Is.EqualTo(1));
            var wallets = profile.Current;
            ExecuteCommand(shell, "ReturnToLabCommand");
            Assert.That(root.GetComponent<Camera>().enabled, Is.True);
            Assert.That(profile.Current.RabbitData, Is.EqualTo(wallets.RabbitData));
            Assert.That(profile.Current.ResearchData, Is.EqualTo(wallets.ResearchData));
            profile.Reload();
            Assert.That(profile.Current.SettlementReceipts.Count, Is.EqualTo(1));
            Assert.That(profile.Current.RabbitData, Is.EqualTo(receipt.SpeciesDataAfter));
        }

        [UnityTest]
        public IEnumerator FD2PermanentResultsPendingSaveBlocksEveryExitAndRetryPaysOnlyOnce()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            SeedFD2LaunchProfile(menu.GetComponent<Helper_ProfileSession>());
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            var storage = new ResultsStorage();
            var profile = NewResultsProfile(storage, out var owner);
            try
            {
                preview.BindGenomeLaunchSource(() => profile.Current.CreateLaunchGenomeSnapshot(GenomeCatalogSnapshot.Empty));
                preview.BindPermanentResults(new FieldDataPermanentResults(profile));
                ConfigureStablePermanentScenario(preview);
                Assert.That(preview.TryConfigureFieldDataTestJourney(out var error), Is.True, error);
                ExecuteCommand(shell, "CloseJourneyMapCommand");
                var before = profile.Current;
                storage.FailOnSave = storage.Saves + 2;
                preview.StartSimulation();
                RunPermanentResultsJourney(preview);
                yield return null;
                Assert.That(preview.PermanentResults.IsPending, Is.True);
                Assert.That(GetProperty(shell, "CanReturnToLab"), Is.EqualTo(false));
                Assert.That(GetProperty(shell, "CanCloseWindow"), Is.EqualTo(false));
                Assert.That(GetProperty(shell, "CanPlayNextSimulation"), Is.EqualTo(false));
                Assert.That(GetProperty(shell, "PermanentSettlementDetailsText").ToString(), Does.Not.Contain("Research Data: +"));
                ExecuteCommand(shell, "ReturnToLabCommand");
                ExecuteCommand(shell, "CloseWindowCommand");
                ExecuteCommand(shell, "PlayNextSimulationCommand");
                preview.PlayNextSimulation();
                Assert.That(root.GetComponent<Camera>().enabled, Is.False);
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
                Assert.That(profile.Current.RabbitData, Is.EqualTo(before.RabbitData));
                Assert.That(profile.Current.ResearchData, Is.EqualTo(before.ResearchData));
                var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
                if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t10-pending-results", GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>());
                storage.FailOnSave = -1;
                ExecuteCommand(shell, "RetryPermanentSettlementCommand");
                Assert.That(preview.PermanentResults.IsPending, Is.False);
                Assert.That(GetProperty(shell, "CanReturnToLab"), Is.EqualTo(true));
                Assert.That(profile.Current.SettlementReceipts.Count, Is.EqualTo(1));
                var saves = storage.Saves;
                ExecuteCommand(shell, "RetryPermanentSettlementCommand");
                Assert.That(storage.Saves, Is.EqualTo(saves));
                ExecuteCommand(shell, "ReturnToLabCommand");
                Assert.That(root.GetComponent<Camera>().enabled, Is.True);
            }
            finally { UnityEngine.Object.Destroy(owner); }
        }

        [UnityTest]
        public IEnumerator FD2PermanentResultsFailureRetainsWalletsAndPendingJournalCanReopenForRetry()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            SeedFD2LaunchProfile(menu.GetComponent<Helper_ProfileSession>());
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            var profile = root.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            SpeciesPresentationPlayModeTests.ConfigureAuthoredFieldDataScenario(preview);
            Assert.That(preview.TryConfigureFieldDataTestJourney(out var error), Is.True, error);
            ExecuteCommand(shell, "CloseJourneyMapCommand");
            var before = profile.Current;
            preview.StartSimulation();
            preview.PauseSimulation();
            for (var tick = 0; tick < 100; tick++) Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            var lost = preview.FieldDataSession.Ledger.Balance;
            Assert.That(preview.AbandonFieldDataJourney(), Is.True);
            yield return null;
            Assert.That(preview.PermanentResults.Summary, Does.Contain($"{lost} Field Data forfeited"));
            Assert.That(GetProperty(shell, "ResultsMessageText").ToString(), Does.Contain("No permanent data awarded"));
            Assert.That(profile.Current.RabbitData, Is.EqualTo(before.RabbitData));
            Assert.That(profile.Current.ResearchData, Is.EqualTo(before.ResearchData));
            Assert.That(profile.Current.CreateGenomeSnapshot().Fingerprint, Is.EqualTo(before.CreateGenomeSnapshot().Fingerprint));
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            if (output != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "t10-failure-results", GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>());
            ExecuteCommand(shell, "ReturnToLabCommand");
            Assert.That(root.GetComponent<Camera>().enabled, Is.True);
            var storage = new ResultsStorage();
            var isolated = NewResultsProfile(storage, out var owner);
            try
            {
                storage.FailOnSave = storage.Saves + 2;
                Assert.That(isolated.TrySettleFieldDataJourney(isolated.Current.ProfileId, "recovered-ui-success",
                    FieldDataJourneyFlowState.Succeeded, new SpeciesId("rabbit"), 100, out _, out _), Is.False);
                storage.FailOnSave = -1;
                isolated.Reload();
                preview.BindPermanentResults(new FieldDataPermanentResults(isolated));
                OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
                yield return null;
                Assert.That(GetProperty(shell, "RetryPermanentSettlementVisibility").ToString(), Is.EqualTo("Visible"));
                Assert.That(GetProperty(shell, "CanReturnToLab"), Is.EqualTo(false));
                ExecuteCommand(shell, "RetryPermanentSettlementCommand");
                Assert.That(GetProperty(shell, "ResultsTitleText").ToString(), Does.Contain("saved"));
                Assert.That(isolated.Current.SettlementReceipts.Count, Is.EqualTo(1));
            }
            finally { UnityEngine.Object.Destroy(owner); }
        }

        static void SeedFD2LaunchProfile(Helper_ProfileSession session)
        {
            session.SetPlaytimeTracking(false);
            var id = session.CreateProfile("FD2 launch automation").ProfileId;
            session.AddRabbitData(90);
            session.AddResearchData(200);
            Assert.That(session.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
            var nodes = FieldDataPermanentProgressionDefinition.CreateStarter().RabbitMap.Nodes;
            foreach (var node in nodes.Take(4))
                Assert.That(session.TryPurchaseRabbitGenomeNode(id, node.Id, out error), Is.True, error);
            var rabbit = new SpeciesId("rabbit");
            Assert.That(session.TryResetGenomeLoadout(id, rabbit, 0, out error), Is.True, error);
            Assert.That(session.TryPurchaseRabbitGenomeNode(id, nodes[4].Id, out error), Is.True, error);
            Assert.That(session.TryResetGenomeLoadout(id, rabbit, 1, out error), Is.True, error);
            Assert.That(session.TryArrangeGenomeLoadout(id, rabbit, 2, nodes.Take(4).Select(node => node.Id), out error), Is.True, error);
        }

        [UnityTest]
        public IEnumerator FD2GenomeLaunchRefreshesAtFirstTickPreservesOpeningMutationAndFreezesThroughTheJourney()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            SeedFD2LaunchProfile(menu.GetComponent<Helper_ProfileSession>());
            var fundedSession = menu.GetComponent<Helper_ProfileSession>();
            fundedSession.AddRabbitData(300);
            foreach (var nodeId in new[]
                     {
                         "rabbit.crowding-tolerance", "rabbit.reproductive-drive", "rabbit.escape-instinct",
                         "rabbit.seed-dispersal", FieldDataPermanentProgressionDefinition.GestationUpgradeNodeId,
                         FieldDataPermanentProgressionDefinition.BurrowingNodeId,
                         FieldDataPermanentProgressionDefinition.SharedBurrowsNodeId,
                         FieldDataPermanentProgressionDefinition.ExpandedBurrowsNodeId,
                         FieldDataPermanentProgressionDefinition.PopulationReservesNodeId,
                     })
                Assert.That(fundedSession.TryPurchaseRabbitGenomeNode(fundedSession.Current.ProfileId, nodeId, out var purchaseError),
                    Is.True, purchaseError);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var id = session.Current.ProfileId;
            var rabbit = new SpeciesId("rabbit");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            ConfigureShortRewardJourney(preview);
            Assert.That(preview.TrySetActiveGenomeBeforeJourney(GenomeSimulationSnapshot.Empty, out var error), Is.True, error);
            var natural = preview.ActiveSpeciesRules[rabbit];
            OpenDesktopApp(desktop, "Simulation");
            Assert.That(preview.ChooseJourneyNode("forest-edge-start"), Is.True);
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            var opening = preview.Progression.AppliedRunUpgrades.Single();
            Assert.That(session.TryResetGenomeLoadout(id, rabbit, 2, out error), Is.True, error);
            var selected = new[] { "rabbit.warren-network", "rabbit.keen-hearing", "rabbit.swift-digging", "rabbit.safe-foraging" };
            Assert.That(session.TryArrangeGenomeLoadout(id, rabbit, 3, selected, out error), Is.True, error);
            Assert.That(preview.ChooseJourneyNode("first-cycle"), Is.True, preview.SettingsMessage);
            preview.PauseSimulation();
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).ActiveNodeIds, Is.EqualTo(selected));
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetPopulationPoolCapacity(rabbit), Is.EqualTo(50));
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).PopulationReservesRank, Is.EqualTo(1));
            Assert.That(preview.Progression.AppliedRunUpgrades.Single().Fingerprint, Is.EqualTo(opening.Fingerprint));
            var expectedBase = preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).ApplyToNaturalRules(natural);
            var expected = new SpeciesProgression(new SpeciesDefinition(rabbit, expectedBase));
            Assert.That(expected.TryApplyRunUpgrade(opening), Is.True);
            Assert.That(preview.ActiveSpeciesRules[rabbit].BlockAmount, Is.EqualTo(expected.CurrentRules.BlockAmount));
            Assert.That(preview.ActiveSpeciesRules[rabbit].MovementSpeed, Is.EqualTo(expected.CurrentRules.MovementSpeed));
            Assert.That(preview.ActiveSpeciesRules[rabbit].DigestionEnergyBonus, Is.EqualTo(expected.CurrentRules.DigestionEnergyBonus));
            var frozen = preview.Run.ActiveGenomeSnapshot.Fingerprint;
            Assert.That(session.TryResetGenomeLoadout(id, rabbit, 3, out error), Is.True, error);
            Assert.That(session.TryArrangeGenomeLoadout(id, rabbit, 4, new[] { "rabbit.guarded-burrow" }, out error), Is.True, error);
            Assert.That(preview.TrySetActiveGenomeBeforeJourney(GenomeSimulationSnapshot.Empty, out _), Is.False);
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
            Assert.That(preview.Run.CreateCheckpoint().Restore().ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(frozen));
            preview.ContinueWithoutUpgrade();
            Assert.That(preview.Run.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(frozen));
            preview.PauseSimulation();
            for (var phase = 2; phase <= 6; phase++)
            {
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                Assert.That(preview.Run.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(frozen));
                if (phase < 6)
                {
                    preview.ContinueWithoutUpgrade();
                    preview.PauseSimulation();
                }
            }
            Assert.That(preview.ChooseJourneyNode("seedfall"), Is.True);
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            preview.EndSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            preview.PlayNextSimulation();
            preview.PauseSimulation();
            Assert.That(preview.Run.ActiveGenomeSnapshot.Fingerprint, Is.Not.EqualTo(frozen));
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).ActiveNodeIds, Is.EqualTo(new[] { "rabbit.guarded-burrow" }));
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetPopulationPoolCapacity(rabbit), Is.EqualTo(50));
            Assert.That(preview.ActiveSpeciesRules[rabbit].BlockAmount, Is.EqualTo(natural.BlockAmount));
            Assert.That(preview.ActiveSpeciesRules[rabbit].MovementSpeed, Is.EqualTo(natural.MovementSpeed));
        }

        [UnityTest]
        public IEnumerator FD2GenomeLaunchAppliesToBackgroundRabbitsWhenFoxIsThePlayer()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            SeedFD2LaunchProfile(menu.GetComponent<Helper_ProfileSession>());
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            root.GetComponent<Helper_ProfileSession>().SetPlaytimeTracking(false);
            ConfigureShortRewardJourney(preview);
            Assert.That(preview.TrySetActiveGenomeBeforeJourney(GenomeSimulationSnapshot.Empty, out var error), Is.True, error);
            Assert.That(preview.TrySetPlayerSpecies("fox", out error), Is.True, error);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations("8", "8", "10100", "64", "0", "12", "0.1",
                "0", "0", "0", false, "20", "4", "2", out error), Is.True, error);
            var rabbit = new SpeciesId("rabbit");
            var natural = preview.ActiveSpeciesRules[rabbit];
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            preview.PauseSimulation();
            Assert.That(preview.Run.PlayerSpeciesId, Is.EqualTo(new SpeciesId("fox")));
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).ActiveNodeIds.Count, Is.EqualTo(4));
            Assert.That(preview.ActiveSpeciesRules[rabbit].BlockAmount, Is.EqualTo(natural.BlockAmount));
            Assert.That(preview.ActiveSpeciesRules[rabbit].Awareness.VisionRange, Is.EqualTo(natural.Awareness.VisionRange));
            Assert.That(preview.ActiveSpeciesRules[rabbit].MovementSpeed, Is.EqualTo(natural.MovementSpeed));
            var backgroundRabbits = 0;
            for (var y = 0; y < preview.Run.Cells.Height; y++)
                for (var x = 0; x < preview.Run.Cells.Width; x++)
                    if (preview.Run.Cells.GetCell(x, y).SpeciesId == rabbit) backgroundRabbits++;
            Assert.That(backgroundRabbits, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator FD2GenomeLaunchSurvivesTestRouteConfigurationAndNextJourneyReset()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            SeedFD2LaunchProfile(menu.GetComponent<Helper_ProfileSession>());
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            var prepared = preview.ActiveGenomeSnapshot.Fingerprint;
            Assert.That(preview.TryConfigureFieldDataTestJourney(out var error), Is.True, error);
            Assert.That(preview.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(prepared));
            preview.StartSimulation();
            preview.PauseSimulation();
            Assert.That(preview.FieldDataSession, Is.Not.Null);
            Assert.That(preview.FieldDataSession.Run.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(prepared));
            var rabbit = new SpeciesId("rabbit");
            Assert.That(session.TryResetGenomeLoadout(session.Current.ProfileId, rabbit, 2, out error), Is.True, error);
            Assert.That(preview.Run.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(prepared));
            Assert.That(preview.AbandonFieldDataJourney(), Is.True);
            preview.PlayNextSimulation();
            preview.PauseSimulation();
            Assert.That(preview.FieldDataSession.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).ActiveNodeIds, Is.Empty);
            Assert.That(preview.Run.ActiveGenomeSnapshot.Fingerprint, Is.Not.EqualTo(prepared));
        }

        [UnityTest]
        public IEnumerator FD2GenomeLaunchRejectsAChangedProfileBeforeTheFirstSimulationStarts()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            SeedFD2LaunchProfile(menu.GetComponent<Helper_ProfileSession>());
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            var prepared = preview.Run.ActiveGenomeSnapshot.Fingerprint;
            session.CreateProfile("Different launch owner");
            preview.StartSimulation();
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Ready));
            Assert.That(preview.SettingsMessage, Does.Contain("original profile"));
            Assert.That(preview.Run.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(prepared));
        }

        [UnityTest]
        public IEnumerator GenomeStatsFreezeForAllPopulationsAndRefreshWithoutStackingOnNextJourney()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            session.CreateProfile("Genome stat automation");
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var provider = root.GetComponent<GenomeCatalogProvider>();
            Assert.That(provider, Is.Not.Null);
            var mapsField = typeof(GenomeCatalogProvider).GetField("speciesMaps", BindingFlags.Instance | BindingFlags.NonPublic);
            var originalMaps = mapsField.GetValue(provider);
            var rabbitNode = ScriptableObject.CreateInstance<GenomeUpgradeAsset>();
            var foxNode = ScriptableObject.CreateInstance<GenomeUpgradeAsset>();
            var rabbitMap = ScriptableObject.CreateInstance<SpeciesGenomeMapAsset>();
            var foxMap = ScriptableObject.CreateInstance<SpeciesGenomeMapAsset>();
            try
            {
                // In-memory fixtures exercise delivery; these are not production offers or proposed balance values.
                JsonUtility.FromJsonOverwrite("{\"upgradeId\":\"rabbit.fixture\",\"displayName\":\"Rabbit fixture\",\"targetSpeciesId\":\"rabbit\",\"modifiers\":[{\"attributeId\":\"energy.starting\",\"signedValue\":3}]}", rabbitNode);
                JsonUtility.FromJsonOverwrite("{\"upgradeId\":\"fox.fixture\",\"displayName\":\"Fox fixture\",\"targetSpeciesId\":\"fox\",\"modifiers\":[{\"attributeId\":\"energy.starting\",\"signedValue\":4}]}", foxNode);
                var speciesField = typeof(SpeciesGenomeMapAsset).GetField("speciesId", BindingFlags.Instance | BindingFlags.NonPublic);
                var nodesField = typeof(SpeciesGenomeMapAsset).GetField("upgrades", BindingFlags.Instance | BindingFlags.NonPublic);
                speciesField.SetValue(rabbitMap, "rabbit");
                nodesField.SetValue(rabbitMap, new[] { rabbitNode });
                speciesField.SetValue(foxMap, "fox");
                nodesField.SetValue(foxMap, new[] { foxNode });
                mapsField.SetValue(provider, new[] { rabbitMap, foxMap });
                Assert.That(provider.TryCapture(out var reason), Is.True, reason);
                Assert.That(session.TrySetGenomeConfiguration(new SpeciesId("rabbit"), new[] { "rabbit.fixture" }, new[] { "rabbit.fixture" }, out reason), Is.True, reason);
                Assert.That(session.TrySetGenomeConfiguration(new SpeciesId("fox"), new[] { "fox.fixture" }, new[] { "fox.fixture" }, out reason), Is.True, reason);
                ConfigureShortRewardJourney(preview);
                Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                    "8", "8", "10100", "64", "0", "12", "0.1", "0", "0", "0", false, "20", "4", "2", out reason), Is.True, reason);
                var naturalRabbit = preview.ActiveSpeciesRules[new SpeciesId("rabbit")].StartingEnergy;
                var naturalFox = preview.ActiveSpeciesRules[new SpeciesId("fox")].StartingEnergy;
                OpenDesktopApp(desktop, "Simulation");
                AssertInitialSpeciesEnergy(preview, "rabbit", naturalRabbit + 3);
                AssertInitialSpeciesEnergy(preview, "fox", naturalFox + 4);
                // Reopening a ready journey must start from natural rules again.
                OpenDesktopApp(desktop, "Simulation");
                AssertInitialSpeciesEnergy(preview, "rabbit", naturalRabbit + 3);
                StartRewardJourney(desktop, preview);
                var frozen = preview.ActiveGenomeSnapshot.Fingerprint;
                JsonUtility.FromJsonOverwrite("{\"modifiers\":[{\"attributeId\":\"energy.starting\",\"signedValue\":7}]}", rabbitNode);
                Assert.That(provider.TryCapture(out reason), Is.True, reason);
                Assert.That(preview.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(frozen));
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
                preview.ContinueWithoutUpgrade();
                Assert.That(preview.ActiveSpeciesRules[new SpeciesId("fox")].StartingEnergy, Is.EqualTo(naturalFox + 4));
                Assert.That(preview.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(frozen));
                preview.EndSimulation();
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
                OpenDesktopApp(desktop, "Simulation");
                Assert.That(preview.SettingsEditable, Is.True);
                Assert.That(preview.ActiveGenomeSnapshot.Fingerprint, Is.Not.EqualTo(frozen));
                AssertInitialSpeciesEnergy(preview, "rabbit", naturalRabbit + 7);
                AssertInitialSpeciesEnergy(preview, "fox", naturalFox + 4);
                Assert.That(session.TrySetGenomeConfiguration(new SpeciesId("rabbit"), new[] { "rabbit.fixture" }, new string[0], out reason), Is.True, reason);
                OpenDesktopApp(desktop, "Simulation");
                AssertInitialSpeciesEnergy(preview, "rabbit", naturalRabbit);
                AssertInitialSpeciesEnergy(preview, "fox", naturalFox + 4);
            }
            finally
            {
                mapsField.SetValue(provider, originalMaps);
                provider.TryCapture(out _);
                Object.Destroy(rabbitMap);
                Object.Destroy(foxMap);
                Object.Destroy(rabbitNode);
                Object.Destroy(foxNode);
            }
        }

        static void AssertInitialSpeciesEnergy(SpeciesSimulationPreview preview, string species, int energy)
        {
            Assert.That(preview.ActiveSpeciesRules[new SpeciesId(species)].StartingEnergy, Is.EqualTo(energy));
            var found = 0;
            var cells = preview.Run.Cells;
            for (var y = 0; y < cells.Height; y++)
            {
                for (var x = 0; x < cells.Width; x++)
                {
                    var cell = cells.GetCell(x, y);
                    if (cell.SpeciesId != new SpeciesId(species))
                    {
                        continue;
                    }
                    Assert.That(cell.Energy, Is.EqualTo(energy));
                    found++;
                }
            }
            Assert.That(found, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator SecondWindRefundShowsOneBoardBadgeAndOneFieldUpdateInReducedMotion()
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            const string motionKey = "GalapagOS.ReducedMotion";
            const string secondWindIconKey = "GalapagOS.Image.Simulation.Event.SecondWind";
            var hadMotion = PlayerPrefs.HasKey(motionKey);
            var oldMotion = PlayerPrefs.GetInt(motionKey);
            try
            {
                PlayerPrefs.SetInt(motionKey, 0);
                yield return OpenSecondWindRestStop(seed: ForestEdgeSecondWindSeed);
                var root = GameObject.Find("GalapagOS Desktop Test Camera");
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var boardModel = root.GetComponent("SaltyGame.VM_SimulationBoard");
                Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeSecondWindOpeningFieldData));
                // Let the host observe the live run before advancing to the refund.
                yield return null;
                yield return null;
                var choices = (IList)GetProperty(shell, "JourneyRewardItems");
                Execute(GetProperty(choices[2], "ChooseCommand"));
                choices = (IList)GetProperty(shell, "JourneyRewardItems");
                yield return null;
                yield return null;
                var camera = GameObject.Find("GalapagOS Simulation View");
                var content = camera.GetComponent<NoesisView>().Content;
                var shopIcon = FindGeneControl<Noesis.Image>(content, image => image.Name == "JourneyTrinketOfferIcon"
                    && ReferenceEquals(image.DataContext, choices[0]) && image.Visibility == Noesis.Visibility.Visible);
                Assert.That(shopIcon, Is.Not.Null, "The Second Wind offer renders its icon.");
                var secondWindIcon = shopIcon.TryFindResource(secondWindIconKey);
                Assert.That(secondWindIcon, Is.InstanceOf<Noesis.BitmapImage>());
                Assert.That(shopIcon.Source, Is.SameAs(secondWindIcon));
                Assert.That(shopIcon.DataContext, Is.SameAs(choices[0]));
                yield return CapturePermanentAcceptance(root, "fe-art-01-second-wind-shop", true);
                Execute(GetProperty(choices[0], "ChooseCommand"));
                Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeSecondWindOpeningFieldData - 20));
                ChooseSecondWindMapNode(shell, "burrow-study");
                preview.PauseSimulation();
                AdvanceSecondWindJourney(preview, 613);
                Assert.That(preview.Run.SecondWindRefunds, Is.Empty, "The opening's brief Fox encounter pays nothing.");
                AdvanceSecondWindJourney(preview, ForestEdgeSecondWindRefundTick - CreatureHuntTiming.EscapeConfirmationTicks);
                var pursuedRabbits = new HashSet<long>();
                var fox = new SpeciesId("fox");
                foreach (var position in preview.Run.Cells.Topology.PlayableCoordinates)
                {
                    var cell = preview.Run.Cells.GetCell(position.x, position.y);
                    if (cell.SpeciesId == fox && preview.Run.TryGetCreatureHunt(cell.EntityId, out var hunt)
                        && hunt.HunterId == cell.EntityId && hunt.ClearTicks == 0
                        && hunt.GetStage(preview.Run.Tick) == CreatureHuntStage.Pursuing)
                        pursuedRabbits.Add(hunt.PreyId);
                }
                yield return CapturePermanentAcceptance(root, "fe15-active-fox-pursuit", true);
                AdvanceSecondWindJourney(preview, ForestEdgeSecondWindRefundTick);
                yield return null;
                yield return null;

                var refund = preview.Run.SecondWindRefunds.Single();
                Assert.That(refund.Tick, Is.EqualTo(ForestEdgeSecondWindRefundTick));
                Assert.That(pursuedRabbits, Does.Contain(refund.RabbitId),
                    "The paid Rabbit was in a visible Fox pursuit before breaking clear.");
                var updates = (IList)GetProperty(shell, "RecentFieldUpdates");
                var update = updates.Cast<object>().Single(item => (string)GetProperty(item, "Kind") == "SecondWind");
                Assert.That(GetProperty(update, "Title"), Is.EqualTo("Second Wind"));
                Assert.That(GetProperty(update, "TimeLabel"), Is.EqualTo($"Tick {refund.Tick}"));
                Assert.That((string)GetProperty(update, "Message"), Does.Contain($"+{refund.EnergyGained} energy").And.Contain("open ground"));
                Assert.That(update.GetType().GetProperty("EntityId", privateInstance).GetValue(update), Is.EqualTo(refund.RabbitId));
                Assert.That(updates.Cast<object>().Any(item => (string)GetProperty(item, "Title") == "Escaped"
                    && (string)GetProperty(item, "TimeLabel") == $"Tick {refund.Tick}"
                    && (long)item.GetType().GetProperty("EntityId", privateInstance).GetValue(item) == refund.RabbitId), Is.False);
                var eventIcons = boardModel.GetType().GetProperty("EventIcons", privateInstance);
                var pin = ((IEnumerable)eventIcons.GetValue(boardModel)).Cast<object>()
                    .Single(item => GetProperty(item, "Icon").ToString() == "SecondWind");
                Assert.That(GetProperty(pin, "EnergyGained"), Is.EqualTo(refund.EnergyGained));
                Assert.That(GetProperty(pin, "X"), Is.EqualTo(refund.Location.x));
                Assert.That(GetProperty(pin, "Y"), Is.EqualTo(refund.Location.y));

                var feed = FindGeneControl<Noesis.ListBox>(content, control => control.Name == "HabitatFieldUpdates");
                var board = FindGeneControl<Noesis.FrameworkElement>(content, control => control.Name == "SimulationBoard");
                Assert.That(feed, Is.Not.Null);
                Assert.That(board, Is.Not.Null);
                feed.SelectedItem = update;
                feed.ScrollIntoView(update);
                yield return null;
                var updateIcon = FindGeneControl<Noesis.Image>(feed, image => image.Name == "FieldUpdateIcon"
                    && ReferenceEquals(image.DataContext, update));
                Assert.That(updateIcon, Is.Not.Null, "The selected refund row renders an icon.");
                Assert.That(updateIcon.Source, Is.SameAs(secondWindIcon));
                Assert.That(GetProperty(boardModel, "SelectedX"), Is.EqualTo(refund.Location.x));
                Assert.That(GetProperty(boardModel, "SelectedY"), Is.EqualTo(refund.Location.y));
                yield return CapturePermanentAcceptance(root, "second-wind-board-and-field-update", true);

                PlayerPrefs.SetInt(motionKey, 1);
                yield return null;
                Assert.That(((IEnumerable)eventIcons.GetValue(boardModel)).Cast<object>()
                    .Single(item => GetProperty(item, "Icon").ToString() == "SecondWind"), Is.EqualTo(pin));
                yield return CapturePermanentAcceptance(root, "second-wind-reduced-motion", true);
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var labels = (IDictionary)board.GetType().GetField("secondWindLabels", privateInstance).GetValue(board);
                    Assert.That(labels.Contains(refund.EnergyGained), Is.True, "The rendered board formats the actual receipt amount.");
                    var images = (IDictionary)board.GetType().GetField("feedbackImages", privateInstance).GetValue(board);
                    var badgeIcon = images.Keys.Cast<object>().Single(key => key.ToString() == "SecondWind");
                    Assert.That(images[badgeIcon], Is.SameAs(secondWindIcon), "The board badge uses the shared Second Wind icon.");
                }

                AdvanceSecondWindJourney(preview, refund.Tick + 24);
                yield return null;
                yield return null;
                Assert.That(((IEnumerable)eventIcons.GetValue(boardModel)).Cast<object>()
                    .Any(item => GetProperty(item, "Icon").ToString() == "SecondWind"), Is.False);
                Assert.That(updates.Cast<object>().Count(item => (string)GetProperty(item, "Kind") == "SecondWind"), Is.EqualTo(1));
                Assert.That(updates, Does.Contain(update));
            }
            finally
            {
                if (hadMotion) PlayerPrefs.SetInt(motionKey, oldMotion);
                else PlayerPrefs.DeleteKey(motionKey);
            }
        }

        [UnityTest]
        public IEnumerator ForestEdgeFoxProofCompletesTheJourneyAndStartsAgain()
        {
            yield return LaunchForestEdgeProfile(100);
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            OpenDesktopApp(desktop, "Expedition Planner / Launchpad");
            yield return null;
            var scenario = GetProperty(desktop, "SelectPlannerScenarioCommand");
            scenario.GetType().GetMethod("Execute").Invoke(scenario, new object[] { "ForestEdge" });
            var species = GetProperty(desktop, "SelectPlannerSpeciesCommand");
            species.GetType().GetMethod("Execute").Invoke(species, new object[] { "fox" });
            ExecuteCommand(desktop, "ContinuePlannerCommand");
            ExecuteCommand(desktop, "ContinuePlannerCommand");
            ExecuteCommand(desktop, "LaunchPlannerCommand");
            yield return null;

            Assert.That(preview.PlayerSpecies.Value, Is.EqualTo("fox"));
            Assert.That(preview.JourneyActive, Is.True);
            Assert.That(preview.JourneyMap.PlayerSpeciesId, Is.EqualTo("fox"));
            Assert.That(preview.JourneyMap.ValidateOverlayLayout(out var error), Is.True, error);
            Assert.That((string)GetProperty(shell, "JourneyMapSummary"), Does.Contain("FOREST EDGE / FOX"));
            Assert.That((string)GetProperty(shell, "JourneyMapHeaderText"), Does.Contain("FOX"));
            Assert.That((string)GetProperty(shell, "JourneyMapEncounterText"), Does.Contain("12 ROUNDS"));
            yield return CapturePermanentAcceptance(root, "vs-a7-fox-map", true);

            for (var journey = 0; journey < 2; journey++)
            {
                ChooseSecondWindMapNode(shell, "fox-opening");
                var opening = (IList)GetProperty(shell, "JourneyRewardItems");
                Assert.That(opening.Count, Is.EqualTo(4));
                Execute(GetProperty(opening[0], "ChooseCommand"));
                ChooseSecondWindMapNode(shell, "fox-first-cycle");
                preview.PauseSimulation();
                Assert.That(preview.Run.Seed, Is.EqualTo(10100));
                Assert.That(preview.Run.UpgradeLoadout.Any(item => item.Id == SpeciesUpgradeCatalog.RelentlessPursuitId), Is.True);
                if (journey == 0)
                {
                    yield return CapturePermanentAcceptance(root, "vs-a7-fox-opening", true);
                    var board = root.GetComponent("SaltyGame.VM_SimulationBoard");
                    var snapshot = (SimulationBoardSnapshot)GetProperty(board, "Snapshot");
                    var position = preview.Run.Cells.Topology.PlayableCoordinates.First(cell =>
                        snapshot.GetCell(cell.x, cell.y).SpeciesId == new SpeciesId("fox"));
                    Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board, new object[] { position.x, position.y }), Is.True);
                    yield return null;
                    Assert.That(GetProperty(board, "CreatureSpeciesKey"), Is.EqualTo("fox"));
                    var camera = GameObject.Find("GalapagOS Simulation View");
                    var content = (Noesis.FrameworkElement)GetProperty(camera.GetComponent("NoesisView"), "Content");
                    var window = (Noesis.HeaderedContentControl)content.FindName("SimulationWindow");
                    var panel = (Noesis.FrameworkElement)window.Content;
                    var portrait = (Noesis.Image)(content.FindName("CreaturePortrait") ?? panel.FindName("CreaturePortrait"));
                    Assert.That(portrait.Source, Is.SameAs(content.FindResource("GalapagOS.Image.Species.Fox.64")));
                    yield return CapturePermanentAcceptance(root, "vs-a7-fox-inspection", true);
                }

                for (var phase = 1; phase <= 12; phase++)
                {
                    for (var tick = 0; tick < preview.PhaseLengthTicks; tick++)
                        Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True,
                            $"Journey {journey}, phase {phase}, tick {preview.Run.Tick}, state {preview.State}");
                    if (phase == 12) break;
                    if (phase == 6)
                    {
                        Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
                        ExecuteCommand(shell, "PlayNextSimulationCommand");
                        ChooseSecondWindMapNode(shell, "fox-seedfall");
                        var choices = (IList)GetProperty(shell, "JourneyRewardItems");
                        Execute(GetProperty(choices[0], "ChooseCommand"));
                        ChooseSecondWindMapNode(shell, "fox-water-table");
                    }
                    else
                    {
                        Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                        if (phase == 1 && preview.CanPurchaseReward(0)) preview.PurchaseReward(0);
                        else preview.ContinueWithoutUpgrade();
                    }
                    preview.PauseSimulation();
                }
                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
                Assert.That(preview.LastExpeditionFailed, Is.False);
                Assert.That(preview.LastRunRewardsEligible, Is.True);
                Assert.That(preview.Run.PhaseResults.Count, Is.EqualTo(12));
                Assert.That(preview.PermanentResults.IsPresented, Is.False,
                    "Fox proof must not attempt a Rabbit-only permanent settlement.");
                Assert.That((string)GetProperty(shell, "SelectedUpgradeSummaryText"),
                    Does.Contain("Relentless Pursuit").IgnoreCase);
                if (journey == 0)
                {
                    yield return CapturePermanentAcceptance(root, "vs-a7-fox-results", true);
                    ExecuteCommand(shell, "PlayNextSimulationCommand");
                    ExecuteCommand(shell, "StartNewJourneyCommand");
                    Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
                    Assert.That(preview.PlayerSpecies.Value, Is.EqualTo("fox"));
                    Assert.That(preview.Run.Tick, Is.Zero);
                }
            }
        }

        [UnityTest]
        public IEnumerator FoxTestGenomeSurvivesTheProfileRefreshAtFirstTick()
        {
            yield return LaunchForestEdgeProfile(100);
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            OpenDesktopApp(desktop, "Expedition Planner / Launchpad");
            var scenario = GetProperty(desktop, "SelectPlannerScenarioCommand");
            scenario.GetType().GetMethod("Execute").Invoke(scenario, new object[] { "ForestEdge" });
            var species = GetProperty(desktop, "SelectPlannerSpeciesCommand");
            species.GetType().GetMethod("Execute").Invoke(species, new object[] { "fox" });
            desktop.GetType().GetProperty("UseTestGenome").SetValue(desktop, true);
            ExecuteCommand(desktop, "ContinuePlannerCommand");
            ExecuteCommand(desktop, "ContinuePlannerCommand");
            ExecuteCommand(desktop, "LaunchPlannerCommand");
            ChooseSecondWindMapNode(shell, "fox-opening");
            var choices = (IList)GetProperty(shell, "JourneyRewardItems");
            Execute(GetProperty(choices[0], "ChooseCommand"));
            ChooseSecondWindMapNode(shell, "fox-first-cycle");
            preview.PauseSimulation();
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.ActiveGenomeSnapshot.GetSpeciesGenome(new SpeciesId("fox")).ActiveNodeIds,
                Does.Contain("test.fox.vision"));
        }

        [UnityTest]
        public IEnumerator ForestEdgePlannerLaunchesBothPressureChoicesFromTheSameOpening()
        {
            var fox = new SpeciesId("fox");
            var rabbit = new SpeciesId("rabbit");
            var plant = new SpeciesId("plant");
            Grid<SpeciesCell> standardCells = null;
            string genomeFingerprint = null;
            foreach (var extraFox in new[] { false, true })
            {
                yield return LaunchForestEdgeProfile(67);
                var root = GameObject.Find("GalapagOS Desktop Test Camera");
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                OpenDesktopApp(desktop, "Expedition Planner / Launchpad");
                yield return null;
                yield return null;

                var content = root.GetComponent<NoesisView>().Content;
                var name = extraFox ? "ExtraFoxPlannerButton" : "StandardForestEdgePlannerButton";
                var button = FindGeneControl<Noesis.Button>(content, candidate => candidate.Name == name);
                Assert.That(button, Is.Not.Null, name);
                Assert.That(button.IsEnabled, Is.True);
                Assert.That(button.Command, Is.Not.Null);
                button.Command.Execute(button.CommandParameter);
                Assert.That(GetProperty(desktop, "PlannerExtraStartingFox"), Is.EqualTo(extraFox));
                Assert.That(GetProperty(desktop, "PlannerScenarioId"), Is.EqualTo("ForestEdge"));
                yield return CapturePermanentAcceptance(root, extraFox ? "fe16-planner-extra-fox" : "fe16-planner-standard");

                var continueCommand = GetProperty(desktop, "ContinuePlannerCommand");
                var launchCommand = GetProperty(desktop, "LaunchPlannerCommand");
                var backCommand = GetProperty(desktop, "BackPlannerCommand");
                var continueButton = FindGeneControl<Noesis.Button>(content, candidate => object.ReferenceEquals(candidate.Command, continueCommand));
                var launchButton = FindGeneControl<Noesis.Button>(content, candidate => object.ReferenceEquals(candidate.Command, launchCommand));
                var backButton = FindGeneControl<Noesis.Button>(content, candidate => object.ReferenceEquals(candidate.Command, backCommand));
                Assert.That(continueButton, Is.Not.Null);
                Assert.That(launchButton, Is.Not.Null);
                Assert.That(backButton, Is.Not.Null);
                Assert.That(continueButton.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
                Assert.That(launchButton.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));

                continueButton.Command.Execute(continueButton.CommandParameter);
                continueButton.Command.Execute(continueButton.CommandParameter);
                yield return null;
                Assert.That(continueButton.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed), "Continue is hidden on the options step.");
                Assert.That(launchButton.Visibility, Is.EqualTo(Noesis.Visibility.Visible));

                backButton.Command.Execute(backButton.CommandParameter);
                yield return null;
                Assert.That(continueButton.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
                Assert.That(launchButton.Visibility, Is.EqualTo(Noesis.Visibility.Collapsed));
                continueButton.Command.Execute(continueButton.CommandParameter);
                yield return null;
                Assert.That(launchButton.Visibility, Is.EqualTo(Noesis.Visibility.Visible));
                Assert.That(launchButton.IsEnabled, Is.True);
                launchButton.Command.Execute(launchButton.CommandParameter);
                ChooseSecondWindMapNode(shell, "forest-edge-start");
                var rewards = (IList)GetProperty(shell, "JourneyRewardItems");
                Execute(GetProperty(rewards[0], "ChooseCommand"));
                ChooseSecondWindMapNode(shell, "first-cycle");
                preview.PauseSimulation();
                var run = preview.Run;
                Assert.That(run.Tick, Is.Zero);
                Assert.That(run.Seed, Is.EqualTo(10100));
                Assert.That(run.PlayerSpeciesId, Is.EqualTo(rabbit));
                Assert.That(run.ExtraStartingFox, Is.EqualTo(extraFox));
                var opening = run.PopulationHistory[0];
                Assert.That(opening.GetCount(fox), Is.EqualTo(extraFox ? 3 : 2));
                Assert.That(opening.GetCount(rabbit), Is.EqualTo(3));
                Assert.That(opening.GetCount(plant), Is.EqualTo(400));
                if (standardCells == null)
                {
                    standardCells = run.Cells.Copy();
                    genomeFingerprint = run.ActiveGenomeSnapshot.Fingerprint;
                }
                else
                {
                    Assert.That(run.ActiveGenomeSnapshot.Fingerprint, Is.EqualTo(genomeFingerprint));
                    Assert.That(run.Cells.Topology.PlayableCoordinates, Is.EqualTo(standardCells.Topology.PlayableCoordinates));
                    var differences = run.Cells.Topology.PlayableCoordinates.Where(position =>
                        run.Cells.GetCell(position.x, position.y).SpeciesId
                            != standardCells.GetCell(position.x, position.y).SpeciesId
                        || run.Cells.GetCell(position.x, position.y).IsCreature
                            != standardCells.GetCell(position.x, position.y).IsCreature).ToList();
                    Assert.That(differences, Has.Count.EqualTo(1));
                    var extra = differences[0];
                    Assert.That(run.Cells.GetCell(extra.x, extra.y).SpeciesId, Is.EqualTo(fox));
                    Assert.That(standardCells.GetCell(extra.x, extra.y).IsOccupied, Is.False);
                }
                yield return CapturePermanentAcceptance(root, extraFox ? "fe16-opening-extra-fox" : "fe16-opening-standard", true);
                AdvanceSecondWindJourney(preview, 100);
                Assert.That(preview.Run.CreateCheckpoint().ExtraStartingFox, Is.EqualTo(extraFox));
            }
        }

        [UnityTest]
        public IEnumerator ForestEdgeMutationCardsShowEffectsAndSupportChooseAndSkip()
        {
            yield return LaunchForestEdgeProfile(setupRabbitData: 67);
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            GalapagOSVisualAcceptanceTests.ChooseFirstForestEdgeCycle(shell);
            preview.PauseSimulation();
            Assert.That(preview.Run.Seed, Is.EqualTo(10100));
            AdvanceSecondWindJourney(preview, 100);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            Assert.That(preview.GetRewardOptionId(1), Is.EqualTo(SpeciesUpgradeCatalog.FasterMovementId));
            yield return null;
            yield return null;

            var content = GameObject.Find("GalapagOS Simulation View").GetComponent<NoesisView>().Content;
            Noesis.TextBlock Text(string name) => FindGeneControl<Noesis.TextBlock>(content, item => item.Name == name);
            Assert.That(Text("PhaseMutationHeading").Text, Is.EqualTo("CHOOSE ONE FREE MUTATION"));
            Assert.That(Text("PhaseMutationDuration").Text, Is.EqualTo("THIS JOURNEY ONLY"));
            Assert.That(Text("PhaseMutationTitle2").Text, Does.Contain("LONG STRIDE").And.Contain("LV 1"));
            Assert.That(Text("PhaseMutationEffect2").Text, Is.EqualTo("Move faster to escape predators and reach fresh food."));
            Assert.That(Text("PhaseMutationAction2").Text, Is.EqualTo("CHOOSE"));
            Assert.That(Text("PhaseMutationEffect2").IsVisible, Is.True);
            yield return CapturePermanentAcceptance(root, "vs-a4-forest-edge-mutation-cards", true);

            var choose = GetProperty(shell, "PurchaseRewardOption2Command");
            var chooseButton = FindGeneControl<Noesis.Button>(content, button =>
                ReferenceEquals(button.Command, choose) && button.IsVisible);
            Assert.That(chooseButton, Is.Not.Null);
            Assert.That(chooseButton.IsEnabled, Is.True);
            var wallet = preview.Progression.Currency;
            Execute(chooseButton.Command);
            preview.PauseSimulation();
            Assert.That(preview.GetUpgradeLevel(SpeciesUpgradeCatalog.FasterMovementId), Is.EqualTo(1));
            Assert.That(preview.Progression.Currency, Is.EqualTo(wallet));

            AdvanceSecondWindJourney(preview, 200);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
            yield return null;
            var skip = FindGeneControl<Noesis.Button>(content, button => button.Name == "FieldDataSkipRewardButton");
            Assert.That(skip, Is.Not.Null);
            Assert.That(skip.IsEnabled && skip.IsVisible, Is.True);
            var upgrades = preview.PurchasedUpgradeCount;
            wallet = preview.Progression.Currency;
            Execute(skip.Command);
            preview.PauseSimulation();
            Assert.That(preview.PurchasedUpgradeCount, Is.EqualTo(upgrades));
            Assert.That(preview.GetUpgradeLevel(SpeciesUpgradeCatalog.FasterMovementId), Is.EqualTo(1));
            Assert.That(preview.Progression.Currency, Is.EqualTo(wallet));
            Assert.That(preview.State, Is.Not.EqualTo(SpeciesPreviewState.PhaseDecision));
        }

        [UnityTest]
        public IEnumerator ForestEdgeTerrainUpgradePlantsDeterministicShelterShrubsOnTheNextBoard()
        {
            Vector2Int[] originalSites = null;
            string originalWorld = null;
            for (var replay = 0; replay < 2; replay++)
            {
                yield return OpenSecondWindRestStop(setupRabbitData: 67);
                var root = GameObject.Find("GalapagOS Desktop Test Camera");
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var choices = (IList)GetProperty(shell, "JourneyRewardItems");
                var shrubs = choices.Cast<object>().Single(item =>
                    (string)GetProperty(item, "Title") == "Shelter Shrubs");
                Assert.That(GetProperty(shrubs, "Description"), Does.Contain("next board").And.Contain("cover"));
                Assert.That(GetProperty(shrubs, "CanChoose"), Is.True);
                var before = preview.Run.GetPlayedSpeciesJourneyStateFingerprint();
                if (replay == 0) yield return CapturePermanentAcceptance(root, "vs-a5-rest-stop-terrain-choice", true);

                var command = GetProperty(shrubs, "ChooseCommand");
                Execute(command);
                Assert.That(preview.Run.PendingTerrainUpgrade?.Id, Is.EqualTo("shelter-shrubs"));
                Assert.That(preview.Run.PlantedShrubs, Is.Null, "The old board stays as it was.");
                Execute(command);
                Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeOpeningFieldData));
                Assert.That(preview.Run.GetPlayedSpeciesJourneyStateFingerprint(), Is.Not.EqualTo(before));
                var queued = preview.Run.CreateCheckpoint().Restore();
                Assert.That(queued.PendingTerrainUpgrade.ShrubCount, Is.EqualTo(3));
                Assert.That(queued.GetPlayedSpeciesJourneyStateFingerprint(),
                    Is.EqualTo(preview.Run.GetPlayedSpeciesJourneyStateFingerprint()));

                var trinkets = (IList)GetProperty(shell, "JourneyRewardItems");
                Execute(GetProperty(trinkets[trinkets.Count - 1], "ChooseCommand"));
                ChooseSecondWindMapNode(shell, "burrow-study");
                preview.PauseSimulation();
                Assert.That(preview.Run.PendingTerrainUpgrade, Is.Null);
                Assert.That(preview.Run.Tick, Is.EqualTo(600));
                Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeOpeningFieldData));
                var placement = preview.Run.PlantedShrubs;
                Assert.That(placement.Sites.Distinct().Count(), Is.EqualTo(3));

                var board = SimulationBoardSnapshot.Create(preview.Run, preview.ActiveSpeciesRules, preview.PlayerSpecies);
                foreach (var site in placement.Sites)
                {
                    Assert.That(board.HasPlantedShrubAt(site.x, site.y), Is.True);
                    Assert.That(preview.Run.Cells.GetCell(site.x, site.y).TerrainId, Is.EqualTo(TerrainIds.Grass));
                    Assert.That(preview.Run.Cells.GetCell(site.x, site.y).IsCreature, Is.False);
                    Assert.That(preview.Run.HasHabitatCoverAt(site.x, site.y), Is.True);
                    foreach (var adjacent in new[] { site + Vector2Int.left, site + Vector2Int.right,
                        site + Vector2Int.up, site + Vector2Int.down })
                    {
                        if (preview.Run.Cells.TryGetCell(adjacent.x, adjacent.y, out var tile)
                            && tile.IsPassable && tile.TerrainId != TerrainIds.Water)
                            Assert.That(preview.Run.HasHabitatCoverAt(adjacent.x, adjacent.y), Is.True);
                    }
                }

                var world = preview.Run.GetPlayedSpeciesJourneyStateFingerprint();
                if (replay == 0)
                {
                    originalSites = placement.Sites.ToArray();
                    originalWorld = world;
                }
                else
                {
                    Assert.That(placement.Sites, Is.EqualTo(originalSites));
                    Assert.That(world, Is.EqualTo(originalWorld));
                }

                yield return null;
                yield return null;
                var feed = (IList)GetProperty(shell, "RecentFieldUpdates");
                var upgrades = feed.Cast<object>().Where(item => (string)GetProperty(item, "Kind") == "TerrainUpgrade").ToArray();
                Assert.That(upgrades.Length, Is.EqualTo(1), $"Field Updates after planting on replay {replay + 1}");
                var update = upgrades[0];
                Assert.That(GetProperty(update, "Message"), Does.Contain("Planted 3 shrubs").And.Contain("cover"));
                shell.GetType().GetProperty("SelectedFieldUpdate").SetValue(shell, update);
                var inspector = shell.GetType().GetField("boardInspector", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(shell);
                Assert.That(GetProperty(inspector, "SelectedX"), Is.EqualTo(placement.Sites[0].x));
                Assert.That(GetProperty(inspector, "SelectedY"), Is.EqualTo(placement.Sites[0].y));
                if (replay == 0) yield return CapturePermanentAcceptance(root, "vs-a5-burrow-study-planted-shrubs", true);

                AdvanceSecondWindJourney(preview, 700);
                var resumed = preview.Run.CreateCheckpoint().Restore();
                Assert.That(resumed.PlantedShrubs.Sites, Is.EqualTo(placement.Sites));
                Assert.That(resumed.GetPlayedSpeciesJourneyStateFingerprint(),
                    Is.EqualTo(preview.Run.GetPlayedSpeciesJourneyStateFingerprint()));
                Assert.That(resumed.HasHabitatCoverAt(placement.Sites[0].x, placement.Sites[0].y), Is.True);
            }

            yield return OpenSecondWindRestStop(setupRabbitData: 67);
            var controlRoot = GameObject.Find("GalapagOS Desktop Test Camera");
            var controlPreview = controlRoot.GetComponent<SpeciesSimulationPreview>();
            var controlShell = controlRoot.GetComponent("SaltyGame.VM_SimulationShell");
            var refreshChoices = (IList)GetProperty(controlShell, "JourneyRewardItems");
            Execute(GetProperty(refreshChoices[2], "ChooseCommand"));
            var trinketChoices = (IList)GetProperty(controlShell, "JourneyRewardItems");
            Execute(GetProperty(trinketChoices[trinketChoices.Count - 1], "ChooseCommand"));
            ChooseSecondWindMapNode(controlShell, "burrow-study");
            controlPreview.PauseSimulation();
            Assert.That(controlPreview.Run.Tick, Is.EqualTo(600));
            Assert.That(controlPreview.Run.PlantedShrubs, Is.Null);
            var controlBoard = SimulationBoardSnapshot.Create(controlPreview.Run, controlPreview.ActiveSpeciesRules, controlPreview.PlayerSpecies);
            foreach (var site in originalSites)
            {
                Assert.That(controlBoard.HasPlantedShrubAt(site.x, site.y), Is.False);
                Assert.That(controlPreview.Run.HasHabitatCoverAt(site.x, site.y), Is.False);
            }
            yield return CapturePermanentAcceptance(controlRoot, "vs-a5-burrow-study-no-shrubs", true);
        }

        [UnityTest]
        public IEnumerator LitterTrinketPurchaseCreditsTheNormalJourneyWalletAndSettlesItOnce()
        {
            const string iconKey = "GalapagOS.Image.Simulation.Event.LitterTrinket";
            yield return OpenSecondWindRestStop(setupRabbitData: 67);
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var profile = root.GetComponent<Helper_ProfileSession>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            var choices = (IList)GetProperty(shell, "JourneyRewardItems");
            Execute(GetProperty(choices[2], "ChooseCommand"));
            choices = (IList)GetProperty(shell, "JourneyRewardItems");
            Assert.That(choices.Count, Is.EqualTo(3));
            Assert.That(GetProperty(choices[0], "Title"), Is.EqualTo("Second Wind · BUY & EQUIP · 20 FD"));
            Assert.That(GetProperty(choices[1], "Title"), Is.EqualTo("Litter Trinket · BUY & EQUIP · 10 FD"));
            Assert.That(GetProperty(choices[1], "Description"), Does.Contain("+5 FD"));
            yield return null;
            yield return null;
            var content = GameObject.Find("GalapagOS Simulation View").GetComponent<NoesisView>().Content;
            var shopIcon = FindGeneControl<Noesis.Image>(content, image => image.Name == "JourneyTrinketOfferIcon"
                && ReferenceEquals(image.DataContext, choices[1]) && image.Visibility == Noesis.Visibility.Visible);
            Assert.That(shopIcon, Is.Not.Null, "The Litter Trinket offer renders its icon.");
            var litterIcon = shopIcon.TryFindResource(iconKey);
            Assert.That(litterIcon, Is.InstanceOf<Noesis.BitmapImage>());
            Assert.That(shopIcon.Source, Is.SameAs(litterIcon));
            Assert.That(litterIcon, Is.Not.SameAs(shopIcon.TryFindResource("GalapagOS.Image.Simulation.Event.Birth")));
            Assert.That(litterIcon, Is.Not.SameAs(shopIcon.TryFindResource("GalapagOS.Image.Simulation.Event.SecondWind")));
            yield return CapturePermanentAcceptance(root, "fe18-two-trinkets-and-pass", true);

            var secondWind = GetProperty(choices[0], "ChooseCommand");
            var litter = GetProperty(choices[1], "ChooseCommand");
            Execute(litter);
            Execute(litter);
            Execute(secondWind);
            Assert.That(preview.EquippedJourneyTrinket.Id, Is.EqualTo("litter-trinket"));
            Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeOpeningFieldData - 10));
            ChooseSecondWindMapNode(shell, "burrow-study");
            preview.PauseSimulation();
            yield return null;
            var run = preview.Run;
            var cells = run.Cells;
            var rabbit = new SpeciesId("rabbit");
            var position = cells.Topology.PlayableCoordinates.First(point => cells.GetCell(point.x, point.y).IsCreature
                && cells.GetCell(point.x, point.y).SpeciesId == rabbit);
            var parent = cells.GetCell(position.x, position.y);
            // Put one existing Rabbit at the delivery boundary while retaining normal placement and birth rules.
            var withGestation = typeof(SpeciesCell).GetMethod("WithGestation", BindingFlags.Instance | BindingFlags.NonPublic);
            var pending = System.Activator.CreateInstance(withGestation.GetParameters()[0].ParameterType,
                0, 1, 0L, 12, null);
            cells.SetCell(position.x, position.y, (SpeciesCell)withGestation.Invoke(parent, new[] { pending }));
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            var payout = run.LitterTrinketPayouts.Single();
            Assert.That(payout.Birth.ParentEntityId, Is.EqualTo(parent.EntityId));
            Assert.That(payout.Birth.Tick, Is.EqualTo(601));
            Assert.That(payout.FieldData, Is.EqualTo(5));
            Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeOpeningFieldData - 10 + 5));
            yield return null;
            yield return null;
            var update = ((IList)GetProperty(shell, "RecentFieldUpdates")).Cast<object>()
                .Single(item => (string)GetProperty(item, "Kind") == "LitterTrinket");
            Assert.That(GetProperty(update, "Message"), Does.Contain("+5 FD"));
            Assert.That(GetProperty(shell, "CurrencyText"), Is.EqualTo($"{ForestEdgeOpeningFieldData - 10 + 5} FD"));
            shell.GetType().GetProperty("SelectedFieldUpdate").SetValue(shell, update);
            yield return null;
            var payoutIcon = FindGeneControl<Noesis.Image>(content, image => image.Name == "FieldUpdateIcon"
                && ReferenceEquals(image.DataContext, update));
            Assert.That(payoutIcon, Is.Not.Null, "The selected litter payout renders an icon.");
            Assert.That(payoutIcon.Source, Is.SameAs(litterIcon));
            yield return CapturePermanentAcceptance(root, "fe18-litter-wallet-and-field-update", true);

            AdvanceSecondWindJourney(preview, 1200);
            var receipt = preview.PermanentResults.Receipt;
            Assert.That(receipt, Is.Not.Null, preview.PermanentResults.Error);
            var ordinaryIncome = run.PhaseResults.Skip(6).Sum(phase => phase.ClosingPopulation.GetCount(rabbit));
            Assert.That(receipt.LeftoverFieldData, Is.EqualTo(ForestEdgeOpeningFieldData - 10 + ordinaryIncome + run.LitterTrinketPayouts.Sum(item => item.FieldData)));
            Assert.That(receipt.SpeciesDataDeposit, Is.EqualTo(receipt.LeftoverFieldData / 10));
            Assert.That(receipt.ResearchDataBonus, Is.EqualTo(10));
            Assert.That(run.SecondWindRefunds, Is.Empty);
            AssertAcceptanceReceiptCannotPayAgain(profile, preview);
            TestContext.Out.WriteLine($"FE-18 normal wallet: 15 FD after Buy, +{ordinaryIncome} ordinary income, "
                + $"+{run.LitterTrinketPayouts.Sum(item => item.FieldData)} from litters, {receipt.LeftoverFieldData} FD settled.");
            yield return CapturePermanentAcceptance(root, "fe18-litter-settlement", true);
        }

        [UnityTest]
        public IEnumerator SecondWindBuyAndPassFundBurrowingThroughGeneLabAndTheNextJourney()
        {
            var rabbit = new SpeciesId("rabbit");
            const long startingRabbitData = 8; // The smaller Buy deposit still funds a 10-data purchase.
            foreach (var buy in new[] { true, false })
            {
                yield return OpenSecondWindRestStop(setupRabbitData: 60 + startingRabbitData, seed: ForestEdgeSecondWindSeed);
                var root = GameObject.Find("GalapagOS Desktop Test Camera");
                var profile = root.GetComponent<Helper_ProfileSession>();
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                var profileId = profile.Current.ProfileId;
                var arm = buy ? "buy" : "pass";
                Assert.That(profile.Current.RabbitData, Is.EqualTo(startingRabbitData));
                Assert.That(preview.Progression.HasMutationAccess(SpeciesUpgradeCatalog.BurrowingId), Is.False);
                yield return null;
                var refresh = (IList)GetProperty(shell, "JourneyRewardItems");
                var noRefresh = GetProperty(refresh[2], "ChooseCommand");
                Execute(noRefresh);
                Assert.That(preview.OpenJourneyTrinketOffer.TrinketOffers[0].Id, Is.EqualTo("second-wind"));
                Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeSecondWindOpeningFieldData));
                Execute(noRefresh);
                Assert.That(preview.OpenJourneyTrinketOffer.TrinketOffers[0].Id, Is.EqualTo("second-wind"),
                    "A queued refresh command cannot confirm the offer.");
                yield return CapturePermanentAcceptance(root, $"fe11-{arm}-offer", true);

                ExecuteCommand(shell, "CancelJourneyRewardCommand");
                Assert.That(preview.OpenJourneyTrinketOffer, Is.Null);
                Assert.That(preview.HasPendingJourneyTrinketOffer, Is.True);
                Assert.That(preview.CanChooseJourneyNode("burrow-study"), Is.False);
                ChooseSecondWindMapNode(shell, "rest-stop");
                var offer = (IList)GetProperty(shell, "JourneyRewardItems");
                var choice = GetProperty(offer[buy ? 0 : offer.Count - 1], "ChooseCommand");
                Assert.That(GetProperty(offer[0], "Title"), Is.EqualTo("Second Wind · BUY & EQUIP · 20 FD"));
                Execute(choice);
                Execute(choice);
                Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeSecondWindOpeningFieldData - (buy ? 20 : 0)));
                if (buy)
                {
                    Assert.That(preview.EquippedJourneyTrinket.Id, Is.EqualTo("second-wind"));
                    Assert.That(preview.JourneyTrinketPurchase.FieldDataBefore, Is.EqualTo(ForestEdgeSecondWindOpeningFieldData));
                    Assert.That(preview.JourneyTrinketPurchase.FieldDataAfter, Is.EqualTo(ForestEdgeSecondWindOpeningFieldData - 20));
                }
                else
                    Assert.That(preview.JourneyTrinketPurchase, Is.Null);
                Assert.That(preview.CanChooseJourneyNode("rest-stop"), Is.False);

                ChooseSecondWindMapNode(shell, "burrow-study");
                preview.PauseSimulation();
                Assert.That(preview.EquippedJourneyTrinket?.Id, Is.EqualTo(buy ? "second-wind" : null));
                AdvanceSecondWindJourney(preview, 613);
                Assert.That(preview.Run.SecondWindRefunds, Is.Empty, "The opening's brief Fox encounter pays nothing.");
                AdvanceSecondWindJourney(preview, ForestEdgeSecondWindRefundTick);
                yield return null;
                yield return null;
                var updates = ((IList)GetProperty(shell, "RecentFieldUpdates")).Cast<object>()
                    .Where(item => (string)GetProperty(item, "Kind") == "SecondWind").ToList();
                if (buy)
                {
                    var refund = preview.Run.SecondWindRefunds.Single();
                    var update = updates.Single();
                    Assert.That(refund.EnergyGained, Is.EqualTo(4));
                    Assert.That(preview.Run.Cells.GetCell(refund.Location.x, refund.Location.y).EntityId, Is.EqualTo(refund.RabbitId));
                    Assert.That(preview.Run.Cells.GetCell(refund.Location.x, refund.Location.y).Energy,
                        Is.EqualTo(refund.EnergyBefore + refund.EnergyGained));
                    var id = update.GetType().GetProperty("EntityId", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.That(id.GetValue(update), Is.EqualTo(refund.RabbitId));
                    Assert.That(GetProperty(update, "TimeLabel"), Is.EqualTo($"Tick {refund.Tick}"));
                    Assert.That((string)GetProperty(update, "Message"), Does.Contain("+4 energy"));
                    shell.GetType().GetProperty("SelectedFieldUpdate").SetValue(shell, update);
                    yield return CapturePermanentAcceptance(root, "fe11-buy-refund", true);
                }
                else
                    Assert.That(updates, Is.Empty);
                AdvanceSecondWindJourney(preview, 1200);
                Assert.That(preview.Run.Tick, Is.EqualTo(1200),
                    $"{(buy ? "Buy" : "Pass")} finished early at {preview.Run.Tick}.");
                Assert.That(preview.Run.PopulationHistory.Last().GetCount(rabbit), Is.Positive);
                var refunds = preview.Run.SecondWindRefunds;
                if (buy)
                {
                    Assert.That(refunds, Is.Not.Empty, "The authored Buy run must exercise the equipped effect.");
                    Assert.That(refunds.All(refund => refund.Round > 6 && refund.EnergyGained > 0 && refund.EnergyGained <= 4), Is.True);
                    Assert.That(refunds.Select(refund => (refund.Round, refund.RabbitId)).Distinct().Count(), Is.EqualTo(refunds.Count));
                }
                else
                    Assert.That(refunds, Is.Empty);
                var results = preview.PermanentResults;
                var receipt = results.Receipt;
                Assert.That(receipt, Is.Not.Null, results.Error);
                yield return null;
                var observations = (string)GetProperty(shell, "JourneyResultSummaryText");
                Assert.That(observations, Does.Contain("Habitat: BURROW STUDY").And.Contain("This habitat · rounds 7–12").And.Contain("Whole Journey")
                    .And.Contain("Measured Mutation effects across the Journey").And.Contain("Escape Instinct:"));
                var afterStop = ForestEdgeSecondWindOpeningFieldData - (buy ? 20 : 0);
                var expectedWallet = afterStop + preview.Run.PhaseResults.Skip(6)
                    .Sum(phase => phase.ClosingPopulation.GetCount(rabbit));
                Assert.That(receipt.LeftoverFieldData, Is.EqualTo(expectedWallet));
                Assert.That(receipt.SpeciesDataDeposit, Is.EqualTo(expectedWallet / 10));
                Assert.That(receipt.SpeciesDataBefore, Is.EqualTo(startingRabbitData));
                Assert.That(receipt.ResearchDataBonus, Is.EqualTo(10));
                TestContext.Out.WriteLine($"{arm}: {refunds.Count} Second Wind refunds,"
                    + $" {refunds.Sum(refund => refund.EnergyGained)} energy, {receipt.LeftoverFieldData} FD"
                    + $" at finish, +{receipt.SpeciesDataDeposit} Rabbit Data.");
                yield return CapturePermanentAcceptance(root, $"fe11-{arm}-settlement", true);
                ExecuteCommand(shell, "RetryPermanentSettlementCommand");
                AssertAcceptanceReceiptCannotPayAgain(profile, preview);
                Assert.That(profile.Current.SettlementReceipts.Count, Is.EqualTo(1));
                ExecuteCommand(shell, "ReturnToLabCommand");
                OpenDesktopApp(desktop, "Gene Lab");
                yield return null;
                yield return null;
                var windows = (IList)GetProperty(desktop, "OpenDesktopWindows");
                var lab = GetProperty(windows[0], "GenomeLab");
                Assert.That(GetProperty(lab, "RabbitDataBalanceText"), Is.EqualTo(receipt.SpeciesDataAfter.ToString()));
                var content = root.GetComponent<NoesisView>().Content;
                var node = FieldDataPermanentProgressionDefinition.BurrowingNodeId;
                SelectGeneButton(content, node);
                yield return null;
                ExecuteGeneAction(content, lab, "PurchaseNodeCommand");
                yield return null;
                var balance = receipt.SpeciesDataAfter - 10;
                Assert.That(profile.Current.RabbitData, Is.EqualTo(balance));
                Assert.That(profile.Current.ResearchData, Is.EqualTo(10));
                Assert.That(profile.Current.TryGetGenomeProfile(rabbit, out var purchased), Is.True);
                Assert.That(purchased.UnlockedNodeIds, Does.Contain(node));
                Assert.That(purchased.ActiveNodeIds, Does.Contain(node));
                Assert.That(GetProperty(lab, "RabbitDataBalanceText"), Is.EqualTo(balance.ToString()));
                yield return CapturePermanentAcceptance(root, $"fe11-{arm}-burrowing-researched");

                yield return SceneManager.LoadSceneAsync(MainMenuScene);
                yield return null;
                var menu = GameObject.Find("Main Camera");
                profile = menu.GetComponent<Helper_ProfileSession>();
                profile.SetPlaytimeTracking(false);
                Assert.That(profile.Current.ProfileId, Is.EqualTo(profileId));
                Assert.That(profile.Current.RabbitData, Is.EqualTo(balance));
                Assert.That(profile.Current.ResearchData, Is.EqualTo(10));
                Assert.That(profile.Current.SettlementReceipts.Single().JourneyId, Is.EqualTo(receipt.JourneyId));
                ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
                yield return WaitForProfileDesktop();
                root = GameObject.Find("GalapagOS Desktop Test Camera");
                root.GetComponent<Helper_ProfileSession>().SetPlaytimeTracking(false);
                preview = root.GetComponent<SpeciesSimulationPreview>();
                shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
                GalapagOSVisualAcceptanceTests.ChooseFirstForestEdgeCycle(shell);
                preview.PauseSimulation();
                Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit).HasActiveNode(node), Is.True);
                Assert.That(preview.Progression.HasMutationAccess(SpeciesUpgradeCatalog.BurrowingId), Is.True);
                Assert.That(preview.EquippedJourneyTrinket, Is.Null);
                Assert.That(preview.Progression.Currency, Is.Zero);
                Assert.That(preview.RunCompletionId, Is.Not.EqualTo(receipt.JourneyId));
                TestContext.Out.WriteLine($"{arm}: Burrowing cost 10 Rabbit Data and stayed active after reload."
                    + $" Next Journey has Burrowing eligibility, {balance} Rabbit Data in the profile, and an empty Trinket slot.");
            }
        }

        [UnityTest]
        public IEnumerator ForestEdgeEarlyExtinctionAndExitForfeitFieldDataWithoutPayingGeneLab()
        {
            yield return LaunchForestEdgeProfile(setupRabbitData: 67);
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var profile = root.GetComponent<Helper_ProfileSession>();
            var before = profile.Current;
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            // Set the known extinction seed before the normal trailhead and first-cycle actions.
            const int extinctionSeed = 10109;
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, extinctionSeed);
            ExecuteCommand(shell, "ContinueLaunchSelectionCommand");
            ChooseSecondWindMapNode(shell, "forest-edge-start");
            var starter = ((IList)GetProperty(shell, "JourneyRewardItems")).Cast<object>()
                .Single(item => ((string)GetProperty(item, "Title")).StartsWith("REPRODUCTIVE DRIVE", System.StringComparison.Ordinal));
            Execute(GetProperty(starter, "ChooseCommand"));
            ChooseSecondWindMapNode(shell, "first-cycle");
            preview.PauseSimulation();
            Assert.That(preview.Run.Seed, Is.EqualTo(extinctionSeed));
            AdvanceSecondWindJourney(preview, 600);
            Assert.That(preview.LastExpeditionFailed, Is.True);
            Assert.That(preview.Run.Tick, Is.EqualTo(168));
            Assert.That(preview.Run.Metrics.DeathEvents.Last(death => death.IsCreature && death.Species.Value == "rabbit").Cause,
                Is.EqualTo(SpeciesDeathCause.Starvation));
            AssertNoFailureDeposit(preview, profile, before, forfeited: 0);
            yield return null;
            var extinctionObservations = (string)GetProperty(shell, "JourneyResultSummaryText");
            Assert.That(extinctionObservations, Does.Contain("Whole Journey").And.Contain("starvation")
                .And.Contain("Leading loss:").And.Contain("Reproductive Drive:"));
            yield return CapturePermanentAcceptance(root, "fe11-natural-extinction", true);

            yield return OpenSecondWindRestStop(setupRabbitData: 67);
            root = GameObject.Find("GalapagOS Desktop Test Camera");
            profile = root.GetComponent<Helper_ProfileSession>();
            before = profile.Current;
            preview = root.GetComponent<SpeciesSimulationPreview>();
            shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            var choices = (IList)GetProperty(shell, "JourneyRewardItems");
            Execute(GetProperty(choices[2], "ChooseCommand"));
            choices = (IList)GetProperty(shell, "JourneyRewardItems");
            Execute(GetProperty(choices[choices.Count - 1], "ChooseCommand"));
            ChooseSecondWindMapNode(shell, "burrow-study");
            preview.PauseSimulation();
            Assert.That(preview.Progression.Currency, Is.EqualTo(ForestEdgeOpeningFieldData));
            yield return null;
            ExecuteCommand(shell, "EndCommand");
            ExecuteCommand(shell, "ConfirmEndCommand");
            Assert.That(preview.LastRunEndedEarly, Is.True);
            AssertNoFailureDeposit(preview, profile, before, forfeited: ForestEdgeOpeningFieldData);
            yield return null;
            Assert.That(GetProperty(shell, "ResultsTitleText"), Is.EqualTo("Journey ended early"));
            var exitObservations = (string)GetProperty(shell, "JourneyResultSummaryText");
            Assert.That(exitObservations, Does.Contain("The Journey ended before this habitat advanced.")
                .And.Contain("Whole Journey"));
            yield return CapturePermanentAcceptance(root, $"fe11-early-exit-forfeits-{ForestEdgeOpeningFieldData}-fd", true);
        }

        static void AssertNoFailureDeposit(SpeciesSimulationPreview preview, Helper_ProfileSession profile,
            ProfileSessionSnapshot before, int forfeited)
        {
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.PermanentResults.IsSuccess, Is.False);
            Assert.That(preview.PermanentResults.Receipt, Is.Null);
            Assert.That(preview.PermanentResults.FieldDataAmount, Is.EqualTo(forfeited));
            Assert.That(preview.Progression.Currency, Is.Zero);
            profile.Reload();
            Assert.That(profile.Current.ProfileId, Is.EqualTo(before.ProfileId));
            Assert.That(profile.Current.RabbitData, Is.EqualTo(before.RabbitData));
            Assert.That(profile.Current.ResearchData, Is.EqualTo(before.ResearchData));
            Assert.That(profile.Current.CompletedRuns, Is.EqualTo(before.CompletedRuns));
            Assert.That(profile.Current.SettlementReceipts, Is.Empty);
        }

        [UnityTest]
        public IEnumerator TrinketOffersUseIndividualPricesAndResetTheSlot()
        {
            foreach (var (balance, choice, expectedTrinket) in new[]
            {
                (40, 0, "second-wind"),
                (20, 0, "second-wind"),
                (19, 2, (string)null),
                (10, 1, "litter-trinket"),
                (9, 2, (string)null),
            })
            {
                yield return OpenSecondWindRestStop();
                var root = GameObject.Find("GalapagOS Desktop Test Camera");
                var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
                var preview = root.GetComponent<SpeciesSimulationPreview>();
                if (balance > ForestEdgeOpeningFieldData)
                    preview.Progression.AddCurrency(balance - ForestEdgeOpeningFieldData);
                else if (balance < ForestEdgeOpeningFieldData)
                    Assert.That(preview.Progression.TrySpend(ForestEdgeOpeningFieldData - balance), Is.True);
                // Skip the population refresh so this test isolates trinket affordability.
                Assert.That(preview.ClaimJourneyNodeReward(2), Is.True);
                var afterPopulationChoice = preview.Run.PopulationHistory.Last().GetCount(new SpeciesId("rabbit"));
                ExecuteCommand(shell, "CancelJourneyRewardCommand");
                ChooseSecondWindMapNode(shell, "rest-stop");
                Assert.That(preview.Run.PopulationHistory.Last().GetCount(new SpeciesId("rabbit")), Is.EqualTo(afterPopulationChoice));
                var offer = (IList)GetProperty(shell, "JourneyRewardItems");
                Assert.That(GetProperty(offer[0], "CanChoose"), Is.EqualTo(balance >= 20));
                Assert.That(GetProperty(offer[1], "CanChoose"), Is.EqualTo(balance >= 10));
                Assert.That(GetProperty(offer[2], "CanChoose"), Is.True);
                if (balance < 20)
                {
                    Assert.That(GetProperty(offer[0], "Title"), Does.Contain($"NEED {20 - balance} MORE FD"));
                    Assert.That(preview.ResolveJourneyTrinketOffer(buy: true), Is.False);
                }
                if (balance < 10)
                {
                    Assert.That(GetProperty(offer[1], "Title"), Does.Contain($"NEED {10 - balance} MORE FD"));
                    var encounter = preview.OpenJourneyTrinketOffer;
                    Assert.That(preview.ResolveJourneyTrinketOffer(encounter, encounter.TrinketOffers[1]), Is.False);
                }
                if (expectedTrinket == null)
                    yield return CapturePermanentAcceptance(root, $"trinket-shortfall-{balance}-fd", true);

                Execute(GetProperty(offer[choice], "ChooseCommand"));
                var price = expectedTrinket switch { "second-wind" => 20, "litter-trinket" => 10, _ => 0 };
                var afterChoice = balance - price;
                Assert.That(preview.Progression.Currency, Is.EqualTo(afterChoice));
                Assert.That(preview.EquippedJourneyTrinket?.Id, Is.EqualTo(expectedTrinket));
                ChooseSecondWindMapNode(shell, "burrow-study");
                preview.PauseSimulation();
                preview.Progression.AddCurrency(8);
                preview.EndSimulation();
                Assert.That(preview.PermanentResults.IsSuccess, Is.False);
                Assert.That(preview.PermanentResults.FieldDataAmount, Is.EqualTo(afterChoice + 8));
                Assert.That(preview.Progression.Currency, Is.Zero);
                Assert.That(root.GetComponent<Helper_ProfileSession>().Current.SettlementReceipts, Is.Empty);
                preview.PlayNextSimulation(startImmediately: false);
                Assert.That(preview.EquippedJourneyTrinket, Is.Null);
                Assert.That(preview.HasPendingJourneyTrinketOffer, Is.False);
                Assert.That(preview.Progression.Currency, Is.Zero);
            }
        }

        static IEnumerator LaunchForestEdgeProfile(long setupRabbitData)
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            var menu = GameObject.Find("Main Camera");
            var profile = menu.GetComponent<Helper_ProfileSession>();
            profile.SetPlaytimeTracking(false);
            var id = profile.CreateProfile("Forest Edge upgrade validation").ProfileId;
            profile.AddRabbitData(setupRabbitData);
            Assert.That(profile.TryPurchaseRabbitGenomeLicense(id, out var error), Is.True, error);
            foreach (var node in new[] { FieldDataPermanentProgressionDefinition.SprintNodeId, "rabbit.keen-hearing", "rabbit.swift-digging" })
                Assert.That(profile.TryPurchaseRabbitGenomeNode(id, node, out error), Is.True, error);

            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            root.GetComponent<Helper_ProfileSession>().SetPlaytimeTracking(false);
        }

        static IEnumerator OpenSecondWindRestStop(long setupRabbitData = 100, int seed = 10100)
        {
            yield return LaunchForestEdgeProfile(setupRabbitData);
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            OpenDesktopApp(root.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "Simulation");
            typeof(SpeciesSimulationPreview).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(preview, seed);
            GalapagOSVisualAcceptanceTests.ChooseFirstForestEdgeCycle(shell);
            preview.PauseSimulation();
            Assert.That(preview.Run.Seed, Is.EqualTo(seed));
            AdvanceSecondWindJourney(preview, 100);
            Assert.That(preview.GetRewardOptionId(1), Is.EqualTo(SpeciesUpgradeCatalog.FasterMovementId));
            ExecuteCommand(shell, "PurchaseRewardOption2Command");
            preview.PauseSimulation();
            AdvanceSecondWindJourney(preview, 600);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
            Assert.That(preview.Progression.Currency, Is.EqualTo(seed == ForestEdgeSecondWindSeed
                ? ForestEdgeSecondWindOpeningFieldData : ForestEdgeOpeningFieldData));
            ExecuteCommand(shell, "PlayNextSimulationCommand");
            ChooseSecondWindMapNode(shell, "rest-stop");
        }

        static void AdvanceSecondWindJourney(SpeciesSimulationPreview preview, int targetTick)
        {
            while (preview.Run.Tick < targetTick && preview.State != SpeciesPreviewState.Results)
            {
                if (preview.State == SpeciesPreviewState.PhaseDecision)
                {
                    preview.ContinueWithoutUpgrade();
                    preview.PauseSimulation();
                }
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True, $"Tick {preview.Run.Tick}, state {preview.State}");
            }
        }

        static void ChooseSecondWindMapNode(Component shell, string id)
        {
            var nodes = (IList)GetProperty(shell, "JourneyMapNodes");
            var node = nodes.Cast<object>().Single(item => (string)GetProperty(item, "NodeId") == id);
            Assert.That(GetProperty(node, "CanChoose"), Is.EqualTo(true), id);
            Execute(GetProperty(node, "ChooseCommand"));
        }

        [UnityTest]
        public IEnumerator ProfileJourneyRewardsPayOncePersistAndUnlockGeneLab()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            yield return null;

            var menu = GameObject.Find("Main Camera");
            var session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("Journey reward automation").ProfileId;
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("GalapagOSDesktopTest"));
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            // Preserve the explicitly legacy POC economy regression; FD2 UI has its own scene checks.
            desktop.GetType().GetMethod("BindProfileSession").Invoke(desktop, new object[] { session, false });
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            ConfigureShortRewardJourney(preview);
            OpenDesktopApp(desktop, "Gene Lab");
            var windows = (IList)GetProperty(desktop, "OpenDesktopWindows");
            var lab = GetProperty(windows[0], "GenomeLab");
            AssertJourneyBalances(session, 0, 0, 0);
            Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.False);

            StartRewardJourney(desktop, preview);
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            preview.EndSimulation();
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.LastRunEndedEarly, Is.True);
            Assert.That(preview.LastRunRewardsEligible, Is.False);
            Assert.That(preview.Progression.Currency, Is.Zero);
            Assert.That(preview.UsePopulationControl(0), Is.False, "Early end is not a population-control window.");
            AssertJourneyBalances(session, 0, 0, 0);
            yield return null;
            Execute(GetProperty(shell, "CloseWindowCommand"));

            StartRewardJourney(desktop, preview);
            RemovePlayerPopulation(preview);
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
            Assert.That(preview.LastExpeditionFailed, Is.True);
            Assert.That(preview.LastRunRewardsEligible, Is.False);
            Assert.That(preview.Progression.Currency, Is.Zero);
            Assert.That(preview.UsePopulationControl(0), Is.False, "Journey failure is not a population-control window.");
            AssertJourneyBalances(session, 0, 0, 0);
            yield return null;
            Execute(GetProperty(shell, "CloseWindowCommand"));

            var completionIds = new HashSet<string>();
            long earnedRabbitData = 0;
            long earnedResearchData = 0;
            for (var completed = 1; completed <= 3; completed++)
            {
                StartRewardJourney(desktop, preview);
                Assert.That(preview.Run.TargetTicks, Is.EqualTo(12));
                Assert.That(completionIds.Add(preview.RunCompletionId), Is.True,
                    "Each new journey must have a distinct settlement identity.");
                for (var phase = 1; phase <= 12; phase++)
                {
                    Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                    if (phase == 12) break;

                    var latestPhase = preview.Run.PhaseResults[preview.Run.PhaseResults.Count - 1];
                    if (phase < 6)
                    {
                        Assert.That(latestPhase.PhaseIndex, Is.EqualTo(phase));
                        Assert.That(preview.Progression.Currency, Is.Zero,
                            "Field Data stays unavailable until the first six-phase simulation finishes.");
                    }

                    AssertJourneyBalances(session, completed - 1, earnedRabbitData, earnedResearchData);
                    if (phase == 6)
                    {
                        Assert.That(preview.Progression.Currency, Is.GreaterThan(0),
                            "The first simulation releases its banked Field Data at the cycle boundary.");
                        Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
                        Assert.That(preview.ChooseJourneyNode("seedfall"), Is.True);
                        Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
                        Assert.That(preview.ChooseJourneyNode("burrow-study"), Is.True);
                    }
                    else
                    {
                        Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.PhaseDecision));
                        preview.ContinueWithoutUpgrade();
                    }
                    preview.PauseSimulation();
                }

                Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Results));
                Assert.That(preview.UsePopulationControl(0), Is.False, "Terminal success is not a population-control window.");
                Assert.That(preview.LastRunRewardsEligible, Is.True);
                Assert.That(preview.Run.Tick, Is.EqualTo(preview.Run.TargetTicks));
                var receipt = preview.PermanentResults.Receipt;
                Assert.That(receipt, Is.Not.Null, preview.PermanentResults.Error);
                Assert.That(receipt.LeftoverFieldData, Is.EqualTo(preview.Progression.Currency));
                Assert.That(receipt.SpeciesDataDeposit, Is.EqualTo(preview.Progression.Currency / 10));
                Assert.That(receipt.ResearchDataBonus, Is.EqualTo(10));
                earnedRabbitData += receipt.SpeciesDataDeposit;
                earnedResearchData += receipt.ResearchDataBonus;
                AssertJourneyBalances(session, completed, earnedRabbitData, earnedResearchData);
                Assert.That(session.Current.CompletedRunIds, Does.Contain(preview.RunCompletionId));
                session.Reload();
                AssertJourneyBalances(session, completed, earnedRabbitData, earnedResearchData);
                Assert.That(session.RecordSuccessfulJourney(preview.RunCompletionId), Is.False,
                    "Replaying an already-paid completion after reload must not pay again.");
                AssertJourneyBalances(session, completed, earnedRabbitData, earnedResearchData);
                Assert.That(GetProperty(lab, "CompletedRunsText"), Is.EqualTo(completed.ToString()));
                Assert.That(GetProperty(lab, "CanPurchaseLicense"), Is.EqualTo(completed == 3));
                yield return null;
                Execute(GetProperty(shell, "CloseWindowCommand"));
            }

            Execute(GetProperty(lab, "PurchaseLicenseCommand"));
            Execute(GetProperty(lab, "PurchaseNodeCommand"));
            earnedRabbitData -= 2;
            AssertJourneyBalances(session, 3, earnedRabbitData, earnedResearchData);
            var rabbit = new SpeciesId("rabbit");
            Assert.That(session.Current.CreateGenomeSnapshot().GetSpeciesGenome(rabbit)
                .HasActiveNode("fertile-droppings"), Is.True);

            // Recreate the scene components to verify the actual saved profile, not only its in-memory snapshot.
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            yield return null;
            menu = GameObject.Find("Main Camera");
            session = menu.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            AssertJourneyBalances(session, 3, earnedRabbitData, earnedResearchData);
            ExecuteCommand(menu.GetComponent("SaltyGame.VM_MainMenu"), "ContinueCommand");
            yield return WaitForProfileDesktop();

            root = GameObject.Find("GalapagOS Desktop Test Camera");
            session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            preview = root.GetComponent<SpeciesSimulationPreview>();
            desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            ConfigureShortRewardJourney(preview);
            StartRewardJourney(desktop, preview);
            Assert.That(preview.Run.ActiveGenomeSnapshot.GetSpeciesGenome(rabbit)
                .HasActiveNode("fertile-droppings"), Is.True);
            RemovePlayerPopulation(preview);
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            Assert.That(preview.LastExpeditionFailed, Is.True);
            session.Reload();
            AssertJourneyBalances(session, 3, earnedRabbitData, earnedResearchData);
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
            Assert.That(session.Current.CreateGenomeSnapshot().GetSpeciesGenome(rabbit)
                .HasActiveNode("fertile-droppings"), Is.True);
        }

        [UnityTest]
        public IEnumerator PopulationControlsRefreshAndSeedCacheUseTheLiveJourney()
        {
            yield return SceneManager.LoadSceneAsync("GalapagOSDesktopTest");
            yield return null;
            yield return null;
            var root = GameObject.Find("GalapagOS Desktop Test Camera");
            var session = root.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            session.CreateProfile("Population decisions automation");
            var preview = root.GetComponent<SpeciesSimulationPreview>();
            var desktop = root.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var shell = root.GetComponent("SaltyGame.VM_SimulationShell");
            ConfigureShortRewardJourney(preview);
            StartRewardJourney(desktop, preview);
            Assert.That(preview.UsePopulationControl(0), Is.False, "An ordinary pause is not a decision boundary.");
            Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
            preview.Progression.AddCurrency(100);
            ExecuteCommand(shell, "CloseJourneyMapCommand");
            yield return null;
            var simulation = GameObject.Find("GalapagOS Simulation View");
            var content = simulation.GetComponent<NoesisView>().Content;
            var camera = simulation.GetComponent<Camera>();
            var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
            var initialData = preview.Progression.Currency;
            var tick = preview.Run.Tick;
            var initial = SpeciesPopulationSnapshot.Create(preview.Run.Cells, tick);
            foreach (var title in new[] { "+1 RABBIT", "-1 RABBIT", "+1 FOX", "-1 FOX", "+5 PLANTS", "-5 PLANTS" })
            {
                var button = FindGeneControl<Noesis.Button>(content, candidate =>
                    candidate.DataContext?.GetType().GetProperty("Title")?.GetValue(candidate.DataContext) is string text
                    && text.StartsWith(title, System.StringComparison.Ordinal));
                Assert.That(button, Is.Not.Null, "Missing bound control: " + title);
                Assert.That(button.IsEnabled, Is.True, "Disabled control: " + title);
                Assert.That(button.Command, Is.Not.Null);
                button.Command.Execute(button.CommandParameter);
                yield return null;
            }
            Assert.That(preview.Progression.Currency, Is.EqualTo(initialData - 60));
            Assert.That(preview.Run.Tick, Is.EqualTo(tick));
            var current = SpeciesPopulationSnapshot.Create(preview.Run.Cells, tick);
            foreach (var entry in initial.Counts) Assert.That(current.GetCount(entry.Key), Is.EqualTo(entry.Value));
            Assert.That(preview.Run.PopulationInterventions, Has.Count.EqualTo(6));
            // Expose the lower, scrollable controls at 720p as well as 1080p.
            var scroll = FindGeneControl<Noesis.ScrollViewer>(content, viewer => viewer.ScrollableHeight > 100);
            if (scroll != null) scroll.ScrollToVerticalOffset(scroll.ScrollableHeight);
            if (output != null) yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "decisions-01-controls", camera);
            preview.Progression.AddCurrency(2000);
            while (preview.CanUsePopulationControl(5, out _))
            {
                var removePlants = FindGeneControl<Noesis.Button>(content, candidate =>
                    candidate.DataContext?.GetType().GetProperty("Title")?.GetValue(candidate.DataContext) is string text
                    && text.StartsWith("-5 PLANTS", System.StringComparison.Ordinal));
                Assert.That(removePlants, Is.Not.Null);
                Assert.That(removePlants.IsEnabled, Is.True);
                removePlants.Command.Execute(removePlants.CommandParameter);
                yield return null;
            }
            var remainingPlants = SpeciesPopulationSnapshot.Create(preview.Run.Cells, tick).Plants;
            Assert.That(remainingPlants, Is.LessThan(5));
            yield return null;
            Assert.That(GetProperty(shell, "FoodPressureText").ToString(), Does.Contain("FOOD DECLINING"));
            if (output != null) yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "decisions-01b-food-declining", camera);
            // Restore this feature fixture so the route assertions stay independent of balance.
            var missingPlants = initial.Plants - remainingPlants;
            while (missingPlants >= 5)
            {
                Assert.That(preview.UsePopulationControl(4), Is.True);
                missingPlants -= 5;
            }
            preview.Progression.TrySpend(preview.Progression.Currency);
            Assert.That(preview.UsePopulationControl(0), Is.False);
            Assert.That(preview.Progression.Currency, Is.Zero);
            preview.ContinueWithoutUpgrade();
            preview.PauseSimulation();
            if (output != null) yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "decisions-02-food-ledger", camera);
            while (preview.Run.PhaseIndex <= 6 && preview.State != SpeciesPreviewState.JourneyDecision)
            {
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                if (preview.State == SpeciesPreviewState.PhaseDecision)
                {
                    preview.ContinueWithoutUpgrade();
                    preview.PauseSimulation();
                }
            }
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.JourneyDecision));
            Assert.That(preview.IsPopulationControlWindowOpen, Is.True,
                "The first cycle result remains an uncommitted decision boundary.");
            preview.Progression.AddCurrency(100);
            var settledPhase = preview.Run.PhaseResults[preview.Run.PhaseResults.Count - 1];
            var settledTick = preview.Run.Tick;
            var settledIncomeMessage = preview.PhaseRewardMessage;
            var settledRabbits = settledPhase.ClosingPopulation.GetCount(new SpeciesId("rabbit"));
            var settledPlants = settledPhase.ClosingPopulation.GetCount(SpeciesIds.Plant);
            var resultPlants = SpeciesPopulationSnapshot.Create(preview.Run.Cells, settledTick).Plants;
            Assert.That(settledPhase.PhaseIndex, Is.EqualTo(6));
            yield return null;
            Assert.That(GetProperty(shell, "RabbitPurchaseVisibility").ToString(), Is.EqualTo("Visible"));
            Assert.That(preview.Progression.TrySpend(preview.Progression.Currency), Is.True);
            Assert.That(preview.UsePopulationControl(4), Is.False, "A cycle result still requires Field Data.");
            preview.Progression.AddCurrency(100);
            var resultBalance = preview.Progression.Currency;
            yield return null;
            var cyclePlantControl = ((IList)GetProperty(shell, "PopulationControlItems")).Cast<object>().Single(item =>
                ((string)GetProperty(item, "Title")).StartsWith("+5 PLANTS", System.StringComparison.Ordinal));
            Assert.That(GetProperty(cyclePlantControl, "CanChoose"), Is.EqualTo(true));
            Execute(GetProperty(cyclePlantControl, "ChooseCommand"));
            yield return null;
            Assert.That(preview.Run.Tick, Is.EqualTo(settledTick));
            Assert.That(SpeciesPopulationSnapshot.Create(preview.Run.Cells, settledTick).Plants, Is.EqualTo(resultPlants + 5));
            Assert.That(preview.Progression.Currency, Is.EqualTo(resultBalance - SpeciesSimulationPreview.RabbitCost));
            Assert.That(preview.PhaseRewardMessage, Is.EqualTo(settledIncomeMessage),
                "The income summary remains the amount settled before the control action.");
            Assert.That(preview.Run.PhaseResults[preview.Run.PhaseResults.Count - 1].ClosingPopulation.GetCount(new SpeciesId("rabbit")),
                Is.EqualTo(settledRabbits));
            Assert.That(preview.Run.PhaseResults[preview.Run.PhaseResults.Count - 1].ClosingPopulation.GetCount(SpeciesIds.Plant),
                Is.EqualTo(settledPlants));
            if (output != null) yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "decisions-05-cycle-controls", camera);

            Assert.That(preview.ChooseJourneyNode("rest-stop"), Is.True);
            Assert.That(preview.IsPopulationControlWindowOpen, Is.False,
                "Population controls close while the encounter choice is pending.");
            var pendingBalance = preview.Progression.Currency;
            Assert.That(preview.UsePopulationControl(4), Is.False);
            Assert.That(preview.Progression.Currency, Is.EqualTo(pendingBalance));
            Assert.That(preview.JourneyRewardOptionCount, Is.EqualTo(4));
            yield return null;
            if (output != null) yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "decisions-03-refresh", camera);
            var beforeCancel = preview.Run.Cells;
            preview.CancelJourneyNodeReward();
            Assert.That(preview.Run.Cells, Is.SameAs(beforeCancel));
            Assert.That(preview.ChooseJourneyNode("rest-stop"), Is.True);
            var beforeRefresh = SpeciesPopulationSnapshot.Create(preview.Run.Cells, preview.Run.Tick).GetCount(new SpeciesId("rabbit"));
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            Assert.That(preview.IsPopulationControlWindowOpen, Is.False,
                "The pending Trinket offer still owns the decision window.");
            Assert.That(preview.ResolveJourneyTrinketOffer(buy: false), Is.True);
            Assert.That(preview.IsPopulationControlWindowOpen, Is.True,
                "Paid controls reopen after resolving the Trinket offer and before travel.");
            var postRefreshPlants = SpeciesPopulationSnapshot.Create(preview.Run.Cells, preview.Run.Tick).Plants;
            Assert.That(preview.UsePopulationControl(4), Is.True);
            Assert.That(SpeciesPopulationSnapshot.Create(preview.Run.Cells, preview.Run.Tick).Plants,
                Is.EqualTo(postRefreshPlants + 5));
            Assert.That(SpeciesPopulationSnapshot.Create(preview.Run.Cells, preview.Run.Tick).GetCount(new SpeciesId("rabbit")),
                Is.EqualTo(System.Math.Min(preview.Run.PopulationPoolCapacity, beforeRefresh + 10)));
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.False, "A refresh can be claimed only once.");
            Assert.That(preview.ChooseJourneyNode("seed-cache"), Is.False, "The other branch is no longer available.");
            Assert.That(preview.ChooseJourneyNode("burrow-study"), Is.True);
            Assert.That(preview.Run.PhaseIndex, Is.EqualTo(7));
            Assert.That(preview.IsPopulationControlWindowOpen, Is.False,
                "Continuing the next simulation commits the cycle result boundary.");
            Assert.That(preview.UsePopulationControl(4), Is.False);
            preview.EndSimulation();
            OpenDesktopApp(desktop, "Simulation");
            ConfigureShortRewardJourney(preview);
            StartRewardJourney(desktop, preview);
            while (preview.State != SpeciesPreviewState.JourneyDecision)
            {
                Assert.That(preview.AdvanceOneTickWhilePaused(), Is.True);
                if (preview.State == SpeciesPreviewState.PhaseDecision)
                {
                    preview.ContinueWithoutUpgrade();
                    preview.PauseSimulation();
                }
            }
            var eventNode = preview.JourneyMap.GetNode("seed-cache");
            var expected = eventNode.CreatePopulationEncounter().EventAmount(preview.Run.Seed);
            Assert.That(preview.ChooseJourneyNode("seed-cache"), Is.True);
            var label = preview.GetJourneyRewardOptionDisplayName(0);
            Assert.That(label, Does.Contain("50%: +10").And.Contain("50%: -5"));
            preview.CancelJourneyNodeReward();
            Assert.That(preview.ChooseJourneyNode("seed-cache"), Is.True);
            Assert.That(preview.GetJourneyRewardOptionDisplayName(0), Is.EqualTo(label));
            yield return null;
            if (output != null) yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "decisions-04-event", camera);
            var plants = SpeciesPopulationSnapshot.Create(preview.Run.Cells, preview.Run.Tick).Plants;
            var balance = preview.Progression.Currency;
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            Assert.That(SpeciesPopulationSnapshot.Create(preview.Run.Cells, preview.Run.Tick).Plants, Is.EqualTo(plants + expected));
            Assert.That(preview.Progression.Currency, Is.EqualTo(balance));
            Assert.That(preview.Run.PopulationInterventions[0].Source, Is.EqualTo("journey:seed-cache"));
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.False);
            Assert.That(preview.ChooseJourneyNode(eventNode.NextNodes[0].NodeId), Is.True);
            Assert.That(preview.Run.PhaseIndex, Is.EqualTo(7));
        }

        static IEnumerator WaitForProfileDesktop()
        {
            var deadline = Time.realtimeSinceStartup + 5f;
            while (SceneManager.GetActiveScene().name != "GalapagOSDesktopTest"
                && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("GalapagOSDesktopTest"));
            yield return null;
            yield return null;
        }

        static void ConfigureShortRewardJourney(SpeciesSimulationPreview preview)
        {
            GalapagOSVisualAcceptanceTests.UseRectangularScenarioFixture(preview);
            // Keep the production route and events; use short phases and no predators to isolate reward wiring from balance.
            Assert.That(preview.TryApplyContinuousPhases(true, "1", out var reason), Is.True, reason);
            Assert.That(preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                "8", "8", "10100", "64", "0", "12", "0.1", "0", "0", "0",
                false, "20", "4", "0", out reason), Is.True, reason);
        }

        static void StartRewardJourney(Component desktop, SpeciesSimulationPreview preview)
        {
            OpenDesktopApp(desktop, "Simulation");
            Assert.That(preview.JourneyActive, Is.True);
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(preview.ChooseJourneyNode("forest-edge-start"), Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero, "The opening upgrade is offered with no Field Data.");
            Assert.That(preview.ClaimJourneyNodeReward(0), Is.True);
            Assert.That(preview.Progression.Currency, Is.Zero, "The opening upgrade stays free.");
            Assert.That(preview.ChooseJourneyNode("first-cycle"), Is.True);
            preview.PauseSimulation();
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Paused));
        }

        static void RemovePlayerPopulation(SpeciesSimulationPreview preview)
        {
            var cells = preview.Run.Cells;
            var removed = 0;
            for (var y = 0; y < cells.Height; y++)
            {
                for (var x = 0; x < cells.Width; x++)
                {
                    var cell = cells.GetCell(x, y);
                    if (!cell.IsCreature || cell.SpeciesId != preview.Run.PlayerSpeciesId) continue;
                    cells.SetCell(x, y, cell.WithoutEntity());
                    removed++;
                }
            }
            Assert.That(removed, Is.GreaterThan(0), "The extinction fixture must remove a living player population.");
        }

        static void AssertJourneyBalances(Helper_ProfileSession session, int completed, long rabbitData, long researchData)
        {
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(completed));
            Assert.That(session.Current.CompletedRunIds.Count, Is.EqualTo(completed));
            Assert.That(session.Current.RabbitData, Is.EqualTo(rabbitData));
            Assert.That(session.Current.ResearchData, Is.EqualTo(researchData));
            Assert.That(session.Current.GeneLabUnlocked, Is.EqualTo(completed >= 3));
        }

        static void OpenDesktopApp(Component desktop, string appName)
        {
            var command = GetProperty(desktop, "OpenDesktopIconCommand");
            command.GetType().GetMethod("Execute")?.Invoke(command, new object[] { appName });
        }

        static void ExecuteCommand(object target, string propertyName)
        {
            var command = GetProperty(target, propertyName);
            command.GetType().GetMethod("Execute")?.Invoke(command, new object[] { null });
        }

        static IEnumerator LoadLab()
        {
            yield return SceneManager.LoadSceneAsync(LabScene);
            yield return null;
            yield return null;
        }

        static GameObject FindRoot()
        {
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            return roots.Length == 0 ? null : roots[0];
        }

        static Component FindViewModel()
        {
            var root = FindRoot();
            return root == null ? null : root.GetComponent(ViewModelType);
        }

        static object GetProperty(object target, string propertyName)
        {
            var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            Assert.That(property, Is.Not.Null, $"Expected property '{propertyName}'.");
            var value = property.GetValue(target);
            Assert.That(value, Is.Not.Null, $"Expected non-null property '{propertyName}'.");
            return value;
        }

        static string GetVisibility(Component viewModel, string propertyName)
        {
            return GetProperty(viewModel, propertyName).ToString();
        }

        static bool CanExecute(object command)
        {
            return (bool)command.GetType().GetMethod("CanExecute")?.Invoke(command, new object[] { null });
        }

        static void Execute(object command)
        {
            Assert.That(CanExecute(command), Is.True);
            command.GetType().GetMethod("Execute")?.Invoke(command, new object[] { null });
        }

    }
}
