using System;
using System.Collections.Generic;

namespace SaltyGame
{
    public sealed class SpeciesProgression
    {
        public const int RabbitPurchaseCost = 10;

        readonly Dictionary<string, int> purchasedUpgradeLevels =
            new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<string> orderedUpgradeIds = new List<string>();
        readonly List<SpeciesUpgradeSnapshot> appliedRunUpgrades =
            new List<SpeciesUpgradeSnapshot>();
        readonly Func<string, bool> mutationResearch;
        readonly Func<string, int> mutationRankLimit;
        readonly Func<string, bool> mutationEquipment;
        readonly bool introductoryRabbitMutations;

        public SpeciesProgression(SpeciesDefinition definition, Func<string, bool> mutationResearch = null,
            bool usesGeneLabResearch = false, Func<string, int> mutationRankLimit = null,
            Func<string, bool> mutationEquipment = null, bool introductoryRabbitMutations = false)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            CurrentRules = definition.Rules;
            this.mutationResearch = mutationResearch;
            this.mutationRankLimit = mutationRankLimit;
            this.mutationEquipment = mutationEquipment;
            this.introductoryRabbitMutations = introductoryRabbitMutations;
            UsesGeneLabResearch = usesGeneLabResearch && mutationResearch != null;
        }

        public SpeciesDefinition Definition { get; }
        public SpeciesRules CurrentRules { get; private set; }
        public float PreContactAvoidanceChance { get; private set; }
        public int Currency { get; private set; }
        public int PurchasedUpgradeCount { get; private set; }
        public IReadOnlyList<string> OrderedUpgradeIds => orderedUpgradeIds.AsReadOnly();
        public IReadOnlyList<SpeciesUpgradeSnapshot> AppliedRunUpgrades => appliedRunUpgrades.AsReadOnly();
        public bool UsesGeneLabResearch { get; }
        public bool IsMutationResearched(string id) => mutationResearch == null || mutationResearch(id);
        public bool IsMutationAvailable(string id) => IsMutationResearched(id)
            && (!UsesGeneLabResearch || mutationEquipment != null && mutationEquipment(id));
        public bool HasMutationAccess(string id) => id == SpeciesUpgradeCatalog.CamouflageId
            ? Definition.Id.Value == "rabbit" && (introductoryRabbitMutations || IsMutationAvailable(id))
            : IsMutationAvailable(id)
            || (introductoryRabbitMutations && Definition.Id.Value == "rabbit"
                && (id == SpeciesUpgradeCatalog.ThreatExposureId
                    || id == SpeciesUpgradeCatalog.ToughHideId
                    || id == SpeciesUpgradeCatalog.ReproductiveDriveId));

        public int GetUpgradeLevel(string upgradeId)
        {
            if (SpeciesUpgradeCatalog.IsThreatExposureId(upgradeId))
            {
                upgradeId = SpeciesUpgradeCatalog.ThreatExposureId;
            }

            return !string.IsNullOrWhiteSpace(upgradeId)
                && purchasedUpgradeLevels.TryGetValue(upgradeId, out var level)
                ? level
                : 0;
        }

        public void AddCurrency(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "Currency amount cannot be negative.");
            }

            Currency = checked(Currency + amount);
        }

        public bool TrySpend(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "Currency amount cannot be negative.");
            }

            if (Currency < amount)
            {
                return false;
            }

            Currency -= amount;
            return true;
        }

        public bool CanPurchase(SpeciesUpgrade upgrade)
        {
            if (upgrade == null)
            {
                throw new ArgumentNullException(nameof(upgrade));
            }

            return Currency >= upgrade.Cost
                && CanApplyFreeUpgrade(upgrade);
        }

        public bool TryPurchase(SpeciesUpgrade upgrade)
        {
            if (!CanPurchase(upgrade))
            {
                return false;
            }

            ApplyLegacyUpgrade(upgrade);
            TrySpend(upgrade.Cost);
            return true;
        }

        public bool CanApplyFreeUpgrade(SpeciesUpgrade upgrade)
        {
            if (upgrade == null)
            {
                throw new ArgumentNullException(nameof(upgrade));
            }

            return HasMutationAccess(upgrade.Id)
                && GetUpgradeLevel(upgrade.Id) < SpeciesUpgradeCatalog.GetMaxLevel(upgrade.Id)
                && (upgrade.Type != SpeciesUpgradeType.ReproductionChance
                    || CurrentRules.ReproductionChance + upgrade.Value <= 1f + 0.000001f);
        }

        public bool TryApplyFreeUpgrade(SpeciesUpgrade upgrade)
        {
            if (!CanApplyFreeUpgrade(upgrade))
            {
                return false;
            }

            ApplyLegacyUpgrade(upgrade);
            return true;
        }

        void ApplyLegacyUpgrade(SpeciesUpgrade upgrade)
        {

            var nextLevel = GetUpgradeLevel(upgrade.Id) + 1;
            var nextRules = CurrentRules;
            var nextAvoidanceChance = PreContactAvoidanceChance;
            var snapshot = upgrade.CreateSnapshot(Definition.Id);
            if (SpeciesUpgradeCatalog.IsThreatExposureId(upgrade.Id))
            {
                nextAvoidanceChance = SpeciesUpgradeCatalog.GetThreatExposureAvoidanceChance(nextLevel);
            }
            else
            {
                snapshot = CreateRankedMutationSnapshot(snapshot, nextLevel);
                nextRules = snapshot.Apply(CurrentRules);
            }

            // Match the experiment runner's legacy provenance: catalog snapshots
            // describe the upgrade; resolved rules/options retain level effects.
            CurrentRules = nextRules;
            PreContactAvoidanceChance = nextAvoidanceChance;
            var upgradeId = SpeciesUpgradeCatalog.IsThreatExposureId(upgrade.Id)
                ? SpeciesUpgradeCatalog.ThreatExposureId : upgrade.Id;
            purchasedUpgradeLevels[upgradeId] = nextLevel;
            orderedUpgradeIds.Add(upgradeId);
            appliedRunUpgrades.Add(snapshot);
            PurchasedUpgradeCount++;
        }

        public bool TryApplyRunUpgrade(SpeciesUpgradeSnapshot upgrade)
        {
            var levelLimit = upgrade != null && upgrade.PopulationToAdd > 0
                && SpeciesUpgradeCatalog.IsRepeatableRunUpgradeId(upgrade.Id) ? int.MaxValue : 1;
            return TryApplyRunUpgrade(upgrade, levelLimit);
        }

        internal bool CanApplyBurrowMutation(string id, bool hasStarterBurrowing)
        {
            if (id == SpeciesUpgradeCatalog.BurrowingId) return !hasStarterBurrowing;
            if (id == SpeciesUpgradeCatalog.SharedBurrowsId || id == SpeciesUpgradeCatalog.ExpandedBurrowsId)
                return hasStarterBurrowing || GetUpgradeLevel(SpeciesUpgradeCatalog.BurrowingId) > 0;
            return true;
        }

        public bool TryApplyFieldDataReward(SpeciesUpgradeSnapshot upgrade, bool hasStarterBurrowing = false)
        {
            if (upgrade == null || !HasMutationAccess(upgrade.Id)
                || !CanApplyBurrowMutation(upgrade.Id, hasStarterBurrowing)) return false;
            if (upgrade.Id == SpeciesUpgradeCatalog.ReproductiveDriveId && CurrentRules.ReproductionChance >= 1f)
                return false;
            var levelLimit = upgrade == null ? 1
                : SpeciesUpgradeCatalog.GetFieldDataRewardMaxLevel(Definition.Id, upgrade.Id);
            if (UsesGeneLabResearch && mutationRankLimit != null)
                levelLimit = Math.Min(levelLimit, Math.Max(0, mutationRankLimit(upgrade.Id)));
            return TryApplyRunUpgrade(upgrade, levelLimit);
        }

        bool TryApplyRunUpgrade(SpeciesUpgradeSnapshot upgrade, int levelLimit)
        {
            if (upgrade == null)
            {
                throw new ArgumentNullException(nameof(upgrade));
            }

            var currentLevel = GetUpgradeLevel(upgrade.Id);
            if (upgrade.TargetSpecies != Definition.Id || currentLevel >= levelLimit)
            {
                return false;
            }

            foreach (var prerequisiteId in upgrade.PrerequisiteUpgradeIds)
            {
                if (GetUpgradeLevel(prerequisiteId) == 0)
                {
                    return false;
                }
            }

            foreach (var excludedId in upgrade.ExcludedUpgradeIds)
            {
                if (GetUpgradeLevel(excludedId) > 0)
                {
                    return false;
                }
            }

            var effectiveUpgrade = CreateRankedMutationSnapshot(upgrade, currentLevel + 1);
            var nextAvoidanceChance = PreContactAvoidanceChance + effectiveUpgrade.PreContactAvoidanceChanceBonus;
            if (nextAvoidanceChance > 1f || !SpeciesUpgradeCatalog.PreservesLitterBounds(CurrentRules, effectiveUpgrade))
            {
                return false;
            }

            var nextRules = effectiveUpgrade.Apply(CurrentRules);
            CurrentRules = nextRules;
            PreContactAvoidanceChance = nextAvoidanceChance;
            purchasedUpgradeLevels[upgrade.Id] = currentLevel + 1;
            orderedUpgradeIds.Add(upgrade.Id);
            appliedRunUpgrades.Add(effectiveUpgrade);
            PurchasedUpgradeCount++;
            return true;
        }

        SpeciesUpgradeSnapshot CreateRankedMutationSnapshot(SpeciesUpgradeSnapshot upgrade, int level)
        {
            if (upgrade.Id == SpeciesUpgradeCatalog.FasterGestationId)
            {
                var baselineTicks = Definition.Rules.GestationTicks;
                var adjustedTicks = SpeciesUpgradeCatalog.GetGestationTicksAfterReduction(baselineTicks, level);
                var delta = adjustedTicks - CurrentRules.GestationTicks;
                var gestationModifiers = delta == 0
                    ? Array.Empty<SpeciesUpgradeModifier>()
                    : new[] { new SpeciesUpgradeModifier(SpeciesAttributeIds.GestationTicks, delta) };
                return new SpeciesUpgradeSnapshot(
                    upgrade.Id,
                    upgrade.DisplayName,
                    upgrade.Description,
                    upgrade.TargetSpecies,
                    upgrade.Cost,
                    gestationModifiers,
                    upgrade.PrerequisiteUpgradeIds,
                    upgrade.ExcludedUpgradeIds,
                    upgrade.PopulationToAdd,
                    upgrade.PreContactAvoidanceChanceBonus);
            }
            if (upgrade.Id != SpeciesUpgradeCatalog.LargerMaximumLitterId
                || level != SpeciesUpgradeCatalog.LargerMaximumLitterMaxLevel
                || CurrentRules.LitterMinimum >= 2)
            {
                return upgrade;
            }

            var modifiers = new List<SpeciesUpgradeModifier>(upgrade.Modifiers)
            {
                new SpeciesUpgradeModifier(
                    SpeciesAttributeIds.LitterMinimum,
                    2 - CurrentRules.LitterMinimum),
            };
            return new SpeciesUpgradeSnapshot(
                upgrade.Id,
                upgrade.DisplayName,
                upgrade.Description,
                upgrade.TargetSpecies,
                upgrade.Cost,
                modifiers,
                upgrade.PrerequisiteUpgradeIds,
                upgrade.ExcludedUpgradeIds,
                upgrade.PopulationToAdd,
                upgrade.PreContactAvoidanceChanceBonus);
        }

        public void SetRules(SpeciesRules rules)
        {
            CurrentRules = rules ?? throw new ArgumentNullException(nameof(rules));
        }
    }
}
