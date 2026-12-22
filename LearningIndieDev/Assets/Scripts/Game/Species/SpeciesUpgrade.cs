using System;
using System.Collections.Generic;
using System.Globalization;

namespace SaltyGame
{
    public enum SpeciesUpgradeType
    {
        MovementSpeed,
        AttackAmount,
        AttackModifier,
        DamageAmount,
        BlockAmount,
        MaximumHealth,
        DigestionEnergyBonus,
        CrowdingTolerance,
        FleeMovementSpeedBonus,
        VisionRange,
        ForageBelowEnergy,
        ReproductionChance,
        TrackingPersistenceSteps,
        PopulationReinforcement,
        LitterMinimum,
        LitterMaximum,
        GestationReductionPercent,
        PreContactAvoidanceChance,
        CrowdingEnergyReduction,
        SeedDropChance,
        PredatorDetectionRangeBonus,
        CamouflageChance,
        StarvingEnergyThreshold,
        StarvingMovementSpeedBonus,
    }

    public sealed class SpeciesUpgrade
    {
        public SpeciesUpgrade(string id, int cost, SpeciesUpgradeType type, float value)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Upgrade id cannot be empty.", nameof(id));
            }

            if (cost < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cost), cost, "Upgrade cost cannot be negative.");
            }

            if (value <= 0f || float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Upgrade value must be finite and greater than zero.");
            }

            if (type == SpeciesUpgradeType.PopulationReinforcement
                && (value > int.MaxValue || value != Math.Truncate(value)))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "Population reinforcement must be a positive whole number.");
            }

            Id = id;
            Cost = cost;
            Type = type;
            Value = value;
        }

        public string Id { get; }
        public int Cost { get; }
        public SpeciesUpgradeType Type { get; }
        public float Value { get; }

        public SpeciesUpgradeSnapshot CreateSnapshot(SpeciesId targetSpecies)
        {
            if (Type == SpeciesUpgradeType.CamouflageChance && targetSpecies.Value != "rabbit")
                throw new ArgumentException("Camouflage is a Rabbit Mutation.", nameof(targetSpecies));

            var modifiers = new List<SpeciesUpgradeModifier>();
            switch (Type)
            {
                case SpeciesUpgradeType.MovementSpeed:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.MovementSpeed, Value));
                    break;
                case SpeciesUpgradeType.AttackAmount:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.AttackAmount, Value));
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.AttackModifier, Value));
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.DamageAmount, Value));
                    break;
                case SpeciesUpgradeType.AttackModifier:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.AttackModifier, Value));
                    break;
                case SpeciesUpgradeType.DamageAmount:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.DamageAmount, Value));
                    break;
                case SpeciesUpgradeType.BlockAmount:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.BlockAmount, Value));
                    break;
                case SpeciesUpgradeType.MaximumHealth:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.MaximumHealth, Value));
                    break;
                case SpeciesUpgradeType.ReproductionChance:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.ReproductionChance, Value));
                    break;
                case SpeciesUpgradeType.DigestionEnergyBonus:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.DigestionEnergyBonus, Value));
                    break;
                case SpeciesUpgradeType.SeedDropChance:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.SeedDropChance, Value));
                    break;
                case SpeciesUpgradeType.CrowdingEnergyReduction:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.CrowdingEnergyReduction, Value));
                    break;
                case SpeciesUpgradeType.CrowdingTolerance:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.CrowdingTolerance, Value));
                    break;
                case SpeciesUpgradeType.FleeMovementSpeedBonus:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.FleeMovementSpeedBonus, Value));
                    break;
                case SpeciesUpgradeType.VisionRange:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.VisionRange, Value));
                    break;
                case SpeciesUpgradeType.ForageBelowEnergy:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.ForageBelowEnergy, Value));
                    break;
                case SpeciesUpgradeType.StarvingEnergyThreshold:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.StarvingEnergyThreshold, Value));
                    break;
                case SpeciesUpgradeType.StarvingMovementSpeedBonus:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.StarvingMovementSpeedBonus, Value));
                    break;
                case SpeciesUpgradeType.TrackingPersistenceSteps:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.TrackingPersistenceSteps, Value));
                    break;
                case SpeciesUpgradeType.PredatorDetectionRangeBonus:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.PredatorDetectionRangeBonus, Value));
                    break;
                case SpeciesUpgradeType.CamouflageChance:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.CamouflageChance, Value));
                    break;
                case SpeciesUpgradeType.PopulationReinforcement:
                case SpeciesUpgradeType.GestationReductionPercent:
                case SpeciesUpgradeType.PreContactAvoidanceChance:
                    break;
                case SpeciesUpgradeType.LitterMinimum:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.LitterMinimum, Value));
                    break;
                case SpeciesUpgradeType.LitterMaximum:
                    modifiers.Add(new SpeciesUpgradeModifier(SpeciesAttributeIds.LitterMaximum, Value));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(Type), Type, "Unknown upgrade type.");
            }

            return new SpeciesUpgradeSnapshot(
                Id,
                targetSpecies.Value == "rabbit" && Id == SpeciesUpgradeCatalog.FasterMovementId
                    ? "LONG STRIDE" : SpeciesUpgradeCatalog.GetDisplayName(Id),
                Type == SpeciesUpgradeType.SeedDropChance
                    ? $"Add {(Value * 100f).ToString("0.###", CultureInfo.InvariantCulture)} percentage points of planting chance per eligible step. Spend one stored food only on success."
                    : Type == SpeciesUpgradeType.BlockAmount
                    ? $"Increase block by {(int)Value} for this journey."
                    : Type == SpeciesUpgradeType.MaximumHealth
                    ? $"Gain {(int)Value} health. A Rabbit can survive one basic Fox attack."
                    : Type == SpeciesUpgradeType.MovementSpeed
                    ? $"Increase movement speed by {Value.ToString("0.##", CultureInfo.InvariantCulture)} for this journey."
                    : Type == SpeciesUpgradeType.DigestionEnergyBonus
                    ? $"Gain {Value.ToString("0.##", CultureInfo.InvariantCulture)} more energy from food."
                    : Type == SpeciesUpgradeType.ReproductionChance
                    ? $"Increase reproduction chance by {(Value * 100f).ToString("0.###", CultureInfo.InvariantCulture)} percentage points."
                    : Type == SpeciesUpgradeType.CrowdingEnergyReduction
                    ? $"Reduce the original extra crowding energy cost by {(Value * 100f).ToString("0.###", CultureInfo.InvariantCulture)} percentage points."
                    : Type == SpeciesUpgradeType.PreContactAvoidanceChance
                    ? $"Add {(Value * 100f).ToString("0.###", CultureInfo.InvariantCulture)} percentage points of pre-contact attack avoidance."
                    : Type == SpeciesUpgradeType.FleeMovementSpeedBonus
                    ? $"Increase movement speed by {Value.ToString("0.##", CultureInfo.InvariantCulture)} while Threatened."
                    : Type == SpeciesUpgradeType.VisionRange
                    ? $"Increase vision range by {(int)Value} tiles for this journey."
                    : Type == SpeciesUpgradeType.TrackingPersistenceSteps
                    ? $"Extend target tracking memory by {(int)Value} simulation steps."
                    : Type == SpeciesUpgradeType.PredatorDetectionRangeBonus
                    ? $"Detect predators {(int)Value} tiles farther away."
                    : Type == SpeciesUpgradeType.CamouflageChance
                    ? $"{Value:P0} chance to go unseen when a Fox scans for prey. Nearby Foxes or Foxes already tracking you can still find you."
                    : Type == SpeciesUpgradeType.StarvingEnergyThreshold
                    ? $"Start urgently seeking food at {(int)Value} more energy."
                    : Type == SpeciesUpgradeType.StarvingMovementSpeedBonus
                    ? $"Increase movement speed by {Value.ToString("0.##", CultureInfo.InvariantCulture)} while Starving."
                    : Type == SpeciesUpgradeType.PopulationReinforcement
                    ? $"Add {(int)Value} {targetSpecies.Value} to the next phase."
                    : Type == SpeciesUpgradeType.LitterMinimum
                        ? $"Increase the minimum litter size by {(int)Value}."
                        : Type == SpeciesUpgradeType.LitterMaximum
                            ? $"Increase the maximum litter size by {(int)Value}; rank 3 also raises the minimum to 2."
                    : Type == SpeciesUpgradeType.GestationReductionPercent
                        ? $"Reduce Rabbit gestation time by {(int)Value}% per rank, up to three ranks."
                    : "Legacy upgrade converted to the run upgrade contract.",
                targetSpecies,
                Cost,
                modifiers,
                populationToAdd: Type == SpeciesUpgradeType.PopulationReinforcement ? (int)Value : 0,
                preContactAvoidanceChanceBonus: Type == SpeciesUpgradeType.PreContactAvoidanceChance ? Value : 0f);
        }

        public SpeciesRules Apply(SpeciesRules rules)
        {
            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            // Avoidance belongs to the run's experimental options, not movement rules.
            if (Type == SpeciesUpgradeType.PreContactAvoidanceChance)
            {
                return rules;
            }
            if (Type == SpeciesUpgradeType.CamouflageChance)
            {
                return SpeciesAttributeRegistry.Apply(rules, new SpeciesUpgradeModifier(SpeciesAttributeIds.CamouflageChance, Value));
            }
            if (Type == SpeciesUpgradeType.StarvingEnergyThreshold || Type == SpeciesUpgradeType.StarvingMovementSpeedBonus)
            {
                var attribute = Type == SpeciesUpgradeType.StarvingEnergyThreshold
                    ? SpeciesAttributeIds.StarvingEnergyThreshold : SpeciesAttributeIds.StarvingMovementSpeedBonus;
                return SpeciesAttributeRegistry.Apply(rules, new SpeciesUpgradeModifier(attribute, Value));
            }
            if (Type == SpeciesUpgradeType.GestationReductionPercent)
            {
                var adjustedTicks = SpeciesUpgradeCatalog.GetGestationTicksAfterReduction(rules.GestationTicks, (int)Value);
                if (adjustedTicks == rules.GestationTicks) return rules;
                return SpeciesAttributeRegistry.Apply(rules, new SpeciesUpgradeModifier(
                    SpeciesAttributeIds.GestationTicks, adjustedTicks - rules.GestationTicks));
            }

            var movementSpeed = rules.MovementSpeed;
            var attackAmount = rules.AttackAmount;
            var attackModifier = rules.AttackModifier;
            var damageAmount = rules.DamageAmount;
            var blockAmount = rules.BlockAmount;
            var maximumHealth = rules.MaximumHealth;
            var reproductionChance = rules.ReproductionChance;
            var digestionEnergyBonus = rules.DigestionEnergyBonus;
            var seedDropChance = rules.SeedDropChance;
            var crowdingTolerance = rules.CrowdingTolerance;
            var crowdingEnergyReduction = rules.CrowdingEnergyReduction;
            var fleeMovementSpeedBonus = rules.FleeMovementSpeedBonus;
            var visionRange = rules.Awareness.VisionRange;
            var intelligence = rules.Awareness.Intelligence;
            var predatorDetectionRangeBonus = rules.Awareness.PredatorDetectionRangeBonus;
            var forageBelowEnergy = rules.ForageBelowEnergy;
            var trackingPersistenceSteps = rules.TrackingPersistenceSteps;
            var litterMinimum = rules.LitterMinimum;
            var litterMaximum = rules.LitterMaximum;
            switch (Type)
            {
                case SpeciesUpgradeType.MovementSpeed:
                    movementSpeed += Value;
                    break;
                case SpeciesUpgradeType.AttackAmount:
                    attackAmount += (int)Value;
                    attackModifier += (int)Value;
                    damageAmount += (int)Value;
                    break;
                case SpeciesUpgradeType.AttackModifier:
                    attackModifier += (int)Value;
                    break;
                case SpeciesUpgradeType.DamageAmount:
                    damageAmount += (int)Value;
                    break;
                case SpeciesUpgradeType.BlockAmount:
                    blockAmount += (int)Value;
                    break;
                case SpeciesUpgradeType.MaximumHealth:
                    maximumHealth += (int)Value;
                    break;
                case SpeciesUpgradeType.ReproductionChance:
                    reproductionChance = Math.Max(0f, Math.Min(1f, reproductionChance + Value));
                    break;
                case SpeciesUpgradeType.DigestionEnergyBonus:
                    digestionEnergyBonus += Value;
                    break;
                case SpeciesUpgradeType.SeedDropChance:
                    seedDropChance = Math.Min(1f, seedDropChance + Value);
                    break;
                case SpeciesUpgradeType.CrowdingEnergyReduction:
                    crowdingEnergyReduction = Math.Min(1f, crowdingEnergyReduction + Value);
                    break;
                case SpeciesUpgradeType.CrowdingTolerance:
                    crowdingTolerance += (int)Value;
                    break;
                case SpeciesUpgradeType.FleeMovementSpeedBonus:
                    fleeMovementSpeedBonus += Value;
                    break;
                case SpeciesUpgradeType.VisionRange:
                    visionRange += (int)Value;
                    break;
                case SpeciesUpgradeType.ForageBelowEnergy:
                    forageBelowEnergy += (int)Value;
                    break;
                case SpeciesUpgradeType.TrackingPersistenceSteps:
                    trackingPersistenceSteps += (int)Value;
                    break;
                case SpeciesUpgradeType.PredatorDetectionRangeBonus:
                    predatorDetectionRangeBonus += (int)Value;
                    break;
                case SpeciesUpgradeType.PopulationReinforcement:
                    break;
                case SpeciesUpgradeType.LitterMinimum:
                    litterMinimum += (int)Value;
                    break;
                case SpeciesUpgradeType.LitterMaximum:
                    litterMaximum += (int)Value;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(Type), Type, "Unknown upgrade type.");
            }

            return new SpeciesRules(
                movementSpeed,
                rules.MovementPattern,
                rules.AttackPattern,
                attackAmount,
                rules.BlockPattern,
                blockAmount,
                rules.DietPattern,
                rules.DietTargetId,
                rules.ReproductionPattern,
                rules.ReproductionNeighborCount,
                reproductionChance,
                rules.ReproductionFoodRequired,
                rules.MaxReproductionGroupSize,
                rules.StartingEnergy,
                rules.WiltChance,
                rules.CrowdingMetabolismMultiplier,
                rules.StartingFoodReserve,
                seedDropChance,
                rules.EnergyValue,
                rules.Metabolism,
                awareness: new SpeciesAwarenessRules(visionRange, intelligence, predatorDetectionRangeBonus, rules.Awareness.CamouflageChance),
                role: rules.Role,
                forageBelowEnergy: forageBelowEnergy,
                maximumEnergy: rules.MaximumEnergy,
                litterMinimum: litterMinimum,
                litterMaximum: litterMaximum,
                attackModifier: attackModifier,
                damageAmount: damageAmount,
                digestionEnergyBonus: digestionEnergyBonus,
                crowdingTolerance: crowdingTolerance,
                fleeMovementSpeedBonus: fleeMovementSpeedBonus,
                trackingPersistenceSteps: trackingPersistenceSteps,
                behaviorStateRules: rules.BehaviorStateRules,
                foragesUntilFull: rules.ForagesUntilFull,
                energyLossIntervalTicks: rules.EnergyLossIntervalTicks,
                forageThresholdFraction: rules.ForageThresholdFraction,
                matingEnergyThresholdFraction: rules.MatingEnergyThresholdFraction,
                matingEnergyCostFraction: rules.MatingEnergyCostFraction,
                distributeMatingEnergyToOffspring: rules.DistributeMatingEnergyToOffspring,
                crowdingEnergyReduction: crowdingEnergyReduction,
                gestationTicks: rules.GestationTicks,
                maximumHealth: maximumHealth,
                maximumPopulation: rules.MaximumPopulation,
                starvingEnergyThreshold: rules.StarvingEnergyThreshold,
                starvingMovementSpeedBonus: rules.StarvingMovementSpeedBonus);
        }
    }

    public static class SpeciesUpgradeCatalog
    {
        static readonly string[] FieldDataRabbitSkillIds =
        {
            ToughHideId, EfficientDigestionId, SeedDispersalId, FasterGestationId, OpenGroundSprintId,
            CrowdingToleranceId, ReproductiveDriveId, KeenSensesId, LongVisionId, FasterMovementId,
            ThreatExposureId, QuickEscapeId, LargerMaximumLitterId, LargerMinimumLitterId,
        };

        public const string BurrowingId = "burrowing";
        public const string SharedBurrowsId = "shared-burrows";
        public const string ExpandedBurrowsId = "expanded-burrows";
        public const int ExpandedBurrowsMaxLevel = 5;
        static readonly string[] BurrowMutationIds = { BurrowingId, SharedBurrowsId, ExpandedBurrowsId };

        internal static bool IsRabbitBurrowMutation(SpeciesId species, string id) =>
            species.Value == "rabbit" && Array.IndexOf(BurrowMutationIds, id) >= 0;

        public static int GetFieldDataRewardMaxLevel(SpeciesId species, string upgradeId)
        {
            if (species.Value == "rabbit" && upgradeId == ExpandedBurrowsId) return ExpandedBurrowsMaxLevel;
            return species.Value == "rabbit" && Array.IndexOf(FieldDataRabbitSkillIds, upgradeId) >= 0
                ? GetMaxLevel(upgradeId) : 1;
        }

        public static bool PreservesLitterBounds(SpeciesRules rules, SpeciesUpgradeSnapshot upgrade)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (upgrade == null) return false;
            var minimum = rules.LitterMinimum;
            var maximum = rules.LitterMaximum;
            foreach (var modifier in upgrade.Modifiers)
            {
                if (modifier.AttributeId == SpeciesAttributeIds.LitterMinimum)
                    minimum += (int)modifier.SignedValue;
                else if (modifier.AttributeId == SpeciesAttributeIds.LitterMaximum)
                    maximum += (int)modifier.SignedValue;
            }
            return minimum >= 1 && maximum >= minimum;
        }

        public static SpeciesUpgradeSnapshot[] ResolveFieldDataOrdinaryRewardPool(
            SpeciesId species, IEnumerable<SpeciesUpgradeSnapshot> authored, Func<string, bool> burrowResearch = null)
        {
            var pool = new List<SpeciesUpgradeSnapshot>();
            if (species.Value == "rabbit")
            {
                foreach (var id in FieldDataRabbitSkillIds)
                {
                    SpeciesUpgradeSnapshot selected = null;
                    foreach (var upgrade in authored ?? Array.Empty<SpeciesUpgradeSnapshot>())
                        if (upgrade != null && upgrade.TargetSpecies == species && upgrade.Id == id)
                        {
                            selected = upgrade;
                            break;
                        }
                    pool.Add(selected ?? Create(id).CreateSnapshot(species));
                }
                foreach (var id in BurrowMutationIds)
                {
                    SpeciesUpgradeSnapshot selected = null;
                    foreach (var upgrade in authored ?? Array.Empty<SpeciesUpgradeSnapshot>())
                        if (upgrade != null && upgrade.TargetSpecies == species && upgrade.Id == id)
                        {
                            selected = upgrade;
                            break;
                        }
                    if (selected != null || burrowResearch?.Invoke(id) == true)
                        pool.Add(selected ?? CreateBurrowMutation(id, species));
                }
                return pool.ToArray();
            }
            foreach (var upgrade in authored ?? Array.Empty<SpeciesUpgradeSnapshot>())
                if (upgrade != null && upgrade.TargetSpecies == species) pool.Add(upgrade);
            if (pool.Count == 0)
                foreach (var id in new[] { FasterMovementId, StrongerAttackId, StrongerBlockId })
                    pool.Add(Create(id).CreateSnapshot(species));
            return pool.ToArray();
        }

        static SpeciesUpgradeSnapshot CreateBurrowMutation(string id, SpeciesId species)
        {
            var name = id == BurrowingId ? "Burrowing" : id == SharedBurrowsId ? "Shared Burrows" : "Expanded Burrows";
            var description = id == BurrowingId
                ? "Rabbits can dig burrows and hide with their descendants. Each burrow holds three Rabbits and lasts 200 steps."
                : id == SharedBurrowsId ? "Unrelated Rabbits can shelter in burrows with room."
                : "Adds one place to every burrow for this journey, up to eight places.";
            return new SpeciesUpgradeSnapshot(id, name, description, species, 0, Array.Empty<SpeciesUpgradeModifier>());
        }

        public const string FasterMovementId = "faster-movement";
        public const string FasterGestationId = GenomeContract.FastGestationNodeId;
        public const int FasterGestationMaxLevel = 3;
        public const int FasterGestationReductionPercentPerLevel = 15;
        public const string OpenGroundSprintId = "open-ground-sprint";
        public const int OpenGroundSprintMaxLevel = 1;
        public const float OpenGroundSprintMovementSpeedBonus = 0.5f;
        public const int FasterMovementMaxLevel = 10;
        public const string QuickEscapeId = "quick-escape";
        public const int QuickEscapeMaxLevel = 5;
        public const float QuickEscapeFleeSpeedPerLevel = 0.5f;
        public const string StrongerAttackId = "stronger-attack";
        public const string StrongerAttackModifierId = "stronger-attack-modifier";
        public const string StrongerDamageId = "stronger-damage";
        public const string StrongerBlockId = "stronger-block";
        public const string StrongerBlockTwoId = "stronger-block-2";
        public const string ToughHideId = "tough-hide";
        public const int ToughHideMaxLevel = 10;
        public const string EfficientDigestionId = "efficient-digestion";
        public const int EfficientDigestionMaxLevel = 10;
        public const float EfficientDigestionBonusPerLevel = 0.1f;
        public const string SeedDispersalId = "seed-dispersal";
        public const int SeedDispersalMaxLevel = 10;
        public const float SeedDispersalChancePerLevel = 0.01f;
        public const string CrowdingToleranceId = "crowding-tolerance";
        public const int CrowdingToleranceMaxLevel = 10;
        public const float CrowdingToleranceBonusPerLevel = 0.1f;
        public const string ReproductiveDriveId = "reproductive-drive";
        public const int ReproductiveDriveMaxLevel = 5;
        public const float ReproductiveDriveChancePerLevel = 0.1f;
        public const string KeenSensesId = "keen-senses";
        public const int KeenSensesMaxLevel = 10;
        public const int KeenSensesPredatorDetectionTilesPerLevel = 1;
        public const string LongVisionId = "long-vision";
        // Preserve the old test catalog's two-tile vision effect as a provisional Mutation value.
        public const int LongVisionTiles = 2;
        public const string RelentlessPursuitId = "relentless-pursuit";
        public const int RelentlessPursuitMaxLevel = 10;
        public const float RelentlessPursuitMovementSpeedPerLevel = 0.15f;
        public const string PiercingBiteId = "piercing-bite";
        public const int PiercingBiteMaxLevel = 10;
        public const float PiercingBiteAttackModifierPerLevel = 1f;
        public const string HuntUrgencyId = "hunt-urgency";
        public const int HuntUrgencyMaxLevel = 10;
        public const float HuntUrgencyForageBelowEnergyPerLevel = 1f;
        public const string BroodDriveId = "brood-drive";
        public const int BroodDriveMaxLevel = 10;
        public const float BroodDriveChancePerLevel = 0.01f;
        public const string PopulationReinforcementId = "population-reinforcement";
        public const int PopulationReinforcementCount = 1;
        public const int PopulationReinforcementMaxLevel = int.MaxValue;
        public const string LargerMinimumLitterId = "larger-minimum-litter";
        public const int LargerMinimumLitterMaxLevel = 3;
        public const string LargerMaximumLitterId = "larger-maximum-litter";
        public const int LargerMaximumLitterMaxLevel = 3;
        public const int LitterSizeIncreasePerLevel = 1;

        internal static int GetGestationTicksAfterReduction(int baselineTicks, int mutationLevel)
        {
            if (baselineTicks <= 0) return baselineTicks;
            var reductionPercent = Math.Min(100, FasterGestationReductionPercentPerLevel * mutationLevel);
            return (int)Math.Max(1L, ((long)baselineTicks * (100 - reductionPercent) + 50) / 100);
        }

        public static int GetMaxLevel(string upgradeId)
        {
            return upgradeId == FasterMovementId ? FasterMovementMaxLevel
                : upgradeId == CamouflageId ? 1
                : upgradeId == OpenGroundSprintId ? OpenGroundSprintMaxLevel
                : upgradeId == FasterGestationId ? FasterGestationMaxLevel
                : upgradeId == QuickEscapeId ? QuickEscapeMaxLevel
                : upgradeId == ToughHideId ? ToughHideMaxLevel
                : upgradeId == EfficientDigestionId ? EfficientDigestionMaxLevel
                : upgradeId == SeedDispersalId ? SeedDispersalMaxLevel
                : upgradeId == CrowdingToleranceId ? CrowdingToleranceMaxLevel
                : upgradeId == ReproductiveDriveId ? ReproductiveDriveMaxLevel
                : upgradeId == KeenSensesId ? KeenSensesMaxLevel
                : upgradeId == LongVisionId ? 1
                : upgradeId == RelentlessPursuitId ? RelentlessPursuitMaxLevel
                : upgradeId == PiercingBiteId ? PiercingBiteMaxLevel
                : upgradeId == HuntUrgencyId ? HuntUrgencyMaxLevel
                : upgradeId == BroodDriveId ? BroodDriveMaxLevel
                : upgradeId == LargerMinimumLitterId ? LargerMinimumLitterMaxLevel
                : upgradeId == LargerMaximumLitterId ? LargerMaximumLitterMaxLevel
                : upgradeId == PopulationReinforcementId ? PopulationReinforcementMaxLevel
                : IsThreatExposureId(upgradeId) ? ThreatExposureMaxLevel : int.MaxValue;
        }

        public static bool IsRepeatableRunUpgradeId(string upgradeId)
        {
            return string.Equals(upgradeId, PopulationReinforcementId, StringComparison.Ordinal);
        }
        public const string ThreatExposureId = "threat-exposure";
        public const string CamouflageId = "camouflage";
        public const float CamouflageChance = 0.75f;
        public const string LegacyThreatResponseId = "threat-response";
        [Obsolete("Use ThreatExposureId.")]
        public const string ThreatResponseId = LegacyThreatResponseId;
        // Historical API value only; current Threat Avoidance does not apply it.
        public const float ThreatExposureFleeSpeedBonus = 0.75f;
        public const float ThreatExposureAvoidanceChanceBonus = 0.08f;
        public const int ThreatExposureMaxLevel = 10;
        [Obsolete("Use ThreatExposureFleeSpeedBonus.")]
        public const float ThreatResponseFleeSpeedBonus = ThreatExposureFleeSpeedBonus;
        [Obsolete("Use ThreatExposureAvoidanceChanceBonus.")]
        public const float ThreatResponseAvoidanceChanceBonus = ThreatExposureAvoidanceChanceBonus;
        [Obsolete("Use ThreatExposureMaxLevel.")]
        public const int ThreatResponseMaxLevel = ThreatExposureMaxLevel;

        static readonly string[] PhaseHerbivoreUpgradeIds =
        {
            ToughHideId,
            EfficientDigestionId,
            CrowdingToleranceId,
            ReproductiveDriveId,
            ThreatExposureId,
            QuickEscapeId,
            FasterMovementId,
            OpenGroundSprintId,
            FasterGestationId,
            SeedDispersalId,
            KeenSensesId,
            LongVisionId,
        };

        static readonly string[][] PhaseHerbivorePathStarterIds =
        {
            new[] { FasterMovementId, ThreatExposureId },
            new[] { ToughHideId, CrowdingToleranceId },
            new[] { EfficientDigestionId, SeedDispersalId },
        };

        static readonly string[][] IntroductoryRabbitPathStarterIds =
        {
            new[] { ThreatExposureId },
            new[] { ToughHideId },
            new[] { ReproductiveDriveId },
        };

        static readonly string[] ExperimentalHerbivoreUpgradeIds =
        {
            ToughHideId,
            EfficientDigestionId,
            CrowdingToleranceId,
            ReproductiveDriveId,
            ThreatExposureId,
            LargerMinimumLitterId,
            LargerMaximumLitterId,
            QuickEscapeId,
            FasterMovementId,
            SeedDispersalId,
        };

        static readonly string[] ExperimentalPredatorUpgradeIds =
        {
            RelentlessPursuitId,
            PiercingBiteId,
            HuntUrgencyId,
            BroodDriveId,
        };

        public static bool IsExperimentalHerbivoreMutationId(string upgradeId)
        {
            return upgradeId == CamouflageId || Array.IndexOf(PhaseHerbivoreUpgradeIds, upgradeId) >= 0;
        }

        public static bool IsExperimentalPredatorMutationId(string upgradeId) =>
            Array.IndexOf(ExperimentalPredatorUpgradeIds, upgradeId) >= 0;

        public static SpeciesUpgrade[] CreateExperimentalHerbivoreMutationOffer(
            string continuingUpgradeId,
            int rotation,
            int seed,
            Func<SpeciesUpgrade, bool> canOffer = null,
            bool introductoryRabbitMutations = false)
        {
            if (rotation < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(rotation), rotation, "Offer rotation cannot be negative.");
            }

            var primaryIndex = Array.IndexOf(PhaseHerbivoreUpgradeIds, continuingUpgradeId);
            var seededValue = seed & int.MaxValue;
            var hasContinuingUpgrade = primaryIndex >= 0;
            if (!hasContinuingUpgrade)
            {
                primaryIndex = seededValue % PhaseHerbivoreUpgradeIds.Length;
            }

            var alternativeRotation = hasContinuingUpgrade
                ? rotation % (PhaseHerbivoreUpgradeIds.Length - 1)
                : (seededValue / PhaseHerbivoreUpgradeIds.Length)
                    % (PhaseHerbivoreUpgradeIds.Length - 1);
            if (!hasContinuingUpgrade && rotation == 0)
            {
                return CreatePhasePathStarterOffer(seededValue, canOffer,
                    introductoryRabbitMutations ? IntroductoryRabbitPathStarterIds : PhaseHerbivorePathStarterIds);
            }

            var offer = new List<SpeciesUpgrade>(3);
            var partnerId = continuingUpgradeId == FasterMovementId ? ThreatExposureId
                : continuingUpgradeId == ThreatExposureId ? FasterMovementId
                : continuingUpgradeId == ToughHideId ? CrowdingToleranceId
                : continuingUpgradeId == CrowdingToleranceId ? ToughHideId
                : continuingUpgradeId == EfficientDigestionId ? SeedDispersalId
                : continuingUpgradeId == SeedDispersalId ? EfficientDigestionId : null;
            for (var index = 0; index < PhaseHerbivoreUpgradeIds.Length && offer.Count < 3; index++)
            {
                var offset = index == 0
                    ? 0
                    : 1 + ((alternativeRotation + index - 1) % (PhaseHerbivoreUpgradeIds.Length - 1));
                var upgrade = Create(PhaseHerbivoreUpgradeIds[
                    (primaryIndex + offset) % PhaseHerbivoreUpgradeIds.Length]);
                if (!offer.Exists(existing => existing.Id == upgrade.Id)
                    && (canOffer == null || canOffer(upgrade)))
                {
                    offer.Add(upgrade);
                }
                if (index == 0 && partnerId != null)
                {
                    var partner = Create(partnerId);
                    if (canOffer == null || canOffer(partner)) offer.Add(partner);
                }
            }

            return offer.ToArray();
        }

        static SpeciesUpgrade[] CreatePhasePathStarterOffer(
            int seededValue,
            Func<SpeciesUpgrade, bool> canOffer,
            string[][] paths)
        {
            var offer = new List<SpeciesUpgrade>(3);
            var firstPath = seededValue % paths.Length;
            for (var pathOffset = 0; pathOffset < paths.Length; pathOffset++)
            {
                var pathIndex = (firstPath + pathOffset) % paths.Length;
                var path = paths[pathIndex];
                var preferred = (seededValue >> (pathIndex + 1)) & 1;
                for (var alternative = 0; alternative < path.Length; alternative++)
                {
                    var upgrade = Create(path[(preferred + alternative) % path.Length]);
                    if (canOffer != null && !canOffer(upgrade))
                    {
                        continue;
                    }

                    offer.Add(upgrade);
                    break;
                }
            }

            // If every path has an eligible starter, the three choices are one per path.
            // Capped paths fall back to other eligible skills so the choice list remains useful.
            if (offer.Count < 3)
            {
                foreach (var id in PhaseHerbivoreUpgradeIds)
                {
                    if (offer.Count == 3)
                    {
                        break;
                    }

                    var alreadyOffered = offer.Exists(existing => existing.Id == id);
                    if (!alreadyOffered && (canOffer == null || canOffer(Create(id))))
                    {
                        offer.Add(Create(id));
                    }
                }
            }

            return offer.ToArray();
        }

        public static SpeciesUpgrade Create(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Upgrade id cannot be empty.", nameof(id));
            }

            switch (id)
            {
                case FasterMovementId:
                    return new SpeciesUpgrade(FasterMovementId, 5, SpeciesUpgradeType.MovementSpeed, 0.5f);
                case QuickEscapeId:
                    return new SpeciesUpgrade(
                        QuickEscapeId,
                        QuickEscapeMaxLevel,
                        SpeciesUpgradeType.FleeMovementSpeedBonus,
                        QuickEscapeFleeSpeedPerLevel);
                case OpenGroundSprintId:
                    return new SpeciesUpgrade(OpenGroundSprintId, 5, SpeciesUpgradeType.MovementSpeed,
                        OpenGroundSprintMovementSpeedBonus);
                case FasterGestationId:
                    return new SpeciesUpgrade(FasterGestationId, 5,
                        SpeciesUpgradeType.GestationReductionPercent, FasterGestationReductionPercentPerLevel);
                case StrongerAttackId:
                    return new SpeciesUpgrade(StrongerAttackId, 5, SpeciesUpgradeType.AttackAmount, 1f);
                case StrongerAttackModifierId:
                    return new SpeciesUpgrade(StrongerAttackModifierId, 5, SpeciesUpgradeType.AttackModifier, 1f);
                case StrongerDamageId:
                    return new SpeciesUpgrade(StrongerDamageId, 5, SpeciesUpgradeType.DamageAmount, 1f);
                case StrongerBlockId:
                    return new SpeciesUpgrade(StrongerBlockId, 5, SpeciesUpgradeType.BlockAmount, 1f);
                case StrongerBlockTwoId:
                    return new SpeciesUpgrade(StrongerBlockTwoId, 5, SpeciesUpgradeType.BlockAmount, 2f);
                case ToughHideId:
                    return new SpeciesUpgrade(ToughHideId, 5, SpeciesUpgradeType.MaximumHealth, 2f);
                case EfficientDigestionId:
                    return new SpeciesUpgrade(
                        EfficientDigestionId,
                        5,
                        SpeciesUpgradeType.DigestionEnergyBonus,
                        EfficientDigestionBonusPerLevel);
                case SeedDispersalId:
                    return new SpeciesUpgrade(SeedDispersalId, 5, SpeciesUpgradeType.SeedDropChance, SeedDispersalChancePerLevel);
                case CrowdingToleranceId:
                    return new SpeciesUpgrade(
                        CrowdingToleranceId,
                        5,
                        SpeciesUpgradeType.CrowdingEnergyReduction,
                        CrowdingToleranceBonusPerLevel);
                case ReproductiveDriveId:
                    return new SpeciesUpgrade(
                        ReproductiveDriveId,
                        5,
                        SpeciesUpgradeType.ReproductionChance,
                        ReproductiveDriveChancePerLevel);
                case KeenSensesId:
                    return new SpeciesUpgrade(
                        KeenSensesId,
                        5,
                        SpeciesUpgradeType.PredatorDetectionRangeBonus,
                        KeenSensesPredatorDetectionTilesPerLevel);
                case LongVisionId:
                    return new SpeciesUpgrade(LongVisionId, 5, SpeciesUpgradeType.VisionRange, LongVisionTiles);
                case RelentlessPursuitId:
                    return new SpeciesUpgrade(
                        RelentlessPursuitId,
                        5,
                        SpeciesUpgradeType.MovementSpeed,
                        RelentlessPursuitMovementSpeedPerLevel);
                case PiercingBiteId:
                    return new SpeciesUpgrade(
                        PiercingBiteId,
                        5,
                        SpeciesUpgradeType.AttackModifier,
                        PiercingBiteAttackModifierPerLevel);
                case HuntUrgencyId:
                    return new SpeciesUpgrade(
                        HuntUrgencyId,
                        5,
                        SpeciesUpgradeType.ForageBelowEnergy,
                        HuntUrgencyForageBelowEnergyPerLevel);
                case BroodDriveId:
                    return new SpeciesUpgrade(
                        BroodDriveId,
                        5,
                        SpeciesUpgradeType.ReproductionChance,
                        BroodDriveChancePerLevel);
                case PopulationReinforcementId:
                    return new SpeciesUpgrade(
                        PopulationReinforcementId,
                        5,
                        SpeciesUpgradeType.PopulationReinforcement,
                        PopulationReinforcementCount);
                case LargerMinimumLitterId:
                    return new SpeciesUpgrade(
                        LargerMinimumLitterId,
                        5,
                        SpeciesUpgradeType.LitterMinimum,
                        LitterSizeIncreasePerLevel);
                case LargerMaximumLitterId:
                    return new SpeciesUpgrade(
                        LargerMaximumLitterId,
                        5,
                        SpeciesUpgradeType.LitterMaximum,
                        LitterSizeIncreasePerLevel);
                case ThreatExposureId:
                case LegacyThreatResponseId:
                    return new SpeciesUpgrade(
                        ThreatExposureId,
                        5,
                        SpeciesUpgradeType.PreContactAvoidanceChance,
                        ThreatExposureAvoidanceChanceBonus);
                case CamouflageId:
                    return new SpeciesUpgrade(CamouflageId, 5, SpeciesUpgradeType.CamouflageChance, CamouflageChance);
                default:
                    const string blockSweepPrefix = "stronger-block-";
                    if (id.StartsWith(blockSweepPrefix, StringComparison.Ordinal)
                        && int.TryParse(id.Substring(blockSweepPrefix.Length), out var blockBonus)
                        && blockBonus >= 3
                        && blockBonus <= 10)
                    {
                        return new SpeciesUpgrade(id, 5, SpeciesUpgradeType.BlockAmount, blockBonus);
                    }

                    throw new ArgumentException($"Unknown upgrade id '{id}'.", nameof(id));
            }
        }

        public static bool IsThreatExposureId(string id)
        {
            return string.Equals(id, ThreatExposureId, StringComparison.Ordinal)
                || string.Equals(id, LegacyThreatResponseId, StringComparison.Ordinal);
        }

        public static bool IsThreatExposureFleeLevel(int level)
        {
            if (level < 1 || level > ThreatExposureMaxLevel)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(level),
                    level,
                    $"Threat Exposure level must be between 1 and {ThreatExposureMaxLevel}.");
            }

            return false;
        }

        public static float GetThreatExposureAvoidanceChance(int level)
        {
            if (level < 0 || level > ThreatExposureMaxLevel)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(level),
                    level,
                    $"Threat Exposure level must be between 0 and {ThreatExposureMaxLevel}.");
            }

            return level * ThreatExposureAvoidanceChanceBonus;
        }

        [Obsolete("Use IsThreatExposureFleeLevel.")]
        public static bool IsThreatResponseFleeLevel(int level)
        {
            return IsThreatExposureFleeLevel(level);
        }

        [Obsolete("Use GetThreatExposureAvoidanceChance.")]
        public static float GetThreatResponseAvoidanceChance(int level)
        {
            return GetThreatExposureAvoidanceChance(level);
        }

        public static string GetDisplayName(string id)
        {
            switch (id)
            {
                case FasterMovementId:
                    return "GENERAL MOVEMENT";
                case QuickEscapeId:
                    return "QUICK ESCAPE";
                case CamouflageId:
                    return "CAMOUFLAGE";
                case OpenGroundSprintId:
                    return "OPEN-GROUND SPRINT";
                case FasterGestationId:
                    return "FASTER GESTATION";
                case StrongerAttackId:
                    return "ATTACK";
                case StrongerBlockId:
                    return "BLOCK";
                case ToughHideId:
                    return "TOUGH HIDE";
                case EfficientDigestionId:
                    return "EFFICIENT DIGESTION";
                case SeedDispersalId:
                    return "SEED DISPERSAL";
                case CrowdingToleranceId:
                    return "CROWDING TOLERANCE";
                case ReproductiveDriveId:
                    return "REPRODUCTIVE DRIVE";
                case KeenSensesId:
                    return "KEEN SENSES";
                case LongVisionId:
                    return "LONG VISION";
                case RelentlessPursuitId:
                    return "RELENTLESS PURSUIT";
                case PiercingBiteId:
                    return "PIERCING BITE";
                case HuntUrgencyId:
                    return "HUNT URGENCY";
                case BroodDriveId:
                    return "BROOD DRIVE";
                case PopulationReinforcementId:
                    return "REINFORCEMENTS";
                case LargerMinimumLitterId:
                    return "INCREASED MINIMUM LITTER";
                case LargerMaximumLitterId:
                    return "LARGER LITTERS";
                case ThreatExposureId:
                case LegacyThreatResponseId:
                    return "ESCAPE INSTINCT";
                default:
                    return id?.ToUpperInvariant() ?? string.Empty;
            }
        }

        public static SpeciesUpgrade[] CreateExperimentalHerbivoreOffer(
            string continuingUpgradeId,
            int rotation,
            int seed,
            Func<SpeciesUpgrade, bool> canOffer = null)
        {
            if (IsThreatExposureId(continuingUpgradeId))
            {
                continuingUpgradeId = ThreatExposureId;
            }

            return CreateExperimentalOffer(
                continuingUpgradeId,
                rotation,
                seed,
                ExperimentalHerbivoreUpgradeIds,
                canOffer);
        }

        public static bool TryGetCoupledResponse(
            SpeciesId selectedSpecies,
            string selectedUpgradeId,
            out SpeciesId responderSpecies,
            out string responderUpgradeId)
        {
            responderSpecies = default;
            responderUpgradeId = string.Empty;
            var isRabbit = selectedSpecies == SpeciesIds.Herbivore
                || string.Equals(selectedSpecies.Value, "rabbit", StringComparison.Ordinal);
            var isFox = selectedSpecies == SpeciesIds.Carnivore
                || string.Equals(selectedSpecies.Value, "fox", StringComparison.Ordinal);
            if (isRabbit)
            {
                responderSpecies = string.Equals(selectedSpecies.Value, "rabbit", StringComparison.Ordinal)
                    ? new SpeciesId("fox")
                    : SpeciesIds.Carnivore;
                switch (selectedUpgradeId)
                {
                    case ToughHideId:
                        responderUpgradeId = PiercingBiteId;
                        break;
                    case ThreatExposureId:
                    case LegacyThreatResponseId:
                        responderUpgradeId = RelentlessPursuitId;
                        break;
                    case EfficientDigestionId:
                        responderUpgradeId = HuntUrgencyId;
                        break;
                    case ReproductiveDriveId:
                    case CrowdingToleranceId:
                        responderUpgradeId = BroodDriveId;
                        break;
                }
            }
            else if (isFox)
            {
                responderSpecies = string.Equals(selectedSpecies.Value, "fox", StringComparison.Ordinal)
                    ? new SpeciesId("rabbit")
                    : SpeciesIds.Herbivore;
                switch (selectedUpgradeId)
                {
                    case PiercingBiteId:
                        responderUpgradeId = ToughHideId;
                        break;
                    case RelentlessPursuitId:
                        responderUpgradeId = ThreatExposureId;
                        break;
                    case HuntUrgencyId:
                        responderUpgradeId = EfficientDigestionId;
                        break;
                    case BroodDriveId:
                        responderUpgradeId = ReproductiveDriveId;
                        break;
                }
            }

            return !string.IsNullOrEmpty(responderUpgradeId);
        }

        public static SpeciesUpgrade[] CreateExperimentalPredatorOffer(
            string continuingUpgradeId,
            int rotation,
            int seed,
            Func<SpeciesUpgrade, bool> canOffer = null)
        {
            return CreateExperimentalOffer(
                continuingUpgradeId,
                rotation,
                seed,
                ExperimentalPredatorUpgradeIds,
                canOffer);
        }

        static SpeciesUpgrade[] CreateExperimentalOffer(
            string continuingUpgradeId,
            int rotation,
            int seed,
            string[] upgradeIds,
            Func<SpeciesUpgrade, bool> canOffer)
        {
            if (rotation < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(rotation), rotation, "Offer rotation cannot be negative.");
            }

            var primaryIndex = Array.IndexOf(upgradeIds, continuingUpgradeId);
            var seededValue = seed & int.MaxValue;
            var hasContinuingUpgrade = primaryIndex >= 0;
            if (!hasContinuingUpgrade)
            {
                primaryIndex = seededValue % upgradeIds.Length;
            }

            var alternativeRotation = hasContinuingUpgrade
                ? rotation % (upgradeIds.Length - 1)
                : (seededValue / upgradeIds.Length) % (upgradeIds.Length - 1);
            var offer = new List<SpeciesUpgrade>(3);
            for (var index = 0; index < upgradeIds.Length && offer.Count < 2; index++)
            {
                var offset = index == 0
                    ? 0
                    : 1 + ((alternativeRotation + index - 1) % (upgradeIds.Length - 1));
                var upgrade = Create(upgradeIds[(primaryIndex + offset) % upgradeIds.Length]);
                if (canOffer == null || canOffer(upgrade))
                {
                    offer.Add(upgrade);
                }
            }

            offer.Add(Create(PopulationReinforcementId));
            return offer.ToArray();
        }
    }
}
