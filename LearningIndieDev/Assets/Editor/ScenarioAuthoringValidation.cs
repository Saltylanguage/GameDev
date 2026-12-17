using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SaltyGame.EditorTools
{
    internal static class ScenarioAuthoringValidation
    {
        const string ProductionRoot = "Assets/Data/ProductionData/CellularSimulation";
        const string ExamplesRoot = "Assets/Data/TestData/AuthoringExamples";

        public static IReadOnlyList<string> Validate(ScenarioDefinitionAsset scenario)
        {
            var errors = new List<string>();
            var ids = new HashSet<SpeciesId>();
            var entries = scenario.Species ?? Array.Empty<ScenarioDefinitionAsset.SpeciesEntry>();
            if (entries.Count == 0)
                errors.Add(WithAsset(scenario, "Add at least one species to the roster."));

            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                if (entry?.Definition == null)
                {
                    errors.Add(WithAsset(scenario, $"Assign a Species Definition in roster slot {index + 1}."));
                    continue;
                }
                if (!float.IsFinite(entry.StartingProbability) || entry.StartingProbability is < 0f or > 1f)
                    errors.Add(WithAsset(scenario, $"Set Starting Probability between 0 and 1 in roster slot {index + 1}."));
                if (entry.StartingPopulation < 0)
                    errors.Add(WithAsset(scenario, $"Set Starting Population to zero or more in roster slot {index + 1}."));

                try
                {
                    if (!ids.Add(entry.Definition.Id))
                        errors.Add(WithAsset(scenario, $"Species ID '{entry.Definition.Id}' appears twice. Use each species once per roster."));
                    var rules = entry.Definition.CreateRules();
                    if (!float.IsFinite(rules.MovementSpeed))
                        errors.Add(WithAsset(entry.Definition, "Set Movement Speed to a finite number."));
                    entry.Definition.TryCreateAlphaRule(out _);
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or OverflowException)
                {
                    errors.Add(WithAsset(entry.Definition, exception.Message));
                }
            }

            if (errors.Count == 0)
            {
                try
                {
                    scenario.CreateRuntimeData();
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or OverflowException)
                {
                    errors.Add(WithAsset(scenario, exception.Message));
                }
            }
            return errors;
        }

        public static IReadOnlyList<string> BuildErrors()
        {
            var errors = new List<string>(JourneyAuthoringValidation.ProductionErrors());
            var scenarios = AssetDatabase.FindAssets("t:ScenarioDefinitionAsset", new[] { ProductionRoot, ExamplesRoot })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal);
            foreach (var path in scenarios)
            {
                var scenario = AssetDatabase.LoadAssetAtPath<ScenarioDefinitionAsset>(path);
                if (scenario == null)
                    errors.Add($"{path}: Could not load the Scenario Definition asset.");
                else
                    errors.AddRange(Validate(scenario));
            }

            var mutationIds = new HashSet<string>(StringComparer.Ordinal);
            var mutations = AssetDatabase.FindAssets("t:SpeciesUpgradeAsset", new[] { ProductionRoot + "/Upgrades/Production" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal);
            foreach (var path in mutations)
            {
                var asset = AssetDatabase.LoadAssetAtPath<SpeciesUpgradeAsset>(path);
                if (asset == null)
                    errors.Add($"{path}: Could not load the Mutation asset.");
                else if (!asset.TryCreateSnapshot(out var snapshot, out var error))
                    errors.Add(WithAsset(asset, error));
                else if (!mutationIds.Add(asset.UpgradeId.Trim()))
                    errors.Add(WithAsset(asset, $"Mutation ID '{asset.UpgradeId}' is already used. Set a unique ID."));
                else if (string.IsNullOrWhiteSpace(snapshot.Fingerprint))
                    errors.Add(WithAsset(asset, "The Mutation is missing its rules fingerprint."));
            }
            return errors;
        }

        static string WithAsset(Object asset, string message)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            return $"{(string.IsNullOrEmpty(path) ? asset.name : path)}: {message}";
        }

        [MenuItem("Salty Game/Simulation/Validate Authored Content")]
        static void ValidateAuthoredContent()
        {
            var errors = BuildErrors();
            if (errors.Count == 0) Debug.Log("Authored Journey, Mutation, species, and scenario content passed validation.");
            foreach (var error in errors) Debug.LogError(error);
        }
    }
}
