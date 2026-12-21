using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace SaltyGame
{
    [Serializable]
    public sealed class ReleaseBuildIdentity
    {
        public string buildId;
        public string gameVersion;
        public string sourceRevision;
        public bool sourceDirty;
        public string unityVersion;
        public string rulesFormatVersion;
        public string runFormatVersion;
        public string loadoutFormatVersion;

        public static ReleaseBuildIdentity Load()
        {
            var asset = Resources.Load<TextAsset>("ReleaseBuildIdentity");
            if (asset != null)
            {
                var identity = JsonUtility.FromJson<ReleaseBuildIdentity>(asset.text);
                if (identity != null) return identity;
            }

            return new ReleaseBuildIdentity
            {
                buildId = Application.buildGUID,
                gameVersion = Application.version,
                sourceRevision = "unversioned",
                sourceDirty = true,
                unityVersion = Application.unityVersion,
                rulesFormatVersion = CellularSimDataFingerprint.Version,
                runFormatVersion = CellularSimDataFingerprint.RunVersion,
                loadoutFormatVersion = SpeciesUpgradeLoadoutFingerprint.Version
            };
        }
    }

    [Serializable]
    public sealed class RunDiagnostics
    {
        public const string FormatVersion = "run-diagnostics-v1";

        [Serializable]
        public sealed class ExecutionSettings
        {
            public string featureId;
            public int foxAttackCooldownTicks;
            public float preContactAvoidanceChance;
            public bool coupledSpeciesResponses;
            public bool foxOrdinaryMovementScent;
            public string combatResolutionMode;
            public string attackOpportunityMode;
            public bool stopOnPlayerExtinction;
        }

        [Serializable]
        public sealed class Upgrade
        {
            public string id;
            public string species;
            public string fingerprint;
        }

        public string formatVersion;
        public ReleaseBuildIdentity build;
        public string runId;
        public string scenario;
        public int seed;
        public string species;
        public bool extraStartingFox;
        public string genomeFingerprint;
        public string simulationDataFingerprint;
        public string rulesetFingerprint;
        public ExecutionSettings executionSettings;
        public string loadoutFingerprint;
        public Upgrade[] orderedLoadout;

        public static RunDiagnostics Create(ReleaseBuildIdentity build, string runId, string scenario,
            int seed, string species, bool extraStartingFox, string genomeFingerprint,
            string rulesetFingerprint, IReadOnlyList<SpeciesUpgradeSnapshot> upgrades,
            SpeciesExperimentalOptions options = null,
            SpeciesCombatResolutionMode combatMode = SpeciesCombatResolutionMode.OpposedRoll,
            SpeciesAttackOpportunityMode attackMode = SpeciesAttackOpportunityMode.Natural,
            bool stopOnPlayerExtinction = true)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            if (string.IsNullOrWhiteSpace(rulesetFingerprint))
                throw new ArgumentException("A ruleset fingerprint is required.", nameof(rulesetFingerprint));

            options = options ?? SpeciesExperimentalOptions.None;
            var settings = new ExecutionSettings
            {
                featureId = options.FeatureId,
                foxAttackCooldownTicks = options.FoxAttackCooldownTicks,
                preContactAvoidanceChance = options.PreContactAvoidanceChance,
                coupledSpeciesResponses = options.CoupledSpeciesResponsesEnabled,
                foxOrdinaryMovementScent = options.FoxOrdinaryMovementScentEnabled,
                combatResolutionMode = combatMode.ToString(),
                attackOpportunityMode = attackMode.ToString(),
                stopOnPlayerExtinction = stopOnPlayerExtinction
            };

            upgrades = upgrades ?? Array.Empty<SpeciesUpgradeSnapshot>();
            var loadout = new Upgrade[upgrades.Count];
            for (var i = 0; i < upgrades.Count; i++)
            {
                var upgrade = upgrades[i] ?? throw new ArgumentException("A loadout cannot contain null upgrades.", nameof(upgrades));
                loadout[i] = new Upgrade
                {
                    id = upgrade.Id,
                    species = upgrade.TargetSpecies.Value,
                    fingerprint = upgrade.Fingerprint
                };
            }

            return new RunDiagnostics
            {
                formatVersion = FormatVersion,
                build = build,
                runId = runId,
                scenario = string.IsNullOrWhiteSpace(scenario) ? "custom" : scenario,
                seed = seed,
                species = species,
                extraStartingFox = extraStartingFox,
                genomeFingerprint = genomeFingerprint,
                simulationDataFingerprint = rulesetFingerprint,
                rulesetFingerprint = FingerprintRules(rulesetFingerprint, settings),
                executionSettings = settings,
                loadoutFingerprint = SpeciesUpgradeLoadoutFingerprint.Create(upgrades),
                orderedLoadout = loadout
            };
        }

        static string FingerprintRules(string dataFingerprint, ExecutionSettings settings)
        {
            var source = string.Join("|", new[]
            {
                FormatVersion, dataFingerprint,
                settings.featureId.Length.ToString(CultureInfo.InvariantCulture), settings.featureId,
                settings.foxAttackCooldownTicks.ToString(CultureInfo.InvariantCulture),
                settings.preContactAvoidanceChance.ToString("R", CultureInfo.InvariantCulture),
                settings.coupledSpeciesResponses ? "1" : "0",
                settings.foxOrdinaryMovementScent ? "1" : "0",
                settings.combatResolutionMode, settings.attackOpportunityMode,
                settings.stopOnPlayerExtinction ? "1" : "0"
            });
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(source));
                var result = new StringBuilder(bytes.Length * 2);
                foreach (var value in bytes) result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return result.ToString();
            }
        }

        public static void Export(string runId, string scenario, SpeciesSimulationRunner runner)
        {
            var run = runner?.Run;
            if (run == null || string.IsNullOrWhiteSpace(run.RulesetFingerprint)
                || !Guid.TryParseExact(runId, "N", out _)) return;

            var report = Create(ReleaseBuildIdentity.Load(), runId, scenario, run.Seed,
                run.PlayerSpeciesId.Value, run.ExtraStartingFox, run.ActiveGenomeSnapshot.Fingerprint,
                run.RulesetFingerprint, run.UpgradeLoadout, runner.ExperimentalOptions,
                runner.CombatResolutionMode, runner.AttackOpportunityMode, runner.StopOnPlayerExtinction);
            var json = JsonUtility.ToJson(report, true);
            try
            {
                var directory = Path.Combine(Application.persistentDataPath, "Diagnostics");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "run-" + runId + ".json");
                File.WriteAllText(path, json);
                Debug.Log("Run diagnostics written to " + path);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not write run diagnostics: " + error.Message + "\n" + json);
            }
        }
    }
}
