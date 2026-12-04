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
        readonly Dictionary<long, CreatureExperience> creatures = new Dictionary<long, CreatureExperience>();
        readonly List<(long Id, CreatureExperienceKind Kind)> pending = new List<(long, CreatureExperienceKind)>();
        readonly HashSet<long> avoidedAttack = new HashSet<long>();
        readonly Dictionary<long, bool> paired = new Dictionary<long, bool>();
        readonly Dictionary<long, long> observedTargets = new Dictionary<long, long>();
        readonly Dictionary<long, CreatureHuntTiming> hunts = new Dictionary<long, CreatureHuntTiming>();
        readonly HashSet<long> attemptedAttacks = new HashSet<long>();
        readonly Dictionary<long, (long Partner, int StartTick, int LastTick)> mating =
            new Dictionary<long, (long, int, int)>();
        readonly List<long> interruptedMates = new List<long>();
        readonly HashSet<long> completedMatingAttempts = new HashSet<long>();
        readonly Dictionary<(long Id, CreatureBoardCue Cue), int> cueTicks = new Dictionary<(long, CreatureBoardCue), int>();
        readonly SpeciesRules[] movementRulesByLevel = new SpeciesRules[2];
        SpeciesRules baseMovementRules;
        int currentTick;

        public CreatureProgression(SpeciesId species) => Species = species;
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

        public bool TryCompleteAttack(long hunterId, long preyId) =>
            hunts.TryGetValue(hunterId, out var hunt) && hunt.PreyId == preyId && hunt.ClearTicks == 0
            && currentTick >= hunt.AttackReadyTick && attemptedAttacks.Add(hunterId);

        public bool CanPair(long parentId, long partnerId) =>
            (!mating.TryGetValue(parentId, out var parent) || parent.Partner == partnerId)
            && (!mating.TryGetValue(partnerId, out var partner) || partner.Partner == parentId);

        public bool TryCompleteMating(long parentId, long partnerId)
        {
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

            mating[parentId] = (partnerId, startTick, currentTick);
            mating[partnerId] = (parentId, startTick, currentTick);
            return false;
        }

        public bool TryGetMatingElapsedTicks(long id, out int elapsedTicks)
        {
            elapsedTicks = 0;
            if (!mating.TryGetValue(id, out var timer)) return false;
            elapsedTicks = currentTick - timer.StartTick;
            return true;
        }

        public void ObservePairing(long firstId, long secondId)
        {
            if (firstId <= 0 || secondId <= 0 || firstId == secondId) return;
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
            if (mating.ContainsKey(id)) cues |= CreatureBoardCue.MatingInProgress;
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
            mating.Clear();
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
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules, int tick)
        {
            foreach (var position in cells.Topology.PlayableCoordinates)
            {
                var creature = cells.GetCell(position.x, position.y);
                if (creature.IsCreature && creature.SpeciesId == Species
                    && creature.FoodEaten > 0 && !Get(creature.EntityId).HasForaged)
                    Award(creature.EntityId, CreatureExperienceKind.FirstForage, 2, tick);
            }

            UpdateHunts(source, cells, rules, tick);
            attemptedAttacks.Clear();
            interruptedMates.Clear();
            foreach (var pair in mating)
                if (pair.Value.LastTick != tick) interruptedMates.Add(pair.Key);
            foreach (var id in interruptedMates) mating.Remove(id);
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

        void UpdateHunts(Grid<SpeciesCell> source, Grid<SpeciesCell> cells, IReadOnlyDictionary<SpeciesId, SpeciesRules> rules, int tick)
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
            var copy = new CreatureProgression(Species) { currentTick = currentTick };
            foreach (var creature in creatures) copy.creatures.Add(creature.Key, creature.Value);
            foreach (var hunt in hunts) copy.hunts.Add(hunt.Key, hunt.Value);
            foreach (var pair in mating) copy.mating.Add(pair.Key, pair.Value);
            foreach (var cue in cueTicks) copy.cueTicks.Add(cue.Key, cue.Value);
            return copy;
        }

        public void AppendFingerprint(StringBuilder key, long id, Dictionary<long, int> labels)
        {
            var label = labels[id];
            if (hunts.TryGetValue(id, out var hunt))
                key.Append(FormattableString.Invariant($"hunt:{label},{labels[hunt.PreyId]},{hunt.StartTick},{hunt.AttackReadyTick},{hunt.ClearTicks},{hunt.PreyPosition.x},{hunt.PreyPosition.y},{hunt.PreyMoved},{hunt.AvoidanceCredited}|"));
            if (mating.TryGetValue(id, out var pair) && labels.TryGetValue(pair.Partner, out var partnerLabel))
                key.Append(FormattableString.Invariant($"mating:{label},{partnerLabel},{pair.StartTick},{pair.LastTick}|"));
            if (!creatures.TryGetValue(id, out var progress)) return;
            key.Append(FormattableString.Invariant($"experience:{label},{progress.Experience},{progress.HasForaged}|"));
            foreach (var entry in progress.RecentEvents)
                key.Append(FormattableString.Invariant($"event:{entry.Kind},{entry.Tick},{entry.Experience},{entry.NewLevel}|"));
        }
    }
}
