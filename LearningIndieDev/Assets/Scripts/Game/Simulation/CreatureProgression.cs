using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SaltyGame
{
    public enum CreatureExperienceKind { FirstForage, AvoidedAttack, Litter, EscapedPursuit }

    [Flags]
    public enum CreatureBoardCue
    {
        None = 0, Pairing = 1, Escape = 2, LevelUp = 4, Pursuit = 8, MatingInProgress = 16, Evading = 32, PreyEscaped = 64,
        MatingEnded = 128, PairingPartner = 256, HuntSniffing = 512, HuntNoticed = 1024,
        RabbitCourting = 2048, RabbitBonded = 4096,
    }

    public enum RabbitBondStage { None, Attraction, Courting, Bonding, Bonded, Family }

    public readonly struct RabbitBondStatus
    {
        internal RabbitBondStatus(long partnerId, RabbitBondStage stage, int ticksRemaining, int stageDurationTicks,
            bool needsAnotherEncounter, bool needsSharedExperience)
        {
            PartnerId = partnerId;
            Stage = stage;
            TicksRemaining = ticksRemaining;
            StageDurationTicks = stageDurationTicks;
            NeedsAnotherEncounter = needsAnotherEncounter;
            NeedsSharedExperience = needsSharedExperience;
        }

        public long PartnerId { get; }
        public RabbitBondStage Stage { get; }
        public int TicksRemaining { get; }
        public int StageDurationTicks { get; }
        public bool NeedsAnotherEncounter { get; }
        public bool NeedsSharedExperience { get; }
    }

    public enum CreatureHuntStage { Sniffing, Noticed, Pursuing }

    public readonly struct CreatureHuntTiming
    {
        public const int AttackPreparationTicks = 10;
        public const int EscapeConfirmationTicks = 8;
        const int SniffTicks = 3;
        const int NoticeTicks = 3;
        internal CreatureHuntTiming(long hunterId, long preyId, int startTick, int attackReadyTick, int clearTicks,
            Vector2Int preyPosition, bool preyMoved, bool avoidanceCredited)
        {
            HunterId = hunterId;
            PreyId = preyId;
            StartTick = startTick;
            AttackReadyTick = attackReadyTick;
            ClearTicks = clearTicks;
            PreyPosition = preyPosition;
            PreyMoved = preyMoved;
            AvoidanceCredited = avoidanceCredited;
        }

        public long HunterId { get; }
        public long PreyId { get; }
        public int StartTick { get; }
        public int AttackReadyTick { get; }
        public int ClearTicks { get; }
        internal Vector2Int PreyPosition { get; }
        internal bool PreyMoved { get; }
        internal bool AvoidanceCredited { get; }

        public CreatureHuntStage GetStage(int tick)
        {
            var elapsed = tick - StartTick;
            if (elapsed < SniffTicks) return CreatureHuntStage.Sniffing;
            return elapsed < SniffTicks + NoticeTicks ? CreatureHuntStage.Noticed : CreatureHuntStage.Pursuing;
        }

        internal bool ReachedPursuit(int tick) => GetStage(tick - ClearTicks) == CreatureHuntStage.Pursuing;
    }

    public readonly struct CreatureExperienceEvent
    {
        internal CreatureExperienceEvent(CreatureExperienceKind kind, int tick, int experience, int newLevel)
        {
            Kind = kind;
            Tick = tick;
            Experience = experience;
            NewLevel = newLevel;
        }

        public CreatureExperienceKind Kind { get; }
        public int Tick { get; }
        public int Experience { get; }
        public int NewLevel { get; }
    }

    public readonly struct CreatureExperience
    {
        readonly IReadOnlyList<CreatureExperienceEvent> recentEvents;
        internal CreatureExperience(int experience, bool hasForaged, IReadOnlyList<CreatureExperienceEvent> recentEvents)
        {
            Experience = experience;
            HasForaged = hasForaged;
            this.recentEvents = recentEvents;
        }

        public int Experience { get; }
        public int Level => Experience >= 12 ? 3 : Experience >= 5 ? 2 : 1;
        public int NextLevelExperience => Level == 1 ? 5 : Level == 2 ? 12 : 0;
        public float MovementBonus => (Level - 1) * 0.1f;
        public IReadOnlyList<CreatureExperienceEvent> RecentEvents => recentEvents ?? Array.Empty<CreatureExperienceEvent>();
        internal bool HasForaged { get; }
    }

    internal sealed class CreatureProgression
    {
        public const int MatingDurationTicks = 10;
        const int RabbitAttractionTicks = 8;
        const int RabbitCourtingTicks = 36;
        const int RabbitBondingTicks = 72;
        const int RabbitBondedTicks = 32;
        public const int RabbitCourtshipDurationTicks = RabbitAttractionTicks + RabbitCourtingTicks
            + RabbitBondingTicks + RabbitBondedTicks;
        static readonly SpeciesId Rabbit = new SpeciesId("rabbit");
        static readonly SpeciesId Fox = new SpeciesId("fox");
        const int RabbitMaturityTicks = 64;
        const int AttractionMemoryTicks = 120;
        const int SharedMealWindowTicks = 12;
        readonly Dictionary<long, (int Count, int Tick, Vector2Int Position)> rabbitMeals =
            new Dictionary<long, (int, int, Vector2Int)>();
        readonly Dictionary<(long, long), int> rabbitExperiences = new Dictionary<(long, long), int>();
        readonly HashSet<(long, long)> reunitedRabbits = new HashSet<(long, long)>();
        PlayedSpeciesLineage rabbitLineage;
        readonly Dictionary<long, CreatureExperience> creatures = new Dictionary<long, CreatureExperience>();
        readonly List<(long Id, CreatureExperienceKind Kind)> pending = new List<(long, CreatureExperienceKind)>();
        readonly HashSet<long> avoidedAttack = new HashSet<long>();
        readonly Dictionary<long, bool> paired = new Dictionary<long, bool>();
        readonly Dictionary<long, long> observedTargets = new Dictionary<long, long>();
        readonly Dictionary<long, CreatureHuntTiming> hunts = new Dictionary<long, CreatureHuntTiming>();
        readonly HashSet<long> attemptedAttacks = new HashSet<long>();
        readonly Dictionary<long, (long Partner, int StartTick, int LastTick, RabbitBondStage Stage, int StageStartTick)> mating =
            new Dictionary<long, (long, int, int, RabbitBondStage, int)>();
        readonly List<long> interruptedMates = new List<long>();
        readonly HashSet<long> completedMatingAttempts = new HashSet<long>();
        readonly Dictionary<(long Id, CreatureBoardCue Cue), int> cueTicks = new Dictionary<(long, CreatureBoardCue), int>();
        readonly SpeciesRules[] movementRulesByLevel = new SpeciesRules[2];
        SpeciesRules baseMovementRules;
        int currentTick;

        public CreatureProgression(SpeciesId species, bool enableSurvival = false, bool enableRabbitSocial = false)
        {
            Species = species;
            UsesRabbitSocialInteractions = enableRabbitSocial && species == Rabbit;
            Needs = enableSurvival ? new CreatureNeeds() : null;
        }

        internal bool UsesRabbitSocialInteractions { get; }
        internal CreatureNeeds Needs { get; private set; }
        internal void SetLineage(PlayedSpeciesLineage lineage) => rabbitLineage = lineage;
        internal bool IsMature(SpeciesCell cell) => !UsesRabbitSocialInteractions || cell.SpeciesId != Rabbit
            || cell.Age >= RabbitMaturityTicks || rabbitLineage?.ParentRecords.ContainsKey(cell.EntityId) != true;
        public SpeciesId Species { get; }
        public CreatureExperience Get(long id) => creatures.TryGetValue(id, out var progress) ? progress : default;
        public void BeginTick(int tick) => currentTick = tick;

        public IEnumerable<(long EntityId, CreatureBoardCue Cue, int Tick)> CueEventsAfter(int tick)
        {
            foreach (var entry in cueTicks)
                if (entry.Value > tick)
                    yield return (entry.Key.Id, entry.Key.Cue, entry.Value);
        }

        public void ObserveHunt(long hunterId, long preyId)
        {
            if (preyId > 0) observedTargets[hunterId] = preyId;
        }

        internal long GetPursuedPrey(long hunterId) =>
            hunts.TryGetValue(hunterId, out var hunt) && hunt.ClearTicks == 0 ? hunt.PreyId : 0;

        internal HashSet<long> FindActiveFoxPrey(Grid<SpeciesCell> cells)
        {
            var prey = new HashSet<long>();
            if (hunts.Count == 0) return prey;
            var positions = SpeciesPerception.BuildEntityPositionIndex(cells);
            foreach (var hunt in hunts.Values)
                if (hunt.ClearTicks == 0 && hunt.ReachedPursuit(currentTick - 1)
                    && positions.TryGetValue(hunt.HunterId, out var hunter)
                    && cells.GetCell(hunter.x, hunter.y).SpeciesId == Fox)
                    prey.Add(hunt.PreyId);
            return prey;
        }

        public bool TryCompleteAttack(long hunterId, long preyId) =>
            hunts.TryGetValue(hunterId, out var hunt) && hunt.PreyId == preyId && hunt.ClearTicks == 0
            && currentTick >= hunt.AttackReadyTick && attemptedAttacks.Add(hunterId);

        internal bool UsesRabbitCourtship(SpeciesId species) => Species == Rabbit && species == Rabbit;

        public bool CanPair(long parentId, long partnerId) => parentId != partnerId
            && IsAvailableTo(parentId, partnerId) && IsAvailableTo(partnerId, parentId)
            && (!UsesRabbitSocialInteractions || rabbitLineage?.IsCloseRelative(parentId, partnerId) != true);

        bool IsAvailableTo(long id, long partnerId) => !mating.TryGetValue(id, out var entry)
            || entry.Stage == RabbitBondStage.Attraction
            || (entry.Stage != RabbitBondStage.Family && entry.Partner == partnerId);

        internal bool HasRabbitFamily(long id) => mating.TryGetValue(id, out var entry)
            && entry.Stage == RabbitBondStage.Family;

        internal bool CanSeekRabbitMate(SpeciesCell rabbit) => !HasRabbitFamily(rabbit.EntityId) && IsMature(rabbit)
            && !IsTakingCourtshipBreak(rabbit.EntityId);

        internal bool IsTakingCourtshipBreak(long id)
        {
            if (!UsesRabbitSocialInteractions || !mating.TryGetValue(id, out var pair)
                || pair.Stage != RabbitBondStage.Attraction || reunitedRabbits.Contains(PairKey(id, pair.Partner)))
                return false;
            var elapsed = currentTick - pair.StageStartTick;
            var duration = GetRabbitStageDuration(pair.Stage, id, pair.Partner);
            return elapsed >= duration && elapsed < duration + 4;
        }

        internal bool IsWaitingForSharedExperience(long id) => UsesRabbitSocialInteractions
            && mating.TryGetValue(id, out var pair) && pair.Stage == RabbitBondStage.Bonding
            && !rabbitExperiences.ContainsKey(PairKey(id, pair.Partner));

        public bool TryCompleteMating(long parentId, long partnerId)
        {
            if (UsesRabbitCourtship(Species)) return TryAdvanceRabbitCourtship(parentId, partnerId);

            var startTick = currentTick;
            if (mating.TryGetValue(parentId, out var existing))
            {
                if (existing.Partner != partnerId || existing.LastTick == currentTick) return false;
                startTick = existing.StartTick;
            }
            if (mating.TryGetValue(partnerId, out var partner) && partner.Partner != parentId) return false;

            if (currentTick - startTick >= MatingDurationTicks)
            {
                mating.Remove(parentId);
                mating.Remove(partnerId);
                completedMatingAttempts.Add(parentId);
                return true;
            }

            mating[parentId] = (partnerId, startTick, currentTick, RabbitBondStage.None, startTick);
            mating[partnerId] = (parentId, startTick, currentTick, RabbitBondStage.None, startTick);
            return false;
        }

        bool TryAdvanceRabbitCourtship(long parentId, long partnerId)
        {
            if (!CanPair(parentId, partnerId)) return false;
            mating.TryGetValue(parentId, out var existing);
            mating.TryGetValue(partnerId, out var other);
            if ((existing.Partner > 0 && existing.LastTick == currentTick)
                || (other.Partner > 0 && other.LastTick == currentTick))
                return false;

            if (existing.Partner != partnerId)
            {
                EndPair(parentId);
                EndPair(partnerId);
                SetRabbitPair(parentId, partnerId, RabbitBondStage.Attraction, currentTick, currentTick);
                return false;
            }

            var stage = existing.Stage;
            var stageStart = existing.StageStartTick;
            var key = PairKey(parentId, partnerId);
            if (UsesRabbitSocialInteractions && stage == RabbitBondStage.Attraction && currentTick - existing.LastTick > 1)
                reunitedRabbits.Add(key);
            var ready = currentTick - stageStart >= GetRabbitStageDuration(stage, parentId, partnerId)
                && (!UsesRabbitSocialInteractions
                    || (stage != RabbitBondStage.Attraction || reunitedRabbits.Contains(key))
                    && (stage != RabbitBondStage.Bonding || rabbitExperiences.ContainsKey(key)));
            var canMate = ready && stage == RabbitBondStage.Bonded;
            if (ready && !canMate)
            {
                stage++;
                stageStart = currentTick;
                if (stage == RabbitBondStage.Courting)
                    cueTicks[(parentId, CreatureBoardCue.RabbitCourting)] = currentTick;
                if (stage == RabbitBondStage.Bonded)
                    cueTicks[(parentId, CreatureBoardCue.RabbitBonded)] = currentTick;
            }

            SetRabbitPair(parentId, partnerId, stage, existing.StartTick, stageStart);
            if (canMate) completedMatingAttempts.Add(parentId);
            return canMate;
        }

        void SetRabbitPair(long firstId, long secondId, RabbitBondStage stage, int start, int stageStart)
        {
            mating[firstId] = (secondId, start, currentTick, stage, stageStart);
            mating[secondId] = (firstId, start, currentTick, stage, stageStart);
        }

        void EndPair(long id)
        {
            if (!mating.TryGetValue(id, out var pair)) return;
            mating.Remove(id);
            mating.Remove(pair.Partner);
            reunitedRabbits.Remove(PairKey(id, pair.Partner));
            rabbitExperiences.Remove(PairKey(id, pair.Partner));
        }

        static (long, long) PairKey(long first, long second) => first < second ? (first, second) : (second, first);

        int GetRabbitStageDuration(RabbitBondStage stage, long first, long second)
        {
            if (!UsesRabbitSocialInteractions)
                return stage switch
                {
                    RabbitBondStage.Attraction => RabbitAttractionTicks,
                    RabbitBondStage.Courting => RabbitCourtingTicks,
                    RabbitBondStage.Bonding => RabbitBondingTicks,
                    RabbitBondStage.Bonded => RabbitBondedTicks,
                    _ => 0,
                };
            var ticks = stage switch
            {
                RabbitBondStage.Attraction => 8,
                RabbitBondStage.Courting => 24,
                RabbitBondStage.Bonding => 38,
                RabbitBondStage.Bonded => 22,
                _ => 0,
            };
            return rabbitLineage?.GetMutualAffection(first, second) > 0 ? ticks * 4 / 5 : ticks;
        }

        internal bool TryGetRabbitBond(long id, out RabbitBondStatus bond)
        {
            bond = default;
            if (!mating.TryGetValue(id, out var pair) || pair.Stage == RabbitBondStage.None) return false;
            var duration = GetRabbitStageDuration(pair.Stage, id, pair.Partner);
            var key = PairKey(id, pair.Partner);
            bond = new RabbitBondStatus(pair.Partner, pair.Stage,
                Math.Max(0, duration - (currentTick - pair.StageStartTick)), duration,
                UsesRabbitSocialInteractions && pair.Stage == RabbitBondStage.Attraction && !reunitedRabbits.Contains(key),
                UsesRabbitSocialInteractions && pair.Stage == RabbitBondStage.Bonding && !rabbitExperiences.ContainsKey(key));
            return true;
        }

        public bool TryGetMatingElapsedTicks(long id, out int elapsedTicks)
        {
            elapsedTicks = 0;
            if (!mating.TryGetValue(id, out var timer) || timer.Stage == RabbitBondStage.Family) return false;
            elapsedTicks = currentTick - timer.StartTick;
            return true;
        }

        public void ObservePairing(long firstId, long secondId)
        {
            if (firstId <= 0 || secondId <= 0 || firstId == secondId) return;
            if (mating.TryGetValue(firstId, out var pair) && pair.Partner == secondId
                && pair.Stage == RabbitBondStage.Bonded)
                SetRabbitPair(firstId, secondId, RabbitBondStage.Family, pair.StartTick, currentTick);
            paired[firstId] = true;
            paired.TryAdd(secondId, false);
        }

        public bool TryGetHunt(long creatureId, out CreatureHuntTiming result)
        {
            if (hunts.TryGetValue(creatureId, out result)) return true;
            foreach (var hunt in hunts.Values)
            {
                if (hunt.PreyId != creatureId) continue;
                if (result.HunterId == 0 || hunt.ClearTicks < result.ClearTicks
                    || (hunt.ClearTicks == result.ClearTicks && hunt.HunterId < result.HunterId))
                    result = hunt;
            }
            return result.HunterId > 0;
        }

        public CreatureBoardCue GetRecentCues(long id, int tick)
        {
            var cues = CreatureBoardCue.None;
            if (IsRecent(CreatureBoardCue.Pairing) || IsRecent(CreatureBoardCue.PairingPartner)) cues |= CreatureBoardCue.Pairing;
            if (IsRecent(CreatureBoardCue.Escape)) cues |= CreatureBoardCue.Escape;
            if (IsRecent(CreatureBoardCue.LevelUp)) cues |= CreatureBoardCue.LevelUp;
            if (IsRecent(CreatureBoardCue.PreyEscaped)) cues |= CreatureBoardCue.PreyEscaped;
            if (hunts.TryGetValue(id, out var hunt) && hunt.ClearTicks == 0)
            {
                cues |= CreatureBoardCue.Pursuit;
                cues |= hunt.GetStage(tick) switch
                {
                    CreatureHuntStage.Sniffing => CreatureBoardCue.HuntSniffing,
                    CreatureHuntStage.Noticed => CreatureBoardCue.HuntNoticed,
                    _ => CreatureBoardCue.None,
                };
            }
            if (mating.TryGetValue(id, out var pair) && pair.Stage != RabbitBondStage.Family
                && (pair.Stage == RabbitBondStage.None || pair.LastTick == tick))
                cues |= CreatureBoardCue.MatingInProgress;
            if (TryGetHunt(id, out hunt) && hunt.PreyId == id && hunt.ClearTicks > 0) cues |= CreatureBoardCue.Evading;
            return cues;

            bool IsRecent(CreatureBoardCue cue) => cueTicks.TryGetValue((id, cue), out var occurred)
                && tick >= occurred && tick - occurred < 12;
        }

        public void ClearBoardEvents()
        {
            hunts.Clear();
            observedTargets.Clear();
            attemptedAttacks.Clear();
            interruptedMates.Clear();
            foreach (var pair in mating)
                if (pair.Value.Stage <= RabbitBondStage.Attraction) interruptedMates.Add(pair.Key);
            foreach (var id in interruptedMates) EndPair(id);
            foreach (var id in new List<long>(rabbitMeals.Keys))
            {
                var meal = rabbitMeals[id];
                rabbitMeals[id] = (meal.Count, -SharedMealWindowTicks - 1, default);
            }
            completedMatingAttempts.Clear();
            cueTicks.Clear();
        }

        public void RecordAvoidedAttack(SpeciesCell creature, long hunterId)
        {
            if (hunts.TryGetValue(hunterId, out var hunt) && hunt.PreyId == creature.EntityId && hunt.AvoidanceCredited)
                return;
            if (creature.SpeciesId == Species && avoidedAttack.Add(creature.EntityId))
                pending.Add((creature.EntityId, CreatureExperienceKind.AvoidedAttack));
        }

        public void RecordLitter(SpeciesCell parent, long mateId)
        {
            if (!parent.IsCreature || parent.SpeciesId != Species) return;
            pending.Add((parent.EntityId, CreatureExperienceKind.Litter));
            if (mateId > 0 && mateId != parent.EntityId) pending.Add((mateId, CreatureExperienceKind.Litter));
        }

        public void CompleteTick(Grid<SpeciesCell> source, Grid<SpeciesCell> cells,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules, int tick, SpeciesSimulationMetrics metrics = null,
            SecondWind secondWind = null)
        {
            foreach (var position in cells.Topology.PlayableCoordinates)
            {
                var creature = cells.GetCell(position.x, position.y);
                if (creature.IsCreature && creature.SpeciesId == Species
                    && creature.FoodEaten > 0 && !Get(creature.EntityId).HasForaged)
                    Award(creature.EntityId, CreatureExperienceKind.FirstForage, 2, tick);
            }

            UpdateHunts(source, cells, rules, tick, metrics, secondWind);
            attemptedAttacks.Clear();
            interruptedMates.Clear();
            foreach (var pair in mating)
                if (pair.Value.Stage <= RabbitBondStage.Attraction
                    && tick - pair.Value.LastTick > (UsesRabbitSocialInteractions ? AttractionMemoryTicks : 0))
                    interruptedMates.Add(pair.Key);
            foreach (var id in interruptedMates) EndPair(id);
            foreach (var pair in paired)
                cueTicks[(pair.Key, pair.Value ? CreatureBoardCue.Pairing : CreatureBoardCue.PairingPartner)] = tick;
            foreach (var id in completedMatingAttempts)
                if (!paired.ContainsKey(id)) cueTicks[(id, CreatureBoardCue.MatingEnded)] = tick;
            completedMatingAttempts.Clear();
            foreach (var entry in pending)
                Award(entry.Id, entry.Kind, entry.Kind == CreatureExperienceKind.Litter ? 4 : 3, tick);
            pending.Clear();
            avoidedAttack.Clear();
            paired.Clear();
        }

        internal void ReleaseMissingRabbitPartners(Grid<SpeciesCell> cells, RabbitBurrows shelters)
        {
            if (!UsesRabbitCourtship(Species) || mating.Count == 0) return;
            var living = new HashSet<long>();
            foreach (var position in cells.Topology.PlayableCoordinates)
            {
                var cell = cells.GetCell(position.x, position.y);
                if (cell.IsCreature && cell.SpeciesId == Species) living.Add(cell.EntityId);
            }
            shelters?.AddHiddenOccupantIds(living);

            interruptedMates.Clear();
            foreach (var pair in mating)
                if (!living.Contains(pair.Key)) interruptedMates.Add(pair.Key);
            foreach (var id in interruptedMates) EndPair(id);
        }

        internal void ObserveRabbitInteractions(Grid<SpeciesCell> cells, RabbitBurrows shelters)
        {
            if (!UsesRabbitSocialInteractions) return;
            var surface = new Dictionary<long, Vector2Int>();
            foreach (var position in cells.Topology.PlayableCoordinates)
            {
                var cell = cells.GetCell(position.x, position.y);
                if (!cell.IsCreature || cell.SpeciesId != Rabbit) continue;
                surface[cell.EntityId] = position;
                rabbitMeals.TryGetValue(cell.EntityId, out var meal);
                if (cell.FoodEaten > meal.Count) rabbitMeals[cell.EntityId] = (cell.FoodEaten, currentTick, position);
            }

            foreach (var entry in mating)
            {
                var first = entry.Key;
                var second = entry.Value.Partner;
                if (first >= second || entry.Value.Stage is RabbitBondStage.Attraction or RabbitBondStage.Family) continue;
                if (shelters?.AreShelteringTogether(first, second) == true)
                    RecordRabbitExperience(first, second, CreatureAffectionEvent.ShelteredTogether, 4);
                if (!surface.TryGetValue(first, out var a) || !surface.TryGetValue(second, out var b)
                    || Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y - b.y)) > 2)
                    continue;
                var firstState = cells.GetCell(a.x, a.y).BehaviorState;
                var secondState = cells.GetCell(b.x, b.y).BehaviorState;
                if (firstState == SpeciesBehaviorState.Threatened || secondState == SpeciesBehaviorState.Threatened) continue;
                if (rabbitMeals.TryGetValue(first, out var firstMeal) && currentTick - firstMeal.Tick <= SharedMealWindowTicks
                    && rabbitMeals.TryGetValue(second, out var secondMeal) && currentTick - secondMeal.Tick <= SharedMealWindowTicks
                    && Math.Max(Math.Abs(firstMeal.Position.x - secondMeal.Position.x),
                        Math.Abs(firstMeal.Position.y - secondMeal.Position.y)) <= 2)
                    RecordRabbitExperience(first, second, CreatureAffectionEvent.SharedMeal, 1);
                if (firstState is SpeciesBehaviorState.Resting or SpeciesBehaviorState.Sleeping
                    && secondState is SpeciesBehaviorState.Resting or SpeciesBehaviorState.Sleeping)
                    RecordRabbitExperience(first, second, CreatureAffectionEvent.RestedTogether, 2);
            }
        }

        void RecordRabbitExperience(long first, long second, CreatureAffectionEvent experience, int bit)
        {
            var key = PairKey(first, second);
            rabbitExperiences.TryGetValue(key, out var recorded);
            if ((recorded & bit) != 0) return;
            rabbitExperiences[key] = recorded | bit;
            rabbitLineage?.RecordSharedExperience(first, second, experience);
        }

        void UpdateHunts(Grid<SpeciesCell> source, Grid<SpeciesCell> cells, IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            int tick, SpeciesSimulationMetrics metrics, SecondWind secondWind)
        {
            if (observedTargets.Count == 0 && hunts.Count == 0) return;
            var positions = SpeciesPerception.BuildEntityPositionIndex(cells);
            var hunters = new SortedSet<long>(hunts.Keys);
            hunters.UnionWith(observedTargets.Keys);
            var credited = new HashSet<long>();
            IReadOnlyDictionary<long, Vector2Int> sourcePositions = null;
            foreach (var hunterId in hunters)
            {
                hunts.TryGetValue(hunterId, out var previous);
                var isPursuing = observedTargets.TryGetValue(hunterId, out var preyId);
                if (!isPursuing) preyId = previous.PreyId;
                if (!positions.TryGetValue(hunterId, out var hunterPosition)
                    || !positions.TryGetValue(preyId, out var preyPosition))
                {
                    hunts.Remove(hunterId);
                    continue;
                }

                var samePair = previous.PreyId == preyId;
                var moved = samePair && (previous.PreyMoved || !previous.PreyPosition.Equals(preyPosition));
                if (!samePair)
                {
                    sourcePositions ??= SpeciesPerception.BuildEntityPositionIndex(source);
                    moved = sourcePositions.TryGetValue(preyId, out var before) && !before.Equals(preyPosition);
                }
                var usedAvoidance = (samePair && previous.AvoidanceCredited) || avoidedAttack.Contains(preyId);
                var startTick = samePair ? previous.StartTick : tick;
                var hunter = cells.GetCell(hunterPosition.x, hunterPosition.y);
                var prey = cells.GetCell(preyPosition.x, preyPosition.y);
                if (isPursuing)
                {
                    if (!samePair)
                        metrics?.RecordActionCue(SimulationActionKind.PursuitStarted, preyPosition.x, preyPosition.y, prey, hunter);
                    var attackReadyTick = samePair && previous.ClearTicks == 0 && !attemptedAttacks.Contains(hunterId)
                        ? previous.AttackReadyTick : tick + CreatureHuntTiming.AttackPreparationTicks;
                    hunts[hunterId] = new CreatureHuntTiming(hunterId, preyId, startTick, attackReadyTick, 0,
                        preyPosition, moved, usedAvoidance);
                    continue;
                }

                if (!moved || !rules.TryGetValue(hunter.SpeciesId, out var hunterRules)
                    || cells.GetDistance(hunterPosition.x, hunterPosition.y, preyPosition.x, preyPosition.y) <= hunterRules.Awareness.VisionRange
                    || SpeciesPerception.IsInAttackRange(cells, hunterPosition.x, hunterPosition.y, preyPosition.x, preyPosition.y,
                        hunterRules.AttackPattern))
                {
                    hunts.Remove(hunterId);
                    continue;
                }

                var clearTicks = previous.ClearTicks + 1;
                if (clearTicks < CreatureHuntTiming.EscapeConfirmationTicks)
                {
                    hunts[hunterId] = new CreatureHuntTiming(hunterId, preyId, startTick, previous.AttackReadyTick,
                        clearTicks, preyPosition, moved, usedAvoidance);
                    continue;
                }
                hunts.Remove(hunterId);
                if (hunter.SpeciesId == Species) cueTicks[(hunterId, CreatureBoardCue.PreyEscaped)] = tick;
                if (prey.SpeciesId == Species)
                {
                    cueTicks[(preyId, CreatureBoardCue.Escape)] = tick;
                    if (!usedAvoidance && credited.Add(preyId)) pending.Add((preyId, CreatureExperienceKind.EscapedPursuit));
                    // Judge the chase at its last tracked tick. Time spent clear cannot qualify it.
                    if (prey.SpeciesId == Rabbit && hunter.SpeciesId == Fox && previous.ReachedPursuit(tick - 1))
                        secondWind?.Consider(prey, preyPosition, SecondWindEscapeKind.OpenGround);
                }
            }
            observedTargets.Clear();
        }

        void Award(long id, CreatureExperienceKind kind, int amount, int tick)
        {
            var previous = Get(id);
            var experience = Math.Min(12, previous.Experience + amount);
            var hasForaged = previous.HasForaged || kind == CreatureExperienceKind.FirstForage;
            var updated = new CreatureExperience(experience, hasForaged, previous.RecentEvents);
            if (experience > previous.Experience)
            {
                var oldEvents = previous.RecentEvents;
                var recent = new CreatureExperienceEvent[Math.Min(3, oldEvents.Count + 1)];
                recent[0] = new CreatureExperienceEvent(kind, tick, experience - previous.Experience,
                    updated.Level > previous.Level ? updated.Level : 0);
                if (updated.Level > previous.Level) cueTicks[(id, CreatureBoardCue.LevelUp)] = tick;
                for (var index = 1; index < recent.Length; index++) recent[index] = oldEvents[index - 1];
                updated = new CreatureExperience(experience, hasForaged, Array.AsReadOnly(recent));
            }
            creatures[id] = updated;
        }

        public SpeciesRules GetMovementRules(SpeciesCell creature, SpeciesRules rules)
        {
            var progress = Get(creature.EntityId);
            if (progress.Level == 1) return rules;
            if (!ReferenceEquals(baseMovementRules, rules))
            {
                baseMovementRules = rules;
                Array.Clear(movementRulesByLevel, 0, movementRulesByLevel.Length);
            }
            return movementRulesByLevel[progress.Level - 2] ??= SpeciesAttributeRegistry.Apply(rules,
                new SpeciesUpgradeModifier(SpeciesAttributeIds.MovementSpeed, progress.MovementBonus));
        }

        public CreatureProgression Copy()
        {
            var copy = new CreatureProgression(Species, enableRabbitSocial: UsesRabbitSocialInteractions)
            {
                currentTick = currentTick,
                Needs = Needs?.Copy(),
            };
            foreach (var creature in creatures) copy.creatures.Add(creature.Key, creature.Value);
            foreach (var hunt in hunts) copy.hunts.Add(hunt.Key, hunt.Value);
            foreach (var pair in mating) copy.mating.Add(pair.Key, pair.Value);
            foreach (var meal in rabbitMeals) copy.rabbitMeals.Add(meal.Key, meal.Value);
            foreach (var experience in rabbitExperiences) copy.rabbitExperiences.Add(experience.Key, experience.Value);
            copy.reunitedRabbits.UnionWith(reunitedRabbits);
            foreach (var cue in cueTicks) copy.cueTicks.Add(cue.Key, cue.Value);
            return copy;
        }

        public void AppendFingerprint(StringBuilder key, long id, Dictionary<long, int> labels)
        {
            var label = labels[id];
            Needs?.AppendFingerprint(key, id, label);
            if (rabbitMeals.TryGetValue(id, out var meal))
                key.Append(FormattableString.Invariant($"rabbit-meal:{label},{meal.Count},{meal.Tick},{meal.Position.x},{meal.Position.y}|"));
            if (hunts.TryGetValue(id, out var hunt))
                key.Append(FormattableString.Invariant($"hunt:{label},{labels[hunt.PreyId]},{hunt.StartTick},{hunt.AttackReadyTick},{hunt.ClearTicks},{hunt.PreyPosition.x},{hunt.PreyPosition.y},{hunt.PreyMoved},{hunt.AvoidanceCredited}|"));
            if (mating.TryGetValue(id, out var pair) && labels.TryGetValue(pair.Partner, out var partnerLabel))
            {
                key.Append(FormattableString.Invariant($"mating:{label},{partnerLabel},{pair.StartTick},{pair.LastTick}|"));
                if (pair.Stage != RabbitBondStage.None)
                {
                    key.Append(FormattableString.Invariant($"rabbit-bond:{pair.Stage},{pair.StageStartTick}|"));
                    var socialPair = PairKey(id, pair.Partner);
                    if (UsesRabbitSocialInteractions)
                    {
                        rabbitExperiences.TryGetValue(socialPair, out var experiences);
                        key.Append(FormattableString.Invariant($"rabbit-social:{reunitedRabbits.Contains(socialPair)},{experiences}|"));
                    }
                }
            }
            if (!creatures.TryGetValue(id, out var progress)) return;
            key.Append(FormattableString.Invariant($"experience:{label},{progress.Experience},{progress.HasForaged}|"));
            foreach (var entry in progress.RecentEvents)
                key.Append(FormattableString.Invariant($"event:{entry.Kind},{entry.Tick},{entry.Experience},{entry.NewLevel}|"));
        }
    }
}
