using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace SaltyGame
{
    public enum SimulationRunStatus
    {
        Ready,
        Running,
        Paused,
        AwaitingDecision,
        Complete,
    }

    public readonly struct SpeciesPopulationSnapshot
    {
        static readonly IReadOnlyDictionary<SpeciesId, int> EmptyCounts =
            new ReadOnlyDictionary<SpeciesId, int>(new Dictionary<SpeciesId, int>());
        readonly IReadOnlyDictionary<SpeciesId, int> counts;

        public SpeciesPopulationSnapshot(
            int tick,
            IReadOnlyDictionary<SpeciesId, int> counts,
            int empty)
        {
            if (counts == null)
            {
                throw new ArgumentNullException(nameof(counts));
            }

            if (empty < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(empty), empty, "Empty cell count cannot be negative.");
            }

            var copiedCounts = new Dictionary<SpeciesId, int>(counts.Count);
            foreach (var entry in counts)
            {
                if (!entry.Key.IsValid)
                {
                    throw new ArgumentException("Population counts cannot use an empty species id.", nameof(counts));
                }

                if (entry.Value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(counts), entry.Value, "Population counts cannot be negative.");
                }

                copiedCounts.Add(entry.Key, entry.Value);
            }

            Tick = tick;
            this.counts = new ReadOnlyDictionary<SpeciesId, int>(copiedCounts);
            Empty = empty;
        }

        [Obsolete("Use the species-id keyed constructor instead.")]
        public SpeciesPopulationSnapshot(int tick, int plants, int herbivores, int carnivores, int empty)
            : this(
                tick,
                new Dictionary<SpeciesId, int>
                {
                    [SpeciesIds.Plant] = plants,
                    [SpeciesIds.Herbivore] = herbivores,
                    [SpeciesIds.Carnivore] = carnivores,
                },
                empty)
        {
        }

        public int Tick { get; }
        public IReadOnlyDictionary<SpeciesId, int> Counts => counts ?? EmptyCounts;
        public int Plants => GetCount(SpeciesIds.Plant);
        public int Herbivores => GetCount(SpeciesIds.Herbivore);
        public int Carnivores => GetCount(SpeciesIds.Carnivore);
        public int Empty { get; }

        public int GetCount(SpeciesId species)
        {
            return counts != null && counts.TryGetValue(species, out var count) ? count : 0;
        }

        public static SpeciesPopulationSnapshot Create(Grid<SpeciesCell> cells, int tick)
            => Create(cells, tick, hiddenRabbits: 0);

        internal static SpeciesPopulationSnapshot Create(Grid<SpeciesCell> cells, int tick, int hiddenRabbits)
        {
            if (cells == null)
            {
                throw new ArgumentNullException(nameof(cells));
            }

            var counts = new Dictionary<SpeciesId, int>();
            var empty = 0;
            for (var y = 0; y < cells.Height; y++)
            {
                for (var x = 0; x < cells.Width; x++)
                {
                    if (!cells.IsPlayableCell(x, y)) continue;
                    var cell = cells.GetCell(x, y);
                    var hasPopulation = false;
                    if (cell.IsCreature)
                    {
                        AddCount(counts, cell.SpeciesId);
                        hasPopulation = true;
                    }

                    if (cell.IsPlantResource)
                    {
                        var resourceSpecies = cell.ResourceSpeciesId.IsValid
                            ? cell.ResourceSpeciesId
                            : cell.SpeciesId.IsValid ? cell.SpeciesId : SpeciesIds.Plant;
                        AddCount(counts, resourceSpecies);
                        hasPopulation = true;
                    }

                    if (cell.IsMeatResource)
                    {
                        hasPopulation = true;
                    }

                    if (!hasPopulation)
                    {
                        empty++;
                    }
                }
            }

            if (hiddenRabbits > 0)
            {
                counts.TryGetValue(RabbitBurrows.Rabbit, out var visibleRabbits);
                counts[RabbitBurrows.Rabbit] = visibleRabbits + hiddenRabbits;
            }
            return new SpeciesPopulationSnapshot(tick, counts, empty);
        }

        static void AddCount(Dictionary<SpeciesId, int> counts, SpeciesId species)
        {
            counts.TryGetValue(species, out var count);
            counts[species] = count + 1;
        }
    }

    public sealed class SimulationRunState
    {
        Grid<SpeciesCell> initialCells;
        readonly List<SpeciesPopulationSnapshot> populationHistory;
        readonly List<SpeciesUpgradeSnapshot> upgradeLoadout;
        readonly List<SimulationUpgradeAcquisition> upgradeAcquisitionTimeline;
        readonly List<SimulationPhaseResult> phaseResults;
        readonly Dictionary<SpeciesId, int> boundaryPopulationAdded = new Dictionary<SpeciesId, int>();
        readonly List<PopulationIntervention> populationInterventions = new List<PopulationIntervention>();
        readonly Dictionary<SpeciesId, int> boundaryPopulationRemoved = new Dictionary<SpeciesId, int>();
        readonly SpeciesSimulationMetrics metrics;
        SpeciesSimulationMetricsSnapshot phaseMetricsStart;
        SpeciesPopulationSnapshot phasePopulationStart;
        bool phaseOpen;
        int phaseLengthTicks;
        int nextBoundaryTick;
        PlayedSpeciesLineage playedSpeciesLineage;
        RabbitBurrows rabbitBurrows;
        SecondWind secondWind;
        LitterTrinket litterTrinket;
        internal CreatureProgression CreatureProgression { get; private set; }

        public SimulationRunState(
            Grid<SpeciesCell> cells,
            SpeciesId playerSpecies,
            int seed,
            float durationSeconds,
            int targetTicks = 0,
            GenomeSimulationSnapshot activeGenomeSnapshot = null,
            bool enableCreatureProgression = false,
            bool enableSurvivalNeeds = false,
            bool enableRabbitSocialInteractions = false,
            bool extraStartingFox = false)
        {
            if (cells == null)
            {
                throw new ArgumentNullException(nameof(cells));
            }

            if (durationSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(durationSeconds), durationSeconds, "Run duration must be greater than zero.");
            }

            if (targetTicks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetTicks), targetTicks, "Target ticks cannot be negative.");
            }

            initialCells = cells.Copy();
            Cells = cells;
            PlayerSpeciesId = playerSpecies;
            if (enableCreatureProgression || enableSurvivalNeeds || enableRabbitSocialInteractions)
                CreatureProgression = new CreatureProgression(playerSpecies, enableSurvivalNeeds, enableRabbitSocialInteractions);
            Seed = seed;
            ExtraStartingFox = extraStartingFox;
            DurationSeconds = durationSeconds;
            TargetTicks = targetTicks;
            ActiveGenomeSnapshot = activeGenomeSnapshot ?? GenomeSimulationSnapshot.Empty;
            PopulationPoolCapacity = ActiveGenomeSnapshot.GetPopulationPoolCapacity(playerSpecies);
            Status = SimulationRunStatus.Ready;
            PhaseIndex = 1;
            populationHistory = new List<SpeciesPopulationSnapshot>
            {
                SpeciesPopulationSnapshot.Create(cells, tick: 0),
            };
            PopulationHistory = populationHistory;
            upgradeLoadout = new List<SpeciesUpgradeSnapshot>();
            UpgradeLoadout = upgradeLoadout.AsReadOnly();
            upgradeAcquisitionTimeline = new List<SimulationUpgradeAcquisition>();
            UpgradeAcquisitionTimeline = upgradeAcquisitionTimeline.AsReadOnly();
            phaseResults = new List<SimulationPhaseResult>();
            PhaseResults = phaseResults.AsReadOnly();
            metrics = new SpeciesSimulationMetrics();
            Metrics = metrics;
            phasePopulationStart = populationHistory[0];
            phaseMetricsStart = metrics.CreateSnapshot();
        }

        public Grid<SpeciesCell> Cells { get; private set; }
        public SpeciesId PlayerSpeciesId { get; }

        [Obsolete("Use PlayerSpeciesId instead.")]
        public SpeciesArchetype PlayerSpecies => SpeciesId.ToLegacyArchetype(PlayerSpeciesId);
        public int Seed { get; }
        public bool ExtraStartingFox { get; }
        public GenomeSimulationSnapshot ActiveGenomeSnapshot { get; }
        public int PopulationPoolCapacity { get; }
        public int PopulationPoolSpace => Math.Max(0, PopulationPoolCapacity
            - populationHistory[populationHistory.Count - 1].GetCount(PlayerSpeciesId));
        public string RulesetFingerprint { get; private set; }
        public float DurationSeconds { get; }
        public int TargetTicks { get; private set; }
        public bool SupportsContinuation => phaseLengthTicks > 0;
        public int PhaseLengthTicks => phaseLengthTicks;
        public int PhaseIndex { get; private set; }
        public int PhaseStartTick { get; private set; }
        public int PhaseEndTick { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public int Tick { get; private set; }
        public SimulationRunStatus Status { get; private set; }
        public IReadOnlyList<SpeciesPopulationSnapshot> PopulationHistory { get; }

        public bool IsRabbitDescendant(long rabbitId, long ancestorId) =>
            PlayerSpeciesId == RabbitBurrows.Rabbit && IsPlayedSpeciesDescendant(rabbitId, ancestorId);

        public bool IsPlayedSpeciesDescendant(long creatureId, long ancestorId) =>
            playedSpeciesLineage?.IsDescendant(creatureId, ancestorId) ?? false;

        public bool TryGetCreatureExperience(SpeciesId species, long creatureId, out CreatureExperience experience)
        {
            experience = default;
            if (CreatureProgression == null || species != PlayerSpeciesId || creatureId <= 0) return false;
            experience = CreatureProgression.Get(creatureId);
            return true;
        }

        public IReadOnlyList<CreatureRelationship> GetCreatureRelationships(SpeciesId species, long creatureId) =>
            CreatureProgression != null && species == PlayerSpeciesId && playedSpeciesLineage != null
                ? playedSpeciesLineage.GetRelationships(creatureId) : Array.Empty<CreatureRelationship>();

        public bool TryGetCreatureHunt(long creatureId, out CreatureHuntTiming hunt)
        {
            hunt = default;
            return CreatureProgression != null && CreatureProgression.TryGetHunt(creatureId, out hunt);
        }

        public const int CreatureMatingDurationTicks = SaltyGame.CreatureProgression.MatingDurationTicks;
        public const int RabbitCourtshipDurationTicks = SaltyGame.CreatureProgression.RabbitCourtshipDurationTicks;

        public bool TryGetRabbitBond(long creatureId, out RabbitBondStatus bond)
        {
            bond = default;
            return CreatureProgression != null && CreatureProgression.TryGetRabbitBond(creatureId, out bond);
        }

        public bool TryGetCreatureNeeds(long creatureId, out CreatureNeedsStatus status)
        {
            status = CreatureProgression?.Needs?.Get(creatureId) ?? default;
            return CreatureProgression?.Needs != null && creatureId > 0;
        }

        public bool HasHabitatCoverAt(int x, int y)
        {
            if (CreatureProgression?.Needs is not { } needs) return false;
            needs.PrepareMap(Cells, PlantedShrubs);
            return needs.IsCovered(x, y);
        }

        public TerrainUpgrade PendingTerrainUpgrade { get; private set; }
        public TerrainUpgradePlacement PlantedShrubs { get; private set; }

        internal bool CanQueueTerrainUpgrade(TerrainUpgrade upgrade) =>
            upgrade != null && Status == SimulationRunStatus.AwaitingDecision && PendingTerrainUpgrade == null
            && PlantedShrubs == null && CreatureProgression?.Needs != null;

        internal bool TryQueueTerrainUpgrade(TerrainUpgrade upgrade)
        {
            if (!CanQueueTerrainUpgrade(upgrade)) return false;
            PendingTerrainUpgrade = upgrade;
            return true;
        }

        public bool TryGetCreatureMating(long creatureId, out int elapsedTicks)
        {
            elapsedTicks = 0;
            return CreatureProgression != null && CreatureProgression.TryGetMatingElapsedTicks(creatureId, out elapsedTicks);
        }

        public CreatureBoardCue GetCreatureBoardCues(long creatureId) =>
            CreatureProgression?.GetRecentCues(creatureId, Tick) ?? CreatureBoardCue.None;

        public IEnumerable<(long EntityId, CreatureBoardCue Cue, int Tick)> GetCreatureCueEventsAfter(int tick) =>
            CreatureProgression?.CueEventsAfter(tick)
            ?? Array.Empty<(long EntityId, CreatureBoardCue Cue, int Tick)>();

        internal PlayedSpeciesLineage GetPlayedSpeciesLineage() => SupportsContinuation || CreatureProgression?.UsesRabbitSocialInteractions == true
            ? (playedSpeciesLineage ??= new PlayedSpeciesLineage(PlayerSpeciesId)) : null;

        public int HiddenRabbitCount => rabbitBurrows?.HiddenCount ?? 0;

        public IReadOnlyList<SecondWindRefund> SecondWindRefunds => secondWind?.Refunds ?? Array.Empty<SecondWindRefund>();
        public IReadOnlyList<LitterTrinketPayout> LitterTrinketPayouts =>
            litterTrinket?.Payouts ?? Array.Empty<LitterTrinketPayout>();

        public bool TryEquipSecondWind(int energyRefund)
        {
            if (secondWind != null || litterTrinket != null || PlayerSpeciesId != RabbitBurrows.Rabbit || CreatureProgression == null
                || !SupportsContinuation || energyRefund <= 0 || Status == SimulationRunStatus.Complete)
                return false;
            secondWind = new SecondWind(energyRefund);
            return true;
        }

        public bool TryEquipLitterTrinket(JourneyTrinket trinket)
        {
            if (litterTrinket != null || secondWind != null || PlayerSpeciesId != RabbitBurrows.Rabbit
                || !SupportsContinuation || Status == SimulationRunStatus.Complete
                || trinket == null || trinket.Effect != JourneyTrinketEffect.FieldDataOnFirstLitter
                || trinket.RewardFieldData <= 0)
                return false;
            litterTrinket = new LitterTrinket(trinket);
            return true;
        }

        internal void ApplyLitterTrinket(Action<int> creditFieldData)
        {
            if (litterTrinket != null && metrics.FirstRabbitBirthThisTick is { } birth)
                litterTrinket.PayFirstLitter(PhaseIndex, birth, creditFieldData);
        }

        internal SecondWind PrepareSecondWind(IReadOnlyDictionary<SpeciesId, SpeciesRules> rules)
        {
            if (secondWind == null || !rules.TryGetValue(PlayerSpeciesId, out var playerRules))
                return null;
            secondWind.BeginTick(PhaseIndex, Tick + 1, playerRules.MaximumEnergy);
            return secondWind;
        }

        internal void ApplySecondWind(SecondWind effect, Grid<SpeciesCell> next) => effect?.Apply(next, rabbitBurrows);

        internal void ObserveRabbitInteractions(Grid<SpeciesCell> next) =>
            CreatureProgression?.ObserveRabbitInteractions(next, rabbitBurrows);

        public int[] CopyRabbitBurrowCellIndices(bool occupiedOnly = false) =>
            rabbitBurrows?.CopyCellIndices(Cells.Width, occupiedOnly) ?? Array.Empty<int>();

        internal bool HasStarterBurrowing => PlayerSpeciesId == RabbitBurrows.Rabbit
            && ActiveGenomeSnapshot.TryGetSpeciesGenome(RabbitBurrows.Rabbit, out var genome)
            && genome.HasActiveNode(FieldDataPermanentProgressionDefinition.BornBurrowerNodeId);

        public string GetRabbitBurrowStateFingerprint() => rabbitBurrows == null
            ? null : RabbitBurrows.Fingerprint(Cells, playedSpeciesLineage, rabbitBurrows);

        public string GetRabbitJourneyStateFingerprint() => PlayerSpeciesId == RabbitBurrows.Rabbit
            ? GetPlayedSpeciesJourneyStateFingerprint() : null;

        public string GetPlayedSpeciesJourneyStateFingerprint() =>
            rabbitBurrows != null || playedSpeciesLineage?.ParentRecords.Count > 0 || CreatureProgression != null
                ? RabbitBurrows.Fingerprint(Cells, playedSpeciesLineage, rabbitBurrows, CreatureProgression, secondWind,
                    PendingTerrainUpgrade, PlantedShrubs) : null;

        internal SpeciesPopulationSnapshot CapturePopulation() => SpeciesPopulationSnapshot.Create(Cells, Tick, HiddenRabbitCount);

        internal Grid<SpeciesCell> PrepareRabbitBurrows(IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            PlayedSpeciesLineage lineage, SecondWind effect)
        {
            if (lineage == null || PlayerSpeciesId != RabbitBurrows.Rabbit) return Cells;
            var canDig = HasStarterBurrowing;
            var shared = false;
            var expansionRank = 0;
            foreach (var upgrade in UpgradeLoadout)
            {
                if (upgrade.TargetSpecies != RabbitBurrows.Rabbit) continue;
                switch (upgrade.Id)
                {
                    case SpeciesUpgradeCatalog.BurrowingId: canDig = true; break;
                    case SpeciesUpgradeCatalog.SharedBurrowsId: shared = true; break;
                    case SpeciesUpgradeCatalog.ExpandedBurrowsId: expansionRank++; break;
                }
            }
            if (canDig) rabbitBurrows ??= new RabbitBurrows();
            return rabbitBurrows?.PrepareStep(Cells, rules, lineage, Tick + 1, canDig, shared,
                3 + Math.Min(expansionRank, SpeciesUpgradeCatalog.ExpandedBurrowsMaxLevel),
                recordRelationships: CreatureProgression != null, CreatureProgression, effect) ?? Cells;
        }
        public IReadOnlyList<SpeciesUpgradeSnapshot> UpgradeLoadout { get; }
        public IReadOnlyList<SimulationUpgradeAcquisition> UpgradeAcquisitionTimeline { get; }
        public IReadOnlyList<SimulationPhaseResult> PhaseResults { get; }
        public SpeciesSimulationMetrics Metrics { get; }

        public IReadOnlyList<PopulationIntervention> PopulationInterventions => populationInterventions.AsReadOnly();

        public int GetBoundaryPopulationRemoved(SpeciesId species)
        {
            var removed = boundaryPopulationRemoved.TryGetValue(species, out var recorded)
                ? recorded
                : 0;
            foreach (var action in populationInterventions)
                if (action.Species == species && action.Amount < 0) removed -= action.Amount;
            return removed;
        }

        internal void InstallPopulationIntervention(Grid<SpeciesCell> next, PopulationIntervention action)
        {
            if (Status != SimulationRunStatus.AwaitingDecision)
                throw new InvalidOperationException("Population interventions need a decision boundary.");
            Cells = next;
            CreatureProgression?.ReleaseMissingRabbitPartners(Cells, rabbitBurrows);
            populationHistory[populationHistory.Count - 1] = CapturePopulation();
            populationInterventions.Add(action);
            if (action.Amount > 0)
            {
                boundaryPopulationAdded.TryGetValue(action.Species, out var added);
                boundaryPopulationAdded[action.Species] = added + action.Amount;
            }
        }

        public int GetBoundaryPopulationAdded(SpeciesId species)
        {
            return boundaryPopulationAdded.TryGetValue(species, out var count) ? count : 0;
        }

        internal Grid<SpeciesCell> CopyInitialCells()
        {
            return initialCells.Copy();
        }

        internal bool InstallBoundaryPopulation(
            Grid<SpeciesCell> nextCells,
            Grid<SpeciesCell> nextInitialCells,
            SpeciesId species,
            int amount)
        {
            if (Status != SimulationRunStatus.AwaitingDecision)
            {
                return false;
            }

            if (nextCells == null)
            {
                throw new ArgumentNullException(nameof(nextCells));
            }

            if (nextInitialCells == null)
            {
                throw new ArgumentNullException(nameof(nextInitialCells));
            }

            if (nextCells.Width != Cells.Width
                || nextCells.Height != Cells.Height
                || nextInitialCells.Width != initialCells.Width
                || nextInitialCells.Height != initialCells.Height)
            {
                throw new ArgumentException("Boundary population grids must match the run dimensions.");
            }

            Cells = nextCells.Copy();
            initialCells = nextInitialCells.Copy();
            populationHistory[populationHistory.Count - 1] = CapturePopulation();
            boundaryPopulationAdded.TryGetValue(species, out var added);
            boundaryPopulationAdded[species] = added + amount;
            return true;
        }

        internal bool InstallBoundaryHealthBonus(SpeciesId species, int amount)
        {
            if (Status != SimulationRunStatus.AwaitingDecision || !species.IsValid || amount <= 0)
            {
                return false;
            }

            Cells = AddHealth(Cells, species, amount);
            initialCells = AddHealth(initialCells, species, amount);
            populationHistory[populationHistory.Count - 1] = CapturePopulation();
            return true;
        }

        static Grid<SpeciesCell> AddHealth(Grid<SpeciesCell> cells, SpeciesId species, int amount)
        {
            var next = cells.Copy();
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (cell.IsCreature && cell.SpeciesId == species)
                    {
                        next.SetCell(x, y, cell.WithEntity(
                            species,
                            checked(cell.Health + amount),
                            cell.Energy,
                            cell.Age,
                            cell.FoodEaten,
                            cell.FoodReserve,
                            cell.IsAlpha));
                    }
                }
            }

            return next;
        }

        internal bool InstallFieldDataBoundaryCells(
            Grid<SpeciesCell> expectedCells,
            Grid<SpeciesCell> nextCells,
            SpeciesId species,
            int populationDelta)
        {
            if (Status != SimulationRunStatus.AwaitingDecision
                || !ReferenceEquals(Cells, expectedCells)
                || nextCells == null
                || nextCells.Width != Cells.Width
                || nextCells.Height != Cells.Height
                || populationHistory.Count == 0
                || populationHistory[populationHistory.Count - 1].Tick != Tick)
            {
                return false;
            }

            Cells = nextCells.Copy();
            CreatureProgression?.ReleaseMissingRabbitPartners(Cells, rabbitBurrows);
            populationHistory[populationHistory.Count - 1] = CapturePopulation();
            // Player controls are external population changes, never natural births or deaths.
            var changes = populationDelta > 0 ? boundaryPopulationAdded : boundaryPopulationRemoved;
            changes.TryGetValue(species, out var count);
            changes[species] = count + Math.Abs(populationDelta);
            return true;
        }

        internal void InstallNextSimulationGrid(Grid<SpeciesCell> nextCells, int nodeNumber, int nodeSeed)
        {
            if (Status != SimulationRunStatus.AwaitingDecision || nextCells == null
                || nextCells.Width != Cells.Width || nextCells.Height != Cells.Height)
                throw new InvalidOperationException("A new simulation grid requires a matching node boundary.");
            var before = CapturePopulation();
            var after = SpeciesPopulationSnapshot.Create(nextCells, Tick);
            if (after.GetCount(PlayerSpeciesId) != before.GetCount(PlayerSpeciesId))
                throw new InvalidOperationException("The played species population must carry into the next node.");

            PlaceSurvivingCreatures(nextCells);
            Cells = nextCells;
            rabbitBurrows = null;
            PlantedShrubs = PendingTerrainUpgrade?.Plan(Cells, Tick);
            PendingTerrainUpgrade = null;
            CreatureProgression?.Needs?.InvalidateMap();
            CreatureProgression?.ClearBoardEvents();
            CreatureProgression?.ReleaseMissingRabbitPartners(Cells, rabbitBurrows);
            var species = new HashSet<SpeciesId>(before.Counts.Keys);
            species.UnionWith(after.Counts.Keys);
            var orderedSpecies = new List<SpeciesId>(species);
            orderedSpecies.Sort((left, right) => string.CompareOrdinal(left.Value, right.Value));
            foreach (var id in orderedSpecies)
            {
                var change = after.GetCount(id) - before.GetCount(id);
                populationInterventions.Add(new PopulationIntervention(id, change,
                    "node-reset-" + nodeNumber, Tick, PhaseIndex, nodeSeed));
                if (change > 0)
                {
                    boundaryPopulationAdded.TryGetValue(id, out var added);
                    boundaryPopulationAdded[id] = added + change;
                }
            }
            // The closed phase keeps its pre-reset snapshot; the next phase starts from this fresh grid.
            populationHistory[populationHistory.Count - 1] = after;
        }

        void PlaceSurvivingCreatures(Grid<SpeciesCell> nextCells)
        {
            var survivors = new List<SpeciesCell>();
            foreach (var position in Cells.Topology.PlayableCoordinates)
            {
                var cell = Cells.GetCell(position.x, position.y);
                if (cell.IsCreature && cell.SpeciesId == PlayerSpeciesId) survivors.Add(cell);
            }
            rabbitBurrows?.AddHiddenOccupantsTo(survivors);

            // Reuse the seeded starting positions. Tracking and scent coordinates belong to the old board.
            var index = 0;
            foreach (var position in nextCells.Topology.PlayableCoordinates)
            {
                var tile = nextCells.GetCell(position.x, position.y);
                if (!tile.IsCreature || tile.SpeciesId != PlayerSpeciesId) continue;
                var survivor = survivors[index++];
                if (survivor.TrackingTargetEntityId != 0) survivor = survivor.WithTrackingTarget(0, 0, 0, 0);
                if (survivor.ScentMemory.IsActive) survivor = survivor.WithScentMemory(default);
                nextCells.SetCell(position.x, position.y, survivor.PlaceCreatureOn(tile));
            }
        }

        internal void SetUpgradeLoadout(
            IEnumerable<SpeciesUpgradeSnapshot> upgrades,
            bool coupledResponsesEnabled = false)
        {
            var incoming = new List<SpeciesUpgradeSnapshot>();
            if (upgrades != null)
            {
                foreach (var upgrade in upgrades)
                {
                    if (upgrade == null)
                    {
                        throw new ArgumentException("Upgrade loadout cannot contain null entries.", nameof(upgrades));
                    }

                    incoming.Add(upgrade);
                }
            }

            upgradeLoadout.Clear();
            for (var loadoutIndex = 0; loadoutIndex < incoming.Count; loadoutIndex++)
            {
                var upgrade = incoming[loadoutIndex];
                var alreadyRecorded = false;
                for (var index = 0; index < upgradeAcquisitionTimeline.Count; index++)
                {
                    if (upgradeAcquisitionTimeline[index].Order == loadoutIndex
                        && upgradeAcquisitionTimeline[index].Snapshot.Fingerprint == upgrade.Fingerprint)
                    {
                        alreadyRecorded = true;
                        break;
                    }
                }

                upgradeLoadout.Add(upgrade);
                if (!alreadyRecorded)
                {
                    var source = SimulationUpgradeAcquisition.PlayerChoiceSource;
                    var triggeringUpgradeId = upgrade.Id;
                    if (coupledResponsesEnabled
                        && loadoutIndex > 0
                        && SpeciesUpgradeCatalog.TryGetCoupledResponse(
                            incoming[loadoutIndex - 1].TargetSpecies,
                            incoming[loadoutIndex - 1].Id,
                            out var responseSpecies,
                            out var responseUpgradeId)
                        && responseSpecies == upgrade.TargetSpecies
                        && responseUpgradeId == upgrade.Id)
                    {
                        source = SimulationUpgradeAcquisition.CoupledResponseSource;
                        triggeringUpgradeId = incoming[loadoutIndex - 1].Id;
                    }

                    upgradeAcquisitionTimeline.Add(new SimulationUpgradeAcquisition(
                        upgrade,
                        Tick,
                        PhaseIndex,
                        upgradeLoadout.Count - 1,
                        source,
                        triggeringUpgradeId));
                }
            }
        }

        internal void SetRulesetFingerprint(string fingerprint)
        {
            if (string.IsNullOrWhiteSpace(fingerprint))
            {
                throw new ArgumentException("Ruleset fingerprint cannot be empty.", nameof(fingerprint));
            }

            RulesetFingerprint = fingerprint;
        }

        internal void SetTargetTicks(int targetTicks)
        {
            if (targetTicks <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetTicks), targetTicks, "Target ticks must be greater than zero.");
            }

            if (TargetTicks > 0 && TargetTicks != targetTicks)
            {
                throw new InvalidOperationException("The run tick target cannot change after the run is configured.");
            }

            TargetTicks = targetTicks;
        }

        public void ConfigureContinuousPhases(int phaseLengthTicks)
        {
            if (Status != SimulationRunStatus.Ready)
            {
                throw new InvalidOperationException("Continuous phases must be configured before the run starts.");
            }

            if (phaseLengthTicks <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(phaseLengthTicks),
                    phaseLengthTicks,
                    "Phase length must be greater than zero.");
            }

            this.phaseLengthTicks = phaseLengthTicks;
            nextBoundaryTick = phaseLengthTicks;
            PhaseIndex = 1;
            PhaseStartTick = 0;
            PhaseEndTick = 0;
            phasePopulationStart = populationHistory[populationHistory.Count - 1];
            phaseMetricsStart = metrics.CreateSnapshot();
            phaseOpen = true;
        }

        public void Start()
        {
            if (Status != SimulationRunStatus.Ready)
            {
                throw new InvalidOperationException("Only a ready run can be started.");
            }

            Status = SimulationRunStatus.Running;
            if (SupportsContinuation && !phaseOpen)
            {
                phasePopulationStart = populationHistory[populationHistory.Count - 1];
                phaseMetricsStart = metrics.CreateSnapshot();
                phaseOpen = true;
            }
        }

        public void Pause()
        {
            if (Status != SimulationRunStatus.Running)
            {
                throw new InvalidOperationException("Only a running simulation can be paused.");
            }

            Status = SimulationRunStatus.Paused;
        }

        public void Resume()
        {
            if (Status != SimulationRunStatus.Paused)
            {
                throw new InvalidOperationException("Only a paused simulation can be resumed.");
            }

            Status = SimulationRunStatus.Running;
        }

        public void Restart()
        {
            if (Status != SimulationRunStatus.Running
                && Status != SimulationRunStatus.Paused
                && Status != SimulationRunStatus.AwaitingDecision)
            {
                throw new InvalidOperationException("Only a running, paused, or decision-boundary simulation can be restarted.");
            }

            foreach (var action in populationInterventions)
                if (action.Amount > 0) boundaryPopulationAdded[action.Species] -= action.Amount;
            populationInterventions.Clear();
            Cells = initialCells.Copy();
            playedSpeciesLineage = null;
            rabbitBurrows = null;
            PendingTerrainUpgrade = null;
            PlantedShrubs = null;
            secondWind?.Restart();
            litterTrinket?.Restart();
            if (CreatureProgression != null)
                CreatureProgression = new CreatureProgression(PlayerSpeciesId, CreatureProgression.Needs != null,
                    CreatureProgression.UsesRabbitSocialInteractions);
            ElapsedSeconds = 0f;
            Tick = 0;
            PhaseIndex = 1;
            PhaseStartTick = 0;
            PhaseEndTick = 0;
            nextBoundaryTick = phaseLengthTicks;
            Status = SimulationRunStatus.Ready;
            populationHistory.Clear();
            populationHistory.Add(SpeciesPopulationSnapshot.Create(Cells, tick: 0));
            metrics.Clear();
            phaseResults.Clear();
            upgradeAcquisitionTimeline.Clear();
            phasePopulationStart = populationHistory[0];
            phaseMetricsStart = metrics.CreateSnapshot();
            phaseOpen = SupportsContinuation;
            for (var index = 0; index < upgradeLoadout.Count; index++)
            {
                upgradeAcquisitionTimeline.Add(new SimulationUpgradeAcquisition(
                    upgradeLoadout[index],
                    0,
                    PhaseIndex,
                    index));
            }
        }

        public bool ContinueWithoutUpgrade()
        {
            if (!SupportsContinuation || Status != SimulationRunStatus.AwaitingDecision)
            {
                return false;
            }

            PhaseIndex++;
            PhaseStartTick = Tick;
            PhaseEndTick = 0;
            nextBoundaryTick += phaseLengthTicks;
            phasePopulationStart = populationHistory[populationHistory.Count - 1];
            phaseMetricsStart = metrics.CreateSnapshot();
            phaseOpen = true;
            Status = SimulationRunStatus.Running;
            return true;
        }

        public bool End()
        {
            if (Status != SimulationRunStatus.Running
                && Status != SimulationRunStatus.Paused
                && Status != SimulationRunStatus.AwaitingDecision)
            {
                return false;
            }

            if (SupportsContinuation && phaseOpen)
            {
                ClosePhase(Tick);
            }

            Status = SimulationRunStatus.Complete;
            return true;
        }

        public void Advance(Grid<SpeciesCell> nextCells, float stepSeconds)
        {
            if (Status != SimulationRunStatus.Running)
            {
                throw new InvalidOperationException("Only a running simulation can advance.");
            }

            if (nextCells == null)
            {
                throw new ArgumentNullException(nameof(nextCells));
            }

            if (stepSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(stepSeconds), stepSeconds, "Simulation step must be greater than zero.");
            }

            if (nextCells.Width != Cells.Width || nextCells.Height != Cells.Height)
            {
                throw new ArgumentException("The next grid must match the current grid dimensions.", nameof(nextCells));
            }

            Cells = nextCells;
            CreatureProgression?.ReleaseMissingRabbitPartners(Cells, rabbitBurrows);
            ElapsedSeconds = SupportsContinuation
                ? ElapsedSeconds + stepSeconds
                : Math.Min(DurationSeconds, ElapsedSeconds + stepSeconds);
            Tick++;
            populationHistory.Add(CapturePopulation());

            if ((TargetTicks > 0 && Tick >= TargetTicks)
                || (TargetTicks == 0 && ElapsedSeconds >= DurationSeconds))
            {
                if (SupportsContinuation && phaseOpen)
                {
                    ClosePhase(Tick);
                }

                Status = SimulationRunStatus.Complete;
            }
            else if (SupportsContinuation && Tick >= nextBoundaryTick)
            {
                PhaseEndTick = Tick;
                ClosePhase(Tick);
                Status = SimulationRunStatus.AwaitingDecision;
            }
        }

        public SimulationRunCheckpoint CreateCheckpoint()
        {
            return CreateCheckpoint(null);
        }

        internal SimulationRunCheckpoint CreateCheckpoint(Grid<SpeciesCell> previousCells)
        {
            if (!SupportsContinuation || Status != SimulationRunStatus.AwaitingDecision)
            {
                throw new InvalidOperationException("Checkpoints can only be captured at a continuous phase decision boundary.");
            }

            return new SimulationRunCheckpoint(
                Cells,
                PlayerSpeciesId,
                Seed,
                DurationSeconds,
                TargetTicks,
                RulesetFingerprint,
                PhaseLengthTicks,
                PhaseIndex,
                PhaseStartTick,
                PhaseEndTick,
                ElapsedSeconds,
                Tick,
                ActiveGenomeSnapshot,
                UpgradeLoadout,
                PopulationHistory,
                UpgradeAcquisitionTimeline,
                PhaseResults,
                boundaryPopulationAdded,
                populationInterventions,
                previousCells,
                playedSpeciesLineage,
                rabbitBurrows,
                CreatureProgression,
                secondWind,
                litterTrinket,
                PendingTerrainUpgrade,
                PlantedShrubs,
                ExtraStartingFox);
        }

        void ClosePhase(int endTickInclusive)
        {
            if (!SupportsContinuation || !phaseOpen)
            {
                return;
            }

            var closingPopulation = populationHistory[populationHistory.Count - 1];
            phaseResults.Add(new SimulationPhaseResult(
                PhaseIndex,
                phasePopulationStart.Tick,
                endTickInclusive,
                phasePopulationStart,
                closingPopulation,
                UpgradeLoadout,
                RulesetFingerprint,
                metrics.CreateWindow(phaseMetricsStart, phasePopulationStart.Tick, endTickInclusive)));
            phaseOpen = false;
        }

        internal static SimulationRunState Restore(SimulationRunCheckpoint checkpoint)
        {
            if (checkpoint == null)
            {
                throw new ArgumentNullException(nameof(checkpoint));
            }

            var run = new SimulationRunState(
                checkpoint.CopyCells(),
                checkpoint.PlayerSpeciesId,
                checkpoint.Seed,
                checkpoint.DurationSeconds,
                checkpoint.TargetTicks,
                checkpoint.ActiveGenomeSnapshot,
                extraStartingFox: checkpoint.ExtraStartingFox);
            if (!string.IsNullOrWhiteSpace(checkpoint.RulesetFingerprint))
            {
                run.SetRulesetFingerprint(checkpoint.RulesetFingerprint);
            }

            if (checkpoint.PhaseLengthTicks > 0)
            {
                run.ConfigureContinuousPhases(checkpoint.PhaseLengthTicks);
            }

            run.Cells = checkpoint.CopyCells();
            run.playedSpeciesLineage = checkpoint.CopyPlayedSpeciesLineage();
            run.rabbitBurrows = checkpoint.CopyRabbitBurrows();
            run.secondWind = checkpoint.CopySecondWind();
            run.litterTrinket = checkpoint.CopyLitterTrinket();
            run.PendingTerrainUpgrade = checkpoint.PendingTerrainUpgrade;
            run.PlantedShrubs = checkpoint.PlantedShrubs;
            run.CreatureProgression = checkpoint.CopyCreatureProgression();
            run.CreatureProgression?.SetLineage(run.playedSpeciesLineage);
            run.ElapsedSeconds = checkpoint.ElapsedSeconds;
            run.Tick = checkpoint.Tick;
            run.PhaseIndex = checkpoint.PhaseIndex;
            run.PhaseStartTick = checkpoint.PhaseStartTick;
            run.PhaseEndTick = checkpoint.PhaseEndTick;
            // Continuing from this decision advances the threshold to the following phase.
            run.nextBoundaryTick = checkpoint.PhaseEndTick;
            run.Status = SimulationRunStatus.AwaitingDecision;
            run.populationHistory.Clear();
            run.populationHistory.AddRange(checkpoint.PopulationHistory);
            run.SetUpgradeLoadout(checkpoint.UpgradeLoadout);
            run.upgradeAcquisitionTimeline.Clear();
            run.upgradeAcquisitionTimeline.AddRange(checkpoint.UpgradeAcquisitionTimeline);
            run.phaseResults.Clear();
            run.phaseResults.AddRange(checkpoint.PhaseResults);
            foreach (var entry in checkpoint.BoundaryPopulationAdded)
            {
                run.boundaryPopulationAdded.Add(entry.Key, entry.Value);
            }
            run.populationInterventions.AddRange(checkpoint.PopulationInterventions);
            run.phasePopulationStart = run.populationHistory[run.populationHistory.Count - 1];
            run.phaseMetricsStart = run.metrics.CreateSnapshot();
            run.phaseOpen = false;
            return run;
        }
    }

    public readonly struct SimulationUpgradeAcquisition
    {
        public const string PlayerChoiceSource = "player-choice";
        public const string CoupledResponseSource = "coupled-response";

        internal SimulationUpgradeAcquisition(
            SpeciesUpgradeSnapshot snapshot,
            int effectiveTick,
            int phaseIndex,
            int order,
            string source = PlayerChoiceSource,
            string triggeringUpgradeId = null)
        {
            Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            EffectiveTick = effectiveTick;
            PhaseIndex = phaseIndex;
            Order = order;
            Source = string.IsNullOrWhiteSpace(source) ? PlayerChoiceSource : source;
            TriggeringUpgradeId = string.IsNullOrWhiteSpace(triggeringUpgradeId)
                ? snapshot.Id
                : triggeringUpgradeId;
        }

        public SpeciesUpgradeSnapshot Snapshot { get; }
        public int EffectiveTick { get; }
        public int PhaseIndex { get; }
        public int Order { get; }
        public string Source { get; }
        public string TriggeringUpgradeId { get; }
    }

    public sealed class SimulationPhaseResult
    {
        internal SimulationPhaseResult(
            int phaseIndex,
            int windowStartTickExclusive,
            int windowEndTickInclusive,
            SpeciesPopulationSnapshot openingPopulation,
            SpeciesPopulationSnapshot closingPopulation,
            IReadOnlyList<SpeciesUpgradeSnapshot> effectiveUpgradeLoadout,
            string rulesetFingerprint,
            SpeciesSimulationMetricsWindow metrics)
        {
            if (windowEndTickInclusive < windowStartTickExclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(windowEndTickInclusive));
            }

            PhaseIndex = phaseIndex;
            WindowStartTickExclusive = windowStartTickExclusive;
            WindowEndTickInclusive = windowEndTickInclusive;
            OpeningPopulation = openingPopulation;
            ClosingPopulation = closingPopulation;
            var upgrades = new List<SpeciesUpgradeSnapshot>();
            if (effectiveUpgradeLoadout != null)
            {
                foreach (var upgrade in effectiveUpgradeLoadout)
                {
                    if (upgrade == null)
                    {
                        throw new ArgumentException("Phase upgrades cannot contain null entries.", nameof(effectiveUpgradeLoadout));
                    }

                    upgrades.Add(upgrade);
                }
            }

            EffectiveUpgradeLoadout = upgrades.AsReadOnly();
            RulesetFingerprint = rulesetFingerprint;
            Metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        }

        public const int ContractVersion = 1;
        public int PhaseIndex { get; }
        public int WindowStartTickExclusive { get; }
        public int WindowEndTickInclusive { get; }
        public SpeciesPopulationSnapshot OpeningPopulation { get; }
        public SpeciesPopulationSnapshot ClosingPopulation { get; }
        public IReadOnlyList<SpeciesUpgradeSnapshot> EffectiveUpgradeLoadout { get; }
        public string RulesetFingerprint { get; }
        public SpeciesSimulationMetricsWindow Metrics { get; }
    }

    public sealed class SimulationRunCheckpoint
    {
        readonly Grid<SpeciesCell> cells;
        readonly IReadOnlyList<SpeciesUpgradeSnapshot> upgradeLoadout;
        readonly IReadOnlyList<SpeciesPopulationSnapshot> populationHistory;
        readonly IReadOnlyList<SimulationUpgradeAcquisition> upgradeAcquisitionTimeline;
        readonly IReadOnlyList<SimulationPhaseResult> phaseResults;
        readonly IReadOnlyDictionary<SpeciesId, int> boundaryPopulationAdded;
        readonly IReadOnlyList<PopulationIntervention> populationInterventions;
        readonly Grid<SpeciesCell> previousCells;
        readonly PlayedSpeciesLineage playedSpeciesLineage;
        readonly RabbitBurrows rabbitBurrows;
        readonly CreatureProgression creatureProgression;
        readonly SecondWind secondWind;
        readonly LitterTrinket litterTrinket;

        internal SimulationRunCheckpoint(
            Grid<SpeciesCell> cells,
            SpeciesId playerSpeciesId,
            int seed,
            float durationSeconds,
            int targetTicks,
            string rulesetFingerprint,
            int phaseLengthTicks,
            int phaseIndex,
            int phaseStartTick,
            int phaseEndTick,
            float elapsedSeconds,
            int tick,
            GenomeSimulationSnapshot activeGenomeSnapshot,
            IReadOnlyList<SpeciesUpgradeSnapshot> upgradeLoadout,
            IReadOnlyList<SpeciesPopulationSnapshot> populationHistory,
            IReadOnlyList<SimulationUpgradeAcquisition> upgradeAcquisitionTimeline,
            IReadOnlyList<SimulationPhaseResult> phaseResults,
            IReadOnlyDictionary<SpeciesId, int> boundaryPopulationAdded,
            IReadOnlyList<PopulationIntervention> populationInterventions,
            Grid<SpeciesCell> previousCells,
            PlayedSpeciesLineage playedSpeciesLineage,
            RabbitBurrows rabbitBurrows,
            CreatureProgression creatureProgression,
            SecondWind secondWind,
            LitterTrinket litterTrinket,
            TerrainUpgrade pendingTerrainUpgrade,
            TerrainUpgradePlacement plantedShrubs,
            bool extraStartingFox)
        {
            this.cells = cells.Copy();
            PlayerSpeciesId = playerSpeciesId;
            Seed = seed;
            ExtraStartingFox = extraStartingFox;
            ActiveGenomeSnapshot = activeGenomeSnapshot ?? GenomeSimulationSnapshot.Empty;
            DurationSeconds = durationSeconds;
            TargetTicks = targetTicks;
            RulesetFingerprint = rulesetFingerprint;
            PhaseLengthTicks = phaseLengthTicks;
            PhaseIndex = phaseIndex;
            PhaseStartTick = phaseStartTick;
            PhaseEndTick = phaseEndTick;
            ElapsedSeconds = elapsedSeconds;
            Tick = tick;
            this.upgradeLoadout = new List<SpeciesUpgradeSnapshot>(upgradeLoadout).AsReadOnly();
            this.populationHistory = new List<SpeciesPopulationSnapshot>(populationHistory).AsReadOnly();
            this.upgradeAcquisitionTimeline = new List<SimulationUpgradeAcquisition>(upgradeAcquisitionTimeline).AsReadOnly();
            this.phaseResults = new List<SimulationPhaseResult>(phaseResults).AsReadOnly();
            this.boundaryPopulationAdded = new System.Collections.ObjectModel.ReadOnlyDictionary<SpeciesId, int>(
                new Dictionary<SpeciesId, int>(boundaryPopulationAdded));
            this.populationInterventions = new List<PopulationIntervention>(populationInterventions).AsReadOnly();
            this.previousCells = previousCells == null ? null : previousCells.Copy();
            this.playedSpeciesLineage = playedSpeciesLineage?.Copy();
            this.rabbitBurrows = rabbitBurrows?.Copy();
            this.creatureProgression = creatureProgression?.Copy();
            this.secondWind = secondWind?.Copy();
            this.litterTrinket = litterTrinket?.Copy();
            PendingTerrainUpgrade = pendingTerrainUpgrade;
            PlantedShrubs = plantedShrubs;
        }

        internal TerrainUpgrade PendingTerrainUpgrade { get; }
        internal TerrainUpgradePlacement PlantedShrubs { get; }

        public SpeciesId PlayerSpeciesId { get; }
        public int Seed { get; }
        public bool ExtraStartingFox { get; }
        public GenomeSimulationSnapshot ActiveGenomeSnapshot { get; }
        public float DurationSeconds { get; }
        public int TargetTicks { get; }
        public string RulesetFingerprint { get; }
        public int PhaseLengthTicks { get; }
        public int PhaseIndex { get; }
        public int PhaseStartTick { get; }
        public int PhaseEndTick { get; }
        public float ElapsedSeconds { get; }
        public int Tick { get; }
        public IReadOnlyList<SpeciesUpgradeSnapshot> UpgradeLoadout => upgradeLoadout;
        public IReadOnlyList<SpeciesPopulationSnapshot> PopulationHistory => populationHistory;
        public IReadOnlyList<SimulationUpgradeAcquisition> UpgradeAcquisitionTimeline => upgradeAcquisitionTimeline;
        public IReadOnlyList<SimulationPhaseResult> PhaseResults => phaseResults;
        public IReadOnlyDictionary<SpeciesId, int> BoundaryPopulationAdded => boundaryPopulationAdded;
        public IReadOnlyList<PopulationIntervention> PopulationInterventions => populationInterventions;

        public Grid<SpeciesCell> CopyCells()
        {
            return cells.Copy();
        }

        internal Grid<SpeciesCell> CopyPreviousCells()
        {
            return previousCells?.Copy();
        }

        internal PlayedSpeciesLineage CopyPlayedSpeciesLineage() => playedSpeciesLineage?.Copy();

        internal RabbitBurrows CopyRabbitBurrows() => rabbitBurrows?.Copy();
        internal CreatureProgression CopyCreatureProgression() => creatureProgression?.Copy();
        internal SecondWind CopySecondWind() => secondWind?.Copy();
        internal LitterTrinket CopyLitterTrinket() => litterTrinket?.Copy();

        public SimulationRunState Restore()
        {
            return SimulationRunState.Restore(this);
        }
    }

    public readonly struct SimulationRunResult
    {
        public SimulationRunResult(
            int ticks,
            float durationSeconds,
            int playerPopulation,
            int currencyEarned,
            string rulesetFingerprint = null,
            IReadOnlyList<SpeciesUpgradeSnapshot> upgradeLoadout = null,
            IReadOnlyList<SimulationPhaseResult> phaseResults = null,
            IReadOnlyList<SimulationUpgradeAcquisition> upgradeAcquisitionTimeline = null,
            GenomeSimulationSnapshot activeGenomeSnapshot = null)
        {
            Ticks = ticks;
            DurationSeconds = durationSeconds;
            PlayerPopulation = playerPopulation;
            CurrencyEarned = currencyEarned;
            RulesetFingerprint = rulesetFingerprint;
            ActiveGenomeSnapshot = activeGenomeSnapshot ?? GenomeSimulationSnapshot.Empty;
            var copiedUpgradeLoadout = new List<SpeciesUpgradeSnapshot>();
            if (upgradeLoadout != null)
            {
                foreach (var upgrade in upgradeLoadout)
                {
                    if (upgrade == null)
                    {
                        throw new ArgumentException(
                            "Upgrade loadout cannot contain null entries.",
                            nameof(upgradeLoadout));
                    }

                    copiedUpgradeLoadout.Add(upgrade);
                }
            }

            UpgradeLoadout = copiedUpgradeLoadout.AsReadOnly();
            var copiedPhaseResults = phaseResults == null
                ? new List<SimulationPhaseResult>()
                : new List<SimulationPhaseResult>(phaseResults);
            PhaseResults = copiedPhaseResults.AsReadOnly();
            var copiedAcquisitions = upgradeAcquisitionTimeline == null
                ? new List<SimulationUpgradeAcquisition>()
                : new List<SimulationUpgradeAcquisition>(upgradeAcquisitionTimeline);
            UpgradeAcquisitionTimeline = copiedAcquisitions.AsReadOnly();
        }

        public int Ticks { get; }
        public float DurationSeconds { get; }
        public int PlayerPopulation { get; }
        public int CurrencyEarned { get; }
        public string RulesetFingerprint { get; }
        public GenomeSimulationSnapshot ActiveGenomeSnapshot { get; }
        public IReadOnlyList<SpeciesUpgradeSnapshot> UpgradeLoadout { get; }
        public IReadOnlyList<SimulationPhaseResult> PhaseResults { get; }
        public IReadOnlyList<SimulationUpgradeAcquisition> UpgradeAcquisitionTimeline { get; }
    }

    public static class SimulationRunResults
    {
        public static SimulationRunResult Create(SimulationRunState run, bool rewardsEligible = true)
        {
            var playerPopulation = run.PlayerSpeciesId == RabbitBurrows.Rabbit ? run.HiddenRabbitCount : 0;
            for (var y = 0; y < run.Cells.Height; y++)
            {
                for (var x = 0; x < run.Cells.Width; x++)
                {
                    if (!run.Cells.IsPlayableCell(x, y)) continue;
                    if (run.Cells.IsPlayableCell(x, y) && run.Cells.GetCell(x, y).IsCreature
                        && run.Cells.GetCell(x, y).SpeciesId == run.PlayerSpeciesId)
                    {
                        playerPopulation++;
                    }
                }
            }

            return new SimulationRunResult(
                run.Tick,
                run.ElapsedSeconds,
                playerPopulation,
                rewardsEligible ? playerPopulation : 0,
                run.RulesetFingerprint,
                run.UpgradeLoadout,
                run.PhaseResults,
                run.UpgradeAcquisitionTimeline,
                run.ActiveGenomeSnapshot);
        }
    }
}

namespace SaltyGame
{
    public sealed class SimulationTestCriteria
    {
        public SimulationTestCriteria(
            float minimumFinalPlayerRatio = 0f,
            float maximumFinalPlayerRatio = float.MaxValue,
            int expectedInitialPlayerPopulation = -1,
            int maximumAllowedFinalExtinctions = int.MaxValue,
            int minimumPlayerStateTransitions = 0,
            IReadOnlyDictionary<SpeciesId, int> expectedInitialPopulations = null)
        {
            if (minimumFinalPlayerRatio < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(minimumFinalPlayerRatio));
            }

            if (maximumFinalPlayerRatio < minimumFinalPlayerRatio)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumFinalPlayerRatio));
            }

            if (expectedInitialPlayerPopulation < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(expectedInitialPlayerPopulation));
            }

            if (maximumAllowedFinalExtinctions < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumAllowedFinalExtinctions));
            }

            if (minimumPlayerStateTransitions < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(minimumPlayerStateTransitions));
            }

            var initialPopulations = new Dictionary<SpeciesId, int>();
            if (expectedInitialPopulations != null)
            {
                foreach (var entry in expectedInitialPopulations)
                {
                    if (!entry.Key.IsValid)
                    {
                        throw new ArgumentException("Expected initial populations must use valid species IDs.", nameof(expectedInitialPopulations));
                    }

                    if (entry.Value < 0)
                    {
                        throw new ArgumentOutOfRangeException(nameof(expectedInitialPopulations), entry.Value, "Expected populations cannot be negative.");
                    }

                    initialPopulations.Add(entry.Key, entry.Value);
                }
            }

            MinimumFinalPlayerRatio = minimumFinalPlayerRatio;
            MaximumFinalPlayerRatio = maximumFinalPlayerRatio;
            ExpectedInitialPlayerPopulation = expectedInitialPlayerPopulation;
            MaximumAllowedFinalExtinctions = maximumAllowedFinalExtinctions;
            MinimumPlayerStateTransitions = minimumPlayerStateTransitions;
            ExpectedInitialPopulations = new ReadOnlyDictionary<SpeciesId, int>(initialPopulations);
        }

        public float MinimumFinalPlayerRatio { get; }
        public float MaximumFinalPlayerRatio { get; }
        public int ExpectedInitialPlayerPopulation { get; }
        public int MaximumAllowedFinalExtinctions { get; }
        public int MinimumPlayerStateTransitions { get; }
        public IReadOnlyDictionary<SpeciesId, int> ExpectedInitialPopulations { get; }
    }

    public sealed class SimulationTestCase
    {
        public SimulationTestCase(
            string name,
            CellularSimData data,
            SpeciesId playerSpecies,
            int seedStart,
            int seedCount,
            SimulationTestCriteria criteria)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Test case name cannot be empty.", nameof(name));
            }

            Data = data ?? throw new ArgumentNullException(nameof(data));
            if (!playerSpecies.IsValid || !data.SpeciesRules.ContainsKey(playerSpecies))
            {
                throw new ArgumentException("Test player species must be configured in the scenario.", nameof(playerSpecies));
            }

            if (seedCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(seedCount));
            }

            Criteria = criteria ?? throw new ArgumentNullException(nameof(criteria));
            Name = name;
            PlayerSpecies = playerSpecies;
            SeedStart = seedStart;
            SeedCount = seedCount;
        }

        public string Name { get; }
        public CellularSimData Data { get; }
        public SpeciesId PlayerSpecies { get; }
        public int SeedStart { get; }
        public int SeedCount { get; }
        public SimulationTestCriteria Criteria { get; }
    }

    public sealed class SimulationTestRunReport
    {
        internal SimulationTestRunReport(
            int seed,
            int initialPlayerPopulation,
            int finalPlayerPopulation,
            int peakPlayerPopulation,
            int playerStateTransitions,
            IReadOnlyList<string> failures)
        {
            Seed = seed;
            InitialPlayerPopulation = initialPlayerPopulation;
            FinalPlayerPopulation = finalPlayerPopulation;
            PeakPlayerPopulation = peakPlayerPopulation;
            PlayerStateTransitions = playerStateTransitions;
            Failures = failures;
        }

        public int Seed { get; }
        public int InitialPlayerPopulation { get; }
        public int FinalPlayerPopulation { get; }
        public int PeakPlayerPopulation { get; }
        public int PlayerStateTransitions { get; }
        public IReadOnlyList<string> Failures { get; }
        public bool Passed => Failures.Count == 0;
    }

    public sealed class SimulationTestReport
    {
        internal SimulationTestReport(
            SimulationTestCase testCase,
            IReadOnlyList<SimulationTestRunReport> runs,
            IReadOnlyList<string> failures)
        {
            TestCase = testCase;
            Runs = runs;
            Failures = failures;
        }

        public SimulationTestCase TestCase { get; }
        public IReadOnlyList<SimulationTestRunReport> Runs { get; }
        public IReadOnlyList<string> Failures { get; }
        public int PassedRuns => CountRuns(true);
        public int FailedRuns => CountRuns(false);
        public bool Passed => Failures.Count == 0 && FailedRuns == 0;

        int CountRuns(bool passed)
        {
            var count = 0;
            foreach (var run in Runs)
            {
                if (run.Passed == passed)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public static class SimulationTestHarness
    {
        public static SimulationTestReport Run(SimulationTestCase testCase)
        {
            if (testCase == null)
            {
                throw new ArgumentNullException(nameof(testCase));
            }

            var runs = new List<SimulationTestRunReport>(testCase.SeedCount);
            var aggregateFailures = new List<string>();
            var finalExtinctions = 0;
            for (var index = 0; index < testCase.SeedCount; index++)
            {
                var seed = testCase.SeedStart + index;
                var initialGrid = SpeciesInitialGridFactory.Create(testCase.Data, seed);
                var run = new SimulationRunState(
                    initialGrid,
                    testCase.PlayerSpecies,
                    seed,
                    testCase.Data.RunDurationSeconds);
                var runner = new SpeciesSimulationRunner(run, testCase.Data);
                while (runner.AdvanceOneTick())
                {
                }

                var initialPlayerPopulation = run.PopulationHistory[0].GetCount(testCase.PlayerSpecies);
                var finalPlayerPopulation = run.PopulationHistory[run.PopulationHistory.Count - 1]
                    .GetCount(testCase.PlayerSpecies);
                var peakPlayerPopulation = 0;
                foreach (var snapshot in run.PopulationHistory)
                {
                    peakPlayerPopulation = Math.Max(
                        peakPlayerPopulation,
                        snapshot.GetCount(testCase.PlayerSpecies));
                }

                var failures = new List<string>();
                if (testCase.Criteria.ExpectedInitialPlayerPopulation >= 0
                    && initialPlayerPopulation != testCase.Criteria.ExpectedInitialPlayerPopulation)
                {
                    failures.Add(
                        $"Expected {testCase.Criteria.ExpectedInitialPlayerPopulation} initial "
                        + $"{testCase.PlayerSpecies}, got {initialPlayerPopulation}.");
                }

                foreach (var expected in testCase.Criteria.ExpectedInitialPopulations)
                {
                    var actual = run.PopulationHistory[0].GetCount(expected.Key);
                    if (actual != expected.Value)
                    {
                        failures.Add(
                            $"Expected {expected.Value} initial {expected.Key}, got {actual}.");
                    }
                }

                var ratio = initialPlayerPopulation == 0
                    ? 0f
                    : (float)finalPlayerPopulation / initialPlayerPopulation;
                if (ratio < testCase.Criteria.MinimumFinalPlayerRatio
                    || ratio > testCase.Criteria.MaximumFinalPlayerRatio)
                {
                    failures.Add(
                        $"Final {testCase.PlayerSpecies} ratio {ratio:0.###} is outside "
                        + $"[{testCase.Criteria.MinimumFinalPlayerRatio:0.###}, "
                        + $"{testCase.Criteria.MaximumFinalPlayerRatio:0.###}].");
                }

                var stateTransitions = run.Metrics.GetStateTransitions(testCase.PlayerSpecies);
                if (stateTransitions < testCase.Criteria.MinimumPlayerStateTransitions)
                {
                    failures.Add(
                        $"Expected at least {testCase.Criteria.MinimumPlayerStateTransitions} "
                        + $"state transitions for {testCase.PlayerSpecies}, got {stateTransitions}.");
                }

                if (finalPlayerPopulation == 0)
                {
                    finalExtinctions++;
                }

                runs.Add(new SimulationTestRunReport(
                    seed,
                    initialPlayerPopulation,
                    finalPlayerPopulation,
                    peakPlayerPopulation,
                    stateTransitions,
                    new ReadOnlyCollection<string>(failures)));
            }

            if (finalExtinctions > testCase.Criteria.MaximumAllowedFinalExtinctions)
            {
                aggregateFailures.Add(
                    $"Final extinction count {finalExtinctions} exceeds allowed "
                    + $"maximum {testCase.Criteria.MaximumAllowedFinalExtinctions}.");
            }

            return new SimulationTestReport(
                testCase,
                new ReadOnlyCollection<SimulationTestRunReport>(runs),
                new ReadOnlyCollection<string>(aggregateFailures));
        }
    }
}
