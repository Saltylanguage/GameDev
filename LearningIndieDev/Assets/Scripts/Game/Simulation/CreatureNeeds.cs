using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SaltyGame
{
    public readonly struct CreatureNeedsStatus
    {
        internal CreatureNeedsStatus(int ticksWithoutWater, int fatigue)
        {
            TicksWithoutWater = ticksWithoutWater;
            Fatigue = fatigue;
        }

        public int TicksWithoutWater { get; }
        public int Fatigue { get; }
        public bool IsThirsty => TicksWithoutWater >= CreatureNeeds.ThirstTicks;
        public bool IsDehydrated => TicksWithoutWater >= CreatureNeeds.DehydrationTicks;
        public bool IsTired => Fatigue >= CreatureNeeds.RestFatigue;
    }

    internal sealed class CreatureNeeds
    {
        internal const int ThirstTicks = 140;
        internal const int DehydrationTicks = 240;
        internal const int RestFatigue = 85;
        const int WaterDamageTicks = 340;
        const int WaterDamageInterval = 32;
        const int SleepFatigue = 130;
        const int DrinkTicks = 4;
        readonly Dictionary<long, CreatureNeedsStatus> needs = new Dictionary<long, CreatureNeedsStatus>();
        IGridTopology topology;
        bool[] shores;
        bool[] cover;
        bool hasWater;

        public CreatureNeedsStatus Get(long id) => needs.TryGetValue(id, out var status) ? status : default;

        public void PrepareMap(Grid<SpeciesCell> cells, TerrainUpgradePlacement plantedShrubs = null)
        {
            if (ReferenceEquals(cells.Topology, topology)) return;
            topology = cells.Topology;
            shores = new bool[cells.StorageCount];
            cover = HabitatCover.Build(cells, plantedShrubs);
            HasCover = Array.IndexOf(cover, true) >= 0;
            hasWater = false;
            foreach (var position in cells.Topology.PlayableCoordinates)
            {
                var x = position.x;
                var y = position.y;
                var cell = cells.GetCell(x, y);
                // The inland half of a wide beach remains walkable, but drinking requires
                // an actual neighboring water cell. Diagonal contacts close the coast corners.
                var shore = cell.IsPassable && (IsWater(x, y, Vector2Int.left) || IsWater(x, y, Vector2Int.right)
                    || IsWater(x, y, Vector2Int.down) || IsWater(x, y, Vector2Int.up)
                    || IsWater(x, y, new Vector2Int(-1, -1)) || IsWater(x, y, new Vector2Int(-1, 1))
                    || IsWater(x, y, new Vector2Int(1, -1)) || IsWater(x, y, new Vector2Int(1, 1)));
                shores[x + y * cells.Width] = shore;
                hasWater |= shore;
            }

            bool IsWater(int x, int y, Vector2Int direction)
            {
                if (cells.Topology.TryResolveOffset(x, y, direction, out var neighbor))
                    return cells.GetCell(neighbor.x, neighbor.y).TerrainId == TerrainIds.Water;
                x += direction.x;
                y += direction.y;
                if (!cells.IsInBounds(x, y) && cells.WrapEdges)
                {
                    x = (x % cells.Width + cells.Width) % cells.Width;
                    y = (y % cells.Height + cells.Height) % cells.Height;
                }
                if (!cells.IsInBounds(x, y)) return false;
                // Non-playable space also borders the coast on shaped maps.
                return !cells.IsPlayableCell(x, y) || cells.GetCell(x, y).TerrainId == TerrainIds.Water;
            }
        }

        public bool IsShore(int x, int y, int width) => shores != null && shores[x + y * width];
        public bool HasCover { get; private set; }

        internal void InvalidateMap()
        {
            topology = null;
            cover = null;
            HasCover = false;
        }

        public bool IsCovered(int x, int y) => cover != null && x >= 0 && x < topology.Width
            && y >= 0 && y < topology.Height && cover[x + y * topology.Width];

        public SpeciesBehaviorState? ChooseAction(SpeciesCell cell, int x, int y, int width,
            bool starving, bool hungry, bool committed)
        {
            var status = Get(cell.EntityId);
            var onShore = IsShore(x, y, width);
            if (hasWater && ((cell.BehaviorState == SpeciesBehaviorState.Drinking
                    && onShore && status.IsThirsty)
                || (status.IsDehydrated && (!starving || status.TicksWithoutWater >= WaterDamageTicks))
                || (status.IsThirsty && !starving && !committed)))
                return onShore ? SpeciesBehaviorState.Drinking : SpeciesBehaviorState.SeekingWater;

            if (starving || committed) return null;
            if (cell.BehaviorState == SpeciesBehaviorState.Sleeping && status.Fatigue > 0
                || status.Fatigue >= SleepFatigue)
                return SpeciesBehaviorState.Sleeping;
            if (hungry) return null;
            if (status.IsTired || (cell.BehaviorState == SpeciesBehaviorState.Resting && status.Fatigue > RestFatigue / 2))
                return SpeciesBehaviorState.Resting;
            return null;
        }

        public bool Advance(SpeciesCell cell, int x, int y, int width)
        {
            var status = Get(cell.EntityId);
            var dry = !hasWater || (cell.BehaviorState == SpeciesBehaviorState.Drinking
                && cell.BehaviorStateTicks >= DrinkTicks && IsShore(x, y, width))
                ? 0 : status.TicksWithoutWater + 1;
            var fatigue = cell.BehaviorState switch
            {
                SpeciesBehaviorState.Sleeping => Math.Max(0, status.Fatigue - (IsCovered(x, y) ? 14 : 10)),
                SpeciesBehaviorState.Resting => Math.Max(0, status.Fatigue - (IsCovered(x, y) ? 7 : 5)),
                SpeciesBehaviorState.Drinking => status.Fatigue,
                _ => Math.Min(2 * SleepFatigue, status.Fatigue + 1),
            };
            needs[cell.EntityId] = new CreatureNeedsStatus(dry, fatigue);
            return dry >= WaterDamageTicks && (dry - WaterDamageTicks) % WaterDamageInterval == 0;
        }

        internal CreatureNeeds Copy()
        {
            var copy = new CreatureNeeds();
            foreach (var entry in needs) copy.needs.Add(entry.Key, entry.Value);
            return copy;
        }

        internal void AppendFingerprint(StringBuilder key, long id, int label)
        {
            if (needs.TryGetValue(id, out var status))
                key.Append(FormattableString.Invariant($"needs:{label},{status.TicksWithoutWater},{status.Fatigue}|"));
        }
    }
}
