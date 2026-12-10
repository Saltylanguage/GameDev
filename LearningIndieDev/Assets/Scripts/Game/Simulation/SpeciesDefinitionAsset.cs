using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace SaltyGame
{
    /// <summary>
    /// Reusable, inspector-authored species definition. Category assets only
    /// supply the role; the shared rule surface lives here once.
    /// </summary>
    public abstract class SpeciesDefinitionAsset : ScriptableObject
    {
        [SerializeField] string id;
        [SerializeField, Min(0f)] float movementSpeed;
        [SerializeField] Vector2Int[] movementPattern;
        [SerializeField] Vector2Int[] attackPattern;
        [SerializeField, Min(0)] int attackAmount;
        [SerializeField] Vector2Int[] blockPattern;
        [SerializeField, Min(0)] int blockAmount;
        [SerializeField] Vector2Int[] dietPattern;
        [SerializeField] string dietTargetId;
        [SerializeField] Vector2Int[] reproductionPattern;
        [SerializeField, Min(0)] int reproductionNeighborCount;
        [SerializeField, Range(0f, 1f)] float reproductionChance;
        [SerializeField, Min(0)] int reproductionFoodRequired;
        [SerializeField, Min(0)] int maxReproductionGroupSize;
        [SerializeField, Min(0)]
        [Tooltip("Hard cap for this species. Zero leaves it uncapped.")]
        int maximumPopulation;
        [SerializeField, Min(0)] int startingEnergy;
        [SerializeField, Min(0)] int forageBelowEnergy;
        [SerializeField, Min(0)] int starvingEnergyThreshold;
        [SerializeField] float starvingMovementSpeedBonus;
        [SerializeField, Range(0f, 1f)] float forageThresholdFraction;
        [SerializeField, Range(0f, 1f)] float matingEnergyThresholdFraction;
        [SerializeField, Range(0f, 1f)] float matingEnergyCostFraction;
        [SerializeField] bool distributeMatingEnergyToOffspring;
        [SerializeField] bool foragesUntilFull;
        [SerializeField, Range(0f, 1f)] float wiltChance;
        [SerializeField, FormerlySerializedAs("crowdingEnergyPenalty"), Min(1)]
        [Tooltip("Maximum extra metabolism from crowding. A species cap scales it by population share; uncapped species use local group crowding.")]
        int crowdingMetabolismMultiplier = 2;
        [SerializeField, Range(0f, 1f)] float crowdingEnergyReduction;
        [SerializeField, Min(0f)] float startingFoodReserve;
        [SerializeField, Range(0f, 1f)] float seedDropChance;
        [SerializeField, Min(0)] int energyValue;
        [SerializeField] int metabolism = 1;
        [SerializeField, Min(1)] int energyLossIntervalTicks = 1;
        [SerializeField, Min(0)] int visionRange;
        [SerializeField, Min(0)] int intelligence;
        [SerializeField, Min(0)] int maximumEnergy;
        [SerializeField, Min(1)] int maximumHealth = 1;
        [SerializeField, Min(1)] int litterMinimum = 1;
        [SerializeField, Min(1)] int litterMaximum = 1;
        [SerializeField, Min(0)] int gestationTicks = 48;
        [SerializeField]
        [Tooltip("Optional per-state duration and movement overrides. Built-in state rules can be overridden here.")]
        SpeciesBehaviorStateRule[] behaviorStateRules;
        [SerializeField, Range(0f, 1f)] float alphaChance;
        [SerializeField, Min(0)] int alphaHealthBonus;
        [SerializeField, Min(0)] int alphaEnergyBonus;

        public SpeciesId Id => new SpeciesId(id);
        public SpeciesRole Role => GetRole();

        protected abstract SpeciesRole GetRole();

        public SpeciesRules CreateRules()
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
                new SpeciesAwarenessRules(visionRange, intelligence),
                Role,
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
                gestationTicks: Role == SpeciesRole.Plant ? 0 : gestationTicks,
                maximumHealth: maximumHealth,
                maximumPopulation: maximumPopulation,
                starvingEnergyThreshold: starvingEnergyThreshold,
                starvingMovementSpeedBonus: starvingMovementSpeedBonus);
        }

        public bool TryCreateAlphaRule(out AlphaOffspringRule rule)
        {
            if (alphaChance <= 0f)
            {
                rule = null;
                return false;
            }

            rule = new AlphaOffspringRule(Id, alphaChance, alphaHealthBonus, alphaEnergyBonus);
            return true;
        }
    }

}
