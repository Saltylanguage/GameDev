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

        static bool HasWaterWithin(ProceduralWaterMap map, IGridTopology topology, int x, int y, int radius)
        {
            for (var dy = -radius; dy <= radius; dy++)
            for (var dx = -radius; dx <= radius; dx++)
                if ((dx != 0 || dy != 0) && topology.TryResolveOffset(x, y, new Vector2Int(dx, dy), out var neighbor)
                    && map.GetCell(neighbor.x, neighbor.y) == WaterMapCell.Water) return true;
            return false;
        }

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
                Assert.That(HasWaterWithin(first, topology, x, y, ProceduralWaterGenerator.OceanShoreWidth), Is.True);
            }
            Assert.That(water, Is.GreaterThan(0));
            Assert.That(shore, Is.GreaterThan(0));
            Assert.That(differences, Is.GreaterThan(0));
        }

        [TestCase(WaterMapPreset.Pond, false)]
        [TestCase(WaterMapPreset.Lake, false)]
        [TestCase(WaterMapPreset.River, false)]
        [TestCase(WaterMapPreset.River, true)]
        public void InlandShoreIsCompleteAndOneCellWide(WaterMapPreset preset, bool wrap)
        {
            var topology = new RectangularGridTopology(40, 24, wrap);
            var settings = new ProceduralWaterSettings(preset);
            for (var seed = 10100; seed < 10112; seed++)
            {
                var map = ProceduralWaterGenerator.Generate(topology, settings, seed);
                var shore = 0;
                foreach (var position in topology.PlayableCoordinates)
                {
                    var cell = map.GetCell(position.x, position.y);
                    if (cell == WaterMapCell.Water) continue;
                    var touchesWater = Directions.Any(direction => topology.TryResolveOffset(position.x, position.y, direction, out var neighbor)
                        && map.GetCell(neighbor.x, neighbor.y) == WaterMapCell.Water);
                    Assert.That(cell == WaterMapCell.Shore, Is.EqualTo(touchesWater),
                        $"Seed {seed}, cell {position}");
                    if (cell == WaterMapCell.Shore) shore++;
                }
                Assert.That(shore, Is.GreaterThan(0), $"Seed {seed}");
            }
        }

        [Test]
        public void IslandHasACompleteTwoCellOceanCoast()
        {
            var topology = new RectangularGridTopology(40, 24, false);
            var map = ProceduralWaterGenerator.Generate(topology, new ProceduralWaterSettings(WaterMapPreset.Island), 10100);
            var secondBand = 0;
            var interior = 0;
            foreach (var position in topology.PlayableCoordinates)
            {
                var cell = map.GetCell(position.x, position.y);
                if (cell == WaterMapCell.Water) continue;
                var adjacent = HasWaterWithin(map, topology, position.x, position.y, 1);
                var near = adjacent || Directions.Any(direction => topology.TryResolveOffset(position.x, position.y, direction, out var neighbor)
                    && map.GetCell(neighbor.x, neighbor.y) != WaterMapCell.Water
                    && HasWaterWithin(map, topology, neighbor.x, neighbor.y, 1));
                Assert.That(cell == WaterMapCell.Shore, Is.EqualTo(near), $"Cell {position}");
                if (near && !adjacent) secondBand++;
                if (!near) interior++;
            }
            Assert.That(secondBand, Is.GreaterThan(0));
            Assert.That(interior, Is.GreaterThan(0));
        }

        [Test]
        public void ShapedMapHasWideOuterCoastAndNarrowInteriorWaterEvenWithoutAPreset()
        {
            var positions = new List<Vector2Int>();
            for (var y = 2; y <= 14; y++)
            for (var x = 2; x <= 14; x++)
                if (x != 8 || y != 8) positions.Add(new Vector2Int(x, y));
            var topology = new MapTopology(17, 17, positions, wrapEdges: false);
            var map = ProceduralWaterGenerator.Generate(topology, new ProceduralWaterSettings(WaterMapPreset.None), 10100);
            Assert.That(map.GetCell(2, 8), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(3, 8), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(4, 8), Is.EqualTo(WaterMapCell.Land));
            Assert.That(map.GetCell(8, 8), Is.EqualTo(WaterMapCell.Water));
            Assert.That(map.GetCell(7, 8), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(7, 7), Is.EqualTo(WaterMapCell.Land));
            Assert.That(map.GetCell(6, 6), Is.EqualTo(WaterMapCell.Land));

            var data = new CellularSimData(17, 17, new Dictionary<SpeciesId, float>(), SpeciesRuleDefaults.Create(), 30f, 0.1f,
                startingPopulations: new Dictionary<SpeciesId, int> { [SpeciesIds.Herbivore] = 40 }, topology: topology);
            var grid = SpeciesInitialGridFactory.Create(data, 10100);
            var shoreCreatures = 0;
            foreach (var position in topology.PlayableCoordinates)
            {
                if (map.GetCell(position.x, position.y) != WaterMapCell.Shore) continue;
                var cell = grid.GetCell(position.x, position.y);
                Assert.That(cell.TerrainId, Is.EqualTo(TerrainIds.Shore));
                if (cell.IsCreature) shoreCreatures++;
            }
            Assert.That(shoreCreatures, Is.GreaterThan(0));
        }

        [Test]
        public void NarrowLandmassKeepsInteriorForPlants()
        {
            var positions = new List<Vector2Int>();
            for (var y = 2; y <= 4; y++)
            for (var x = 2; x <= 10; x++)
                positions.Add(new Vector2Int(x, y));
            var topology = new MapTopology(13, 7, positions, wrapEdges: false);
            var map = ProceduralWaterGenerator.Generate(topology, new ProceduralWaterSettings(WaterMapPreset.None), 10100);
            Assert.That(map.GetCell(6, 2), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(6, 4), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(6, 3), Is.EqualTo(WaterMapCell.Land));
        }

        [Test]
        public void DiagonalOceanCoastDoesNotGrowASecondDiagonalBand()
        {
            var positions = new List<Vector2Int>();
            for (var y = 0; y < 15; y++)
            for (var x = 0; x < 15; x++)
                if (x + y >= 12) positions.Add(new Vector2Int(x, y));
            var topology = new MapTopology(15, 15, positions, wrapEdges: false);
            var map = ProceduralWaterGenerator.Generate(topology, new ProceduralWaterSettings(WaterMapPreset.None), 10100);
            Assert.That(map.GetCell(6, 6), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(7, 6), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(7, 7), Is.EqualTo(WaterMapCell.Shore));
            Assert.That(map.GetCell(8, 7), Is.EqualTo(WaterMapCell.Land));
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

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void RiverFollowsPlayableCoastsAroundHoles(bool wrap, bool vertical)
        {
            var cells = new List<Vector2Int>();
            for (var y = 1; y < 23; y++)
            for (var x = 1; x < 39; x++)
                if (x < 17 || x > 22 || y < 9 || y > 14) cells.Add(new Vector2Int(x, y));
            var topology = new MapTopology(40, 24, cells, wrapEdges: wrap);
            var settings = new ProceduralWaterSettings(WaterMapPreset.River, riverWidth: 3, riverRunsVertically: vertical);
            for (var seed = 10100; seed < 10110; seed++)
            {
                var map = ProceduralWaterGenerator.Generate(topology, settings, seed);
                var repeat = ProceduralWaterGenerator.Generate(topology, settings, seed);
                var water = new HashSet<Vector2Int>(cells.Where(p => map.GetCell(p.x, p.y) == WaterMapCell.Water));
                Assert.That(water, Is.Not.Empty);
                Assert.That(water.Any(p => (vertical ? p.y : p.x) == 1), Is.True);
                Assert.That(water.Any(p => (vertical ? p.y : p.x) == (vertical ? 22 : 38)), Is.True);
                foreach (var p in cells) Assert.That(repeat.GetCell(p.x, p.y), Is.EqualTo(map.GetCell(p.x, p.y)));
                var visited = new HashSet<Vector2Int>();
                var queue = new Queue<Vector2Int>();
                queue.Enqueue(water.First());
                while (queue.Count > 0)
                {
                    var p = queue.Dequeue();
                    if (!visited.Add(p)) continue;
                    foreach (var direction in Directions)
                        if (topology.TryResolveOffset(p.x, p.y, direction, out var next) && water.Contains(next)) queue.Enqueue(next);
                }
                Assert.That(visited.Count, Is.EqualTo(water.Count), $"Disconnected river at seed {seed}");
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

        [Test]
        public void LaunchWaterOverridesPreserveTheScenarioAndBoundIslands()
        {
            var scenario = Data(null, false);
            var island = new ProceduralWaterSettings(WaterMapPreset.Island, sizePercent: 55);
            var launch = new SimulationLaunchRequest("profile", "scenario", "rabbit", 10100,
                proceduralWaterOverride: island);
            var bounded = scenario.WithLaunchWater(launch.ProceduralWaterOverride);
            Assert.That(scenario.WrapEdges, Is.False);
            Assert.That(scenario.ProceduralWater, Is.Null);
            Assert.That(bounded.WrapEdges, Is.False);
            Assert.That(bounded.ProceduralWater.Preset, Is.EqualTo(WaterMapPreset.Island));
            Assert.That(bounded.ProceduralWater.SizePercent, Is.EqualTo(55));
            Assert.That(bounded.Copy().Fingerprint, Is.EqualTo(bounded.Fingerprint));
            Assert.That(bounded.WithLaunchWater(new ProceduralWaterSettings(WaterMapPreset.None)).ProceduralWater, Is.Null);
            var wrapped = Data(null, true);
            Assert.Throws<ArgumentException>(() => wrapped.WithLaunchWater(island));
            Assert.That(wrapped.WithLaunchWater(new ProceduralWaterSettings(WaterMapPreset.River)).WrapEdges, Is.True);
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

        [TestCase(false)]
        [TestCase(true)]
        public void ShoreAndWaterFacingGrassProvideDrinkingAtARemappedSeam(bool useShore)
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
            var shore = SpeciesCell.FromTerrain(useShore ? TerrainDefaults.Shore : TerrainDefaults.Grass);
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

        [Test]
        public void InnerOceanShoreDoesNotAllowDrinkingThroughTheOuterBand()
        {
            var cells = new Grid<SpeciesCell>(5, 3, wrapEdges: false);
            cells.SetCell(0, 1, SpeciesCell.FromTerrain(TerrainDefaults.Water));
            cells.SetCell(1, 1, SpeciesCell.FromTerrain(TerrainDefaults.Shore));
            cells.SetCell(2, 1, SpeciesCell.FromTerrain(TerrainDefaults.Shore)
                .WithEntity(SpeciesIds.Herbivore, 10, 20, 0, 0, 0f));
            var none = new GridPattern(Array.Empty<Vector2Int>());
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(0f, none, none, 0, none, 0, none, null,
                    none, 0, 0f, metabolism: 0),
            };
            var run = new SimulationRunState(cells, SpeciesIds.Herbivore, 10100, 30f, enableSurvivalNeeds: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);
            while (run.Tick < 145) Assert.That(runner.AdvanceOneTick(), Is.True);
            var animal = run.Cells.GetCell(2, 1);
            Assert.That(animal.BehaviorState, Is.EqualTo(SpeciesBehaviorState.SeekingWater));
            Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var needs), Is.True);
            Assert.That(needs.TicksWithoutWater, Is.GreaterThanOrEqualTo(140));
        }
    }
}
