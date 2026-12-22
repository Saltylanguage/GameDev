using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace SaltyGame
{
    public enum SpeciesPreviewState
    {
        Ready,
        Running,
        Paused,
        PhaseDecision,
        JourneyDecision,
        JourneyNodeReward,
        FieldDataRoundDecision,
        FieldDataShop,
        Rewards,
        Results,
    }

    public sealed class SpeciesSimulationPreview : MonoBehaviour
    {
        public const int ContinuousExpeditionPhaseCount = 6;
        public const int JourneyPrototypeCycleCount = 2;
        public const int RabbitCost = SpeciesProgression.RabbitPurchaseCost;

        public static event Action<SpeciesSimulationPreview, SimulationRunState> RunCompleted;

        readonly struct JourneyConditionOption
        {
            public JourneyConditionOption(JourneyNodeAsset node, SpeciesUpgradeSnapshot condition)
            {
                Condition = condition;
                DisplayName = node.DisplayName;
                Description = node.Description;
                DataReward = node.DataReward;
            }

            public SpeciesUpgradeSnapshot Condition { get; }
            public string DisplayName { get; }
            public string Description { get; }
            public int DataReward { get; }
        }

        readonly Dictionary<string, JourneyPopulationEncounter> journeyEncounters =
            new Dictionary<string, JourneyPopulationEncounter>(StringComparer.Ordinal);
        static readonly string[] PopulationControlNames = { "+1 RABBIT", "-1 RABBIT", "+1 FOX", "-1 FOX", "+5 PLANTS", "-5 PLANTS" };
        static readonly string[] PopulationControlHints = {
            "More Rabbits increase food demand.", "Reduce food demand; keep at least one Rabbit.",
            "More hunting pressure can restrain Rabbits.", "Less hunting pressure may increase food demand.",
            "Restore food on bare ground.", "Reduce the available food supply." };
        public int PopulationControlCount => PopulationControlNames.Length;
        public string PopulationActionMessage { get; private set; } = string.Empty;
        public string FoodPressureText
        {
            get
            {
                if (Run == null) return string.Empty;
                if (playerSpecies.Value == "fox")
                {
                    var prey = new FoodPressureSnapshot(Run, new SpeciesId("rabbit"));
                    var foxCount = SpeciesPopulationSnapshot.Create(Run.Cells, Run.Tick).GetCount(playerSpecies);
                    return $"{prey.Status}  |  {prey.Plants} Rabbits ({prey.Change:+0;-0;0} this round)\n"
                        + $"{foxCount} Foxes / {Run.PopulationPoolCapacity} refill limit  |  {prey.StarvationDeaths} starvation deaths this journey\n"
                        + "Foxes need prey to recover energy. Births may exceed the refill limit.";
                }
                var food = new FoodPressureSnapshot(Run, SpeciesIds.Plant);
                var count = SpeciesPopulationSnapshot.Create(Run.Cells, Run.Tick).GetCount(playerSpecies);
                return $"{food.Status}  |  {food.Plants} Plants ({food.Change:+0;-0;0} this round)\n"
                    + $"{count} Rabbits / {Run.PopulationPoolCapacity} refill limit  |  {food.StarvationDeaths} starvation deaths this journey\n"
                    + "More Rabbits increase food demand. Births may exceed the refill limit.";
            }
        }

        SpeciesId PopulationControlSpecies(int index) => index < 2 ? new SpeciesId("rabbit")
            : index < 4 ? new SpeciesId("fox") : SpeciesIds.Plant;
        int PopulationControlAmount(int index) => (index % 2 == 0 ? 1 : -1) * (index >= 4 ? 5 : 1);
        bool CanChangePopulation(SpeciesId species, int amount, out int actual, out string reason)
        {
            actual = 0;
            reason = "No active simulation.";
            return simulationHelper != null
                ? simulationHelper.CanChangeBoundaryPopulation(species, amount, out actual, out reason)
                : simulationManager != null && simulationManager.CanChangeBoundaryPopulation(species, amount, out actual, out reason);
        }
        bool ChangePopulation(SpeciesId species, int amount, string source, out int actual)
        {
            actual = 0;
            return simulationHelper != null
                ? simulationHelper.TryChangeBoundaryPopulation(species, amount, source, out actual)
                : simulationManager != null && simulationManager.TryChangeBoundaryPopulation(species, amount, source, out actual);
        }
        public bool CanUsePopulationControl(int index, out string reason)
        {
            reason = "Available at a round decision before continuing.";
            if (index < 0 || index >= PopulationControlCount || !IsPopulationControlWindowOpen) return false;
            if (progression == null || progression.Currency < RabbitCost)
            { reason = $"Need {RabbitCost - (progression?.Currency ?? 0)} more Field Data."; return false; }
            return CanChangePopulation(PopulationControlSpecies(index), PopulationControlAmount(index), out _, out reason);
        }

        public bool IsPopulationControlWindowOpen
        {
            get
            {
                var run = Run;
                if (phaseDecisionCommitted || run?.Status != SimulationRunStatus.AwaitingDecision)
                {
                    return false;
                }

                if (previewState == SpeciesPreviewState.PhaseDecision)
                {
                    return true;
                }

                return journeyActive
                    && continuousPhasesEnabled
                    && previewState == SpeciesPreviewState.JourneyDecision
                    && run.SupportsContinuation
                    && run.PhaseIndex == ContinuousExpeditionPhaseCount
                    && run.PhaseIndex < ContinuousExpeditionPhaseCount * JourneyPrototypeCycleCount
                    && !lastExpeditionFailed
                    && !lastRunEndedEarly;
            }
        }
        public string GetPopulationControlLabel(int index)
        {
            if (index < 0 || index >= PopulationControlCount) return string.Empty;
            var available = CanUsePopulationControl(index, out var reason);
            return $"{PopulationControlNames[index]}  |  {RabbitCost} DATA\n" + (available ? PopulationControlHints[index] : reason);
        }
        public bool UsePopulationControl(int index)
        {
            if (!CanUsePopulationControl(index, out _)
                || !ChangePopulation(PopulationControlSpecies(index), PopulationControlAmount(index),
                    "field-data-control", out var actual)) return false;
            if (!progression.TrySpend(RabbitCost)) throw new InvalidOperationException("Validated population control could not be charged.");
            PopulationActionMessage = $"{actual:+0;-0} {PopulationControlSpecies(index).Value}. Spent {RabbitCost} Field Data.";
            return true;
        }

        enum PatternPreset
        {
            Cardinal,
            Moore,
        }

        enum DietTargetOption
        {
            None,
            Plant,
            Herbivore,
            Carnivore,
        }

        [System.Serializable]
        sealed class SpeciesRuleDraft
        {
            public SpeciesRuleDraft()
            {
            }

            public SpeciesRuleDraft(SpeciesRules rules)
            {
                MovementSpeed = rules.MovementSpeed;
                MovementSpeedText = FormatFloat(rules.MovementSpeed);
                MovementPattern = GetPatternPreset(rules.MovementPattern);
                MovementEnabled = rules.MovementSpeed > 0f;
                AttackAmount = rules.AttackAmount;
                AttackAmountText = rules.AttackAmount.ToString(CultureInfo.InvariantCulture);
                AttackPattern = GetPatternPreset(rules.AttackPattern);
                AttackEnabled = rules.AttackAmount > 0;
                BlockAmount = rules.BlockAmount;
                BlockAmountText = rules.BlockAmount.ToString(CultureInfo.InvariantCulture);
                BlockPattern = GetPatternPreset(rules.BlockPattern);
                DietPattern = GetPatternPreset(rules.DietPattern);
                ReproductionPattern = GetPatternPreset(rules.ReproductionPattern);
                DietTargetSpecies = rules.DietTargetId;
                DietTarget = GetDietTargetOption(rules.DietTargetId);
                ReproductionChance = rules.ReproductionChance;
                ReproductionChanceText = FormatFloat(rules.ReproductionChance);
                ReproductionNeighborCount = rules.ReproductionNeighborCount;
                ReproductionNeighborCountText = rules.ReproductionNeighborCount.ToString(CultureInfo.InvariantCulture);
                ReproductionFoodRequired = rules.ReproductionFoodRequired;
                ReproductionFoodRequiredText = rules.ReproductionFoodRequired.ToString(CultureInfo.InvariantCulture);
                MaxReproductionGroupSize = rules.MaxReproductionGroupSize;
                MaxReproductionGroupSizeText = rules.MaxReproductionGroupSize.ToString(CultureInfo.InvariantCulture);
                StartingEnergy = rules.StartingEnergy;
                StartingEnergyText = rules.StartingEnergy.ToString(CultureInfo.InvariantCulture);
                MaximumEnergy = rules.MaximumEnergy;
                MaximumEnergyText = rules.MaximumEnergy.ToString(CultureInfo.InvariantCulture);
                MaximumHealth = rules.MaximumHealth;
                MaximumPopulation = rules.MaximumPopulation;
                LitterMinimum = rules.LitterMinimum;
                LitterMinimumText = rules.LitterMinimum.ToString(CultureInfo.InvariantCulture);
                LitterMaximum = rules.LitterMaximum;
                GestationTicks = rules.GestationTicks;
                LitterMaximumText = rules.LitterMaximum.ToString(CultureInfo.InvariantCulture);
                ForageBelowEnergy = rules.ForageBelowEnergy;
                StarvingEnergyThreshold = rules.StarvingEnergyThreshold;
                StarvingMovementSpeedBonus = rules.StarvingMovementSpeedBonus;
                ForageThresholdFraction = rules.ForageThresholdFraction;
                MatingEnergyThresholdFraction = rules.MatingEnergyThresholdFraction;
                MatingEnergyCostFraction = rules.MatingEnergyCostFraction;
                DistributeMatingEnergyToOffspring = rules.DistributeMatingEnergyToOffspring;
                ForagesUntilFull = rules.ForagesUntilFull;
                EnergyLossIntervalTicks = rules.EnergyLossIntervalTicks;
                ForageBelowEnergyText = rules.ForageBelowEnergy.ToString(CultureInfo.InvariantCulture);
                EnergyValue = rules.EnergyValue;
                EnergyValueText = rules.EnergyValue.ToString(CultureInfo.InvariantCulture);
                Metabolism = rules.Metabolism;
                MetabolismText = rules.Metabolism.ToString(CultureInfo.InvariantCulture);
                VisionRange = rules.Awareness.VisionRange;
                VisionRangeText = rules.Awareness.VisionRange.ToString(CultureInfo.InvariantCulture);
                Intelligence = rules.Awareness.Intelligence;
                IntelligenceText = rules.Awareness.Intelligence.ToString(CultureInfo.InvariantCulture);
                PredatorDetectionRangeBonus = rules.Awareness.PredatorDetectionRangeBonus;
                CamouflageChance = rules.Awareness.CamouflageChance;
                TrackingPersistenceSteps = rules.TrackingPersistenceSteps;
                BehaviorStateRules = rules.BehaviorStateRules.ToArray();
                ReproductionEnabled = rules.ReproductionChance > 0f;
                WiltChance = rules.WiltChance;
                WiltChanceText = FormatFloat(rules.WiltChance);
                WiltEnabled = rules.WiltChance > 0f;
                CrowdingEnergyReduction = rules.CrowdingEnergyReduction;
                CrowdingMetabolismMultiplier = rules.CrowdingMetabolismMultiplier;
                CrowdingMetabolismMultiplierText = rules.CrowdingMetabolismMultiplier.ToString(CultureInfo.InvariantCulture);
                StartingFoodReserve = rules.StartingFoodReserve;
                StartingFoodReserveText = FormatFloat(rules.StartingFoodReserve);
                SeedDropChance = rules.SeedDropChance;
                SeedDropChanceText = FormatFloat(rules.SeedDropChance);
                SeedDropEnabled = rules.SeedDropChance > 0f;
                Role = rules.Role;
            }

            public bool MovementEnabled;
            public float MovementSpeed;
            public string MovementSpeedText;
            public PatternPreset MovementPattern;
            public bool AttackEnabled;
            public int AttackAmount;
            public string AttackAmountText;
            public PatternPreset AttackPattern;
            public int BlockAmount;
            public string BlockAmountText;
            public PatternPreset BlockPattern;
            public PatternPreset DietPattern;
            public PatternPreset ReproductionPattern;
            public DietTargetOption DietTarget;
            public SpeciesId? DietTargetSpecies;
            public bool ReproductionEnabled;
            public float ReproductionChance;
            public string ReproductionChanceText;
            public int ReproductionNeighborCount;
            public string ReproductionNeighborCountText;
            public int ReproductionFoodRequired;
            public string ReproductionFoodRequiredText;
            public int MaxReproductionGroupSize;
            public string MaxReproductionGroupSizeText;
            public int StartingEnergy;
            public string StartingEnergyText;
            public int MaximumEnergy;
            public string MaximumEnergyText;
            public int MaximumHealth;
            public int MaximumPopulation;
            public int LitterMinimum;
            public string LitterMinimumText;
            public int LitterMaximum;
            public int GestationTicks;
            public string LitterMaximumText;
            public int ForageBelowEnergy;
            public int StarvingEnergyThreshold;
            public float StarvingMovementSpeedBonus;
            public string ForageBelowEnergyText;
            public float ForageThresholdFraction;
            public float MatingEnergyThresholdFraction;
            public float MatingEnergyCostFraction;
            public bool DistributeMatingEnergyToOffspring;
            public bool ForagesUntilFull;
            public int EnergyLossIntervalTicks = 1;
            public int EnergyValue;
            public string EnergyValueText;
            public int Metabolism;
            public string MetabolismText;
            public int VisionRange;
            public string VisionRangeText;
            public int Intelligence;
            public string IntelligenceText;
            public int PredatorDetectionRangeBonus;
            public float CamouflageChance;
            public int TrackingPersistenceSteps;
            public SpeciesBehaviorStateRule[] BehaviorStateRules;
            public bool WiltEnabled;
            public float WiltChance;
            public string WiltChanceText;
            public float CrowdingEnergyReduction;
            public int CrowdingMetabolismMultiplier = 2;
            public string CrowdingMetabolismMultiplierText = "2";
            public float StartingFoodReserve;
            public string StartingFoodReserveText;
            public bool SeedDropEnabled;
            public float SeedDropChance;
            public string SeedDropChanceText;
            public SpeciesRole Role;
        }

        [System.Serializable]
        sealed class SavedSettings
        {
            public int width;
            public int height;
            public int seed;
            public bool randomizeSeedOnStart;
            public float plantProbability;
            public float herbivoreProbability;
            public float carnivoreProbability;
            public int plantStartingPopulation;
            public int herbivoreStartingPopulation;
            public int carnivoreStartingPopulation;
            public bool startingPopulationOverrideEnabled;
            public float runDurationSeconds;
            public float stepInterval;
            public int runTicks;
            public bool continuousPhasesEnabled;
            public int phaseLengthTicks;
            public int maxPopulation;
            public int minPopulation;
            public bool coupledSpeciesResponsesEnabled;
            public bool foxOrdinaryMovementScentEnabled;
            public SpeciesRuleDraft plant;
            public SpeciesRuleDraft herbivore;
            public SpeciesRuleDraft carnivore;
        }

        [Header("Grid")]
        [SerializeField, Min(1)] int width = 32;
        [SerializeField, Min(1)] int height = 20;
        [SerializeField, Tooltip("Connect opposing grid edges before starting a session.")] bool wrapEdges;
        [SerializeField] int seed = 12345;
        [SerializeField] bool randomizeSeedOnStart = true;
        [SerializeField] string playerSpeciesKey = "herbivore";
        [SerializeField, Range(0f, 1f)] float plantProbability = 0.4f;
        [SerializeField, Range(0f, 1f)] float herbivoreProbability = 0.02f;
        [SerializeField, Range(0f, 1f)] float carnivoreProbability = 0.004f;
        [SerializeField, Min(0)] int plantStartingPopulation;
        [SerializeField, Min(0)] int herbivoreStartingPopulation;
        [SerializeField, Min(0)] int carnivoreStartingPopulation;
        bool startingPopulationOverrideEnabled;
        [SerializeField, Min(0)] int maxPopulation;
        [SerializeField, Min(0)] int minPopulation;

        [Header("Authored Scenarios")]
        [SerializeField] List<ScenarioDefinitionAsset> scenarioOptions = new List<ScenarioDefinitionAsset>();
        [SerializeField, Min(-1)] int selectedScenarioIndex = 0;

        [Header("Authored Run Upgrades")]
        [SerializeField] List<SpeciesUpgradeAsset> authoredUpgradeCatalog = new List<SpeciesUpgradeAsset>();

        [Header("Journey")]
        [SerializeField] JourneyMapAsset journeyMap;
        [SerializeField] FieldDataJourneyDefinitionAsset fieldDataTestJourneyDefinition;
        [SerializeField, Tooltip("Optional Trinket for the Developer Mode Field Data test route.")]
        TrinketDefinitionAsset fieldDataTestTrinket;
        [SerializeField] bool journeyPrototypeEnabled = true;

        [Header("Run")]
        [SerializeField, Min(1f)] float runDurationSeconds = 20f;
        [SerializeField, Min(0.01f)] float stepInterval = 0.1f;
        [SerializeField, Min(0)]
        [Tooltip("Exact ticks per run. Zero keeps the legacy duration field; the default 20 seconds at a 0.1 second step is 200 ticks.")]
        int runTicks;
        [SerializeField]
        [Tooltip("Developer test path: freeze the same run at each configured phase boundary instead of creating a new run.")]
        bool continuousPhasesEnabled = true;
        [SerializeField, Min(1)]
        [Tooltip("Ticks between decision boundaries when continuous phases are enabled.")]
        int phaseLengthTicks = 100;

        [Header("Bev Experimental Features")]
        [SerializeField] bool bevExperimentalFeaturesEnabled = true;
        [SerializeField, Min(0)] int foxAttackCooldownTicks;
        [SerializeField] bool coupledSpeciesResponsesEnabled;
        [SerializeField, Tooltip("Experimental: allow Foxes to acquire ordinary Rabbit movement scent. Rabbit movement markers and dropping scent remain available either way.")]
        bool foxOrdinaryMovementScentEnabled;

        static readonly SpeciesUpgrade[] LegacyRewardOptions =
        {
            SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId),
            SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.StrongerAttackId),
            SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.StrongerBlockId),
        };

        SpeciesUpgrade[] rewardOptions = LegacyRewardOptions;
        SpeciesUpgradeSnapshot[] authoredRewardOptions = Array.Empty<SpeciesUpgradeSnapshot>();
        bool usingAuthoredRewardOptions;
        bool usingExperimentalHerbivoreMutations;

        SpeciesId playerSpecies;
        readonly List<SpeciesId> rosterSpecies = new List<SpeciesId>();
        readonly List<SpeciesId> playableSpecies = new List<SpeciesId>();
        IReadOnlyDictionary<SpeciesId, SpeciesRules> rules;
        SpeciesProgression progression;
        SpeciesProgression coupledResponseProgression;
        readonly List<SpeciesUpgradeSnapshot> appliedRunUpgrades = new List<SpeciesUpgradeSnapshot>();
        readonly List<SpeciesUpgradeSnapshot> journeyStartingUpgrades = new List<SpeciesUpgradeSnapshot>();
        readonly Dictionary<string, JourneyConditionOption> journeyConditionOptions =
            new Dictionary<string, JourneyConditionOption>(StringComparer.Ordinal);
        readonly HashSet<string> journeyVisitedNodeIds = new HashSet<string>(StringComparer.Ordinal);
        SpeciesUpgrade[] journeyRewardOptions = Array.Empty<SpeciesUpgrade>();
        JourneyNodeAsset journeyCurrentNode;
        JourneyNodeAsset journeyPendingNode;
        JourneyPopulationEncounter pendingJourneyTrinketOffer;
        SpeciesUpgradeSnapshot activeJourneyCondition;
        JourneyNodeAsset chosenJourneyNode;
        string chosenJourneyNodeDisplayName;
        bool journeyActive;
        GenomeSimulationSnapshot activeGenomeSnapshot = GenomeSimulationSnapshot.Empty;
        Func<string, bool> mutationResearch;
        Func<string, bool> mutationEquipment;
        Func<string, int> mutationRankLimit;
        bool mutationResearchFromProfile;

        public void BindMutationResearch(ProfileSessionSnapshot profile)
        {
            mutationResearch = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(profile, playerSpecies);
            mutationEquipment = FieldDataPermanentProgressionDefinition.CaptureMutationEquipment(profile, playerSpecies);
            mutationRankLimit = FieldDataPermanentProgressionDefinition.CaptureMutationRankLimit(profile, playerSpecies);
            mutationResearchFromProfile = profile != null;
            if (!sessionStarted && progression != null) ResetExpeditionProgression(progression.Definition.Rules);
        }
        Func<GenomeSimulationSnapshot> genomeLaunchSource;
        FieldDataPermanentResults permanentResults;
        [SerializeField] Helper_Simulation simulationHelper;
        SimulationManager simulationManager;
        float playbackSpeed = 1f;
        SimulationRunResult result;
        SpeciesUpgrade selectedUpgrade;
        SpeciesUpgradeSnapshot selectedUpgradeSnapshot;
        SpeciesPreviewState previewState;
        string rewardMessage;
        Dictionary<SpeciesId, SpeciesRuleDraft> ruleDrafts;
        int runNumber;
        ProceduralWaterSettings launchWaterOverride;
        bool extraStartingFox;
        bool rewardGranted;
        bool sessionStarted;
        bool endingByPlayer;
        bool lastExpeditionFailed;
        bool lastRunEndedEarly;
        bool lastRunRewardsEligible;
        string runCompletionId;
        string settingsMessage;
        string lastExperimentalUpgradeId;
        int experimentalOfferRotation;
        bool phaseDecisionCommitted;
        int lastSettledPhaseIndex = -1;
        int pendingFirstSimulationFieldData;
        bool selectedUpgradeAppliedToCurrentRun;
        string phaseRewardMessage;
        bool savedSettingsLoaded;
        FieldDataJourneyDefinition fieldDataJourneyDefinition;
        JourneyTrinket fieldDataJourneyTrinket;
        FieldDataJourneySession fieldDataJourneySession;

        const string DefaultSettingsKey = "SaltyGame.SpeciesSimulationPreview.DefaultSettings.v5";
        const string PreviousDefaultSettingsKey = "SaltyGame.SpeciesSimulationPreview.DefaultSettings.v4";
        const string LegacyDefaultSettingsKey = "SaltyGame.SpeciesSimulationPreview.DefaultSettings.v3";

        public SimulationRunState Run => simulationHelper?.Run ?? simulationManager?.Run;
        void ExportRunDiagnostics()
        {
            var manager = simulationHelper != null ? simulationHelper.Manager : simulationManager;
            RunDiagnostics.Export(runCompletionId, SelectedScenario?.name, manager?.Runner);
        }
        public FieldDataJourneySession FieldDataSession => fieldDataJourneySession;
        public FieldDataPermanentResults PermanentResults => permanentResults;
        public bool CanLeavePermanentResults => permanentResults?.CanLeave != false;

        public void BindPermanentResults(FieldDataPermanentResults results)
        {
            permanentResults = results;
            if (results?.IsPending == true) previewState = SpeciesPreviewState.Results;
        }

        public bool TryLeavePermanentResults()
        {
            if (!CanLeavePermanentResults) return false;
            if (permanentResults?.IsPresented != true || fieldDataJourneySession == null) return true;
            if (fieldDataJourneySession.State == FieldDataJourneyFlowState.Succeeded)
                return fieldDataJourneySession.TryExitSuccessfulResults(out _);
            if (fieldDataJourneySession.State == FieldDataJourneyFlowState.Failed)
                return fieldDataJourneySession.TryExitFailedResults();
            return fieldDataJourneySession.State == FieldDataJourneyFlowState.Closed;
        }
        public FieldDataJourneyDefinition ConfiguredFieldDataJourney => fieldDataJourneyDefinition;
        public SpeciesProgression Progression => progression;
        public bool LastExpeditionFailed => lastExpeditionFailed;
        public bool LastRunEndedEarly => lastRunEndedEarly;
        public bool LastRunRewardsEligible => lastRunRewardsEligible;
        public string RunCompletionId => runCompletionId;
        public int PurchasedUpgradeCount => progression?.PurchasedUpgradeCount ?? 0;
        public int GetUpgradeLevel(string upgradeId) => progression?.GetUpgradeLevel(upgradeId) ?? 0;
        public int RewardOptionCount => usingAuthoredRewardOptions
            ? authoredRewardOptions.Length
            : previewState == SpeciesPreviewState.PhaseDecision
                ? rewardOptions.Length
                : rewardOptions.Length > 0
                    && rewardOptions[rewardOptions.Length - 1].Type == SpeciesUpgradeType.PopulationReinforcement
                    ? rewardOptions.Length - 1
                    : rewardOptions.Length;
        public string GetRewardOptionId(int rewardIndex)
        {
            if (usingAuthoredRewardOptions)
            {
                return rewardIndex >= 0 && rewardIndex < authoredRewardOptions.Length
                    ? authoredRewardOptions[rewardIndex].Id
                    : string.Empty;
            }

            return rewardIndex >= 0 && rewardIndex < RewardOptionCount
                ? rewardOptions[rewardIndex].Id
                : string.Empty;
        }

        public string GetRewardOptionDisplayName(int rewardIndex)
        {
            if (usingAuthoredRewardOptions)
            {
                if (rewardIndex < 0 || rewardIndex >= authoredRewardOptions.Length)
                {
                    return string.Empty;
                }

                return FormatAuthoredRewardOption(authoredRewardOptions[rewardIndex]);
            }

            if (rewardIndex < 0 || rewardIndex >= RewardOptionCount)
            {
                return string.Empty;
            }

            var legacyUpgrade = rewardOptions[rewardIndex];
            if (usingExperimentalHerbivoreMutations && previewState == SpeciesPreviewState.PhaseDecision)
            {
                var mutationDisplay = FormatHerbivoreMutationChoice(
                    legacyUpgrade.Id,
                    (progression?.GetUpgradeLevel(legacyUpgrade.Id) ?? 0) + 1);
                if (coupledSpeciesResponsesEnabled
                    && SpeciesUpgradeCatalog.TryGetCoupledResponse(
                        playerSpecies,
                        legacyUpgrade.Id,
                        out var coupledResponderSpecies,
                        out var coupledResponseUpgradeId))
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}\n{1} responds: {2}",
                        mutationDisplay,
                        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(coupledResponderSpecies.Value),
                        SpeciesUpgradeCatalog.GetDisplayName(coupledResponseUpgradeId));
                }

                return mutationDisplay;
            }

            var legacySnapshot = legacyUpgrade.CreateSnapshot(playerSpecies);
            var effectSummary = DescribeRewardEffect(legacySnapshot);
            var display = string.Format(
                CultureInfo.InvariantCulture,
                "{0}\n{1}\n{2}\n{3}",
                SpeciesUpgradeCatalog.GetDisplayName(legacyUpgrade.Id),
                effectSummary,
                previewState == SpeciesPreviewState.PhaseDecision
                    ? "FREE"
                    : $"COST {legacyUpgrade.Cost} DATA",
                GetLegacyRewardStatus(legacyUpgrade));
            if (!coupledSpeciesResponsesEnabled
                || !SpeciesUpgradeCatalog.TryGetCoupledResponse(
                    playerSpecies,
                    legacyUpgrade.Id,
                    out var responseSpecies,
                    out var responseUpgradeId))
            {
                return display;
            }

            var response = SpeciesUpgradeCatalog.Create(responseUpgradeId).CreateSnapshot(responseSpecies);
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}\n{1} responds: {2}\n{3}",
                display,
                CultureInfo.InvariantCulture.TextInfo.ToTitleCase(responseSpecies.Value),
                SpeciesUpgradeCatalog.GetDisplayName(responseUpgradeId),
                string.Join(", ", response.Modifiers.Select(FormatModifierForDisplay)));
        }

        public (string Title, string Effect, string Availability) GetPhaseMutationPresentation(int index)
        {
            if (previewState != SpeciesPreviewState.PhaseDecision) return default;
            var snapshot = GetBoundaryUpgrade(index);
            if (snapshot == null) return default;

            var title = usingAuthoredRewardOptions ? snapshot.DisplayName : SpeciesUpgradeCatalog.GetDisplayName(snapshot.Id);
            var effect = usingAuthoredRewardOptions && !string.IsNullOrWhiteSpace(snapshot.Description)
                ? snapshot.Description
                : DescribeRewardEffect(snapshot);
            if (usingExperimentalHerbivoreMutations && !usingAuthoredRewardOptions)
            {
                title = FormatHerbivoreMutationTitle(snapshot.Id, GetUpgradeLevel(snapshot.Id) + 1);
                effect = GetHerbivoreMutationDescription(snapshot.Id);
            }

            if (!usingAuthoredRewardOptions && coupledSpeciesResponsesEnabled
                && SpeciesUpgradeCatalog.TryGetCoupledResponse(playerSpecies, snapshot.Id, out var species, out var response))
            {
                var speciesName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(species.Value);
                effect += $"\n{speciesName} responds: {SpeciesUpgradeCatalog.GetDisplayName(response)}.";
            }

            var availability = usingAuthoredRewardOptions
                ? GetAuthoredRewardStatus(snapshot) : GetLegacyRewardStatus(rewardOptions[index]);
            return (title, effect, availability);
        }

        static string DescribeRewardEffect(SpeciesUpgradeSnapshot snapshot) => snapshot.PopulationToAdd > 0
            ? $"+{snapshot.PopulationToAdd} {snapshot.TargetSpecies.Value.ToUpperInvariant()}"
            : snapshot.PreContactAvoidanceChanceBonus > 0f
                ? $"+{snapshot.PreContactAvoidanceChanceBonus:P0} attack avoidance"
                : string.Join(", ", snapshot.Modifiers.Select(FormatModifierForDisplay));

        public string GetSelectedUpgradeSummary()
        {
            if (selectedUpgradeSnapshot != null)
            {
                if (usingExperimentalHerbivoreMutations
                    && selectedUpgradeAppliedToCurrentRun
                    && SpeciesUpgradeCatalog.IsExperimentalHerbivoreMutationId(selectedUpgradeSnapshot.Id))
                {
                    return FormatHerbivoreMutationChoice(
                        selectedUpgradeSnapshot.Id,
                        progression.GetUpgradeLevel(selectedUpgradeSnapshot.Id));
                }

                return FormatSnapshotSummary(selectedUpgradeSnapshot, selectedUpgradeAppliedToCurrentRun);
            }

            return selectedUpgrade == null
                ? "No upgrade selected."
                : $"{SpeciesUpgradeCatalog.GetDisplayName(selectedUpgrade.Id)} â€” legacy upgrade applied to the next run.";
        }
        public SpeciesPreviewState State => previewState;
        public bool WrapEdges => wrapEdges;
        public int GridWidth => width;
        public int GridHeight => height;
        public int BaseSeed => seed;
        public int MaximumPopulation => maxPopulation;
        public int MinimumPopulation => minPopulation;
        public float RunDurationSeconds => runTicks > 0
            ? (float)(runTicks * (double)stepInterval)
            : runDurationSeconds;
        public float StepInterval => stepInterval;
        public int RunTicks => runTicks > 0
            ? runTicks
            : CellularSimData.CalculateRunTicks(runDurationSeconds, stepInterval);
        public bool ContinuousPhasesEnabled => continuousPhasesEnabled;
        public int PhaseLengthTicks => phaseLengthTicks;
        public int ContinuousPhaseCount => ContinuousExpeditionPhaseCount;
        public bool JourneyActive => journeyActive;
        public JourneyMapAsset JourneyMap => journeyMap != null
            ? journeyMap.ResolveFor(SelectedScenario, playerSpecies) : null;
        public bool HasFieldDataTestJourney => fieldDataTestJourneyDefinition != null;
        public bool HasEditorFieldDataTestTrinket => Application.isEditor && fieldDataTestTrinket != null;
        public JourneyNodeAsset JourneyCurrentNode => journeyCurrentNode;
        public JourneyNodeAsset JourneyPendingNode => journeyPendingNode;
        public bool HasPendingJourneyTrinketOffer => pendingJourneyTrinketOffer != null;
        public JourneyPopulationEncounter OpenJourneyTrinketOffer => journeyPendingNode == null ? null : pendingJourneyTrinketOffer;
        public JourneyTrinketPurchaseReceipt JourneyTrinketPurchase { get; private set; }
        public JourneyTrinket EquippedJourneyTrinket => JourneyTrinketPurchase?.Trinket;
        const int TerrainUpgradeRewardIndex = 3;
        public int JourneyRewardOptionCount => journeyPendingNode?.Kind == JourneyNodeKind.Reward
            ? Math.Max(1, journeyRewardOptions.Length)
            : journeyPendingNode?.Kind == JourneyNodeKind.Condition ? 1
            : journeyPendingNode != null && journeyEncounters.TryGetValue(journeyPendingNode.NodeId, out var encounter)
                ? encounter.Kind == JourneyNodeKind.Refresh
                    ? TerrainUpgradeRewardIndex + (encounter.TerrainUpgrade == null ? 0 : 1)
                    : 2
                : 0;
        public string JourneyRewardTitle => journeyPendingNode != null && journeyEncounters.TryGetValue(journeyPendingNode.NodeId, out var title)
            ? title.Name : journeyPendingNode?.DisplayName ?? string.Empty;
        public string JourneyRewardDescription => journeyPendingNode != null && journeyEncounters.TryGetValue(journeyPendingNode.NodeId, out var description)
            ? description.Description : journeyPendingNode?.Description ?? string.Empty;
        public JourneyNodeAsset ChosenJourneyNode => chosenJourneyNode;
        public string ChosenJourneyNodeDisplayName => chosenJourneyNodeDisplayName;
        public SpeciesUpgradeSnapshot ActiveJourneyCondition => activeJourneyCondition;
        public int JourneyCycleIndex => !journeyActive || Run == null
            ? 1
            : Mathf.Clamp((Run.PhaseIndex - 1) / ContinuousExpeditionPhaseCount + 1,
                1, JourneyPrototypeCycleCount);
        public float PlantProbability => plantProbability;
        public float HerbivoreProbability => herbivoreProbability;
        public float CarnivoreProbability => carnivoreProbability;
        public int PlantStartingPopulation => plantStartingPopulation;
        public int HerbivoreStartingPopulation => herbivoreStartingPopulation;
        public int CarnivoreStartingPopulation => carnivoreStartingPopulation;
        public bool RandomizeSeedOnStart => randomizeSeedOnStart;
        public bool BevExperimentalFeaturesEnabled => bevExperimentalFeaturesEnabled;
        public float PlaybackSpeed => playbackSpeed;
        public bool TrySetPlaybackSpeed(float value)
        {
            if (value != 0.5f && value != 1f && value != 2f && value != 3f && value != 4f) return false;
            playbackSpeed = value;
            return true;
        }
        public int FoxAttackCooldownTicks => foxAttackCooldownTicks;
        public bool CoupledSpeciesResponsesEnabled => coupledSpeciesResponsesEnabled;
        public IReadOnlyDictionary<SpeciesId, SpeciesRules> ActiveSpeciesRules => rules;
        public IReadOnlyList<ScenarioDefinitionAsset> ScenarioOptions => scenarioOptions;
        public IReadOnlyList<SpeciesId> RosterSpecies => rosterSpecies;
        public IReadOnlyList<SpeciesId> PlayableSpecies => playableSpecies;
        public SpeciesId PlayerSpecies => playerSpecies;
        public int SelectedScenarioIndex => selectedScenarioIndex;
        public ScenarioDefinitionAsset SelectedScenario => GetSelectedScenario();
        public string SettingsMessage => settingsMessage ?? string.Empty;
        public string PhaseRewardMessage => phaseRewardMessage ?? string.Empty;
        public GenomeSimulationSnapshot ActiveGenomeSnapshot => activeGenomeSnapshot;
        public bool SettingsEditable => previewState == SpeciesPreviewState.Ready && !sessionStarted;

        public bool TrySetJourneyPrototypeEnabled(bool enabled)
        {
            if (!SettingsEditable)
            {
                return false;
            }

            journeyPrototypeEnabled = enabled;
            PrepareNextRun();
            return true;
        }

        public bool TryApplyLaunchRequest(SimulationLaunchRequest launch, out string validationMessage)
        {
            validationMessage = string.Empty;
            if (launch == null)
            {
                validationMessage = "A simulation launch request is required.";
                return false;
            }

            if (launch.ExtraStartingFox
                && (!string.Equals(launch.ScenarioId, "ForestEdge", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(launch.PlayerSpeciesId, "rabbit", StringComparison.OrdinalIgnoreCase)))
            {
                validationMessage = "One extra Fox is available for the Forest Edge Rabbit Journey.";
                return false;
            }

            randomizeSeedOnStart = false;
            seed = launch.Seed;
            launchWaterOverride = null;

            var scenarioIndex = -1;
            for (var index = 0; index < scenarioOptions.Count; index++)
            {
                var scenario = scenarioOptions[index];
                if (scenario != null
                    && string.Equals(scenario.name, launch.ScenarioId, StringComparison.OrdinalIgnoreCase))
                {
                    scenarioIndex = index;
                    break;
                }
            }

            if (scenarioIndex < 0)
            {
                validationMessage = $"Scenario '{launch.ScenarioId}' is not available in the Simulation scene.";
                settingsMessage = validationMessage;
                return false;
            }

            if (!TrySelectScenario(scenarioIndex, out validationMessage))
            {
                return false;
            }

            try
            {
                var waterData = SelectedScenario.CreateRuntimeData().WithLaunchWater(launch.ProceduralWaterOverride);
                if (waterData.ProceduralWater != null)
                    ProceduralWaterGenerator.Generate(waterData.Topology, waterData.ProceduralWater, launch.Seed);
                launchWaterOverride = launch.ProceduralWaterOverride?.Copy();
                wrapEdges = waterData.WrapEdges;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                validationMessage = $"The water selection could not be generated: {exception.Message}";
                settingsMessage = validationMessage;
                return false;
            }

            if (!TrySetPlayerSpecies(
                launch.PlayerSpeciesId,
                launch.ActiveGenomeSnapshot,
                out validationMessage))
            {
                return false;
            }

            if (!TryApplyLaunchUpgrades(launch.OrderedUpgradeSnapshots, out validationMessage))
            {
                return false;
            }

            if (launch.ExtraStartingFox)
            {
                extraStartingFox = true;
                PrepareNextRun();
                if (!Run.ExtraStartingFox)
                {
                    extraStartingFox = false;
                    validationMessage = "The Forest Edge opening has no capacity for the extra Fox.";
                    settingsMessage = validationMessage;
                    return false;
                }
            }

            settingsMessage = $"Launch accepted: {launch.ScenarioId} / {launch.PlayerSpeciesId} / seed {launch.Seed}.";
            return true;
        }

        bool TryApplyLaunchUpgrades(
            IReadOnlyList<SpeciesUpgradeSnapshot> upgrades,
            out string validationMessage)
        {
            validationMessage = string.Empty;
            if (upgrades == null || upgrades.Count == 0)
            {
                return true;
            }

            if (progression == null)
            {
                validationMessage = "The player progression is not ready for upgrade snapshots.";
                settingsMessage = validationMessage;
                return false;
            }

            // Validate the complete ordered loadout before mutating progression.
            // This keeps a malformed request from applying only its prefix.
            var plannedUpgradeIds = new HashSet<string>(progression.OrderedUpgradeIds, StringComparer.Ordinal);
            var plannedRules = progression.CurrentRules;
            foreach (var upgrade in upgrades)
            {
                if (upgrade == null)
                {
                    validationMessage = "Launch upgrade snapshots cannot contain null entries.";
                    settingsMessage = validationMessage;
                    return false;
                }

                if (upgrade.TargetSpecies != playerSpecies
                    || plannedUpgradeIds.Contains(upgrade.Id))
                {
                    validationMessage =
                        $"Upgrade '{upgrade.Id}' cannot be applied to species '{playerSpecies.Value}' or is duplicated.";
                    settingsMessage = validationMessage;
                    return false;
                }

                foreach (var prerequisiteId in upgrade.PrerequisiteUpgradeIds)
                {
                    if (!plannedUpgradeIds.Contains(prerequisiteId))
                    {
                        validationMessage =
                            $"Upgrade '{upgrade.Id}' requires '{prerequisiteId}' before it can be applied.";
                        settingsMessage = validationMessage;
                        return false;
                    }
                }

                foreach (var excludedId in upgrade.ExcludedUpgradeIds)
                {
                    if (plannedUpgradeIds.Contains(excludedId))
                    {
                        validationMessage =
                            $"Upgrade '{upgrade.Id}' conflicts with already selected upgrade '{excludedId}'.";
                        settingsMessage = validationMessage;
                        return false;
                    }
                }

                try
                {
                    plannedRules = upgrade.Apply(plannedRules);
                }
                catch (Exception exception) when (
                    exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is OverflowException)
                {
                    validationMessage = $"Upgrade '{upgrade.Id}' is invalid: {exception.Message}";
                    settingsMessage = validationMessage;
                    return false;
                }

                plannedUpgradeIds.Add(upgrade.Id);
            }

            foreach (var upgrade in upgrades)
            {
                if (!progression.TryApplyRunUpgrade(upgrade))
                {
                    validationMessage = $"Upgrade '{upgrade.Id}' cannot be applied to species '{playerSpecies.Value}'.";
                    settingsMessage = validationMessage;
                    return false;
                }

                appliedRunUpgrades.Add(upgrade);
            }

            var updatedRules = new Dictionary<SpeciesId, SpeciesRules>(rules)
            {
                [playerSpecies] = progression.CurrentRules,
            };
            rules = updatedRules;
            PrepareNextRun();
            return true;
        }

        public void BindSimulationHelper(Helper_Simulation helper)
        {
            if (helper == null)
            {
                throw new ArgumentNullException(nameof(helper));
            }

            if (ReferenceEquals(simulationHelper, helper))
            {
                return;
            }

            if (fieldDataJourneySession != null)
            {
                throw new InvalidOperationException(
                    "The simulation helper cannot be rebound while a Field Data journey session is attached.");
            }

            var existingRunner = simulationManager?.Runner;

            if (simulationHelper != null)
            {
                simulationHelper.RunCompleted -= HandleRunCompleted;
                simulationHelper.PhaseBoundaryReached -= HandlePhaseBoundaryReached;
            }

            if (simulationManager != null)
            {
                simulationManager.RunCompleted -= HandleRunCompleted;
                simulationManager.PhaseBoundaryReached -= HandlePhaseBoundaryReached;
                simulationManager = null;
            }

            simulationHelper = helper;
            simulationHelper.RunCompleted += HandleRunCompleted;
            simulationHelper.PhaseBoundaryReached += HandlePhaseBoundaryReached;
            if (existingRunner != null)
            {
                simulationHelper.SetRunner(existingRunner);
            }
        }

        public void ConfigureScenarioOptions(IReadOnlyList<ScenarioDefinitionAsset> options, int initialSelection = 0)
        {
            var wasUnconfigured = scenarioOptions.Count == 0;
            scenarioOptions = options == null
                ? new List<ScenarioDefinitionAsset>()
                : new List<ScenarioDefinitionAsset>(options);
            selectedScenarioIndex = Mathf.Clamp(initialSelection, -1, scenarioOptions.Count - 1);

            // CellularAutomataPrototypeRuntime may configure options from its
            // Awake before this component's Awake has initialized ruleDrafts.
            // Defer the reset until our own initialization in that case.
            if (ruleDrafts == null)
            {
                return;
            }

            if (previewState == SpeciesPreviewState.Ready && !sessionStarted)
            {
                ApplySelectedScenario();
                UseJourneyCadenceForMappedScenario();
                if (wasUnconfigured && savedSettingsLoaded)
                {
                    LoadSavedSettings();
                    UseJourneyCadenceForMappedScenario();
                }
                ResetToStart();
            }
        }

        public bool TrySelectScenario(int scenarioIndex, out string validationMessage)
        {
            validationMessage = string.Empty;
            if (!SettingsEditable)
            {
                validationMessage = "Scenarios can only be changed before a session starts.";
                settingsMessage = validationMessage;
                return false;
            }

            if (scenarioIndex < -1 || scenarioIndex >= scenarioOptions.Count)
            {
                validationMessage = "The selected scenario is not available.";
                settingsMessage = validationMessage;
                return false;
            }

            extraStartingFox = false;
            launchWaterOverride = null;
            selectedScenarioIndex = scenarioIndex;
            ApplySelectedScenario();
            UseJourneyCadenceForMappedScenario();
            ResetToStart();
            settingsMessage = SelectedScenario == null
                ? "Legacy defaults selected."
                : $"Scenario '{SelectedScenario.name}' selected.";
            return true;
        }

        public bool TrySetPlayerSpecies(string speciesKey, out string validationMessage)
        {
            return TrySetPlayerSpecies(speciesKey, activeGenomeSnapshot, out validationMessage);
        }

        public bool TrySetActiveGenomeBeforeJourney(
            GenomeSimulationSnapshot genomeSnapshot,
            out string validationMessage)
        {
            if (!SettingsEditable)
            {
                validationMessage = "The active Genome can only change before a journey starts.";
                return false;
            }

            return TrySetPlayerSpecies(playerSpeciesKey, genomeSnapshot, out validationMessage);
        }

        bool TrySetPlayerSpecies(
            string speciesKey,
            GenomeSimulationSnapshot requestedGenomeSnapshot,
            out string validationMessage)
        {
            validationMessage = string.Empty;
            if (!SettingsEditable)
            {
                validationMessage = "The player species can only be changed before a session starts.";
                settingsMessage = validationMessage;
                return false;
            }

            if (string.IsNullOrWhiteSpace(speciesKey))
            {
                validationMessage = "A player species is required.";
                settingsMessage = validationMessage;
                return false;
            }

            var selectedSpecies = new SpeciesId(speciesKey.Trim());
            var naturalRules = CreateRulesFromDrafts();
            if (!naturalRules.TryGetValue(selectedSpecies, out var selectedRules) || selectedRules.IsPlant)
            {
                validationMessage = $"The selected player species '{speciesKey}' is not playable in this scenario.";
                settingsMessage = validationMessage;
                return false;
            }

            var nextGenome = (requestedGenomeSnapshot ?? GenomeSimulationSnapshot.Empty)
                .IncludeSpecies(naturalRules.Keys);
            IReadOnlyDictionary<SpeciesId, SpeciesRules> nextRules;
            try
            {
                nextRules = nextGenome.ApplyToNaturalRules(naturalRules);
                nextGenome.ApplyToStartingPopulations(CreateSimulationData());
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException
                || exception is OverflowException)
            {
                validationMessage = $"The active Genome is invalid: {exception.Message}";
                settingsMessage = validationMessage;
                return false;
            }
            playerSpecies = selectedSpecies;
            playerSpeciesKey = selectedSpecies.Value;
            UseJourneyCadenceForMappedScenario();
            activeGenomeSnapshot = nextGenome;
            rules = nextRules;
            ResetExpeditionProgression(rules[playerSpecies]);
            PrepareNextRun();
            settingsMessage = $"Player species '{playerSpecies.Value}' selected.";
            validationMessage = settingsMessage;
            return true;
        }

        void Awake()
        {
            if (simulationHelper != null)
            {
                simulationHelper.RunCompleted += HandleRunCompleted;
                simulationHelper.PhaseBoundaryReached += HandlePhaseBoundaryReached;
            }
            else
            {
                simulationManager = new SimulationManager();
                simulationManager.RunCompleted += HandleRunCompleted;
                simulationManager.PhaseBoundaryReached += HandlePhaseBoundaryReached;
            }

            playerSpecies = new SpeciesId(string.IsNullOrWhiteSpace(playerSpeciesKey)
                ? SpeciesIds.Herbivore.Value
                : playerSpeciesKey);
            ruleDrafts = CreateRuleDrafts(SpeciesRuleDefaults.Create());
            bevExperimentalFeaturesEnabled = true;
            ApplySelectedScenario();
            LoadSavedSettings();
            UseJourneyCadenceForMappedScenario();
            savedSettingsLoaded = true;
            ResetToStart();
        }

        void UseJourneyCadenceForMappedScenario()
        {
            if (journeyPrototypeEnabled
                && JourneyMap != null
                && JourneyMap.AppliesTo(SelectedScenario, playerSpecies))
            {
                continuousPhasesEnabled = true;
            }
        }

        void Update()
        {
            if (simulationHelper != null)
            {
                simulationHelper.Advance(Time.deltaTime * playbackSpeed);
            }
            else
            {
                simulationManager?.Advance(Time.deltaTime * playbackSpeed);
            }
        }

        void OnDestroy()
        {
            DisposeFieldDataJourneySession();
            if (simulationManager != null)
            {
                simulationManager.RunCompleted -= HandleRunCompleted;
                simulationManager.PhaseBoundaryReached -= HandlePhaseBoundaryReached;
            }

            if (simulationHelper != null)
            {
                simulationHelper.RunCompleted -= HandleRunCompleted;
                simulationHelper.PhaseBoundaryReached -= HandlePhaseBoundaryReached;
            }
        }

        void HandlePhaseBoundaryReached(SimulationRunState run)
        {
            if (fieldDataJourneySession != null)
            {
                return;
            }

            if (continuousPhasesEnabled
                && run != null
                && run.Status == SimulationRunStatus.AwaitingDecision)
            {
                if (lastSettledPhaseIndex == run.PhaseIndex)
                {
                    return;
                }

                var phaseResult = SimulationRunResults.Create(run);
                var fieldDataEarned = phaseResult.CurrencyEarned;
                if (journeyActive && run.PhaseIndex <= ContinuousExpeditionPhaseCount)
                {
                    pendingFirstSimulationFieldData += fieldDataEarned;
                    fieldDataEarned = run.PhaseIndex == ContinuousExpeditionPhaseCount
                        ? pendingFirstSimulationFieldData
                        : 0;
                    if (run.PhaseIndex == ContinuousExpeditionPhaseCount)
                    {
                        pendingFirstSimulationFieldData = 0;
                    }
                }

                progression?.AddCurrency(fieldDataEarned);
                lastSettledPhaseIndex = run.PhaseIndex;
                phaseDecisionCommitted = false;
                phaseRewardMessage = FormatPhaseDecisionSummary(run, fieldDataEarned);
                if (journeyActive && run.PhaseIndex == ContinuousExpeditionPhaseCount)
                {
                    previewState = SpeciesPreviewState.JourneyDecision;
                    return;
                }

                PrepareRewardOptions();
                previewState = SpeciesPreviewState.PhaseDecision;
            }
        }

        void HandleRunCompleted(SimulationRunState run)
        {
            if (fieldDataJourneySession != null)
            {
                return;
            }

            if (rewardGranted)
            {
                return;
            }

            var isExpedition = continuousPhasesEnabled && run?.SupportsContinuation == true;
            var playerPopulation = run != null && run.PopulationHistory.Count > 0
                ? run.PopulationHistory[run.PopulationHistory.Count - 1].GetCount(run.PlayerSpeciesId)
                : 0;
            lastExpeditionFailed = isExpedition && playerPopulation == 0;
            lastRunEndedEarly = run != null
                && !lastExpeditionFailed
                && run.Tick < run.TargetTicks;
            var forfeitsRewards = lastExpeditionFailed
                || lastRunEndedEarly
                || endingByPlayer;
            lastRunRewardsEligible = !forfeitsRewards;
            result = SimulationRunResults.Create(run, rewardsEligible: !forfeitsRewards);
            rewardGranted = true;
            // Permanent progression currently has a Rabbit catalog. Other proof
            // routes keep their Field Data for the expedition without depositing it.
            var settleJourneyWallet = journeyActive && isExpedition && permanentResults != null
                && FieldDataPermanentProgressionDefinition.CreateStarter().Catalog.TryGetSpeciesMap(run.PlayerSpeciesId, out _);
            if (forfeitsRewards)
            {
                var lost = progression?.Currency ?? 0;
                if (lost > 0)
                {
                    progression.TrySpend(lost);
                }
                if (settleJourneyWallet)
                    permanentResults.ShowFailure(runCompletionId, run.PlayerSpeciesId, lost);
            }
            else
            {
                progression?.AddCurrency(result.CurrencyEarned);
                if (settleJourneyWallet)
                    permanentResults.ShowSuccess(runCompletionId, run.PlayerSpeciesId, progression.Currency);
            }
            RunCompleted?.Invoke(this, run);

            // Continuous runs only offer upgrades at phase boundaries. A
            // terminal result must not fall back into the legacy reward flow.
            if ((continuousPhasesEnabled && run?.SupportsContinuation == true)
                || forfeitsRewards)
            {
                rewardMessage = string.Empty;
                previewState = SpeciesPreviewState.Results;
                return;
            }

            PrepareRewardOptions();
            previewState = SpeciesPreviewState.Rewards;
        }

        public void BindGenomeLaunchSource(Func<GenomeSimulationSnapshot> source)
        {
            genomeLaunchSource = source;
        }

        public void StartSimulation()
        {
            if (!CanLeavePermanentResults) return;
            if (Run != null && Run.Status == SimulationRunStatus.Ready)
            {
                var refreshProfileGenome = !sessionStarted && genomeLaunchSource != null;
                if (!sessionStarted
                    && (refreshProfileGenome || launchWaterOverride != null || !(journeyActive && journeyCurrentNode?.Kind == JourneyNodeKind.Simulation
                        && journeyCurrentNode.Row == 1)))
                {
                    var openingJourneyNode = (refreshProfileGenome || launchWaterOverride != null) && journeyActive && journeyCurrentNode?.Row == 1
                        ? journeyCurrentNode : null;
                    var openingVisitedNodes = openingJourneyNode == null ? null : journeyVisitedNodeIds.ToArray();
                    if (refreshProfileGenome)
                    {
                        try
                        {
                            var natural = CreateRulesFromDrafts();
                            var captured = genomeLaunchSource().IncludeSpecies(natural.Keys);
                            var effective = captured.ApplyToNaturalRules(natural);
                            captured.ApplyToStartingPopulations(CreateSimulationData());
                            activeGenomeSnapshot = captured;
                            rules = effective;
                        }
                        catch (Exception exception) when (exception is ArgumentException
                            || exception is InvalidOperationException || exception is OverflowException)
                        {
                            settingsMessage = "Genome launch rejected: " + exception.Message;
                            return;
                        }
                    }
                    else if (SelectedScenario == null)
                    {
                        rules = activeGenomeSnapshot.ApplyToNaturalRules(CreateRulesFromDrafts());
                    }

                    var startingUpgrades = progression?.AppliedRunUpgrades.ToArray()
                        ?? Array.Empty<SpeciesUpgradeSnapshot>();
                    var startingRules = startingUpgrades.Length > 0 && !refreshProfileGenome
                        ? progression.Definition.Rules
                        : rules[playerSpecies];
                    var standaloneCurrency = !journeyActive && fieldDataJourneyDefinition == null
                        ? progression?.Currency ?? 0 : 0;
                    ResetExpeditionProgression(startingRules);
                    progression.AddCurrency(standaloneCurrency);
                    journeyStartingUpgrades.Clear();
                    foreach (var upgrade in startingUpgrades)
                    {
                        if (!progression.TryApplyRunUpgrade(upgrade))
                        {
                            throw new InvalidOperationException(
                                $"Starting upgrade '{upgrade.Id}' could not be restored for the journey.");
                        }

                        journeyStartingUpgrades.Add(upgrade);
                        appliedRunUpgrades.Add(upgrade);
                    }

                    rules = new Dictionary<SpeciesId, SpeciesRules>(rules)
                    {
                        [playerSpecies] = progression.CurrentRules,
                    };
                    runNumber = 0;
                    PrepareNextRun();
                    if (openingJourneyNode != null)
                    {
                        // Re-seeding at first start must retain the opening map choice.
                        journeyCurrentNode = openingJourneyNode;
                        foreach (var id in openingVisitedNodes) journeyVisitedNodeIds.Add(id);
                    }
                }

                if (fieldDataJourneyDefinition != null)
                {
                    var manager = simulationHelper != null ? simulationHelper.Manager : simulationManager;
                    fieldDataJourneySession = new FieldDataJourneySession(
                        fieldDataJourneyDefinition,
                        manager,
                        progression,
                        fieldDataJourneyTrinket);
                    if (!fieldDataJourneySession.SetOrdinaryRewardPool(CreateFieldDataOrdinaryRewardPool()))
                        throw new InvalidOperationException("The Field Data ordinary reward pool could not be configured before journey start.");
                    fieldDataJourneySession.StateChanged += HandleFieldDataJourneyStateChanged;
                    if (!fieldDataJourneySession.Begin())
                    {
                        DisposeFieldDataJourneySession();
                        throw new InvalidOperationException("The Field Data journey could not start its prepared simulation run.");
                    }
                }
                else if (simulationHelper != null)
                {
                    simulationHelper.StartRun();
                }
                else
                {
                    simulationManager.Start();
                }
                sessionStarted = true;
                previewState = SpeciesPreviewState.Running;
                ExportRunDiagnostics();
            }
        }

        SpeciesUpgradeSnapshot[] CreateFieldDataOrdinaryRewardPool()
        {
            var pool = SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(playerSpecies, authoredRewardOptions, mutationResearch);
            if (!mutationResearchFromProfile || mutationRankLimit == null || progression == null) return pool;
            return pool.Where(upgrade => progression.GetUpgradeLevel(upgrade.Id) < mutationRankLimit(upgrade.Id)).ToArray();
        }

        /// <summary>Opts this preview into the approved Field Data route before its first run starts.</summary>
        public bool TryConfigureFieldDataJourney(
            FieldDataJourneyDefinition definition,
            out string validationMessage,
            JourneyTrinket trinket = null)
        {
            validationMessage = string.Empty;
            if (definition == null)
            {
                validationMessage = "A validated Field Data journey definition is required.";
            }
            else if (previewState != SpeciesPreviewState.Ready || sessionStarted || fieldDataJourneySession != null)
            {
                validationMessage = "A Field Data journey can only be configured before the simulation starts.";
            }
            else if (!string.Equals(definition.SelectedSpeciesId, playerSpecies.Value, StringComparison.Ordinal))
            {
                validationMessage = "The Field Data definition must match the selected player species.";
            }
            else if (SelectedScenario == null
                || !string.Equals(definition.ScenarioId, SelectedScenario.name, StringComparison.OrdinalIgnoreCase))
            {
                validationMessage = "The Field Data definition must match the selected simulation scenario.";
            }

            if (!string.IsNullOrEmpty(validationMessage))
            {
                settingsMessage = validationMessage;
                return false;
            }

            var preparedGenome = activeGenomeSnapshot;
            fieldDataJourneyDefinition = definition;
            fieldDataJourneyTrinket = trinket;
            continuousPhasesEnabled = true;
            phaseLengthTicks = definition.RoundLength;
            ResetToStart();
            if (!TrySetActiveGenomeBeforeJourney(preparedGenome, out validationMessage)) return false;
            settingsMessage = "Field Data journey configured; the prepared run will retain one 18-round simulation session.";
            return true;
        }

        public bool TryConfigureFieldDataTestJourney(out string validationMessage)
        {
            if (fieldDataTestJourneyDefinition == null)
            {
                validationMessage = "The Field Data test route has not been assigned to this simulation entry.";
                return false;
            }
            if (!fieldDataTestJourneyDefinition.TryResolve(out var definition, out validationMessage))
                return false;

            JourneyTrinket trinket = null;
            if (HasEditorFieldDataTestTrinket && !fieldDataTestTrinket.TryResolve(out trinket, out validationMessage))
            {
                settingsMessage = validationMessage;
                return false;
            }

            return TryConfigureFieldDataJourney(definition, out validationMessage, trinket);
        }

        public bool AbandonFieldDataJourney()
        {
            return fieldDataJourneySession != null && fieldDataJourneySession.Abandon();
        }

        void HandleFieldDataJourneyStateChanged(FieldDataJourneySession session)
        {
            if (!ReferenceEquals(session, fieldDataJourneySession))
            {
                return;
            }

            switch (session.State)
            {
                case FieldDataJourneyFlowState.Running:
                    previewState = SpeciesPreviewState.Running;
                    ExportRunDiagnostics();
                    break;
                case FieldDataJourneyFlowState.RoundDecision:
                    previewState = SpeciesPreviewState.FieldDataRoundDecision;
                    break;
                case FieldDataJourneyFlowState.Shop:
                    previewState = SpeciesPreviewState.FieldDataShop;
                    break;
                case FieldDataJourneyFlowState.Succeeded:
                case FieldDataJourneyFlowState.Failed:
                    if (session.State == FieldDataJourneyFlowState.Succeeded)
                        permanentResults?.ShowSuccess(runCompletionId, session.Run.PlayerSpeciesId, session.AvailableFieldData);
                    else
                        permanentResults?.ShowFailure(runCompletionId, session.Run.PlayerSpeciesId, session.FieldDataLostOnFailure);
                    result = SimulationRunResults.Create(session.Run, rewardsEligible: session.State == FieldDataJourneyFlowState.Succeeded);
                    lastExpeditionFailed = session.State == FieldDataJourneyFlowState.Failed;
                    previewState = SpeciesPreviewState.Results;
                    break;
            }
        }

        void DisposeFieldDataJourneySession()
        {
            if (fieldDataJourneySession == null)
            {
                return;
            }

            fieldDataJourneySession.StateChanged -= HandleFieldDataJourneyStateChanged;
            fieldDataJourneySession.Dispose();
            fieldDataJourneySession = null;
        }

        public bool TryApplyGlobalSettings(
            string widthValue,
            string heightValue,
            string seedValue,
            string maximumPopulationValue,
            string minimumPopulationValue,
            string runDurationValue,
            string stepIntervalValue,
            string plantProbabilityValue,
            string herbivoreProbabilityValue,
            string carnivoreProbabilityValue,
            bool randomizeSeed,
            out string validationMessage)
        {
            return TryApplyGlobalSettingsCore(
                widthValue,
                heightValue,
                seedValue,
                maximumPopulationValue,
                minimumPopulationValue,
                runDurationValue,
                stepIntervalValue,
                plantProbabilityValue,
                herbivoreProbabilityValue,
                carnivoreProbabilityValue,
                randomizeSeed,
                runWindowIsTicks: false,
                out validationMessage);
        }

        public bool TryApplyGlobalSettingsForTicks(
            string widthValue,
            string heightValue,
            string seedValue,
            string maximumPopulationValue,
            string minimumPopulationValue,
            string runTicksValue,
            string stepIntervalValue,
            string plantProbabilityValue,
            string herbivoreProbabilityValue,
            string carnivoreProbabilityValue,
            bool randomizeSeed,
            out string validationMessage)
        {
            return TryApplyGlobalSettingsCore(
                widthValue,
                heightValue,
                seedValue,
                maximumPopulationValue,
                minimumPopulationValue,
                runTicksValue,
                stepIntervalValue,
                plantProbabilityValue,
                herbivoreProbabilityValue,
                carnivoreProbabilityValue,
                randomizeSeed,
                runWindowIsTicks: true,
                out validationMessage);
        }

        public bool TryApplyGlobalSettingsForTicksWithStartingPopulations(
            string widthValue,
            string heightValue,
            string seedValue,
            string maximumPopulationValue,
            string minimumPopulationValue,
            string runTicksValue,
            string stepIntervalValue,
            string plantProbabilityValue,
            string herbivoreProbabilityValue,
            string carnivoreProbabilityValue,
            bool randomizeSeed,
            string plantStartingPopulationValue,
            string herbivoreStartingPopulationValue,
            string carnivoreStartingPopulationValue,
            out string validationMessage)
        {
            return TryApplyGlobalSettingsCore(
                widthValue,
                heightValue,
                seedValue,
                maximumPopulationValue,
                minimumPopulationValue,
                runTicksValue,
                stepIntervalValue,
                plantProbabilityValue,
                herbivoreProbabilityValue,
                carnivoreProbabilityValue,
                randomizeSeed,
                runWindowIsTicks: true,
                out validationMessage,
                plantStartingPopulationValue,
                herbivoreStartingPopulationValue,
                carnivoreStartingPopulationValue);
        }

        bool TryApplyGlobalSettingsCore(
            string widthValue,
            string heightValue,
            string seedValue,
            string maximumPopulationValue,
            string minimumPopulationValue,
            string runWindowValue,
            string stepIntervalValue,
            string plantProbabilityValue,
            string herbivoreProbabilityValue,
            string carnivoreProbabilityValue,
            bool randomizeSeed,
            bool runWindowIsTicks,
            out string validationMessage,
            string plantStartingPopulationValue = null,
            string herbivoreStartingPopulationValue = null,
            string carnivoreStartingPopulationValue = null)
        {
            validationMessage = string.Empty;
            if (previewState != SpeciesPreviewState.Ready || sessionStarted)
            {
                validationMessage = "Settings can only be changed before a session starts.";
                settingsMessage = validationMessage;
                return false;
            }

            var parsedWidth = 0;
            var parsedHeight = 0;
            var parsedSeed = 0;
            var parsedMaximumPopulation = 0;
            var parsedMinimumPopulation = 0;
            var parsedRunTicks = 0;
            var parsedRunDuration = 0f;
            var parsedStepInterval = 0f;
            var parsedPlantProbability = 0f;
            var parsedHerbivoreProbability = 0f;
            var parsedCarnivoreProbability = 0f;
            var parsedPlantStartingPopulation = 0;
            var parsedHerbivoreStartingPopulation = 0;
            var parsedCarnivoreStartingPopulation = 0;
            var hasStartingPopulationValues = plantStartingPopulationValue != null
                || herbivoreStartingPopulationValue != null
                || carnivoreStartingPopulationValue != null;
            if (!TryParseInt(widthValue, "Grid width", out parsedWidth)
                || !TryParseInt(heightValue, "Grid height", out parsedHeight)
                || !TryParseInt(seedValue, "Base seed", out parsedSeed)
                || !TryParseInt(maximumPopulationValue, "Maximum population", out parsedMaximumPopulation)
                || !TryParseInt(minimumPopulationValue, "Minimum population", out parsedMinimumPopulation)
                || (runWindowIsTicks
                    ? !TryParseInt(runWindowValue, "Run ticks", out parsedRunTicks)
                    : !TryParseFloat(runWindowValue, "Run duration", out parsedRunDuration))
                || !TryParseFloat(stepIntervalValue, "Step interval", out parsedStepInterval)
                || !TryParseFloat(plantProbabilityValue, "Plant probability", out parsedPlantProbability)
                || !TryParseFloat(herbivoreProbabilityValue, "Herbivore probability", out parsedHerbivoreProbability)
                || !TryParseFloat(carnivoreProbabilityValue, "Carnivore probability", out parsedCarnivoreProbability)
                || (hasStartingPopulationValues
                    && (plantStartingPopulationValue == null
                        || herbivoreStartingPopulationValue == null
                        || carnivoreStartingPopulationValue == null
                        || !TryParseInt(plantStartingPopulationValue, "Plant starting population", out parsedPlantStartingPopulation)
                        || !TryParseInt(herbivoreStartingPopulationValue, "Herbivore starting population", out parsedHerbivoreStartingPopulation)
                        || !TryParseInt(carnivoreStartingPopulationValue, "Carnivore starting population", out parsedCarnivoreStartingPopulation))))
            {
                validationMessage = settingsMessage;
                return false;
            }

            if (hasStartingPopulationValues
                && (parsedPlantStartingPopulation < 0
                    || parsedHerbivoreStartingPopulation < 0
                    || parsedCarnivoreStartingPopulation < 0))
            {
                validationMessage = "Starting populations cannot be negative.";
                settingsMessage = validationMessage;
                return false;
            }

            var nextWidth = Mathf.Max(1, parsedWidth);
            var nextHeight = Mathf.Max(1, parsedHeight);
            var scenarioData = SelectedScenario?.CreateRuntimeData();
            var hasFixedLayout = scenarioData?.Topology is MapTopology;
            if (hasFixedLayout && (nextWidth != scenarioData.Width || nextHeight != scenarioData.Height))
            {
                validationMessage = $"The selected map has fixed dimensions ({scenarioData.Width} x {scenarioData.Height}). Change its size in the scenario asset.";
                settingsMessage = validationMessage;
                return false;
            }

            var nextMaximumPopulation = Mathf.Max(0, parsedMaximumPopulation);
            var nextStepInterval = Mathf.Max(0.01f, parsedStepInterval);
            var nextRunTicks = runWindowIsTicks ? Mathf.Max(1, parsedRunTicks) : 0;
            var nextRunDuration = runWindowIsTicks
                ? (float)(nextRunTicks * (double)nextStepInterval)
                : Mathf.Max(1f, parsedRunDuration);
            if (runWindowIsTicks)
            {
                if (float.IsNaN(nextRunDuration) || float.IsInfinity(nextRunDuration))
                {
                    validationMessage = "Run ticks and step interval produce an invalid run duration.";
                    settingsMessage = validationMessage;
                    return false;
                }
            }

            var totalStartingPopulation = hasStartingPopulationValues
                ? (long)parsedPlantStartingPopulation
                    + parsedHerbivoreStartingPopulation
                    + parsedCarnivoreStartingPopulation
                : startingPopulationOverrideEnabled
                    ? (long)plantStartingPopulation
                        + herbivoreStartingPopulation
                        + carnivoreStartingPopulation
                    : 0L;
            if (scenarioData != null
                && ((hasStartingPopulationValues && totalStartingPopulation == 0)
                    || (!hasStartingPopulationValues && !startingPopulationOverrideEnabled)))
            {
                foreach (var population in scenarioData.StartingPopulations.Values)
                {
                    totalStartingPopulation += population;
                }
            }

            var capacity = hasFixedLayout ? scenarioData.Topology.CellCount : (long)nextWidth * nextHeight;
            if (totalStartingPopulation > capacity)
            {
                validationMessage = "Starting populations cannot exceed the grid capacity.";
                settingsMessage = validationMessage;
                return false;
            }

            if (nextMaximumPopulation > 0 && totalStartingPopulation > nextMaximumPopulation)
            {
                validationMessage = $"Starting populations total {totalStartingPopulation} cannot exceed maximum population {nextMaximumPopulation}.";
                settingsMessage = validationMessage;
                return false;
            }

            if (hasStartingPopulationValues || startingPopulationOverrideEnabled)
            {
                var plantPopulation = hasStartingPopulationValues
                    ? parsedPlantStartingPopulation : plantStartingPopulation;
                var rabbitPopulation = hasStartingPopulationValues
                    ? parsedHerbivoreStartingPopulation : herbivoreStartingPopulation;
                var foxPopulation = hasStartingPopulationValues
                    ? parsedCarnivoreStartingPopulation : carnivoreStartingPopulation;
                if (!TryValidateSpeciesPopulation(SpeciesIds.Plant, plantPopulation, out validationMessage)
                    || !TryValidateSpeciesPopulation(SpeciesIds.Herbivore, rabbitPopulation, out validationMessage)
                    || !TryValidateSpeciesPopulation(SpeciesIds.Carnivore, foxPopulation, out validationMessage))
                {
                    settingsMessage = validationMessage;
                    return false;
                }
            }

            width = nextWidth;
            height = nextHeight;
            seed = parsedSeed;
            maxPopulation = nextMaximumPopulation;
            minPopulation = Mathf.Max(0, parsedMinimumPopulation);
            stepInterval = nextStepInterval;
            runTicks = nextRunTicks;
            runDurationSeconds = nextRunDuration;
            plantProbability = Mathf.Clamp01(parsedPlantProbability);
            herbivoreProbability = Mathf.Clamp01(parsedHerbivoreProbability);
            carnivoreProbability = Mathf.Clamp01(parsedCarnivoreProbability);
            if (hasStartingPopulationValues)
            {
                var configuredStartingPopulation = (long)parsedPlantStartingPopulation
                    + parsedHerbivoreStartingPopulation
                    + parsedCarnivoreStartingPopulation;

                plantStartingPopulation = parsedPlantStartingPopulation;
                herbivoreStartingPopulation = parsedHerbivoreStartingPopulation;
                carnivoreStartingPopulation = parsedCarnivoreStartingPopulation;
                startingPopulationOverrideEnabled = configuredStartingPopulation > 0;
                if (!startingPopulationOverrideEnabled && scenarioData != null)
                {
                    plantStartingPopulation = GetStartingPopulation(scenarioData, SpeciesIds.Plant, SpeciesRole.Plant);
                    herbivoreStartingPopulation = GetStartingPopulation(scenarioData, SpeciesIds.Herbivore, SpeciesRole.Herbivore);
                    carnivoreStartingPopulation = GetStartingPopulation(scenarioData, SpeciesIds.Carnivore, SpeciesRole.Carnivore);
                }
            }
            randomizeSeedOnStart = randomizeSeed;
            settingsMessage = hasStartingPopulationValues
                ? startingPopulationOverrideEnabled
                    ? $"Settings applied to the next run. Starting populations: plant {plantStartingPopulation}, herbivore {herbivoreStartingPopulation}, carnivore {carnivoreStartingPopulation}."
                    : "Settings applied to the next run. Starting populations use the selected scenario defaults."
                : "Global settings applied to the next run.";
            PrepareNextRun();
            validationMessage = settingsMessage;
            return true;
        }

        public bool TryApplyWrapEdges(bool enabled, out string validationMessage)
        {
            validationMessage = "Wrapping can only be changed before a session starts.";
            if (!SettingsEditable) return false;
            wrapEdges = enabled;
            ResetToStart();
            validationMessage = enabled ? "Grid edges connected." : "Grid edges bounded.";
            return true;
        }

        public bool TryApplyContinuousPhases(
            bool enabled,
            string phaseLengthValue,
            out string validationMessage)
        {
            validationMessage = string.Empty;
            if (!SettingsEditable)
            {
                validationMessage = "Continuous phases can only be changed before a session starts.";
                settingsMessage = validationMessage;
                return false;
            }

            if (!enabled)
            {
                continuousPhasesEnabled = false;
                settingsMessage = "Continuous phases disabled; runs use the normal terminal flow.";
                validationMessage = settingsMessage;
                return true;
            }

            if (!TryParseInt(phaseLengthValue, "Phase length", out var parsedPhaseLength))
            {
                validationMessage = settingsMessage;
                return false;
            }

            if (parsedPhaseLength <= 0)
            {
                validationMessage = "Phase length must be greater than zero.";
                settingsMessage = validationMessage;
                return false;
            }

            var phaseLimit = ContinuousExpeditionPhaseCount
                * (journeyPrototypeEnabled
                    && JourneyMap != null && JourneyMap.AppliesTo(SelectedScenario, playerSpecies)
                    ? JourneyPrototypeCycleCount : 1);
            if (parsedPhaseLength > int.MaxValue / phaseLimit)
            {
                validationMessage = "Phase length is too large for this expedition.";
                settingsMessage = validationMessage;
                return false;
            }

            continuousPhasesEnabled = true;
            phaseLengthTicks = parsedPhaseLength;
            settingsMessage = $"Continuous phases enabled: {phaseLimit} phases, decision every {phaseLengthTicks} ticks.";
            validationMessage = settingsMessage;
            return true;
        }

        public bool TryApplyExperimentalFeatures(
            bool enabled,
            string foxAttackCooldownValue,
            out string validationMessage)
        {
            return TryApplyExperimentalFeatures(
                enabled,
                false,
                foxAttackCooldownValue,
                out validationMessage);
        }

        public bool TryApplyExperimentalFeatures(
            bool enabled,
            bool coupledResponsesEnabled,
            string foxAttackCooldownValue,
            out string validationMessage)
        {
            validationMessage = string.Empty;
            if (!SettingsEditable)
            {
                validationMessage = "Experimental features can only be changed before a session starts.";
                settingsMessage = validationMessage;
                return false;
            }

            if (!TryParseInt(foxAttackCooldownValue, "Fox attack cooldown", out var parsedCooldown))
            {
                validationMessage = settingsMessage;
                return false;
            }

            if (parsedCooldown < 0)
            {
                validationMessage = "Fox attack cooldown must be zero or greater.";
                settingsMessage = validationMessage;
                return false;
            }

            // The Bev player path is now the default and has no UI opt-out.
            bevExperimentalFeaturesEnabled = true;
            foxAttackCooldownTicks = parsedCooldown;
            coupledSpeciesResponsesEnabled = enabled && coupledResponsesEnabled;
            lastExperimentalUpgradeId = null;
            experimentalOfferRotation = 0;
            rewardOptions = LegacyRewardOptions;
            settingsMessage = $"Bev features enabled: opposed-roll combat, species stat lines, shared Rabbit skills, fox cooldown {foxAttackCooldownTicks} ticks, coupled responses {(coupledSpeciesResponsesEnabled ? "on" : "off")}.";
            // StartSimulation prepares the pending run after all setup fields are applied.
            validationMessage = settingsMessage;
            return true;
        }

        public SpeciesRuleEditValues GetSpeciesRuleEditValues(SpeciesId species)
        {
            if (!ruleDrafts.TryGetValue(species, out var draft))
            {
                throw new ArgumentOutOfRangeException(nameof(species), species, "Unknown species.");
            }

            return new SpeciesRuleEditValues
            {
                MovementEnabled = draft.MovementEnabled,
                MovementSpeed = FormatFloat(draft.MovementSpeed),
                MovementPattern = (int)draft.MovementPattern,
                AttackEnabled = draft.AttackEnabled,
                AttackAmount = draft.AttackAmount.ToString(CultureInfo.InvariantCulture),
                AttackPattern = (int)draft.AttackPattern,
                BlockAmount = draft.BlockAmount.ToString(CultureInfo.InvariantCulture),
                BlockPattern = (int)draft.BlockPattern,
                DietTarget = (int)draft.DietTarget,
                DietPattern = (int)draft.DietPattern,
                ReproductionPattern = (int)draft.ReproductionPattern,
                ReproductionEnabled = draft.ReproductionEnabled,
                ReproductionChance = FormatFloat(draft.ReproductionChance),
                ReproductionNeighborCount = draft.ReproductionNeighborCount.ToString(CultureInfo.InvariantCulture),
                ReproductionFoodRequired = draft.ReproductionFoodRequired.ToString(CultureInfo.InvariantCulture),
                MaxReproductionGroupSize = draft.MaxReproductionGroupSize.ToString(CultureInfo.InvariantCulture),
                StartingEnergy = draft.StartingEnergy.ToString(CultureInfo.InvariantCulture),
                MaximumEnergy = draft.MaximumEnergy.ToString(CultureInfo.InvariantCulture),
                LitterMinimum = draft.LitterMinimum.ToString(CultureInfo.InvariantCulture),
                LitterMaximum = draft.LitterMaximum.ToString(CultureInfo.InvariantCulture),
                ForageBelowEnergy = draft.ForageBelowEnergy.ToString(CultureInfo.InvariantCulture),
                EnergyValue = draft.EnergyValue.ToString(CultureInfo.InvariantCulture),
                Metabolism = draft.Metabolism.ToString(CultureInfo.InvariantCulture),
                VisionRange = draft.VisionRange.ToString(CultureInfo.InvariantCulture),
                Intelligence = draft.Intelligence.ToString(CultureInfo.InvariantCulture),
                WiltEnabled = draft.WiltEnabled,
                WiltChance = FormatFloat(draft.WiltChance),
                CrowdingMetabolismMultiplier = draft.CrowdingMetabolismMultiplier.ToString(CultureInfo.InvariantCulture),
                StartingFoodReserve = FormatFloat(draft.StartingFoodReserve),
                SeedDropEnabled = draft.SeedDropEnabled,
                SeedDropChance = FormatFloat(draft.SeedDropChance),
            };
        }

        public bool TryApplySpeciesRuleEditValues(
            SpeciesId species,
            SpeciesRuleEditValues values,
            out string validationMessage)
        {
            validationMessage = string.Empty;
            if (previewState != SpeciesPreviewState.Ready || sessionStarted)
            {
                validationMessage = "Species rules can only be changed before a session starts.";
                settingsMessage = validationMessage;
                return false;
            }

            if (values == null || !ruleDrafts.TryGetValue(species, out var draft))
            {
                validationMessage = "The selected species is not available.";
                settingsMessage = validationMessage;
                return false;
            }

            if (!TryParseFloat(values.MovementSpeed, "Movement speed", out var movementSpeed)
                || !TryParseInt(values.AttackAmount, "Attack amount", out var attackAmount)
                || !TryParseInt(values.BlockAmount, "Block amount", out var blockAmount)
                || !TryParseFloat(values.ReproductionChance, "Reproduction chance", out var reproductionChance)
                || !TryParseInt(values.ReproductionNeighborCount, "Nearby mate requirement", out var reproductionNeighborCount)
                || !TryParseInt(values.ReproductionFoodRequired, "Energy transferred to offspring", out var reproductionFoodRequired)
                || !TryParseInt(values.MaxReproductionGroupSize, "Maximum group size", out var maxReproductionGroupSize)
                || !TryParseInt(values.StartingEnergy, "Starting energy", out var startingEnergy)
                || !TryParseInt(values.MaximumEnergy, "Maximum energy", out var maximumEnergy)
                || !TryParseInt(values.LitterMinimum, "Minimum litter size", out var litterMinimum)
                || !TryParseInt(values.LitterMaximum, "Maximum litter size", out var litterMaximum)
                || !TryParseInt(values.ForageBelowEnergy, "Forage energy threshold", out var forageBelowEnergy)
                || !TryParseInt(values.EnergyValue, "Energy value", out var energyValue)
                || !TryParseInt(values.Metabolism, "Metabolism", out var metabolism)
                || !TryParseInt(values.VisionRange, "Vision range", out var visionRange)
                || !TryParseInt(values.Intelligence, "Intelligence", out var intelligence)
                || !TryParseFloat(values.WiltChance, "Wilt chance", out var wiltChance)
                || !TryParseInt(values.CrowdingMetabolismMultiplier, "Crowding metabolism multiplier", out var crowdingMetabolismMultiplier)
                || !TryParseFloat(values.StartingFoodReserve, "Starting food reserve", out var startingFoodReserve)
                || !TryParseFloat(values.SeedDropChance, "Seed drop chance", out var seedDropChance))
            {
                validationMessage = settingsMessage;
                return false;
            }

            draft.MovementEnabled = values.MovementEnabled;
            draft.MovementSpeed = Mathf.Max(0f, movementSpeed);
            draft.MovementSpeedText = FormatFloat(draft.MovementSpeed);
            draft.MovementPattern = (PatternPreset)Mathf.Clamp(values.MovementPattern, 0, 1);
            draft.AttackEnabled = values.AttackEnabled;
            draft.AttackAmount = Mathf.Max(0, attackAmount);
            draft.AttackAmountText = draft.AttackAmount.ToString(CultureInfo.InvariantCulture);
            draft.AttackPattern = (PatternPreset)Mathf.Clamp(values.AttackPattern, 0, 1);
            draft.BlockAmount = Mathf.Max(0, blockAmount);
            draft.BlockAmountText = draft.BlockAmount.ToString(CultureInfo.InvariantCulture);
            draft.BlockPattern = (PatternPreset)Mathf.Clamp(values.BlockPattern, 0, 1);
            draft.DietTarget = (DietTargetOption)Mathf.Clamp(values.DietTarget, 0, 3);
            draft.DietTargetSpecies = ResolveDietTargetSpecies(draft.DietTarget);
            draft.DietPattern = (PatternPreset)Mathf.Clamp(values.DietPattern, 0, 1);
            draft.ReproductionPattern = (PatternPreset)Mathf.Clamp(values.ReproductionPattern, 0, 1);
            draft.ReproductionEnabled = values.ReproductionEnabled;
            draft.ReproductionChance = Mathf.Clamp01(reproductionChance);
            draft.ReproductionChanceText = FormatFloat(draft.ReproductionChance);
            draft.ReproductionNeighborCount = Mathf.Max(0, reproductionNeighborCount);
            draft.ReproductionNeighborCountText = draft.ReproductionNeighborCount.ToString(CultureInfo.InvariantCulture);
            draft.ReproductionFoodRequired = Mathf.Max(0, reproductionFoodRequired);
            draft.ReproductionFoodRequiredText = draft.ReproductionFoodRequired.ToString(CultureInfo.InvariantCulture);
            draft.MaxReproductionGroupSize = Mathf.Max(0, maxReproductionGroupSize);
            draft.MaxReproductionGroupSizeText = draft.MaxReproductionGroupSize.ToString(CultureInfo.InvariantCulture);
            draft.StartingEnergy = Mathf.Max(0, startingEnergy);
            draft.StartingEnergyText = draft.StartingEnergy.ToString(CultureInfo.InvariantCulture);
            draft.MaximumEnergy = Mathf.Max(0, maximumEnergy);
            draft.MaximumEnergyText = draft.MaximumEnergy.ToString(CultureInfo.InvariantCulture);
            draft.LitterMinimum = Mathf.Max(1, litterMinimum);
            draft.LitterMinimumText = draft.LitterMinimum.ToString(CultureInfo.InvariantCulture);
            draft.LitterMaximum = Mathf.Max(draft.LitterMinimum, litterMaximum);
            draft.LitterMaximumText = draft.LitterMaximum.ToString(CultureInfo.InvariantCulture);
            draft.ForageBelowEnergy = Mathf.Max(0, forageBelowEnergy);
            draft.ForageBelowEnergyText = draft.ForageBelowEnergy.ToString(CultureInfo.InvariantCulture);
            draft.EnergyValue = Mathf.Max(0, energyValue);
            draft.EnergyValueText = draft.EnergyValue.ToString(CultureInfo.InvariantCulture);
            draft.Metabolism = Mathf.Max(-1000, metabolism);
            draft.MetabolismText = draft.Metabolism.ToString(CultureInfo.InvariantCulture);
            draft.VisionRange = Mathf.Max(0, visionRange);
            draft.VisionRangeText = draft.VisionRange.ToString(CultureInfo.InvariantCulture);
            draft.Intelligence = Mathf.Max(0, intelligence);
            draft.IntelligenceText = draft.Intelligence.ToString(CultureInfo.InvariantCulture);
            draft.WiltEnabled = values.WiltEnabled;
            draft.WiltChance = Mathf.Clamp01(wiltChance);
            draft.WiltChanceText = FormatFloat(draft.WiltChance);
            draft.CrowdingMetabolismMultiplier = Mathf.Max(1, crowdingMetabolismMultiplier);
            draft.CrowdingMetabolismMultiplierText = draft.CrowdingMetabolismMultiplier.ToString(CultureInfo.InvariantCulture);
            draft.StartingFoodReserve = Mathf.Max(0f, startingFoodReserve);
            draft.StartingFoodReserveText = FormatFloat(draft.StartingFoodReserve);
            draft.SeedDropEnabled = values.SeedDropEnabled;
            draft.SeedDropChance = Mathf.Clamp01(seedDropChance);
            draft.SeedDropChanceText = FormatFloat(draft.SeedDropChance);

            rules = activeGenomeSnapshot.ApplyToNaturalRules(CreateRulesFromDrafts());
            ResetExpeditionProgression(rules[playerSpecies]);
            settingsMessage = $"{species.Value} rules applied to the next run.";
            PrepareNextRun();
            validationMessage = settingsMessage;
            return true;
        }

        public void PauseSimulation()
        {
            if ((simulationHelper != null && simulationHelper.PauseRun())
                || (simulationHelper == null && simulationManager != null && simulationManager.Pause()))
            {
                previewState = SpeciesPreviewState.Paused;
            }
        }

        public void ResumeSimulation()
        {
            if ((simulationHelper != null && simulationHelper.ResumeRun())
                || (simulationHelper == null && simulationManager != null && simulationManager.Resume()))
            {
                previewState = SpeciesPreviewState.Running;
            }
        }

        public bool AdvanceOneTickWhilePaused()
        {
            return simulationHelper != null
                ? simulationHelper.AdvanceOneTickWhilePaused()
                : simulationManager != null && simulationManager.AdvanceOneTickWhilePaused();
        }

        public void RestartSimulation()
        {
            var restarted = simulationHelper != null
                ? simulationHelper.RestartRun()
                : simulationManager != null && simulationManager.Restart();
            if (!restarted)
            {
                return;
            }

            result = default;
            rewardGranted = false;
            selectedUpgrade = null;
            selectedUpgradeSnapshot = null;
            rewardMessage = string.Empty;
            phaseRewardMessage = string.Empty;
            phaseDecisionCommitted = false;
            lastSettledPhaseIndex = -1;
            pendingFirstSimulationFieldData = 0;
            selectedUpgradeAppliedToCurrentRun = false;
            previewState = SpeciesPreviewState.Running;
        }

        public void StopSimulation()
        {
            if (Run != null
                && (Run.Status == SimulationRunStatus.Running
                    || Run.Status == SimulationRunStatus.Paused
                    || Run.Status == SimulationRunStatus.AwaitingDecision))
            {
                if (simulationHelper != null)
                {
                    simulationHelper.StopRun();
                }
                else
                {
                    simulationManager?.Stop();
                }

                ResetToStart();
            }
        }

        public bool CanPurchaseReward(int rewardIndex)
        {
            if (usingAuthoredRewardOptions)
            {
                return rewardIndex >= 0
                    && rewardIndex < authoredRewardOptions.Length
                    && CanPurchaseAuthoredReward(authoredRewardOptions[rewardIndex]);
            }

            if (previewState == SpeciesPreviewState.PhaseDecision)
            {
                return rewardIndex >= 0
                    && rewardIndex < rewardOptions.Length
                    && progression != null
                    && !phaseDecisionCommitted
                    && Run?.Status == SimulationRunStatus.AwaitingDecision
                    && CanPurchaseLegacyBoundaryReward(rewardOptions[rewardIndex]);
            }

            return previewState == SpeciesPreviewState.Rewards
                && progression != null
                && rewardIndex >= 0
                && rewardIndex < rewardOptions.Length
                && rewardOptions[rewardIndex].Type != SpeciesUpgradeType.PopulationReinforcement
                && progression.CanPurchase(rewardOptions[rewardIndex]);
        }

        public bool CanBuyRabbit => playerSpecies.Value == "rabbit" && CanUsePopulationControl(0, out _);
        public bool BuyRabbit() => CanBuyRabbit && UsePopulationControl(0);

        public bool PurchaseReward(int rewardIndex)
        {
            if (!CanPurchaseReward(rewardIndex))
            {
                return false;
            }

            if (previewState == SpeciesPreviewState.PhaseDecision)
            {
                return PurchaseBoundaryReward(rewardIndex);
            }

            if (usingAuthoredRewardOptions)
            {
                var authoredUpgrade = authoredRewardOptions[rewardIndex];
                if (!progression.TrySpend(authoredUpgrade.Cost))
                {
                    return false;
                }

                if (!progression.TryApplyRunUpgrade(authoredUpgrade))
                {
                    progression.AddCurrency(authoredUpgrade.Cost);
                    return false;
                }

                selectedUpgrade = null;
                selectedUpgradeSnapshot = authoredUpgrade;
                selectedUpgradeAppliedToCurrentRun = false;
                previewState = SpeciesPreviewState.Results;
                rewardMessage = string.Empty;
                return true;
            }

            var upgrade = rewardOptions[rewardIndex];
            if (!progression.TryPurchase(upgrade))
            {
                return false;
            }

            selectedUpgrade = upgrade;
            selectedUpgradeSnapshot = null;
            selectedUpgradeAppliedToCurrentRun = false;
            if (bevExperimentalFeaturesEnabled)
            {
                lastExperimentalUpgradeId = upgrade.Id;
            }
            previewState = SpeciesPreviewState.Results;
            rewardMessage = string.Empty;
            return true;
        }

        bool PurchaseBoundaryReward(int rewardIndex)
        {
            if (Run == null
                || Run.Status != SimulationRunStatus.AwaitingDecision
                || phaseDecisionCommitted
                || GetBoundaryUpgrade(rewardIndex) == null)
            {
                return false;
            }

            var authoredUpgrade = GetBoundaryUpgrade(rewardIndex);
            if (authoredUpgrade == null || !authoredUpgrade.CanApplyAfterRunStart)
            {
                return false;
            }

            SpeciesProgression plannedResponseProgression = null;
            SpeciesUpgrade responseUpgrade = null;
            SpeciesId responseSpecies = default;
            if (!usingAuthoredRewardOptions
                && coupledSpeciesResponsesEnabled
                && SpeciesUpgradeCatalog.TryGetCoupledResponse(
                    playerSpecies,
                    rewardOptions[rewardIndex].Id,
                    out responseSpecies,
                    out var responseUpgradeId))
            {
                if (!rules.TryGetValue(responseSpecies, out var responseRules))
                {
                    return false;
                }

                plannedResponseProgression = coupledResponseProgression
                    ?? new SpeciesProgression(new SpeciesDefinition(responseSpecies, responseRules));
                responseUpgrade = SpeciesUpgradeCatalog.Create(responseUpgradeId);
                if (!plannedResponseProgression.CanApplyFreeUpgrade(responseUpgrade))
                {
                    return false;
                }
            }

            SynchronizePlayerUpgradeSnapshots();

            if (usingAuthoredRewardOptions)
            {
                if (!progression.TryApplyRunUpgrade(authoredUpgrade))
                {
                    return false;
                }
            }
            else
            {
                var upgrade = rewardOptions[rewardIndex];
                if (!progression.TryApplyFreeUpgrade(CreateFreeBoundaryMutation(upgrade)))
                {
                    return false;
                }
                if (bevExperimentalFeaturesEnabled)
                {
                    lastExperimentalUpgradeId = upgrade.Id;
                }
            }

            if (!usingAuthoredRewardOptions)
            {
                appliedRunUpgrades.Add(progression.AppliedRunUpgrades[
                    progression.AppliedRunUpgrades.Count - 1]);
            }

            if (responseUpgrade != null)
            {
                coupledResponseProgression = plannedResponseProgression;
                if (!coupledResponseProgression.TryApplyFreeUpgrade(responseUpgrade))
                {
                    throw new InvalidOperationException("Validated coupled response could not be applied.");
                }

                appliedRunUpgrades.Add(coupledResponseProgression.AppliedRunUpgrades[
                    coupledResponseProgression.AppliedRunUpgrades.Count - 1]);
            }

            var nextRules = new Dictionary<SpeciesId, SpeciesRules>(rules)
            {
                [playerSpecies] = progression.CurrentRules,
            };
            if (coupledResponseProgression != null)
            {
                nextRules[coupledResponseProgression.Definition.Id] = coupledResponseProgression.CurrentRules;
            }
            var continued = simulationHelper != null
                ? simulationHelper.ContinueWithBoundaryState(
                    nextRules,
                    CreateExperimentalOptions(),
                    GetAppliedRunUpgrades(),
                    authoredUpgrade)
                : simulationManager != null
                    && simulationManager.ContinueWithBoundaryState(
                        nextRules,
                        CreateExperimentalOptions(),
                        GetAppliedRunUpgrades(),
                        authoredUpgrade);
            if (!continued)
            {
                // The status check above makes this an unreachable path in the
                // single-threaded preview, but do not present a successful
                // purchase when the retained run could not resume.
                return false;
            }

            rules = nextRules;
            selectedUpgrade = null;
            selectedUpgradeSnapshot = authoredUpgrade;
            selectedUpgradeAppliedToCurrentRun = true;
            ExportRunDiagnostics();
            phaseDecisionCommitted = true;
            previewState = SpeciesPreviewState.Running;
            rewardMessage = string.Empty;
            phaseRewardMessage = responseUpgrade == null
                ? string.Empty
                : $"{SpeciesUpgradeCatalog.GetDisplayName(rewardOptions[rewardIndex].Id)} triggered {SpeciesUpgradeCatalog.GetDisplayName(responseUpgrade.Id)} for {responseSpecies.Value}.";
            return true;
        }

        bool CanPurchaseLegacyBoundaryReward(SpeciesUpgrade upgrade)
        {
            if (upgrade == null)
            {
                return false;
            }

            var mutation = CreateFreeBoundaryMutation(upgrade);
            var canApply = progression.CanApplyFreeUpgrade(mutation);
            if (!canApply)
            {
                return false;
            }

            var snapshot = mutation.CreateSnapshot(playerSpecies);
            if (!snapshot.CanApplyAfterRunStart || !CanAddBoundaryPopulation(snapshot))
            {
                return false;
            }

            if (!coupledSpeciesResponsesEnabled
                || !SpeciesUpgradeCatalog.TryGetCoupledResponse(
                    playerSpecies,
                    upgrade.Id,
                    out var responseSpecies,
                    out var responseUpgradeId))
            {
                return snapshot.CanApplyAfterRunStart;
            }

            if (!rules.TryGetValue(responseSpecies, out var responseRules))
            {
                return false;
            }

            var responseProgression = coupledResponseProgression
                ?? new SpeciesProgression(new SpeciesDefinition(responseSpecies, responseRules));
            return responseProgression.CanApplyFreeUpgrade(
                SpeciesUpgradeCatalog.Create(responseUpgradeId));
        }

        string GetLegacyRewardStatus(SpeciesUpgrade upgrade)
        {
            if (progression == null)
            {
                return "UNAVAILABLE";
            }

            if (progression.GetUpgradeLevel(upgrade.Id) >= SpeciesUpgradeCatalog.GetMaxLevel(upgrade.Id))
            {
                return "MAX LEVEL";
            }

            if (upgrade.Type == SpeciesUpgradeType.PopulationReinforcement
                && previewState != SpeciesPreviewState.PhaseDecision)
            {
                return "AVAILABLE AT PHASE BREAK";
            }

            if (upgrade.Type == SpeciesUpgradeType.PopulationReinforcement
                && !CanAddBoundaryPopulation(upgrade.CreateSnapshot(playerSpecies)))
            {
                return "NO ROOM FOR REINFORCEMENTS";
            }

            return previewState != SpeciesPreviewState.PhaseDecision
                && progression.Currency < upgrade.Cost
                ? $"NEED {upgrade.Cost - progression.Currency} more data"
                : "AVAILABLE";
        }

        SpeciesUpgradeSnapshot GetBoundaryUpgrade(int rewardIndex)
        {
            if (usingAuthoredRewardOptions)
            {
                return rewardIndex >= 0 && rewardIndex < authoredRewardOptions.Length
                    ? authoredRewardOptions[rewardIndex]
                    : null;
            }

            if (rewardIndex < 0 || rewardIndex >= rewardOptions.Length)
            {
                return null;
            }

            var upgrade = CreateFreeBoundaryMutation(rewardOptions[rewardIndex]);
            return upgrade.CreateSnapshot(playerSpecies);
        }

        public void ContinueWithoutUpgrade()
        {
            if (fieldDataJourneySession != null
                && (fieldDataJourneySession.State == FieldDataJourneyFlowState.RoundDecision
                    || fieldDataJourneySession.State == FieldDataJourneyFlowState.Shop))
            {
                fieldDataJourneySession.Continue();
                return;
            }

            if (previewState == SpeciesPreviewState.PhaseDecision)
            {
                if (phaseDecisionCommitted)
                {
                    return;
                }

                var continued = simulationHelper != null
                    ? simulationHelper.ContinueWithoutUpgrade()
                    : simulationManager != null && simulationManager.ContinueWithoutUpgrade();
                if (continued)
                {
                    phaseDecisionCommitted = true;
                    previewState = SpeciesPreviewState.Running;
                }
            }
            else if (previewState == SpeciesPreviewState.Rewards)
            {
                previewState = SpeciesPreviewState.Results;
            }
        }

        public bool HasVisitedJourneyNode(JourneyNodeAsset node)
        {
            return node != null && journeyVisitedNodeIds.Contains(node.NodeId);
        }

        public bool CanChooseJourneyNode(string nodeId)
        {
            var node = JourneyMap?.GetNode(nodeId);
            var run = Run;
            if (!journeyActive || node == null || !node.PlayableInPrototype
                || journeyPendingNode != null || run == null)
            {
                return false;
            }

            if (journeyCurrentNode == null)
            {
                return node.Row == 0
                    && node.Kind == JourneyNodeKind.Reward
                    && previewState == SpeciesPreviewState.Ready
                    && run.Status == SimulationRunStatus.Ready;
            }

            if (pendingJourneyTrinketOffer != null)
                return node == journeyCurrentNode && previewState == SpeciesPreviewState.JourneyDecision;

            if (!JourneyMap.CanChooseAfter(journeyCurrentNode, node))
            {
                return false;
            }

            if (node.Kind == JourneyNodeKind.Simulation && node.Row == 1)
            {
                return previewState == SpeciesPreviewState.Ready
                    && run.Status == SimulationRunStatus.Ready;
            }

            if (node.Row == 2 && (node.Kind == JourneyNodeKind.Condition || journeyEncounters.ContainsKey(nodeId)))
            {
                return previewState == SpeciesPreviewState.JourneyDecision
                    && run.Status == SimulationRunStatus.AwaitingDecision
                    && run.PhaseIndex == ContinuousExpeditionPhaseCount
                    && !phaseDecisionCommitted
                    && (journeyConditionOptions.ContainsKey(nodeId) || journeyEncounters.ContainsKey(nodeId));
            }

            return node.Kind == JourneyNodeKind.Simulation
                && node.Row == 3
                && previewState == SpeciesPreviewState.JourneyDecision
                && run.Status == SimulationRunStatus.AwaitingDecision
                && run.PhaseIndex == ContinuousExpeditionPhaseCount
                && !phaseDecisionCommitted
                && chosenJourneyNode != null;
        }

        public bool ChooseJourneyNode(string nodeId)
        {
            if (!CanChooseJourneyNode(nodeId))
            {
                return false;
            }

            var node = JourneyMap.GetNode(nodeId);
            if (pendingJourneyTrinketOffer != null)
            {
                journeyPendingNode = node;
                previewState = SpeciesPreviewState.JourneyNodeReward;
                return true;
            }

            if (node.Kind == JourneyNodeKind.Simulation)
            {
                if (node.Row == 1)
                {
                    var previous = journeyCurrentNode;
                    journeyCurrentNode = node;
                    StartSimulation();
                    if (previewState != SpeciesPreviewState.Running)
                    {
                        journeyCurrentNode = previous;
                        return false;
                    }
                }
                else
                {
                    var nextRules = new Dictionary<SpeciesId, SpeciesRules>(rules)
                    {
                        [playerSpecies] = progression.CurrentRules,
                    };
                    var continued = simulationHelper != null
                        ? simulationHelper.ContinueWithBoundaryState(
                            nextRules, CreateExperimentalOptions(),
                            GetAppliedRunUpgrades(), activeJourneyCondition, 2)
                        : simulationManager != null
                            && simulationManager.ContinueWithBoundaryState(
                                nextRules, CreateExperimentalOptions(),
                                GetAppliedRunUpgrades(), activeJourneyCondition, 2);
                    if (!continued)
                    {
                        return false;
                    }

                    rules = nextRules;
                    phaseDecisionCommitted = true;
                    previewState = SpeciesPreviewState.Running;
                    journeyCurrentNode = node;
                }

                journeyVisitedNodeIds.Add(node.NodeId);
                return true;
            }

            if (node.Kind == JourneyNodeKind.Reward)
            {
                var offers = new List<SpeciesUpgrade>();
                foreach (var mutationId in node.RewardMutationIds)
                {
                    if (!IsJourneyMutationForPlayer(mutationId))
                    {
                        Debug.LogError($"Journey reward '{node.NodeId}' has unknown Mutation '{mutationId}'.");
                        return false;
                    }

                    var upgrade = SpeciesUpgradeCatalog.Create(mutationId);
                    if (progression.CanApplyFreeUpgrade(CreateFreeBoundaryMutation(upgrade)))
                    {
                        offers.Add(upgrade);
                    }
                }

                journeyRewardOptions = offers.ToArray();
            }
            else if (node.Kind != JourneyNodeKind.Condition && !journeyEncounters.ContainsKey(nodeId))
            {
                return false;
            }

            journeyPendingNode = node;
            previewState = SpeciesPreviewState.JourneyNodeReward;
            return true;
        }

        bool TryGetEncounterEffect(int index, out SpeciesId species, out int amount)
        {
            species = SpeciesIds.Plant;
            amount = 0;
            if (journeyPendingNode == null || !journeyEncounters.TryGetValue(journeyPendingNode.NodeId, out var option)) return false;
            if (option.Kind == JourneyNodeKind.Refresh)
            {
                if (index == 0) { species = playerSpecies; amount = option.Rabbits; }
                else if (index == 1) amount = option.Plants;
            }
            else if (index == 0) amount = option.EventAmount(Run.Seed);
            return true;
        }
        public bool CanClaimJourneyNodeReward(int index)
        {
            if (previewState != SpeciesPreviewState.JourneyNodeReward || OpenJourneyTrinketOffer != null
                || index < 0 || index >= JourneyRewardOptionCount) return false;
            if (index == TerrainUpgradeRewardIndex && journeyPendingNode.Kind == JourneyNodeKind.Refresh)
                return Run?.CanQueueTerrainUpgrade(journeyEncounters[journeyPendingNode.NodeId].TerrainUpgrade) == true;
            if (!TryGetEncounterEffect(index, out var species, out var amount) || amount == 0) return true;
            var option = journeyEncounters[journeyPendingNode.NodeId];
            // Both gamble outcomes must be feasible; eligibility must not reveal
            // the hidden roll or let a failed placement avoid the loss.
            return option.Kind == JourneyNodeKind.Event
                ? CanChangePopulation(species, option.Gain, out _, out _) && CanChangePopulation(species, -option.Loss, out _, out _)
                : CanChangePopulation(species, amount, out _, out _);
        }

        public string GetJourneyRewardOptionDisplayName(int index)
        {
            if (journeyPendingNode?.Kind == JourneyNodeKind.Reward && journeyRewardOptions.Length == 0 && index == 0)
                return "CONTINUE WITHOUT A MUTATION\nResearch capabilities in the Gene Lab to unlock journey choices.";
            if (journeyPendingNode?.Kind == JourneyNodeKind.Reward
                && index >= 0 && index < journeyRewardOptions.Length)
            {
                var upgrade = journeyRewardOptions[index];
                var name = playerSpecies.Value == "rabbit" ? GetHerbivoreMutationName(upgrade.Id)
                    : SpeciesUpgradeCatalog.GetDisplayName(upgrade.Id);
                var description = playerSpecies.Value == "rabbit" ? GetHerbivoreMutationDescription(upgrade.Id)
                    : upgrade.CreateSnapshot(playerSpecies).Description;
                return $"{name}  |  Lv {progression.GetUpgradeLevel(upgrade.Id) + 1}\n{description}";
            }

            if (journeyPendingNode?.Kind == JourneyNodeKind.Condition
                && index == 0
                && journeyConditionOptions.TryGetValue(journeyPendingNode.NodeId, out var option))
            {
                return option.DataReward > 0
                    ? $"ACCEPT {option.DisplayName}\n+{option.DataReward} FIELD DATA"
                    : $"ACCEPT {option.DisplayName}\nNO IMMEDIATE FIELD DATA";
            }

            if (journeyPendingNode != null && journeyEncounters.TryGetValue(journeyPendingNode.NodeId, out var encounter))
            {
                var enabled = CanClaimJourneyNodeReward(index);
                if (encounter.Kind == JourneyNodeKind.Refresh)
                {
                    if (index == 2) return "CONTINUE WITHOUT A REFRESH\nKeep the ecosystem as it is.";
                    if (index == TerrainUpgradeRewardIndex && encounter.TerrainUpgrade is { } upgrade)
                    {
                        var note = enabled ? " No Field Data cost." : " Unavailable on this Journey.";
                        return $"{upgrade.DisplayName}\nPlant up to {upgrade.ShrubCount} shrubs on the next board."
                            + " They provide cover on their tiles and adjacent land."
                            + note;
                    }
                    TryGetEncounterEffect(index, out var species, out var amount);
                    var available = CanChangePopulation(species, amount, out var actual, out var reason);
                    return index == 0
                        ? $"RESTORE UP TO {encounter.Rabbits} RABBITS\n" + (available ? $"Adds {actual} now, within your pool. More Rabbits need more food." : reason)
                        : $"PLANT {encounter.Plants} PLANTS\n" + (available ? "Restore food on bare ground. Rabbits can exhaust it again." : reason);
                }
                return index == 1 ? "LEAVE THE CACHE\nKeep the ecosystem as it is."
                    : $"OPEN THE SEED CACHE\n{encounter.GainPercent}%: +{encounter.Gain} Plants; {100-encounter.GainPercent}%: -{encounter.Loss} Plants."
                        + (enabled ? " No Field Data cost." : " Needs room for the gain and enough Plants for the loss.");
            }
            return string.Empty;
        }

        public bool ClaimJourneyNodeReward(int index)
        {
            var node = journeyPendingNode;
            if (node == null || !CanClaimJourneyNodeReward(index))
            {
                return false;
            }

            if (node.Kind == JourneyNodeKind.Reward)
            {
                if (journeyRewardOptions.Length == 0)
                {
                    PrepareNextRun();
                    journeyCurrentNode = node;
                    journeyVisitedNodeIds.Add(node.NodeId);
                    journeyPendingNode = null;
                    phaseRewardMessage = "No researched Mutations available. Continue to the simulation.";
                    return true;
                }
                var upgrade = journeyRewardOptions[index];
                if (!progression.TryApplyFreeUpgrade(CreateFreeBoundaryMutation(upgrade)))
                {
                    return false;
                }

                lastExperimentalUpgradeId = upgrade.Id;
                rules = new Dictionary<SpeciesId, SpeciesRules>(rules)
                {
                    [playerSpecies] = progression.CurrentRules,
                };
                SynchronizePlayerUpgradeSnapshots();
                PrepareNextRun();
                journeyCurrentNode = node;
                journeyVisitedNodeIds.Add(node.NodeId);
                journeyPendingNode = null;
                journeyRewardOptions = Array.Empty<SpeciesUpgrade>();
                phaseRewardMessage = $"First discovery: {SpeciesUpgradeCatalog.GetDisplayName(upgrade.Id)}.";
                return true;
            }

            if (journeyEncounters.TryGetValue(node.NodeId, out var encounter))
            {
                var plantShrubs = index == TerrainUpgradeRewardIndex && encounter.TerrainUpgrade != null;
                if (plantShrubs && !Run.TryQueueTerrainUpgrade(encounter.TerrainUpgrade)) return false;
                TryGetEncounterEffect(index, out var species, out var amount);
                var actual = 0;
                if (amount != 0 && !ChangePopulation(species, amount, "journey:" + encounter.Id, out actual)) return false;
                activeJourneyCondition = null;
                chosenJourneyNode = node;
                chosenJourneyNodeDisplayName = encounter.Name;
                journeyCurrentNode = node;
                journeyVisitedNodeIds.Add(encounter.Id);
                phaseRewardMessage = plantShrubs ? $"{encounter.TerrainUpgrade.DisplayName} selected for the next board."
                    : amount == 0 ? $"{encounter.Name}: continued without changing the population."
                    : $"{encounter.Name}: {actual:+0;-0} {species.Value}.";
                if (encounter.TrinketOffers.Count > 0 && EquippedJourneyTrinket == null)
                {
                    pendingJourneyTrinketOffer = encounter;
                }
                else
                {
                    journeyPendingNode = null;
                    previewState = SpeciesPreviewState.JourneyDecision;
                }
                return true;
            }

            if (!journeyConditionOptions.TryGetValue(node.NodeId, out var option)
                || option.Condition == null
                || !rules.TryGetValue(option.Condition.TargetSpecies, out var conditionRules))
            {
                return false;
            }

            SpeciesRules affectedRules;
            try
            {
                affectedRules = option.Condition.Apply(conditionRules);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is InvalidOperationException
                || exception is OverflowException)
            {
                Debug.LogError($"Journey node '{node.NodeId}' is invalid: {exception.Message}");
                return false;
            }

            rules = new Dictionary<SpeciesId, SpeciesRules>(rules)
            {
                [option.Condition.TargetSpecies] = affectedRules,
            };
            progression.AddCurrency(option.DataReward);
            activeJourneyCondition = option.Condition;
            appliedRunUpgrades.Add(option.Condition);
            chosenJourneyNode = node;
            chosenJourneyNodeDisplayName = option.DisplayName;
            journeyCurrentNode = node;
            journeyVisitedNodeIds.Add(node.NodeId);
            journeyPendingNode = null;
            journeyRewardOptions = Array.Empty<SpeciesUpgrade>();
            previewState = SpeciesPreviewState.JourneyDecision;
            phaseRewardMessage = $"{option.DisplayName}: {option.Description}";
            return true;
        }

        public bool ResolveJourneyTrinketOffer(bool buy)
        {
            var offer = OpenJourneyTrinketOffer;
            return offer != null && ResolveJourneyTrinketOffer(offer, buy ? offer.TrinketOffers[0] : null);
        }

        public bool ResolveJourneyTrinketOffer(JourneyPopulationEncounter offer, JourneyTrinket trinket)
        {
            if (previewState != SpeciesPreviewState.JourneyNodeReward || offer == null || offer != OpenJourneyTrinketOffer)
                return false;

            if (trinket != null)
            {
                var offered = false;
                foreach (var item in offer.TrinketOffers)
                    offered |= ReferenceEquals(item, trinket);
                var before = progression.Currency;
                var price = offer.GetTrinketPrice(trinket);
                if (!offered || EquippedJourneyTrinket != null || price <= 0 || before < price)
                    return false;
                var receipt = new JourneyTrinketPurchaseReceipt(trinket, before, before - price);
                if (!progression.TrySpend(price))
                    return false;
                var equipped = trinket.Effect switch
                {
                    JourneyTrinketEffect.EnergyOnEscape => Run.TryEquipSecondWind(trinket.EnergyRefund),
                    JourneyTrinketEffect.FieldDataOnFirstLitter => Run.TryEquipLitterTrinket(trinket),
                    _ => true,
                };
                if (!equipped)
                {
                    progression.AddCurrency(price);
                    return false;
                }
                JourneyTrinketPurchase = receipt;
                phaseRewardMessage = $"{receipt.Trinket.DisplayName} equipped. {receipt.FieldDataAfter} FD remains.";
            }
            else
            {
                phaseRewardMessage = $"Passed on the Trinkets. {progression.Currency} FD remains.";
            }

            pendingJourneyTrinketOffer = null;
            journeyPendingNode = null;
            previewState = SpeciesPreviewState.JourneyDecision;
            return true;
        }

        public void CancelJourneyNodeReward()
        {
            if (previewState != SpeciesPreviewState.JourneyNodeReward)
            {
                return;
            }

            previewState = journeyCurrentNode == null
                ? SpeciesPreviewState.Ready
                : SpeciesPreviewState.JourneyDecision;
            journeyPendingNode = null;
            journeyRewardOptions = Array.Empty<SpeciesUpgrade>();
        }

        public void EndSimulation()
        {
            if (Run == null
                || (Run.Status != SimulationRunStatus.Running
                    && Run.Status != SimulationRunStatus.Paused
                    && Run.Status != SimulationRunStatus.AwaitingDecision))
            {
                return;
            }

            endingByPlayer = true;
            bool ended;
            try
            {
                ended = simulationHelper != null
                    ? simulationHelper.EndRun()
                    : simulationManager != null && simulationManager.End();
            }
            finally
            {
                endingByPlayer = false;
            }

            if (ended
                && previewState != SpeciesPreviewState.Rewards
                && previewState != SpeciesPreviewState.Results)
            {
                previewState = continuousPhasesEnabled && Run?.SupportsContinuation == true
                    ? SpeciesPreviewState.Results
                    : SpeciesPreviewState.Rewards;
            }
        }

        public void PlayNextSimulation(bool startImmediately = true)
        {
            if (!CanLeavePermanentResults) return;
            if (fieldDataJourneySession != null)
            {
                if (previewState != SpeciesPreviewState.Results)
                {
                    return;
                }

                if (fieldDataJourneySession.State == FieldDataJourneyFlowState.Succeeded)
                {
                    if (!fieldDataJourneySession.TryExitSuccessfulResults(out _)) return;
                }
                else if (fieldDataJourneySession.State == FieldDataJourneyFlowState.Failed)
                {
                    if (!fieldDataJourneySession.TryExitFailedResults()) return;
                }
                else if (fieldDataJourneySession.State != FieldDataJourneyFlowState.Closed)
                {
                    return;
                }

                DisposeFieldDataJourneySession();
            }

            if (previewState == SpeciesPreviewState.Results)
            {
                permanentResults?.ClearForNextJourney();
                // Field Data ends with a journey; standalone expeditions retain their existing carryover.
                var carriedCurrency = journeyActive ? 0 : progression?.Currency ?? 0;
                rules = activeGenomeSnapshot.ApplyToNaturalRules(CreateRulesFromDrafts());
                ResetExpeditionProgression(rules[playerSpecies]);
                progression.AddCurrency(carriedCurrency);
                journeyStartingUpgrades.Clear();
                sessionStarted = false;
                PrepareNextRun();
                if (startImmediately)
                {
                    StartSimulation();
                }
            }
        }

        public void ResetToStart()
        {
            if (!CanLeavePermanentResults) return;
            permanentResults?.ClearForNextJourney();
            DisposeFieldDataJourneySession();
            if (randomizeSeedOnStart)
            {
                seed = Guid.NewGuid().GetHashCode();
            }

            rules = CreateRulesFromDrafts();
            if (SelectedScenario != null)
            {
                var authoredData = SelectedScenario.CreateRuntimeData();
                rules = new Dictionary<SpeciesId, SpeciesRules>(authoredData.SpeciesRules);
                if (!rules.ContainsKey(playerSpecies))
                {
                    playerSpecies = FindPlayableSpecies(rules);
                    playerSpeciesKey = playerSpecies.Value;
                }
            }
            SyncRosterSpecies();
            ResetExpeditionProgression(rules[playerSpecies]);
            journeyStartingUpgrades.Clear();
            runNumber = 0;
            lastExperimentalUpgradeId = null;
            experimentalOfferRotation = 0;
            rewardOptions = LegacyRewardOptions;
            authoredRewardOptions = Array.Empty<SpeciesUpgradeSnapshot>();
            usingAuthoredRewardOptions = false;
            sessionStarted = false;
            activeGenomeSnapshot = GenomeSimulationSnapshot.Empty;
            settingsMessage = string.Empty;
            PrepareNextRun();
        }

        public void SaveCurrentSettingsAsDefault()
        {
            var saved = new SavedSettings
            {
                width = width,
                height = height,
                seed = seed,
                randomizeSeedOnStart = randomizeSeedOnStart,
                plantProbability = plantProbability,
                herbivoreProbability = herbivoreProbability,
                carnivoreProbability = carnivoreProbability,
                plantStartingPopulation = plantStartingPopulation,
                herbivoreStartingPopulation = herbivoreStartingPopulation,
                carnivoreStartingPopulation = carnivoreStartingPopulation,
                startingPopulationOverrideEnabled = startingPopulationOverrideEnabled,
                runDurationSeconds = runDurationSeconds,
                stepInterval = stepInterval,
                runTicks = runTicks,
                continuousPhasesEnabled = continuousPhasesEnabled,
                phaseLengthTicks = phaseLengthTicks,
                maxPopulation = maxPopulation,
                minPopulation = minPopulation,
                coupledSpeciesResponsesEnabled = coupledSpeciesResponsesEnabled,
                foxOrdinaryMovementScentEnabled = foxOrdinaryMovementScentEnabled,
                plant = GetRuleDraftOrDefault(SpeciesIds.Plant),
                herbivore = GetRuleDraftOrDefault(SpeciesIds.Herbivore),
                carnivore = GetRuleDraftOrDefault(SpeciesIds.Carnivore),
            };

            PlayerPrefs.SetString(DefaultSettingsKey, JsonUtility.ToJson(saved));
            PlayerPrefs.Save();
            settingsMessage = "Current settings saved as the default.";
        }

        void LoadSavedSettings()
        {
            var settingsKey = PlayerPrefs.HasKey(DefaultSettingsKey)
                ? DefaultSettingsKey
                : PlayerPrefs.HasKey(PreviousDefaultSettingsKey)
                    ? PreviousDefaultSettingsKey
                    : LegacyDefaultSettingsKey;
            if (!PlayerPrefs.HasKey(settingsKey))
            {
                return;
            }

            SavedSettings saved;
            try
            {
                saved = JsonUtility.FromJson<SavedSettings>(PlayerPrefs.GetString(settingsKey));
            }
            catch (Exception)
            {
                PlayerPrefs.DeleteKey(settingsKey);
                return;
            }
            if (saved == null)
            {
                return;
            }

            var authoredData = SelectedScenario?.CreateRuntimeData();
            if (settingsKey != DefaultSettingsKey && authoredData != null)
            {
                saved.width = authoredData.Width;
                saved.height = authoredData.Height;
                PlayerPrefs.SetString(DefaultSettingsKey, JsonUtility.ToJson(saved));
                PlayerPrefs.Save();
            }

            if (authoredData?.Topology is MapTopology topology)
            {
                saved.width = authoredData.Width;
                saved.height = authoredData.Height;
                var savedPopulation = (long)Mathf.Max(0, saved.plantStartingPopulation)
                    + Mathf.Max(0, saved.herbivoreStartingPopulation) + Mathf.Max(0, saved.carnivoreStartingPopulation);
                if (savedPopulation > topology.CellCount
                    || (authoredData.MaxPopulation > 0 && savedPopulation > authoredData.MaxPopulation))
                {
                    saved.startingPopulationOverrideEnabled = false;
                }
            }

            if (authoredData != null && !saved.startingPopulationOverrideEnabled)
            {
                var authoredPlant = GetStartingPopulation(authoredData, SpeciesIds.Plant, SpeciesRole.Plant);
                var authoredHerbivore = GetStartingPopulation(authoredData, SpeciesIds.Herbivore, SpeciesRole.Herbivore);
                var authoredCarnivore = GetStartingPopulation(authoredData, SpeciesIds.Carnivore, SpeciesRole.Carnivore);
                saved.plantStartingPopulation = authoredPlant;
                saved.herbivoreStartingPopulation = authoredHerbivore;
                saved.carnivoreStartingPopulation = authoredCarnivore;
            }

            width = Mathf.Max(1, saved.width);
            height = Mathf.Max(1, saved.height);
            seed = saved.seed;
            randomizeSeedOnStart = saved.randomizeSeedOnStart;
            plantProbability = Mathf.Clamp01(saved.plantProbability);
            herbivoreProbability = Mathf.Clamp01(saved.herbivoreProbability);
            carnivoreProbability = Mathf.Clamp01(saved.carnivoreProbability);
            plantStartingPopulation = Mathf.Max(0, saved.plantStartingPopulation);
            herbivoreStartingPopulation = Mathf.Max(0, saved.herbivoreStartingPopulation);
            carnivoreStartingPopulation = Mathf.Max(0, saved.carnivoreStartingPopulation);
            startingPopulationOverrideEnabled = saved.startingPopulationOverrideEnabled;
            runDurationSeconds = Mathf.Max(1f, saved.runDurationSeconds);
            stepInterval = Mathf.Max(0.01f, saved.stepInterval);
            runTicks = Mathf.Max(0, saved.runTicks);
            continuousPhasesEnabled = saved.continuousPhasesEnabled;
            phaseLengthTicks = Mathf.Max(1, saved.phaseLengthTicks);
            maxPopulation = Mathf.Max(0, saved.maxPopulation);
            minPopulation = Mathf.Max(0, saved.minPopulation);
            coupledSpeciesResponsesEnabled = saved.coupledSpeciesResponsesEnabled;
            foxOrdinaryMovementScentEnabled = saved.foxOrdinaryMovementScentEnabled;
            // Saved defaults may come from a different scenario. Do not add
            // canonical species that are not present in the active scenario.
            if (saved.plant != null && ruleDrafts.ContainsKey(SpeciesIds.Plant))
            {
                ruleDrafts[SpeciesIds.Plant] = saved.plant;
            }
            if (saved.herbivore != null && ruleDrafts.ContainsKey(SpeciesIds.Herbivore))
            {
                ruleDrafts[SpeciesIds.Herbivore] = saved.herbivore;
            }
            if (saved.carnivore != null && ruleDrafts.ContainsKey(SpeciesIds.Carnivore))
            {
                ruleDrafts[SpeciesIds.Carnivore] = saved.carnivore;
            }

            if (SelectedScenario != null)
            {
                var authoredRules = SelectedScenario.CreateRuntimeData().SpeciesRules;
                foreach (var entry in ruleDrafts)
                {
                    if (authoredRules.TryGetValue(entry.Key, out var authoredRule))
                    {
                        entry.Value.MaximumPopulation = authoredRule.MaximumPopulation;
                    }
                }
            }

            plantStartingPopulation = ClampStartingPopulation(SpeciesIds.Plant, plantStartingPopulation);
            herbivoreStartingPopulation = ClampStartingPopulation(SpeciesIds.Herbivore, herbivoreStartingPopulation);
            carnivoreStartingPopulation = ClampStartingPopulation(SpeciesIds.Carnivore, carnivoreStartingPopulation);
        }

        SpeciesRuleDraft GetRuleDraftOrDefault(SpeciesId species)
        {
            if (ruleDrafts.TryGetValue(species, out var draft))
            {
                return draft;
            }

            return new SpeciesRuleDraft(SpeciesRuleDefaults.Create()[species]);
        }

        void ResetExpeditionProgression(SpeciesRules playerRules)
        {
            progression = new SpeciesProgression(new SpeciesDefinition(playerSpecies, playerRules),
                playerSpecies.Value == "rabbit" ? mutationResearch : null, usesGeneLabResearch: mutationResearchFromProfile,
                mutationRankLimit: playerSpecies.Value == "rabbit" ? mutationRankLimit : null,
                mutationEquipment: playerSpecies.Value == "rabbit" ? mutationEquipment : null,
                introductoryRabbitMutations: ShouldUseJourneyPrototype());
            coupledResponseProgression = null;
            appliedRunUpgrades.Clear();
        }

        bool ShouldUseJourneyPrototype() => fieldDataJourneyDefinition == null
            && journeyPrototypeEnabled && continuousPhasesEnabled && JourneyMap != null
            && JourneyMap.AppliesTo(SelectedScenario, playerSpecies);

        IReadOnlyList<SpeciesUpgradeSnapshot> GetAppliedRunUpgrades()
        {
            SynchronizePlayerUpgradeSnapshots();
            return appliedRunUpgrades;
        }

        void SynchronizePlayerUpgradeSnapshots()
        {
            if (progression == null)
            {
                return;
            }

            foreach (var snapshot in progression.AppliedRunUpgrades)
            {
                if (!appliedRunUpgrades.Contains(snapshot))
                {
                    appliedRunUpgrades.Add(snapshot);
                }
            }
        }

        void PrepareNextRun()
        {
            runCompletionId = Guid.NewGuid().ToString("N");
            var currentRules = new Dictionary<SpeciesId, SpeciesRules>(rules)
            {
                [playerSpecies] = progression?.CurrentRules ?? rules[playerSpecies],
            };
            if (coupledResponseProgression != null)
            {
                currentRules[coupledResponseProgression.Definition.Id] = coupledResponseProgression.CurrentRules;
            }
            rules = currentRules;
            var simulationData = activeGenomeSnapshot.ApplyToStartingPopulations(CreateSimulationData());
            journeyActive = ShouldUseJourneyPrototype();
            SnapshotJourneyConditions();
            var phaseCount = fieldDataJourneyDefinition != null
                ? FieldDataJourneyDefinition.RoundsPerSimulation * fieldDataJourneyDefinition.RouteSimulationCount
                : ContinuousExpeditionPhaseCount * (journeyActive ? JourneyPrototypeCycleCount : 1);
            var continuousRun = continuousPhasesEnabled
                && phaseLengthTicks > 0
                && phaseLengthTicks <= int.MaxValue / phaseCount;
            if (continuousPhasesEnabled && !continuousRun)
            {
                continuousPhasesEnabled = false;
                settingsMessage = "Continuous phases disabled because the phase length is invalid for this expedition.";
                journeyActive = false;
            }

            var targetTicks = continuousRun
                ? phaseLengthTicks * phaseCount
                : simulationData.RunTicks;
            var durationSeconds = continuousRun
                ? (float)(targetTicks * (double)simulationData.StepInterval)
                : simulationData.RunDurationSeconds;

            var runSeed = unchecked(seed + (launchWaterOverride != null && !sessionStarted ? 0 : runNumber));
            var initialCells = SpeciesInitialGridFactory.Create(simulationData, runSeed);
            var fox = new SpeciesId("fox");
            var hasExtraFox = false;
            if (extraStartingFox && journeyActive && simulationData.SpeciesRules.TryGetValue(fox, out var foxRules)
                && SpeciesSimulation.TryAddBoundaryPopulation(initialCells, fox, foxRules, 1,
                    simulationData.MaxPopulation, runSeed, out var pressuredCells))
            {
                initialCells = pressuredCells;
                hasExtraFox = true;
            }

            var run = new SimulationRunState(
                initialCells,
                playerSpecies,
                runSeed,
                durationSeconds,
                targetTicks,
                activeGenomeSnapshot,
                enableCreatureProgression: true,
                enableSurvivalNeeds: true,
                enableRabbitSocialInteractions: true,
                extraStartingFox: hasExtraFox);
            if (continuousRun)
            {
                run.ConfigureContinuousPhases(phaseLengthTicks);
            }
            var nextRunner = new SpeciesSimulationRunner(
                run,
                simulationData,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: CreateExperimentalOptions(),
                upgradeLoadout: GetAppliedRunUpgrades(),
                creditTrinketFieldData: amount => progression.AddCurrency(amount));
            if (simulationHelper != null)
            {
                simulationHelper.SetRunner(nextRunner);
            }
            else
            {
                simulationManager.SetRunner(nextRunner);
            }
            result = default;
            rewardGranted = false;
            lastExpeditionFailed = false;
            lastRunEndedEarly = false;
            lastRunRewardsEligible = false;
            selectedUpgrade = null;
            selectedUpgradeSnapshot = null;
            selectedUpgradeAppliedToCurrentRun = false;
            authoredRewardOptions = Array.Empty<SpeciesUpgradeSnapshot>();
            usingAuthoredRewardOptions = false;
            rewardMessage = string.Empty;
            phaseRewardMessage = string.Empty;
            phaseDecisionCommitted = false;
            lastSettledPhaseIndex = -1;
            pendingFirstSimulationFieldData = 0;
            journeyVisitedNodeIds.Clear();
            journeyCurrentNode = null;
            journeyPendingNode = null;
            pendingJourneyTrinketOffer = null;
            JourneyTrinketPurchase = null;
            journeyRewardOptions = Array.Empty<SpeciesUpgrade>();
            activeJourneyCondition = null;
            chosenJourneyNode = null;
            chosenJourneyNodeDisplayName = null;
            previewState = SpeciesPreviewState.Ready;
            PopulationActionMessage = string.Empty;
            runNumber++;
        }

        bool IsJourneyMutationForPlayer(string id) => playerSpecies.Value switch
        {
            "rabbit" => SpeciesUpgradeCatalog.IsExperimentalHerbivoreMutationId(id),
            "fox" => SpeciesUpgradeCatalog.IsExperimentalPredatorMutationId(id),
            _ => false,
        };

        void SnapshotJourneyConditions()
        {
            journeyConditionOptions.Clear();
            journeyEncounters.Clear();
            if (!journeyActive)
            {
                return;
            }

            var start = JourneyMap.StartNode;
            if (start == null || start.Kind != JourneyNodeKind.Reward
                || start.RewardMutationIds.Count == 0 || start.NextNodes.Count != 1)
            {
                throw new InvalidOperationException("The Forest Edge journey needs an opening reward and simulation.");
            }

            var firstSimulation = start.NextNodes[0];
            if (firstSimulation == null || firstSimulation.Kind != JourneyNodeKind.Simulation
                || firstSimulation.Row != 1 || firstSimulation.NextNodes.Count < 2)
            {
                throw new InvalidOperationException("The Forest Edge journey needs at least two branches after its first simulation.");
            }

            foreach (var mutationId in start.RewardMutationIds)
            {
                if (!IsJourneyMutationForPlayer(mutationId))
                {
                    throw new InvalidOperationException($"Unknown starting Mutation '{mutationId}'.");
                }
            }

            foreach (var node in firstSimulation.NextNodes)
            {
                if (node == null || (node.Kind != JourneyNodeKind.Condition && node.Kind != JourneyNodeKind.Refresh && node.Kind != JourneyNodeKind.Event) || node.Row != 2
                    || node.NextNodes.Count == 0)
                {
                    throw new InvalidOperationException("The Forest Edge journey has an invalid condition node.");
                }

                foreach (var next in node.NextNodes)
                {
                    if (next == null || next.Kind != JourneyNodeKind.Simulation || next.Row != 3)
                    {
                        throw new InvalidOperationException("Each habitat condition needs a connected simulation.");
                    }
                }

                if (node.Kind == JourneyNodeKind.Refresh || node.Kind == JourneyNodeKind.Event)
                {
                    journeyEncounters.Add(node.NodeId, node.CreatePopulationEncounter());
                    continue;
                }

                if (!node.TryCreateCondition(out var condition, out var error)
                    || condition.TargetSpecies == playerSpecies
                    || !rules.ContainsKey(condition.TargetSpecies))
                {
                    throw new InvalidOperationException(
                        $"Journey condition '{node.name}' is invalid: {error}");
                }

                journeyConditionOptions.Add(node.NodeId, new JourneyConditionOption(node, condition));
            }
        }

        void PrepareRewardOptions()
        {
            authoredRewardOptions = Array.Empty<SpeciesUpgradeSnapshot>();
            usingAuthoredRewardOptions = false;
            usingExperimentalHerbivoreMutations = false;
            if (!bevExperimentalFeaturesEnabled)
            {
                var authoredOptions = new List<SpeciesUpgradeSnapshot>();
                foreach (var asset in authoredUpgradeCatalog ?? new List<SpeciesUpgradeAsset>())
                {
                    if (asset == null
                        || !asset.TryCreateSnapshot(out var snapshot, out _)
                        || snapshot.TargetSpecies != playerSpecies)
                    {
                        continue;
                    }

                    if (snapshot.PopulationToAdd == 0 && progression != null && !progression.HasMutationAccess(snapshot.Id))
                        continue;
                    authoredOptions.Add(snapshot);
                }

                if (authoredOptions.Count > 0)
                {
                    authoredRewardOptions = authoredOptions.ToArray();
                    usingAuthoredRewardOptions = true;
                    return;
                }
            }

            if (!bevExperimentalFeaturesEnabled
                || !rules.TryGetValue(playerSpecies, out var playerRules))
            {
                rewardOptions = LegacyRewardOptions.Where(upgrade =>
                    upgrade.Type == SpeciesUpgradeType.PopulationReinforcement
                    || progression == null || progression.HasMutationAccess(upgrade.Id)).ToArray();
                return;
            }

            var isPhaseDecision = continuousPhasesEnabled
                && Run?.Status == SimulationRunStatus.AwaitingDecision;
            Func<SpeciesUpgrade, bool> canOffer = upgrade => progression != null
                && (isPhaseDecision
                    ? CanPurchaseLegacyBoundaryReward(upgrade)
                    : progression.CanApplyFreeUpgrade(upgrade));
            rewardOptions = playerRules.Role == SpeciesRole.Herbivore
                ? isPhaseDecision
                    ? SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(
                        lastExperimentalUpgradeId,
                        experimentalOfferRotation,
                        Run?.Seed ?? seed,
                        canOffer,
                        introductoryRabbitMutations: ShouldUseJourneyPrototype())
                    : SpeciesUpgradeCatalog.CreateExperimentalHerbivoreOffer(
                        lastExperimentalUpgradeId,
                        experimentalOfferRotation,
                        Run?.Seed ?? seed,
                        canOffer)
                : playerRules.Role == SpeciesRole.Carnivore
                    ? SpeciesUpgradeCatalog.CreateExperimentalPredatorOffer(
                        lastExperimentalUpgradeId,
                        experimentalOfferRotation,
                        Run?.Seed ?? seed,
                        canOffer)
                    : LegacyRewardOptions;
            usingExperimentalHerbivoreMutations = isPhaseDecision
                && playerRules.Role == SpeciesRole.Herbivore;
            experimentalOfferRotation++;
        }

        static SpeciesUpgrade CreateFreeBoundaryMutation(SpeciesUpgrade upgrade)
        {
            return new SpeciesUpgrade(upgrade.Id, 0, upgrade.Type, upgrade.Value);
        }

        static string FormatHerbivoreMutationChoice(string upgradeId, int level)
        {
            return $"{FormatHerbivoreMutationTitle(upgradeId, level)}\n{GetHerbivoreMutationDescription(upgradeId)}\nFREE";
        }

        static string FormatHerbivoreMutationTitle(string upgradeId, int level) =>
            FormattableString.Invariant($"{GetHerbivoreMutationName(upgradeId)}  |  LV {level}");

        static string GetHerbivoreMutationName(string upgradeId) => upgradeId == SpeciesUpgradeCatalog.FasterMovementId
            ? "LONG STRIDE" : SpeciesUpgradeCatalog.GetDisplayName(upgradeId);

        static string GetHerbivoreMutationDescription(string upgradeId)
        {
            switch (upgradeId)
            {
                case SpeciesUpgradeCatalog.FasterMovementId:
                    return "Move faster to escape predators and reach fresh food.";
                case SpeciesUpgradeCatalog.FasterGestationId:
                    return "Reduce Rabbit gestation time by 15% per rank, up to three ranks.";
                case SpeciesUpgradeCatalog.OpenGroundSprintId:
                    return "Move 0.5 faster across exposed ground during this journey.";
                case SpeciesUpgradeCatalog.ToughHideId:
                    return "Gain 2 health. A healthy Rabbit can survive a basic Fox hit. Survivors still need food.";
                case SpeciesUpgradeCatalog.EfficientDigestionId:
                    return "Gain more energy from food.";
                case SpeciesUpgradeCatalog.SeedDispersalId:
                    return "Plant food; spend 1 stored food on success.";
                case SpeciesUpgradeCatalog.CrowdingToleranceId:
                    return "Cut extra crowding cost by 10%.";
                case SpeciesUpgradeCatalog.ReproductiveDriveId:
                    return "Add 10 percentage points to eligible reproduction attempts. More young need more food.";
                case SpeciesUpgradeCatalog.ThreatExposureId:
                    return "Avoid some Fox attacks before combat (+8 percentage points per rank). A caught Rabbit is still vulnerable.";
                case SpeciesUpgradeCatalog.CamouflageId:
                    return $"{SpeciesUpgradeCatalog.CamouflageChance:P0} chance to slip past a distant Fox's scan. Close Foxes and active pursuers can still spot you.";
                case SpeciesUpgradeCatalog.QuickEscapeId:
                    return "Move 0.5 faster while Threatened; ordinary movement stays the same.";
                case SpeciesUpgradeCatalog.LargerMinimumLitterId:
                    return "Raise the smallest litter size for this journey.";
                case SpeciesUpgradeCatalog.LargerMaximumLitterId:
                    return "Raise the largest litter size for this journey.";
                case SpeciesUpgradeCatalog.LongVisionId:
                    return "See farther during this journey.";
                case SpeciesUpgradeCatalog.KeenSensesId:
                    return "Detect predators from farther away.";
                default:
                    throw new ArgumentOutOfRangeException(nameof(upgradeId), upgradeId, "Unknown Rabbit Mutation.");
            }
        }

        string FormatPhaseDecisionSummary(SimulationRunState run, int currencyEarned)
        {
            var summary = string.Format(
                CultureInfo.InvariantCulture,
                "Phase {0} complete: {1} data earned from current survivors.",
                run.PhaseIndex,
                currencyEarned);
            if (run.PhaseResults.Count == 0)
            {
                return summary;
            }

            var completedPhase = run.PhaseResults[run.PhaseResults.Count - 1];
            var speciesName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(playerSpecies.Value);
            summary += string.Format(
                CultureInfo.InvariantCulture,
                " {0} population at phase end: {1}.",
                speciesName,
                completedPhase.ClosingPopulation.GetCount(playerSpecies));
            if (completedPhase.EffectiveUpgradeLoadout.Any(
                    upgrade => upgrade.Id == SpeciesUpgradeCatalog.ToughHideId))
            {
                var foxId = rules.ContainsKey(new SpeciesId("fox"))
                    ? new SpeciesId("fox") : SpeciesIds.Carnivore;
                var survivedHits = completedPhase.Metrics.GetActivity(foxId).CombatNonLethalHits;
                summary += string.Format(
                    CultureInfo.InvariantCulture,
                    " Fox hits survived this phase: {0}.",
                    survivedHits);
            }

            return summary;
        }

        SpeciesExperimentalOptions CreateExperimentalOptions()
        {
            return bevExperimentalFeaturesEnabled
                ? new SpeciesExperimentalOptions(
                    SpeciesExperimentalOptions.BevExperimentalFeaturesId,
                    foxAttackCooldownTicks,
                    progression?.PreContactAvoidanceChance ?? 0f,
                    coupledSpeciesResponsesEnabled,
                    foxOrdinaryMovementScentEnabled)
                : SpeciesExperimentalOptions.None;
        }

        bool CanPurchaseAuthoredReward(SpeciesUpgradeSnapshot upgrade)
        {
            if ((previewState != SpeciesPreviewState.Rewards
                    && previewState != SpeciesPreviewState.PhaseDecision)
                || progression == null
                || upgrade == null
                || upgrade.TargetSpecies != playerSpecies
                || (upgrade.PopulationToAdd == 0 && !progression.HasMutationAccess(upgrade.Id))
                || (progression.GetUpgradeLevel(upgrade.Id) > 0
                    && (!SpeciesUpgradeCatalog.IsRepeatableRunUpgradeId(upgrade.Id)
                        || upgrade.PopulationToAdd == 0))
                || (previewState != SpeciesPreviewState.PhaseDecision
                    && progression.Currency < upgrade.Cost))
            {
                return false;
            }

            if (upgrade.PopulationToAdd > 0 && previewState != SpeciesPreviewState.PhaseDecision)
            {
                return false;
            }

            if (previewState == SpeciesPreviewState.PhaseDecision
                && (!continuousPhasesEnabled
                    || phaseDecisionCommitted
                    || !upgrade.CanApplyAfterRunStart
                    || !CanAddBoundaryPopulation(upgrade)))
            {
                return false;
            }

            foreach (var prerequisiteId in upgrade.PrerequisiteUpgradeIds)
            {
                if (progression.GetUpgradeLevel(prerequisiteId) == 0)
                {
                    return false;
                }
            }

            foreach (var excludedId in upgrade.ExcludedUpgradeIds)
            {
                if (progression.GetUpgradeLevel(excludedId) > 0)
                {
                    return false;
                }
            }

            return true;
        }

        string FormatAuthoredRewardOption(SpeciesUpgradeSnapshot upgrade)
        {
            var modifiers = string.Join(
                ", ",
                upgrade.Modifiers.Select(
                    FormatModifierForDisplay));
            var status = GetAuthoredRewardStatus(upgrade);
            var cost = previewState == SpeciesPreviewState.PhaseDecision
                ? "FREE"
                : $"COST {upgrade.Cost} DATA";
            return $"{upgrade.DisplayName}\n{modifiers}\n{cost}\n{status}";
        }

        string GetAuthoredRewardStatus(SpeciesUpgradeSnapshot upgrade)
        {
            if (progression == null)
            {
                return "UNAVAILABLE";
            }

            if (progression.GetUpgradeLevel(upgrade.Id) > 0)
            {
                return "OWNED";
            }

            if (previewState == SpeciesPreviewState.PhaseDecision
                && !upgrade.CanApplyAfterRunStart)
            {
                return "LAUNCH ONLY";
            }

            var missingPrerequisites = upgrade.PrerequisiteUpgradeIds
                .Where(id => progression.GetUpgradeLevel(id) == 0)
                .ToArray();
            if (missingPrerequisites.Length > 0)
            {
                return $"LOCKED â€” requires {string.Join(", ", missingPrerequisites)}";
            }

            var blockedBy = upgrade.ExcludedUpgradeIds
                .FirstOrDefault(id => progression.GetUpgradeLevel(id) > 0);
            if (!string.IsNullOrWhiteSpace(blockedBy))
            {
                return $"LOCKED â€” conflicts with {blockedBy}";
            }

            if (previewState != SpeciesPreviewState.PhaseDecision
                && progression.Currency < upgrade.Cost)
            {
                return $"NEED {upgrade.Cost - progression.Currency} more data";
            }

            return "AVAILABLE";
        }

        static string FormatSnapshotSummary(SpeciesUpgradeSnapshot upgrade, bool appliedToCurrentRun = false)
        {
            var effects = upgrade.PopulationToAdd > 0
                ? $"Adds {upgrade.PopulationToAdd} {upgrade.TargetSpecies.Value} to the next phase at a deterministic open cell."
                : string.Join(", ", upgrade.Modifiers.Select(FormatModifierForDisplay));
            var timing = appliedToCurrentRun
                ? "Added to the next phase and retained if this run restarts."
                : "Applied to the next run.";
            return $"{upgrade.DisplayName} â€” {upgrade.Description} Effects: {effects}. {timing}";
        }

        bool CanAddBoundaryPopulation(SpeciesUpgradeSnapshot upgrade)
        {
            if (upgrade == null || upgrade.PopulationToAdd == 0)
            {
                return true;
            }

            var amount = Run != null && upgrade.TargetSpecies == playerSpecies
                ? Math.Min(upgrade.PopulationToAdd, Run.PopulationPoolSpace) : upgrade.PopulationToAdd;
            if (Run == null || amount == 0
                || !rules.TryGetValue(upgrade.TargetSpecies, out _)
                || !SpeciesSimulation.CanAddBoundaryPopulation(Run.Cells, amount, maxPopulation))
            {
                return false;
            }

            return SpeciesSimulation.CanAddBoundaryPopulation(
                Run.CopyInitialCells(),
                amount,
                maxPopulation);
        }

        static string FormatModifierForDisplay(SpeciesUpgradeModifier modifier)
        {
            var label = SpeciesAttributeRegistry.TryGet(modifier.AttributeId, out var definition)
                ? definition.DisplayName
                : modifier.AttributeId;
            return $"{label} {modifier.SignedValue:+0.###;-0.###;0}";
        }

        Dictionary<SpeciesId, SpeciesRuleDraft> CreateRuleDrafts(
            IReadOnlyDictionary<SpeciesId, SpeciesRules> sourceRules)
        {
            var drafts = new Dictionary<SpeciesId, SpeciesRuleDraft>();
            foreach (var entry in sourceRules)
            {
                var draft = new SpeciesRuleDraft(entry.Value);
                draft.DietTarget = GetDietTargetOption(entry.Value.DietTargetId, sourceRules);
                drafts[entry.Key] = draft;
            }

            return drafts;
        }

        IReadOnlyDictionary<SpeciesId, SpeciesRules> CreateRulesFromDrafts()
        {
            var result = new Dictionary<SpeciesId, SpeciesRules>();
            foreach (var entry in ruleDrafts)
            {
                var draft = entry.Value;
                result[entry.Key] = new SpeciesRules(
                    movementSpeed: draft.MovementEnabled ? draft.MovementSpeed : 0f,
                    movementPattern: GetPattern(draft.MovementPattern),
                    attackPattern: GetPattern(draft.AttackPattern),
                    attackAmount: draft.AttackEnabled ? draft.AttackAmount : 0,
                    blockPattern: GetPattern(draft.BlockPattern),
                    blockAmount: draft.BlockAmount,
                    dietPattern: GetPattern(draft.DietPattern),
                    dietTarget: draft.DietTargetSpecies ?? ResolveDietTargetSpecies(draft.DietTarget),
                    reproductionPattern: GetPattern(draft.ReproductionPattern),
                    reproductionNeighborCount: draft.ReproductionEnabled ? draft.ReproductionNeighborCount : 0,
                    reproductionChance: draft.ReproductionEnabled ? draft.ReproductionChance : 0f,
                    reproductionFoodRequired: draft.ReproductionEnabled ? draft.ReproductionFoodRequired : 0,
                    maxReproductionGroupSize: draft.ReproductionEnabled ? draft.MaxReproductionGroupSize : 0,
                    startingEnergy: draft.StartingEnergy,
                    wiltChance: draft.WiltEnabled ? draft.WiltChance : 0f,
                    crowdingMetabolismMultiplier: draft.CrowdingMetabolismMultiplier,
                    startingFoodReserve: draft.StartingFoodReserve,
                    seedDropChance: draft.SeedDropEnabled ? draft.SeedDropChance : 0f,
                    energyValue: draft.EnergyValue,
                    metabolism: draft.Metabolism,
                    awareness: new SpeciesAwarenessRules(draft.VisionRange, draft.Intelligence, draft.PredatorDetectionRangeBonus, draft.CamouflageChance),
                    role: draft.Role,
                    forageBelowEnergy: draft.ForageBelowEnergy,
                    maximumEnergy: draft.MaximumEnergy,
                    // Saved editor drafts from before maximumHealth was added deserialize it as zero.
                    maximumHealth: draft.MaximumHealth == 0 ? 1 : draft.MaximumHealth,
                    litterMinimum: draft.LitterMinimum,
                    litterMaximum: draft.LitterMaximum,
                    trackingPersistenceSteps: draft.TrackingPersistenceSteps,
                    behaviorStateRules: draft.BehaviorStateRules,
                    foragesUntilFull: draft.ForagesUntilFull,
                    energyLossIntervalTicks: Math.Max(1, draft.EnergyLossIntervalTicks),
                    forageThresholdFraction: draft.ForageThresholdFraction,
                    matingEnergyThresholdFraction: draft.MatingEnergyThresholdFraction,
                    matingEnergyCostFraction: draft.MatingEnergyCostFraction,
                    distributeMatingEnergyToOffspring: draft.DistributeMatingEnergyToOffspring,
                    crowdingEnergyReduction: draft.CrowdingEnergyReduction,
                    gestationTicks: draft.GestationTicks,
                    maximumPopulation: draft.MaximumPopulation,
                    starvingEnergyThreshold: draft.StarvingEnergyThreshold,
                    starvingMovementSpeedBonus: draft.StarvingMovementSpeedBonus);
            }

            return result;
        }

        static GridPattern GetPattern(PatternPreset preset)
        {
            return preset == PatternPreset.Moore
                ? SpeciesRuleDefaults.CreateMoorePattern()
                : SpeciesRuleDefaults.CreateCardinalPattern();
        }

        static PatternPreset GetPatternPreset(GridPattern pattern)
        {
            return pattern.Count >= 8 ? PatternPreset.Moore : PatternPreset.Cardinal;
        }

        static SpeciesId? GetDietTarget(DietTargetOption target)
        {
            switch (target)
            {
                case DietTargetOption.Plant:
                    return SpeciesIds.Plant;
                case DietTargetOption.Herbivore:
                    return SpeciesIds.Herbivore;
                case DietTargetOption.Carnivore:
                    return SpeciesIds.Carnivore;
                default:
                    return null;
            }
        }

        static DietTargetOption GetDietTargetOption(SpeciesId? target)
        {
            if (!target.HasValue)
            {
                return DietTargetOption.None;
            }

            if (target.Value == SpeciesIds.Plant)
            {
                return DietTargetOption.Plant;
            }

            if (target.Value == SpeciesIds.Herbivore)
            {
                return DietTargetOption.Herbivore;
            }

            if (target.Value == SpeciesIds.Carnivore)
            {
                return DietTargetOption.Carnivore;
            }

            return DietTargetOption.None;
        }

        static DietTargetOption GetDietTargetOption(
            SpeciesId? target,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> sourceRules)
        {
            var option = GetDietTargetOption(target);
            if (option != DietTargetOption.None || !target.HasValue || sourceRules == null)
            {
                return option;
            }

            if (sourceRules.TryGetValue(target.Value, out var targetRules))
            {
                switch (targetRules.Role)
                {
                    case SpeciesRole.Plant:
                        return DietTargetOption.Plant;
                    case SpeciesRole.Herbivore:
                        return DietTargetOption.Herbivore;
                    case SpeciesRole.Carnivore:
                        return DietTargetOption.Carnivore;
                }
            }

            return DietTargetOption.None;
        }

        SpeciesId? ResolveDietTargetSpecies(DietTargetOption target)
        {
            var canonical = GetDietTarget(target);
            if (canonical.HasValue && ruleDrafts.ContainsKey(canonical.Value))
            {
                return canonical;
            }

            SpeciesRole? role = null;
            switch (target)
            {
                case DietTargetOption.Plant:
                    role = SpeciesRole.Plant;
                    break;
                case DietTargetOption.Herbivore:
                    role = SpeciesRole.Herbivore;
                    break;
                case DietTargetOption.Carnivore:
                    role = SpeciesRole.Carnivore;
                    break;
            }

            if (role.HasValue)
            {
                foreach (var entry in ruleDrafts)
                {
                    if (entry.Value.Role == role.Value)
                    {
                        return entry.Key;
                    }
                }
            }

            return canonical;
        }

        static string FormatFloat(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        bool TryParseInt(string text, string label, out int value)
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }

            settingsMessage = $"{label} must be a whole number.";
            return false;
        }

        bool TryParseFloat(string text, string label, out float value)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }

            settingsMessage = $"{label} must be a number.";
            return false;
        }

        CellularSimData CreateSimulationData()
        {
            if (SelectedScenario != null)
            {
                var scenarioData = SelectedScenario.CreateRuntimeData();
                var authoredData = (startingPopulationOverrideEnabled
                        ? scenarioData.WithGridSizeAndStartingPopulations(
                            width, height, CreateStartingPopulations())
                        : scenarioData.WithGridSize(width, height))
                    .WithWrapEdges(wrapEdges)
                    .WithRunTicks(RunTicks, stepInterval);
                foreach (var entry in rules)
                {
                    authoredData = authoredData.WithSpeciesRules(entry.Key, entry.Value);
                }
                return launchWaterOverride == null ? authoredData : authoredData.WithLaunchWater(launchWaterOverride);
            }

            return new CellularSimData(
                width,
                height,
                new Dictionary<SpeciesId, float>
                {
                    [SpeciesIds.Plant] = plantProbability,
                    [SpeciesIds.Herbivore] = herbivoreProbability,
                    [SpeciesIds.Carnivore] = carnivoreProbability,
                },
                rules,
                runTicks > 0
                    ? (float)(runTicks * (double)stepInterval)
                : runDurationSeconds,
                stepInterval,
                maxPopulation,
                minPopulation,
                startingPopulations: startingPopulationOverrideEnabled
                    ? CreateStartingPopulations()
                    : null,
                wrapEdges: wrapEdges);
        }

        Dictionary<SpeciesId, int> CreateStartingPopulations()
        {
            var populations = new Dictionary<SpeciesId, int>();
            AddStartingPopulation(populations, SpeciesIds.Plant, SpeciesRole.Plant, plantStartingPopulation);
            AddStartingPopulation(populations, SpeciesIds.Herbivore, SpeciesRole.Herbivore, herbivoreStartingPopulation);
            AddStartingPopulation(populations, SpeciesIds.Carnivore, SpeciesRole.Carnivore, carnivoreStartingPopulation);
            return populations;
        }

        void AddStartingPopulation(
            Dictionary<SpeciesId, int> populations,
            SpeciesId canonicalSpecies,
            SpeciesRole role,
            int population)
        {
            var species = ResolveSpeciesId(rules, canonicalSpecies, role);
            if (species.HasValue && population >= 0)
            {
                populations[species.Value] = population;
            }
        }

        bool TryValidateSpeciesPopulation(SpeciesId species, int population, out string error)
        {
            error = null;
            if (!ruleDrafts.TryGetValue(species, out var draft)
                || draft.MaximumPopulation <= 0
                || population <= draft.MaximumPopulation)
            {
                return true;
            }

            error = $"{species.Value} starting population cannot exceed its species maximum of {draft.MaximumPopulation}.";
            return false;
        }

        int ClampStartingPopulation(SpeciesId species, int population)
        {
            return ruleDrafts.TryGetValue(species, out var draft) && draft.MaximumPopulation > 0
                ? Math.Min(population, draft.MaximumPopulation)
                : population;
        }

        static SpeciesId? ResolveSpeciesId(
            IReadOnlyDictionary<SpeciesId, SpeciesRules> definitions,
            SpeciesId canonicalSpecies,
            SpeciesRole role)
        {
            if (definitions.ContainsKey(canonicalSpecies))
            {
                return canonicalSpecies;
            }

            foreach (var entry in definitions)
            {
                if (entry.Value.Role == role)
                {
                    return entry.Key;
                }
            }

            return null;
        }

        void ApplySelectedScenario()
        {
            var authoredData = SelectedScenario?.CreateRuntimeData();
            if (authoredData == null)
            {
                rules = new Dictionary<SpeciesId, SpeciesRules>(SpeciesRuleDefaults.Create());
                ruleDrafts = CreateRuleDrafts(rules);
                if (!rules.ContainsKey(playerSpecies) || rules[playerSpecies].IsPlant)
                {
                    playerSpecies = SpeciesIds.Herbivore;
                    playerSpeciesKey = playerSpecies.Value;
                }

                plantStartingPopulation = 0;
                herbivoreStartingPopulation = 0;
                carnivoreStartingPopulation = 0;
                startingPopulationOverrideEnabled = false;
                wrapEdges = false;

                return;
            }

            width = authoredData.Width;
            height = authoredData.Height;
            runDurationSeconds = authoredData.RunDurationSeconds;
            stepInterval = authoredData.StepInterval;
            runTicks = authoredData.RunTicks;
            maxPopulation = authoredData.MaxPopulation;
            minPopulation = authoredData.MinPopulation;
            wrapEdges = authoredData.WrapEdges;
            plantStartingPopulation = GetStartingPopulation(authoredData, SpeciesIds.Plant, SpeciesRole.Plant);
            herbivoreStartingPopulation = GetStartingPopulation(authoredData, SpeciesIds.Herbivore, SpeciesRole.Herbivore);
            carnivoreStartingPopulation = GetStartingPopulation(authoredData, SpeciesIds.Carnivore, SpeciesRole.Carnivore);
            startingPopulationOverrideEnabled = false;
            rules = new Dictionary<SpeciesId, SpeciesRules>(authoredData.SpeciesRules);
            ruleDrafts = CreateRuleDrafts(rules);
            if (!rules.ContainsKey(playerSpecies))
            {
                playerSpecies = FindPlayableSpecies(rules);
                playerSpeciesKey = playerSpecies.Value;
            }
        }

        static int GetStartingPopulation(CellularSimData data, SpeciesId canonicalSpecies, SpeciesRole role)
        {
            var species = ResolveSpeciesId(data.SpeciesRules, canonicalSpecies, role);
            return species.HasValue && data.StartingPopulations.TryGetValue(species.Value, out var population)
                ? population
                : 0;
        }

        ScenarioDefinitionAsset GetSelectedScenario()
        {
            return selectedScenarioIndex >= 0
                && scenarioOptions != null
                && selectedScenarioIndex < scenarioOptions.Count
                ? scenarioOptions[selectedScenarioIndex]
                : null;
        }

        void SyncRosterSpecies()
        {
            rosterSpecies.Clear();
            playableSpecies.Clear();

            if (SelectedScenario != null)
            {
                foreach (var entry in SelectedScenario.Species)
                {
                    if (entry?.Definition != null)
                    {
                        rosterSpecies.Add(entry.Definition.Id);
                    }
                }
            }
            else if (rules != null)
            {
                foreach (var entry in rules)
                {
                    rosterSpecies.Add(entry.Key);
                }
            }

            foreach (var species in rosterSpecies)
            {
                if (rules != null
                    && rules.TryGetValue(species, out var speciesRules)
                    && !speciesRules.IsPlant)
                {
                    playableSpecies.Add(species);
                }
            }
        }

        static SpeciesId FindPlayableSpecies(IReadOnlyDictionary<SpeciesId, SpeciesRules> definitions)
        {
            foreach (var entry in definitions)
            {
                if (!entry.Value.IsPlant)
                {
                    return entry.Key;
                }
            }

            foreach (var entry in definitions)
            {
                return entry.Key;
            }

            throw new InvalidOperationException("The selected scenario does not define any species.");
        }

    }
}
