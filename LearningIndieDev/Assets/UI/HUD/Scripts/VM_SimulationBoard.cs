using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Visibility = Noesis.Visibility;

namespace SaltyGame
{
    internal enum SimulationIcon
    {
        SecondWind, Death, Birth, LevelUp, Escape, Alert, Hit, StoppedAttack, Burrowing,
        ReproductiveDrive, Mating, Hunting, Searching, Ate,
    }

    internal readonly struct SimulationIconPin
    {
        public SimulationIconPin(SimulationIcon icon, int x, int y, int tick, int energyGained = 0)
        {
            Icon = icon;
            X = x;
            Y = y;
            Tick = tick;
            EnergyGained = energyGained;
        }

        public SimulationIcon Icon { get; }
        public int X { get; }
        public int Y { get; }
        public int Tick { get; }
        public int EnergyGained { get; }
    }

    /// <summary>
    /// Projects the current simulation run into the board view's immutable snapshot.
    /// </summary>
    public sealed class VM_SimulationBoard : MonoBehaviour, INotifyPropertyChanged
    {
        static readonly SpeciesId FoxSpeciesId = new SpeciesId("fox");
        const int MaxBirthBoardCues = 8;
        const int MaxBoardIcons = 10;
        const int BoardIconLifetimeTicks = 12;
        const int SecondWindCueLifetimeTicks = 24;
        const int LargestIconRange = 5;

        [SerializeField] CreatureNameLibraryAsset creatureNames;

        SpeciesSimulationPreview preview;
        SimulationRunState lastRun;
        Grid<SpeciesCell> lastCells;
        int lastTick = -1;
        SimulationBoardSnapshot snapshot;
        int selectedX = -1;
        int selectedY = -1;
        private long trackedCreatureId;
        SimulationFieldUpdate focusedResourceEvent;
        long relatedCreatureId;
        int lastMapStartTick;
        long returningCreatureId;
        readonly List<HuntFootprint> huntFootprints = new List<HuntFootprint>(4);
        long trackedHuntingFoxId;
        int filledHealthHearts;
        int trackedHuntingFoxX;
        int trackedHuntingFoxY;
        SpeciesBirthEvent[] recentBirths = Array.Empty<SpeciesBirthEvent>();
        readonly List<SimulationIconPin> iconCandidates = new List<SimulationIconPin>();
        readonly List<SimulationIconPin> eventIcons = new List<SimulationIconPin>(MaxBoardIcons);
        readonly HashSet<int> iconCells = new HashSet<int>();

        public event PropertyChangedEventHandler PropertyChanged;

        public SimulationBoardSnapshot Snapshot => snapshot;
        public int FoxHuntCueX { get; private set; }
        public int FoxHuntCueY { get; private set; }
        public int FoxHuntCueTick { get; private set; } = -1;
        public int MatingCueX { get; private set; }
        public int MatingCueY { get; private set; }
        public int MatingCueMateX { get; private set; }
        public int MatingCueMateY { get; private set; }
        public int MatingCueOffspringX { get; private set; }
        public int MatingCueOffspringY { get; private set; }
        public int MatingCueTick { get; private set; } = -1;
        public IReadOnlyList<SpeciesBirthEvent> RecentBirths => recentBirths;
        internal IReadOnlyList<SimulationIconPin> EventIcons => eventIcons;
        public IReadOnlyList<HuntFootprint> HuntFootprints => huntFootprints;
        public bool HasSelection => snapshot != null && snapshot.TryGetCell(selectedX, selectedY, out _);
        public int SelectedX => selectedX;
        public int SelectedY => selectedY;
        public bool IsTrackingCreature => trackedCreatureId != 0;
        internal long RelatedCreatureId => relatedCreatureId;
        public Visibility FollowSuggestionVisibility => !HasSelection && TryFindFollowSuggestion(out _, out _, out _)
            ? Visibility.Visible : Visibility.Collapsed;
        public string FollowSuggestionText => !HasSelection && TryFindFollowSuggestion(out var creature, out _, out _)
            ? $"Follow {DescribeCreature(creature.SpeciesId, creature.EntityId)}{(creature.EntityId == returningCreatureId ? " again" : string.Empty)}"
            : string.Empty;
        public string TrackCreatureButtonText => IsTrackingCreature ? "Following" : "Follow";
        public DelegateCommand TrackCreatureCommand { get; private set; }
        public SimulationCellSnapshot SelectedCell => HasSelection
            ? snapshot.GetCell(selectedX, selectedY)
            : default;

        public Visibility CreatureCardVisibility => SelectedCell.IsCreature && focusedResourceEvent == null
            ? Visibility.Visible : Visibility.Collapsed;
        public Visibility CarcassInspectionVisibility => HasSelection && SelectedCell.IsMeatResource
            && focusedResourceEvent?.Target != SimulationFieldTarget.Burrow ? Visibility.Visible : Visibility.Collapsed;
        public Visibility TerrainInspectionVisibility => HasSelection && CreatureCardVisibility == Visibility.Collapsed
            && CarcassInspectionVisibility == Visibility.Collapsed
            ? Visibility.Visible : Visibility.Collapsed;
        public string CarcassTitle => SelectedCell.IsMeatResource ? $"{FormatSpeciesName(SelectedCell.SpeciesId)} carcass" : string.Empty;
        public string CarcassFood => SelectedCell.FoodReserve.ToString("0.#", CultureInfo.InvariantCulture);
        public string HabitatCoverage => snapshot == null ? string.Empty :
            $"{snapshot.Width * snapshot.Height - snapshot.WaterTileCount} land tiles · {snapshot.WaterTileCount} water tiles";
        public string CreatureSpeciesKey => SelectedCell.SpeciesId.Value;
        string CreatureSpeciesDisplayName => FormatSpeciesName(SelectedCell.SpeciesId);
        public string CreatureTitle => SelectedCell.IsCreature
            ? creatureNames?.GetName(SelectedCell.SpeciesId, SelectedCell.EntityId) ?? CreatureIdentity
            : string.Empty;
        public string CreatureIdentity => SelectedCell.IsCreature
            ? $"{CreatureSpeciesDisplayName} #{SelectedCell.EntityId}"
            : string.Empty;
        public string CreatureActivity
        {
            get
            {
                if (!SelectedCell.IsCreature) return string.Empty;
                var action = SelectedCell.BehaviorState switch
                {
                    SpeciesBehaviorState.SeekingWater => "Seeking water",
                    SpeciesBehaviorState.SeekingCover => "Seeking cover",
                    _ => SelectedCell.BehaviorState.ToString(),
                };
                var attendingNeed = SelectedCell.BehaviorState is SpeciesBehaviorState.SeekingWater or SpeciesBehaviorState.Drinking
                    or SpeciesBehaviorState.Resting or SpeciesBehaviorState.Sleeping or SpeciesBehaviorState.SeekingCover;
                var activity = !attendingNeed && CreatureTiming.Progress.HasValue ? CreatureSpeciesDisplayName
                    : $"{CreatureSpeciesDisplayName} · {action}";
                if (lastRun != null && lastRun.TryGetRabbitBond(SelectedCell.EntityId, out var bond)
                    && bond.Stage == RabbitBondStage.Family)
                    activity += " · Family";
                if (lastRun != null && lastRun.TryGetCreatureNeeds(SelectedCell.EntityId, out var needs))
                {
                    if (needs.IsThirsty) activity += needs.IsDehydrated ? " · Dehydrated" : " · Thirsty";
                    if (needs.IsTired) activity += " · Tired";
                }
                if (SelectedCell.BehaviorState != SpeciesBehaviorState.SeekingCover
                    && lastRun?.HasHabitatCoverAt(selectedX, selectedY) == true)
                    activity += " · In cover";
                return SelectedCreatureRules?.IsStarving(SelectedCell.Energy) == true
                    ? $"{activity} · Starving" : activity;
            }
        }

        SpeciesRules SelectedCreatureRules => SelectedCell.IsCreature && preview != null
            && preview.ActiveSpeciesRules.TryGetValue(SelectedCell.SpeciesId, out var rules) ? rules : null;

        public int CreatureHealth => SelectedCell.Health;
        public int CreatureHealthMaximum => SelectedCreatureRules?.MaximumHealth ?? 1;
        public string CreatureHealthValue => $"{CreatureHealth}/{CreatureHealthMaximum}";
        public string CreatureHealthTooltip => $"Health {CreatureHealthValue}";
        public Visibility CreatureHealthMeterVisibility => ShowsBar(CreatureHealthMaximum) ? Visibility.Visible : Visibility.Collapsed;
        public IReadOnlyList<bool> CreatureHealthHearts { get; private set; } = Array.Empty<bool>();
        public int CreatureEnergy => SelectedCell.Energy;
        public int CreatureEnergyMaximum => SelectedCreatureRules?.MaximumEnergy ?? 0;
        public Visibility CreatureEnergyMeterVisibility => ShowsBar(CreatureEnergyMaximum) ? Visibility.Visible : Visibility.Collapsed;
        public string CreatureEnergyValue => CreatureEnergyMaximum > 0
            ? $"{CreatureEnergy}/{CreatureEnergyMaximum}" : CreatureEnergy.ToString(CultureInfo.InvariantCulture);
        public Visibility CreatureAttackVisibility => SelectedCreatureRules?.AttackPattern.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        public int CreatureAttack => preview != null && preview.BevExperimentalFeaturesEnabled
            ? SelectedCreatureRules?.AttackModifier ?? 0 : SelectedCreatureRules?.AttackAmount ?? 0;
        public int CreatureBlock => SelectedCreatureRules?.BlockAmount ?? 0;

        static bool ShowsBar(int maximum) => maximum > LargestIconRange;

        private void UpdateHealthHearts()
        {
            var maximum = CreatureHealthMaximum;
            var count = SelectedCell.IsCreature && !ShowsBar(maximum) ? maximum : 0;
            var filled = Mathf.Clamp(CreatureHealth, 0, count);
            if (CreatureHealthHearts.Count == count && filledHealthHearts == filled) return;

            var hearts = new bool[count];
            Array.Fill(hearts, true, 0, filled);
            CreatureHealthHearts = hearts;
            filledHealthHearts = filled;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureHealthHearts)));
        }

        bool TryGetSelectedExperience(out CreatureExperience experience)
        {
            experience = default;
            var cell = SelectedCell;
            return cell.IsCreature && lastRun != null
                && lastRun.TryGetCreatureExperience(cell.SpeciesId, cell.EntityId, out experience);
        }

        public Visibility CreatureExperienceVisibility => TryGetSelectedExperience(out _)
            ? Visibility.Visible : Visibility.Collapsed;
        public Visibility CreatureExperienceBarVisibility => TryGetSelectedExperience(out var experience)
            && ShowsBar(experience.NextLevelExperience) ? Visibility.Visible : Visibility.Collapsed;

        public string CreatureExperienceText
        {
            get
            {
                if (!TryGetSelectedExperience(out var experience)) return string.Empty;
                var xp = experience.NextLevelExperience == 0 ? "MAX"
                    : $"{experience.Experience}/{experience.NextLevelExperience} XP";
                var bonus = experience.MovementBonus > 0
                    ? FormattableString.Invariant($" · Speed +{experience.MovementBonus:0.0}") : string.Empty;
                return $"LEVEL {experience.Level} · {xp}{bonus}";
            }
        }

        public double CreatureExperienceFill => TryGetSelectedExperience(out var experience)
            ? experience.NextLevelExperience == 0 ? 1d : (double)experience.Experience / experience.NextLevelExperience
            : 0d;

        public string CreatureExperienceHistory
        {
            get
            {
                if (!TryGetSelectedExperience(out var experience)) return string.Empty;
                var events = experience.RecentEvents;
                var lines = new string[events.Count];
                for (var index = 0; index < lines.Length; index++)
                {
                    var entry = events[index];
                    var action = entry.Kind switch
                    {
                        CreatureExperienceKind.FirstForage => "First forage",
                        CreatureExperienceKind.AvoidedAttack => "Avoided an attack",
                        CreatureExperienceKind.EscapedPursuit => "Escaped a pursuit",
                        _ => "Litter arrived",
                    };
                    var level = entry.NewLevel > 0 ? $" · Level {entry.NewLevel}" : string.Empty;
                    lines[index] = $"{action} · +{entry.Experience} XP{level}";
                }
                return string.Join("\n", lines);
            }
        }

        public string CreatureTimingText
        {
            get
            {
                var cell = SelectedCell;
                if (!cell.IsCreature || lastRun == null) return string.Empty;
                var text = CreatureTiming.Text;
                if (cell.SpeciesId != FoxSpeciesId || cell.AttackCooldownTicksRemaining <= 0) return text;
                var cooldown = $"Attack cooldown · {TickCount(cell.AttackCooldownTicksRemaining)}";
                return string.IsNullOrEmpty(text) ? cooldown : $"{text}\n{cooldown}";
            }
        }

        (string Text, string Icon, double? Progress) CreatureTiming
        {
            get
            {
                var cell = SelectedCell;
                if (!cell.IsCreature || lastRun == null) return (string.Empty, "Hunting", null);
                if (lastRun.TryGetCreatureHunt(cell.EntityId, out var hunt))
                {
                    var isHunter = cell.EntityId == hunt.HunterId;
                    var otherId = isHunter ? hunt.PreyId : hunt.HunterId;
                    var counterpart = TryFindCreature(otherId, out var otherX, out var otherY)
                        ? " · " + DescribeCreature(snapshot.GetCell(otherX, otherY).SpeciesId, otherId)
                        : string.Empty;
                    if (hunt.ClearTicks > 0)
                        return Active((isHunter ? "Lost sight" : "Evading") + counterpart, "Escape", hunt.ClearTicks,
                            CreatureHuntTiming.EscapeConfirmationTicks);

                    var remaining = Math.Max(0, hunt.AttackReadyTick - lastRun.Tick);
                    if (remaining == 0)
                        return ((isHunter ? "Closing in" : "Being pursued") + counterpart, "Hunting", null);
                    var stage = hunt.GetStage(lastRun.Tick);
                    var (label, icon) = stage switch
                    {
                        CreatureHuntStage.Sniffing => isHunter ? ("Sniffing around", "Searching") : ("Predator nearby", "Alert"),
                        CreatureHuntStage.Noticed => isHunter ? ("Spotted prey!", "Alert") : ("Spotted!", "Alert"),
                        _ => isHunter ? ("Preparing to strike", "Hunting") : ("Being pursued", "Hunting"),
                    };
                    return Active(stage == CreatureHuntStage.Sniffing ? label : label + counterpart, icon,
                        CreatureHuntTiming.AttackPreparationTicks - remaining, CreatureHuntTiming.AttackPreparationTicks);
                }
                if (lastRun.TryGetRabbitBond(cell.EntityId, out var bond) && bond.Stage != RabbitBondStage.Family)
                {
                    var stageLabel = bond.Stage + " · " + DescribeCreature(cell.SpeciesId, bond.PartnerId);
                    if (bond.TicksRemaining == 0)
                    {
                        var requirement = bond.NeedsAnotherEncounter ? "Waiting to meet again"
                            : bond.NeedsSharedExperience ? "Needs a shared meal, rest or shelter" : "Ready when together";
                        return ($"{stageLabel} · {requirement}", "Mating", null);
                    }
                    return Active(stageLabel, "Mating", bond.StageDurationTicks - bond.TicksRemaining,
                        bond.StageDurationTicks);
                }
                if (lastRun.TryGetCreatureMating(cell.EntityId, out var elapsed))
                    return Active("Mating", "Mating", elapsed, SimulationRunState.CreatureMatingDurationTicks);
                if (cell.PendingLitterSize > 0)
                {
                    var text = cell.GestationTicksRemaining > 0 ? $"Litter due in {TickCount(cell.GestationTicksRemaining)}"
                        : "Litter ready · waiting for space";
                    return (text, "Birth", ShowsBar(cell.GestationTotalTicks)
                        ? 1d - (double)cell.GestationTicksRemaining / cell.GestationTotalTicks : null);
                }
                if ((cell.CreatureCues & CreatureBoardCue.Escape) != 0) return ("Escaped a pursuit", "Escape", null);
                if ((cell.CreatureCues & CreatureBoardCue.PreyEscaped) != 0) return ("Prey escaped", "Escape", null);
                if (cell.BehaviorState == SpeciesBehaviorState.Hunting && cell.SpeciesId == FoxSpeciesId)
                    return ($"Searching · {TickCount(cell.BehaviorStateTicks)}", "Hunting", null);
                return (string.Empty, "Hunting", null);

                static (string, string, double?) Active(string text, string icon, int elapsed, int duration) =>
                    ($"{text} · {TickCount(duration - elapsed)} left", icon, ShowsBar(duration) ? (double)elapsed / duration : null);
            }
        }

        public double CreatureTimingFill => CreatureTiming.Progress ?? 0d;
        public Visibility CreatureTimingBarVisibility => CreatureTiming.Progress.HasValue ? Visibility.Visible : Visibility.Collapsed;
        public Visibility CreatureTimingVisibility => string.IsNullOrEmpty(CreatureTimingText) ? Visibility.Collapsed : Visibility.Visible;
        public string CreatureTimingIcon => CreatureTiming.Icon;

        static string TickCount(int ticks) => ticks == 1 ? "1 tick" : $"{ticks} ticks";

        public string CreatureRelationshipsText
        {
            get
            {
                if (!TryGetSelectedExperience(out _)) return string.Empty;
                var selected = SelectedCell;
                var relationships = lastRun.GetCreatureRelationships(selected.SpeciesId, selected.EntityId);
                if (relationships.Count == 0) return "No recorded bonds or relatives yet.";

                const int shownLimit = 6;
                var lines = new List<string>();
                for (var index = 0; index < Math.Min(shownLimit, relationships.Count); index++)
                {
                    var relationship = relationships[index];
                    var label = relationship.Kinship switch
                    {
                        CreatureKinship.Parent => "Parent",
                        CreatureKinship.Offspring => "Offspring",
                        CreatureKinship.Sibling => "Sibling",
                        CreatureKinship.ParentsSibling => "Parent's sibling",
                        CreatureKinship.SiblingsOffspring => "Sibling's offspring",
                        _ => relationship.IsMate ? "Mate" : "Acquaintance",
                    };
                    if (relationship.Kinship != CreatureKinship.None && relationship.IsMate) label += " / Mate";
                    var affection = relationship.Affection > 0 ? "Liked" : relationship.Affection < 0 ? "Disliked" : "Neutral";
                    var reason = relationship.LastEvent switch
                    {
                        CreatureAffectionEvent.Paired => "Paired successfully",
                        CreatureAffectionEvent.ShelterDenied => "Couldn't use their private burrow",
                        CreatureAffectionEvent.SharedMeal => "Shared a meal",
                        CreatureAffectionEvent.RestedTogether => "Rested together",
                        CreatureAffectionEvent.ShelteredTogether => "Shared shelter",
                        _ => null,
                    };
                    var name = creatureNames?.GetName(selected.SpeciesId, relationship.OtherId) ?? $"#{relationship.OtherId}";
                    lines.Add($"{label} {name} · {affection}");
                    if (reason != null) lines.Add(reason);
                }
                if (relationships.Count > shownLimit)
                    lines.Add($"+ {relationships.Count - shownLimit} more");
                return string.Join("\n", lines);
            }
        }

        public string InspectionText
        {
            get
            {
                if (!HasSelection) return "Click a cell, or use Shift+Tab to focus the board and arrow keys to inspect it.";
                var cell = SelectedCell;
                var location = $"CELL {selectedX + 1}, {selectedY + 1}";
                var cover = snapshot.HasPlantedShrubAt(selectedX, selectedY) ? "\nPlanted shrub · cover for adjacent land"
                    : lastRun?.HasHabitatCoverAt(selectedX, selectedY) == true ? "\nShrub cover" : string.Empty;
                if (focusedResourceEvent?.Target == SimulationFieldTarget.Burrow)
                    return $"{location}  BURROW\nSheltering rabbits";
                if (cell.IsMeatResource)
                    return $"{location}  CARCASS\n{FormatSpeciesName(cell.SpeciesId)} · Food {CarcassFood}";
                if (cell.IsPlantResource || cell.IsTerrainResource)
                    return $"{location}  FOOD\nAvailable {(cell.IsTerrainResource ? cell.TerrainEnergy : cell.FoodReserve).ToString("0.#", CultureInfo.InvariantCulture)}{cover}";
                if (cell.TerrainId == TerrainIds.Shore)
                    return $"{location}  SHORE\nWalkable · Creatures can drink here.";
                if (cell.TerrainId == TerrainIds.Water)
                    return $"{location}  WATER\nImpassable · Drink from adjacent shore.";
                return $"{location}  {(cell.TerrainId.IsValid ? cell.TerrainId.Value.ToUpperInvariant() : "GROUND")}\nNo creature or food here.{cover}";
            }
        }

        private void Awake()
        {
            TrackCreatureCommand = new DelegateCommand(
                ToggleCreatureTracking, () => IsTrackingCreature || SelectedCell is { IsCreature: true, EntityId: > 0 });
        }

        public void Initialize(SpeciesSimulationPreview simulationPreview)
        {
            preview = simulationPreview ?? throw new ArgumentNullException(nameof(simulationPreview));
            Refresh(true);
        }

        public bool SelectCell(int x, int y)
        {
            relatedCreatureId = 0;
            return SetSelection(x, y, null);
        }

        internal bool FollowSuggestedCreature() => TryFindFollowSuggestion(out _, out var x, out var y) && SelectCell(x, y);

        bool SetSelection(int x, int y, SimulationFieldUpdate resourceEvent)
        {
            if (snapshot == null || !snapshot.TryGetCell(x, y, out var cell))
            {
                return false;
            }

            var coordinatesChanged = selectedX != x || selectedY != y;
            focusedResourceEvent = resourceEvent;
            SetTrackedCreature(resourceEvent == null && cell.IsCreature ? cell.EntityId : 0);
            selectedX = x;
            selectedY = y;
            NotifySelectionChanged(coordinatesChanged);
            return true;
        }

        internal string DescribeCreature(SpeciesId species, long id) =>
            creatureNames?.GetName(species, id) ?? FormatSpeciesName(species);

        static string FormatSpeciesName(SpeciesId species) =>
            CultureInfo.InvariantCulture.TextInfo.ToTitleCase(species.Value ?? string.Empty);

        internal void FocusFieldUpdate(SimulationFieldUpdate update)
        {
            var relatedId = update.Tick > lastMapStartTick ? update.RelatedEntityId : 0;
            if ((update.Target == SimulationFieldTarget.Creature || update.Kind == SimulationFieldUpdate.SecondWindKind)
                && TryFindCreature(update.EntityId, out var x, out var y))
            {
                relatedCreatureId = relatedId;
                SetSelection(x, y, null);
                return;
            }

            if (IsCurrentResourceFor(update))
            {
                relatedCreatureId = relatedId;
                SetSelection(update.X, update.Y, update);
                return;
            }

            ClearSelection();
        }

        bool IsCurrentResourceFor(SimulationFieldUpdate update)
        {
            if (update.Target == SimulationFieldTarget.Shrub)
                return snapshot?.HasPlantedShrubAt(update.X, update.Y) == true;

            if (update.Target is not (SimulationFieldTarget.Carcass or SimulationFieldTarget.Burrow)
                || lastRun == null || snapshot == null
                || update.Tick <= SimulationFieldUpdate.GetMapStartTick(lastRun)
                || !snapshot.TryGetCell(update.X, update.Y, out var cell))
                return false;

            if (update.Target == SimulationFieldTarget.Burrow)
                return Array.IndexOf(lastRun.CopyRabbitBurrowCellIndices(occupiedOnly: true),
                    update.X + update.Y * snapshot.Width) >= 0;

            if (!cell.IsMeatResource || cell.SpeciesId != update.Species) return false;
            var deaths = lastRun.Metrics.DeathEvents;
            for (var index = deaths.Count - 1; index >= 0 && deaths[index].Tick >= update.Tick; index--)
            {
                var death = deaths[index];
                if (!death.IsCreature || death.X != update.X || death.Y != update.Y) continue;
                return death.EntityId == update.EntityId;
            }
            return false;
        }

        public void ClearSelection()
        {
            if (selectedX < 0 && selectedY < 0)
            {
                return;
            }

            SetTrackedCreature(0);
            relatedCreatureId = 0;
            focusedResourceEvent = null;
            selectedX = -1;
            selectedY = -1;
            NotifySelectionChanged(coordinatesChanged: true);
        }

        private void ToggleCreatureTracking()
        {
            SetTrackedCreature(IsTrackingCreature ? 0 : SelectedCell.EntityId);
            NotifySelectionChanged(coordinatesChanged: false);
        }

        private void SetTrackedCreature(long entityId)
        {
            if (trackedCreatureId == entityId)
            {
                return;
            }

            trackedCreatureId = entityId;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTrackingCreature)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TrackCreatureButtonText)));
        }

        private void NotifySelectionChanged(bool coordinatesChanged)
        {
            if (coordinatesChanged)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedX)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedY)));
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasSelection)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FollowSuggestionVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FollowSuggestionText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedCell)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InspectionText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureCardVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CarcassInspectionVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TerrainInspectionVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CarcassTitle)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CarcassFood)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureSpeciesKey)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureTitle)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureIdentity)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureActivity)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureHealthMaximum)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureHealth)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureHealthValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureHealthTooltip)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureHealthMeterVisibility)));
            UpdateHealthHearts();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureEnergyMaximum)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureEnergy)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureEnergyValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureEnergyMeterVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureAttackVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureAttack)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureBlock)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureExperienceVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureExperienceBarVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureExperienceText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureExperienceFill)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureExperienceHistory)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureRelationshipsText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureTimingText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureTimingFill)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureTimingBarVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureTimingVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CreatureTimingIcon)));
            TrackCreatureCommand?.RaiseCanExecuteChanged();
        }

        private void UpdateTrackedSelection()
        {
            if (!IsTrackingCreature)
            {
                return;
            }

            var current = SelectedCell;
            if (current.IsCreature && current.EntityId == trackedCreatureId)
            {
                return;
            }

            if (TryFindCreature(trackedCreatureId, out var x, out var y))
            {
                selectedX = x;
                selectedY = y;
                return;
            }
            ClearSelection();
        }

        bool TryFindCreature(long id, out int x, out int y)
        {
            x = y = -1;
            if (snapshot == null || id <= 0) return false;
            var cells = snapshot.Cells;
            for (var index = 0; index < cells.Count; index++)
            {
                if (!cells[index].IsCreature || cells[index].EntityId != id) continue;
                x = index % snapshot.Width;
                y = index / snapshot.Width;
                return true;
            }
            return false;
        }

        bool TryFindFollowSuggestion(out SimulationCellSnapshot creature, out int x, out int y)
        {
            creature = default;
            x = y = -1;
            if (snapshot == null || snapshot.Status is not (SimulationRunStatus.Running or SimulationRunStatus.Paused))
                return false;

            if (TryFindCreature(returningCreatureId, out x, out y))
            {
                creature = snapshot.GetCell(x, y);
                return true;
            }

            for (var index = 0; index < snapshot.Cells.Count; index++)
            {
                var candidate = snapshot.Cells[index];
                if (!candidate.IsCreature || candidate.SpeciesId != snapshot.PlayerSpecies) continue;

                creature = candidate;
                x = index % snapshot.Width;
                y = index / snapshot.Width;
                return true;
            }
            return false;
        }

        void Update()
        {
            Refresh(false);
        }

        void Refresh(bool force)
        {
            if (preview == null)
            {
                return;
            }

            var run = preview.Run;
            var cells = run?.Cells;
            var tick = run?.Tick ?? -1;
            if (!force && ReferenceEquals(lastRun, run) && lastTick == tick && ReferenceEquals(lastCells, cells))
            {
                return;
            }

            var mapStartTick = run == null ? 0 : SimulationFieldUpdate.GetMapStartTick(run);
            if (!ReferenceEquals(lastRun, run) || tick < lastTick)
            {
                returningCreatureId = 0;
                ClearSelection();
                FoxHuntCueTick = -1;
                MatingCueTick = -1;
                recentBirths = Array.Empty<SpeciesBirthEvent>();
                huntFootprints.Clear();
                trackedHuntingFoxId = 0;
            }
            else if (mapStartTick > lastMapStartTick)
            {
                returningCreatureId = IsTrackingCreature && SelectedCell.SpeciesId == run.PlayerSpeciesId ? trackedCreatureId : 0;
                ClearSelection();
            }
            else if (run != null && tick > lastTick)
            {
                var births = run.Metrics.BirthEvents;
                for (var index = births.Count - 1; index >= 0; index--)
                {
                    var birth = births[index];
                    if (birth.Tick <= lastTick)
                    {
                        break;
                    }

                    var first = index;
                    while (first > 0 && births[first - 1].Tick == birth.Tick)
                    {
                        first--;
                    }

                    recentBirths = SelectBirthCues(births, first, index, preview.PlayerSpecies);
                    var featured = recentBirths[0];
                    MatingCueX = featured.ParentX;
                    MatingCueY = featured.ParentY;
                    MatingCueMateX = featured.MateX;
                    MatingCueMateY = featured.MateY;
                    MatingCueOffspringX = featured.ChildX;
                    MatingCueOffspringY = featured.ChildY;
                    MatingCueTick = featured.Tick;
                    break;
                }

                UpdateHuntFootprints(run, tick);

                var transitions = run.Metrics.BehaviorTransitions;
                for (var index = transitions.Count - 1; index >= 0; index--)
                {
                    var transition = transitions[index];
                    if (transition.Tick <= lastTick)
                    {
                        break;
                    }

                    if (transition.Species != FoxSpeciesId
                        || transition.CurrentState != SpeciesBehaviorState.Hunting)
                    {
                        continue;
                    }

                    if (IsCurrentHuntingFox(run.Cells, transition))
                    {
                        FoxHuntCueX = transition.X;
                        FoxHuntCueY = transition.Y;
                        FoxHuntCueTick = transition.Tick;
                        break;
                    }
                }
            }

            lastMapStartTick = mapStartTick;
            lastRun = run;
            lastCells = cells;
            lastTick = tick;
            var previousX = selectedX;
            var previousY = selectedY;
            snapshot = SimulationBoardSnapshot.Create(run, preview.ActiveSpeciesRules, preview.PlayerSpecies);
            UpdateEventIcons(run);
            UpdateTrackedSelection();
            if (!HasSelection || (focusedResourceEvent != null && !IsCurrentResourceFor(focusedResourceEvent)))
            {
                ClearSelection();
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Snapshot)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HabitatCoverage)));
            NotifySelectionChanged(previousX != selectedX || previousY != selectedY);
        }

        static SpeciesBirthEvent[] SelectBirthCues(
            IReadOnlyList<SpeciesBirthEvent> births, int first, int last, SpeciesId playerSpecies)
        {
            var cues = new SpeciesBirthEvent[Math.Min(MaxBirthBoardCues, last - first + 1)];
            var count = 0;
            for (var index = last; index >= first && count < cues.Length; index--)
            {
                if (births[index].Species == playerSpecies)
                {
                    cues[count++] = births[index];
                }
            }
            for (var index = last; index >= first && count < cues.Length; index--)
            {
                if (births[index].Species != playerSpecies)
                {
                    cues[count++] = births[index];
                }
            }
            return cues;
        }

        void UpdateEventIcons(SimulationRunState run)
        {
            eventIcons.Clear();
            if (snapshot == null) return;

            iconCandidates.Clear();
            iconCells.Clear();
            var oldest = Math.Max(run.PhaseStartTick + 1, snapshot.Tick - BoardIconLifetimeTicks + 1);
            var births = run.Metrics.BirthEvents;
            for (var i = births.Count - 1; i >= 0 && births[i].Tick >= oldest; i--)
                Add(SimulationIcon.Birth, births[i].ChildX, births[i].ChildY, births[i].Tick);
            var deaths = run.Metrics.DeathEvents;
            for (var i = deaths.Count - 1; i >= 0 && deaths[i].Tick >= oldest; i--)
                if (deaths[i].IsCreature) Add(SimulationIcon.Death, deaths[i].X, deaths[i].Y, deaths[i].Tick);
            foreach (var cue in run.Metrics.ActionCues)
            {
                if (cue.Tick < oldest || cue.Kind is SimulationActionKind.Camouflage or SimulationActionKind.PursuitStarted) continue;
                Add(cue.Kind switch
                {
                    SimulationActionKind.Hit or SimulationActionKind.ToughHide => SimulationIcon.Hit,
                    SimulationActionKind.StoppedAttack => SimulationIcon.StoppedAttack,
                    SimulationActionKind.AvoidedAttack or SimulationActionKind.EscapeInstinct => SimulationIcon.Escape,
                    SimulationActionKind.ReproductiveDrive => SimulationIcon.ReproductiveDrive,
                    _ => SimulationIcon.Ate,
                }, cue.X, cue.Y, cue.Tick);
            }
            foreach (var index in run.CopyRabbitBurrowCellIndices(occupiedOnly: true))
                Add(SimulationIcon.Burrowing, index % snapshot.Width, index / snapshot.Width, snapshot.Tick);

            var oldestRefund = Math.Max(lastMapStartTick + 1, snapshot.Tick - SecondWindCueLifetimeTicks + 1);
            var refunds = run.SecondWindRefunds;
            for (var index = refunds.Count - 1; index >= 0 && refunds[index].Tick >= oldestRefund; index--)
            {
                var refund = refunds[index];
                var location = refund.Location;
                if (refund.EscapeKind == SecondWindEscapeKind.Burrow && snapshot.HasBurrowAt(location.x, location.y))
                    Add(SimulationIcon.SecondWind, location.x, location.y, refund.Tick, refund.EnergyGained);
                else if (TryFindCreature(refund.RabbitId, out var x, out var y))
                    Add(SimulationIcon.SecondWind, x, y, refund.Tick, refund.EnergyGained);
            }

            for (var index = 0; index < snapshot.Cells.Count; index++)
            {
                var cell = snapshot.Cells[index];
                if (!cell.IsCreature) continue;
                var icon = GetCreatureIcon(cell);
                if (icon.HasValue) Add(icon.Value, index % snapshot.Width, index / snapshot.Width, snapshot.Tick);
            }

            iconCandidates.Sort((left, right) =>
            {
                var priority = left.Icon.CompareTo(right.Icon);
                if (priority != 0) return priority;
                var recency = right.Tick.CompareTo(left.Tick);
                if (recency != 0) return recency;
                var row = left.Y.CompareTo(right.Y);
                return row != 0 ? row : left.X.CompareTo(right.X);
            });
            foreach (var entry in iconCandidates)
            {
                if (iconCells.Add(entry.X + entry.Y * snapshot.Width)) eventIcons.Add(entry);
                if (eventIcons.Count == MaxBoardIcons) break;
            }

            void Add(SimulationIcon icon, int x, int y, int tick, int energyGained = 0)
            {
                if (tick <= snapshot.Tick && snapshot.TryGetCell(x, y, out _))
                    iconCandidates.Add(new SimulationIconPin(icon, x, y, tick, energyGained));
            }
        }

        SimulationIcon? GetCreatureIcon(SimulationCellSnapshot cell)
        {
            var cues = cell.CreatureCues;
            if ((cues & CreatureBoardCue.LevelUp) != 0) return SimulationIcon.LevelUp;
            if ((cues & (CreatureBoardCue.Escape | CreatureBoardCue.Evading | CreatureBoardCue.PreyEscaped)) != 0)
                return SimulationIcon.Escape;
            if ((cues & (CreatureBoardCue.Pairing | CreatureBoardCue.MatingInProgress)) != 0) return SimulationIcon.Mating;
            if ((cues & CreatureBoardCue.HuntSniffing) != 0) return SimulationIcon.Searching;
            if ((cues & CreatureBoardCue.HuntNoticed) != 0) return SimulationIcon.Alert;
            if ((cues & CreatureBoardCue.Pursuit) != 0) return SimulationIcon.Hunting;
            if (cell.BehaviorStateTicks > 4 && cell.EntityId != trackedCreatureId) return null;

            return cell.BehaviorState switch
            {
                SpeciesBehaviorState.Threatened => SimulationIcon.Alert,
                SpeciesBehaviorState.Mating => SimulationIcon.Mating,
                SpeciesBehaviorState.Hunting when !cell.IsFollowingScent && cell.HasTrackingTarget
                    && snapshot.SpeciesRoles.TryGetValue(cell.SpeciesId, out var role) && role == SpeciesRole.Carnivore
                    => SimulationIcon.Hunting,
                SpeciesBehaviorState.Hunting => SimulationIcon.Searching,
                _ => null,
            };
        }

        static bool IsCurrentHuntingFox(Grid<SpeciesCell> cells, SpeciesBehaviorTransition transition)
        {
            if (!cells.IsInBounds(transition.X, transition.Y)
                || !cells.TryGetCell(transition.X, transition.Y, out var cell))
            {
                return false;
            }
            return cell.IsCreature
                && cell.SpeciesId == FoxSpeciesId
                && cell.EntityId == transition.EntityId
                && cell.BehaviorState == SpeciesBehaviorState.Hunting;
        }

        void UpdateHuntFootprints(SimulationRunState run, int tick)
        {
            for (var index = huntFootprints.Count - 1; index >= 0; index--)
            {
                if (tick - huntFootprints[index].Tick >= 9)
                {
                    huntFootprints.RemoveAt(index);
                }
            }

            long candidateId = 0;
            var candidateX = 0;
            var candidateY = 0;
            for (var y = 0; y < run.Cells.Height; y++)
            {
                for (var x = 0; x < run.Cells.Width; x++)
                {
                    if (!run.Cells.TryGetCell(x, y, out var cell)
                        || !cell.IsCreature || cell.SpeciesId != FoxSpeciesId
                        || cell.BehaviorState != SpeciesBehaviorState.Hunting)
                    {
                        continue;
                    }

                    if (cell.EntityId == trackedHuntingFoxId)
                    {
                        candidateId = cell.EntityId;
                        candidateX = x;
                        candidateY = y;
                        break;
                    }

                    if (candidateId == 0)
                    {
                        candidateId = cell.EntityId;
                        candidateX = x;
                        candidateY = y;
                    }
                }

                if (candidateId == trackedHuntingFoxId && candidateId != 0)
                {
                    break;
                }
            }

            if (candidateId != 0 && candidateId != trackedHuntingFoxId)
            {
                huntFootprints.Clear();
            }
            else if (candidateId != 0
                && (candidateX != trackedHuntingFoxX || candidateY != trackedHuntingFoxY)
                && Math.Abs(candidateX - trackedHuntingFoxX) <= 1
                && Math.Abs(candidateY - trackedHuntingFoxY) <= 1)
            {
                huntFootprints.Add(new HuntFootprint(
                    trackedHuntingFoxX,
                    trackedHuntingFoxY,
                    candidateX - trackedHuntingFoxX,
                    candidateY - trackedHuntingFoxY,
                    tick));
                if (huntFootprints.Count > 4)
                {
                    huntFootprints.RemoveAt(0);
                }
            }

            if (candidateId != 0)
            {
                trackedHuntingFoxId = candidateId;
                trackedHuntingFoxX = candidateX;
                trackedHuntingFoxY = candidateY;
            }
            else if (huntFootprints.Count == 0)
            {
                trackedHuntingFoxId = 0;
            }
        }
    }

    public readonly struct HuntFootprint
    {
        public HuntFootprint(int x, int y, int directionX, int directionY, int tick)
        {
            X = x;
            Y = y;
            DirectionX = directionX;
            DirectionY = directionY;
            Tick = tick;
        }

        public int X { get; }
        public int Y { get; }
        public int DirectionX { get; }
        public int DirectionY { get; }
        public int Tick { get; }
    }
}
