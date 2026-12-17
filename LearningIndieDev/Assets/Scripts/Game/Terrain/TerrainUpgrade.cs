using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    public sealed class TerrainUpgrade
    {
        public const int MaxShrubCount = 6;

        internal TerrainUpgrade(string id, string displayName, int shrubCount)
        {
            Id = id;
            DisplayName = displayName;
            ShrubCount = shrubCount;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public int ShrubCount { get; }

        internal TerrainUpgradePlacement Plan(Grid<SpeciesCell> cells, int tick)
        {
            var cover = HabitatCover.Build(cells);
            var sites = new List<Vector2Int>(ShrubCount);
            for (var i = 0; i < ShrubCount; i++)
            {
                var bestScore = long.MaxValue;
                var bestSite = default(Vector2Int);
                foreach (var site in cells.Topology.PlayableCoordinates)
                {
                    var index = site.x + site.y * cells.Width;
                    var cell = cells.GetCell(site.x, site.y);
                    if (cover[index] || cell.TerrainId != TerrainIds.Grass || !cell.IsPassable || cell.IsCreature)
                        continue;

                    // Prefer visible central grass. Break ties in board order.
                    var distance = System.Math.Abs(2L * site.x - (cells.Width - 1L))
                        + System.Math.Abs(2L * site.y - (cells.Height - 1L));
                    var score = distance * cells.StorageCount + index;
                    if (score >= bestScore) continue;
                    bestScore = score;
                    bestSite = site;
                }

                if (bestScore == long.MaxValue) break;
                sites.Add(bestSite);
                HabitatCover.MarkShrubCover(cells, cover, bestSite.x, bestSite.y);
            }

            return new TerrainUpgradePlacement(this, tick, sites);
        }
    }

    public sealed class TerrainUpgradePlacement
    {
        internal TerrainUpgradePlacement(TerrainUpgrade upgrade, int tick, List<Vector2Int> sites)
        {
            Upgrade = upgrade;
            Tick = tick;
            Sites = sites.AsReadOnly();
        }

        public TerrainUpgrade Upgrade { get; }
        public int Tick { get; }
        public IReadOnlyList<Vector2Int> Sites { get; }
    }
}
