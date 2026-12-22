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

    /// <summary>Generates water and its passable, cardinal shore on the scenario topology.</summary>
    public static class ProceduralWaterGenerator
    {
        public const int Version = 1;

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
                return new ProceduralWaterMap(width, height, new WaterMapCell[count]);
            if (width < 5 || height < 5)
                throw new ArgumentException("Procedural water requires a map at least 5 by 5 cells.", nameof(topology));

            var waterSeed = unchecked(seed + settings.SeedOffset);
            var random = new System.Random(waterSeed);
            if (settings.Preset == WaterMapPreset.River)
            {
                GenerateRiver(water, width, height, settings, random, topology.WrapEdges);
                ValidateRiver(topology, water, settings.RiverRunsVertically);
            }
            else
                GenerateBasin(water, width, height, settings, random, waterSeed);

            // Existing non-playable map space also borders the shore.
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (!topology.IsPlayableCell(x, y)) water[x + y * width] = true;

            var cells = new WaterMapCell[count];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var index = x + y * width;
                cells[index] = water[index] ? WaterMapCell.Water
                    : IsWaterNeighbor(x, y, Vector2Int.left) || IsWaterNeighbor(x, y, Vector2Int.right)
                        || IsWaterNeighbor(x, y, Vector2Int.down) || IsWaterNeighbor(x, y, Vector2Int.up)
                        ? WaterMapCell.Shore : WaterMapCell.Land;
            }
            return new ProceduralWaterMap(width, height, cells);

            bool IsWaterNeighbor(int x, int y, Vector2Int direction)
            {
                if (topology.TryResolveOffset(x, y, direction, out var neighbor))
                    return water[neighbor.x + neighbor.y * width];
                var adjacentX = x + direction.x;
                var adjacentY = y + direction.y;
                return adjacentX >= 0 && adjacentX < width && adjacentY >= 0 && adjacentY < height
                    && !topology.IsPlayableCell(adjacentX, adjacentY);
            }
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
            System.Random random, bool wrap)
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
                // Smooth, seeded variation keeps the coastline inside the reserved rim.
                var inside = x > 0 && y > 0 && x < width - 1 && y < height - 1
                    && dx * dx + dy * dy <= 0.78 + 0.20 * CoastNoise(x, y, seed);
                water[x + y * width] = island ? !inside : inside;
            }
        }

        static double CoastNoise(int x, int y, int seed)
        {
            const int spacing = 3;
            var gx = x / spacing;
            var gy = y / spacing;
            var tx = (x % spacing) / (double)spacing;
            var ty = (y % spacing) / (double)spacing;
            var bottom = Hash(gx, gy) * (1 - tx) + Hash(gx + 1, gy) * tx;
            var top = Hash(gx, gy + 1) * (1 - tx) + Hash(gx + 1, gy + 1) * tx;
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
