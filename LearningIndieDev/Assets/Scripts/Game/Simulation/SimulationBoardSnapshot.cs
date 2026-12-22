using System;
using System.Collections.Generic;

namespace SaltyGame
{
    /// <summary>
    /// Immutable presentation projection of one simulation board state.
    /// </summary>
    public sealed class SimulationBoardSnapshot
    {
        readonly SimulationCellSnapshot[] cells;
        readonly int[] grassVertices;
        readonly int[] desertVertices;
        readonly int[] waterVertices;
        readonly int[] shoreVertices;
        readonly HashSet<int> burrowCellIndices;
        readonly HashSet<int> plantedShrubCellIndices;
        readonly IReadOnlyDictionary<SpeciesId, SpeciesRole> speciesRoles;

        SimulationBoardSnapshot(
            int width,
            int height,
            int playableCellCount,
            int waterTileCount,
            int tick,
            SimulationRunStatus status,
            SpeciesId playerSpecies,
            bool usesCreatureCues,
            SimulationCellSnapshot[] cells,
            int[] grassVertices,
            int[] desertVertices,
            int[] waterVertices,
            int[] shoreVertices,
            int[] burrowCellIndices,
            TerrainUpgradePlacement plantedShrubs,
            IReadOnlyDictionary<SpeciesId, SpeciesRole> speciesRoles,
            IReadOnlyList<SimulationActionCue> camouflageCues)
        {
            Width = width;
            Height = height;
            PlayableCellCount = playableCellCount;
            WaterTileCount = waterTileCount;
            Tick = tick;
            Status = status;
            PlayerSpecies = playerSpecies;
            UsesCreatureCues = usesCreatureCues;
            this.cells = cells;
            this.grassVertices = grassVertices;
            this.desertVertices = desertVertices;
            this.waterVertices = waterVertices;
            this.shoreVertices = shoreVertices;
            this.burrowCellIndices = new HashSet<int>(burrowCellIndices);
            if (plantedShrubs != null)
            {
                plantedShrubCellIndices = new HashSet<int>();
                foreach (var site in plantedShrubs.Sites)
                    plantedShrubCellIndices.Add(site.x + site.y * width);
            }
            this.speciesRoles = speciesRoles;
            CamouflageCues = camouflageCues;
        }

        public static SimulationBoardSnapshot Create(
            SimulationRunState run,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            SpeciesId playerSpecies)
        {
            if (run == null)
            {
                return null;
            }

            var cells = new SimulationCellSnapshot[run.Cells.StorageCount];
            var waterTileCount = run.Cells.StorageCount - run.Cells.Count;
            var hasShore = false;
            for (var y = 0; y < run.Cells.Height; y++)
            {
                for (var x = 0; x < run.Cells.Width; x++)
                {
                    if (!run.Cells.IsPlayableCell(x, y)) continue;
                    var cell = run.Cells.GetCell(x, y);
                    if (cell.TerrainId == TerrainIds.Water) waterTileCount++;
                    if (cell.TerrainId == TerrainIds.Shore) hasShore = true;
                    var terrainMask = TerrainTileResolver.ResolveTerrainMask(run.Cells, x, y, cell.TerrainId);
                    var cues = cell.IsCreature ? run.GetCreatureBoardCues(cell.EntityId) : CreatureBoardCue.None;
                    var hasTrackingTarget = cell.IsCreature && cell.TrackingTargetEntityId > 0 && cell.TrackingTicksRemaining > 0
                        && run.Cells.TryGetCell(cell.TrackingTargetX, cell.TrackingTargetY, out var trackedTarget)
                        && trackedTarget.IsCreature && trackedTarget.EntityId == cell.TrackingTargetEntityId;
                    cells[x + y * run.Cells.Width] = SimulationCellSnapshot.Create(cell, terrainMask, cues, hasTrackingTarget);
                }
            }

            var vertexWidth = run.Cells.Width + 1;
            var grassVertices = new int[vertexWidth * (run.Cells.Height + 1)];
            var desertVertices = new int[grassVertices.Length];
            var waterVertices = waterTileCount > 0 ? new int[grassVertices.Length] : null;
            var shoreVertices = hasShore ? new int[grassVertices.Length] : null;
            for (var y = 0; y <= run.Cells.Height; y++)
            for (var x = 0; x <= run.Cells.Width; x++)
            {
                var index = x + y * vertexWidth;
                grassVertices[index] = TerrainTileResolver.ResolveVertexMask(run.Cells, x, y, TerrainVisualFamily.Grass);
                desertVertices[index] = TerrainTileResolver.ResolveVertexMask(run.Cells, x, y, TerrainVisualFamily.Desert);
                if (waterVertices != null)
                {
                    waterVertices[index] = TerrainTileResolver.ResolveVertexMask(run.Cells, x, y, TerrainVisualFamily.Water);
                }
                if (shoreVertices != null)
                    shoreVertices[index] = TerrainTileResolver.ResolveVertexMask(run.Cells, x, y, TerrainVisualFamily.Shore);
            }

            var speciesRoles = new Dictionary<SpeciesId, SpeciesRole>();
            if (rules != null)
            {
                foreach (var entry in rules)
                {
                    speciesRoles[entry.Key] = entry.Value.Role;
                }
            }

            var camouflageCues = new List<SimulationActionCue>();
            foreach (var cue in run.Metrics.ActionCues)
                if (cue.Kind == SimulationActionKind.Camouflage && cue.Species == playerSpecies)
                    camouflageCues.Add(cue);

            return new SimulationBoardSnapshot(
                run.Cells.Width,
                run.Cells.Height,
                run.Cells.Count,
                waterTileCount,
                run.Tick,
                run.Status,
                playerSpecies,
                run.CreatureProgression != null,
                cells,
                grassVertices,
                desertVertices,
                waterVertices,
                shoreVertices,
                run.CopyRabbitBurrowCellIndices(),
                run.PlantedShrubs,
                speciesRoles,
                camouflageCues.AsReadOnly());
        }

        public int Width { get; }
        public int Height { get; }
        public int PlayableCellCount { get; }
        public int WaterTileCount { get; }
        public bool HasWaterVisuals => waterVertices != null;
        public int Revision => Tick;
        public int Tick { get; }
        public SimulationRunStatus Status { get; }
        public SpeciesId PlayerSpecies { get; }
        public bool UsesCreatureCues { get; }
        public IReadOnlyList<SimulationActionCue> CamouflageCues { get; }
        public IReadOnlyList<SimulationCellSnapshot> Cells => cells;
        public IReadOnlyDictionary<SpeciesId, SpeciesRole> SpeciesRoles => speciesRoles;

        public bool HasPlantedShrubAt(int x, int y) =>
            plantedShrubCellIndices != null && x >= 0 && x < Width && y >= 0 && y < Height
            && plantedShrubCellIndices.Contains(x + y * Width);

        public bool HasBurrowAt(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height)
            {
                return false;
            }

            return burrowCellIndices.Contains(x + y * Width);
        }

        public int GetTerrainVertexMask(int x, int y, TerrainVisualFamily family)
        {
            if (x < 0 || x > Width || y < 0 || y > Height)
            {
                throw new ArgumentOutOfRangeException(nameof(x), $"Vertex ({x}, {y}) is outside the board.");
            }
            var index = x + y * (Width + 1);
            return family switch
            {
                TerrainVisualFamily.Grass => grassVertices[index],
                TerrainVisualFamily.Water => waterVertices?[index] ?? 0,
                TerrainVisualFamily.Shore => shoreVertices?[index] ?? 0,
                _ => desertVertices[index],
            };
        }

        public SimulationCellSnapshot GetCell(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height)
            {
                throw new ArgumentOutOfRangeException(nameof(x), $"Cell ({x}, {y}) is outside the {Width} x {Height} board.");
            }

            return cells[x + y * Width];
        }

        public bool TryGetCell(int x, int y, out SimulationCellSnapshot cell)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height)
            {
                cell = default;
                return false;
            }

            cell = cells[x + y * Width];
            return cell.IsPlayable;
        }
    }

    public readonly struct SimulationCellSnapshot
    {
        SimulationCellSnapshot(SpeciesCell cell, int terrainVariantMask, CreatureBoardCue cues, bool hasTrackingTarget)
        {
            IsPlayable = true;
            IsOccupied = cell.IsOccupied;
            IsCreature = cell.IsCreature;
            IsTerrainResource = cell.IsTerrainResource;
            IsPlantResource = cell.IsPlantResource;
            IsMeatResource = cell.IsMeatResource;
            IsPassable = cell.IsPassable;
            SpeciesId = cell.SpeciesId;
            ResourceSpeciesId = cell.ResourceSpeciesId;
            TerrainId = cell.TerrainId;
            EntityId = cell.EntityId;
            Health = cell.Health;
            Energy = cell.Energy;
            Age = cell.Age;
            FoodEaten = cell.FoodEaten;
            FoodReserve = cell.FoodReserve;
            IsAlpha = cell.IsAlpha;
            TerrainEnergy = cell.TerrainEnergy;
            MovementCost = cell.MovementCost;
            BehaviorState = cell.BehaviorState;
            BehaviorStateTicks = cell.BehaviorStateTicks;
            HasTrackingTarget = hasTrackingTarget;
            IsFollowingScent = cell.ScentMemory.IsActive;
            AttackCooldownTicksRemaining = cell.AttackCooldownTicksRemaining;
            PendingLitterSize = cell.PendingLitterSize;
            GestationTicksRemaining = cell.GestationTicksRemaining;
            GestationTotalTicks = cell.GestationTotalTicks;
            CreatureCues = cues;
            TerrainVariantMask = terrainVariantMask;
        }

        public static SimulationCellSnapshot Create(SpeciesCell cell, int terrainVariantMask,
            CreatureBoardCue cues = CreatureBoardCue.None, bool hasTrackingTarget = false)
        {
            return new SimulationCellSnapshot(cell, terrainVariantMask, cues, hasTrackingTarget);
        }

        public bool IsPlayable { get; }
        public bool IsOccupied { get; }
        public bool IsCreature { get; }
        public bool IsTerrainResource { get; }
        public bool IsPlantResource { get; }
        public bool IsMeatResource { get; }
        public bool IsPassable { get; }
        public SpeciesId SpeciesId { get; }
        public SpeciesId ResourceSpeciesId { get; }
        public TerrainId TerrainId { get; }
        public long EntityId { get; }
        public int Health { get; }
        public int Energy { get; }
        public int Age { get; }
        public int FoodEaten { get; }
        public float FoodReserve { get; }
        public bool IsAlpha { get; }
        public float TerrainEnergy { get; }
        public float MovementCost { get; }
        public SpeciesBehaviorState BehaviorState { get; }
        public int BehaviorStateTicks { get; }
        public bool HasTrackingTarget { get; }
        public bool IsFollowingScent { get; }
        public int AttackCooldownTicksRemaining { get; }
        public int PendingLitterSize { get; }
        public int GestationTicksRemaining { get; }
        public int GestationTotalTicks { get; }
        public CreatureBoardCue CreatureCues { get; }
        public int TerrainVariantMask { get; }
    }
}
