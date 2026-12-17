using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace SaltyGame
{
    internal sealed class RabbitBurrows
    {
        internal static readonly SpeciesId Rabbit = new SpeciesId("rabbit");
        static readonly SpeciesId Fox = new SpeciesId("fox");
        static readonly GridPattern Neighbors = GridPatternTemplates.CreateMooreRange(1);
        const int DigEnergy = 24;
        const int Lifetime = 200;

        sealed class Burrow
        {
            public long Owner;
            public int X;
            public int Y;
            public int Expires;
            public readonly List<SpeciesCell> Occupants = new List<SpeciesCell>();
        }

        readonly List<Burrow> burrows = new List<Burrow>();
        readonly HashSet<long> diggers = new HashSet<long>();

        public int HiddenCount
        {
            get
            {
                var count = 0;
                foreach (var burrow in burrows) count += burrow.Occupants.Count;
                return count;
            }
        }

        public RabbitBurrows Copy()
        {
            var copy = new RabbitBurrows();
            copy.diggers.UnionWith(diggers);
            foreach (var burrow in burrows)
            {
                var entry = new Burrow { Owner = burrow.Owner, X = burrow.X, Y = burrow.Y, Expires = burrow.Expires };
                entry.Occupants.AddRange(burrow.Occupants);
                copy.burrows.Add(entry);
            }
            return copy;
        }

        internal bool AreShelteringTogether(long first, long second)
        {
            foreach (var burrow in burrows)
            {
                var sawFirst = false;
                var sawSecond = false;
                foreach (var rabbit in burrow.Occupants)
                {
                    sawFirst |= rabbit.EntityId == first;
                    sawSecond |= rabbit.EntityId == second;
                }
                if (sawFirst && sawSecond) return true;
            }
            return false;
        }

        internal void AddHiddenOccupantIds(HashSet<long> occupants)
        {
            foreach (var burrow in burrows)
                foreach (var rabbit in burrow.Occupants)
                    occupants.Add(rabbit.EntityId);
        }

        internal void AddHiddenOccupantsTo(List<SpeciesCell> occupants)
        {
            foreach (var burrow in burrows) occupants.AddRange(burrow.Occupants);
        }

        internal bool TryApplySecondWind(SecondWindRefund refund, int energyLimit)
        {
            foreach (var burrow in burrows)
            {
                if (burrow.X != refund.Location.x || burrow.Y != refund.Location.y) continue;
                var index = burrow.Occupants.FindIndex(rabbit => rabbit.EntityId == refund.RabbitId);
                if (index < 0) return false;
                burrow.Occupants[index] = SecondWind.RestoreEnergy(burrow.Occupants[index], refund.EnergyGained, energyLimit);
                return true;
            }
            return false;
        }

        public int[] CopyCellIndices(int width, bool occupiedOnly = false)
        {
            var result = new List<int>(burrows.Count);
            foreach (var burrow in burrows)
                if (!occupiedOnly || burrow.Occupants.Count > 0) result.Add(burrow.X + burrow.Y * width);
            return result.ToArray();
        }

        // Entity IDs are process-wide. Their order within a run is stable, including
        // identities that remain relevant after a Rabbit dies or leaves the surface.
        public static string Fingerprint(Grid<SpeciesCell> cells, PlayedSpeciesLineage lineage, RabbitBurrows state,
            CreatureProgression progression = null, SecondWind secondWind = null,
            TerrainUpgrade pendingTerrainUpgrade = null, TerrainUpgradePlacement plantedShrubs = null)
        {
            var diggers = state?.diggers;
            IReadOnlyList<Burrow> burrows = state == null ? Array.Empty<Burrow>() : state.burrows;
            var ids = diggers == null ? new SortedSet<long>() : new SortedSet<long>(diggers);
            if (lineage != null)
                foreach (var entry in lineage.ParentRecords)
                {
                    ids.Add(entry.Key);
                    ids.Add(entry.Value.Parent);
                    ids.Add(entry.Value.Mate);
                }
            if (progression != null) lineage?.AddBondIdsTo(ids);
            foreach (var burrow in burrows)
                foreach (var occupant in burrow.Occupants) AddCellIds(occupant);
            for (var y = 0; y < cells.Height; y++)
                for (var x = 0; x < cells.Width; x++)
                    if (cells.IsPlayableCell(x, y) && cells.GetCell(x, y).IsCreature) AddCellIds(cells.GetCell(x, y));
            if (secondWind != null)
                foreach (var refund in secondWind.Refunds) ids.Add(refund.RabbitId);

            ids.Remove(0);
            var labels = new Dictionary<long, int>();
            foreach (var id in ids) labels.Add(id, labels.Count + 1);
            int Label(long id) => id == 0 ? 0 : labels[id];
            var key = new StringBuilder();
            if (progression != null) key.Append("creature-progression-v1|");
            if (pendingTerrainUpgrade != null)
            {
                var id = pendingTerrainUpgrade.Id;
                key.Append(FormattableString.Invariant($"pending-terrain-upgrade:{id.Length}:{id},{pendingTerrainUpgrade.ShrubCount}|"));
            }
            if (plantedShrubs != null)
            {
                var id = plantedShrubs.Upgrade.Id;
                key.Append(FormattableString.Invariant($"planted-shrubs:{id.Length}:{id},{plantedShrubs.Tick}|"));
                foreach (var site in plantedShrubs.Sites)
                    key.Append(FormattableString.Invariant($"shrub:{site.x},{site.y}|"));
            }
            if (secondWind != null)
            {
                key.Append(FormattableString.Invariant($"second-wind:{secondWind.EnergyRefund}|"));
                foreach (var refund in secondWind.Refunds)
                    key.Append(FormattableString.Invariant($"refund:{Label(refund.RabbitId)},{(int)refund.EscapeKind},{refund.Round},{refund.Tick},{refund.Location.x},{refund.Location.y},{refund.EnergyBefore},{refund.EnergyGained}|"));
            }
            for (var y = 0; y < cells.Height; y++)
                for (var x = 0; x < cells.Width; x++)
                {
                    if (!cells.IsPlayableCell(x, y)) continue;
                    var cell = cells.GetCell(x, y);
                    if (!cell.IsCreature) continue;
                    key.Append(FormattableString.Invariant($"surface:{x},{y},{Label(cell.EntityId)},{Label(cell.Gestation.MateEntityId)}|"));
                }
            foreach (var id in ids)
            {
                if (diggers?.Contains(id) == true) key.Append(FormattableString.Invariant($"dug:{Label(id)}|"));
                if (lineage != null && lineage.ParentRecords.TryGetValue(id, out var parents))
                    key.Append(FormattableString.Invariant($"birth:{Label(id)},{Label(parents.Parent)},{Label(parents.Mate)}|"));
                progression?.AppendFingerprint(key, id, labels);
                if (progression != null) lineage?.AppendBondFingerprint(key, id, labels);
            }
            foreach (var burrow in burrows)
            {
                key.Append(FormattableString.Invariant($"burrow:{Label(burrow.Owner)},{burrow.X},{burrow.Y},{burrow.Expires}|"));
                foreach (var cell in burrow.Occupants)
                {
                    var memory = cell.ScentMemory;
                    key.Append(FormattableString.Invariant($"hidden:{Label(cell.EntityId)},{cell.Health},{cell.Energy},{FloatBits(cell.EnergyRemainder)},{cell.CrowdingEnergyRemainder},{cell.Age},{cell.LastMovementAge},{cell.FoodEaten},{FloatBits(cell.FoodReserve)},{cell.IsAlpha},{cell.BehaviorState},{cell.BehaviorStateTicks},{cell.AttackCooldownTicksRemaining},{cell.ReproductionCooldownTicksRemaining},{cell.ForagePhase}|"));
                    key.Append(FormattableString.Invariant($"gestation:{cell.GestationTicksRemaining},{cell.GestationTotalTicks},{cell.PendingLitterSize},{Label(cell.Gestation.MateEntityId)},{cell.Gestation.OffspringEnergyPool}|"));
                    key.Append(FormattableString.Invariant($"tracking:{Label(cell.TrackingTargetEntityId)},{cell.TrackingTargetX},{cell.TrackingTargetY},{cell.TrackingTicksRemaining},{Label(memory.TargetEntityId)},{memory.X},{memory.Y},{memory.TicksRemaining},{memory.SniffedDropping}|"));
                }
            }
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key.ToString()))).Replace("-", "").ToLowerInvariant();

            void AddCellIds(SpeciesCell cell)
            {
                ids.Add(cell.EntityId);
                ids.Add(cell.Gestation.MateEntityId);
                ids.Add(cell.TrackingTargetEntityId);
                ids.Add(cell.ScentMemory.TargetEntityId);
            }
        }

        static int FloatBits(float value) => BitConverter.ToInt32(BitConverter.GetBytes(value), 0);

        public Grid<SpeciesCell> PrepareStep(Grid<SpeciesCell> source, IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            PlayedSpeciesLineage lineage, int tick, bool canDig, bool shared, int capacity, bool recordRelationships,
            CreatureProgression creatureProgression, SecondWind secondWind)
        {
            var cells = source.Copy();
            var threatened = FindFoxAttackTiles(source, rules);
            var sites = new HashSet<int>();
            foreach (var burrow in burrows) sites.Add(burrow.X + burrow.Y * cells.Width);

            var emerged = new HashSet<long>();
            for (var i = 0; i < burrows.Count; i++)
            {
                var burrow = burrows[i];
                var expired = tick >= burrow.Expires;
                if (expired || !threatened[burrow.X + burrow.Y * cells.Width])
                {
                    TryEmerge(burrow, cells, threatened, expired, burrow.X, burrow.Y, emerged);
                    foreach (var offset in cells.GetPattern(burrow.X, burrow.Y, Neighbors).Offsets)
                        if (cells.TryResolveOffset(burrow.X, burrow.Y, offset, out var emergeX, out var emergeY))
                            TryEmerge(burrow, cells, threatened, expired, emergeX, emergeY, emerged);
                }

                if (expired && burrow.Occupants.Count == 0)
                {
                    sites.Remove(burrow.X + burrow.Y * cells.Width);
                    burrows.RemoveAt(i--);
                }
            }

            if (canDig)
            {
                for (var y = 0; y < cells.Height; y++)
                    for (var x = 0; x < cells.Width; x++)
                    {
                        if (!cells.IsPlayableCell(x, y)) continue;
                        var neighbors = cells.GetPattern(x, y, Neighbors).Offsets;
                        if (neighbors.Count != 8) continue;
                        var rabbit = cells.GetCell(x, y);
                        if (!IsRabbit(rabbit) || rabbit.Energy < DigEnergy || diggers.Contains(rabbit.EntityId)
                            || sites.Contains(x + y * cells.Width)) continue;
                        var clear = true;
                        foreach (var offset in neighbors)
                            if (!cells.TryGetCellAtOffset(x, y, offset, out var neighbor) || neighbor.IsOccupied)
                            {
                                clear = false;
                                break;
                            }
                        if (!clear) continue;

                        cells.SetCell(x, y, rabbit.WithEntity(Rabbit, rabbit.Health, rabbit.Energy - DigEnergy,
                            rabbit.Age, rabbit.FoodEaten, rabbit.FoodReserve, rabbit.IsAlpha));
                        diggers.Add(rabbit.EntityId);
                        sites.Add(x + y * cells.Width);
                        burrows.Add(new Burrow { Owner = rabbit.EntityId, X = x, Y = y, Expires = tick + Lifetime });
                    }
            }

            HashSet<long> pursuedPrey = null;
            foreach (var burrow in burrows)
            {
                if (!canDig || tick >= burrow.Expires) continue;
                Hide(burrow, burrow.X, burrow.Y);
                foreach (var offset in cells.GetPattern(burrow.X, burrow.Y, Neighbors).Offsets)
                    if (cells.TryResolveOffset(burrow.X, burrow.Y, offset, out var hideX, out var hideY))
                        Hide(burrow, hideX, hideY);
            }
            return cells;

            void Hide(Burrow burrow, int x, int y)
            {
                var rabbit = TryHide(burrow, cells, threatened, lineage, shared, capacity, x, y, emerged, recordRelationships);
                if (secondWind == null || !rabbit.IsCreature) return;
                pursuedPrey ??= creatureProgression.FindActiveFoxPrey(source);
                if (pursuedPrey.Contains(rabbit.EntityId))
                    secondWind.Consider(rabbit, new Vector2Int(burrow.X, burrow.Y), SecondWindEscapeKind.Burrow);
            }
        }

        static bool IsRabbit(SpeciesCell cell) => cell.IsCreature && cell.SpeciesId == Rabbit;

        static bool[] FindFoxAttackTiles(Grid<SpeciesCell> cells, IReadOnlyDictionary<SpeciesId, SpeciesRules> rules)
        {
            var threatened = new bool[checked(cells.Width * cells.Height)];
            if (!rules.TryGetValue(Fox, out var fox)) return threatened;
            for (var y = 0; y < cells.Height; y++)
                for (var x = 0; x < cells.Width; x++)
                {
                    if (!cells.IsPlayableCell(x, y)) continue;
                    var cell = cells.GetCell(x, y);
                    if (!cell.IsCreature || cell.SpeciesId != Fox) continue;
                    foreach (var offset in cells.GetPattern(x, y, fox.AttackPattern).Offsets)
                    {
                        var targetXResolved = cells.TryResolveOffset(x, y, offset, out var targetX, out var targetY);
                        if (targetXResolved)
                            threatened[targetX + targetY * cells.Width] = true;
                    }
                }
            return threatened;
        }

        static SpeciesCell TryHide(Burrow burrow, Grid<SpeciesCell> cells, bool[] threatened, PlayedSpeciesLineage lineage,
            bool shared, int capacity, int x, int y, HashSet<long> emerged, bool recordRelationships)
        {
            if (burrow.Occupants.Count >= capacity || !cells.TryResolveCoordinates(ref x, ref y)
                || !threatened[x + y * cells.Width]) return default;
            var rabbit = cells.GetCell(x, y);
            if (!IsRabbit(rabbit) || emerged.Contains(rabbit.EntityId)) return default;
            if (rabbit.EntityId != burrow.Owner && !shared && !(lineage?.IsDescendant(rabbit.EntityId, burrow.Owner) ?? false))
            {
                if (recordRelationships) lineage?.RecordShelterDenied(rabbit.EntityId, burrow.Owner);
                return default;
            }
            burrow.Occupants.Add(rabbit);
            cells.SetCell(x, y, rabbit.WithoutEntity());
            return rabbit;
        }

        static void TryEmerge(Burrow burrow, Grid<SpeciesCell> cells, bool[] threatened, bool expired,
            int x, int y, HashSet<long> emerged)
        {
            if (burrow.Occupants.Count == 0 || !cells.TryResolveCoordinates(ref x, ref y)
                || (!expired && threatened[x + y * cells.Width])) return;
            var destination = cells.GetCell(x, y);
            if (!destination.IsPassable || destination.IsOccupied) return;

            var rabbit = burrow.Occupants[0];
            cells.SetCell(x, y, rabbit.PlaceCreatureOn(destination));
            burrow.Occupants.RemoveAt(0);
            emerged.Add(rabbit.EntityId);
        }
    }
}
