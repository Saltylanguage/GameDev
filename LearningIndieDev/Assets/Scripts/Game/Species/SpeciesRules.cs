using System;
using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    [Serializable]
    public struct SpeciesBehaviorStateRule
    {
        [SerializeField] SpeciesBehaviorState state;
        [SerializeField, Min(0)]
        [Tooltip("Minimum number of simulation ticks spent in this state. Urgent threat responses can still interrupt it.")]
        int minimumDurationTicks;
        [SerializeField]
        [Tooltip("Keep the animal in place while this state is active.")]
        bool stopsMovement;

        public SpeciesBehaviorStateRule(
            SpeciesBehaviorState state,
            int minimumDurationTicks,
            bool stopsMovement)
        {
            if (minimumDurationTicks < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minimumDurationTicks),
                    minimumDurationTicks,
                    "Behavior state duration cannot be negative.");
            }

            this.state = state;
            this.minimumDurationTicks = minimumDurationTicks;
            this.stopsMovement = stopsMovement;
        }

        public SpeciesBehaviorState State => state;
        public int MinimumDurationTicks => minimumDurationTicks;
        public bool StopsMovement => stopsMovement;
    }

    public sealed class SpeciesRules
    {
        static readonly SpeciesBehaviorStateRule[] DefaultBehaviorStateRules =
        {
            new SpeciesBehaviorStateRule(SpeciesBehaviorState.Sleeping, 8, stopsMovement: true),
            new SpeciesBehaviorStateRule(SpeciesBehaviorState.Attacking, 0, stopsMovement: true),
            new SpeciesBehaviorStateRule(SpeciesBehaviorState.Mating, 3, stopsMovement: true),
        };

        readonly Dictionary<SpeciesBehaviorState, SpeciesBehaviorStateRule> behaviorStateRulesByState;
        readonly IReadOnlyList<SpeciesBehaviorStateRule> behaviorStateRules;

        public SpeciesRules(
            float movementSpeed,
            GridPattern movementPattern,
            GridPattern attackPattern,
            int attackAmount,
            GridPattern blockPattern,
            int blockAmount,
            GridPattern dietPattern,
            SpeciesId? dietTarget,
            GridPattern reproductionPattern,
            int reproductionNeighborCount,
            float reproductionChance = 0.5f,
            int reproductionFoodRequired = 0,
            int maxReproductionGroupSize = 0,
            int startingEnergy = 0,
            float wiltChance = 0f,
            int crowdingMetabolismMultiplier = 2,
            float startingFoodReserve = 0f,
            float seedDropChance = 0f,
            int energyValue = 0,
            int metabolism = 1,
            SpeciesAwarenessRules awareness = null,
            SpeciesRole role = SpeciesRole.Herbivore,
            int forageBelowEnergy = 0,
            int maximumEnergy = 0,
            int litterMinimum = 1,
            int litterMaximum = 1,
            int? attackModifier = null,
            int? damageAmount = null,
            float digestionEnergyBonus = 0f,
            int crowdingTolerance = 0,
            float fleeMovementSpeedBonus = 0f,
            int trackingPersistenceSteps = 0,
            IReadOnlyList<SpeciesBehaviorStateRule> behaviorStateRules = null,
            bool foragesUntilFull = false,
            int energyLossIntervalTicks = 1,
            float forageThresholdFraction = 0f,
            float matingEnergyThresholdFraction = 0f,
            float matingEnergyCostFraction = 0f,
            bool distributeMatingEnergyToOffspring = false,
            float crowdingEnergyReduction = 0f,
            int gestationTicks = 0,
            int maximumHealth = 1,
            int maximumPopulation = 0,
            int starvingEnergyThreshold = 0,
            float starvingMovementSpeedBonus = 0f)
        {
            if (movementSpeed < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(movementSpeed), movementSpeed, "Movement speed cannot be negative.");
            }

            if (attackAmount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(attackAmount), attackAmount, "Attack amount cannot be negative.");
            }

            if (attackModifier.HasValue && attackModifier.Value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(attackModifier), attackModifier, "Attack modifier cannot be negative.");
            }

            if (damageAmount.HasValue && damageAmount.Value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(damageAmount), damageAmount, "Damage amount cannot be negative.");
            }

            if (maximumHealth < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumHealth), maximumHealth, "Maximum health must be at least one.");
            }

            if (maximumPopulation < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumPopulation), maximumPopulation, "Maximum population cannot be negative.");
            }

            if (digestionEnergyBonus < 0f || float.IsNaN(digestionEnergyBonus) || float.IsInfinity(digestionEnergyBonus))
            {
                throw new ArgumentOutOfRangeException(nameof(digestionEnergyBonus), digestionEnergyBonus, "Digestion energy bonus cannot be negative.");
            }

            if (crowdingTolerance < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(crowdingTolerance), crowdingTolerance, "Crowding tolerance cannot be negative.");
            }

            if (fleeMovementSpeedBonus < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(fleeMovementSpeedBonus), fleeMovementSpeedBonus, "Flee movement speed bonus cannot be negative.");
            }

            if (trackingPersistenceSteps < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(trackingPersistenceSteps),
                    trackingPersistenceSteps,
                    "Tracking persistence steps cannot be negative.");
            }

            if (energyLossIntervalTicks < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(energyLossIntervalTicks),
                    energyLossIntervalTicks,
                    "Energy loss interval must be at least one tick.");
            }

            ValidateEnergyFraction(crowdingEnergyReduction, nameof(crowdingEnergyReduction));
            ValidateEnergyFraction(forageThresholdFraction, nameof(forageThresholdFraction));
            ValidateEnergyFraction(matingEnergyThresholdFraction, nameof(matingEnergyThresholdFraction));
            ValidateEnergyFraction(matingEnergyCostFraction, nameof(matingEnergyCostFraction));

            behaviorStateRulesByState = new Dictionary<SpeciesBehaviorState, SpeciesBehaviorStateRule>();
            foreach (var rule in DefaultBehaviorStateRules)
            {
                behaviorStateRulesByState.Add(rule.State, rule);
            }

            if (behaviorStateRules != null)
            {
                var overriddenStates = new HashSet<SpeciesBehaviorState>();
                for (var index = 0; index < behaviorStateRules.Count; index++)
                {
                    var rule = behaviorStateRules[index];
                    if (!Enum.IsDefined(typeof(SpeciesBehaviorState), rule.State)
                        || rule.MinimumDurationTicks < 0
                        || !overriddenStates.Add(rule.State))
                    {
                        throw new ArgumentException(
                            "Behavior state rules must use unique states and non-negative durations.",
                            nameof(behaviorStateRules));
                    }

                    behaviorStateRulesByState[rule.State] = rule;
                }
            }

            var orderedBehaviorStateRules = new List<SpeciesBehaviorStateRule>(behaviorStateRulesByState.Values);
            orderedBehaviorStateRules.Sort((left, right) => left.State.CompareTo(right.State));
            this.behaviorStateRules = orderedBehaviorStateRules.AsReadOnly();

            if (blockAmount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(blockAmount), blockAmount, "Block amount cannot be negative.");
            }

            if (reproductionNeighborCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(reproductionNeighborCount), reproductionNeighborCount, "Reproduction neighbor count cannot be negative.");
            }

            if (reproductionChance < 0f || reproductionChance > 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(reproductionChance), reproductionChance, "Reproduction chance must be between zero and one.");
            }

            if (reproductionFoodRequired < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(reproductionFoodRequired), reproductionFoodRequired, "Reproduction food requirement cannot be negative.");
            }

            if (maxReproductionGroupSize < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxReproductionGroupSize), maxReproductionGroupSize, "Maximum reproduction group size cannot be negative.");
            }

            if (startingEnergy < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(startingEnergy), startingEnergy, "Starting energy cannot be negative.");
            }

            if (forageBelowEnergy < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(forageBelowEnergy), forageBelowEnergy, "Forage energy threshold cannot be negative.");
            }

            if (starvingEnergyThreshold < 0)
                throw new ArgumentOutOfRangeException(nameof(starvingEnergyThreshold));
            if (float.IsNaN(starvingMovementSpeedBonus) || float.IsInfinity(starvingMovementSpeedBonus))
                throw new ArgumentOutOfRangeException(nameof(starvingMovementSpeedBonus));

            if (maximumEnergy < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumEnergy), maximumEnergy, "Maximum energy cannot be negative.");
            }

            if (litterMinimum < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(litterMinimum), litterMinimum, "Minimum litter size must be at least one.");
            }

            if (litterMaximum < litterMinimum)
            {
                throw new ArgumentOutOfRangeException(nameof(litterMaximum), litterMaximum, "Maximum litter size cannot be less than the minimum.");
            }

            if (gestationTicks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(gestationTicks), gestationTicks, "Gestation ticks cannot be negative.");
            }

            if (distributeMatingEnergyToOffspring
                && (maximumEnergy <= 0 || matingEnergyCostFraction <= 0f))
            {
                throw new ArgumentException(
                    "Distributing mating energy to offspring requires maximum energy and a fractional mating cost.",
                    nameof(distributeMatingEnergyToOffspring));
            }

            if (wiltChance < 0f || wiltChance > 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(wiltChance), wiltChance, "Wilt chance must be between zero and one.");
            }

            if (crowdingMetabolismMultiplier < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(crowdingMetabolismMultiplier),
                    crowdingMetabolismMultiplier,
                    "Crowding metabolism multiplier must be at least one.");
            }

            if (float.IsNaN(startingFoodReserve) || float.IsInfinity(startingFoodReserve) || startingFoodReserve < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(startingFoodReserve), startingFoodReserve, "Starting food reserve cannot be negative.");
            }

            if (float.IsNaN(seedDropChance) || float.IsInfinity(seedDropChance) || seedDropChance < 0f || seedDropChance > 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(seedDropChance), seedDropChance, "Seed drop chance must be between zero and one.");
            }

            if (energyValue < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(energyValue), energyValue, "Energy value cannot be negative.");
            }

            MovementSpeed = movementSpeed;
            MovementPattern = movementPattern ?? throw new ArgumentNullException(nameof(movementPattern));
            AttackPattern = attackPattern ?? throw new ArgumentNullException(nameof(attackPattern));
            AttackAmount = attackAmount;
            AttackModifier = attackModifier ?? attackAmount;
            DamageAmount = damageAmount ?? attackAmount;
            BlockPattern = blockPattern ?? throw new ArgumentNullException(nameof(blockPattern));
            BlockAmount = blockAmount;
            DietPattern = dietPattern ?? throw new ArgumentNullException(nameof(dietPattern));
            DietTargetId = dietTarget;
            ReproductionPattern = reproductionPattern ?? throw new ArgumentNullException(nameof(reproductionPattern));
            ReproductionNeighborCount = reproductionNeighborCount;
            ReproductionChance = reproductionChance;
            ReproductionFoodRequired = reproductionFoodRequired;
            MaxReproductionGroupSize = maxReproductionGroupSize;
            StartingEnergy = startingEnergy;
            ForageBelowEnergy = forageBelowEnergy;
            StarvingEnergyThreshold = starvingEnergyThreshold;
            StarvingMovementSpeedBonus = starvingMovementSpeedBonus;
            WiltChance = wiltChance;
            CrowdingMetabolismMultiplier = crowdingMetabolismMultiplier;
            StartingFoodReserve = startingFoodReserve;
            SeedDropChance = seedDropChance;
            EnergyValue = energyValue;
            Metabolism = metabolism;
            Awareness = awareness ?? SpeciesAwarenessRules.None;
            Role = role;
            MaximumEnergy = maximumEnergy;
            MaximumHealth = maximumHealth;
            MaximumPopulation = maximumPopulation;
            LitterMinimum = litterMinimum;
            LitterMaximum = litterMaximum;
            GestationTicks = gestationTicks;
            DigestionEnergyBonus = digestionEnergyBonus;
            CrowdingTolerance = crowdingTolerance;
            CrowdingEnergyReduction = crowdingEnergyReduction;
            FleeMovementSpeedBonus = fleeMovementSpeedBonus;
            TrackingPersistenceSteps = trackingPersistenceSteps;
            ForagesUntilFull = foragesUntilFull;
            EnergyLossIntervalTicks = energyLossIntervalTicks;
            ForageThresholdFraction = forageThresholdFraction;
            MatingEnergyThresholdFraction = matingEnergyThresholdFraction;
            MatingEnergyCostFraction = matingEnergyCostFraction;
            DistributeMatingEnergyToOffspring = distributeMatingEnergyToOffspring;
        }

        static void ValidateEnergyFraction(float value, string parameterName)
        {
            if (value < 0f || value > 1f || float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    value,
                    "Energy fractions must be finite values between zero and one.");
            }
        }

        int EnergyFromMaximumFraction(float fraction)
        {
            return (int)Math.Ceiling((decimal)MaximumEnergy * (decimal)fraction);
        }

        public int ForageThresholdEnergy => ForageThresholdFraction > 0f && MaximumEnergy > 0
            ? EnergyFromMaximumFraction(ForageThresholdFraction)
            : ForageBelowEnergy;

        public bool IsStarving(int energy) => DietTargetId.HasValue && StarvingEnergyThreshold > 0
            && energy <= StarvingEnergyThreshold && (MaximumEnergy <= 0 || energy < MaximumEnergy);

        public int MatingEnergyCost => MatingEnergyCostFraction > 0f && MaximumEnergy > 0
            ? EnergyFromMaximumFraction(MatingEnergyCostFraction)
            : ReproductionFoodRequired;

        public bool HasMatingEnergy(int energy)
        {
            if (MatingEnergyThresholdFraction > 0f && MaximumEnergy > 0)
            {
                return energy >= EnergyFromMaximumFraction(MatingEnergyThresholdFraction);
            }

            var minimumEnergy = Role == SpeciesRole.Carnivore && MaximumEnergy > 0
                ? Math.Max(ReproductionFoodRequired, MaximumEnergy / 2)
                : ReproductionFoodRequired;
            return energy > minimumEnergy;
        }

        public bool TryGetBehaviorStateRule(
            SpeciesBehaviorState state,
            out SpeciesBehaviorStateRule rule)
        {
            return behaviorStateRulesByState.TryGetValue(state, out rule);
        }

        public float MovementSpeed { get; }
        public GridPattern MovementPattern { get; }
        public GridPattern AttackPattern { get; }
        public int AttackAmount { get; }
        public int AttackModifier { get; }
        public int DamageAmount { get; }
        public GridPattern BlockPattern { get; }
        public int BlockAmount { get; }
        public GridPattern DietPattern { get; }
        public SpeciesId? DietTargetId { get; }
        [Obsolete("Use DietTargetId instead.")]
        public SpeciesArchetype? DietTarget => DietTargetId.HasValue
            ? SpeciesId.ToLegacyArchetype(DietTargetId.Value)
            : (SpeciesArchetype?)null;
        public GridPattern ReproductionPattern { get; }
        public int ReproductionNeighborCount { get; }
        public float ReproductionChance { get; }
        public int ReproductionFoodRequired { get; }
        public int MaxReproductionGroupSize { get; }
        public int StartingEnergy { get; }
        public int ForageBelowEnergy { get; }
        public int StarvingEnergyThreshold { get; }
        public float StarvingMovementSpeedBonus { get; }
        public bool ForagesUntilFull { get; }
        public int EnergyLossIntervalTicks { get; }
        public float ForageThresholdFraction { get; }
        public float MatingEnergyThresholdFraction { get; }
        public float MatingEnergyCostFraction { get; }
        public bool DistributeMatingEnergyToOffspring { get; }
        public float WiltChance { get; }
        public int CrowdingMetabolismMultiplier { get; }
        public float StartingFoodReserve { get; }
        public float SeedDropChance { get; }
        public int EnergyValue { get; }
        public int Metabolism { get; }
        public SpeciesAwarenessRules Awareness { get; }
        public SpeciesRole Role { get; }
        public bool IsPlant => Role == SpeciesRole.Plant;
        public int MaximumEnergy { get; }
        public int MaximumHealth { get; }
        public int MaximumPopulation { get; }
        public int LitterMinimum { get; }
        public int LitterMaximum { get; }
        public int GestationTicks { get; }
        public float DigestionEnergyBonus { get; }
        public int CrowdingTolerance { get; }
        public float CrowdingEnergyReduction { get; }
        public float FleeMovementSpeedBonus { get; }
        public int TrackingPersistenceSteps { get; }
        public IReadOnlyList<SpeciesBehaviorStateRule> BehaviorStateRules => behaviorStateRules;
    }
}
