using System;
using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    public enum WaterMapPreset
    {
        None,
        Pond,
        Lake,
        River,
        Island,
    }

    public enum WaterMapCell
    {
        Land,
        Shore,
        Water,
    }

    /// <summary>Scenario settings. Runtime data takes a copy before generating a map.</summary>
    [Serializable]
    public sealed class ProceduralWaterSettings
    {
        [SerializeField] WaterMapPreset preset;
        [SerializeField, Range(10, 90), Tooltip("Diameter of a lake or island relative to the map. Ponds use a smaller footprint.")]
        int sizePercent = 60;
        [SerializeField, Range(1, 12), Tooltip("Width in cells before the river bends.")]
        int riverWidth = 2;
        [SerializeField, Tooltip("Run the river from bottom to top. Wrapped scenarios connect its two ends.")]
        bool riverRunsVertically;
        [SerializeField, Tooltip("Added to the Journey seed for water generation only.")]
        int seedOffset;

        public ProceduralWaterSettings() { }

        public ProceduralWaterSettings(WaterMapPreset preset, int sizePercent = 60, int riverWidth = 2,
            bool riverRunsVertically = false, int seedOffset = 0)
        {
            if (!Enum.IsDefined(typeof(WaterMapPreset), preset)) throw new ArgumentOutOfRangeException(nameof(preset));
            if (sizePercent < 10 || sizePercent > 90) throw new ArgumentOutOfRangeException(nameof(sizePercent));
            if (riverWidth < 1 || riverWidth > 12) throw new ArgumentOutOfRangeException(nameof(riverWidth));
            this.preset = preset;
            this.sizePercent = sizePercent;
            this.riverWidth = riverWidth;
            this.riverRunsVertically = riverRunsVertically;
            this.seedOffset = seedOffset;
        }

        public WaterMapPreset Preset => preset;
        public int SizePercent => sizePercent;
        public int RiverWidth => riverWidth;
        public bool RiverRunsVertically => riverRunsVertically;
        public int SeedOffset => seedOffset;
        public ProceduralWaterSettings Copy() => new ProceduralWaterSettings(
            preset, sizePercent, riverWidth, riverRunsVertically, seedOffset);
    }

    public sealed class ProceduralWaterMap
    {
        readonly WaterMapCell[] cells;
        internal ProceduralWaterMap(int width, int height, WaterMapCell[] cells)
        {
            Width = width;
            Height = height;
            this.cells = cells;
        }

        public int Width { get; }
        public int Height { get; }
        public WaterMapCell GetCell(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height)
                throw new ArgumentOutOfRangeException(nameof(x));
            return cells[x + y * Width];
        }
    }

    /// <summary>Generates water and continuous, passable shore bands on the scenario topology.</summary>
    public static class ProceduralWaterGenerator
    {
        public const int Version = 4;
        public const int InlandShoreWidth = 1;
        public const int OceanShoreWidth = 2;

        static readonly Vector2Int[] EdgeNeighbors =
        {
            Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up,
        };

        static readonly Vector2Int[] ShoreNeighbors =
        {
            Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up,
            new Vector2Int(-1, -1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(1, 1),
        };

        public static ProceduralWaterMap Generate(IGridTopology topology, ProceduralWaterSettings settings, int seed)
        {
            if (topology == null) throw new ArgumentNullException(nameof(topology));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings = settings.Copy();
            if (settings.Preset == WaterMapPreset.Island && topology.WrapEdges)
                throw new ArgumentException("Island water presets require a bounded scenario.", nameof(topology));

            var width = topology.Width;
            var height = topology.Height;
            var count = checked(width * height);
            var water = new bool[count];
            if (settings.Preset == WaterMapPreset.None)
                return BuildShoreMap(topology, water, false);
            if (width < 5 || height < 5)
                throw new ArgumentException("Procedural water requires a map at least 5 by 5 cells.", nameof(topology));

            var waterSeed = unchecked(seed + settings.SeedOffset);
            var random = new System.Random(waterSeed);
            if (settings.Preset == WaterMapPreset.River)
            {
                GenerateRiver(water, width, height, settings, random, topology.WrapEdges, waterSeed);
                try { ValidateRiver(topology, water, settings.RiverRunsVertically); }
                catch (ArgumentException) when (topology.CellCount < count)
                {
                    // Shaped islands may have an ocean rim before the rectangular grid edge.
                    // Route between their playable coasts when the straight channel is clipped.
                    if (!RouteRiverThroughPlayableCoast(topology, water, settings, waterSeed)) throw;
                }
            }
            else
                GenerateBasin(water, width, height, settings, random, waterSeed);

            return BuildShoreMap(topology, water, settings.Preset == WaterMapPreset.Island);
        }

        static ProceduralWaterMap BuildShoreMap(IGridTopology topology, bool[] water, bool generatedOcean)
        {
            var width = topology.Width;
            var height = topology.Height;
            var count = water.Length;
            // Non-playable map space is water on the board, including when no water preset is selected.
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (!topology.IsPlayableCell(x, y)) water[x + y * width] = true;

            // Only water connected to the outside is ocean. Generated rivers and basins
            // remain inland even when a river reaches a map edge.
            var ocean = new bool[count];
            var frontier = new Queue<int>();
            bool IsOceanCandidate(int x, int y) => water[x + y * width]
                && (generatedOcean || !topology.IsPlayableCell(x, y));
            void VisitOcean(int x, int y)
            {
                if (x < 0 || x >= width || y < 0 || y >= height || !IsOceanCandidate(x, y)) return;
                var index = x + y * width;
                if (ocean[index]) return;
                ocean[index] = true;
                frontier.Enqueue(index);
            }
            for (var x = 0; x < width; x++) { VisitOcean(x, 0); VisitOcean(x, height - 1); }
            for (var y = 0; y < height; y++) { VisitOcean(0, y); VisitOcean(width - 1, y); }
            while (frontier.Count > 0)
            {
                var index = frontier.Dequeue();
                foreach (var direction in ShoreNeighbors) VisitOcean(index % width + direction.x, index / width + direction.y);
            }

            var cells = new WaterMapCell[count];
            var oceanBand = new bool[count];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var index = x + y * width;
                if (water[index]) { cells[index] = WaterMapCell.Water; continue; }
                foreach (var direction in ShoreNeighbors)
                {
                    if (!TryNeighbor(x, y, direction, out var neighbor) || !water[neighbor]) continue;
                    // Inland banks follow shared water edges. Ocean corners also use
                    // diagonal contact to keep the coast continuous around the turn.
                    if (!ocean[neighbor] && direction.x != 0 && direction.y != 0) continue;
                    cells[index] = WaterMapCell.Shore;
                    oceanBand[index] |= ocean[neighbor];
                }
            }
            // Extend the ocean coast one cell inland where the landmass retains an interior.
            // Narrow landmasses keep their first band so they remain usable for plants.
            if (OceanShoreWidth > InlandShoreWidth)
            {
                var secondBand = new bool[count];
                for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var index = x + y * width;
                    if (water[index] || cells[index] == WaterMapCell.Shore) continue;
                    // Grow the second band across edges only. Growing diagonally here
                    // makes a two-cell coast look four cells wide on a diagonal.
                    foreach (var direction in EdgeNeighbors)
                    {
                        if (TryNeighbor(x, y, direction, out var neighbor) && oceanBand[neighbor])
                        {
                            secondBand[index] = true;
                            break;
                        }
                    }
                }

                var visited = new bool[count];
                var component = new List<int>();
                for (var start = 0; start < count; start++)
                {
                    if (water[start] || visited[start]) continue;
                    component.Clear();
                    var interiorCount = 0;
                    var secondBandCount = 0;
                    visited[start] = true;
                    frontier.Enqueue(start);
                    while (frontier.Count > 0)
                    {
                        var index = frontier.Dequeue();
                        component.Add(index);
                        if (secondBand[index]) secondBandCount++;
                        else if (cells[index] == WaterMapCell.Land) interiorCount++;
                        var x = index % width;
                        var y = index / width;
                        foreach (var direction in ShoreNeighbors)
                        {
                            if (!TryNeighbor(x, y, direction, out var neighbor) || water[neighbor] || visited[neighbor]) continue;
                            visited[neighbor] = true;
                            frontier.Enqueue(neighbor);
                        }
                    }
                    // Keep at least half of the land beyond the first band available
                    // for plants on narrow or cross-shaped landmasses.
                    if (interiorCount < secondBandCount || interiorCount == 0) continue;
                    foreach (var index in component)
                        if (secondBand[index]) cells[index] = WaterMapCell.Shore;
                }
            }
            return new ProceduralWaterMap(width, height, cells);

            bool TryNeighbor(int x, int y, Vector2Int direction, out int index)
            {
                if (topology.TryResolveOffset(x, y, direction, out var neighbor))
                {
                    index = neighbor.x + neighbor.y * width;
                    return true;
                }
                var adjacentX = x + direction.x;
                var adjacentY = y + direction.y;
                index = adjacentX + adjacentY * width;
                return adjacentX >= 0 && adjacentX < width && adjacentY >= 0 && adjacentY < height
                    && !topology.IsPlayableCell(adjacentX, adjacentY);
            }
        }

        static bool RouteRiverThroughPlayableCoast(IGridTopology topology, bool[] water,
            ProceduralWaterSettings settings, int seed)
        {
            var width = topology.Width;
            var height = topology.Height;
            var vertical = settings.RiverRunsVertically;
            int Along(int x, int y) => vertical ? y : x;
            int Across(int x, int y) => vertical ? x : y;
            var length = vertical ? height : width;
            var targetAcross = new double[length];
            var samples = new int[length];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (water[x + y * width])
                {
                    var along = Along(x, y);
                    targetAcross[along] += Across(x, y);
                    samples[along]++;
                }
            for (var i = 0; i < length; i++)
                targetAcross[i] = samples[i] == 0 ? (vertical ? width : height) / 2.0 : targetAcross[i] / samples[i];

            var first = length;
            var last = -1;
            foreach (var cell in topology.PlayableCoordinates)
            {
                first = Math.Min(first, Along(cell.x, cell.y));
                last = Math.Max(last, Along(cell.x, cell.y));
            }
            if (first >= last) return false;

            var costs = new double[water.Length];
            var previous = new int[water.Length];
            var noise = new double[water.Length];
            var random = new System.Random(seed);
            for (var i = 0; i < costs.Length; i++)
            {
                costs[i] = double.PositiveInfinity;
                previous[i] = -1;
                noise[i] = random.NextDouble() * 0.2;
            }
            var frontier = new SortedSet<(double cost, int index)>();
            foreach (var cell in topology.PlayableCoordinates)
            {
                if (Along(cell.x, cell.y) != first) continue;
                var index = cell.x + cell.y * width;
                var cost = Math.Abs(Across(cell.x, cell.y) - targetAcross[first]) * 0.1;
                costs[index] = cost;
                frontier.Add((cost, index));
            }
            var directions = new[] { Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up };
            var end = -1;
            while (frontier.Count > 0)
            {
                var current = frontier.Min;
                frontier.Remove(current);
                var x = current.index % width;
                var y = current.index / width;
                if (Along(x, y) == last) { end = current.index; break; }
                foreach (var direction in directions)
                {
                    if (!topology.TryResolveOffset(x, y, direction, out var next)
                        || next.x != x + direction.x || next.y != y + direction.y) continue;
                    var index = next.x + next.y * width;
                    var cost = current.cost + 1 + Math.Abs(Across(next.x, next.y) - targetAcross[Along(next.x, next.y)]) * 0.1 + noise[index];
                    if (cost >= costs[index]) continue;
                    frontier.Remove((costs[index], index));
                    costs[index] = cost;
                    previous[index] = current.index;
                    frontier.Add((cost, index));
                }
            }
            if (end < 0) return false;
            Array.Clear(water, 0, water.Length);
            var acrossDirection = vertical ? Vector2Int.right : Vector2Int.up;
            for (var index = end; index >= 0; index = previous[index])
            {
                var x = index % width;
                var y = index / width;
                water[index] = true;
                for (var offset = -(settings.RiverWidth - 1) / 2; offset <= settings.RiverWidth / 2; offset++)
                {
                    var adjacentX = x + acrossDirection.x * offset;
                    var adjacentY = y + acrossDirection.y * offset;
                    if (!topology.IsPlayableCell(adjacentX, adjacentY)) continue;
                    // Keep the width attached to the centerline even beside holes in the map.
                    var step = Math.Sign(offset);
                    var connected = true;
                    for (var d = step; step != 0 && Math.Abs(d) <= Math.Abs(offset); d += step)
                    {
                        var ax = x + acrossDirection.x * d;
                        var ay = y + acrossDirection.y * d;
                        if (!topology.IsPlayableCell(ax, ay)) { connected = false; break; }
                    }
                    if (connected) water[adjacentX + adjacentY * width] = true;
                }
            }
            return true;
        }

        static void ValidateRiver(IGridTopology topology, bool[] water, bool vertical)
        {
            // A shaped layout can cut through a generated channel. Only playable
            // cells and the topology's actual connections can carry the river.
            var width = topology.Width;
            var height = topology.Height;
            var first = new Vector2Int(-1, -1);
            var count = 0;
            var touchesEnd = false;
            var crossesSeam = false;
            var forward = vertical ? Vector2Int.up : Vector2Int.right;
            foreach (var cell in topology.PlayableCoordinates)
            {
                if (!water[cell.x + cell.y * width]) continue;
                count++;
                var along = vertical ? cell.y : cell.x;
                var length = vertical ? height : width;
                if (along == 0) first = cell;
                if (along != length - 1) continue;
                touchesEnd = true;
                if (topology.WrapEdges && topology.TryResolveOffset(cell.x, cell.y, forward, out var target)
                    && (vertical ? target.y : target.x) == 0 && water[target.x + target.y * width])
                    crossesSeam = true;
            }

            var visited = new bool[water.Length];
            var queue = new Queue<Vector2Int>();
            if (first.x >= 0)
            {
                queue.Enqueue(first);
                visited[first.x + first.y * width] = true;
            }
            var reached = 0;
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                reached++;
                Visit(Vector2Int.left);
                Visit(Vector2Int.right);
                Visit(Vector2Int.down);
                Visit(Vector2Int.up);

                void Visit(Vector2Int direction)
                {
                    if (!topology.TryResolveOffset(cell.x, cell.y, direction, out var next)) return;
                    var index = next.x + next.y * width;
                    if (!water[index] || visited[index]) return;
                    visited[index] = true;
                    queue.Enqueue(next);
                }
            }
            if (reached == 0 || reached != count || !touchesEnd || (topology.WrapEdges && !crossesSeam))
                throw new ArgumentException("The river cannot cross this map layout for this seed. Reroll the seed or choose a different layout.", nameof(topology));
        }

        static void GenerateRiver(bool[] water, int width, int height, ProceduralWaterSettings settings,
            System.Random random, bool wrap, int seed)
        {
            var vertical = settings.RiverRunsVertically;
            var length = vertical ? height : width;
            var cross = vertical ? width : height;
            var riverWidth = Math.Min(settings.RiverWidth, Math.Max(1, cross - 2));
            var min = 1 + (riverWidth - 1) / 2;
            var max = cross - 2 - riverWidth / 2;
            var center = (min + max) / 2;
            var amplitude = Math.Min((max - min) / 2, cross / 4);
            const int segments = 6;
            var bends = new int[segments + 1];
            for (var i = 0; i < segments; i++)
                bends[i] = center + random.Next(-amplitude, amplitude + 1);
            bends[segments] = wrap ? bends[0] : center;

            var previous = bends[0];
            for (var along = 0; along < length; along++)
            {
                var scaled = along * segments;
                var segment = scaled / length;
                var remainder = scaled % length;
                var current = (bends[segment] * (length - remainder) + bends[segment + 1] * remainder) / length;
                // Fill the step between samples so the channel is cardinally connected.
                var low = Math.Min(previous, current) - (riverWidth - 1) / 2;
                var high = Math.Max(previous, current) + riverWidth / 2;
                if (wrap && along == length - 1)
                {
                    low = Math.Min(low, bends[0] - (riverWidth - 1) / 2);
                    high = Math.Max(high, bends[0] + riverWidth / 2);
                }
                // Small, independent bank extensions create inlets and points while the
                // original channel remains connected and the authored rim stays dry.
                var bankSeed = unchecked(seed ^ 0x2c1b3c6d);
                if (CoastNoise(along, 0, bankSeed, 3, wrap ? length : 0) > 0.62) low = Math.Max(1, low - 1);
                if (CoastNoise(along, 0, unchecked(bankSeed ^ 0x165667b1), 3, wrap ? length : 0) > 0.62)
                    high = Math.Min(cross - 2, high + 1);
                for (var across = low; across <= high; across++)
                {
                    var x = vertical ? across : along;
                    var y = vertical ? along : across;
                    water[x + y * width] = true;
                }
                previous = current;
            }
        }

        static void GenerateBasin(bool[] water, int width, int height, ProceduralWaterSettings settings,
            System.Random random, int seed)
        {
            var island = settings.Preset == WaterMapPreset.Island;
            var scale = settings.SizePercent / 100.0 * (settings.Preset == WaterMapPreset.Pond ? 0.55 : 1.0);
            // Leave at least one cell between the feature and the board edge.
            var radiusX = Math.Min((width - 3) / 2.0, Math.Max(1.0, (width - 2) * scale / 2.0));
            var radiusY = Math.Min((height - 3) / 2.0, Math.Max(1.0, (height - 2) * scale / 2.0));
            var centerX = (width - 1) / 2.0 + (random.NextDouble() - 0.5) * Math.Max(0, width - 3 - 2 * radiusX) * 0.6;
            var centerY = (height - 1) / 2.0 + (random.NextDouble() - 0.5) * Math.Max(0, height - 3 - 2 * radiusY) * 0.6;
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var dx = (x - centerX) / radiusX;
                var dy = (y - centerY) / radiusY;
                // Broad bends and smaller indentations keep the coast within the reserved rim.
                var inside = x > 0 && y > 0 && x < width - 1 && y < height - 1
                    && dx * dx + dy * dy <= 0.74 + 0.19 * CoastNoise(x, y, seed)
                        + 0.08 * CoastNoise(x, y, unchecked(seed ^ 0x27d4eb2d), 1);
                water[x + y * width] = island ? !inside : inside;
            }
        }

        static double CoastNoise(int x, int y, int seed, int spacing = 3, int wrapWidth = 0, int wrapHeight = 0)
        {
            var periodX = wrapWidth > 0 ? Math.Max(1, (wrapWidth + spacing - 1) / spacing) : 0;
            var periodY = wrapHeight > 0 ? Math.Max(1, (wrapHeight + spacing - 1) / spacing) : 0;
            var sampleX = periodX > 0 ? x * (double)periodX / wrapWidth : x / (double)spacing;
            var sampleY = periodY > 0 ? y * (double)periodY / wrapHeight : y / (double)spacing;
            var gx = (int)sampleX;
            var gy = (int)sampleY;
            var tx = sampleX - gx;
            var ty = sampleY - gy;
            var nextX = periodX > 0 ? (gx + 1) % periodX : gx + 1;
            var nextY = periodY > 0 ? (gy + 1) % periodY : gy + 1;
            var bottom = Hash(gx, gy) * (1 - tx) + Hash(nextX, gy) * tx;
            var top = Hash(gx, nextY) * (1 - tx) + Hash(nextX, nextY) * tx;
            return bottom * (1 - ty) + top * ty;

            double Hash(int a, int b)
            {
                unchecked
                {
                    var value = (uint)seed ^ (uint)a * 374761393u ^ (uint)b * 668265263u;
                    value = (value ^ (value >> 13)) * 1274126177u;
                    return (value ^ (value >> 16)) / (double)uint.MaxValue;
                }
            }
        }
    }
}
