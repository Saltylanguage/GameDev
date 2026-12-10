using System;
using System.Threading;

namespace SaltyGame
{
    internal enum ForageReservePhase : byte
    {
        Idle,
        Refilling,
        Full,
    }

    internal readonly struct SpeciesGestation
    {
        public SpeciesGestation(int ticksRemaining, int litterSize, long mateEntityId, int offspringEnergyPool, int? totalTicks = null)
        {
            if (ticksRemaining < 0 || litterSize < 0 || mateEntityId < 0 || offspringEnergyPool < 0 || totalTicks < ticksRemaining)
            {
                throw new ArgumentOutOfRangeException(nameof(ticksRemaining), "Gestation values cannot be negative.");
            }

            TicksRemaining = ticksRemaining;
            TotalTicks = totalTicks ?? ticksRemaining;
            LitterSize = litterSize;
            MateEntityId = mateEntityId;
            OffspringEnergyPool = offspringEnergyPool;
        }

        public int TicksRemaining { get; }
        public int TotalTicks { get; }
        public int LitterSize { get; }
        public long MateEntityId { get; }
        public int OffspringEnergyPool { get; }
        public bool IsPending => LitterSize > 0;

        public SpeciesGestation Advance() => TicksRemaining > 0
            ? new SpeciesGestation(TicksRemaining - 1, LitterSize, MateEntityId, OffspringEnergyPool, TotalTicks)
            : this;
    }

    public readonly struct SpeciesScentMarker
    {
        public SpeciesScentMarker(SpeciesId ownerSpeciesId, long ownerEntityId, int ticksRemaining, bool isDropping)
        {
            if (!ownerSpeciesId.IsValid || ownerEntityId <= 0 || ticksRemaining <= 0)
            {
                throw new ArgumentException("An active scent needs a species, entity id, and positive lifetime.");
            }

            OwnerSpeciesId = ownerSpeciesId;
            OwnerEntityId = ownerEntityId;
            TicksRemaining = ticksRemaining;
            IsDropping = isDropping;
        }

        public SpeciesId OwnerSpeciesId { get; }
        public long OwnerEntityId { get; }
        public int TicksRemaining { get; }
        public bool IsDropping { get; }
        public bool IsActive => OwnerEntityId > 0 && TicksRemaining > 0;
        public SpeciesScentMarker Advance() => TicksRemaining > 1
            ? new SpeciesScentMarker(OwnerSpeciesId, OwnerEntityId, TicksRemaining - 1, IsDropping)
            : default;
    }

    public readonly struct SpeciesScentMemory
    {
        public SpeciesScentMemory(long targetEntityId, int x, int y, int ticksRemaining, bool sniffedDropping)
        {
            if (targetEntityId <= 0 || ticksRemaining <= 0)
            {
                throw new ArgumentException("An active scent memory needs an entity id and positive lifetime.");
            }

            TargetEntityId = targetEntityId;
            X = x;
            Y = y;
            TicksRemaining = ticksRemaining;
            SniffedDropping = sniffedDropping;
        }

        public long TargetEntityId { get; }
        public int X { get; }
        public int Y { get; }
        public int TicksRemaining { get; }
        public bool SniffedDropping { get; }
        public bool IsActive => TargetEntityId > 0 && TicksRemaining > 0;
        public SpeciesScentMemory Advance() => TicksRemaining > 1
            ? new SpeciesScentMemory(TargetEntityId, X, Y, TicksRemaining - 1, SniffedDropping)
            : default;
    }

    [Obsolete("Use TerrainId and TerrainDefinition instead.")]
    public enum SpeciesTerrain
    {
        Bare,
        Grass,
    }

    public readonly struct SpeciesCell
    {
        public SpeciesCell(
            SpeciesId species,
            int health = 1,
            int energy = 0,
            int age = 0,
            int foodEaten = 0,
            float foodReserve = 0f,
            bool isAlpha = false)
            : this(
                species,
                true,
                health,
                energy,
                age,
                foodEaten,
                foodReserve,
                isAlpha,
                TerrainIds.Bare,
                terrainEnergy: 0f,
                isResourceSpecies: species == SpeciesIds.Plant,
                isResourceTerrain: false,
                isPassable: true,
                movementCost: 1f,
                resourceSpeciesId: species == SpeciesIds.Plant ? species : default,
                behaviorState: SpeciesBehaviorState.Wandering,
                behaviorStateTicks: 0,
                entityId: species == SpeciesIds.Plant ? 0L : AllocateEntityId())
        {
        }

        SpeciesCell(
            SpeciesId species,
            bool isOccupied,
            int health,
            int energy,
            int age,
            int foodEaten,
            float foodReserve,
            bool isAlpha,
            TerrainId terrainId,
            float terrainEnergy,
            bool isResourceSpecies,
            bool isResourceTerrain,
            bool isPassable,
            float movementCost,
            SpeciesId resourceSpeciesId = default,
            SpeciesBehaviorState behaviorState = SpeciesBehaviorState.Wandering,
            int behaviorStateTicks = 0,
            long entityId = 0,
            int attackCooldownTicksRemaining = 0,
            float energyRemainder = 0f,
            long trackingTargetEntityId = 0,
            int trackingTargetX = 0,
            int trackingTargetY = 0,
            int trackingTicksRemaining = 0,
            int reproductionCooldownTicksRemaining = 0,
            ForageReservePhase forageReservePhase = ForageReservePhase.Idle,
            int terrainResourceGrowthElapsedTicks = 0,
            decimal crowdingEnergyRemainder = 0m,
            SpeciesGestation gestation = default,
            SpeciesScentMarker scentMarker = default,
            SpeciesScentMemory scentMemory = default,
            bool isMeatResource = false,
            int lastMovementAge = 0)
        {
            if (health < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(health), health, "Health cannot be negative.");
            }

            if (energy < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(energy), energy, "Energy cannot be negative.");
            }

            if (energyRemainder < 0f || energyRemainder >= 1f || float.IsNaN(energyRemainder) || float.IsInfinity(energyRemainder))
            {
                throw new ArgumentOutOfRangeException(nameof(energyRemainder), energyRemainder, "Energy remainder must be between zero and one.");
            }

            if (crowdingEnergyRemainder < 0m || crowdingEnergyRemainder >= 1m)
            {
                throw new ArgumentOutOfRangeException(nameof(crowdingEnergyRemainder), crowdingEnergyRemainder, "Crowding energy remainder must be finite and between zero and one.");
            }

            if (age < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(age), age, "Age cannot be negative.");
            }

            if (foodEaten < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(foodEaten), foodEaten, "Food eaten cannot be negative.");
            }

            if (foodReserve < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(foodReserve), foodReserve, "Food reserve cannot be negative.");
            }

            if (terrainEnergy < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(terrainEnergy), terrainEnergy, "Terrain energy cannot be negative.");
            }

            if (movementCost <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(movementCost), movementCost, "Movement cost must be greater than zero.");
            }

            if (behaviorStateTicks < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(behaviorStateTicks),
                    behaviorStateTicks,
                    "Behavior state ticks cannot be negative.");
            }

            if (attackCooldownTicksRemaining < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackCooldownTicksRemaining),
                    attackCooldownTicksRemaining,
                    "Attack cooldown ticks cannot be negative.");
            }

            if (reproductionCooldownTicksRemaining < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reproductionCooldownTicksRemaining),
                    reproductionCooldownTicksRemaining,
                    "Reproduction cooldown ticks cannot be negative.");
            }

            if (terrainResourceGrowthElapsedTicks < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(terrainResourceGrowthElapsedTicks),
                    terrainResourceGrowthElapsedTicks,
                    "Terrain resource growth ticks cannot be negative.");
            }

            if (trackingTargetEntityId < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(trackingTargetEntityId),
                    trackingTargetEntityId,
                    "Tracking target entity id cannot be negative.");
            }

            if (trackingTicksRemaining < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(trackingTicksRemaining),
                    trackingTicksRemaining,
                    "Tracking ticks cannot be negative.");
            }

            IsOccupied = isOccupied;
            SpeciesId = species;
            Health = health;
            Energy = energy;
            EnergyRemainder = energyRemainder;
            CrowdingEnergyRemainder = crowdingEnergyRemainder;
            Age = age;
            LastMovementAge = lastMovementAge;
            FoodEaten = foodEaten;
            FoodReserve = foodReserve;
            IsAlpha = isAlpha && isOccupied && !isResourceSpecies;
            this.terrainId = terrainId;
            TerrainEnergy = terrainEnergy;
            this.isResourceSpecies = isResourceSpecies;
            this.isMeatResource = isMeatResource && isOccupied && isResourceSpecies;
            this.isResourceTerrain = isResourceTerrain;
            this.resourceSpeciesId = resourceSpeciesId;
            this.isPassable = isPassable;
            this.movementCost = movementCost;
            BehaviorState = behaviorState;
            BehaviorStateTicks = behaviorStateTicks;
            AttackCooldownTicksRemaining = attackCooldownTicksRemaining;
            ReproductionCooldownTicksRemaining = reproductionCooldownTicksRemaining;
            Gestation = isOccupied && !isResourceSpecies ? gestation : default;
            TerrainResourceGrowthElapsedTicks = terrainResourceGrowthElapsedTicks;
            ForagePhase = isOccupied && !isResourceSpecies
                ? forageReservePhase
                : ForageReservePhase.Idle;
            TrackingTargetEntityId = isOccupied && !isResourceSpecies ? trackingTargetEntityId : 0L;
            TrackingTargetX = TrackingTargetEntityId > 0 ? trackingTargetX : 0;
            TrackingTargetY = TrackingTargetEntityId > 0 ? trackingTargetY : 0;
            TrackingTicksRemaining = TrackingTargetEntityId > 0 ? trackingTicksRemaining : 0;
            ScentMarker = scentMarker;
            ScentMemory = isOccupied && !isResourceSpecies ? scentMemory : default;
            EntityId = isOccupied && !isResourceSpecies
                ? entityId > 0 ? entityId : AllocateEntityId()
                : 0L;
        }

        readonly bool isResourceSpecies;
        readonly bool isMeatResource;
        readonly bool isResourceTerrain;
        readonly SpeciesId resourceSpeciesId;
        readonly TerrainId terrainId;
        readonly bool isPassable;
        readonly float movementCost;
        static long nextEntityId;

        static long AllocateEntityId()
        {
            return Interlocked.Increment(ref nextEntityId);
        }

        public static SpeciesCell Empty => new SpeciesCell(
            default,
            false,
            0,
            0,
            0,
            0,
            0f,
            false,
            TerrainIds.Bare,
            0f,
                isResourceSpecies: false,
                isResourceTerrain: false,
                isPassable: true,
                movementCost: 1f);

        public static SpeciesCell Grass(float energy)
        {
            return Grass(SpeciesIds.Plant, energy);
        }

        public static SpeciesCell Grass(SpeciesId resourceSpecies, float energy)
        {
            return FromTerrain(TerrainDefaults.Grass, energy, resourceSpecies);
        }

        public static SpeciesCell FromTerrain(
            TerrainDefinition definition,
            float energy = 0f,
            SpeciesId resourceSpecies = default)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            return new SpeciesCell(
                resourceSpecies,
                false,
                0,
                0,
                0,
                0,
                0f,
                false,
                definition.Id,
                energy,
                isResourceSpecies: false,
                isResourceTerrain: definition.ProvidesResource,
                isPassable: definition.IsPassable,
                movementCost: definition.MovementCost,
                resourceSpeciesId: resourceSpecies);
        }

        public SpeciesCell WithPlantResource(
            TerrainDefinition resourceTerrain,
            SpeciesId resourceSpecies,
            float energy)
        {
            if (resourceTerrain == null || !resourceTerrain.ProvidesResource)
            {
                throw new ArgumentException("A plant resource terrain is required.", nameof(resourceTerrain));
            }

            if (!resourceSpecies.IsValid || energy < 0f || float.IsNaN(energy) || float.IsInfinity(energy))
            {
                throw new ArgumentOutOfRangeException(nameof(energy), energy,
                    "A valid resource species and finite non-negative energy are required.");
            }

            if (!IsCreature)
            {
                return FromTerrain(resourceTerrain, energy, resourceSpecies);
            }

            return new SpeciesCell(
                SpeciesId,
                true,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                resourceTerrain.Id,
                energy,
                isResourceSpecies: false,
                isResourceTerrain: true,
                isPassable: resourceTerrain.IsPassable,
                movementCost: resourceTerrain.MovementCost,
                resourceSpeciesId: resourceSpecies,
                behaviorState: BehaviorState,
                behaviorStateTicks: BehaviorStateTicks,
                entityId: EntityId,
                attackCooldownTicksRemaining: AttackCooldownTicksRemaining,
                energyRemainder: EnergyRemainder,
                crowdingEnergyRemainder: CrowdingEnergyRemainder,
                trackingTargetEntityId: TrackingTargetEntityId,
                trackingTargetX: TrackingTargetX,
                trackingTargetY: TrackingTargetY,
                trackingTicksRemaining: TrackingTicksRemaining,
                reproductionCooldownTicksRemaining: ReproductionCooldownTicksRemaining,
                forageReservePhase: ForagePhase,
                terrainResourceGrowthElapsedTicks: 0,
                gestation: Gestation,
                lastMovementAge: LastMovementAge);
        }

        public bool IsOccupied { get; }
        public bool IsCreature => IsOccupied && !isResourceSpecies;
        public bool IsTerrainResource => isResourceTerrain && TerrainEnergy > 0f;
        public bool IsPlantResource => IsTerrainResource
            || (IsOccupied && isResourceSpecies && !isMeatResource);
        public bool IsMeatResource => IsOccupied
            && isResourceSpecies
            && isMeatResource
            && FoodReserve > 0f;
        public SpeciesId ResourceSpeciesId => isResourceTerrain ? resourceSpeciesId : default;
        public bool IsPassable => !terrainId.IsValid || isPassable;
        public float MovementCost => terrainId.IsValid ? movementCost : 1f;
        public SpeciesId SpeciesId { get; }
        public long EntityId { get; }

        [Obsolete("Use SpeciesId instead.")]
        public SpeciesArchetype Species => SpeciesId.ToLegacyArchetype(SpeciesId);

        public TerrainId TerrainId => terrainId.IsValid ? terrainId : TerrainIds.Bare;

        [Obsolete("Use TerrainId instead.")]
        public SpeciesTerrain Terrain => TerrainId == TerrainIds.Grass
            ? SpeciesTerrain.Grass
            : SpeciesTerrain.Bare;

        public bool IsGrass => TerrainId == TerrainIds.Grass;
        public float TerrainEnergy { get; }
        public int Health { get; }
        public int Energy { get; }
        public float EnergyRemainder { get; }
        public decimal CrowdingEnergyRemainder { get; }
        public int Age { get; }
        internal int LastMovementAge { get; }
        public int FoodEaten { get; }
        public float FoodReserve { get; }
        public bool IsAlpha { get; }
        public SpeciesBehaviorState BehaviorState { get; }
        public int BehaviorStateTicks { get; }
        public int AttackCooldownTicksRemaining { get; }
        public int ReproductionCooldownTicksRemaining { get; }
        public int GestationTicksRemaining => Gestation.TicksRemaining;
        public int GestationTotalTicks => Gestation.TotalTicks;
        public int PendingLitterSize => Gestation.LitterSize;
        internal SpeciesGestation Gestation { get; }
        public int TerrainResourceGrowthElapsedTicks { get; }
        internal ForageReservePhase ForagePhase { get; }
        public long TrackingTargetEntityId { get; }
        public int TrackingTargetX { get; }
        public int TrackingTargetY { get; }
        public int TrackingTicksRemaining { get; }
        public SpeciesScentMarker ScentMarker { get; }
        public SpeciesScentMemory ScentMemory { get; }

        public SpeciesCell WithEntity(
            SpeciesId species,
            int health,
            int energy,
            int age,
            int foodEaten,
            float foodReserve,
            bool isAlpha = false,
            long entityId = 0,
            float? energyRemainder = null,
            int? reproductionCooldownTicksRemaining = null,
            decimal? crowdingEnergyRemainder = null,
            int? lastMovementAge = null)
        {
            var resolvedEntityId = entityId > 0
                ? entityId
                : IsCreature && SpeciesId == species
                    ? EntityId
                    : AllocateEntityId();
            var resolvedEnergyRemainder = energyRemainder ?? (IsCreature && SpeciesId == species ? EnergyRemainder : 0f);
            var preserveTracking = IsCreature
                && SpeciesId == species
                && resolvedEntityId == EntityId;
            var resolvedReproductionCooldown = reproductionCooldownTicksRemaining
                ?? (IsCreature && SpeciesId == species && resolvedEntityId == EntityId
                    ? ReproductionCooldownTicksRemaining
                    : 0);
            return new SpeciesCell(
                species,
                true,
                health,
                energy,
                age,
                foodEaten,
                foodReserve,
                isAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies: species == SpeciesIds.Plant,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId: resourceSpeciesId,
                behaviorState: BehaviorState,
                behaviorStateTicks: BehaviorStateTicks,
                entityId: resolvedEntityId,
                attackCooldownTicksRemaining: AttackCooldownTicksRemaining,
                energyRemainder: resolvedEnergyRemainder,
                crowdingEnergyRemainder: crowdingEnergyRemainder ?? (preserveTracking ? CrowdingEnergyRemainder : 0m),
                trackingTargetEntityId: preserveTracking ? TrackingTargetEntityId : 0L,
                trackingTargetX: preserveTracking ? TrackingTargetX : 0,
                trackingTargetY: preserveTracking ? TrackingTargetY : 0,
                trackingTicksRemaining: preserveTracking ? TrackingTicksRemaining : 0,
                reproductionCooldownTicksRemaining: resolvedReproductionCooldown,
                forageReservePhase: IsCreature && resolvedEntityId == EntityId
                    ? ForagePhase
                    : ForageReservePhase.Idle,
                terrainResourceGrowthElapsedTicks: TerrainResourceGrowthElapsedTicks,
                gestation: preserveTracking ? Gestation : default,
                scentMarker: ScentMarker,
                scentMemory: preserveTracking ? ScentMemory : default,
                lastMovementAge: Math.Max(0, Math.Min(age, lastMovementAge ?? (preserveTracking ? LastMovementAge : 0))));
        }

        public SpeciesCell WithMeatResource(SpeciesId species, float energy)
        {
            if (!species.IsValid)
            {
                throw new ArgumentException("Meat needs a valid prey species id.", nameof(species));
            }

            if (species == SpeciesIds.Plant)
            {
                throw new ArgumentException("Plant food cannot be represented as meat.", nameof(species));
            }

            if (energy < 0f || float.IsNaN(energy) || float.IsInfinity(energy))
            {
                throw new ArgumentOutOfRangeException(nameof(energy), energy,
                    "Meat energy must be finite and non-negative.");
            }

            return energy <= 0f
                ? WithoutEntity()
                : new SpeciesCell(
                    species,
                    true,
                    0,
                    0,
                    0,
                    0,
                    energy,
                    false,
                    TerrainId,
                    TerrainEnergy,
                    isResourceSpecies: true,
                    isResourceTerrain,
                    IsPassable,
                    MovementCost,
                    resourceSpeciesId,
                    scentMarker: ScentMarker,
                    isMeatResource: true);
        }

        public SpeciesCell WithMeatEnergy(float energy)
        {
            if (!IsMeatResource)
            {
                throw new InvalidOperationException("Only meat resources can change meat energy.");
            }

            if (energy < 0f || float.IsNaN(energy) || float.IsInfinity(energy))
            {
                throw new ArgumentOutOfRangeException(nameof(energy), energy,
                    "Meat energy must be finite and non-negative.");
            }

            return energy <= 0f
                ? WithoutEntity()
                : new SpeciesCell(
                    SpeciesId,
                    true,
                    0,
                    0,
                    0,
                    0,
                    energy,
                    false,
                    TerrainId,
                    TerrainEnergy,
                    isResourceSpecies: true,
                    isResourceTerrain,
                    IsPassable,
                    MovementCost,
                    resourceSpeciesId,
                    scentMarker: ScentMarker,
                    isMeatResource: true);
        }

        internal SpeciesCell PlaceCreatureOn(SpeciesCell tile)
        {
            return new SpeciesCell(SpeciesId, true, Health, Energy, Age, FoodEaten, FoodReserve, IsAlpha,
                tile.TerrainId, tile.TerrainEnergy, false, tile.isResourceTerrain, tile.IsPassable,
                tile.MovementCost, tile.resourceSpeciesId, BehaviorState, BehaviorStateTicks, EntityId,
                AttackCooldownTicksRemaining, EnergyRemainder, TrackingTargetEntityId, TrackingTargetX,
                TrackingTargetY, TrackingTicksRemaining, ReproductionCooldownTicksRemaining, ForagePhase,
                tile.TerrainResourceGrowthElapsedTicks, CrowdingEnergyRemainder, Gestation, tile.ScentMarker, ScentMemory,
                lastMovementAge: LastMovementAge);
        }

        public SpeciesCell WithBehaviorState(SpeciesBehaviorState state, int ticks = 0)
        {
            if (!IsCreature)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId,
                true,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId,
                state,
                ticks,
                EntityId,
                AttackCooldownTicksRemaining,
                EnergyRemainder,
                TrackingTargetEntityId,
                TrackingTargetX,
                TrackingTargetY,
                TrackingTicksRemaining,
                ReproductionCooldownTicksRemaining,
                ForagePhase,
                TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder,
                Gestation,
                ScentMarker,
                ScentMemory, lastMovementAge: LastMovementAge);
        }

        public SpeciesCell WithAttackCooldown(int ticks)
        {
            if (ticks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ticks), ticks, "Attack cooldown ticks cannot be negative.");
            }

            if (!IsCreature)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId,
                true,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId,
                BehaviorState,
                BehaviorStateTicks,
                EntityId,
                ticks,
                EnergyRemainder,
                TrackingTargetEntityId,
                TrackingTargetX,
                TrackingTargetY,
                TrackingTicksRemaining,
                ReproductionCooldownTicksRemaining,
                ForagePhase,
                TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder,
                Gestation,
                ScentMarker,
                ScentMemory, lastMovementAge: LastMovementAge);
        }

        public SpeciesCell WithTrackingTarget(long entityId, int x, int y, int ticksRemaining)
        {
            if (!IsCreature)
            {
                return this;
            }

            if (entityId <= 0 || ticksRemaining <= 0)
            {
                entityId = 0;
                x = 0;
                y = 0;
                ticksRemaining = 0;
            }

            return new SpeciesCell(
                SpeciesId,
                true,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId,
                BehaviorState,
                BehaviorStateTicks,
                EntityId,
                AttackCooldownTicksRemaining,
                EnergyRemainder,
                entityId,
                x,
                y,
                ticksRemaining,
                ReproductionCooldownTicksRemaining,
                ForagePhase,
                TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder,
                Gestation,
                ScentMarker,
                ScentMemory, lastMovementAge: LastMovementAge);
        }

        public SpeciesCell WithoutEntity()
        {
            return TerrainId == TerrainIds.Bare
                ? Empty.WithScentMarker(ScentMarker)
                : new SpeciesCell(
                    resourceSpeciesId.IsValid ? resourceSpeciesId : SpeciesId,
                    false,
                    0,
                    0,
                    0,
                    0,
                    0f,
                false,
                    TerrainId,
                    TerrainEnergy,
                    isResourceSpecies: false,
                    isResourceTerrain,
                    IsPassable,
                    MovementCost,
                    resourceSpeciesId: resourceSpeciesId,
                    terrainResourceGrowthElapsedTicks: TerrainResourceGrowthElapsedTicks,
                    scentMarker: ScentMarker);
        }

        public SpeciesCell WithoutPlantResource()
        {
            if (isResourceTerrain)
            {
                if (!IsOccupied)
                {
                    return Empty.WithScentMarker(ScentMarker);
                }

                var bare = TerrainDefaults.Bare;
                return new SpeciesCell(
                    SpeciesId,
                    IsOccupied,
                    Health,
                    Energy,
                    Age,
                    FoodEaten,
                    FoodReserve,
                    IsAlpha,
                    bare.Id,
                    terrainEnergy: 0f,
                    isResourceSpecies: isResourceSpecies,
                    isResourceTerrain: false,
                    isPassable: bare.IsPassable,
                    movementCost: bare.MovementCost,
                    resourceSpeciesId: default,
                    behaviorState: BehaviorState,
                    behaviorStateTicks: BehaviorStateTicks,
                    entityId: EntityId,
                    attackCooldownTicksRemaining: AttackCooldownTicksRemaining,
                    energyRemainder: EnergyRemainder,
                    crowdingEnergyRemainder: CrowdingEnergyRemainder,
                    trackingTargetEntityId: TrackingTargetEntityId,
                    trackingTargetX: TrackingTargetX,
                    trackingTargetY: TrackingTargetY,
                    trackingTicksRemaining: TrackingTicksRemaining,
                    reproductionCooldownTicksRemaining: ReproductionCooldownTicksRemaining,
                    gestation: Gestation,
                    scentMarker: ScentMarker,
                    scentMemory: ScentMemory,
                    isMeatResource: isMeatResource, lastMovementAge: LastMovementAge);
            }

            return IsOccupied && isResourceSpecies ? WithoutEntity() : this;
        }

        public SpeciesCell WithAlpha(int healthBonus, int energyBonus)
        {
            if (!IsCreature || healthBonus < 0 || energyBonus < 0)
            {
                return this;
            }

            return WithEntity(
                SpeciesId,
                Health + healthBonus,
                Energy + energyBonus,
                Age,
                FoodEaten,
                FoodReserve,
                isAlpha: true);
        }

        public SpeciesCell WithTerrainEnergy(float energy)
        {
            if (!isResourceTerrain)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId,
                IsOccupied,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                energy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId: resourceSpeciesId,
                behaviorState: BehaviorState,
                behaviorStateTicks: BehaviorStateTicks,
                entityId: EntityId,
                attackCooldownTicksRemaining: AttackCooldownTicksRemaining,
                energyRemainder: EnergyRemainder,
                crowdingEnergyRemainder: CrowdingEnergyRemainder,
                trackingTargetEntityId: TrackingTargetEntityId,
                trackingTargetX: TrackingTargetX,
                trackingTargetY: TrackingTargetY,
                trackingTicksRemaining: TrackingTicksRemaining,
                reproductionCooldownTicksRemaining: ReproductionCooldownTicksRemaining,
                forageReservePhase: ForagePhase,
                terrainResourceGrowthElapsedTicks: energy > 0f
                    ? TerrainResourceGrowthElapsedTicks
                    : 0,
                gestation: Gestation,
                scentMarker: ScentMarker,
                scentMemory: ScentMemory,
                isMeatResource: isMeatResource, lastMovementAge: LastMovementAge);
        }

        public SpeciesCell WithTerrainResourceGrowthElapsedTicks(int ticks)
        {
            if (ticks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ticks), ticks, "Terrain resource growth ticks cannot be negative.");
            }

            if (!IsTerrainResource)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId,
                IsOccupied,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId: resourceSpeciesId,
                behaviorState: BehaviorState,
                behaviorStateTicks: BehaviorStateTicks,
                entityId: EntityId,
                attackCooldownTicksRemaining: AttackCooldownTicksRemaining,
                energyRemainder: EnergyRemainder,
                crowdingEnergyRemainder: CrowdingEnergyRemainder,
                trackingTargetEntityId: TrackingTargetEntityId,
                trackingTargetX: TrackingTargetX,
                trackingTargetY: TrackingTargetY,
                trackingTicksRemaining: TrackingTicksRemaining,
                reproductionCooldownTicksRemaining: ReproductionCooldownTicksRemaining,
                forageReservePhase: ForagePhase,
                terrainResourceGrowthElapsedTicks: ticks,
                gestation: Gestation,
                scentMarker: ScentMarker,
                scentMemory: ScentMemory,
                isMeatResource: isMeatResource, lastMovementAge: LastMovementAge);
        }

        public SpeciesCell WithReproductionCooldown(int ticks)
        {
            if (ticks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ticks), ticks, "Reproduction cooldown ticks cannot be negative.");
            }

            if (!IsCreature)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId,
                true,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId,
                BehaviorState,
                BehaviorStateTicks,
                EntityId,
                AttackCooldownTicksRemaining,
                EnergyRemainder,
                TrackingTargetEntityId,
                TrackingTargetX,
                TrackingTargetY,
                TrackingTicksRemaining,
                ticks,
                ForagePhase,
                TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder,
                Gestation,
                ScentMarker,
                ScentMemory, lastMovementAge: LastMovementAge);
        }

        internal SpeciesCell WithGestation(SpeciesGestation pending)
        {
            if (!IsCreature)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId,
                true,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId,
                BehaviorState,
                BehaviorStateTicks,
                EntityId,
                AttackCooldownTicksRemaining,
                EnergyRemainder,
                TrackingTargetEntityId,
                TrackingTargetX,
                TrackingTargetY,
                TrackingTicksRemaining,
                ReproductionCooldownTicksRemaining,
                ForagePhase,
                TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder,
                pending,
                ScentMarker,
                ScentMemory, lastMovementAge: LastMovementAge);
        }

        internal SpeciesCell WithForageReservePhase(ForageReservePhase phase)
        {
            if (!IsCreature)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId,
                true,
                Health,
                Energy,
                Age,
                FoodEaten,
                FoodReserve,
                IsAlpha,
                TerrainId,
                TerrainEnergy,
                isResourceSpecies,
                isResourceTerrain,
                IsPassable,
                MovementCost,
                resourceSpeciesId,
                BehaviorState,
                BehaviorStateTicks,
                EntityId,
                AttackCooldownTicksRemaining,
                EnergyRemainder,
                TrackingTargetEntityId,
                TrackingTargetX,
                TrackingTargetY,
                TrackingTicksRemaining,
                ReproductionCooldownTicksRemaining,
                phase,
                TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder,
                Gestation,
                ScentMarker,
                ScentMemory, lastMovementAge: LastMovementAge);
        }

        public SpeciesCell WithScentMarker(SpeciesScentMarker marker)
        {
            return new SpeciesCell(
                SpeciesId, IsOccupied, Health, Energy, Age, FoodEaten, FoodReserve, IsAlpha,
                TerrainId, TerrainEnergy, isResourceSpecies, isResourceTerrain, IsPassable,
                MovementCost, resourceSpeciesId, BehaviorState, BehaviorStateTicks, EntityId,
                AttackCooldownTicksRemaining, EnergyRemainder, TrackingTargetEntityId,
                TrackingTargetX, TrackingTargetY, TrackingTicksRemaining,
                ReproductionCooldownTicksRemaining, ForagePhase, TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder, Gestation, marker, ScentMemory, isMeatResource, LastMovementAge);
        }

        public SpeciesCell WithScentMemory(SpeciesScentMemory memory)
        {
            if (!IsCreature)
            {
                return this;
            }

            return new SpeciesCell(
                SpeciesId, IsOccupied, Health, Energy, Age, FoodEaten, FoodReserve, IsAlpha,
                TerrainId, TerrainEnergy, isResourceSpecies, isResourceTerrain, IsPassable,
                MovementCost, resourceSpeciesId, BehaviorState, BehaviorStateTicks, EntityId,
                AttackCooldownTicksRemaining, EnergyRemainder, TrackingTargetEntityId,
                TrackingTargetX, TrackingTargetY, TrackingTicksRemaining,
                ReproductionCooldownTicksRemaining, ForagePhase, TerrainResourceGrowthElapsedTicks,
                CrowdingEnergyRemainder, Gestation, ScentMarker, memory,
                lastMovementAge: LastMovementAge);
        }
    }
}
