using System;
using System.Collections.Generic;

namespace SaltyGame
{
    public enum TerrainVisualFamily
    {
        Desert,
        Grass,
        Water,
        Shore,
    }

    public static class TerrainVisualFamilies
    {
        public static bool TryGet(TerrainId terrainId, out TerrainVisualFamily family)
        {
            if (terrainId == TerrainIds.Grass)
            {
                family = TerrainVisualFamily.Grass;
                return true;
            }

            if (terrainId == TerrainIds.Shore)
            {
                family = TerrainVisualFamily.Shore;
                return true;
            }

            if (terrainId == TerrainIds.Desert)
            {
                family = TerrainVisualFamily.Desert;
                return true;
            }

            family = default;
            return false;
        }

        public static bool TryGetTerrainTileFamily(TerrainId terrainId, out TerrainVisualFamily family)
        {
            if (terrainId == TerrainIds.Bare)
            {
                // Bare dirt still receives the Grass edge mask so Grass can
                // extend into this tile from any of its neighboring cells.
                family = TerrainVisualFamily.Grass;
                return true;
            }

            return TryGet(terrainId, out family);
        }

        public static TerrainVisualFamily Get(TerrainId terrainId)
        {
            if (TryGet(terrainId, out var family))
            {
                return family;
            }

            throw new ArgumentOutOfRangeException(
                nameof(terrainId),
                terrainId,
                "Terrain does not own a smart-tile visual family.");
        }

        public static string GetSpritePrefix(TerrainVisualFamily family)
        {
            return family.ToString();
        }
    }

    /// <summary>Maps terrain occupancy to the authored blob sprite masks.</summary>
    public static class TerrainTileResolver
    {
        public const int North = 1;
        public const int NorthEast = 2;
        public const int East = 4;
        public const int SouthEast = 8;
        public const int South = 16;
        public const int SouthWest = 32;
        public const int West = 64;
        public const int NorthWest = 128;
        public const int FullMask = 255;
        public const int TerrainVariantCount = 47;

        static readonly int[] ValidMasks =
        {
            0, 1, 4, 5, 7, 16, 17, 20, 21, 23, 28, 29, 31,
            64, 65, 68, 69, 71, 80, 81, 84, 85, 87, 92, 93, 95,
            112, 113, 116, 117, 119, 124, 125, 127, 193, 197, 199,
            209, 213, 215, 221, 223, 241, 245, 247, 253, 255,
        };

        static readonly HashSet<int> ValidMaskSet = new HashSet<int>(ValidMasks);

        public static IReadOnlyList<int> AllValidMasks => ValidMasks;

        public static int ResolveVertexMask(Grid<SpeciesCell> cells, int x, int y, TerrainVisualFamily family)
        {
            if (x < 0 || x > cells.Width || y < 0 || y > cells.Height)
            {
                throw new ArgumentOutOfRangeException(nameof(x), $"Vertex ({x}, {y}) is outside the terrain grid.");
            }

            // A shared vertex uses the four cell centers surrounding it as its corners.
            var mask = 0;
            if (SampleFamily(cells, x - 1, y, family)) mask |= NorthWest;
            if (SampleFamily(cells, x, y, family)) mask |= NorthEast;
            if (SampleFamily(cells, x, y - 1, family)) mask |= SouthEast;
            if (SampleFamily(cells, x - 1, y - 1, family)) mask |= SouthWest;
            return NormalizeMask(mask);
        }

        static bool SampleFamily(Grid<SpeciesCell> cells, int x, int y, TerrainVisualFamily family)
        {
            // Water can continue across a wrapped screen edge even when the
            // neighboring water lies outside the playable land topology.
            if (cells.WrapEdges && family == TerrainVisualFamily.Water)
            {
                x = (x % cells.Width + cells.Width) % cells.Width;
                y = (y % cells.Height + cells.Height) % cells.Height;
            }
            else if (!cells.WrapEdges || cells.Topology is MapTopology { IsRectangle: false })
            {
                x = Math.Max(0, Math.Min(cells.Width - 1, x));
                y = Math.Max(0, Math.Min(cells.Height - 1, y));
            }
            return IsFamily(cells, x, y, family);
        }

        public static int ResolveTerrainMask(Grid<SpeciesCell> cells, int x, int y, TerrainId terrainId)
        {
            if (terrainId == TerrainIds.Bare)
            {
                return ResolveTerrainMask(cells, x, y, TerrainVisualFamily.Grass);
            }

            return TerrainVisualFamilies.TryGet(terrainId, out var family)
                ? ResolveTerrainMask(cells, x, y, family)
                : 0;
        }

        public static int ResolveTerrainMask(Grid<SpeciesCell> cells, int x, int y, TerrainVisualFamily family)
        {
            return NormalizeMask(ComputeRawMask(cells, x, y, family));
        }

        public static int ComputeRawMask(Grid<SpeciesCell> cells, int x, int y, TerrainVisualFamily family)
        {
            var mask = 0;
            if (IsFamily(cells, x, y + 1, family)) mask |= North;
            if (IsFamily(cells, x + 1, y + 1, family)) mask |= NorthEast;
            if (IsFamily(cells, x + 1, y, family)) mask |= East;
            if (IsFamily(cells, x + 1, y - 1, family)) mask |= SouthEast;
            if (IsFamily(cells, x, y - 1, family)) mask |= South;
            if (IsFamily(cells, x - 1, y - 1, family)) mask |= SouthWest;
            if (IsFamily(cells, x - 1, y, family)) mask |= West;
            if (IsFamily(cells, x - 1, y + 1, family)) mask |= NorthWest;
            return mask;
        }

        public static int NormalizeMask(int rawMask)
        {
            if (rawMask < 0 || rawMask > FullMask)
            {
                throw new ArgumentOutOfRangeException(nameof(rawMask), rawMask, "Blob masks must be eight-bit values.");
            }

            var mask = rawMask;
            // A diagonal-only contact still needs a visible corner bridge.
            // Promote its adjacent cardinals so the result remains one of the
            // authored 47 masks instead of disappearing as an isolated cell.
            if ((mask & NorthEast) != 0) mask |= North | East;
            if ((mask & SouthEast) != 0) mask |= South | East;
            if ((mask & SouthWest) != 0) mask |= South | West;
            if ((mask & NorthWest) != 0) mask |= North | West;
            return mask;
        }

        public static bool IsValidMask(int mask)
        {
            return ValidMaskSet.Contains(mask);
        }

        public static string GetTerrainSpriteName(TerrainId terrainId, int mask)
        {
            return GetTerrainSpriteName(TerrainVisualFamilies.Get(terrainId), mask);
        }

        public static string GetTerrainSpriteName(TerrainVisualFamily family, int mask)
        {
            if (!IsValidMask(mask))
            {
                throw new ArgumentOutOfRangeException(nameof(mask), mask, "Mask is not one of the 47 normalized blob masks.");
            }

            return $"{TerrainVisualFamilies.GetSpritePrefix(family)}_{mask:D3}";
        }

        static bool IsFamily(Grid<SpeciesCell> cells, int x, int y, TerrainVisualFamily family)
        {
            var isPlayable = cells.TryGetCell(x, y, out var cell);
            if (family == TerrainVisualFamily.Water) return !isPlayable || cell.TerrainId == TerrainIds.Water;
            // Shore overlays the existing grass base, so missing shore art retains a visible land surface.
            if (family == TerrainVisualFamily.Grass && isPlayable && cell.TerrainId == TerrainIds.Shore) return true;

            return isPlayable
                && TerrainVisualFamilies.TryGet(cell.TerrainId, out var cellFamily)
                && cellFamily == family;
        }
    }
}
