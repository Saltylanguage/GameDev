using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SaltyGame.Tests
{
    [TestFixture]
    [Category("Simulation")]
    public sealed class SpeciesDomainTests
    {
        static readonly GridPattern EmptyPattern = new GridPattern(new Vector2Int[0]);

        [Test]
        public void WrappingMovementPerceptionCombatFoodAndReproductionUseConnectedEdges()
        {
            SpeciesRules Rules(GridPattern movement, SpeciesRole role = SpeciesRole.Herbivore,
                SpeciesId? diet = null, int attack = 0, int vision = 0) => new SpeciesRules(
                    movementSpeed: 2.7f, movementPattern: movement, attackPattern: movement,
                    attackAmount: attack, blockPattern: EmptyPattern, blockAmount: 0,
                    dietPattern: movement, dietTarget: diet, reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0, reproductionChance: 0f, metabolism: 0,
                    awareness: new SpeciesAwarenessRules(vision), role: role, forageBelowEnergy: 100);

            foreach (var direction in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down, new Vector2Int(-1, -1) })
            {
                var pattern = new GridPattern(new[] { direction });
                var rules = new Dictionary<SpeciesId, SpeciesRules> { [SpeciesIds.Herbivore] = Rules(pattern) };
                var startX = direction.x > 0 ? 4 : 0;
                var startY = direction.y > 0 ? 4 : 0;
                var source = new Grid<SpeciesCell>(5, 5, true);
                source.SetCell(startX, startY, new SpeciesCell(SpeciesIds.Herbivore, energy: 10));
                var targetX = startX + direction.x;
                var targetY = startY + direction.y;
                source.TryResolveCoordinates(ref targetX, ref targetY);
                var next = SpeciesSimulation.Step(source, rules, 42);
                Assert.That(next.WrapEdges, Is.True);
                Assert.That(next.GetCell(targetX, targetY).IsCreature, Is.True, direction.ToString());
                source.SetCell(targetX, targetY, new SpeciesCell(SpeciesIds.Herbivore, energy: 10));
                next = SpeciesSimulation.Step(source, rules, 42);
                Assert.That(next.GetCell(startX, startY).IsCreature, Is.True, "Occupied destination remains blocked.");
            }

            var left = new GridPattern(new[] { Vector2Int.left });
            var foxRules = Rules(left, SpeciesRole.Carnivore, SpeciesIds.Herbivore, attack: 5, vision: 1);
            var rabbitRules = Rules(left, vision: 1);
            var combatRules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = foxRules, [SpeciesIds.Herbivore] = rabbitRules,
            };
            var combat = new Grid<SpeciesCell>(5, 3, true);
            combat.SetCell(0, 1, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            combat.SetCell(4, 1, new SpeciesCell(SpeciesIds.Herbivore, health: 1, energy: 10));
            Assert.That(SpeciesPerception.TryFindThreatTarget(combat, 4, 1, SpeciesIds.Herbivore, combatRules, new System.Random(42), out var threat), Is.True);
            Assert.That(threat.Location, Is.EqualTo(new Vector2Int(0, 1)));
            Assert.That(SpeciesPerception.IsSafeFromThreats(combat, 4, 1, SpeciesIds.Herbivore, combatRules), Is.False);
            Assert.That(SpeciesSimulation.Step(combat, combatRules, 42).GetCell(4, 1).SpeciesId, Is.Not.EqualTo(SpeciesIds.Herbivore));

            // A threat on the right leaves only the seam as an escape route.
            var flee = new Grid<SpeciesCell>(5, 3, true);
            flee.SetCell(0, 1, new SpeciesCell(SpeciesIds.Herbivore, energy: 10));
            flee.SetCell(1, 1, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            combatRules[SpeciesIds.Carnivore] = Rules(EmptyPattern, SpeciesRole.Carnivore, SpeciesIds.Herbivore);
            Assert.That(SpeciesSimulation.Step(flee, combatRules, 42).GetCell(4, 1).SpeciesId, Is.EqualTo(SpeciesIds.Herbivore));

            var food = new Grid<SpeciesCell>(5, 3, true);
            food.SetCell(0, 1, new SpeciesCell(SpeciesIds.Herbivore, energy: 1));
            food.SetCell(4, 1, SpeciesCell.Grass(10));
            var foodRules = Rules(left, diet: SpeciesIds.Plant, vision: 1);
            Assert.That(SpeciesPerception.TryFindFoodTarget(food, 0, 1, foodRules, new System.Random(42), out var found), Is.True);
            Assert.That(found.Location, Is.EqualTo(new Vector2Int(4, 1)));
            var route = new Grid<SpeciesCell>(6, 3, true);
            Assert.That(SpeciesNavigation.TryFindNextStep(route, new Vector2Int(0, 1), new Vector2Int(4, 1),
                GridPatternTemplates.CreateMooreRange(1), GridPatternTemplates.CreateMooreRange(1),
                new System.Random(42), out var nextStep), Is.True);
            Assert.That(nextStep.x, Is.EqualTo(5), "Use the shorter route across the seam.");
            var metrics = new SpeciesSimulationMetrics();
            SpeciesSimulation.Step(food, new Dictionary<SpeciesId, SpeciesRules> { [SpeciesIds.Herbivore] = foodRules }, 42, metrics: metrics);
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).FoodConsumed, Is.GreaterThan(0));

            var mating = new Grid<SpeciesCell>(5, 1, true);
            mating.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            mating.SetCell(4, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            Assert.That(StepWithReproductionMetrics(mating, CreateReproductionRules(reproductionNeighborCount: 1), 42).GetActivity(SpeciesIds.Carnivore).Births, Is.GreaterThan(0));
            var alone = new Grid<SpeciesCell>(1, 1, true);
            alone.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            Assert.That(StepWithReproductionMetrics(alone, CreateReproductionRules(reproductionNeighborCount: 1), 42).GetActivity(SpeciesIds.Carnivore).Births, Is.Zero);
            var tiny = new Grid<SpeciesCell>(2, 1, true);
            tiny.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 10));
            var countNeighbors = typeof(SpeciesSimulation).GetMethod("CountPatternSpeciesNeighbors", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(countNeighbors.Invoke(null, new object[] { tiny, 0, 0, SpeciesIds.Herbivore,
                GridPatternTemplates.CreateMooreRange(12), -1, -1 }), Is.EqualTo(1));
            Assert.That(countNeighbors.Invoke(null, new object[] { tiny, 0, 0, SpeciesIds.Herbivore,
                GridPatternTemplates.CreateMooreRange(12), 1, 0 }), Is.Zero);
        }

        [Test]
        public void EmptySpeciesCellHasNoOccupant()
        {
            var cell = SpeciesCell.Empty;

            Assert.That(cell.IsOccupied, Is.False);
            Assert.That(cell.TerrainId, Is.EqualTo(TerrainIds.Bare));
            Assert.That(cell.IsPassable, Is.True);
        }

        [Test]
        public void GrassIsAResourceButNotAnOccupiedCreatureCell()
        {
            var grass = SpeciesCell.Grass(2f);

            Assert.That(grass.IsOccupied, Is.False);
            Assert.That(grass.IsPlantResource, Is.True);
            Assert.That(grass.TerrainEnergy, Is.EqualTo(2f));
        }

        [Test]
        public void CreatureEntityIdsAreUniqueAndSurviveStateUpdates()
        {
            var first = new SpeciesCell(SpeciesIds.Herbivore);
            var second = new SpeciesCell(SpeciesIds.Herbivore);
            var fractional = first.WithEntity(
                first.SpeciesId,
                first.Health,
                first.Energy,
                first.Age,
                first.FoodEaten,
                first.FoodReserve,
                energyRemainder: 0.4f);

            Assert.That(first.EntityId, Is.GreaterThan(0));
            Assert.That(second.EntityId, Is.Not.EqualTo(first.EntityId));
            Assert.That(first.WithBehaviorState(SpeciesBehaviorState.Hunting).EntityId, Is.EqualTo(first.EntityId));
            Assert.That(fractional.WithBehaviorState(SpeciesBehaviorState.Hunting).EnergyRemainder, Is.EqualTo(0.4f));
            Assert.That(fractional.WithAttackCooldown(2).EnergyRemainder, Is.EqualTo(0.4f));
            Assert.That(fractional.WithEntity(SpeciesIds.Carnivore, 1, 0, 0, 0, 0f).EnergyRemainder, Is.Zero);
            Assert.That(fractional.WithoutEntity().EnergyRemainder, Is.Zero);
            Assert.That(SpeciesCell.Empty.EntityId, Is.EqualTo(0));
        }

        [Test]
        public void TerrainDefinitionsRetainSlowerPassableTerrainData()
        {
            var sand = new TerrainDefinition(
                new TerrainId("sand"),
                isPassable: true,
                movementCost: 1.5f,
                providesResource: false,
                presentationColor: Color.yellow);
            var cell = SpeciesCell.FromTerrain(sand);

            Assert.That(cell.TerrainId, Is.EqualTo(sand.Id));
            Assert.That(cell.IsPassable, Is.True);
            Assert.That(cell.MovementCost, Is.EqualTo(1.5f));
            Assert.That(cell.IsPlantResource, Is.False);
        }

        [TestCase(2.7f, 1f, 1, false)]
        [TestCase(2.2f, 1f, 2, false)]
        [TestCase(2.2f, 1f, 1, true)]
        [TestCase(1f, 1f, 3, false)]
        [TestCase(0.9f, 1f, 3, false)]
        [TestCase(2.7f, 2f, 2, false)]
        [TestCase(2.2f, 2f, 3, false)]
        [TestCase(20f, 1f, 1, false)]
        [TestCase(0f, 1f, 0, false)]
        public void CreaturesWaitWholeTicksBetweenAdjacentSteps(float movementSpeed, float terrainCost, int ticksPerStep, bool useLongStride)
        {
            var sand = new TerrainDefinition(
                new TerrainId("sand"),
                isPassable: true,
                movementCost: terrainCost,
                providesResource: false,
                presentationColor: Color.yellow);
            var source = new Grid<SpeciesCell>(7, 1);
            var creature = new SpeciesCell(SpeciesIds.Herbivore, energy: 10);
            source.SetCell(0, 0, creature);
            for (var x = 1; x < source.Width; x++)
                source.SetCell(x, 0, SpeciesCell.FromTerrain(sand));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: movementSpeed,
                    movementPattern: new GridPattern(new[] { Vector2Int.right }),
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };
            if (useLongStride)
            {
                var longStride = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId);
                rules[SpeciesIds.Herbivore] = longStride.Apply(rules[SpeciesIds.Herbivore]);
            }

            for (var tick = 1; tick <= 6; tick++)
            {
                source = SpeciesSimulation.Step(source, rules, seed: tick);
                var expectedX = ticksPerStep == 0 ? 0 : tick / ticksPerStep;
                Assert.That(source.GetCell(expectedX, 0).EntityId, Is.EqualTo(creature.EntityId), $"Tick {tick}");
            }
        }

        [Test]
        public void EntitiesAgeAndDepletedResourceTerrainRegrowsEachTick()
        {
            var grass = new TerrainDefinition(
                TerrainIds.Grass,
                isPassable: true,
                movementCost: 1f,
                providesResource: true,
                presentationColor: Color.green,
                regrowthPerTick: 0.75f);
            var terrain = new Dictionary<TerrainId, TerrainDefinition>
            {
                [TerrainIds.Bare] = TerrainDefaults.Bare,
                [TerrainIds.Grass] = grass,
            };
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, SpeciesCell.FromTerrain(grass, 0f, SpeciesIds.Plant).WithEntity(
                SpeciesIds.Herbivore,
                health: 1,
                energy: 5,
                age: 2,
                foodEaten: 0,
                foodReserve: 0f));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = CreateRules(metabolism: 0),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42, terrainDefinitions: terrain);

            Assert.That(next.GetCell(0, 0).Age, Is.EqualTo(3));
            Assert.That(next.GetCell(0, 0).TerrainEnergy, Is.EqualTo(0.75f).Within(0.001f));
            Assert.That(next.GetCell(0, 0).IsPlantResource, Is.True);
        }

        [Test]
        public void CellularSimDataRetainsCustomTerrainDefinitions()
        {
            var definitions = new Dictionary<TerrainId, TerrainDefinition>();
            foreach (var definition in TerrainDefaults.Create())
            {
                definitions.Add(definition.Key, definition.Value);
            }

            var sand = new TerrainDefinition(
                new TerrainId("sand"),
                isPassable: true,
                movementCost: 1.5f,
                providesResource: false,
                presentationColor: Color.yellow);
            definitions.Add(sand.Id, sand);
            var data = new CellularSimData(
                2,
                2,
                new Dictionary<SpeciesId, float>(),
                new Dictionary<SpeciesId, SpeciesRules>(),
                runDurationSeconds: 1f,
                stepInterval: 0.1f,
                terrainDefinitions: definitions);

            Assert.That(data.TerrainDefinitions.ContainsKey(new TerrainId("sand")), Is.True);
            Assert.That(data.TerrainDefinitions[TerrainIds.Grass].ProvidesResource, Is.True);
        }

        [Test]
        public void CellularSimDataAssetCreatesAnIndependentRuntimeSnapshot()
        {
            var asset = ScriptableObject.CreateInstance<CellularSimDataAsset>();
            var first = asset.CreateRuntimeData();
            var second = asset.CreateRuntimeData();

            Assert.That(first.SpeciesRules.Count, Is.EqualTo(3));
            Assert.That(first.SpeciesRules.ContainsKey(SpeciesIds.Herbivore), Is.True);
            Assert.That(first.WrapEdges, Is.True);
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(second.Fingerprint, Is.EqualTo(first.Fingerprint));

            Object.DestroyImmediate(asset);
        }

        [Test]
        public void ScenariosOwnStartingProbabilityForReusableSpeciesAssets()
        {
            var species = ScriptableObject.CreateInstance<HerbivoreSpeciesDefinitionAsset>();
            var sparseScenario = ScriptableObject.CreateInstance<ScenarioDefinitionAsset>();
            var denseScenario = ScriptableObject.CreateInstance<ScenarioDefinitionAsset>();
            SetPrivateField(species, "id", "reusable-herbivore");
            SetPrivateField(sparseScenario, "species", new[]
            {
                new ScenarioDefinitionAsset.SpeciesEntry(species, 0.1f),
            });
            SetPrivateField(denseScenario, "species", new[]
            {
                new ScenarioDefinitionAsset.SpeciesEntry(species, 0.7f),
            });
            SetPrivateField(denseScenario, "wrapEdges", true);

            var sparse = sparseScenario.CreateRuntimeData();
            var dense = denseScenario.CreateRuntimeData();

            Assert.That(sparse.TryGetStartingProbability(species.Id, out var sparseProbability), Is.True);
            Assert.That(dense.TryGetStartingProbability(species.Id, out var denseProbability), Is.True);
            Assert.That(sparseProbability, Is.EqualTo(0.1f));
            Assert.That(denseProbability, Is.EqualTo(0.7f));
            Assert.That(sparse.WrapEdges, Is.False);
            Assert.That(dense.WrapEdges, Is.True);

            Object.DestroyImmediate(sparseScenario);
            Object.DestroyImmediate(denseScenario);
            Object.DestroyImmediate(species);
        }

        [Test]
        public void SpeciesRulesPreserveBehaviorValuesAndPatterns()
        {
            var attackPattern = new GridPattern(new[] { Vector2Int.right });
            var rules = new SpeciesRules(
                movementSpeed: 2f,
                movementPattern: attackPattern,
                attackPattern: attackPattern,
                attackAmount: 3,
                blockPattern: EmptyPattern,
                blockAmount: 1,
                dietPattern: attackPattern,
                dietTarget: SpeciesArchetype.Plant,
                reproductionPattern: attackPattern,
                reproductionNeighborCount: 1);

            Assert.That(rules.MovementSpeed, Is.EqualTo(2f));
            Assert.That(rules.AttackAmount, Is.EqualTo(3));
            Assert.That(rules.AttackModifier, Is.EqualTo(3));
            Assert.That(rules.DamageAmount, Is.EqualTo(3));
            Assert.That(rules.DietTarget, Is.EqualTo(SpeciesArchetype.Plant));
            Assert.That(rules.AttackPattern.Offsets[0], Is.EqualTo(Vector2Int.right));
        }

        [Test]
        public void ExperimentalAttackAndDamageUpgradesRemainIndependent()
        {
            var rules = CreateRules();
            var attackModifierUpgrade = SpeciesUpgradeCatalog.Create(
                SpeciesUpgradeCatalog.StrongerAttackModifierId);
            var damageUpgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.StrongerDamageId);

            var attackModifierRules = attackModifierUpgrade.Apply(rules);
            Assert.That(attackModifierRules.AttackAmount, Is.EqualTo(rules.AttackAmount));
            Assert.That(attackModifierRules.AttackModifier, Is.EqualTo(rules.AttackModifier + 1));
            Assert.That(attackModifierRules.DamageAmount, Is.EqualTo(rules.DamageAmount));

            var damageRules = damageUpgrade.Apply(rules);
            Assert.That(damageRules.AttackAmount, Is.EqualTo(rules.AttackAmount));
            Assert.That(damageRules.AttackModifier, Is.EqualTo(rules.AttackModifier));
            Assert.That(damageRules.DamageAmount, Is.EqualTo(rules.DamageAmount + 1));
        }

        [Test]
        public void ProgressionTracksCurrencyAndCanReplaceRules()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));

            progression.AddCurrency(10);

            Assert.That(progression.TrySpend(7), Is.True);
            Assert.That(progression.Currency, Is.EqualTo(3));
            Assert.That(progression.TrySpend(4), Is.False);

            var upgradedRules = CreateRules();
            progression.SetRules(upgradedRules);
            Assert.That(progression.CurrentRules, Is.SameAs(upgradedRules));
        }

        [Test]
        public void UpgradeConsumesCurrencyAndChangesTheNextRulesSnapshot()
        {
            var rules = CreateRules(
                role: SpeciesRole.Carnivore,
                forageBelowEnergy: 3,
                maximumEnergy: 24,
                litterMinimum: 2,
                litterMaximum: 4);
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            progression.AddCurrency(5);
            var upgrade = new SpeciesUpgrade("faster", 3, SpeciesUpgradeType.MovementSpeed, 0.5f);

            Assert.That(progression.TryPurchase(upgrade), Is.True);
            Assert.That(progression.Currency, Is.EqualTo(2));
            Assert.That(progression.CurrentRules.MovementSpeed, Is.EqualTo(1.5f));
            Assert.That(progression.CurrentRules.Role, Is.EqualTo(SpeciesRole.Carnivore));
            Assert.That(progression.CurrentRules.ForageBelowEnergy, Is.EqualTo(3));
            Assert.That(progression.CurrentRules.MaximumEnergy, Is.EqualTo(24));
            Assert.That(progression.CurrentRules.LitterMinimum, Is.EqualTo(2));
            Assert.That(progression.CurrentRules.LitterMaximum, Is.EqualTo(4));
        }

        [Test]
        public void UpgradeProgressionCountsOnlySuccessfulPurchases()
        {
            var progression = new SpeciesProgression(
                new SpeciesDefinition(SpeciesArchetype.Herbivore, CreateRules()));
            var upgrade = new SpeciesUpgrade("faster", 5, SpeciesUpgradeType.MovementSpeed, 0.5f);
            var otherUpgrade = new SpeciesUpgrade("attack", 5, SpeciesUpgradeType.AttackAmount, 1f);
            progression.AddCurrency(15);

            Assert.That(progression.PurchasedUpgradeCount, Is.Zero);
            Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.Zero);
            Assert.That(progression.TryPurchase(upgrade), Is.True);
            Assert.That(progression.TryPurchase(otherUpgrade), Is.True);
            Assert.That(progression.TryPurchase(upgrade), Is.True);
            Assert.That(progression.PurchasedUpgradeCount, Is.EqualTo(3));
            Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(2));
            Assert.That(progression.GetUpgradeLevel(otherUpgrade.Id), Is.EqualTo(1));
            Assert.That(progression.TryPurchase(otherUpgrade), Is.False);
            Assert.That(progression.PurchasedUpgradeCount, Is.EqualTo(3));
            Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(2));
            Assert.That(progression.GetUpgradeLevel(otherUpgrade.Id), Is.EqualTo(1));
            Assert.That(progression.GetUpgradeLevel("missing"), Is.Zero);
        }

        [Test]
        public void UpgradeCatalogProvidesStableFasterMovementDefinition()
        {
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId);

            Assert.That(upgrade.Id, Is.EqualTo(SpeciesUpgradeCatalog.FasterMovementId));
            Assert.That(upgrade.Type, Is.EqualTo(SpeciesUpgradeType.MovementSpeed));
            Assert.That(upgrade.Value, Is.EqualTo(0.5f));
        }

        [Test]
        public void ExperimentalHerbivoreUpgradesChangeOnlyTheirNamedRule()
        {
            var rules = CreateRules();

            var toughHide = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ToughHideId).Apply(rules);
            var digestion = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.EfficientDigestionId).Apply(rules);
            var crowding = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.CrowdingToleranceId).Apply(rules);
            var reproductiveDrive = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId).Apply(rules);
            var threatExposure = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ThreatExposureId).Apply(rules);
            var quickEscape = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.QuickEscapeId).Apply(rules);

            Assert.That(toughHide.MaximumHealth, Is.EqualTo(rules.MaximumHealth + 2));
            Assert.That(toughHide.BlockAmount, Is.EqualTo(rules.BlockAmount));
            Assert.That(toughHide.DigestionEnergyBonus, Is.EqualTo(rules.DigestionEnergyBonus));
            Assert.That(
                digestion.DigestionEnergyBonus,
                Is.EqualTo(rules.DigestionEnergyBonus + SpeciesUpgradeCatalog.EfficientDigestionBonusPerLevel).Within(0.0001f));
            Assert.That(digestion.Metabolism, Is.EqualTo(rules.Metabolism));
            Assert.That(crowding.CrowdingTolerance, Is.EqualTo(rules.CrowdingTolerance));
            Assert.That(crowding.CrowdingEnergyReduction, Is.EqualTo(0.1f));
            Assert.That(crowding.MaxReproductionGroupSize, Is.EqualTo(rules.MaxReproductionGroupSize));
            Assert.That(
                reproductiveDrive.ReproductionChance,
                Is.EqualTo(rules.ReproductionChance + SpeciesUpgradeCatalog.ReproductiveDriveChancePerLevel).Within(0.0001f));
            Assert.That(reproductiveDrive.BlockAmount, Is.EqualTo(rules.BlockAmount));
            Assert.That(threatExposure.FleeMovementSpeedBonus, Is.EqualTo(rules.FleeMovementSpeedBonus));
            Assert.That(threatExposure.MovementSpeed, Is.EqualTo(rules.MovementSpeed));
            Assert.That(
                quickEscape.FleeMovementSpeedBonus,
                Is.EqualTo(rules.FleeMovementSpeedBonus + SpeciesUpgradeCatalog.QuickEscapeFleeSpeedPerLevel).Within(0.0001f));
            Assert.That(quickEscape.MovementSpeed, Is.EqualTo(rules.MovementSpeed));
        }

        [Test]
        public void PredatorSkillCandidatesApplyTheirNamedRulesAndShareLevelTenCaps()
        {
            var rules = CreateRules(
                awareness: new SpeciesAwarenessRules(visionRange: 2),
                movementSpeed: 1f,
                role: SpeciesRole.Carnivore,
                forageBelowEnergy: 3,
                attackModifier: 2);

            var keenSenses = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.KeenSensesId).Apply(rules);
            var relentlessPursuit = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.RelentlessPursuitId).Apply(rules);
            var piercingBite = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.PiercingBiteId).Apply(rules);
            var huntUrgency = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.HuntUrgencyId).Apply(rules);
            var broodDrive = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.BroodDriveId).Apply(rules);

            Assert.That(keenSenses.Awareness.VisionRange, Is.EqualTo(2));
            Assert.That(keenSenses.Awareness.PredatorDetectionRangeBonus, Is.EqualTo(1));
            Assert.That(keenSenses.TrackingPersistenceSteps, Is.EqualTo(rules.TrackingPersistenceSteps));
            Assert.That(relentlessPursuit.MovementSpeed, Is.EqualTo(1.15f).Within(0.0001f));
            Assert.That(piercingBite.AttackModifier, Is.EqualTo(3));
            Assert.That(huntUrgency.ForageBelowEnergy, Is.EqualTo(4));
            Assert.That(
                broodDrive.ReproductionChance,
                Is.EqualTo(rules.ReproductionChance + SpeciesUpgradeCatalog.BroodDriveChancePerLevel)
                    .Within(0.0001f));

            Assert.That(SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.KeenSensesId), Is.EqualTo(10));
            Assert.That(SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.RelentlessPursuitId), Is.EqualTo(10));
            Assert.That(SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.PiercingBiteId), Is.EqualTo(10));
            Assert.That(SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.HuntUrgencyId), Is.EqualTo(10));
            Assert.That(SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.BroodDriveId), Is.EqualTo(10));
        }

        [Test]
        public void TrackingPersistencePursuesLastKnownFoodPositionAfterVisionLoss()
        {
            var fox = new SpeciesId("fox");
            var rabbit = new SpeciesId("rabbit");
            var right = new GridPattern(new[] { Vector2Int.right });
            var foxCell = new SpeciesCell(fox, energy: 0)
                .WithTrackingTarget(99, 3, 0, 4);
            var rabbitCell = new SpeciesCell(rabbit, energy: 1)
                .WithEntity(rabbit, health: 1, energy: 1, age: 0, foodEaten: 0, foodReserve: 0f, entityId: 99);
            var foxRules = new SpeciesRules(
                awareness: new SpeciesAwarenessRules(visionRange: 1),
                movementSpeed: 2.7f,
                movementPattern: right,
                attackPattern: right,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: right,
                dietTarget: rabbit,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                metabolism: 0,
                role: SpeciesRole.Carnivore,
                forageBelowEnergy: 1,
                trackingPersistenceSteps: 4);
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(0, 0, foxCell);
            source.SetCell(2, 0, rabbitCell);

            var next = SpeciesSimulation.Step(
                source,
                new Dictionary<SpeciesId, SpeciesRules> { [fox] = foxRules },
                seed: 11);

            var pursued = next.GetCell(1, 0);
            Assert.That(pursued.SpeciesId, Is.EqualTo(fox));
            Assert.That(pursued.BehaviorState, Is.EqualTo(SpeciesBehaviorState.Hunting));
            Assert.That(pursued.TrackingTargetEntityId, Is.EqualTo(99));
            Assert.That(pursued.TrackingTargetX, Is.EqualTo(2));
            Assert.That(pursued.TrackingTicksRemaining, Is.EqualTo(3));
        }

        [Test]
        public void KeenSensesDetectsPredatorsOneTileBeyondVisionRange()
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var rabbitRules = CreateRules(awareness: new SpeciesAwarenessRules(visionRange: 2));
            var keenRabbitRules = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.KeenSensesId).Apply(rabbitRules);
            var foxRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: rabbit,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                metabolism: 0,
                role: SpeciesRole.Carnivore);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = rabbitRules,
                [fox] = foxRules,
            };
            var cells = new Grid<SpeciesCell>(5, 1);
            cells.SetCell(0, 0, new SpeciesCell(rabbit, energy: 10));
            cells.SetCell(3, 0, new SpeciesCell(fox, energy: 10));

            Assert.That(SpeciesPerception.TryFindThreatTarget(
                cells, 0, 0, rabbit, rules, new System.Random(17), out _), Is.False);
            rules[rabbit] = keenRabbitRules;
            Assert.That(SpeciesPerception.TryFindThreatTarget(
                cells, 0, 0, rabbit, rules, new System.Random(17), out var threat), Is.True);
            Assert.That(threat.Location, Is.EqualTo(new Vector2Int(3, 0)));
        }

        [Test]
        public void ThirdLargerLitterRankRaisesMinimumToTwoAndIsCapped()
        {
            var rules = CreateRules(litterMinimum: 1, litterMaximum: 2);
            var progression = new SpeciesProgression(new SpeciesDefinition(new SpeciesId("rabbit"), rules));
            var largerLitters = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.LargerMaximumLitterId);

            Assert.That(progression.TryApplyFreeUpgrade(largerLitters), Is.True);
            Assert.That(progression.CurrentRules.LitterMinimum, Is.EqualTo(1));
            Assert.That(progression.TryApplyFreeUpgrade(largerLitters), Is.True);
            Assert.That(progression.CurrentRules.LitterMinimum, Is.EqualTo(1));
            Assert.That(progression.TryApplyFreeUpgrade(largerLitters), Is.True);
            Assert.That(progression.CurrentRules.LitterMaximum, Is.EqualTo(5));
            Assert.That(progression.CurrentRules.LitterMinimum, Is.EqualTo(2));
            Assert.That(System.Linq.Enumerable.Any(
                progression.AppliedRunUpgrades[2].Modifiers,
                modifier => modifier.AttributeId == SpeciesAttributeIds.LitterMinimum), Is.True);
            Assert.That(progression.TryApplyFreeUpgrade(largerLitters), Is.False);
        }

        [Test]
        public void ThreatAvoidanceProgressionLeavesSpeedUnchangedThroughLevelTen()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(
                new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ThreatExposureId);
            progression.AddCurrency(55);

            Assert.That(progression.PreContactAvoidanceChance, Is.Zero);
            for (var level = 1; level <= SpeciesUpgradeCatalog.ThreatExposureMaxLevel; level++)
            {
                Assert.That(progression.TryPurchase(upgrade), Is.True);

                Assert.That(
                    progression.CurrentRules.FleeMovementSpeedBonus,
                    Is.EqualTo(rules.FleeMovementSpeedBonus).Within(0.0001f));
                Assert.That(
                    progression.PreContactAvoidanceChance,
                    Is.EqualTo(level * SpeciesUpgradeCatalog.ThreatExposureAvoidanceChanceBonus).Within(0.0001f));
            }

            Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(SpeciesUpgradeCatalog.ThreatExposureMaxLevel));
            Assert.That(progression.Currency, Is.EqualTo(5));
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(SpeciesUpgradeCatalog.ThreatExposureMaxLevel));
            Assert.That(progression.PreContactAvoidanceChance, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(progression.Currency, Is.EqualTo(5));

            var legacyUpgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.LegacyThreatResponseId);
            Assert.That(legacyUpgrade.Id, Is.EqualTo(SpeciesUpgradeCatalog.ThreatExposureId));
            Assert.That(progression.GetUpgradeLevel(SpeciesUpgradeCatalog.LegacyThreatResponseId), Is.EqualTo(10));
            Assert.That(progression.TryPurchase(legacyUpgrade), Is.False);
        }

        [Test]
        public void TrailblazerSkillsMixWithoutAddingFleeSpeedAndStopAtTen()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            var movement = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId);
            var avoidance = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ThreatExposureId);
            for (var level = 1; level <= 10; level++)
            {
                Assert.That(progression.TryApplyFreeUpgrade(movement), Is.True);
                Assert.That(progression.TryApplyFreeUpgrade(avoidance), Is.True);
                Assert.That(progression.CurrentRules.MovementSpeed, Is.EqualTo(rules.MovementSpeed + 0.5f * level));
                Assert.That(progression.CurrentRules.FleeMovementSpeedBonus, Is.EqualTo(rules.FleeMovementSpeedBonus));
                Assert.That(progression.PreContactAvoidanceChance, Is.EqualTo(0.08f * level).Within(0.00001f));
            }
            var cappedRules = progression.CurrentRules;
            var count = progression.PurchasedUpgradeCount;
            Assert.That(progression.TryApplyFreeUpgrade(movement), Is.False);
            Assert.That(progression.TryApplyFreeUpgrade(avoidance), Is.False);
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.PurchasedUpgradeCount, Is.EqualTo(count));
            var snapshot = avoidance.CreateSnapshot(SpeciesIds.Herbivore);
            Assert.That(snapshot.Modifiers, Is.Empty);
            Assert.That(snapshot.PreContactAvoidanceChanceBonus, Is.EqualTo(0.08f));
            Assert.That(snapshot.DisplayName, Is.EqualTo("ESCAPE INSTINCT"));
            Assert.That(SpeciesUpgradeCatalog.IsThreatExposureFleeLevel(1), Is.False);
            Assert.That(SpeciesUpgradeCatalog.IsThreatExposureFleeLevel(10), Is.False);
        }

        [Test]
        public void MovementAppearsInBothRabbitOffersAndIsFilteredAtItsCap()
        {
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, CreateRules()));
            var movement = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId);
            Assert.That(SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(movement.Id, 0, 42)[0].Id, Is.EqualTo(movement.Id));
            Assert.That(SpeciesUpgradeCatalog.CreateExperimentalHerbivoreOffer(movement.Id, 0, 42)[0].Id, Is.EqualTo(movement.Id));
            for (var level = 0; level < 10; level++) Assert.That(progression.TryApplyFreeUpgrade(movement), Is.True);
            var filtered = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(movement.Id, 0, 42, progression.CanApplyFreeUpgrade);
            foreach (var upgrade in filtered) Assert.That(upgrade.Id, Is.Not.EqualTo(movement.Id));
            Assert.That(filtered, Has.Length.EqualTo(3));
            progression.AddCurrency(5);
            Assert.That(progression.TryPurchase(movement), Is.False);
            Assert.That(progression.Currency, Is.EqualTo(5));
        }

        [Test]
        public void TrailblazerPhaseOffersKeepThePartnerWhileOtherSkillsRotate()
        {
            var alternatives = new HashSet<string>();
            for (var rotation = 0; rotation < 5; rotation++)
            {
                var offer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer("faster-movement", rotation, 42);
                Assert.That(offer, Has.Length.EqualTo(3));
                Assert.That(offer[0].Id, Is.EqualTo("faster-movement"));
                Assert.That(offer[1].Id, Is.EqualTo("threat-exposure"));
                alternatives.Add(offer[2].Id);
            }
            Assert.That(alternatives, Has.Count.EqualTo(5));
            var capped = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer("threat-exposure", 0, 42,
                upgrade => upgrade.Id != "faster-movement");
            Assert.That(capped, Has.Length.EqualTo(3));
            foreach (var upgrade in capped) Assert.That(upgrade.Id, Is.Not.EqualTo("faster-movement"));
        }

        [Test]
        public void WarrenPhaseOffersKeepBothSkillsAndRespectCaps()
        {
            foreach (var id in new[] { "tough-hide", "crowding-tolerance" })
            {
                var partner = id == "tough-hide" ? "crowding-tolerance" : "tough-hide";
                for (var rotation = 0; rotation < 5; rotation++)
                {
                    var offer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(id, rotation, 0);
                    Assert.That(offer[0].Id, Is.EqualTo(id));
                    Assert.That(offer[1].Id, Is.EqualTo(partner));
                    Assert.That(offer, Has.Length.EqualTo(3));
                    var capped = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(id, rotation, 0,
                        upgrade => upgrade.Id != partner);
                    foreach (var upgrade in capped) Assert.That(upgrade.Id, Is.Not.EqualTo(partner));
                    Assert.That(capped, Has.Length.EqualTo(3));
                }
            }
        }

        [Test]
        public void SeedDispersalStacksToTenWithSnapshotParityAndCapFiltering()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.SeedDispersalId);
            var snapshot = upgrade.CreateSnapshot(SpeciesIds.Herbivore);
            Assert.That(snapshot.DisplayName, Is.EqualTo("SEED DISPERSAL"));
            Assert.That(snapshot.Modifiers[0].AttributeId, Is.EqualTo(SpeciesAttributeIds.SeedDropChance));
            for (var level = 1; level <= 10; level++)
            {
                Assert.That(progression.TryApplyFreeUpgrade(upgrade), Is.True);
                rules = SpeciesAttributeRegistry.Apply(rules, snapshot.Modifiers[0]);
                Assert.That(progression.CurrentRules.SeedDropChance, Is.EqualTo(level * 0.01f).Within(0.000001f));
                Assert.That(rules.SeedDropChance, Is.EqualTo(progression.CurrentRules.SeedDropChance));
            }
            var cappedRules = progression.CurrentRules;
            progression.AddCurrency(5);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            Assert.That(progression.TryApplyFreeUpgrade(upgrade), Is.False);
            Assert.That(progression.Currency, Is.EqualTo(5));
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.PurchasedUpgradeCount, Is.EqualTo(10));
            Assert.That(progression.OrderedUpgradeIds, Has.Count.EqualTo(10));
            Assert.That(progression.AppliedRunUpgrades, Has.Count.EqualTo(10));
            foreach (var offer in new[] {
                SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(upgrade.Id, 0, 1, progression.CanApplyFreeUpgrade),
                SpeciesUpgradeCatalog.CreateExperimentalHerbivoreOffer(upgrade.Id, 0, 1, progression.CanApplyFreeUpgrade) })
                foreach (var choice in offer) Assert.That(choice.Id, Is.Not.EqualTo(upgrade.Id));
            var highBase = new SpeciesUpgrade("base-chance", 0, SpeciesUpgradeType.SeedDropChance, 0.995f).Apply(CreateRules());
            Assert.That(upgrade.Apply(highBase).SeedDropChance, Is.EqualTo(1f));
            Assert.That(SpeciesAttributeRegistry.Apply(highBase, snapshot.Modifiers[0]).SeedDropChance, Is.EqualTo(1f));
        }

        [Test]
        public void GardenersOffersKeepBothSkillsWhileOtherSkillsRotate()
        {
            foreach (var id in new[] { "efficient-digestion", "seed-dispersal" })
            {
                var partner = id == "efficient-digestion" ? "seed-dispersal" : "efficient-digestion";
                for (var rotation = 0; rotation < 6; rotation++)
                {
                    var offer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(id, rotation, 1);
                    Assert.That(offer[0].Id, Is.EqualTo(id));
                    Assert.That(offer[1].Id, Is.EqualTo(partner));
                    Assert.That(offer[2].Id, Is.Not.EqualTo(id).And.Not.EqualTo(partner));
                }
            }
            Assert.That(SpeciesUpgradeCatalog.CreateExperimentalHerbivoreOffer("seed-dispersal", 0, 1)[0].Id,
                Is.EqualTo("seed-dispersal"));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void UpgradeRejectsNonFiniteBonuses(float value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new SpeciesUpgrade("invalid", 5, SpeciesUpgradeType.ReproductionChance, value));
        }

        [Test]
        public void InapplicableReproductiveDriveDoesNotSpendOrChangeProgression()
        {
            var rules = CreateReproductionRules(reproductionChance: 1f);
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            progression.AddCurrency(5);
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId);
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.CanApplyFreeUpgrade(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            Assert.That(progression.TryApplyFreeUpgrade(upgrade), Is.False);
            Assert.That(progression.Currency, Is.EqualTo(5));
            Assert.That(progression.CurrentRules, Is.SameAs(rules));
            Assert.That(progression.PurchasedUpgradeCount, Is.Zero);
            Assert.That(progression.OrderedUpgradeIds, Is.Empty);
            Assert.That(progression.AppliedRunUpgrades, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FiveHerbivoreSkillsStackIndependentlyAndStopAtTheirCaps(bool reverse)
        {
            var ids = new[] { "threat-exposure", "tough-hide", "efficient-digestion",
                "reproductive-drive", "crowding-tolerance" };
            if (reverse)
            {
                Array.Reverse(ids);
            }
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            progression.AddCurrency(275);
            var expectedOrder = new List<string>();
            var expectedCurrency = 275;
            for (var level = 1; level <= 10; level++)
            {
                foreach (var id in ids)
                {
                    var upgrade = SpeciesUpgradeCatalog.Create(id);
                    if (level > SpeciesUpgradeCatalog.GetMaxLevel(id))
                    {
                        continue;
                    }

                    Assert.That(progression.TryPurchase(upgrade), Is.True);
                    expectedOrder.Add(id);
                    expectedCurrency -= upgrade.Cost;
                }
                Assert.That(progression.CurrentRules.FleeMovementSpeedBonus, Is.EqualTo(rules.FleeMovementSpeedBonus));
                Assert.That(progression.PreContactAvoidanceChance, Is.EqualTo(Math.Min(level, SpeciesUpgradeCatalog.ThreatExposureMaxLevel) * 0.08f).Within(0.00001f));
                Assert.That(progression.CurrentRules.MaximumHealth, Is.EqualTo(rules.MaximumHealth + 2 * Math.Min(level, SpeciesUpgradeCatalog.ToughHideMaxLevel)));
                Assert.That(progression.CurrentRules.BlockAmount, Is.EqualTo(rules.BlockAmount));
                Assert.That(progression.CurrentRules.DigestionEnergyBonus, Is.EqualTo(rules.DigestionEnergyBonus + SpeciesUpgradeCatalog.EfficientDigestionBonusPerLevel * Math.Min(level, SpeciesUpgradeCatalog.EfficientDigestionMaxLevel)).Within(0.00001f));
                Assert.That(progression.CurrentRules.ReproductionChance, Is.EqualTo(Math.Min(1f, rules.ReproductionChance + SpeciesUpgradeCatalog.ReproductiveDriveChancePerLevel * Math.Min(level, SpeciesUpgradeCatalog.ReproductiveDriveMaxLevel))).Within(0.00001f));
                Assert.That(progression.CurrentRules.CrowdingTolerance, Is.EqualTo(rules.CrowdingTolerance));
                Assert.That(progression.CurrentRules.CrowdingEnergyReduction, Is.EqualTo(Math.Min(level, SpeciesUpgradeCatalog.CrowdingToleranceMaxLevel) * SpeciesUpgradeCatalog.CrowdingToleranceBonusPerLevel).Within(0.00001f));
                Assert.That(progression.CurrentRules.MaxReproductionGroupSize, Is.EqualTo(rules.MaxReproductionGroupSize));
                Assert.That(progression.CurrentRules.MaximumEnergy, Is.EqualTo(rules.MaximumEnergy));
                Assert.That(progression.CurrentRules.MovementSpeed, Is.EqualTo(rules.MovementSpeed));
            }
            var cappedRules = progression.CurrentRules;
            foreach (var id in ids)
            {
                Assert.That(progression.GetUpgradeLevel(id), Is.EqualTo(SpeciesUpgradeCatalog.GetMaxLevel(id)));
                Assert.That(progression.TryPurchase(SpeciesUpgradeCatalog.Create(id)), Is.False);
            }
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.Currency, Is.EqualTo(expectedCurrency));
            Assert.That(progression.PurchasedUpgradeCount, Is.EqualTo(expectedOrder.Count));
            Assert.That(progression.AppliedRunUpgrades, Has.Count.EqualTo(expectedOrder.Count));
            for (var index = 0; index < expectedOrder.Count; index++)
            {
                Assert.That(progression.OrderedUpgradeIds[index], Is.EqualTo(expectedOrder[index]));
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ReproductiveDriveAndCrowdingToleranceDoNotBypassBirthEligibility(int blockedGate)
        {
            var rules = CreateReproductionRules(
                reproductionChance: 0.04f,
                reproductionFoodRequired: 2,
                reproductionNeighborCount: 1,
                maxReproductionGroupSize: 2);
            for (var level = 0; level < 10; level++)
            {
                rules = SpeciesUpgradeCatalog.Create("reproductive-drive").Apply(rules);
                rules = SpeciesUpgradeCatalog.Create("crowding-tolerance").Apply(rules);
            }
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: blockedGate == 0 ? 1 : 10));
            if (blockedGate == 2)
            {
                source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            }
            var metrics = StepWithReproductionMetrics(source, rules, seed: 42);
            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.Zero);
            Assert.That(reproduction.IsReconciled, Is.True);
            Assert.That(blockedGate == 0 ? reproduction.BlockedEnergy
                : blockedGate == 1 ? reproduction.BlockedMateRequirement
                : reproduction.BlockedGroupLimit, Is.EqualTo(blockedGate == 2 ? 2 : 1));
        }

        [Test]
        public void ToughHidePurchasesStopAtTenWithoutSpendingOrApplyingAgain()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ToughHideId);
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            progression.AddCurrency(55);
            for (var level = 1; level <= 10; level++)
            {
                Assert.That(progression.CanPurchase(upgrade), Is.True);
                Assert.That(progression.TryPurchase(upgrade), Is.True);
                Assert.That(progression.CurrentRules.MaximumHealth, Is.EqualTo(rules.MaximumHealth + 2 * level));
                Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(level));
            }
            var cappedRules = progression.CurrentRules;
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.Currency, Is.EqualTo(5));
            Assert.That(progression.OrderedUpgradeIds, Has.Count.EqualTo(10));
            Assert.That(progression.PreContactAvoidanceChance, Is.Zero);
        }

        [Test]
        public void EfficientDigestionPurchasesStopAtTenWithoutSpendingOrApplyingAgain()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.EfficientDigestionId);
            Assert.That(upgrade.Value, Is.EqualTo(SpeciesUpgradeCatalog.EfficientDigestionBonusPerLevel).Within(0.0001f));
            Assert.That(
                SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.EfficientDigestionId),
                Is.EqualTo(SpeciesUpgradeCatalog.EfficientDigestionMaxLevel));
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            progression.AddCurrency(55);
            for (var level = 1; level <= SpeciesUpgradeCatalog.EfficientDigestionMaxLevel; level++)
            {
                Assert.That(progression.CanPurchase(upgrade), Is.True);
                Assert.That(progression.TryPurchase(upgrade), Is.True);
                Assert.That(progression.CurrentRules.DigestionEnergyBonus,
                    Is.EqualTo(rules.DigestionEnergyBonus + level * SpeciesUpgradeCatalog.EfficientDigestionBonusPerLevel)
                        .Within(0.0001f));
                Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(level));
            }
            var cappedRules = progression.CurrentRules;
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.Currency, Is.EqualTo(5));
            Assert.That(
                progression.CurrentRules.DigestionEnergyBonus,
                Is.EqualTo(rules.DigestionEnergyBonus + 1f).Within(0.0001f));
            Assert.That(progression.OrderedUpgradeIds, Has.Count.EqualTo(10));
            Assert.That(progression.CurrentRules.BlockAmount, Is.EqualTo(rules.BlockAmount));
        }

        [Test]
        public void CrowdingTolerancePurchasesStopAtTenWithoutSpendingOrApplyingAgain()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.CrowdingToleranceId);
            Assert.That(upgrade.Value, Is.EqualTo(SpeciesUpgradeCatalog.CrowdingToleranceBonusPerLevel));
            Assert.That(
                SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.CrowdingToleranceId),
                Is.EqualTo(SpeciesUpgradeCatalog.CrowdingToleranceMaxLevel));
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            progression.AddCurrency(55);
            for (var level = 1; level <= SpeciesUpgradeCatalog.CrowdingToleranceMaxLevel; level++)
            {
                Assert.That(progression.CanPurchase(upgrade), Is.True);
                Assert.That(progression.TryPurchase(upgrade), Is.True);
                Assert.That(
                    progression.CurrentRules.CrowdingEnergyReduction,
                    Is.EqualTo(level * SpeciesUpgradeCatalog.CrowdingToleranceBonusPerLevel).Within(0.00001f));
                Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(level));
            }

            var cappedRules = progression.CurrentRules;
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.Currency, Is.EqualTo(5));
            Assert.That(progression.OrderedUpgradeIds, Has.Count.EqualTo(10));
            Assert.That(progression.CurrentRules.BlockAmount, Is.EqualTo(rules.BlockAmount));
        }

        [Test]
        public void ReproductiveDrivePurchasesStopAtFiveWithoutSpendingOrApplyingAgain()
        {
            var rules = CreateRules();
            var progression = new SpeciesProgression(new SpeciesDefinition(SpeciesArchetype.Herbivore, rules));
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId);
            Assert.That(upgrade.Value, Is.EqualTo(SpeciesUpgradeCatalog.ReproductiveDriveChancePerLevel).Within(0.0001f));
            Assert.That(
                SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.ReproductiveDriveId),
                Is.EqualTo(SpeciesUpgradeCatalog.ReproductiveDriveMaxLevel));
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            progression.AddCurrency(55);
            for (var level = 1; level <= SpeciesUpgradeCatalog.ReproductiveDriveMaxLevel; level++)
            {
                Assert.That(progression.CanPurchase(upgrade), Is.True);
                Assert.That(progression.TryPurchase(upgrade), Is.True);
                Assert.That(
                    progression.CurrentRules.ReproductionChance,
                    Is.EqualTo(rules.ReproductionChance + level * SpeciesUpgradeCatalog.ReproductiveDriveChancePerLevel)
                        .Within(0.0001f));
                Assert.That(progression.GetUpgradeLevel(upgrade.Id), Is.EqualTo(level));
            }

            var cappedRules = progression.CurrentRules;
            Assert.That(progression.CanPurchase(upgrade), Is.False);
            Assert.That(progression.TryPurchase(upgrade), Is.False);
            Assert.That(progression.CurrentRules, Is.SameAs(cappedRules));
            Assert.That(progression.Currency, Is.EqualTo(55 - SpeciesUpgradeCatalog.ReproductiveDriveMaxLevel * upgrade.Cost));
            Assert.That(
                progression.CurrentRules.ReproductionChance,
                Is.EqualTo(rules.ReproductionChance + SpeciesUpgradeCatalog.ReproductiveDriveMaxLevel * SpeciesUpgradeCatalog.ReproductiveDriveChancePerLevel)
                    .Within(0.0001f));
            Assert.That(progression.OrderedUpgradeIds, Has.Count.EqualTo(SpeciesUpgradeCatalog.ReproductiveDriveMaxLevel));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BlockModifiersPreserveEncountersButDeadTargetsDoNot(bool blocked)
        {
            var horizontal = new GridPattern(new[] { Vector2Int.right, Vector2Int.left });
            var fox = new SpeciesRules(0f, EmptyPattern, horizontal, 1, EmptyPattern, 0,
                horizontal, SpeciesIds.Herbivore, EmptyPattern, 0, reproductionChance: 0f,
                startingEnergy: 1, metabolism: 0, role: SpeciesRole.Carnivore,
                awareness: new SpeciesAwarenessRules(visionRange: 1), forageBelowEnergy: 5,
                attackModifier: blocked ? 0 : 20, damageAmount: 1);
            var rabbit = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                EmptyPattern, null, EmptyPattern, 0, reproductionChance: 0f,
                energyValue: 3, metabolism: 0, role: SpeciesRole.Herbivore);
            if (blocked)
            {
                rabbit = new SpeciesUpgrade("test-block", 0, SpeciesUpgradeType.BlockAmount, 20f).Apply(rabbit);
            }
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = fox,
                [SpeciesIds.Herbivore] = rabbit,
            };
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 1));
            source.SetCell(2, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(4, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 1));
            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics,
                experimentalOptions: new SpeciesExperimentalOptions(SpeciesExperimentalOptions.BevExperimentalFeaturesId));
            Assert.That(metrics.GetHerbivoreEncounters(SpeciesIds.Herbivore), Is.EqualTo(blocked ? 2 : 1));
            Assert.That(metrics.CombatRollEvents, Has.Count.EqualTo(blocked ? 2 : 1));
            Assert.That(metrics.GetHerbivorePreyed(SpeciesIds.Herbivore), Is.EqualTo(blocked ? 0 : 1));
            Assert.That(metrics.GetPredatorActiveHerbivoreSteps(SpeciesIds.Herbivore), Is.EqualTo(2));
            Assert.That(metrics.GetEncounteredHerbivoreSteps(SpeciesIds.Herbivore), Is.EqualTo(2));
            if (blocked)
            {
                Assert.That(next.GetCell(1, 0).Health, Is.EqualTo(1));
                foreach (var x in new[] { 0, 2 })
                {
                    Assert.That(next.GetCell(x, 0).FoodEaten, Is.Zero);
                    Assert.That(next.GetCell(x, 0).FoodReserve, Is.Zero);
                    Assert.That(next.GetCell(x, 0).Energy, Is.EqualTo(1));
                }
            }
        }

        [Test]
        public void ToughHideLetsARabbitSurviveOneBaseFoxAttack()
        {
            var rabbitId = new SpeciesId("rabbit");
            var foxId = new SpeciesId("fox");
            var right = new GridPattern(new[] { Vector2Int.right });
            var foxRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: right,
                attackAmount: 2,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: right,
                dietTarget: rabbitId,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                reproductionChance: 0f,
                metabolism: 0,
                role: SpeciesRole.Carnivore,
                attackModifier: 20,
                damageAmount: 2,
                forageBelowEnergy: 20,
                awareness: new SpeciesAwarenessRules(visionRange: 1));
            var rabbitRules = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ToughHideId).Apply(
                new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, null, EmptyPattern, 0, reproductionChance: 0f, metabolism: 0));
            var cells = new Grid<SpeciesCell>(2, 1);
            cells.SetCell(0, 0, new SpeciesCell(foxId, energy: 10));
            cells.SetCell(1, 0, new SpeciesCell(rabbitId, health: rabbitRules.MaximumHealth));

            var metrics = new SpeciesSimulationMetrics();
            typeof(SpeciesSimulationMetrics).GetMethod("ConfigureMutationEffects",
                    BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, new object[] { rabbitId, new[] {
                    SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ToughHideId).CreateSnapshot(rabbitId) } });

            var next = SpeciesSimulation.Step(cells, new Dictionary<SpeciesId, SpeciesRules>
            {
                [foxId] = foxRules,
                [rabbitId] = rabbitRules,
            }, seed: 42, metrics: metrics);

            Assert.That(rabbitRules.MaximumHealth, Is.EqualTo(3));
            Assert.That(next.GetCell(1, 0).IsCreature, Is.True);
            Assert.That(next.GetCell(1, 0).Health, Is.EqualTo(1));
            Assert.That(metrics.MutationEffects.DecisiveFullHealthHits, Is.EqualTo(1));
        }

        [Test]
        public void ReproductiveDriveCountsOnlyRollsItsChanceChanged()
        {
            var rabbit = new SpeciesId("rabbit");
            var baselineRules = CreateReproductionRules(reproductionChance: 0.01f);
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId)
                .CreateSnapshot(rabbit);
            var upgradedRules = upgrade.Apply(baselineRules);
            var configure = typeof(SpeciesSimulationMetrics).GetMethod("ConfigureMutationEffects",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var changed = 0;
            for (var seed = 0; seed < 128; seed++)
            {
                var cells = new Grid<SpeciesCell>(3, 1);
                cells.SetCell(1, 0, new SpeciesCell(rabbit, energy: 10));
                var baseline = new SpeciesSimulationMetrics();
                var upgraded = new SpeciesSimulationMetrics();
                configure.Invoke(upgraded, new object[] { rabbit, new[] { upgrade } });
                SpeciesSimulation.Step(cells, new Dictionary<SpeciesId, SpeciesRules> { [rabbit] = baselineRules },
                    seed, metrics: baseline);
                SpeciesSimulation.Step(cells, new Dictionary<SpeciesId, SpeciesRules> { [rabbit] = upgradedRules },
                    seed, metrics: upgraded);
                var extraRolls = upgraded.MutationEffects.ChangedReproductionRolls;
                Assert.That(extraRolls, Is.InRange(0, 1));
                if (extraRolls == 0) continue;
                changed += extraRolls;
                Assert.That(baseline.GetActivity(rabbit).Births, Is.Zero);
            }
            Assert.That(changed, Is.GreaterThan(0));
        }

        [Test]
        public void MutationEffectCountsAreRetainedInTheClosedPhaseWindow()
        {
            var metrics = new SpeciesSimulationMetrics();
            var type = typeof(SpeciesSimulationMetrics);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var rabbit = new SpeciesId("rabbit");
            var configure = type.GetMethod("ConfigureMutationEffects", flags);
            configure.Invoke(metrics, new object[] { rabbit, new[] {
                SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ThreatExposureId).CreateSnapshot(rabbit),
                SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ToughHideId).CreateSnapshot(rabbit),
                SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId).CreateSnapshot(rabbit) } });
            Assert.That(type.GetProperty("MutationAvoidanceBonus", flags).GetValue(metrics), Is.EqualTo(0.08f));
            Assert.That(type.GetProperty("MutationHealthBonus", flags).GetValue(metrics), Is.EqualTo(2f));
            Assert.That(type.GetProperty("MutationReproductionBonus", flags).GetValue(metrics), Is.EqualTo(0.1f));
            type.GetMethod("RecordMutationAvoidedContact", flags).Invoke(metrics, null);
            var before = type.GetMethod("CreateSnapshot", flags).Invoke(metrics, null);
            type.GetMethod("RecordMutationAvoidedContact", flags).Invoke(metrics, null);
            type.GetMethod("RecordMutationDecisiveFullHealthHit", flags).Invoke(metrics, null);
            type.GetMethod("RecordMutationChangedReproductionRoll", flags).Invoke(metrics, null);
            var window = (SpeciesSimulationMetricsWindow)type.GetMethod("CreateWindow", flags)
                .Invoke(metrics, new object[] { before, 0, 1 });
            Assert.That(window.MutationEffects.AvoidedContacts, Is.EqualTo(1));
            Assert.That(window.MutationEffects.DecisiveFullHealthHits, Is.EqualTo(1));
            Assert.That(window.MutationEffects.ChangedReproductionRolls, Is.EqualTo(1));
            configure.Invoke(metrics, new object[] { rabbit, Array.Empty<SpeciesUpgradeSnapshot>() });
            Assert.That(type.GetProperty("MutationAvoidanceBonus", flags).GetValue(metrics), Is.EqualTo(0f));
        }

        [Test]
        public void ExperimentalOffersKeepTwoRotatingChoicesAndAlwaysShowReinforcementsThird()
        {
            var initial = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreOffer(null, rotation: 0, seed: 42);
            Assert.That(initial, Has.Length.EqualTo(3));
            Assert.That(initial[0].Id, Is.Not.EqualTo(initial[1].Id));
            Assert.That(initial[2].Id, Is.EqualTo(SpeciesUpgradeCatalog.PopulationReinforcementId));

            var predator = SpeciesUpgradeCatalog.CreateExperimentalPredatorOffer(null, rotation: 0, seed: 42);
            Assert.That(predator, Has.Length.EqualTo(3));
            Assert.That(predator[2].Id, Is.EqualTo(SpeciesUpgradeCatalog.PopulationReinforcementId));
            Assert.That(
                SpeciesUpgradeCatalog.GetMaxLevel(SpeciesUpgradeCatalog.PopulationReinforcementId),
                Is.EqualTo(SpeciesUpgradeCatalog.PopulationReinforcementMaxLevel));

            var alternatives = new HashSet<string>();
            for (var rotation = 0; rotation < 8; rotation++)
            {
                var offer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreOffer(
                    SpeciesUpgradeCatalog.ToughHideId,
                    rotation,
                    seed: 42);
                Assert.That(offer[0].Id, Is.EqualTo(SpeciesUpgradeCatalog.ToughHideId));
                Assert.That(offer[1].Id, Is.Not.EqualTo(SpeciesUpgradeCatalog.ToughHideId));
                alternatives.Add(offer[1].Id);
            }

            Assert.That(alternatives, Has.Count.EqualTo(8));

            var legacyOffer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreOffer(
                SpeciesUpgradeCatalog.LegacyThreatResponseId,
                rotation: 0,
                seed: 42);
            Assert.That(legacyOffer[0].Id, Is.EqualTo(SpeciesUpgradeCatalog.ThreatExposureId));
            Assert.That(legacyOffer[2].Id, Is.EqualTo(SpeciesUpgradeCatalog.PopulationReinforcementId));
        }

        [Test]
        public void FirstPhaseMutationOfferIncludesEachRabbitPathAndRespectsCaps()
        {
            var paths = new[]
            {
                new[] { SpeciesUpgradeCatalog.ThreatExposureId },
                new[] { SpeciesUpgradeCatalog.ToughHideId },
                new[] { SpeciesUpgradeCatalog.ReproductiveDriveId },
            };
            foreach (var seed in new[] { int.MinValue, -1, 0, 1, 2, 42, 11100, int.MaxValue })
            {
                var offer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(null, 0, seed,
                    introductoryRabbitMutations: true);
                Assert.That(offer, Has.Length.EqualTo(3));
                foreach (var path in paths)
                    Assert.That(Array.FindAll(offer, upgrade => Array.IndexOf(path, upgrade.Id) >= 0), Has.Length.EqualTo(1));
                var capped = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(null, 0, seed,
                    upgrade => Array.IndexOf(paths[0], upgrade.Id) < 0,
                    introductoryRabbitMutations: true);
                Assert.That(capped, Has.Length.EqualTo(3));
                Assert.That(new HashSet<string>(Array.ConvertAll(capped, upgrade => upgrade.Id)), Has.Count.EqualTo(3));
                Assert.That(Array.Exists(capped, upgrade => Array.IndexOf(paths[0], upgrade.Id) >= 0), Is.False);
            }
        }

        [Test]
        public void PhaseMutationOffersShowThreeDistinctHerbivoreMutations()
        {
            var ids = new HashSet<string>
            {
                SpeciesUpgradeCatalog.ToughHideId,
                SpeciesUpgradeCatalog.EfficientDigestionId,
                SpeciesUpgradeCatalog.CrowdingToleranceId,
                SpeciesUpgradeCatalog.ReproductiveDriveId,
                SpeciesUpgradeCatalog.ThreatExposureId,
                SpeciesUpgradeCatalog.FasterMovementId,
                SpeciesUpgradeCatalog.SeedDispersalId,
            };
            for (var rotation = 0; rotation < 4; rotation++)
            {
                var offer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(
                    SpeciesUpgradeCatalog.ToughHideId,
                    rotation,
                    seed: 42);

                Assert.That(offer, Has.Length.EqualTo(3));
                Assert.That(offer[0].Id, Is.EqualTo(SpeciesUpgradeCatalog.ToughHideId));
                var offeredIds = new HashSet<string>();
                foreach (var upgrade in offer)
                {
                    Assert.That(ids.Contains(upgrade.Id), Is.True);
                    offeredIds.Add(upgrade.Id);
                }

                Assert.That(offeredIds, Has.Count.EqualTo(3));
            }
        }

        [Test]
        public void PhaseMutationOfferSkipsCappedReproductiveDriveAndKeepsThreeChoices()
        {
            var offer = SpeciesUpgradeCatalog.CreateExperimentalHerbivoreMutationOffer(
                SpeciesUpgradeCatalog.ReproductiveDriveId,
                rotation: 2,
                seed: 3,
                canOffer: upgrade => upgrade.Id != SpeciesUpgradeCatalog.ReproductiveDriveId);

            Assert.That(offer, Has.Length.EqualTo(3));
            var offeredIds = new HashSet<string>();
            foreach (var upgrade in offer)
            {
                Assert.That(upgrade.Id, Is.Not.EqualTo(SpeciesUpgradeCatalog.ReproductiveDriveId));
                offeredIds.Add(upgrade.Id);
            }

            Assert.That(offeredIds, Has.Count.EqualTo(3));
        }

        [Test]
        public void UpgradeCatalogProvidesStrongerBlockDiagnosticDefinition()
        {
            var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.StrongerBlockTwoId);

            Assert.That(upgrade.Id, Is.EqualTo(SpeciesUpgradeCatalog.StrongerBlockTwoId));
            Assert.That(upgrade.Type, Is.EqualTo(SpeciesUpgradeType.BlockAmount));
            Assert.That(upgrade.Value, Is.EqualTo(2f));
        }

        [Test]
        public void UpgradeCatalogSupportsBlockSweepValues()
        {
            var upgrade = SpeciesUpgradeCatalog.Create("stronger-block-10");

            Assert.That(upgrade.Type, Is.EqualTo(SpeciesUpgradeType.BlockAmount));
            Assert.That(upgrade.Value, Is.EqualTo(10f));
        }

        [Test]
        public void RunStateAdvancesUntilItsDuration()
        {
            var initialGrid = new Grid<SpeciesCell>(2, 2);
            var run = new SimulationRunState(initialGrid, SpeciesArchetype.Herbivore, seed: 42, durationSeconds: 2f);

            run.Start();
            run.Advance(new Grid<SpeciesCell>(2, 2), 0.5f);
            run.Advance(new Grid<SpeciesCell>(2, 2), 2f);

            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(run.ElapsedSeconds, Is.EqualTo(2f));
            Assert.That(run.Tick, Is.EqualTo(2));
            Assert.That(run.PopulationHistory.Count, Is.EqualTo(3));
        }

        [Test]
        public void PopulationSnapshotCountsArbitrarySpeciesAndEmptyCells()
        {
            var customSpecies = new SpeciesId("scavenger");
            var cells = new Grid<SpeciesCell>(6, 1);
            cells.SetCell(0, 0, new SpeciesCell(customSpecies));
            cells.SetCell(1, 0, SpeciesCell.Grass(customSpecies, 2f));
            cells.SetCell(2, 0, SpeciesCell.Grass(2f));
            cells.SetCell(3, 0, new SpeciesCell(SpeciesIds.Plant));
            cells.SetCell(4, 0, SpeciesCell.Empty);
            cells.SetCell(5, 0, new SpeciesCell(SpeciesIds.Carnivore));

            var snapshot = SpeciesPopulationSnapshot.Create(cells, tick: 7);

            Assert.That(snapshot.GetCount(customSpecies), Is.EqualTo(2));
            Assert.That(snapshot.GetCount(SpeciesIds.Plant), Is.EqualTo(2));
            Assert.That(snapshot.GetCount(SpeciesIds.Carnivore), Is.EqualTo(1));
            Assert.That(snapshot.GetCount(SpeciesIds.Herbivore), Is.EqualTo(0));
            Assert.That(snapshot.Empty, Is.EqualTo(1));
            Assert.That(snapshot.Counts.ContainsKey(customSpecies), Is.True);
        }

        [Test]
        public void RunStateCanPauseResumeAndRestart()
        {
            var initialGrid = new Grid<SpeciesCell>(1, 1);
            initialGrid.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Plant));
            var run = new SimulationRunState(initialGrid, SpeciesArchetype.Plant, seed: 42, durationSeconds: 2f);

            run.Start();
            run.Advance(new Grid<SpeciesCell>(1, 1), 0.5f);
            run.Pause();
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Paused));

            run.Resume();
            run.Advance(new Grid<SpeciesCell>(1, 1), 0.5f);
            run.Restart();

            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Ready));
            Assert.That(run.ElapsedSeconds, Is.EqualTo(0f));
            Assert.That(run.Tick, Is.EqualTo(0));
            Assert.That(run.Cells.GetCell(0, 0).Species, Is.EqualTo(SpeciesArchetype.Plant));
            Assert.That(run.PopulationHistory.Count, Is.EqualTo(1));
        }

        [Test]
        public void SpeciesSimulationIsDeterministicAndDoesNotMutateTheSource()
        {
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Herbivore));
            source.SetCell(1, 0, new SpeciesCell(SpeciesArchetype.Plant));
            var rules = SpeciesRuleDefaults.Create();

            var first = SpeciesSimulation.Step(source, rules, seed: 123);
            var second = SpeciesSimulation.Step(source, rules, seed: 123);

            Assert.That(source.GetCell(0, 0).SpeciesId, Is.EqualTo(SpeciesIds.Herbivore));
            Assert.That(first.GetCell(0, 0).SpeciesId, Is.EqualTo(second.GetCell(0, 0).SpeciesId));
            Assert.That(first.GetCell(1, 0).SpeciesId, Is.EqualTo(second.GetCell(1, 0).SpeciesId));
        }

        [Test]
        public void SpeciesSimulationRespectsMaximumPopulation()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Carnivore, energy: 2));
            source.SetCell(1, 0, new SpeciesCell(SpeciesArchetype.Carnivore, energy: 2));

            var next = SpeciesSimulation.Step(source, SpeciesRuleDefaults.Create(), seed: 42, maxPopulation: 1);

            var occupied = next.GetCell(0, 0).IsCreature ? 1 : 0;
            occupied += next.GetCell(1, 0).IsCreature ? 1 : 0;
            Assert.That(occupied, Is.EqualTo(1));
        }

        [Test]
        public void CarnivoresAttackHerbivoresButHerbivoresDoNotAttackCarnivores()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Herbivore, health: 3));
            source.SetCell(1, 0, new SpeciesCell(SpeciesArchetype.Carnivore, health: 3));
            var rightPattern = new GridPattern(new[] { Vector2Int.right });
            var leftPattern = new GridPattern(new[] { Vector2Int.left });
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: rightPattern,
                    attackAmount: 1,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: rightPattern,
                    dietTarget: SpeciesArchetype.Plant,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
                [SpeciesArchetype.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: leftPattern,
                    attackAmount: 2,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: leftPattern,
                    dietTarget: SpeciesArchetype.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(0, 0).Health, Is.EqualTo(1));
            Assert.That(next.GetCell(1, 0).Health, Is.EqualTo(3));
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).DamageDealt, Is.EqualTo(2));
        }

        [Test]
        public void SuccessfulPredationLeavesCarcassForTheNextFeedingStep()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 1));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 2,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    forageBelowEnergy: 5,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    role: SpeciesRole.Carnivore),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    energyValue: 4,
                    metabolism: 0,
                    role: SpeciesRole.Herbivore),
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);
            var activity = metrics.GetActivity(SpeciesIds.Carnivore);

            Assert.That(next.GetCell(1, 0).IsMeatResource, Is.True);
            Assert.That(next.GetCell(1, 0).FoodReserve, Is.EqualTo(4f));
            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Attacking));
            Assert.That(next.GetCell(0, 0).FoodReserve, Is.Zero);
            var killSnapshot = SpeciesPopulationSnapshot.Create(next, tick: 1);
            Assert.That(killSnapshot.GetCount(SpeciesIds.Herbivore), Is.Zero);
            Assert.That(killSnapshot.Empty, Is.Zero);
            Assert.That(activity.CombatKills, Is.EqualTo(1));
            Assert.That(activity.FoodConsumed, Is.Zero);
            Assert.That(activity.FoodActionAttempts, Is.Zero);
            Assert.That(metrics.ActionCues, Is.Empty, "A lethal strike should leave a death event, not a feeding cue.");
            Assert.That(metrics.GetHerbivoreEncounters(SpeciesIds.Herbivore), Is.EqualTo(1));
            Assert.That(metrics.GetHerbivorePreyed(SpeciesIds.Herbivore), Is.EqualTo(1));
            Assert.That(metrics.CreateHerbivoreStatLine(SpeciesIds.Herbivore, 1, 0).PopulationReconciled, Is.True);

            next = SpeciesSimulation.Step(next, rules, seed: 42, metrics: metrics);
            activity = metrics.GetActivity(SpeciesIds.Carnivore);

            Assert.That(next.GetCell(1, 0).IsOccupied, Is.False);
            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Eating));
            Assert.That(next.GetCell(0, 0).Energy, Is.EqualTo(5));
            Assert.That(next.GetCell(0, 0).FoodReserve, Is.EqualTo(4f));
            Assert.That(activity.FoodConsumed, Is.EqualTo(4f));
            Assert.That(activity.FoodActionAttempts, Is.EqualTo(1));
            Assert.That(activity.FoodActionSuccesses, Is.EqualTo(1));
            var feedingCue = metrics.ActionCues.Single();
            Assert.That((feedingCue.Kind, feedingCue.X, feedingCue.Y), Is.EqualTo((SimulationActionKind.Ate, 0, 0)));
            Assert.That(activity.FoodActionFailures, Is.EqualTo(0));
            Assert.That(activity.FoodActionAttempts, Is.EqualTo(
                activity.FoodActionSuccesses + activity.FoodActionFailures));
            Assert.That(metrics.GetStateTicks(SpeciesIds.Carnivore, SpeciesBehaviorState.Attacking), Is.EqualTo(1));
            Assert.That(metrics.GetStateTicks(SpeciesIds.Carnivore, SpeciesBehaviorState.Eating), Is.EqualTo(1));
        }

        [Test]
        public void FoxesShareCarcassEnergyAndLeaveTheUnusedRemainder()
        {
            var fox = SpeciesIds.Carnivore;
            var rabbit = SpeciesIds.Herbivore;
            var horizontal = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(fox, energy: 8));
            source.SetCell(1, 0, SpeciesCell.Empty.WithMeatResource(rabbit, 6f));
            source.SetCell(2, 0, new SpeciesCell(fox, energy: 8));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: horizontal,
                    dietTarget: rabbit,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 8,
                    forageBelowEnergy: 10,
                    maximumEnergy: 10,
                    metabolism: 0),
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(0, 0).Energy, Is.EqualTo(10));
            Assert.That(next.GetCell(2, 0).Energy, Is.EqualTo(10));
            Assert.That(next.GetCell(1, 0).IsMeatResource, Is.True);
            Assert.That(next.GetCell(1, 0).FoodReserve, Is.EqualTo(2f));
            Assert.That(metrics.GetActivity(fox).FoodConsumed, Is.EqualTo(4f));
            Assert.That(metrics.GetActivity(fox).FoodActionSuccesses, Is.EqualTo(2));
        }

        [Test]
        public void OneRabbitCarcassCarriesTwoFoxesThroughA600TickNode()
        {
            var horizontal = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 48));
            source.SetCell(1, 0, SpeciesCell.Empty.WithMeatResource(SpeciesIds.Herbivore, 96f));
            source.SetCell(2, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 48));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: horizontal,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 48,
                    forageBelowEnergy: 72,
                    maximumEnergy: 96,
                    metabolism: 2,
                    energyLossIntervalTicks: 25),
            };

            var metrics = new SpeciesSimulationMetrics();
            source = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);
            Assert.That(source.GetCell(1, 0).IsOccupied, Is.False);
            Assert.That(source.GetCell(0, 0).Energy, Is.EqualTo(96));
            Assert.That(source.GetCell(2, 0).Energy, Is.EqualTo(96));
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).FoodConsumed, Is.EqualTo(96f));

            for (var tick = 1; tick < 600; tick++)
            {
                source = SpeciesSimulation.Step(source, rules, seed: 42);
            }

            Assert.That(source.GetCell(0, 0).IsCreature, Is.True);
            Assert.That(source.GetCell(0, 0).Energy, Is.EqualTo(48));
            Assert.That(source.GetCell(2, 0).IsCreature, Is.True);
            Assert.That(source.GetCell(2, 0).Energy, Is.EqualTo(48));
        }

        [Test]
        public void MeatResourceRemainsDistinctFromCustomPlantSpecies()
        {
            var customPlant = new SpeciesId("custom-plant");
            var plant = SpeciesCell.Grass(customPlant, 10f);
            var meat = plant.WithMeatResource(SpeciesIds.Herbivore, 6f);

            Assert.That(plant.IsPlantResource, Is.True);
            Assert.That(plant.IsMeatResource, Is.False);
            Assert.That(meat.IsPlantResource, Is.True, "The terrain resource remains beneath the carcass.");
            Assert.That(meat.IsMeatResource, Is.True);
            Assert.That(meat.WithTerrainEnergy(12f).IsMeatResource, Is.True);
            Assert.That(meat.WithTerrainResourceGrowthElapsedTicks(1).IsMeatResource, Is.True);
        }

        [Test]
        public void BlockAmountReducesPredationDamageUntilTheAttackIsNegated()
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var left = new GridPattern(new[] { Vector2Int.left });
            foreach (var blockAmount in new[] { 0, 1, 2 })
            {
                var source = new Grid<SpeciesCell>(2, 1);
                source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
                source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 1));
                var rules = new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Carnivore] = new SpeciesRules(
                        movementSpeed: 0f,
                        movementPattern: EmptyPattern,
                        attackPattern: right,
                        attackAmount: 2,
                        blockPattern: EmptyPattern,
                        blockAmount: 0,
                        dietPattern: right,
                        dietTarget: SpeciesIds.Herbivore,
                        reproductionPattern: EmptyPattern,
                        reproductionNeighborCount: 0,
                        reproductionChance: 0f,
                        startingEnergy: 1,
                        forageBelowEnergy: 5,
                        metabolism: 0,
                        awareness: new SpeciesAwarenessRules(visionRange: 1)),
                    [SpeciesIds.Herbivore] = new SpeciesRules(
                        movementSpeed: 0f,
                        movementPattern: EmptyPattern,
                        attackPattern: EmptyPattern,
                        attackAmount: 0,
                        blockPattern: left,
                        blockAmount: blockAmount,
                        dietPattern: EmptyPattern,
                        dietTarget: null,
                        reproductionPattern: EmptyPattern,
                        reproductionNeighborCount: 0,
                        reproductionChance: 0f,
                        metabolism: 0),
                };

                var metrics = new SpeciesSimulationMetrics();
                var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);
                var activity = metrics.GetActivity(SpeciesIds.Carnivore);

                Assert.That(activity.DamageDealt, Is.EqualTo(blockAmount < 2 ? 1 : 0), $"blockAmount={blockAmount}");
                Assert.That(activity.CombatKills, Is.EqualTo(blockAmount < 2 ? 1 : 0), $"blockAmount={blockAmount}");
                Assert.That(next.GetCell(1, 0).IsCreature, Is.EqualTo(blockAmount >= 2), $"blockAmount={blockAmount}");
            }
        }

        [Test]
        public void OpposedRollUsesTheHigherTotalAndDefenderWinsTies()
        {
            Assert.That(SpeciesSimulation.DoesOpposedRollHit(15, 2, 14, 0), Is.True);
            Assert.That(SpeciesSimulation.DoesOpposedRollHit(10, 2, 12, 0), Is.False);
            Assert.That(SpeciesSimulation.DoesOpposedRollHit(12, 0, 10, 2), Is.False);
        }

        [Test]
        public void OpposedRollExpectedProbabilityAccountsForDefenderWinningTies()
        {
            Assert.That(SpeciesSimulation.GetOpposedRollHitProbability(0, 0), Is.EqualTo(0.475f));
            Assert.That(SpeciesSimulation.GetOpposedRollHitProbability(2, 0), Is.EqualTo(0.5725f));
            Assert.That(SpeciesSimulation.GetOpposedRollHitProbability(0, 2), Is.EqualTo(0.3825f));
        }

        [Test]
        public void OpposedRollModeRollsWithoutDirectionalBlockAndUsesAuthoredModifiers()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 2,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    forageBelowEnergy: 5,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 3,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };

            var legacyMetrics = new SpeciesSimulationMetrics();
            var legacy = SpeciesSimulation.Step(
                source,
                rules,
                seed: 42,
                metrics: legacyMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.LegacyFixedDamage);
            Assert.That(legacy.GetCell(1, 0).Health, Is.EqualTo(1));
            Assert.That(legacyMetrics.CombatRollEvents, Is.Empty);
            Assert.That(legacyMetrics.ActionCues.Single().Kind, Is.EqualTo(SimulationActionKind.Hit));

            var defaultMetrics = new SpeciesSimulationMetrics();
            var defaultMode = SpeciesSimulation.Step(source, rules, seed: 42, metrics: defaultMetrics);
            var opposedMetrics = new SpeciesSimulationMetrics();
            var opposed = SpeciesSimulation.Step(
                source,
                rules,
                seed: 42,
                metrics: opposedMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll);

            Assert.That(defaultMetrics.CombatRollEvents.Count, Is.EqualTo(1));
            Assert.That(defaultMode.GetCell(1, 0).Health, Is.EqualTo(opposed.GetCell(1, 0).Health));

            var replayMetrics = new SpeciesSimulationMetrics();
            var replay = SpeciesSimulation.Step(
                source,
                rules,
                seed: 42,
                metrics: replayMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll);

            Assert.That(opposedMetrics.CombatRollEvents.Count, Is.EqualTo(1));
            var opposedActivity = opposedMetrics.GetActivity(SpeciesIds.Carnivore);
            Assert.That(opposedActivity.CombatOpportunities, Is.EqualTo(1));
            Assert.That(opposedActivity.CombatAttempts, Is.EqualTo(1));
            Assert.That(
                opposedActivity.CombatHits + opposedActivity.CombatBlocked,
                Is.EqualTo(opposedActivity.CombatAttempts));
            Assert.That(
                opposedActivity.CombatDamageApplications,
                Is.EqualTo(opposedActivity.CombatNonLethalHits + opposedActivity.CombatLethalHits));
            var roll = opposedMetrics.CombatRollEvents[0];
            var impactCue = opposedMetrics.ActionCues.Single();
            Assert.That(impactCue.Kind, Is.EqualTo(roll.Hit ? SimulationActionKind.Hit : SimulationActionKind.StoppedAttack));
            Assert.That((impactCue.X, impactCue.Y), Is.EqualTo((1, 0)));
            var replayRoll = replayMetrics.CombatRollEvents[0];
            Assert.That(roll.AttackRoll, Is.InRange(1, 20));
            Assert.That(roll.BlockRoll, Is.InRange(1, 20));
            Assert.That(roll.AttackModifier, Is.EqualTo(2));
            Assert.That(roll.BlockModifier, Is.EqualTo(3));
            Assert.That(
                roll.ExpectedHitProbability,
                Is.EqualTo(SpeciesSimulation.GetOpposedRollHitProbability(2, 3)));
            Assert.That(roll.Hit, Is.EqualTo(SpeciesSimulation.DoesOpposedRollHit(
                roll.AttackRoll,
                roll.AttackModifier,
                roll.BlockRoll,
                roll.BlockModifier)));
            Assert.That(opposed.GetCell(1, 0).Health, Is.EqualTo(roll.Hit ? 1 : 3));
            Assert.That(replay.GetCell(1, 0).Health, Is.EqualTo(opposed.GetCell(1, 0).Health));
            Assert.That(replayRoll.AttackRoll, Is.EqualTo(roll.AttackRoll));
            Assert.That(replayRoll.BlockRoll, Is.EqualTo(roll.BlockRoll));
            Assert.That(replayRoll.Hit, Is.EqualTo(roll.Hit));
        }

        [Test]
        public void PreContactAvoidanceWorksWithoutFleeSpeedAndReplaysAcrossFreshEntityIds()
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    0f, EmptyPattern, right, 1, EmptyPattern, 0, right, SpeciesIds.Herbivore,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    role: SpeciesRole.Carnivore, forageBelowEnergy: 5, attackModifier: 20, damageAmount: 1),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern, null,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0),
            };
            Grid<SpeciesCell> FreshGrid()
            {
                var grid = new Grid<SpeciesCell>(2, 1);
                grid.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
                grid.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
                return grid;
            }

            var avoided = 0;
            foreach (var chance in new[] { 0f, 0.08f, 1f })
            {
                var options = new SpeciesExperimentalOptions(
                    SpeciesExperimentalOptions.BevExperimentalFeaturesId, preContactAvoidanceChance: chance);
                for (var seed = 0; seed < 128; seed++)
                {
                    var first = new SpeciesSimulationMetrics();
                    var replay = new SpeciesSimulationMetrics();
                    if (chance == 0.08f)
                    {
                        var upgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ThreatExposureId)
                            .CreateSnapshot(SpeciesIds.Herbivore);
                        var configure = typeof(SpeciesSimulationMetrics).GetMethod("ConfigureMutationEffects",
                            BindingFlags.Instance | BindingFlags.NonPublic);
                        configure.Invoke(first, new object[] { SpeciesIds.Herbivore, new[] { upgrade } });
                        configure.Invoke(replay, new object[] { SpeciesIds.Herbivore, new[] { upgrade } });
                    }
                    var next = SpeciesSimulation.Step(FreshGrid(), rules, seed, metrics: first, experimentalOptions: options);
                    var repeated = SpeciesSimulation.Step(FreshGrid(), rules, seed, metrics: replay, experimentalOptions: options);
                    Assert.That(replay.CombatRollEvents.Count, Is.EqualTo(first.CombatRollEvents.Count));
                    Assert.That(repeated.GetCell(1, 0).Health, Is.EqualTo(next.GetCell(1, 0).Health));
                    if (chance == 0f) Assert.That(first.CombatRollEvents.Count, Is.EqualTo(1));
                    if (chance == 1f) Assert.That(first.CombatRollEvents, Is.Empty);
                    if (chance == 0.08f && first.CombatRollEvents.Count == 0)
                    {
                        avoided++;
                        Assert.That(first.MutationEffects.AvoidedContacts, Is.EqualTo(1));
                        Assert.That(replay.MutationEffects.AvoidedContacts, Is.EqualTo(1));
                    }
                }
            }
            Assert.That(avoided, Is.InRange(1, 127));
        }

        [Test]
        public void PreContactAvoidanceWorksWithoutFleeSpeedBonus()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 1,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    forageBelowEnergy: 5,
                    metabolism: 0,
                    role: SpeciesRole.Carnivore,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0,
                    role: SpeciesRole.Herbivore),
            };
            Assert.That(rules[SpeciesIds.Herbivore].FleeMovementSpeedBonus, Is.Zero);
            var controlMetrics = new SpeciesSimulationMetrics();
            var avoidanceMetrics = new SpeciesSimulationMetrics();
            SpeciesSimulation.Step(source, rules, seed: 42, metrics: controlMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: new SpeciesExperimentalOptions(SpeciesExperimentalOptions.BevExperimentalFeaturesId));
            var avoided = SpeciesSimulation.Step(source, rules, seed: 42, metrics: avoidanceMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: new SpeciesExperimentalOptions(
                    SpeciesExperimentalOptions.BevExperimentalFeaturesId,
                    preContactAvoidanceChance: 1f));

            Assert.That(controlMetrics.CombatRollEvents, Has.Count.EqualTo(1));
            Assert.That(avoidanceMetrics.CombatRollEvents, Is.Empty);
            Assert.That(avoided.GetCell(1, 0).Health, Is.EqualTo(3));
        }

        [Test]
        public void BevExperimentalOpposedRollSeparatesAttackModifierFromDamage()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 1,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    forageBelowEnergy: 5,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    attackModifier: 20,
                    damageAmount: 1),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };
            var metrics = new SpeciesSimulationMetrics();

            var next = SpeciesSimulation.Step(
                source,
                rules,
                seed: 42,
                metrics: metrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: new SpeciesExperimentalOptions(
                    SpeciesExperimentalOptions.BevExperimentalFeaturesId));

            Assert.That(metrics.CombatRollEvents.Count, Is.EqualTo(1));
            Assert.That(metrics.CombatRollEvents[0].AttackModifier, Is.EqualTo(20));
            Assert.That(next.GetCell(1, 0).Health, Is.EqualTo(2));
        }

        [Test]
        public void BevExperimentalDamageUpgradeChangesDamageOnAGuaranteedHit()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 5));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 2,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    forageBelowEnergy: 5,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    attackModifier: 20,
                    damageAmount: 2),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };
            rules[SpeciesIds.Carnivore] = SpeciesUpgradeCatalog.Create(
                SpeciesUpgradeCatalog.StrongerDamageId).Apply(rules[SpeciesIds.Carnivore]);
            var metrics = new SpeciesSimulationMetrics();

            var next = SpeciesSimulation.Step(
                source,
                rules,
                seed: 42,
                metrics: metrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: new SpeciesExperimentalOptions(
                    SpeciesExperimentalOptions.BevExperimentalFeaturesId));

            Assert.That(metrics.CombatRollEvents.Count, Is.EqualTo(1));
            Assert.That(metrics.CombatRollEvents[0].AttackModifier, Is.EqualTo(20));
            Assert.That(next.GetCell(1, 0).Health, Is.EqualTo(2));
        }

        [Test]
        public void BevExperimentalFoxCooldownBlocksOnlyFollowUpAttacks()
        {
            var fox = new SpeciesId("fox");
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(fox, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(rabbit, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var left = new GridPattern(new[] { Vector2Int.left });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 1,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: rabbit,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    forageBelowEnergy: 5,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
                [rabbit] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: left,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };
            var experimental = new SpeciesExperimentalOptions(
                SpeciesExperimentalOptions.BevExperimentalFeaturesId,
                foxAttackCooldownTicks: 2);

            var firstMetrics = new SpeciesSimulationMetrics();
            var first = SpeciesSimulation.Step(
                source,
                rules,
                seed: 42,
                metrics: firstMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: experimental);
            Assert.That(first.GetCell(0, 0).AttackCooldownTicksRemaining, Is.EqualTo(2));
            Assert.That(firstMetrics.GetActivity(fox).CombatAttempts, Is.EqualTo(1));

            var secondMetrics = new SpeciesSimulationMetrics();
            var second = SpeciesSimulation.Step(
                first,
                rules,
                seed: 43,
                metrics: secondMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: experimental);
            Assert.That(second.GetCell(0, 0).AttackCooldownTicksRemaining, Is.EqualTo(1));
            Assert.That(secondMetrics.GetActivity(fox).CombatAttempts, Is.EqualTo(0));
            Assert.That(second.GetCell(1, 0).Health, Is.EqualTo(first.GetCell(1, 0).Health));
            Assert.That(secondMetrics.CombatCooldownSuppressionEvents.Count, Is.EqualTo(1));
            Assert.That(secondMetrics.CombatCooldownSuppressionEvents[0].AttackerSpecies, Is.EqualTo(fox));
            Assert.That(secondMetrics.CombatCooldownSuppressionEvents[0].RemainingTicks, Is.EqualTo(1));

            var thirdMetrics = new SpeciesSimulationMetrics();
            var third = SpeciesSimulation.Step(
                second,
                rules,
                seed: 44,
                metrics: thirdMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                experimentalOptions: experimental);
            Assert.That(third.GetCell(0, 0).AttackCooldownTicksRemaining, Is.EqualTo(2));
            Assert.That(thirdMetrics.GetActivity(fox).CombatAttempts, Is.EqualTo(1));
        }

        [Test]
        public void FixedRateDiagnosticOpportunityIsDeterministicAndUpgradeIndependent()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var left = new GridPattern(new[] { Vector2Int.left });
            var baselineRules = CreateControlledOpportunityRules(right, left, blockAmount: 0);
            var upgradeRules = CreateControlledOpportunityRules(right, left, blockAmount: 2);

            var baselineMetrics = new SpeciesSimulationMetrics();
            var baseline = SpeciesSimulation.Step(
                source,
                baselineRules,
                seed: 10200,
                metrics: baselineMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                attackOpportunityMode: SpeciesAttackOpportunityMode.FixedRateDiagnostic);
            var upgradeMetrics = new SpeciesSimulationMetrics();
            var upgrade = SpeciesSimulation.Step(
                source,
                upgradeRules,
                seed: 10200,
                metrics: upgradeMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                attackOpportunityMode: SpeciesAttackOpportunityMode.FixedRateDiagnostic);
            var replayMetrics = new SpeciesSimulationMetrics();
            var replay = SpeciesSimulation.Step(
                source,
                baselineRules,
                seed: 10200,
                metrics: replayMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                attackOpportunityMode: SpeciesAttackOpportunityMode.FixedRateDiagnostic);

            Assert.That(baselineMetrics.ControlledOpportunityScheduled, Is.EqualTo(1));
            Assert.That(upgradeMetrics.ControlledOpportunityScheduled, Is.EqualTo(1));
            Assert.That(baselineMetrics.ControlledOpportunityEligible, Is.EqualTo(1));
            Assert.That(upgradeMetrics.ControlledOpportunityEligible, Is.EqualTo(1));
            Assert.That(baselineMetrics.GetActivity(SpeciesIds.Carnivore).CombatAttempts, Is.EqualTo(1));
            Assert.That(upgradeMetrics.GetActivity(SpeciesIds.Carnivore).CombatAttempts, Is.EqualTo(1));
            Assert.That(replayMetrics.ControlledOpportunityScheduled, Is.EqualTo(baselineMetrics.ControlledOpportunityScheduled));
            Assert.That(replay.GetCell(1, 0).Health, Is.EqualTo(baseline.GetCell(1, 0).Health));
            Assert.That(upgrade.GetCell(1, 0).IsCreature, Is.True);
        }

        [Test]
        public void FixedContactSurvivalLabShowsHowBlockChangesAttacksUntilFirstLethalHit()
        {
            const int episodeCount = 1000;
            const int maximumAttempts = 100;
            var fox = SpeciesIds.Carnivore;
            var rabbit = SpeciesIds.Herbivore;
            var right = new GridPattern(new[] { Vector2Int.right });
            var averageAttemptsByBlock = new List<float>();
            var experimental = new SpeciesExperimentalOptions(
                SpeciesExperimentalOptions.BevExperimentalFeaturesId);

            for (var blockAmount = 0; blockAmount <= 10; blockAmount++)
            {
                var totalAttempts = 0;
                for (var episode = 0; episode < episodeCount; episode++)
                {
                    var source = new Grid<SpeciesCell>(2, 1);
                    source.SetCell(0, 0, new SpeciesCell(fox, energy: 0));
                    source.SetCell(1, 0, new SpeciesCell(rabbit, health: 1));
                    var rules = new Dictionary<SpeciesId, SpeciesRules>
                    {
                        [fox] = new SpeciesRules(
                            movementSpeed: 0f,
                            movementPattern: EmptyPattern,
                            attackPattern: right,
                            attackAmount: 1,
                            blockPattern: EmptyPattern,
                            blockAmount: 0,
                            dietPattern: right,
                            dietTarget: rabbit,
                            reproductionPattern: EmptyPattern,
                            reproductionNeighborCount: 0,
                            reproductionChance: 0f,
                            forageBelowEnergy: 0,
                            metabolism: 0),
                        [rabbit] = new SpeciesRules(
                            movementSpeed: 0f,
                            movementPattern: EmptyPattern,
                            attackPattern: EmptyPattern,
                            attackAmount: 0,
                            blockPattern: EmptyPattern,
                            blockAmount: blockAmount,
                            dietPattern: EmptyPattern,
                            dietTarget: null,
                            reproductionPattern: EmptyPattern,
                            reproductionNeighborCount: 0,
                            reproductionChance: 0f,
                            metabolism: 0),
                    };
                    var attemptsBeforeDeath = 0;
                    for (var attackIndex = 0; attackIndex < maximumAttempts; attackIndex++)
                    {
                        var metrics = new SpeciesSimulationMetrics();
                        var next = SpeciesSimulation.Step(
                            source,
                            rules,
                            seed: (episode * maximumAttempts + attackIndex) * 3,
                            metrics: metrics,
                            combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                            attackOpportunityMode: SpeciesAttackOpportunityMode.FixedRateDiagnostic,
                            experimentalOptions: experimental);
                        if (metrics.GetActivity(fox).CombatAttempts == 0)
                        {
                            continue;
                        }

                        attemptsBeforeDeath++;
                        if (!next.GetCell(1, 0).IsCreature)
                        {
                            break;
                        }

                        source = next;
                    }

                    totalAttempts += attemptsBeforeDeath;
                }

                var averageAttempts = totalAttempts / (float)episodeCount;
                averageAttemptsByBlock.Add(averageAttempts);
                TestContext.Out.WriteLine(
                    $"[CombatLab] block={blockAmount} averageAttemptsBeforeDeath={averageAttempts:0.000}");
            }

            for (var index = 1; index < averageAttemptsByBlock.Count; index++)
            {
                Assert.That(
                    averageAttemptsByBlock[index],
                    Is.GreaterThanOrEqualTo(averageAttemptsByBlock[index - 1]),
                    $"Block {index} should not reduce survival versus block {index - 1}.");
            }
        }

        [Test]
        public void PairedOpportunityIntersectionUsesStableContactIdentity()
        {
            var a = new SpeciesAttackOpportunity(
                SpeciesIds.Carnivore, 0, 0, SpeciesIds.Herbivore, 1, 0, Vector2Int.right);
            var b = new SpeciesAttackOpportunity(
                SpeciesIds.Carnivore, 1, 0, SpeciesIds.Herbivore, 2, 0, Vector2Int.right);
            var c = new SpeciesAttackOpportunity(
                SpeciesIds.Carnivore, 2, 0, SpeciesIds.Herbivore, 3, 0, Vector2Int.right);
            var d = new SpeciesAttackOpportunity(
                SpeciesIds.Carnivore, 3, 0, SpeciesIds.Herbivore, 4, 0, Vector2Int.right);
            var e = new SpeciesAttackOpportunity(
                SpeciesIds.Carnivore, 4, 0, SpeciesIds.Herbivore, 5, 0, Vector2Int.right);
            var baselineOnly = new List<SpeciesAttackOpportunity>();
            var blockPlusTwoOnly = new List<SpeciesAttackOpportunity>();

            var common = SpeciesAttackOpportunity.Intersect(
                new[] { a, b, c, d },
                new[] { b, c, d, e },
                baselineOnly,
                blockPlusTwoOnly);

            Assert.That(common, Is.EqualTo(new[] { b, c, d }));
            Assert.That(baselineOnly, Is.EqualTo(new[] { a }));
            Assert.That(blockPlusTwoOnly, Is.EqualTo(new[] { e }));
        }

        [Test]
        public void OpportunityStrataClassifyEveryValidityCombination()
        {
            Assert.That(SpeciesOpportunityStrata.Classify(true, true), Is.EqualTo(SpeciesOpportunityStrata.Common));
            Assert.That(SpeciesOpportunityStrata.Classify(true, false), Is.EqualTo(SpeciesOpportunityStrata.BaselineOnly));
            Assert.That(SpeciesOpportunityStrata.Classify(false, true), Is.EqualTo(SpeciesOpportunityStrata.BlockOnly));
        }

        [Test]
        public void PairedLockstepExecutesTheCommonOpportunityInBothArms()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var left = new GridPattern(new[] { Vector2Int.left });
            var baselineMetrics = new SpeciesSimulationMetrics();
            var blockPlusTwoMetrics = new SpeciesSimulationMetrics();
            var opportunityObservations = new List<SpeciesPairedOpportunityObservation>();

            var result = SpeciesSimulation.StepPaired(
                source,
                CreateControlledOpportunityRules(right, left, blockAmount: 0),
                source.Copy(),
                CreateControlledOpportunityRules(right, left, blockAmount: 2),
                seed: 10200,
                baselineMaxPopulation: 0,
                blockPlusTwoMaxPopulation: 0,
                baselineTerrainDefinitions: TerrainDefaults.Create(),
                blockPlusTwoTerrainDefinitions: TerrainDefaults.Create(),
                baselineAlphaOffspringRules: null,
                blockPlusTwoAlphaOffspringRules: null,
                baselineMetrics: baselineMetrics,
                blockPlusTwoMetrics: blockPlusTwoMetrics,
                combatResolutionMode: SpeciesCombatResolutionMode.OpposedRoll,
                out var baselineNext,
                out var blockPlusTwoNext,
                out var pairedOpportunityId,
                opportunityObservations,
                tick: 1);

            Assert.That(result.BaselineValid, Is.EqualTo(1));
            Assert.That(result.BlockPlusTwoValid, Is.EqualTo(1));
            Assert.That(result.CommonValid, Is.EqualTo(1));
            Assert.That(result.BaselineOnly, Is.Zero);
            Assert.That(result.BlockPlusTwoOnly, Is.Zero);
            Assert.That(result.PairedAttemptExecuted, Is.True);
            Assert.That(result.Invalidated, Is.False);
            Assert.That(pairedOpportunityId, Does.Contain("carnivore@0,0->herbivore@1,0"));
            Assert.That(opportunityObservations, Has.Count.EqualTo(1));
            Assert.That(opportunityObservations[0].stratum, Is.EqualTo(SpeciesOpportunityStrata.Common));
            Assert.That(opportunityObservations[0].baseline.present, Is.True);
            Assert.That(opportunityObservations[0].blockPlusTwo.present, Is.True);
            Assert.That(
                baselineMetrics.GetActivity(SpeciesIds.Carnivore).CombatAttempts,
                Is.EqualTo(1));
            Assert.That(
                blockPlusTwoMetrics.GetActivity(SpeciesIds.Carnivore).CombatAttempts,
                Is.EqualTo(1));
            Assert.That(
                baselineMetrics.GetActivity(SpeciesIds.Carnivore).CombatAttempts,
                Is.EqualTo(blockPlusTwoMetrics.GetActivity(SpeciesIds.Carnivore).CombatAttempts));
            Assert.That(baselineNext.GetCell(0, 0).IsCreature, Is.True);
            Assert.That(blockPlusTwoNext.GetCell(0, 0).IsCreature, Is.True);
        }

        [Test]
        public void PairedRunnerAdvancesAndCompletesBothArmsTogether()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var left = new GridPattern(new[] { Vector2Int.left });
            var baselineRules = CreateControlledOpportunityRules(right, left, blockAmount: 0);
            var blockRules = CreateControlledOpportunityRules(right, left, blockAmount: 2);
            var emptyProbabilities = new Dictionary<SpeciesId, float>();
            var baselineData = new CellularSimData(
                2, 1, emptyProbabilities, baselineRules, runDurationSeconds: 2f, stepInterval: 1f);
            var blockData = new CellularSimData(
                2, 1, emptyProbabilities, blockRules, runDurationSeconds: 2f, stepInterval: 1f);
            var baselineRun = new SimulationRunState(source.Copy(), SpeciesIds.Herbivore, 10200, 2f);
            var blockRun = new SimulationRunState(source.Copy(), SpeciesIds.Herbivore, 10200, 2f);
            var runner = new SpeciesPairedSimulationRunner(
                baselineRun,
                baselineData,
                blockRun,
                blockData,
                SpeciesCombatResolutionMode.OpposedRoll);

            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(baselineRun.Tick, Is.EqualTo(1));
            Assert.That(blockRun.Tick, Is.EqualTo(1));
            Assert.That(baselineRun.Status, Is.EqualTo(SimulationRunStatus.Running));
            Assert.That(blockRun.Status, Is.EqualTo(SimulationRunStatus.Running));

            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(baselineRun.Tick, Is.EqualTo(2));
            Assert.That(blockRun.Tick, Is.EqualTo(2));
            Assert.That(baselineRun.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(blockRun.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(runner.OpportunityControl.Scheduled, Is.GreaterThan(0));
            Assert.That(runner.AdvanceOneTick(), Is.False);
        }

        static Dictionary<SpeciesId, SpeciesRules> CreateControlledOpportunityRules(
            GridPattern attackPattern,
            GridPattern blockPattern,
            int blockAmount)
        {
            return new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: attackPattern,
                    attackAmount: 2,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: attackPattern,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 10,
                    forageBelowEnergy: 0,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: blockPattern,
                    blockAmount: blockAmount,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };
        }

        [Test]
        public void NonlethalPredationDoesNotRecordFoodConsumption()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 3));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 1,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    forageBelowEnergy: 5,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);
            var activity = metrics.GetActivity(SpeciesIds.Carnivore);

            Assert.That(next.GetCell(1, 0).Health, Is.EqualTo(2));
            Assert.That(activity.FoodConsumed, Is.EqualTo(0f));
            Assert.That(activity.FoodActionAttempts, Is.Zero);
            Assert.That(activity.FoodActionSuccesses, Is.EqualTo(0));
            Assert.That(activity.FoodActionFailures, Is.Zero);
        }

        [Test]
        public void FullEnergyForagerWaitsToMateUntilFull()
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: 17));
            source.SetCell(1, 0, new SpeciesCell(rabbit, energy: 17));
            var horizontal = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: SpeciesIds.Plant,
                    reproductionPattern: horizontal,
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    metabolism: 1,
                    forageBelowEnergy: 6,
                    maximumEnergy: 24,
                    foragesUntilFull: true),
            };

            var hungryPair = SpeciesSimulation.Step(source, rules, seed: 42);
            Assert.That(hungryPair.GetCell(2, 0).IsCreature, Is.False);

            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: 24));
            source.SetCell(1, 0, new SpeciesCell(rabbit, energy: 24));
            var fullPair = SpeciesSimulation.Step(source, rules, seed: 42);
            Assert.That(fullPair.GetCell(2, 0).IsCreature, Is.True);
        }

        [TestCase(2, 24)]
        [TestCase(6, 8)]
        public void RabbitMatingAtSeventyFivePercentPaysFixedCostAndSharesEnergyAcrossLitter(
            int litterSize,
            int expectedOffspringEnergy)
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(5, 5);
            source.SetCell(2, 2, new SpeciesCell(rabbit, energy: 36, age: 1));
            source.SetCell(2, 3, new SpeciesCell(rabbit, energy: 36, age: 1));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    startingEnergy: 12,
                    maximumEnergy: 48,
                    litterMinimum: litterSize,
                    litterMaximum: litterSize,
                    metabolism: 0,
                    foragesUntilFull: true,
                    matingEnergyThresholdFraction: 0.75f,
                    matingEnergyCostFraction: 0.5f,
                    distributeMatingEnergyToOffspring: true),
            };
            var behaviorNext = source.Copy();

            SpeciesBehaviorSystem.Update(source, behaviorNext, rules, new System.Random(42));
            Assert.That(behaviorNext.GetCell(2, 2).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
            Assert.That(behaviorNext.GetCell(2, 3).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));

            var next = SpeciesSimulation.Step(source, rules, seed: 42);
            var offspringCount = 0;
            var totalOffspringEnergy = 0;
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    var cell = next.GetCell(x, y);
                    if (cell.IsCreature && cell.SpeciesId == rabbit
                        && !(x == 2 && (y == 2 || y == 3)))
                    {
                        offspringCount++;
                        totalOffspringEnergy += cell.Energy;
                        Assert.That(cell.Energy, Is.EqualTo(expectedOffspringEnergy));
                    }
                }
            }

            Assert.That(offspringCount, Is.EqualTo(litterSize));
            Assert.That(totalOffspringEnergy, Is.EqualTo(48));
            Assert.That(next.GetCell(2, 2).Energy, Is.EqualTo(12));
            Assert.That(next.GetCell(2, 3).Energy, Is.EqualTo(12));
        }

        [Test]
        public void RabbitBelowSeventyFivePercentDoesNotEnterMatingIntention()
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: 35));
            source.SetCell(1, 0, new SpeciesCell(rabbit, energy: 35));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: new GridPattern(new[] { Vector2Int.left, Vector2Int.right }),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    maximumEnergy: 48,
                    foragesUntilFull: true,
                    matingEnergyThresholdFraction: 0.75f,
                    matingEnergyCostFraction: 0.5f,
                    distributeMatingEnergyToOffspring: true),
            };
            var behaviorNext = source.Copy();

            SpeciesBehaviorSystem.Update(source, behaviorNext, rules, new System.Random(42));
            Assert.That(behaviorNext.GetCell(0, 0).BehaviorState, Is.Not.EqualTo(SpeciesBehaviorState.Mating));
            Assert.That(behaviorNext.GetCell(1, 0).BehaviorState, Is.Not.EqualTo(SpeciesBehaviorState.Mating));
            Assert.That(SpeciesSimulation.Step(source, rules, seed: 42).GetCell(2, 0).IsCreature, Is.False);
        }

        [Test]
        public void FullEnergyForagerRefillsToItsCapAndWaitsUntilBelowThresholdToEatAgain()
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: 5));
            source.SetCell(1, 0, SpeciesCell.Grass(10f));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: new GridPattern(new[] { Vector2Int.left, Vector2Int.right }),
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: new GridPattern(new[] { Vector2Int.right }),
                    dietTarget: SpeciesIds.Plant,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 1,
                    forageBelowEnergy: 6,
                    maximumEnergy: 8,
                    foragesUntilFull: true),
                [SpeciesIds.Plant] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    energyValue: 2,
                    metabolism: 0,
                    role: SpeciesRole.Plant),
            };

            var refillStarted = SpeciesSimulation.Step(source, rules, seed: 42);
            Assert.That(refillStarted.GetCell(0, 0).Energy, Is.EqualTo(6));
            Assert.That(refillStarted.GetCell(1, 0).TerrainEnergy, Is.EqualTo(8f));

            var reserveFilled = SpeciesSimulation.Step(refillStarted, rules, seed: 42);
            Assert.That(reserveFilled.GetCell(0, 0).Energy, Is.EqualTo(7));
            Assert.That(reserveFilled.GetCell(1, 0).TerrainEnergy, Is.EqualTo(6f));

            var reserveSpent = SpeciesSimulation.Step(reserveFilled, rules, seed: 42);
            Assert.That(reserveSpent.GetCell(1, 0).Energy, Is.EqualTo(6));
            Assert.That(reserveSpent.GetCell(1, 0).TerrainEnergy, Is.EqualTo(6f));

            var thresholdReached = SpeciesSimulation.Step(reserveSpent, rules, seed: 42);
            Assert.That(thresholdReached.GetCell(0, 0).Energy, Is.EqualTo(5));
            Assert.That(thresholdReached.GetCell(1, 0).TerrainEnergy, Is.EqualTo(6f));

            var refillResumed = SpeciesSimulation.Step(thresholdReached, rules, seed: 42);
            Assert.That(refillResumed.GetCell(0, 0).Energy, Is.EqualTo(6));
            Assert.That(refillResumed.GetCell(1, 0).TerrainEnergy, Is.EqualTo(4f));
        }

        [Test]
        public void MetabolismConsumesOneEnergyEveryConfiguredTenTicks()
        {
            var rabbit = new SpeciesId("rabbit");
            var cells = new Grid<SpeciesCell>(1, 1);
            cells.SetCell(0, 0, new SpeciesCell(rabbit, energy: 10));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    metabolism: 1,
                    energyLossIntervalTicks: 10),
            };

            for (var tick = 0; tick < 9; tick++)
            {
                cells = SpeciesSimulation.Step(cells, rules, seed: 42);
            }
            Assert.That(cells.GetCell(0, 0).Energy, Is.EqualTo(10));

            cells = SpeciesSimulation.Step(cells, rules, seed: 42);
            Assert.That(cells.GetCell(0, 0).Energy, Is.EqualTo(9));

            for (var tick = 0; tick < 9; tick++)
            {
                cells = SpeciesSimulation.Step(cells, rules, seed: 42);
            }
            Assert.That(cells.GetCell(0, 0).Energy, Is.EqualTo(9));

            cells = SpeciesSimulation.Step(cells, rules, seed: 42);
            Assert.That(cells.GetCell(0, 0).Energy, Is.EqualTo(8));
        }

        [Test]
        public void FullEnergyForagerAtMaximumReserveSeeksMateWithoutEatingOnTheWay()
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: 24));
            source.SetCell(1, 0, SpeciesCell.Grass(10f));
            source.SetCell(4, 0, new SpeciesCell(rabbit, energy: 24));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: new GridPattern(new[] { Vector2Int.right }),
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: new GridPattern(new[] { Vector2Int.right }),
                    dietTarget: SpeciesIds.Plant,
                    reproductionPattern: new GridPattern(new[] { Vector2Int.right }),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    maxReproductionGroupSize: 2,
                    metabolism: 1,
                    awareness: new SpeciesAwarenessRules(visionRange: 5),
                    forageBelowEnergy: 6,
                    maximumEnergy: 24,
                    foragesUntilFull: true),
                [SpeciesIds.Plant] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    energyValue: 2,
                    metabolism: 0,
                    role: SpeciesRole.Plant),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(0, 0).IsCreature, Is.False);
            Assert.That(next.GetCell(1, 0).SpeciesId, Is.EqualTo(rabbit));
            Assert.That(next.GetCell(1, 0).TerrainEnergy, Is.EqualTo(10f));
            Assert.That(next.GetCell(4, 0).SpeciesId, Is.EqualTo(rabbit));
        }

        [Test]
        public void ReadyRabbitTravelsToDistantMateInsteadOfForaging()
        {
            var rabbit = new SpeciesId("rabbit");
            var right = new GridPattern(new[] { Vector2Int.right });
            var source = new Grid<SpeciesCell>(11, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: 5));
            source.SetCell(1, 0, SpeciesCell.Grass(10f));
            source.SetCell(10, 0, new SpeciesCell(rabbit, energy: 5));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: right,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Plant,
                    reproductionPattern: new GridPattern(new[] { Vector2Int.left, Vector2Int.right }),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    maxReproductionGroupSize: 3,
                    forageBelowEnergy: 6,
                    maximumEnergy: 48,
                    foragesUntilFull: true,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 5),
                    matingEnergyThresholdFraction: 0.1f,
                    matingEnergyCostFraction: 0.1f,
                    distributeMatingEnergyToOffspring: true),
                [SpeciesIds.Plant] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    energyValue: 2,
                    metabolism: 0,
                    role: SpeciesRole.Plant),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(1, 0).IsCreature, Is.True);
            Assert.That(next.GetCell(1, 0).SpeciesId, Is.EqualTo(rabbit));
            Assert.That(next.GetCell(1, 0).Energy, Is.EqualTo(5));
            Assert.That(next.GetCell(1, 0).TerrainEnergy, Is.EqualTo(10f));
        }

        [Test]
        public void ThreeRabbitsCanReproduceWithinTheirLocalGroupLimit()
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(5, 5);
            source.SetCell(1, 2, new SpeciesCell(rabbit, energy: 24));
            source.SetCell(2, 2, new SpeciesCell(rabbit, energy: 24));
            source.SetCell(3, 2, new SpeciesCell(rabbit, energy: 24));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    maxReproductionGroupSize: 7,
                    maximumEnergy: 48,
                    litterMinimum: 2,
                    litterMaximum: 2,
                    metabolism: 0,
                    matingEnergyThresholdFraction: 0.5f,
                    matingEnergyCostFraction: 0.5f,
                    distributeMatingEnergyToOffspring: true),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);
            var rabbitCount = 0;
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (next.GetCell(x, y).IsCreature && next.GetCell(x, y).SpeciesId == rabbit)
                    {
                        rabbitCount++;
                    }
                }
            }

            Assert.That(rabbitCount, Is.EqualTo(5));
        }

        [Test]
        public void ThreeSeparatedRabbitsSeekAcrossVisionRangeAndProduceAFirstLitter()
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(17, 5);
            source.SetCell(1, 2, new SpeciesCell(rabbit, energy: 24));
            source.SetCell(8, 2, new SpeciesCell(rabbit, energy: 24));
            source.SetCell(15, 2, new SpeciesCell(rabbit, energy: 24));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 1f,
                    movementPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 2),
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    maxReproductionGroupSize: 7,
                    maximumEnergy: 48,
                    litterMinimum: 2,
                    litterMaximum: 2,
                    foragesUntilFull: true,
                    metabolism: 0,
                    matingEnergyThresholdFraction: 0.5f,
                    matingEnergyCostFraction: 0.5f,
                    distributeMatingEnergyToOffspring: true),
            };

            for (var tick = 0; tick < 20; tick++)
            {
                source = SpeciesSimulation.Step(source, rules, seed: 42);
            }

            var rabbitCount = 0;
            for (var y = 0; y < source.Height; y++)
            {
                for (var x = 0; x < source.Width; x++)
                {
                    if (source.GetCell(x, y).IsCreature && source.GetCell(x, y).SpeciesId == rabbit)
                    {
                        rabbitCount++;
                    }
                }
            }

            Assert.That(rabbitCount, Is.GreaterThan(3));
        }

        [Test]
        public void PredatorForagesOnlyAtOrBelowItsEnergyThreshold()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 6));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 1,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0,
                    forageBelowEnergy: 5,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
                [SpeciesIds.Herbivore] = CreateRules(metabolism: 0),
            };

            var satiated = SpeciesSimulation.Step(source, rules, seed: 42);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 5));
            var hungry = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(satiated.GetCell(1, 0).IsCreature, Is.True);
            Assert.That(hungry.GetCell(1, 0).IsCreature, Is.False);
        }

        [Test]
        public void PlantsCanGrowWithoutNeighborsWhenTheirGrowthChanceSucceeds()
        {
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(1, 0, SpeciesCell.Grass(1f));
            var plantRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: new GridPattern(new[] { Vector2Int.right }),
                reproductionNeighborCount: 0,
                reproductionChance: 1f);

            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Plant] = plantRules,
            };
            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(2, 0).Species, Is.EqualTo(SpeciesArchetype.Plant));
        }

        [Test]
        public void CarnivoreNeedsFoodAndANeighborToReproduce()
        {
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Carnivore, energy: 3));
            source.SetCell(1, 0, new SpeciesCell(
                SpeciesArchetype.Carnivore,
                energy: 3,
                foodReserve: 1));
            source.SetCell(2, 0, SpeciesCell.Grass(2f));
            var reproductionPattern = new GridPattern(new[] { Vector2Int.right, Vector2Int.left });
            var carnivoreRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: SpeciesArchetype.Herbivore,
                reproductionPattern: reproductionPattern,
                reproductionNeighborCount: 1,
                reproductionChance: 1f,
                reproductionFoodRequired: 1,
                maxReproductionGroupSize: 3,
                startingEnergy: 99);
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Carnivore] = carnivoreRules,
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(2, 0).Species, Is.EqualTo(SpeciesArchetype.Carnivore));
            Assert.That(next.GetCell(2, 0).Energy, Is.EqualTo(1));
            Assert.That(next.GetCell(2, 0).IsPlantResource, Is.True);
            Assert.That(next.GetCell(2, 0).TerrainEnergy, Is.EqualTo(2f));
            Assert.That(next.GetCell(1, 0).Energy, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.EqualTo(1));
            Assert.That(metrics.BirthEvents, Has.Count.EqualTo(1));
            Assert.That(metrics.BirthEvents[0].Species, Is.EqualTo(SpeciesIds.Carnivore));
            Assert.That(metrics.BirthEvents[0].ChildX, Is.EqualTo(2));
            Assert.That(metrics.BirthEvents[0].ChildY, Is.EqualTo(0));
            Assert.That(metrics.BirthEvents[0].ParentX, Is.EqualTo(1));
            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(reproduction.Candidates, Is.EqualTo(2));
            Assert.That(reproduction.SuccessfulAttempts, Is.EqualTo(1));
            Assert.That(reproduction.BlockedNoBirthLocation, Is.EqualTo(1));
            Assert.That(reproduction.EligibleAttempts, Is.EqualTo(2));
            Assert.That(reproduction.IsReconciled, Is.True);

            source.SetCell(1, 0, new SpeciesCell(SpeciesArchetype.Carnivore, energy: 0));
            var withoutFood = SpeciesSimulation.Step(source, rules, seed: 42);
            Assert.That(withoutFood.GetCell(2, 0).IsOccupied, Is.False);
        }

        [Test]
        public void ReproductionFunnelRecordsInsufficientEnergy()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            var metrics = StepWithReproductionMetrics(
                source,
                CreateReproductionRules(reproductionFoodRequired: 1),
                seed: 42);

            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(reproduction.Candidates, Is.EqualTo(1));
            Assert.That(reproduction.BlockedEnergy, Is.EqualTo(1));
            Assert.That(reproduction.IsReconciled, Is.True);
        }

        [Test]
        public void ReproductionFunnelRecordsMissingMate()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            var metrics = StepWithReproductionMetrics(
                source,
                CreateReproductionRules(reproductionNeighborCount: 1),
                seed: 42);

            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(reproduction.Candidates, Is.EqualTo(1));
            Assert.That(reproduction.BlockedMateRequirement, Is.EqualTo(1));
            Assert.That(reproduction.IsReconciled, Is.True);
        }

        [Test]
        public void ReproductionFunnelRecordsGroupLimit()
        {
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            var metrics = StepWithReproductionMetrics(
                source,
                CreateReproductionRules(
                    reproductionNeighborCount: 1,
                    maxReproductionGroupSize: 2),
                seed: 42);

            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(reproduction.Candidates, Is.EqualTo(2));
            Assert.That(reproduction.BlockedGroupLimit, Is.EqualTo(2));
            Assert.That(reproduction.IsReconciled, Is.True);
        }

        [Test]
        public void ReproductionFunnelRecordsFailedChanceRoll()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            var metrics = StepWithReproductionMetrics(
                source,
                CreateReproductionRules(reproductionChance: 0.000001f),
                seed: 42);

            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(reproduction.Candidates, Is.EqualTo(1));
            Assert.That(reproduction.FailedChanceRoll, Is.EqualTo(1));
            Assert.That(reproduction.IsReconciled, Is.True);
        }

        [Test]
        public void ReproductionFunnelRecordsUnavailableBirthLocation()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            var metrics = StepWithReproductionMetrics(
                source,
                CreateReproductionRules(reproductionNeighborCount: 1),
                seed: 42);

            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(reproduction.Candidates, Is.EqualTo(2));
            Assert.That(reproduction.BlockedNoBirthLocation, Is.EqualTo(2));
            Assert.That(reproduction.IsReconciled, Is.True);
        }

        [Test]
        public void ReproductionFunnelRecordsOneSuccessfulAttemptForMultipleBirths()
        {
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 5));
            var metrics = StepWithReproductionMetrics(
                source,
                CreateReproductionRules(
                    reproductionFoodRequired: 1,
                    litterMinimum: 2,
                    litterMaximum: 2),
                seed: 42);

            var reproduction = metrics.GetReproductionActivity(SpeciesIds.Carnivore);
            Assert.That(reproduction.Candidates, Is.EqualTo(1));
            Assert.That(reproduction.SuccessfulAttempts, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.EqualTo(2));
            Assert.That(reproduction.IsReconciled, Is.True);
        }

        [TestCase(0)]
        [TestCase(12)]
        [TestCase(96)]
        public void GestationAttributeChangesOnlyTheBirthDelay(int ticks)
        {
            var rules = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];
            var changed = SpeciesAttributeRegistry.Apply(rules,
                new SpeciesUpgradeModifier(SpeciesAttributeIds.GestationTicks, ticks - rules.GestationTicks));
            Assert.That(changed.GestationTicks, Is.EqualTo(ticks));
            Assert.That(changed.MatingEnergyCost, Is.EqualTo(rules.MatingEnergyCost));
            Assert.That(changed.LitterMaximum, Is.EqualTo(rules.LitterMaximum));
            Assert.Throws<ArgumentException>(() => SpeciesAttributeRegistry.Apply(rules,
                new SpeciesUpgradeModifier(SpeciesAttributeIds.GestationTicks, 0.5f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => SpeciesAttributeRegistry.Apply(rules,
                new SpeciesUpgradeModifier(SpeciesAttributeIds.GestationTicks, -rules.GestationTicks - 1)));
        }

        [Test]
        public void CreatureGestationDelaysBirthForFortyEightTicks()
        {
            var pattern = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: pattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 1,
                    metabolism: 0,
                    gestationTicks: 48),
            };
            var cells = new Grid<SpeciesCell>(3, 1);
            cells.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            var parentId = cells.GetCell(1, 0).EntityId;
            var metrics = new SpeciesSimulationMetrics();
            Assert.That(SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId)
                .Apply(rules[SpeciesIds.Carnivore]).GestationTicks, Is.EqualTo(48));

            cells = SpeciesSimulation.Step(cells, rules, seed: 11, metrics: metrics);
            Assert.That(cells.GetCell(1, 0).PendingLitterSize, Is.EqualTo(1));
            Assert.That(cells.GetCell(1, 0).GestationTicksRemaining, Is.EqualTo(48));
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.Zero);

            for (var tick = 1; tick < 48; tick++)
            {
                cells = SpeciesSimulation.Step(cells, rules, seed: 11, metrics: metrics);
                Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.Zero);
            }

            cells = SpeciesSimulation.Step(cells, rules, seed: 11, metrics: metrics);
            Assert.That(cells.GetCell(1, 0).PendingLitterSize, Is.Zero);
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.EqualTo(1));
            Assert.That(metrics.BirthEvents, Has.Count.EqualTo(1));
            Assert.That(metrics.BirthEvents[0].ParentEntityId, Is.EqualTo(parentId));
            Assert.That(metrics.GetReproductionActivity(SpeciesIds.Carnivore).SuccessfulAttempts, Is.EqualTo(1));
        }

        [Test]
        public void CreatureExperienceLevelsOncePerLitterAndCarriesThroughCheckpointAndNode()
        {
            var rabbit = new SpeciesId("rabbit");
            var directions = GridPatternTemplates.CreateMooreRange(1);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, null, directions, 1, 1f, 1, metabolism: 0, litterMinimum: 2,
                    litterMaximum: 2, maximumPopulation: 4),
            };
            var data = new CellularSimData(5, 3, new Dictionary<SpeciesId, float>(), rules,
                50f, 0.1f, startingPopulations: new Dictionary<SpeciesId, int> { [rabbit] = 2 }, wrapEdges: false);
            var cells = new Grid<SpeciesCell>(5, 3);
            var parent = new SpeciesCell(rabbit, energy: 20, foodEaten: 1);
            var mate = new SpeciesCell(rabbit, energy: 20);
            cells.SetCell(2, 1, parent);
            cells.SetCell(3, 1, mate);
            var run = new SimulationRunState(cells, rabbit, 11, 50f, enableCreatureProgression: true);
            run.ConfigureContinuousPhases(1);
            run.Metrics.CaptureDetailedEvents = false;
            var runner = new SpeciesSimulationRunner(run, data);

            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetCreatureMating(parent.EntityId, out var matingElapsed), Is.True);
            Assert.That(matingElapsed, Is.Zero);
            Assert.That(run.PopulationHistory.Last().GetCount(rabbit), Is.EqualTo(2));
            Assert.That(run.GetCreatureRelationships(rabbit, parent.EntityId), Is.Empty);
            var pendingPair = runner.CreateCheckpoint();
            for (var elapsed = 1; elapsed <= SimulationRunState.RabbitCourtshipDurationTicks; elapsed++)
            {
                Assert.That(run.ContinueWithoutUpgrade(), Is.True);
                Assert.That(runner.AdvanceOneTick(), Is.True);
                if (elapsed == SimulationRunState.RabbitCourtshipDurationTicks) break;
                Assert.That(run.TryGetCreatureMating(mate.EntityId, out matingElapsed), Is.True);
                Assert.That(matingElapsed, Is.EqualTo(elapsed));
                Assert.That(run.TryGetRabbitBond(mate.EntityId, out var bond), Is.True);
                var stage = elapsed < 8 ? RabbitBondStage.Attraction
                    : elapsed < 44 ? RabbitBondStage.Courting
                    : elapsed < 116 ? RabbitBondStage.Bonding : RabbitBondStage.Bonded;
                Assert.That(bond.Stage, Is.EqualTo(stage), $"Elapsed ticks: {elapsed}");
                Assert.That(run.PopulationHistory.Last().GetCount(rabbit), Is.EqualTo(2));
            }
            Assert.That(run.TryGetCreatureMating(mate.EntityId, out _), Is.False);
            Assert.That(run.TryGetRabbitBond(mate.EntityId, out var family), Is.True);
            Assert.That(family.Stage, Is.EqualTo(RabbitBondStage.Family));
            Assert.That(family.PartnerId, Is.EqualTo(parent.EntityId));
            Assert.That(run.Metrics.BirthEvents, Is.Empty);
            Assert.That(run.PopulationHistory.Last().GetCount(rabbit), Is.EqualTo(4));
            Assert.That(run.TryGetCreatureExperience(rabbit, parent.EntityId, out var parentExperience), Is.True);
            Assert.That(parentExperience.Experience, Is.EqualTo(6));
            Assert.That(parentExperience.Level, Is.EqualTo(2));
            Assert.That(run.GetCreatureBoardCues(parent.EntityId),
                Is.EqualTo(CreatureBoardCue.Pairing | CreatureBoardCue.LevelUp));
            Assert.That(parentExperience.RecentEvents.Select(entry => entry.Kind),
                Is.EqualTo(new[] { CreatureExperienceKind.Litter, CreatureExperienceKind.FirstForage }));
            Assert.That(run.TryGetCreatureExperience(rabbit, mate.EntityId, out var mateExperience), Is.True);
            Assert.That(mateExperience.Experience, Is.EqualTo(4));
            Assert.That(run.TryGetCreatureExperience(new SpeciesId("fox"), mate.EntityId, out _), Is.False);

            var bonds = run.GetCreatureRelationships(rabbit, parent.EntityId);
            var partner = bonds.Single(entry => entry.OtherId == mate.EntityId);
            Assert.That(partner.IsMate, Is.True);
            Assert.That(partner.Affection, Is.EqualTo(1), "A litter of two counts as one successful pairing.");
            Assert.That(partner.LastEvent, Is.EqualTo(CreatureAffectionEvent.Paired));
            var offspring = bonds.Where(entry => entry.Kinship == CreatureKinship.Offspring).ToArray();
            Assert.That(offspring, Has.Length.EqualTo(2));
            var childBonds = run.GetCreatureRelationships(rabbit, offspring[0].OtherId);
            Assert.That(childBonds.Single(entry => entry.OtherId == parent.EntityId).Kinship, Is.EqualTo(CreatureKinship.Parent));
            Assert.That(childBonds.Single(entry => entry.OtherId == offspring[1].OtherId).Kinship, Is.EqualTo(CreatureKinship.Sibling));
            Assert.That(run.GetCreatureRelationships(new SpeciesId("fox"), parent.EntityId), Is.Empty);

            var interrupted = SpeciesSimulationRunner.RestoreCheckpoint(pendingPair, data);
            Assert.That(interrupted.Run.TryGetCreatureMating(parent.EntityId, out var restoredElapsed), Is.True);
            Assert.That(restoredElapsed, Is.Zero);
            var newMate = new SpeciesCell(rabbit, energy: 20);
            interrupted.Run.Cells.SetCell(3, 1, newMate);
            Assert.That(interrupted.Run.ContinueWithoutUpgrade(), Is.True);
            Assert.That(interrupted.AdvanceOneTick(), Is.True);
            Assert.That(interrupted.Run.TryGetRabbitBond(mate.EntityId, out _), Is.False);
            Assert.That(interrupted.Run.TryGetCreatureMating(newMate.EntityId, out var restartedElapsed), Is.True);
            Assert.That(restartedElapsed, Is.Zero);

            var restored = SpeciesSimulationRunner.RestoreCheckpoint(runner.CreateCheckpoint(), data);
            Assert.That(restored.Run.GetPlayedSpeciesJourneyStateFingerprint(),
                Is.EqualTo(run.GetPlayedSpeciesJourneyStateFingerprint()));
            Assert.That(restored.TryStartNextSimulationNode(2, out var error), Is.True, error);
            Assert.That(restored.Run.ContinueWithoutUpgrade(), Is.True);
            Assert.That(restored.AdvanceOneTick(), Is.True);
            Assert.That(restored.Run.TryGetCreatureExperience(rabbit, parent.EntityId, out var carried), Is.True);
            Assert.That(carried.Experience, Is.EqualTo(6), "The first forage does not pay again on the new board.");
            Assert.That(restored.Run.GetCreatureRelationships(rabbit, parent.EntityId), Is.EqualTo(bonds));
            Assert.That(restored.Run.TryGetRabbitBond(parent.EntityId, out family), Is.True);
            Assert.That(family.Stage, Is.EqualTo(RabbitBondStage.Family));

            // Move one offspring next to a new mate and let the simulation generate a second generation.
            var nextBoard = restored.Run.Cells;
            var grownChild = nextBoard.Topology.PlayableCoordinates
                .Select(position => nextBoard.GetCell(position.x, position.y))
                .Single(cell => cell.EntityId == offspring[0].OtherId);
            foreach (var position in nextBoard.Topology.PlayableCoordinates)
                nextBoard.SetCell(position.x, position.y, SpeciesCell.Empty);
            nextBoard.SetCell(2, 1, grownChild.WithEntity(rabbit, grownChild.Health, 20, grownChild.Age, 0, 0f)
                .WithReproductionCooldown(0));
            nextBoard.SetCell(3, 1, new SpeciesCell(rabbit, energy: 20));
            if (restored.Run.Status == SimulationRunStatus.AwaitingDecision)
                Assert.That(restored.Run.ContinueWithoutUpgrade(), Is.True);
            Assert.That(restored.AdvanceOneTick(), Is.True);
            for (var elapsed = 0; elapsed < SimulationRunState.RabbitCourtshipDurationTicks; elapsed++)
            {
                if (restored.Run.Status == SimulationRunStatus.AwaitingDecision)
                    Assert.That(restored.Run.ContinueWithoutUpgrade(), Is.True);
                Assert.That(restored.AdvanceOneTick(), Is.True);
            }
            var grandchild = restored.Run.GetCreatureRelationships(rabbit, grownChild.EntityId)
                .First(entry => entry.Kinship == CreatureKinship.Offspring).OtherId;
            Assert.That(restored.Run.GetCreatureRelationships(rabbit, grandchild)
                .Single(entry => entry.OtherId == offspring[1].OtherId).Kinship, Is.EqualTo(CreatureKinship.ParentsSibling));
            Assert.That(restored.Run.GetCreatureRelationships(rabbit, offspring[1].OtherId)
                .Single(entry => entry.OtherId == grandchild).Kinship, Is.EqualTo(CreatureKinship.SiblingsOffspring));

            restored.Restart();
            Assert.That(restored.Run.TryGetCreatureExperience(rabbit, parent.EntityId, out var reset), Is.True);
            Assert.That(reset.Experience, Is.Zero);
            Assert.That(restored.Run.GetCreatureRelationships(rabbit, parent.EntityId), Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CreatureExperienceChangesMovementOnlyInEnabledRuns(bool enabled)
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(0f, EmptyPattern, right, 1, EmptyPattern, 0, right, rabbit,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Carnivore,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    forageBelowEnergy: 5, attackModifier: 20, damageAmount: 1),
                [rabbit] = new SpeciesRules(0f, right, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern, null,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Herbivore),
            };
            var grid = new Grid<SpeciesCell>(20, 1);
            var creature = new SpeciesCell(rabbit, health: 3, energy: 10, foodEaten: 1);
            grid.SetCell(0, 0, new SpeciesCell(fox, energy: 1));
            grid.SetCell(1, 0, creature);
            var run = new SimulationRunState(grid, rabbit, 19, 10f, targetTicks: 70,
                enableCreatureProgression: enabled);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f,
                experimentalOptions: new SpeciesExperimentalOptions(SpeciesExperimentalOptions.BevExperimentalFeaturesId,
                    preContactAvoidanceChance: 1f));

            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetCreatureExperience(rabbit, creature.EntityId, out var experience), Is.EqualTo(enabled));
            if (enabled)
            {
                Assert.That(experience.Experience, Is.EqualTo(2));
                Assert.That(run.TryGetCreatureHunt(creature.EntityId, out var hunt), Is.True);
                Assert.That(hunt.AttackReadyTick, Is.EqualTo(run.Tick + CreatureHuntTiming.AttackPreparationTicks));
                for (var elapsed = 1; elapsed <= CreatureHuntTiming.AttackPreparationTicks; elapsed++)
                {
                    Assert.That(runner.AdvanceOneTick(), Is.True);
                    Assert.That(run.TryGetCreatureExperience(rabbit, creature.EntityId, out experience), Is.True);
                    Assert.That(experience.Experience,
                        Is.EqualTo(elapsed < CreatureHuntTiming.AttackPreparationTicks ? 2 : 5));
                }
                Assert.That(experience.Experience, Is.EqualTo(5));
                Assert.That(experience.RecentEvents[0].Kind, Is.EqualTo(CreatureExperienceKind.AvoidedAttack));
                Assert.That(experience.MovementBonus, Is.EqualTo(0.1f));
            }
            run.Cells.SetCell(0, 0, SpeciesCell.Empty);
            while (runner.AdvanceOneTick()) { }

            Assert.That(run.Cells.GetCell(1, 0).EntityId == creature.EntityId, Is.EqualTo(!enabled));
            Assert.That(Enumerable.Range(0, 20).Any(x => run.Cells.GetCell(x, 0).EntityId == creature.EntityId), Is.True);
        }

        [TestCase("rabbit", true)]
        [TestCase("fox", true)]
        [TestCase("deer", false)]
        public void HuntWaitsBeforeResolvingCombatForEitherPlayedParticipant(string played, bool timed)
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(0f, EmptyPattern, right, 3, EmptyPattern, 0, right, rabbit,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Carnivore,
                    awareness: new SpeciesAwarenessRules(visionRange: 1), forageBelowEnergy: 5),
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern, null,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Herbivore, energyValue: 7),
            };
            var cells = new Grid<SpeciesCell>(4, 1);
            var prey = new SpeciesCell(rabbit, health: 2, energy: 10);
            var hunter = new SpeciesCell(fox, energy: 1);
            cells.SetCell(0, 0, hunter);
            cells.SetCell(1, 0, prey);
            var run = new SimulationRunState(cells, new SpeciesId(played), 17, 10f, enableCreatureProgression: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f,
                combatResolutionMode: SpeciesCombatResolutionMode.LegacyFixedDamage, stopOnPlayerExtinction: false);

            var finalTick = timed ? 1 + CreatureHuntTiming.AttackPreparationTicks : 1;
            for (var tick = 1; tick < finalTick; tick++)
            {
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Cells.GetCell(1, 0).Health, Is.EqualTo(prey.Health));
                Assert.That(run.Metrics.DeathEvents, Is.Empty);
                Assert.That(run.TryGetCreatureHunt(prey.EntityId, out var hunt), Is.True);
                Assert.That(hunt.AttackReadyTick, Is.EqualTo(finalTick));
                Assert.That(hunt.GetStage(run.Tick), Is.EqualTo(tick <= 3 ? CreatureHuntStage.Sniffing
                    : tick <= 6 ? CreatureHuntStage.Noticed : CreatureHuntStage.Pursuing));
            }
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.Cells.GetCell(1, 0).IsMeatResource, Is.True);
            var death = run.Metrics.DeathEvents.Single();
            Assert.That(death.Tick, Is.EqualTo(finalTick));
            Assert.That(death.Species, Is.EqualTo(rabbit));
            Assert.That(death.EntityId, Is.EqualTo(prey.EntityId));
            Assert.That(death.AttackerSpecies, Is.EqualTo(fox));
            Assert.That(death.AttackerEntityId, Is.EqualTo(hunter.EntityId));
            Assert.That(run.TryGetCreatureHunt(prey.EntityId, out _), Is.False);
        }

        [TestCase("escape")]
        [TestCase("retarget")]
        [TestCase("predator gone")]
        [TestCase("prey gone")]
        public void CreatureHuntRequiresARealTargetAndMultipleClearTicksToAwardEscape(string outcome)
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(0f, EmptyPattern, right, 1, EmptyPattern, 0, right, rabbit,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Carnivore,
                    awareness: new SpeciesAwarenessRules(visionRange: 2), forageBelowEnergy: 5),
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern, null,
                    EmptyPattern, 0, reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Herbivore),
            };
            var cells = new Grid<SpeciesCell>(10, 1);
            var hunter = new SpeciesCell(fox, energy: 1);
            var prey = new SpeciesCell(rabbit, health: 2, energy: 10);
            cells.SetCell(0, 0, hunter);
            cells.SetCell(2, 0, prey);
            var run = new SimulationRunState(cells, rabbit, 23, 10f, enableCreatureProgression: true);
            run.ConfigureContinuousPhases(1);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f, stopOnPlayerExtinction: false);

            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetCreatureHunt(prey.EntityId, out var hunt), Is.True);
            Assert.That(hunt.HunterId, Is.EqualTo(hunter.EntityId));
            Assert.That(hunt.StartTick, Is.EqualTo(1));
            Assert.That(run.GetCreatureBoardCues(hunter.EntityId),
                Is.EqualTo(CreatureBoardCue.Pursuit | CreatureBoardCue.HuntSniffing));
            run.Cells.SetCell(2, 0, SpeciesCell.Empty);
            if (outcome != "prey gone") run.Cells.SetCell(6, 0, prey);
            if (outcome == "retarget") run.Cells.SetCell(2, 0, new SpeciesCell(rabbit, energy: 10));
            if (outcome == "predator gone") run.Cells.SetCell(0, 0, SpeciesCell.Empty);

            for (var step = 1; step <= CreatureHuntTiming.EscapeConfirmationTicks + 1; step++)
            {
                Assert.That(run.ContinueWithoutUpgrade(), Is.True);
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.TryGetCreatureExperience(rabbit, prey.EntityId, out var progress), Is.True);
                Assert.That(progress.Experience, Is.EqualTo(outcome == "escape"
                    && step >= CreatureHuntTiming.EscapeConfirmationTicks ? 3 : 0));
                if (outcome == "escape" && step < CreatureHuntTiming.EscapeConfirmationTicks)
                {
                    Assert.That(run.TryGetCreatureHunt(prey.EntityId, out hunt), Is.True);
                    Assert.That(hunt.ClearTicks, Is.EqualTo(step));
                }
                else
                {
                    Assert.That(run.TryGetCreatureHunt(prey.EntityId, out _), Is.False);
                    Assert.That((run.GetCreatureBoardCues(prey.EntityId) & CreatureBoardCue.Escape) != 0,
                        Is.EqualTo(outcome == "escape"));
                }
            }
        }

        [TestCase("rabbit")]
        [TestCase("fox")]
        public void PlayedCreatureAndItsBirthHistorySurviveTheNextSimulationNode(string speciesId)
        {
            var species = new SpeciesId(speciesId);
            var pattern = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [species] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: pattern,
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 1,
                    metabolism: 0),
            };
            var data = new CellularSimData(5, 1, new Dictionary<SpeciesId, float>(), rules,
                runDurationSeconds: 10f, stepInterval: 0.1f,
                startingPopulations: new Dictionary<SpeciesId, int> { [species] = 2 }, wrapEdges: false);
            var cells = new Grid<SpeciesCell>(5, 1);
            var parent = new SpeciesCell(species, energy: 10);
            var mate = new SpeciesCell(species, energy: 10);
            cells.SetCell(1, 0, parent);
            cells.SetCell(2, 0, mate);
            var run = new SimulationRunState(cells, species, seed: 11, durationSeconds: 10f);
            run.ConfigureContinuousPhases(1);
            var runner = new SpeciesSimulationRunner(run, data);

            Assert.That(runner.AdvanceOneTick(), Is.True);
            var survivors = Enumerable.Range(0, 5).Select(x => run.Cells.GetCell(x, 0))
                .Where(cell => cell.IsCreature).ToDictionary(cell => cell.EntityId);
            var births = run.Metrics.BirthEvents.ToArray();
            Assert.That(births, Is.Not.Empty);
            Assert.That(births.All(birth => survivors.ContainsKey(birth.ChildEntityId)), Is.True);

            Assert.That(runner.TryStartNextSimulationNode(2, out var error), Is.True, error);
            var carried = Enumerable.Range(0, 5).Select(x => run.Cells.GetCell(x, 0))
                .Where(cell => cell.IsCreature).ToDictionary(cell => cell.EntityId);
            Assert.That(carried.Keys, Is.EquivalentTo(survivors.Keys));
            foreach (var individual in survivors)
            {
                Assert.That(carried[individual.Key].Age, Is.EqualTo(individual.Value.Age));
                Assert.That(carried[individual.Key].Energy, Is.EqualTo(individual.Value.Energy));
            }
            foreach (var birth in births)
            {
                Assert.That(run.IsPlayedSpeciesDescendant(birth.ChildEntityId, parent.EntityId), Is.True);
                Assert.That(run.IsPlayedSpeciesDescendant(birth.ChildEntityId, mate.EntityId), Is.True);
            }
            Assert.That(run.Metrics.BirthEvents, Is.EqualTo(births));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AnimalsChooseNearbyShrubCoverForRecovery(bool waterTrip)
        {
            var rabbit = new SpeciesId("rabbit");
            var grid = new Grid<SpeciesCell>(13, 7, wrapEdges: false);
            for (var y = 2; y <= 4; y++)
                for (var x = 7; x <= 9; x++)
                    grid.SetCell(x, y, SpeciesCell.Grass(3f));
            if (waterTrip)
            {
                var water = new TerrainDefinition(TerrainIds.Water, isPassable: false, movementCost: 1f,
                    providesResource: false, presentationColor: Color.blue);
                grid.SetCell(5, 3, SpeciesCell.FromTerrain(water));
                grid.SetCell(6, 3, SpeciesCell.FromTerrain(water));
            }

            var animal = new SpeciesCell(rabbit, energy: 20);
            grid.SetCell(1, 1, animal);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(2.7f, SpeciesRuleDefaults.CreateMoorePattern(), EmptyPattern, 0,
                    EmptyPattern, 0, EmptyPattern, null, EmptyPattern, 0, metabolism: 0),
            };
            var run = new SimulationRunState(grid, rabbit, 19, 30f, enableSurvivalNeeds: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);
            Assert.That(run.HasHabitatCoverAt(7, 3), Is.True);
            Assert.That(run.HasHabitatCoverAt(6, 3), Is.False);
            var board = SimulationBoardSnapshot.Create(run, rules, rabbit);
            var flourish = ForestEdgeFlourishResolver.Resolve(board.GetCell(8, 3), 8, 3);
            Assert.That(ForestEdgeFlourishResolver.SpriteNames[flourish], Does.Contain("Shrub"));

            var decisionTick = waterTrip ? 140 : 85;
            while (run.Tick < decisionTick) Assert.That(runner.AdvanceOneTick(), Is.True);
            var formerPosition = run.Cells.Topology.PlayableCoordinates.Single(
                position => run.Cells.GetCell(position.x, position.y).EntityId == animal.EntityId);
            var current = run.Cells.GetCell(formerPosition.x, formerPosition.y);
            run.Cells.SetCell(formerPosition.x, formerPosition.y, current.WithoutEntity());
            var start = waterTrip ? new Vector2Int(5, 2) : new Vector2Int(6, 3);
            var tile = run.Cells.GetCell(start.x, start.y);
            run.Cells.SetCell(start.x, start.y, tile.WithEntity(rabbit, current.Health, current.Energy, current.Age,
                current.FoodEaten, current.FoodReserve, entityId: current.EntityId));
            Assert.That(runner.AdvanceOneTick(), Is.True);

            if (waterTrip)
            {
                Assert.That(run.Cells.GetCell(6, 2).BehaviorState, Is.EqualTo(SpeciesBehaviorState.SeekingWater));
                while (run.Tick < 146) Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Cells.GetCell(7, 3).EntityId, Is.EqualTo(animal.EntityId));
                Assert.That(run.Cells.GetCell(7, 3).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Drinking));
                Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var status), Is.True);
                Assert.That(status.TicksWithoutWater, Is.Zero);
            }
            else
            {
                Assert.That(run.Cells.GetCell(7, 3).BehaviorState, Is.EqualTo(SpeciesBehaviorState.SeekingCover));
                Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var before), Is.True);
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Cells.GetCell(7, 3).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Resting));
                Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var after), Is.True);
                Assert.That(before.Fatigue - after.Fatigue, Is.EqualTo(7));
            }
        }

        [TestCase(4, false, false)]
        [TestCase(4, true, true)]
        [TestCase(2, false, true)]
        public void CoverRestrictsInitialPredatorSightWhilePreservingNearbyOrActivePursuit(
            int distance, bool alreadyPursued, bool shouldSee)
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var grid = new Grid<SpeciesCell>(6, 1, wrapEdges: false);
            var prey = new SpeciesCell(rabbit, energy: 20);
            grid.SetCell(0, 0, new SpeciesCell(fox, energy: 5));
            grid.SetCell(distance, 0, prey);
            var rules = new SpeciesRules(2.7f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                EmptyPattern, rabbit, EmptyPattern, 0, awareness: new SpeciesAwarenessRules(visionRange: 5));
            Assert.That(SpeciesPerception.TryFindFoodTarget(grid, 0, 0, rules, new System.Random(17), out var target,
                pursuedPreyId: alreadyPursued ? prey.EntityId : 0, isCovered: (x, y) => x == distance),
                Is.EqualTo(shouldSee));
            if (shouldSee) Assert.That(target.Cell.EntityId, Is.EqualTo(prey.EntityId));
        }

        [TestCase(false, false, false)]
        [TestCase(false, true, false)]
        [TestCase(true, false, false)]
        [TestCase(true, true, false)]
        [TestCase(false, false, true)]
        [TestCase(false, true, true)]
        [TestCase(true, false, true)]
        [TestCase(true, true, true)]
        public void ShoreAcrossScreenEdgeFollowsScenarioWrapping(bool wrap, bool vertical, bool gap)
        {
            var rabbit = SpeciesIds.Herbivore;
            var water = new TerrainDefinition(TerrainIds.Water, isPassable: false, movementCost: 1f,
                providesResource: false, presentationColor: Color.blue);
            var waterPosition = new Vector2Int(vertical ? 0 : 4, vertical ? 4 : 0);
            var grid = gap
                ? new Grid<SpeciesCell>(5, 5, new MapTopology(5, 5,
                    Enumerable.Range(0, 25).Select(index => new Vector2Int(index % 5, index / 5))
                        .Where(position => position != waterPosition), wrapEdges: wrap))
                : new Grid<SpeciesCell>(5, 5, wrapEdges: wrap);
            if (!gap) grid.SetCell(waterPosition.x, waterPosition.y, SpeciesCell.FromTerrain(water));
            else Assert.That(grid.TryResolveOffset(0, 0, vertical ? Vector2Int.down : Vector2Int.left, out _), Is.False,
                "The shoreline gap must remain impassable even when the scenario wraps.");
            grid.SetCell(0, 0, new SpeciesCell(rabbit, energy: 20));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, null, EmptyPattern, 0, 0f, metabolism: 0),
            };
            var data = new CellularSimData(5, 5, new Dictionary<SpeciesId, float>(), rules, 40f, 0.1f,
                topology: grid.Topology);
            var run = new SimulationRunState(grid, rabbit, 19, 40f, enableSurvivalNeeds: true);
            run.ConfigureContinuousPhases(139);
            var runner = new SpeciesSimulationRunner(run, data);
            while (run.Tick < 139) Assert.That(runner.AdvanceOneTick(), Is.True);
            var replay = SpeciesSimulationRunner.RestoreCheckpoint(runner.CreateCheckpoint(), data);
            Assert.That(run.ContinueWithoutUpgrade(), Is.True);
            Assert.That(replay.Run.ContinueWithoutUpgrade(), Is.True);
            while (run.Tick < 141) Assert.That(runner.AdvanceOneTick(), Is.True);
            while (replay.Run.Tick < 141) Assert.That(replay.AdvanceOneTick(), Is.True);
            Assert.That(run.Cells.GetCell(0, 0).BehaviorState,
                Is.EqualTo(wrap ? SpeciesBehaviorState.Drinking : SpeciesBehaviorState.SeekingWater));
            Assert.That(replay.Run.Cells.Topology.Fingerprint, Is.EqualTo(run.Cells.Topology.Fingerprint));
            Assert.That(replay.Run.Cells.GetCell(0, 0).BehaviorState, Is.EqualTo(run.Cells.GetCell(0, 0).BehaviorState));
            var animalId = run.Cells.GetCell(0, 0).EntityId;
            Assert.That(run.TryGetCreatureNeeds(animalId, out var needs), Is.True);
            Assert.That(replay.Run.TryGetCreatureNeeds(animalId, out var replayNeeds), Is.True);
            Assert.That(replayNeeds.TicksWithoutWater, Is.EqualTo(needs.TicksWithoutWater));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ThirstNeedsReachableShoreForRecovery(bool openPath)
        {
            var rabbit = SpeciesIds.Herbivore;
            var topology = new MapTopology(5, 1, Enumerable.Range(0, 4).Select(x => new Vector2Int(x, 0)),
                wrapEdges: false);
            var grid = new Grid<SpeciesCell>(5, 1, topology);
            var animal = new SpeciesCell(rabbit, energy: 20);
            grid.SetCell(0, 0, animal);
            grid.SetCell(1, 0, SpeciesCell.FromTerrain(new TerrainDefinition(new TerrainId("rock"),
                isPassable: false, movementCost: 1f, providesResource: false, presentationColor: Color.gray)));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(2.7f, right, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern, null,
                    EmptyPattern, 0, metabolism: 0),
            };
            var run = new SimulationRunState(grid, rabbit, 19, 40f, enableSurvivalNeeds: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);
            while (run.Tick < 140) Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var status), Is.True);
            Assert.That(status.IsThirsty, Is.True);
            if (openPath)
            {
                run.Cells.SetCell(1, 0, SpeciesCell.Empty);
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Cells.GetCell(1, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.SeekingWater));
                while (run.Tick < 147) Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Cells.GetCell(3, 0).EntityId, Is.EqualTo(animal.EntityId));
                Assert.That(run.Cells.GetCell(3, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Drinking));
                Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out status), Is.True);
                Assert.That(status.TicksWithoutWater, Is.Zero);
            }
            else
            {
                while (run.Tick < 340) Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Cells.GetCell(0, 0).IsCreature, Is.False);
                Assert.That(run.Metrics.DeathEvents.Single().Cause, Is.EqualTo(SpeciesDeathCause.Dehydration));
            }
        }

        [TestCase(3, SpeciesBehaviorState.Threatened)]
        [TestCase(5, SpeciesBehaviorState.SeekingWater)]
        public void DehydrationChangesTheResponseToDistantPredators(int foxX, SpeciesBehaviorState expected)
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var water = new TerrainDefinition(TerrainIds.Water, isPassable: false, movementCost: 1f,
                providesResource: false, presentationColor: Color.blue);
            var grid = new Grid<SpeciesCell>(7, 1);
            grid.SetCell(0, 0, SpeciesCell.FromTerrain(water));
            var animal = new SpeciesCell(rabbit, energy: 20);
            grid.SetCell(2, 0, animal);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, null, EmptyPattern, 0, metabolism: 0, awareness: new SpeciesAwarenessRules(visionRange: 6)),
                [fox] = new SpeciesRules(0f, EmptyPattern, SpeciesRuleDefaults.CreateCardinalPattern(), 0, EmptyPattern, 0,
                    EmptyPattern, rabbit, EmptyPattern, 0, metabolism: 0, role: SpeciesRole.Carnivore),
            };
            var run = new SimulationRunState(grid, rabbit, 19, 40f, enableSurvivalNeeds: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);
            while (run.Tick < 240) Assert.That(runner.AdvanceOneTick(), Is.True);
            run.Cells.SetCell(foxX, 0, new SpeciesCell(fox, energy: 20));
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.Cells.GetCell(2, 0).BehaviorState, Is.EqualTo(expected));
            Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var status), Is.True);
            Assert.That(status.IsDehydrated, Is.True);
        }

        [TestCase(20, SpeciesBehaviorState.Resting, 86)]
        [TestCase(1, SpeciesBehaviorState.Sleeping, 131)]
        public void FatigueCausesRestOrSleepAndRecovers(int energy, SpeciesBehaviorState expectedState, int actionTick)
        {
            var rabbit = SpeciesIds.Herbivore;
            var grid = new Grid<SpeciesCell>(1, 1);
            var animal = new SpeciesCell(rabbit, energy: energy);
            grid.SetCell(0, 0, animal);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern,
                    SpeciesIds.Plant, EmptyPattern, 0, metabolism: 0, forageBelowEnergy: 5),
            };
            var run = new SimulationRunState(grid, rabbit, 19, 40f, enableSurvivalNeeds: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);
            while (run.Tick < actionTick - 1) Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var before), Is.True);
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.Cells.GetCell(0, 0).BehaviorState, Is.EqualTo(expectedState));
            Assert.That(run.TryGetCreatureNeeds(animal.EntityId, out var after), Is.True);
            Assert.That(after.Fatigue, Is.LessThan(before.Fatigue));
            Assert.That(after.TicksWithoutWater, Is.Zero);
        }

        [Test]
        public void RabbitBondingRequiresReunionAndSharedExperience()
        {
            var rabbit = new SpeciesId("rabbit");
            var directions = SpeciesRuleDefaults.CreateCardinalPattern();
            var grid = new Grid<SpeciesCell>(4, 1, wrapEdges: false);
            var first = new SpeciesCell(rabbit, energy: 20);
            var second = new SpeciesCell(rabbit, energy: 20);
            grid.SetCell(1, 0, first);
            grid.SetCell(2, 0, second);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, null, directions, 1, 1f, 1, metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1)),
            };
            var run = new SimulationRunState(grid, rabbit, 11, 30f, enableRabbitSocialInteractions: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);
            while (run.Tick < 9) Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out var waiting), Is.True);
            Assert.That(waiting.Stage, Is.EqualTo(RabbitBondStage.Attraction));
            Assert.That(waiting.NeedsAnotherEncounter, Is.True);
            Assert.That(run.Cells.GetCell(1, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Resting));
            while (run.Tick < 100) Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out waiting), Is.True);
            Assert.That(waiting.Stage, Is.EqualTo(RabbitBondStage.Bonding));
            Assert.That(waiting.NeedsSharedExperience, Is.True);
            for (var x = 1; x <= 2; x++)
            {
                var animal = run.Cells.GetCell(x, 0);
                run.Cells.SetCell(x, 0, animal.WithEntity(rabbit, animal.Health, animal.Energy, animal.Age,
                    foodEaten: 1, foodReserve: 0f, entityId: animal.EntityId));
            }
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out waiting), Is.True);
            Assert.That(waiting.NeedsSharedExperience, Is.False);
            Assert.That(run.GetCreatureRelationships(rabbit, first.EntityId).Single().LastEvent,
                Is.EqualTo(CreatureAffectionEvent.SharedMeal));
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out var bonded), Is.True);
            Assert.That(bonded.Stage, Is.EqualTo(RabbitBondStage.Bonded));
        }

        [Test]
        public void RabbitCourtshipReservesPartnersUntilOneDies()
        {
            var rabbit = new SpeciesId("rabbit");
            var neighbors = GridPatternTemplates.CreateMooreRange(1);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, null, neighbors, 1, 1f, 1, metabolism: 0),
            };
            var cells = new Grid<SpeciesCell>(7, 3);
            var first = new SpeciesCell(rabbit, energy: 20);
            var partner = new SpeciesCell(rabbit, energy: 20);
            var outsider = new SpeciesCell(rabbit, energy: 20);
            cells.SetCell(2, 1, first);
            cells.SetCell(3, 1, partner);
            var run = new SimulationRunState(cells, rabbit, 11, 50f, enableCreatureProgression: true);
            var runner = new SpeciesSimulationRunner(run, rules, 0.1f);

            for (var tick = 0; tick <= 8; tick++) Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out var courting), Is.True);
            Assert.That(courting.Stage, Is.EqualTo(RabbitBondStage.Courting));

            run.Cells.SetCell(5, 1, run.Cells.GetCell(3, 1));
            run.Cells.SetCell(3, 1, outsider);
            for (var tick = 0; tick < courting.StageDurationTicks + 4; tick++)
                Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out var waiting), Is.True);
            Assert.That(waiting.Stage, Is.EqualTo(RabbitBondStage.Courting));
            Assert.That(waiting.PartnerId, Is.EqualTo(partner.EntityId));
            Assert.That(waiting.TicksRemaining, Is.Zero);
            Assert.That(run.TryGetRabbitBond(outsider.EntityId, out _), Is.False);

            run.Cells.SetCell(3, 1, run.Cells.GetCell(5, 1));
            run.Cells.SetCell(5, 1, run.Cells.GetCell(5, 1).WithoutEntity());
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out var bonding), Is.True);
            Assert.That(bonding.Stage, Is.EqualTo(RabbitBondStage.Bonding));
            for (var tick = 0; tick < SimulationRunState.RabbitCourtshipDurationTicks - 8 - courting.StageDurationTicks; tick++)
                Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out var family), Is.True);
            Assert.That(family.Stage, Is.EqualTo(RabbitBondStage.Family));
            Assert.That(run.TryGetRabbitBond(partner.EntityId, out var otherFamily), Is.True);
            Assert.That(otherFamily.PartnerId, Is.EqualTo(first.EntityId));
            Assert.That(otherFamily.Stage, Is.EqualTo(RabbitBondStage.Family));
            Assert.That(run.Metrics.GetActivity(rabbit).Births, Is.EqualTo(1));

            foreach (var position in run.Cells.Topology.PlayableCoordinates)
            {
                var cell = run.Cells.GetCell(position.x, position.y);
                if (cell.IsCreature && cell.EntityId != first.EntityId && cell.EntityId != partner.EntityId)
                    run.Cells.SetCell(position.x, position.y, cell.WithoutEntity());
            }
            run.Cells.SetCell(2, 1, run.Cells.GetCell(2, 1).WithReproductionCooldown(0));
            run.Cells.SetCell(3, 1, run.Cells.GetCell(3, 1).WithReproductionCooldown(0));
            run.Cells.SetCell(2, 0, outsider);
            for (var tick = 0; tick < SimulationRunState.RabbitCourtshipDurationTicks + 1; tick++)
                Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.Metrics.GetActivity(rabbit).Births, Is.EqualTo(1));
            Assert.That(run.TryGetRabbitBond(outsider.EntityId, out _), Is.False);

            run.Cells.SetCell(3, 1, run.Cells.GetCell(3, 1).WithoutEntity());
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out _), Is.False);
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetRabbitBond(first.EntityId, out var renewed), Is.True);
            Assert.That(renewed.Stage, Is.EqualTo(RabbitBondStage.Attraction));
            Assert.That(renewed.PartnerId, Is.EqualTo(outsider.EntityId));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void RabbitJourneyTracksBothParentsThroughBirthAndCheckpoint(int gestationTicks)
        {
            var rabbit = new SpeciesId("rabbit");
            var pattern = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: pattern,
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 1,
                    metabolism: 0,
                    gestationTicks: gestationTicks),
            };
            var cells = new Grid<SpeciesCell>(5, 1);
            var parent = new SpeciesCell(rabbit, energy: 10);
            var mate = new SpeciesCell(rabbit, energy: 10);
            var unrelated = new SpeciesCell(rabbit, energy: 10);
            cells.SetCell(1, 0, parent);
            cells.SetCell(2, 0, mate);
            cells.SetCell(4, 0, unrelated);
            var run = new SimulationRunState(cells, rabbit, seed: 11, durationSeconds: 50f, enableCreatureProgression: true);
            run.ConfigureContinuousPhases(SimulationRunState.RabbitCourtshipDurationTicks + gestationTicks + 1);
            run.Metrics.CaptureDetailedEvents = false;
            var runner = new SpeciesSimulationRunner(run, rules, stepSeconds: 0.1f);

            for (var elapsed = 0; elapsed <= SimulationRunState.RabbitCourtshipDurationTicks; elapsed++)
                Assert.That(runner.AdvanceOneTick(), Is.True);
            var pairing = run.GetCreatureRelationships(rabbit, parent.EntityId).Single(entry => entry.OtherId == mate.EntityId);
            Assert.That(pairing.IsMate, Is.True);
            Assert.That(pairing.Affection, Is.EqualTo(1));
            if (gestationTicks > 0)
            {
                Assert.That(run.Cells.GetCell(1, 0).PendingLitterSize, Is.EqualTo(1));
                Assert.That(run.Cells.GetCell(1, 0).GestationTotalTicks, Is.EqualTo(gestationTicks));
                Assert.That(run.GetCreatureBoardCues(parent.EntityId), Is.EqualTo(CreatureBoardCue.Pairing));
                run.Cells.SetCell(2, 0, run.Cells.GetCell(2, 0).WithoutEntity());
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.GetCreatureRelationships(rabbit, parent.EntityId)
                    .Single(entry => entry.OtherId == mate.EntityId).Affection, Is.EqualTo(1));
            }

            var child = run.Cells.GetCell(0, 0);
            if (!child.IsCreature) child = run.Cells.GetCell(2, 0);
            Assert.That(child.IsCreature, Is.True);
            Assert.That(run.Metrics.BirthEvents, Is.Empty);
            Assert.That(run.IsRabbitDescendant(child.EntityId, parent.EntityId), Is.True);
            Assert.That(run.IsRabbitDescendant(child.EntityId, mate.EntityId), Is.True);
            Assert.That(run.IsRabbitDescendant(child.EntityId, unrelated.EntityId), Is.False);

            var checkpoint = runner.CreateCheckpoint();
            runner.Restart();
            Assert.That(run.IsRabbitDescendant(child.EntityId, mate.EntityId), Is.False);

            var restored = checkpoint.Restore();
            Assert.That(restored.IsRabbitDescendant(child.EntityId, mate.EntityId), Is.True);
            for (var x = 0; x < restored.Cells.Width; x++)
                restored.Cells.SetCell(x, 0, SpeciesCell.Empty);
            restored.Cells.SetCell(1, 0, SpeciesCell.Empty.WithEntity(
                rabbit, health: 1, energy: 10, age: 0, foodEaten: 0, foodReserve: 0, entityId: child.EntityId));
            restored.Cells.SetCell(2, 0, unrelated);
            var restoredRunner = new SpeciesSimulationRunner(restored, rules, stepSeconds: 0.1f);
            Assert.That(restored.ContinueWithoutUpgrade(), Is.True);
            for (var tick = 0; tick <= SimulationRunState.RabbitCourtshipDurationTicks + gestationTicks; tick++)
                Assert.That(restoredRunner.AdvanceOneTick(), Is.True);

            var grandchild = restored.Cells.GetCell(0, 0);
            Assert.That(grandchild.IsCreature, Is.True);
            Assert.That(restored.IsRabbitDescendant(grandchild.EntityId, mate.EntityId), Is.True);
            Assert.That(restored.IsRabbitDescendant(grandchild.EntityId, unrelated.EntityId), Is.True);
            Assert.That(checkpoint.Restore().IsRabbitDescendant(grandchild.EntityId, mate.EntityId), Is.False);
        }

        [Test]
        public void PregnantCreatureKeepsItsLitterWhenItMoves()
        {
            var movement = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: movement,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: movement,
                    reproductionNeighborCount: 0,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 1,
                    metabolism: 0,
                    gestationTicks: 48),
            };
            var cells = new Grid<SpeciesCell>(3, 1);
            cells.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            var parentId = cells.GetCell(0, 0).EntityId;

            cells = SpeciesSimulation.Step(cells, rules, seed: 15);
            Assert.That(cells.GetCell(0, 0).PendingLitterSize, Is.EqualTo(1));

            var fasterMovement = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId);
            rules[SpeciesIds.Carnivore] = fasterMovement.Apply(fasterMovement.Apply(rules[SpeciesIds.Carnivore]));
            var moved = false;
            for (var tick = 0; tick < 10; tick++)
            {
                cells = SpeciesSimulation.Step(cells, rules, seed: 15);
                for (var x = 0; x < cells.Width; x++)
                {
                    var cell = cells.GetCell(x, 0);
                    if (cell.EntityId != parentId)
                    {
                        continue;
                    }

                    Assert.That(cell.PendingLitterSize, Is.EqualTo(1));
                    moved |= x > 0;
                    break;
                }
            }

            Assert.That(moved, Is.True, "The test fixture must exercise an actual move.");
        }

        [Test]
        public void GestationEndsWithoutBirthWhenParentStarves()
        {
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: new GridPattern(new[] { Vector2Int.right }),
                    reproductionNeighborCount: 0,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 1,
                    metabolism: 1,
                    gestationTicks: 48),
            };
            var cells = new Grid<SpeciesCell>(2, 1);
            cells.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            var metrics = new SpeciesSimulationMetrics();

            cells = SpeciesSimulation.Step(cells, rules, seed: 12, metrics: metrics);
            Assert.That(cells.GetCell(0, 0).PendingLitterSize, Is.EqualTo(1));

            cells = SpeciesSimulation.Step(cells, rules, seed: 12, metrics: metrics);
            Assert.That(cells.GetCell(0, 0).IsCreature, Is.False);
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.Zero);
        }

        [Test]
        public void GestationWaitsForAnOpenBirthCell()
        {
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: new GridPattern(new[] { Vector2Int.right }),
                    reproductionNeighborCount: 0,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 1,
                    metabolism: 0,
                    gestationTicks: 48),
            };
            var cells = new Grid<SpeciesCell>(2, 1);
            cells.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            var metrics = new SpeciesSimulationMetrics();

            cells = SpeciesSimulation.Step(cells, rules, seed: 13, metrics: metrics);
            Assert.That(cells.GetCell(0, 0).PendingLitterSize, Is.EqualTo(1));
            cells.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 0));

            for (var tick = 0; tick < 48; tick++)
            {
                cells = SpeciesSimulation.Step(cells, rules, seed: 13, metrics: metrics);
            }

            Assert.That(cells.GetCell(0, 0).GestationTicksRemaining, Is.Zero);
            Assert.That(cells.GetCell(0, 0).PendingLitterSize, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.Zero);

            cells.SetCell(1, 0, SpeciesCell.Empty);
            cells = SpeciesSimulation.Step(cells, rules, seed: 13, metrics: metrics);

            Assert.That(cells.GetCell(0, 0).PendingLitterSize, Is.Zero);
            Assert.That(cells.GetCell(1, 0).IsCreature, Is.True);
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.EqualTo(1));
        }

        [Test]
        public void GestationWaitsForTheWholeLitterWhenOnlyOneBirthCellIsOpen()
        {
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: new GridPattern(new[] { Vector2Int.left, Vector2Int.right }),
                    reproductionNeighborCount: 0,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 1,
                    litterMinimum: 2,
                    litterMaximum: 2,
                    metabolism: 0,
                    gestationTicks: 48),
            };
            var cells = new Grid<SpeciesCell>(3, 1);
            cells.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 10));
            var metrics = new SpeciesSimulationMetrics();

            cells = SpeciesSimulation.Step(cells, rules, seed: 14, metrics: metrics);
            Assert.That(cells.GetCell(1, 0).PendingLitterSize, Is.EqualTo(2));
            cells.SetCell(2, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 0));

            for (var tick = 0; tick < 48; tick++)
            {
                cells = SpeciesSimulation.Step(cells, rules, seed: 14, metrics: metrics);
            }

            Assert.That(cells.GetCell(1, 0).GestationTicksRemaining, Is.Zero);
            Assert.That(cells.GetCell(1, 0).PendingLitterSize, Is.EqualTo(2));
            Assert.That(cells.GetCell(0, 0).IsCreature, Is.False);
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.Zero);

            cells.SetCell(2, 0, SpeciesCell.Empty);
            cells = SpeciesSimulation.Step(cells, rules, seed: 14, metrics: metrics);

            Assert.That(cells.GetCell(1, 0).PendingLitterSize, Is.Zero);
            Assert.That(cells.GetCell(0, 0).IsCreature, Is.True);
            Assert.That(cells.GetCell(2, 0).IsCreature, Is.True);
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).Births, Is.EqualTo(2));
            Assert.That(metrics.BirthEvents, Has.Count.EqualTo(2));
        }

        [Test]
        public void AlphaOffspringRulePromotesNewbornCreaturesAndChangesTheRulesetFingerprint()
        {
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 3));
            var parentId = source.GetCell(0, 0).EntityId;
            var reproductionPattern = new GridPattern(new[] { Vector2Int.right, Vector2Int.left });
            var carnivoreRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: reproductionPattern,
                reproductionNeighborCount: 1,
                reproductionChance: 1f,
                reproductionFoodRequired: 2,
                maxReproductionGroupSize: 3,
                startingEnergy: 2,
                metabolism: 0);
            var alphaRule = new AlphaOffspringRule(
                SpeciesIds.Carnivore,
                chance: 1f,
                healthBonus: 2,
                energyBonus: 3);
            var data = new CellularSimData(
                3,
                1,
                new Dictionary<SpeciesId, float>(),
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Carnivore] = carnivoreRules,
                },
                runDurationSeconds: 1f,
                stepInterval: 0.1f,
                alphaOffspringRules: new Dictionary<SpeciesId, AlphaOffspringRule>
                {
                    [SpeciesIds.Carnivore] = alphaRule,
                });

            var next = SpeciesSimulation.Step(source, data, seed: 42);
            var offspring = next.GetCell(2, 0);

            Assert.That(offspring.IsAlpha, Is.True);
            Assert.That(offspring.Health, Is.EqualTo(3));
            Assert.That(offspring.Energy, Is.EqualTo(5));
            Assert.That(offspring.EntityId, Is.Not.EqualTo(parentId));
            Assert.That(data.WithoutAlphaOffspringRule(SpeciesIds.Carnivore).Fingerprint,
                Is.Not.EqualTo(data.Fingerprint));
        }

        [Test]
        public void VisionFindsFoodWithinRangeAndNavigationRoutesAroundBlockedTerrain()
        {
            var rock = new TerrainDefinition(
                new TerrainId("rock"),
                isPassable: false,
                movementCost: 1f,
                providesResource: false,
                presentationColor: Color.gray);
            var cells = new Grid<SpeciesCell>(3, 2);
            cells.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore));
            cells.SetCell(1, 0, SpeciesCell.FromTerrain(rock));
            cells.SetCell(2, 0, SpeciesCell.Grass(2f));
            var rules = new SpeciesRules(
                movementSpeed: 1f,
                movementPattern: SpeciesRuleDefaults.CreateCardinalPattern(),
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: SpeciesRuleDefaults.CreateCardinalPattern(),
                dietTarget: SpeciesIds.Plant,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                awareness: new SpeciesAwarenessRules(visionRange: 2));

            Assert.That(SpeciesPerception.TryFindFoodTarget(
                cells,
                0,
                0,
                rules,
                new System.Random(5),
                out var target), Is.True);
            Assert.That(target.Location, Is.EqualTo(new Vector2Int(2, 0)));
            Assert.That(SpeciesNavigation.TryFindNextStep(
                cells,
                new Vector2Int(0, 0),
                target.Location,
                rules.MovementPattern,
                rules.DietPattern,
                new System.Random(5),
                out var nextStep), Is.True);
            Assert.That(nextStep, Is.EqualTo(new Vector2Int(0, 1)));
        }

        [Test]
        public void CamouflagePreventsNewFoxSightingsOfRabbitsBeyondContactRange()
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var camouflagedRabbit = new SpeciesUpgrade(SpeciesUpgradeCatalog.CamouflageId, 5,
                SpeciesUpgradeType.CamouflageChance, 1f);
            var rabbitRules = CreateRules(movementSpeed: 0f, metabolism: 0);
            var foxRules = new SpeciesRules(
                movementSpeed: 0f, movementPattern: EmptyPattern,
                attackPattern: EmptyPattern, attackAmount: 0, blockPattern: EmptyPattern, blockAmount: 0,
                dietPattern: EmptyPattern, dietTarget: rabbit, reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0, metabolism: 0, forageBelowEnergy: 8,
                awareness: new SpeciesAwarenessRules(visionRange: 4), role: SpeciesRole.Carnivore);
            var ecosystem = new Dictionary<SpeciesId, SpeciesRules> { [rabbit] = rabbitRules, [fox] = foxRules };
            var cells = new Grid<SpeciesCell>(5, 1);
            var prey = new SpeciesCell(rabbit, energy: 8);
            var searcher = new SpeciesCell(fox, energy: 2);
            cells.SetCell(0, 0, searcher);
            cells.SetCell(3, 0, prey);

            Assert.That(SpeciesPerception.TryFindFoodTarget(cells, 0, 0, foxRules, new System.Random(5),
                out _, ecosystem), Is.True);
            Assert.Throws<ArgumentException>(() => camouflagedRabbit.CreateSnapshot(fox));
            ecosystem[rabbit] = camouflagedRabbit.CreateSnapshot(rabbit).Apply(rabbitRules);
            Assert.That(foxRules.Awareness.CamouflageChance, Is.Zero);

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(cells, ecosystem, seed: 5, metrics: metrics);
            Assert.That(next.GetCell(0, 0).BehaviorState, Is.Not.EqualTo(SpeciesBehaviorState.Hunting));
            var cue = metrics.ActionCues.Single(item => item.Kind == SimulationActionKind.Camouflage);
            Assert.That(cue.EntityId, Is.EqualTo(prey.EntityId));
            Assert.That(cue.AttackerEntityId, Is.EqualTo(searcher.EntityId));

            Assert.That(SpeciesPerception.TryFindFoodTarget(cells, 0, 0, foxRules, new System.Random(5),
                out _, ecosystem, pursuedPreyId: prey.EntityId), Is.True);
            cells.SetCell(3, 0, default);
            cells.SetCell(1, 0, prey);
            Assert.That(SpeciesPerception.TryFindFoodTarget(cells, 0, 0, foxRules, new System.Random(5),
                out _, ecosystem), Is.True);
        }

        [Test]
        public void RabbitFleesApproachingFoxWhileFoxPursuesVisibleRabbit()
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var leftRight = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: leftRight,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: leftRight,
                    dietTarget: SpeciesIds.Plant,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 8,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 2, intelligence: 1)),
                [fox] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: right,
                    attackPattern: leftRight,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: rabbit,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 8,
                    metabolism: 0,
                    forageBelowEnergy: 8,
                    awareness: new SpeciesAwarenessRules(visionRange: 3, intelligence: 1)),
                [SpeciesIds.Plant] = CreateRules(
                    movementSpeed: 0f,
                    role: SpeciesRole.Plant,
                    metabolism: -1),
            };

            var fleeing = new Grid<SpeciesCell>(3, 1);
            fleeing.SetCell(0, 0, SpeciesCell.Grass(2f));
            var fleeingRabbit = new SpeciesCell(rabbit, energy: 8);
            var fleeingFox = new SpeciesCell(fox, energy: 8);
            fleeing.SetCell(1, 0, fleeingRabbit);
            fleeing.SetCell(2, 0, fleeingFox);
            var previousThreatened = new Grid<SpeciesCell>(3, 1);
            previousThreatened.SetCell(0, 0, fleeingRabbit.WithEntity(
                rabbit,
                fleeingRabbit.Health,
                fleeingRabbit.Energy,
                fleeingRabbit.Age,
                fleeingRabbit.FoodEaten,
                fleeingRabbit.FoodReserve,
                entityId: fleeingRabbit.EntityId));
            previousThreatened.SetCell(2, 0, fleeingFox.WithEntity(
                fox,
                fleeingFox.Health,
                fleeingFox.Energy,
                fleeingFox.Age,
                fleeingFox.FoodEaten,
                fleeingFox.FoodReserve,
                entityId: fleeingFox.EntityId));
            var escaped = SpeciesSimulation.Step(
                fleeing,
                rules,
                seed: 11,
                previousSource: previousThreatened);

            Assert.That(escaped.GetCell(0, 0).SpeciesId, Is.EqualTo(rabbit));
            Assert.That(escaped.GetCell(0, 0).IsTerrainResource, Is.True);
            Assert.That(escaped.GetCell(2, 0).SpeciesId, Is.EqualTo(fox));

            var pursuing = new Grid<SpeciesCell>(3, 1);
            pursuing.SetCell(0, 0, new SpeciesCell(fox, energy: 8));
            pursuing.SetCell(
                2,
                0,
                new SpeciesCell(rabbit, energy: 8)
                    .WithBehaviorState(SpeciesBehaviorState.Sleeping));
            var hunted = SpeciesSimulation.Step(pursuing, rules, seed: 11);

            Assert.That(hunted.GetCell(1, 0).SpeciesId, Is.EqualTo(fox));
            Assert.That(hunted.GetCell(2, 0).SpeciesId, Is.EqualTo(rabbit));

            var movementUpgrade = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.FasterMovementId);
            var fasterRules = new Dictionary<SpeciesId, SpeciesRules>(rules)
            {
                [rabbit] = movementUpgrade.Apply(movementUpgrade.Apply(rules[rabbit])),
            };
            var fasterThreatened = new Grid<SpeciesCell>(5, 1);
            var fasterFox = new SpeciesCell(fox, energy: 8);
            var fasterRabbit = new SpeciesCell(rabbit, energy: 8);
            fasterThreatened.SetCell(1, 0, fasterFox);
            fasterThreatened.SetCell(2, 0, fasterRabbit);
            var previousFasterThreatened = new Grid<SpeciesCell>(5, 1);
            previousFasterThreatened.SetCell(1, 0, fasterFox.WithEntity(
                fox,
                fasterFox.Health,
                fasterFox.Energy,
                fasterFox.Age,
                fasterFox.FoodEaten,
                fasterFox.FoodReserve,
                entityId: fasterFox.EntityId));
            previousFasterThreatened.SetCell(3, 0, fasterRabbit.WithEntity(
                rabbit,
                fasterRabbit.Health,
                fasterRabbit.Energy,
                fasterRabbit.Age,
                fasterRabbit.FoodEaten,
                fasterRabbit.FoodReserve,
                entityId: fasterRabbit.EntityId));

            var escapedWithUpgrade = SpeciesSimulation.Step(
                fasterThreatened,
                fasterRules,
                seed: 11,
                previousSource: previousFasterThreatened);

            Assert.That(escapedWithUpgrade.GetCell(3, 0).EntityId, Is.EqualTo(fasterRabbit.EntityId));
            Assert.That(escapedWithUpgrade.GetCell(4, 0).IsCreature, Is.False);
        }

        [Test]
        public void RabbitFoxFixtureStartsWithAmpleGrassAndReciprocalDietRules()
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var movement = SpeciesRuleDefaults.CreateCardinalPattern();
            var grassRules = CreateRules(
                movementSpeed: 0f,
                role: SpeciesRole.Plant,
                metabolism: -1,
                startingFoodReserve: 1f);
            var rabbitRules = new SpeciesRules(
                movementSpeed: 2.2f,
                movementPattern: movement,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: movement,
                blockAmount: 0,
                dietPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                dietTarget: SpeciesIds.Plant,
                reproductionPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                reproductionNeighborCount: 1,
                reproductionChance: 0.25f,
                reproductionFoodRequired: 1,
                maxReproductionGroupSize: 4,
                startingEnergy: 16,
                metabolism: 1,
                awareness: new SpeciesAwarenessRules(visionRange: 5, intelligence: 1),
                forageBelowEnergy: 16);
            var foxRules = new SpeciesRules(
                movementSpeed: 0.8f,
                movementPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                attackPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                attackAmount: 2,
                blockPattern: movement,
                blockAmount: 0,
                dietPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                dietTarget: rabbit,
                reproductionPattern: movement,
                reproductionNeighborCount: 1,
                reproductionChance: 0.02f,
                reproductionFoodRequired: 1,
                maxReproductionGroupSize: 3,
                startingEnergy: 32,
                energyValue: 8,
                metabolism: 1,
                awareness: new SpeciesAwarenessRules(visionRange: 6, intelligence: 1),
                forageBelowEnergy: 32);
            var data = new CellularSimData(
                32,
                20,
                new Dictionary<SpeciesId, float>
                {
                    [SpeciesIds.Plant] = 0.65f,
                    [rabbit] = 0.15f,
                    [fox] = 0.015f,
                },
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Plant] = grassRules,
                    [rabbit] = rabbitRules,
                    [fox] = foxRules,
                },
                runDurationSeconds: 20f,
                stepInterval: 0.1f);

            var grid = SpeciesInitialGridFactory.Create(data, runSeed: 11);
            var grassCount = 0;
            var rabbitCount = 0;
            var foxCount = 0;
            for (var y = 0; y < grid.Height; y++)
            {
                for (var x = 0; x < grid.Width; x++)
                {
                    var cell = grid.GetCell(x, y);
                    if (cell.IsPlantResource && cell.ResourceSpeciesId == SpeciesIds.Plant)
                    {
                        grassCount++;
                    }
                    else if (cell.IsCreature && cell.SpeciesId == rabbit)
                    {
                        rabbitCount++;
                    }
                    else if (cell.IsCreature && cell.SpeciesId == fox)
                    {
                        foxCount++;
                    }
                }
            }

            Assert.That(grassCount, Is.GreaterThan(rabbitCount + foxCount));
            Assert.That(data.StartingProbabilities[SpeciesIds.Plant], Is.GreaterThan(data.StartingProbabilities[rabbit]));
            Assert.That(rabbitRules.DietTargetId, Is.EqualTo(SpeciesIds.Plant));
            Assert.That(foxRules.DietTargetId, Is.EqualTo(rabbit));
        }

        [Test]
        public void IntelligencePrioritizesAVisibleMateOverVisibleFoodWhenReadyToReproduce()
        {
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(1, 0, SpeciesCell.Grass(2f));
            source.SetCell(2, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 5));
            source.SetCell(4, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 5));
            var cardinal = SpeciesRuleDefaults.CreateCardinalPattern();
            var herbivoreRules = new SpeciesRules(
                movementSpeed: 2.7f,
                movementPattern: cardinal,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: cardinal,
                dietTarget: SpeciesIds.Plant,
                reproductionPattern: new GridPattern(new[] { Vector2Int.right }),
                reproductionNeighborCount: 1,
                reproductionChance: 1f,
                reproductionFoodRequired: 1,
                startingEnergy: 1,
                metabolism: 0,
                awareness: new SpeciesAwarenessRules(visionRange: 3, intelligence: 1));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = herbivoreRules,
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(3, 0).SpeciesId, Is.EqualTo(SpeciesIds.Herbivore));
            Assert.That(next.GetCell(2, 0).IsCreature, Is.False);
        }

        [Test]
        public void PlantMetabolismAddsEnergyWithoutOccupyingTheTile()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, SpeciesCell.Grass(1f));
            var plantRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                reproductionChance: 0f,
                metabolism: -1);
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Plant] = plantRules,
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(0, 0).IsOccupied, Is.False);
            Assert.That(next.GetCell(0, 0).TerrainEnergy, Is.EqualTo(2f));
        }

        [Test]
        public void CreaturesCanMoveThroughGrassTiles()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Carnivore, energy: 2));
            source.SetCell(1, 0, SpeciesCell.Grass(2f));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Carnivore] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: right,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(0, 0).IsCreature, Is.False);
            Assert.That(next.GetCell(1, 0).IsCreature, Is.True);
            Assert.That(next.GetCell(1, 0).IsPlantResource, Is.True);
            Assert.That(next.GetCell(1, 0).WithoutEntity().SpeciesId, Is.EqualTo(SpeciesIds.Plant));
            var snapshot = SpeciesPopulationSnapshot.Create(next, tick: 1);
            Assert.That(snapshot.GetCount(SpeciesIds.Carnivore), Is.EqualTo(1));
            Assert.That(snapshot.GetCount(SpeciesIds.Plant), Is.EqualTo(1));
        }

        [Test]
        public void CreatureMovementAndResourceDepletionPreserveBothCellLayers()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, SpeciesCell.Grass(2f).WithEntity(
                SpeciesIds.Herbivore,
                health: 1,
                energy: 5,
                age: 0,
                foodEaten: 0,
                foodReserve: 0f));
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: right,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);
            var vacatedGrass = next.GetCell(0, 0);
            var depletedUnderCreature = SpeciesCell.Grass(2f).WithEntity(
                SpeciesIds.Herbivore,
                health: 1,
                energy: 5,
                age: 0,
                foodEaten: 0,
                foodReserve: 0f).WithoutPlantResource();

            Assert.That(vacatedGrass.IsCreature, Is.False);
            Assert.That(vacatedGrass.IsPlantResource, Is.True);
            Assert.That(vacatedGrass.ResourceSpeciesId, Is.EqualTo(SpeciesIds.Plant));
            Assert.That(depletedUnderCreature.IsCreature, Is.True);
            Assert.That(depletedUnderCreature.TerrainId, Is.EqualTo(TerrainIds.Bare));
            Assert.That(depletedUnderCreature.TerrainEnergy, Is.EqualTo(0f));
            Assert.That(depletedUnderCreature.IsPlantResource, Is.False);
            Assert.That(depletedUnderCreature.WithTerrainEnergy(1f).IsPlantResource, Is.False);
        }

        [Test]
        public void PopulationLimitCountsCreatureAndResourceLayersSeparately()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, SpeciesCell.Grass(2f).WithEntity(
                SpeciesIds.Herbivore,
                health: 1,
                energy: 5,
                age: 0,
                foodEaten: 0,
                foodReserve: 0f));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = CreateRules(metabolism: 0),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42, maxPopulation: 1);
            var snapshot = SpeciesPopulationSnapshot.Create(next, tick: 1);

            Assert.That(
                snapshot.GetCount(SpeciesIds.Herbivore) + snapshot.GetCount(SpeciesIds.Plant),
                Is.EqualTo(1));
            Assert.That(next.GetCell(0, 0).TerrainId, Is.EqualTo(TerrainIds.Grass));
        }

        [Test]
        public void SpeciesWithDietTargetStarvesWhenEnergyRunsOut()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Carnivore, energy: 1));
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: SpeciesArchetype.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    startingEnergy: 1),
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(0, 0).IsOccupied, Is.False);
            Assert.That(metrics.GetActivity(SpeciesIds.Carnivore).StarvationDeaths, Is.EqualTo(1));
        }

        [Test]
        public void HerbivoresStarveWhenPlantFoodIsUnavailable()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Herbivore, energy: 1));

            var next = SpeciesSimulation.Step(source, SpeciesRuleDefaults.Create(), seed: 42);

            Assert.That(next.GetCell(0, 0).IsOccupied, Is.False);
        }

        [Test]
        public void HerbivoreMovesTowardAnAvailableMateInsteadOfWanderingPastIt()
        {
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Herbivore));
            source.SetCell(2, 0, new SpeciesCell(SpeciesArchetype.Herbivore));
            var cardinal = new GridPattern(new[] { Vector2Int.right, Vector2Int.left });
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Herbivore] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: cardinal,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: cardinal,
                    dietTarget: SpeciesArchetype.Plant,
                    reproductionPattern: cardinal,
                    reproductionNeighborCount: 1,
                    reproductionChance: 0f,
                    maxReproductionGroupSize: 3,
                    metabolism: 0),
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(0, 0).IsOccupied, Is.False);
            Assert.That(next.GetCell(1, 0).Species, Is.EqualTo(SpeciesArchetype.Herbivore));
            Assert.That(next.GetCell(2, 0).Species, Is.EqualTo(SpeciesArchetype.Herbivore));
        }

        [Test]
        public void MooreMovementTieBreakIsSeededAndNotPatternOrdered()
        {
            var source = new Grid<SpeciesCell>(3, 3);
            source.SetCell(1, 1, new SpeciesCell(SpeciesArchetype.Carnivore, energy: 10));
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Carnivore] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };

            var first = SpeciesSimulation.Step(source, rules, seed: 17);
            var second = SpeciesSimulation.Step(source, rules, seed: 17);
            var destinations = new HashSet<Vector2Int>();
            for (var seed = 0; seed < 32; seed++)
            {
                var next = SpeciesSimulation.Step(source, rules, seed);
                for (var y = 0; y < next.Height; y++)
                {
                    for (var x = 0; x < next.Width; x++)
                    {
                        if (next.GetCell(x, y).IsCreature)
                        {
                            destinations.Add(new Vector2Int(x, y));
                        }
                    }
                }
            }

            for (var y = 0; y < first.Height; y++)
            {
                for (var x = 0; x < first.Width; x++)
                {
                    Assert.That(
                        first.GetCell(x, y).IsCreature,
                        Is.EqualTo(second.GetCell(x, y).IsCreature));
                }
            }

            Assert.That(destinations.Count, Is.GreaterThan(1));
        }

        [TestCase(0f, 1, false)]
        [TestCase(2.2f, 1, false)]
        [TestCase(2.7f, 1, true)]
        [TestCase(10f, 1, true)]
        [TestCase(10f, 2, false)]
        public void MovementUsesAtMostOneAdjacentCellPerTick(float movementSpeed, int offset, bool movesOnFirstTick)
        {
            var source = new Grid<SpeciesCell>(3, 1);
            var creature = new SpeciesCell(SpeciesIds.Herbivore, energy: 10);
            source.SetCell(0, 0, creature);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: movementSpeed,
                    movementPattern: new GridPattern(new[] { new Vector2Int(offset, 0) }),
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0),
            };
            for (var seed = 0; seed < 32; seed++)
            {
                var metrics = new SpeciesSimulationMetrics();
                var next = SpeciesSimulation.Step(source, rules, seed, metrics: metrics);
                var moved = next.GetCell(1, 0).EntityId == creature.EntityId;
                Assert.That(moved, Is.EqualTo(movesOnFirstTick), $"Seed {seed}");
                Assert.That(next.GetCell(moved ? 0 : 1, 0).IsCreature, Is.False, $"Seed {seed}");
                Assert.That(next.GetCell(moved ? 1 : 0, 0).EntityId, Is.EqualTo(creature.EntityId), $"Seed {seed}");
                Assert.That(next.GetCell(2, 0).IsCreature, Is.False, $"Seed {seed}");
                Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).MovementSteps,
                    Is.EqualTo(moved ? 1 : 0), $"Seed {seed}");
            }
        }

        [TestCase(2, true)]
        [TestCase(3, false)]
        public void CriticalHungerMakesGrazingTakePrecedenceOverMating(int energy, bool starving)
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var left = new GridPattern(new[] { Vector2Int.left });
            var rabbit = SpeciesIds.Herbivore;
            var rules = new SpeciesRules(
                0f, EmptyPattern, EmptyPattern, 0, EmptyPattern, 0, left, SpeciesIds.Plant, right, 1,
                reproductionChance: 1f, metabolism: 0, maximumEnergy: 10, starvingEnergyThreshold: 2,
                awareness: new SpeciesAwarenessRules(visionRange: 1));
            var ecosystem = new Dictionary<SpeciesId, SpeciesRules>(SpeciesRuleDefaults.Create()) { [rabbit] = rules };
            var source = new Grid<SpeciesCell>(4, 1);
            source.SetCell(0, 0, SpeciesCell.Grass(5f));
            source.SetCell(1, 0, new SpeciesCell(rabbit, energy: energy));
            source.SetCell(2, 0, new SpeciesCell(rabbit, energy: 8));

            Assert.That(rules.IsStarving(energy), Is.EqualTo(starving));
            var next = SpeciesSimulation.Step(source, ecosystem, seed: 17);

            var creature = next.GetCell(1, 0);
            Assert.That(creature.BehaviorState, Is.EqualTo(starving ? SpeciesBehaviorState.Eating : SpeciesBehaviorState.Mating));
            if (starving)
            {
                Assert.That(creature.Energy, Is.GreaterThan(energy));
                Assert.That(rules.IsStarving(creature.Energy), Is.False);
                Assert.That(next.GetCell(3, 0).IsCreature, Is.False);
            }
        }

        [TestCase(2, true)]
        [TestCase(3, false)]
        public void StarvingSpeedModifierOnlyAppliesAtCriticalEnergy(int energy, bool moves)
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var rabbit = SpeciesIds.Herbivore;
            var rules = new SpeciesRules(
                2.2f, right, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern, SpeciesIds.Plant, EmptyPattern, 0,
                metabolism: 0, maximumEnergy: 10, starvingEnergyThreshold: 1);
            rules = SpeciesAttributeRegistry.Apply(rules, new SpeciesUpgradeModifier(SpeciesAttributeIds.StarvingEnergyThreshold, 1));
            var sprint = new SpeciesUpgrade("test.starving-sprint", 0, SpeciesUpgradeType.StarvingMovementSpeedBonus, 0.5f);
            var upgraded = sprint.Apply(rules);
            Assert.That(sprint.CreateSnapshot(rabbit).Modifiers[0].AttributeId, Is.EqualTo(SpeciesAttributeIds.StarvingMovementSpeedBonus));
            Assert.That(upgraded.StarvingEnergyThreshold, Is.EqualTo(2));
            var ecosystem = new Dictionary<SpeciesId, SpeciesRules> { [rabbit] = upgraded };
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: energy));

            var next = SpeciesSimulation.Step(source, ecosystem, seed: 17);

            Assert.That(next.GetCell(1, 0).IsCreature, Is.EqualTo(moves));
            Assert.That(next.GetCell(2, 0).IsCreature, Is.False);
        }

        [Test]
        public void PlantsCanWiltAndCreateOpenTiles()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Plant));
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Plant] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    wiltChance: 1f),
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(0, 0).IsOccupied, Is.False);
            Assert.That(metrics.GetActivity(SpeciesIds.Plant).WiltDeaths, Is.EqualTo(1));
        }

        [TestCase("rabbit")]
        [TestCase("fox")]
        public void PlantsWiltUnderCreaturesWithoutAnimalDeath(string speciesId)
        {
            var species = new SpeciesId(speciesId);
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, SpeciesCell.FromTerrain(TerrainDefaults.Grass, 5f, SpeciesIds.Plant)
                .WithEntity(species, health: 1, energy: 5, age: 4, foodEaten: 0, foodReserve: 0f));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Plant] = CreateRules(role: SpeciesRole.Plant, metabolism: 0, wiltChance: 1f),
                [species] = CreateRules(movementSpeed: 0f, metabolism: 0),
            };
            var metrics = new SpeciesSimulationMetrics();

            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(0, 0).EntityId, Is.EqualTo(source.GetCell(0, 0).EntityId));
            Assert.That(next.GetCell(0, 0).IsCreature, Is.True);
            Assert.That(next.GetCell(0, 0).IsPlantResource, Is.False);
            Assert.That(metrics.GetActivity(species).Deaths, Is.Zero);
            Assert.That(metrics.GetActivity(SpeciesIds.Plant).WiltDeaths, Is.EqualTo(1));
            Assert.That(metrics.DeathEvents, Has.Count.EqualTo(1));
            var death = metrics.DeathEvents[0];
            Assert.That(death.Species, Is.EqualTo(SpeciesIds.Plant));
            Assert.That(death.Cause, Is.EqualTo(SpeciesDeathCause.Wilt));
            Assert.That(death.EntityId, Is.Zero);
            Assert.That(death.Age, Is.Zero);
            Assert.That(death.IsCreature, Is.False);
        }

        [Test]
        public void PopulationLimitReportsRemovedLayerOnSharedTiles()
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, SpeciesCell.FromTerrain(TerrainDefaults.Grass, 5f, SpeciesIds.Plant)
                .WithEntity(rabbit, health: 1, energy: 5, age: 4, foodEaten: 0, foodReserve: 0f));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Plant] = CreateRules(role: SpeciesRole.Plant, metabolism: 0),
                [rabbit] = CreateRules(movementSpeed: 0f, metabolism: 0),
            };
            var removedLayers = new HashSet<bool>();
            for (var seed = 0; seed < 16; seed++)
            {
                var metrics = new SpeciesSimulationMetrics();
                var next = SpeciesSimulation.Step(source, rules, seed, maxPopulation: 1, metrics: metrics);
                Assert.That(metrics.DeathEvents, Has.Count.EqualTo(1));
                var death = metrics.DeathEvents[0];
                var creatureDied = !next.GetCell(0, 0).IsCreature;
                removedLayers.Add(creatureDied);
                Assert.That(death.IsCreature, Is.EqualTo(creatureDied));
                Assert.That(death.Species, Is.EqualTo(creatureDied ? rabbit : SpeciesIds.Plant));
                Assert.That(death.EntityId, Is.EqualTo(creatureDied ? source.GetCell(0, 0).EntityId : 0L));
                Assert.That(death.Cause, Is.EqualTo(SpeciesDeathCause.PopulationLimit));
                Assert.That(metrics.GetActivity(death.Species).PopulationLimitRemovals, Is.EqualTo(1));
                Assert.That(metrics.GetActivity(creatureDied ? SpeciesIds.Plant : rabbit).Deaths, Is.Zero);
            }
            Assert.That(removedLayers, Is.EquivalentTo(new[] { true, false }));
        }

        [TestCase(SpeciesDeathCause.ResourceConsumed, true)]
        [TestCase(SpeciesDeathCause.Combat, false)]
        [TestCase(SpeciesDeathCause.Starvation, false)]
        public void SharedTileDeathTelemetryPreservesTheRemovedLayersIdentity(SpeciesDeathCause cause, bool resourceLayer)
        {
            var rabbit = new SpeciesId("rabbit");
            var cell = SpeciesCell.FromTerrain(TerrainDefaults.Grass, 5f, SpeciesIds.Plant)
                .WithEntity(rabbit, health: 1, energy: 5, age: 4, foodEaten: 0, foodReserve: 0f);
            var metrics = new SpeciesSimulationMetrics();

            typeof(SpeciesSimulationMetrics).GetMethod("RecordDeath", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, new object[] { cell, 2, 3, cause, 0, resourceLayer, default(SpeciesCell) });

            Assert.That(metrics.DeathEvents, Has.Count.EqualTo(1));
            var death = metrics.DeathEvents[0];
            Assert.That(death.Species, Is.EqualTo(resourceLayer ? SpeciesIds.Plant : rabbit));
            Assert.That(death.EntityId, Is.EqualTo(resourceLayer ? 0L : cell.EntityId));
            Assert.That(death.Age, Is.EqualTo(resourceLayer ? 0 : 4));
            Assert.That(death.IsCreature, Is.EqualTo(!resourceLayer));
            Assert.That(death.X, Is.EqualTo(2));
            Assert.That(death.Y, Is.EqualTo(3));
            Assert.That(death.Cause, Is.EqualTo(cause));
            Assert.That(metrics.GetActivity(death.Species).Deaths, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(resourceLayer ? rabbit : SpeciesIds.Plant).Deaths, Is.Zero);
        }

        [Test]
        public void StartingBetweenHungerAndMatingThresholdsDelaysFeedingDespiteAvailableFood()
        {
            var rabbit = new SpeciesId("rabbit");
            var cardinal = new GridPattern(new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left });
            var source = new Grid<SpeciesCell>(3, 3);
            for (var y = 0; y < source.Height; y++)
                for (var x = 0; x < source.Width; x++)
                    source.SetCell(x, y, SpeciesCell.FromTerrain(TerrainDefaults.Grass, 100f, SpeciesIds.Plant));
            source.SetCell(1, 1, source.GetCell(1, 1)
                .WithEntity(rabbit, health: 1, energy: 12, age: 0, foodEaten: 0, foodReserve: 0f));
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Plant] = CreateRules(role: SpeciesRole.Plant, metabolism: 0),
                [rabbit] = new SpeciesRules(1f, cardinal, EmptyPattern, 0, EmptyPattern, 0,
                    cardinal, SpeciesIds.Plant, EmptyPattern, 0, reproductionChance: 0f,
                    metabolism: 1, forageBelowEnergy: 6, maximumEnergy: 48,
                    foragesUntilFull: true, energyLossIntervalTicks: 8,
                    matingEnergyThresholdFraction: 0.5f),
            };
            var metrics = new SpeciesSimulationMetrics();
            for (var tick = 1; tick <= 56; tick++)
            {
                source = SpeciesSimulation.Step(source, rules, seed: tick, metrics: metrics);
                Assert.That(metrics.GetActivity(rabbit).FoodActionSuccesses, Is.Zero, $"tick {tick}");
            }

            SpeciesSimulation.Step(source, rules, seed: 57, metrics: metrics);

            Assert.That(rules[rabbit].HasMatingEnergy(12), Is.False);
            Assert.That(rules[rabbit].HasMatingEnergy(24), Is.True);
            Assert.That(metrics.GetActivity(rabbit).FoodActionSuccesses, Is.GreaterThan(0));
        }

        [TestCase(2, SimulationActionKind.AteWhileStarving)]
        [TestCase(4, SimulationActionKind.Ate)]
        public void PlantFeedingCueUsesEnergyFromBeforeTheBite(int energy, SimulationActionKind expectedCue)
        {
            var rabbit = new SpeciesId("rabbit");
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: energy));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Plant, foodReserve: 6));
            var adjacent = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Plant] = new SpeciesRules(movementSpeed: 0, movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern, attackAmount: 0, blockPattern: EmptyPattern, blockAmount: 0,
                    dietPattern: EmptyPattern, dietTarget: null, reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0, energyValue: 1, metabolism: 0, role: SpeciesRole.Plant),
                [rabbit] = new SpeciesRules(movementSpeed: 0, movementPattern: EmptyPattern,
                    attackPattern: adjacent, attackAmount: 1, blockPattern: EmptyPattern, blockAmount: 0,
                    dietPattern: adjacent, dietTarget: SpeciesArchetype.Plant,
                    reproductionPattern: EmptyPattern, reproductionNeighborCount: 0,
                    metabolism: 0, maximumEnergy: 10, forageBelowEnergy: 5, starvingEnergyThreshold: 2),
            };
            var metrics = new SpeciesSimulationMetrics();

            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(0, 0).Energy, Is.GreaterThan(2));
            Assert.That(metrics.ActionCues.Single().Kind, Is.EqualTo(expectedCue));
        }

        [Test]
        public void PlantFoodReserveFeedsMultipleHerbivoresBeforeBeingConsumed()
        {
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(1, 0, new SpeciesCell(SpeciesArchetype.Herbivore, energy: 1));
            source.SetCell(2, 0, new SpeciesCell(
                SpeciesArchetype.Plant,
                foodReserve: 3.25f));
            source.SetCell(3, 0, new SpeciesCell(SpeciesArchetype.Herbivore, energy: 1));
            var cardinal = new GridPattern(new[] { Vector2Int.right, Vector2Int.left });
            var plantRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: cardinal,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: cardinal,
                dietTarget: null,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0);
            var herbivoreRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: cardinal,
                attackPattern: cardinal,
                attackAmount: 1,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: cardinal,
                dietTarget: SpeciesArchetype.Plant,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                startingEnergy: 2,
                forageBelowEnergy: 2,
                metabolism: 0,
                awareness: new SpeciesAwarenessRules(visionRange: 1));
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Plant] = plantRules,
                [SpeciesArchetype.Herbivore] = herbivoreRules,
            };

            var firstMetrics = new SpeciesSimulationMetrics();
            var first = SpeciesSimulation.Step(source, rules, seed: 42, metrics: firstMetrics);
            Assert.That(first.GetCell(2, 0).FoodReserve, Is.EqualTo(1.25f).Within(0.001f));
            Assert.That(first.GetCell(1, 0).FoodReserve, Is.EqualTo(1f));
            Assert.That(first.GetCell(3, 0).FoodReserve, Is.EqualTo(1f));
            Assert.That(firstMetrics.GetActivity(SpeciesIds.Herbivore).FoodConsumed, Is.EqualTo(2f));
            Assert.That(firstMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionAttempts, Is.EqualTo(2));
            Assert.That(firstMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionSuccesses, Is.EqualTo(2));
            Assert.That(firstMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionFailures, Is.EqualTo(0));

            var secondMetrics = new SpeciesSimulationMetrics();
            var second = SpeciesSimulation.Step(first, rules, seed: 43, metrics: secondMetrics);
            Assert.That(second.GetCell(2, 0).IsOccupied, Is.False);
            Assert.That(
                second.GetCell(1, 0).FoodReserve + second.GetCell(3, 0).FoodReserve,
                Is.EqualTo(3.25f).Within(0.001f));
            Assert.That(secondMetrics.GetActivity(SpeciesIds.Herbivore).FoodConsumed, Is.EqualTo(1.25f));
            Assert.That(secondMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionAttempts, Is.EqualTo(2));
            Assert.That(secondMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionSuccesses, Is.EqualTo(2));
            Assert.That(secondMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionFailures, Is.EqualTo(0));
            Assert.That(
                secondMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionAttempts,
                Is.EqualTo(
                    secondMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionSuccesses
                    + secondMetrics.GetActivity(SpeciesIds.Herbivore).FoodActionFailures));
            Assert.That(secondMetrics.GetActivity(SpeciesIds.Plant).Deaths, Is.EqualTo(1));
        }

        [Test]
        public void EfficientDigestionAddsEnergyWithoutConsumingMorePlantFood()
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Plant, foodReserve: 5f));
            var plantRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                energyValue: 1,
                metabolism: 0,
                role: SpeciesRole.Plant);
            var herbivoreRules = new SpeciesRules(
                movementSpeed: 1f,
                movementPattern: right,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: right,
                dietTarget: SpeciesIds.Plant,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                forageBelowEnergy: 2,
                metabolism: 0,
                digestionEnergyBonus: 1);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Plant] = plantRules,
                [SpeciesIds.Herbivore] = herbivoreRules,
            };

            var next = SpeciesSimulation.Step(source, rules, seed: 42);

            Assert.That(next.GetCell(0, 0).Energy, Is.EqualTo(3));
            Assert.That(next.GetCell(1, 0).FoodReserve, Is.EqualTo(4f));
        }

        [Test]
        public void EfficientDigestionAccumulatesFractionalEnergyDeterministically()
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Plant, foodReserve: 20f));
            var plantRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                energyValue: 1,
                metabolism: 0,
                role: SpeciesRole.Plant);
            var herbivoreRules = new SpeciesRules(
                movementSpeed: 1f,
                movementPattern: right,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: right,
                dietTarget: SpeciesIds.Plant,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                // Keep the animal hungry for all 20 bites so this isolates
                // fractional remainder accumulation rather than threshold
                // crossing and subsequent movement onto the food cell.
                forageBelowEnergy: 100,
                metabolism: 0,
                digestionEnergyBonus: SpeciesUpgradeCatalog.EfficientDigestionBonusPerLevel);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Plant] = plantRules,
                [SpeciesIds.Herbivore] = herbivoreRules,
            };

            var next = source;
            for (var step = 0; step < 20; step++)
            {
                next = SpeciesSimulation.Step(next, rules, seed: 42);
            }

            Assert.That(next.GetCell(0, 0).Energy, Is.EqualTo(23));
            Assert.That(next.GetCell(0, 0).EnergyRemainder, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(next.GetCell(1, 0).FoodReserve, Is.EqualTo(0f));
        }

        [Test]
        public void FedHerbivoresCanDropSeedsIntoEmptyTiles()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(
                SpeciesArchetype.Herbivore,
                foodReserve: 1f));
            var right = new GridPattern(new[] { Vector2Int.right });
            var plantRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: right,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: right,
                dietTarget: null,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                startingFoodReserve: 3.25f);
            var herbivoreRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: right,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: right,
                    dietTarget: SpeciesArchetype.Plant,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    seedDropChance: 1f,
                    metabolism: 0);
            var rules = new Dictionary<SpeciesArchetype, SpeciesRules>
            {
                [SpeciesArchetype.Plant] = plantRules,
                [SpeciesArchetype.Herbivore] = herbivoreRules,
            };

            var metrics = new SpeciesSimulationMetrics();
            var next = SpeciesSimulation.Step(source, rules, seed: 42, metrics: metrics);

            Assert.That(next.GetCell(1, 0).IsGrass, Is.True);
            Assert.That(next.GetCell(1, 0).TerrainEnergy, Is.EqualTo(3.25f).Within(0.001f));
            Assert.That(next.GetCell(0, 0).FoodReserve, Is.EqualTo(0f));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).SeedDropAttempts, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).SeedDropSuccesses, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).SeedDropFoodCreated, Is.EqualTo(3.25f));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).SeedDropReserveSpent, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(SpeciesIds.Plant).Births, Is.EqualTo(1));
            Assert.That(metrics.GetActivity(SpeciesIds.Plant).SeedDropSuccesses, Is.Zero);
        }

        [Test]
        public void FertileDroppingsNeedsActiveGenomeAndKeepsRabbitIdentityOnTheTile()
        {
            var rabbit = new SpeciesId("rabbit");
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, right, EmptyPattern, 0, EmptyPattern, 0,
                    right, SpeciesIds.Plant, EmptyPattern, 0,
                    seedDropChance: 0f, metabolism: 0),
                [SpeciesIds.Plant] = CreateRules(
                    role: SpeciesRole.Plant, startingFoodReserve: 3.25f),
            };
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(rabbit, foodReserve: 1f));
            var ownerId = source.GetCell(0, 0).EntityId;
            var resolve = typeof(SpeciesSimulation).GetMethod(
                "ResolveSeedDrops", BindingFlags.Static | BindingFlags.NonPublic);
            var control = source.Copy();
            resolve.Invoke(null, new object[] {
                control, rules, TerrainDefaults.Create(), new ZeroRollRandom(), null, null });
            Assert.That(control.GetCell(1, 0).IsPlantResource, Is.False);
            Assert.That(control.GetCell(0, 0).ScentMarker.IsActive, Is.False);

            var active = new GenomeSimulationSnapshot(new[] {
                new SpeciesGenomeSnapshot(rabbit, new[] { SpeciesSimulation.FertileDroppingsNodeId }) });
            resolve.Invoke(null, new object[] {
                source, rules, TerrainDefaults.Create(), new ZeroRollRandom(), null, active });
            var mark = source.GetCell(0, 0).ScentMarker;
            Assert.That(source.GetCell(1, 0).IsPlantResource, Is.True);
            Assert.That(source.GetCell(0, 0).FoodReserve, Is.Zero);
            Assert.That(mark.OwnerSpeciesId, Is.EqualTo(rabbit));
            Assert.That(mark.OwnerEntityId, Is.EqualTo(ownerId));
            Assert.That(mark.TicksRemaining, Is.EqualTo(SpeciesPerception.DroppingScentDurationTicks));
            Assert.That(source.GetCell(0, 0).WithoutEntity().ScentMarker.OwnerEntityId,
                Is.EqualTo(ownerId));
        }

        [Test]
        public void RunnerAppliesFertileDroppingsFromFrozenGenomeSnapshot()
        {
            var rabbit = new SpeciesId("rabbit");
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(0f, right, EmptyPattern, 0, EmptyPattern, 0,
                    right, SpeciesIds.Plant, EmptyPattern, 0,
                    seedDropChance: 1f, metabolism: 0),
                [SpeciesIds.Plant] = CreateRules(
                    role: SpeciesRole.Plant, startingFoodReserve: 3.25f),
            };
            var grid = new Grid<SpeciesCell>(2, 1);
            grid.SetCell(0, 0, new SpeciesCell(rabbit, foodReserve: 1f));
            var genome = new GenomeSimulationSnapshot(new[] {
                new SpeciesGenomeSnapshot(rabbit, new[] { SpeciesSimulation.FertileDroppingsNodeId }) });
            var run = new SimulationRunState(grid, rabbit, seed: 42,
                durationSeconds: 0.1f, targetTicks: 1, activeGenomeSnapshot: genome);
            var runner = new SpeciesSimulationRunner(run, rules, stepSeconds: 0.1f);

            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.Cells.GetCell(0, 0).ScentMarker.OwnerEntityId,
                Is.EqualTo(grid.GetCell(0, 0).EntityId));
        }

        [Test]
        public void DroppingScentExpiresAfterFortyTicksAndHasExtendedDetectionRange()
        {
            var rabbit = new SpeciesId("rabbit");
            var mark = new SpeciesScentMarker(
                rabbit, 77, SpeciesPerception.DroppingScentDurationTicks, isDropping: true);
            var grid = new Grid<SpeciesCell>(40, 1);
            grid.SetCell(24, 0, SpeciesCell.Empty.WithScentMarker(mark));
            Assert.That(SpeciesPerception.TryFindDroppingScent(
                grid, 0, 0, rabbit, out _, out _), Is.True);
            grid.SetCell(24, 0, SpeciesCell.Empty);
            grid.SetCell(25, 0, SpeciesCell.Empty.WithScentMarker(mark));
            Assert.That(SpeciesPerception.TryFindDroppingScent(
                grid, 0, 0, rabbit, out _, out _), Is.False);

            grid.SetCell(0, 0, SpeciesCell.Empty.WithScentMarker(mark));
            grid.SetCell(25, 0, SpeciesCell.Empty);
            for (var tick = 1; tick < SpeciesPerception.DroppingScentDurationTicks; tick++)
            {
                grid = SpeciesSimulation.Step(grid, new Dictionary<SpeciesId, SpeciesRules>(), tick);
            }

            Assert.That(grid.GetCell(0, 0).ScentMarker.TicksRemaining, Is.EqualTo(1));
            grid = SpeciesSimulation.Step(grid, new Dictionary<SpeciesId, SpeciesRules>(), 41);
            Assert.That(grid.GetCell(0, 0).ScentMarker.IsActive, Is.False);

            var fox = new SpeciesId("fox");
            var moving = new Grid<SpeciesCell>(2, 1);
            moving.SetCell(0, 0, new SpeciesCell(fox, energy: 1)
                .WithScentMarker(new SpeciesScentMarker(rabbit, 77, 1, true)));
            var right = new GridPattern(new[] { Vector2Int.right });
            var mobileRules = new Dictionary<SpeciesId, SpeciesRules> {
                [fox] = new SpeciesRules(2.7f, right, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, (SpeciesId?)null, EmptyPattern, 0,
                    metabolism: 0, role: SpeciesRole.Carnivore) };
            moving = SpeciesSimulation.Step(moving, mobileRules, 42);
            Assert.That(moving.GetCell(1, 0).IsCreature, Is.True);
            Assert.That(moving.GetCell(0, 0).ScentMarker.IsActive, Is.False,
                "Moving off the tile must not restore an already expired marker.");

            var rabbitMoving = new Grid<SpeciesCell>(2, 1);
            rabbitMoving.SetCell(0, 0, new SpeciesCell(rabbit, energy: 1));
            var rabbitId = rabbitMoving.GetCell(0, 0).EntityId;
            var rabbitRules = new Dictionary<SpeciesId, SpeciesRules> {
                [rabbit] = new SpeciesRules(2.7f, right, EmptyPattern, 0, EmptyPattern, 0,
                    EmptyPattern, (SpeciesId?)null, EmptyPattern, 0, metabolism: 0) };
            rabbitMoving = SpeciesSimulation.Step(rabbitMoving, rabbitRules, 42);
            Assert.That(rabbitMoving.GetCell(0, 0).ScentMarker.OwnerEntityId, Is.EqualTo(rabbitId));
            Assert.That(rabbitMoving.GetCell(0, 0).ScentMarker.IsDropping, Is.False);
            Assert.That(rabbitMoving.GetCell(0, 0).ScentMarker.TicksRemaining,
                Is.EqualTo(SpeciesPerception.BaseScentDurationTicks));
            Assert.That(rabbitMoving.GetCell(1, 0).ScentMarker.OwnerEntityId, Is.EqualTo(rabbitId),
                "The occupied tile must carry scent so a stationary Rabbit remains trackable.");

            var rabbitStanding = new Grid<SpeciesCell>(1, 1);
            rabbitStanding.SetCell(0, 0, new SpeciesCell(rabbit, energy: 1));
            var standingId = rabbitStanding.GetCell(0, 0).EntityId;
            rabbitStanding = SpeciesSimulation.Step(rabbitStanding, rabbitRules, 43);
            Assert.That(rabbitStanding.GetCell(0, 0).ScentMarker.OwnerEntityId,
                Is.EqualTo(standingId));
        }

        [Test]
        public void HungryPredatorSniffsDroppingThenSamplesOnlyThatRabbitAtLongerRange()
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var right = new GridPattern(new[] { Vector2Int.right });
            var foxRules = new SpeciesRules(2.7f, right, right, 0, EmptyPattern, 0,
                right, rabbit, EmptyPattern, 0, metabolism: 0,
                awareness: new SpeciesAwarenessRules(visionRange: 1),
                role: SpeciesRole.Carnivore, forageBelowEnergy: 100);
            var rules = new Dictionary<SpeciesId, SpeciesRules> { [fox] = foxRules };
            var grid = new Grid<SpeciesCell>(40, 1);
            var rabbitCell = new SpeciesCell(rabbit, energy: 1);
            grid.SetCell(34, 0, rabbitCell);
            grid.SetCell(20, 0, SpeciesCell.Empty.WithScentMarker(new SpeciesScentMarker(
                rabbit, rabbitCell.EntityId, SpeciesPerception.DroppingScentDurationTicks, true)));
            grid.SetCell(0, 0, new SpeciesCell(fox, energy: 0));
            var scentMetrics = new SpeciesSimulationMetrics();
            var metricsStart = typeof(SpeciesSimulationMetrics)
                .GetMethod("CreateSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(scentMetrics, null);
            var first = SpeciesSimulation.Step(grid, rules, seed: 11, metrics: scentMetrics);
            var seeking = first.GetCell(1, 0);
            Assert.That(seeking.ScentMemory.TargetEntityId, Is.EqualTo(rabbitCell.EntityId));
            Assert.That(seeking.ScentMemory.X, Is.EqualTo(20));
            Assert.That(seeking.ScentMemory.SniffedDropping, Is.False);
            Assert.That(scentMetrics.GetActivity(fox).ScentDroppingDetections, Is.EqualTo(1));
            Assert.That(scentMetrics.GetActivity(fox).ScentPursuitDecisions, Is.EqualTo(1));
            var phaseActivity = (ISpeciesSimulationMetricsView)typeof(SpeciesSimulationMetrics)
                .GetMethod("CreateWindow", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(scentMetrics, new[] { metricsStart, (object)0, 1 });
            Assert.That(phaseActivity.GetActivity(fox).ScentDroppingDetections, Is.EqualTo(1));
            Assert.That(phaseActivity.GetActivity(fox).ScentPursuitDecisions, Is.EqualTo(1));

            var wellFed = grid.Copy();
            wellFed.SetCell(0, 0, new SpeciesCell(fox, energy: 150));
            var wellFedNext = wellFed.Copy();
            SpeciesBehaviorSystem.Update(wellFed, wellFedNext, rules, new System.Random(11));
            Assert.That(wellFedNext.GetCell(0, 0).ScentMemory.IsActive, Is.False);

            Assert.That(SpeciesPerception.TryFindSniffedTarget(
                grid, 0, 0, rabbit, rabbitCell.EntityId, out _), Is.False,
                "The live Rabbit cannot be located remotely without its movement scent.");

            var near = new Grid<SpeciesCell>(40, 1);
            near.SetCell(20, 0, grid.GetCell(20, 0));
            near.SetCell(34, 0, rabbitCell.WithScentMarker(new SpeciesScentMarker(
                rabbit, rabbitCell.EntityId, SpeciesPerception.BaseScentDurationTicks, false)));
            near.SetCell(19, 0, new SpeciesCell(fox, energy: 0)
                .WithEntity(fox, 1, 0, 10, 0, 0f)
                .WithScentMemory(new SpeciesScentMemory(rabbitCell.EntityId, 20, 0, 10, false)));
            var perceived = near.Copy();
            var sniffMetrics = new SpeciesSimulationMetrics();
            SpeciesBehaviorSystem.Update(near, perceived, rules, new System.Random(11), sniffMetrics);
            var sniffed = perceived.GetCell(19, 0).ScentMemory;
            Assert.That(sniffed.SniffedDropping, Is.True);
            Assert.That(sniffed.X, Is.EqualTo(34));
            Assert.That(sniffMetrics.GetActivity(fox).ScentDroppingSniffs, Is.EqualTo(1));
            Assert.That(sniffMetrics.GetActivity(fox).ScentTrackSamples, Is.EqualTo(1));

            var distant = new Grid<SpeciesCell>(40, 1);
            distant.SetCell(1, 0, new SpeciesCell(rabbit, energy: 1));
            distant.SetCell(36, 0, rabbitCell.WithScentMarker(new SpeciesScentMarker(
                rabbit, rabbitCell.EntityId, SpeciesPerception.BaseScentDurationTicks, false)));
            Assert.That(SpeciesPerception.TryFindSniffedTarget(
                distant, 0, 0, rabbit, rabbitCell.EntityId, out var identified), Is.True);
            Assert.That(identified.Location.x, Is.EqualTo(36),
                "The closer Rabbit must not replace the identified scent owner.");
            distant.SetCell(36, 0, SpeciesCell.Empty);
            distant.SetCell(37, 0, rabbitCell.WithScentMarker(new SpeciesScentMarker(
                rabbit, rabbitCell.EntityId, SpeciesPerception.BaseScentDurationTicks, false)));
            Assert.That(SpeciesPerception.TryFindSniffedTarget(
                distant, 0, 0, rabbit, rabbitCell.EntityId, out _), Is.False);

            var movedRabbit = near.Copy();
            movedRabbit.SetCell(34, 0, SpeciesCell.Empty);
            movedRabbit.SetCell(35, 0, rabbitCell.WithScentMarker(new SpeciesScentMarker(
                rabbit, rabbitCell.EntityId, SpeciesPerception.BaseScentDurationTicks, false)));
            movedRabbit.SetCell(19, 0, near.GetCell(19, 0)
                .WithEntity(fox, 1, 0, 11, 0, 0f)
                .WithScentMemory(sniffed));
            perceived = movedRabbit.Copy();
            SpeciesBehaviorSystem.Update(movedRabbit, perceived, rules, new System.Random(11));
            Assert.That(perceived.GetCell(19, 0).ScentMemory.X, Is.EqualTo(34),
                "Scent position should stay stale between ten-tick samples.");
            movedRabbit.SetCell(19, 0, movedRabbit.GetCell(19, 0)
                .WithEntity(fox, 1, 0, 20, 0, 0f));
            perceived = movedRabbit.Copy();
            SpeciesBehaviorSystem.Update(movedRabbit, perceived, rules, new System.Random(11));
            Assert.That(perceived.GetCell(19, 0).ScentMemory.X, Is.EqualTo(35));
        }

        [Test]
        public void HungryPredatorSamplesOrdinaryScentAtShorterRangeButPrefersDroppings()
        {
            var rabbit = new SpeciesId("rabbit");
            var fox = new SpeciesId("fox");
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules> {
                [fox] = new SpeciesRules(1f, right, right, 0, EmptyPattern, 0,
                    right, rabbit, EmptyPattern, 0, metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    role: SpeciesRole.Carnivore, forageBelowEnergy: 100) };
            var grid = new Grid<SpeciesCell>(30, 1);
            grid.SetCell(0, 0, new SpeciesCell(fox, energy: 0));
            grid.SetCell(16, 0, SpeciesCell.Empty.WithScentMarker(new SpeciesScentMarker(
                rabbit, 101, SpeciesPerception.BaseScentDurationTicks, false)));
            var next = grid.Copy();
            var scentMetrics = new SpeciesSimulationMetrics();
            SpeciesBehaviorSystem.Update(grid, next, rules, new System.Random(11), scentMetrics);
            Assert.That(next.GetCell(0, 0).ScentMemory.IsActive, Is.False,
                "Ordinary Fox movement-scent pursuit is disabled by default.");
            Assert.That(scentMetrics.GetActivity(fox).ScentOrdinaryDetections, Is.Zero);

            next = grid.Copy();
            SpeciesBehaviorSystem.Update(
                grid,
                next,
                rules,
                new System.Random(11),
                scentMetrics,
                experimentalOptions: new SpeciesExperimentalOptions(
                    foxOrdinaryMovementScentEnabled: true));
            Assert.That(next.GetCell(0, 0).ScentMemory.TargetEntityId, Is.EqualTo(101));
            Assert.That(next.GetCell(0, 0).ScentMemory.X, Is.EqualTo(16));
            Assert.That(scentMetrics.GetActivity(fox).ScentOrdinaryDetections, Is.EqualTo(1));

            grid.SetCell(16, 0, SpeciesCell.Empty);
            grid.SetCell(17, 0, SpeciesCell.Empty.WithScentMarker(new SpeciesScentMarker(
                rabbit, 101, SpeciesPerception.BaseScentDurationTicks, false)));
            next = grid.Copy();
            SpeciesBehaviorSystem.Update(grid, next, rules, new System.Random(11));
            Assert.That(next.GetCell(0, 0).ScentMemory.IsActive, Is.False);

            grid.SetCell(16, 0, SpeciesCell.Empty.WithScentMarker(new SpeciesScentMarker(
                rabbit, 101, SpeciesPerception.BaseScentDurationTicks, false)));
            grid.SetCell(24, 0, SpeciesCell.Empty.WithScentMarker(new SpeciesScentMarker(
                rabbit, 202, SpeciesPerception.DroppingScentDurationTicks, true)));
            next = grid.Copy();
            SpeciesBehaviorSystem.Update(grid, next, rules, new System.Random(11), scentMetrics);
            Assert.That(next.GetCell(0, 0).ScentMemory.TargetEntityId, Is.EqualTo(202));
            Assert.That(next.GetCell(0, 0).ScentMemory.X, Is.EqualTo(24));
            Assert.That(scentMetrics.GetActivity(fox).ScentDroppingDetections, Is.EqualTo(1));

            grid.SetCell(0, 0, grid.GetCell(0, 0).WithEntity(fox, 1, 0, 1, 0, 0f));
            next = grid.Copy();
            SpeciesBehaviorSystem.Update(grid, next, rules, new System.Random(11));
            Assert.That(next.GetCell(0, 0).ScentMemory.IsActive, Is.False,
                "Scent must not refresh between ten-tick samples.");
        }

        sealed class ZeroRollRandom : System.Random
        {
            public override double NextDouble() => 0d;
            public override int Next(int maxValue) => 0;
        }

        [TestCase("success", 1, 1)]
        [TestCase("chance-failed", 1, 0)]
        [TestCase("no-reserve", 0, 0)]
        [TestCase("disabled", 0, 0)]
        [TestCase("no-pattern", 0, 0)]
        [TestCase("out-of-bounds", 0, 0)]
        [TestCase("blocked", 0, 0)]
        [TestCase("occupied", 0, 0)]
        [TestCase("existing-plant", 0, 0)]
        [TestCase("no-plant-food", 0, 0)]
        [TestCase("depleted-plant", 1, 1)]
        public void SeedDispersalChecksEligibilityBeforeRollingAndSpendsOnlyOnSuccess(string situation, int attempts, int successes)
        {
            var grid = new Grid<SpeciesCell>(2, 1);
            var reserve = situation == "no-reserve" ? 0.75f : 2.5f;
            grid.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, foodReserve: reserve)
                .WithEntity(SpeciesIds.Herbivore, 1, 10, 0, 0, reserve, energyRemainder: 0.3f, crowdingEnergyRemainder: 0.4m));
            var original = grid.GetCell(0, 0);
            if (situation == "blocked") grid.SetCell(1, 0, SpeciesCell.FromTerrain(
                new TerrainDefinition(new TerrainId("rock"), false, 1f, false, Color.gray), 0f));
            if (situation == "occupied") grid.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore));
            if (situation == "existing-plant" || situation == "depleted-plant")
                grid.SetCell(1, 0, SpeciesCell.Grass(situation == "existing-plant" ? 3f : 0f));
            var pattern = situation == "no-pattern" ? EmptyPattern : new GridPattern(new[] {
                situation == "out-of-bounds" ? Vector2Int.left : Vector2Int.right });
            var chance = situation == "disabled" ? 0f : situation == "chance-failed" ? 0.01f : 1f;
            var rabbit = new SpeciesRules(0f, pattern, EmptyPattern, 0, EmptyPattern, 0, EmptyPattern,
                (SpeciesId?)null, EmptyPattern, 0, seedDropChance: chance, metabolism: 0);
            var rules = new Dictionary<SpeciesId, SpeciesRules> {
                [SpeciesIds.Herbivore] = rabbit,
                [SpeciesIds.Plant] = CreateRules(role: SpeciesRole.Plant,
                    startingFoodReserve: situation == "no-plant-food" ? 0f : 3.25f) };
            var metrics = new SpeciesSimulationMetrics();
            var baseline = typeof(SpeciesSimulationMetrics).GetMethod("CreateSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, null);
            var random = new SeedRollRandom();
            var resolve = typeof(SpeciesSimulation).GetMethod("ResolveSeedDrops", BindingFlags.Static | BindingFlags.NonPublic);
            resolve.Invoke(null, new object[] { grid, rules, TerrainDefaults.Create(), random, metrics, null });
            var activity = metrics.GetActivity(SpeciesIds.Herbivore);
            Assert.That(random.ChanceRolls, Is.EqualTo(attempts));
            Assert.That(random.LocationRolls, Is.EqualTo(successes));
            Assert.That(activity.SeedDropAttempts, Is.EqualTo(attempts));
            Assert.That(activity.SeedDropSuccesses, Is.EqualTo(successes));
            Assert.That(activity.SeedDropFoodCreated, Is.EqualTo(successes * 3.25f));
            Assert.That(activity.SeedDropReserveSpent, Is.EqualTo(successes));
            Assert.That(grid.GetCell(0, 0).FoodReserve, Is.EqualTo(reserve - successes));
            Assert.That(grid.GetCell(0, 0).EntityId, Is.EqualTo(original.EntityId));
            Assert.That(grid.GetCell(0, 0).EnergyRemainder, Is.EqualTo(0.3f));
            Assert.That(grid.GetCell(0, 0).CrowdingEnergyRemainder, Is.EqualTo(0.4m));
            if (successes == 1) Assert.That(grid.GetCell(1, 0).TerrainEnergy, Is.EqualTo(3.25f));
            if (situation == "blocked") Assert.That(grid.GetCell(1, 0).IsPassable, Is.False);
            var window = (ISpeciesSimulationMetricsView)typeof(SpeciesSimulationMetrics)
                .GetMethod("CreateWindow", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, new[] { baseline, (object)0, 1 });
            Assert.That(window.GetActivity(SpeciesIds.Herbivore).SeedDropSuccesses, Is.EqualTo(successes));
            var afterFirst = typeof(SpeciesSimulationMetrics).GetMethod("CreateSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, null);
            if (successes == 1) grid.SetCell(1, 0, SpeciesCell.Empty);
            resolve.Invoke(null, new object[] { grid, rules, TerrainDefaults.Create(), random, metrics, null });
            window = (ISpeciesSimulationMetricsView)typeof(SpeciesSimulationMetrics)
                .GetMethod("CreateWindow", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, new[] { afterFirst, (object)1, 2 });
            Assert.That(window.GetActivity(SpeciesIds.Herbivore).SeedDropAttempts, Is.EqualTo(attempts));
            Assert.That(window.GetActivity(SpeciesIds.Herbivore).SeedDropSuccesses, Is.EqualTo(successes));
            Assert.That(window.GetActivity(SpeciesIds.Herbivore).SeedDropFoodCreated, Is.EqualTo(successes * 3.25f));
            Assert.That(window.GetActivity(SpeciesIds.Herbivore).SeedDropReserveSpent, Is.EqualTo(successes));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).SeedDropSuccesses, Is.EqualTo(successes * 2));
        }

        sealed class SeedRollRandom : System.Random
        {
            public int ChanceRolls;
            public int LocationRolls;
            public override double NextDouble() { ChanceRolls++; return 0.5; }
            public override int Next(int maxValue) { LocationRolls++; return 0; }
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void PlantingRulesRejectNonFiniteChanceAndFood(float value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0,
                EmptyPattern, 0, EmptyPattern, (SpeciesId?)null, EmptyPattern, 0, seedDropChance: value));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateRules(startingFoodReserve: value));
        }

        [Test]
        public void RunnerAdvancesTheRunAndProducesAResult()
        {
            var grid = new Grid<SpeciesCell>(2, 1);
            grid.SetCell(0, 0, new SpeciesCell(SpeciesArchetype.Herbivore));
            var run = new SimulationRunState(grid, SpeciesArchetype.Herbivore, seed: 10, durationSeconds: 1f);
            var runner = new SpeciesSimulationRunner(run, SpeciesRuleDefaults.Create(), stepSeconds: 0.5f);

            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(runner.AdvanceOneTick(), Is.False);

            var result = SimulationRunResults.Create(run);
            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.Complete));
            Assert.That(result.Ticks, Is.EqualTo(2));
            Assert.That(result.CurrencyEarned, Is.EqualTo(result.PlayerPopulation));
        }

        [Test]
        public void CellularSimDataEditsReturnNewDataWithoutMutatingOriginal()
        {
            var data = new CellularSimData(
                4,
                3,
                new Dictionary<SpeciesArchetype, float>
                {
                    [SpeciesArchetype.Plant] = 0.4f,
                    [SpeciesArchetype.Herbivore] = 0.2f,
                    [SpeciesArchetype.Carnivore] = 0.1f,
                },
                SpeciesRuleDefaults.Create(),
                runDurationSeconds: 10f,
                stepInterval: 0.1f);

            var updated = data
                .WithStartingProbability(SpeciesArchetype.Herbivore, 0.35f)
                .WithoutSpecies(SpeciesArchetype.Carnivore);

            Assert.That(data.StartingProbabilities[SpeciesArchetype.Herbivore], Is.EqualTo(0.2f));
            Assert.That(data.SpeciesRules.ContainsKey(SpeciesArchetype.Carnivore), Is.True);
            Assert.That(updated.StartingProbabilities[SpeciesArchetype.Herbivore], Is.EqualTo(0.35f));
            Assert.That(updated.SpeciesRules.ContainsKey(SpeciesArchetype.Carnivore), Is.False);
        }

        [Test]
        public void CellularSimDataCanResizeAnAuthoredGridWithoutChangingRules()
        {
            var data = new CellularSimData(
                4,
                3,
                new Dictionary<SpeciesId, float>
                {
                    [SpeciesIds.Herbivore] = 0.5f,
                },
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Herbivore] = CreateRules(),
                },
                runDurationSeconds: 10f,
                stepInterval: 0.1f);

            var resized = data.WithGridSize(9, 7);

            Assert.That(resized.Width, Is.EqualTo(9));
            Assert.That(resized.Height, Is.EqualTo(7));
            Assert.That(resized.SpeciesRules[SpeciesIds.Herbivore], Is.SameAs(data.SpeciesRules[SpeciesIds.Herbivore]));
            Assert.That(resized.StartingProbabilities[SpeciesIds.Herbivore], Is.EqualTo(0.5f));
        }

        [Test]
        public void CellularSimDataSupportsCustomSpeciesIds()
        {
            var scavenger = new SpeciesId("scavenger");
            var data = new CellularSimData(
                3,
                2,
                new Dictionary<SpeciesId, float>
                {
                    [scavenger] = 1f,
                },
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [scavenger] = CreateRules(),
                },
                runDurationSeconds: 10f,
                stepInterval: 0.1f);

            var updated = data.WithSpeciesRules(scavenger, CreateRules());
            var grid = SpeciesInitialGridFactory.Create(updated, runSeed: 123);
            var occupied = 0;
            for (var y = 0; y < grid.Height; y++)
            {
                for (var x = 0; x < grid.Width; x++)
                {
                    var cell = grid.GetCell(x, y);
                    if (!cell.IsOccupied)
                    {
                        continue;
                    }

                    occupied++;
                    Assert.That(cell.SpeciesId, Is.EqualTo(scavenger));
                }
            }

            Assert.That(occupied, Is.GreaterThan(0));
            Assert.That(updated.SpeciesRules.ContainsKey(scavenger), Is.True);
            Assert.That(updated.WithoutSpecies(scavenger).SpeciesRules.ContainsKey(scavenger), Is.False);
        }

        [Test]
        public void CellularSimDataFingerprintIsStableAcrossDictionaryOrderAndChangesWithRules()
        {
            var first = new CellularSimData(
                4,
                3,
                new Dictionary<SpeciesId, float>
                {
                    [SpeciesIds.Plant] = 0.4f,
                    [SpeciesIds.Herbivore] = 0.2f,
                },
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Plant] = CreateRules(),
                    [SpeciesIds.Herbivore] = CreateRules(),
                },
                runDurationSeconds: 10f,
                stepInterval: 0.1f,
                maxPopulation: 20,
                minPopulation: 2);
            var reordered = new CellularSimData(
                4,
                3,
                new Dictionary<SpeciesId, float>
                {
                    [SpeciesIds.Herbivore] = 0.2f,
                    [SpeciesIds.Plant] = 0.4f,
                },
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Herbivore] = CreateRules(),
                    [SpeciesIds.Plant] = CreateRules(),
                },
                runDurationSeconds: 10f,
                stepInterval: 0.1f,
                maxPopulation: 20,
                minPopulation: 2);

            Assert.That(first.Fingerprint, Is.EqualTo(reordered.Fingerprint));
            Assert.That(first.Fingerprint, Has.Length.EqualTo(64));
            Assert.That(first.WithSpeciesRules(SpeciesIds.Herbivore,
                SpeciesUpgradeCatalog.Create("crowding-tolerance").Apply(first.SpeciesRules[SpeciesIds.Herbivore])).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithStartingProbability(SpeciesIds.Plant, 0.5f).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(new SpeciesAwarenessRules(visionRange: 1, intelligence: 1))).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(movementSpeed: 1.5f)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(forageBelowEnergy: 1)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(attackModifier: 1)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(damageAmount: 1)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(maximumEnergy: 10)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(litterMaximum: 2)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(forageThresholdFraction: 0.75f)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(matingEnergyThresholdFraction: 0.25f)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(matingEnergyCostFraction: 0.15f)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
            Assert.That(first.WithSpeciesRules(
                    SpeciesIds.Herbivore,
                    CreateRules(
                        maximumEnergy: 10,
                        matingEnergyCostFraction: 0.15f,
                        distributeMatingEnergyToOffspring: true)).Fingerprint,
                Is.Not.EqualTo(first.Fingerprint));
        }

        [Test]
        public void RunProvenanceFingerprintIncludesExecutionOptionsAndOrderedLoadout()
        {
            const string scenarioFingerprint = "scenario-fingerprint";
            var baseline = CellularSimDataFingerprint.CreateRun(
                scenarioFingerprint,
                SpeciesCombatResolutionMode.LegacyFixedDamage,
                SpeciesAttackOpportunityMode.Natural,
                SpeciesExperimentalOptions.None,
                new[] { "first", "second" });

            Assert.That(CellularSimDataFingerprint.CreateRun(
                scenarioFingerprint,
                SpeciesCombatResolutionMode.LegacyFixedDamage,
                SpeciesAttackOpportunityMode.Natural,
                SpeciesExperimentalOptions.None,
                new[] { "first", "second" }), Is.EqualTo(baseline));
            Assert.That(CellularSimDataFingerprint.CreateRun(
                scenarioFingerprint,
                SpeciesCombatResolutionMode.OpposedRoll,
                SpeciesAttackOpportunityMode.Natural,
                SpeciesExperimentalOptions.None,
                new[] { "first", "second" }), Is.Not.EqualTo(baseline));
            Assert.That(CellularSimDataFingerprint.CreateRun(
                scenarioFingerprint,
                SpeciesCombatResolutionMode.LegacyFixedDamage,
                SpeciesAttackOpportunityMode.FixedRateDiagnostic,
                new SpeciesExperimentalOptions(SpeciesExperimentalOptions.BevExperimentalFeaturesId),
                new[] { "first", "second" }), Is.Not.EqualTo(baseline));
            Assert.That(CellularSimDataFingerprint.CreateRun(
                scenarioFingerprint,
                SpeciesCombatResolutionMode.LegacyFixedDamage,
                SpeciesAttackOpportunityMode.Natural,
                SpeciesExperimentalOptions.None,
                new[] { "second", "first" }), Is.Not.EqualTo(baseline));
        }

        [Test]
        public void DataBackedRunnerAndResultsCarryRulesetFingerprint()
        {
            var data = new CellularSimData(
                2,
                1,
                new Dictionary<SpeciesId, float>(),
                new Dictionary<SpeciesId, SpeciesRules>(),
                runDurationSeconds: 1f,
                stepInterval: 0.5f);
            var run = new SimulationRunState(
                new Grid<SpeciesCell>(2, 1),
                SpeciesIds.Herbivore,
                seed: 10,
                durationSeconds: data.RunDurationSeconds);
            var runner = new SpeciesSimulationRunner(run, data);

            Assert.That(run.RulesetFingerprint, Is.EqualTo(data.Fingerprint));
            Assert.That(SimulationRunResults.Create(run).RulesetFingerprint,
                Is.EqualTo(data.Fingerprint));
        }

        [Test]
        public void RunnerAcceptsCellularSimDataSnapshot()
        {
            var data = new CellularSimData(
                2,
                1,
                new Dictionary<SpeciesArchetype, float>
                {
                    [SpeciesArchetype.Plant] = 0f,
                    [SpeciesArchetype.Herbivore] = 0f,
                    [SpeciesArchetype.Carnivore] = 0f,
                },
                SpeciesRuleDefaults.Create(),
                runDurationSeconds: 1f,
                stepInterval: 0.5f);
            var run = new SimulationRunState(
                new Grid<SpeciesCell>(data.Width, data.Height),
                SpeciesArchetype.Herbivore,
                seed: 10,
                durationSeconds: data.RunDurationSeconds);
            var runner = new SpeciesSimulationRunner(run, data);

            Assert.That(runner.StepSeconds, Is.EqualTo(0.5f));
            Assert.That(runner.AdvanceOneTick(), Is.True);
        }

        [Test]
        public void InitialGridFactoryIsDeterministicForTheSameSeedAndData()
        {
            var rules = SpeciesRuleDefaults.Create();
            var data = new CellularSimData(
                8,
                6,
                new Dictionary<SpeciesArchetype, float>
                {
                    [SpeciesArchetype.Plant] = 0.4f,
                    [SpeciesArchetype.Herbivore] = 0.2f,
                    [SpeciesArchetype.Carnivore] = 0.1f,
                },
                rules,
                runDurationSeconds: 10f,
                stepInterval: 0.1f);
            var reordered = new CellularSimData(
                8,
                6,
                new Dictionary<SpeciesId, float>
                {
                    [SpeciesIds.Carnivore] = 0.1f,
                    [SpeciesIds.Herbivore] = 0.2f,
                    [SpeciesIds.Plant] = 0.4f,
                },
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Carnivore] = rules[SpeciesIds.Carnivore],
                    [SpeciesIds.Herbivore] = rules[SpeciesIds.Herbivore],
                    [SpeciesIds.Plant] = rules[SpeciesIds.Plant],
                },
                runDurationSeconds: 10f,
                stepInterval: 0.1f);

            var first = SpeciesInitialGridFactory.Create(data, runSeed: 1234);
            var second = SpeciesInitialGridFactory.Create(reordered, runSeed: 1234);

            Assert.That(reordered.Fingerprint, Is.EqualTo(data.Fingerprint));

            for (var y = 0; y < data.Height; y++)
            {
                for (var x = 0; x < data.Width; x++)
                {
                    var firstCell = first.GetCell(x, y);
                    var secondCell = second.GetCell(x, y);
                    Assert.That(secondCell.IsCreature, Is.EqualTo(firstCell.IsCreature));
                    Assert.That(secondCell.SpeciesId, Is.EqualTo(firstCell.SpeciesId));
                    Assert.That(secondCell.TerrainId, Is.EqualTo(firstCell.TerrainId));
                    Assert.That(secondCell.TerrainEnergy, Is.EqualTo(firstCell.TerrainEnergy));
                    Assert.That(secondCell.Energy, Is.EqualTo(firstCell.Energy));
                }
            }
        }

        [Test]
        public void SpeciesRulesKeepTheirAuthoredRoleInTheRulesetFingerprint()
        {
            var plant = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                role: SpeciesRole.Plant);
            var creature = CreateRules();

            var plantData = new CellularSimData(
                2,
                2,
                new Dictionary<SpeciesId, float> { [new SpeciesId("fern")] = 0.5f },
                new Dictionary<SpeciesId, SpeciesRules> { [new SpeciesId("fern")] = plant },
                runDurationSeconds: 1f,
                stepInterval: 0.1f);
            var creatureData = new CellularSimData(
                2,
                2,
                new Dictionary<SpeciesId, float> { [new SpeciesId("fern")] = 0.5f },
                new Dictionary<SpeciesId, SpeciesRules> { [new SpeciesId("fern")] = creature },
                runDurationSeconds: 1f,
                stepInterval: 0.1f);

            Assert.That(plant.IsPlant, Is.True);
            Assert.That(creature.IsPlant, Is.False);
            Assert.That(plantData.Fingerprint, Is.Not.EqualTo(creatureData.Fingerprint));
        }

        static SpeciesRules CreateRules(
            SpeciesAwarenessRules awareness = null,
            float movementSpeed = 1f,
            SpeciesRole role = SpeciesRole.Herbivore,
            int forageBelowEnergy = 0,
            int metabolism = 1,
            float startingFoodReserve = 0f,
            int maximumEnergy = 0,
            int litterMinimum = 1,
            int litterMaximum = 1,
            int? attackModifier = null,
            int? damageAmount = null,
            float forageThresholdFraction = 0f,
            float matingEnergyThresholdFraction = 0f,
            float matingEnergyCostFraction = 0f,
            bool distributeMatingEnergyToOffspring = false,
            float wiltChance = 0f)
        {
            return new SpeciesRules(
                movementSpeed,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: EmptyPattern,
                reproductionNeighborCount: 0,
                metabolism: metabolism,
                startingFoodReserve: startingFoodReserve,
                awareness: awareness,
                role: role,
                forageBelowEnergy: forageBelowEnergy,
                maximumEnergy: maximumEnergy,
                litterMinimum: litterMinimum,
                litterMaximum: litterMaximum,
                attackModifier: attackModifier,
                damageAmount: damageAmount,
                forageThresholdFraction: forageThresholdFraction,
                matingEnergyThresholdFraction: matingEnergyThresholdFraction,
                matingEnergyCostFraction: matingEnergyCostFraction,
                distributeMatingEnergyToOffspring: distributeMatingEnergyToOffspring,
                wiltChance: wiltChance);
        }

        static SpeciesSimulationMetrics StepWithReproductionMetrics(
            Grid<SpeciesCell> source,
            SpeciesRules reproductionRules,
            int seed)
        {
            var metrics = new SpeciesSimulationMetrics();
            SpeciesSimulation.Step(
                source,
                new Dictionary<SpeciesId, SpeciesRules>
                {
                    [SpeciesIds.Carnivore] = reproductionRules,
                },
                seed,
                metrics: metrics);
            return metrics;
        }

        static SpeciesRules CreateReproductionRules(
            int reproductionNeighborCount = 0,
            float reproductionChance = 1f,
            int reproductionFoodRequired = 0,
            int maxReproductionGroupSize = 0,
            int litterMinimum = 1,
            int litterMaximum = 1)
        {
            return new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: null,
                reproductionPattern: new GridPattern(new[] { Vector2Int.left, Vector2Int.right }),
                reproductionNeighborCount: reproductionNeighborCount,
                reproductionChance: reproductionChance,
                reproductionFoodRequired: reproductionFoodRequired,
                maxReproductionGroupSize: maxReproductionGroupSize,
                metabolism: 0,
                litterMinimum: litterMinimum,
                litterMaximum: litterMaximum);
        }

        static void SetPrivateField(object target, string name, object value)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (field == null)
                {
                    continue;
                }

                field.SetValue(target, value);
                return;
            }

            Assert.Fail($"Field '{name}' was not found on {target.GetType().Name}.");
        }
    }
}

namespace SaltyGame.Tests
{
    [TestFixture]
    [Category("Simulation")]
    public sealed class SpeciesBehaviorTests
    {
        static readonly GridPattern EmptyPattern = new GridPattern(new Vector2Int[0]);

        [Test]
        public void FoxPrioritizesPreyBelowItsForageThresholdAndCanMateAtTwentyFivePercent()
        {
            var fox = new SpeciesId("fox");
            var rabbit = new SpeciesId("rabbit");
            var neighbors = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var foxRules = new SpeciesRules(
                movementSpeed: 0f,
                movementPattern: EmptyPattern,
                attackPattern: EmptyPattern,
                attackAmount: 0,
                blockPattern: EmptyPattern,
                blockAmount: 0,
                dietPattern: EmptyPattern,
                dietTarget: rabbit,
                reproductionPattern: neighbors,
                reproductionNeighborCount: 1,
                reproductionChance: 1f,
                reproductionFoodRequired: 48,
                maxReproductionGroupSize: 3,
                metabolism: 0,
                awareness: new SpeciesAwarenessRules(visionRange: 4, intelligence: 1),
                role: SpeciesRole.Carnivore,
                maximumEnergy: 240,
                forageThresholdFraction: 0.75f,
                matingEnergyThresholdFraction: 0.25f,
                matingEnergyCostFraction: 0.15f);
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = foxRules,
            };
            var hungry = new Grid<SpeciesCell>(5, 1);
            hungry.SetCell(1, 0, new SpeciesCell(fox, energy: 179)
                .WithBehaviorState(SpeciesBehaviorState.Mating, ticks: 1));
            hungry.SetCell(2, 0, new SpeciesCell(fox, energy: 179));
            hungry.SetCell(4, 0, new SpeciesCell(rabbit, energy: 10));
            var hungryNext = hungry.Copy();

            SpeciesBehaviorSystem.Update(hungry, hungryNext, rules, new System.Random(7));

            Assert.That(hungryNext.GetCell(1, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Hunting));
            Assert.That(hungryNext.GetCell(2, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Hunting));
            Assert.That(foxRules.ForageThresholdEnergy, Is.EqualTo(180));
            var hungryStep = SpeciesSimulation.Step(hungry, rules, seed: 7);
            Assert.That(hungryStep.GetCell(0, 0).IsCreature, Is.False);
            Assert.That(hungryStep.GetCell(3, 0).IsCreature, Is.False);
            Assert.That(foxRules.HasMatingEnergy(59), Is.False);
            Assert.That(foxRules.HasMatingEnergy(60), Is.True);

            var satiated = new Grid<SpeciesCell>(5, 1);
            satiated.SetCell(1, 0, new SpeciesCell(fox, energy: 180));
            satiated.SetCell(2, 0, new SpeciesCell(fox, energy: 180));
            satiated.SetCell(4, 0, new SpeciesCell(rabbit, energy: 10));
            var satiatedNext = satiated.Copy();

            SpeciesBehaviorSystem.Update(satiated, satiatedNext, rules, new System.Random(7));

            Assert.That(satiatedNext.GetCell(1, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
            Assert.That(satiatedNext.GetCell(2, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
        }

        [Test]
        public void FoxMatingChargesBothParentsFractionOfMaximumEnergyWithoutChangingOffspringEnergy()
        {
            var fox = new SpeciesId("fox");
            var neighbors = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: neighbors,
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 48,
                    maxReproductionGroupSize: 3,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    role: SpeciesRole.Carnivore,
                    maximumEnergy: 240,
                    forageThresholdFraction: 0.75f,
                    matingEnergyThresholdFraction: 0.25f,
                    matingEnergyCostFraction: 0.15f),
            };
            var source = new Grid<SpeciesCell>(4, 1);
            source.SetCell(1, 0, new SpeciesCell(fox, energy: 200));
            source.SetCell(2, 0, new SpeciesCell(fox, energy: 200));

            var next = SpeciesSimulation.Step(source, rules, seed: 7);

            Assert.That(rules[fox].MatingEnergyCost, Is.EqualTo(36));
            Assert.That(next.GetCell(1, 0).Energy, Is.EqualTo(164));
            Assert.That(next.GetCell(2, 0).Energy, Is.EqualTo(164));
            Assert.That(next.GetCell(0, 0).SpeciesId, Is.EqualTo(fox));
            Assert.That(next.GetCell(0, 0).Energy, Is.EqualTo(48));
        }

        [Test]
        public void FoxesAtMatingThresholdBeforeMetabolismCanMateAndBothPayTheCost()
        {
            var fox = new SpeciesId("fox");
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: new GridPattern(new[] { Vector2Int.left, Vector2Int.right }),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 48,
                    maxReproductionGroupSize: 3,
                    metabolism: 1,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    role: SpeciesRole.Carnivore,
                    maximumEnergy: 240,
                    forageThresholdFraction: 0.75f,
                    matingEnergyThresholdFraction: 0.25f,
                    matingEnergyCostFraction: 0.15f),
            };
            var source = new Grid<SpeciesCell>(4, 1);
            source.SetCell(1, 0, new SpeciesCell(fox, energy: 60));
            source.SetCell(2, 0, new SpeciesCell(fox, energy: 60));

            var next = SpeciesSimulation.Step(source, rules, seed: 7);

            Assert.That(next.GetCell(0, 0).IsCreature, Is.True);
            Assert.That(next.GetCell(0, 0).Energy, Is.EqualTo(48));
            Assert.That(next.GetCell(1, 0).Energy, Is.EqualTo(23));
            Assert.That(next.GetCell(2, 0).Energy, Is.EqualTo(23));
        }

        [Test]
        public void BehaviorSystemChoosesEatingForAdjacentFood()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(
                SpeciesIds.Herbivore,
                energy: 6,
                age: 0));
            source.SetCell(1, 0, SpeciesCell.Grass(8f));
            var next = source.Copy();
            var metrics = new SpeciesSimulationMetrics();

            SpeciesBehaviorSystem.Update(
                source,
                next,
                rules,
                new System.Random(7),
                metrics);

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Eating));
            Assert.That(metrics.GetStateTicks(SpeciesIds.Herbivore, SpeciesBehaviorState.Eating), Is.EqualTo(1));
        }

        [Test]
        public void BehaviorMetricsExposeTheTrackedEntitySnapshot()
        {
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 6));
            source.SetCell(1, 0, SpeciesCell.Grass(8f));
            var next = source.Copy();
            var metrics = new SpeciesSimulationMetrics();

            SpeciesBehaviorSystem.Update(
                source,
                next,
                SpeciesRuleDefaults.Create(),
                new System.Random(7),
                metrics);

            Assert.That(metrics.TryGetTrackedBehavior(SpeciesIds.Herbivore, out var tracked), Is.True);
            Assert.That(tracked.EntityId, Is.EqualTo(source.GetCell(0, 0).EntityId));
            Assert.That(tracked.Species, Is.EqualTo(SpeciesIds.Herbivore));
            Assert.That(tracked.X, Is.EqualTo(0));
            Assert.That(tracked.Y, Is.EqualTo(0));
            Assert.That(tracked.State, Is.EqualTo(SpeciesBehaviorState.Eating));
        }

        [Test]
        public void DeadStateIsRecordedBeforeStarvedCreatureIsRemoved()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 1));
            var metrics = new SpeciesSimulationMetrics();

            var next = SpeciesSimulation.Step(
                source,
                SpeciesRuleDefaults.Create(),
                seed: 11,
                metrics: metrics);

            Assert.That(next.GetCell(0, 0).IsCreature, Is.False);
            Assert.That(metrics.GetStateTicks(SpeciesIds.Herbivore, SpeciesBehaviorState.Dead), Is.EqualTo(1));
        }

        [Test]
        public void DeathTelemetryCapturesStarvationCauseAndEntityContext()
        {
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 1, age: 4));
            var metrics = new SpeciesSimulationMetrics();

            SpeciesSimulation.Step(
                source,
                SpeciesRuleDefaults.Create(),
                seed: 11,
                metrics: metrics);

            Assert.That(metrics.DeathEvents, Has.Count.EqualTo(1));
            var death = metrics.DeathEvents[0];
            Assert.That(death.Species, Is.EqualTo(SpeciesIds.Herbivore));
            Assert.That(death.EntityId, Is.EqualTo(source.GetCell(0, 0).EntityId));
            Assert.That(death.Age, Is.EqualTo(5));
            Assert.That(death.X, Is.EqualTo(0));
            Assert.That(death.Y, Is.EqualTo(0));
            Assert.That(death.Cause, Is.EqualTo(SpeciesDeathCause.Starvation));
            Assert.That(death.IsCreature, Is.True);
        }

        [Test]
        public void ExplicitStartingPopulationRemainsStableAcrossSeeds()
        {
            var rules = SpeciesRuleDefaults.Create();
            var probabilities = new Dictionary<SpeciesId, float>
            {
                [SpeciesIds.Plant] = 0f,
                [SpeciesIds.Herbivore] = 0f,
                [SpeciesIds.Carnivore] = 0f,
            };
            var startingPopulations = new Dictionary<SpeciesId, int>
            {
                [SpeciesIds.Herbivore] = 2,
                [SpeciesIds.Carnivore] = 1,
            };
            var data = new CellularSimData(
                8,
                8,
                probabilities,
                rules,
                runDurationSeconds: 1f,
                stepInterval: 0.1f,
                startingPopulations: startingPopulations);

            foreach (var seed in new[] { 1, 2, 3, 4 })
            {
                var grid = SpeciesInitialGridFactory.Create(data, seed);
                var snapshot = SpeciesPopulationSnapshot.Create(grid, 0);
                Assert.That(snapshot.GetCount(SpeciesIds.Herbivore), Is.EqualTo(2));
                Assert.That(snapshot.GetCount(SpeciesIds.Carnivore), Is.EqualTo(1));
            }
        }

        [Test]
        public void ExplicitPlantPopulationCreatesEdibleGrassResources()
        {
            var rules = SpeciesRuleDefaults.Create();
            var probabilities = new Dictionary<SpeciesId, float>
            {
                [SpeciesIds.Plant] = 0f,
                [SpeciesIds.Herbivore] = 0f,
                [SpeciesIds.Carnivore] = 0f,
            };
            var startingPopulations = new Dictionary<SpeciesId, int>
            {
                [SpeciesIds.Plant] = 40,
                [SpeciesIds.Herbivore] = 40,
                [SpeciesIds.Carnivore] = 40,
            };
            var data = new CellularSimData(
                32,
                32,
                probabilities,
                rules,
                runDurationSeconds: 1f,
                stepInterval: 0.1f,
                maxPopulation: 1024,
                startingPopulations: startingPopulations);
            var grid = SpeciesInitialGridFactory.Create(data, runSeed: 123);

            var plants = new List<SpeciesCell>();
            for (var y = 0; y < grid.Height; y++)
            {
                for (var x = 0; x < grid.Width; x++)
                {
                    var cell = grid.GetCell(x, y);
                    if (cell.IsPlantResource && cell.SpeciesId == SpeciesIds.Plant)
                    {
                        plants.Add(cell);
                    }
                }
            }

            Assert.That(plants, Has.Count.EqualTo(40));
            Assert.That(plants.TrueForAll(cell => cell.IsTerrainResource), Is.True);
            Assert.That(plants.TrueForAll(cell => cell.TerrainId == TerrainIds.Grass), Is.True);
            Assert.That(plants.TrueForAll(cell => cell.TerrainEnergy > 0f), Is.True);
        }

        [Test]
        public void SimulationTestHarnessReportsExpectedInitialPopulation()
        {
            var rules = SpeciesRuleDefaults.Create();
            var probabilities = new Dictionary<SpeciesId, float>
            {
                [SpeciesIds.Plant] = 0.5f,
                [SpeciesIds.Herbivore] = 0f,
                [SpeciesIds.Carnivore] = 0f,
            };
            var startingPopulations = new Dictionary<SpeciesId, int>
            {
                [SpeciesIds.Herbivore] = 1,
            };
            var data = new CellularSimData(
                8,
                8,
                probabilities,
                rules,
                runDurationSeconds: 1f,
                stepInterval: 0.1f,
                startingPopulations: startingPopulations);
            var testCase = new SimulationTestCase(
                "explicit starting population",
                data,
                SpeciesIds.Herbivore,
                seedStart: 10,
                seedCount: 2,
                new SimulationTestCriteria(
                    expectedInitialPlayerPopulation: 1,
                    minimumPlayerStateTransitions: 0));

            var report = SimulationTestHarness.Run(testCase);

            Assert.That(report.Runs, Has.Count.EqualTo(2));
            Assert.That(report.Runs[0].InitialPlayerPopulation, Is.EqualTo(1));
            Assert.That(report.Runs[1].InitialPlayerPopulation, Is.EqualTo(1));
            Assert.That(report.Failures, Is.Empty);
        }

        [Test]
        public void BehaviorSystemChoosesHuntingForVisibleFood()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 6));
            source.SetCell(2, 0, SpeciesCell.Grass(8f));

            var next = source.Copy();
            SpeciesBehaviorSystem.Update(source, next, rules, new System.Random(4));
            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Hunting));
        }

        [Test]
        public void BehaviorSystemChoosesHuntingForVisiblePrey()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 6));
            source.SetCell(3, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 6));
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(source, next, rules, new System.Random(4));

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Hunting));
        }

        [Test]
        public void BehaviorSystemChoosesAttackingForAdjacentPrey()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 6));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 6));
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(source, next, rules, new System.Random(5));

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Attacking));
        }

        [Test]
        public void BehaviorSystemChoosesThreatenedWhenApproachingThreatIsUnsafe()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            var rabbit = new SpeciesCell(SpeciesIds.Herbivore, energy: 6);
            var carnivore = new SpeciesCell(SpeciesIds.Carnivore, energy: 6);
            source.SetCell(0, 0, rabbit);
            source.SetCell(1, 0, carnivore);
            var previous = new Grid<SpeciesCell>(3, 1);
            previous.SetCell(0, 0, rabbit.WithEntity(
                rabbit.SpeciesId,
                rabbit.Health,
                rabbit.Energy,
                rabbit.Age,
                rabbit.FoodEaten,
                rabbit.FoodReserve,
                entityId: rabbit.EntityId));
            previous.SetCell(2, 0, carnivore.WithEntity(
                carnivore.SpeciesId,
                carnivore.Health,
                carnivore.Energy,
                carnivore.Age,
                carnivore.FoodEaten,
                carnivore.FoodReserve,
                entityId: carnivore.EntityId));
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(
                source,
                next,
                rules,
                new System.Random(6),
                previousSource: previous);

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Threatened));
        }

        [Test]
        public void BehaviorSystemFeelsVisibleStationaryThreat()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            var rabbit = new SpeciesCell(SpeciesIds.Herbivore, energy: 6);
            var carnivore = new SpeciesCell(SpeciesIds.Carnivore, energy: 6);
            source.SetCell(0, 0, rabbit);
            source.SetCell(1, 0, carnivore);
            var previous = source.Copy();
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(
                source,
                next,
                rules,
                new System.Random(7),
                previousSource: previous);

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Threatened));
        }

        [Test]
        public void BehaviorSystemFeelsVisibleThreatOutsideAttackRange()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(4, 1);
            var rabbit = new SpeciesCell(SpeciesIds.Herbivore, energy: 6);
            var carnivore = new SpeciesCell(SpeciesIds.Carnivore, energy: 6);
            source.SetCell(0, 0, rabbit);
            source.SetCell(2, 0, carnivore);
            var previous = new Grid<SpeciesCell>(4, 1);
            previous.SetCell(0, 0, rabbit.WithEntity(
                rabbit.SpeciesId,
                rabbit.Health,
                rabbit.Energy,
                rabbit.Age,
                rabbit.FoodEaten,
                rabbit.FoodReserve,
                entityId: rabbit.EntityId));
            previous.SetCell(3, 0, carnivore.WithEntity(
                carnivore.SpeciesId,
                carnivore.Health,
                carnivore.Energy,
                carnivore.Age,
                carnivore.FoodEaten,
                carnivore.FoodReserve,
                entityId: carnivore.EntityId));
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(
                source,
                next,
                rules,
                new System.Random(8),
                previousSource: previous);

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Threatened));
        }

        [Test]
        public void RabbitMovesAwayFromAVisibleStationaryFox()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 10, energy: 6, age: 10));
            source.SetCell(2, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 6));

            var next = SpeciesSimulation.Step(
                source,
                rules,
                seed: 12,
                previousSource: source.Copy());

            Assert.That(next.GetCell(0, 0).SpeciesId, Is.EqualTo(SpeciesIds.Herbivore));
            Assert.That(next.GetCell(2, 0).SpeciesId, Is.EqualTo(SpeciesIds.Carnivore));
        }

        [Test]
        public void OvercrowdedRabbitDispersesIntoALessCrowdedCellEvenIfItRemainsOverTheLimit()
        {
            var rabbit = new SpeciesId("rabbit");
            var mover = new SpeciesCell(rabbit, energy: 10);
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [rabbit] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: right,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    reproductionFoodRequired: 100,
                    maxReproductionGroupSize: 2,
                    startingEnergy: 10,
                    metabolism: 0,
                    role: SpeciesRole.Herbivore),
            };
            var source = new Grid<SpeciesCell>(4, 3);
            source.SetCell(1, 1, mover);
            source.SetCell(0, 0, new SpeciesCell(rabbit, energy: 1)
                .WithBehaviorState(SpeciesBehaviorState.Mating, ticks: 1));
            source.SetCell(0, 1, new SpeciesCell(rabbit, energy: 1)
                .WithBehaviorState(SpeciesBehaviorState.Mating, ticks: 1));
            source.SetCell(1, 0, new SpeciesCell(rabbit, energy: 1)
                .WithBehaviorState(SpeciesBehaviorState.Mating, ticks: 1));
            source.SetCell(2, 0, new SpeciesCell(rabbit, energy: 1)
                .WithBehaviorState(SpeciesBehaviorState.Mating, ticks: 1));

            var next = SpeciesSimulation.Step(source, rules, seed: 17);

            Assert.That(next.GetCell(1, 1).IsCreature, Is.False);
            Assert.That(next.GetCell(2, 1).EntityId, Is.EqualTo(mover.EntityId));
            Assert.That(next.GetCell(1, 0).SpeciesId, Is.EqualTo(rabbit));
            Assert.That(next.GetCell(2, 0).SpeciesId, Is.EqualTo(rabbit));
        }

        [Test]
        public void BehaviorSystemChoosesMatingForAnEnergizedPair()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 17));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 17));
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(source, next, rules, new System.Random(7));

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
        }

        [Test]
        public void MatingPairStaysInPlaceInsteadOfWanderingAway()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(3, 1);
            var first = new SpeciesCell(SpeciesIds.Carnivore, energy: 60);
            var second = new SpeciesCell(SpeciesIds.Carnivore, energy: 60);
            source.SetCell(0, 0, first);
            source.SetCell(1, 0, second);

            var next = SpeciesSimulation.Step(source, rules, seed: 7);

            Assert.That(next.GetCell(0, 0).EntityId, Is.EqualTo(first.EntityId));
            Assert.That(next.GetCell(1, 0).EntityId, Is.EqualTo(second.EntityId));
            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
            Assert.That(next.GetCell(1, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
        }

        [Test]
        public void ReadyMatingPairTakesPriorityOverForaging()
        {
            var rules = new Dictionary<SpeciesId, SpeciesRules>(SpeciesRuleDefaults.Create())
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 1.5f,
                    movementPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    attackPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    attackAmount: 2,
                    blockPattern: SpeciesRuleDefaults.CreateCardinalPattern(),
                    blockAmount: 0,
                    dietPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: SpeciesRuleDefaults.CreateCardinalPattern(),
                    reproductionNeighborCount: 1,
                    reproductionChance: 0.03f,
                    reproductionFoodRequired: 48,
                    maxReproductionGroupSize: 3,
                    startingEnergy: 121,
                    forageBelowEnergy: 130,
                    energyValue: 12,
                    metabolism: 1,
                    awareness: new SpeciesAwarenessRules(visionRange: 4, intelligence: 1),
                    role: SpeciesRole.Carnivore,
                    maximumEnergy: 240),
            };
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 121));
            source.SetCell(2, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 121));
            source.SetCell(4, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 17));
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(source, next, rules, new System.Random(7));

            Assert.That(next.GetCell(1, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
            Assert.That(next.GetCell(2, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Mating));
        }

        [Test]
        public void MatingAttemptAppliesCooldownAndLetsThePairSplit()
        {
            var rules = new Dictionary<SpeciesId, SpeciesRules>(SpeciesRuleDefaults.Create())
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 1.5f,
                    movementPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    attackPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    attackAmount: 2,
                    blockPattern: SpeciesRuleDefaults.CreateCardinalPattern(),
                    blockAmount: 0,
                    dietPattern: SpeciesRuleDefaults.CreateMoorePattern(),
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: SpeciesRuleDefaults.CreateCardinalPattern(),
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    maxReproductionGroupSize: 3,
                    startingEnergy: 60,
                    forageBelowEnergy: 16,
                    energyValue: 12,
                    metabolism: 1,
                    awareness: new SpeciesAwarenessRules(visionRange: 4, intelligence: 1),
                    role: SpeciesRole.Carnivore,
                    maximumEnergy: 96),
            };
            var source = new Grid<SpeciesCell>(5, 1);
            var first = new SpeciesCell(SpeciesIds.Carnivore, energy: 60);
            var second = new SpeciesCell(SpeciesIds.Carnivore, energy: 60);
            source.SetCell(1, 0, first);
            source.SetCell(2, 0, second);

            var afterAttempt = SpeciesSimulation.Step(source, rules, seed: 7);

            Assert.That(afterAttempt.GetCell(1, 0).ReproductionCooldownTicksRemaining, Is.GreaterThan(0));
            Assert.That(afterAttempt.GetCell(2, 0).ReproductionCooldownTicksRemaining, Is.GreaterThan(0));

            var afterCooldownStarts = afterAttempt;
            for (var tick = 0; tick < 3; tick++)
            {
                afterCooldownStarts = SpeciesSimulation.Step(afterCooldownStarts, rules, seed: 7);
            }
            var firstStayed = afterCooldownStarts.GetCell(1, 0).EntityId == first.EntityId;
            var secondStayed = afterCooldownStarts.GetCell(2, 0).EntityId == second.EntityId;
            var occupants = new List<string>();
            for (var x = 0; x < afterCooldownStarts.Width; x++)
            {
                var cell = afterCooldownStarts.GetCell(x, 0);
                if (cell.IsCreature)
                {
                    occupants.Add($"{x}:{cell.EntityId}:{cell.BehaviorState}:{cell.ReproductionCooldownTicksRemaining}");
                }
            }
            Assert.That(firstStayed && secondStayed, Is.False, string.Join(" | ", occupants));
        }

        [Test]
        public void FoxDoesNotSeekAMateThatIsOnCooldown()
        {
            var horizontal = new GridPattern(new[] { Vector2Int.left, Vector2Int.right });
            var fox = new SpeciesId("fox");
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [fox] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: horizontal,
                    attackPattern: horizontal,
                    attackAmount: 2,
                    blockPattern: horizontal,
                    blockAmount: 0,
                    dietPattern: horizontal,
                    dietTarget: null,
                    reproductionPattern: horizontal,
                    reproductionNeighborCount: 1,
                    reproductionChance: 1f,
                    reproductionFoodRequired: 16,
                    maxReproductionGroupSize: 3,
                    startingEnergy: 150,
                    metabolism: 0,
                    awareness: new SpeciesAwarenessRules(visionRange: 4, intelligence: 1),
                    role: SpeciesRole.Carnivore,
                    maximumEnergy: 240),
            };
            var source = new Grid<SpeciesCell>(5, 1);
            source.SetCell(1, 0, new SpeciesCell(fox, energy: 150));
            source.SetCell(
                3,
                0,
                new SpeciesCell(fox, energy: 150).WithReproductionCooldown(5));

            var next = SpeciesSimulation.Step(source, rules, seed: 7);

            Assert.That(next.GetCell(2, 0).IsCreature, Is.False);
            Assert.That(next.GetCell(0, 0).IsCreature, Is.True);
            Assert.That(next.GetCell(4, 0).IsCreature, Is.True);
        }

        [Test]
        public void SleepingStatePersistsForItsConfiguredDuration()
        {
            var rules = SpeciesRuleDefaults.Create();
            var source = new Grid<SpeciesCell>(1, 1);
            source.SetCell(
                0,
                0,
                new SpeciesCell(SpeciesIds.Herbivore, energy: 17)
                    .WithBehaviorState(SpeciesBehaviorState.Sleeping, ticks: 1));
            var next = source.Copy();

            SpeciesBehaviorSystem.Update(source, next, rules, new System.Random(8));

            Assert.That(next.GetCell(0, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Sleeping));
            Assert.That(next.GetCell(0, 0).BehaviorStateTicks, Is.EqualTo(2));
        }

        [Test]
        public void MovementPreservesBehaviorState()
        {
            var movement = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 2.7f,
                    movementPattern: movement,
                    attackPattern: movement,
                    attackAmount: 0,
                    blockPattern: movement,
                    blockAmount: 0,
                    dietPattern: movement,
                    dietTarget: null,
                    reproductionPattern: new GridPattern(new Vector2Int[0]),
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    startingEnergy: 1,
                    role: SpeciesRole.Herbivore,
                    metabolism: 0),
            };
            var source = new Grid<SpeciesCell>(2, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 1));
            var entityId = source.GetCell(0, 0).EntityId;

            var next = SpeciesSimulation.Step(source, rules, seed: 9);

            Assert.That(next.GetCell(1, 0).IsCreature, Is.True);
            Assert.That(next.GetCell(1, 0).EntityId, Is.EqualTo(entityId));
            Assert.That(next.GetCell(1, 0).BehaviorState, Is.EqualTo(SpeciesBehaviorState.Wandering));
            Assert.That(next.GetCell(1, 0).BehaviorStateTicks, Is.EqualTo(1));
        }

        [Test]
        public void ExperimentalHerbivoreStatLineCalculatesRatesFromReconciledCounts()
        {
            var statLine = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 10,
                predatorActiveHerbivoreSteps: 100,
                encounteredHerbivoreSteps: 20,
                encounters: 20,
                preyed: 2,
                starved: 1,
                mating: 4,
                births: 3,
                crowding: 1,
                finalPopulation: 9);

            Assert.That(statLine.InversePreyedAverage, Is.EqualTo(0.9f).Within(0.0001f));
            Assert.That(statLine.InversePreyedAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.InverseEncounterAverage, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(statLine.InverseEncounterAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.PredationAverage, Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(statLine.PredationAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.InverseStarvedAverage, Is.EqualTo(10f / 11f).Within(0.0001f));
            Assert.That(statLine.InverseStarvedAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.InverseCrowdingAverage, Is.EqualTo(0.9f).Within(0.0001f));
            Assert.That(statLine.InverseCrowdingAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.BirthAverage, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(statLine.BirthAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.ReplicationFitnessScore, Is.EqualTo(-0.75f).Within(0.0001f));
            Assert.That(statLine.ReplicationFitnessScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.ActualPreyScore, Is.EqualTo(-0.0909091f).Within(0.0001f));
            Assert.That(statLine.ActualPreyScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.ExpectedFinalPopulation, Is.EqualTo(9));
            Assert.That(statLine.PopulationReconciled, Is.True);
        }

        [Test]
        public void ExperimentalHerbivoreStatLineTreatsZeroBirthAverageAsZeroRfsMultiplier()
        {
            var statLine = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 10,
                predatorActiveHerbivoreSteps: 1,
                encounteredHerbivoreSteps: 1,
                encounters: 1,
                preyed: 1,
                starved: 0,
                mating: 4,
                births: 0,
                crowding: 0,
                finalPopulation: 9);

            Assert.That(statLine.BirthAverage, Is.EqualTo(0f));
            Assert.That(statLine.BirthAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.ReplicationFitnessScore, Is.EqualTo(0f));
            Assert.That(statLine.ReplicationFitnessScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
        }

        [Test]
        public void ExperimentalHerbivoreStatLineUsesNeutralNADenominatorsForAps()
        {
            var statLine = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 1,
                predatorActiveHerbivoreSteps: 1,
                encounteredHerbivoreSteps: 1,
                encounters: 1,
                preyed: 1,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 0);

            Assert.That(statLine.InversePreyedAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.InverseEncounterAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.PredationAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.InverseStarvedAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.NotApplicable));
            Assert.That(statLine.InverseCrowdingAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.NotApplicable));
            Assert.That(statLine.BirthAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.NotApplicable));
            Assert.That(statLine.ReplicationFitnessScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.NotApplicable));
            Assert.That(statLine.ActualPreyScore, Is.EqualTo(0f));
            Assert.That(statLine.ActualPreyScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
        }

        [Test]
        public void ExperimentalHerbivoreStatLineUsesApplicableEncounterAvoidanceInAps()
        {
            var avoidedAllEncounters = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 1,
                predatorActiveHerbivoreSteps: 10,
                encounteredHerbivoreSteps: 0,
                encounters: 0,
                preyed: 0,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 1);

            Assert.That(avoidedAllEncounters.InversePreyedAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.NotApplicable));
            Assert.That(avoidedAllEncounters.InverseEncounterAverage, Is.EqualTo(1f));
            Assert.That(avoidedAllEncounters.PredationAverage, Is.EqualTo(1f));
            Assert.That(avoidedAllEncounters.ActualPreyScore, Is.EqualTo(1f));

            var noPredatorActivity = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 1,
                predatorActiveHerbivoreSteps: 0,
                encounteredHerbivoreSteps: 0,
                encounters: 0,
                preyed: 0,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 1);

            Assert.That(noPredatorActivity.PredationAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.NotApplicable));
            Assert.That(noPredatorActivity.ActualPreyScore, Is.EqualTo(0f));

            var overcountedEncounterSteps = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 1,
                predatorActiveHerbivoreSteps: 1,
                encounteredHerbivoreSteps: 2,
                encounters: 2,
                preyed: 0,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 1);

            Assert.That(overcountedEncounterSteps.InverseEncounterAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
            Assert.That(overcountedEncounterSteps.PredationAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
            Assert.That(overcountedEncounterSteps.ActualPreyScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
        }

        [Test]
        public void ExperimentalHerbivoreStatLineMarksZeroDenominatorWithDeathsInvalid()
        {
            var statLine = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 1,
                predatorActiveHerbivoreSteps: 0,
                encounteredHerbivoreSteps: 0,
                encounters: 0,
                preyed: 1,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 0);

            Assert.That(statLine.InversePreyedAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
            Assert.That(statLine.ActualPreyScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));

            var starvationWithoutExposure = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 0,
                predatorActiveHerbivoreSteps: 0,
                encounteredHerbivoreSteps: 0,
                encounters: 0,
                preyed: 0,
                starved: 1,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 0);

            Assert.That(
                starvationWithoutExposure.InverseStarvedAverageStatus,
                Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
            Assert.That(
                starvationWithoutExposure.ActualPreyScoreStatus,
                Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
        }

        [Test]
        public void ExperimentalHerbivoreStatLineMarksFpoReconciliationFailureInvalid()
        {
            var statLine = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 10,
                predatorActiveHerbivoreSteps: 10,
                encounteredHerbivoreSteps: 0,
                encounters: 1,
                preyed: 0,
                starved: 0,
                mating: 1,
                births: 0,
                crowding: 0,
                finalPopulation: 9);

            Assert.That(statLine.PopulationReconciled, Is.False);
            Assert.That(statLine.ActualPreyScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
        }

        [Test]
        public void ExperimentalHerbivoreStatLineFlagsUncountedDeathsWithoutChangingFPO()
        {
            var statLine = new SpeciesHerbivoreStatLine(
                SpeciesIds.Herbivore,
                startingPopulation: 10,
                predatorActiveHerbivoreSteps: 10,
                encounteredHerbivoreSteps: 1,
                encounters: 1,
                preyed: 1,
                starved: 1,
                mating: 1,
                births: 2,
                crowding: 1,
                finalPopulation: 8);

            Assert.That(statLine.ExpectedFinalPopulation, Is.EqualTo(9));
            Assert.That(statLine.FinalPopulation, Is.EqualTo(8));
            Assert.That(statLine.PopulationReconciled, Is.False);
        }

        [Test]
        public void ExperimentalPredatorStatLineCalculatesRatesFromReconciledCounts()
        {
            var statLine = new SpeciesPredatorStatLine(
                SpeciesIds.Carnivore,
                startingPopulation: 10,
                preyActivePredatorSteps: 100,
                encounteredPredatorSteps: 40,
                encounters: 20,
                huntAttempts: 20,
                preyKilled: 5,
                starved: 1,
                mating: 4,
                births: 3,
                crowding: 1,
                finalPopulation: 11);

            Assert.That(statLine.HuntSuccessAverage, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(statLine.PreyAccessAverage, Is.EqualTo(0.4f).Within(0.0001f));
            Assert.That(statLine.HuntingAverage, Is.EqualTo(0.325f).Within(0.0001f));
            Assert.That(statLine.InverseStarvedAverage, Is.EqualTo(12f / 13f).Within(0.0001f));
            Assert.That(statLine.InverseCrowdingAverage, Is.EqualTo(11f / 12f).Within(0.0001f));
            Assert.That(statLine.BirthAverage, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(statLine.ReplicationFitnessScore, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(statLine.ActualHuntScore, Is.EqualTo(0.9147436f).Within(0.0001f));
            Assert.That(statLine.ActualHuntScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Valid));
            Assert.That(statLine.PopulationReconciled, Is.True);
        }

        [Test]
        public void ExperimentalPredatorStatLineDoesNotSubtractKillsFromPopulation()
        {
            var statLine = new SpeciesPredatorStatLine(
                SpeciesIds.Carnivore,
                startingPopulation: 10,
                preyActivePredatorSteps: 1,
                encounteredPredatorSteps: 1,
                encounters: 5,
                huntAttempts: 5,
                preyKilled: 5,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 10);

            Assert.That(statLine.ExpectedFinalPopulation, Is.EqualTo(10));
            Assert.That(statLine.PopulationReconciled, Is.True);
        }

        [Test]
        public void ExperimentalPredatorStatLineCountsPaidRemovalOnce()
        {
            var statLine = new SpeciesPredatorStatLine(
                SpeciesIds.Carnivore,
                startingPopulation: 10,
                preyActivePredatorSteps: 0,
                encounteredPredatorSteps: 0,
                encounters: 0,
                huntAttempts: 0,
                preyKilled: 0,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 9,
                removedPopulation: 1);

            Assert.That(statLine.ExpectedFinalPopulation, Is.EqualTo(9));
            Assert.That(statLine.PopulationReconciled, Is.True);
        }

        [Test]
        public void ExperimentalPredatorStatLineInvalidatesImpossibleHuntRate()
        {
            var statLine = new SpeciesPredatorStatLine(
                SpeciesIds.Carnivore,
                startingPopulation: 1,
                preyActivePredatorSteps: 1,
                encounteredPredatorSteps: 1,
                encounters: 1,
                huntAttempts: 1,
                preyKilled: 2,
                starved: 0,
                mating: 0,
                births: 0,
                crowding: 0,
                finalPopulation: 1);

            Assert.That(statLine.HuntSuccessAverageStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
            Assert.That(statLine.ActualHuntScoreStatus, Is.EqualTo(SpeciesHerbivoreMetricStatus.Invalid));
        }

        [Test]
        public void CrowdingDoublesMetabolismInsteadOfKillingRabbitsDirectly()
        {
            var neighborhood = new GridPattern(new[]
            {
                new Vector2Int(-1, -1),
                new Vector2Int(0, -1),
                new Vector2Int(1, -1),
                new Vector2Int(-1, 0),
                new Vector2Int(1, 0),
                new Vector2Int(-1, 1),
                new Vector2Int(0, 1),
                new Vector2Int(1, 1),
            });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: neighborhood,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    maxReproductionGroupSize: 3,
                    startingEnergy: 3,
                    crowdingMetabolismMultiplier: 2,
                    metabolism: 1,
                    role: SpeciesRole.Herbivore),
            };
            var source = new Grid<SpeciesCell>(2, 2);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 3));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, energy: 3));
            source.SetCell(0, 1, new SpeciesCell(SpeciesIds.Herbivore, energy: 3));
            source.SetCell(1, 1, new SpeciesCell(SpeciesIds.Herbivore, energy: 3));
            var metrics = new SpeciesSimulationMetrics();

            var next = SpeciesSimulation.Step(source, rules, seed: 7, metrics: metrics);

            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).CrowdingDeaths, Is.Zero);
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).StarvationDeaths, Is.Zero);
            var survivingRabbits = 0;
            for (var y = 0; y < next.Height; y++)
            {
                for (var x = 0; x < next.Width; x++)
                {
                    if (next.GetCell(x, y).IsCreature)
                    {
                        survivingRabbits++;
                    }
                }
            }

            Assert.That(survivingRabbits, Is.EqualTo(4));
            Assert.That(next.GetCell(0, 0).Energy, Is.EqualTo(1));
            SpeciesSimulation.Step(next, rules, seed: 7, metrics: metrics);
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).StarvationDeaths, Is.EqualTo(4));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).CrowdingDeaths, Is.Zero);

            var tolerantRules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Herbivore] = SpeciesUpgradeCatalog.Create(
                    SpeciesUpgradeCatalog.CrowdingToleranceId).Apply(rules[SpeciesIds.Herbivore]),
            };
            var tolerantMetrics = new SpeciesSimulationMetrics();
            var tolerantNext = SpeciesSimulation.Step(source, tolerantRules, seed: 7, metrics: tolerantMetrics);

            Assert.That(tolerantMetrics.GetActivity(SpeciesIds.Herbivore).CrowdingDeaths, Is.Zero);
            var tolerantSurvivors = 0;
            for (var y = 0; y < tolerantNext.Height; y++)
            {
                for (var x = 0; x < tolerantNext.Width; x++)
                {
                    tolerantSurvivors += tolerantNext.GetCell(x, y).IsCreature ? 1 : 0;
                }
            }
            Assert.That(tolerantSurvivors, Is.EqualTo(4));
            Assert.That(tolerantNext.GetCell(0, 0).Energy, Is.EqualTo(2));
            Assert.That(tolerantNext.GetCell(0, 0).CrowdingEnergyRemainder, Is.EqualTo(0.9m));
        }

        [TestCase(0, 1, 40)]
        [TestCase(1, 1, 36)]
        [TestCase(5, 1, 20)]
        [TestCase(10, 1, 0)]
        [TestCase(1, 2, 18)]
        public void CrowdingReductionScalesOriginalSurchargeAndAccumulatesAcrossTicks(int level, int interval, int extraLoss)
        {
            var neighborhood = new GridPattern(new[] {
                Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down,
                new Vector2Int(-1, -1), new Vector2Int(-1, 1),
                new Vector2Int(1, -1), new Vector2Int(1, 1) });
            var baseline = new SpeciesRules(0f, EmptyPattern, EmptyPattern, 0,
                EmptyPattern, 0, EmptyPattern, null, neighborhood, 0,
                reproductionChance: 0f, maxReproductionGroupSize: 3,
                crowdingMetabolismMultiplier: 3, metabolism: 2,
                energyLossIntervalTicks: interval);
            var upgraded = baseline;
            for (var i = 0; i < level; i++)
                upgraded = SpeciesUpgradeCatalog.Create("crowding-tolerance").Apply(upgraded);
            var rules = new Dictionary<SpeciesId, SpeciesRules> { [SpeciesIds.Herbivore] = upgraded };
            var cells = new Grid<SpeciesCell>(2, 2);
            for (var y = 0; y < 2; y++)
                for (var x = 0; x < 2; x++)
                    cells.SetCell(x, y, new SpeciesCell(SpeciesIds.Herbivore, energy: 200)
                        .WithEntity(SpeciesIds.Herbivore, 1, 200, 0, 0, 0f, energyRemainder: 0.3f));
            var metrics = new SpeciesSimulationMetrics();
            for (var tick = 0; tick < 5; tick++)
                cells = SpeciesSimulation.Step(cells, rules, seed: tick, metrics: metrics);
            var midpoint = typeof(SpeciesSimulationMetrics).GetMethod("CreateSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, null);
            var energyAtMidpoint = metrics.GetActivity(SpeciesIds.Herbivore).CrowdingEnergyLost;
            var ticksAtMidpoint = metrics.GetActivity(SpeciesIds.Herbivore).CrowdingMetabolismTicks;
            for (var tick = 5; tick < 10; tick++)
                cells = SpeciesSimulation.Step(cells, rules, seed: tick, metrics: metrics);
            var window = (SpeciesSimulationMetricsWindow)typeof(SpeciesSimulationMetrics)
                .GetMethod("CreateWindow", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(metrics, new object[] { midpoint, 5, 10 });
            var lastHalf = window.GetActivity(SpeciesIds.Herbivore);
            Assert.That(lastHalf.CrowdingEnergyLost + energyAtMidpoint,
                Is.EqualTo(metrics.GetActivity(SpeciesIds.Herbivore).CrowdingEnergyLost));
            Assert.That(lastHalf.CrowdingMetabolismTicks + ticksAtMidpoint,
                Is.EqualTo(metrics.GetActivity(SpeciesIds.Herbivore).CrowdingMetabolismTicks));
            var ordinaryLoss = 2 * (10 / interval);
            Assert.That(cells.GetCell(0, 0).Energy, Is.EqualTo(200 - ordinaryLoss - extraLoss));
            Assert.That(cells.GetCell(0, 0).CrowdingEnergyRemainder, Is.Zero);
            Assert.That(cells.GetCell(0, 0).EnergyRemainder, Is.EqualTo(0.3f));
            Assert.That(upgraded.CrowdingTolerance, Is.EqualTo(baseline.CrowdingTolerance));
            Assert.That(upgraded.Metabolism, Is.EqualTo(baseline.Metabolism));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).CrowdingMetabolismTicks, Is.EqualTo(4 * (10 / interval)));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).CrowdingEnergyLost, Is.EqualTo(4 * extraLoss));
            Assert.That(metrics.GetActivity(SpeciesIds.Herbivore).CrowdingDeaths, Is.Zero);
            // Below the threshold, neither new crowding loss nor fractional debt advances.
            var lone = new Grid<SpeciesCell>(2, 2);
            lone.SetCell(0, 0, cells.GetCell(0, 0).WithEntity(SpeciesIds.Herbivore, 1, 200, 0, 0, 0f,
                crowdingEnergyRemainder: 0.4m));
            var loneNext = SpeciesSimulation.Step(lone, rules, seed: 0);
            Assert.That(loneNext.GetCell(0, 0).Energy, Is.EqualTo(interval == 1 ? 198 : 200));
            Assert.That(loneNext.GetCell(0, 0).CrowdingEnergyRemainder, Is.EqualTo(0.4m));
        }

        [Test]
        public void FractionalEnergyFollowsMovementAndResetsForNewAnimals()
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules> {
                [SpeciesIds.Herbivore] = new SpeciesRules(2.7f, right, EmptyPattern, 0,
                    EmptyPattern, 0, EmptyPattern, null, EmptyPattern, 0,
                    reproductionChance: 0f, metabolism: 0) };
            var cell = new SpeciesCell(SpeciesIds.Herbivore, energy: 20);
            cell = cell.WithEntity(cell.SpeciesId, 1, 20, 0, 0, 0f,
                energyRemainder: 0.3f, crowdingEnergyRemainder: 0.9m)
                .WithAttackCooldown(0).WithReproductionCooldown(0).WithBehaviorState(SpeciesBehaviorState.Wandering);
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, cell);
            var next = SpeciesSimulation.Step(source, rules, seed: 7);
            var moved = next.GetCell(1, 0);
            Assert.That(moved.EntityId, Is.EqualTo(cell.EntityId));
            Assert.That(moved.EnergyRemainder, Is.EqualTo(0.3f));
            Assert.That(moved.CrowdingEnergyRemainder, Is.EqualTo(0.9m));
            var replacement = moved.WithoutEntity().WithEntity(cell.SpeciesId, 1, 20, 0, 0, 0f);
            Assert.That(replacement.CrowdingEnergyRemainder, Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => moved.WithEntity(cell.SpeciesId, 1, 20, 0, 0, 0f,
                crowdingEnergyRemainder: 1m));
        }

        [Test]
        public void ExperimentalFeatureRecordsSpeciesWideHerbivoreExposureOnEncounter()
        {
            var right = new GridPattern(new[] { Vector2Int.right });
            var rules = new Dictionary<SpeciesId, SpeciesRules>
            {
                [SpeciesIds.Carnivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: right,
                    attackAmount: 1,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: right,
                    dietTarget: SpeciesIds.Herbivore,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0,
                    role: SpeciesRole.Carnivore,
                    awareness: new SpeciesAwarenessRules(visionRange: 1),
                    forageBelowEnergy: 1),
                [SpeciesIds.Herbivore] = new SpeciesRules(
                    movementSpeed: 0f,
                    movementPattern: EmptyPattern,
                    attackPattern: EmptyPattern,
                    attackAmount: 0,
                    blockPattern: EmptyPattern,
                    blockAmount: 0,
                    dietPattern: EmptyPattern,
                    dietTarget: null,
                    reproductionPattern: EmptyPattern,
                    reproductionNeighborCount: 0,
                    reproductionChance: 0f,
                    metabolism: 0,
                    role: SpeciesRole.Herbivore),
            };
            var source = new Grid<SpeciesCell>(3, 1);
            source.SetCell(0, 0, new SpeciesCell(SpeciesIds.Carnivore, energy: 1));
            source.SetCell(1, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 1));
            source.SetCell(2, 0, new SpeciesCell(SpeciesIds.Herbivore, health: 1));
            var metrics = new SpeciesSimulationMetrics();

            SpeciesSimulation.Step(
                source,
                rules,
                seed: 42,
                metrics: metrics,
                experimentalOptions: new SpeciesExperimentalOptions(
                    SpeciesExperimentalOptions.BevExperimentalFeaturesId));

            Assert.That(metrics.GetHerbivoreEncounters(SpeciesIds.Herbivore), Is.EqualTo(1));
            Assert.That(metrics.GetHerbivorePreyed(SpeciesIds.Herbivore), Is.EqualTo(1));
            Assert.That(metrics.GetPredatorActiveHerbivoreSteps(SpeciesIds.Herbivore), Is.EqualTo(2));
            Assert.That(metrics.GetEncounteredHerbivoreSteps(SpeciesIds.Herbivore), Is.EqualTo(2));
        }
    }
}
