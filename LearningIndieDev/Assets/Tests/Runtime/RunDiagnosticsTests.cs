using System;
using NUnit.Framework;

namespace SaltyGame.Tests
{
    public sealed class RunDiagnosticsTests
    {
        static SpeciesUpgradeSnapshot Upgrade(string id)
        {
            return new SpeciesUpgradeSnapshot(id, id, "Test upgrade", SpeciesIds.Herbivore, 0,
                Array.Empty<SpeciesUpgradeModifier>(), preContactAvoidanceChanceBonus: 0.1f);
        }

        [Test]
        public void ReportCapturesBuildRunAndOrderedLoadout()
        {
            var build = new ReleaseBuildIdentity { buildId = "build", sourceRevision = "revision" };
            var first = Upgrade("first");
            var second = Upgrade("second");
            var report = RunDiagnostics.Create(build, "run", "ForestEdge", 10100, "rabbit", true,
                "genome", "rules", new[] { first, second });
            var reversed = RunDiagnostics.Create(build, "run", "ForestEdge", 10100, "rabbit", true,
                "genome", "rules", new[] { second, first });

            Assert.That(report.build.sourceRevision, Is.EqualTo("revision"));
            Assert.That(report.scenario, Is.EqualTo("ForestEdge"));
            Assert.That(report.seed, Is.EqualTo(10100));
            Assert.That(report.species, Is.EqualTo("rabbit"));
            Assert.That(report.simulationDataFingerprint, Is.EqualTo("rules"));
            Assert.That(report.rulesetFingerprint, Is.Not.Empty);
            Assert.That(report.rulesetFingerprint, Is.EqualTo(reversed.rulesetFingerprint));
            Assert.That(report.orderedLoadout[0].id, Is.EqualTo("first"));
            Assert.That(report.orderedLoadout[1].fingerprint, Is.EqualTo(second.Fingerprint));
            Assert.That(report.loadoutFingerprint, Is.Not.EqualTo(reversed.loadoutFingerprint));
        }

        [Test]
        public void RulesFingerprintIncludesExecutionSettings()
        {
            var build = new ReleaseBuildIdentity();
            var options = new SpeciesExperimentalOptions(SpeciesExperimentalOptions.BevExperimentalFeaturesId,
                3, 0.25f, true, true);
            var baseline = RunDiagnostics.Create(build, "run", "ForestEdge", 7, "rabbit", false, "genome", "rules", null);
            var modified = RunDiagnostics.Create(build, "run", "ForestEdge", 7, "rabbit", false, "genome", "rules", null, options);
            var repeated = RunDiagnostics.Create(build, "run", "ForestEdge", 7, "rabbit", false, "genome", "rules", null, options);

            Assert.That(modified.rulesetFingerprint, Is.Not.EqualTo(baseline.rulesetFingerprint));
            Assert.That(modified.rulesetFingerprint, Is.EqualTo(repeated.rulesetFingerprint));
            Assert.That(modified.executionSettings.preContactAvoidanceChance, Is.EqualTo(0.25f));
            Assert.That(modified.executionSettings.foxAttackCooldownTicks, Is.EqualTo(3));
        }

        [Test]
        public void EmptyLoadoutIsRepresentedAndMissingRulesAreRejected()
        {
            var build = new ReleaseBuildIdentity();
            var report = RunDiagnostics.Create(build, "run", null, 7, "rabbit", false, "genome", "rules", null);
            Assert.That(report.scenario, Is.EqualTo("custom"));
            Assert.That(report.orderedLoadout, Is.Empty);
            Assert.That(report.loadoutFingerprint, Is.Not.Empty);
            Assert.Throws<ArgumentException>(() =>
                RunDiagnostics.Create(build, "run", "ForestEdge", 7, "rabbit", false, "genome", "", null));
        }
    }
}
