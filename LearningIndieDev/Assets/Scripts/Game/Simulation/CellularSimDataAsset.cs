using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace SaltyGame
{
    /// <summary>Inspector-authored template that creates an immutable runtime ruleset.</summary>
    [CreateAssetMenu(menuName = "Salty Game/Cellular Simulation Data", fileName = "CellularSimData")]
    public sealed class CellularSimDataAsset : ScriptableObject
    {
        [SerializeField] MapTopologyDefinition mapLayout = new MapTopologyDefinition();
        [SerializeField, Min(1)] int width = 32;
        [SerializeField, Min(1)] int height = 20;
        [SerializeField, Min(0.01f)] float runDurationSeconds = 20f;
        [SerializeField, Min(0.01f)] float stepInterval = 0.1f;
        [SerializeField, Min(0)]
        [Tooltip("Exact ticks per run. Zero keeps the legacy duration field; the default 20 seconds at a 0.1 second step is 200 ticks.")]
        int runTicks;
        [SerializeField, Min(0)] int maxPopulation;
        [SerializeField, Min(0)] int minPopulation;
        [SerializeField] SpeciesDefinition[] species = CreateDefaultSpecies();

        public CellularSimData CreateRuntimeData()
        {
            if (species == null || species.Length == 0)
            {
                throw new InvalidOperationException("Cellular simulation data must define at least one species.");
            }

            var probabilities = new Dictionary<SpeciesId, float>(species.Length);
            var rules = new Dictionary<SpeciesId, SpeciesRules>(species.Length);
            var alphaRules = new Dictionary<SpeciesId, AlphaOffspringRule>();
            foreach (var definition in species)
            {
                if (definition == null)
                {
                    throw new InvalidOperationException("Cellular simulation data cannot contain an empty species definition.");
                }

                var speciesId = new SpeciesId(definition.id);
                probabilities.Add(speciesId, definition.startingProbability);
                rules.Add(speciesId, definition.CreateRules());
                if (definition.alphaChance > 0f)
                {
                    alphaRules.Add(speciesId, new AlphaOffspringRule(
                        speciesId,
                        definition.alphaChance,
                        definition.alphaHealthBonus,
                        definition.alphaEnergyBonus));
                }
            }

            var effectiveRunDurationSeconds = runTicks > 0
                ? (float)(runTicks * (double)stepInterval)
                : runDurationSeconds;
            var topology = (mapLayout ?? new MapTopologyDefinition()).Create(width, height);
            return new CellularSimData(
                topology.Width,
                topology.Height,
                probabilities,
                rules,
                effectiveRunDurationSeconds,
                stepInterval,
                maxPopulation,
                minPopulation,
                alphaOffspringRules: alphaRules,
                wrapEdges: true, topology: topology);
        }

        void Reset()
        {
            species = CreateDefaultSpecies();
        }

        static SpeciesDefinition[] CreateDefaultSpecies()
        {
            var defaults = SpeciesRuleDefaults.Create();
            return new[]
            {
                SpeciesDefinition.From(SpeciesIds.Plant, 0.4f, defaults[SpeciesIds.Plant]),
                SpeciesDefinition.From(SpeciesIds.Herbivore, 0.02f, defaults[SpeciesIds.Herbivore]),
                SpeciesDefinition.From(SpeciesIds.Carnivore, 0.004f, defaults[SpeciesIds.Carnivore]),
            };
        }

        [Serializable]
        sealed class SpeciesDefinition
        {
            [SerializeField] internal string id;
            [SerializeField, Range(0f, 1f)] internal float startingProbability;
            [SerializeField, Min(0f)] internal float movementSpeed;
            [SerializeField] internal Vector2Int[] movementPattern;
            [SerializeField] internal Vector2Int[] attackPattern;
            [SerializeField, Min(0)] internal int attackAmount;
            [SerializeField] internal Vector2Int[] blockPattern;
            [SerializeField, Min(0)] internal int blockAmount;
            [SerializeField] internal Vector2Int[] dietPattern;
            [SerializeField] internal string dietTargetId;
            [SerializeField] internal Vector2Int[] reproductionPattern;
            [SerializeField, Min(0)] internal int reproductionNeighborCount;
            [SerializeField, Range(0f, 1f)] internal float reproductionChance;
            [SerializeField, Min(0)] internal int reproductionFoodRequired;
            [SerializeField, Min(0)] internal int maxReproductionGroupSize;
            [SerializeField, Min(0)]
            [Tooltip("Hard cap for this species. Zero leaves it uncapped.")]
            internal int maximumPopulation;
            [SerializeField, Min(0)] internal int startingEnergy;
            [SerializeField, Min(0)] internal int forageBelowEnergy;
            [SerializeField, Min(0)] internal int starvingEnergyThreshold;
            [SerializeField] internal float starvingMovementSpeedBonus;
            [SerializeField, Range(0f, 1f)] internal float forageThresholdFraction;
            [SerializeField, Range(0f, 1f)] internal float matingEnergyThresholdFraction;
            [SerializeField, Range(0f, 1f)] internal float matingEnergyCostFraction;
            [SerializeField] internal bool distributeMatingEnergyToOffspring;
            [SerializeField] internal bool foragesUntilFull;
            [SerializeField, Range(0f, 1f)] internal float wiltChance;
            [SerializeField, FormerlySerializedAs("crowdingEnergyPenalty"), Min(1)]
            [Tooltip("Maximum extra metabolism from crowding. A species cap scales it by population share; uncapped species use local group crowding.")]
            internal int crowdingMetabolismMultiplier = 2;
            [SerializeField, Range(0f, 1f)] internal float crowdingEnergyReduction;
            [SerializeField, Min(0f)] internal float startingFoodReserve;
            [SerializeField, Range(0f, 1f)] internal float seedDropChance;
            [SerializeField, Min(0)] internal int energyValue;
            [SerializeField] internal int metabolism = 1;
            [SerializeField, Min(1)] internal int energyLossIntervalTicks = 1;
            [Header("Awareness")]
            [SerializeField, Min(0)] internal int visionRange;
            [SerializeField, Min(0)] internal int intelligence;
            [SerializeField, Min(0)] internal int predatorDetectionRangeBonus;
            [SerializeField, Range(0f, 1f)] internal float camouflageChance;
            [SerializeField, Min(0)] internal int maximumEnergy;
            [SerializeField, Min(1)] internal int maximumHealth = 1;
            [SerializeField, Min(1)] internal int litterMinimum = 1;
            [SerializeField, Min(1)] internal int litterMaximum = 1;
            [SerializeField, Min(0)] internal int gestationTicks = 48;
            [SerializeField]
            [Tooltip("Optional per-state duration and movement overrides. Built-in state rules can be overridden here.")]
            internal SpeciesBehaviorStateRule[] behaviorStateRules;
            [Header("Alpha Offspring")]
            [SerializeField, Range(0f, 1f)] internal float alphaChance;
            [SerializeField, Min(0)] internal int alphaHealthBonus;
            [SerializeField, Min(0)] internal int alphaEnergyBonus;
            [SerializeField] internal SpeciesRole role;

            internal SpeciesRules CreateRules()
            {
                return new SpeciesRules(
                    movementSpeed,
                    new GridPattern(movementPattern ?? Array.Empty<Vector2Int>()),
                    new GridPattern(attackPattern ?? Array.Empty<Vector2Int>()),
                    attackAmount,
                    new GridPattern(blockPattern ?? Array.Empty<Vector2Int>()),
                    blockAmount,
                    new GridPattern(dietPattern ?? Array.Empty<Vector2Int>()),
                    string.IsNullOrWhiteSpace(dietTargetId) ? (SpeciesId?)null : new SpeciesId(dietTargetId),
                    new GridPattern(reproductionPattern ?? Array.Empty<Vector2Int>()),
                    reproductionNeighborCount,
                    reproductionChance,
                    reproductionFoodRequired,
                    maxReproductionGroupSize,
                    startingEnergy,
                    wiltChance,
                    Math.Max(1, crowdingMetabolismMultiplier),
                    startingFoodReserve,
                    seedDropChance,
                    energyValue,
                    metabolism,
                    new SpeciesAwarenessRules(visionRange, intelligence, predatorDetectionRangeBonus, camouflageChance),
                    role,
                    forageBelowEnergy,
                    maximumEnergy,
                    litterMinimum,
                    litterMaximum,
                    behaviorStateRules: behaviorStateRules,
                    foragesUntilFull: foragesUntilFull,
                    energyLossIntervalTicks: energyLossIntervalTicks,
                    forageThresholdFraction: forageThresholdFraction,
                    matingEnergyThresholdFraction: matingEnergyThresholdFraction,
                    matingEnergyCostFraction: matingEnergyCostFraction,
                    distributeMatingEnergyToOffspring: distributeMatingEnergyToOffspring,
                    crowdingEnergyReduction: crowdingEnergyReduction,
                    gestationTicks: role == SpeciesRole.Plant ? 0 : gestationTicks,
                    maximumHealth: maximumHealth,
                    maximumPopulation: maximumPopulation,
                    starvingEnergyThreshold: starvingEnergyThreshold,
                    starvingMovementSpeedBonus: starvingMovementSpeedBonus);
            }

            internal static SpeciesDefinition From(SpeciesId species, float probability, SpeciesRules rules)
            {
                return new SpeciesDefinition
                {
                    id = species.Value,
                    startingProbability = probability,
                    movementSpeed = rules.MovementSpeed,
                    movementPattern = Copy(rules.MovementPattern),
                    attackPattern = Copy(rules.AttackPattern),
                    attackAmount = rules.AttackAmount,
                    blockPattern = Copy(rules.BlockPattern),
                    blockAmount = rules.BlockAmount,
                    dietPattern = Copy(rules.DietPattern),
                    dietTargetId = rules.DietTargetId?.Value,
                    reproductionPattern = Copy(rules.ReproductionPattern),
                    reproductionNeighborCount = rules.ReproductionNeighborCount,
                    reproductionChance = rules.ReproductionChance,
                    reproductionFoodRequired = rules.ReproductionFoodRequired,
                    maxReproductionGroupSize = rules.MaxReproductionGroupSize,
                    startingEnergy = rules.StartingEnergy,
                    forageBelowEnergy = rules.ForageBelowEnergy,
                    starvingEnergyThreshold = rules.StarvingEnergyThreshold,
                    starvingMovementSpeedBonus = rules.StarvingMovementSpeedBonus,
                    forageThresholdFraction = rules.ForageThresholdFraction,
                    matingEnergyThresholdFraction = rules.MatingEnergyThresholdFraction,
                    matingEnergyCostFraction = rules.MatingEnergyCostFraction,
                    distributeMatingEnergyToOffspring = rules.DistributeMatingEnergyToOffspring,
                    foragesUntilFull = rules.ForagesUntilFull,
                    wiltChance = rules.WiltChance,
                    crowdingMetabolismMultiplier = rules.CrowdingMetabolismMultiplier,
                    crowdingEnergyReduction = rules.CrowdingEnergyReduction,
                    startingFoodReserve = rules.StartingFoodReserve,
                    seedDropChance = rules.SeedDropChance,
                    energyValue = rules.EnergyValue,
                    metabolism = rules.Metabolism,
                    energyLossIntervalTicks = rules.EnergyLossIntervalTicks,
                    visionRange = rules.Awareness.VisionRange,
                    intelligence = rules.Awareness.Intelligence,
                    predatorDetectionRangeBonus = rules.Awareness.PredatorDetectionRangeBonus,
                    camouflageChance = rules.Awareness.CamouflageChance,
                    maximumEnergy = rules.MaximumEnergy,
                    maximumHealth = rules.MaximumHealth,
                    maximumPopulation = rules.MaximumPopulation,
                    litterMinimum = rules.LitterMinimum,
                    litterMaximum = rules.LitterMaximum,
                    gestationTicks = rules.GestationTicks,
                    behaviorStateRules = Copy(rules.BehaviorStateRules),
                    role = rules.Role,
                };
            }

            static SpeciesBehaviorStateRule[] Copy(IReadOnlyList<SpeciesBehaviorStateRule> source)
            {
                var copy = new SpeciesBehaviorStateRule[source.Count];
                for (var index = 0; index < copy.Length; index++)
                {
                    copy[index] = source[index];
                }

                return copy;
            }

            static Vector2Int[] Copy(GridPattern pattern)
            {
                var offsets = new Vector2Int[pattern.Count];
                for (var index = 0; index < offsets.Length; index++)
                {
                    offsets[index] = pattern.Offsets[index];
                }

                return offsets;
            }
        }
    }
}
