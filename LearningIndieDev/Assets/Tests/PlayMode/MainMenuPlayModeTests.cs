using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SaltyGame.PlayModeTests
{
    [Category("UI")]
    public sealed class MainMenuPlayModeTests
    {
        const string MainMenuScene = "MainMenu";
        const string DesktopScene = "GalapagOSDesktopTest";
        const string ViewModelType = "SaltyGame.VM_MainMenu";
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
        public IEnumerator ContinueIsDisabledWithoutAProfile()
        {
            ClearProfiles();
            yield return LoadMainMenu();

            var viewModel = FindViewModel();
            Assert.That(viewModel, Is.Not.Null, "MainMenu.unity must contain VM_MainMenu.");
            Assert.That(GetBool(viewModel, "ContinueEnabled"), Is.False);

            var continueCommand = GetCommand(viewModel, "ContinueCommand");
            Assert.That(CanExecute(continueCommand), Is.False);
            Execute(continueCommand);
            yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(MainMenuScene));
        }

        [UnityTest]
        public IEnumerator ProfileCreationEnablesContinueAndLoadsDesktop()
        {
            ClearProfiles();
            yield return LoadMainMenu();

            var viewModel = FindViewModel();
            SetProperty(viewModel, "ProfileNameInput", "Darwin Station");
            ExecuteCommand(viewModel, "OpenProfileSelectionCommand");
            ExecuteCommand(viewModel, "CreateInitialProfileCommand");

            Assert.That(GetBool(viewModel, "ContinueEnabled"), Is.True);
            Assert.That(GetString(viewModel, "CurrentProfileName"), Is.EqualTo("Darwin Station"));
            var menuProfile = GameObject.Find("Main Camera")?.GetComponent<Helper_ProfileSession>();
            Assert.That(menuProfile, Is.Not.Null);
            var profileId = menuProfile.Current.ProfileId;
            menuProfile.AddRabbitData(30);
            Assert.That(menuProfile.TryPurchaseRabbitGenomeLicense(profileId, out var purchaseError), Is.True, purchaseError);
            Assert.That(menuProfile.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out purchaseError), Is.True, purchaseError);
            Assert.That(menuProfile.TrySetGenomeConfiguration(
                new SpeciesId("rabbit"),
                new[] { "rabbit.guarded-burrow" },
                new[] { "rabbit.guarded-burrow" },
                out var validationMessage), Is.True, validationMessage);

            ExecuteCommand(viewModel, "ContinueCommand");
            var transitionDeadline = Time.realtimeSinceStartup + 3f;
            while (SceneManager.GetActiveScene().name != DesktopScene
                && Time.realtimeSinceStartup < transitionDeadline)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(DesktopScene));
            var desktopRoot = GameObject.Find("GalapagOS Desktop Test Camera");
            Assert.That(desktopRoot?.GetComponent<AudioListener>(), Is.Not.Null);
            Assert.That(Object.FindObjectsByType<AudioListener>().Count(listener => listener.enabled),
                Is.EqualTo(1));
            var desktopProfile = desktopRoot?.GetComponent<Helper_ProfileSession>();
            var preview = Object.FindAnyObjectByType<SpeciesSimulationPreview>();
            Assert.That(desktopProfile?.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(preview, Is.Not.Null);
            Assert.That(preview.BaseSeed, Is.EqualTo(10100));
            Assert.That(preview.SelectedScenario?.name, Is.EqualTo("ForestEdge"));
            Assert.That(preview.PlayerSpecies, Is.EqualTo(new SpeciesId("rabbit")));
            Assert.That(preview.State, Is.EqualTo(SpeciesPreviewState.Ready));
            Assert.That(preview.Run.Status, Is.EqualTo(SimulationRunStatus.Ready));
            Assert.That(preview.Run.Tick, Is.Zero);
            Assert.That(preview.ActiveGenomeSnapshot.TryGetSpeciesGenome(
                new SpeciesId("rabbit"), out var genome), Is.True);
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(new[] { "rabbit.guarded-burrow" }));
            Assert.That(desktopProfile.TrySetGenomeConfiguration(
                new SpeciesId("rabbit"),
                new[] { "rabbit.guarded-burrow" },
                System.Array.Empty<string>(),
                out var updatedProfileMessage), Is.True, updatedProfileMessage);
            Assert.That(preview.ActiveGenomeSnapshot.TryGetSpeciesGenome(
                new SpeciesId("rabbit"), out var frozenGenome), Is.True);
            Assert.That(frozenGenome.ActiveNodeIds, Is.EqualTo(new[] { "rabbit.guarded-burrow" }));
            var desktopViewModel = desktopRoot.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
            var openSimulation = GetCommand(desktopViewModel, "OpenDesktopIconCommand");
            openSimulation.GetType().GetMethod("Execute")?.Invoke(
                openSimulation, new object[] { "Simulation" });
            GalapagOSVisualAcceptanceTests.ChooseFirstForestEdgeCycle(desktopRoot.GetComponent("SaltyGame.VM_SimulationShell"));
            var tickDeadline = Time.realtimeSinceStartup + 3f;
            while (preview.Run.Tick < 2 && Time.realtimeSinceStartup < tickDeadline)
            {
                yield return null;
            }

            desktopProfile.Flush();
            Assert.That(desktopProfile.Current.SimulationTicks, Is.GreaterThan(0));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator LastLoadedProfileSurvivesMainMenuReload()
        {
            ClearProfiles();
            yield return LoadMainMenu();

            var firstViewModel = FindViewModel();
            SetProperty(firstViewModel, "ProfileNameInput", "Returning Researcher");
            ExecuteCommand(firstViewModel, "OpenProfileSelectionCommand");
            ExecuteCommand(firstViewModel, "CreateInitialProfileCommand");

            yield return LoadMainMenu();
            var reloadedViewModel = FindViewModel();
            Assert.That(GetString(reloadedViewModel, "CurrentProfileName"), Is.EqualTo("Returning Researcher"));
            Assert.That(GetBool(reloadedViewModel, "ContinueEnabled"), Is.True);
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator ActiveProfilePlaytimeSurvivesMainMenuReload()
        {
            ClearProfiles();
            yield return LoadMainMenu();

            var viewModel = FindViewModel();
            SetProperty(viewModel, "ProfileNameInput", "Timed Researcher");
            ExecuteCommand(viewModel, "OpenProfileSelectionCommand");
            ExecuteCommand(viewModel, "CreateInitialProfileCommand");
            var profile = GameObject.Find("Main Camera")?.GetComponent<Helper_ProfileSession>();
            Assert.That(profile, Is.Not.Null);

            yield return new WaitForSecondsRealtime(0.05f);
            profile.Flush();
            var savedMilliseconds = profile.Current.PlayTimeMilliseconds;
            Assert.That(savedMilliseconds, Is.GreaterThan(0));

            yield return LoadMainMenu();
            var reloaded = GameObject.Find("Main Camera")?.GetComponent<Helper_ProfileSession>();
            Assert.That(reloaded?.Current.PlayTimeMilliseconds, Is.GreaterThanOrEqualTo(savedMilliseconds));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator SimulationLaunchWithoutItsProfileReturnsToProfileSelection()
        {
            ClearProfiles();
            yield return LoadMainMenu();

            var transition = GameObject.Find("Main Camera")?.GetComponent<Helper_SceneTransition>();
            Assert.That(transition, Is.Not.Null);
            LogAssert.Expect(LogType.Error,
                "The selected profile could not be loaded for Simulation launch.");
            Assert.That(transition.LoadSimulation(new SimulationLaunchRequest(
                "missing-profile", "ForestEdge", "rabbit", 10100)), Is.True);

            var deadline = Time.realtimeSinceStartup + 3f;
            Component recoveredViewModel = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (SceneManager.GetActiveScene().name == MainMenuScene)
                {
                    recoveredViewModel = FindViewModel();
                    if (recoveredViewModel != null
                        && GetVisibility(recoveredViewModel, "ProfileSelectionVisibility") == "Visible")
                    {
                        break;
                    }
                }
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(MainMenuScene));
            Assert.That(recoveredViewModel, Is.Not.Null);
            Assert.That(GetVisibility(recoveredViewModel, "ProfileSelectionVisibility"), Is.EqualTo("Visible"));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator PartialSaveRecoveryIsVisibleWithAUsableProfile()
        {
            ClearProfiles();
            PlayerPrefs.SetString(Helper_ProfileSession.StoreKey,
                "{\"version\":1,\"profiles\":[{\"id\":\"valid\",\"name\":\"Kept\"},"
                + "{\"id\":\"invalid\",\"currency\":-1}],\"lastLoadedProfileId\":\"valid\"}");
            PlayerPrefs.Save();
            yield return LoadMainMenu();

            var viewModel = FindViewModel();
            Assert.That(GetString(viewModel, "CurrentProfileName"),
                Is.EqualTo("PROFILE SAVE NEEDS RECOVERY"));
            Assert.That(GetBool(viewModel, "ContinueEnabled"), Is.True);
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator VersionTwoProfilesMigrateCurrencyAndPreserveProgressionOnce()
        {
            ClearProfiles();
            PlayerPrefs.DeleteKey(Helper_ProfileSession.RecoveryStoreKey);
            PlayerPrefs.SetString(Helper_ProfileSession.StoreKey,
                "{\"version\":2,\"profiles\":[{\"id\":\"legacy\",\"name\":\"Legacy Researcher\","
                + "\"genomeProfiles\":[{\"speciesId\":\"rabbit\",\"unlockedNodeIds\":[\"rabbit.guard\"],"
                + "\"activeNodeIds\":[\"rabbit.guard\"]}],\"currency\":73,\"simulationTicks\":42,"
                + "\"playTimeMilliseconds\":1234,\"unlockedSpeciesIds\":[\"rabbit\",\"fox\"],"
                + "\"unlockedGenomeSpeciesIds\":[\"rabbit\"],\"unlockedFeatureIds\":[\"gene-lab\"]}],"
                + "\"lastLoadedProfileId\":\"legacy\"}");
            PlayerPrefs.Save();
            yield return LoadMainMenu();

            var session = GameObject.Find("Main Camera")?.GetComponent<Helper_ProfileSession>();
            Assert.That(session, Is.Not.Null);
            Assert.That(session.Current.ProfileId, Is.EqualTo("legacy"));
            Assert.That(session.Current.ResearchData, Is.EqualTo(73));
            Assert.That(session.Current.Currency, Is.EqualTo(73));
            Assert.That(session.Current.SpeciesDataWallets, Is.Empty);
            Assert.That(session.Current.SimulationTicks, Is.EqualTo(42));
            Assert.That(session.Current.PlayTimeMilliseconds, Is.EqualTo(1234));
            CollectionAssert.AreEqual(
                new[] { new SpeciesId("rabbit"), new SpeciesId("fox") },
                session.Current.UnlockedSpeciesIds);
            CollectionAssert.AreEqual(new[] { new SpeciesId("rabbit") },
                session.Current.UnlockedGenomeSpeciesIds);
            CollectionAssert.AreEqual(new[] { "gene-lab" }, session.Current.UnlockedFeatureIds);
            Assert.That(session.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out var genome), Is.True);
            CollectionAssert.AreEqual(new[] { "rabbit.guard" }, genome.UnlockedNodeIds);
            CollectionAssert.AreEqual(new[] { "rabbit.guard" }, genome.ActiveNodeIds);

            var migratedStore = PlayerPrefs.GetString(Helper_ProfileSession.StoreKey);
            StringAssert.Contains("\"version\":10", migratedStore);
            StringAssert.Contains("\"researchData\":73", migratedStore);
            StringAssert.Contains("\"currency\":73",
                PlayerPrefs.GetString(Helper_ProfileSession.RecoveryStoreKey));
            session.Reload();
            Assert.That(session.Current.ResearchData, Is.EqualTo(73));
            Assert.That(session.Current.SpeciesDataWallets, Is.Empty);

            var freshProfile = session.CreateProfile("Fresh Researcher");
            Assert.That(freshProfile.ResearchData, Is.Zero);
            Assert.That(freshProfile.SpeciesDataWallets, Is.Empty);
            Assert.That(freshProfile.UnlockedGenomeSpeciesIds, Is.Empty);
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator VersionThreeSpeciesWalletsSurviveProfileCopiesAndReloads()
        {
            ClearProfiles();
            PlayerPrefs.SetString(Helper_ProfileSession.StoreKey,
                "{\"version\":3,\"profiles\":[{\"id\":\"wallets\",\"name\":\"Wallets\","
                + "\"researchData\":42,\"speciesDataWallets\":[{\"speciesId\":\"rabbit\",\"balance\":19},"
                + "{\"speciesId\":\"fox\",\"balance\":0}]}],\"lastLoadedProfileId\":\"wallets\"}");
            PlayerPrefs.Save();
            yield return LoadMainMenu();

            var session = GameObject.Find("Main Camera")?.GetComponent<Helper_ProfileSession>();
            Assert.That(session, Is.Not.Null);
            Assert.That(session.Current.ResearchData, Is.EqualTo(42));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("rabbit")], Is.EqualTo(19));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.Zero);

            session.UnlockFeature("snapshot-copy-check");
            session.Reload();
            Assert.That(session.Current.ResearchData, Is.EqualTo(42));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("rabbit")], Is.EqualTo(19));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.Zero);
            StringAssert.Contains("\"speciesId\":\"rabbit\",\"balance\":19",
                PlayerPrefs.GetString(Helper_ProfileSession.StoreKey));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator FieldDataSettlementSurvivesSceneReloadWithoutPayingTheJourneyAgain()
        {
            ClearProfiles();
            yield return LoadMainMenu();
            var session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("FD2 settlement").ProfileId;
            session.AddRabbitData(7);
            session.AddResearchData(40);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out var purchaseError), Is.True, purchaseError);
            Assert.That(session.TrySettleFieldDataJourney(profileId, "scene-reload", FieldDataJourneyFlowState.Succeeded,
                new SpeciesId("rabbit"), 100, 1, out _, out var error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(18));
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));

            yield return LoadMainMenu();
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.SettlementReceipts.Count, Is.EqualTo(1));
            Assert.That(session.TrySettleFieldDataJourney(profileId, "scene-reload", FieldDataJourneyFlowState.Succeeded,
                new SpeciesId("rabbit"), 9999, 3, out var prior, out error), Is.True, error);
            Assert.That(prior.LeftoverFieldData, Is.EqualTo(100));
            Assert.That(prior.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.RabbitData, Is.EqualTo(18));
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(1));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator ConversionResearchSurvivesSceneReloadAndOnlyBoostsFutureSettlements()
        {
            ClearProfiles();
            yield return LoadMainMenu();
            var session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("Conversion research").ProfileId;
            session.AddResearchData(60);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out var error), Is.True, error);
            Assert.That(session.TrySettleFieldDataJourney(profileId, "level-one", FieldDataJourneyFlowState.Succeeded,
                new SpeciesId("rabbit"), 100, out _, out error), Is.True, error);
            yield return LoadMainMenu();
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.RabbitData, Is.EqualTo(11));
            Assert.That(session.Current.ResearchData, Is.EqualTo(60));
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out _), Is.False);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 1, out error), Is.True, error);
            Assert.That(session.TrySettleFieldDataJourney(profileId, "level-two", FieldDataJourneyFlowState.Succeeded,
                new SpeciesId("rabbit"), 100, out _, out error), Is.True, error);
            yield return LoadMainMenu();
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(2));
            Assert.That(session.Current.RabbitData, Is.EqualTo(23));
            Assert.That(session.Current.ResearchData, Is.EqualTo(50));
            Assert.That(session.Current.SettlementReceipts[0].ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.SettlementReceipts[0].SpeciesDataDeposit, Is.EqualTo(11));
            Assert.That(session.Current.SettlementReceipts[1].SpeciesDataDeposit, Is.EqualTo(12));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator RabbitGenomeLicenseSurvivesSceneReloadWithoutAnotherChargeOrNodeEffects()
        {
            ClearProfiles();
            yield return LoadMainMenu();
            var session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("Rabbit license").ProfileId;
            session.AddRabbitData(10);
            session.AddResearchData(37);
            Assert.That(session.Current.CompletedRuns, Is.Zero);
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out var error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.EqualTo(37));
            Assert.That(session.Current.GenomeProfiles, Is.Empty);
            yield return LoadMainMenu();
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Does.Contain(new SpeciesId("rabbit")));
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.False);
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.EqualTo(37));
            Assert.That(session.Current.GenomeProfiles, Is.Empty);
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator PermanentRabbitNodesSurviveSceneReloadWithTheirPriceCapacityAndCatalogEffects()
        {
            ClearProfiles();
            yield return LoadMainMenu();
            var session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("Permanent Rabbit nodes").ProfileId;
            session.AddRabbitData(120);
            session.AddResearchData(37);
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out var error), Is.True, error);
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.swift-digging", out _), Is.False,
                "Long Stride requires Heightened Senses.");
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.safe-foraging", out _), Is.False,
                "Efficient Digestion requires Tough Hide.");
            var active = new[] { FieldDataPermanentProgressionDefinition.SprintNodeId,
                "rabbit.guarded-burrow", "rabbit.keen-hearing", "rabbit.swift-digging", "rabbit.safe-foraging" };
            foreach (var id in active)
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(30));
            yield return LoadMainMenu();
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.TryGetGenomeProfile(new SpeciesId("rabbit"), out var genome), Is.True);
            Assert.That(genome.UnlockedNodeIds, Is.EqualTo(active));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(active));
            Assert.That(genome.Allocations, Is.Empty);
            var frozen = FieldDataPermanentProgressionDefinition.CreateStarter().FreezeOwnedLoadout(genome);
            var natural = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];
            var effective = frozen.GetSpeciesGenome(new SpeciesId("rabbit")).ApplyToNaturalRules(natural);
            Assert.That(effective.BlockAmount, Is.EqualTo(natural.BlockAmount));
            Assert.That(effective.Awareness.VisionRange, Is.EqualTo(natural.Awareness.VisionRange));
            Assert.That(effective.MovementSpeed, Is.EqualTo(natural.MovementSpeed));
            Assert.That(effective.DigestionEnergyBonus, Is.EqualTo(natural.DigestionEnergyBonus));
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, active[0], out _), Is.False);
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.escape-instinct", out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.EqualTo(37));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator PermanentRabbitResetAndReplacementSurviveSceneReloadWithoutRefundOrDuplicateFee()
        {
            ClearProfiles();
            yield return LoadMainMenu();
            var session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            var profileId = session.CreateProfile("Permanent replacement").ProfileId;
            session.AddRabbitData(130);
            session.AddResearchData(60);
            var rabbit = new SpeciesId("rabbit");
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out var error), Is.True, error);
            foreach (var id in new[] { FieldDataPermanentProgressionDefinition.SprintNodeId,
                         "rabbit.guarded-burrow", "rabbit.keen-hearing", "rabbit.swift-digging", "rabbit.safe-foraging" })
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out error), Is.True, error);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out error), Is.True, error);
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));
            Assert.That(session.Current.RabbitData, Is.EqualTo(40));
            yield return LoadMainMenu();
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 1, out _), Is.False);
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.escape-instinct", out error), Is.True, error);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 1, out error), Is.True, error);
            var selected = new[] { FieldDataPermanentProgressionDefinition.SprintNodeId, "rabbit.guarded-burrow",
                "rabbit.keen-hearing", "rabbit.swift-digging", "rabbit.safe-foraging", "rabbit.escape-instinct" };
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 2, selected, out error), Is.True, error);
            Assert.That(session.Current.ResearchData, Is.EqualTo(20));
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            yield return LoadMainMenu();
            session = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(6));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(selected));
            Assert.That(genome.ResetGeneration, Is.EqualTo(2));
            var frozen = FieldDataPermanentProgressionDefinition.CreateStarter().FreezeOwnedLoadout(genome);
            Assert.That(frozen.GetPopulationPoolCapacity(rabbit), Is.EqualTo(50));
            Assert.That(frozen.GetSpeciesGenome(rabbit).PopulationReservesRank, Is.Zero);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 2, selected, out error), Is.True, error);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 2, new[] { selected[0] }, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 1, out _), Is.False);
            Assert.That(session.Current.ResearchData, Is.EqualTo(20));
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            ClearProfiles();
        }

        [UnityTest]
        public IEnumerator RabbitJourneyCanLaunchWithoutAPathLicense() => LaunchRabbitJourney();

        [UnityTest]
        public IEnumerator RectangularMapLaunchesFromMainMenu() =>
            LaunchRabbitJourney(MapTopologyDefinition.FixedShape.AuthoredLayout);

        [UnityTest]
        public IEnumerator DetachedIslandLaunchesFromMainMenuWithBoundedShorelines() =>
            LaunchRabbitJourney(MapTopologyDefinition.FixedShape.IrregularLand);

        [UnityTest]
        public IEnumerator ProceduralRiverLaunchesFromMainMenuAcrossWrappedEdges() =>
            LaunchRabbitJourney(waterPreset: WaterMapPreset.River);

        [UnityTest]
        public IEnumerator ProceduralIslandLaunchesFromMainMenuWithBoundedCoast() =>
            LaunchRabbitJourney(waterPreset: WaterMapPreset.Island);

        [UnityTest]
        public IEnumerator PlannerWaterSurvivesProfileJourneyLaunch()
        {
            ClearProfiles();
            try
            {
                yield return LoadMainMenu();
                var menu = FindViewModel();
                SetProperty(menu, "ProfileNameInput", "Water preview proof");
                ExecuteCommand(menu, "OpenProfileSelectionCommand");
                ExecuteCommand(menu, "CreateInitialProfileCommand");
                var profileId = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>().Current.ProfileId;
                ExecuteCommand(menu, "ContinueCommand");
                var deadline = Time.realtimeSinceStartup + 5f;
                while (SceneManager.GetActiveScene().name != DesktopScene && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(DesktopScene));
                var desktop = GameObject.Find("GalapagOS Desktop Test Camera");
                var session = desktop.GetComponent<Helper_ProfileSession>();
                session.SetPlaytimeTracking(false);
                Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
                var planner = desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop");
                SendPlannerCommand(planner, "OpenDesktopIconCommand", "Expedition Planner / Launchpad");
                ExecuteCommand(planner, "ContinuePlannerCommand");
                ExecuteCommand(planner, "ContinuePlannerCommand");
                SendPlannerCommand(planner, "SelectPlannerWaterCommand", "River");
                SetProperty(planner, "PlannerSeedText", "10115");
                ExecuteCommand(planner, "LaunchPlannerCommand");
                GalapagOSVisualAcceptanceTests.ChooseFirstForestEdgeCycle(desktop.GetComponent("SaltyGame.VM_SimulationShell"));
                var preview = desktop.GetComponent<SpeciesSimulationPreview>();
                preview.PauseSimulation();
                Assert.That(preview.Run.Seed, Is.EqualTo(10115));
                Assert.That(preview.Run.Cells.WrapEdges, Is.True);
                var data = preview.SelectedScenario.CreateRuntimeData().WithLaunchWater(
                    new ProceduralWaterSettings(WaterMapPreset.River));
                var expected = ProceduralWaterGenerator.Generate(data.Topology, data.ProceduralWater, 10115);
                foreach (var p in data.Topology.PlayableCoordinates)
                {
                    var actual = preview.Run.Cells.GetCell(p.x, p.y).TerrainId;
                    var kind = expected.GetCell(p.x, p.y);
                    if (kind == WaterMapCell.Water) Assert.That(actual, Is.EqualTo(TerrainIds.Water));
                    else if (kind == WaterMapCell.Shore) Assert.That(actual, Is.EqualTo(TerrainIds.Shore));
                    else Assert.That(actual, Is.Not.EqualTo(TerrainIds.Water).And.Not.EqualTo(TerrainIds.Shore));
                }
                var output = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
                if (output != null)
                    yield return GalapagOSVisualAcceptanceTests.CaptureCamera(output, "planner-river-journey",
                        GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>());
            }
            finally { ClearProfiles(); }
        }

        static void SendPlannerCommand(Component planner, string property, string argument)
        {
            var command = GetCommand(planner, property);
            Assert.That((bool)command.GetType().GetMethod("CanExecute").Invoke(command, new object[] { argument }), Is.True);
            command.GetType().GetMethod("Execute").Invoke(command, new object[] { argument });
        }

        private static IEnumerator LaunchRabbitJourney(MapTopologyDefinition.FixedShape? shape = null,
            WaterMapPreset? waterPreset = null)
        {
            ClearProfiles();
            yield return LoadMainMenu();
            var viewModel = FindViewModel();
            SetProperty(viewModel, "ProfileNameInput", "Unlicensed launch");
            ExecuteCommand(viewModel, "OpenProfileSelectionCommand");
            ExecuteCommand(viewModel, "CreateInitialProfileCommand");
            var menuSession = GameObject.Find("Main Camera").GetComponent<Helper_ProfileSession>();
            menuSession.SetPlaytimeTracking(false);
            Assert.That(menuSession.Current.UnlockedGenomeSpeciesIds, Is.Empty);
            Assert.That(menuSession.Current.GenomeProfiles, Is.Empty);
            var profileId = menuSession.Current.ProfileId;
            ExecuteCommand(viewModel, "ContinueCommand");
            var deadline = Time.realtimeSinceStartup + 3f;
            while (SceneManager.GetActiveScene().name != DesktopScene && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(DesktopScene));
            var desktop = GameObject.Find("GalapagOS Desktop Test Camera");
            var session = desktop.GetComponent<Helper_ProfileSession>();
            session.SetPlaytimeTracking(false);
            Assert.That(session.Current.ProfileId, Is.EqualTo(profileId));
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Is.Empty);
            var preview = Object.FindAnyObjectByType<SpeciesSimulationPreview>();
            Assert.That(preview, Is.Not.Null);
            ScenarioDefinitionAsset authored = null;
            try
            {
                if (shape.HasValue || waterPreset.HasValue)
                {
                    authored = Object.Instantiate(preview.SelectedScenario);
                    authored.name = preview.SelectedScenario.name;
                    var map = shape == MapTopologyDefinition.FixedShape.IrregularLand
                        ? "{\"width\":68,\"height\":48,\"wrapEdges\":false,\"mapLayout\":{\"shape\":8,\"mapSeed\":17,\"edgeRoughness\":65,\"mainlandRadiusPercent\":70,\"keepOuterWaterRim\":false,\"interiorHole\":true,\"detachedIsland\":true}}"
                        : "{\"width\":36,\"height\":20,\"mapLayout\":{\"shape\":0,\"explicitLayout\":false}}";
                    if (waterPreset.HasValue)
                        map = "{\"width\":68,\"height\":48,\"wrapEdges\":" +
                            (waterPreset == WaterMapPreset.River ? "true" : "false") +
                            ",\"mapLayout\":{\"shape\":0,\"explicitLayout\":false}," +
                            "\"proceduralWater\":{\"preset\":" + (int)waterPreset.Value +
                            ",\"sizePercent\":60,\"riverWidth\":2,\"seedOffset\":0}}";
                    JsonUtility.FromJsonOverwrite(map, authored);
                    preview.ConfigureScenarioOptions(new[] { authored });
                    Assert.That(preview.SelectedScenario, Is.SameAs(authored));
                }

                var openSimulation = GetCommand(desktop.GetComponent("SaltyGame.VM_GalapagOS_Desktop"), "OpenDesktopIconCommand");
                openSimulation.GetType().GetMethod("Execute")?.Invoke(openSimulation, new object[] { "Simulation" });
                GalapagOSVisualAcceptanceTests.ChooseFirstForestEdgeCycle(desktop.GetComponent("SaltyGame.VM_SimulationShell"));
                deadline = Time.realtimeSinceStartup + 4f;
                while (preview.Run.Tick < 2 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(preview.Run.Tick, Is.GreaterThanOrEqualTo(2));
                var audioBed = desktop.transform.Find("Simulation Audio Bed");
                Assert.That(audioBed, Is.Not.Null);
                Assert.That(audioBed.GetComponents<AudioSource>().Any(source =>
                    source.isPlaying && source.clip != null && source.clip.name == "CozyPond"), Is.True);
                Assert.That(session.Current.UnlockedGenomeSpeciesIds, Is.Empty);

                var outputDirectory = GalapagOSVisualAcceptanceTests.TryGetVisualOutputDirectory();
                if (!shape.HasValue && !waterPreset.HasValue)
                {
                    var camera = GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>();
                    if (outputDirectory != null)
                    {
                        ExecuteCommand(desktop.GetComponent("SaltyGame.VM_SimulationShell"), "ResetZoomCommand");
                        yield return GalapagOSVisualAcceptanceTests.CaptureCamera(outputDirectory, "forest-edge-shorelines", camera);
                    }

                    preview.PauseSimulation();
                    yield return null;
                    var board = desktop.GetComponent("SaltyGame.VM_SimulationBoard");
                    var names = GalapagOSVisualAcceptanceTests.GetCreatureNameLibrary(board);
                    var cells = preview.Run.Cells;
                    var rabbit = new SpeciesId("rabbit");
                    var position = cells.Topology.PlayableCoordinates.First(cell => cells.GetCell(cell.x, cell.y).SpeciesId == rabbit);
                    var name = names.GetName(rabbit, cells.GetCell(position.x, position.y).EntityId);
                    Assert.That(name, Is.Not.Null.And.Not.Empty);
                    Assert.That(board.GetType().GetMethod("SelectCell").Invoke(board, new object[] { position.x, position.y }), Is.True);
                    Assert.That(board.GetType().GetProperty("CreatureTitle").GetValue(board), Is.EqualTo(name));
                    const string reducedMotionKey = "GalapagOS.ReducedMotion";
                    var savedMotion = PlayerPrefs.GetInt(reducedMotionKey, -1);
                    try
                    {
                        var view = camera.GetComponent("NoesisView");
                        var content = (Noesis.FrameworkElement)view.GetType().GetProperty("Content").GetValue(view);
                        var window = (Noesis.HeaderedContentControl)content.FindName("SimulationWindow");
                        var panel = (Noesis.FrameworkElement)window.Content;
                        var map = (Noesis.FrameworkElement)(content.FindName("SimulationBoard") ?? panel.FindName("SimulationBoard"));
                        Assert.That(map.TryFindResource("Simulation.MapSelectionAccent"), Is.InstanceOf<Noesis.SolidColorBrush>());
                        var lift = map.GetType().GetField("selectionMarkerLift", BindingFlags.Instance | BindingFlags.NonPublic);
                        PlayerPrefs.SetInt(reducedMotionKey, 0);
                        deadline = Time.realtimeSinceStartup + 1f;
                        while ((int)lift.GetValue(map) == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                        Assert.That((int)lift.GetValue(map), Is.GreaterThan(0), "The Follow pointer should bob over the selected creature.");
                        PlayerPrefs.SetInt(reducedMotionKey, 1);
                        yield return null;
                        Assert.That((int)lift.GetValue(map), Is.Zero, "Reduced Motion should hold the pointer steady.");
                    }
                    finally
                    {
                        if (savedMotion < 0) PlayerPrefs.DeleteKey(reducedMotionKey);
                        else PlayerPrefs.SetInt(reducedMotionKey, savedMotion);
                    }
                    if (outputDirectory != null)
                        yield return GalapagOSVisualAcceptanceTests.CaptureCamera(outputDirectory, "named-rabbit-journey", camera);
                }

                if (authored != null)
                {
                    preview.PauseSimulation();
                    var topology = preview.Run.Cells.Topology;
                    Assert.That(topology.Fingerprint, Is.EqualTo(authored.CreateRuntimeData().Topology.Fingerprint));
                    var camera = GameObject.Find("GalapagOS Simulation View").GetComponent<Camera>();
                    if (waterPreset.HasValue)
                    {
                        var cells = preview.Run.Cells;
                        var water = topology.PlayableCoordinates.Where(p => cells.GetCell(p.x, p.y).TerrainId == TerrainIds.Water).ToArray();
                        var shore = topology.PlayableCoordinates.Where(p => cells.GetCell(p.x, p.y).TerrainId == TerrainIds.Shore).ToArray();
                        Assert.That(water, Is.Not.Empty);
                        Assert.That(shore, Is.Not.Empty);
                        Assert.That(water.All(p => !cells.GetCell(p.x, p.y).IsPassable && !cells.GetCell(p.x, p.y).IsOccupied), Is.True);
                        Assert.That(shore.All(p => cells.GetCell(p.x, p.y).IsPassable), Is.True);
                        Assert.That(topology.WrapEdges, Is.EqualTo(waterPreset == WaterMapPreset.River));
                        if (waterPreset == WaterMapPreset.River)
                            Assert.That(water.Any(p => p.x == 0 && water.Contains(new Vector2Int(cells.Width - 1, p.y))), Is.True);
                        else
                        {
                            Assert.That(Enumerable.Range(0, cells.Width).All(x =>
                                cells.GetCell(x, 0).TerrainId == TerrainIds.Water
                                && cells.GetCell(x, cells.Height - 1).TerrainId == TerrainIds.Water), Is.True);
                            Assert.That(Enumerable.Range(0, cells.Height).All(y =>
                                cells.GetCell(0, y).TerrainId == TerrainIds.Water
                                && cells.GetCell(cells.Width - 1, y).TerrainId == TerrainIds.Water), Is.True);
                        }
                        if (outputDirectory != null)
                            yield return GalapagOSVisualAcceptanceTests.CaptureCamera(outputDirectory,
                                waterPreset == WaterMapPreset.River ? "procedural-river" : "procedural-island", camera);
                        yield break;
                    }
                    if (shape == MapTopologyDefinition.FixedShape.AuthoredLayout)
                    {
                        Assert.That(topology, Is.TypeOf<RectangularGridTopology>());
                        if (outputDirectory != null)
                            yield return GalapagOSVisualAcceptanceTests.CaptureCamera(outputDirectory, "rectangular-map", camera);
                        yield break;
                    }

                    Assert.That(topology.WrapEdges, Is.False, "The island scenario must remain bounded.");
                    Assert.That(topology.IsPlayableCell(25, 24), Is.False);
                    var sharedRow = topology.PlayableCoordinates.GroupBy(cell => cell.y)
                        .OrderByDescending(cells => cells.Count()).First(cells =>
                        {
                            var first = cells.First();
                            var last = cells.Last();
                            return topology.GetDistance(first.x, first.y, last.x, last.y) == int.MaxValue;
                        });
                    var source = sharedRow.First();
                    var island = sharedRow.Last();
                    Assert.That(topology.TryResolveOffset(source.x, source.y, Vector2Int.left, out _), Is.False);
                    Assert.That(topology.TryResolveOffset(island.x, island.y, Vector2Int.right, out _), Is.False);
                    var between = Enumerable.Range(source.x + 1, island.x - source.x - 1)
                        .First(x => !topology.IsPlayableCell(x, source.y));
                    var boardSnapshot = SimulationBoardSnapshot.Create(preview.Run, preview.ActiveSpeciesRules, preview.PlayerSpecies);
                    Assert.That(boardSnapshot.TryGetCell(between, source.y, out _), Is.False);
                    Assert.That(boardSnapshot.TryGetCell(island.x, island.y, out _), Is.True);
                    if (outputDirectory != null)
                    {
                        yield return GalapagOSVisualAcceptanceTests.CaptureCamera(outputDirectory, "irregular-land-with-detached-island", camera);
                    }
                }
            }
            finally
            {
                if (authored != null)
                {
                    preview.StopSimulation();
                    Object.Destroy(authored);
                }
                ClearProfiles();
            }
        }

        [UnityTest]
        public IEnumerator QuitConfirmationIsAVisualState()
        {
            ClearProfiles();
            yield return LoadMainMenu();

            var viewModel = FindViewModel();
            ExecuteCommand(viewModel, "RequestQuitCommand");
            Assert.That(GetVisibility(viewModel, "QuitConfirmationVisibility"), Is.EqualTo("Visible"));

            ExecuteCommand(viewModel, "CancelQuitCommand");
            Assert.That(GetVisibility(viewModel, "QuitConfirmationVisibility"), Is.EqualTo("Collapsed"));
            ClearProfiles();
        }

        static IEnumerator LoadMainMenu()
        {
            yield return SceneManager.LoadSceneAsync(MainMenuScene);
            yield return null;
            yield return null;
        }

        static void ClearProfiles()
        {
            foreach (var session in Object.FindObjectsByType<Helper_ProfileSession>(FindObjectsSortMode.None))
            {
                session.SetPlaytimeTracking(false);
                session.Flush();
            }

            PlayerPrefs.DeleteKey(Helper_ProfileSession.StoreKey);
            PlayerPrefs.Save();
        }

        static Component FindViewModel()
        {
            var camera = GameObject.Find("Main Camera");
            return camera == null ? null : camera.GetComponent(ViewModelType);
        }

        static void ExecuteCommand(Component viewModel, string commandProperty)
        {
            var command = GetCommand(viewModel, commandProperty);
            Assert.That(CanExecute(command), Is.True, $"Expected command '{commandProperty}' to be executable.");
            Execute(command);
        }

        static object GetCommand(Component viewModel, string propertyName)
        {
            var value = viewModel.GetType().GetProperty(propertyName)?.GetValue(viewModel);
            Assert.That(value, Is.Not.Null, $"Expected command property '{propertyName}'.");
            return value;
        }

        static bool CanExecute(object command)
        {
            return (bool)command.GetType().GetMethod("CanExecute")?.Invoke(command, new object[] { null });
        }

        static void Execute(object command)
        {
            command.GetType().GetMethod("Execute")?.Invoke(command, new object[] { null });
        }

        static bool GetBool(Component viewModel, string propertyName)
        {
            var value = viewModel.GetType().GetProperty(propertyName)?.GetValue(viewModel);
            Assert.That(value, Is.Not.Null, $"Expected boolean property '{propertyName}'.");
            return (bool)value;
        }

        static string GetString(Component viewModel, string propertyName)
        {
            var value = viewModel.GetType().GetProperty(propertyName)?.GetValue(viewModel) as string;
            Assert.That(value, Is.Not.Null, $"Expected string property '{propertyName}'.");
            return value;
        }

        static string GetVisibility(Component viewModel, string propertyName)
        {
            var value = viewModel.GetType().GetProperty(propertyName)?.GetValue(viewModel);
            Assert.That(value, Is.Not.Null, $"Expected visibility property '{propertyName}'.");
            return value.ToString();
        }

        static void SetProperty(Component viewModel, string propertyName, object value)
        {
            viewModel.GetType().GetProperty(propertyName)?.SetValue(viewModel, value);
        }
    }

    internal sealed class ProfilePlayerPrefsBackup
    {
        readonly bool hasStore;
        readonly string store;
        readonly bool hasRecovery;
        readonly string recovery;

        ProfilePlayerPrefsBackup(bool hasStore, string store, bool hasRecovery, string recovery)
        {
            this.hasStore = hasStore;
            this.store = store;
            this.hasRecovery = hasRecovery;
            this.recovery = recovery;
        }

        public static ProfilePlayerPrefsBackup Capture()
        {
            return new ProfilePlayerPrefsBackup(
                PlayerPrefs.HasKey(Helper_ProfileSession.StoreKey),
                PlayerPrefs.GetString(Helper_ProfileSession.StoreKey),
                PlayerPrefs.HasKey(Helper_ProfileSession.RecoveryStoreKey),
                PlayerPrefs.GetString(Helper_ProfileSession.RecoveryStoreKey));
        }

        public void Restore()
        {
            RestoreKey(Helper_ProfileSession.StoreKey, hasStore, store);
            RestoreKey(Helper_ProfileSession.RecoveryStoreKey, hasRecovery, recovery);
            PlayerPrefs.Save();
        }

        static void RestoreKey(string key, bool existed, string value)
        {
            if (existed)
            {
                PlayerPrefs.SetString(key, value);
            }
            else
            {
                PlayerPrefs.DeleteKey(key);
            }
        }
    }
}
