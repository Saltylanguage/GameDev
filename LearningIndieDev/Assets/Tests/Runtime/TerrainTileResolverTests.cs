using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SaltyGame.Tests
{
    [TestFixture]
    [Category("Core")]
    public sealed class TerrainTileResolverTests
    {
        [Test]
        public void StraightBoundaryUsesOneTransitionAndKeepsBothSides()
        {
            var cells = new Grid<SpeciesCell>(6, 4, (x, _) => x < 3 ? SpeciesCell.Grass(1f) : SpeciesCell.Empty);
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 2, 2, TerrainVisualFamily.Grass), Is.EqualTo(255));
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 3, 2, TerrainVisualFamily.Grass), Is.EqualTo(241));
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 4, 2, TerrainVisualFamily.Grass), Is.Zero);
        }

        [Test]
        public void IsolatedGrassAndBareHoleRetainTheirOwnTerrainAtTheCenter()
        {
            var island = new Grid<SpeciesCell>(3, 3, (_, _) => SpeciesCell.Empty);
            island.SetCell(1, 1, SpeciesCell.Grass(1f));
            var hole = new Grid<SpeciesCell>(3, 3, (_, _) => SpeciesCell.Grass(1f));
            hole.SetCell(1, 1, SpeciesCell.Empty);
            var vertices = new[] { (1, 1), (2, 1), (1, 2), (2, 2) };
            var islandMasks = new[] { 7, 193, 28, 112 };
            var holeMasks = new[] { 253, 127, 247, 223 };
            for (var i = 0; i < vertices.Length; i++)
            {
                var (x, y) = vertices[i];
                Assert.That(TerrainTileResolver.ResolveVertexMask(island, x, y, TerrainVisualFamily.Grass), Is.EqualTo(islandMasks[i]));
                Assert.That(TerrainTileResolver.ResolveVertexMask(hole, x, y, TerrainVisualFamily.Grass), Is.EqualTo(holeMasks[i]));
            }
        }

        [Test]
        public void VertexSamplingExtendsNonWrappedEdgesAndHonorsWrappedEdges()
        {
            var clamped = new Grid<SpeciesCell>(2, 2, (x, _) => x == 0 ? SpeciesCell.Grass(1f) : SpeciesCell.Empty);
            var wrapped = new Grid<SpeciesCell>(2, 2, (x, _) => x == 0 ? SpeciesCell.Grass(1f) : SpeciesCell.Empty, wrapEdges: true);
            Assert.That(TerrainTileResolver.ResolveVertexMask(clamped, 0, 1, TerrainVisualFamily.Grass), Is.EqualTo(255));
            Assert.That(TerrainTileResolver.ResolveVertexMask(clamped, 2, 1, TerrainVisualFamily.Grass), Is.Zero);
            Assert.That(TerrainTileResolver.ResolveVertexMask(wrapped, 0, 1, TerrainVisualFamily.Grass), Is.EqualTo(31));
            Assert.That(TerrainTileResolver.ResolveVertexMask(wrapped, 2, 1, TerrainVisualFamily.Grass), Is.EqualTo(31));
        }

        [Test]
        public void WaterSamplesEmptyMapSpaceAndKeepsPlayableBareLandDry()
        {
            var land = new[]
            {
                new UnityEngine.Vector2Int(0, 0), new UnityEngine.Vector2Int(0, 1),
                new UnityEngine.Vector2Int(1, 0), new UnityEngine.Vector2Int(1, 1),
            };
            var topology = new MapTopology(4, 2, land, wrapEdges: false);
            var cells = new Grid<SpeciesCell>(4, 2, (_, _) => SpeciesCell.Empty, topology);
            cells.SetCell(1, 1, SpeciesCell.Grass(1f));

            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 1, 1, TerrainVisualFamily.Water), Is.Zero);
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 2, 1, TerrainVisualFamily.Water), Is.EqualTo(31));
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 3, 1, TerrainVisualFamily.Water),
                Is.EqualTo(TerrainTileResolver.FullMask));
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 0, 1, TerrainVisualFamily.Water), Is.Zero,
                "The land at the left screen edge must not acquire a water border from outside the board.");
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void WaterVertexMasksFollowScenarioWrapping(bool wrap, bool vertical)
        {
            var width = vertical ? 2 : 4;
            var height = vertical ? 4 : 2;
            var land = new List<Vector2Int>();
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if ((vertical ? y : x) < 2) land.Add(new Vector2Int(x, y));
            var topology = new MapTopology(width, height, land, wrapEdges: wrap);
            var cells = new Grid<SpeciesCell>(width, height, (_, _) => SpeciesCell.Empty, topology);
            var first = TerrainTileResolver.ResolveVertexMask(cells, vertical ? 1 : 0, vertical ? 0 : 1, TerrainVisualFamily.Water);
            var last = TerrainTileResolver.ResolveVertexMask(cells, vertical ? 1 : width, vertical ? height : 1, TerrainVisualFamily.Water);
            if (wrap)
            {
                Assert.That(first, Is.EqualTo(last), "Both sides must draw the same water transition at the seam.");
                Assert.That(first, Is.GreaterThan(0).And.LessThan(TerrainTileResolver.FullMask));
            }
            else
            {
                Assert.That(first, Is.Zero);
                Assert.That(last, Is.EqualTo(TerrainTileResolver.FullMask));
            }
        }

        [Test]
        public void EveryRawMaskNormalizesToOneOf47BlobMasks()
        {
            var normalized = new System.Collections.Generic.HashSet<int>();
            for (var raw = 0; raw <= TerrainTileResolver.FullMask; raw++)
            {
                var mask = TerrainTileResolver.NormalizeMask(raw);
                normalized.Add(mask);
                Assert.That(TerrainTileResolver.IsValidMask(mask), Is.True, $"Raw mask {raw} normalized to {mask}.");
            }

            Assert.That(normalized.Count, Is.EqualTo(TerrainTileResolver.TerrainVariantCount));
            Assert.That(normalized, Is.EquivalentTo(TerrainTileResolver.AllValidMasks));
        }

        [Test]
        public void DiagonalOnlyContactsPromoteAdjacentCardinals()
        {
            Assert.That(TerrainTileResolver.NormalizeMask(TerrainTileResolver.NorthEast),
                Is.EqualTo(TerrainTileResolver.North | TerrainTileResolver.NorthEast | TerrainTileResolver.East));
            Assert.That(
                TerrainTileResolver.NormalizeMask(
                    TerrainTileResolver.North | TerrainTileResolver.East | TerrainTileResolver.NorthEast),
                Is.EqualTo(TerrainTileResolver.North | TerrainTileResolver.East | TerrainTileResolver.NorthEast));
        }

        [Test]
        public void RotationMasksMatchGeneratedTiles()
        {
            Assert.That(TerrainTileResolver.IsValidMask(29), Is.True);
            Assert.That(TerrainTileResolver.IsValidMask(116), Is.True);
            Assert.That(TerrainTileResolver.IsValidMask(209), Is.True);
            Assert.That(TerrainTileResolver.IsValidMask(71), Is.True);
        }

        [Test]
        public void GrassAndDesertOwnSeparatePresentationFamilies()
        {
            Assert.That(
                TerrainVisualFamilies.Get(TerrainIds.Grass),
                Is.EqualTo(TerrainVisualFamily.Grass));
            Assert.That(
                TerrainVisualFamilies.Get(TerrainIds.Desert),
                Is.EqualTo(TerrainVisualFamily.Desert));
            Assert.That(
                TerrainTileResolver.GetTerrainSpriteName(TerrainIds.Desert, TerrainTileResolver.FullMask),
                Is.EqualTo("Desert_255"));
        }

        [Test]
        public void ShoreOwnsAnOverlayAndRetainsTheGrassBase()
        {
            var cells = new Grid<SpeciesCell>(2, 2, (_, _) => SpeciesCell.Empty);
            cells.SetCell(0, 1, SpeciesCell.Grass(1f));
            cells.SetCell(1, 1, SpeciesCell.FromTerrain(TerrainDefaults.Shore));
            Assert.That(TerrainVisualFamilies.Get(TerrainIds.Shore), Is.EqualTo(TerrainVisualFamily.Shore));
            Assert.That(TerrainTileResolver.GetTerrainSpriteName(TerrainIds.Shore, 255), Is.EqualTo("Shore_255"));
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 1, 1, TerrainVisualFamily.Shore), Is.EqualTo(7));
            Assert.That(TerrainTileResolver.ResolveVertexMask(cells, 1, 1, TerrainVisualFamily.Grass), Is.EqualTo(199));
        }

        [Test]
        public void BareUsesGrassNeighborMaskWithoutOwningVisualFamily()
        {
            Assert.That(TerrainVisualFamilies.TryGet(TerrainIds.Bare, out _), Is.False);
            Assert.That(
                TerrainVisualFamilies.TryGetTerrainTileFamily(TerrainIds.Bare, out var family),
                Is.True);
            Assert.That(family, Is.EqualTo(TerrainVisualFamily.Grass));
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                TerrainTileResolver.GetTerrainSpriteName(TerrainIds.Bare, TerrainTileResolver.FullMask));

            var cells = new Grid<SpeciesCell>(1, 1, (_, _) => SpeciesCell.Empty);
            Assert.That(
                TerrainTileResolver.ResolveTerrainMask(cells, 0, 0, TerrainIds.Bare),
                Is.Zero);
        }

        [Test]
        public void GrassMaskCanBeResolvedAtABareCell()
        {
            var cells = new Grid<SpeciesCell>(3, 3, (_, _) => SpeciesCell.Grass(1f));
            cells.SetCell(1, 1, SpeciesCell.Empty);

            Assert.That(
                TerrainTileResolver.ResolveTerrainMask(cells, 1, 1, TerrainIds.Bare),
                Is.EqualTo(TerrainTileResolver.FullMask));
        }

        [Test]
        public void TerrainMaskUsesCellCenteredEightNeighbors()
        {
            var cells = new Grid<SpeciesCell>(3, 3, (_, _) => SpeciesCell.Empty);
            cells.SetCell(1, 2, SpeciesCell.Grass(1f));
            cells.SetCell(2, 1, SpeciesCell.Grass(1f));
            cells.SetCell(2, 0, SpeciesCell.Grass(1f));
            cells.SetCell(1, 0, SpeciesCell.Grass(1f));

            Assert.That(
                TerrainTileResolver.ResolveTerrainMask(cells, 1, 1, TerrainIds.Grass),
                Is.EqualTo(29));
        }
    }
}
