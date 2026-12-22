using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using Noesis;
using UnityEngine;
using UnityEngine.U2D;

namespace SaltyGame
{
    internal enum SimulationFieldTarget { Details, Creature, Carcass, Burrow, Shrub }

    public sealed class SimulationFieldUpdate : INotifyPropertyChanged
    {
        internal const string SecondWindKind = "SecondWind";
        internal const string LitterTrinketKind = "LitterTrinket";
        internal const string TerrainUpgradeKind = "TerrainUpgrade";
        int arrowOffset;

        internal SimulationFieldUpdate(string kind, string title, string message, int tick,
            SimulationFieldTarget target = SimulationFieldTarget.Details, SpeciesId species = default,
            long entityId = 0, int x = -1, int y = -1, bool playerLoss = false,
            SimulationSound? sound = null, long relatedEntityId = 0)
        {
            Kind = kind;
            Title = title;
            Message = message;
            TimeLabel = $"Tick {tick}";
            Tick = tick;
            Target = target;
            Species = species;
            EntityId = entityId;
            X = x;
            Y = y;
            IsPlayerLoss = playerLoss;
            Sound = sound;
            RelatedEntityId = relatedEntityId;
        }

        public string Kind { get; }
        public string Title { get; }
        public string Message { get; }
        public string TimeLabel { get; }
        public bool IsPlayerLoss { get; }
        internal bool IsUpgradePayoff => Kind is SecondWindKind or LitterTrinketKind or TerrainUpgradeKind;
        public bool TargetsRabbit => Target == SimulationFieldTarget.Creature && Species.Value == "rabbit";
        public Thickness SelectionArrowMargin => new Thickness(0, arrowOffset, 5, -arrowOffset);
        public string LocationLabel => X >= 0 && Y >= 0 ? $"Event site · {X + 1}, {Y + 1}" : string.Empty;
        public string UnavailableText => Target switch
        {
            SimulationFieldTarget.Carcass => "The carcass is no longer here.",
            SimulationFieldTarget.Creature => "The animal is out of view.",
            SimulationFieldTarget.Burrow => "The burrow is no longer occupied.",
            SimulationFieldTarget.Shrub => "The planted shrub is on an earlier board.",
            _ => string.Empty,
        };
        internal int Tick { get; }
        internal SimulationFieldTarget Target { get; }
        internal SpeciesId Species { get; }
        internal long EntityId { get; }
        internal int X { get; }
        internal int Y { get; }
        internal SimulationSound? Sound { get; }
        internal long RelatedEntityId { get; }
        public event PropertyChangedEventHandler PropertyChanged;

        internal void SetArrowOffset(int offset)
        {
            if (arrowOffset == offset) return;
            arrowOffset = offset;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectionArrowMargin)));
        }

        internal static int GetMapStartTick(SimulationRunState run)
        {
            var interventions = run.PopulationInterventions;
            for (var index = interventions.Count - 1; index >= 0; index--)
                if (interventions[index].Source?.StartsWith("node-reset-", StringComparison.Ordinal) == true)
                    return interventions[index].Tick;
            return 0;
        }
    }

    public sealed class FieldDataRouteNodeItem
    {
        public FieldDataRouteNodeItem(string title, string status, bool shop, bool last, Action enter)
        {
            Title = title;
            Status = status;
            Description = shop ? "Journey upgrades" : "6 rounds / 100 ticks";
            CurrentVisibility = status == "CURRENT" || status == "READY" ? Visibility.Visible : Visibility.Collapsed;
            ConnectorVisibility = last ? Visibility.Collapsed : Visibility.Visible;
            CanEnter = enter != null;
            EnterCommand = new DelegateCommand(() => enter?.Invoke());
        }

        public string Title { get; }
        public string Status { get; }
        public string Description { get; }
        public Visibility CurrentVisibility { get; }
        public Visibility ConnectorVisibility { get; }
        public bool CanEnter { get; }
        public DelegateCommand EnterCommand { get; }
    }

    public sealed class ChosenIncomeOrderItem
    {
        public ChosenIncomeOrderItem(string label, DelegateCommand moveUpCommand, DelegateCommand moveDownCommand)
        {
            Label = label;
            MoveUpCommand = moveUpCommand;
            MoveDownCommand = moveDownCommand;
        }

        public string Label { get; }
        public DelegateCommand MoveUpCommand { get; }
        public DelegateCommand MoveDownCommand { get; }
    }

    public sealed class SimulationTimelineItem
    {
        public SimulationTimelineItem(int phaseIndex, bool complete, bool active, bool last)
        {
            Label = phaseIndex.ToString("00", CultureInfo.InvariantCulture);
            CompletePipVisibility = complete ? Visibility.Visible : Visibility.Collapsed;
            ActivePipVisibility = active ? Visibility.Visible : Visibility.Collapsed;
            SolidConnectorVisibility = !last && complete ? Visibility.Visible : Visibility.Collapsed;
            DottedConnectorVisibility = !last && !complete ? Visibility.Visible : Visibility.Collapsed;
        }

        public string Label { get; }
        public Visibility CompletePipVisibility { get; }
        public Visibility ActivePipVisibility { get; }
        public Visibility SolidConnectorVisibility { get; }
        public Visibility DottedConnectorVisibility { get; }
    }

    public sealed class JourneyMapNodeItem : INotifyPropertyChanged
    {
        Visibility labelVisibility = Visibility.Collapsed;

        public JourneyMapNodeItem(JourneyNodeAsset node, Vector2 normalizedCenter,
            string status, bool canChoose, bool selected, Action choose, Action hover)
        {
            NodeId = node.NodeId;
            Title = node.DisplayName;
            Description = node.Description;
            Status = status;
            Slot = node.Kind == JourneyNodeKind.Simulation ? "I"
                : node.Kind == JourneyNodeKind.Finale ? "V"
                : node.Column == 0 ? "A" : "B";
            Kind = node.Kind.ToString().ToUpperInvariant();
            CanChoose = canChoose;
            AvailableVisibility = canChoose ? Visibility.Visible : Visibility.Collapsed;
            SelectedPulseVisibility = selected && !VM_GalapagOS_Desktop.ReducedMotionEnabled
                ? Visibility.Visible : Visibility.Collapsed;
            SelectedStaticVisibility = selected && VM_GalapagOS_Desktop.ReducedMotionEnabled
                ? Visibility.Visible : Visibility.Collapsed;
            ChooseCommand = new DelegateCommand(choose);
            HoverCommand = new DelegateCommand(() =>
            {
                LabelVisibility = Visibility.Visible;
                hover();
            });
            LeaveCommand = new DelegateCommand(() => LabelVisibility = Visibility.Collapsed);
            X = normalizedCenter.x * VM_SimulationShell.JourneyOverlayWidth - 32f;
            Y = normalizedCenter.y * VM_SimulationShell.JourneyOverlayHeight - 32f;
            HoverCardX = node.Row >= 11 ? -238f : 66f;
            HoverCardY = normalizedCenter.y > 0.65f ? -118f : 0f;
            SimulationIconVisibility = node.Kind == JourneyNodeKind.Simulation ? Visibility.Visible : Visibility.Collapsed;
            ConditionIconVisibility = node.Kind == JourneyNodeKind.Condition ? Visibility.Visible : Visibility.Collapsed;
            UpgradeIconVisibility = node.Kind == JourneyNodeKind.Upgrade ? Visibility.Visible : Visibility.Collapsed;
            EventIconVisibility = (node.Kind == JourneyNodeKind.Event || node.Kind == JourneyNodeKind.Refresh) ? Visibility.Visible : Visibility.Collapsed;
            FinaleIconVisibility = node.Kind == JourneyNodeKind.Finale ? Visibility.Visible : Visibility.Collapsed;
            RewardIconVisibility = node.Kind == JourneyNodeKind.Reward && node.Row != 0 ? Visibility.Visible : Visibility.Collapsed;
            OpeningFernVisibility = node.Row == 0 && node.Column == 0 ? Visibility.Visible : Visibility.Collapsed;
            OpeningWaterVisibility = node.Row == 0 && node.Column == 1 ? Visibility.Visible : Visibility.Collapsed;
            OpeningPineVisibility = node.Row == 0 && node.Column == 2 ? Visibility.Visible : Visibility.Collapsed;
        }

        public string NodeId { get; }
        public string Title { get; }
        public string Description { get; }
        public string Status { get; }
        public string Slot { get; }
        public string Kind { get; }
        public bool CanChoose { get; }
        public Visibility AvailableVisibility { get; }
        public Visibility SelectedPulseVisibility { get; }
        public Visibility SelectedStaticVisibility { get; }
        public DelegateCommand ChooseCommand { get; }
        public DelegateCommand HoverCommand { get; }
        public DelegateCommand LeaveCommand { get; }
        public Visibility LabelVisibility
        {
            get => labelVisibility;
            private set
            {
                if (labelVisibility == value) return;
                labelVisibility = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LabelVisibility)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HoverZIndex)));
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        public float X { get; }
        public float Y { get; }
        public float HoverCardX { get; private set; }
        public float HoverCardY { get; }
        public int HoverZIndex => labelVisibility == Visibility.Visible ? 10 : 0;
        public void PlaceHoverCard(float horizontalOffset, float viewportWidth)
        {
            var viewportX = X - horizontalOffset;
            HoverCardX = viewportX + 296f > viewportWidth ? -238f : 66f;
            HoverCardX = Mathf.Max(HoverCardX, 8f - viewportX);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HoverCardX)));
        }
        public Visibility SimulationIconVisibility { get; }
        public Visibility ConditionIconVisibility { get; }
        public Visibility UpgradeIconVisibility { get; }
        public Visibility EventIconVisibility { get; }
        public Visibility FinaleIconVisibility { get; }
        public Visibility RewardIconVisibility { get; }
        public Visibility OpeningFernVisibility { get; }
        public Visibility OpeningWaterVisibility { get; }
        public Visibility OpeningPineVisibility { get; }
    }

    public sealed class JourneyMapRowItem
    {
        public JourneyMapRowItem(int stage, string heading, JourneyMapNodeItem[] nodes)
        {
            Stage = stage.ToString("00", CultureInfo.InvariantCulture);
            Heading = heading;
            Nodes = nodes;
        }

        public string Stage { get; }
        public string Heading { get; }
        public JourneyMapNodeItem[] Nodes { get; }
    }

    public sealed class JourneyRewardChoiceItem
    {
        public JourneyRewardChoiceItem(string label, Action choose, bool canChoose = true, string trinketId = null)
        {
            var lineBreak = label.IndexOf('\n');
            Title = lineBreak < 0 ? label : label.Substring(0, lineBreak);
            Description = lineBreak < 0 ? string.Empty : label.Substring(lineBreak + 1);
            CanChoose = canChoose;
            TrinketId = trinketId;
            ChooseCommand = new DelegateCommand(() => { if (CanChoose) choose(); });
        }

        public string Title { get; }
        public string Description { get; }
        public bool CanChoose { get; }
        public string TrinketId { get; }
        public DelegateCommand ChooseCommand { get; }
    }

    public sealed class PhaseRewardCard
    {
        internal PhaseRewardCard(string title, string effect, string action)
        {
            Title = title;
            Effect = effect;
            Action = action;
        }

        public string Title { get; }
        public string Effect { get; }
        public string Action { get; }
    }

    public sealed class VM_SimulationShell : MonoBehaviour, INotifyPropertyChanged
    {
        internal const float JourneyOverlayWidth = 3840f;
        internal const float JourneyOverlayHeight = 520f;
        const float MinimumBoardZoom = SpeciesSimulationBoard.MinimumZoomScale;
        const float MaximumBoardZoom = SpeciesSimulationBoard.MaximumZoomScale;
        const float StartingBoardZoom = 1.5f;
        const float BoardZoomStep = 0.25f;
        const float EventReactionDurationSeconds = 3.2f;
        const float EventReactionReadWindowSeconds = 1.35f;
        const int FieldUpdateLimit = 24;
        const double DangerUpdateIntervalSeconds = 10d;
        const int HuntReactionPriority = 1;
        const int BirthReactionPriority = 2;
        const int LossReactionPriority = 3;

        static readonly string[] AnimalSpriteNames =
        {
            "Animals_01_Wolf",
            "Animals_01_Fox",
            "Animals_01_Eagle",
            "Animals_01_Shark",
            "Animals_01_Deer",
            "Animals_01_Rabbit",
            "Animals_01_Cow",
            "Animals_01_Elephant",
            "Animals_01_Owl",
        };

        static readonly string[] TerrainSpriteNames = CreateTerrainSpriteNames();

        static string[] CreateTerrainSpriteNames()
        {
            var names = new string[TerrainTileResolver.AllValidMasks.Count * 4];
            for (var index = 0; index < TerrainTileResolver.AllValidMasks.Count; index++)
            {
                var mask = TerrainTileResolver.AllValidMasks[index];
                names[index] = TerrainTileResolver.GetTerrainSpriteName(TerrainVisualFamily.Grass, mask);
                names[index + TerrainTileResolver.AllValidMasks.Count] =
                    TerrainTileResolver.GetTerrainSpriteName(TerrainVisualFamily.Desert, mask);
                names[index + TerrainTileResolver.AllValidMasks.Count * 2] =
                    TerrainTileResolver.GetTerrainSpriteName(TerrainVisualFamily.Water, mask);
                names[index + TerrainTileResolver.AllValidMasks.Count * 3] =
                    TerrainTileResolver.GetTerrainSpriteName(TerrainVisualFamily.Shore, mask);
            }

            return names;
        }

        SpeciesSimulationPreview preview;
        SpriteAtlas animalSpriteAtlas;
        SpriteAtlas terrainSpriteAtlas;
        Sprite foxSpeciesSprite;
        Sprite rabbitSpeciesSprite;
        TextureSource animalTextureSource;
        TextureSource terrainTextureSource;
        TextureSource flourishTextureSource;
        TextureSource foxTextureSource;
        TextureSource rabbitTextureSource;
        CroppedBitmap[] animalSprites;
        CroppedBitmap[] grassTerrainTiles;
        CroppedBitmap[] desertTerrainTiles;
        CroppedBitmap[] waterTerrainTiles;
        CroppedBitmap[] shoreTerrainTiles;
        CroppedBitmap[] forestEdgeFlourishes;
        bool warnedMissingAtlases;
        SpeciesPreviewState lastState;
        SimulationRunStatus lastRunStatus;
        int lastTick = -1;
        string stateTitle;
        string runStatusText;
        string runDetailsText;
        string experimentalHerbivoreStatLineSummary;
        string statLineContextText;
        string statLineGuide;
        string experimentalUpgradeCountText;
        string currencyText;
        string phaseCurrencyText;
        string currencyLabel;
        string rabbitPurchaseText;
        string phaseRewardText;
        string phaseDecisionTitleText;
        string fieldDataBreakdownText;
        string skipRewardButtonText = "SKIP";
        string fieldDataStatusText;
        string phaseObservationText;
        SimulationFieldUpdate latestMutationFieldUpdate;
        TerrainUpgradePlacement shownTerrainUpgrade;
        bool canContinueJourney;
        string[] fieldDataShopOfferTexts = new string[5];
        bool[] canBuyFieldDataShopOffers = new bool[5];
        bool[] canRerollFieldDataShopOffers = new bool[5];
        Visibility[] fieldDataShopOfferVisibilities = new Visibility[5];
        Visibility[] fieldDataShopRerollVisibilities = new Visibility[5];
        bool canRandomIncomeReorder;
        bool canStartChosenIncomeReorder;
        bool canConfirmChosenIncomeReorder;
        string fieldDataShopSummaryText;
        string fieldDataReorderText;
        string fieldDataReorderCostText;
        string[] chosenIncomeOrderDraft = Array.Empty<string>();
        List<ChosenIncomeOrderItem> chosenIncomeOrderItems = new List<ChosenIncomeOrderItem>();
        string fieldDataChosenOrderText;
        Visibility fieldDataShopVisibility;
        Visibility fieldDataReorderDraftVisibility;
        Visibility rewardChoicePanelVisibility;
        string settingsMessage;
        string gridWidthText;
        string gridHeightText;
        string baseSeedText;
        string maximumPopulationText;
        string minimumPopulationText;
        string runTicksText;
        string phaseLengthTicksText;
        string stepIntervalText;
        string plantProbabilityText;
        string herbivoreProbabilityText;
        string carnivoreProbabilityText;
        string plantStartingPopulationText;
        string herbivoreStartingPopulationText;
        string carnivoreStartingPopulationText;
        string foxAttackCooldownTicksText;
        bool coupledSpeciesResponsesEnabled;
        bool randomizeSeedOnStart;
        bool continuousPhasesEnabled;
        bool canEditSettings;
        bool developerMode;
        int selectedRuleSpeciesIndex;
        SpeciesRuleEditValues ruleValues = new SpeciesRuleEditValues();
        string[] speciesTabs = Array.Empty<string>();
        SpeciesId[] speciesTabIds = Array.Empty<SpeciesId>();
        string[] playerSpeciesOptions = Array.Empty<string>();
        SpeciesId[] playerSpeciesIds = Array.Empty<SpeciesId>();
        int selectedPlayerSpeciesIndex;
        bool canStart;
        bool canPause;
        bool canResume;
        bool canEnd;
        float boardZoom = StartingBoardZoom;
        bool canContinueWithoutUpgrade;
        bool canPurchaseRewardOption1;
        bool canPurchaseRewardOption2;
        bool canPurchaseRewardOption3;
        bool canBuyRabbit;
        bool canPlayNextSimulation;
        string rewardOption1Text;
        string rewardOption2Text;
        string rewardOption3Text;
        PhaseRewardCard rewardOption1Card;
        PhaseRewardCard rewardOption2Card;
        PhaseRewardCard rewardOption3Card;
        Visibility noPhaseMutationsVisibility;
        string rewardOption1Id;
        string rewardOption2Id;
        string rewardOption3Id;
        string selectedUpgradeSummaryText;
        string resultsTitleText;
        string resultsMessageText;
        string playNextSimulationText;
        string[] scenarioOptions = Array.Empty<string>();
        int selectedScenarioIndex;
        string scenarioText;
        string playerSpeciesText;
        string rosterText;
        string phaseText;
        string journeyMapSummary;
        string journeyRewardTitle;
        string journeyRewardDescription;
        string journeyResultSummaryText;
        JourneyMapRowItem[] journeyMapRows = Array.Empty<JourneyMapRowItem>();
        JourneyMapNodeItem[] journeyMapNodes = Array.Empty<JourneyMapNodeItem>();
        JourneyMapAsset journeyGeometryMap;
        float journeyMapFocusX;
        JourneyNodeAsset journeyFocusedNode;
        Geometry journeyMapRouteGeometry;
        Geometry journeyMapFocusGeometry;
        string journeyDetailTitle = "FOREST EDGE";
        string journeyDetailKind = "SIMULATION";
        string journeyDetailStatus = "CURRENT";
        string journeyDetailDescription = "The first six phases of one continuous ecological experiment.";
        string journeyDetailReward = "The same biome continues into every cycle.";
        Visibility journeyDetailSimulationIconVisibility = Visibility.Visible;
        Visibility journeyDetailConditionIconVisibility = Visibility.Collapsed;
        Visibility journeyDetailUpgradeIconVisibility = Visibility.Collapsed;
        Visibility journeyDetailEventIconVisibility = Visibility.Collapsed;
        Visibility journeyDetailFinaleIconVisibility = Visibility.Collapsed;
        Visibility journeyDetailRewardIconVisibility = Visibility.Collapsed;
        JourneyRewardChoiceItem[] journeyRewardItems = Array.Empty<JourneyRewardChoiceItem>();
        bool journeyMapPreviewOpen;
        bool launchSelectionOpen;
        bool resumeAfterJourneyMap;
        enum FieldDataNodeNavigation { Settlement, MapToShop, Shopping, MapToSimulation }
        FieldDataNodeNavigation fieldDataNodeNavigation;
        bool showSummerJourneyBackdrop;
        int herbivorePopulation;
        int carnivorePopulation;
        int herbivorePopulationMaximum;
        int carnivorePopulationMaximum;
        string herbivorePopulationText;
        string carnivorePopulationText;
        string plantPopulationText;
        string eventReactionTitleText;
        string eventReactionMessageText;
        float eventReactionRemainingSeconds;
        int eventReactionPriority;
        int pendingRabbitCombatDeaths;
        int pendingRabbitStarvationDeaths;
        int pendingRabbitOtherDeaths;
        int pendingRabbitBirths;
        int pendingFoxBirths;
        VM_SimulationBoard boardInspector;
        SimulationFieldUpdate selectedFieldUpdate;
        readonly HashSet<int> occupiedFieldBurrows = new HashSet<int>();
        readonly List<SimulationFieldUpdate> fieldUpdatesThisFrame = new List<SimulationFieldUpdate>();
        int fieldMapStartTick;
        double lastDangerUpdateAt = double.NegativeInfinity;
        SimulationTimelineItem[] phaseTimelineItems = Array.Empty<SimulationTimelineItem>();
        int phaseTimelineCachedCount = -1;
        int phaseTimelineCachedPhase;
        bool phaseTimelineCachedComplete;
        Helper_SceneTransition sceneTransition;
        Helper_ProfileSession profileSession;
        Action desktopClose;
        readonly StringBuilder rosterTextBuilder = new StringBuilder();
        Visibility settingsVisibility;
        Visibility runningVisibility;
        Visibility pausedVisibility;
        Visibility phaseDecisionVisibility;
        Visibility fieldDataPanelVisibility;
        Visibility fieldDataPopulationControlsVisibility;
        Visibility journeyMapVisibility;
        Visibility journeyMapPreviewButtonVisibility;
        Visibility fieldDataTestRouteVisibility;
        Visibility journeyMapHudButtonVisibility;
        Visibility journeyNodePopupVisibility;
        Visibility journeyNewRunVisibility;
        Visibility journeyMapCloseVisibility;
        Visibility journeyResultsVisibility;
        Visibility rabbitPurchaseVisibility;
        Visibility rewardsVisibility;
        Visibility resultsVisibility;
        Visibility experimentalHerbivoreStatLineSummaryVisibility;
        Visibility experimentalUpgradeCountVisibility;
        Visibility rewardOption3Visibility;
        Visibility rewardOption1Visibility;
        Visibility rewardOption2Visibility;
        Visibility boardVisibility;
        Visibility eventReactionVisibility = Visibility.Collapsed;
        Visibility eventReactionRabbitVisibility = Visibility.Collapsed;
        Visibility eventReactionFoxVisibility = Visibility.Collapsed;
        Visibility endConfirmationVisibility = Visibility.Collapsed;
        Visibility fieldNotesVisibility = Visibility.Collapsed;
        Visibility optionsVisibility = Visibility.Collapsed;
        bool resumeAfterOptions;
        bool resumeAfterEndCancellation;

        public event PropertyChangedEventHandler PropertyChanged;

        public DelegateCommand StartCommand { get; private set; }
        public DelegateCommand PauseCommand { get; private set; }
        public DelegateCommand ToggleOptionsCommand { get; private set; }
        public DelegateCommand ToggleAudioMuteCommand { get; private set; }
        public DelegateCommand ResumeCommand { get; private set; }
        public DelegateCommand ZoomOutCommand { get; private set; }
        public DelegateCommand ResetZoomCommand { get; private set; }
        public DelegateCommand ZoomInCommand { get; private set; }
        public DelegateCommand EndCommand { get; private set; }
        public DelegateCommand ConfirmEndCommand { get; private set; }
        public DelegateCommand CancelEndConfirmationCommand { get; private set; }
        public DelegateCommand ResetCommand { get; private set; }
        public DelegateCommand PurchaseRewardOption1Command { get; private set; }
        public DelegateCommand PurchaseRewardOption2Command { get; private set; }
        public DelegateCommand PurchaseRewardOption3Command { get; private set; }
        public DelegateCommand BuyRabbitCommand { get; private set; }
        public JourneyRewardChoiceItem[] PopulationControlItems { get; private set; } = Array.Empty<JourneyRewardChoiceItem>();
        public string FoodSupplyText
        {
            get
            {
                if (preview?.Run == null || preview.PlayerSpecies.Value != "rabbit") return PlantPopulationText;
                var food = new FoodPressureSnapshot(preview.Run, SpeciesIds.Plant);
                return food.Plants == 0 ? "PLANTS: 0 / EMPTY"
                    : $"PLANTS: {food.Plants} ({food.Change:+0;-0;0})";
            }
        }
        public string FoodPressureText => preview?.FoodPressureText ?? string.Empty;
        public string PopulationActionMessage => preview?.PopulationActionMessage ?? string.Empty;

        public DelegateCommand ContinueWithoutUpgradeCommand { get; private set; }
        public DelegateCommand ContinueJourneyCommand { get; private set; }
        public DelegateCommand AddRabbitsCommand { get; private set; }
        public DelegateCommand RemoveRabbitsCommand { get; private set; }
        public DelegateCommand AddFoxesCommand { get; private set; }
        public DelegateCommand RemoveFoxesCommand { get; private set; }
        public DelegateCommand AddPlantsCommand { get; private set; }
        public DelegateCommand RemovePlantsCommand { get; private set; }
        public DelegateCommand BuyFieldDataShopOffer1Command { get; private set; }
        public DelegateCommand BuyFieldDataShopOffer2Command { get; private set; }
        public DelegateCommand BuyFieldDataShopOffer3Command { get; private set; }
        public DelegateCommand BuyFieldDataShopOffer4Command { get; private set; }
        public DelegateCommand BuyFieldDataShopOffer5Command { get; private set; }
        public DelegateCommand RerollFieldDataShopOffer1Command { get; private set; }
        public DelegateCommand RerollFieldDataShopOffer2Command { get; private set; }
        public DelegateCommand RerollFieldDataShopOffer3Command { get; private set; }
        public DelegateCommand RerollFieldDataShopOffer4Command { get; private set; }
        public DelegateCommand RerollFieldDataShopOffer5Command { get; private set; }
        public DelegateCommand RandomIncomeReorderCommand { get; private set; }
        public DelegateCommand StartChosenIncomeReorderCommand { get; private set; }
        public DelegateCommand ConfirmChosenIncomeReorderCommand { get; private set; }
        public DelegateCommand CancelChosenIncomeReorderCommand { get; private set; }
        public DelegateCommand PlayNextSimulationCommand { get; private set; }
        public DelegateCommand RetryPermanentSettlementCommand { get; private set; }
        public DelegateCommand OpenJourneyMapCommand { get; private set; }
        public DelegateCommand ContinueLaunchSelectionCommand { get; private set; }
        public DelegateCommand LeaveLaunchSelectionCommand { get; private set; }
        public DelegateCommand StartFieldDataTestJourneyCommand { get; private set; }
        public DelegateCommand CloseJourneyMapCommand { get; private set; }
        public DelegateCommand StartNewJourneyCommand { get; private set; }
        public DelegateCommand CancelJourneyRewardCommand { get; private set; }
        public DelegateCommand ToggleJourneyBackdropCommand { get; private set; }
        public DelegateCommand ApplySettingsCommand { get; private set; }
        public DelegateCommand SaveSettingsCommand { get; private set; }
        public DelegateCommand ApplySpeciesRulesCommand { get; private set; }
        public DelegateCommand ReturnToLabCommand { get; private set; }
        public DelegateCommand CloseWindowCommand { get; private set; }
        public DelegateCommand ToggleMaximizeCommand { get; private set; }
        public bool IsWindowMaximized { get; private set; }
        public DelegateCommand ShowFieldNotesCommand { get; private set; }
        public DelegateCommand CloseFieldNotesCommand { get; private set; }
        public DelegateCommand SetPlaybackSpeedCommand { get; private set; }

        public string StateTitle => stateTitle;
        public string RunStatusText => runStatusText;
        public string RunDetailsText => runDetailsText;
        public string ObjectiveText => preview?.Run?.Status == SimulationRunStatus.AwaitingDecision
            ? "Choose a Mutation or skip to continue."
            : preview?.PlayerSpecies.Value == "rabbit"
                ? "Keep the rabbits alive."
                : "Keep your species alive.";
        public double PhaseProgress { get; private set; }
        public string ExperimentalHerbivoreStatLineSummary => experimentalHerbivoreStatLineSummary;
        public string StatLineContextText => statLineContextText;
        public string StatLineGuide => statLineGuide;
        public string ExperimentalUpgradeCountText => experimentalUpgradeCountText;
        public string CurrencyText => currencyText;
        public string CurrencyLabel => currencyLabel;
        public string PhaseCurrencyText => phaseCurrencyText;
        public string RabbitPurchaseText => rabbitPurchaseText;
        public string PhaseRewardText => phaseRewardText;
        public Visibility PhaseRewardVisibility => string.IsNullOrWhiteSpace(phaseRewardText) ? Visibility.Collapsed : Visibility.Visible;
        public string PhaseDecisionTitleText => phaseDecisionTitleText;
        public string FieldDataBreakdownText => fieldDataBreakdownText;
        public string SkipRewardButtonText => skipRewardButtonText;
        public string FieldDataStatusText => fieldDataStatusText;
        public string PhaseObservationText => phaseObservationText;
        public Visibility PhaseObservationVisibility => string.IsNullOrEmpty(phaseObservationText) ? Visibility.Collapsed : Visibility.Visible;
        public bool CanContinueJourney => canContinueJourney;
        public string FieldDataContinueText => preview?.FieldDataSession?.State == FieldDataJourneyFlowState.Shop
            ? "RETURN TO MAP" : "CONTINUE";
        public string FieldDataShopSummaryText => fieldDataShopSummaryText;
        public string FieldDataReorderText => fieldDataReorderText;
        public string FieldDataReorderCostText => fieldDataReorderCostText;
        public string FieldDataChosenOrderText => fieldDataChosenOrderText;
        public List<ChosenIncomeOrderItem> ChosenIncomeOrderItems => chosenIncomeOrderItems;
        public Visibility FieldDataShopVisibility => fieldDataShopVisibility;
        public Visibility FieldDataReorderDraftVisibility => fieldDataReorderDraftVisibility;
        public Visibility FieldDataRewardChoicesVisibility => rewardChoicePanelVisibility;
        public string FieldDataShopOffer1Text => fieldDataShopOfferTexts[0];
        public string FieldDataShopOffer2Text => fieldDataShopOfferTexts[1];
        public string FieldDataShopOffer3Text => fieldDataShopOfferTexts[2];
        public string FieldDataShopOffer4Text => fieldDataShopOfferTexts[3];
        public string FieldDataShopOffer5Text => fieldDataShopOfferTexts[4];
        public bool CanBuyFieldDataShopOffer1 => canBuyFieldDataShopOffers[0];
        public bool CanBuyFieldDataShopOffer2 => canBuyFieldDataShopOffers[1];
        public bool CanBuyFieldDataShopOffer3 => canBuyFieldDataShopOffers[2];
        public bool CanBuyFieldDataShopOffer4 => canBuyFieldDataShopOffers[3];
        public bool CanBuyFieldDataShopOffer5 => canBuyFieldDataShopOffers[4];
        public bool CanRerollFieldDataShopOffer1 => canRerollFieldDataShopOffers[0];
        public bool CanRerollFieldDataShopOffer2 => canRerollFieldDataShopOffers[1];
        public bool CanRerollFieldDataShopOffer3 => canRerollFieldDataShopOffers[2];
        public bool CanRerollFieldDataShopOffer4 => canRerollFieldDataShopOffers[3];
        public bool CanRerollFieldDataShopOffer5 => canRerollFieldDataShopOffers[4];
        public Visibility FieldDataShopReroll1Visibility => fieldDataShopRerollVisibilities[0];
        public Visibility FieldDataShopReroll2Visibility => fieldDataShopRerollVisibilities[1];
        public Visibility FieldDataShopReroll3Visibility => fieldDataShopRerollVisibilities[2];
        public Visibility FieldDataShopReroll4Visibility => fieldDataShopRerollVisibilities[3];
        public Visibility FieldDataShopReroll5Visibility => fieldDataShopRerollVisibilities[4];
        public Visibility FieldDataShopOffer1Visibility => fieldDataShopOfferVisibilities[0];
        public Visibility FieldDataShopOffer2Visibility => fieldDataShopOfferVisibilities[1];
        public Visibility FieldDataShopOffer3Visibility => fieldDataShopOfferVisibilities[2];
        public Visibility FieldDataShopOffer4Visibility => fieldDataShopOfferVisibilities[3];
        public Visibility FieldDataShopOffer5Visibility => fieldDataShopOfferVisibilities[4];
        public bool CanRandomIncomeReorder => canRandomIncomeReorder;
        public bool CanStartChosenIncomeReorder => canStartChosenIncomeReorder;
        public bool CanConfirmChosenIncomeReorder => canConfirmChosenIncomeReorder;
        public string AddRabbitsText => preview?.FieldDataSession == null ? "ADD 1 RABBIT · 10 FD"
            : $"ADD 1 RABBIT · 10 FD · {preview.FieldDataSession.RabbitPurchasesRemaining} LEFT";
        public string RemoveRabbitsText => "REMOVE 1 RABBIT · 10 FD";
        public string AddFoxesText => "ADD 1 FOX · 10 FD";
        public string RemoveFoxesText => "REMOVE 1 FOX · 10 FD";
        public string AddPlantsText => "ADD 5 PLANTS · 10 FD";
        public string RemovePlantsText => "REMOVE 5 PLANTS · 10 FD";
        public string ScenarioText => scenarioText;
        public string PlayerSpeciesText => playerSpeciesText;
        public string RosterText => rosterText;
        public string PhaseText => phaseText;
        public string JourneyMapSummary => journeyMapSummary;
        public FieldDataRouteNodeItem[] FieldDataRouteNodes { get; private set; } = Array.Empty<FieldDataRouteNodeItem>();
        public Visibility FieldDataRouteMapVisibility => preview?.ConfiguredFieldDataJourney != null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility JourneyMapScrollHintVisibility => preview?.ConfiguredFieldDataJourney == null ? Visibility.Visible : Visibility.Collapsed;
        public string JourneyMapHeaderText => preview?.PlayerSpecies.Value == "fox"
            ? "FOREST EDGE / FOX EXPEDITION" : "FOREST EDGE / RABBIT EXPEDITION";
        public string JourneyMapEncounterText => preview?.ConfiguredFieldDataJourney != null ? "5 NODES / 18 ROUNDS"
            : preview?.PlayerSpecies.Value == "fox" ? "12 ROUNDS / 2 HABITATS" : "13 ENCOUNTERS PER ROUTE";
        public string JourneyMapPathText => preview?.ConfiguredFieldDataJourney != null ? "3 simulations / 2 shops"
            : preview?.PlayerSpecies.Value == "fox" ? "Choose a trailhead" : "Three ways to begin";
        public string FieldDataTestRouteButtonText => preview?.ConfiguredFieldDataJourney == null
            ? "VIEW FIELD DATA TEST ROUTE" : "START THIS ROUTE";
        public string JourneyRewardTitle => journeyRewardTitle;
        public string JourneyRewardDescription => journeyRewardDescription;
        public string JourneyResultSummaryText => journeyResultSummaryText;
        public JourneyMapRowItem[] JourneyMapRows => journeyMapRows;
        public JourneyMapNodeItem[] JourneyMapNodes => journeyMapNodes;
        public float JourneyMapOverlayWidth => JourneyOverlayWidth;
        public float JourneyMapOverlayHeight => JourneyOverlayHeight;
        public float JourneyMapFocusX => journeyMapFocusX;
        public Geometry JourneyMapRouteGeometry => journeyMapRouteGeometry;
        public Geometry JourneyMapFocusGeometry => journeyMapFocusGeometry;
        public Visibility JourneySeasonalBackdropVisibility => showSummerJourneyBackdrop ? Visibility.Collapsed : Visibility.Visible;
        public Visibility JourneySummerBackdropVisibility => showSummerJourneyBackdrop ? Visibility.Visible : Visibility.Collapsed;
        public string JourneyBackdropLabel => showSummerJourneyBackdrop ? "SUMMER TRAILS" : "FOUR SEASONS";
        public string JourneyDetailTitle => journeyDetailTitle;
        public string JourneyDetailKind => journeyDetailKind;
        public string JourneyDetailStatus => journeyDetailStatus;
        public string JourneyDetailDescription => journeyDetailDescription;
        public string JourneyDetailReward => journeyDetailReward;
        public Visibility JourneyDetailSimulationIconVisibility => journeyDetailSimulationIconVisibility;
        public Visibility JourneyDetailConditionIconVisibility => journeyDetailConditionIconVisibility;
        public Visibility JourneyDetailUpgradeIconVisibility => journeyDetailUpgradeIconVisibility;
        public Visibility JourneyDetailEventIconVisibility => journeyDetailEventIconVisibility;
        public Visibility JourneyDetailFinaleIconVisibility => journeyDetailFinaleIconVisibility;
        public Visibility JourneyDetailRewardIconVisibility => journeyDetailRewardIconVisibility;
        public JourneyRewardChoiceItem[] JourneyRewardItems => journeyRewardItems;
        public int HerbivorePopulation => herbivorePopulation;
        public int CarnivorePopulation => carnivorePopulation;
        public int HerbivorePopulationMaximum => herbivorePopulationMaximum;
        public int CarnivorePopulationMaximum => carnivorePopulationMaximum;
        public string HerbivorePopulationText => herbivorePopulationText;
        public string CarnivorePopulationText => carnivorePopulationText;
        public string PlantPopulationText => plantPopulationText;
        public string EventReactionTitleText => eventReactionTitleText;
        public string EventReactionMessageText => eventReactionMessageText;
        public Visibility EventReactionVisibility => eventReactionVisibility;
        public Visibility EventReactionRabbitVisibility => eventReactionRabbitVisibility;
        public Visibility EventReactionFoxVisibility => eventReactionFoxVisibility;
        public ObservableCollection<SimulationFieldUpdate> RecentFieldUpdates { get; } = new ObservableCollection<SimulationFieldUpdate>();
        public Visibility NoFieldUpdatesVisibility => RecentFieldUpdates.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility FieldUpdateSelectionVisibility => SelectedFieldUpdate == null ? Visibility.Collapsed : Visibility.Visible;
        public SimulationFieldUpdate SelectedFieldUpdate
        {
            get => selectedFieldUpdate;
            set
            {
                if (ReferenceEquals(selectedFieldUpdate, value)) return;
                selectedFieldUpdate?.SetArrowOffset(0);
                selectedFieldUpdate = value;
                if (value != null)
                {
                    boardInspector?.FocusFieldUpdate(value);
                    SimulationSoundPalette.Play(gameObject, SimulationSound.Selection);
                }
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedFieldUpdate)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FieldUpdateSelectionVisibility)));
            }
        }
        public DelegateCommand ReturnToHabitatCommand { get; private set; }
        public DelegateCommand FollowSuggestedCreatureCommand { get; private set; }
        public SimulationTimelineItem[] PhaseTimelineItems => phaseTimelineItems;
        public float BoardZoom => boardZoom;
        public string BoardZoomText => $"{Mathf.RoundToInt(boardZoom * 100f)}%";
        public bool IsHalfSpeed => preview?.PlaybackSpeed == 0.5f;
        public bool IsNormalSpeed => preview == null || preview.PlaybackSpeed == 1f;
        public bool IsDoubleSpeed => preview?.PlaybackSpeed == 2f;
        public bool IsTripleSpeed => preview?.PlaybackSpeed == 3f;
        public bool IsQuadSpeed => preview?.PlaybackSpeed == 4f;
        public bool CanZoomOut => boardZoom > MinimumBoardZoom;
        public bool CanZoomIn => boardZoom < MaximumBoardZoom;
        public string SettingsMessage => settingsMessage;
        public string GridWidthText
        {
            get => gridWidthText;
            set => Set(ref gridWidthText, value, nameof(GridWidthText));
        }
        public string GridHeightText
        {
            get => gridHeightText;
            set => Set(ref gridHeightText, value, nameof(GridHeightText));
        }
        public string BaseSeedText
        {
            get => baseSeedText;
            set => Set(ref baseSeedText, value, nameof(BaseSeedText));
        }
        public string MaximumPopulationText
        {
            get => maximumPopulationText;
            set => Set(ref maximumPopulationText, value, nameof(MaximumPopulationText));
        }
        public string MinimumPopulationText
        {
            get => minimumPopulationText;
            set => Set(ref minimumPopulationText, value, nameof(MinimumPopulationText));
        }
        public string RunTicksText
        {
            get => runTicksText;
            set => Set(ref runTicksText, value, nameof(RunTicksText));
        }
        public string PhaseLengthTicksText
        {
            get => phaseLengthTicksText;
            set => Set(ref phaseLengthTicksText, value, nameof(PhaseLengthTicksText));
        }
        public string StepIntervalText
        {
            get => stepIntervalText;
            set => Set(ref stepIntervalText, value, nameof(StepIntervalText));
        }
        public string PlantProbabilityText
        {
            get => plantProbabilityText;
            set => Set(ref plantProbabilityText, value, nameof(PlantProbabilityText));
        }
        public string HerbivoreProbabilityText
        {
            get => herbivoreProbabilityText;
            set => Set(ref herbivoreProbabilityText, value, nameof(HerbivoreProbabilityText));
        }
        public string CarnivoreProbabilityText
        {
            get => carnivoreProbabilityText;
            set => Set(ref carnivoreProbabilityText, value, nameof(CarnivoreProbabilityText));
        }
        public string PlantStartingPopulationText
        {
            get => plantStartingPopulationText;
            set => Set(ref plantStartingPopulationText, value, nameof(PlantStartingPopulationText));
        }
        public string HerbivoreStartingPopulationText
        {
            get => herbivoreStartingPopulationText;
            set => Set(ref herbivoreStartingPopulationText, value, nameof(HerbivoreStartingPopulationText));
        }
        public string CarnivoreStartingPopulationText
        {
            get => carnivoreStartingPopulationText;
            set => Set(ref carnivoreStartingPopulationText, value, nameof(CarnivoreStartingPopulationText));
        }
        public string FoxAttackCooldownTicksText
        {
            get => foxAttackCooldownTicksText;
            set => Set(ref foxAttackCooldownTicksText, value, nameof(FoxAttackCooldownTicksText));
        }
        public bool CoupledSpeciesResponsesEnabled
        {
            get => coupledSpeciesResponsesEnabled;
            set
            {
                if (coupledSpeciesResponsesEnabled == value)
                {
                    return;
                }

                coupledSpeciesResponsesEnabled = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CoupledSpeciesResponsesEnabled)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CoupledSpeciesResponsesToggleText)));
            }
        }
        public string CoupledSpeciesResponsesToggleText => coupledSpeciesResponsesEnabled
            ? "COUPLED RABBIT/FOX RESPONSES: ON (EXPERIMENTAL)"
            : "COUPLED RABBIT/FOX RESPONSES: OFF (EXPERIMENTAL)";
        public bool RandomizeSeedOnStart
        {
            get => randomizeSeedOnStart;
            set => Set(ref randomizeSeedOnStart, value, nameof(RandomizeSeedOnStart));
        }
        public bool ContinuousPhasesEnabled
        {
            get => continuousPhasesEnabled;
            set => Set(ref continuousPhasesEnabled, value, nameof(ContinuousPhasesEnabled));
        }
        public bool CanEditSettings => canEditSettings;
        public bool DeveloperMode
        {
            get => developerMode;
            set
            {
                if (developerMode == value)
                {
                    return;
                }

                developerMode = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DeveloperMode)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DeveloperSettingsVisibility)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlayerSettingsVisibility)));
                Refresh(true);
            }
        }
        public Visibility DeveloperSettingsVisibility => developerMode ? Visibility.Visible : Visibility.Collapsed;
        public Visibility PlayerSettingsVisibility => Visibility.Visible;
        public string[] SpeciesTabs => speciesTabs;
        public int SelectedRuleSpeciesIndex
        {
            get => selectedRuleSpeciesIndex;
            set
            {
                if (selectedRuleSpeciesIndex == value)
                {
                    return;
                }

                selectedRuleSpeciesIndex = Mathf.Clamp(value, 0, Mathf.Max(0, speciesTabs.Length - 1));
                LoadRuleValues();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedRuleSpeciesIndex)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedRuleSpeciesTitle)));
            }
        }
        public string SelectedRuleSpeciesTitle => speciesTabs.Length == 0
            ? "SPECIES RULES"
            : speciesTabs[selectedRuleSpeciesIndex] + " RULES";
        public bool MovementEnabled { get => ruleValues.MovementEnabled; set => SetRule(ref ruleValues.MovementEnabled, value, nameof(MovementEnabled)); }
        public string MovementSpeedText { get => ruleValues.MovementSpeed; set => SetRule(ref ruleValues.MovementSpeed, value, nameof(MovementSpeedText)); }
        public int MovementPattern { get => ruleValues.MovementPattern; set => SetRule(ref ruleValues.MovementPattern, value, nameof(MovementPattern)); }
        public bool AttackEnabled { get => ruleValues.AttackEnabled; set => SetRule(ref ruleValues.AttackEnabled, value, nameof(AttackEnabled)); }
        public string AttackAmountText { get => ruleValues.AttackAmount; set => SetRule(ref ruleValues.AttackAmount, value, nameof(AttackAmountText)); }
        public int AttackPattern { get => ruleValues.AttackPattern; set => SetRule(ref ruleValues.AttackPattern, value, nameof(AttackPattern)); }
        public string BlockAmountText { get => ruleValues.BlockAmount; set => SetRule(ref ruleValues.BlockAmount, value, nameof(BlockAmountText)); }
        public int BlockPattern { get => ruleValues.BlockPattern; set => SetRule(ref ruleValues.BlockPattern, value, nameof(BlockPattern)); }
        public int DietTarget { get => ruleValues.DietTarget; set => SetRule(ref ruleValues.DietTarget, value, nameof(DietTarget)); }
        public int DietPattern { get => ruleValues.DietPattern; set => SetRule(ref ruleValues.DietPattern, value, nameof(DietPattern)); }
        public int ReproductionPattern { get => ruleValues.ReproductionPattern; set => SetRule(ref ruleValues.ReproductionPattern, value, nameof(ReproductionPattern)); }
        public bool ReproductionEnabled { get => ruleValues.ReproductionEnabled; set => SetRule(ref ruleValues.ReproductionEnabled, value, nameof(ReproductionEnabled)); }
        public string ReproductionChanceText { get => ruleValues.ReproductionChance; set => SetRule(ref ruleValues.ReproductionChance, value, nameof(ReproductionChanceText)); }
        public string ReproductionNeighborCountText { get => ruleValues.ReproductionNeighborCount; set => SetRule(ref ruleValues.ReproductionNeighborCount, value, nameof(ReproductionNeighborCountText)); }
        public string ReproductionFoodRequiredText { get => ruleValues.ReproductionFoodRequired; set => SetRule(ref ruleValues.ReproductionFoodRequired, value, nameof(ReproductionFoodRequiredText)); }
        public string MaxReproductionGroupSizeText { get => ruleValues.MaxReproductionGroupSize; set => SetRule(ref ruleValues.MaxReproductionGroupSize, value, nameof(MaxReproductionGroupSizeText)); }
        public string StartingEnergyText { get => ruleValues.StartingEnergy; set => SetRule(ref ruleValues.StartingEnergy, value, nameof(StartingEnergyText)); }
        public string MaximumEnergyText { get => ruleValues.MaximumEnergy; set => SetRule(ref ruleValues.MaximumEnergy, value, nameof(MaximumEnergyText)); }
        public string LitterMinimumText { get => ruleValues.LitterMinimum; set => SetRule(ref ruleValues.LitterMinimum, value, nameof(LitterMinimumText)); }
        public string LitterMaximumText { get => ruleValues.LitterMaximum; set => SetRule(ref ruleValues.LitterMaximum, value, nameof(LitterMaximumText)); }
        public string ForageBelowEnergyText { get => ruleValues.ForageBelowEnergy; set => SetRule(ref ruleValues.ForageBelowEnergy, value, nameof(ForageBelowEnergyText)); }
        public string EnergyValueText { get => ruleValues.EnergyValue; set => SetRule(ref ruleValues.EnergyValue, value, nameof(EnergyValueText)); }
        public string MetabolismText { get => ruleValues.Metabolism; set => SetRule(ref ruleValues.Metabolism, value, nameof(MetabolismText)); }
        public string VisionRangeText { get => ruleValues.VisionRange; set => SetRule(ref ruleValues.VisionRange, value, nameof(VisionRangeText)); }
        public string IntelligenceText { get => ruleValues.Intelligence; set => SetRule(ref ruleValues.Intelligence, value, nameof(IntelligenceText)); }
        public bool WiltEnabled { get => ruleValues.WiltEnabled; set => SetRule(ref ruleValues.WiltEnabled, value, nameof(WiltEnabled)); }
        public string WiltChanceText { get => ruleValues.WiltChance; set => SetRule(ref ruleValues.WiltChance, value, nameof(WiltChanceText)); }
        public string CrowdingMetabolismMultiplierText { get => ruleValues.CrowdingMetabolismMultiplier; set => SetRule(ref ruleValues.CrowdingMetabolismMultiplier, value, nameof(CrowdingMetabolismMultiplierText)); }
        public string StartingFoodReserveText { get => ruleValues.StartingFoodReserve; set => SetRule(ref ruleValues.StartingFoodReserve, value, nameof(StartingFoodReserveText)); }
        public bool SeedDropEnabled { get => ruleValues.SeedDropEnabled; set => SetRule(ref ruleValues.SeedDropEnabled, value, nameof(SeedDropEnabled)); }
        public string SeedDropChanceText { get => ruleValues.SeedDropChance; set => SetRule(ref ruleValues.SeedDropChance, value, nameof(SeedDropChanceText)); }
        public bool CanStart => canStart;
        public bool CanPause => canPause;
        public bool CanResume => canResume;
        public bool CanEnd => canEnd;
        public bool CanContinueWithoutUpgrade => canContinueWithoutUpgrade;
        public bool CanPurchaseRewardOption1 => canPurchaseRewardOption1;
        public bool CanPurchaseRewardOption2 => canPurchaseRewardOption2;
        public bool CanPurchaseRewardOption3 => canPurchaseRewardOption3;
        public bool CanBuyRabbit => canBuyRabbit;
        public bool CanAddRabbits => CanBuyFieldDataControl(FieldDataPopulationInterventionKind.AddRabbit);
        public bool CanRemoveRabbits => CanBuyFieldDataControl(FieldDataPopulationInterventionKind.RemoveRabbit);
        public bool CanAddFoxes => CanBuyFieldDataControl(FieldDataPopulationInterventionKind.AddFox);
        public bool CanRemoveFoxes => CanBuyFieldDataControl(FieldDataPopulationInterventionKind.RemoveFox);
        public bool CanAddPlants => CanBuyFieldDataControl(FieldDataPopulationInterventionKind.AddPlants);
        public bool CanRemovePlants => CanBuyFieldDataControl(FieldDataPopulationInterventionKind.RemovePlants);
        public string RewardOption1Text => rewardOption1Text;
        public string RewardOption2Text => rewardOption2Text;
        public string RewardOption3Text => rewardOption3Text;
        public PhaseRewardCard RewardOption1Card => rewardOption1Card;
        public PhaseRewardCard RewardOption2Card => rewardOption2Card;
        public PhaseRewardCard RewardOption3Card => rewardOption3Card;
        public Visibility NoPhaseMutationsVisibility => noPhaseMutationsVisibility;
        public string FieldDataMutationCardCaption => preview?.FieldDataSession?.Progression.UsesGeneLabResearch == true
            ? "EQUIPPED IN GENE LAB\nTHIS JOURNEY ONLY" : "THIS JOURNEY ONLY";
        public string RewardOption1Id => rewardOption1Id;
        public string RewardOption2Id => rewardOption2Id;
        public string RewardOption3Id => rewardOption3Id;
        public string SelectedUpgradeSummaryText => selectedUpgradeSummaryText;
        public string ResultsTitleText => resultsTitleText;
        public string ResultsMessageText => resultsMessageText;
        public string PermanentSettlementDetailsText => preview?.PermanentResults?.Details ?? string.Empty;
        public Visibility PermanentSettlementVisibility => preview?.PermanentResults?.IsPresented == true ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RetryPermanentSettlementVisibility => preview?.PermanentResults?.IsPending == true ? Visibility.Visible : Visibility.Collapsed;
        public string PlayNextSimulationText => playNextSimulationText;
        public bool CanPlayNextSimulation => canPlayNextSimulation;
        public bool CanReturnToLab => preview?.CanLeavePermanentResults != false && resultsVisibility == Visibility.Visible
            && (desktopClose != null
                || (sceneTransition != null
                    && profileSession?.Current?.HasLoadedProfile == true));
        public string ReturnDestinationText => desktopClose != null
            ? "RETURN TO DESKTOP"
            : "RETURN TO LAB";
        // Closing stays disabled during active states; the player must use the
        // separate confirmed End flow before returning to the Lab.
        public bool CanCloseWindow => preview?.CanLeavePermanentResults != false && (lastState == SpeciesPreviewState.Ready
                || lastState == SpeciesPreviewState.Results)
            && (desktopClose != null
                || (sceneTransition != null
                    && profileSession?.Current?.HasLoadedProfile == true));
        public string[] ScenarioOptions => scenarioOptions;
        public string[] PlayerSpeciesOptions => playerSpeciesOptions;
        public int SelectedScenarioIndex
        {
            get => selectedScenarioIndex;
            set
            {
                if (selectedScenarioIndex == value)
                {
                    return;
                }

                selectedScenarioIndex = Mathf.Max(0, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedScenarioIndex)));
                if (preview == null || !preview.SettingsEditable)
                {
                    return;
                }

                var actualScenarioIndex = selectedScenarioIndex - 1;
                if (actualScenarioIndex != preview.SelectedScenarioIndex)
                {
                    preview.TrySelectScenario(actualScenarioIndex, out _);
                    Refresh(true);
                }
            }
        }
        public int SelectedPlayerSpeciesIndex
        {
            get => selectedPlayerSpeciesIndex;
            set
            {
                if (selectedPlayerSpeciesIndex == value)
                {
                    return;
                }

                selectedPlayerSpeciesIndex = Mathf.Clamp(value, 0, Mathf.Max(0, playerSpeciesIds.Length - 1));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedPlayerSpeciesIndex)));
                if (preview == null || !preview.SettingsEditable || playerSpeciesIds.Length == 0)
                {
                    return;
                }

                preview.TrySetPlayerSpecies(playerSpeciesIds[selectedPlayerSpeciesIndex].Value, out _);
                Refresh(true);
            }
        }
        public Visibility SettingsVisibility => settingsVisibility;
        public Visibility RunningVisibility => runningVisibility;
        public Visibility PausedVisibility => pausedVisibility;
        public Visibility PhaseDecisionVisibility => phaseDecisionVisibility;
        public Visibility FieldDataPanelVisibility => fieldDataPanelVisibility;
        public Visibility FieldDataPopulationControlsVisibility => fieldDataPopulationControlsVisibility;
        public Visibility JourneyMapVisibility => journeyMapVisibility;
        public Visibility LaunchSelectionVisibility => launchSelectionOpen ? Visibility.Visible : Visibility.Collapsed;
        public Visibility JourneyMapPreviewButtonVisibility => journeyMapPreviewButtonVisibility;
        public Visibility FieldDataTestRouteVisibility => fieldDataTestRouteVisibility;
        public Visibility JourneyMapHudButtonVisibility => journeyMapHudButtonVisibility;
        public Visibility JourneyNodePopupVisibility => journeyNodePopupVisibility;
        public Visibility JourneyNewRunVisibility => journeyNewRunVisibility;
        public Visibility JourneyMapCloseVisibility => journeyMapCloseVisibility;

        public Visibility JourneyResultsVisibility => journeyResultsVisibility;
        public Visibility RabbitPurchaseVisibility => rabbitPurchaseVisibility;
        public Visibility RewardsVisibility => rewardsVisibility;
        public Visibility ResultsVisibility => resultsVisibility;
        public Visibility ExperimentalHerbivoreStatLineSummaryVisibility => experimentalHerbivoreStatLineSummaryVisibility;
        public Visibility ExperimentalUpgradeCountVisibility => experimentalUpgradeCountVisibility;
        public Visibility RewardOption3Visibility => rewardOption3Visibility;
        public Visibility RewardOption1Visibility => rewardOption1Visibility;
        public Visibility RewardOption2Visibility => rewardOption2Visibility;
        public Visibility BoardVisibility => boardVisibility;
        public Visibility EndConfirmationVisibility => endConfirmationVisibility;
        public Visibility FieldNotesVisibility => fieldNotesVisibility;
        public Visibility OptionsVisibility => optionsVisibility;
        public string AudioOptionText => VM_GalapagOS_Desktop.AudioMuted ? "UNMUTE" : "MUTE";

        internal bool CanUsePlaybackShortcuts => optionsVisibility == Visibility.Collapsed
            && !journeyMapPreviewOpen && !launchSelectionOpen
            && endConfirmationVisibility == Visibility.Collapsed && fieldNotesVisibility == Visibility.Collapsed
            && preview?.State is SpeciesPreviewState.Running or SpeciesPreviewState.Paused;
        internal CroppedBitmap[] AnimalSprites => animalSprites;
        internal CroppedBitmap[] GrassTerrainTiles => grassTerrainTiles;
        internal CroppedBitmap[] ForestEdgeFlourishes => preview?.SelectedScenario?.name == "ForestEdge"
            ? forestEdgeFlourishes : null;
        internal CroppedBitmap[] DesertTerrainTiles => desertTerrainTiles;
        internal CroppedBitmap[] WaterTerrainTiles => waterTerrainTiles;
        internal CroppedBitmap[] ShoreTerrainTiles => shoreTerrainTiles;

        public void Initialize(
            SpeciesSimulationPreview simulationPreview,
            SpriteAtlas animalAtlas = null,
            SpriteAtlas terrainAtlas = null,
            Sprite foxSprite = null,
            Sprite rabbitSprite = null,
            VM_SimulationBoard inspector = null)
        {
            preview = simulationPreview ?? throw new ArgumentNullException(nameof(simulationPreview));
            resumeAfterOptions = false;
            Set(ref optionsVisibility, Visibility.Collapsed, nameof(OptionsVisibility));
            boardInspector = inspector;
            SetSpriteVisuals(animalAtlas, terrainAtlas, foxSprite, rabbitSprite);
            SyncSpeciesTabs();
            SyncScenarioOptions();
            Refresh(true);
            NotifyPlaybackSpeedChanged();
        }

        public void BindSceneTransition(Helper_SceneTransition transition, Helper_ProfileSession profile)
        {
            sceneTransition = transition;
            profileSession = profile;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanReturnToLab)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReturnDestinationText)));
            ReturnToLabCommand?.RaiseCanExecuteChanged();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCloseWindow)));
            CloseWindowCommand?.RaiseCanExecuteChanged();
        }

        public void BindDesktopClose(Action close)
        {
            desktopClose = close;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCloseWindow)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanReturnToLab)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReturnDestinationText)));
            CloseWindowCommand?.RaiseCanExecuteChanged();
            ReturnToLabCommand?.RaiseCanExecuteChanged();
        }

        public void OpenLaunchSelection()
        {
            if (preview == null || preview.State != SpeciesPreviewState.Ready || preview.JourneyMap == null)
                return;
            if (preview.SelectedScenario?.name != VM_ExpeditionSetup.DefaultScenarioId
                || preview.PlayerSpecies.Value != VM_ExpeditionSetup.DefaultPlayerSpeciesId)
            {
                OpenJourneyMapCommand.Execute(null);
                return;
            }
            launchSelectionOpen = true;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LaunchSelectionVisibility)));
        }

        public void SetSpriteVisuals(
            SpriteAtlas animals,
            SpriteAtlas terrain,
            Sprite fox,
            Sprite rabbit)
        {
            if (animalSpriteAtlas == animals
                && terrainSpriteAtlas == terrain
                && foxSpeciesSprite == fox
                && rabbitSpeciesSprite == rabbit
                && (animalSprites != null || grassTerrainTiles != null || warnedMissingAtlases))
            {
                return;
            }

            animalSpriteAtlas = animals;
            terrainSpriteAtlas = terrain;
            foxSpeciesSprite = fox;
            rabbitSpeciesSprite = rabbit;
            animalTextureSource = null;
            terrainTextureSource = null;
            flourishTextureSource = null;
            foxTextureSource = null;
            rabbitTextureSource = null;
            animalSprites = null;
            grassTerrainTiles = null;
            desertTerrainTiles = null;
            waterTerrainTiles = null;
            shoreTerrainTiles = null;
            forestEdgeFlourishes = null;
            warnedMissingAtlases = false;
            PrepareSpriteVisuals();
        }

        void PrepareSpriteVisuals()
        {
            if (terrainSpriteAtlas == null
                || (animalSpriteAtlas == null && foxSpeciesSprite == null && rabbitSpeciesSprite == null))
            {
                if (!warnedMissingAtlases)
                {
                    Debug.LogWarning(
                        "VM_SimulationShell requires Terrain_01 and either animal atlas or fox/rabbit sprites.");
                    warnedMissingAtlases = true;
                }

                return;
            }

            animalSprites = CreateSpeciesSprites();
            forestEdgeFlourishes = CreateNamedAtlasSprites(
                terrainSpriteAtlas, ForestEdgeFlourishResolver.SpriteNames, out flourishTextureSource);
            var allTerrainTiles = CreateNamedAtlasSprites(
                terrainSpriteAtlas,
                TerrainSpriteNames,
                out terrainTextureSource,
                allowMissingSprites: true);
            if (allTerrainTiles != null)
            {
                grassTerrainTiles = SliceTerrainTiles(allTerrainTiles, 0);
                desertTerrainTiles = SliceTerrainTiles(allTerrainTiles, TerrainTileResolver.AllValidMasks.Count);
                var waterTiles = SliceTerrainTiles(allTerrainTiles, TerrainTileResolver.AllValidMasks.Count * 2);
                waterTerrainTiles = waterTiles[TerrainTileResolver.FullMask] != null ? waterTiles : null;
                var shoreTiles = SliceTerrainTiles(allTerrainTiles, TerrainTileResolver.AllValidMasks.Count * 3);
                shoreTerrainTiles = HasAllGrassTiles(shoreTiles) ? shoreTiles : null;
            }

            var hasAllGrassTiles = HasAllGrassTiles(grassTerrainTiles);
            if (animalSprites == null || !hasAllGrassTiles)
            {
                animalSprites = null;
                grassTerrainTiles = null;
                desertTerrainTiles = null;
                warnedMissingAtlases = true;
                if (!hasAllGrassTiles)
                {
                    Debug.LogWarning(
                        $"SpriteAtlas '{terrainSpriteAtlas.name}' must contain all 47 Grass mask sprites.",
                        this);
                }
            }
        }

        CroppedBitmap[] CreateSpeciesSprites()
        {
            var sprites = animalSpriteAtlas == null
                ? new CroppedBitmap[8]
                : CreateNamedAtlasSprites(animalSpriteAtlas, AnimalSpriteNames, out animalTextureSource);
            if (sprites == null)
            {
                return null;
            }

            if (foxSpeciesSprite != null)
            {
                sprites[1] = CreateSprite(foxSpeciesSprite, out foxTextureSource);
            }

            if (rabbitSpeciesSprite != null)
            {
                sprites[5] = CreateSprite(rabbitSpeciesSprite, out rabbitTextureSource);
            }

            return sprites;
        }

        static CroppedBitmap[] SliceTerrainTiles(CroppedBitmap[] allTiles, int offset)
        {
            var sprites = new CroppedBitmap[256];
            for (var index = 0; index < TerrainTileResolver.AllValidMasks.Count; index++)
            {
                sprites[TerrainTileResolver.AllValidMasks[index]] = allTiles[offset + index];
            }

            return sprites;
        }

        static bool HasAllGrassTiles(CroppedBitmap[] sprites)
        {
            if (sprites == null)
            {
                return false;
            }

            foreach (var mask in TerrainTileResolver.AllValidMasks)
            {
                if (sprites[mask] == null)
                {
                    return false;
                }
            }

            return true;
        }

        static CroppedBitmap[] CreateNamedAtlasSprites(
            SpriteAtlas atlas,
            IReadOnlyList<string> spriteNames,
            out TextureSource textureSource,
            bool allowMissingSprites = false)
        {
            textureSource = null;
            var packedSprites = new Sprite[atlas.spriteCount];
            atlas.GetSprites(packedSprites);
            if (packedSprites.Length == 0)
            {
                Debug.LogWarning($"SpriteAtlas '{atlas.name}' contains no sprites.");
                return null;
            }

            if (!TryCreateTextureSource(FindAtlasTexture(packedSprites), out textureSource))
            {
                return null;
            }
            var sprites = new CroppedBitmap[spriteNames.Count];
            for (var index = 0; index < spriteNames.Count; index++)
            {
                Sprite matchingSprite = null;
                for (var spriteIndex = 0; spriteIndex < packedSprites.Length; spriteIndex++)
                {
                    if (packedSprites[spriteIndex] != null
                        && (string.Equals(packedSprites[spriteIndex].name, spriteNames[index], StringComparison.OrdinalIgnoreCase)
                            || string.Equals(packedSprites[spriteIndex].name, spriteNames[index] + "(Clone)", StringComparison.OrdinalIgnoreCase)))
                    {
                        matchingSprite = packedSprites[spriteIndex];
                        break;
                    }
                }

                if (matchingSprite == null || matchingSprite.texture == null)
                {
                    if (allowMissingSprites)
                    {
                        continue;
                    }

                    Debug.LogWarning(
                        $"SpriteAtlas '{atlas.name}' is missing sprite '{spriteNames[index]}'.");
                    return null;
                }

                sprites[index] = new CroppedBitmap(textureSource, GetSourceRect(matchingSprite));
            }

            return sprites;
        }

        static Texture2D FindAtlasTexture(Sprite[] packedSprites)
        {
            for (var index = 0; index < packedSprites.Length; index++)
            {
                if (packedSprites[index] != null && packedSprites[index].texture != null)
                {
                    return packedSprites[index].texture;
                }
            }

            return null;
        }

        static CroppedBitmap[] CreateTerrainAtlasSprites(
            SpriteAtlas atlas,
            out TextureSource textureSource)
        {
            textureSource = null;
            var packedSprites = new Sprite[atlas.spriteCount];
            atlas.GetSprites(packedSprites);
            if (packedSprites.Length == 0)
            {
                Debug.LogWarning($"SpriteAtlas '{atlas.name}' contains no terrain sprites.");
                return null;
            }

            var sprites = new CroppedBitmap[TerrainSpriteNames.Length];
            for (var index = 0; index < TerrainSpriteNames.Length; index++)
            {
                Sprite matchingSprite = null;
                for (var spriteIndex = 0; spriteIndex < packedSprites.Length; spriteIndex++)
                {
                    if (packedSprites[spriteIndex] != null
                        && packedSprites[spriteIndex].name.StartsWith(
                        TerrainSpriteNames[index],
                        StringComparison.OrdinalIgnoreCase))
                    {
                        matchingSprite = packedSprites[spriteIndex];
                        break;
                    }
                }

                if (matchingSprite == null)
                {
                    Debug.LogWarning(
                        $"SpriteAtlas '{atlas.name}' is missing terrain sprite '{TerrainSpriteNames[index]}'.");
                    return null;
                }

                if (textureSource == null
                    && !TryCreateTextureSource(matchingSprite.texture, out textureSource))
                {
                    return null;
                }
                sprites[index] = new CroppedBitmap(textureSource, GetSourceRect(matchingSprite));
            }

            return sprites;
        }

        static CroppedBitmap CreateSprite(Sprite sprite, out TextureSource textureSource)
        {
            if (!TryCreateTextureSource(sprite?.texture, out textureSource))
            {
                return null;
            }

            return new CroppedBitmap(textureSource, GetSourceRect(sprite));
        }

        static bool TryCreateTextureSource(Texture2D texture, out TextureSource textureSource)
        {
            textureSource = null;
            if (texture == null || texture.GetNativeTexturePtr() == IntPtr.Zero)
            {
                return false;
            }

            textureSource = new TextureSource(texture);
            return true;
        }

        static CroppedBitmap[] CreateSprites(
            SpriteAtlas atlas,
            int count,
            int columns,
            out TextureSource textureSource)
        {
            textureSource = null;
            var packedSprites = new Sprite[atlas.spriteCount];
            atlas.GetSprites(packedSprites);
            if (packedSprites.Length == 0)
            {
                Debug.LogWarning($"SpriteAtlas '{atlas.name}' contains no sprites.");
                return null;
            }

            Array.Sort(packedSprites, CompareSpritesBySourcePosition);
            if (!TryCreateTextureSource(FindAtlasTexture(packedSprites), out textureSource))
            {
                return null;
            }
            if (packedSprites.Length == 1)
            {
                return CreateSprites(textureSource, GetSourceRect(packedSprites[0]), count, columns);
            }

            if (packedSprites.Length < count)
            {
                Debug.LogWarning(
                    $"SpriteAtlas '{atlas.name}' contains {packedSprites.Length} sprites; expected at least {count}.");
                return null;
            }

            var sprites = new CroppedBitmap[count];
            for (var index = 0; index < count; index++)
            {
                sprites[index] = new CroppedBitmap(textureSource, GetSourceRect(packedSprites[index]));
            }

            return sprites;
        }

        static CroppedBitmap[] CreateSprites(
            TextureSource source,
            Int32Rect sourceRect,
            int count,
            int columns)
        {
            var sprites = new CroppedBitmap[count];
            var tileWidth = sourceRect.Width / columns;
            var tileHeight = sourceRect.Height / ((count + columns - 1) / columns);
            for (var index = 0; index < count; index++)
            {
                sprites[index] = new CroppedBitmap(
                    source,
                    new Int32Rect(
                        sourceRect.X + (index % columns) * tileWidth,
                        sourceRect.Y + (index / columns) * tileHeight,
                        tileWidth,
                        tileHeight));
            }

            return sprites;
        }

        static Int32Rect GetSourceRect(Sprite sprite)
        {
            var rect = sprite.packed && sprite.packingMode == SpritePackingMode.Rectangle
                ? sprite.textureRect
                : sprite.rect;
            var scale = sprite.spriteAtlasTextureScale;
            return new Int32Rect(
                (int)(rect.x * scale),
                sprite.texture.height - (int)((rect.y + rect.height) * scale),
                (int)(rect.width * scale),
                (int)(rect.height * scale));
        }

        static int CompareSpritesBySourcePosition(Sprite left, Sprite right)
        {
            var y = right.rect.y.CompareTo(left.rect.y);
            return y != 0 ? y : left.rect.x.CompareTo(right.rect.x);
        }

        void Awake()
        {
            StartCommand = new DelegateCommand(StartSimulation);
            PauseCommand = new DelegateCommand(() => preview?.PauseSimulation());
            ResumeCommand = new DelegateCommand(() => preview?.ResumeSimulation());
            ToggleOptionsCommand = new DelegateCommand(ToggleOptions);
            ToggleAudioMuteCommand = new DelegateCommand(() =>
            {
                VM_GalapagOS_Desktop.SetAudioMuted(!VM_GalapagOS_Desktop.AudioMuted);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AudioOptionText)));
            });
            ZoomOutCommand = new DelegateCommand(() => SetBoardZoom(boardZoom - BoardZoomStep), () => CanZoomOut);
            ResetZoomCommand = new DelegateCommand(() => SetBoardZoom(1f));
            ToggleMaximizeCommand = new DelegateCommand(() =>
            {
                IsWindowMaximized = !IsWindowMaximized;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsWindowMaximized)));
            });
            ReturnToHabitatCommand = new DelegateCommand(() =>
            {
                SelectedFieldUpdate = null;
                boardInspector?.ClearSelection();
            });
            FollowSuggestedCreatureCommand = new DelegateCommand(() =>
            {
                if (boardInspector?.FollowSuggestedCreature() != true) return;

                SelectedFieldUpdate = null;
                SimulationSoundPalette.Play(gameObject, SimulationSound.Selection);
            });
            ZoomInCommand = new DelegateCommand(() => SetBoardZoom(boardZoom + BoardZoomStep), () => CanZoomIn);
            SetPlaybackSpeedCommand = new DelegateCommand(value =>
            {
                if (!float.TryParse(value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var speed)
                    || preview == null || !preview.TrySetPlaybackSpeed(speed)) return;
                NotifyPlaybackSpeedChanged();
            });
            EndCommand = new DelegateCommand(ShowEndConfirmation, CanEndCurrentRun);
            ConfirmEndCommand = new DelegateCommand(ConfirmEnd, CanEndCurrentRun);
            CancelEndConfirmationCommand = new DelegateCommand(CancelEndConfirmation);
            ResetCommand = new DelegateCommand(() =>
            {
                preview?.ResetToStart();
                preview?.StartSimulation();
            });
            PurchaseRewardOption1Command = new DelegateCommand(() =>
            {
                ChooseRewardOption(0);
            });
            PurchaseRewardOption2Command = new DelegateCommand(() =>
            {
                ChooseRewardOption(1);
            });
            PurchaseRewardOption3Command = new DelegateCommand(() =>
            {
                ChooseRewardOption(2);
            });
            BuyRabbitCommand = new DelegateCommand(() =>
            {
                if (preview?.BuyRabbit() == true)
                {
                    Refresh(true);
                }
            });
            ContinueWithoutUpgradeCommand = new DelegateCommand(() =>
            {
                var session = preview?.FieldDataSession;
                var choices = GetCurrentFieldDataRewardChoices(session);
                if (session != null && choices != null && !choices.Resolved)
                {
                    if (!session.ResolveRewardChoice(choices.SourceId, "skip", out var error))
                        SetFieldDataStatus(error);
                }
                else if (session == null)
                {
                    preview?.ContinueWithoutUpgrade();
                }
                Refresh(true);
            });
            ContinueJourneyCommand = new DelegateCommand(() =>
            {
                if (preview?.FieldDataSession != null)
                {
                    var session = preview.FieldDataSession;
                    if (session.State == FieldDataJourneyFlowState.Shop)
                    {
                        if (fieldDataNodeNavigation == FieldDataNodeNavigation.MapToShop
                            || fieldDataNodeNavigation == FieldDataNodeNavigation.MapToSimulation)
                            return;
                        if (GetCurrentFieldDataRewardChoices(session)?.Resolved == false)
                            SetFieldDataStatus("Resolve or skip the current free reward before returning to the map.");
                        else
                        {
                            session.CancelChosenIncomeReorderDraft();
                            fieldDataNodeNavigation = fieldDataNodeNavigation == FieldDataNodeNavigation.Shopping
                                ? FieldDataNodeNavigation.MapToSimulation : FieldDataNodeNavigation.MapToShop;
                            journeyMapPreviewOpen = true;
                            resumeAfterJourneyMap = false;
                        }
                    }
                    else if (!session.Continue())
                        SetFieldDataStatus("Resolve or skip the current free reward before continuing.");
                }
                else
                {
                    preview?.ContinueWithoutUpgrade();
                }
                Refresh(true);
            });
            AddRabbitsCommand = new DelegateCommand(() => BuyFieldDataPopulationControl(FieldDataPopulationInterventionKind.AddRabbit));
            RemoveRabbitsCommand = new DelegateCommand(() => BuyFieldDataPopulationControl(FieldDataPopulationInterventionKind.RemoveRabbit));
            AddFoxesCommand = new DelegateCommand(() => BuyFieldDataPopulationControl(FieldDataPopulationInterventionKind.AddFox));
            RemoveFoxesCommand = new DelegateCommand(() => BuyFieldDataPopulationControl(FieldDataPopulationInterventionKind.RemoveFox));
            AddPlantsCommand = new DelegateCommand(() => BuyFieldDataPopulationControl(FieldDataPopulationInterventionKind.AddPlants));
            RemovePlantsCommand = new DelegateCommand(() => BuyFieldDataPopulationControl(FieldDataPopulationInterventionKind.RemovePlants));
            BuyFieldDataShopOffer1Command = new DelegateCommand(() => BuyFieldDataShopOffer(0));
            BuyFieldDataShopOffer2Command = new DelegateCommand(() => BuyFieldDataShopOffer(1));
            BuyFieldDataShopOffer3Command = new DelegateCommand(() => BuyFieldDataShopOffer(2));
            BuyFieldDataShopOffer4Command = new DelegateCommand(() => BuyFieldDataShopOffer(3));
            BuyFieldDataShopOffer5Command = new DelegateCommand(() => BuyFieldDataShopOffer(4));
            RerollFieldDataShopOffer1Command = new DelegateCommand(() => RerollFieldDataShopOffer(0));
            RerollFieldDataShopOffer2Command = new DelegateCommand(() => RerollFieldDataShopOffer(1));
            RerollFieldDataShopOffer3Command = new DelegateCommand(() => RerollFieldDataShopOffer(2));
            RerollFieldDataShopOffer4Command = new DelegateCommand(() => RerollFieldDataShopOffer(3));
            RerollFieldDataShopOffer5Command = new DelegateCommand(() => RerollFieldDataShopOffer(4));
            RandomIncomeReorderCommand = new DelegateCommand(BuyRandomIncomeReorder);
            StartChosenIncomeReorderCommand = new DelegateCommand(StartChosenIncomeReorder);
            ConfirmChosenIncomeReorderCommand = new DelegateCommand(ConfirmChosenIncomeReorder);
            CancelChosenIncomeReorderCommand = new DelegateCommand(CancelChosenIncomeReorder);
            PlayNextSimulationCommand = new DelegateCommand(() =>
            {
                if (preview == null || !preview.CanLeavePermanentResults)
                {
                    return;
                }

                if (preview.JourneyActive || preview.FieldDataSession?.State == FieldDataJourneyFlowState.Succeeded)
                {
                    journeyMapPreviewOpen = true;
                    Refresh(true);
                }
                else
                {
                    preview.PlayNextSimulation();
                }
            });
            RetryPermanentSettlementCommand = new DelegateCommand(() =>
            {
                preview?.PermanentResults?.Retry();
                Refresh(true);
            });
            StartFieldDataTestJourneyCommand = new DelegateCommand(StartFieldDataTestJourney);
            OpenJourneyMapCommand = new DelegateCommand(() =>
            {
                if (preview?.CanLeavePermanentResults == false) return;
                if (preview != null
                    && (preview.JourneyMap != null || preview.ConfiguredFieldDataJourney != null)
                    && (preview.State == SpeciesPreviewState.Ready
                        || preview.State == SpeciesPreviewState.Running
                        || preview.State == SpeciesPreviewState.Paused
                        || preview.State == SpeciesPreviewState.PhaseDecision
                        || preview.State == SpeciesPreviewState.JourneyDecision
                        || preview.State == SpeciesPreviewState.FieldDataRoundDecision
                        || preview.State == SpeciesPreviewState.FieldDataShop
                        || preview.State == SpeciesPreviewState.Results))
                {
                    Refresh(true);
                    resumeAfterJourneyMap = preview.State == SpeciesPreviewState.Running;
                    if (resumeAfterJourneyMap)
                    {
                        preview.PauseSimulation();
                    }

                    journeyMapPreviewOpen = true;
                    Refresh(true);
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneyMapFocusX)));
                }
            });
            ContinueLaunchSelectionCommand = new DelegateCommand(() =>
            {
                if (!launchSelectionOpen) return;
                OpenJourneyMapCommand.Execute(null);
                if (!journeyMapPreviewOpen) return;
                launchSelectionOpen = false;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LaunchSelectionVisibility)));
            });
            LeaveLaunchSelectionCommand = new DelegateCommand(() =>
            {
                if (!launchSelectionOpen) return;
                launchSelectionOpen = false;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LaunchSelectionVisibility)));
                desktopClose?.Invoke();
            });
            CloseJourneyMapCommand = new DelegateCommand(() =>
            {
                if (FieldDataNodeEntryPending) return;
                journeyMapPreviewOpen = false;
                if (preview?.State == SpeciesPreviewState.Ready
                    && preview.ConfiguredFieldDataJourney == null
                    && desktopClose != null)
                {
                    desktopClose();
                    return;
                }
                if (resumeAfterJourneyMap && preview?.State == SpeciesPreviewState.Paused)
                {
                    preview.ResumeSimulation();
                }

                resumeAfterJourneyMap = false;
                Refresh(true);
            });
            StartNewJourneyCommand = new DelegateCommand(() =>
            {
                if (journeyMapPreviewOpen && preview?.State == SpeciesPreviewState.Results)
                {
                    preview.PlayNextSimulation(startImmediately: false);
                    Refresh(true);
                }
            });
            CancelJourneyRewardCommand = new DelegateCommand(() =>
            {
                preview?.CancelJourneyNodeReward();
                Refresh(true);
            });
            ToggleJourneyBackdropCommand = new DelegateCommand(() =>
            {
                showSummerJourneyBackdrop = !showSummerJourneyBackdrop;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneySeasonalBackdropVisibility)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneySummerBackdropVisibility)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneyBackdropLabel)));
            });
            ApplySettingsCommand = new DelegateCommand(ApplySettings);
            SaveSettingsCommand = new DelegateCommand(SaveSettings);
            ApplySpeciesRulesCommand = new DelegateCommand(ApplySpeciesRules);
            ReturnToLabCommand = new DelegateCommand(ReturnToLab, () => CanReturnToLab);
            CloseWindowCommand = new DelegateCommand(CloseWindow, () => CanCloseWindow);
            ShowFieldNotesCommand = new DelegateCommand(() =>
            {
                Refresh(true);
                if (experimentalHerbivoreStatLineSummaryVisibility == Visibility.Visible)
                    Set(ref fieldNotesVisibility, Visibility.Visible, nameof(FieldNotesVisibility));
            });
            CloseFieldNotesCommand = new DelegateCommand(() =>
                Set(ref fieldNotesVisibility, Visibility.Collapsed, nameof(FieldNotesVisibility)));
        }

        void NotifyPlaybackSpeedChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHalfSpeed)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNormalSpeed)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDoubleSpeed)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTripleSpeed)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsQuadSpeed)));
        }

        internal void TogglePlayback()
        {
            if (preview.State == SpeciesPreviewState.Running)
            {
                PauseCommand.Execute(null);
            }
            else if (preview.State == SpeciesPreviewState.Paused)
            {
                ResumeCommand.Execute(null);
            }
        }

        internal SimulationFieldUpdate SelectNextFieldUpdate()
        {
            if (RecentFieldUpdates.Count == 0) return null;

            var next = (RecentFieldUpdates.IndexOf(SelectedFieldUpdate) + 1) % RecentFieldUpdates.Count;
            SelectedFieldUpdate = RecentFieldUpdates[next];
            return SelectedFieldUpdate;
        }

        void ToggleOptions()
        {
            if (optionsVisibility == Visibility.Visible)
            {
                if (resumeAfterOptions && preview?.State == SpeciesPreviewState.Paused)
                {
                    ResumeCommand.Execute(null);
                }

                resumeAfterOptions = false;
                Refresh(true);
                Set(ref optionsVisibility, Visibility.Collapsed, nameof(OptionsVisibility));
                return;
            }

            resumeAfterOptions = preview?.State == SpeciesPreviewState.Running;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AudioOptionText)));
            Set(ref optionsVisibility, Visibility.Visible, nameof(OptionsVisibility));
            if (resumeAfterOptions)
            {
                PauseCommand.Execute(null);
                resumeAfterOptions = preview.State == SpeciesPreviewState.Paused;
                Refresh(true);
            }
        }

        internal void SetBoardZoom(float value)
        {
            var next = Mathf.Clamp(value, MinimumBoardZoom, MaximumBoardZoom);
            if (Mathf.Approximately(boardZoom, next))
            {
                return;
            }

            boardZoom = next;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BoardZoom)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BoardZoomText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanZoomOut)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanZoomIn)));
            ZoomOutCommand?.RaiseCanExecuteChanged();
            ZoomInCommand?.RaiseCanExecuteChanged();
        }

        void Start()
        {
            LoadRuleValues();
            Refresh(true);
        }

        void Update()
        {
            if (SelectedFieldUpdate != null)
            {
                var beat = VM_GalapagOS_Desktop.ReducedMotionEnabled ? 0 : Mathf.FloorToInt(Time.unscaledTime * 5) % 4;
                SelectedFieldUpdate.SetArrowOffset(beat == 1 ? -2 : beat == 3 ? 2 : 0);
            }
            UpdateEventReactionLifetime();
            Refresh(false);
        }

        internal void PresentBirthReaction(int newbornCount, bool foxPortrait)
        {
            var count = Mathf.Max(1, newbornCount);
            var title = count == 1 ? "NEW LITTLE LIFE!" : "A LITTLE LITTER!";
            var message = count == 1
                ? "A tiny new neighbor is here!"
                : string.Format(CultureInfo.InvariantCulture, "{0} new little lives joined the field!", count);
            ApplyEventReaction(title, message, foxPortrait, BirthReactionPriority);
        }

        internal void PresentFoxHuntReaction()
        {
            ApplyEventReaction(
                "SNEAKY PAWS!",
                "A fox is on the prowl...",
                true,
                HuntReactionPriority);
        }

        internal bool PresentRunActivity(SimulationRunState run, int previousTick, bool foxHunting)
        {
            if (run == null || run.Tick <= previousTick)
            {
                return false;
            }

            CaptureFieldUpdates(run, previousTick, Time.unscaledTimeAsDouble);
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var deaths = run.Metrics.DeathEvents;
            for (var index = deaths.Count - 1; index >= 0 && deaths[index].Tick > previousTick; index--)
            {
                var death = deaths[index];
                if (!death.IsCreature)
                {
                    continue;
                }
                if (death.Species != rabbit)
                {
                    continue;
                }

                if (death.Cause == SpeciesDeathCause.Combat)
                {
                    pendingRabbitCombatDeaths++;
                }
                else if (death.Cause == SpeciesDeathCause.Starvation)
                {
                    pendingRabbitStarvationDeaths++;
                }
                else
                {
                    pendingRabbitOtherDeaths++;
                }
            }

            var births = run.Metrics.BirthEvents;
            for (var index = births.Count - 1; index >= 0 && births[index].Tick > previousTick; index--)
            {
                if (births[index].Species == rabbit)
                {
                    pendingRabbitBirths++;
                }
                else if (births[index].Species == fox)
                {
                    pendingFoxBirths++;
                }
            }

            if (PresentPendingRabbitLoss(run, rabbit))
            {
                return false;
            }

            if (pendingRabbitBirths + pendingFoxBirths > 0)
            {
                var title = pendingRabbitBirths + pendingFoxBirths == 1
                    ? "NEW LITTLE LIFE!" : "NEW ARRIVALS";
                var presented = ApplyEventReaction(title,
                    string.Format(CultureInfo.InvariantCulture,
                        "Recent births: {0} Rabbit and {1} Fox.", pendingRabbitBirths, pendingFoxBirths),
                    pendingRabbitBirths == 0, BirthReactionPriority);
                if (presented)
                {
                    ClearPendingActivity();
                }
                return presented;
            }

            if (foxHunting)
            {
                ApplyEventReaction("SNEAKY PAWS!", "A fox is on the prowl...", true, HuntReactionPriority);
            }
            return false;
        }

        bool PresentPendingRabbitLoss(SimulationRunState run, SpeciesId rabbit)
        {
            if (pendingRabbitCombatDeaths + pendingRabbitStarvationDeaths + pendingRabbitOtherDeaths == 0)
            {
                return false;
            }

            var latestPopulation = run.PopulationHistory[run.PopulationHistory.Count - 1];
            var title = latestPopulation.Tick == run.Tick && latestPopulation.GetCount(rabbit) == 0
                ? "RABBITS GONE" : "RABBITS LOST";
            if (ApplyEventReaction(title,
                string.Format(CultureInfo.InvariantCulture,
                    "Recent Rabbit losses: {0} in combat, {1} starved, {2} other. Also {3} Rabbit and {4} Fox births.",
                    pendingRabbitCombatDeaths, pendingRabbitStarvationDeaths, pendingRabbitOtherDeaths,
                    pendingRabbitBirths, pendingFoxBirths),
                false, LossReactionPriority))
            {
                ClearPendingActivity();
            }
            return true;
        }

        internal void ResetRunActivity()
        {
            ClearPendingActivity();
            ClearEventReaction();
            SelectedFieldUpdate = null;
            occupiedFieldBurrows.Clear();
            fieldMapStartTick = 0;
            lastDangerUpdateAt = double.NegativeInfinity;
            latestMutationFieldUpdate = null;
            shownTerrainUpgrade = null;
            RecentFieldUpdates.Clear();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NoFieldUpdatesVisibility)));
        }

        void CaptureFieldUpdates(SimulationRunState run, int previousTick, double now)
        {
            var playerSpecies = run.PlayerSpeciesId;
            var updates = fieldUpdatesThisFrame;
            updates.Clear();
            var births = run.Metrics.BirthEvents;
            for (var index = births.Count - 1; index >= 0 && births[index].Tick > previousTick; index--)
            {
                var birth = births[index];
                if (birth.Species != playerSpecies || birth.ChildEntityId <= 0) continue;
                AddCreature("Birth", $"New {FormatSpeciesName(birth.Species).ToLowerInvariant()}",
                    "joined the habitat.", birth.Species, birth.ChildEntityId, birth.Tick, birth.ChildX, birth.ChildY,
                    SimulationSound.Birth);
            }

            var deaths = run.Metrics.DeathEvents;
            for (var index = deaths.Count - 1; index >= 0 && deaths[index].Tick > previousTick; index--)
            {
                var death = deaths[index];
                if (!death.IsCreature) continue;
                if (death.Species != playerSpecies)
                {
                    if (death.Cause == SpeciesDeathCause.Combat && death.AttackerSpecies == playerSpecies)
                    {
                        updates.Add(new SimulationFieldUpdate("Hunt", "Successful hunt",
                            $"{Name(playerSpecies, death.AttackerEntityId)} caught {Name(death.Species, death.EntityId)}.",
                            death.Tick, SimulationFieldTarget.Carcass, death.Species, death.EntityId, death.X, death.Y,
                            sound: SimulationSound.HuntSucceeded, relatedEntityId: death.AttackerEntityId));
                    }
                    continue;
                }
                var reason = death.Cause switch
                {
                    SpeciesDeathCause.Combat when death.AttackerSpecies.IsValid =>
                        $"was killed by {Name(death.AttackerSpecies, death.AttackerEntityId)}.",
                    SpeciesDeathCause.Combat => "died in a fight.",
                    SpeciesDeathCause.Starvation => "died of starvation.",
                    SpeciesDeathCause.Dehydration => "died of dehydration.",
                    SpeciesDeathCause.Crowding => "died from crowding.",
                    SpeciesDeathCause.PopulationLimit => "was lost to the population limit.",
                    _ => "died.",
                };
                updates.Add(new SimulationFieldUpdate("Death", "Death", $"{Name(death.Species, death.EntityId)} {reason}",
                    death.Tick, death.Cause == SpeciesDeathCause.Combat ? SimulationFieldTarget.Carcass : SimulationFieldTarget.Details,
                    death.Species, death.EntityId, death.X, death.Y, playerLoss: true, sound: SimulationSound.Loss,
                    relatedEntityId: death.AttackerEntityId));
            }

            foreach (var cue in run.Metrics.ActionCues)
            {
                if (cue.Tick <= previousTick) continue;
                if (cue.Species != playerSpecies)
                {
                    if (cue.AttackerSpecies != playerSpecies) continue;
                    var target = Name(cue.Species, cue.EntityId);
                    var (attackIcon, attackTitle, attackDetail, attackSound) = cue.Kind switch
                    {
                        SimulationActionKind.PursuitStarted => ("Hunt", "Pursuit", $"started chasing {target}.", (SimulationSound?)SimulationSound.Hunt),
                        SimulationActionKind.Hit or SimulationActionKind.ToughHide => ("Hit", "Attack landed", $"hit {target}.", SimulationSound.Hit),
                        SimulationActionKind.StoppedAttack => ("StoppedAttack", "Attack blocked", $"had an attack blocked by {target}.", SimulationSound.Block),
                        SimulationActionKind.AvoidedAttack or SimulationActionKind.EscapeInstinct => ("Escape", "Attack dodged", $"missed when {target} dodged.", SimulationSound.Escape),
                        _ => (null, null, null, null),
                    };
                    if (attackIcon != null)
                        AddCreature(attackIcon, attackTitle, attackDetail, playerSpecies, cue.AttackerEntityId,
                            cue.Tick, cue.X, cue.Y, attackSound, cue.EntityId);
                    continue;
                }
                var attacker = Name(cue.AttackerSpecies, cue.AttackerEntityId);
                var (icon, title, detail, sound) = cue.Kind switch
                {
                    SimulationActionKind.PursuitStarted => ("Hunt", "Being chased", $"is being chased by {attacker}.", (SimulationSound?)SimulationSound.Hunt),
                    SimulationActionKind.Hit => ("Hit", "Hit", "was hit.", SimulationSound.Hit),
                    SimulationActionKind.StoppedAttack => ("StoppedAttack", "Attack stopped", "stopped an attack.", SimulationSound.Block),
                    SimulationActionKind.AvoidedAttack => ("Escape", "Dodged", "dodged an attack.", SimulationSound.Escape),
                    SimulationActionKind.ReproductiveDrive => ("ReproductiveDrive", "Reproductive Drive", "passed a reproduction roll thanks to Reproductive Drive.", SimulationSound.MutationWorked),
                    SimulationActionKind.EscapeInstinct => ("Escape", "Escape Instinct", $"avoided an attack from {attacker} thanks to Escape Instinct.", SimulationSound.MutationWorked),
                    SimulationActionKind.ToughHide => ("Hit", "Tough Hide", $"survived a hit from {attacker} thanks to Tough Hide.", SimulationSound.MutationWorked),
                    SimulationActionKind.Camouflage => ("Searching", "Camouflage", $"hid from {attacker}.", SimulationSound.Camouflage),
                    SimulationActionKind.AteWhileStarving when cue.Species.Value == "rabbit"
                        => ("Ate", "Found food", "found food while starving.", null),
                    _ => (null, null, null, null),
                };
                if (icon != null)
                    AddCreature(icon, title, detail, cue.Species, cue.EntityId, cue.Tick, cue.X, cue.Y, sound, cue.AttackerEntityId);
            }

            var transitions = run.Metrics.BehaviorTransitions;
            for (var index = transitions.Count - 1; index >= 0 && transitions[index].Tick > previousTick; index--)
            {
                var transition = transitions[index];
                if (transition.Species != playerSpecies) continue;
                if (transition.CurrentState == SpeciesBehaviorState.Threatened)
                {
                    if (now - lastDangerUpdateAt < DangerUpdateIntervalSeconds) continue;
                    lastDangerUpdateAt = now;
                }
                var (icon, title, detail) = transition.CurrentState switch
                {
                    SpeciesBehaviorState.Threatened => ("Alert", "Alert", "sensed danger."),
                    SpeciesBehaviorState.Hunting when !IsPursuit(transition)
                        => ("Searching", "Searching", "started searching for prey."),
                    _ => (null, null, null),
                };
                if (icon != null)
                    AddCreature(icon, title, detail, transition.Species, transition.EntityId, transition.Tick, transition.X, transition.Y);
            }

            var refunds = run.SecondWindRefunds;
            foreach (var cue in run.GetCreatureCueEventsAfter(previousTick))
            {
                if (cue.Cue == CreatureBoardCue.Escape && HasSecondWindRefund(cue.EntityId, cue.Tick)) continue;
                var (icon, title, detail) = cue.Cue switch
                {
                    CreatureBoardCue.Pairing when run.TryGetRabbitBond(cue.EntityId, out var bond)
                        && bond.Stage == RabbitBondStage.Family => ("Mating", "Family formed", "formed a family."),
                    CreatureBoardCue.Pairing => ("Mating", "Paired", "paired successfully."),
                    CreatureBoardCue.RabbitCourting => ("Mating", "Courting", "began courting."),
                    CreatureBoardCue.RabbitBonded => ("Mating", "Bonded", "formed a bond."),
                    CreatureBoardCue.MatingEnded => ("Mating", "Mating ended", "finished mating without a litter."),
                    CreatureBoardCue.Escape => ("Escape", "Escaped", "escaped a pursuit."),
                    CreatureBoardCue.PreyEscaped => ("Escape", "Prey escaped", "lost its prey."),
                    CreatureBoardCue.LevelUp => ("LevelUp", "Level up", "reached a new level."),
                    _ => (null, null, null),
                };
                if (icon != null)
                    AddCreature(icon, title, detail, playerSpecies, cue.EntityId, cue.Tick,
                        sound: cue.Cue == CreatureBoardCue.Escape ? SimulationSound.Escape : null);
            }

            for (var index = refunds.Count - 1; index >= 0 && refunds[index].Tick > previousTick; index--)
            {
                var refund = refunds[index];
                var sheltered = refund.EscapeKind == SecondWindEscapeKind.Burrow;
                var escape = sheltered ? "escaping into a burrow" : "escaping a Fox on open ground";
                updates.Add(new SimulationFieldUpdate(SimulationFieldUpdate.SecondWindKind, "Second Wind",
                    $"{Name(playerSpecies, refund.RabbitId)} recovered +{refund.EnergyGained} energy after {escape}.",
                    refund.Tick, sheltered ? SimulationFieldTarget.Burrow : SimulationFieldTarget.Creature,
                    playerSpecies, refund.RabbitId, refund.Location.x, refund.Location.y,
                    sound: sheltered ? null : SimulationSound.Escape));
            }

            var payouts = run.LitterTrinketPayouts;
            for (var index = payouts.Count - 1; index >= 0 && payouts[index].Birth.Tick > previousTick; index--)
            {
                var payout = payouts[index];
                var birth = payout.Birth;
                updates.Add(new SimulationFieldUpdate(SimulationFieldUpdate.LitterTrinketKind, payout.Trinket.DisplayName,
                    $"+{payout.FieldData} FD for {Name(playerSpecies, birth.ParentEntityId)}'s litter.",
                    birth.Tick, SimulationFieldTarget.Creature, playerSpecies, birth.ParentEntityId, birth.ParentX, birth.ParentY));
            }

            if (playerSpecies.Value == "rabbit")
            {
                var mapStart = SimulationFieldUpdate.GetMapStartTick(run);
                if (mapStart != fieldMapStartTick)
                {
                    occupiedFieldBurrows.Clear();
                    fieldMapStartTick = mapStart;
                }
                var occupied = run.CopyRabbitBurrowCellIndices(occupiedOnly: true);
                foreach (var index in occupied)
                    if (!occupiedFieldBurrows.Contains(index))
                        updates.Add(new SimulationFieldUpdate("Burrowing", "Burrow occupied", "Rabbits took shelter.",
                            run.Tick, SimulationFieldTarget.Burrow, x: index % run.Cells.Width, y: index / run.Cells.Width));
                occupiedFieldBurrows.Clear();
                occupiedFieldBurrows.UnionWith(occupied);
            }

            if (run.Status == SimulationRunStatus.AwaitingDecision && previousTick < run.PhaseEndTick)
                updates.Add(new SimulationFieldUpdate("Phase", "Phase complete", "Your species reached the end of the phase.", run.Tick,
                    sound: SimulationSound.PhaseComplete));

            updates.Sort((left, right) =>
            {
                var tick = left.Tick.CompareTo(right.Tick);
                if (tick != 0) return tick;
                var loss = left.IsPlayerLoss.CompareTo(right.IsPlayerLoss);
                if (loss != 0) return loss;
                return left.IsUpgradePayoff.CompareTo(right.IsUpgradePayoff);
            });
            SimulationSound? immediateSound = null;
            var priority = 0;
            foreach (var update in updates)
            {
                AddFieldUpdate(update);
                if (!update.Sound.HasValue) continue;

                var candidatePriority = SimulationSoundPalette.FieldPriority(update.Sound.Value);
                if (candidatePriority < priority) continue;

                immediateSound = update.Sound;
                priority = candidatePriority;
            }
            if (immediateSound.HasValue) SimulationSoundPalette.Play(gameObject, immediateSound.Value);
            if (run.Status == SimulationRunStatus.AwaitingDecision) RefreshPhaseObservation(run);

            string Name(SpeciesId species, long id) =>
                species.IsValid ? boardInspector?.DescribeCreature(species, id) ?? FormatSpeciesName(species) : "An animal";

            bool HasSecondWindRefund(long rabbitId, int tick)
            {
                for (var index = refunds.Count - 1; index >= 0 && refunds[index].Tick >= tick; index--)
                    if (refunds[index].Tick == tick && refunds[index].RabbitId == rabbitId
                        && refunds[index].EscapeKind == SecondWindEscapeKind.OpenGround)
                        return true;
                return false;
            }

            bool IsPursuit(SpeciesBehaviorTransition transition) =>
                (run.TryGetCreatureHunt(transition.EntityId, out var hunt) && hunt.HunterId == transition.EntityId)
                || (run.Cells.TryGetCell(transition.X, transition.Y, out var creature)
                    && creature.EntityId == transition.EntityId && creature.TrackingTargetEntityId > 0
                    && creature.TrackingTicksRemaining > 0 && !creature.ScentMemory.IsActive);

            void AddCreature(string kind, string title, string detail, SpeciesId species, long id, int tick,
                int x = -1, int y = -1, SimulationSound? sound = null, long relatedEntityId = 0)
            {
                updates.Add(new SimulationFieldUpdate(kind, title, $"{Name(species, id)} {detail}", tick,
                    id > 0 ? SimulationFieldTarget.Creature : SimulationFieldTarget.Details, species, id, x, y,
                    sound: sound, relatedEntityId: relatedEntityId));
            }
        }

        void RefreshPhaseObservation(SimulationRunState run)
        {
            var summary = string.Empty;
            if (run != null && run.Status == SimulationRunStatus.AwaitingDecision && run.PhaseResults.Count > 0)
            {
                var phase = run.PhaseResults[run.PhaseResults.Count - 1];
                var species = run.PlayerSpeciesId;
                var births = phase.Metrics.GetActivity(species).Births;
                var combat = 0;
                var hunger = 0;
                var dehydration = 0;
                foreach (var death in phase.Metrics.DeathEvents)
                {
                    if (death.Species != species) continue;
                    if (death.Cause == SpeciesDeathCause.Combat) combat++;
                    if (death.Cause == SpeciesDeathCause.Starvation) hunger++;
                    if (death.Cause == SpeciesDeathCause.Dehydration) dehydration++;
                }

                summary = $"This phase · {births} born · {combat} lost in combat · {hunger} lost to hunger";
                if (dehydration > 0) summary += $" · {dehydration} lost to dehydration";
                if (latestMutationFieldUpdate != null
                    && latestMutationFieldUpdate.Tick > phase.WindowStartTickExclusive
                    && latestMutationFieldUpdate.Tick <= phase.WindowEndTickInclusive)
                {
                    summary += "\n" + latestMutationFieldUpdate.Message;
                }
            }

            if (summary == phaseObservationText) return;
            Set(ref phaseObservationText, summary, nameof(PhaseObservationText));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PhaseObservationVisibility)));
        }

        void AddFieldUpdate(SimulationFieldUpdate update)
        {
            if (update.Sound is SimulationSound.MutationWorked or SimulationSound.Camouflage)
                latestMutationFieldUpdate = update;

            var wasEmpty = RecentFieldUpdates.Count == 0;
            RecentFieldUpdates.Insert(0, update);
            if (RecentFieldUpdates.Count > FieldUpdateLimit)
            {
                var last = RecentFieldUpdates.Count - 1;
                var discard = last;
                // Keep upgrade receipts available as more routine events arrive.
                while (discard >= 0 && (ReferenceEquals(RecentFieldUpdates[discard], SelectedFieldUpdate)
                    || RecentFieldUpdates[discard].IsUpgradePayoff))
                    discard--;
                if (discard < 0)
                    discard = ReferenceEquals(RecentFieldUpdates[last], SelectedFieldUpdate) ? last - 1 : last;
                RecentFieldUpdates.RemoveAt(discard);
            }
            if (wasEmpty) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NoFieldUpdatesVisibility)));
        }

        void ClearPendingActivity()
        {
            pendingRabbitCombatDeaths = 0;
            pendingRabbitStarvationDeaths = 0;
            pendingRabbitOtherDeaths = 0;
            pendingRabbitBirths = 0;
            pendingFoxBirths = 0;
        }

        internal void ClearEventReaction()
        {
            eventReactionRemainingSeconds = 0f;
            eventReactionPriority = 0;
            Set(ref eventReactionVisibility, Visibility.Collapsed, nameof(EventReactionVisibility));
            Set(ref eventReactionRabbitVisibility, Visibility.Collapsed, nameof(EventReactionRabbitVisibility));
            Set(ref eventReactionFoxVisibility, Visibility.Collapsed, nameof(EventReactionFoxVisibility));
        }

        bool ApplyEventReaction(string title, string message, bool foxPortrait, int priority)
        {
            if (eventReactionVisibility == Visibility.Visible
                && (priority < eventReactionPriority
                    || (priority == eventReactionPriority
                        && eventReactionRemainingSeconds > EventReactionReadWindowSeconds)))
            {
                return false;
            }

            Set(ref eventReactionTitleText, title, nameof(EventReactionTitleText));
            Set(ref eventReactionMessageText, message, nameof(EventReactionMessageText));
            Set(
                ref eventReactionRabbitVisibility,
                foxPortrait ? Visibility.Collapsed : Visibility.Visible,
                nameof(EventReactionRabbitVisibility));
            Set(
                ref eventReactionFoxVisibility,
                foxPortrait ? Visibility.Visible : Visibility.Collapsed,
                nameof(EventReactionFoxVisibility));
            Set(ref eventReactionVisibility, Visibility.Visible, nameof(EventReactionVisibility));
            eventReactionRemainingSeconds = EventReactionDurationSeconds;
            eventReactionPriority = priority;
            return true;
        }

        void UpdateEventReactionLifetime()
        {
            if (preview?.State == SpeciesPreviewState.Paused && preview.Run != null
                && pendingRabbitCombatDeaths + pendingRabbitStarvationDeaths + pendingRabbitOtherDeaths > 0)
            {
                ClearEventReaction();
                PresentPendingRabbitLoss(preview.Run, new SpeciesId("rabbit"));
                return;
            }

            if (eventReactionVisibility != Visibility.Visible
                || preview == null
                || preview.State != SpeciesPreviewState.Running)
            {
                return;
            }

            eventReactionRemainingSeconds -= Time.unscaledDeltaTime;
            if (eventReactionRemainingSeconds <= 0f)
            {
                ClearEventReaction();
            }
        }

        void Refresh(bool force)
        {
            if (preview == null)
            {
                return;
            }

            var state = preview.State;
            if (state == SpeciesPreviewState.FieldDataShop && lastState != SpeciesPreviewState.FieldDataShop)
                fieldDataNodeNavigation = FieldDataNodeNavigation.Settlement;
            if (state == SpeciesPreviewState.JourneyDecision
                && lastState != SpeciesPreviewState.JourneyDecision
                && lastState != SpeciesPreviewState.JourneyNodeReward)
            {
                journeyMapPreviewOpen = false;
                resumeAfterJourneyMap = false;
            }
            if (state == SpeciesPreviewState.Results && lastState != SpeciesPreviewState.Results)
            {
                journeyMapPreviewOpen = false;
                resumeAfterJourneyMap = false;
                SimulationSoundPalette.Play(gameObject,
                    preview.LastExpeditionFailed || preview.LastRunEndedEarly
                        ? SimulationSound.Failure : SimulationSound.Success);
            }
            var run = preview.Run;
            CaptureTerrainUpgrade(run?.PlantedShrubs);
            var runStatus = run == null ? SimulationRunStatus.Ready : run.Status;
            var fieldDataSession = preview.FieldDataSession;
            var fieldDataChoices = GetCurrentFieldDataRewardChoices(fieldDataSession);
            if (endConfirmationVisibility == Visibility.Visible
                && state != SpeciesPreviewState.Paused
                && state != SpeciesPreviewState.PhaseDecision
                && state != SpeciesPreviewState.JourneyDecision)
            {
                Set(ref endConfirmationVisibility, Visibility.Collapsed, nameof(EndConfirmationVisibility));
            }
            var tick = run == null ? -1 : run.Tick;
            if (fieldDataSession != null && (state != lastState || tick != lastTick))
                SetFieldDataStatus(string.Empty);
            if (fieldDataChoices != null && !fieldDataChoices.Resolved && fieldDataChoices.Choices.Count == 0)
                SetFieldDataStatus("No Mutations available. Gene Lab research may unlock choices for a future journey. Select Skip to continue.");
            SpeciesRules playerRules = null;
            var isHerbivorePlayer = preview.ActiveSpeciesRules != null
                && preview.ActiveSpeciesRules.TryGetValue(preview.PlayerSpecies, out playerRules)
                && playerRules.Role == SpeciesRole.Herbivore;
            var isCarnivorePlayer = playerRules != null && playerRules.Role == SpeciesRole.Carnivore;
            var showExperimentalHerbivoreStatLine =
                run != null && run.PopulationHistory.Count > 0
                && (isHerbivorePlayer || isCarnivorePlayer);
            var showExperimentalUpgradeCount =
                developerMode
                && (state == SpeciesPreviewState.Rewards || state == SpeciesPreviewState.Results)
                && preview.BevExperimentalFeaturesEnabled
                && isHerbivorePlayer;
            if (!force && state == lastState && runStatus == lastRunStatus && tick == lastTick)
            {
                return;
            }

            if (!showExperimentalHerbivoreStatLine || tick < lastTick)
                Set(ref fieldNotesVisibility, Visibility.Collapsed, nameof(FieldNotesVisibility));

            SyncSpeciesTabs();

            lastState = state;
            lastRunStatus = runStatus;
            lastTick = tick;

            Set(ref stateTitle, GetStateTitle(state), nameof(StateTitle));
            Set(ref runStatusText, GetRunStatusText(run), nameof(RunStatusText));
            Set(ref runDetailsText, GetRunDetailsText(run), nameof(RunDetailsText));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ObjectiveText)));
            Set(
                ref phaseDecisionTitleText,
                fieldDataSession != null && state == SpeciesPreviewState.FieldDataShop
                    ? fieldDataNodeNavigation == FieldDataNodeNavigation.Shopping
                        ? $"SHOP {fieldDataSession.GetCurrentShopVisit()?.VisitNumber}"
                        : $"SIMULATION {fieldDataSession.GlobalRound / FieldDataJourneyDefinition.RoundsPerSimulation} COMPLETE"
                    : fieldDataSession != null && state == SpeciesPreviewState.FieldDataRoundDecision
                        ? $"ROUND {fieldDataSession.GlobalRound} COMPLETE"
                        : GetPhaseDecisionTitleText(state, run),
                nameof(PhaseDecisionTitleText));
            Set(
                ref experimentalHerbivoreStatLineSummary,
                showExperimentalHerbivoreStatLine
                    ? isHerbivorePlayer
                        ? GetExperimentalHerbivoreStatLineSummary(run, preview.PlayerSpecies)
                        : GetExperimentalPredatorStatLineSummary(run, preview.PlayerSpecies)
                    : string.Empty,
                nameof(ExperimentalHerbivoreStatLineSummary));
            Set(ref statLineContextText,
                showExperimentalHerbivoreStatLine
                    ? $"{preview.PlayerSpecies.Value.ToUpperInvariant()} | Seed {run.Seed} | Tick {tick} | Whole expedition | {(state == SpeciesPreviewState.Results || state == SpeciesPreviewState.Rewards ? "FINAL" : "LIVE") }"
                    : string.Empty,
                nameof(StatLineContextText));
            Set(ref statLineGuide,
                "SPO starting population; ADD reinforcements; REM boundary/player removals; FPO current/final population.\n"
                + "STRV starvation deaths; CRWD crowding deaths; MAT mating candidates; BIR births.\n"
                + (isHerbivorePlayer
                    ? "PREY predation deaths; HPS predator-active herbivore steps; EHS encountered herbivore steps; ECN encounters.\n"
                        + "pAVI encounter survival; eAVI encounter avoidance; predAVG combined predation avoidance; APS actual prey score.\n"
                    : "PPS prey-active predator steps; EPS encountered predator steps; ECN encounters; HAT hunt attempts; KIL kills.\n"
                        + "hAVG hunt success; aAVG prey access; huntAVG combined hunting average; AHS actual hunt score.\n")
                + "sAVI starvation survival; cAVI crowding survival; bAVG births per mating candidate; RFS replication fitness.\n"
                + "N/A means no applicable denominator yet. INVALID flags inconsistent counts. Higher cAVI describes fewer crowding deaths, not energy saved.",
                nameof(StatLineGuide));
            Set(
                ref experimentalUpgradeCountText,
                showExperimentalUpgradeCount
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        "BEV EXPERIMENTAL UPGRADES: {0} | TOUGH HIDE Lv {1} | DIGESTION Lv {2} | CROWDING Lv {3} | THREAT EXPOSURE Lv {4}",
                        preview.PurchasedUpgradeCount,
                        preview.GetUpgradeLevel(SpeciesUpgradeCatalog.ToughHideId),
                        preview.GetUpgradeLevel(SpeciesUpgradeCatalog.EfficientDigestionId),
                        preview.GetUpgradeLevel(SpeciesUpgradeCatalog.CrowdingToleranceId),
                        preview.GetUpgradeLevel(SpeciesUpgradeCatalog.ThreatExposureId))
                    : string.Empty,
                nameof(ExperimentalUpgradeCountText));
            var usesFieldData = fieldDataSession != null || preview.JourneyActive;
            var balance = fieldDataSession?.AvailableFieldData ?? preview.Progression?.Currency ?? 0;
            Set(ref currencyLabel, usesFieldData ? "FIELD DATA" : "RESEARCH DATA", nameof(CurrencyLabel));
            Set(ref currencyText, usesFieldData ? $"{balance} FD" : $"Currency: {balance}", nameof(CurrencyText));
            Set(ref phaseCurrencyText,
                $"{balance} FD",
                nameof(PhaseCurrencyText));
            Set(ref rabbitPurchaseText,
                run != null && run.PopulationPoolSpace == 0
                    ? $"POPULATION POOL FULL  ·  {run.PopulationPoolCapacity} MAX"
                    : preview.Progression?.Currency < SpeciesSimulationPreview.RabbitCost
                    ? $"BUY 1 RABBIT  ·  {SpeciesSimulationPreview.RabbitCost} DATA  ·  NEED {SpeciesSimulationPreview.RabbitCost - preview.Progression.Currency} MORE"
                    : !preview.CanBuyRabbit
                        ? "NO ROOM FOR RABBIT"
                        : $"BUY 1 RABBIT  ·  {SpeciesSimulationPreview.RabbitCost} DATA",
                nameof(RabbitPurchaseText));
            var controls = new List<JourneyRewardChoiceItem>();
            for (var index = 0; index < preview.PopulationControlCount; index++)
            {
                var captured = index;
                controls.Add(new JourneyRewardChoiceItem(preview.GetPopulationControlLabel(index),
                    () => { if (preview.UsePopulationControl(captured)) Refresh(true); },
                    preview.CanUsePopulationControl(index, out _)));
            }
            PopulationControlItems = controls.ToArray();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PopulationControlItems)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FoodPressureText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FoodSupplyText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PopulationActionMessage)));
            if (phaseRewardText != preview.PhaseRewardMessage)
            {
                Set(ref phaseRewardText, preview.PhaseRewardMessage, nameof(PhaseRewardText));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PhaseRewardVisibility)));
            }
            RefreshPhaseObservation(run);
            var trinketSkipReward = fieldDataSession?.GetCurrentTrinketSkipReward() ?? 0;
            Set(ref skipRewardButtonText, trinketSkipReward > 0 ? $"SKIP · +{trinketSkipReward} FD" : "SKIP",
                nameof(SkipRewardButtonText));
            Set(ref fieldDataBreakdownText, BuildFieldDataBreakdown(fieldDataSession, trinketSkipReward),
                nameof(FieldDataBreakdownText));
            RefreshFieldDataShop(fieldDataSession);
            SyncJourneyPresentation(state);
            var isContinuousRun = preview.ContinuousPhasesEnabled
                && run?.SupportsContinuation == true;
            var showJourneyResults = (fieldDataSession != null && state == SpeciesPreviewState.Results)
                || (preview.JourneyActive
                    && (state == SpeciesPreviewState.JourneyDecision || state == SpeciesPreviewState.Results));
            Set(
                ref resultsTitleText,
                preview.PermanentResults?.IsPresented == true
                    ? preview.LastRunEndedEarly ? "Journey ended early" : preview.PermanentResults.Title
                : preview.JourneyActive && state == SpeciesPreviewState.JourneyDecision
                    ? "Cycle complete"
                    : isContinuousRun
                    ? preview.LastExpeditionFailed
                        ? "Expedition failed"
                        : preview.LastRunEndedEarly
                            ? "Expedition ended"
                            : "Expedition complete"
                    : preview.LastRunEndedEarly ? "Simulation ended" : "Species update",
                nameof(ResultsTitleText));
            Set(
                ref resultsMessageText,
                preview.PermanentResults?.IsPresented == true ? preview.PermanentResults.Summary
                : fieldDataSession != null && fieldDataSession.State == FieldDataJourneyFlowState.Failed
                    ? $"Journey failed. {fieldDataSession.FieldDataLostOnFailure} Field Data was lost."
                    : fieldDataSession != null && fieldDataSession.State == FieldDataJourneyFlowState.Succeeded
                        ? $"Journey complete. {fieldDataSession.AvailableFieldData} Field Data remains. It will be discarded when you leave this journey."
                : preview.JourneyActive && state == SpeciesPreviewState.JourneyDecision
                    ? "The biome continues. Return to the map to choose the next habitat and simulation."
                    : isContinuousRun && preview.LastExpeditionFailed
                    ? "The player species went extinct. This expedition ended without rewards."
                    : preview.LastRunEndedEarly
                        ? isContinuousRun
                            ? "This expedition ended early. Unspent field data and Mutations were forfeited."
                            : "The simulation ended before completion. No rewards were retained."
                        : preview.JourneyActive && preview.PlayerSpecies.Value == "fox" && state == SpeciesPreviewState.Results
                            ? $"Fox proof expedition complete. {preview.Progression?.Currency ?? 0} Field Data remains in this expedition and resets when you begin another."
                        : isContinuousRun
                            ? "The expedition is complete. Start a new expedition when ready."
                            : "The player update is applied. Continue into the next run when ready.",
                nameof(ResultsMessageText));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PermanentSettlementDetailsText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PermanentSettlementVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RetryPermanentSettlementVisibility)));
            Set(ref journeyResultSummaryText,
                showJourneyResults
                    ? BuildJourneyResultSummary(run)
                    : string.Empty,
                nameof(JourneyResultSummaryText));
            Set(
                ref playNextSimulationText,
                preview.JourneyActive
                    ? "RETURN TO JOURNEY MAP"
                    : fieldDataSession != null
                        ? fieldDataSession.State == FieldDataJourneyFlowState.Succeeded ? "RETURN TO MAP" : "START NEW JOURNEY"
                        : isContinuousRun ? "START NEW EXPEDITION" : "PLAY NEXT SIMULATION",
                nameof(PlayNextSimulationText));
            SyncScenarioPresentation(run);
            SyncSimulationDashboard(run);
            if (force || state == SpeciesPreviewState.Ready)
            {
                SyncSettingsFields();
            }
            Set(ref settingsMessage, preview.SettingsMessage, nameof(SettingsMessage));

            Set(ref canStart, runStatus == SimulationRunStatus.Ready, nameof(CanStart));
            Set(ref canEditSettings, preview.SettingsEditable, nameof(CanEditSettings));
            Set(ref canPause, runStatus == SimulationRunStatus.Running, nameof(CanPause));
            Set(ref canResume, runStatus == SimulationRunStatus.Paused, nameof(CanResume));
            var canEndNow = runStatus == SimulationRunStatus.Running
                || runStatus == SimulationRunStatus.Paused
                || runStatus == SimulationRunStatus.AwaitingDecision;
            var endAvailabilityChanged = canEnd != canEndNow;
            Set(ref canEnd, canEndNow, nameof(CanEnd));
            if (endAvailabilityChanged)
            {
                EndCommand?.RaiseCanExecuteChanged();
                ConfirmEndCommand?.RaiseCanExecuteChanged();
            }
            Set(ref canContinueWithoutUpgrade, state == SpeciesPreviewState.PhaseDecision
                || fieldDataChoices != null && !fieldDataChoices.Resolved, nameof(CanContinueWithoutUpgrade));
            Set(ref rewardOption1Text, fieldDataSession != null
                ? fieldDataChoices != null && fieldDataChoices.Choices.Count > 0 ? fieldDataChoices.Choices[0].DisplayName : string.Empty
                : preview.GetRewardOptionDisplayName(0), nameof(RewardOption1Text));
            Set(ref rewardOption2Text, fieldDataSession != null
                ? fieldDataChoices != null && fieldDataChoices.Choices.Count > 1 ? fieldDataChoices.Choices[1].DisplayName : string.Empty
                : preview.GetRewardOptionDisplayName(1), nameof(RewardOption2Text));
            Set(ref rewardOption3Text, fieldDataSession != null
                ? fieldDataChoices != null && fieldDataChoices.Choices.Count > 2 ? fieldDataChoices.Choices[2].DisplayName : string.Empty
                : preview.GetRewardOptionDisplayName(2), nameof(RewardOption3Text));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FieldDataMutationCardCaption)));
            Set(ref rewardOption1Id, GetRewardOptionIconId(0, fieldDataChoices), nameof(RewardOption1Id));
            Set(ref rewardOption2Id, GetRewardOptionIconId(1, fieldDataChoices), nameof(RewardOption2Id));
            Set(ref rewardOption3Id, GetRewardOptionIconId(2, fieldDataChoices), nameof(RewardOption3Id));
            Set(ref canContinueJourney, fieldDataSession == null
                ? state == SpeciesPreviewState.PhaseDecision
                : (fieldDataSession.State == FieldDataJourneyFlowState.RoundDecision
                    || fieldDataSession.State == FieldDataJourneyFlowState.Shop)
                    && !FieldDataNodeEntryPending
                    && (fieldDataChoices == null || fieldDataChoices.Resolved), nameof(CanContinueJourney));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FieldDataContinueText)));
            Set(ref selectedUpgradeSummaryText,
                fieldDataSession != null
                    ? $"Journey upgrades: {fieldDataSession.CurrentIncomeExecutionOrder.Count} income modifiers · {fieldDataSession.SpeciesEffects.Count} species effects · {fieldDataSession.Progression.AppliedRunUpgrades.Count} ordinary skills."
                        + (state == SpeciesPreviewState.Results
                            ? "\nMeasured introductory Mutation effects appear in the expedition observations when available; other upgrade effects were not isolated." : string.Empty)
                    : preview.JourneyActive && (state == SpeciesPreviewState.JourneyDecision || state == SpeciesPreviewState.Results)
                    ? BuildJourneyUpgradeSummary()
                    : preview.GetSelectedUpgradeSummary(),
                nameof(SelectedUpgradeSummaryText));
            Set(ref canPurchaseRewardOption1, fieldDataChoices != null
                ? !fieldDataChoices.Resolved && fieldDataChoices.Choices.Count > 0
                : preview.CanPurchaseReward(0), nameof(CanPurchaseRewardOption1));
            Set(ref canPurchaseRewardOption2, fieldDataChoices != null
                ? !fieldDataChoices.Resolved && fieldDataChoices.Choices.Count > 1
                : preview.CanPurchaseReward(1), nameof(CanPurchaseRewardOption2));
            Set(ref canPurchaseRewardOption3, fieldDataChoices != null
                ? !fieldDataChoices.Resolved && fieldDataChoices.Choices.Count > 2
                : preview.CanPurchaseReward(2), nameof(CanPurchaseRewardOption3));
            Set(ref rewardOption1Card, GetPhaseRewardCard(0, fieldDataChoices, canPurchaseRewardOption1), nameof(RewardOption1Card));
            Set(ref rewardOption2Card, GetPhaseRewardCard(1, fieldDataChoices, canPurchaseRewardOption2), nameof(RewardOption2Card));
            Set(ref rewardOption3Card, GetPhaseRewardCard(2, fieldDataChoices, canPurchaseRewardOption3), nameof(RewardOption3Card));
            Set(ref noPhaseMutationsVisibility, state == SpeciesPreviewState.PhaseDecision && preview.RewardOptionCount == 0
                ? Visibility.Visible : Visibility.Collapsed, nameof(NoPhaseMutationsVisibility));
            Set(ref canBuyRabbit, preview.CanBuyRabbit, nameof(CanBuyRabbit));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanAddRabbits)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AddRabbitsText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanRemoveRabbits)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanAddFoxes)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanRemoveFoxes)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanAddPlants)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanRemovePlants)));
            Set(ref canPlayNextSimulation,
                preview.CanLeavePermanentResults && (state == SpeciesPreviewState.Results || preview.JourneyActive && state == SpeciesPreviewState.JourneyDecision),
                nameof(CanPlayNextSimulation));

            Set(ref settingsVisibility,
                state == SpeciesPreviewState.Ready
                    ? Visibility.Visible
                    : Visibility.Collapsed,
                nameof(SettingsVisibility));
            Set(ref runningVisibility, state == SpeciesPreviewState.Running ? Visibility.Visible : Visibility.Collapsed, nameof(RunningVisibility));
            Set(ref pausedVisibility, state == SpeciesPreviewState.Paused ? Visibility.Visible : Visibility.Collapsed, nameof(PausedVisibility));
            var isFieldDataDecision = state == SpeciesPreviewState.FieldDataRoundDecision
                || state == SpeciesPreviewState.FieldDataShop;
            Set(ref phaseDecisionVisibility, state == SpeciesPreviewState.PhaseDecision || isFieldDataDecision
                ? Visibility.Visible : Visibility.Collapsed, nameof(PhaseDecisionVisibility));
            Set(ref fieldDataPanelVisibility, isFieldDataDecision ? Visibility.Visible : Visibility.Collapsed,
                nameof(FieldDataPanelVisibility));
            Set(ref fieldDataPopulationControlsVisibility, fieldDataSession != null
                && fieldDataSession.CanUsePopulationControls ? Visibility.Visible : Visibility.Collapsed,
                nameof(FieldDataPopulationControlsVisibility));
            Set(ref journeyMapVisibility,
                journeyMapPreviewOpen || state == SpeciesPreviewState.JourneyNodeReward
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(JourneyMapVisibility));
            Set(ref journeyMapPreviewButtonVisibility,
                state == SpeciesPreviewState.Ready && preview.JourneyMap != null
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(JourneyMapPreviewButtonVisibility));
            Set(ref fieldDataTestRouteVisibility,
                (DeveloperMode || preview.HasEditorFieldDataTestTrinket)
                    && journeyMapPreviewOpen && state == SpeciesPreviewState.Ready && preview.HasFieldDataTestJourney
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(FieldDataTestRouteVisibility));
            Set(ref journeyMapHudButtonVisibility,
                (preview.JourneyActive || preview.FieldDataSession != null)
                    && (state == SpeciesPreviewState.Running
                        || state == SpeciesPreviewState.Paused
                        || state == SpeciesPreviewState.PhaseDecision
                        || state == SpeciesPreviewState.JourneyDecision
                        || state == SpeciesPreviewState.FieldDataRoundDecision
                        || state == SpeciesPreviewState.FieldDataShop
                        || state == SpeciesPreviewState.Results)
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(JourneyMapHudButtonVisibility));
            Set(ref journeyNodePopupVisibility,
                state == SpeciesPreviewState.JourneyNodeReward
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(JourneyNodePopupVisibility));
            Set(ref journeyNewRunVisibility,
                journeyMapPreviewOpen && state == SpeciesPreviewState.Results
                    && (preview.JourneyActive || fieldDataSession?.State == FieldDataJourneyFlowState.Succeeded)
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(JourneyNewRunVisibility));
            Set(ref journeyMapCloseVisibility,
                journeyMapPreviewOpen && state != SpeciesPreviewState.JourneyNodeReward && !FieldDataNodeEntryPending
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(JourneyMapCloseVisibility));
            Set(ref rabbitPurchaseVisibility,
                preview.IsPopulationControlWindowOpen
                    && preview.PlayerSpecies.Value == "rabbit"
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(RabbitPurchaseVisibility));
            Set(ref rewardsVisibility, state == SpeciesPreviewState.Rewards ? Visibility.Visible : Visibility.Collapsed, nameof(RewardsVisibility));
            Set(ref resultsVisibility,
                state == SpeciesPreviewState.Results || preview.JourneyActive && state == SpeciesPreviewState.JourneyDecision
                    ? Visibility.Visible : Visibility.Collapsed, nameof(ResultsVisibility));
            Set(ref journeyResultsVisibility,
                showJourneyResults
                    ? Visibility.Visible : Visibility.Collapsed,
                nameof(JourneyResultsVisibility));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanReturnToLab)));
            ReturnToLabCommand?.RaiseCanExecuteChanged();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCloseWindow)));
            CloseWindowCommand?.RaiseCanExecuteChanged();
            Set(
                ref experimentalHerbivoreStatLineSummaryVisibility,
                showExperimentalHerbivoreStatLine
                    ? Visibility.Visible
                    : Visibility.Collapsed,
                nameof(ExperimentalHerbivoreStatLineSummaryVisibility));
            Set(
                ref experimentalUpgradeCountVisibility,
                showExperimentalUpgradeCount
                    ? Visibility.Visible
                    : Visibility.Collapsed,
                nameof(ExperimentalUpgradeCountVisibility));
            var visibleRewardCount = fieldDataSession != null ? fieldDataChoices?.Choices.Count ?? 0 : preview.RewardOptionCount;
            Set(ref rewardOption1Visibility, fieldDataSession == null || visibleRewardCount > 0 ? Visibility.Visible : Visibility.Collapsed,
                nameof(RewardOption1Visibility));
            Set(ref rewardOption2Visibility, fieldDataSession == null || visibleRewardCount > 1 ? Visibility.Visible : Visibility.Collapsed,
                nameof(RewardOption2Visibility));
            Set(
                ref rewardOption3Visibility,
                visibleRewardCount > 2 ? Visibility.Visible : Visibility.Collapsed,
                nameof(RewardOption3Visibility));
            Set(ref boardVisibility,
                Visibility.Visible,
                nameof(BoardVisibility));
        }

        string GetRewardOptionIconId(int index, FieldDataRewardChoiceSet fieldDataChoices)
        {
            if (fieldDataChoices != null)
            {
                return index >= 0 && index < fieldDataChoices.Choices.Count
                    ? fieldDataChoices.Choices[index].OrdinaryUpgrade?.Id ?? string.Empty
                    : string.Empty;
            }

            return preview != null ? preview.GetRewardOptionId(index) : string.Empty;
        }

        void ChooseRewardOption(int index)
        {
            var session = preview?.FieldDataSession;
            if (session != null)
            {
                var choices = GetCurrentFieldDataRewardChoices(session);
                if (choices == null || index < 0 || index >= choices.Choices.Count)
                {
                    SetFieldDataStatus("That reward choice is no longer available.");
                    Refresh(true);
                    return;
                }
                if (!session.ResolveRewardChoice(choices.SourceId, choices.Choices[index].Id, out var error))
                {
                    SetFieldDataStatus(error);
                    Refresh(true);
                    return;
                }
                SetFieldDataStatus(choices.Choices[index].IncomeOffer.HasValue
                    ? choices.Choices[index].DisplayName + " acquired. It applies from the next payout."
                    : "Reward recorded. Continue when you are ready.");
                SimulationSoundPalette.Play(gameObject, SimulationSound.Upgrade);
                Refresh(true);
                return;
            }

            if (preview?.PurchaseReward(index) == true)
            {
                SimulationSoundPalette.Play(gameObject, SimulationSound.Upgrade);
                Refresh(true);
            }
        }

        PhaseRewardCard GetPhaseRewardCard(int index, FieldDataRewardChoiceSet fieldDataChoices, bool canChoose)
        {
            if (fieldDataChoices != null)
            {
                if (index >= fieldDataChoices.Choices.Count) return null;
                var choice = fieldDataChoices.Choices[index];
                var effect = choice.OrdinaryUpgrade?.Description;
                if (choice.IncomeOffer is FieldDataIncomeOffer income)
                    effect = income.Operation == FieldDataIncomeOperation.AddPerRabbit
                        ? FormattableString.Invariant($"Adds {income.Value:0.##} FD per surviving Rabbit.")
                        : FormattableString.Invariant($"Multiplies the population payout by {income.Value:0.##}.");
                return new PhaseRewardCard(choice.DisplayName, effect, canChoose ? "CHOOSE" : "UNAVAILABLE");
            }

            var (title, description, availability) = preview.GetPhaseMutationPresentation(index);
            if (string.IsNullOrEmpty(title)) return null;
            var action = canChoose ? "CHOOSE" : availability == "AVAILABLE" ? "UNAVAILABLE" : availability;
            return new PhaseRewardCard(title, description, action);
        }

        static FieldDataRewardChoiceSet GetCurrentFieldDataRewardChoices(FieldDataJourneySession session)
        {
            if (session == null) return null;
            return session.GetCurrentNodeRewardChoices() ?? session.GetCurrentRoundRewardChoices();
        }

        bool CanBuyFieldDataControl(FieldDataPopulationInterventionKind kind)
        {
            var session = preview?.FieldDataSession;
            if (session == null || !session.CanUsePopulationControls || session.AvailableFieldData < 10) return false;
            if (kind == FieldDataPopulationInterventionKind.AddRabbit && session.RabbitPurchasesRemaining == 0) return false;
            return (int)kind >= (int)FieldDataPopulationInterventionKind.AddRabbit
                && (int)kind <= (int)FieldDataPopulationInterventionKind.RemovePlants;
        }

        void BuyFieldDataPopulationControl(FieldDataPopulationInterventionKind kind)
        {
            var session = preview?.FieldDataSession;
            if (session == null) return;
            if (!session.TryBuyPopulationControl(Guid.NewGuid().ToString("N"), kind, out _, out var error))
                SetFieldDataStatus(error);
            else
                SetFieldDataStatus("Population change applied. Field Data balance updated.");
            Refresh(true);
        }

        void SetFieldDataStatus(string message)
        {
            Set(ref fieldDataStatusText, message ?? string.Empty, nameof(FieldDataStatusText));
        }

        static string BuildFieldDataBreakdown(FieldDataJourneySession session, int trinketSkipReward)
        {
            if (session == null) return string.Empty;
            var builder = new StringBuilder();
            var round = session.GlobalRound;
            builder.Append("ROUND ").Append(round).Append(" · AVAILABLE ").Append(session.AvailableFieldData).Append(" FD\n");
            FieldDataAwardReceipt payout = null;
            FieldDataAwardReceipt node = null;
            FieldDataAwardReceipt trinketAward = null;
            foreach (var award in session.Ledger.Awards)
            {
                if (award.GlobalRound != round) continue;
                if (award.Kind == FieldDataAwardKind.PopulationPayout) payout = award;
                else if (award.Kind == FieldDataAwardKind.NodeClear) node = award;
                else if (award.Kind == FieldDataAwardKind.TrinketReward) trinketAward = award;
            }
            if (session.Trinket?.Effect == JourneyTrinketEffect.FieldDataOnDecliningRoundSkip)
            {
                builder.Append("Trinket · ").Append(session.Trinket.DisplayName).Append(": ");
                if (trinketAward != null)
                    builder.Append('+').Append(trinketAward.Amount).Append(" FD awarded");
                else if (trinketSkipReward > 0)
                    builder.Append("Skip this Mutation for +").Append(trinketSkipReward).Append(" FD");
                else
                    builder.Append("Skip a Mutation after population drops to earn ").Append(session.Trinket.RewardFieldData).Append(" FD");
                builder.Append('\n');
            }
            if (payout != null)
            {
                var counts = payout.PopulationCounts;
                builder.Append("All populations at settlement: ");
                var firstPopulation = true;
                foreach (var count in counts)
                {
                    if (!firstPopulation) builder.Append(" · ");
                    firstPopulation = false;
                    builder.Append(count.Key.Value).Append(' ').Append(count.Value);
                }
                builder.Append('\n');
                builder.Append("Selected population income: ").Append(payout.Income.SelectedPopulation).Append(" FD base\n");
                foreach (var step in payout.Income.Steps)
                {
                    builder.Append(" → ").Append(step.Operation == FieldDataIncomeOperation.AddPerRabbit ? "+" : "×")
                        .Append(step.ModifierValue.ToString(CultureInfo.InvariantCulture));
                    if (step.Operation == FieldDataIncomeOperation.AddPerRabbit)
                        builder.Append(" FD/Rabbit × ").Append(step.RabbitPopulation).Append(" Rabbits");
                    builder.Append(" = ").Append(step.OutputAmount.ToString(CultureInfo.InvariantCulture));
                }
                builder.Append(" → ").Append(payout.Amount).Append(" FD awarded\n");
            }
            if (node != null)
                builder.Append("Node-clear reward: +").Append(node.Amount).Append(" FD\n");
            if (payout == null && node == null)
                builder.Append("No Field Data award was settled for this boundary.\n");
            builder.Append("Balance after transactions: ").Append(session.AvailableFieldData).Append(" FD");
            return builder.ToString();
        }

        void RefreshFieldDataShop(FieldDataJourneySession session)
        {
            var isShop = session?.CanUseShopActions == true && fieldDataNodeNavigation == FieldDataNodeNavigation.Shopping;
            var visit = isShop ? session.GetCurrentShopVisit() : null;
            Set(ref fieldDataShopVisibility, isShop ? Visibility.Visible : Visibility.Collapsed, nameof(FieldDataShopVisibility));
            var rewardChoices = session == null ? null : GetCurrentFieldDataRewardChoices(session);
            Set(ref rewardChoicePanelVisibility, (session == null && preview.RewardOptionCount > 0)
                || (rewardChoices?.Resolved == false && rewardChoices.Choices.Count > 0)
                ? Visibility.Visible : Visibility.Collapsed, nameof(FieldDataRewardChoicesVisibility));
            var offerCount = visit?.Offers.Count ?? 0;
            Set(ref fieldDataShopSummaryText, visit == null ? string.Empty
                : $"SHOP {visit.VisitNumber} · {offerCount} {(offerCount == 1 ? "offer" : "offers")} · Wallet {session.AvailableFieldData} FD",
                nameof(FieldDataShopSummaryText));
            for (var i = 0; i < fieldDataShopOfferTexts.Length; i++)
            {
                var offer = visit != null && i < visit.Offers.Count ? visit.Offers[i] : null;
                var eligible = isShop && offer != null && !offer.Purchased && !offer.Locked && session.AvailableFieldData >= offer.Cost;
                fieldDataShopOfferTexts[i] = offer == null ? "No offer" : $"{offer.DisplayName} · {offer.Cost} FD · {(offer.Purchased ? "PURCHASED" : offer.Locked ? "CAPPED · REROLL AVAILABLE" : session.AvailableFieldData >= offer.Cost ? "AVAILABLE" : "NEED MORE FD")}";
                canBuyFieldDataShopOffers[i] = eligible;
                fieldDataShopOfferVisibilities[i] = offer == null ? Visibility.Collapsed : Visibility.Visible;
                canRerollFieldDataShopOffers[i] = isShop && offer != null && offer.Locked && !offer.Purchased;
                fieldDataShopRerollVisibilities[i] = offer?.Kind == FieldDataShopOfferKind.SpeciesEffect
                    ? Visibility.Visible : Visibility.Collapsed;
                if (offer?.SignedSpeciesOffer is FieldDataSignedSpeciesOffer effect)
                {
                    var copies = 0;
                    foreach (var owned in session.SpeciesEffects)
                        if (owned.FamilyId == effect.FamilyId) copies++;
                    var attribute = SpeciesAttributeRegistry.TryGet(effect.AttributeId, out var definition)
                        ? definition.DisplayName : effect.AttributeId;
                    fieldDataShopOfferTexts[i] += $"\n{effect.TargetSpeciesId}: {attribute} {effect.SignedAmount:+0.###;-0.###;0} · Family owned {copies}/{FieldDataSpeciesEffects.FamilyCopyLimit}";
                }
                else if (offer?.IncomeOffer is FieldDataIncomeOffer income)
                {
                    fieldDataShopOfferTexts[i] += income.Operation == FieldDataIncomeOperation.MultiplyPopulationPayout
                        ? "\nJourney income · One-time tier · Replaces previous tier"
                        : "\nJourney income · One-time purchase";
                }
                var n = i + 1;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("FieldDataShopOffer" + n + "Text"));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("CanBuyFieldDataShopOffer" + n));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("CanRerollFieldDataShopOffer" + n));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("FieldDataShopReroll" + n + "Visibility"));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("FieldDataShopOffer" + n + "Visibility"));
            }
            var randomCost = 0;
            var chosenCost = 0;
            var canReorder = isShop && visit != null && session.CurrentIncomeExecutionOrder.Count >= 2
                && session.TryGetCurrentReorderCosts(out randomCost, out chosenCost, out _);
            Set(ref fieldDataReorderCostText, canReorder
                ? $"Random: {randomCost} FD · Chosen: {chosenCost} FD"
                : "Add at least two income upgrades to unlock reordering.", nameof(FieldDataReorderCostText));
            Set(ref fieldDataReorderText, canReorder
                ? "Current income order: " + FormatIncomeOrder(session, CurrentIncomeOrderIds(session))
                : string.Empty, nameof(FieldDataReorderText));
            var draftVisible = session?.ChosenReorderDraft != null;
            Set(ref canRandomIncomeReorder, canReorder && session.AvailableFieldData >= randomCost, nameof(CanRandomIncomeReorder));
            Set(ref canStartChosenIncomeReorder, canReorder, nameof(CanStartChosenIncomeReorder));
            var changedOrder = false;
            if (draftVisible && chosenIncomeOrderDraft.Length == session.ChosenReorderDraft.CurrentOrder.Count)
                for (var i = 0; i < chosenIncomeOrderDraft.Length; i++)
                    changedOrder |= chosenIncomeOrderDraft[i] != session.ChosenReorderDraft.CurrentOrder[i];
            Set(ref canConfirmChosenIncomeReorder, canReorder && draftVisible && changedOrder
                && session.AvailableFieldData >= session.ChosenReorderDraft.Cost, nameof(CanConfirmChosenIncomeReorder));
            Set(ref fieldDataReorderDraftVisibility, draftVisible ? Visibility.Visible : Visibility.Collapsed, nameof(FieldDataReorderDraftVisibility));
            Set(ref fieldDataChosenOrderText, draftVisible
                ? "Chosen order preview: " + FormatIncomeOrder(session, chosenIncomeOrderDraft) + $" · {session.ChosenReorderDraft.Cost} FD"
                : string.Empty, nameof(FieldDataChosenOrderText));
            var items = new List<ChosenIncomeOrderItem>();
            if (draftVisible)
            {
                for (var i = 0; i < chosenIncomeOrderDraft.Length; i++)
                {
                    var index = i;
                    var label = $"{i + 1}. {FormatIncomeModifier(session, chosenIncomeOrderDraft[i])}";
                    items.Add(new ChosenIncomeOrderItem(
                        label,
                        new DelegateCommand(() => MoveChosenIncomeOrder(index, -1), () => index > 0),
                        new DelegateCommand(() => MoveChosenIncomeOrder(index, 1), () => index < chosenIncomeOrderDraft.Length - 1)));
                }
            }
            chosenIncomeOrderItems = items;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ChosenIncomeOrderItems)));
        }

        static string FormatIncomeModifier(FieldDataJourneySession session, string instanceId)
        {
            foreach (var modifier in session.CurrentIncomeExecutionOrder)
            {
                if (modifier.InstanceId != instanceId) continue;
                return modifier.Operation == FieldDataIncomeOperation.AddPerRabbit
                    ? "+1 FD/Rabbit"
                    : "×" + modifier.Value.ToString(CultureInfo.InvariantCulture) + " payout";
            }
            return instanceId;
        }

        static IReadOnlyList<string> CurrentIncomeOrderIds(FieldDataJourneySession session)
        {
            var ids = new List<string>();
            foreach (var modifier in session.CurrentIncomeExecutionOrder) ids.Add(modifier.InstanceId);
            return ids;
        }

        static string FormatIncomeOrder(FieldDataJourneySession session, IReadOnlyList<string> ids)
        {
            var labels = new List<string>();
            foreach (var id in ids)
            {
                var label = id;
                foreach (var modifier in session.CurrentIncomeExecutionOrder)
                {
                    if (!string.Equals(modifier.InstanceId, id, StringComparison.Ordinal)) continue;
                    label = modifier.Operation == FieldDataIncomeOperation.AddPerRabbit
                        ? "+1/ Rabbit"
                        : "×" + modifier.Value.ToString(CultureInfo.InvariantCulture);
                    break;
                }
                labels.Add(label);
            }
            return string.Join(" → ", labels);
        }

        void BuyFieldDataShopOffer(int index)
        {
            if (!IsFieldDataShopOpen) return;
            var session = preview?.FieldDataSession;
            var visit = session?.GetCurrentShopVisit();
            if (visit == null || index < 0 || index >= visit.Offers.Count) return;
            if (!session.TryBuyShopOffer(Guid.NewGuid().ToString("N"), visit.Offers[index].Id, out var error))
                SetFieldDataStatus(error);
            else
                SetFieldDataStatus("Offer purchased. Field Data balance updated.");
            Refresh(true);
        }

        void RerollFieldDataShopOffer(int index)
        {
            if (!IsFieldDataShopOpen) return;
            var session = preview?.FieldDataSession;
            var visit = session?.GetCurrentShopVisit();
            if (visit == null || index < 0 || index >= visit.Offers.Count) return;
            if (!session.TryRerollCappedShopOffer(visit.Offers[index].Id, out _, out var error))
                SetFieldDataStatus(error);
            else
                SetFieldDataStatus("Capped offer replaced.");
            Refresh(true);
        }

        void BuyRandomIncomeReorder()
        {
            if (!IsFieldDataShopOpen) return;
            var session = preview?.FieldDataSession;
            if (session == null)
                SetFieldDataStatus("Random reorder is unavailable.");
            else if (!session.TryBuyRandomIncomeReorder(Guid.NewGuid().ToString("N"), out _, out var error))
                SetFieldDataStatus(error);
            else SetFieldDataStatus("Income modifiers reordered randomly.");
            Refresh(true);
        }

        void StartChosenIncomeReorder()
        {
            if (!IsFieldDataShopOpen) return;
            var session = preview?.FieldDataSession;
            if (session == null)
            {
                SetFieldDataStatus("Chosen reorder is unavailable.");
                return;
            }
            if (!session.TryCreateChosenIncomeReorderDraft(out var draft, out var error))
            {
                SetFieldDataStatus(error);
                return;
            }
            chosenIncomeOrderDraft = new string[draft.CurrentOrder.Count];
            for (var i = 0; i < draft.CurrentOrder.Count; i++) chosenIncomeOrderDraft[i] = draft.CurrentOrder[i];
            Refresh(true);
        }

        void MoveChosenIncomeOrder(int index, int offset)
        {
            var target = index + offset;
            if (index < 0 || index >= chosenIncomeOrderDraft.Length || target < 0 || target >= chosenIncomeOrderDraft.Length) return;
            var item = chosenIncomeOrderDraft[index];
            chosenIncomeOrderDraft[index] = chosenIncomeOrderDraft[target];
            chosenIncomeOrderDraft[target] = item;
            RefreshFieldDataShop(preview?.FieldDataSession);
        }

        void ConfirmChosenIncomeReorder()
        {
            if (!IsFieldDataShopOpen) return;
            var session = preview?.FieldDataSession;
            if (session == null)
                SetFieldDataStatus("Chosen reorder could not be confirmed.");
            else if (!session.TryConfirmChosenIncomeReorder(Guid.NewGuid().ToString("N"), chosenIncomeOrderDraft, out _, out var error))
                SetFieldDataStatus(error);
            else
            {
                chosenIncomeOrderDraft = Array.Empty<string>();
                SetFieldDataStatus("Chosen income order applied.");
            }
            Refresh(true);
        }

        void CancelChosenIncomeReorder()
        {
            preview?.FieldDataSession?.CancelChosenIncomeReorderDraft();
            chosenIncomeOrderDraft = Array.Empty<string>();
            Refresh(true);
        }

        void ApplySettings()
        {
            if (preview == null)
            {
                return;
            }

            if (!preview.TryApplyContinuousPhases(
                !DeveloperMode || ContinuousPhasesEnabled,
                PhaseLengthTicksText,
                out var continuousValidationMessage))
            {
                Set(ref settingsMessage, continuousValidationMessage, nameof(SettingsMessage));
                return;
            }

            if (!preview.TryApplyExperimentalFeatures(
                enabled: true,
                coupledResponsesEnabled: CoupledSpeciesResponsesEnabled,
                foxAttackCooldownValue: FoxAttackCooldownTicksText,
                out var experimentalValidationMessage))
            {
                Set(ref settingsMessage, experimentalValidationMessage, nameof(SettingsMessage));
                return;
            }

            if (!preview.TryApplyGlobalSettingsForTicksWithStartingPopulations(
                GridWidthText,
                GridHeightText,
                BaseSeedText,
                MaximumPopulationText,
                MinimumPopulationText,
                RunTicksText,
                StepIntervalText,
                PlantProbabilityText,
                HerbivoreProbabilityText,
                CarnivoreProbabilityText,
                false,
                PlantStartingPopulationText,
                HerbivoreStartingPopulationText,
                CarnivoreStartingPopulationText,
                out var settingsValidationMessage))
            {
                Set(ref settingsMessage, settingsValidationMessage, nameof(SettingsMessage));
                return;
            }
            Refresh(true);
        }

        void StartSimulation()
        {
            if (preview == null)
            {
                return;
            }

            if (!DeveloperMode && !preview.ContinuousPhasesEnabled)
            {
                ApplySettings();
                if (!preview.ContinuousPhasesEnabled)
                {
                    return;
                }
            }

            preview.StartSimulation();
        }

        void StartFieldDataTestJourney()
        {
            if (preview == null)
            {
                Set(ref settingsMessage, "The Field Data test route could not be selected.", nameof(SettingsMessage));
                return;
            }
            if (preview.ConfiguredFieldDataJourney == null)
            {
                if (!preview.TryConfigureFieldDataTestJourney(out var error))
                {
                    Set(ref settingsMessage, error, nameof(SettingsMessage));
                    return;
                }
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FieldDataTestRouteButtonText)));
                journeyMapPreviewOpen = true;
                resumeAfterJourneyMap = false;
                Refresh(true);
                return;
            }

            journeyMapPreviewOpen = false;
            resumeAfterJourneyMap = false;
            preview.StartSimulation();
            Refresh(true);
        }

        bool CanEndCurrentRun()
        {
            var status = preview?.Run?.Status;
            return status == SimulationRunStatus.Running
                || status == SimulationRunStatus.Paused
                || status == SimulationRunStatus.AwaitingDecision;
        }

        void ShowEndConfirmation()
        {
            if (!CanEndCurrentRun())
            {
                return;
            }

            resumeAfterEndCancellation = preview.Run.Status == SimulationRunStatus.Running;
            if (resumeAfterEndCancellation)
            {
                preview.PauseSimulation();
            }

            Set(ref endConfirmationVisibility, Visibility.Visible, nameof(EndConfirmationVisibility));
            Refresh(true);
        }

        void ConfirmEnd()
        {
            if (endConfirmationVisibility != Visibility.Visible)
            {
                return;
            }

            if (!CanEndCurrentRun())
            {
                CancelEndConfirmation();
                return;
            }

            Set(ref endConfirmationVisibility, Visibility.Collapsed, nameof(EndConfirmationVisibility));
            resumeAfterEndCancellation = false;
            preview.EndSimulation();
            Refresh(true);
        }

        void CancelEndConfirmation()
        {
            var shouldResume = resumeAfterEndCancellation;
            resumeAfterEndCancellation = false;
            Set(ref endConfirmationVisibility, Visibility.Collapsed, nameof(EndConfirmationVisibility));
            if (shouldResume && preview?.Run?.Status == SimulationRunStatus.Paused)
            {
                preview.ResumeSimulation();
            }

            Refresh(true);
        }

        void ApplySpeciesRules()
        {
            if (preview == null || speciesTabIds.Length == 0)
            {
                return;
            }

            preview.TryApplySpeciesRuleEditValues(
                GetSpeciesId(selectedRuleSpeciesIndex),
                ruleValues,
                out _);
            LoadRuleValues();
            Refresh(true);
        }

        void SaveSettings()
        {
            if (preview == null)
            {
                return;
            }

            preview.SaveCurrentSettingsAsDefault();
            Refresh(true);
        }

        void ReturnToLab()
        {
            if (CanReturnToLab && preview?.TryLeavePermanentResults() != false)
            {
                if (desktopClose != null)
                {
                    desktopClose();
                    return;
                }

                sceneTransition.LoadLab(profileSession.Current);
            }
        }

        void CloseWindow()
        {
            if (preview?.TryLeavePermanentResults() == false) return;
            if (desktopClose != null)
            {
                if (CanCloseWindow)
                {
                    desktopClose();
                }

                return;
            }

            if (CanCloseWindow)
            {
                sceneTransition.LoadLab(profileSession.Current);
            }
        }

        void LoadRuleValues()
        {
            if (preview == null || speciesTabIds.Length == 0)
            {
                return;
            }

            ruleValues = preview.GetSpeciesRuleEditValues(GetSpeciesId(selectedRuleSpeciesIndex));
            RaiseRulePropertiesChanged();
        }

        SpeciesId GetSpeciesId(int index)
        {
            if (speciesTabIds.Length == 0)
            {
                return SpeciesIds.Herbivore;
            }

            return speciesTabIds[Mathf.Clamp(index, 0, speciesTabIds.Length - 1)];
        }

        void SyncSpeciesTabs()
        {
            if (preview == null || preview.ActiveSpeciesRules == null)
            {
                return;
            }

            var ids = new List<SpeciesId>(preview.ActiveSpeciesRules.Keys);
            ids.Sort((left, right) => string.CompareOrdinal(left.Value, right.Value));
            if (ids.Count == speciesTabIds.Length)
            {
                var unchanged = true;
                for (var index = 0; index < ids.Count; index++)
                {
                    if (ids[index] != speciesTabIds[index])
                    {
                        unchanged = false;
                        break;
                    }
                }

                if (unchanged)
                {
                    return;
                }
            }

            var previousId = speciesTabIds.Length > 0
                && selectedRuleSpeciesIndex < speciesTabIds.Length
                ? speciesTabIds[selectedRuleSpeciesIndex]
                : default;
            speciesTabIds = ids.ToArray();
            speciesTabs = new string[speciesTabIds.Length];
            selectedRuleSpeciesIndex = 0;
            for (var index = 0; index < speciesTabIds.Length; index++)
            {
                speciesTabs[index] = speciesTabIds[index].Value.ToUpperInvariant();
                if (speciesTabIds[index] == previousId)
                {
                    selectedRuleSpeciesIndex = index;
                }
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SpeciesTabs)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedRuleSpeciesIndex)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedRuleSpeciesTitle)));
            LoadRuleValues();
        }

        void RaiseRulePropertiesChanged()
        {
            var names = new[]
            {
                nameof(MovementEnabled), nameof(MovementSpeedText), nameof(MovementPattern),
                nameof(AttackEnabled), nameof(AttackAmountText), nameof(AttackPattern),
                nameof(BlockAmountText), nameof(BlockPattern), nameof(DietTarget), nameof(DietPattern),
                nameof(ReproductionPattern), nameof(ReproductionEnabled), nameof(ReproductionChanceText),
                nameof(ReproductionNeighborCountText), nameof(ReproductionFoodRequiredText),
                nameof(MaxReproductionGroupSizeText), nameof(StartingEnergyText), nameof(MaximumEnergyText),
                nameof(LitterMinimumText), nameof(LitterMaximumText), nameof(ForageBelowEnergyText),
                nameof(EnergyValueText),
                nameof(MetabolismText), nameof(VisionRangeText), nameof(IntelligenceText),
                nameof(WiltEnabled), nameof(WiltChanceText), nameof(CrowdingMetabolismMultiplierText),
                nameof(StartingFoodReserveText), nameof(SeedDropEnabled), nameof(SeedDropChanceText),
            };

            foreach (var name in names)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        void SetRule<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return;
            }

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        void SyncSettingsFields()
        {
            SyncScenarioOptions();
            SyncPlayerSpeciesOptions();
            Set(ref selectedScenarioIndex, preview.SelectedScenarioIndex + 1, nameof(SelectedScenarioIndex));
            GridWidthText = preview.GridWidth.ToString(CultureInfo.InvariantCulture);
            GridHeightText = preview.GridHeight.ToString(CultureInfo.InvariantCulture);
            BaseSeedText = preview.BaseSeed.ToString(CultureInfo.InvariantCulture);
            MaximumPopulationText = preview.MaximumPopulation.ToString(CultureInfo.InvariantCulture);
            MinimumPopulationText = preview.MinimumPopulation.ToString(CultureInfo.InvariantCulture);
            RunTicksText = preview.RunTicks.ToString(CultureInfo.InvariantCulture);
            PhaseLengthTicksText = preview.PhaseLengthTicks.ToString(CultureInfo.InvariantCulture);
            StepIntervalText = preview.StepInterval.ToString("0.###", CultureInfo.InvariantCulture);
            PlantProbabilityText = preview.PlantProbability.ToString("0.###", CultureInfo.InvariantCulture);
            HerbivoreProbabilityText = preview.HerbivoreProbability.ToString("0.###", CultureInfo.InvariantCulture);
            CarnivoreProbabilityText = preview.CarnivoreProbability.ToString("0.###", CultureInfo.InvariantCulture);
            PlantStartingPopulationText = preview.PlantStartingPopulation.ToString(CultureInfo.InvariantCulture);
            HerbivoreStartingPopulationText = preview.HerbivoreStartingPopulation.ToString(CultureInfo.InvariantCulture);
            CarnivoreStartingPopulationText = preview.CarnivoreStartingPopulation.ToString(CultureInfo.InvariantCulture);
            FoxAttackCooldownTicksText = preview.FoxAttackCooldownTicks.ToString(CultureInfo.InvariantCulture);
            CoupledSpeciesResponsesEnabled = preview.CoupledSpeciesResponsesEnabled;
            RandomizeSeedOnStart = preview.RandomizeSeedOnStart;
            ContinuousPhasesEnabled = preview.ContinuousPhasesEnabled;
        }

        void SyncPlayerSpeciesOptions()
        {
            var availableSpecies = preview.PlayableSpecies;
            playerSpeciesIds = new SpeciesId[availableSpecies.Count];
            playerSpeciesOptions = new string[availableSpecies.Count];
            var selectedIndex = 0;
            for (var index = 0; index < availableSpecies.Count; index++)
            {
                var species = availableSpecies[index];
                playerSpeciesIds[index] = species;
                playerSpeciesOptions[index] = FormatSpeciesName(species);
                if (species == preview.PlayerSpecies)
                {
                    selectedIndex = index;
                }
            }

            Set(ref selectedPlayerSpeciesIndex, selectedIndex, nameof(SelectedPlayerSpeciesIndex));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlayerSpeciesOptions)));
        }

        void SyncScenarioPresentation(SimulationRunState run)
        {
            var pressure = run?.ExtraStartingFox == true ? " · One extra Fox" : string.Empty;
            Set(ref scenarioText,
                preview.SelectedScenario == null
                    ? "Scenario: Legacy Defaults"
                    : $"Scenario: {preview.SelectedScenario.name}{pressure}",
                nameof(ScenarioText));
            Set(ref playerSpeciesText,
                $"Player species: {FormatSpeciesName(preview.PlayerSpecies)}",
                nameof(PlayerSpeciesText));
            Set(ref rosterText, BuildRosterText(run), nameof(RosterText));
        }

        void SyncJourneyPresentation(SpeciesPreviewState state)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FieldDataRouteMapVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneyMapScrollHintVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneyMapHeaderText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneyMapEncounterText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(JourneyMapPathText)));
            var map = preview.JourneyMap;
            if (!preview.JourneyActive || map == null)
            {
                if (preview.ConfiguredFieldDataJourney != null)
                    Set(ref journeyMapSummary,
                        BuildFieldDataRouteSummary(preview.ConfiguredFieldDataJourney, preview.FieldDataSession),
                        nameof(JourneyMapSummary));
                Set(ref journeyMapRows, Array.Empty<JourneyMapRowItem>(), nameof(JourneyMapRows));
                Set(ref journeyMapNodes, Array.Empty<JourneyMapNodeItem>(), nameof(JourneyMapNodes));
                Set(ref journeyMapRouteGeometry, null, nameof(JourneyMapRouteGeometry));
                Set(ref journeyMapFocusGeometry, null, nameof(JourneyMapFocusGeometry));
                Set(ref journeyRewardItems, Array.Empty<JourneyRewardChoiceItem>(), nameof(JourneyRewardItems));
                journeyGeometryMap = null;
                journeyFocusedNode = null;
                return;
            }

            if (journeyGeometryMap != map)
            {
                journeyGeometryMap = map;
                journeyFocusedNode = null;
                if (!map.ValidateOverlayLayout(out var layoutError))
                {
                    Debug.LogWarning($"Journey map '{map.name}' has an incomplete overlay: {layoutError}");
                }
                Set(ref journeyMapRouteGeometry,
                    BuildJourneyRouteGeometry(map, null), nameof(JourneyMapRouteGeometry));
            }

            Set(ref journeyMapSummary,
                state == SpeciesPreviewState.Ready
                    ? preview.PlayerSpecies.Value == "fox"
                        ? $"FOREST EDGE / FOX is the proof route. Keep your Foxes alive by finding prey. Select {map.StartNode?.DisplayName ?? "the trailhead"} to choose your first Mutation. At round breaks, choose or skip a Mutation. If Foxes reach zero, unspent Field Data is lost. Fox Field Data stays in this expedition."
                        : "FOREST EDGE / RABBIT is the current route. Foxes hunt your Rabbits: keep them alive through six rounds, choosing a Mutation at each round break. If Rabbits reach zero, the journey ends and unspent Field Data is lost. Select a trailhead to begin."
                    : state == SpeciesPreviewState.JourneyDecision
                    ? preview.HasPendingJourneyTrinketOffer
                        ? "Refresh complete. Select the Rest Stop to reopen the Trinket offer."
                        : preview.ChosenJourneyNode != null
                            ? preview.PhaseRewardMessage + " Choose a connected simulation to continue."
                            : "The first cycle is recorded. Choose a condition, refresh or event before the next simulation."
                        : state == SpeciesPreviewState.Results
                            ? preview.PlayerSpecies.Value == "fox"
                                ? "This Fox proof expedition is complete. Its Field Data is available in the result and resets when you begin another journey."
                                : "This expedition is complete. Begin another journey to explore a different path."
                            : "One ecosystem, a longer trail. Your Mutations and field data travel with you.",
                nameof(JourneyMapSummary));

            var pending = preview.JourneyPendingNode;
            var trinketOffer = preview.OpenJourneyTrinketOffer;
            if (trinketOffer != null)
            {
                var balance = preview.Progression.Currency;
                Set(ref journeyRewardTitle, "Choose a Trinket", nameof(JourneyRewardTitle));
                Set(ref journeyRewardDescription, $"Available Field Data: {balance} FD. One Trinket slot for this Journey.",
                    nameof(JourneyRewardDescription));
                var choices = new List<JourneyRewardChoiceItem>(trinketOffer.TrinketOffers.Count + 1);
                foreach (var item in trinketOffer.TrinketOffers)
                {
                    var price = trinketOffer.GetTrinketPrice(item);
                    var shortfall = price - balance;
                    var title = shortfall > 0
                        ? $"{item.DisplayName} · {price} FD · NEED {shortfall} MORE FD"
                        : $"{item.DisplayName} · BUY & EQUIP · {price} FD";
                    var effect = item.Effect switch
                    {
                        JourneyTrinketEffect.EnergyOnEscape => $"Each Rabbit can recover up to {item.EnergyRefund} energy once per round by escaping an active Fox pursuit.",
                        JourneyTrinketEffect.FieldDataOnFirstLitter => $"Earn +{item.RewardFieldData} FD for the first successful Rabbit litter each round.",
                        _ => string.Empty,
                    };
                    choices.Add(new JourneyRewardChoiceItem(
                        $"{title}\n{effect}",
                        () => RefreshAfterJourneyReward(preview.ResolveJourneyTrinketOffer(trinketOffer, item)),
                        shortfall <= 0, item.Id));
                }
                choices.Add(new JourneyRewardChoiceItem("PASS\nKeep your Field Data and leave the slot empty.",
                    () => RefreshAfterJourneyReward(preview.ResolveJourneyTrinketOffer(trinketOffer, null))));
                Set(ref journeyRewardItems, choices.ToArray(), nameof(JourneyRewardItems));
            }
            else
            {
                Set(ref journeyRewardTitle, preview.JourneyRewardTitle, nameof(JourneyRewardTitle));
                Set(ref journeyRewardDescription, preview.JourneyRewardDescription + "\n" + preview.FoodPressureText,
                    nameof(JourneyRewardDescription));
                var rewardItems = new JourneyRewardChoiceItem[preview.JourneyRewardOptionCount];
                for (var optionIndex = 0; optionIndex < rewardItems.Length; optionIndex++)
                {
                    var capturedIndex = optionIndex;
                    rewardItems[optionIndex] = new JourneyRewardChoiceItem(
                        preview.GetJourneyRewardOptionDisplayName(capturedIndex),
                        () => RefreshAfterJourneyReward(preview.ClaimJourneyNodeReward(capturedIndex)),
                        preview.CanClaimJourneyNodeReward(capturedIndex));
                }
                Set(ref journeyRewardItems, rewardItems, nameof(JourneyRewardItems));
            }

            var rows = new List<JourneyMapRowItem>();
            var flatNodes = new List<JourneyMapNodeItem>();
            var lastRow = 0;
            foreach (var node in map.Nodes)
            {
                if (node != null) lastRow = Mathf.Max(lastRow, node.Row);
            }

            for (var row = 0; row <= lastRow; row++)
            {
                var nodeItems = new List<JourneyMapNodeItem>();
                foreach (var node in map.Nodes)
                {
                    if (node == null || node.Row != row
                        || !map.TryGetNormalizedCenter(node, out var normalizedCenter))
                    {
                        continue;
                    }

                    var canChoose = preview.CanChooseJourneyNode(node.NodeId);
                    var selected = node == pending || node == preview.JourneyCurrentNode;
                    var status = node == pending ? "SELECTED"
                        : node == preview.JourneyCurrentNode ? "CURRENT"
                        : preview.HasVisitedJourneyNode(node) ? "COMPLETE"
                        : canChoose ? "AVAILABLE" : "UNCHARTED";
                    var capturedNode = node;
                    var item = new JourneyMapNodeItem(node, normalizedCenter, status, canChoose,
                        selected,
                        () =>
                        {
                            if (preview.ChooseJourneyNode(capturedNode.NodeId))
                            {
                                journeyMapPreviewOpen = capturedNode.Kind != JourneyNodeKind.Simulation;
                                Refresh(true);
                            }
                        },
                        () => SetJourneyDetail(capturedNode, status));
                    nodeItems.Add(item);
                    flatNodes.Add(item);
                }

                if (nodeItems.Count > 0)
                {
                    rows.Add(new JourneyMapRowItem(row + 1, GetJourneyRowHeading(row), nodeItems.ToArray()));
                }
            }
            Set(ref journeyMapRows, rows.ToArray(), nameof(JourneyMapRows));
            Set(ref journeyMapNodes, flatNodes.ToArray(), nameof(JourneyMapNodes));

            var defaultNode = pending ?? preview.JourneyCurrentNode ?? map.StartNode;
            if (defaultNode != null)
            {
                if (map.TryGetNormalizedCenter(defaultNode, out var focusCenter))
                    Set(ref journeyMapFocusX, focusCenter.x * JourneyOverlayWidth, nameof(JourneyMapFocusX));
                var status = pending == defaultNode ? "SELECTED"
                    : preview.JourneyCurrentNode == defaultNode ? "CURRENT"
                    : preview.CanChooseJourneyNode(defaultNode.NodeId) ? "AVAILABLE" : "UNCHARTED";
                SetJourneyDetail(defaultNode, status);
            }
        }

        bool IsFieldDataShopOpen => preview?.FieldDataSession?.State == FieldDataJourneyFlowState.Shop
            && fieldDataNodeNavigation == FieldDataNodeNavigation.Shopping;

        bool FieldDataNodeEntryPending => preview?.FieldDataSession?.State == FieldDataJourneyFlowState.Shop
            && (fieldDataNodeNavigation == FieldDataNodeNavigation.MapToShop
                || fieldDataNodeNavigation == FieldDataNodeNavigation.MapToSimulation);

        void RefreshAfterJourneyReward(bool chosen)
        {
            if (!chosen) return;
            SimulationSoundPalette.Play(gameObject, SimulationSound.Upgrade);
            journeyMapPreviewOpen = true;
            Refresh(true);
        }

        void CaptureTerrainUpgrade(TerrainUpgradePlacement placement)
        {
            if (ReferenceEquals(shownTerrainUpgrade, placement)) return;
            shownTerrainUpgrade = placement;
            if (placement == null) return;

            if (placement.Sites.Count == 0)
            {
                AddFieldUpdate(new SimulationFieldUpdate(SimulationFieldUpdate.TerrainUpgradeKind,
                    placement.Upgrade.DisplayName, "No suitable open grass for shrubs on this board.", placement.Tick));
                return;
            }

            var site = placement.Sites[0];
            AddFieldUpdate(new SimulationFieldUpdate(SimulationFieldUpdate.TerrainUpgradeKind, placement.Upgrade.DisplayName,
                $"Planted {placement.Sites.Count} shrubs. They provide cover on their tiles and adjacent land.",
                placement.Tick, SimulationFieldTarget.Shrub, x: site.x, y: site.y));
        }

        void EnterFieldDataNode(int index)
        {
            var session = preview?.FieldDataSession;
            if (session == null)
            {
                if (index == 0 && preview?.State == SpeciesPreviewState.Ready)
                    StartFieldDataTestJourney();
                return;
            }
            if (!FieldDataNodeEntryPending) return;
            var shopIndex = session.GlobalRound / FieldDataJourneyDefinition.RoundsPerSimulation * 2 - 1;
            if (fieldDataNodeNavigation == FieldDataNodeNavigation.MapToShop && index == shopIndex)
                fieldDataNodeNavigation = FieldDataNodeNavigation.Shopping;
            else if (fieldDataNodeNavigation == FieldDataNodeNavigation.MapToSimulation && index == shopIndex + 1)
            {
                if (!session.Continue()) return;
            }
            else return;
            journeyMapPreviewOpen = false;
            resumeAfterJourneyMap = false;
            Refresh(true);
        }

        string BuildFieldDataRouteSummary(
            FieldDataJourneyDefinition definition, FieldDataJourneySession session)
        {
            var currentIndex = 0;
            if (session != null)
            {
                var simulationLength = definition.RoundLength * FieldDataJourneyDefinition.RoundsPerSimulation;
                var completedSimulations = simulationLength > 0 ? session.Run.Tick / simulationLength : 0;
                currentIndex = session.State == FieldDataJourneyFlowState.Shop
                    ? Mathf.Clamp(completedSimulations * 2
                        - (fieldDataNodeNavigation == FieldDataNodeNavigation.Settlement ? 2
                            : fieldDataNodeNavigation == FieldDataNodeNavigation.MapToSimulation ? 0 : 1),
                        0, definition.Route.Count - 1)
                    : session.State == FieldDataJourneyFlowState.Failed
                        ? simulationLength > 0
                            ? Mathf.Clamp(Mathf.Max(0, session.Run.Tick - 1) / simulationLength * 2,
                                0, definition.Route.Count - 1)
                            : 0
                        : Mathf.Clamp(completedSimulations * 2, 0, definition.Route.Count - 1);
            }

            var labels = new List<string>();
            var nodes = new List<FieldDataRouteNodeItem>();
            var simulationNumber = 0;
            var shopNumber = 0;
            for (var i = 0; i < definition.Route.Count; i++)
            {
                var node = definition.Route[i];
                var label = node.Kind == JourneyNodeKind.Shop
                    ? "SHOP " + ++shopNumber
                    : "SIMULATION " + ++simulationNumber;
                var nodeState = session == null
                    ? i == 0 ? "READY" : "UPCOMING"
                    : session.State == FieldDataJourneyFlowState.Succeeded ? "CLEARED"
                        : i < currentIndex ? "CLEARED"
                            : i == currentIndex ? session.State == FieldDataJourneyFlowState.Failed
                                ? "FAILED" : FieldDataNodeEntryPending ? "READY" : "CURRENT"
                            : "UPCOMING";
                labels.Add("[" + label + ": " + nodeState + "]");
                var index = i;
                nodes.Add(new FieldDataRouteNodeItem(label, nodeState, node.Kind == JourneyNodeKind.Shop,
                    i == definition.Route.Count - 1, nodeState == "READY" ? () => EnterFieldDataNode(index) : (Action)null));
            }
            FieldDataRouteNodes = nodes.ToArray();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FieldDataRouteNodes)));
            return "FIELD DATA TEST ROUTE\n" + string.Join("  →  ", labels);
        }

        void SetJourneyDetail(JourneyNodeAsset node, string status)
        {
            if (journeyFocusedNode != node)
            {
                journeyFocusedNode = node;
                Set(ref journeyMapFocusGeometry,
                    BuildJourneyRouteGeometry(journeyGeometryMap, node),
                    nameof(JourneyMapFocusGeometry));
            }
            Set(ref journeyDetailTitle, node.DisplayName, nameof(JourneyDetailTitle));
            Set(ref journeyDetailKind, node.Kind.ToString().ToUpperInvariant(), nameof(JourneyDetailKind));
            Set(ref journeyDetailStatus, status, nameof(JourneyDetailStatus));
            Set(ref journeyDetailDescription, node.Description, nameof(JourneyDetailDescription));
            Set(ref journeyDetailReward,
                !node.PlayableInPrototype
                    ? "A future chapter in this living woodland."
                    : node.Kind == JourneyNodeKind.Reward
                        ? $"Choose one of {node.RewardMutationIds.Count} Mutations for this expedition."
                        : node.Kind == JourneyNodeKind.Condition
                            ? node.DataReward > 0
                                ? $"{node.Description}  Gain {node.DataReward} field data."
                                : node.Description
                            : node.Kind == JourneyNodeKind.Simulation
                                ? $"Run six phases in the same biome with {preview.PurchasedUpgradeCount} accumulated Mutations."
                                : node.DataReward > 0
                                    ? $"Gain {node.DataReward} field data."
                                    : node.Description,
                nameof(JourneyDetailReward));
            Set(ref journeyDetailSimulationIconVisibility, node.Kind == JourneyNodeKind.Simulation ? Visibility.Visible : Visibility.Collapsed, nameof(JourneyDetailSimulationIconVisibility));
            Set(ref journeyDetailConditionIconVisibility, node.Kind == JourneyNodeKind.Condition ? Visibility.Visible : Visibility.Collapsed, nameof(JourneyDetailConditionIconVisibility));
            Set(ref journeyDetailUpgradeIconVisibility, node.Kind == JourneyNodeKind.Upgrade ? Visibility.Visible : Visibility.Collapsed, nameof(JourneyDetailUpgradeIconVisibility));
            Set(ref journeyDetailEventIconVisibility, (node.Kind == JourneyNodeKind.Event || node.Kind == JourneyNodeKind.Refresh) ? Visibility.Visible : Visibility.Collapsed, nameof(JourneyDetailEventIconVisibility));
            Set(ref journeyDetailFinaleIconVisibility, node.Kind == JourneyNodeKind.Finale ? Visibility.Visible : Visibility.Collapsed, nameof(JourneyDetailFinaleIconVisibility));
            Set(ref journeyDetailRewardIconVisibility, node.Kind == JourneyNodeKind.Reward ? Visibility.Visible : Visibility.Collapsed, nameof(JourneyDetailRewardIconVisibility));
        }

        static Geometry BuildJourneyRouteGeometry(JourneyMapAsset map, JourneyNodeAsset focus)
        {
            if (map == null)
            {
                return null;
            }

            var path = new StringBuilder();
            foreach (var source in map.Nodes)
            {
                if (source == null || !map.TryGetNormalizedCenter(source, out var from))
                {
                    continue;
                }

                foreach (var destination in source.NextNodes ?? Array.Empty<JourneyNodeAsset>())
                {
                    if (destination == null || map.GetNode(destination.NodeId) != destination
                        || (focus != null && source != focus && destination != focus)
                        || !map.TryGetNormalizedCenter(destination, out var to))
                    {
                        continue;
                    }

                    var x1 = from.x * JourneyOverlayWidth;
                    var y1 = from.y * JourneyOverlayHeight;
                    var x2 = to.x * JourneyOverlayWidth;
                    var y2 = to.y * JourneyOverlayHeight;
                    var handle = Mathf.Max(34f, Mathf.Abs(x2 - x1) * 0.42f);
                    var direction = x2 >= x1 ? 1f : -1f;
                    path.AppendFormat(CultureInfo.InvariantCulture,
                        "M {0:0.###},{1:0.###} C {2:0.###},{1:0.###} {3:0.###},{4:0.###} {5:0.###},{4:0.###} ",
                        x1, y1, x1 + handle * direction, x2 - handle * direction, y2, x2);
                }
            }

            return path.Length == 0 ? null : Geometry.Parse(path.ToString());
        }

        static string GetJourneyRowHeading(int row)
        {
            switch (row)
            {
                case 0: return "CYCLE 1  /  THE LIVING BIOME";
                case 1: return "CYCLE 2  /  A CHANGING HABITAT";
                case 2: return "UPGRADES & REWARDS  /  UNCHARTED";
                case 3: return "EVENTS  /  UNCHARTED";
                case 4: return "FINALE  /  UNCHARTED";
                default: return $"CHAPTER {row + 1}  /  UNCHARTED";
            }
        }

        string BuildJourneyResultSummary(SimulationRunState run)
        {
            if (run == null || run.PhaseResults.Count == 0)
            {
                return "No phase observations were recorded.";
            }

            var last = run.PhaseResults[run.PhaseResults.Count - 1];
            var summary = new StringBuilder();
            summary.Append("Round ").Append(last.PhaseIndex)
                .Append(" · tick ").Append(last.WindowEndTickInclusive);
            if (preview.FieldDataSession == null)
            {
                summary.Append("  |  Mutations: ").Append(preview.PurchasedUpgradeCount);
            }
            if (preview.JourneyCurrentNode is { Kind: JourneyNodeKind.Simulation } habitat)
            {
                summary.Append("\nHabitat: ").Append(habitat.DisplayName);
            }
            var roster = new List<string>();
            foreach (var species in preview.RosterSpecies)
            {
                roster.Add($"{FormatSpeciesName(species)}: {last.ClosingPopulation.GetCount(species)}");
            }
            if (roster.Count > 0) summary.Append('\n').Append(string.Join(" · ", roster));
            var roundsPerHabitat = preview.FieldDataSession == null
                ? SpeciesSimulationPreview.ContinuousExpeditionPhaseCount
                : FieldDataJourneyDefinition.RoundsPerSimulation;
            var firstHabitatRound = ((last.PhaseIndex - 1) / roundsPerHabitat) * roundsPerHabitat + 1;
            var phaseMetrics = new List<ISpeciesSimulationMetricsView>(run.PhaseResults.Count);
            var habitatMetrics = new List<ISpeciesSimulationMetricsView>(roundsPerHabitat);
            foreach (var phase in run.PhaseResults)
            {
                phaseMetrics.Add(phase.Metrics);
                if (phase.PhaseIndex >= firstHabitatRound) habitatMetrics.Add(phase.Metrics);
            }
            if (habitatMetrics.Count < phaseMetrics.Count)
            {
                var singleRound = firstHabitatRound == last.PhaseIndex;
                summary.Append("\n\nThis habitat · ").Append(singleRound ? $"round {last.PhaseIndex}"
                    : $"rounds {firstHabitatRound}–{last.PhaseIndex}");
                summary.Append('\n').Append(singleRound && last.WindowStartTickExclusive == last.WindowEndTickInclusive
                    ? "The Journey ended before this habitat advanced."
                    : BuildObservedOutcomeSummary(habitatMetrics, run.PlayerSpeciesId));
            }
            summary.Append("\n\nWhole Journey\n").Append(BuildObservedOutcomeSummary(phaseMetrics, run.PlayerSpeciesId));
            summary.Append(BuildMutationContributionSummary(run));
            return summary.ToString();
        }

        static string BuildMutationContributionSummary(SimulationRunState run)
        {
            var loadout = run?.UpgradeLoadout;
            if (loadout == null) return string.Empty;
            var escape = false;
            var hide = false;
            var drive = false;
            foreach (var upgrade in loadout)
            {
                if (upgrade == null || upgrade.TargetSpecies != run.PlayerSpeciesId) continue;
                escape |= SpeciesUpgradeCatalog.IsThreatExposureId(upgrade.Id);
                hide |= upgrade.Id == SpeciesUpgradeCatalog.ToughHideId;
                drive |= upgrade.Id == SpeciesUpgradeCatalog.ReproductiveDriveId;
            }
            if (!escape && !hide && !drive) return string.Empty;

            var avoided = 0;
            var survived = 0;
            var changedRolls = 0;
            foreach (var phase in run.PhaseResults)
            {
                var effects = phase.Metrics.MutationEffects;
                avoided += effects.AvoidedContacts;
                survived += effects.DecisiveFullHealthHits;
                changedRolls += effects.ChangedReproductionRolls;
            }
            var summary = new StringBuilder("\n\nMeasured Mutation effects across the Journey");
            if (escape) summary.Append("\nEscape Instinct: ").Append(avoided)
                .Append(" predator contacts prevented by its added avoidance chance.");
            if (hide) summary.Append("\nTough Hide: ").Append(survived)
                .Append(" full-health predator hits survived because of its added health.");
            if (drive) summary.Append("\nReproductive Drive: ").Append(changedRolls)
                .Append(" reproduction chance rolls passed because of its added chance. Later conditions can still prevent births.");
            return summary.ToString();
        }

        static string BuildObservedOutcomeSummary(
            IEnumerable<ISpeciesSimulationMetricsView> windows, SpeciesId species)
        {
            var births = 0;
            var deaths = 0;
            var losses = new Dictionary<SpeciesDeathCause, int>();
            var recordedDeaths = 0;
            var predatorAttacks = 0;
            var predatorKills = 0;
            foreach (var metrics in windows)
            {
                var activity = metrics.GetActivity(species);
                births += activity.Births;
                deaths += activity.Deaths;
                predatorAttacks += metrics.GetHerbivoreEncounters(species);
                predatorKills += metrics.GetHerbivorePreyed(species);
                foreach (var death in metrics.DeathEvents)
                {
                    if (death.Species != species || !death.IsCreature) continue;
                    recordedDeaths++;
                    losses.TryGetValue(death.Cause, out var count);
                    losses[death.Cause] = count + 1;
                }
            }

            var summary = new StringBuilder();
            summary.Append(FormatSpeciesName(species)).Append(" births: ").Append(births)
                .Append(" · deaths: ").Append(deaths)
                .Append(" · Predator attacks: ").Append(predatorAttacks)
                .Append(" · killed by predators: ").Append(predatorKills);
            if (recordedDeaths != deaths)
            {
                return summary.Append("\nCause detail unavailable.").ToString();
            }
            if (deaths == 0) return summary.Append("\nLosses: none recorded.").ToString();

            var causes = new[]
            {
                (Label: "combat", Count: losses.GetValueOrDefault(SpeciesDeathCause.Combat)),
                (Label: "starvation", Count: losses.GetValueOrDefault(SpeciesDeathCause.Starvation)),
                (Label: "dehydration", Count: losses.GetValueOrDefault(SpeciesDeathCause.Dehydration)),
                (Label: "crowding", Count: losses.GetValueOrDefault(SpeciesDeathCause.Crowding)),
                (Label: "population limit", Count: losses.GetValueOrDefault(SpeciesDeathCause.PopulationLimit)),
            };
            var unclassified = deaths;
            var leadingCount = 0;
            var leadingCause = string.Empty;
            var tied = false;
            var reasons = new List<string>();
            foreach (var (label, count) in causes)
            {
                if (count == 0) continue;
                unclassified -= count;
                reasons.Add($"{count} {label}");
                if (count > leadingCount)
                {
                    leadingCount = count;
                    leadingCause = label;
                    tied = false;
                }
                else if (count == leadingCount) tied = true;
            }
            if (unclassified > 0) reasons.Add($"{unclassified} unclassified");
            var leading = unclassified >= leadingCount ? "unclear" : tied ? "mixed causes" : leadingCause;
            summary.Append("\nLeading loss: ").Append(leading).Append('.')
                .Append(" Losses: ").Append(string.Join(", ", reasons)).Append('.');
            return summary.ToString();
        }

        string BuildJourneyUpgradeSummary()
        {
            var applied = preview.Progression?.AppliedRunUpgrades;
            if (applied == null || applied.Count == 0)
            {
                return "No Mutations selected this expedition.";
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var summary = new StringBuilder("Mutations carried this expedition:");
            foreach (var upgrade in applied)
            {
                if (upgrade == null
                    || !(SpeciesUpgradeCatalog.IsExperimentalHerbivoreMutationId(upgrade.Id)
                        || SpeciesUpgradeCatalog.IsExperimentalPredatorMutationId(upgrade.Id))
                    || !seen.Add(upgrade.Id))
                {
                    continue;
                }

                summary.Append("\n")
                    .Append(SpeciesUpgradeCatalog.GetDisplayName(upgrade.Id))
                    .Append(" Lv ")
                    .Append(preview.GetUpgradeLevel(upgrade.Id));
            }

            return seen.Count == 0
                ? "No Mutations selected this expedition."
                : summary.Append("\nMeasured introductory Mutation effects appear in the expedition observations when available; other effects were not isolated.").ToString();
        }

        void SyncSimulationDashboard(SimulationRunState run)
        {
            var population = run != null && run.PopulationHistory.Count > 0
                ? run.PopulationHistory[run.PopulationHistory.Count - 1]
                : default;
            var herbivoreCount = GetRolePopulationCount(population, SpeciesRole.Herbivore);
            var carnivoreCount = GetRolePopulationCount(population, SpeciesRole.Carnivore);
            Set(ref plantPopulationText,
                $"PLANTS: {GetRolePopulationCount(population, SpeciesRole.Plant).ToString(CultureInfo.InvariantCulture)}",
                nameof(PlantPopulationText));
            var configuredMaximum = preview.MaximumPopulation;
            var herbivoreMaximum = GetPopulationMeterMaximum(configuredMaximum, herbivoreCount, 25);
            var carnivoreMaximum = GetPopulationMeterMaximum(configuredMaximum, carnivoreCount, 15);
            Set(ref herbivorePopulation, herbivoreCount, nameof(HerbivorePopulation));
            Set(ref carnivorePopulation, carnivoreCount, nameof(CarnivorePopulation));
            Set(ref herbivorePopulationMaximum, herbivoreMaximum, nameof(HerbivorePopulationMaximum));
            Set(ref carnivorePopulationMaximum, carnivoreMaximum, nameof(CarnivorePopulationMaximum));
            Set(
                ref herbivorePopulationText,
                FormatPopulationText(herbivoreCount, herbivoreMaximum),
                nameof(HerbivorePopulationText));
            Set(
                ref carnivorePopulationText,
                FormatPopulationText(carnivoreCount, carnivoreMaximum),
                nameof(CarnivorePopulationText));

            var phaseCount = Mathf.Max(1, preview.ContinuousPhaseCount);
            var phaseTicks = run?.SupportsContinuation == true ? run.PhaseLengthTicks : run?.TargetTicks ?? 0;
            var progress = run == null ? 0d
                : run.Status is SimulationRunStatus.AwaitingDecision or SimulationRunStatus.Complete ? 1d
                : phaseTicks > 0 ? Math.Clamp((run.Tick - run.PhaseStartTick) / (double)phaseTicks, 0d, 1d)
                : Math.Clamp(run.ElapsedSeconds / Math.Max(0.1d, run.DurationSeconds), 0d, 1d);
            if (PhaseProgress != progress)
            {
                PhaseProgress = progress;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PhaseProgress)));
            }
            var currentPhase = run == null
                ? 1
                : (run.PhaseIndex - 1) % phaseCount + 1;
            if (run?.Status == SimulationRunStatus.AwaitingDecision)
            {
                currentPhase++;
            }

            if (run?.Status == SimulationRunStatus.Complete)
            {
                currentPhase = phaseCount;
            }

            currentPhase = Mathf.Clamp(currentPhase, 1, phaseCount);
            Set(ref phaseText,
                preview.JourneyActive
                    ? $"CYCLE {preview.JourneyCycleIndex}  ·  PHASE {currentPhase:00}"
                    : $"PHASE {currentPhase:00}",
                nameof(PhaseText));
            var timelineComplete = run?.Status == SimulationRunStatus.Complete
                || preview.State == SpeciesPreviewState.JourneyDecision;
            if (phaseTimelineCachedCount != phaseCount
                || phaseTimelineCachedPhase != currentPhase
                || phaseTimelineCachedComplete != timelineComplete)
            {
                var timeline = new SimulationTimelineItem[phaseCount];
                for (var index = 0; index < phaseCount; index++)
                {
                    var phase = index + 1;
                    timeline[index] = new SimulationTimelineItem(
                        phase,
                        timelineComplete || phase < currentPhase,
                        !timelineComplete && phase == currentPhase,
                        phase == phaseCount);
                }

                Set(ref phaseTimelineItems, timeline, nameof(PhaseTimelineItems));
                phaseTimelineCachedCount = phaseCount;
                phaseTimelineCachedPhase = currentPhase;
                phaseTimelineCachedComplete = timelineComplete;
            }
        }

        static int GetPopulationMeterMaximum(int configuredMaximum, int current, int fallback)
        {
            return Math.Max(current, configuredMaximum > 0 ? configuredMaximum : fallback);
        }

        int GetRolePopulationCount(SpeciesPopulationSnapshot population, SpeciesRole role)
        {
            if (preview?.ActiveSpeciesRules == null)
            {
                return 0;
            }

            var total = 0;
            foreach (var entry in population.Counts)
            {
                if (preview.ActiveSpeciesRules.TryGetValue(entry.Key, out var rules)
                    && rules.Role == role)
                {
                    total += entry.Value;
                }
            }

            return total;
        }

        static string FormatPopulationText(int current, int maximum)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} / {1}", current, maximum);
        }

        string BuildRosterText(SimulationRunState run)
        {
            rosterTextBuilder.Clear();
            rosterTextBuilder.Append("Roster: ");
            var roster = preview.RosterSpecies;
            var population = run != null && run.PopulationHistory.Count > 0
                ? run.PopulationHistory[run.PopulationHistory.Count - 1]
                : default;

            for (var index = 0; index < roster.Count; index++)
            {
                if (index > 0)
                {
                    rosterTextBuilder.Append("  •  ");
                }

                var species = roster[index];
                rosterTextBuilder.Append(FormatSpeciesName(species));
                if (run != null)
                {
                    rosterTextBuilder.Append(' ');
                    rosterTextBuilder.Append(population.GetCount(species));
                }

                if (species == preview.PlayerSpecies)
                {
                    rosterTextBuilder.Append(" (YOU)");
                }
            }

            return rosterTextBuilder.ToString();
        }

        static string FormatSpeciesName(SpeciesId species)
        {
            return species.IsValid
                ? species.Value.Replace('-', ' ').ToUpperInvariant()
                : "(UNASSIGNED)";
        }

        void SyncScenarioOptions()
        {
            if (preview == null)
            {
                return;
            }

            var authoredScenarios = preview.ScenarioOptions;
            var names = new string[(authoredScenarios?.Count ?? 0) + 1];
            names[0] = "Legacy Defaults";
            for (var index = 0; index < names.Length - 1; index++)
            {
                var scenario = authoredScenarios[index];
                names[index + 1] = scenario == null ? "(Empty Scenario Slot)" : scenario.name;
            }

            var changed = scenarioOptions.Length != names.Length;
            if (!changed)
            {
                for (var index = 0; index < names.Length; index++)
                {
                    if (!string.Equals(scenarioOptions[index], names[index], StringComparison.Ordinal))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (changed)
            {
                scenarioOptions = names;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScenarioOptions)));
            }
        }

        static string GetStateTitle(SpeciesPreviewState state)
        {
            switch (state)
            {
                case SpeciesPreviewState.Ready:
                    return "EXPEDITION SETUP";
                case SpeciesPreviewState.Running:
                    return "SIMULATION IN PROGRESS";
                case SpeciesPreviewState.Paused:
                    return "SIMULATION PAUSED";
                case SpeciesPreviewState.PhaseDecision:
                    return "PHASE COMPLETE — DECISION REQUIRED";
                case SpeciesPreviewState.JourneyDecision:
                    return "CYCLE COMPLETE — CHOOSE THE NEXT ROUTE";
                case SpeciesPreviewState.JourneyNodeReward:
                    return "JOURNEY ENCOUNTER — CHOOSE A REWARD";
                case SpeciesPreviewState.Rewards:
                    return "CHOOSE YOUR REWARD";
                case SpeciesPreviewState.Results:
                    return "SPECIES UPDATE";
                default:
                    return "CELLULAR SIMULATION";
            }
        }

        static string GetRunStatusText(SimulationRunState run)
        {
            if (run == null)
            {
                return "Ready to configure";
            }

            return run.Status == SimulationRunStatus.AwaitingDecision
                ? "Phase complete — waiting for your decision"
                : run.Status.ToString();
        }

        static string GetRunDetailsText(SimulationRunState run)
        {
            if (run == null)
            {
                return "Configure your species and start a new run.";
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "Seed {0}  |  Tick {1}/{2}  |  {3:0.0}/{4:0.0}s",
                run.Seed,
                run.Tick,
                run.TargetTicks > 0 ? run.TargetTicks.ToString(CultureInfo.InvariantCulture) : "?",
                run.ElapsedSeconds,
                run.DurationSeconds);
        }

        static string GetPhaseDecisionTitleText(SpeciesPreviewState state, SimulationRunState run)
        {
            if (state != SpeciesPreviewState.PhaseDecision || run == null)
            {
                return "PHASE COMPLETE";
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "PHASE {0:00} COMPLETE",
                Mathf.Max(1, (run.PhaseIndex - 1) % SpeciesSimulationPreview.ContinuousExpeditionPhaseCount + 1));
        }

        static string GetExperimentalHerbivoreStatLineSummary(SimulationRunState run, SpeciesId species)
        {
            if (run == null || run.PopulationHistory.Count == 0)
            {
                return string.Empty;
            }

            var statLine = run.Metrics.CreateHerbivoreStatLine(
                species,
                run.PopulationHistory[0].GetCount(species),
                run.PopulationHistory[run.PopulationHistory.Count - 1].GetCount(species),
                run.GetBoundaryPopulationAdded(species), run.GetBoundaryPopulationRemoved(species));
            var summary = new StringBuilder();
            AppendMetric(summary, "SPO", statLine.StartingPopulation);
            AppendMetric(summary, "ADD", statLine.AddedPopulation);
            AppendMetric(summary, "REM", statLine.RemovedPopulation);
            AppendMetric(summary, "HPS", statLine.PredatorActiveHerbivoreSteps);
            AppendMetric(summary, "EHS", statLine.EncounteredHerbivoreSteps);
            AppendMetric(summary, "ECN", statLine.Encounters);
            summary.Append('\n');
            AppendMetric(summary, "PREY", statLine.Preyed);
            AppendMetric(summary, "STRV", statLine.Starved);
            AppendMetric(summary, "MAT", statLine.Mating);
            AppendMetric(summary, "BIR", statLine.Births);
            summary.Append('\n');
            AppendMetric(summary, "CRWD", statLine.Crowding);
            AppendMetric(summary, "FPO", statLine.FinalPopulation);
            AppendMetric(summary, "pAVI", statLine.InversePreyedAverage, statLine.InversePreyedAverageStatus);
            AppendMetric(summary, "eAVI", statLine.InverseEncounterAverage, statLine.InverseEncounterAverageStatus);
            summary.Append('\n');
            AppendMetric(summary, "predAVG", statLine.PredationAverage, statLine.PredationAverageStatus);
            AppendMetric(summary, "sAVI", statLine.InverseStarvedAverage, statLine.InverseStarvedAverageStatus);
            AppendMetric(summary, "cAVI", statLine.InverseCrowdingAverage, statLine.InverseCrowdingAverageStatus);
            AppendMetric(summary, "bAVG", statLine.BirthAverage, statLine.BirthAverageStatus);
            summary.Append('\n');
            AppendMetric(summary, "RFS", statLine.ReplicationFitnessScore, statLine.ReplicationFitnessScoreStatus);
            AppendMetric(summary, "APS", statLine.ActualPreyScore, statLine.ActualPreyScoreStatus);
            summary.Append('\n')
                .Append("Expected FPO: ")
                .Append(statLine.ExpectedFinalPopulation)
                .Append("  |  Reconciled: ")
                .Append(statLine.PopulationReconciled);
            return summary.ToString();
        }

        static string GetExperimentalPredatorStatLineSummary(SimulationRunState run, SpeciesId species)
        {
            if (run == null || run.PopulationHistory.Count == 0)
            {
                return string.Empty;
            }

            var statLine = run.Metrics.CreatePredatorStatLine(
                species,
                run.PopulationHistory[0].GetCount(species),
                run.PopulationHistory[run.PopulationHistory.Count - 1].GetCount(species),
                run.GetBoundaryPopulationAdded(species), run.GetBoundaryPopulationRemoved(species));
            var summary = new StringBuilder();
            AppendMetric(summary, "SPO", statLine.StartingPopulation);
            AppendMetric(summary, "ADD", statLine.AddedPopulation);
            AppendMetric(summary, "REM", statLine.RemovedPopulation);
            AppendMetric(summary, "PPS", statLine.PreyActivePredatorSteps);
            AppendMetric(summary, "EPS", statLine.EncounteredPredatorSteps);
            AppendMetric(summary, "ECN", statLine.Encounters);
            summary.Append('\n');
            AppendMetric(summary, "HAT", statLine.HuntAttempts);
            AppendMetric(summary, "KIL", statLine.PreyKilled);
            AppendMetric(summary, "STRV", statLine.Starved);
            AppendMetric(summary, "MAT", statLine.Mating);
            AppendMetric(summary, "BIR", statLine.Births);
            summary.Append('\n');
            AppendMetric(summary, "CRWD", statLine.Crowding);
            AppendMetric(summary, "FPO", statLine.FinalPopulation);
            AppendMetric(summary, "hAVG", statLine.HuntSuccessAverage, statLine.HuntSuccessAverageStatus);
            AppendMetric(summary, "aAVG", statLine.PreyAccessAverage, statLine.PreyAccessAverageStatus);
            summary.Append('\n');
            AppendMetric(summary, "huntAVG", statLine.HuntingAverage, statLine.HuntingAverageStatus);
            AppendMetric(summary, "sAVI", statLine.InverseStarvedAverage, statLine.InverseStarvedAverageStatus);
            AppendMetric(summary, "cAVI", statLine.InverseCrowdingAverage, statLine.InverseCrowdingAverageStatus);
            AppendMetric(summary, "bAVG", statLine.BirthAverage, statLine.BirthAverageStatus);
            summary.Append('\n');
            AppendMetric(summary, "RFS", statLine.ReplicationFitnessScore, statLine.ReplicationFitnessScoreStatus);
            AppendMetric(summary, "AHS", statLine.ActualHuntScore, statLine.ActualHuntScoreStatus);
            summary.Append('\n')
                .Append("Expected FPO: ")
                .Append(statLine.ExpectedFinalPopulation)
                .Append("  |  Reconciled: ")
                .Append(statLine.PopulationReconciled);
            return summary.ToString();
        }

        static void AppendMetric(StringBuilder summary, string name, int value)
        {
            AppendSeparator(summary);
            summary.Append(name).Append(": ").Append(value);
        }

        static void AppendMetric(
            StringBuilder summary,
            string name,
            float value,
            SpeciesHerbivoreMetricStatus status)
        {
            AppendSeparator(summary);
            summary.Append(name).Append(": ");
            switch (status)
            {
                case SpeciesHerbivoreMetricStatus.NotApplicable:
                    summary.Append("N/A");
                    break;
                case SpeciesHerbivoreMetricStatus.Invalid:
                    summary.Append("INVALID");
                    break;
                default:
                    summary.Append(value.ToString("0.##", CultureInfo.InvariantCulture));
                    break;
            }
        }

        static void AppendSeparator(StringBuilder summary)
        {
            if (summary.Length > 0 && summary[summary.Length - 1] != '\n')
            {
                summary.Append("  |  ");
            }
        }

        void Set<T>(ref T field, T value, string propertyName)
        {
            if (Equals(field, value))
            {
                return;
            }

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
