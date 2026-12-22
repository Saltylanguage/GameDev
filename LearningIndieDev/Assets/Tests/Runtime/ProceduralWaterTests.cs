using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace SaltyGame.Tests
{
    [TestFixture, Category("Simulation")]
    public sealed class ProceduralWaterTests
    {
        static readonly Vector2Int[] Directions =
            { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };

        static CellularSimData Data(ProceduralWaterSettings water, bool wrap = false)
        {
            return new CellularSimData(40, 24, new Dictionary<SpeciesId, float>(),
                SpeciesRuleDefaults.Create(), 30f, 0.1f,
                startingPopulations: new Dictionary<SpeciesId, int>
                {
                    [SpeciesIds.Herbivore] = 4,
                    [SpeciesIds.Plant] = 3,
                }, wrapEdges: wrap, proceduralWater: water);
        }

        [TestCase(WaterMapPreset.Pond)]
        [TestCase(WaterMapPreset.Lake)]
        [TestCase(WaterMapPreset.River)]
        [TestCase(WaterMapPreset.Island)]
        public void SameSeedReproducesWaterAndShore(WaterMapPreset preset)
        {
            var topology = new RectangularGridTopology(40, 24, false);
            var settings = new ProceduralWaterSettings(preset);
            var first = ProceduralWaterGenerator.Generate(topology, settings, 10100);
            var second = ProceduralWaterGenerator.Generate(topology, settings, 10100);
            var other = ProceduralWaterGenerator.Generate(topology, settings, 10101);
            var water = 0;
            var shore = 0;
            var differences = 0;
            for (var y = 0; y < first.Height; y++)
            for (var x = 0; x < first.Width; x++)
            {
                var cell = first.GetCell(x, y);
                Assert.That(second.GetCell(x, y), Is.EqualTo(cell));
                if (other.GetCell(x, y) != cell) differences++;
                if (cell == WaterMapCell.Water) water++;
                if (cell == WaterMapCell.Shore) shore++;
                if (cell != WaterMapCell.Shore) continue;
                var touchesWater = false;
                foreach (var direction in Directions)
                {
                    var nx = x + direction.x;
                    var ny = y + direction.y;
                    if (nx >= 0 && nx < first.Width && ny >= 0 && ny < first.Height)
                        touchesWater |= first.GetCell(nx, ny) == WaterMapCell.Water;
                }
                Assert.That(touchesWater, Is.True);
            }
            Assert.That(water, Is.GreaterThan(0));
            Assert.That(shore, Is.GreaterThan(0));
            Assert.That(differences, Is.GreaterThan(0));
        }

        [Test]
        public void PondIsSmallerThanLakeAndIslandHasABoundedCoast()
        {
            var topology = new RectangularGridTopology(40, 24, false);
            var pond = ProceduralWaterGenerator.Generate(topology, new ProceduralWaterSettings(WaterMapPreset.Pond), 10100);
            var lake = ProceduralWaterGenerator.Generate(topology, new ProceduralWaterSettings(WaterMapPreset.Lake), 10100);
            var island = ProceduralWaterGenerator.Generate(topology, new ProceduralWaterSettings(WaterMapPreset.Island), 10100);
            int CountWater(ProceduralWaterMap map)
            {
                var count = 0;
                for (var y = 0; y < map.Height; y++)
                for (var x = 0; x < map.Width; x++)
                    if (map.GetCell(x, y) == WaterMapCell.Water) count++;
                return count;
            }
            Assert.That(CountWater(lake), Is.GreaterThan(CountWater(pond)));
            for (var x = 0; x < island.Width; x++)
            {
                Assert.That(island.GetCell(x, 0), Is.EqualTo(WaterMapCell.Water));
                Assert.That(island.GetCell(x, island.Height - 1), Is.EqualTo(WaterMapCell.Water));
            }
            for (var y = 0; y < island.Height; y++)
            {
                Assert.That(island.GetCell(0, y), Is.EqualTo(WaterMapCell.Water));
                Assert.That(island.GetCell(island.Width - 1, y), Is.EqualTo(WaterMapCell.Water));
            }
            Assert.That(island.GetCell(island.Width / 2, island.Height / 2), Is.Not.EqualTo(WaterMapCell.Water));
            Assert.Throws<ArgumentException>(() => Data(new ProceduralWaterSettings(WaterMapPreset.Island), true));
            Assert.Throws<ArgumentException>(() => Data(new ProceduralWaterSettings(WaterMapPreset.Island)).WithWrapEdges(true));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void RiverIsCardinallyConnectedAndMeetsAtWrappedSeams(bool wrap, bool vertical)
        {
            var topology = new RectangularGridTopology(40, 24, wrap);
            var settings = new ProceduralWaterSettings(WaterMapPreset.River, riverWidth: 2, riverRunsVertically: vertical);
            for (var seed = 10000; seed < 10040; seed++)
            {
                var map = ProceduralWaterGenerator.Generate(topology, settings, seed);
                var seen = new HashSet<Vector2Int>();
                var queue = new Queue<Vector2Int>();
                var start = Vector2Int.zero;
                for (var across = 0; across < (vertical ? map.Width : map.Height); across++)
                {
                    var candidate = vertical ? new Vector2Int(across, 0) : new Vector2Int(0, across);
                    if (map.GetCell(candidate.x, candidate.y) == WaterMapCell.Water) { start = candidate; break; }
                }
                queue.Enqueue(start);
                seen.Add(start);
                while (queue.Count > 0)
                {
                    var position = queue.Dequeue();
                    foreach (var direction in Directions)
                    {
                        var next = position + direction;
                        if (wrap) next = new Vector2Int((next.x + map.Width) % map.Width, (next.y + map.Height) % map.Height);
                        if (next.x < 0 || next.x >= map.Width || next.y < 0 || next.y >= map.Height
                            || map.GetCell(next.x, next.y) != WaterMapCell.Water || !seen.Add(next)) continue;
                        queue.Enqueue(next);
                    }
                }
                var waterCount = 0;
                for (var y = 0; y < map.Height; y++)
                for (var x = 0; x < map.Width; x++)
                    if (map.GetCell(x, y) == WaterMapCell.Water) waterCount++;
                Assert.That(seen.Count, Is.EqualTo(waterCount), $"Disconnected river at seed {seed}");
                Assert.That(seen.Any(p => (vertical ? p.y : p.x) == (vertical ? map.Height : map.Width) - 1), Is.True);
                if (!wrap) continue;
                var seamConnected = false;
                for (var across = 0; across < (vertical ? map.Width : map.Height); across++)
                {
                    var first = vertical ? map.GetCell(across, 0) : map.GetCell(0, across);
                    var last = vertical ? map.GetCell(across, map.Height - 1) : map.GetCell(map.Width - 1, across);
                    seamConnected |= first == WaterMapCell.Water && last == WaterMapCell.Water;
                }
                Assert.That(seamConnected, Is.True, $"Missing seam at seed {seed}");
            }
        }

        [Test]
        public void RiverRejectsLayoutsThatCutTheChannel()
        {
            var settings = new ProceduralWaterSettings(WaterMapPreset.River);
            var withCornerRemoved = new List<Vector2Int>();
            var withBarrier = new List<Vector2Int>();
            for (var y = 0; y < 24; y++)
            for (var x = 0; x < 40; x++)
            {
                if (x != 0 || y != 0) withCornerRemoved.Add(new Vector2Int(x, y));
                if (x != 20) withBarrier.Add(new Vector2Int(x, y));
            }
            foreach (var wrap in new[] { false, true })
            {
                var valid = new MapTopology(40, 24, withCornerRemoved, wrapEdges: wrap);
                Assert.DoesNotThrow(() => ProceduralWaterGenerator.Generate(valid, settings, 10100));
                var cut = new MapTopology(40, 24, withBarrier, wrapEdges: wrap);
                var error = Assert.Throws<ArgumentException>(() => ProceduralWaterGenerator.Generate(cut, settings, 10100));
                Assert.That(error.Message, Does.Contain("cannot cross this map layout"));
            }
        }

        [Test]
        public void GeneratedTerrainIsUsedForPlacementMovementRenderingAndReplay()
        {
            var data = Data(new ProceduralWaterSettings(WaterMapPreset.River), true);
            var initial = SpeciesInitialGridFactory.Create(data, 10100);
            var waterCells = new List<Vector2Int>();
            foreach (var position in initial.Topology.PlayableCoordinates)
            {
                var cell = initial.GetCell(position.x, position.y);
                if (cell.TerrainId == TerrainIds.Water)
                {
                    waterCells.Add(position);
                    Assert.That(cell.IsPassable, Is.False);
                    Assert.That(cell.IsOccupied || cell.IsPlantResource, Is.False);
                }
                if (cell.TerrainId == TerrainIds.Shore) Assert.That(cell.IsPassable, Is.True);
            }
            Assert.That(waterCells, Is.Not.Empty);
            var run = new SimulationRunState(initial, SpeciesIds.Herbivore, 10100, 30f, enableSurvivalNeeds: true);
            run.ConfigureContinuousPhases(15);
            var runner = new SpeciesSimulationRunner(run, data, stopOnPlayerExtinction: false);
            var snapshot = SimulationBoardSnapshot.Create(run, data.SpeciesRules, SpeciesIds.Herbivore);
            Assert.That(snapshot.HasWaterVisuals, Is.True);
            Assert.That(snapshot.WaterTileCount, Is.EqualTo(waterCells.Count));
            var water = waterCells[0];
            Assert.That(TerrainTileResolver.ResolveVertexMask(initial, water.x, water.y, TerrainVisualFamily.Water), Is.Not.Zero);
            runner.Start();
            while (run.Tick < 15) Assert.That(runner.AdvanceOneTick(), Is.True);
            var replay = SpeciesSimulationRunner.RestoreCheckpoint(runner.CreateCheckpoint(), data, stopOnPlayerExtinction: false);
            Assert.That(run.ContinueWithoutUpgrade(), Is.True);
            Assert.That(replay.Run.ContinueWithoutUpgrade(), Is.True);
            while (run.Tick < 22) Assert.That(runner.AdvanceOneTick(), Is.True);
            while (replay.Run.Tick < 22) Assert.That(replay.AdvanceOneTick(), Is.True);
            foreach (var position in waterCells)
            {
                Assert.That(run.Cells.GetCell(position.x, position.y).TerrainId, Is.EqualTo(TerrainIds.Water));
                Assert.That(run.Cells.GetCell(position.x, position.y).IsOccupied, Is.False);
                Assert.That(replay.Run.Cells.GetCell(position.x, position.y).TerrainId, Is.EqualTo(TerrainIds.Water));
            }
            for (var y = 0; y < data.Height; y++)
            for (var x = 0; x < data.Width; x++)
            {
                var a = run.Cells.GetCell(x, y);
                var b = replay.Run.Cells.GetCell(x, y);
                Assert.That(b.TerrainId, Is.EqualTo(a.TerrainId));
                Assert.That(b.SpeciesId, Is.EqualTo(a.SpeciesId));
                Assert.That(b.BehaviorState, Is.EqualTo(a.BehaviorState));
                Assert.That(b.Energy, Is.EqualTo(a.Energy));
            }
        }

        [Test]
        public void SettingsArePartOfTheRulesetAndSurviveDataCopies()
        {
            var data = Data(new ProceduralWaterSettings(WaterMapPreset.River, seedOffset: 8), true);
            Assert.That(data.Copy().Fingerprint, Is.EqualTo(data.Fingerprint));
            Assert.That(data.WithRunWindow(20f, 0.1f).ProceduralWater.SeedOffset, Is.EqualTo(8));
            Assert.That(data.Fingerprint, Is.Not.EqualTo(Data(new ProceduralWaterSettings(WaterMapPreset.River, seedOffset: 9), true).Fingerprint));
            Assert.That(data.Fingerprint, Is.Not.EqualTo(Data(new ProceduralWaterSettings(WaterMapPreset.Lake), true).Fingerprint));
            Assert.That(Data(null).ProceduralWater, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CreaturesCanEnterShoreButCannotEnterWater(bool shore)
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var none = new GridPattern(Array.Empty<Vector2Int>());
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(2.7f, right, none, 0, none, 0, none, null,
                    none, 0, 0f, metabolism: 0),
            };
            var cells = new Grid<SpeciesCell>(3, 1, wrapEdges: false);
            cells.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 20));
            cells.SetCell(1, 0, SpeciesCell.FromTerrain(shore ? TerrainDefaults.Shore : TerrainDefaults.Water));
            var next = SpeciesSimulation.Step(cells, rules, 42);
            Assert.That(next.GetCell(1, 0).IsCreature, Is.EqualTo(shore));
            Assert.That(next.GetCell(1, 0).TerrainId, Is.EqualTo(shore ? TerrainIds.Shore : TerrainIds.Water));
            Assert.That(next.GetCell(0, 0).IsCreature, Is.EqualTo(!shore));
        }

        [Test]
        public void AuthoredShoreProvidesDrinkingAtARemappedSeam()
        {
            var positions = new List<Vector2Int>();
            for (var y = 0; y < 6; y++)
            for (var x = 0; x < 10; x++)
                if (x != 0 || y != 0) positions.Add(new Vector2Int(x, y));
            var topology = new MapTopology(10, 6, positions, new[]
            {
                new MapBoundaryConnection(new Vector2Int(0, 3), Vector2Int.left, new Vector2Int(9, 4)),
            }, wrapEdges: true, useSavedConnections: true);
            var cells = new Grid<SpeciesCell>(10, 6, topology);
            var shore = SpeciesCell.FromTerrain(TerrainDefaults.Shore);
            cells.SetCell(0, 3, shore.WithEntity(SpeciesIds.Herbivore, 10, 20, 0, 0, 0f));
            cells.SetCell(9, 4, SpeciesCell.FromTerrain(TerrainDefaults.Water));
            var none = new GridPattern(Array.Empty<Vector2Int>());
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(0f, none, none, 0, none, 0, none, null,
                    none, 0, 0f, metabolism: 0),
            };
            var run = new SimulationRunState(cells, SpeciesIds.Herbivore, 10100, 30f, enableSurvivalNeeds: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);
            while (run.Tick < 141) Assert.That(runner.AdvanceOneTick(), Is.True);
            var animal = run.Cells.GetCell(0, 3);
            Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var needs), Is.True);
            Assert.That(animal.BehaviorState, Is.EqualTo(SpeciesBehaviorState.Drinking),
                $"Terrain {animal.TerrainId}, water ticks {needs.TicksWithoutWater}, passable {animal.IsPassable}, creature {animal.IsCreature}");
            while (run.Tick < 146) Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out needs), Is.True);
            Assert.That(needs.TicksWithoutWater, Is.LessThan(4));
        }
    }
}
