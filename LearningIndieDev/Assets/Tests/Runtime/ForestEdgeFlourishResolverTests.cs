using System.Collections.Generic;
using NUnit.Framework;

namespace SaltyGame.Tests
{
    public sealed class ForestEdgeFlourishResolverTests
    {
        [Test]
        public void ShoreOnlyShowsShrubFlourishes()
        {
            var shore = SpeciesCell.FromTerrain(TerrainDefaults.Shore);
            var edge = SimulationCellSnapshot.Create(shore, 127);
            var full = SimulationCellSnapshot.Create(shore, TerrainTileResolver.FullMask);
            var shrubs = 0;
            for (var y = 0; y < 64; y++)
            for (var x = 0; x < 64; x++)
            {
                foreach (var cell in new[] { edge, full })
                {
                    var index = ForestEdgeFlourishResolver.Resolve(cell, x, y);
                    Assert.That(index == -1 || (index >= 1 && index <= 3), Is.True);
                    if (index >= 0) shrubs++;
                }
            }
            Assert.That(shrubs, Is.GreaterThan(0));
        }

        [Test]
        public void ShrubsCanCoverGrassEdgesAndFlourishesRemainStableUnderAnimals()
        {
            var grass = SpeciesCell.Grass(96);
            var fullGrass = SimulationCellSnapshot.Create(grass, TerrainTileResolver.FullMask);
            var grassEdge = SimulationCellSnapshot.Create(grass, 127);
            var animalOnGrass = SimulationCellSnapshot.Create(
                grass.WithEntity(new SpeciesId("rabbit"), 1, 12, 0, 0, 0f), TerrainTileResolver.FullMask);
            var variants = new HashSet<int>();
            var decorated = 0;
            var grassEdgeShrubs = 0;
            for (var y = 0; y < 64; y++)
            {
                for (var x = 0; x < 64; x++)
                {
                    var index = ForestEdgeFlourishResolver.Resolve(fullGrass, x, y);
                    Assert.That(ForestEdgeFlourishResolver.Resolve(animalOnGrass, x, y), Is.EqualTo(index));
                    Assert.That(index, Is.InRange(-1, ForestEdgeFlourishResolver.SpriteNames.Count - 1));
                    if (index >= 0) { variants.Add(index); decorated++; }
                    var edgeIndex = ForestEdgeFlourishResolver.Resolve(grassEdge, x, y);
                    if (edgeIndex >= 0)
                    {
                        Assert.That(ForestEdgeFlourishResolver.SpriteNames[edgeIndex], Does.Contain("Shrub"));
                        grassEdgeShrubs++;
                    }
                    Assert.That(ForestEdgeFlourishResolver.Resolve(
                        SimulationCellSnapshot.Create(SpeciesCell.Empty, 255), x, y), Is.EqualTo(-1));
                }
            }
            Assert.That(ForestEdgeFlourishResolver.SpriteNames.Count, Is.EqualTo(10));
            Assert.That(variants.Count, Is.EqualTo(ForestEdgeFlourishResolver.SpriteNames.Count));
            Assert.That(decorated / (64f * 64f), Is.EqualTo(1f / 30f).Within(0.007f));
            Assert.That(grassEdgeShrubs / (64f * 64f), Is.EqualTo(1f / 29f).Within(0.01f));
        }
    }
}
