using System;
using System.Collections.Generic;
using System.Text;

namespace SaltyGame
{
    public enum CreatureKinship { None, Parent, Offspring, Sibling, ParentsSibling, SiblingsOffspring }
    public enum CreatureAffectionEvent { None, Paired, ShelterDenied, SharedMeal, RestedTogether, ShelteredTogether }

    public readonly struct CreatureRelationship
    {
        internal CreatureRelationship(long otherId, CreatureKinship kinship, bool isMate, int affection,
            CreatureAffectionEvent lastEvent, int lastEventTick)
        {
            OtherId = otherId;
            Kinship = kinship;
            IsMate = isMate;
            Affection = affection;
            LastEvent = lastEvent;
            LastEventTick = lastEventTick;
        }

        public long OtherId { get; }
        public CreatureKinship Kinship { get; }
        public bool IsMate { get; }
        public int Affection { get; }
        public CreatureAffectionEvent LastEvent { get; }
        public int LastEventTick { get; }
    }

    // Keep deceased parents in the family tree of the species played on this journey.
    internal sealed class PlayedSpeciesLineage
    {
        readonly Dictionary<long, (long Parent, long Mate)> parents;
        readonly Dictionary<long, Dictionary<long, CreatureRelationship>> bonds =
            new Dictionary<long, Dictionary<long, CreatureRelationship>>();
        int currentTick;

        public SpeciesId Species { get; }
        internal IReadOnlyDictionary<long, (long Parent, long Mate)> ParentRecords => parents;

        public PlayedSpeciesLineage(SpeciesId species) : this(species, new Dictionary<long, (long, long)>()) { }

        PlayedSpeciesLineage(SpeciesId species, Dictionary<long, (long, long)> parents)
        {
            Species = species;
            this.parents = parents;
        }

        public void RecordBirth(long childId, long parentId, long mateId)
        {
            parents.Add(childId, (parentId, mateId));
        }

        public void BeginTick(int tick) => currentTick = tick;

        public void RecordPairing(long parentId, long mateId)
        {
            ChangeAffection(parentId, mateId, CreatureAffectionEvent.Paired);
            ChangeAffection(mateId, parentId, CreatureAffectionEvent.Paired);
        }

        public void RecordShelterDenied(long seekerId, long ownerId) =>
            ChangeAffection(seekerId, ownerId, CreatureAffectionEvent.ShelterDenied);

        internal bool IsCloseRelative(long first, long second) =>
            GetKinship(first, second) is CreatureKinship.Parent or CreatureKinship.Offspring or CreatureKinship.Sibling;

        internal int GetMutualAffection(long first, long second) => Math.Min(GetAffection(first, second), GetAffection(second, first));

        int GetAffection(long first, long second) => bonds.TryGetValue(first, out var known)
            && known.TryGetValue(second, out var bond) ? bond.Affection : 0;

        internal void RecordSharedExperience(long first, long second, CreatureAffectionEvent experience)
        {
            ChangeAffection(first, second, experience);
            ChangeAffection(second, first, experience);
        }

        void ChangeAffection(long observerId, long otherId, CreatureAffectionEvent reason)
        {
            if (observerId <= 0 || otherId <= 0 || observerId == otherId) return;
            if (!bonds.TryGetValue(observerId, out var known))
            {
                known = new Dictionary<long, CreatureRelationship>();
                bonds.Add(observerId, known);
            }
            known.TryGetValue(otherId, out var previous);
            if (previous.LastEvent == reason && currentTick - previous.LastEventTick <
                (reason == CreatureAffectionEvent.ShelterDenied ? 25 : 1))
                return;

            var paired = reason == CreatureAffectionEvent.Paired;
            known[otherId] = new CreatureRelationship(otherId, CreatureKinship.None, paired || previous.IsMate,
                Math.Max(-3, Math.Min(3, previous.Affection + (reason == CreatureAffectionEvent.ShelterDenied ? -1 : 1))),
                reason, currentTick);
        }

        public IReadOnlyList<CreatureRelationship> GetRelationships(long creatureId)
        {
            if (creatureId <= 0) return Array.Empty<CreatureRelationship>();
            bonds.TryGetValue(creatureId, out var known);
            var candidates = new SortedSet<long>();
            if (known != null) candidates.UnionWith(known.Keys);
            foreach (var entry in parents)
            {
                candidates.Add(entry.Key);
                candidates.Add(entry.Value.Parent);
                candidates.Add(entry.Value.Mate);
            }
            candidates.Remove(0);
            candidates.Remove(creatureId);
            var result = new List<CreatureRelationship>();
            foreach (var id in candidates)
            {
                var kinship = GetKinship(creatureId, id);
                if (known != null && known.TryGetValue(id, out var bond))
                    result.Add(new CreatureRelationship(id, kinship, bond.IsMate, bond.Affection, bond.LastEvent, bond.LastEventTick));
                else if (kinship != CreatureKinship.None)
                    result.Add(new CreatureRelationship(id, kinship, false, 0, CreatureAffectionEvent.None, 0));
            }
            result.Sort((left, right) =>
            {
                var byTime = right.LastEventTick.CompareTo(left.LastEventTick);
                return byTime != 0 ? byTime : left.OtherId.CompareTo(right.OtherId);
            });
            return result.AsReadOnly();
        }

        CreatureKinship GetKinship(long creatureId, long otherId)
        {
            parents.TryGetValue(creatureId, out var ownParents);
            parents.TryGetValue(otherId, out var otherParents);
            if (ContainsParent(ownParents, otherId)) return CreatureKinship.Parent;
            if (ContainsParent(otherParents, creatureId)) return CreatureKinship.Offspring;
            if (ShareParent(ownParents, otherParents)) return CreatureKinship.Sibling;
            if (IsSiblingOfParent(ownParents, otherParents)) return CreatureKinship.ParentsSibling;
            if (IsSiblingOfParent(otherParents, ownParents)) return CreatureKinship.SiblingsOffspring;
            return CreatureKinship.None;
        }

        bool IsSiblingOfParent((long Parent, long Mate) childParents, (long Parent, long Mate) siblingParents) =>
            (parents.TryGetValue(childParents.Parent, out var first) && ShareParent(first, siblingParents))
            || (parents.TryGetValue(childParents.Mate, out var second) && ShareParent(second, siblingParents));

        static bool ShareParent((long Parent, long Mate) first, (long Parent, long Mate) second) =>
            ContainsParent(first, second.Parent) || ContainsParent(first, second.Mate);

        static bool ContainsParent((long Parent, long Mate) parents, long id) =>
            id > 0 && (parents.Parent == id || parents.Mate == id);

        public bool IsDescendant(long rabbitId, long ancestorId)
        {
            if (rabbitId <= 0 || ancestorId <= 0 || rabbitId == ancestorId
                || !parents.TryGetValue(rabbitId, out var directParents))
            {
                return false;
            }

            var pending = new Stack<(long Parent, long Mate)>();
            var visited = new HashSet<long>();
            pending.Push(directParents);
            while (pending.Count > 0)
            {
                var (parentId, mateId) = pending.Pop();
                if (parentId == ancestorId || mateId == ancestorId)
                {
                    return true;
                }

                if (visited.Add(parentId) && parents.TryGetValue(parentId, out var parentAncestors))
                {
                    pending.Push(parentAncestors);
                }

                if (visited.Add(mateId) && parents.TryGetValue(mateId, out var mateAncestors))
                {
                    pending.Push(mateAncestors);
                }
            }

            return false;
        }

        public PlayedSpeciesLineage Copy()
        {
            var copy = new PlayedSpeciesLineage(Species, new Dictionary<long, (long, long)>(parents));
            foreach (var entry in bonds)
                copy.bonds.Add(entry.Key, new Dictionary<long, CreatureRelationship>(entry.Value));
            return copy;
        }

        internal void AddBondIdsTo(SortedSet<long> ids)
        {
            foreach (var entry in bonds)
            {
                ids.Add(entry.Key);
                ids.UnionWith(entry.Value.Keys);
            }
        }

        internal void AppendBondFingerprint(StringBuilder key, long id, Dictionary<long, int> labels)
        {
            if (!bonds.TryGetValue(id, out var known)) return;
            foreach (var otherId in new SortedSet<long>(known.Keys))
            {
                var bond = known[otherId];
                key.Append(FormattableString.Invariant(
                    $"bond:{labels[id]},{labels[otherId]},{bond.IsMate},{bond.Affection},{bond.LastEvent},{bond.LastEventTick}|"));
            }
        }
    }
}
