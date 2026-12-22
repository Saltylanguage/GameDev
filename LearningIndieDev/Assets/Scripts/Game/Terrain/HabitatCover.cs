namespace SaltyGame
{
    internal static class HabitatCover
    {
        internal const int FlourishCount = 10;

        internal static int ResolveFlourishIndex(int x, int y, int terrainMask) =>
            ResolveFlourishIndex(CoordinateHash(x, y), terrainMask);

        static uint CoordinateHash(int x, int y)
        {
            // Keep both the board art and habitat stable on a seeded grid.
            var hash = unchecked((uint)x * 73856093u ^ (uint)y * 19349663u);
            return unchecked((hash ^ (hash >> 13)) * 1274126177u);
        }

        static int ResolveFlourishIndex(uint hash, int terrainMask)
        {
            if (terrainMask == TerrainTileResolver.FullMask)
                return hash % 30u == 0 ? (int)((hash / 30u) % FlourishCount) : -1;
            return terrainMask != 0 && hash % 29u == 0 ? 1 + (int)((hash / 29u) % 3u) : -1;
        }

        internal static bool[] Build(Grid<SpeciesCell> cells, TerrainUpgradePlacement plantedShrubs = null)
        {
            var cover = new bool[cells.StorageCount];
            foreach (var position in cells.Topology.PlayableCoordinates)
            {
                var x = position.x;
                var y = position.y;
                var cell = cells.GetCell(x, y);
                if (!cell.IsPassable || (cell.TerrainId != TerrainIds.Grass && cell.TerrainId != TerrainIds.Shore))
                    continue;
                var hash = CoordinateHash(x, y);
                if (hash % 29u != 0 && hash % 30u != 0)
                    continue;
                var terrainMask = TerrainTileResolver.ResolveTerrainMask(cells, x, y, cell.TerrainId);
                if (ResolveFlourishIndex(hash, terrainMask) is < 1 or > 3)
                    continue;

                MarkShrubCover(cells, cover, x, y);
            }
            if (plantedShrubs != null)
                foreach (var site in plantedShrubs.Sites)
                    MarkShrubCover(cells, cover, site.x, site.y);
            return cover;
        }

        internal static void MarkShrubCover(Grid<SpeciesCell> cells, bool[] cover, int x, int y)
        {
            Mark(x, y);
            Mark(x - 1, y);
            Mark(x + 1, y);
            Mark(x, y - 1);
            Mark(x, y + 1);

            void Mark(int tileX, int tileY)
            {
                if (tileX >= 0 && tileX < cells.Width && tileY >= 0 && tileY < cells.Height
                    && cells.IsPlayableCell(tileX, tileY))
                {
                    var tile = cells.GetCell(tileX, tileY);
                    if (tile.IsPassable && tile.TerrainId != TerrainIds.Water)
                        cover[tileX + tileY * cells.Width] = true;
                }
            }
        }
    }
}
