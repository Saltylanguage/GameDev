using System;
using System.IO;
using System.Linq;
using SaltyGame;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SaltyGame.EditorTools
{
    public static class WindowsReleaseBuild
    {
        const string IdentityAsset = "Assets/Resources/ReleaseBuildIdentity.json";

        [Serializable]
        sealed class BuildResultRecord
        {
            public string result;
            public int errors;
            public int warnings;
            public double seconds;
        }

        public static void Build()
        {
            var output = RequiredEnvironment("SALTY_RELEASE_OUTPUT");
            var revision = RequiredEnvironment("SALTY_RELEASE_REVISION");
            var dirty = RequiredEnvironment("SALTY_RELEASE_DIRTY") == "true";
            if (File.Exists(IdentityAsset) || File.Exists(IdentityAsset + ".meta"))
                throw new InvalidOperationException("The generated release identity path is already occupied.");

            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("No enabled build scenes.");
            Directory.CreateDirectory(output);
            Directory.CreateDirectory(Path.Combine(output, "player"));

            var identity = new ReleaseBuildIdentity
            {
                buildId = Guid.NewGuid().ToString("N"),
                gameVersion = PlayerSettings.bundleVersion,
                sourceRevision = revision,
                sourceDirty = dirty,
                unityVersion = Application.unityVersion,
                rulesFormatVersion = CellularSimDataFingerprint.Version,
                runFormatVersion = CellularSimDataFingerprint.RunVersion,
                loadoutFormatVersion = SpeciesUpgradeLoadoutFingerprint.Version
            };
            var json = JsonUtility.ToJson(identity, true);
            File.WriteAllText(Path.Combine(output, "build-identity.json"), json);
            try
            {
                File.WriteAllText(IdentityAsset, json);
                AssetDatabase.ImportAsset(IdentityAsset, ImportAssetOptions.ForceSynchronousImport);
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    target = BuildTarget.StandaloneWindows64,
                    locationPathName = Path.Combine(output, "player", "GalapagOS.exe"),
                    options = BuildOptions.None
                });
                var result = new BuildResultRecord
                {
                    result = report.summary.result.ToString(),
                    errors = report.summary.totalErrors,
                    warnings = report.summary.totalWarnings,
                    seconds = report.summary.totalTime.TotalSeconds
                };
                File.WriteAllText(Path.Combine(output, "build-result.json"), JsonUtility.ToJson(result, true));
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException("Windows build failed: " + report.summary.result);
            }
            finally
            {
                if (File.Exists(IdentityAsset)) AssetDatabase.DeleteAsset(IdentityAsset);
            }
        }

        static string RequiredEnvironment(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException("Missing " + name);
            return value;
        }
    }
}
