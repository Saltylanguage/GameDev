using System;
using System.Collections.Generic;

namespace SaltyGame
{
    public sealed class SpeciesSimulationRunner
    {
        CellularSimData simulationData;
        IReadOnlyDictionary<SpeciesId, SpeciesRules> rules;
        readonly float stepSeconds;
        readonly int maxPopulation;
        readonly SpeciesCombatResolutionMode combatResolutionMode;
        readonly SpeciesAttackOpportunityMode attackOpportunityMode;
        readonly bool stopOnPlayerExtinction;
        readonly Action<int> creditTrinketFieldData;
        SpeciesExperimentalOptions experimentalOptions;
        Grid<SpeciesCell> previousCells;

        public SpeciesSimulationRunner(
            SimulationRunState run,
            IReadOnlyDictionary<SpeciesId, SpeciesRules> rules,
            float stepSeconds,
            int maxPopulation = 0,
            SpeciesCombatResolutionMode combatResolutionMode = SpeciesCombatResolutionMode.OpposedRoll,
            SpeciesAttackOpportunityMode attackOpportunityMode = SpeciesAttackOpportunityMode.Natural,
            SpeciesExperimentalOptions experimentalOptions = null,
            IEnumerable<SpeciesUpgradeSnapshot> upgradeLoadout = null,
            bool stopOnPlayerExtinction = true)
        {
            Run = run ?? throw new ArgumentNullException(nameof(run));
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (stepSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(stepSeconds), stepSeconds, "Simulation step must be greater than zero.");
            }

            this.stepSeconds = stepSeconds;
            if (maxPopulation < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPopulation), maxPopulation, "Maximum population cannot be negative.");
            }

            this.maxPopulation = maxPopulation;
            this.combatResolutionMode = combatResolutionMode;
            this.attackOpportunityMode = attackOpportunityMode;
            this.stopOnPlayerExtinction = stopOnPlayerExtinction;
            this.experimentalOptions = experimentalOptions ?? SpeciesExperimentalOptions.None;
            Run.SetUpgradeLoadout(upgradeLoadout, this.experimentalOptions.CoupledSpeciesResponsesEnabled);
        }

        [Obsolete("Use the SpeciesId overload instead.")]
        public SpeciesSimulationRunner(
            SimulationRunState run,
            IReadOnlyDictionary<SpeciesArchetype, SpeciesRules> rules,
            float stepSeconds,
            int maxPopulation = 0)
            : this(run, SpeciesIdConversions.FromLegacy(rules), stepSeconds, maxPopulation)
        {
        }

        public SpeciesSimulationRunner(
            SimulationRunState run,
            CellularSimData simulationData,
            SpeciesCombatResolutionMode combatResolutionMode = SpeciesCombatResolutionMode.OpposedRoll,
            SpeciesAttackOpportunityMode attackOpportunityMode = SpeciesAttackOpportunityMode.Natural,
            SpeciesExperimentalOptions experimentalOptions = null,
            IEnumerable<SpeciesUpgradeSnapshot> upgradeLoadout = null,
            bool stopOnPlayerExtinction = true,
            Action<int> creditTrinketFieldData = null)
        {
            Run = run ?? throw new ArgumentNullException(nameof(run));
            this.simulationData = simulationData ?? throw new ArgumentNullException(nameof(simulationData));
            rules = simulationData.SpeciesRules;
            stepSeconds = simulationData.StepInterval;
            maxPopulation = simulationData.MaxPopulation;
            this.combatResolutionMode = combatResolutionMode;
            this.attackOpportunityMode = attackOpportunityMode;
            this.stopOnPlayerExtinction = stopOnPlayerExtinction;
            this.creditTrinketFieldData = creditTrinketFieldData;
            this.experimentalOptions = experimentalOptions ?? SpeciesExperimentalOptions.None;
            if (Run.TargetTicks == 0)
            {
                Run.SetTargetTicks(simulationData.RunTicks);
            }
            Run.SetUpgradeLoadout(upgradeLoadout, this.experimentalOptions.CoupledSpeciesResponsesEnabled);
            Run.SetRulesetFingerprint(simulationData.Fingerprint);
        }

        public SimulationRunState Run { get; }
        public float StepSeconds => stepSeconds;
        internal SpeciesExperimentalOptions ExperimentalOptions => experimentalOptions;
        internal SpeciesCombatResolutionMode CombatResolutionMode => combatResolutionMode;
        internal SpeciesAttackOpportunityMode AttackOpportunityMode => attackOpportunityMode;
        internal bool StopOnPlayerExtinction => stopOnPlayerExtinction;
        public bool TryGetCurrentRules(SpeciesId species, out SpeciesRules currentRules)
        {
            if (rules != null && rules.TryGetValue(species, out currentRules)) return true;
            currentRules = null;
            return false;
        }

        public SimulationRunCheckpoint CreateCheckpoint()
        {
            return Run.CreateCheckpoint(previousCells);
        }

        public static SpeciesSimulationRunner RestoreCheckpoint(
            SimulationRunCheckpoint checkpoint,
            CellularSimData simulationData,
            SpeciesCombatResolutionMode combatResolutionMode = SpeciesCombatResolutionMode.OpposedRoll,
            SpeciesAttackOpportunityMode attackOpportunityMode = SpeciesAttackOpportunityMode.Natural,
            SpeciesExperimentalOptions experimentalOptions = null,
            Action<int> creditTrinketFieldData = null,
            bool stopOnPlayerExtinction = true)
        {
            if (checkpoint == null)
            {
                throw new ArgumentNullException(nameof(checkpoint));
            }

            if (simulationData == null)
            {
                throw new ArgumentNullException(nameof(simulationData));
            }

            var restoredRun = checkpoint.Restore();
            if (restoredRun.Cells.Topology.Fingerprint != simulationData.Topology.Fingerprint)
                throw new ArgumentException("Checkpoint topology does not match the simulation data.", nameof(simulationData));
            var runner = new SpeciesSimulationRunner(
                restoredRun,
                simulationData,
                combatResolutionMode,
                attackOpportunityMode,
                experimentalOptions,
                checkpoint.UpgradeLoadout,
                stopOnPlayerExtinction,
                creditTrinketFieldData: creditTrinketFieldData);
            runner.previousCells = checkpoint.CopyPreviousCells();
            return runner;
        }

        public void Start()
        {
            Run.Start();
        }

        public void Pause()
        {
            Run.Pause();
        }

        public void Resume()
        {
            Run.Resume();
        }

        public void Restart()
        {
            Run.Restart();
            previousCells = null;
        }

        public bool TryStartNextSimulationNode(int nodeNumber, out string error)
        {
            return TryStartNextSimulationNode(nodeNumber, null, out error);
        }

        public bool TryStartNextSimulationNode(
            int nodeNumber,
            IReadOnlyDictionary<SpeciesId, int> fixedPopulationOverrides,
            out string error)
        {
            error = null;
            if (simulationData == null || Run.Status != SimulationRunStatus.AwaitingDecision || nodeNumber < 2)
            {
                error = "A new simulation node requires an authored scenario at a node boundary.";
                return false;
            }

            var populations = new Dictionary<SpeciesId, int>(simulationData.StartingPopulations);
            if (fixedPopulationOverrides != null)
            {
                foreach (var entry in fixedPopulationOverrides)
                {
                    if (entry.Key == Run.PlayerSpeciesId)
                    {
                        error = "The played species population must carry over from the previous node.";
                        return false;
                    }
                    if (!simulationData.SpeciesRules.ContainsKey(entry.Key) || entry.Value < 0)
                    {
                        error = $"The next node has an invalid fixed population override for {entry.Key}.";
                        return false;
                    }
                    populations[entry.Key] = entry.Value;
                }
            }
            foreach (var species in simulationData.SpeciesRules.Keys)
            {
                if (!populations.ContainsKey(species))
                {
                    error = $"The next node needs a fixed starting population for {species}.";
                    return false;
                }
            }
            populations[Run.PlayerSpeciesId] = Run.CapturePopulation().GetCount(Run.PlayerSpeciesId);
            try
            {
                var freshData = simulationData.WithStartingPopulations(populations);
                var nodeSeed = unchecked(Run.Seed + nodeNumber * 1000003);
                var freshGrid = SpeciesInitialGridFactory.Create(freshData, nodeSeed);
                Run.InstallNextSimulationGrid(freshGrid, nodeNumber, nodeSeed);
                previousCells = null;
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException
                || exception is InvalidOperationException || exception is OverflowException)
            {
                error = exception.Message;
                return false;
            }
        }

        public bool InstallBoundaryState(
            IReadOnlyDictionary<SpeciesId, SpeciesRules> nextRules,
            SpeciesExperimentalOptions nextExperimentalOptions,
            IEnumerable<SpeciesUpgradeSnapshot> nextUpgradeLoadout,
            SpeciesUpgradeSnapshot selectedUpgrade = null)
        {
            if (Run.Status != SimulationRunStatus.AwaitingDecision)
            {
                return false;
            }

            if (nextRules == null)
            {
                throw new ArgumentNullException(nameof(nextRules));
            }

            foreach (var entry in nextRules)
            {
                if (rules.TryGetValue(entry.Key, out var currentRules)
                    && entry.Value.MaximumHealth > currentRules.MaximumHealth)
                {
                    if (!Run.InstallBoundaryHealthBonus(
                        entry.Key,
                        entry.Value.MaximumHealth - currentRules.MaximumHealth))
                    {
                        return false;
                    }

                    previousCells = Run.Cells;
                }
            }

            if (selectedUpgrade != null && selectedUpgrade.PopulationToAdd > 0
                && (!nextRules.TryGetValue(selectedUpgrade.TargetSpecies, out var targetRules)
                    || !TryAddBoundaryPopulation(
                        selectedUpgrade.TargetSpecies, targetRules, selectedUpgrade.PopulationToAdd)))
            {
                return false;
            }

            if (simulationData != null)
            {
                var updatedData = simulationData;
                foreach (var entry in nextRules)
                {
                    if (!updatedData.SpeciesRules.TryGetValue(entry.Key, out var currentRules)
                        || !ReferenceEquals(currentRules, entry.Value))
                    {
                        updatedData = updatedData.WithSpeciesRules(entry.Key, entry.Value);
                    }
                }

                simulationData = updatedData;
                rules = updatedData.SpeciesRules;
                Run.SetRulesetFingerprint(updatedData.Fingerprint);
                if (Run.TargetTicks == 0)
                {
                    Run.SetTargetTicks(updatedData.RunTicks);
                }
            }
            else
            {
                rules = nextRules;
            }

            experimentalOptions = nextExperimentalOptions ?? SpeciesExperimentalOptions.None;
            Run.SetUpgradeLoadout(nextUpgradeLoadout, experimentalOptions.CoupledSpeciesResponsesEnabled);
            return true;
        }

        public bool ContinueWithFieldDataSpeciesRules(
            SpeciesId targetSpecies,
            SpeciesRules targetRules,
            float preContactAvoidanceChance,
            string effectsFingerprint,
            IEnumerable<SpeciesUpgradeSnapshot> activeUpgradeLoadout,
            int nextNodeNumber,
            out string error)
        {
            error = null;
            if (Run.Status != SimulationRunStatus.AwaitingDecision || !targetSpecies.IsValid || targetRules == null
                || float.IsNaN(preContactAvoidanceChance) || float.IsInfinity(preContactAvoidanceChance)
                || preContactAvoidanceChance < 0f || preContactAvoidanceChance > 1f)
                return false;

            var nextRules = new Dictionary<SpeciesId, SpeciesRules>();
            foreach (var entry in rules) nextRules[entry.Key] = entry.Value;
            nextRules[targetSpecies] = targetRules;
            var featureId = experimentalOptions.FeatureId;
            if (preContactAvoidanceChance > 0f && string.IsNullOrEmpty(featureId))
                featureId = SpeciesExperimentalOptions.BevExperimentalFeaturesId;
            var nextOptions = new SpeciesExperimentalOptions(
                featureId,
                experimentalOptions.FoxAttackCooldownTicks,
                preContactAvoidanceChance,
                experimentalOptions.CoupledSpeciesResponsesEnabled,
                experimentalOptions.FoxOrdinaryMovementScentEnabled);
            if (!InstallBoundaryState(nextRules, nextOptions, activeUpgradeLoadout ?? Run.UpgradeLoadout)) return false;
            if (!string.IsNullOrWhiteSpace(effectsFingerprint))
                Run.SetRulesetFingerprint(CombineFingerprint(Run.RulesetFingerprint, effectsFingerprint));
            if (nextNodeNumber > 0 && !TryStartNextSimulationNode(nextNodeNumber, out error)) return false;
            return Run.ContinueWithoutUpgrade();
        }

        static string CombineFingerprint(string rulesetFingerprint, string effectsFingerprint)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var source = (rulesetFingerprint ?? string.Empty) + "|" + effectsFingerprint;
                var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(source));
                var result = new System.Text.StringBuilder(bytes.Length * 2);
                foreach (var value in bytes) result.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return result.ToString();
            }
        }

        public bool TryAddBoundaryPopulation(SpeciesId species, int amount)
        {
            return TryAddBoundaryPopulation(species, amount, out _);
        }

        public bool TryAddBoundaryPopulation(SpeciesId species, int amount, out int added, bool ignorePopulationPool = false)
        {
            added = 0;
            if (Run.Status != SimulationRunStatus.AwaitingDecision
                || !rules.TryGetValue(species, out var targetRules))
            {
                return false;
            }

            return TryAddBoundaryPopulation(species, targetRules, amount, out added, ignorePopulationPool);
        }

        internal bool TryPrepareFieldDataPopulationChange(
            FieldDataPopulationInterventionKind kind,
            int seed,
            out PreparedFieldDataPopulationChange prepared,
            out string error)
        {
            prepared = null;
            error = null;
            if (Run.Status != SimulationRunStatus.AwaitingDecision)
            {
                error = "Population controls are only available at a completed round boundary.";
                return false;
            }

            if (!TryResolveIntervention(kind, out var species, out var quantity, out var addition)
                || !rules.TryGetValue(species, out var targetRules))
            {
                error = "The population control is not supported by this simulation.";
                return false;
            }

            var plant = targetRules.IsPlant;
            if (plant != (species == new SpeciesId("plant")))
            {
                error = "The configured species role does not match this population control.";
                return false;
            }

            var currentCells = Run.Cells;
            var currentPopulation = 0;
            var currentSpeciesPopulation = 0;
            var candidates = new List<int>();
            for (var y = 0; y < currentCells.Height; y++)
            {
                for (var x = 0; x < currentCells.Width; x++)
                {
                    if (!currentCells.IsPlayableCell(x, y)) continue;
                    var cell = currentCells.GetCell(x, y);
                    if (cell.IsCreature)
                    {
                        currentPopulation++;
                        if (!plant && cell.SpeciesId == species)
                        {
                            currentSpeciesPopulation++;
                            currentSpeciesPopulation += cell.PendingLitterSize;
                        }
                    }

                    if (cell.IsPlantResource)
                    {
                        currentPopulation++;
                        if (plant && GetPlantSpecies(cell) == species)
                        {
                            currentSpeciesPopulation++;
                        }
                    }

                    var matchesTarget = plant
                        ? cell.IsPlantResource && GetPlantSpecies(cell) == species
                        : cell.IsCreature && cell.SpeciesId == species;
                    if (addition
                        ? cell.IsPassable && (plant
                            ? !cell.IsPlantResource
                            : !cell.IsOccupied)
                        : matchesTarget)
                    {
                        candidates.Add(x + y * currentCells.Width);
                    }
                }
            }

            if (!plant && species == RabbitBurrows.Rabbit)
            {
                currentSpeciesPopulation += Run.HiddenRabbitCount;
            }

            if (addition && maxPopulation > 0 && quantity > maxPopulation - currentPopulation)
            {
                error = "The full population addition would exceed the simulation's maximum population.";
                return false;
            }

            if (addition && targetRules.MaximumPopulation > 0
                && quantity > targetRules.MaximumPopulation - currentSpeciesPopulation)
            {
                error = "The full population addition would exceed the species maximum population.";
                return false;
            }

            if (candidates.Count < quantity)
            {
                error = addition
                    ? "There are not enough valid cells for the full population addition."
                    : "There are not enough matching individuals for the full population removal.";
                return false;
            }

            var random = new Random(seed);
            for (var index = 0; index < quantity; index++)
            {
                var selectedIndex = index + random.Next(candidates.Count - index);
                var temporary = candidates[index];
                candidates[index] = candidates[selectedIndex];
                candidates[selectedIndex] = temporary;
            }

            var positions = new List<FieldDataPopulationPosition>(quantity);
            var nextCells = currentCells.Copy();
            var resourceTerrain = plant ? GetPlantResourceTerrain() : null;
            var energy = targetRules.MaximumEnergy > 0
                ? Math.Min(targetRules.MaximumEnergy, targetRules.StartingEnergy)
                : targetRules.StartingEnergy;
            for (var index = 0; index < quantity; index++)
            {
                var cellIndex = candidates[index];
                var x = cellIndex % currentCells.Width;
                var y = cellIndex / currentCells.Width;
                var cell = currentCells.GetCell(x, y);
                positions.Add(new FieldDataPopulationPosition(x, y));
                if (addition)
                {
                    nextCells.SetCell(x, y, plant
                        ? cell.WithPlantResource(resourceTerrain, species, targetRules.StartingFoodReserve)
                        : cell.WithEntity(species, targetRules.MaximumHealth, energy, 0, 0, 0f));
                }
                else
                {
                    nextCells.SetCell(x, y, plant ? cell.WithoutPlantResource() : cell.WithoutEntity());
                }
            }

            prepared = new PreparedFieldDataPopulationChange(
                currentCells, nextCells, kind, species, quantity, positions.AsReadOnly());
            return true;
        }

        internal bool CommitFieldDataPopulationChange(PreparedFieldDataPopulationChange prepared)
        {
            if (prepared == null
                || !Run.InstallFieldDataBoundaryCells(prepared.ExpectedCells, prepared.ResultCells,
                    prepared.SpeciesId, prepared.Kind == FieldDataPopulationInterventionKind.AddRabbit
                        || prepared.Kind == FieldDataPopulationInterventionKind.AddFox
                        || prepared.Kind == FieldDataPopulationInterventionKind.AddPlants
                        ? prepared.Quantity : -prepared.Quantity))
            {
                return false;
            }

            previousCells = Run.Cells;
            return true;
        }

        static bool TryResolveIntervention(
            FieldDataPopulationInterventionKind kind,
            out SpeciesId species,
            out int quantity,
            out bool addition)
        {
            switch (kind)
            {
                case FieldDataPopulationInterventionKind.AddRabbit:
                    species = new SpeciesId("rabbit");
                    quantity = 1;
                    addition = true;
                    return true;
                case FieldDataPopulationInterventionKind.RemoveRabbit:
                    species = new SpeciesId("rabbit");
                    quantity = 1;
                    addition = false;
                    return true;
                case FieldDataPopulationInterventionKind.AddFox:
                    species = new SpeciesId("fox");
                    quantity = 1;
                    addition = true;
                    return true;
                case FieldDataPopulationInterventionKind.RemoveFox:
                    species = new SpeciesId("fox");
                    quantity = 1;
                    addition = false;
                    return true;
                case FieldDataPopulationInterventionKind.AddPlants:
                    species = new SpeciesId("plant");
                    quantity = 5;
                    addition = true;
                    return true;
                case FieldDataPopulationInterventionKind.RemovePlants:
                    species = new SpeciesId("plant");
                    quantity = 5;
                    addition = false;
                    return true;
                default:
                    species = default;
                    quantity = 0;
                    addition = false;
                    return false;
            }
        }

        static SpeciesId GetPlantSpecies(SpeciesCell cell)
        {
            return cell.ResourceSpeciesId.IsValid ? cell.ResourceSpeciesId : cell.SpeciesId;
        }

        TerrainDefinition GetPlantResourceTerrain()
        {
            return simulationData != null
                && simulationData.TerrainDefinitions.TryGetValue(TerrainIds.Grass, out var terrain)
                ? terrain
                : TerrainDefaults.Grass;
        }

        bool TryAddBoundaryPopulation(SpeciesId species, SpeciesRules targetRules, int amount)
        {
            return TryAddBoundaryPopulation(species, targetRules, amount, out _);
        }

        bool TryAddBoundaryPopulation(SpeciesId species, SpeciesRules targetRules, int amount, out int added, bool ignorePopulationPool = false)
        {
            added = 0;
            if (Run.Status != SimulationRunStatus.AwaitingDecision)
            {
                return false;
            }
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (species == Run.PlayerSpeciesId && !ignorePopulationPool)
                amount = Math.Min(amount, Run.PopulationPoolSpace);
            if (amount == 0) return false;

            var currentCells = Run.Cells;
            var initialCells = Run.CopyInitialCells();
            if (!SpeciesSimulation.CanAddBoundaryPopulation(currentCells, amount, maxPopulation)
                || !SpeciesSimulation.CanAddBoundaryPopulation(initialCells, amount, maxPopulation)
                || !SpeciesSimulation.TryAddBoundaryPopulation(
                    currentCells, species, targetRules, amount, maxPopulation,
                    CreateBoundaryPopulationSeed(isRestartGrid: false), out var nextCells,
                    Run.HiddenRabbitCount)
                || !SpeciesSimulation.TryAddBoundaryPopulation(
                    initialCells, species, targetRules, amount, maxPopulation,
                    CreateBoundaryPopulationSeed(isRestartGrid: true), out var nextInitialCells)
                || !Run.InstallBoundaryPopulation(nextCells, nextInitialCells, species, amount))
            {
                return false;
            }

            previousCells = Run.Cells;
            added = amount;
            return true;
        }

        TerrainDefinition BoundaryPlantTerrain => simulationData != null
            && simulationData.TerrainDefinitions.TryGetValue(TerrainIds.Grass, out var authoredGrass)
                ? authoredGrass : TerrainDefaults.Grass;

        public bool CanChangeBoundaryPopulation(SpeciesId species, int requested, out int actual, out string reason)
        {
            actual = 0;
            reason = "Species is unavailable in this scenario.";
            return rules.TryGetValue(species, out var targetRules)
                && PopulationIntervention.TryPlan(Run, species, targetRules, requested, maxPopulation, BoundaryPlantTerrain,
                    out actual, out _, out reason);
        }

        public bool TryChangeBoundaryPopulation(SpeciesId species, int requested, string source, out int actual)
        {
            actual = 0;
            if (string.IsNullOrWhiteSpace(source) || !rules.TryGetValue(species, out var targetRules)
                || !PopulationIntervention.TryPlan(Run, species, targetRules, requested, maxPopulation, BoundaryPlantTerrain,
                    out var amount, out var candidates, out _)) return false;
            var seed = unchecked(CreateBoundaryPopulationSeed(false) * 31 + Run.PopulationInterventions.Count);
            var next = PopulationIntervention.Apply(Run.Cells, species, targetRules, amount, candidates, seed, BoundaryPlantTerrain);
            Run.InstallPopulationIntervention(next,
                new PopulationIntervention(species, amount, source, Run.Tick, Run.PhaseIndex, seed));
            previousCells = Run.Cells;
            actual = amount;
            return true;
        }

        int CreateBoundaryPopulationSeed(bool isRestartGrid)
        {
            unchecked
            {
                var value = Run.Seed;
                value = value * 31 + Run.Tick;
                value = value * 31 + Run.PhaseIndex;
                value = value * 31 + Run.UpgradeLoadout.Count;
                return value ^ (isRestartGrid ? 0x6D2B79F5 : 0x1B873593);
            }
        }

        public bool AdvanceOneTick()
        {
            if (Run.Status == SimulationRunStatus.Ready)
            {
                Start();
            }

            if (Run.Status == SimulationRunStatus.Paused
                || Run.Status == SimulationRunStatus.AwaitingDecision
                || Run.Status == SimulationRunStatus.Complete)
            {
                return false;
            }

            Run.Metrics.BeginTick(Run.Tick + 1);
            Run.Metrics.ConfigureMutationEffects(Run.PlayerSpeciesId, Run.UpgradeLoadout);
            var activeRules = simulationData?.SpeciesRules ?? rules;
            var lineage = Run.GetPlayedSpeciesLineage();
            lineage?.BeginTick(Run.Tick + 1);
            Run.CreatureProgression?.SetLineage(lineage);
            Run.CreatureProgression?.BeginTick(Run.Tick + 1);
            var secondWind = Run.PrepareSecondWind(activeRules);
            var source = Run.PrepareRabbitBurrows(activeRules, lineage, secondWind);
            var next = SpeciesSimulation.StepWithLineage(
                source,
                activeRules,
                Run.Seed + Run.Tick,
                simulationData?.MaxPopulation ?? maxPopulation,
                simulationData?.TerrainDefinitions,
                simulationData?.AlphaOffspringRules,
                Run.Metrics,
                combatResolutionMode,
                attackOpportunityMode,
                experimentalOptions,
                previousCells,
                simulationData?.StepInterval ?? stepSeconds,
                Run.ActiveGenomeSnapshot,
                lineage,
                Run.HiddenRabbitCount,
                Run.CreatureProgression,
                Run.PlantedShrubs);
            previousCells = source;
            Run.CreatureProgression?.CompleteTick(source, next, activeRules, Run.Tick + 1, Run.Metrics, secondWind);
            Run.ApplySecondWind(secondWind, next);
            Run.ApplyLitterTrinket(creditTrinketFieldData);
            Run.ObserveRabbitInteractions(next);
            Run.Advance(next, stepSeconds);
            if (stopOnPlayerExtinction && Run.SupportsContinuation
                && Run.Status != SimulationRunStatus.Complete
                && Run.PopulationHistory[Run.PopulationHistory.Count - 1].GetCount(Run.PlayerSpeciesId) == 0)
            {
                Run.End();
            }

            return true;
        }
    }
}
