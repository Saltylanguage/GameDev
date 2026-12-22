using System;
using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    public enum SpeciesCombatResolutionMode
    {
        LegacyFixedDamage,
        OpposedRoll,
    }

    public enum SpeciesAttackOpportunityMode
    {
        Natural,
        FixedRateDiagnostic,
        PairedLockstepDiagnostic,
    }

    public static class SpeciesSimulation
    {
        public const int FixedRateDiagnosticPeriodTicks = 3;
        internal const float OneTickMovementSpeed = 2.7f;
        const int ReproductionCooldownTicks = 24;
        static readonly GridPattern NearbyPattern = GridPatternTemplates.CreateMooreRange(1);
        static readonly SpeciesId FoxSpeciesId = new SpeciesId("fox");
        static readonly SpeciesId RabbitSpeciesId = new SpeciesId("rabbit");
        public const string FertileDroppingsNodeId = "fertile-droppings";
        public const float FertileDroppingsSeedChanceBonus = 0.1f;

        public static bool CanAddBoundaryPopulation(
            Grid<SpeciesCell> source,
            int amount,
            int maxPopulation)
        {
            ValidateBoundaryPopulationArguments(source, amount, maxPopulation);
            var openCellCount = 0;
            var populationCount = 0;
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var cell = source.GetCell(x, y);
                    if (!cell.IsOccupied && cell.IsPassable)
                    {
                        openCellCount++;
                    }

                    if (cell.IsCreature || cell.IsPlantResource)
                    {
                        populationCount++;
                    }
                }
            }

            return openCellCount >= amount
                && (maxPopulation == 0 || amount <= maxPopulation - populationCount);
        }

        public static bool TryAddBoundaryPopulation(
            Grid<SpeciesCell> source,
            SpeciesId species,
            SpeciesRules speciesRules,
            int amount,
            int maxPopulation,
            int seed,
            out Grid<SpeciesCell> result,
            int hiddenRabbits = 0)
        {
            if (!species.IsValid)
            {
                throw new ArgumentException("Target species id is required.", nameof(species));
            }

            if (speciesRules == null)
            {
                throw new ArgumentNullException(nameof(speciesRules));
            }

            if (hiddenRabbits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(hiddenRabbits), hiddenRabbits,
                    "Hidden Rabbit population cannot be negative.");
            }

            if (!CanAddBoundaryPopulation(source, amount, maxPopulation))
            {
                result = null;
                return false;
            }

            if (speciesRules.MaximumPopulation > 0)
            {
                var speciesPopulationCounts = CountSpeciesPopulations(
                    source, includePendingLitters: true, hiddenRabbits: hiddenRabbits);
                var currentSpeciesPopulation = speciesPopulationCounts.TryGetValue(species, out var count)
                    ? count
                    : 0;
                if (amount > speciesRules.MaximumPopulation - currentSpeciesPopulation)
                {
                    result = null;
                    return false;
                }
            }

            var candidates = new List<int>();
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var cell = source.GetCell(x, y);
                    if (!cell.IsOccupied && cell.IsPassable)
                    {
                        candidates.Add(x + y * source.Width);
                    }
                }
            }

            var random = new System.Random(seed);
            for (var index = 0; index < amount; index++)
            {
                var selectedIndex = index + random.Next(candidates.Count - index);
                var temporary = candidates[index];
                candidates[index] = candidates[selectedIndex];
                candidates[selectedIndex] = temporary;
            }

            result = source.Copy();
            var energy = speciesRules.MaximumEnergy > 0
                ? Math.Min(speciesRules.MaximumEnergy, speciesRules.StartingEnergy)
                : speciesRules.StartingEnergy;
            for (var index = 0; index < amount; index++)
            {
                var cellIndex = candidates[index];
                var x = cellIndex % source.Width;
                var y = cellIndex / source.Width;
                if (!source.IsPlayableCell(x, y)) continue;
                result.SetCell(x, y, result.GetCell(x, y).WithEntity(
                    species,
                    health: speciesRules.MaximumHealth,
                    energy: energy,
                    age: 0,
                    foodEaten: 0,
                    foodReserve: 0f));
            }

            return true;
        }

        static void ValidateBoundaryPopulationArguments(
            Grid<SpeciesCell> source,
            int amount,
            int maxPopulation)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (amount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "Population addition must be positive.");
            }

            if (maxPopulation < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPopulation), maxPopulation, "Maximum population cannot be negative.");
            }
        }

        public static bool DoesOpposedRollHit(
            int attackRoll,
            int attackModifier,
            int blockRoll,
            int blockModifier)
        {
            return attackRoll + attackModifier > blockRoll + blockModifier;
        }

        public static float GetOpposedRollHitProbability(
            int attackModifier,
            int blockModifier)
        {
            var winningRolls = 0;
            for (var attackRoll = 1; attackRoll <= 20; attackRoll++)
            {
                for (var blockRoll = 1; blockRoll <= 20; blockRoll++)
                {
                    if (DoesOpposedRollHit(
                        attackRoll,
                        attackModifier,
                        blockRoll,
                        blockModifier))
                    {
                        winningRolls++;
                    }
                }
            }

            return winningRolls / 400f;
        }

        internal static string FormatTrackedEntityId(SpeciesId species, long entityId)
        {
            var value = species.Value;
            return string.IsNullOrEmpty(value)
                ? $"#{entityId}"
                : $"{char.ToUpperInvariant(value[0])}{value.Substring(1)}#{entityId}";
        }

        static SpeciesCell MarkCreatureDead(
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesSimulationMetrics metrics)
        {
            var cell = next.GetCell(x, y);
            if (!cell.IsCreature)
            {
                return cell;
            }

            var dead = cell.WithBehaviorState(SpeciesBehaviorState.Dead, ticks: 1);
            next.SetCell(x, y, dead);
            metrics?.RecordState(cell.SpeciesId, SpeciesBehaviorState.Dead, transitioned: true);
            if (metrics != null && metrics.IsTrackedBehaviorCell(cell.SpeciesId, x, y))
            {
                metrics.RecordTrackedTransition(
                    cell.SpeciesId,
                    cell.EntityId,
                    cell.Age,
                    x,
                    y,
                    cell.BehaviorState,
                    SpeciesBehaviorState.Dead);
                Debug.Log(
                    $"[FSM][Tracked] {FormatTrackedEntityId(cell.SpeciesId, cell.EntityId)} age {cell.Age} at ({x},{y}) "
                    + $"Previous: {cell.BehaviorState}, Current: {SpeciesBehaviorState.Dead}");
            }

            return dead;
        }

        public static Grid<SpeciesCell> Step(
            Grid<SpeciesCell> source,
            CellularSimData simulationData,
            int seed,
            SpeciesSimulationMetrics metrics = null,
            SpeciesCombatResolutionMode combatResolutionMode = SpeciesCombatResolutionMode.OpposedRoll,
            SpeciesAttackOpportunityMode attackOpportunityMode = SpeciesAttackOpportunityMode.Natural,
            SpeciesExperimentalOptions experimentalOptions = null,
            Grid<SpeciesCell> previousSource = null,
            GenomeSimulationSnapshot genomeSnapshot = null)
        {
            if (simulationData == null)
            {
                throw new ArgumentNullException(nameof(simulationData));
            }

            return Step(
                source,
                simulationData.SpeciesRules,
                seed,
                simulationData.MaxPopulation,
                simulationData.TerrainDefinitions,
                simulationData.AlphaOffspringRules,
                metrics,
                combatResolutionMode,
                attackOpportunityMode,
                experimentalOptions,
                previousSource,
                stepIntervalSeconds: simulationData.StepInterval,
                genomeSnapshot: genomeSnapshot);
        }

        public static Grid<SpeciesCell> Step(
            Grid<SpeciesCell> source,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            int seed,
            int maxPopulation = 0,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions = null,
            IReadOnlyDictionary<SpeciesId, AlphaOffspringRule> alphaOffspringRules = null,
            SpeciesSimulationMetrics metrics = null,
            SpeciesCombatResolutionMode combatResolutionMode = SpeciesCombatResolutionMode.OpposedRoll,
            SpeciesAttackOpportunityMode attackOpportunityMode = SpeciesAttackOpportunityMode.Natural,
            SpeciesExperimentalOptions experimentalOptions = null,
            Grid<SpeciesCell> previousSource = null,
            float stepIntervalSeconds = 0.1f,
            GenomeSimulationSnapshot genomeSnapshot = null)
        {
            return StepWithLineage(source, rules, seed, maxPopulation, terrainDefinitions,
                alphaOffspringRules, metrics, combatResolutionMode, attackOpportunityMode,
                experimentalOptions, previousSource, stepIntervalSeconds, genomeSnapshot, null);
        }

        internal static Grid<SpeciesCell> StepWithLineage(
            Grid<SpeciesCell> source,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            int seed,
            int maxPopulation,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions,
            IReadOnlyDictionary<SpeciesId, AlphaOffspringRule> alphaOffspringRules,
            SpeciesSimulationMetrics metrics,
            SpeciesCombatResolutionMode combatResolutionMode,
            SpeciesAttackOpportunityMode attackOpportunityMode,
            SpeciesExperimentalOptions experimentalOptions,
            Grid<SpeciesCell> previousSource,
            float stepIntervalSeconds,
            GenomeSimulationSnapshot genomeSnapshot,
            PlayedSpeciesLineage playedSpeciesLineage,
            int hiddenRabbits = 0,
            CreatureProgression creatureProgression = null,
            TerrainUpgradePlacement plantedShrubs = null)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (stepIntervalSeconds <= 0f
                || float.IsNaN(stepIntervalSeconds)
                || float.IsInfinity(stepIntervalSeconds))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(stepIntervalSeconds),
                    stepIntervalSeconds,
                    "Simulation step interval must be a finite, positive duration.");
            }

            terrainDefinitions ??= TerrainDefaults.Create();
            if (!terrainDefinitions.ContainsKey(TerrainIds.Grass))
            {
                throw new ArgumentException("Terrain definitions must include the grass terrain id.", nameof(terrainDefinitions));
            }

            var next = source.Copy();
            var random = new System.Random(seed);
            PrepareStep(
                source,
                next,
                rules,
                terrainDefinitions,
                random,
                metrics,
                seed,
                experimentalOptions,
                previousSource,
                creatureProgression,
                plantedShrubs);
            return CompleteStep(
                source,
                next,
                rules,
                terrainDefinitions,
                alphaOffspringRules,
                maxPopulation,
                random,
                metrics,
                combatResolutionMode,
                attackOpportunityMode,
                seed,
                forcedOpportunity: null,
                experimentalOptions: experimentalOptions,
                stepIntervalSeconds: stepIntervalSeconds,
                genomeSnapshot: genomeSnapshot,
                playedSpeciesLineage: playedSpeciesLineage,
                hiddenRabbits: hiddenRabbits,
                creatureProgression: creatureProgression);
        }

        public static SpeciesPairedStepResult StepPaired(
            Grid<SpeciesCell> baselineSource,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> baselineRules,
            Grid<SpeciesCell> blockPlusTwoSource,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> blockPlusTwoRules,
            int seed,
            int baselineMaxPopulation,
            int blockPlusTwoMaxPopulation,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> baselineTerrainDefinitions,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> blockPlusTwoTerrainDefinitions,
            IReadOnlyDictionary<SpeciesId, AlphaOffspringRule> baselineAlphaOffspringRules,
            IReadOnlyDictionary<SpeciesId, AlphaOffspringRule> blockPlusTwoAlphaOffspringRules,
            SpeciesSimulationMetrics baselineMetrics,
            SpeciesSimulationMetrics blockPlusTwoMetrics,
            SpeciesCombatResolutionMode combatResolutionMode,
            out Grid<SpeciesCell> baselineNext,
            out Grid<SpeciesCell> blockPlusTwoNext,
            out string pairedOpportunityId,
            IList<SpeciesPairedOpportunityObservation> opportunityObservations = null,
            int tick = 0,
            SpeciesExperimentalOptions experimentalOptions = null,
            Grid<SpeciesCell> baselinePreviousSource = null,
            Grid<SpeciesCell> blockPlusTwoPreviousSource = null,
            float stepIntervalSeconds = 0.1f)
        {
            if (baselineSource == null || blockPlusTwoSource == null)
            {
                throw new ArgumentNullException(nameof(baselineSource));
            }

            if (baselineRules == null || blockPlusTwoRules == null)
            {
                throw new ArgumentNullException(nameof(baselineRules));
            }

            if (stepIntervalSeconds <= 0f
                || float.IsNaN(stepIntervalSeconds)
                || float.IsInfinity(stepIntervalSeconds))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(stepIntervalSeconds),
                    stepIntervalSeconds,
                    "Simulation step interval must be a finite, positive duration.");
            }

            baselineNext = baselineSource.Copy();
            blockPlusTwoNext = blockPlusTwoSource.Copy();
            var baselineRandom = new System.Random(seed);
            var blockPlusTwoRandom = new System.Random(seed);
            PrepareStep(
                baselineSource,
                baselineNext,
                baselineRules,
                baselineTerrainDefinitions,
                baselineRandom,
                baselineMetrics,
                seed,
                experimentalOptions,
                baselinePreviousSource);
            PrepareStep(
                blockPlusTwoSource,
                blockPlusTwoNext,
                blockPlusTwoRules,
                blockPlusTwoTerrainDefinitions,
                blockPlusTwoRandom,
                blockPlusTwoMetrics,
                seed,
                experimentalOptions,
                blockPlusTwoPreviousSource);

            var result = BuildPairedStepResult(
                baselineSource,
                baselineRules,
                blockPlusTwoSource,
                blockPlusTwoRules,
                seed,
                tick,
                opportunityObservations,
                out var selectedOpportunity,
                out pairedOpportunityId);
            var executable = selectedOpportunity.HasValue
                && IsOpportunityValidForAttack(
                    baselineSource,
                    baselineNext,
                    baselineRules,
                    selectedOpportunity.Value)
                && IsOpportunityValidForAttack(
                    blockPlusTwoSource,
                    blockPlusTwoNext,
                    blockPlusTwoRules,
                    selectedOpportunity.Value);
            if (!executable && selectedOpportunity.HasValue)
            {
                result = new SpeciesPairedStepResult(
                    result.Scheduled,
                    result.BaselineValid,
                    result.BlockPlusTwoValid,
                    result.CommonValid,
                    result.BaselineOnly,
                    result.BlockPlusTwoOnly,
                    result.BaselineCandidateCount,
                    result.BlockPlusTwoCandidateCount,
                    result.CommonCandidateCount,
                    pairedAttemptExecuted: false,
                    invalidated: true);
                pairedOpportunityId = null;
            }
            else if (executable)
            {
                result = new SpeciesPairedStepResult(
                    result.Scheduled,
                    result.BaselineValid,
                    result.BlockPlusTwoValid,
                    result.CommonValid,
                    result.BaselineOnly,
                    result.BlockPlusTwoOnly,
                    result.BaselineCandidateCount,
                    result.BlockPlusTwoCandidateCount,
                    result.CommonCandidateCount,
                    pairedAttemptExecuted: true,
                    invalidated: false);
            }

            baselineNext = CompleteStep(
                baselineSource,
                baselineNext,
                baselineRules,
                baselineTerrainDefinitions,
                baselineAlphaOffspringRules,
                baselineMaxPopulation,
                baselineRandom,
                baselineMetrics,
                combatResolutionMode,
                SpeciesAttackOpportunityMode.PairedLockstepDiagnostic,
                seed,
                forcedOpportunity: executable ? selectedOpportunity : null,
                experimentalOptions: experimentalOptions,
                stepIntervalSeconds: stepIntervalSeconds);
            blockPlusTwoNext = CompleteStep(
                blockPlusTwoSource,
                blockPlusTwoNext,
                blockPlusTwoRules,
                blockPlusTwoTerrainDefinitions,
                blockPlusTwoAlphaOffspringRules,
                blockPlusTwoMaxPopulation,
                blockPlusTwoRandom,
                blockPlusTwoMetrics,
                combatResolutionMode,
                SpeciesAttackOpportunityMode.PairedLockstepDiagnostic,
                seed,
                forcedOpportunity: executable ? selectedOpportunity : null,
                experimentalOptions: experimentalOptions,
                stepIntervalSeconds: stepIntervalSeconds);
            return result;
        }

        static void PrepareStep(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            int seed,
            SpeciesExperimentalOptions experimentalOptions = null,
            Grid<SpeciesCell> previousSource = null,
            CreatureProgression creatureProgression = null,
            TerrainUpgradePlacement plantedShrubs = null)
        {
            creatureProgression?.Needs?.PrepareMap(source, plantedShrubs);
            ResolveAging(next, rules);
            ResolveResourceGrowthTimers(next, rules, terrainDefinitions);
            ResolveAttackCooldowns(next, experimentalOptions);
            ResolveReproductionCooldowns(next);
            ResolveGestationTimers(next);
            ResolveScentDecay(next);
            SpeciesBehaviorSystem.UpdateWithEncounters(
                source, next, rules, random, metrics, previousSource, experimentalOptions, creatureProgression, seed);
        }

        static void ResolveScentDecay(Grid<SpeciesCell> next)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (cell.IsCreature && cell.SpeciesId == RabbitSpeciesId
                        && !cell.ScentMarker.IsDropping)
                    {
                        next.SetCell(x, y, cell.WithScentMarker(new SpeciesScentMarker(
                            cell.SpeciesId,
                            cell.EntityId,
                            SpeciesPerception.BaseScentDurationTicks,
                            isDropping: false)));
                    }
                    else if (cell.ScentMarker.IsActive)
                    {
                        next.SetCell(x, y, cell.WithScentMarker(cell.ScentMarker.Advance()));
                    }
                }
            }
        }

        static Grid<SpeciesCell> CompleteStep(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions,
            IReadOnlyDictionary<SpeciesId, AlphaOffspringRule> alphaOffspringRules,
            int maxPopulation,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            SpeciesCombatResolutionMode combatResolutionMode,
            SpeciesAttackOpportunityMode attackOpportunityMode,
            int seed,
            SpeciesAttackOpportunity? forcedOpportunity,
            SpeciesExperimentalOptions experimentalOptions = null,
            float stepIntervalSeconds = 0.1f,
            GenomeSimulationSnapshot genomeSnapshot = null,
            PlayedSpeciesLineage playedSpeciesLineage = null,
            int hiddenRabbits = 0,
            CreatureProgression creatureProgression = null)
        {
            RecordSpeciesExposureStep(source, rules, metrics, experimentalOptions);
            ResolveAttacks(
                source,
                next,
                rules,
                random,
                metrics,
                combatResolutionMode,
                attackOpportunityMode,
                seed,
                forcedOpportunity,
                experimentalOptions,
                creatureProgression);
            ResolveMovement(source, next, rules, random, metrics, creatureProgression, seed);
            ResolveMetabolism(next, rules);
            ResolveTerrainRegrowth(next, terrainDefinitions);
            ResolveCrowdingMetabolism(next, rules, metrics, hiddenRabbits);
            ResolveStarvation(next, rules, metrics);
            if (creatureProgression?.Needs != null)
                ResolveCreatureNeeds(next, creatureProgression.Needs, metrics);
            if (ResolveSeedDrops(next, rules, terrainDefinitions, random, metrics, genomeSnapshot))
                creatureProgression?.Needs?.InvalidateMap();
            ResolveWilt(next, rules, random, metrics);
            ResolveGestationBirths(next, rules, alphaOffspringRules, random, metrics, playedSpeciesLineage, creatureProgression);
            ResolveReproduction(
                next,
                rules,
                terrainDefinitions,
                alphaOffspringRules,
                random,
                metrics,
                stepIntervalSeconds,
                playedSpeciesLineage,
                hiddenRabbits,
                creatureProgression);
            ResolvePopulationLimit(next, maxPopulation, random, metrics, hiddenRabbits);
            return next;
        }

        static void RecordSpeciesExposureStep(
            Grid<SpeciesCell> source,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            SpeciesSimulationMetrics metrics,
            SpeciesExperimentalOptions experimentalOptions)
        {
            if (metrics == null || experimentalOptions == null
                || !experimentalOptions.UsesSpeciesStatLines)
            {
                return;
            }

            metrics.BeginExposureStep();
            var presentSpecies = new HashSet<SpeciesId>();
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var cell = source.GetCell(x, y);
                    if (cell.IsCreature)
                    {
                        presentSpecies.Add(cell.SpeciesId);
                    }
                }
            }

            if (experimentalOptions.UsesHerbivoreStatLine)
            {
                var hasCarnivore = false;
                foreach (var species in presentSpecies)
                {
                    if (rules.TryGetValue(species, out var speciesRules)
                        && speciesRules.Role == SpeciesRole.Carnivore)
                    {
                        hasCarnivore = true;
                        break;
                    }
                }

                if (hasCarnivore)
                {
                    for (var y = 0; y < source.Height; y++)
                    {
                        for (var x = 0; x < source.Width; x++)
                        {
                            if (!source.IsPlayableCell(x, y)) continue;
                            var cell = source.GetCell(x, y);
                            if (cell.IsCreature
                                && rules.TryGetValue(cell.SpeciesId, out var cellRules)
                                && cellRules.Role == SpeciesRole.Herbivore)
                            {
                                metrics.RecordPredatorActiveHerbivoreStep(cell.SpeciesId);
                            }
                        }
                    }
                }
            }

            if (!experimentalOptions.UsesPredatorStatLine)
            {
                return;
            }

            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var cell = source.GetCell(x, y);
                    if (!cell.IsCreature
                        || !rules.TryGetValue(cell.SpeciesId, out var cellRules)
                        || cellRules.Role != SpeciesRole.Carnivore
                        || !cellRules.DietTargetId.HasValue
                        || !presentSpecies.Contains(cellRules.DietTargetId.Value))
                    {
                        continue;
                    }

                    metrics.RecordPreyActivePredatorStep(cell.SpeciesId);
                }
            }
        }

        [Obsolete("Use the SpeciesId overload instead.")]
        public static Grid<SpeciesCell> Step(
            Grid<SpeciesCell> source,
            IReadOnlyDictionary<SpeciesArchetype, SpeciesRules> rules,
            int seed,
            int maxPopulation = 0,
            SpeciesSimulationMetrics metrics = null)
        {
            return Step(source, SpeciesIdConversions.FromLegacy(rules), seed, maxPopulation, metrics: metrics);
        }

        static void ResolvePopulationLimit(
            Grid<SpeciesCell> next,
            int maxPopulation,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            int hiddenRabbits)
        {
            if (maxPopulation <= 0)
            {
                return;
            }

            var populations = new List<(int CellIndex, bool IsCreature)>();
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (cell.IsCreature)
                    {
                        populations.Add((GetIndex(next, x, y), true));
                    }

                    if (cell.IsPlantResource)
                    {
                        populations.Add((GetIndex(next, x, y), false));
                    }
                }
            }

            while (populations.Count > Math.Max(0, maxPopulation - hiddenRabbits))
            {
                var removeIndex = random.Next(populations.Count);
                var population = populations[removeIndex];
                populations.RemoveAt(removeIndex);
                var x = population.CellIndex % next.Width;
                var y = population.CellIndex / next.Width;
                var cell = next.GetCell(x, y);
                next.SetCell(x, y, population.IsCreature
                    ? MarkCreatureDead(next, x, y, metrics).WithoutEntity()
                    : cell.WithoutPlantResource());
                metrics?.RecordDeath(
                    cell,
                    x,
                    y,
                    SpeciesDeathCause.PopulationLimit,
                    populationLimitRemovals: 1,
                    resourceLayer: !population.IsCreature);
            }
        }

        static void ResolveAttacks(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            SpeciesCombatResolutionMode combatResolutionMode,
            SpeciesAttackOpportunityMode attackOpportunityMode,
            int seed,
            SpeciesAttackOpportunity? forcedOpportunity,
            SpeciesExperimentalOptions experimentalOptions = null,
            CreatureProgression creatureProgression = null)
        {
            var controlled = attackOpportunityMode == SpeciesAttackOpportunityMode.FixedRateDiagnostic;
            var paired = attackOpportunityMode == SpeciesAttackOpportunityMode.PairedLockstepDiagnostic;
            var collectSpeciesStatLines = experimentalOptions != null
                && experimentalOptions.UsesSpeciesStatLines;
            var useSplitCombatStats = combatResolutionMode == SpeciesCombatResolutionMode.OpposedRoll
                && experimentalOptions != null
                && experimentalOptions.UsesSplitCombatStats;
            var controlledX = -1;
            var controlledY = -1;
            var controlledTargetX = -1;
            var controlledTargetY = -1;
            if (paired)
            {
                if (!forcedOpportunity.HasValue)
                {
                    return;
                }

                controlledX = forcedOpportunity.Value.AttackerX;
                controlledY = forcedOpportunity.Value.AttackerY;
                controlledTargetX = forcedOpportunity.Value.TargetX;
                controlledTargetY = forcedOpportunity.Value.TargetY;
            }
            else if (controlled)
            {
                if (!IsFixedRateDiagnosticTick(seed))
                {
                    return;
                }

                metrics?.RecordControlledOpportunityScheduled();
                if (!TryFindControlledOpportunity(
                    source,
                    rules,
                    seed,
                    out controlledX,
                    out controlledY,
                    out controlledTargetX,
                    out controlledTargetY))
                {
                    metrics?.RecordControlledOpportunityUnfulfilledNoTarget();
                    return;
                }

                metrics?.RecordControlledOpportunityEligible();
            }

            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var attacker = source.GetCell(x, y);
                    if (!attacker.IsCreature
                        || !rules.TryGetValue(attacker.SpeciesId, out var attackerRules)
                        || (useSplitCombatStats
                            ? attackerRules.AttackModifier <= 0 && attackerRules.DamageAmount <= 0
                            : attackerRules.AttackAmount <= 0)
                        || !next.GetCell(x, y).IsCreature)
                    {
                        continue;
                    }

                    if (controlled || paired
                        ? x != controlledX || y != controlledY
                        : next.GetCell(x, y).BehaviorState != SpeciesBehaviorState.Attacking
                            || !ShouldForage(attacker, attackerRules))
                    {
                        continue;
                    }

                    var cooldownRemaining = next.GetCell(x, y).AttackCooldownTicksRemaining;
                    if (experimentalOptions != null
                        && attacker.SpeciesId == FoxSpeciesId
                        && cooldownRemaining > 0)
                    {
                        metrics?.RecordCombatCooldownSuppressed(
                            attacker.SpeciesId,
                            attacker.EntityId,
                            x,
                            y,
                            cooldownRemaining);
                        continue;
                    }

                    var attackPattern = source.GetPattern(x, y, attackerRules.AttackPattern);
                    var startOffset = controlled || paired || attackPattern.Count == 0
                        ? 0
                        : random.Next(attackPattern.Count);
                    for (var offsetIndex = 0; offsetIndex < attackPattern.Count; offsetIndex++)
                    {
                        var offset = attackPattern.Offsets[(startOffset + offsetIndex) % attackPattern.Count];
                        var targetXResolved = source.TryResolveOffset(x, y, offset, out var targetX, out var targetY);
                        if (!targetXResolved) continue;
                        if ((controlled || paired)
                            && (targetX != controlledTargetX || targetY != controlledTargetY))
                        {
                            continue;
                        }

                        if (!source.TryGetCell(targetX, targetY, out var target)
                            || !attackerRules.DietTargetId.HasValue
                            || !SpeciesPerception.IsDietTarget(target, attackerRules.DietTargetId.Value))
                        {
                            continue;
                        }

                        SpeciesRules targetRules = null;
                        var hasTargetRules = target.IsCreature
                            && rules.TryGetValue(target.SpeciesId, out targetRules);
                        var isCarnivoreHerbivoreInteraction = attackerRules.Role == SpeciesRole.Carnivore
                            && hasTargetRules
                            && targetRules.Role == SpeciesRole.Herbivore;
                        var timedHunt = !controlled && !paired && creatureProgression != null
                            && attackerRules.Role == SpeciesRole.Carnivore && target.IsCreature
                            && (target.SpeciesId == creatureProgression.Species || attacker.SpeciesId == creatureProgression.Species);
                        if (timedHunt)
                        {
                            if (next.GetCell(targetX, targetY).EntityId != target.EntityId) continue;
                            creatureProgression.ObserveHunt(attacker.EntityId, target.EntityId);
                            if (!creatureProgression.TryCompleteAttack(attacker.EntityId, target.EntityId)) break;
                        }
                        var isPredatorPreyInteraction = collectSpeciesStatLines
                            && attackerRules.Role == SpeciesRole.Carnivore
                            && target.IsCreature
                            && attackerRules.DietTargetId.HasValue
                            && target.SpeciesId == attackerRules.DietTargetId.Value;
                        if (isCarnivoreHerbivoreInteraction
                            && experimentalOptions != null
                            && experimentalOptions.HasPreContactAvoidance
                            && PassesEncounterChance(
                                experimentalOptions.PreContactAvoidanceChance,
                                seed,
                                x,
                                y,
                                targetX,
                                targetY))
                        {
                            if (creatureProgression != null
                                && next.GetCell(targetX, targetY).EntityId == target.EntityId)
                                creatureProgression.RecordAvoidedAttack(target, attacker.EntityId);
                            var escapeInstinctWorked = metrics != null && target.SpeciesId == metrics.MutationSpecies
                                && metrics.MutationAvoidanceBonus > 0f
                                && next.TryGetCell(targetX, targetY, out var stillPresent)
                                && stillPresent.IsCreature && stillPresent.EntityId == target.EntityId
                                && !PassesEncounterChance(
                                    Math.Max(0f, experimentalOptions.PreContactAvoidanceChance
                                        - metrics.MutationAvoidanceBonus),
                                    seed, x, y, targetX, targetY);
                            if (escapeInstinctWorked)
                            {
                                metrics.RecordMutationAvoidedContact();
                                metrics.RecordActionCue(SimulationActionKind.EscapeInstinct, targetX, targetY, target, attacker);
                            }
                            // Bev experimental pre-contact avoidance removes the interaction
                            // before ECN/PREY accounting and combat resolution.
                            if (timedHunt)
                            {
                                if (!escapeInstinctWorked)
                                    metrics?.RecordActionCue(SimulationActionKind.AvoidedAttack, targetX, targetY, target, attacker);
                                break;
                            }
                            continue;
                        }

                        var currentTarget = target;
                        if (target.IsCreature
                            && (!next.TryGetCell(targetX, targetY, out currentTarget)
                                || !currentTarget.IsCreature))
                        {
                            if (controlled || paired)
                            {
                                metrics?.RecordControlledOpportunityUnfulfilledInvalidated();
                                return;
                            }

                            continue;
                        }

                        // An earlier attacker may already have killed this source-grid target.
                        // Only surviving targets start a new encounter.
                        if (target.IsCreature)
                        {
                            metrics?.RecordCombatOpportunity(attacker.SpeciesId);
                            if (isCarnivoreHerbivoreInteraction)
                            {
                                metrics?.RecordHerbivoreEncounter(target.SpeciesId);
                            }

                            if (isPredatorPreyInteraction)
                            {
                                metrics?.RecordPredatorEncounter(attacker.SpeciesId);
                            }
                        }

                        var damage = useSplitCombatStats
                            ? attackerRules.DamageAmount
                            : attackerRules.AttackAmount;
                        var hasDirectionalBlock = hasTargetRules
                            && PatternReaches(source, targetX, targetY, targetRules.BlockPattern, x, y);
                        if (target.IsCreature && combatResolutionMode == SpeciesCombatResolutionMode.OpposedRoll)
                        {
                            // Opposed-roll combat is a universal creature-versus-creature
                            // resolution path. Directional block patterns may still describe
                            // authored defense coverage, but they do not decide whether dice
                            // are rolled; the target's block amount is always the modifier.
                            var attackRoll = random.Next(1, 21);
                            var blockRoll = random.Next(1, 21);
                            var attackModifier = useSplitCombatStats
                                ? attackerRules.AttackModifier
                                : attackerRules.AttackAmount;
                            var blockModifier = hasTargetRules ? targetRules.BlockAmount : 0;
                            var hit = DoesOpposedRollHit(
                                attackRoll,
                                attackModifier,
                                blockRoll,
                                blockModifier);
                            metrics?.RecordCombatRoll(
                                attacker.SpeciesId,
                                target.SpeciesId,
                                attackRoll,
                                attackModifier,
                                blockRoll,
                                blockModifier,
                                hit);
                            if (!hit)
                            {
                                damage = 0;
                            }
                        }
                        else if (hasDirectionalBlock)
                        {
                            damage = Math.Max(0, damage - targetRules.BlockAmount);
                        }

                        var currentAttacker = next.GetCell(x, y);
                        if (!currentAttacker.IsCreature || currentAttacker.SpeciesId != attacker.SpeciesId)
                        {
                            break;
                        }

                        if (target.IsPlantResource && !target.IsCreature && !target.IsMeatResource)
                        {
                            TryFeedOnPlant(
                                next,
                                targetX,
                                targetY,
                                x,
                                y,
                                currentAttacker,
                                attackerRules,
                                rules.TryGetValue(target.SpeciesId, out var foodRules)
                                    ? foodRules.EnergyValue
                                    : 1,
                                metrics);
                            break;
                        }

                        if (damage > 0 && currentTarget.IsCreature)
                        {
                            var remainingHealth = currentTarget.Health - damage;
                            metrics?.RecordCombatAttempt(
                                attacker.SpeciesId,
                                hit: damage > 0,
                                blocked: combatResolutionMode == SpeciesCombatResolutionMode.OpposedRoll
                                    && damage <= 0,
                                damageDealt: Math.Min(damage, currentTarget.Health),
                                lethal: remainingHealth <= 0);
                            metrics?.Record(
                                attacker.SpeciesId,
                                damageDealt: Math.Min(damage, currentTarget.Health));
                            if (remainingHealth > 0)
                            {
                                var toughHideWorked = metrics != null && attackerRules.Role == SpeciesRole.Carnivore
                                    && currentTarget.SpeciesId == metrics.MutationSpecies
                                    && metrics.MutationHealthBonus > 0f
                                    && targetRules != null
                                    && currentTarget.Health == targetRules.MaximumHealth
                                    && currentTarget.Health - metrics.MutationHealthBonus - damage <= 0f;
                                if (toughHideWorked)
                                    metrics.RecordMutationDecisiveFullHealthHit();
                                metrics?.RecordActionCue(toughHideWorked ? SimulationActionKind.ToughHide : SimulationActionKind.Hit,
                                    targetX, targetY, currentTarget, currentAttacker);
                                next.SetCell(targetX, targetY, currentTarget.WithEntity(
                                    currentTarget.SpeciesId,
                                    remainingHealth,
                                    currentTarget.Energy,
                                    currentTarget.Age,
                                    currentTarget.FoodEaten,
                                    currentTarget.FoodReserve,
                                    currentTarget.IsAlpha));
                            }
                            else
                            {
                                var carcass = MarkCreatureDead(
                                    next,
                                    targetX,
                                    targetY,
                                    metrics).WithoutEntity();
                                var carcassEnergy = rules.TryGetValue(currentTarget.SpeciesId, out var preyRules)
                                    ? preyRules.EnergyValue
                                    : 0;
                                next.SetCell(targetX, targetY, carcass.WithMeatResource(
                                    currentTarget.SpeciesId,
                                    carcassEnergy));
                            }

                            if (remainingHealth <= 0)
                            {
                                if (isCarnivoreHerbivoreInteraction)
                                {
                                    metrics?.RecordHerbivorePreyed(currentTarget.SpeciesId);
                                }

                                metrics?.RecordDeath(
                                    currentTarget,
                                    targetX,
                                    targetY,
                                    SpeciesDeathCause.Combat,
                                    attacker: currentAttacker);
                                metrics?.Record(attacker.SpeciesId, combatKills: 1);
                            }

                        }
                        else
                        {
                            if (currentTarget.IsCreature)
                            {
                                metrics?.RecordActionCue(SimulationActionKind.StoppedAttack, targetX, targetY, currentTarget, currentAttacker);
                                metrics?.RecordCombatAttempt(
                                    attacker.SpeciesId,
                                    hit: false,
                                    blocked: combatResolutionMode == SpeciesCombatResolutionMode.OpposedRoll,
                                    damageDealt: 0,
                                    lethal: false);
                            }
                        }

                        ApplyFoxAttackCooldown(next, x, y, experimentalOptions);

                        break;
                    }
                }
            }
        }

        internal static bool PassesEncounterChance(
            float chance,
            int seed,
            int attackerX,
            int attackerY,
            int targetX,
            int targetY)
        {
            if (chance >= 1f)
            {
                return true;
            }

            unchecked
            {
                // The step seed and encounter coordinates replay across runs; entity IDs are process-scoped.
                var hash = (uint)seed;
                hash = (hash ^ (uint)attackerX) * 16777619u;
                hash = (hash ^ (uint)attackerY) * 16777619u;
                hash = (hash ^ (uint)targetX) * 16777619u;
                hash = (hash ^ (uint)targetY) * 16777619u;
                return hash / (double)uint.MaxValue < chance;
            }
        }

        static bool IsFixedRateDiagnosticTick(int seed)
        {
            return seed % FixedRateDiagnosticPeriodTicks == 0;
        }

        static SpeciesPairedStepResult BuildPairedStepResult(
            Grid<SpeciesCell> baselineSource,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> baselineRules,
            Grid<SpeciesCell> blockPlusTwoSource,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> blockPlusTwoRules,
            int seed,
            int tick,
            IList<SpeciesPairedOpportunityObservation> opportunityObservations,
            out SpeciesAttackOpportunity? selectedOpportunity,
            out string pairedOpportunityId)
        {
            selectedOpportunity = null;
            pairedOpportunityId = null;
            if (!IsFixedRateDiagnosticTick(seed))
            {
                return new SpeciesPairedStepResult(
                    scheduled: false,
                    baselineValid: 0,
                    blockPlusTwoValid: 0,
                    commonValid: 0,
                    baselineOnly: 0,
                    blockPlusTwoOnly: 0,
                    baselineCandidateCount: 0,
                    blockPlusTwoCandidateCount: 0,
                    commonCandidateCount: 0,
                    pairedAttemptExecuted: false,
                    invalidated: false);
            }

            var baselineCandidates = EnumerateAttackOpportunities(baselineSource, baselineRules);
            var blockPlusTwoCandidates = EnumerateAttackOpportunities(blockPlusTwoSource, blockPlusTwoRules);
            var baselineOnly = new List<SpeciesAttackOpportunity>();
            var blockPlusTwoOnly = new List<SpeciesAttackOpportunity>();
            var common = SpeciesAttackOpportunity.Intersect(
                baselineCandidates,
                blockPlusTwoCandidates,
                baselineOnly,
                blockPlusTwoOnly);
            AppendOpportunityObservations(
                baselineSource,
                blockPlusTwoSource,
                baselineCandidates,
                blockPlusTwoCandidates,
                seed,
                tick,
                opportunityObservations);
            if (common.Count > 0)
            {
                selectedOpportunity = common[Math.Abs(seed / FixedRateDiagnosticPeriodTicks) % common.Count];
                pairedOpportunityId = selectedOpportunity.Value.Identity;
            }

            var hasBaselineCandidate = baselineCandidates.Count > 0;
            var hasBlockPlusTwoCandidate = blockPlusTwoCandidates.Count > 0;
            var hasCommonCandidate = common.Count > 0;
            return new SpeciesPairedStepResult(
                scheduled: true,
                baselineValid: hasBaselineCandidate ? 1 : 0,
                blockPlusTwoValid: hasBlockPlusTwoCandidate ? 1 : 0,
                commonValid: hasCommonCandidate ? 1 : 0,
                baselineOnly: hasBaselineCandidate && !hasCommonCandidate ? 1 : 0,
                blockPlusTwoOnly: hasBlockPlusTwoCandidate && !hasCommonCandidate ? 1 : 0,
                baselineCandidateCount: baselineCandidates.Count,
                blockPlusTwoCandidateCount: blockPlusTwoCandidates.Count,
                commonCandidateCount: common.Count,
                pairedAttemptExecuted: false,
                invalidated: false);
        }

        static void AppendOpportunityObservations(
            Grid<SpeciesCell> baselineSource,
            Grid<SpeciesCell> blockPlusTwoSource,
            IReadOnlyList<SpeciesAttackOpportunity> baselineCandidates,
            IReadOnlyList<SpeciesAttackOpportunity> blockPlusTwoCandidates,
            int seed,
            int tick,
            IList<SpeciesPairedOpportunityObservation> observations)
        {
            if (observations == null)
            {
                return;
            }

            var baselineSummary = CountOpportunityPopulation(baselineSource);
            var blockPlusTwoSummary = CountOpportunityPopulation(blockPlusTwoSource);
            var blockRemaining = new Dictionary<SpeciesAttackOpportunity, int>();
            foreach (var opportunity in blockPlusTwoCandidates)
            {
                blockRemaining.TryGetValue(opportunity, out var count);
                blockRemaining[opportunity] = count + 1;
            }

            var baselineOccurrences = new Dictionary<SpeciesAttackOpportunity, int>();
            foreach (var opportunity in baselineCandidates)
            {
                baselineOccurrences.TryGetValue(opportunity, out var occurrence);
                baselineOccurrences[opportunity] = occurrence + 1;
                blockRemaining.TryGetValue(opportunity, out var blockCount);
                var common = blockCount > 0;
                if (common)
                {
                    blockRemaining[opportunity] = blockCount - 1;
                }

                AddOpportunityObservation(
                    observations,
                    baselineSource,
                    blockPlusTwoSource,
                    baselineSummary,
                    blockPlusTwoSummary,
                    opportunity,
                    seed,
                    tick,
                    occurrence,
                    SpeciesOpportunityStrata.Classify(true, common));
            }

            foreach (var opportunity in blockPlusTwoCandidates)
            {
                blockRemaining.TryGetValue(opportunity, out var remaining);
                if (remaining <= 0)
                {
                    continue;
                }

                blockRemaining[opportunity] = remaining - 1;
                baselineOccurrences.TryGetValue(opportunity, out var occurrence);
                AddOpportunityObservation(
                    observations,
                    baselineSource,
                    blockPlusTwoSource,
                    baselineSummary,
                    blockPlusTwoSummary,
                    opportunity,
                    seed,
                    tick,
                    occurrence,
                    SpeciesOpportunityStrata.BlockOnly);
                baselineOccurrences[opportunity] = occurrence + 1;
            }
        }

        static void AddOpportunityObservation(
            IList<SpeciesPairedOpportunityObservation> observations,
            Grid<SpeciesCell> baselineSource,
            Grid<SpeciesCell> blockPlusTwoSource,
            OpportunityPopulationSummary baselineSummary,
            OpportunityPopulationSummary blockPlusTwoSummary,
            SpeciesAttackOpportunity opportunity,
            int seed,
            int tick,
            int occurrence,
            string stratum)
        {
            var baselineState = CaptureOpportunityState(
                baselineSource,
                baselineSummary,
                opportunity,
                stratum != SpeciesOpportunityStrata.BlockOnly);
            var blockPlusTwoState = CaptureOpportunityState(
                blockPlusTwoSource,
                blockPlusTwoSummary,
                opportunity,
                stratum != SpeciesOpportunityStrata.BaselineOnly);
            observations.Add(new SpeciesPairedOpportunityObservation
            {
                seed = seed,
                tick = tick,
                occurrence = occurrence,
                identity = opportunity.Identity,
                eventId = $"{tick}:{opportunity.Identity}:{occurrence}",
                stratum = stratum,
                baseline = baselineState,
                blockPlusTwo = blockPlusTwoState,
            });
        }

        static SpeciesOpportunityState CaptureOpportunityState(
            Grid<SpeciesCell> source,
            OpportunityPopulationSummary summary,
            SpeciesAttackOpportunity opportunity,
            bool present)
        {
            if (!present
                || !source.TryGetCell(opportunity.AttackerX, opportunity.AttackerY, out var attacker)
                || !source.TryGetCell(opportunity.TargetX, opportunity.TargetY, out var target))
            {
                return new SpeciesOpportunityState();
            }

            return new SpeciesOpportunityState
            {
                present = attacker.IsCreature && target.IsCreature,
                attackerSpecies = attacker.SpeciesId.Value,
                targetSpecies = target.SpeciesId.Value,
                attackerX = opportunity.AttackerX,
                attackerY = opportunity.AttackerY,
                targetX = opportunity.TargetX,
                targetY = opportunity.TargetY,
                attackerEntityId = attacker.EntityId,
                targetEntityId = target.EntityId,
                attackerHealth = attacker.Health,
                attackerEnergy = attacker.Energy,
                attackerAge = attacker.Age,
                attackerFoodReserve = attacker.FoodReserve,
                attackerIsAlpha = attacker.IsAlpha,
                attackerBehaviorState = attacker.BehaviorState.ToString(),
                targetHealth = target.Health,
                targetEnergy = target.Energy,
                targetAge = target.Age,
                targetFoodReserve = target.FoodReserve,
                targetIsAlpha = target.IsAlpha,
                terrainId = attacker.TerrainId.Value,
                terrainEnergy = attacker.TerrainEnergy,
                rabbitPopulation = summary.RabbitPopulation,
                foxPopulation = summary.FoxPopulation,
                plantPopulation = summary.PlantPopulation,
                localRabbitDensity = CountLocalSpecies(source, opportunity.AttackerX, opportunity.AttackerY, "rabbit"),
                localFoxDensity = CountLocalSpecies(source, opportunity.AttackerX, opportunity.AttackerY, "fox"),
                localPlantResourceDensity = CountLocalPlantResources(source, opportunity.AttackerX, opportunity.AttackerY),
            };
        }

        readonly struct OpportunityPopulationSummary
        {
            public OpportunityPopulationSummary(int rabbitPopulation, int foxPopulation, int plantPopulation)
            {
                RabbitPopulation = rabbitPopulation;
                FoxPopulation = foxPopulation;
                PlantPopulation = plantPopulation;
            }

            public int RabbitPopulation { get; }
            public int FoxPopulation { get; }
            public int PlantPopulation { get; }
        }

        static OpportunityPopulationSummary CountOpportunityPopulation(Grid<SpeciesCell> source)
        {
            var rabbit = 0;
            var fox = 0;
            var plant = 0;
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var cell = source.GetCell(x, y);
                    if (cell.IsCreature && string.Equals(cell.SpeciesId.Value, "rabbit", StringComparison.Ordinal))
                    {
                        rabbit++;
                    }
                    else if (cell.IsCreature && string.Equals(cell.SpeciesId.Value, "fox", StringComparison.Ordinal))
                    {
                        fox++;
                    }

                    if (cell.IsPlantResource)
                    {
                        plant++;
                    }
                }
            }

            return new OpportunityPopulationSummary(rabbit, fox, plant);
        }

        static int CountLocalSpecies(Grid<SpeciesCell> source, int centerX, int centerY, string species)
        {
            var center = source.GetCell(centerX, centerY);
            var count = center.IsCreature && string.Equals(center.SpeciesId.Value, species, StringComparison.Ordinal) ? 1 : 0;
            foreach (var offset in source.GetPattern(centerX, centerY, NearbyPattern).Offsets)
                if (source.TryGetCellAtOffset(centerX, centerY, offset, out var cell)
                    && cell.IsCreature && string.Equals(cell.SpeciesId.Value, species, StringComparison.Ordinal)) count++;
            return count;
        }

        static int CountLocalPlantResources(Grid<SpeciesCell> source, int centerX, int centerY)
        {
            var count = source.GetCell(centerX, centerY).IsPlantResource ? 1 : 0;
            foreach (var offset in source.GetPattern(centerX, centerY, NearbyPattern).Offsets)
                if (source.TryGetCellAtOffset(centerX, centerY, offset, out var cell) && cell.IsPlantResource) count++;
            return count;
        }

        static IReadOnlyList<SpeciesAttackOpportunity> EnumerateAttackOpportunities(
            Grid<SpeciesCell> source,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules)
        {
            var candidates = new List<SpeciesAttackOpportunity>();
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var attacker = source.GetCell(x, y);
                    if (!attacker.IsCreature
                        || !rules.TryGetValue(attacker.SpeciesId, out var attackerRules)
                        || attackerRules.AttackAmount <= 0
                        || !attackerRules.DietTargetId.HasValue)
                    {
                        continue;
                    }

                    foreach (var offset in source.GetPattern(x, y, attackerRules.AttackPattern).Offsets)
                    {
                        var candidateXResolved = source.TryResolveOffset(x, y, offset, out var candidateX, out var candidateY);
                        if (!candidateXResolved
                            || !source.TryGetCell(candidateX, candidateY, out var candidate)
                            || !candidate.IsCreature
                            || !SpeciesPerception.IsDietTarget(
                                candidate,
                                attackerRules.DietTargetId.Value))
                        {
                            continue;
                        }

                        candidates.Add(new SpeciesAttackOpportunity(
                            attacker.SpeciesId,
                            x,
                            y,
                            candidate.SpeciesId,
                            candidateX,
                            candidateY,
                            offset));
                    }
                }
            }

            return candidates;
        }

        static bool IsOpportunityValidForAttack(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            SpeciesAttackOpportunity opportunity)
        {
            if (!source.TryGetCell(opportunity.AttackerX, opportunity.AttackerY, out var attacker)
                || !attacker.IsCreature
                || attacker.SpeciesId != opportunity.AttackerSpecies
                || !next.TryGetCell(opportunity.AttackerX, opportunity.AttackerY, out var currentAttacker)
                || !currentAttacker.IsCreature
                || currentAttacker.SpeciesId != opportunity.AttackerSpecies
                || !source.TryGetCell(opportunity.TargetX, opportunity.TargetY, out var target)
                || !target.IsCreature
                || target.SpeciesId != opportunity.TargetSpecies
                || !rules.TryGetValue(opportunity.AttackerSpecies, out var attackerRules)
                || !attackerRules.DietTargetId.HasValue
                || !SpeciesPerception.IsDietTarget(target, attackerRules.DietTargetId.Value)
                || !next.TryGetCell(opportunity.TargetX, opportunity.TargetY, out var currentTarget)
                || !currentTarget.IsCreature
                || !rules.ContainsKey(opportunity.TargetSpecies))
            {
                return false;
            }

            foreach (var offset in source.GetPattern(opportunity.AttackerX, opportunity.AttackerY, attackerRules.AttackPattern).Offsets)
            {
                var candidateXResolved = source.TryResolveOffset(opportunity.AttackerX, opportunity.AttackerY, offset, out var candidateX, out var candidateY);
                if (offset == opportunity.Offset
                    && candidateXResolved
                    && candidateX == opportunity.TargetX && candidateY == opportunity.TargetY)
                {
                    return true;
                }
            }

            return false;
        }

        static bool TryFindControlledOpportunity(
            Grid<SpeciesCell> source,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            int seed,
            out int attackerX,
            out int attackerY,
            out int targetX,
            out int targetY)
        {
            var candidates = EnumerateAttackOpportunities(source, rules);

            if (candidates.Count > 0)
            {
                var selected = candidates[Math.Abs(seed / FixedRateDiagnosticPeriodTicks) % candidates.Count];
                attackerX = selected.AttackerX;
                attackerY = selected.AttackerY;
                targetX = selected.TargetX;
                targetY = selected.TargetY;
                return true;
            }

            attackerX = -1;
            attackerY = -1;
            targetX = -1;
            targetY = -1;
            return false;
        }

        static bool TryFindMateTargetAnywhere(
            Grid<SpeciesCell> cells,
            int x,
            int y,
            SpeciesId species,
            System.Random random,
            out SpeciesPerceivedTarget target,
            Predicate<SpeciesCell> eligibleMate)
        {
            var bestDistance = int.MaxValue;
            target = default;
            for (var targetY = 0; targetY < cells.Height; targetY++)
            {
                for (var targetX = 0; targetX < cells.Width; targetX++)
                {
                    if (targetX == x && targetY == y)
                    {
                        continue;
                    }

                    if (!cells.IsPlayableCell(targetX, targetY)) continue;
                    var candidate = cells.GetCell(targetX, targetY);
                    if (!candidate.IsCreature
                        || candidate.SpeciesId != species
                        || (eligibleMate != null && !eligibleMate(candidate))
                        || candidate.ReproductionCooldownTicksRemaining > 0
                        || candidate.PendingLitterSize > 0)
                    {
                        continue;
                    }

                    var distance = cells.GetDistance(x, y, targetX, targetY);
                    if (distance < bestDistance
                        || (distance == bestDistance && random.Next(2) == 0))
                    {
                        bestDistance = distance;
                        target = new SpeciesPerceivedTarget(
                            SpeciesMovementIntent.Mate,
                            new Vector2Int(targetX, targetY),
                            candidate);
                    }
                }
            }

            return bestDistance != int.MaxValue;
        }

        static void ResolveMovement(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            CreatureProgression creatureProgression,
            int seed)
        {
            var moved = new bool[source.StorageCount];
            var claimed = new bool[source.StorageCount];
            var plantEnergyValue = GetFirstPlantEnergyValue(rules);
            var processingOrder = CreateShuffledIndices(source.StorageCount, random);
            var needs = creatureProgression?.Needs;
            Func<int, int, bool> isCovered = needs == null ? null : needs.IsCovered;

            for (var orderIndex = 0; orderIndex < processingOrder.Length; orderIndex++)
            {
                var sourceIndex = processingOrder[orderIndex];
                var x = sourceIndex % source.Width;
                var y = sourceIndex / source.Width;
                if (!source.IsPlayableCell(x, y)) continue;
                var sourceCell = source.GetCell(x, y);
                var currentCell = next.GetCell(x, y);
                if (moved[sourceIndex]
                    || !sourceCell.IsCreature
                    || !currentCell.IsCreature
                    || !rules.TryGetValue(sourceCell.SpeciesId, out var speciesRules)
                    || currentCell.SpeciesId != sourceCell.SpeciesId)
                {
                    continue;
                }

                if (creatureProgression != null && currentCell.SpeciesId == creatureProgression.Species)
                    speciesRules = creatureProgression.GetMovementRules(currentCell, speciesRules);

                var rabbitCourtship = creatureProgression?.UsesRabbitCourtship(currentCell.SpeciesId) == true;
                var canSeekMate = !rabbitCourtship || creatureProgression.CanSeekRabbitMate(currentCell);
                Predicate<SpeciesCell> eligibleMate = rabbitCourtship
                    ? candidate => creatureProgression.CanPair(currentCell.EntityId, candidate.EntityId)
                        && creatureProgression.CanSeekRabbitMate(candidate)
                        && CanSeekMate(candidate, speciesRules)
                    : null;

                if (needs?.HasCover == true
                    && currentCell.BehaviorState is SpeciesBehaviorState.Resting or SpeciesBehaviorState.Sleeping
                    && sourceCell.BehaviorState != currentCell.BehaviorState && !needs.IsCovered(x, y)
                    && SpeciesNavigation.TryFindCoverStep(source, new Vector2Int(x, y), speciesRules.MovementPattern,
                        needs, random, out var coverStep)
                    && TryMoveForSurvival(source, next, x, y, currentCell, speciesRules, coverStep,
                        SpeciesBehaviorState.SeekingCover, plantEnergyValue, moved, claimed, metrics))
                    continue;

                if (needs?.HasCover == true && currentCell.BehaviorState == SpeciesBehaviorState.Drinking
                    && currentCell.BehaviorStateTicks == 1 && !needs.IsCovered(x, y)
                    && !needs.Get(currentCell.EntityId).IsDehydrated
                    && SpeciesNavigation.TryFindShoreStep(source, new Vector2Int(x, y), speciesRules.MovementPattern,
                        needs, preferCover: true, random, out var shelteredShoreStep)
                    && TryMoveForSurvival(source, next, x, y, currentCell, speciesRules, shelteredShoreStep,
                        SpeciesBehaviorState.SeekingWater, plantEnergyValue, moved, claimed, metrics))
                    continue;

                if (currentCell.BehaviorState is SpeciesBehaviorState.Drinking or SpeciesBehaviorState.Resting
                    || (needs != null && currentCell.BehaviorState == SpeciesBehaviorState.Sleeping))
                    continue;

                if (currentCell.BehaviorState == SpeciesBehaviorState.SeekingWater
                    && needs != null
                    && SpeciesNavigation.TryFindShoreStep(source, new Vector2Int(x, y), speciesRules.MovementPattern,
                        needs, preferCover: !needs.Get(currentCell.EntityId).IsDehydrated, random, out var shoreStep))
                {
                    if (TryMoveTo(source, next, x, y, currentCell, speciesRules, shoreStep.x, shoreStep.y,
                        plantEnergyValue, moved, claimed, metrics, feedOnDietTarget: false,
                        allowOvercrowdedDestination: true))
                        continue;
                }
                if (currentCell.BehaviorState == SpeciesBehaviorState.SeekingWater)
                    canSeekMate = false;

                if (speciesRules.TryGetBehaviorStateRule(currentCell.BehaviorState, out var behaviorStateRule)
                    && behaviorStateRule.StopsMovement)
                {
                    moved[sourceIndex] = true;
                    continue;
                }

                if (TryResolveVisionMovement(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    rules,
                    plantEnergyValue,
                    moved,
                    claimed,
                    random,
                    metrics,
                    seed,
                    creatureProgression?.GetPursuedPrey(currentCell.EntityId) ?? 0,
                    canSeekMate,
                    eligibleMate,
                    isCovered))
                {
                    continue;
                }

                if (speciesRules.ForagesUntilFull
                    && canSeekMate
                    && CanSeekMate(currentCell, speciesRules)
                    && TryFindMateTargetAnywhere(
                        source,
                        x,
                        y,
                        currentCell.SpeciesId,
                        random,
                        out var mateTarget,
                        eligibleMate)
                    && TryMoveTowardPerceivedTarget(
                        source,
                        next,
                        x,
                        y,
                        currentCell,
                        speciesRules,
                        mateTarget,
                        plantEnergyValue,
                        moved,
                        claimed,
                        random,
                        metrics))
                {
                    continue;
                }

                if (ShouldForage(currentCell, speciesRules)
                    && TryMove(
                        source,
                        next,
                        x,
                        y,
                        currentCell,
                        speciesRules,
                        speciesRules.DietPattern,
                        plantEnergyValue,
                        requireDietTarget: true,
                        moved,
                        claimed,
                        random,
                        metrics))
                {
                    continue;
                }

                if (speciesRules.ReproductionNeighborCount > 0
                    && canSeekMate
                    && HasReproductionEnergy(currentCell, speciesRules)
                    && CountPatternSpeciesNeighbors(
                        source,
                        x,
                        y,
                        sourceCell.SpeciesId,
                        speciesRules.ReproductionPattern,
                        excludeX: -1,
                        excludeY: -1) < speciesRules.ReproductionNeighborCount
                    && TryMoveTowardMate(
                        source,
                        next,
                        x,
                        y,
                        currentCell,
                        speciesRules,
                        moved,
                        claimed,
                        random,
                        metrics,
                        eligibleMate))
                {
                    continue;
                }

                TryMove(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    speciesRules.MovementPattern,
                    plantEnergyValue,
                    requireDietTarget: false,
                    moved,
                    claimed,
                    random,
                    metrics,
                    allowCrowdingDispersal: true);
            }
        }

        static bool CanMoveThisTick(SpeciesCell creature, float movementSpeed, float terrainCost)
        {
            var ticksSinceStep = creature.Age - creature.LastMovementAge;
            var workRequired = (double)OneTickMovementSpeed * terrainCost;
            const double floatRoundingTolerance = 1e-7;
            return ticksSinceStep > 0 && ticksSinceStep * (double)movementSpeed >= workRequired * (1d - floatRoundingTolerance);
        }

        static bool TryMove(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules speciesRules,
            GridPattern pattern,
            int plantEnergyValue,
            bool requireDietTarget,
            bool[] moved,
            bool[] claimed,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            bool allowCrowdingDispersal = false)
        {
            pattern = source.GetPattern(x, y, pattern);
            var bestX = -1;
            var bestY = -1;
            var bestCrowding = int.MaxValue;
            var isCrowdedRabbit = allowCrowdingDispersal
                && cell.SpeciesId == RabbitSpeciesId
                && IsOvercrowded(source, x, y, cell.SpeciesId, speciesRules);
            var currentCrowding = isCrowdedRabbit
                ? CountNearbySpecies(source, x, y, cell.SpeciesId, excludeX: -1, excludeY: -1)
                : -1;

            var startOffset = pattern.Count == 0 ? 0 : random.Next(pattern.Count);
            for (var offsetIndex = 0; offsetIndex < pattern.Count; offsetIndex++)
            {
                var offset = pattern.Offsets[(startOffset + offsetIndex) % pattern.Count];
                if (!requireDietTarget && !SpeciesNavigation.IsStepOffset(offset))
                {
                    continue;
                }

                var targetXResolved = source.TryResolveOffset(x, y, offset, out var targetX, out var targetY);
                if (!targetXResolved)
                {
                    continue;
                }

                var targetIndex = GetIndex(source, targetX, targetY);
                if (claimed[targetIndex])
                {
                    continue;
                }

                var sourceTarget = source.GetCell(targetX, targetY);
                if (!sourceTarget.IsPassable)
                {
                    continue;
                }

                var isDietTarget = speciesRules.DietTargetId.HasValue
                    && SpeciesPerception.IsDietTarget(sourceTarget, speciesRules.DietTargetId.Value);
                if (requireDietTarget && !isDietTarget)
                {
                    continue;
                }

                var nextTarget = next.GetCell(targetX, targetY);
                if (nextTarget.IsCreature && !isDietTarget)
                {
                    continue;
                }

                if (isDietTarget && sourceTarget.IsCreature)
                {
                    continue;
                }

                if (requireDietTarget)
                {
                    bestX = targetX;
                    bestY = targetY;
                    break;
                }

                var crowding = CountNearbySpecies(source, targetX, targetY, cell.SpeciesId, x, y);
                if (speciesRules.MaxReproductionGroupSize > 0
                    && crowding + 1 > speciesRules.MaxReproductionGroupSize
                    && (!isCrowdedRabbit || crowding >= currentCrowding))
                {
                    continue;
                }

                if (crowding < bestCrowding)
                {
                    bestX = targetX;
                    bestY = targetY;
                    bestCrowding = crowding;
                }
            }

            if (bestX < 0)
            {
                return false;
            }

            return TryMoveTo(
                source,
                next,
                x,
                y,
                cell,
                speciesRules,
                bestX,
                bestY,
                plantEnergyValue,
                moved,
                claimed,
                metrics,
                allowOvercrowdedDestination: isCrowdedRabbit);
        }

        static bool TryMoveForSurvival(Grid<SpeciesCell> source, Grid<SpeciesCell> next, int x, int y,
            SpeciesCell cell, SpeciesRules rules, Vector2Int step, SpeciesBehaviorState action, int plantEnergyValue,
            bool[] moved, bool[] claimed, SpeciesSimulationMetrics metrics)
        {
            var moving = cell.WithBehaviorState(action, 1);
            if (!TryMoveTo(source, next, x, y, moving, rules, step.x, step.y, plantEnergyValue, moved,
                claimed, metrics, feedOnDietTarget: false, allowOvercrowdedDestination: true))
                return false;
            if (next.GetCell(x, y).EntityId == cell.EntityId)
                next.SetCell(x, y, moving);
            return true;
        }

        static bool TryResolveVisionMovement(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell currentCell,
            SpeciesRules speciesRules,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            int plantEnergyValue,
            bool[] moved,
            bool[] claimed,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            int seed,
            long pursuedPreyId,
            bool maySeekMate,
            Predicate<SpeciesCell> eligibleMate,
            Func<int, int, bool> isCovered)
        {
            var isThreatened = currentCell.BehaviorState == SpeciesBehaviorState.Threatened;
            var isHunting = currentCell.BehaviorState == SpeciesBehaviorState.Hunting;
            if (!isThreatened && !isHunting)
            {
                return false;
            }

            if (speciesRules.Awareness.VisionRange + speciesRules.Awareness.PredatorDetectionRangeBonus <= 0
                && !currentCell.ScentMemory.IsActive)
            {
                return false;
            }

            if (isThreatened
                && SpeciesPerception.TryFindThreatTarget(
                    source,
                    x,
                    y,
                    currentCell.SpeciesId,
                    rules,
                    random,
                    out var threatTarget))
            {
                if (TryMoveAwayFromThreat(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    threatTarget,
                    plantEnergyValue,
                    moved,
                    claimed,
                    random,
                    metrics))
                {
                    return true;
                }

                moved[GetIndex(source, x, y)] = true;
                return true;
            }

            var foodTarget = default(SpeciesPerceivedTarget);
            var hasFood = ShouldForage(currentCell, speciesRules)
                && SpeciesPerception.TryFindFoodTarget(source, x, y, speciesRules, random, out foodTarget,
                    rules, seed, metrics, pursuedPreyId, isCovered);
            var trackedFoodTarget = default(SpeciesPerceivedTarget);
            var hasTrackedFood = !hasFood
                && ShouldForage(currentCell, speciesRules)
                && SpeciesPerception.TryFindTrackedFoodTarget(
                    source,
                    currentCell,
                    speciesRules,
                    out trackedFoodTarget);
            var scentTarget = default(SpeciesPerceivedTarget);
            var hasScentTarget = !hasFood
                && ShouldForage(currentCell, speciesRules)
                && SpeciesPerception.TryFindScentMemoryTarget(
                    source, currentCell.ScentMemory, out scentTarget);
            var canSeekMate = maySeekMate && CanSeekMate(currentCell, speciesRules)
                && CountPatternSpeciesNeighbors(
                    source,
                    x,
                    y,
                    currentCell.SpeciesId,
                    speciesRules.ReproductionPattern,
                    excludeX: -1,
                    excludeY: -1) < speciesRules.ReproductionNeighborCount;
            var mateTarget = default(SpeciesPerceivedTarget);
            var hasMate = canSeekMate
                && SpeciesPerception.TryFindMateTarget(
                    source,
                    x,
                    y,
                    currentCell.SpeciesId,
                    speciesRules,
                    random,
                    out mateTarget,
                    eligibleMate)
                && CanSeekMate(mateTarget.Cell, speciesRules)
                && mateTarget.Cell.ReproductionCooldownTicksRemaining <= 0;
            var prioritizeMate = hasMate
                && speciesRules.Awareness.Intelligence > 0
                && !(speciesRules.ForageThresholdFraction > 0f
                    && ShouldForage(currentCell, speciesRules)
                    && (hasFood || hasTrackedFood || hasScentTarget));

            if (prioritizeMate
                && TryMoveTowardPerceivedTarget(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    mateTarget,
                    plantEnergyValue,
                    moved,
                    claimed,
                    random,
                    metrics))
            {
                return true;
            }

            if (hasFood
                && TryMoveTowardPerceivedTarget(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    foodTarget,
                    plantEnergyValue,
                    moved,
                    claimed,
                    random,
                    metrics))
            {
                return true;
            }

            if (hasScentTarget
                && TryMoveTowardPerceivedTarget(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    scentTarget,
                    plantEnergyValue,
                    moved,
                    claimed,
                    random,
                    metrics))
            {
                metrics?.Record(currentCell.SpeciesId, scentPursuitDecisions: 1);
                return true;
            }

            if (hasTrackedFood
                && TryMoveTowardPerceivedTarget(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    trackedFoodTarget,
                    plantEnergyValue,
                    moved,
                    claimed,
                    random,
                    metrics))
            {
                return true;
            }

            return !prioritizeMate
                && hasMate
                && TryMoveTowardPerceivedTarget(
                    source,
                    next,
                    x,
                    y,
                    currentCell,
                    speciesRules,
                    mateTarget,
                    plantEnergyValue,
                    moved,
                    claimed,
                    random,
                    metrics);
        }

        static bool TryMoveAwayFromThreat(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules speciesRules,
            SpeciesPerceivedTarget threat,
            int plantEnergyValue,
            bool[] moved,
            bool[] claimed,
            System.Random random,
            SpeciesSimulationMetrics metrics)
        {
            var currentDistance = source.GetDistance(x, y, threat.Location.x, threat.Location.y);
            var bestDistance = currentDistance;
            var bestX = -1;
            var bestY = -1;
            var movementPattern = source.GetPattern(x, y, speciesRules.MovementPattern);
            var startOffset = movementPattern.Count == 0
                ? 0
                : random.Next(movementPattern.Count);
            for (var offsetIndex = 0; offsetIndex < movementPattern.Count; offsetIndex++)
            {
                var offset = movementPattern.Offsets[
                    (startOffset + offsetIndex) % movementPattern.Count];
                if (!SpeciesNavigation.IsStepOffset(offset))
                {
                    continue;
                }

                var targetXResolved = source.TryResolveOffset(x, y, offset, out var targetX, out var targetY);
                if (!targetXResolved
                    || claimed[GetIndex(source, targetX, targetY)])
                {
                    continue;
                }

                var target = source.GetCell(targetX, targetY);
                if (!target.IsPassable || target.IsCreature)
                {
                    continue;
                }

                var distance = source.GetDistance(targetX, targetY, threat.Location.x, threat.Location.y);
                if (distance > bestDistance)
                {
                    bestDistance = distance;
                    bestX = targetX;
                    bestY = targetY;
                }
            }

            return bestX >= 0
                && TryMoveTo(
                    source,
                    next,
                    x,
                    y,
                    cell,
                    speciesRules,
                    bestX,
                    bestY,
                    plantEnergyValue,
                    moved,
                    claimed,
                    metrics,
                    feedOnDietTarget: false);
        }

        static bool TryMoveTowardPerceivedTarget(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules speciesRules,
            SpeciesPerceivedTarget target,
            int plantEnergyValue,
            bool[] moved,
            bool[] claimed,
            System.Random random,
            SpeciesSimulationMetrics metrics)
        {
            var interactionPattern = target.Intent == SpeciesMovementIntent.Mate
                ? speciesRules.ReproductionPattern
                : target.Cell.IsCreature
                    ? speciesRules.AttackPattern
                    : speciesRules.DietPattern;
            if (!SpeciesNavigation.TryFindNextStep(
                source,
                new Vector2Int(x, y),
                target.Location,
                speciesRules.MovementPattern,
                interactionPattern,
                random,
                out var nextStep))
            {
                return false;
            }

            return TryMoveTo(
                source,
                next,
                x,
                y,
                cell,
                speciesRules,
                nextStep.x,
                nextStep.y,
                plantEnergyValue,
                moved,
                claimed,
                metrics,
                feedOnDietTarget: !speciesRules.ForagesUntilFull
                    || target.Intent != SpeciesMovementIntent.Mate);
        }

        static bool TryMoveTo(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules speciesRules,
            int targetX,
            int targetY,
            int plantEnergyValue,
            bool[] moved,
            bool[] claimed,
            SpeciesSimulationMetrics metrics,
            bool feedOnDietTarget = true,
            bool allowOvercrowdedDestination = false)
        {
            if (!source.TryResolveCoordinates(ref targetX, ref targetY))
            {
                return false;
            }

            var targetIndex = GetIndex(source, targetX, targetY);
            var sourceTarget = source.GetCell(targetX, targetY);
            var currentTarget = next.GetCell(targetX, targetY);
            if (claimed[targetIndex]
                || !sourceTarget.IsPassable
                || sourceTarget.IsCreature
                || currentTarget.IsCreature)
            {
                return false;
            }

            if (speciesRules.DietTargetId.HasValue
                && feedOnDietTarget
                && SpeciesPerception.IsDietTarget(sourceTarget, speciesRules.DietTargetId.Value))
            {
                if (ShouldForage(cell, speciesRules))
                {
                    var fed = sourceTarget.IsMeatResource
                        ? TryFeedOnMeat(next, targetX, targetY, x, y, cell, speciesRules, metrics)
                        : TryFeedOnPlant(next, targetX, targetY, x, y, cell, speciesRules, plantEnergyValue, metrics);
                    if (!fed)
                    {
                        return false;
                    }

                    moved[GetIndex(source, x, y)] = true;
                    return true;
                }
            }

            if (sourceTarget.IsMeatResource)
            {
                return false;
            }

            var movementSpeed = speciesRules.MovementSpeed
                + (speciesRules.IsStarving(cell.Energy) ? speciesRules.StarvingMovementSpeedBonus : 0f)
                + (IsThreatenedState(cell.BehaviorState)
                    ? speciesRules.FleeMovementSpeedBonus
                    : 0f);
            if (!CanMoveThisTick(cell, movementSpeed, sourceTarget.MovementCost))
            {
                moved[GetIndex(source, x, y)] = true;
                return true;
            }

            var crowding = CountNearbySpecies(source, targetX, targetY, cell.SpeciesId, x, y);
            if (!allowOvercrowdedDestination
                && speciesRules.MaxReproductionGroupSize > 0
                && crowding + 1 > speciesRules.MaxReproductionGroupSize)
            {
                return false;
            }

            next.SetCell(x, y, LeaveMovementScent(
                source.GetCell(x, y).WithoutEntity()
                    .WithScentMarker(next.GetCell(x, y).ScentMarker),
                cell));
            var movedCell = currentTarget.WithEntity(
                cell.SpeciesId,
                cell.Health,
                cell.Energy,
                cell.Age,
                cell.FoodEaten,
                cell.FoodReserve,
                cell.IsAlpha,
                entityId: cell.EntityId,
                energyRemainder: cell.EnergyRemainder,
                crowdingEnergyRemainder: cell.CrowdingEnergyRemainder,
                reproductionCooldownTicksRemaining: cell.ReproductionCooldownTicksRemaining,
                lastMovementAge: cell.Age)
                .WithGestation(cell.Gestation)
                .WithScentMemory(cell.ScentMemory);
            if (cell.TrackingTargetEntityId > 0 && cell.TrackingTicksRemaining > 0)
            {
                movedCell = movedCell.WithTrackingTarget(
                    cell.TrackingTargetEntityId,
                    cell.TrackingTargetX,
                    cell.TrackingTargetY,
                    cell.TrackingTicksRemaining);
            }

            if (cell.SpeciesId == RabbitSpeciesId && !movedCell.ScentMarker.IsDropping)
            {
                movedCell = movedCell.WithScentMarker(new SpeciesScentMarker(
                    cell.SpeciesId,
                    cell.EntityId,
                    SpeciesPerception.BaseScentDurationTicks,
                    isDropping: false));
            }

            next.SetCell(targetX, targetY, movedCell
                .WithForageReservePhase(cell.ForagePhase)
                .WithBehaviorState(cell.BehaviorState, cell.BehaviorStateTicks));
            moved[GetIndex(source, x, y)] = true;
            moved[targetIndex] = true;
            claimed[targetIndex] = true;
            metrics?.Record(cell.SpeciesId, movementSteps: 1);
            return true;
        }

        static SpeciesCell LeaveMovementScent(SpeciesCell vacated, SpeciesCell mover)
        {
            if (mover.SpeciesId != RabbitSpeciesId || vacated.ScentMarker.IsDropping)
            {
                return vacated;
            }

            return vacated.WithScentMarker(new SpeciesScentMarker(
                mover.SpeciesId,
                mover.EntityId,
                SpeciesPerception.BaseScentDurationTicks,
                isDropping: false));
        }

        static bool IsThreatenedState(SpeciesBehaviorState state)
        {
            return state == SpeciesBehaviorState.Threatened;
        }

        static bool TryMoveTowardMate(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules speciesRules,
            bool[] moved,
            bool[] claimed,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            Predicate<SpeciesCell> eligibleMate)
        {
            if (!CanSeekMate(cell, speciesRules))
            {
                return false;
            }

            var pattern = source.GetPattern(x, y, speciesRules.MovementPattern);
            var startOffset = pattern.Count == 0 ? 0 : random.Next(pattern.Count);
            for (var offsetIndex = 0; offsetIndex < pattern.Count; offsetIndex++)
            {
                var offset = pattern.Offsets[(startOffset + offsetIndex) % pattern.Count];
                if (!SpeciesNavigation.IsStepOffset(offset))
                {
                    continue;
                }

                var targetXResolved = source.TryResolveOffset(x, y, offset, out var targetX, out var targetY);
                if (!targetXResolved)
                {
                    continue;
                }

                var targetIndex = GetIndex(source, targetX, targetY);
                var target = source.GetCell(targetX, targetY);
                if (claimed[targetIndex]
                    || !target.IsPassable
                    || target.IsCreature
                    || next.GetCell(targetX, targetY).IsCreature)
                {
                    continue;
                }

                var sameSpeciesNeighbors = CountPatternSpeciesNeighbors(
                    source,
                    targetX,
                    targetY,
                    cell.SpeciesId,
                    speciesRules.ReproductionPattern,
                    excludeX: x,
                    excludeY: y);
                if (sameSpeciesNeighbors < speciesRules.ReproductionNeighborCount
                    || (speciesRules.MaxReproductionGroupSize > 0
                        && sameSpeciesNeighbors + 1 > speciesRules.MaxReproductionGroupSize))
                {
                    continue;
                }

                var hasReadyMate = false;
                foreach (var reproductionOffset in source.GetPattern(targetX, targetY, speciesRules.ReproductionPattern).Offsets)
                {
                    var neighborXResolved = source.TryResolveOffset(targetX, targetY, reproductionOffset, out var neighborX, out var neighborY);
                    if (!neighborXResolved
                        || (neighborX == x && neighborY == y))
                    {
                        continue;
                    }

                    if (!source.TryGetCell(
                            neighborX,
                            neighborY,
                            out var neighbor)
                        || !neighbor.IsCreature
                        || neighbor.SpeciesId != cell.SpeciesId
                        || (eligibleMate != null && !eligibleMate(neighbor))
                        || !CanSeekMate(neighbor, speciesRules))
                    {
                        continue;
                    }

                    hasReadyMate = true;
                    break;
                }

                if (!hasReadyMate)
                {
                    continue;
                }

                if (!CanMoveThisTick(cell, speciesRules.MovementSpeed, target.MovementCost))
                {
                    moved[GetIndex(source, x, y)] = true;
                    return true;
                }

                next.SetCell(x, y, LeaveMovementScent(
                    source.GetCell(x, y).WithoutEntity()
                        .WithScentMarker(next.GetCell(x, y).ScentMarker),
                    cell));
                var movedCell = next.GetCell(targetX, targetY).WithEntity(
                    cell.SpeciesId,
                    cell.Health,
                    cell.Energy,
                    cell.Age,
                    cell.FoodEaten,
                    cell.FoodReserve,
                    cell.IsAlpha,
                    entityId: cell.EntityId,
                    energyRemainder: cell.EnergyRemainder,
                    crowdingEnergyRemainder: cell.CrowdingEnergyRemainder,
                    reproductionCooldownTicksRemaining: cell.ReproductionCooldownTicksRemaining,
                    lastMovementAge: cell.Age)
                    .WithGestation(cell.Gestation)
                    .WithScentMemory(cell.ScentMemory)
                    .WithForageReservePhase(cell.ForagePhase)
                    .WithBehaviorState(cell.BehaviorState, cell.BehaviorStateTicks);
                if (cell.SpeciesId == RabbitSpeciesId && !movedCell.ScentMarker.IsDropping)
                {
                    movedCell = movedCell.WithScentMarker(new SpeciesScentMarker(
                        cell.SpeciesId,
                        cell.EntityId,
                        SpeciesPerception.BaseScentDurationTicks,
                        isDropping: false));
                }

                next.SetCell(targetX, targetY, movedCell);
                moved[GetIndex(source, x, y)] = true;
                moved[targetIndex] = true;
                claimed[targetIndex] = true;
                metrics?.Record(cell.SpeciesId, movementSteps: 1);
                return true;
            }

            return false;
        }

        static void ResolveAttackCooldowns(
            Grid<SpeciesCell> next,
            SpeciesExperimentalOptions experimentalOptions)
        {
            if (experimentalOptions == null || !experimentalOptions.HasFoxAttackCooldown)
            {
                return;
            }

            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (cell.IsCreature
                        && cell.SpeciesId == FoxSpeciesId
                        && cell.AttackCooldownTicksRemaining > 0)
                    {
                        next.SetCell(x, y, cell.WithAttackCooldown(
                            cell.AttackCooldownTicksRemaining - 1));
                    }
                }
            }
        }

        static void ResolveReproductionCooldowns(Grid<SpeciesCell> next)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (cell.IsCreature && cell.ReproductionCooldownTicksRemaining > 0)
                    {
                        next.SetCell(x, y, cell.WithReproductionCooldown(
                            cell.ReproductionCooldownTicksRemaining - 1));
                    }
                }
            }
        }

        static void ResolveGestationTimers(Grid<SpeciesCell> next)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (cell.IsCreature && cell.GestationTicksRemaining > 0)
                    {
                        next.SetCell(x, y, cell.WithGestation(cell.Gestation.Advance()));
                    }
                }
            }
        }

        static void ApplyFoxAttackCooldown(
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesExperimentalOptions experimentalOptions)
        {
            if (experimentalOptions == null || !experimentalOptions.HasFoxAttackCooldown)
            {
                return;
            }

            var attacker = next.GetCell(x, y);
            if (attacker.IsCreature && attacker.SpeciesId == FoxSpeciesId)
            {
                next.SetCell(x, y, attacker.WithAttackCooldown(
                    experimentalOptions.FoxAttackCooldownTicks));
            }
        }

        static void ResolveAging(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (cell.IsOccupied && !cell.IsMeatResource)
                    {
                        var aged = cell.WithEntity(
                            cell.SpeciesId,
                            cell.Health,
                            cell.Energy,
                            cell.Age + 1,
                            cell.FoodEaten,
                            cell.FoodReserve,
                            cell.IsAlpha);
                        if (aged.IsCreature
                            && rules.TryGetValue(aged.SpeciesId, out var speciesRules)
                            && speciesRules.ForagesUntilFull
                            && aged.Energy >= speciesRules.MaximumEnergy)
                        {
                            aged = aged.WithForageReservePhase(ForageReservePhase.Full);
                        }

                        next.SetCell(x, y, aged);
                    }
                }
            }
        }

        static void ResolveResourceGrowthTimers(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    var resourceSpecies = cell.ResourceSpeciesId.IsValid
                        ? cell.ResourceSpeciesId
                        : cell.SpeciesId;
                    if (!cell.IsTerrainResource
                        || cell.IsCreature
                        || !terrainDefinitions.TryGetValue(cell.TerrainId, out var terrain)
                        || terrain.GrowthIntervalSeconds <= 0f
                        || !rules.TryGetValue(resourceSpecies, out var speciesRules)
                        || !speciesRules.IsPlant
                        || cell.TerrainResourceGrowthElapsedTicks == int.MaxValue)
                    {
                        continue;
                    }

                    next.SetCell(x, y, cell.WithTerrainResourceGrowthElapsedTicks(
                        cell.TerrainResourceGrowthElapsedTicks + 1));
                }
            }
        }

        static void ResolveTerrainRegrowth(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (terrainDefinitions.TryGetValue(cell.TerrainId, out var terrain)
                        && terrain.ProvidesResource
                        && terrain.RegrowthPerTick > 0f)
                    {
                        next.SetCell(x, y, cell.WithTerrainEnergy(
                            cell.TerrainEnergy + terrain.RegrowthPerTick));
                    }
                }
            }
        }

        static void ResolveStarvation(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            SpeciesSimulationMetrics metrics)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (!cell.IsCreature
                        || !rules.TryGetValue(cell.SpeciesId, out var speciesRules)
                        || speciesRules.Metabolism <= 0
                        || cell.Age % speciesRules.EnergyLossIntervalTicks != 0)
                    {
                        continue;
                    }

                    var remainingEnergy = cell.Energy - speciesRules.Metabolism;
                    next.SetCell(x, y, remainingEnergy > 0
                        ? cell.WithEntity(cell.SpeciesId, cell.Health, remainingEnergy, cell.Age, cell.FoodEaten, cell.FoodReserve, cell.IsAlpha)
                        : MarkCreatureDead(next, x, y, metrics).WithoutEntity());
                    if (remainingEnergy <= 0)
                    {
                        metrics?.RecordDeath(cell, x, y, SpeciesDeathCause.Starvation);
                    }
                }
            }
        }

        static void ResolveCreatureNeeds(Grid<SpeciesCell> cells, CreatureNeeds needs, SpeciesSimulationMetrics metrics)
        {
            foreach (var position in cells.Topology.PlayableCoordinates)
            {
                var x = position.x;
                var y = position.y;
                var cell = cells.GetCell(x, y);
                if (!cell.IsCreature || !needs.Advance(cell, x, y, cells.Width)) continue;
                if (cell.Health > 1)
                {
                    cells.SetCell(x, y, cell.WithEntity(cell.SpeciesId, cell.Health - 1, cell.Energy, cell.Age,
                        cell.FoodEaten, cell.FoodReserve, cell.IsAlpha));
                    continue;
                }
                cells.SetCell(x, y, MarkCreatureDead(cells, x, y, metrics).WithoutEntity());
                metrics?.RecordDeath(cell, x, y, SpeciesDeathCause.Dehydration);
            }
        }

        static void ResolveMetabolism(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    var plantSpecies = GetResourceSpeciesId(cell);
                    if (!cell.IsPlantResource
                        || !rules.TryGetValue(plantSpecies, out var plantRules)
                        || !IsPlantSpecies(plantSpecies, plantRules)
                        || plantRules.Metabolism >= 0)
                    {
                        continue;
                    }

                    var grownEnergy = cell.IsTerrainResource
                        ? cell.TerrainEnergy - plantRules.Metabolism
                        : cell.FoodReserve - plantRules.Metabolism;
                    next.SetCell(x, y, cell.IsTerrainResource
                        ? cell.WithTerrainEnergy(grownEnergy)
                        : new SpeciesCell(
                            cell.SpeciesId,
                            cell.Health,
                            cell.Energy,
                            cell.Age,
                            cell.FoodEaten,
                            grownEnergy));
                }
            }
        }

        // Crowding adds only the surcharge; ordinary metabolism has already run.
        // ResolveStarvation records lethal energy loss as starvation.
        static void ResolveCrowdingMetabolism(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            SpeciesSimulationMetrics metrics,
            int hiddenRabbits)
        {
            var speciesPopulationCounts = CountSpeciesPopulations(
                next, includePendingLitters: false, hiddenRabbits: hiddenRabbits);
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    if (!cell.IsCreature
                        || !rules.TryGetValue(cell.SpeciesId, out var speciesRules)
                        || speciesRules.Metabolism <= 0
                        || speciesRules.CrowdingMetabolismMultiplier <= 1
                        || cell.Age % speciesRules.EnergyLossIntervalTicks != 0)
                    {
                        continue;
                    }

                    var populationPressure = 0m;
                    if (speciesRules.MaximumPopulation > 0
                        && speciesPopulationCounts.TryGetValue(cell.SpeciesId, out var populationCount))
                    {
                        populationPressure = Math.Min(
                            1m,
                            (decimal)populationCount / speciesRules.MaximumPopulation);
                    }

                    var crowdingPressure = speciesRules.MaximumPopulation > 0
                        ? populationPressure
                        : (IsOvercrowded(next, x, y, cell.SpeciesId, speciesRules) ? 1m : 0m);
                    if (crowdingPressure <= 0m)
                    {
                        continue;
                    }

                    var extraMetabolism = (long)speciesRules.Metabolism
                        * (speciesRules.CrowdingMetabolismMultiplier - 1);
                    // Decimal arithmetic keeps tenths exact across repeated eligible ticks.
                    // Feeding gains and crowding losses accumulate independently.
                    var accumulatedLoss = (decimal)extraMetabolism
                        * crowdingPressure
                        * (1m - (decimal)speciesRules.CrowdingEnergyReduction)
                        + cell.CrowdingEnergyRemainder;
                    var wholeLoss = (long)Math.Floor(accumulatedLoss);
                    var remainingEnergy = (int)Math.Max(0L, cell.Energy - wholeLoss);
                    var remainder = accumulatedLoss - wholeLoss;
                    metrics?.Record(cell.SpeciesId, crowdingMetabolismTicks: 1,
                        crowdingEnergyLost: cell.Energy - remainingEnergy);
                    next.SetCell(x, y, cell.WithEntity(
                        cell.SpeciesId,
                        cell.Health,
                        remainingEnergy,
                        cell.Age,
                        cell.FoodEaten,
                        cell.FoodReserve,
                        cell.IsAlpha,
                        crowdingEnergyRemainder: remainder));
                }
            }
        }

        static void ResolveWilt(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            System.Random random,
            SpeciesSimulationMetrics metrics)
        {
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    var plantSpecies = GetResourceSpeciesId(cell);
                    if (!cell.IsPlantResource
                        || !rules.TryGetValue(plantSpecies, out var speciesRules)
                        || speciesRules.WiltChance <= 0f
                        || random.NextDouble() > speciesRules.WiltChance)
                    {
                        continue;
                    }

                    next.SetCell(x, y, cell.WithoutPlantResource());
                    metrics?.RecordDeath(cell, x, y, SpeciesDeathCause.Wilt, resourceLayer: true);
                }
            }
        }

        static bool ResolveSeedDrops(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            GenomeSimulationSnapshot genomeSnapshot)
        {
            var plantEntry = GetFirstPlant(rules);
            if (!plantEntry.HasValue || plantEntry.Value.Value.StartingFoodReserve <= 0f)
            {
                return false;
            }

            var plantSpecies = plantEntry.Value.Key;
            var plantRules = plantEntry.Value.Value;
            var fertileDroppings = genomeSnapshot != null
                && genomeSnapshot.GetSpeciesGenome(RabbitSpeciesId).HasActiveNode(FertileDroppingsNodeId);
            var terrainChanged = false;

            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (!next.IsPlayableCell(x, y)) continue;
                    var cell = next.GetCell(x, y);
                    var usesFertileDroppings = fertileDroppings && cell.SpeciesId == RabbitSpeciesId;
                    if (!cell.IsCreature
                        || !rules.TryGetValue(cell.SpeciesId, out var speciesRules)
                        || (speciesRules.SeedDropChance <= 0f && !usesFertileDroppings)
                        || cell.FoodReserve < 1f
                        || speciesRules.MovementPattern.Count == 0)
                    {
                        continue;
                    }

                    var movementPattern = next.GetPattern(x, y, speciesRules.MovementPattern);
                    var hasSpace = false;
                    foreach (var offset in movementPattern.Offsets)
                    {
                        if ((next.TryResolveOffset(x, y, offset, out var availableX, out var availableY) && IsSeedDropLocationAvailable(next, availableX, availableY)))
                        {
                            hasSpace = true;
                            break;
                        }
                    }
                    if (!hasSpace) continue;

                    metrics?.Record(cell.SpeciesId, seedDropAttempts: 1);
                    var seedChance = usesFertileDroppings
                        ? Math.Min(1f, speciesRules.SeedDropChance + FertileDroppingsSeedChanceBonus)
                        : speciesRules.SeedDropChance;
                    if (random.NextDouble() >= seedChance) continue;

                    var startOffset = random.Next(movementPattern.Count);
                    for (var offsetIndex = 0; offsetIndex < movementPattern.Count; offsetIndex++)
                    {
                        var offset = movementPattern.Offsets[
                            (startOffset + offsetIndex) % movementPattern.Count];
                        var seedResolved = next.TryResolveOffset(x, y, offset, out var seedX, out var seedY);
                        if (!seedResolved || !IsSeedDropLocationAvailable(next, seedX, seedY))
                        {
                            continue;
                        }

                        var previousSeedCell = next.GetCell(seedX, seedY);
                        next.SetCell(seedX, seedY, SpeciesCell.FromTerrain(
                            terrainDefinitions[TerrainIds.Grass],
                            plantRules.StartingFoodReserve,
                            plantSpecies).WithScentMarker(previousSeedCell.ScentMarker));
                        terrainChanged |= previousSeedCell.TerrainId != TerrainIds.Grass;
                        var spentCell = cell.WithEntity(
                            cell.SpeciesId,
                            cell.Health,
                            cell.Energy,
                            cell.Age,
                            cell.FoodEaten,
                            cell.FoodReserve - 1f,
                            cell.IsAlpha);
                        if (usesFertileDroppings)
                        {
                            // shortcut: the newest dropping owns this tile's scent; layer sources if overlaps become a balance problem.
                            spentCell = spentCell.WithScentMarker(new SpeciesScentMarker(
                                cell.SpeciesId,
                                cell.EntityId,
                                SpeciesPerception.DroppingScentDurationTicks,
                                isDropping: true));
                        }

                        next.SetCell(x, y, spentCell);
                        metrics?.Record(plantSpecies, births: 1);
                        metrics?.Record(cell.SpeciesId, seedDropSuccesses: 1,
                            seedDropFoodCreated: plantRules.StartingFoodReserve, seedDropReserveSpent: 1);
                        break;
                    }
                }
            }
            return terrainChanged;
        }

        static bool IsSeedDropLocationAvailable(Grid<SpeciesCell> grid, int x, int y)
        {
            if (!grid.TryResolveCoordinates(ref x, ref y)) return false;
            var cell = grid.GetCell(x, y);
            return cell.IsPassable && cell.TerrainId != TerrainIds.Shore
                && !cell.IsCreature && !cell.IsPlantResource && !cell.IsMeatResource;
        }

        static void ResolveGestationBirths(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            IReadOnlyDictionary<SpeciesId, AlphaOffspringRule> alphaOffspringRules,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            PlayedSpeciesLineage playedSpeciesLineage,
            CreatureProgression creatureProgression)
        {
            // Newborns have no pending litter, and occupied cells cannot be birth sites.
            // This pass can read and write the same grid without copying it.
            var source = next;
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var parent = source.GetCell(x, y);
                    if (!parent.IsCreature
                        || parent.PendingLitterSize == 0
                        || parent.GestationTicksRemaining > 0
                        || !rules.TryGetValue(parent.SpeciesId, out var speciesRules))
                    {
                        continue;
                    }

                    var currentParent = next.GetCell(x, y);
                    if (!currentParent.IsCreature || currentParent.EntityId != parent.EntityId)
                    {
                        continue;
                    }

                    var pattern = next.GetPattern(x, y, speciesRules.ReproductionPattern);
                    if (pattern.Count == 0)
                    {
                        continue;
                    }

                    var availableBirthCells = new HashSet<int>();
                    foreach (var offset in pattern.Offsets)
                    {
                        var childResolved = next.TryResolveOffset(x, y, offset, out var childX, out var childY);
                        if (childResolved
                            && next.GetCell(childX, childY).IsPassable
                            && !next.GetCell(childX, childY).IsOccupied)
                        {
                            availableBirthCells.Add(GetIndex(next, childX, childY));
                        }
                    }

                    if (availableBirthCells.Count < parent.PendingLitterSize)
                    {
                        continue;
                    }

                    var mateX = -1;
                    var mateY = -1;
                    if (parent.Gestation.MateEntityId > 0)
                    {
                        for (var searchY = 0; searchY < source.Height; searchY++)
                        {
                            for (var searchX = 0; searchX < source.Width; searchX++)
                            {
                                if (source.IsPlayableCell(searchX, searchY) && source.GetCell(searchX, searchY).EntityId == parent.Gestation.MateEntityId)
                                {
                                    mateX = searchX;
                                    mateY = searchY;
                                    break;
                                }
                            }

                            if (mateX >= 0)
                            {
                                break;
                            }
                        }
                    }

                    var offspringLocations = parent.Gestation.OffspringEnergyPool > 0
                        ? new List<Vector2Int>(parent.PendingLitterSize)
                        : null;
                    var startOffset = random.Next(pattern.Count);
                    var births = 0;
                    for (var offsetIndex = 0;
                         offsetIndex < pattern.Count && births < parent.PendingLitterSize;
                         offsetIndex++)
                    {
                        var offset = pattern.Offsets[(startOffset + offsetIndex) % pattern.Count];
                        var childResolved = next.TryResolveOffset(x, y, offset, out var childX, out var childY);
                        if (!childResolved)
                        {
                            continue;
                        }

                        var childCell = next.GetCell(childX, childY);
                        if (!childCell.IsPassable || childCell.IsOccupied)
                        {
                            continue;
                        }

                        var offspring = childCell.WithEntity(
                            parent.SpeciesId,
                            health: speciesRules.MaximumHealth,
                            energy: offspringLocations != null ? 0 : speciesRules.ReproductionFoodRequired,
                            age: 0,
                            foodEaten: 0,
                            foodReserve: 0f);
                        if (alphaOffspringRules != null
                            && alphaOffspringRules.TryGetValue(parent.SpeciesId, out var alphaRule))
                        {
                            offspring = alphaRule.Apply(offspring, random);
                        }

                        next.SetCell(childX, childY, offspring);
                        if (playedSpeciesLineage?.Species == parent.SpeciesId)
                        {
                            playedSpeciesLineage.RecordBirth(offspring.EntityId, parent.EntityId, parent.Gestation.MateEntityId);
                        }
                        offspringLocations?.Add(new Vector2Int(childX, childY));
                        births++;
                        metrics?.Record(parent.SpeciesId, births: 1);
                        metrics?.RecordBirth(
                            parent.SpeciesId,
                            parent.EntityId,
                            x,
                            y,
                            mateX,
                            mateY,
                            offspring.EntityId,
                            childX,
                            childY);
                    }

                    if (births == 0)
                    {
                        continue;
                    }

                    creatureProgression?.RecordLitter(parent, parent.Gestation.MateEntityId);
                    if (offspringLocations != null)
                    {
                        var energyPerOffspring = parent.Gestation.OffspringEnergyPool / births;
                        var remainder = parent.Gestation.OffspringEnergyPool % births;
                        for (var index = 0; index < offspringLocations.Count; index++)
                        {
                            var location = offspringLocations[index];
                            var offspring = next.GetCell(location.x, location.y);
                            next.SetCell(location.x, location.y, WithCreatureEnergy(
                                offspring,
                                offspring.Energy + energyPerOffspring + (index < remainder ? 1 : 0)));
                        }
                    }

                    var completedParent = next.GetCell(x, y).WithGestation(default);
                    next.SetCell(x, y, completedParent.WithReproductionCooldown(
                        Math.Max(completedParent.ReproductionCooldownTicksRemaining,
                            ReproductionCooldownTicks)));
                    if (mateX >= 0)
                    {
                        var mate = next.GetCell(mateX, mateY);
                        if (mate.EntityId == parent.Gestation.MateEntityId)
                        {
                            next.SetCell(mateX, mateY, mate.WithReproductionCooldown(
                                Math.Max(mate.ReproductionCooldownTicksRemaining,
                                    ReproductionCooldownTicks)));
                        }
                    }
                }
            }
        }

        static void StartGestation(
            Grid<SpeciesCell> next,
            Grid<SpeciesCell> source,
            int x,
            int y,
            int mateX,
            int mateY,
            SpeciesId species,
            SpeciesRules speciesRules,
            int requestedLitter,
            SpeciesSimulationMetrics metrics,
            PlayedSpeciesLineage relationshipLineage,
            CreatureProgression creatureProgression)
        {
            var parent = next.GetCell(x, y);
            var hasMate = mateX >= 0;
            var mate = hasMate ? next.GetCell(mateX, mateY) : default;
            var energyCost = speciesRules.MatingEnergyCost;
            var affordableLitter = requestedLitter;
            if (energyCost > 0)
            {
                affordableLitter = speciesRules.MatingEnergyCostFraction > 0f
                    ? parent.Energy >= energyCost && (!hasMate || mate.Energy >= energyCost)
                        ? requestedLitter
                        : 0
                    : Math.Min(requestedLitter, parent.Energy / energyCost);
            }

            if (affordableLitter == 0)
            {
                metrics?.RecordReproductionOutcome(species, SpeciesReproductionOutcome.BlockedEnergy);
                return;
            }

            var availableBirthCells = new HashSet<int>();
            foreach (var offset in source.GetPattern(x, y, speciesRules.ReproductionPattern).Offsets)
            {
                var childResolved = source.TryResolveOffset(x, y, offset, out var childX, out var childY);
                if (!childResolved)
                {
                    continue;
                }

                var child = next.GetCell(childX, childY);
                if (!child.IsOccupied)
                {
                    availableBirthCells.Add(GetIndex(next, childX, childY));
                }
            }

            if (availableBirthCells.Count == 0)
            {
                metrics?.RecordReproductionOutcome(species, SpeciesReproductionOutcome.BlockedNoBirthLocation);
                return;
            }

            var conceivedLitter = Math.Min(affordableLitter, availableBirthCells.Count);

            var totalCost = speciesRules.MatingEnergyCostFraction > 0f
                ? energyCost
                : energyCost * conceivedLitter;
            var offspringEnergyPool = speciesRules.DistributeMatingEnergyToOffspring
                ? energyCost * (hasMate ? 2 : 1)
                : 0;
            var cooldown = (int)Math.Min(int.MaxValue,
                (long)speciesRules.GestationTicks + ReproductionCooldownTicks);
            var gestation = new SpeciesGestation(
                speciesRules.GestationTicks,
                conceivedLitter,
                hasMate ? mate.EntityId : 0,
                offspringEnergyPool);
            next.SetCell(x, y, ConsumeReproductionEnergy(parent, totalCost)
                .WithGestation(gestation)
                .WithReproductionCooldown(cooldown));
            if (hasMate)
            {
                var updatedMate = mate;
                if (speciesRules.MatingEnergyCostFraction > 0f)
                {
                    updatedMate = ConsumeReproductionEnergy(updatedMate, energyCost);
                }

                next.SetCell(mateX, mateY, updatedMate.WithReproductionCooldown(cooldown));
                if (relationshipLineage?.Species == species) relationshipLineage.RecordPairing(parent.EntityId, mate.EntityId);
                if (creatureProgression?.Species == species) creatureProgression.ObservePairing(parent.EntityId, mate.EntityId);
            }

            // The reproduction funnel classifies the mating attempt here;
            // births and birth events are recorded when gestation completes.
            metrics?.RecordReproductionOutcome(species, SpeciesReproductionOutcome.SuccessfulAttempt);
        }

        static void ResolveReproduction(
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            IReadOnlyDictionary<TerrainId, TerrainDefinition> terrainDefinitions,
            IReadOnlyDictionary<SpeciesId, AlphaOffspringRule> alphaOffspringRules,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            float stepIntervalSeconds,
            PlayedSpeciesLineage playedSpeciesLineage,
            int hiddenRabbits,
            CreatureProgression creatureProgression)
        {
            var source = next.Copy();
            var claimed = new bool[source.StorageCount];
            var populationCounts = CountSpeciesPopulations(
                next, includePendingLitters: true, hiddenRabbits: hiddenRabbits);

            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var parent = source.GetCell(x, y);
                    if ((!parent.IsCreature && !parent.IsPlantResource)
                        || !rules.TryGetValue(parent.SpeciesId, out var speciesRules)
                        || (!next.GetCell(x, y).IsCreature && !next.GetCell(x, y).IsPlantResource))
                    {
                        continue;
                    }

                    var currentParent = next.GetCell(x, y);
                    var rabbitCourtship = creatureProgression?.UsesRabbitCourtship(parent.SpeciesId) == true;
                    if (rabbitCourtship && (currentParent.EntityId != parent.EntityId
                        || !creatureProgression.CanSeekRabbitMate(currentParent)))
                        continue;
                    if (parent.IsCreature && creatureProgression?.Needs != null
                        && IsAttendingSurvivalNeed(currentParent.BehaviorState))
                        continue;
                    var plantGrowthIntervalSeconds = speciesRules.IsPlant
                        && terrainDefinitions.TryGetValue(parent.TerrainId, out var parentTerrain)
                            ? parentTerrain.GrowthIntervalSeconds
                            : 0f;
                    var usesTimedPlantGrowth = plantGrowthIntervalSeconds > 0f;
                    if (currentParent.SpeciesId != parent.SpeciesId
                        || (speciesRules.ReproductionChance <= 0f && !usesTimedPlantGrowth))
                    {
                        continue;
                    }

                    var currentSpeciesPopulation = populationCounts.TryGetValue(parent.SpeciesId, out var speciesCount)
                        ? speciesCount
                        : 0;
                    if (speciesRules.MaximumPopulation > 0
                        && currentSpeciesPopulation >= speciesRules.MaximumPopulation)
                    {
                        continue;
                    }

                    if (parent.ReproductionCooldownTicksRemaining > 0
                        || parent.PendingLitterSize > 0
                        || (currentParent.ReproductionCooldownTicksRemaining > 0
                            && currentParent.BehaviorState == SpeciesBehaviorState.Mating))
                    {
                        continue;
                    }

                    if (speciesRules.ForageThresholdFraction > 0f
                        && speciesRules.MaximumEnergy > 0
                        && currentParent.Energy < speciesRules.ForageThresholdEnergy
                        && IsForagingState(currentParent.BehaviorState))
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.BlockedEnergy);
                        continue;
                    }

                    if ((parent.IsCreature && speciesRules.IsStarving(parent.Energy))
                        || !HasReproductionEnergyAfterMetabolism(currentParent, speciesRules))
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.BlockedEnergy);
                        continue;
                    }

                    var sameSpeciesNeighbors = 0;
                    var mateX = -1;
                    var mateY = -1;
                    var timedMating = parent.IsCreature && creatureProgression?.Species == parent.SpeciesId;
                    var preferredMateId = rabbitCourtship && creatureProgression.TryGetRabbitBond(parent.EntityId, out var bond)
                        ? bond.PartnerId : 0;
                    if (speciesRules.ReproductionNeighborCount > 0
                        || speciesRules.MaxReproductionGroupSize > 0)
                    {
                        foreach (var offset in source.GetPattern(x, y, speciesRules.ReproductionPattern).Offsets)
                        {
                            if (source.TryResolveOffset(x, y, offset, out var resolvedMateX, out var resolvedMateY)
                                && source.TryGetCell(resolvedMateX, resolvedMateY, out var neighbor)
                                && IsSameSpecies(neighbor, parent.SpeciesId))
                            {
                                sameSpeciesNeighbors++;
                                var currentNeighbor = next.GetCell(resolvedMateX, resolvedMateY);
                                if ((mateX < 0 || (preferredMateId > 0 && neighbor.EntityId == preferredMateId))
                                    && (!rabbitCourtship || (currentNeighbor.EntityId == neighbor.EntityId
                                        && currentNeighbor.BehaviorState != SpeciesBehaviorState.Threatened
                                        && creatureProgression.CanSeekRabbitMate(currentNeighbor)
                                        && CanSeekMate(currentNeighbor, speciesRules)))
                                    && (creatureProgression?.Needs == null || !currentNeighbor.IsCreature
                                        || !IsAttendingSurvivalNeed(currentNeighbor.BehaviorState))
                                    && (!neighbor.IsCreature || !speciesRules.IsStarving(neighbor.Energy))
                                    && (!currentNeighbor.IsCreature || !speciesRules.IsStarving(currentNeighbor.Energy))
                                    && (!timedMating || creatureProgression.CanPair(parent.EntityId, neighbor.EntityId))
                                    && (speciesRules.GestationTicks == 0
                                        || (neighbor.PendingLitterSize == 0
                                            && currentNeighbor.ReproductionCooldownTicksRemaining == 0)))
                                {
                                    mateX = resolvedMateX;
                                    mateY = resolvedMateY;
                                }
                            }
                        }
                    }

                    if (sameSpeciesNeighbors < speciesRules.ReproductionNeighborCount)
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.BlockedMateRequirement);
                        continue;
                    }

                    if ((speciesRules.GestationTicks > 0 || (parent.IsCreature && speciesRules.StarvingEnergyThreshold > 0))
                        && speciesRules.ReproductionNeighborCount > 0
                        && mateX < 0)
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.BlockedMateRequirement);
                        continue;
                    }

                    var hasMatingPartner = speciesRules.ReproductionNeighborCount > 0
                        && mateX >= 0;
                    var matingPartner = hasMatingPartner
                        ? next.GetCell(mateX, mateY)
                        : default;
                    if (hasMatingPartner
                        && speciesRules.MatingEnergyThresholdFraction > 0f
                        && !HasReproductionEnergyAfterMetabolism(matingPartner, speciesRules))
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.BlockedEnergy);
                        continue;
                    }

                    if (speciesRules.MaxReproductionGroupSize > 0
                        && sameSpeciesNeighbors + 1 >= speciesRules.MaxReproductionGroupSize)
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.BlockedGroupLimit);
                        continue;
                    }

                    if (timedMating && speciesRules.ReproductionNeighborCount > 0
                        && (!hasMatingPartner || currentParent.BehaviorState == SpeciesBehaviorState.Threatened
                            || matingPartner.BehaviorState == SpeciesBehaviorState.Threatened
                            || !creatureProgression.TryCompleteMating(parent.EntityId, matingPartner.EntityId)))
                    {
                        continue;
                    }

                    var reproductionPattern = source.GetPattern(x, y, speciesRules.ReproductionPattern);
                    var startOffset = reproductionPattern.Count == 0 ? 0 : random.Next(reproductionPattern.Count);
                    var chanceRoll = random.NextDouble();
                    var chanceRollSucceeded = chanceRoll <= speciesRules.ReproductionChance;
                    var growthIntervalTicks = usesTimedPlantGrowth
                        ? GetGrowthIntervalTicks(plantGrowthIntervalSeconds, stepIntervalSeconds)
                        : 0;
                    var timedGrowthIsReady = !usesTimedPlantGrowth
                        || currentParent.TerrainResourceGrowthElapsedTicks >= growthIntervalTicks;
                    if (!timedGrowthIsReady)
                    {
                        continue;
                    }

                    if (metrics != null && parent.SpeciesId == metrics.MutationSpecies
                        && metrics.MutationReproductionBonus > 0f && chanceRollSucceeded
                        && chanceRoll > Math.Max(0f, speciesRules.ReproductionChance
                            - metrics.MutationReproductionBonus))
                    {
                        metrics.RecordMutationChangedReproductionRoll();
                        if (parent.IsCreature) metrics.RecordActionCue(SimulationActionKind.ReproductiveDrive, x, y, parent);
                    }

                    var reproductionSucceeded = usesTimedPlantGrowth || chanceRollSucceeded;
                    ApplyReproductionCooldown(
                        next,
                        x,
                        y,
                        parent.SpeciesId,
                        reproductionPattern);
                    if (!reproductionSucceeded)
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.FailedChanceRoll);
                        continue;
                    }

                    var requestedLitter = speciesRules.IsPlant
                        ? 1
                        : random.Next(speciesRules.LitterMinimum, speciesRules.LitterMaximum + 1);
                    if (speciesRules.MaximumPopulation > 0)
                    {
                        requestedLitter = Math.Min(
                            requestedLitter,
                            speciesRules.MaximumPopulation - currentSpeciesPopulation);
                    }

                    if (!speciesRules.IsPlant && speciesRules.GestationTicks > 0)
                    {
                        StartGestation(
                            next,
                            source,
                            x,
                            y,
                            mateX,
                            mateY,
                            parent.SpeciesId,
                            speciesRules,
                            requestedLitter,
                            metrics,
                            creatureProgression != null ? playedSpeciesLineage : null,
                            creatureProgression);
                        populationCounts[parent.SpeciesId] = currentSpeciesPopulation
                            + next.GetCell(x, y).PendingLitterSize;
                        continue;
                    }
                    var distributedOffspringLocations = speciesRules.DistributeMatingEnergyToOffspring
                        ? new List<Vector2Int>(requestedLitter)
                        : null;
                    var births = 0;
                    for (var offsetIndex = 0; offsetIndex < reproductionPattern.Count; offsetIndex++)
                    {
                        var energyCost = speciesRules.MatingEnergyCost
                            * (speciesRules.MatingEnergyCostFraction > 0f ? 1 : births + 1);
                        if (births >= requestedLitter
                            || GetReproductionEnergy(currentParent)
                                < energyCost
                            || (hasMatingPartner
                                && speciesRules.MatingEnergyCostFraction > 0f
                                && GetReproductionEnergy(matingPartner) < energyCost))
                        {
                            break;
                        }

                        var offset = reproductionPattern.Offsets[(startOffset + offsetIndex) % reproductionPattern.Count];
                        var childXResolved = source.TryResolveOffset(x, y, offset, out var childX, out var childY);
                        if (!childXResolved)
                        {
                            continue;
                        }

                        var childIndex = GetIndex(source, childX, childY);
                        var childCell = next.GetCell(childX, childY);
                        var parentIsPlant = IsPlantSpecies(parent.SpeciesId, speciesRules);
                        if (claimed[childIndex]
                            || !childCell.IsPassable
                            || childCell.IsCreature
                            || childCell.IsMeatResource
                            || (parentIsPlant && childCell.TerrainId == TerrainIds.Shore)
                            || (parentIsPlant && childCell.IsPlantResource))
                        {
                            continue;
                        }

                        var offspring = parentIsPlant
                            ? SpeciesCell.FromTerrain(
                                terrainDefinitions[TerrainIds.Grass],
                                speciesRules.StartingFoodReserve,
                                parent.SpeciesId).WithScentMarker(childCell.ScentMarker)
                            : childCell.WithEntity(
                                parent.SpeciesId,
                                health: speciesRules.MaximumHealth,
                                energy: distributedOffspringLocations != null
                                    ? 0
                                    : speciesRules.ReproductionFoodRequired,
                                age: 0,
                                foodEaten: 0,
                                foodReserve: 0f);
                        if (alphaOffspringRules != null
                            && alphaOffspringRules.TryGetValue(parent.SpeciesId, out var alphaRule))
                        {
                            offspring = alphaRule.Apply(offspring, random);
                        }

                        next.SetCell(childX, childY, offspring);
                        if (childCell.TerrainId != offspring.TerrainId) creatureProgression?.Needs?.InvalidateMap();
                        populationCounts[parent.SpeciesId] = populationCounts[parent.SpeciesId] + 1;
                        if (!parentIsPlant && playedSpeciesLineage?.Species == parent.SpeciesId)
                        {
                            playedSpeciesLineage.RecordBirth(offspring.EntityId, parent.EntityId, matingPartner.EntityId);
                        }
                        distributedOffspringLocations?.Add(new Vector2Int(childX, childY));
                        claimed[childIndex] = true;
                        births++;
                        metrics?.Record(parent.SpeciesId, births: 1);
                        if (!parentIsPlant)
                        {
                            metrics?.RecordBirth(
                                parent.SpeciesId,
                                parent.EntityId,
                                x,
                                y,
                                mateX,
                                mateY,
                                offspring.EntityId,
                                childX,
                                childY);
                        }
                    }

                    if (births > 0)
                    {
                        creatureProgression?.RecordLitter(parent, matingPartner.EntityId);
                        if (hasMatingPartner && creatureProgression != null && playedSpeciesLineage?.Species == parent.SpeciesId)
                            playedSpeciesLineage.RecordPairing(parent.EntityId, matingPartner.EntityId);
                        if (hasMatingPartner && creatureProgression?.Species == parent.SpeciesId)
                            creatureProgression.ObservePairing(parent.EntityId, matingPartner.EntityId);
                        if (distributedOffspringLocations != null)
                        {
                            var energyPool = speciesRules.MatingEnergyCost
                                * (hasMatingPartner ? 2 : 1);
                            var energyPerOffspring = energyPool / births;
                            var remainder = energyPool % births;
                            for (var index = 0; index < distributedOffspringLocations.Count; index++)
                            {
                                var location = distributedOffspringLocations[index];
                                var offspring = next.GetCell(location.x, location.y);
                                next.SetCell(location.x, location.y, WithCreatureEnergy(
                                    offspring,
                                    offspring.Energy + energyPerOffspring + (index < remainder ? 1 : 0)));
                            }
                        }

                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.SuccessfulAttempt);
                        if (speciesRules.IsPlant)
                        {
                            var grownParent = next.GetCell(x, y);
                            next.SetCell(x, y, grownParent.WithTerrainResourceGrowthElapsedTicks(0));
                        }

                        var matingEnergyCost = speciesRules.MatingEnergyCostFraction > 0f
                            ? speciesRules.MatingEnergyCost
                            : speciesRules.MatingEnergyCost * births;
                        next.SetCell(x, y, ConsumeReproductionEnergy(
                            next.GetCell(x, y),
                            matingEnergyCost));
                        if (hasMatingPartner && speciesRules.MatingEnergyCostFraction > 0f)
                        {
                            next.SetCell(mateX, mateY, ConsumeReproductionEnergy(
                                next.GetCell(mateX, mateY),
                                matingEnergyCost));
                        }
                    }
                    else
                    {
                        metrics?.RecordReproductionOutcome(
                            parent.SpeciesId,
                            SpeciesReproductionOutcome.BlockedNoBirthLocation);
                    }
                }
            }
        }

        static int GetGrowthIntervalTicks(float growthIntervalSeconds, float stepIntervalSeconds)
        {
            var tickCount = Math.Ceiling(
                (double)growthIntervalSeconds / stepIntervalSeconds - 0.000001d);
            if (tickCount >= int.MaxValue)
            {
                return int.MaxValue;
            }

            return Math.Max(1, (int)tickCount);
        }

        static void ApplyReproductionCooldown(
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesId species,
            GridPattern reproductionPattern)
        {
            var parent = next.GetCell(x, y);
            if (parent.IsCreature && parent.SpeciesId == species)
            {
                next.SetCell(x, y, parent.WithReproductionCooldown(
                    Math.Max(parent.ReproductionCooldownTicksRemaining, ReproductionCooldownTicks)));
            }

            foreach (var offset in next.GetPattern(x, y, reproductionPattern).Offsets)
            {
                var neighborResolved = next.TryResolveOffset(x, y, offset, out var neighborX, out var neighborY);
                if (!neighborResolved || !next.TryGetCell(neighborX, neighborY, out var neighbor)
                    || !neighbor.IsCreature
                    || neighbor.SpeciesId != species)
                {
                    continue;
                }

                next.SetCell(
                    neighborX,
                    neighborY,
                    neighbor.WithReproductionCooldown(
                        Math.Max(neighbor.ReproductionCooldownTicksRemaining, ReproductionCooldownTicks)));
            }
        }

        static bool PatternReaches(Grid<SpeciesCell> grid, int x, int y, GridPattern pattern, int targetX, int targetY)
        {
            foreach (var offset in grid.GetPattern(x, y, pattern).Offsets)
                if (grid.TryResolveOffset(x, y, offset, out var candidateX, out var candidateY)
                    && candidateX == targetX && candidateY == targetY) return true;
            return false;
        }

        static SpeciesCell CreateFedCell(
            SpeciesCell cell,
            SpeciesRules rules,
            float energyValue,
            float foodAmount = 1f)
        {
            var availableEnergy = cell.EnergyRemainder + energyValue + rules.DigestionEnergyBonus;
            var energyGain = (int)Math.Floor(availableEnergy);
            var nextEnergy = rules.MaximumEnergy > 0
                ? Math.Min(rules.MaximumEnergy, cell.Energy + energyGain)
                : cell.Energy + energyGain;
            var energyRemainder = rules.MaximumEnergy > 0 && nextEnergy >= rules.MaximumEnergy
                ? 0f
                : availableEnergy - energyGain;
            if (energyRemainder < 0.000001f)
            {
                energyRemainder = 0f;
            }
            else if (energyRemainder >= 1f - 0.000001f)
            {
                energyGain++;
                nextEnergy = rules.MaximumEnergy > 0
                    ? Math.Min(rules.MaximumEnergy, cell.Energy + energyGain)
                    : cell.Energy + energyGain;
                energyRemainder = 0f;
            }
            var fed = cell.WithEntity(
                cell.SpeciesId,
                cell.Health,
                nextEnergy,
                cell.Age,
                cell.FoodEaten + 1,
                cell.FoodReserve + foodAmount,
                cell.IsAlpha,
                energyRemainder: energyRemainder);
            return rules.ForagesUntilFull
                ? fed.WithForageReservePhase(nextEnergy >= rules.MaximumEnergy
                    ? ForageReservePhase.Full
                    : ForageReservePhase.Refilling)
                : fed;
        }

        static bool ShouldForage(SpeciesCell cell, SpeciesRules rules)
        {
            return rules.DietTargetId.HasValue
                && (rules.IsStarving(cell.Energy) || (rules.ForagesUntilFull
                    ? cell.Energy < rules.ForageBelowEnergy
                        || (cell.ForagePhase == ForageReservePhase.Refilling
                            && cell.Energy < rules.MaximumEnergy)
                    : cell.Energy <= rules.ForageBelowEnergy));
        }

        static bool TryFeedOnPlant(
            Grid<SpeciesCell> next,
            int plantX,
            int plantY,
            int eaterX,
            int eaterY,
            SpeciesCell eater,
            SpeciesRules eaterRules,
            int energyValue,
            SpeciesSimulationMetrics metrics)
        {
            var plant = next.GetCell(plantX, plantY);
            if (!plant.IsPlantResource)
            {
                metrics?.RecordFoodAction(eater.SpeciesId, successful: false);
                return false;
            }

            var availableEnergy = plant.IsTerrainResource ? plant.TerrainEnergy : plant.FoodReserve;
            if (availableEnergy <= 0f)
            {
                metrics?.RecordFoodAction(eater.SpeciesId, successful: false);
                return false;
            }

            // A plant's energy value also defines the size of each grazing bite.
            // With regrowth at one unit per tick, this makes dense grazing
            // locally self-limiting instead of giving every nearby rabbit a free
            // full-energy feed every tick.
            var consumedEnergy = Math.Min(Math.Max(1, energyValue), availableEnergy);
            next.SetCell(
                eaterX,
                eaterY,
                CreateFedCell(eater, eaterRules, energyValue, consumedEnergy)
                    .WithBehaviorState(
                        SpeciesBehaviorState.Eating,
                        Math.Max(1, eater.BehaviorStateTicks)));
            metrics?.RecordFoodAction(eater.SpeciesId, successful: true, consumedAmount: consumedEnergy);
            metrics?.RecordActionCue(eaterRules.IsStarving(eater.Energy)
                ? SimulationActionKind.AteWhileStarving : SimulationActionKind.Ate, eaterX, eaterY, eater);
            var remainingEnergy = availableEnergy - consumedEnergy;
            next.SetCell(plantX, plantY, plant.IsTerrainResource
                ? remainingEnergy > 0f
                    ? plant.WithTerrainEnergy(remainingEnergy)
                    : plant.WithoutPlantResource()
                : remainingEnergy > 0f
                    ? new SpeciesCell(
                        plant.SpeciesId,
                        plant.Health,
                        plant.Energy,
                        plant.Age,
                        plant.FoodEaten,
                        remainingEnergy).WithScentMarker(plant.ScentMarker)
                    : plant.WithoutEntity());
            if (remainingEnergy <= 0f)
            {
                metrics?.RecordDeath(plant, plantX, plantY, SpeciesDeathCause.ResourceConsumed, resourceLayer: true);
            }
            return true;
        }

        static bool TryFeedOnMeat(
            Grid<SpeciesCell> next,
            int meatX,
            int meatY,
            int eaterX,
            int eaterY,
            SpeciesCell eater,
            SpeciesRules eaterRules,
            SpeciesSimulationMetrics metrics)
        {
            var meat = next.GetCell(meatX, meatY);
            if (!meat.IsMeatResource)
            {
                metrics?.RecordFoodAction(eater.SpeciesId, successful: false);
                return false;
            }

            var availableEnergy = meat.FoodReserve;
            var currentEater = next.GetCell(eaterX, eaterY);
            var energyNeeded = eaterRules.MaximumEnergy > 0
                ? Math.Max(0f, eaterRules.MaximumEnergy
                    - currentEater.Energy
                    - currentEater.EnergyRemainder
                    - eaterRules.DigestionEnergyBonus)
                : availableEnergy;
            var consumedEnergy = Math.Min(availableEnergy, energyNeeded);
            if (consumedEnergy <= 0f)
            {
                metrics?.RecordFoodAction(eater.SpeciesId, successful: false);
                return false;
            }

            next.SetCell(
                eaterX,
                eaterY,
                CreateFedCell(currentEater, eaterRules, consumedEnergy, consumedEnergy)
                    .WithBehaviorState(
                        SpeciesBehaviorState.Eating,
                        Math.Max(1, currentEater.BehaviorStateTicks)));
            next.SetCell(meatX, meatY, meat.WithMeatEnergy(availableEnergy - consumedEnergy));
            metrics?.RecordFoodAction(eater.SpeciesId, successful: true, consumedAmount: consumedEnergy);
            metrics?.RecordActionCue(SimulationActionKind.Ate, eaterX, eaterY, currentEater);
            return true;
        }

        static bool IsSameSpecies(SpeciesCell cell, SpeciesId species)
        {
            return (cell.IsPlantResource || cell.IsCreature) && cell.SpeciesId == species;
        }

        static int GetFirstPlantEnergyValue(IReadOnlyDictionary<SpeciesId, SpeciesRules> rules)
        {
            var entry = GetFirstPlant(rules);
            return entry.HasValue ? entry.Value.Value.EnergyValue : 1;
        }

        static KeyValuePair<SpeciesId, SpeciesRules>? GetFirstPlant(
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules)
        {
            KeyValuePair<SpeciesId, SpeciesRules>? result = null;
            foreach (var entry in rules)
            {
                if (!IsPlantSpecies(entry.Key, entry.Value)
                    || (result.HasValue && string.CompareOrdinal(entry.Key.Value, result.Value.Key.Value) >= 0))
                {
                    continue;
                }

                result = entry;
            }

            return result;
        }

        static bool IsPlantSpecies(SpeciesId species, SpeciesRules rules)
        {
            return rules.IsPlant || species == SpeciesIds.Plant;
        }

        static SpeciesId GetResourceSpeciesId(SpeciesCell cell)
        {
            return cell.ResourceSpeciesId.IsValid ? cell.ResourceSpeciesId : cell.SpeciesId;
        }

        static int GetReproductionEnergy(SpeciesCell cell)
        {
            return cell.IsCreature
                ? cell.Energy
                : (int)(cell.IsTerrainResource ? cell.TerrainEnergy : cell.FoodReserve);
        }

        static bool IsAttendingSurvivalNeed(SpeciesBehaviorState state) => state is SpeciesBehaviorState.SeekingWater
            or SpeciesBehaviorState.SeekingCover or SpeciesBehaviorState.Drinking or SpeciesBehaviorState.Resting
            or SpeciesBehaviorState.Sleeping;

        static bool IsForagingState(SpeciesBehaviorState state)
        {
            return state == SpeciesBehaviorState.Hunting
                || state == SpeciesBehaviorState.Eating
                || state == SpeciesBehaviorState.Attacking;
        }

        static bool HasReproductionEnergy(SpeciesCell cell, SpeciesRules rules)
        {
            if (cell.IsCreature && rules.IsStarving(cell.Energy))
                return false;

            if (rules.MatingEnergyThresholdFraction <= 0f
                && rules.ForagesUntilFull
                && cell.ForagePhase != ForageReservePhase.Full
                && cell.Energy < rules.MaximumEnergy)
            {
                return false;
            }

            return rules.HasMatingEnergy(GetReproductionEnergy(cell));
        }

        static bool HasReproductionEnergyAfterMetabolism(SpeciesCell cell, SpeciesRules rules)
        {
            if (cell.IsCreature && rules.IsStarving(cell.Energy))
                return false;

            if (rules.MatingEnergyThresholdFraction <= 0f || !cell.IsCreature)
            {
                return HasReproductionEnergy(cell, rules);
            }

            var decisionEnergy = cell.Energy;
            if (cell.BehaviorState == SpeciesBehaviorState.Mating
                && rules.Metabolism > 0
                && cell.Age % rules.EnergyLossIntervalTicks == 0)
            {
                decisionEnergy += rules.Metabolism;
            }

            if (rules.MatingEnergyThresholdFraction <= 0f
                && rules.ForagesUntilFull
                && cell.ForagePhase != ForageReservePhase.Full
                && decisionEnergy < rules.MaximumEnergy)
            {
                return false;
            }

            return rules.HasMatingEnergy(decisionEnergy);
        }

        internal static bool CanSeekMate(SpeciesCell cell, SpeciesRules rules)
        {
            return cell.IsCreature
                && rules.ReproductionChance > 0f
                && rules.ReproductionNeighborCount > 0
                && cell.ReproductionCooldownTicksRemaining <= 0
                && cell.PendingLitterSize == 0
                && HasReproductionEnergy(cell, rules);
        }

        static SpeciesCell ConsumeReproductionEnergy(SpeciesCell cell, int amount)
        {
            if (cell.IsCreature)
            {
                return cell.WithEntity(
                    cell.SpeciesId,
                    cell.Health,
                    cell.Energy - amount,
                    cell.Age,
                    cell.FoodEaten,
                    cell.FoodReserve,
                    cell.IsAlpha);
            }

            var remaining = Math.Max(0f, (cell.IsTerrainResource ? cell.TerrainEnergy : cell.FoodReserve) - amount);
            return cell.IsTerrainResource
                ? cell.WithTerrainEnergy(remaining)
                : new SpeciesCell(
                    cell.SpeciesId,
                    cell.Health,
                    cell.Energy,
                    cell.Age,
                    cell.FoodEaten,
                    remaining);
        }

        static SpeciesCell WithCreatureEnergy(SpeciesCell cell, int energy)
        {
            return cell.IsCreature
                ? cell.WithEntity(
                    cell.SpeciesId,
                    cell.Health,
                    energy,
                    cell.Age,
                    cell.FoodEaten,
                    cell.FoodReserve,
                    cell.IsAlpha)
                : cell;
        }

        static int CountNearbySpecies(
            Grid<SpeciesCell> grid,
            int x,
            int y,
            SpeciesId species,
            int excludeX,
            int excludeY)
        {
            var count = 0;
            foreach (var offset in grid.GetPattern(x, y, NearbyPattern).Offsets)
            {
                var neighborXResolved = grid.TryResolveOffset(x, y, offset, out var neighborX, out var neighborY);
                if (!neighborXResolved
                    || (neighborX == excludeX && neighborY == excludeY)) continue;
                if (IsSameSpecies(grid.GetCell(neighborX, neighborY), species)) count++;
            }

            return count;
        }

        static int CountPatternSpeciesNeighbors(
            Grid<SpeciesCell> grid,
            int x,
            int y,
            SpeciesId species,
            GridPattern pattern,
            int excludeX,
            int excludeY)
        {
            var count = 0;
            foreach (var offset in grid.GetPattern(x, y, pattern).Offsets)
            {
                var neighborXResolved = grid.TryResolveOffset(x, y, offset, out var neighborX, out var neighborY);
                if (!neighborXResolved
                    || (neighborX == excludeX && neighborY == excludeY))
                {
                    continue;
                }

                if (grid.TryGetCell(neighborX, neighborY, out var neighbor)
                    && IsSameSpecies(neighbor, species))
                {
                    count++;
                }
            }

            return count;
        }

        static bool IsOvercrowded(
            Grid<SpeciesCell> grid,
            int x,
            int y,
            SpeciesId species,
            SpeciesRules speciesRules)
        {
            return speciesRules.MaxReproductionGroupSize > 0
                && CountPatternSpeciesNeighbors(
                    grid,
                    x,
                    y,
                    species,
                    speciesRules.ReproductionPattern,
                    excludeX: -1,
                    excludeY: -1) + 1
                    > speciesRules.MaxReproductionGroupSize + speciesRules.CrowdingTolerance;
        }

        static Dictionary<SpeciesId, int> CountSpeciesPopulations(
            Grid<SpeciesCell> grid,
            bool includePendingLitters,
            int hiddenRabbits = 0)
        {
            var counts = new Dictionary<SpeciesId, int>();
            foreach (var position in grid.Topology.PlayableCoordinates)
            {
                var cell = grid.GetCell(position.x, position.y);
                if (cell.IsCreature)
                {
                    AddSpeciesPopulation(counts, cell.SpeciesId,
                        1 + (includePendingLitters ? cell.PendingLitterSize : 0));
                }
                else if (cell.IsPlantResource)
                {
                    AddSpeciesPopulation(counts, GetResourceSpeciesId(cell), 1);
                }
            }

            if (hiddenRabbits > 0)
            {
                AddSpeciesPopulation(counts, RabbitSpeciesId, hiddenRabbits);
            }

            return counts;
        }

        static void AddSpeciesPopulation(
            Dictionary<SpeciesId, int> counts,
            SpeciesId species,
            int amount)
        {
            counts[species] = (counts.TryGetValue(species, out var current) ? current : 0) + amount;
        }

        static int GetIndex<T>(Grid<T> grid, int x, int y)
        {
            return x + y * grid.Width;
        }

        static int[] CreateShuffledIndices(int count, System.Random random)
        {
            var indices = new int[count];
            for (var index = 0; index < count; index++)
            {
                indices[index] = index;
            }

            for (var index = count - 1; index > 0; index--)
            {
                var swapIndex = random.Next(index + 1);
                var temporary = indices[index];
                indices[index] = indices[swapIndex];
                indices[swapIndex] = temporary;
            }

            return indices;
        }
    }
}

namespace SaltyGame
{
    /// <summary>
    /// Chooses a creature's short-term behavior state. It never mutates world
    /// rules; SpeciesSimulation remains responsible for resolving actions.
    /// </summary>
    public static class SpeciesBehaviorSystem
    {
        const int SleepAfterIdleTicks = 10;
        static readonly SpeciesId FoxSpeciesId = new SpeciesId("fox");

        public static void Update(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            System.Random random,
            SpeciesSimulationMetrics metrics = null,
            Grid<SpeciesCell> previousSource = null,
            SpeciesExperimentalOptions experimentalOptions = null) =>
            UpdateWithEncounters(source, next, rules, random, metrics, previousSource, experimentalOptions, null);

        internal static void UpdateWithEncounters(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            System.Random random,
            SpeciesSimulationMetrics metrics,
            Grid<SpeciesCell> previousSource,
            SpeciesExperimentalOptions experimentalOptions,
            CreatureProgression creatureProgression,
            int seed = 0)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (next == null)
            {
                throw new ArgumentNullException(nameof(next));
            }

            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            if (source.Width != next.Width || source.Height != next.Height)
            {
                throw new ArgumentException("The source and next grids must have matching dimensions.", nameof(next));
            }

            if (previousSource != null
                && (source.Width != previousSource.Width || source.Height != previousSource.Height))
            {
                throw new ArgumentException(
                    "The source and previous grids must have matching dimensions.",
                    nameof(previousSource));
            }

            var previousEntityPositions = previousSource == null
                ? null
                : SpeciesPerception.BuildEntityPositionIndex(previousSource);
            var needs = creatureProgression?.Needs;
            Func<int, int, bool> isCovered = needs == null ? null : needs.IsCovered;
            metrics?.BeginBehaviorTracking(source);
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (!source.IsPlayableCell(x, y)) continue;
                    var cell = source.GetCell(x, y);
                    if (!cell.IsCreature || !rules.TryGetValue(cell.SpeciesId, out var speciesRules))
                    {
                        continue;
                    }

                    var pursuedPreyId = creatureProgression?.GetPursuedPrey(cell.EntityId) ?? 0;
                    var trackedCell = UpdateTracking(source, next, x, y, cell, speciesRules, random, rules, seed, metrics,
                        pursuedPreyId, isCovered);
                    var perceivedCell = UpdateScentMemory(
                        source, next, x, y, trackedCell, speciesRules, metrics,
                        experimentalOptions ?? SpeciesExperimentalOptions.None);

                    var state = ChooseState(
                        source,
                        x,
                        y,
                        perceivedCell,
                        speciesRules,
                        rules,
                        random,
                        previousEntityPositions,
                        out var huntTargetId,
                        seed,
                        metrics,
                        pursuedPreyId,
                        creatureProgression,
                        isCovered);
                    if (creatureProgression != null && speciesRules.Role == SpeciesRole.Carnivore
                        && (speciesRules.DietTargetId == creatureProgression.Species || cell.SpeciesId == creatureProgression.Species)
                        && (state == SpeciesBehaviorState.Hunting || state == SpeciesBehaviorState.Attacking))
                        creatureProgression.ObserveHunt(cell.EntityId, huntTargetId);
                    var transitioned = state != cell.BehaviorState;
                    var stateTicks = !transitioned
                        ? cell.BehaviorStateTicks + 1
                        : 1;
                    if (transitioned && metrics != null && metrics.IsTrackedBehaviorCell(cell.SpeciesId, x, y))
                    {
                        metrics.RecordTrackedTransition(
                            cell.SpeciesId,
                            cell.EntityId,
                            cell.Age,
                            x,
                            y,
                            cell.BehaviorState,
                            state);
                        Debug.Log(
                            $"[FSM][Tracked] {SpeciesSimulation.FormatTrackedEntityId(cell.SpeciesId, cell.EntityId)} age {cell.Age} at ({x},{y}) "
                            + $"Previous: {cell.BehaviorState}, Current: {state}");
                    }
                    next.SetCell(x, y, next.GetCell(x, y).WithBehaviorState(state, stateTicks));
                    metrics?.RecordState(cell.SpeciesId, state, transitioned);
                }
            }
        }

        static SpeciesCell UpdateTracking(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules speciesRules,
            System.Random random,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            int seed,
            SpeciesSimulationMetrics metrics,
            long pursuedPreyId,
            Func<int, int, bool> isCovered)
        {
            var updated = next.GetCell(x, y);
            if (speciesRules.TrackingPersistenceSteps > 0
                && ShouldForage(cell, speciesRules)
                && SpeciesPerception.TryFindFoodTarget(
                    source,
                    x,
                    y,
                    speciesRules,
                    random,
                    out var visibleFood, rules, seed, metrics, pursuedPreyId, isCovered)
                && visibleFood.Cell.IsCreature)
            {
                updated = updated.WithTrackingTarget(
                    visibleFood.Cell.EntityId,
                    visibleFood.Location.x,
                    visibleFood.Location.y,
                    speciesRules.TrackingPersistenceSteps);
            }
            else
            {
                var trackedFood = default(SpeciesPerceivedTarget);
                var hasLiveTrackedFood = cell.TrackingTargetEntityId > 0
                    && SpeciesPerception.TryFindTrackedFoodTarget(
                        source,
                        cell,
                        speciesRules,
                        out trackedFood);
                var remaining = Math.Max(0, cell.TrackingTicksRemaining - 1);
                updated = hasLiveTrackedFood && remaining > 0
                    ? updated.WithTrackingTarget(
                        cell.TrackingTargetEntityId,
                        trackedFood.Location.x,
                        trackedFood.Location.y,
                        remaining)
                    : updated.WithTrackingTarget(0, 0, 0, 0);
            }

            next.SetCell(x, y, updated);
            return updated;
        }

        static SpeciesCell UpdateScentMemory(
            Grid<SpeciesCell> source,
            Grid<SpeciesCell> next,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules rules,
            SpeciesSimulationMetrics metrics,
            SpeciesExperimentalOptions experimentalOptions)
        {
            if (rules.Role != SpeciesRole.Carnivore)
            {
                return cell;
            }

            var memory = cell.ScentMemory.Advance();
            if (!rules.DietTargetId.HasValue || !ShouldForage(cell, rules))
            {
                var resting = cell.WithScentMemory(memory);
                next.SetCell(x, y, resting);
                return resting;
            }

            if (memory.IsActive && !memory.SniffedDropping)
            {
                var marker = source.GetCell(memory.X, memory.Y).ScentMarker;
                if (!marker.IsActive || marker.OwnerEntityId != memory.TargetEntityId)
                {
                    memory = default;
                }
                else if (marker.IsDropping
                    && source.GetDistance(x, y, memory.X, memory.Y) <= 1)
                {
                    metrics?.Record(cell.SpeciesId, scentDroppingSniffs: 1);
                    memory = new SpeciesScentMemory(
                        memory.TargetEntityId,
                        memory.X,
                        memory.Y,
                        SpeciesPerception.BaseScentDurationTicks,
                        sniffedDropping: true);
                }
            }

            if (source.GetCell(x, y).Age % SpeciesPerception.ScentSampleIntervalTicks == 0)
            {
                if (memory.IsActive && memory.SniffedDropping
                    && SpeciesPerception.TryFindSniffedTarget(
                        source, x, y, rules.DietTargetId.Value, memory.TargetEntityId,
                        out var scentedPrey))
                {
                    memory = new SpeciesScentMemory(
                        memory.TargetEntityId,
                        scentedPrey.Location.x,
                        scentedPrey.Location.y,
                        SpeciesPerception.BaseScentDurationTicks,
                        sniffedDropping: true);
                    metrics?.Record(cell.SpeciesId, scentTrackSamples: 1);
                }
                else if (!memory.SniffedDropping
                    && SpeciesPerception.TryFindDroppingScent(
                        source, x, y, rules.DietTargetId.Value,
                        out var dropping, out var marker))
                {
                    if (!memory.IsActive || memory.TargetEntityId != marker.OwnerEntityId
                        || memory.X != dropping.Location.x || memory.Y != dropping.Location.y)
                    {
                        metrics?.Record(cell.SpeciesId, scentDroppingDetections: 1);
                    }

                    var sniffed = source.GetDistance(
                        x, y, dropping.Location.x, dropping.Location.y) <= 1;
                    if (sniffed)
                    {
                        metrics?.Record(cell.SpeciesId, scentDroppingSniffs: 1);
                    }

                    memory = new SpeciesScentMemory(
                        marker.OwnerEntityId,
                        dropping.Location.x,
                        dropping.Location.y,
                        SpeciesPerception.BaseScentDurationTicks,
                        sniffedDropping: sniffed);
                }
                else if (!memory.IsActive
                    && (cell.SpeciesId != FoxSpeciesId
                        || experimentalOptions.FoxOrdinaryMovementScentEnabled)
                    && SpeciesPerception.TryFindMovementScent(
                        source, x, y, rules.DietTargetId.Value,
                        out var movement, out var movementMarker))
                {
                    metrics?.Record(cell.SpeciesId, scentOrdinaryDetections: 1);
                    memory = new SpeciesScentMemory(
                        movementMarker.OwnerEntityId,
                        movement.Location.x,
                        movement.Location.y,
                        SpeciesPerception.BaseScentDurationTicks,
                        sniffedDropping: false);
                }
            }

            var updated = cell.WithScentMemory(memory);
            next.SetCell(x, y, updated);
            return updated;
        }

        static SpeciesBehaviorState ChooseState(
            Grid<SpeciesCell> cells,
            int x,
            int y,
            SpeciesCell cell,
            SpeciesRules speciesRules,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            System.Random random,
            IReadOnlyDictionary<long, Vector2Int> previousEntityPositions,
            out long huntTargetId,
            int seed,
            SpeciesSimulationMetrics metrics,
            long pursuedPreyId,
            CreatureProgression creatureProgression,
            Func<int, int, bool> isCovered)
        {
            huntTargetId = 0;
            var needs = creatureProgression?.Needs;
            var dehydrated = needs?.Get(cell.EntityId).IsDehydrated == true;
            if (previousEntityPositions != null
                && SpeciesPerception.TryFindApproachingThreatTarget(
                    cells,
                    x,
                    y,
                    cell,
                    cell.SpeciesId,
                    rules,
                    previousEntityPositions,
                    random,
                    out _)
                && !SpeciesPerception.IsSafeFromThreats(
                    cells,
                    x,
                    y,
                    cell.SpeciesId,
                    rules))
            {
                return SpeciesBehaviorState.Threatened;
            }

            if (speciesRules.Role == SpeciesRole.Herbivore
                && SpeciesPerception.TryFindThreatTarget(
                    cells,
                    x,
                    y,
                    cell.SpeciesId,
                    rules,
                    random,
                    out var visibleThreat)
                && (!dehydrated
                    || cells.GetDistance(x, y, visibleThreat.Location.x, visibleThreat.Location.y) <= 2
                    || !SpeciesPerception.IsSafeFromThreats(cells, x, y, cell.SpeciesId, rules)))
            {
                return SpeciesBehaviorState.Threatened;
            }

            var starving = speciesRules.IsStarving(cell.Energy);
            if (needs != null)
            {
                var hungry = ShouldForage(cell, speciesRules);
                var committed = pursuedPreyId > 0 || cell.BehaviorState == SpeciesBehaviorState.Attacking
                    || (cell.BehaviorState == SpeciesBehaviorState.Eating && hungry);
                if (needs.ChooseAction(cell, x, y, cells.Width, starving, hungry, committed) is { } survivalAction)
                    return survivalAction;
            }
            if (starving || (speciesRules.ForageThresholdFraction > 0f
                && ShouldForage(cell, speciesRules)))
            {
                if (SpeciesPerception.TryFindFoodTarget(
                    cells,
                    x,
                    y,
                    speciesRules,
                    random,
                    out var priorityFood, rules, seed, metrics, pursuedPreyId, isCovered))
                {
                    huntTargetId = priorityFood.Cell.EntityId;
                    return IsAdjacent(cells, x, y, priorityFood.Location)
                        ? priorityFood.Cell.IsCreature
                            ? SpeciesBehaviorState.Attacking
                            : SpeciesBehaviorState.Eating
                        : SpeciesBehaviorState.Hunting;
                }

                if (SpeciesPerception.TryFindTrackedFoodTarget(cells, cell, speciesRules, out var tracked))
                {
                    huntTargetId = tracked.Cell.EntityId;
                    return SpeciesBehaviorState.Hunting;
                }

                if (SpeciesPerception.TryFindScentMemoryTarget(cells, cell.ScentMemory, out _))
                {
                    if (SpeciesPerception.GetPreyCamouflageChance(cell, speciesRules, rules) <= 0f)
                        huntTargetId = cell.ScentMemory.TargetEntityId;
                    return SpeciesBehaviorState.Hunting;
                }

                if (starving)
                    return SpeciesBehaviorState.Hunting;
            }

            var rabbitCourtship = creatureProgression?.UsesRabbitCourtship(cell.SpeciesId) == true;
            if (rabbitCourtship && creatureProgression.IsTakingCourtshipBreak(cell.EntityId) && !ShouldForage(cell, speciesRules))
                return SpeciesBehaviorState.Resting;
            var maySeekMate = !rabbitCourtship || (creatureProgression.CanSeekRabbitMate(cell)
                && (!creatureProgression.IsWaitingForSharedExperience(cell.EntityId) || !ShouldForage(cell, speciesRules)));
            if ((maySeekMate || cell.BehaviorState != SpeciesBehaviorState.Mating)
                && (creatureProgression?.Needs == null || cell.BehaviorState != SpeciesBehaviorState.Sleeping)
                && speciesRules.TryGetBehaviorStateRule(cell.BehaviorState, out var activeStateRule)
                && cell.BehaviorStateTicks < activeStateRule.MinimumDurationTicks)
            {
                return cell.BehaviorState;
            }

            Predicate<SpeciesCell> eligibleMate = rabbitCourtship
                ? candidate => creatureProgression.CanPair(cell.EntityId, candidate.EntityId)
                    && creatureProgression.CanSeekRabbitMate(candidate)
                    && SpeciesSimulation.CanSeekMate(candidate, speciesRules)
                : null;
            var hasReadyMate = maySeekMate
                && SpeciesSimulation.CanSeekMate(cell, speciesRules)
                && SpeciesPerception.TryFindMateTarget(
                    cells,
                    x,
                    y,
                    cell.SpeciesId,
                    speciesRules,
                    random,
                    out var mate,
                    eligibleMate)
                && CanSeekMate(mate.Cell, speciesRules)
                && mate.Cell.ReproductionCooldownTicksRemaining <= 0
                && HasReproductionNeighbor(cells, x, y, cell.SpeciesId, speciesRules, eligibleMate);
            if (hasReadyMate)
            {
                return SpeciesBehaviorState.Mating;
            }

            if (ShouldForage(cell, speciesRules)
                && SpeciesPerception.TryFindFoodTarget(
                    cells,
                    x,
                    y,
                    speciesRules,
                    random,
                    out var food, rules, seed, metrics, pursuedPreyId, isCovered))
            {
                huntTargetId = food.Cell.EntityId;
                return IsAdjacent(cells, x, y, food.Location)
                    ? food.Cell.IsCreature
                        ? SpeciesBehaviorState.Attacking
                        : SpeciesBehaviorState.Eating
                    : SpeciesBehaviorState.Hunting;
            }

            if (ShouldForage(cell, speciesRules)
                && SpeciesPerception.TryFindTrackedFoodTarget(cells, cell, speciesRules, out var trackedFood))
            {
                huntTargetId = trackedFood.Cell.EntityId;
                return SpeciesBehaviorState.Hunting;
            }

            if (ShouldForage(cell, speciesRules)
                && SpeciesPerception.TryFindScentMemoryTarget(cells, cell.ScentMemory, out _))
            {
                if (SpeciesPerception.GetPreyCamouflageChance(cell, speciesRules, rules) <= 0f)
                    huntTargetId = cell.ScentMemory.TargetEntityId;
                return SpeciesBehaviorState.Hunting;
            }

            if (cell.BehaviorState == SpeciesBehaviorState.Threatened)
            {
                return SpeciesBehaviorState.Wandering;
            }

            if (creatureProgression?.Needs == null && cell.BehaviorState == SpeciesBehaviorState.Wandering
                && cell.BehaviorStateTicks >= SleepAfterIdleTicks
                && random.NextDouble() < 0.02d)
            {
                return SpeciesBehaviorState.Sleeping;
            }

            return SpeciesBehaviorState.Wandering;
        }

        static bool HasReproductionEnergy(SpeciesCell cell, SpeciesRules rules)
        {
            return !rules.IsStarving(cell.Energy) && rules.HasMatingEnergy(cell.Energy);
        }

        static bool CanSeekMate(SpeciesCell cell, SpeciesRules rules)
        {
            return (rules.MatingEnergyThresholdFraction > 0f
                    || !rules.ForagesUntilFull
                    || cell.ForagePhase == ForageReservePhase.Full
                    || cell.Energy >= rules.MaximumEnergy)
                && HasReproductionEnergy(cell, rules);
        }

        static bool ShouldForage(SpeciesCell cell, SpeciesRules rules)
        {
            if (!rules.DietTargetId.HasValue)
            {
                return false;
            }

            if (rules.IsStarving(cell.Energy))
                return true;

            if (rules.ForagesUntilFull)
            {
                return cell.Energy < rules.ForageBelowEnergy
                    || (cell.ForagePhase == ForageReservePhase.Refilling
                        && cell.Energy < rules.MaximumEnergy);
            }

            return rules.ForageThresholdFraction > 0f && rules.MaximumEnergy > 0
                ? cell.Energy < rules.ForageThresholdEnergy
                : cell.Energy <= rules.ForageBelowEnergy;
        }

        static bool HasReproductionNeighbor(
            Grid<SpeciesCell> cells,
            int x,
            int y,
            SpeciesId species,
            SpeciesRules speciesRules,
            Predicate<SpeciesCell> eligibleMate)
        {
            var requiredNeighbors = Math.Max(1, speciesRules.ReproductionNeighborCount);
            var neighbors = 0;
            var hasEligibleMate = eligibleMate == null;
            foreach (var offset in cells.GetPattern(x, y, speciesRules.ReproductionPattern).Offsets)
            {
                if (cells.TryGetCellAtOffset(x, y, offset, out var neighbor)
                    && neighbor.IsCreature
                    && neighbor.SpeciesId == species)
                {
                    neighbors++;
                    hasEligibleMate |= eligibleMate?.Invoke(neighbor) == true;
                }
            }

            return hasEligibleMate && neighbors >= requiredNeighbors
                && (speciesRules.MaxReproductionGroupSize <= 0
                    || neighbors + 1 < speciesRules.MaxReproductionGroupSize);
        }

        static bool IsAdjacent(Grid<SpeciesCell> cells, int x, int y, Vector2Int target)
        {
            return cells.GetDistance(x, y, target.x, target.y) <= 1;
        }
    }
}
