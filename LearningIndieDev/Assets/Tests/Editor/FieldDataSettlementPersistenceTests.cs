using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SaltyGame.Tests
{
    [TestFixture]
    [Category("Simulation")]
    public sealed class FieldDataSettlementPersistenceTests
    {
        sealed class Storage : IProfileSessionStorage
        {
            public Dictionary<string, string> Cached = new Dictionary<string, string>();
            public Dictionary<string, string> Durable = new Dictionary<string, string>();
            public readonly List<string> Writes = new List<string>();
            public int SaveCalls;
            public int FailOnSave = -1;
            public bool PersistThenThrow;
            public bool HasKey(string key) => Cached.ContainsKey(key);
            public string GetString(string key) => Cached.TryGetValue(key, out var value) ? value : string.Empty;
            public void SetString(string key, string value) => Cached[key] = value;
            public void DeleteKey(string key) => Cached.Remove(key);
            public void Save()
            {
                SaveCalls++;
                Writes.Add(GetString(Helper_ProfileSession.StoreKey));
                if (SaveCalls == FailOnSave)
                {
                    if (PersistThenThrow) Durable = new Dictionary<string, string>(Cached);
                    throw new IOException("Simulated profile storage failure.");
                }
                Durable = new Dictionary<string, string>(Cached);
            }
            public Storage Restart() => new Storage
            {
                Cached = new Dictionary<string, string>(Durable),
                Durable = new Dictionary<string, string>(Durable),
            };
        }

        readonly List<GameObject> objects = new List<GameObject>();
        readonly SpeciesId rabbit = new SpeciesId("rabbit");
        Storage storage;
        Helper_ProfileSession session;
        string profileId;

        [SetUp]
        public void SetUp()
        {
            storage = new Storage();
            session = NewSession(storage);
            profileId = session.CreateProfile("Settlement fixture").ProfileId;
            session.AddRabbitData(7);
            session.AddResearchData(40);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out var error), Is.True, error);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var instance in objects) Object.DestroyImmediate(instance);
            objects.Clear();
        }

        Helper_ProfileSession NewSession(Storage source)
        {
            var instance = new GameObject("Isolated settlement persistence");
            instance.SetActive(false);
            objects.Add(instance);
            var result = instance.AddComponent<Helper_ProfileSession>();
            result.InitializeStorage(source);
            result.SetPlaytimeTracking(false);
            return result;
        }

        bool Settle(string id, out FieldDataSettlementReceipt receipt, out string error,
            long leftover = 100, int level = 1, FieldDataJourneyFlowState state = FieldDataJourneyFlowState.Succeeded)
        {
            return session.TrySettleFieldDataJourney(profileId, id, state, rabbit, leftover, level, out receipt, out error);
        }

        [TestCase(60, 6)]
        [TestCase(80, 8)]
        public void BaseConversionPaysFromTheFinalWallet(long fieldData, long rabbitData)
        {
            var baseProfile = session.CreateProfile("Base conversion");
            Assert.That(session.TrySettleFieldDataJourney(baseProfile.ProfileId, "base-wallet",
                FieldDataJourneyFlowState.Succeeded, rabbit, fieldData, out var receipt, out var error), Is.True, error);
            Assert.That(receipt.LeftoverFieldData, Is.EqualTo(fieldData));
            Assert.That(receipt.SpeciesDataDeposit, Is.EqualTo(rabbitData));
            Assert.That(receipt.ResearchDataBonus, Is.EqualTo(10));
        }

        [Test]
        public void VersionNineRabbitRenamePreservesWalletGenomeAndSettlement()
        {
            StartNodes(30);
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.True, error);
            Assert.That(Settle("before-rename", out _, out error), Is.True, error);
            var balance = session.Current.RabbitData;
            var legacy = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            legacy["version"] = 9;
            var profile = legacy["profiles"][0];
            profile["unlockedSpeciesIds"][0] = "hare";
            ((JArray)profile["unlockedGenomeSpeciesIds"]).First(id => (string)id == "rabbit").Replace("hare");
            profile["speciesDataWallets"][0]["speciesId"] = "hare";
            profile["settlementReceipts"][0]["speciesId"] = "hare";
            var genome = profile["genomeProfiles"][0];
            genome["speciesId"] = "hare";
            genome["unlockedNodeIds"][0] = "hare.guarded-burrow";
            genome["activeNodeIds"][0] = "hare.guarded-burrow";
            var raw = legacy.ToString();
            storage.SetString(Helper_ProfileSession.StoreKey, raw);
            storage.Save();

            session.Reload();
            Assert.That(session.Current.HasLoadedProfile, Is.True, session.LoadWarning);
            Assert.That(session.Current.RabbitData, Is.EqualTo(balance));
            Assert.That(session.Current.UnlockedSpeciesIds, Does.Contain(rabbit));
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var migrated), Is.True);
            Assert.That(migrated.IsNodeActive("rabbit.guarded-burrow"), Is.True);
            Assert.That(session.Current.SettlementReceipts.Single().SelectedSpeciesId, Is.EqualTo(rabbit));
            Assert.That(Settle("before-rename", out _, out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(balance));
            var saved = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            Assert.That((int)saved["version"], Is.EqualTo(10));
            Assert.That((string)saved["migrationSourceJson"], Is.EqualTo(raw));
        }

        [Test]
        public void DepositsAndReceiptShareOneSavedSnapshotAndRepeatedIdNeverWritesOrPaysAgain()
        {
            var start = storage.Writes.Count;
            Assert.That(Settle("success-1", out var receipt, out var error), Is.True, error);
            AssertPaid(session, 18, 40, 1);
            Assert.That(session.Current.PendingSettlement, Is.Null);
            Assert.That(storage.Writes.Count - start, Is.EqualTo(2));
            var pending = JObject.Parse(storage.Writes[start])["profiles"][0];
            Assert.That((long)pending["researchData"], Is.EqualTo(30));
            Assert.That((long)pending["speciesDataWallets"][0]["balance"], Is.EqualTo(7));
            Assert.That(pending["settlementReceipts"].Count(), Is.Zero);
            Assert.That((string)pending["pendingSettlement"]["journeyId"], Is.EqualTo("success-1"));
            var paid = JObject.Parse(storage.Writes[start + 1])["profiles"][0];
            Assert.That((long)paid["researchData"], Is.EqualTo(40));
            Assert.That((long)paid["speciesDataWallets"][0]["balance"], Is.EqualTo(18));
            Assert.That(paid["settlementReceipts"].Count(), Is.EqualTo(1));
            Assert.That(paid["pendingSettlement"].Type, Is.EqualTo(JTokenType.Null));
            var writes = storage.SaveCalls;
            Assert.That(Settle("success-1", out var prior, out error, 999, 3), Is.True, error);
            Assert.That(prior, Is.SameAs(receipt));
            Assert.That(storage.SaveCalls, Is.EqualTo(writes));
            AssertPaid(session, 18, 40, 1);
            Assert.That(Settle("success-2", out _, out error, 0, 1), Is.True, error);
            AssertPaid(session, 18, 50, 2);
        }

        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(2, true)]
        public void SaveFailureNeverPublishesPaidBalancesAndRetryUsesFrozenSuccess(int failingWrite, bool persistThenThrow)
        {
            storage.FailOnSave = storage.SaveCalls + failingWrite;
            storage.PersistThenThrow = persistThenThrow;
            var publishedPaid = false;
            session.SnapshotChanged += value => publishedPaid |= value.SettlementReceipts.Count > 0;
            Assert.That(Settle("retry", out var receipt, out var error), Is.False);
            Assert.That(receipt, Is.Null);
            StringAssert.Contains("pending", error);
            AssertPaid(session, 7, 30, 0);
            Assert.That(publishedPaid, Is.False);
            Assert.That(session.Current.PendingSettlement.JourneyId, Is.EqualTo("retry"));
            Assert.That(Settle("different", out _, out _), Is.False);
            storage.FailOnSave = -1;
            Assert.That(Settle("retry", out receipt, out error, 9999, 3), Is.True, error);
            Assert.That(receipt.LeftoverFieldData, Is.EqualTo(100));
            Assert.That(receipt.ConversionResearchLevel, Is.EqualTo(1));
            AssertPaid(session, 18, 40, 1);
        }

        [Test]
        public void VersionEightKeepsItsExplicitPopulationReservesRankDuringMigration()
        {
            StartNodes(400);
            PurchasePopulationReservesPath();
            for (var rank = 2; rank <= 5; rank++)
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.warren-network", out var error), Is.True, error);
            var balance = session.Current.RabbitData;
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["version"] = 8;
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.PopulationReservesRank, Is.EqualTo(5));
            Assert.That(genome.CapacityUsed, Is.EqualTo(8));
            Assert.That(session.Current.RabbitData, Is.EqualTo(balance));
            Assert.That((int)JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey))["version"], Is.EqualTo(10));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RestartAfterUncertainFinalSaveFindsEitherPendingOrPaidAndStillPaysOnce(bool persisted)
        {
            storage.FailOnSave = storage.SaveCalls + 2;
            storage.PersistThenThrow = persisted;
            Assert.That(Settle("restart", out _, out _), Is.False);
            var rebootStorage = storage.Restart();
            var reboot = NewSession(rebootStorage);
            Assert.That(reboot.Current.ProfileId, Is.EqualTo(profileId));
            if (!persisted)
            {
                AssertPaid(reboot, 7, 30, 0);
                Assert.That(reboot.Current.PendingSettlement.JourneyId, Is.EqualTo("restart"));
                Assert.That(reboot.TryRetryPendingFieldDataSettlement(profileId, out _, out var retryError), Is.True, retryError);
            }
            Assert.That(reboot.TrySettleFieldDataJourney(profileId, "restart", FieldDataJourneyFlowState.Succeeded,
                rabbit, 999, 3, out var receipt, out var error), Is.True, error);
            Assert.That(receipt.LeftoverFieldData, Is.EqualTo(100));
            AssertPaid(reboot, 18, 40, 1);
        }

        [Test]
        public void ReloadCannotDiscardTheFirstUnpersistedSuccessWhileStorageStillFails()
        {
            storage.FailOnSave = storage.SaveCalls + 1;
            Assert.That(Settle("pending", out _, out _), Is.False);
            storage.FailOnSave = storage.SaveCalls + 1;
            session.Reload();
            Assert.That(session.Current.PendingSettlement.JourneyId, Is.EqualTo("pending"));
            AssertPaid(session, 7, 30, 0);
            Assert.That(session.LoadWarning, Is.Not.Empty);
            storage.FailOnSave = -1;
            Assert.That(session.TryRetryPendingFieldDataSettlement(profileId, out _, out var error), Is.True, error);
            session.Reload();
            AssertPaid(session, 18, 40, 1);
        }

        [Test]
        public void IdentityIsScopedToItsProfileAndSwitchingProfilesCannotReceiveAnotherProfilesDeposit()
        {
            var otherId = session.CreateProfile("Other").ProfileId;
            Assert.That(Settle("shared-id", out _, out _), Is.False);
            Assert.That(session.SelectProfile(profileId), Is.True);
            Assert.That(Settle("shared-id", out _, out var error), Is.True, error);
            Assert.That(session.SelectProfile(otherId), Is.True);
            Assert.That(session.Current.SettlementReceipts, Is.Empty);
            Assert.That(session.TrySettleFieldDataJourney(otherId, "shared-id", FieldDataJourneyFlowState.Succeeded,
                rabbit, 0, 0, out _, out error), Is.True, error);
            AssertPaid(session, 0, 10, 1);
            Assert.That(session.SelectProfile(profileId), Is.True);
            AssertPaid(session, 18, 40, 1);
        }

        [Test]
        public void PendingNotificationReentryAndProfileSwitchCannotPayTheWrongProfile()
        {
            var otherId = session.CreateProfile("Other").ProfileId;
            session.SelectProfile(profileId);
            var reentered = true;
            session.SnapshotChanged += value =>
            {
                if (value.PendingSettlement == null) return;
                reentered = Settle("reentry", out _, out _);
                session.SelectProfile(otherId);
            };
            Assert.That(Settle("reentry", out _, out var error), Is.False);
            StringAssert.Contains("profile changed", error);
            Assert.That(reentered, Is.False);
            AssertPaid(session, 0, 0, 0);
        }

        [TestCase(FieldDataJourneyFlowState.Failed, 100L, 1)]
        [TestCase(FieldDataJourneyFlowState.Running, 100L, 1)]
        [TestCase(FieldDataJourneyFlowState.Succeeded, -1L, 1)]
        [TestCase(FieldDataJourneyFlowState.Succeeded, 100L, 4)]
        public void RejectedJourneysDoNotWriteOrChangeAnyPermanentState(FieldDataJourneyFlowState state, long fd, int level)
        {
            var writes = storage.SaveCalls;
            Assert.That(Settle("rejected", out var receipt, out _, fd, level, state), Is.False);
            Assert.That(receipt, Is.Null);
            Assert.That(session.Current.PendingSettlement, Is.Null);
            Assert.That(storage.SaveCalls, Is.EqualTo(writes));
            AssertPaid(session, 7, 30, 0);
        }

        [Test]
        public void LegacyCompletionCannotBePaidAgainAndReceiptHistorySurvivesEveryProfileCopy()
        {
            session.RecordSuccessfulJourney("legacy");
            Assert.That(Settle("legacy", out _, out _), Is.False);
            Assert.That(Settle("receipt", out var receipt, out var error), Is.True, error);
            var snapshot = session.Current;
            var copies = new[] { snapshot.WithLoaded(false), snapshot.WithCurrency(999), snapshot.WithTime(5, 10),
                snapshot.WithUnlockedSpecies(new SpeciesId("fox")), snapshot.WithUnlockedGenome(rabbit),
                snapshot.WithUnlockedFeature("test"), snapshot.WithGenomeProfile(new SpeciesGenomeProfile(rabbit)),
                snapshot.WithGenomeEconomy(snapshot.RabbitData, snapshot.ResearchData, snapshot.CompletedRuns) };
            foreach (var copy in copies)
            {
                Assert.That(copy.SettlementReceipts.Single(), Is.SameAs(receipt));
                Assert.That(copy.ConversionResearchLevel, Is.EqualTo(1));
            }
            session.Reload();
            Assert.That(session.Current.SettlementReceipts.Single().SpeciesDataAfter, Is.EqualTo(receipt.SpeciesDataAfter));
        }

        [TestCase("missing")]
        [TestCase("duplicate")]
        [TestCase("arithmetic")]
        [TestCase("version")]
        [TestCase("pending")]
        public void CorruptedJournalIsPreservedAndRejectedRatherThanLosingDuplicateProtection(string corruption)
        {
            Assert.That(Settle("safe", out _, out var error), Is.True, error);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            var profile = json["profiles"][0];
            if (corruption == "missing") ((JObject)profile).Remove("settlementReceipts");
            if (corruption == "duplicate") ((JArray)profile["settlementReceipts"]).Add(profile["settlementReceipts"][0].DeepClone());
            if (corruption == "arithmetic") profile["settlementReceipts"][0]["speciesDataAfter"] = 900;
            if (corruption == "version") profile["settlementReceipts"][0]["definitionVersion"] = "unknown-version";
            if (corruption == "pending") profile["pendingSettlement"] = new JObject { ["journeyId"] = "safe", ["speciesId"] = "rabbit" };
            var original = json.ToString();
            storage.SetString(Helper_ProfileSession.StoreKey, original);
            storage.SetString(Helper_ProfileSession.RecoveryStoreKey, "existing recovery");
            session.Reload();
            Assert.That(session.HasProfiles, Is.False);
            Assert.That(session.LoadWarning, Is.Not.Empty);
            Assert.That(storage.GetString(Helper_ProfileSession.StoreKey), Is.EqualTo(original));
            Assert.That(storage.GetString(Helper_ProfileSession.RecoveryStoreKey), Is.EqualTo("existing recovery"));
            session.CreateProfile("Recovered");
            StringAssert.Contains("migrationSourceJson", storage.GetString(Helper_ProfileSession.StoreKey));
            Assert.That((string)JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey))["migrationSourceJson"], Is.EqualTo(original));
        }

        [Test]
        public void PendingSettlementPreservesOtherWalletsAndUsesCurrentBalancesWithoutChangingItsFrozenAward()
        {
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            ((JArray)json["profiles"][0]["speciesDataWallets"]).Add(new JObject { ["speciesId"] = "fox", ["balance"] = 400 });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            session.Reload();
            storage.FailOnSave = storage.SaveCalls + 2;
            Assert.That(Settle("pending-change", out _, out _), Is.False);
            storage.FailOnSave = -1;
            session.AddResearchData(5);
            session.AddRabbitData(2);
            Assert.That(session.Current.PendingSettlement.LeftoverFieldData, Is.EqualTo(100));
            Assert.That(session.TryRetryPendingFieldDataSettlement(profileId, out var receipt, out var error), Is.True, error);
            Assert.That(receipt.SpeciesDataBefore, Is.EqualTo(9));
            Assert.That(receipt.SpeciesDataDeposit, Is.EqualTo(11));
            AssertPaid(session, 20, 45, 1);
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.EqualTo(400));
            session.Reload();
            AssertPaid(session, 20, 45, 1);
        }

        [Test]
        public void MissingIdentityUnsupportedSpeciesAndOverflowDoNotStartATransaction()
        {
            var saves = storage.SaveCalls;
            foreach (var id in new[] { null, "", " " })
                Assert.That(Settle(id, out _, out _), Is.False);
            Assert.That(session.TrySettleFieldDataJourney(profileId, "unsupported", FieldDataJourneyFlowState.Succeeded,
                new SpeciesId("fox"), 100, 1, out _, out _), Is.False);
            session.AddResearchData(long.MaxValue - session.Current.ResearchData);
            saves++;
            Assert.That(Settle("overflow", out _, out _), Is.False);
            Assert.That(session.Current.PendingSettlement, Is.Null);
            Assert.That(session.Current.SettlementReceipts, Is.Empty);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(session.Current.RabbitData, Is.EqualTo(7));
        }

        [Test]
        public void VersionFourMigrationPreservesWalletsHistoryAndTheEarlierRawMigrationArchive()
        {
            const string old = "{\"version\":4,\"profiles\":[{\"id\":\"old\",\"name\":\"Old\",\"researchData\":20,\"speciesDataWallets\":[{\"speciesId\":\"rabbit\",\"balance\":7}],\"completedRuns\":1,\"completedRunIds\":[\"legacy\"]}],\"lastLoadedProfileId\":\"old\",\"migrationSourceJson\":\"earlier raw save\"}";
            storage.SetString(Helper_ProfileSession.StoreKey, old);
            session.Reload();
            AssertPaid(session, 7, 20, 0);
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(1));
            Assert.That(session.Current.CompletedRunIds.Single(), Is.EqualTo("legacy"));
            Assert.That((int)JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey))["version"], Is.EqualTo(10));
            Assert.That((string)JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey))["migrationSourceJson"], Is.EqualTo("earlier raw save"));
        }

        [Test]
        public void ProcessReloadCheckpoint()
        {
            var phase = Environment.GetEnvironmentVariable("FD2_SETTLEMENT_RELOAD_PHASE");
            var path = Environment.GetEnvironmentVariable("FD2_SETTLEMENT_RELOAD_PATH");
            if (phase == "read")
            {
                storage.SetString(Helper_ProfileSession.StoreKey, File.ReadAllText(path));
                storage.Save();
                session.Reload();
                profileId = session.Current.ProfileId;
                var saves = storage.SaveCalls;
                Assert.That(Settle("process-reload", out var prior, out var readError, 9999, 3), Is.True, readError);
                Assert.That(prior.LeftoverFieldData, Is.EqualTo(100));
                AssertPaid(session, 18, 40, 1);
                Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
                Assert.That(storage.SaveCalls, Is.EqualTo(saves));
                return;
            }
            Assert.That(Settle("process-reload", out _, out var error), Is.True, error);
            if (phase == "write") File.WriteAllText(path, storage.Durable[Helper_ProfileSession.StoreKey]);
            var reopened = NewSession(storage.Restart());
            AssertPaid(reopened, 18, 40, 1);
        }

        void StartResearch(long balance, int level = 0)
        {
            storage = new Storage();
            session = NewSession(storage);
            profileId = session.CreateProfile("Conversion research fixture").ProfileId;
            session.AddRabbitData(7);
            var earlierCosts = level == 0 ? 0 : level == 1 ? 10 : level == 2 ? 30 : 60;
            session.AddResearchData(balance + earlierCosts);
            for (var current = 0; current < level; current++)
                Assert.That(session.TryPurchaseConversionResearch(profileId, current, out var error), Is.True, error);
        }

        [TestCase(0, 0L, false, 0L)]
        [TestCase(0, 9L, false, 0L)]
        [TestCase(0, 10L, true, 10L)]
        [TestCase(0, 11L, true, 10L)]
        [TestCase(1, 19L, false, 0L)]
        [TestCase(1, 20L, true, 20L)]
        [TestCase(2, 29L, false, 0L)]
        [TestCase(2, 30L, true, 30L)]
        [TestCase(3, 100L, false, 0L)]
        public void ResearchChargesTheApprovedPriceAndPersistsLevelAndDeductionTogether(int level, long balance, bool succeeds, long price)
        {
            StartResearch(balance, level);
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseConversionResearch(profileId, level, out var error), Is.EqualTo(succeeds), error);
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(level + (succeeds ? 1 : 0)));
            Assert.That(session.Current.ResearchData, Is.EqualTo(balance - price));
            Assert.That(session.Current.RabbitData, Is.EqualTo(7));
            Assert.That(session.Current.SettlementReceipts, Is.Empty);
            Assert.That(session.Current.CompletedRuns, Is.Zero);
            Assert.That(storage.SaveCalls - saves, Is.EqualTo(succeeds ? 1 : 0));
            if (succeeds)
            {
                var saved = JObject.Parse(storage.Writes.Last())["profiles"][0];
                Assert.That((int)saved["conversionResearchLevel"], Is.EqualTo(level + 1));
                Assert.That((long)saved["researchData"], Is.EqualTo(balance - price));
            }
            var reboot = NewSession(storage.Restart());
            Assert.That(reboot.Current.ConversionResearchLevel, Is.EqualTo(session.Current.ConversionResearchLevel));
            Assert.That(reboot.Current.ResearchData, Is.EqualTo(balance - price));
        }

        [Test]
        public void ResearchRejectsStaleCallbacksWrongProfilesAndReentrantRequestsWithoutAnotherCharge()
        {
            StartResearch(60);
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseConversionResearch("another-profile", 0, out _), Is.False);
            Assert.That(session.TryPurchaseConversionResearch(profileId, -1, out _), Is.False);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 1, out _), Is.False);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            var reentered = true;
            session.SnapshotChanged += value => reentered = session.TryPurchaseConversionResearch(profileId,
                value.ConversionResearchLevel, out _);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out var error), Is.True, error);
            Assert.That(reentered, Is.False);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out _), Is.False);
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.ResearchData, Is.EqualTo(50));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves + 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ResearchFailurePublishesNoPurchaseAndInMemoryRetryChargesOnce(bool persistThenThrow)
        {
            StartResearch(60);
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persistThenThrow;
            var published = false;
            session.SnapshotChanged += _ => published = true;
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out var error), Is.False);
            StringAssert.Contains("could not be saved", error);
            Assert.That(published, Is.False);
            Assert.That(session.Current.ConversionResearchLevel, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.EqualTo(60));
            storage.FailOnSave = -1;
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out error), Is.True, error);
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.ResearchData, Is.EqualTo(50));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ResearchRestartAfterAnUncertainSaveCannotBuyTheSameLevelTwice(bool persisted)
        {
            StartResearch(60);
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persisted;
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out _), Is.False);
            var rebootStorage = storage.Restart();
            var reboot = NewSession(rebootStorage);
            Assert.That(reboot.TryPurchaseConversionResearch(profileId, 0, out _), Is.EqualTo(!persisted));
            Assert.That(reboot.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(reboot.Current.ResearchData, Is.EqualTo(50));
            var saves = rebootStorage.SaveCalls;
            Assert.That(reboot.TryPurchaseConversionResearch(profileId, 0, out _), Is.False);
            Assert.That(rebootStorage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void ResearchOnlyAffectsFutureSettlementsAndNeverRepricesPendingOrCompletedReceipts()
        {
            StartResearch(1000);
            Assert.That(session.TrySettleFieldDataJourney(profileId, "before-research", FieldDataJourneyFlowState.Succeeded,
                rabbit, 1000, out var original, out var error), Is.True, error);
            Assert.That(original.ConversionResearchLevel, Is.Zero);
            Assert.That(original.SpeciesDataDeposit, Is.EqualTo(100));
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out error), Is.True, error);
            storage.FailOnSave = storage.SaveCalls + 2;
            Assert.That(session.TrySettleFieldDataJourney(profileId, "pending-at-one", FieldDataJourneyFlowState.Succeeded,
                rabbit, 1000, out _, out _), Is.False);
            storage.FailOnSave = -1;
            Assert.That(session.TryPurchaseConversionResearch(profileId, 1, out error), Is.True, error);
            Assert.That(session.Current.PendingSettlement.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.TryRetryPendingFieldDataSettlement(profileId, out var pending, out error), Is.True, error);
            Assert.That(pending.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(pending.SpeciesDataDeposit, Is.EqualTo(110));
            Assert.That(session.TrySettleFieldDataJourney(profileId, "after-research", FieldDataJourneyFlowState.Succeeded,
                rabbit, 1000, out var after, out error), Is.True, error);
            Assert.That(after.ConversionResearchLevel, Is.EqualTo(2));
            Assert.That(after.SpeciesDataDeposit, Is.EqualTo(121));
            Assert.That(session.Current.RabbitData, Is.EqualTo(338));
            Assert.That(session.Current.ResearchData, Is.EqualTo(1000));
            session.Reload();
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(2));
            Assert.That(session.Current.SettlementReceipts[0].ConversionResearchLevel, Is.Zero);
            Assert.That(session.Current.SettlementReceipts[0].SpeciesDataDeposit, Is.EqualTo(100));
            Assert.That(session.Current.SettlementReceipts[1].SpeciesDataDeposit, Is.EqualTo(110));
            Assert.That(session.TrySettleFieldDataJourney(profileId, "before-research", FieldDataJourneyFlowState.Succeeded,
                rabbit, 9999, out var prior, out error), Is.True, error);
            Assert.That(prior.SpeciesDataDeposit, Is.EqualTo(100));
        }

        [Test]
        public void ResearchIsSharedWithinOneProfileAndNeverChargesASpeciesWalletOrAnotherProfile()
        {
            StartResearch(60);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            ((JArray)json["profiles"][0]["speciesDataWallets"]).Add(new JObject { ["speciesId"] = "fox", ["balance"] = 400 });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            session.Reload();
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out var error), Is.True, error);
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.EqualTo(400));
            Assert.That(session.Current.RabbitData, Is.EqualTo(7));
            var other = session.CreateProfile("Independent research").ProfileId;
            Assert.That(session.Current.ConversionResearchLevel, Is.Zero);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 1, out _), Is.False);
            session.SelectProfile(profileId);
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.ResearchData, Is.EqualTo(50));
        }

        [Test]
        public void ResearchSettlementCannotClaimAnUnpurchasedLevel()
        {
            StartResearch(100);
            var saves = storage.SaveCalls;
            Assert.That(session.TrySettleFieldDataJourney(profileId, "spoofed", FieldDataJourneyFlowState.Succeeded,
                rabbit, 100, 3, out _, out _), Is.False);
            Assert.That(session.Current.PendingSettlement, Is.Null);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(session.TrySettleFieldDataJourney(profileId, "legitimate", FieldDataJourneyFlowState.Succeeded,
                rabbit, 100, out var receipt, out var error), Is.True, error);
            Assert.That(receipt.ConversionResearchLevel, Is.Zero);
            Assert.That(receipt.SpeciesDataDeposit, Is.EqualTo(10));
        }

        [TestCase(-1)]
        [TestCase(4)]
        public void ResearchSnapshotRejectsOutOfRangeLevels(int level)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ProfileSessionSnapshot(true, "id", "Invalid research",
                conversionResearchLevel: level));
        }

        [TestCase("missing")]
        [TestCase("null")]
        [TestCase("negative")]
        [TestCase("over-cap")]
        public void ResearchCorruptLevelIsPreservedForRecoveryInsteadOfResettingPurchases(string corruption)
        {
            StartResearch(60);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            var profile = (JObject)json["profiles"][0];
            if (corruption == "missing") profile.Remove("conversionResearchLevel");
            if (corruption == "null") profile["conversionResearchLevel"] = null;
            if (corruption == "negative") profile["conversionResearchLevel"] = -1;
            if (corruption == "over-cap") profile["conversionResearchLevel"] = 4;
            var original = json.ToString();
            storage.SetString(Helper_ProfileSession.StoreKey, original);
            storage.SetString(Helper_ProfileSession.RecoveryStoreKey, "prior recovery");
            session.Reload();
            Assert.That(session.HasProfiles, Is.False);
            Assert.That(session.LoadWarning, Is.Not.Empty);
            Assert.That(storage.GetString(Helper_ProfileSession.StoreKey), Is.EqualTo(original));
            Assert.That(storage.GetString(Helper_ProfileSession.RecoveryStoreKey), Is.EqualTo("prior recovery"));
        }

        [Test]
        public void ResearchVersionFiveMigrationDefaultsToZeroWithoutChangingAnOldReceipt()
        {
            Assert.That(Settle("old-receipt", out _, out var error), Is.True, error);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["version"] = 5;
            ((JObject)json["profiles"][0]).Remove("conversionResearchLevel");
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            session.Reload();
            Assert.That(session.Current.ConversionResearchLevel, Is.Zero);
            Assert.That(session.Current.SettlementReceipts.Single().ConversionResearchLevel, Is.EqualTo(1));
            AssertPaid(session, 18, 40, 1);
            Assert.That(session.TrySettleFieldDataJourney(profileId, "old-receipt", FieldDataJourneyFlowState.Succeeded,
                rabbit, 9999, out var prior, out error), Is.True, error);
            Assert.That(prior.SpeciesDataDeposit, Is.EqualTo(11));
            AssertPaid(session, 18, 40, 1);
        }

        [Test]
        public void ResearchProcessReloadCheckpoint()
        {
            var phase = Environment.GetEnvironmentVariable("FD2_RESEARCH_RELOAD_PHASE");
            var path = Environment.GetEnvironmentVariable("FD2_RESEARCH_RELOAD_PATH");
            if (phase == "read")
            {
                storage.SetString(Helper_ProfileSession.StoreKey, File.ReadAllText(path));
                storage.Save();
                session.Reload();
                profileId = session.Current.ProfileId;
                Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
                Assert.That(session.Current.ResearchData, Is.EqualTo(50));
                var saves = storage.SaveCalls;
                Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out _), Is.False);
                Assert.That(storage.SaveCalls, Is.EqualTo(saves));
                Assert.That(session.TryPurchaseConversionResearch(profileId, 1, out var error), Is.True, error);
                Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(2));
                Assert.That(session.Current.ResearchData, Is.EqualTo(30));
                return;
            }
            StartResearch(60);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 0, out var writeError), Is.True, writeError);
            if (phase == "write") File.WriteAllText(path, storage.Durable[Helper_ProfileSession.StoreKey]);
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(50));
        }

        void StartLicense(long rabbitData, long foxData = 400, bool includeRabbitWallet = true)
        {
            StartResearch(30, 1);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            var wallets = (JArray)json["profiles"][0]["speciesDataWallets"];
            wallets.Clear();
            if (includeRabbitWallet) wallets.Add(new JObject { ["speciesId"] = "rabbit", ["balance"] = rabbitData });
            wallets.Add(new JObject { ["speciesId"] = "fox", ["balance"] = foxData });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            session.UnlockGenome(new SpeciesId("fox"));
        }

        [TestCase(0L, false, 0L)]
        [TestCase(9L, false, 9L)]
        [TestCase(10L, true, 0L)]
        [TestCase(11L, true, 1L)]
        [TestCase(long.MaxValue, true, long.MaxValue - 10)]
        public void RabbitLicenseChargesExactlyTenOnceAndGrantsAccessWithoutNodeEffects(long before, bool succeeds, long after)
        {
            StartLicense(before);
            var saves = storage.SaveCalls;
            var fingerprint = session.Current.CreateGenomeSnapshot().Fingerprint;
            Assert.That(session.Current.GeneLabUnlocked, Is.False);
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out var error), Is.EqualTo(succeeds), error);
            Assert.That(session.Current.UnlockedGenomeSpeciesIds.Contains(rabbit), Is.EqualTo(succeeds));
            Assert.That(session.Current.UnlockedGenomeSpeciesIds.Contains(new SpeciesId("fox")), Is.True);
            Assert.That(session.Current.RabbitData, Is.EqualTo(after));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.EqualTo(400));
            Assert.That(session.Current.ResearchData, Is.EqualTo(30));
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.CreateGenomeSnapshot().Fingerprint, Is.EqualTo(fingerprint));
            Assert.That(session.Current.GenomeProfiles, Is.Empty);
            Assert.That(session.Current.CompletedRuns, Is.Zero);
            Assert.That(storage.SaveCalls - saves, Is.EqualTo(succeeds ? 1 : 0));
            if (succeeds)
            {
                var saved = JObject.Parse(storage.Writes.Last())["profiles"][0];
                Assert.That(saved["unlockedGenomeSpeciesIds"].Values<string>(), Does.Contain("rabbit"));
                Assert.That((long)saved["speciesDataWallets"][0]["balance"], Is.EqualTo(after));
                saves = storage.SaveCalls;
                Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.False);
                Assert.That(storage.SaveCalls, Is.EqualTo(saves));
                var reopened = NewSession(storage.Restart());
                Assert.That(reopened.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
                Assert.That(reopened.Current.RabbitData, Is.EqualTo(after));
                Assert.That(reopened.Current.GenomeProfiles, Is.Empty);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitLicenseCannotBeFundedByOtherSpeciesOrResearchData(bool includeRabbitWallet)
        {
            StartLicense(0, long.MaxValue, includeRabbitWallet);
            session.AddResearchData(long.MaxValue - session.Current.ResearchData);
            var original = storage.GetString(Helper_ProfileSession.StoreKey);
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out var error), Is.False);
            StringAssert.Contains("Rabbit Data", error);
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Has.No.Member(rabbit));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.EqualTo(long.MaxValue));
            Assert.That(session.Current.ResearchData, Is.EqualTo(long.MaxValue));
            Assert.That(storage.GetString(Helper_ProfileSession.StoreKey), Is.EqualTo(original));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitLicenseFailurePublishesNoUnlockAndRetryChargesOnce(bool persistThenThrow)
        {
            StartLicense(10);
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persistThenThrow;
            var notified = false;
            session.SnapshotChanged += _ => notified = true;
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out var error), Is.False);
            StringAssert.Contains("could not be saved", error);
            Assert.That(notified, Is.False);
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Has.No.Member(rabbit));
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            storage.FailOnSave = -1;
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out error), Is.True, error);
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
            Assert.That(session.Current.RabbitData, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitLicenseRestartAfterUncertainSaveCannotPayTwice(bool persisted)
        {
            StartLicense(10);
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persisted;
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.False);
            var rebootStorage = storage.Restart();
            var reboot = NewSession(rebootStorage);
            Assert.That(reboot.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.EqualTo(!persisted));
            Assert.That(reboot.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
            Assert.That(reboot.Current.RabbitData, Is.Zero);
            var saves = rebootStorage.SaveCalls;
            Assert.That(reboot.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.False);
            Assert.That(rebootStorage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void RabbitLicenseRequiresItsLoadedProfileAndRejectsReentry()
        {
            StartLicense(10);
            var originalId = profileId;
            var otherId = session.CreateProfile("Other license owner").ProfileId;
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeLicense(originalId, out _), Is.False);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            session.SelectProfile(originalId);
            var reentered = true;
            session.SnapshotChanged += snapshot => reentered = session.TryPurchaseRabbitGenomeLicense(originalId, out _);
            Assert.That(session.TryPurchaseRabbitGenomeLicense(originalId, out var error), Is.True, error);
            Assert.That(reentered, Is.False);
            session.SelectProfile(otherId);
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Has.No.Member(rabbit));
            Assert.That(session.Current.RabbitData, Is.Zero);
        }

        [Test]
        public void RabbitLicenseRecognizesLegacyOwnershipWithoutChargingAgain()
        {
            StartLicense(10);
            session.UnlockGenome(rabbit);
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.False);
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void RabbitLicensePreservesExistingGenomesResearchReceiptsAndPendingSuccess()
        {
            StartLicense(20);
            Assert.That(session.TrySetGenomeConfiguration(rabbit, new[] { "rabbit.guarded-burrow" },
                new[] { "rabbit.guarded-burrow" }, out var error), Is.True, error);
            Assert.That(Settle("history-before-license", out var history, out error), Is.True, error);
            storage.FailOnSave = storage.SaveCalls + 2;
            Assert.That(Settle("pending-before-license", out _, out _), Is.False);
            storage.FailOnSave = -1;
            var before = session.Current.CreateGenomeSnapshot().Fingerprint;
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(21));
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.SettlementReceipts.Single(), Is.SameAs(history));
            Assert.That(session.Current.PendingSettlement.JourneyId, Is.EqualTo("pending-before-license"));
            Assert.That(session.Current.CreateGenomeSnapshot().Fingerprint, Is.EqualTo(before));
            session.Reload();
            Assert.That(session.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
            Assert.That(session.Current.CreateGenomeSnapshot().Fingerprint, Is.EqualTo(before));
            Assert.That(session.TryRetryPendingFieldDataSettlement(profileId, out _, out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(32));
            Assert.That(session.Current.ResearchData, Is.EqualTo(50));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.EqualTo(400));
        }

        [Test]
        public void RabbitLicenseCanUseDataFromTheFirstSuccessfulJourneyWithoutTheLegacyThreeRunGate()
        {
            profileId = session.CreateProfile("Fresh first journey").ProfileId;
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.Zero);
            Assert.That(session.Current.ConversionResearchLevel, Is.Zero);
            Assert.That(session.TrySettleFieldDataJourney(profileId, "first-success", FieldDataJourneyFlowState.Succeeded,
                rabbit, 100, out _, out var error), Is.True, error);
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(1));
            Assert.That(session.Current.GeneLabUnlocked, Is.False);
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.EqualTo(10));
            Assert.That(session.Current.GenomeProfiles, Is.Empty);
        }

        [Test]
        public void RabbitLicenseProcessReloadCheckpoint()
        {
            var phase = Environment.GetEnvironmentVariable("FD2_LICENSE_RELOAD_PHASE");
            var path = Environment.GetEnvironmentVariable("FD2_LICENSE_RELOAD_PATH");
            if (phase == "read")
            {
                storage.SetString(Helper_ProfileSession.StoreKey, File.ReadAllText(path));
                storage.Save();
                session.Reload();
                profileId = session.Current.ProfileId;
                Assert.That(session.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
                Assert.That(session.Current.RabbitData, Is.Zero);
                var saves = storage.SaveCalls;
                Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.False);
                Assert.That(storage.SaveCalls, Is.EqualTo(saves));
                Assert.That(session.Current.GenomeProfiles, Is.Empty);
                return;
            }
            StartLicense(10);
            Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out var error), Is.True, error);
            if (phase == "write") File.WriteAllText(path, storage.Durable[Helper_ProfileSession.StoreKey]);
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.Current.UnlockedGenomeSpeciesIds, Does.Contain(rabbit));
            Assert.That(reopened.Current.RabbitData, Is.Zero);
        }

        void StartNodes(long balance = 40)
        {
            StartLicense(balance);
            session.UnlockGenome(rabbit);
        }

        void PurchasePopulationReservesPath()
        {
            var path = new[]
            {
                "rabbit.open-ground-sprint", "rabbit.keen-hearing", "rabbit.crowding-tolerance",
                "rabbit.reproductive-drive", "rabbit.escape-instinct", "rabbit.seed-dispersal",
                "rabbit.gestation-upgrade", "rabbit.burrowing", "rabbit.shared-burrows",
                "rabbit.expanded-burrows", "rabbit.guarded-burrow", "rabbit.safe-foraging",
                "rabbit.warren-network",
            };
            foreach (var id in path)
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out var error), Is.True, error);
        }

        [Test]
        public void FoundingRabbitsRanksPersistScaleLaunchEffectAndFollowEquipmentAcrossReloadAndReset()
        {
            StartNodes(300);
            foreach (var pathNodeId in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing", "rabbit.crowding-tolerance",
                         "rabbit.reproductive-drive", "rabbit.escape-instinct",
                         "rabbit.seed-dispersal", "rabbit.gestation-upgrade" })
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, pathNodeId, out var pathError), Is.True, pathError);
            const string id = "rabbit.founding-rabbits";
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.CanBuyNode(id), Is.True);
            var before = session.Current.RabbitData;
            Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(session.Current.RabbitData, Is.EqualTo(before - 40));
            Assert.That(lab.NodeOffer(id), Does.Contain("RANK 2 / 3"));
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out var rankError), Is.True, rankError);
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.IsNodeUnlocked(id), Is.True);
            Assert.That(genome.IsNodeActive(id), Is.True);
            Assert.That(genome.CapacityUsed, Is.EqualTo(8));
            var definition = FieldDataPermanentProgressionDefinition.CreateStarter();
            var frozen = definition.FreezeOwnedLoadout(genome);
            Assert.That(genome.FoundingRabbitsRank, Is.EqualTo(2));
            Assert.That(frozen.GetSpeciesGenome(rabbit).GetPopulationModifier(SpeciesAttributeIds.StartingPopulation), Is.EqualTo(10));
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, genome.ResetGeneration, out var error), Is.True, error);
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out genome), Is.True);
            Assert.That(genome.IsNodeUnlocked(id), Is.True);
            Assert.That(genome.IsNodeActive(id), Is.False);
            Assert.That(definition.FreezeOwnedLoadout(genome).GetSpeciesGenome(rabbit)
                .GetPopulationModifier(SpeciesAttributeIds.StartingPopulation), Is.Zero);
            Assert.That(frozen.GetSpeciesGenome(rabbit).GetPopulationModifier(SpeciesAttributeIds.StartingPopulation), Is.EqualTo(10));
        }

        [Test]
        public void LitterUpgradeRanksPersistAsResearchWithoutUsingExtraGenomeCapacity()
        {
            StartNodes(400);
            foreach (var pathNodeId in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing", "rabbit.crowding-tolerance",
                         "rabbit.reproductive-drive", "rabbit.escape-instinct", "rabbit.seed-dispersal" })
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, pathNodeId, out var pathError), Is.True, pathError);
            const string id = "rabbit.larger-litters";
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(lab.CanBuyNode(id), Is.True);
            Assert.That(lab.NodeOffer(id), Does.Contain("RANK 2 / 3"));
            Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(lab.CanBuyNode(id), Is.False);
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.LitterUpgradeRank, Is.EqualTo(3));
            Assert.That(genome.CapacityUsed, Is.EqualTo(7));
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out genome), Is.True);
            Assert.That(genome.LitterUpgradeRank, Is.EqualTo(3));
        }

        [Test]
        public void SeedResearchIsSinglePermanentUnlockAndDoesNotGrantTheMutationAtLaunch()
        {
            StartNodes(300);
            foreach (var prerequisite in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing",
                         "rabbit.crowding-tolerance", "rabbit.reproductive-drive", "rabbit.escape-instinct" })
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, prerequisite, out var prerequisiteError), Is.True, prerequisiteError);
            var lab = new FieldDataGenomeLab(session);
            const string id = "rabbit.seed-dispersal";
            Assert.That(lab.NodeOffer(id), Does.Contain("30 RABBIT DATA"));
            var empty = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(session.Current, rabbit);
            Assert.That(empty(SpeciesUpgradeCatalog.SeedDispersalId), Is.False);
            Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(session.Current.RabbitData, Is.EqualTo(180));
            Assert.That(lab.BuyNode(id), Is.False);
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.UnlockedNodeIds, Does.Contain(id));
            Assert.That(genome.UnlockedNodeIds, Does.Not.Contain("fertile-droppings"));
            var natural = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];
            var frozen = FieldDataPermanentProgressionDefinition.CreateStarter().FreezeOwnedLoadout(genome);
            Assert.That(frozen.GetSpeciesGenome(rabbit).ApplyToNaturalRules(natural), Is.SameAs(natural));
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, genome.ResetGeneration, out var error), Is.True, error);
            var eligible = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(session.Current, rabbit);
            Assert.That(eligible(SpeciesUpgradeCatalog.SeedDispersalId), Is.True);
            var progression = new SpeciesProgression(new SpeciesDefinition(rabbit, natural), eligible);
            Assert.That(progression.GetUpgradeLevel(SpeciesUpgradeCatalog.SeedDispersalId), Is.Zero);
            Assert.That(progression.TryApplyFieldDataReward(SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.SeedDispersalId).CreateSnapshot(rabbit)), Is.True);
        }

        [Test]
        public void CrowdingResearchUnlocksTemporaryChoiceWithoutGrantingPermanentReduction()
        {
            StartNodes(20);
            const string id = "rabbit.crowding-tolerance";
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.NodeOffer(id), Does.Contain("10 RABBIT DATA"));
            Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.UnlockedNodeIds, Does.Contain(id));
            Assert.That(genome.UnlockedNodeIds, Does.Not.Contain("high-crowding"));
            var natural = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];
            var frozen = FieldDataPermanentProgressionDefinition.CreateStarter().FreezeOwnedLoadout(genome);
            Assert.That(frozen.GetSpeciesGenome(rabbit).ApplyToNaturalRules(natural), Is.SameAs(natural));
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, genome.ResetGeneration, out var error), Is.True, error);
            var eligible = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(session.Current, rabbit);
            Assert.That(eligible(SpeciesUpgradeCatalog.CrowdingToleranceId), Is.True);
            var progression = new SpeciesProgression(new SpeciesDefinition(rabbit, natural), eligible);
            Assert.That(progression.GetUpgradeLevel(SpeciesUpgradeCatalog.CrowdingToleranceId), Is.Zero);
            Assert.That(progression.TryApplyFieldDataReward(SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.CrowdingToleranceId).CreateSnapshot(rabbit)), Is.True);
            Assert.That(progression.CurrentRules.CrowdingEnergyReduction, Is.GreaterThan(natural.CrowdingEnergyReduction));
        }

        [Test]
        public void EscapeAndLitterResearchUnlockSeparateJourneyMutationsWithoutPermanentStats()
        {
            var definition = FieldDataPermanentProgressionDefinition.CreateStarter();
            Assert.That(definition.RabbitMap.TryGetNode(GenomeContract.FastGestationNodeId, out _), Is.False);
            var natural = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];
            var fresh = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(
                new ProfileSessionSnapshot(true, "fresh-research", "Fresh"), rabbit);
            Assert.That(fresh(SpeciesUpgradeCatalog.ThreatExposureId), Is.False);
            Assert.That(fresh(SpeciesUpgradeCatalog.LargerMinimumLitterId), Is.False);
            Assert.That(fresh(SpeciesUpgradeCatalog.LargerMaximumLitterId), Is.False);

            void AssertIsolated(string nodeId, string unlocked, params string[] locked)
            {
                var research = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(
                    new ProfileSessionSnapshot(true, nodeId, nodeId, new[]
                    {
                        new SpeciesGenomeProfile(rabbit, new[] { nodeId }, Array.Empty<string>()),
                    }), rabbit);
                Assert.That(research(unlocked), Is.True, nodeId);
                foreach (var id in locked)
                    Assert.That(research(id), Is.False, nodeId + " must not unlock " + id);
                var equipped = definition.FreezeOwnedLoadout(new SpeciesGenomeProfile(rabbit, new[] { nodeId }, new[] { nodeId }));
                Assert.That(equipped.GetSpeciesGenome(rabbit).ApplyToNaturalRules(natural), Is.SameAs(natural));
            }

            AssertIsolated("rabbit.escape-instinct", SpeciesUpgradeCatalog.ThreatExposureId,
                SpeciesUpgradeCatalog.LargerMinimumLitterId, SpeciesUpgradeCatalog.LargerMaximumLitterId,
                SpeciesUpgradeCatalog.ReproductiveDriveId);
            AssertIsolated("rabbit.increased-minimum-litter", SpeciesUpgradeCatalog.LargerMinimumLitterId,
                SpeciesUpgradeCatalog.LargerMaximumLitterId, SpeciesUpgradeCatalog.ThreatExposureId,
                SpeciesUpgradeCatalog.ReproductiveDriveId);
            AssertIsolated("rabbit.larger-litters", SpeciesUpgradeCatalog.LargerMaximumLitterId,
                SpeciesUpgradeCatalog.ThreatExposureId,
                SpeciesUpgradeCatalog.ReproductiveDriveId);

            StartNodes(500);
            foreach (var id in new[] { "rabbit.open-ground-sprint", "rabbit.keen-hearing", "rabbit.crowding-tolerance",
                         "rabbit.reproductive-drive", "rabbit.escape-instinct", "rabbit.seed-dispersal", "rabbit.larger-litters" })
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out var purchaseError), Is.True, purchaseError);
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.UnlockedNodeIds, Does.Contain("rabbit.escape-instinct"));
            Assert.That(genome.UnlockedNodeIds, Does.Contain("rabbit.larger-litters"));
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, genome.ResetGeneration, out var error), Is.True, error);
            var eligible = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(session.Current, rabbit);
            Assert.That(eligible(SpeciesUpgradeCatalog.ReproductiveDriveId), Is.True);
            var progression = new SpeciesProgression(new SpeciesDefinition(rabbit, natural), eligible);
            var minimum = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.LargerMinimumLitterId).CreateSnapshot(rabbit);
            var maximum = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.LargerMaximumLitterId).CreateSnapshot(rabbit);
            Assert.That(progression.TryApplyFieldDataReward(minimum), Is.True);
            Assert.That(progression.CurrentRules.LitterMinimum, Is.EqualTo(natural.LitterMinimum + 1));
            Assert.That(progression.CurrentRules.LitterMaximum, Is.EqualTo(natural.LitterMaximum));
            Assert.That(progression.TryApplyFieldDataReward(minimum), Is.False);
            Assert.That(progression.TryApplyFieldDataReward(maximum), Is.True);
            Assert.That(progression.CurrentRules.LitterMaximum, Is.EqualTo(natural.LitterMaximum + 1));
            Assert.That(progression.CurrentRules.LitterMinimum, Is.EqualTo(natural.LitterMinimum + 1));
            Assert.That(progression.TryApplyFieldDataReward(minimum), Is.True);
            var escape = SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ThreatExposureId).CreateSnapshot(rabbit);
            Assert.That(escape.DisplayName, Is.EqualTo("ESCAPE INSTINCT"));
            Assert.That(progression.TryApplyFieldDataReward(escape), Is.True);
            Assert.That(progression.PreContactAvoidanceChance, Is.EqualTo(SpeciesUpgradeCatalog.ThreatExposureAvoidanceChanceBonus));
            Assert.That(progression.GetUpgradeLevel(SpeciesUpgradeCatalog.ThreatExposureId), Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ResearchRemainsPurchasableAtFullLoadoutAndFailedSaveDoesNotCharge(bool persistThenThrow)
        {
            StartNodes(200);
            var definition = FieldDataPermanentProgressionDefinition.CreateStarter();
            foreach (var node in definition.RabbitMap.Nodes.Take(8))
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, node.Id, out var error), Is.True, error);
            const string id = "rabbit.shared-burrows";
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.CapacityUsed, Is.EqualTo(8));
            Assert.That(lab.CanBuyNode(id), Is.True);
            Assert.That(lab.NodeReason(id), Does.Contain("not equipped"));
            var balance = session.Current.RabbitData;
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persistThenThrow;
            Assert.That(lab.BuyNode(id), Is.False);
            Assert.That(session.Current.RabbitData, Is.EqualTo(balance));
            storage.FailOnSave = -1;
            Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(lab.Status, Does.Contain("not equipped"));
            Assert.That(session.Current.RabbitData, Is.EqualTo(balance - 20));
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.IsNodeUnlocked(id), Is.True);
            Assert.That(genome.IsNodeActive(id), Is.False);
            Assert.That(genome.CapacityUsed, Is.EqualTo(8));
            var eligible = FieldDataPermanentProgressionDefinition.CaptureMutationResearch(session.Current, rabbit);
            Assert.That(eligible(SpeciesUpgradeCatalog.ReproductiveDriveId), Is.True);
            var natural = SpeciesRuleDefaults.Create()[SpeciesIds.Herbivore];
            var frozen = definition.FreezeOwnedLoadout(genome);
            Assert.That(frozen.GetSpeciesGenome(rabbit).ApplyToNaturalRules(natural).ReproductionChance, Is.EqualTo(natural.ReproductionChance));
            var progression = new SpeciesProgression(new SpeciesDefinition(rabbit, natural), eligible);
            Assert.That(progression.TryApplyFieldDataReward(SpeciesUpgradeCatalog.Create(SpeciesUpgradeCatalog.ReproductiveDriveId).CreateSnapshot(rabbit)), Is.True);
            Assert.That(progression.CurrentRules.ReproductionChance, Is.GreaterThan(natural.ReproductionChance));
        }

        [Test]
        public void PopulationReservesRanksPersistWithoutAdditionalCapacityAndSurviveReset()
        {
            StartNodes(400);
            PurchasePopulationReservesPath();
            var definition = FieldDataPermanentProgressionDefinition.CreateStarter();
            for (var rank = 2; rank <= 5; rank++)
            {
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.warren-network", out var error), Is.True, error);
                Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var current), Is.True);
                Assert.That(current.PopulationReservesRank, Is.EqualTo(rank));
                Assert.That(definition.FreezeOwnedLoadout(current).GetSpeciesGenome(rabbit).PopulationReservesRank, Is.Zero,
                    "Population Reserves rank is active only when its node is equipped.");
                Assert.That(current.ActiveNodeIds.Count, Is.EqualTo(8));
            }
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.warren-network", out _), Is.False);
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var reloaded), Is.True);
            Assert.That(reloaded.PopulationReservesRank, Is.EqualTo(5));
            session.AddResearchData(20);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, reloaded.ResetGeneration, out var resetError), Is.True, resetError);
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var reset), Is.True);
            Assert.That(reset.PopulationReservesRank, Is.EqualTo(5));
            Assert.That(reset.ActiveNodeIds, Is.Empty);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, reset.ResetGeneration,
                new[] { "rabbit.warren-network" }, out var arrangeError), Is.True, arrangeError);
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var equipped), Is.True);
            Assert.That(equipped.CapacityUsed, Is.EqualTo(1));
            Assert.That(definition.FreezeOwnedLoadout(equipped).GetSpeciesGenome(rabbit).PopulationReservesRank, Is.EqualTo(5));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PopulationReservesLabShowsRankPricesAndRejectsFailedSaveWithoutCharging(bool persistThenThrow)
        {
            StartNodes(300);
            PurchasePopulationReservesPath();
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.NodeOffer("rabbit.warren-network"), Does.Contain("30 RABBIT DATA"));
            var before = session.Current;
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persistThenThrow;
            Assert.That(lab.BuyNode("rabbit.warren-network"), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            storage.FailOnSave = 0;
            Assert.That(lab.BuyNode("rabbit.warren-network"), Is.True, lab.Status);
            Assert.That(lab.NodeOffer("rabbit.warren-network"), Does.Contain("30 RABBIT DATA"));
            Assert.That(lab.NodeReason("rabbit.warren-network"), Does.Contain("20 purchased Rabbits"));
            Assert.That(lab.CapacityUsed, Is.EqualTo(8));
        }

        [Test]
        public void OversizedLegacyLoadoutIsPreservedButCannotLaunchOrBeRecreated()
        {
            StartNodes(100);
            var ids = Enumerable.Range(1, 9).Select(i => "legacy.node-" + i).ToArray();
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["version"] = 7;
            json["profiles"][0]["genomeProfiles"] = new JArray(new JObject
            {
                ["speciesId"] = "rabbit", ["unlockedNodeIds"] = new JArray(ids),
                ["activeNodeIds"] = new JArray(ids), ["allocations"] = new JArray(),
                ["resetGeneration"] = 0
            });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.CapacityUsed, Is.EqualTo(9));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(ids));
            Assert.That(new FieldDataGenomeLab(session).CapacityUsed, Is.EqualTo(9));
            var emptyCatalog = new GenomeCatalogSnapshot(new SpeciesGenomeMapSnapshot[0]);
            Assert.Throws<InvalidOperationException>(() => session.Current.CreateLaunchGenomeSnapshot(emptyCatalog));
            Assert.That(session.TrySetGenomeConfiguration(rabbit, ids, ids, out _), Is.False);
            Assert.That(session.TrySetGenomeConfiguration(rabbit, ids, ids.Take(8), out var error), Is.True, error);
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out genome), Is.True);
            Assert.That(genome.UnlockedNodeIds, Is.EqualTo(ids));
            Assert.That(genome.CapacityUsed, Is.EqualTo(8));
        }

        [Test]
        public void UnknownLegacyAllocationPreservesItsReceiptButUsesOneEquipmentPoint()
        {
            StartNodes(100);
            var before = session.Current.RabbitData;
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["version"] = 7;
            json["profiles"][0]["genomeProfiles"] = new JArray(new JObject
            {
                ["speciesId"] = "rabbit", ["unlockedNodeIds"] = new JArray(),
                ["activeNodeIds"] = new JArray("custom.unknown"),
                ["allocations"] = new JArray(new JObject
                {
                    ["nodeId"] = "custom.unknown", ["rabbitDataSpent"] = 17, ["capacityPoints"] = 3
                }),
                ["resetGeneration"] = 0
            });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            Assert.That(session.Current.RabbitData, Is.EqualTo(before));
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.CapacityUsed, Is.EqualTo(1));
            Assert.That(genome.TryGetAllocation("custom.unknown", out var allocation), Is.True);
            Assert.That(allocation.CapacityPoints, Is.EqualTo(3));
            Assert.That(allocation.RabbitDataSpent, Is.EqualTo(17));
            Assert.That(genome.CreateSnapshot().GetAllocationCapacityPoints("custom.unknown"), Is.EqualTo(3));
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out genome), Is.True);
            Assert.That(genome.TryGetAllocation("custom.unknown", out allocation), Is.True);
            Assert.That(allocation.CapacityPoints, Is.EqualTo(3));
            Assert.That(allocation.RabbitDataSpent, Is.EqualTo(17));
        }

        [TestCase(1, 2, 1)]
        [TestCase(2, 2, 2)]
        [TestCase(3, 4, 3)]
        public void LegacyGestationMigratesRankFromSpentData(int spent, int oldCapacity, int expectedRank)
        {
            StartNodes(100);
            var before = session.Current.RabbitData;
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["version"] = 7;
            json["profiles"][0]["genomeProfiles"] = new JArray(new JObject
            {
                ["speciesId"] = "rabbit", ["unlockedNodeIds"] = new JArray(),
                ["activeNodeIds"] = new JArray(GenomeContract.FastGestationNodeId),
                ["allocations"] = new JArray(new JObject
                {
                    ["nodeId"] = GenomeContract.FastGestationNodeId,
                    ["rabbitDataSpent"] = spent, ["capacityPoints"] = oldCapacity
                }),
                ["resetGeneration"] = 0
            });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            Assert.That(session.Current.RabbitData, Is.EqualTo(before));
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.CapacityUsed, Is.EqualTo(1));
            Assert.That(genome.TryGetAllocation(GenomeContract.FastGestationNodeId, out var allocation), Is.True);
            Assert.That(allocation.RabbitDataSpent, Is.EqualTo(spent));
            Assert.That(allocation.Rank, Is.EqualTo(expectedRank));
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out genome), Is.True);
            Assert.That(genome.TryGetAllocation(GenomeContract.FastGestationNodeId, out allocation), Is.True);
            Assert.That(allocation.Rank, Is.EqualTo(expectedRank));
        }

        [Test]
        public void VersionSevenOwnedPopulationReservesMigratesToRankOneWithoutLosingWallets()
        {
            StartNodes(300);
            PurchasePopulationReservesPath();
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var owned), Is.True);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, owned.ResetGeneration, out var resetError), Is.True, resetError);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, owned.ResetGeneration + 1,
                new[] { "rabbit.warren-network" }, out var arrangeError), Is.True, arrangeError);
            var before = session.Current.RabbitData;
            var old = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            old["version"] = 7;
            ((JObject)old["profiles"][0]["genomeProfiles"][0]).Remove("populationReservesRank");
            storage.SetString(Helper_ProfileSession.StoreKey, old.ToString());
            storage.Save();
            session.Reload();
            Assert.That(session.Current.RabbitData, Is.EqualTo(before));
            Assert.That(session.Current.TryGetGenomeProfile(rabbit, out var migrated), Is.True);
            Assert.That(migrated.PopulationReservesRank, Is.EqualTo(1));
            Assert.That(migrated.IsNodeActive("rabbit.warren-network"), Is.True);
            Assert.That((int)JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey))["version"], Is.EqualTo(10));
        }

        [TestCase(0L, false)]
        [TestCase(9L, false)]
        [TestCase(10L, true)]
        [TestCase(11L, true)]
        [TestCase(long.MaxValue, true)]
        public void RabbitNodePurchaseChargesApprovedPriceAndPersistsPermanentOwnershipWithActivation(long balance, bool succeeds)
        {
            StartNodes(balance);
            var saves = storage.SaveCalls;
            var before = session.Current;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.EqualTo(succeeds), error);
            if (!succeeds)
            {
                Assert.That(session.Current, Is.SameAs(before));
                Assert.That(storage.SaveCalls, Is.EqualTo(saves));
                return;
            }
            Assert.That(storage.SaveCalls, Is.EqualTo(saves + 1));
            var paid = JObject.Parse(storage.Writes.Last())["profiles"][0];
            Assert.That((long)paid["speciesDataWallets"].Single(wallet => (string)wallet["speciesId"] == "rabbit")["balance"], Is.EqualTo(balance - 10));
            Assert.That(paid["genomeProfiles"][0]["unlockedNodeIds"].Values<string>(), Is.EqualTo(new[] { "rabbit.guarded-burrow" }));
            Assert.That(paid["genomeProfiles"][0]["activeNodeIds"].Values<string>(), Is.EqualTo(new[] { "rabbit.guarded-burrow" }));
            Assert.That(paid["genomeProfiles"][0]["allocations"], Is.Empty);
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.Current.RabbitData, Is.EqualTo(balance - 10));
            Assert.That(reopened.Current.TryGetGenomeProfile(rabbit, out var genome), Is.True);
            Assert.That(genome.IsNodeUnlocked("rabbit.guarded-burrow"), Is.True);
            Assert.That(genome.IsNodeActive("rabbit.guarded-burrow"), Is.True);
            Assert.That(genome.Allocations, Is.Empty);
            Assert.That(reopened.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.EqualTo(400));
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(30));
            Assert.That(reopened.Current.ConversionResearchLevel, Is.EqualTo(1));
        }

        [TestCase("rabbit.guarded-burrow", null, 0f)]
        [TestCase("rabbit.keen-hearing", null, 0f)]
        [TestCase("rabbit.swift-digging", null, 0f)]
        [TestCase("rabbit.safe-foraging", null, 0f)]
        [TestCase("rabbit.warren-network", null, 0f)]
        public void RabbitNodePurchaseUsesOwnedInactivePrerequisitesAndExactCatalogEffects(string id, string attribute, float amount)
        {
            StartNodes(500);
            var definition = FieldDataPermanentProgressionDefinition.CreateStarter();
            var owned = definition.RabbitMap.GetNode(id).PrerequisiteNodeIds.ToArray();
            Assert.That(session.TrySetGenomeConfiguration(rabbit, owned, Array.Empty<string>(), out var error), Is.True, error);
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out error), Is.True, error);
            session.Reload();
            session.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(owned.Length + 1));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(new[] { id }));
            var frozen = definition.FreezeOwnedLoadout(genome).GetSpeciesGenome(rabbit);
            Assert.That(frozen.CatalogFingerprint, Is.EqualTo(definition.Catalog.Fingerprint));
            Assert.That(frozen.ResolvedNodes.Single().Fingerprint, Is.EqualTo(definition.RabbitMap.GetNode(id).Fingerprint));
            if (attribute == null) Assert.That(frozen.ResolvedNodes.Single().Modifiers, Is.Empty);
            else
            {
                Assert.That(frozen.ResolvedNodes.Single().Modifiers.Single().AttributeId, Is.EqualTo(attribute));
                Assert.That(frozen.ResolvedNodes.Single().Modifiers.Single().SignedValue, Is.EqualTo(amount));
            }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        [TestCase("fox.guarded-burrow")]
        [TestCase("rabbit.unknown")]
        public void RabbitNodePurchaseRejectsUnknownAndOtherSpeciesIdsWithoutWriting(string id)
        {
            StartNodes();
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out var error), Is.False);
            Assert.That(error, Is.Not.Empty);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [TestCase("rabbit.keen-hearing", "")]
        [TestCase("rabbit.safe-foraging", "rabbit.keen-hearing")]
        [TestCase("rabbit.warren-network", "rabbit.guarded-burrow,rabbit.safe-foraging")]
        public void RabbitNodePurchaseRequiresAllOwnedAncestors(string id, string ownedIds)
        {
            StartNodes();
            Assert.That(session.TrySetGenomeConfiguration(rabbit, ownedIds.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                Array.Empty<string>(), out var error), Is.True, error);
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out error), Is.False);
            StringAssert.Contains("prerequisite", error);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitNodePurchaseNeverSpendsOtherWalletsOrResearchData(bool includeEmptyRabbitWallet)
        {
            StartLicense(0, long.MaxValue, includeEmptyRabbitWallet);
            session.UnlockGenome(rabbit);
            session.AddResearchData(long.MaxValue - session.Current.ResearchData);
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void RabbitNodePurchaseNeedsLicenseAndMatchingLoadedProfileAndRejectsNotificationReentry()
        {
            StartLicense(40);
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            session.UnlockGenome(rabbit);
            saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode("other-profile", "rabbit.guarded-burrow", out _), Is.False);
            Assert.That(NewSession(new Storage()).TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out _), Is.False);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            var notifications = 0;
            session.SnapshotChanged += snapshot =>
            {
                notifications++;
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.keen-hearing", out _), Is.False);
            };
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.True, error);
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves + 1));
            Assert.That(session.Current.RabbitData, Is.EqualTo(30));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitNodePurchaseRejectsOwnedDuplicatesWhetherActiveOrInactive(bool deactivate)
        {
            StartNodes();
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.True, error);
            if (deactivate)
                Assert.That(session.TrySetGenomeConfiguration(rabbit, new[] { "rabbit.guarded-burrow" }, Array.Empty<string>(), out error), Is.True, error);
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void RabbitNodePurchaseFitsAllSixOnePointNodes()
        {
            StartNodes(100);
            var definition = FieldDataPermanentProgressionDefinition.CreateStarter();
            var ids = new[]
            {
                "rabbit.guarded-burrow", "rabbit.open-ground-sprint", "rabbit.crowding-tolerance",
                "rabbit.burrowing", "rabbit.keen-hearing", "rabbit.swift-digging",
            };
            foreach (var id in ids.Take(4))
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, id, out var error), Is.True, error);
            session.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(ids.Take(4)));
            Assert.That(genome.UnlockedNodeIds, Is.EqualTo(ids.Take(4)));
            Assert.That(genome.ActiveNodeIds.Sum(id => definition.RabbitMap.GetNode(id).CapacityPoints), Is.EqualTo(4));
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, ids[4], out var reason), Is.True, reason);
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, ids[5], out reason), Is.True, reason);
            session.Current.TryGetGenomeProfile(rabbit, out genome);
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(ids));
            Assert.That(session.Current.RabbitData, Is.EqualTo(20));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitNodeSaveFailurePublishesNoPurchaseAndRetryChargesOnce(bool persistThenThrow)
        {
            StartNodes(10);
            var before = session.Current;
            var notifications = 0;
            session.SnapshotChanged += snapshot => notifications++;
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persistThenThrow;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.False);
            StringAssert.Contains("saved", error);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(notifications, Is.Zero);
            storage.FailOnSave = -1;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out _), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitNodeRestartAfterUncertainSaveChargesOnlyOnce(bool persisted)
        {
            StartNodes(10);
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persisted;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out _), Is.False);
            var reboot = NewSession(storage.Restart());
            Assert.That(reboot.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.EqualTo(!persisted), error);
            Assert.That(reboot.Current.RabbitData, Is.Zero);
            reboot.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.IsNodeUnlocked("rabbit.guarded-burrow"), Is.True);
            Assert.That(genome.IsNodeActive("rabbit.guarded-burrow"), Is.True);
        }

        [Test]
        public void RabbitNodePurchasePreservesOtherGenomesResearchHistoryAndPendingSuccess()
        {
            StartNodes();
            var fox = new SpeciesId("fox");
            Assert.That(session.TrySetGenomeConfiguration(fox, new[] { "fox.legacy" }, new[] { "fox.legacy" }, out var error), Is.True, error);
            Assert.That(Settle("node-history", out var receipt, out error), Is.True, error);
            storage.FailOnSave = storage.SaveCalls + 2;
            Assert.That(Settle("node-pending", out _, out _), Is.False);
            storage.FailOnSave = -1;
            var before = session.Current;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(before.RabbitData - 10));
            Assert.That(session.Current.ResearchData, Is.EqualTo(before.ResearchData));
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(before.ConversionResearchLevel));
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(before.CompletedRuns));
            Assert.That(session.Current.SettlementReceipts.Single(), Is.SameAs(receipt));
            Assert.That(session.Current.PendingSettlement, Is.SameAs(before.PendingSettlement));
            Assert.That(session.Current.SpeciesDataWallets[fox], Is.EqualTo(400));
            session.Reload();
            Assert.That(session.Current.TryGetGenomeProfile(fox, out var foxGenome), Is.True);
            Assert.That(foxGenome.ActiveNodeIds, Is.EqualTo(new[] { "fox.legacy" }));
            Assert.That(session.Current.PendingSettlement.JourneyId, Is.EqualTo("node-pending"));
            Assert.That(session.TryRetryPendingFieldDataSettlement(profileId, out _, out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(before.RabbitData - 10 + 11));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitNodePurchasePreservesAndRejectsIncompatibleLegacyActiveState(bool refundableAllocation)
        {
            StartNodes();
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            var id = refundableAllocation ? "rabbit.guarded-burrow" : "rabbit.unknown-legacy";
            json["profiles"][0]["genomeProfiles"] = new JArray(new JObject
            {
                ["speciesId"] = "rabbit",
                ["resetGeneration"] = 0,
                ["unlockedNodeIds"] = refundableAllocation ? new JArray() : new JArray(id),
                ["activeNodeIds"] = new JArray(id),
                ["allocations"] = refundableAllocation ? new JArray(new JObject
                {
                    ["nodeId"] = id, ["rabbitDataSpent"] = 1, ["capacityPoints"] = 2,
                }) : new JArray(),
            });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.False);
            Assert.That(error, Is.Not.Empty);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void RabbitNodeProcessReloadCheckpoint()
        {
            var phase = Environment.GetEnvironmentVariable("FD2_NODE_RELOAD_PHASE");
            var path = Environment.GetEnvironmentVariable("FD2_NODE_RELOAD_PATH");
            if (phase == "read")
            {
                storage.SetString(Helper_ProfileSession.StoreKey, File.ReadAllText(path));
                storage.Save();
                session.Reload();
                profileId = session.Current.ProfileId;
            }
            else
            {
                StartNodes(40);
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.guarded-burrow", out var error), Is.True, error);
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.open-ground-sprint", out error), Is.True, error);
                Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.keen-hearing", out error), Is.True, error);
                if (phase == "write") File.WriteAllText(path, storage.Durable[Helper_ProfileSession.StoreKey]);
            }
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.Current.RabbitData, Is.Zero);
            reopened.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.UnlockedNodeIds, Is.EqualTo(new[] { "rabbit.guarded-burrow", "rabbit.open-ground-sprint", "rabbit.keen-hearing" }));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(genome.UnlockedNodeIds));
            var writes = storage.SaveCalls;
            Assert.That(session.TryPurchaseRabbitGenomeNode(profileId, "rabbit.keen-hearing", out _), Is.False);
            Assert.That(storage.SaveCalls, Is.EqualTo(writes));
        }

        void StartLoadout(long researchData = 60)
        {
            StartNodes(40);
            // This fixture models an existing owned loadout. Keep it stable when the authored
            // research tree grows or its purchase prerequisites change.
            var ids = new[]
            {
                "rabbit.guarded-burrow", "rabbit.keen-hearing", "rabbit.swift-digging",
                "rabbit.safe-foraging", "rabbit.warren-network", "rabbit.crowding-tolerance",
            };
            Assert.That(session.TrySetGenomeConfiguration(rabbit, ids, ids.Take(4), out var error), Is.True, error);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["profiles"][0]["researchData"] = researchData;
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
        }

        [TestCase(0L, false)]
        [TestCase(19L, false)]
        [TestCase(20L, true)]
        [TestCase(21L, true)]
        [TestCase(long.MaxValue, true)]
        public void RabbitResetChargesExactlyTwentyOnceAndNeverRefundsSpeciesData(long researchData, bool succeeds)
        {
            StartLoadout(researchData);
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.EqualTo(succeeds), error);
            if (!succeeds)
            {
                Assert.That(session.Current, Is.SameAs(before));
                Assert.That(storage.SaveCalls, Is.EqualTo(saves));
                return;
            }
            Assert.That(storage.SaveCalls, Is.EqualTo(saves + 1));
            Assert.That(session.Current.ResearchData, Is.EqualTo(researchData - 20));
            Assert.That(session.Current.RabbitData, Is.EqualTo(40));
            Assert.That(session.Current.SpeciesDataWallets[new SpeciesId("fox")], Is.EqualTo(400));
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            session.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(6));
            Assert.That(genome.ActiveNodeIds, Is.Empty);
            Assert.That(genome.ResetGeneration, Is.EqualTo(1));
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(researchData - 20));
            Assert.That(reopened.Current.TryGetGenomeProfile(rabbit, out genome), Is.True);
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(6));
            Assert.That(genome.ActiveNodeIds, Is.Empty);
            Assert.That(genome.ResetGeneration, Is.EqualTo(1));
            Assert.That(reopened.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
        }

        [Test]
        public void RabbitResetRejectsEmptyLoadoutsWithoutACharge()
        {
            StartNodes();
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(session.TrySetGenomeConfiguration(rabbit, new[] { "rabbit.guarded-burrow" }, Array.Empty<string>(), out var error), Is.True, error);
            before = session.Current;
            saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitResetSaveFailurePublishesNoFeeOrClearAndRetryChargesOnce(bool persistThenThrow)
        {
            StartLoadout();
            var before = session.Current;
            var notifications = 0;
            session.SnapshotChanged += snapshot => notifications++;
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persistThenThrow;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.False);
            StringAssert.Contains("saved", error);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(notifications, Is.Zero);
            storage.FailOnSave = -1;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out error), Is.True, error);
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitResetRestartAfterUncertainSaveDeductsOnlyOnce(bool persisted)
        {
            StartLoadout();
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persisted;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.EqualTo(!persisted), error);
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(40));
            reopened.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.ActiveNodeIds, Is.Empty);
            Assert.That(genome.ResetGeneration, Is.EqualTo(1));
        }

        [Test]
        public void RabbitResetRequiresItsProfileLicenseSupportedSpeciesAndOriginalGeneration()
        {
            StartLoadout();
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout("other", rabbit, 0, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, new SpeciesId("fox"), 0, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, default, 0, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, -1, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 1, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(NewSession(new Storage()).TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["profiles"][0]["unlockedGenomeSpeciesIds"] = new JArray("fox");
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            before = session.Current;
            saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void RabbitResetRetainsOtherSpeciesAndFrozenSettlementState()
        {
            StartLoadout();
            var fox = new SpeciesId("fox");
            Assert.That(session.TrySetGenomeConfiguration(fox, new[] { "fox.legacy" }, new[] { "fox.legacy" }, out var error), Is.True, error);
            Assert.That(Settle("before-reset", out var history, out error), Is.True, error);
            storage.FailOnSave = storage.SaveCalls + 2;
            Assert.That(Settle("pending-reset", out _, out _), Is.False);
            storage.FailOnSave = -1;
            var before = session.Current;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out error), Is.True, error);
            Assert.That(session.Current.RabbitData, Is.EqualTo(before.RabbitData));
            Assert.That(session.Current.CompletedRuns, Is.EqualTo(before.CompletedRuns));
            Assert.That(session.Current.SettlementReceipts.Single(), Is.SameAs(history));
            Assert.That(session.Current.PendingSettlement, Is.SameAs(before.PendingSettlement));
            session.Reload();
            session.Current.TryGetGenomeProfile(fox, out var genome);
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(new[] { "fox.legacy" }));
            Assert.That(session.TryRetryPendingFieldDataSettlement(profileId, out _, out error), Is.True, error);
            session.Current.TryGetGenomeProfile(rabbit, out genome);
            Assert.That(genome.ResetGeneration, Is.EqualTo(1));
            Assert.That(genome.ActiveNodeIds, Is.Empty);
        }

        [Test]
        public void RabbitResetGenerationSurvivesLegacyCopiesAndRejectsLateDuplicateAfterReactivation()
        {
            StartLoadout();
            var reentered = false;
            session.SnapshotChanged += snapshot =>
            {
                reentered = true;
                Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            };
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
            Assert.That(reentered, Is.True);
            Assert.That(session.TrySetGenomeConfiguration(rabbit, new[] { "rabbit.guarded-burrow" }, new[] { "rabbit.guarded-burrow" }, out error), Is.True, error);
            session.AddRabbitData(1);
            session.Reload();
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            session.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.ResetGeneration, Is.EqualTo(1));
            Assert.That(genome.WithActiveNodeIds(genome.ActiveNodeIds).ResetGeneration, Is.EqualTo(1));
        }

        [Test]
        public void RabbitResetVersionSixMigrationKeepsAllPurchasedStateAndStartsResetGenerationAtZero()
        {
            StartLoadout();
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["version"] = 6;
            ((JObject)json["profiles"][0]["genomeProfiles"][0]).Remove("resetGeneration");
            var raw = json.ToString();
            storage.SetString(Helper_ProfileSession.StoreKey, raw);
            storage.Save();
            session.Reload();
            session.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(6));
            Assert.That(genome.ActiveNodeIds.Count, Is.EqualTo(4));
            Assert.That(genome.ResetGeneration, Is.Zero);
            Assert.That(session.Current.RabbitData, Is.EqualTo(40));
            Assert.That(session.Current.ResearchData, Is.EqualTo(60));
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That((int)JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey))["version"], Is.EqualTo(10));
            Assert.That(storage.GetString(Helper_ProfileSession.RecoveryStoreKey), Is.Not.Empty);
            session.Reload();
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));
        }

        [TestCase("missing", false)]
        [TestCase("null", false)]
        [TestCase("negative", false)]
        [TestCase("missing", true)]
        [TestCase("null", true)]
        [TestCase("negative", true)]
        public void RabbitResetCorruptGenerationIsPreservedRatherThanLosingDuplicateProtection(string corruption, bool recoveryOccupied)
        {
            StartLoadout();
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            var genome = (JObject)json["profiles"][0]["genomeProfiles"][0];
            if (corruption == "missing") genome.Remove("resetGeneration");
            else genome["resetGeneration"] = corruption == "null" ? JValue.CreateNull() : new JValue(-1);
            var raw = json.ToString();
            storage.Cached.Remove(Helper_ProfileSession.RecoveryStoreKey);
            if (recoveryOccupied) storage.SetString(Helper_ProfileSession.RecoveryStoreKey, "earlier recovery");
            storage.SetString(Helper_ProfileSession.StoreKey, raw);
            storage.Save();
            session.Reload();
            Assert.That(session.Current.HasLoadedProfile, Is.False);
            Assert.That(storage.GetString(Helper_ProfileSession.RecoveryStoreKey), Is.EqualTo(recoveryOccupied ? "earlier recovery" : raw));
            Assert.That(storage.HasKey(Helper_ProfileSession.StoreKey), Is.EqualTo(recoveryOccupied));
            if (recoveryOccupied) Assert.That(storage.GetString(Helper_ProfileSession.StoreKey), Is.EqualTo(raw));
        }

        [Test]
        public void RabbitResetRejectsAnExhaustedGenerationWithoutCharging()
        {
            StartLoadout();
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["profiles"][0]["genomeProfiles"][0]["resetGeneration"] = long.MaxValue;
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, long.MaxValue, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void RabbitArrangementRequiresPaidClearForEachReplacementAndNeverRepurchasesOwnedNodes()
        {
            StartLoadout();
            var active = new[] { "rabbit.warren-network", "rabbit.keen-hearing", "rabbit.swift-digging", "rabbit.safe-foraging" };
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 0, active, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, Array.Empty<string>(), out error), Is.True, error);
            saves = storage.SaveCalls;
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, active, out error), Is.True, error);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves + 1));
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));
            Assert.That(session.Current.RabbitData, Is.EqualTo(40));
            session.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(6));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(active));
            Assert.That(genome.Allocations, Is.Empty);
            var definition = FieldDataPermanentProgressionDefinition.CreateStarter();
            var frozen = definition.FreezeOwnedLoadout(genome);
            Assert.That(frozen.GetPopulationPoolCapacity(rabbit), Is.EqualTo(50));
            Assert.That(frozen.GetSpeciesGenome(rabbit).ActiveNodeIds, Has.No.Member("rabbit.guarded-burrow"));
            saves = storage.SaveCalls;
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, active, out error), Is.True, error);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, active.Take(3), out _), Is.False);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, active.Reverse(), out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 1, out error), Is.True, error);
            Assert.That(session.Current.ResearchData, Is.EqualTo(20));
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, active, out _), Is.False);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 2, active.Take(2), out error), Is.True, error);
            session.Reload();
            session.Current.TryGetGenomeProfile(rabbit, out genome);
            Assert.That(genome.ResetGeneration, Is.EqualTo(2));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(active.Take(2)));
            Assert.That(session.Current.RabbitData, Is.EqualTo(40));
        }

        [TestCase("null")]
        [TestCase("unknown")]
        [TestCase("duplicate")]
        [TestCase("locked")]
        [TestCase("missing-ancestor")]
        public void RabbitArrangementRejectsInvalidSelectionsAtomically(string invalid)
        {
            StartLoadout();
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
            var all = FieldDataPermanentProgressionDefinition.CreateStarter().RabbitMap.Nodes.Select(node => node.Id).ToArray();
            if (invalid == "locked" || invalid == "missing-ancestor")
            {
                var owned = invalid == "locked" ? all.Take(1) : all.Skip(1);
                Assert.That(session.TrySetGenomeConfiguration(rabbit, owned, Array.Empty<string>(), out error), Is.True, error);
            }
            var selection = invalid == "null" ? null
                : invalid == "unknown" ? new[] { "fox.unknown" }
                : invalid == "duplicate" ? new[] { all[0], all[0] }
                : invalid == "locked" ? new[] { all[1] }
                : invalid == "missing-ancestor" ? new[] { all[4] } : all;
            if (invalid == "missing-ancestor")
            {
                Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, selection, out error), Is.True, error,
                    "Owned nodes remain selectable independently of which other owned nodes are equipped.");
                return;
            }
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, selection, out error), Is.False);
            Assert.That(error, Is.Not.Empty);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RabbitArrangementFailureKeepsThePaidResetAndFreeRetryDoesNotChargeAgain(bool persistThenThrow)
        {
            StartLoadout();
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
            var before = session.Current;
            var selected = new[] { "rabbit.warren-network" };
            storage.FailOnSave = storage.SaveCalls + 1;
            storage.PersistThenThrow = persistThenThrow;
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, selected, out error), Is.False);
            StringAssert.Contains("saved", error);
            Assert.That(session.Current, Is.SameAs(before));
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.TryArrangeGenomeLoadout(profileId, rabbit, 1, selected, out error), Is.True, error);
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(40));
            Assert.That(reopened.Current.RabbitData, Is.EqualTo(40));
            reopened.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(selected));
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(6));
        }

        [Test]
        public void RabbitArrangementRejectsOtherProfilesSpeciesStaleRequestsAndReentry()
        {
            StartLoadout();
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
            var selected = new[] { "rabbit.warren-network" };
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryArrangeGenomeLoadout("other", rabbit, 1, selected, out _), Is.False);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, new SpeciesId("fox"), 1, selected, out _), Is.False);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 0, selected, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            session.SnapshotChanged += snapshot =>
            {
                Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, selected, out _), Is.False);
                Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 1, out _), Is.False);
            };
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, selected, out error), Is.True, error);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves + 1));
        }

        [Test]
        public void RabbitResetAndArrangementProcessReloadCheckpoint()
        {
            var phase = Environment.GetEnvironmentVariable("FD2_LOADOUT_RELOAD_PHASE");
            var path = Environment.GetEnvironmentVariable("FD2_LOADOUT_RELOAD_PATH");
            if (phase == "read")
            {
                storage.SetString(Helper_ProfileSession.StoreKey, File.ReadAllText(path));
                storage.Save();
                session.Reload();
                profileId = session.Current.ProfileId;
            }
            else
            {
                StartLoadout();
                Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
                if (phase == "write") File.WriteAllText(path, storage.Durable[Helper_ProfileSession.StoreKey]);
            }
            var saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, new[] { "rabbit.warren-network" }, out var arrangeError), Is.True, arrangeError);
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(40));
            Assert.That(reopened.Current.RabbitData, Is.EqualTo(40));
            reopened.Current.TryGetGenomeProfile(rabbit, out var genome);
            Assert.That(genome.ResetGeneration, Is.EqualTo(1));
            Assert.That(genome.ActiveNodeIds, Is.EqualTo(new[] { "rabbit.warren-network" }));
            Assert.That(genome.UnlockedNodeIds.Count, Is.EqualTo(6));
        }

        [Test]
        public void RabbitResetAndArrangementDoNotReinterpretRefundablePocAllocations()
        {
            StartLoadout();
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            json["profiles"][0]["genomeProfiles"][0]["allocations"] = new JArray(new JObject
            {
                ["nodeId"] = "rabbit.guarded-burrow", ["rabbitDataSpent"] = 1, ["capacityPoints"] = 2, ["rank"] = 1,
            });
            storage.SetString(Helper_ProfileSession.StoreKey, json.ToString());
            storage.Save();
            session.Reload();
            Assert.That(session.Current.HasLoadedProfile, Is.True);
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out _), Is.False);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 0, new[] { "rabbit.guarded-burrow" }, out _), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
        }

        [TestCase("allocation")]
        [TestCase("duplicate-species")]
        [TestCase("missing-species")]
        public void RabbitResetVersionSevenNeverDropsCorruptGenomeRecordsAndTheirResetIdentity(string invalid)
        {
            StartLoadout();
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 0, out var error), Is.True, error);
            var json = JObject.Parse(storage.GetString(Helper_ProfileSession.StoreKey));
            var genomes = (JArray)json["profiles"][0]["genomeProfiles"];
            if (invalid == "allocation") genomes[0]["allocations"] = new JArray(JValue.CreateNull());
            else if (invalid == "duplicate-species") genomes.Add(genomes[0].DeepClone());
            else genomes[0]["speciesId"] = "";
            var raw = json.ToString();
            storage.SetString(Helper_ProfileSession.RecoveryStoreKey, "prior recovery");
            storage.SetString(Helper_ProfileSession.StoreKey, raw);
            storage.Save();
            session.Reload();
            Assert.That(session.Current.HasLoadedProfile, Is.False);
            Assert.That(storage.GetString(Helper_ProfileSession.StoreKey), Is.EqualTo(raw));
            Assert.That(storage.GetString(Helper_ProfileSession.RecoveryStoreKey), Is.EqualTo("prior recovery"));
        }

        [TestCase(0, 0)]
        [TestCase(9, 0)]
        [TestCase(10, 1)]
        [TestCase(100, 11)]
        public void PermanentResultsDisplayTheSavedReceiptAndNeverPayAgainOnReentry(int leftover, int deposited)
        {
            var results = new FieldDataPermanentResults(session);
            Assert.That(results.ShowSuccess("display-success", rabbit, leftover), Is.True, results.Error);
            Assert.That(results.IsPending, Is.False);
            Assert.That(results.CanLeave, Is.True);
            Assert.That(results.Title, Does.Contain("saved"));
            Assert.That(results.Receipt, Is.SameAs(session.Current.SettlementReceipts.Single()));
            Assert.That(results.Details, Does.Contain($"Unspent Field Data: {leftover}"));
            Assert.That(results.Details, Does.Contain("10 FD = 1 Rabbit Data"));
            Assert.That(results.Details, Does.Contain("level 1 (x11/10)"));
            Assert.That(results.Details, Does.Contain($"Rabbit Data: +{deposited} (7 -> {7 + deposited})"));
            Assert.That(results.Details, Does.Contain("Research Data: +10 (30 -> 40)"));
            var saves = storage.SaveCalls;
            Assert.That(results.ShowSuccess("display-success", rabbit, 9999), Is.True);
            Assert.That(results.Retry(), Is.True);
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            var reopened = NewSession(storage.Restart());
            var recovered = new FieldDataPermanentResults(reopened);
            Assert.That(recovered.ShowSuccess("display-success", rabbit, 9999), Is.True, recovered.Error);
            Assert.That(recovered.Receipt.LeftoverFieldData, Is.EqualTo(leftover));
            Assert.That(reopened.Current.RabbitData, Is.EqualTo(7 + deposited));
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(40));
            Assert.That(reopened.Current.CompletedRuns, Is.EqualTo(1));
        }

        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(2, true)]
        public void PermanentResultsPendingStateNeverConfirmsPaymentAndRetryKeepsFrozenTerms(int failingWrite, bool persisted)
        {
            var results = new FieldDataPermanentResults(session);
            storage.FailOnSave = storage.SaveCalls + failingWrite;
            storage.PersistThenThrow = persisted;
            Assert.That(results.ShowSuccess("display-pending", rabbit, 100), Is.False);
            Assert.That(results.IsPending, Is.True);
            Assert.That(results.CanLeave, Is.False);
            Assert.That(results.Receipt, Is.Null);
            Assert.That(results.Summary, Does.Contain("No permanent deposit is confirmed"));
            Assert.That(results.Details, Does.Not.Contain("Research Data: +"));
            Assert.That(results.ClearForNextJourney(), Is.False);
            Assert.That(session.Current.RabbitData, Is.EqualTo(7));
            Assert.That(session.Current.ResearchData, Is.EqualTo(30));
            storage.FailOnSave = -1;
            session.AddResearchData(20);
            Assert.That(session.TryPurchaseConversionResearch(profileId, 1, out var error), Is.True, error);
            Assert.That(results.Retry(), Is.True, results.Error);
            Assert.That(results.Receipt.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(results.Receipt.SpeciesDataDeposit, Is.EqualTo(11));
            Assert.That(session.Current.RabbitData, Is.EqualTo(18));
            Assert.That(results.CanLeave, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PermanentResultsRecoverPendingOrPaidAfterAnUncertainSaveWithoutAnotherDeposit(bool persisted)
        {
            var results = new FieldDataPermanentResults(session);
            storage.FailOnSave = storage.SaveCalls + 2;
            storage.PersistThenThrow = persisted;
            Assert.That(results.ShowSuccess("display-reboot", rabbit, 100), Is.False);
            var restartedStorage = storage.Restart();
            var reopened = NewSession(restartedStorage);
            var recovered = new FieldDataPermanentResults(reopened);
            if (!persisted)
            {
                Assert.That(recovered.IsPending, Is.True);
                Assert.That(recovered.CanLeave, Is.False);
                Assert.That(recovered.Error, Does.Contain("recovered"));
                Assert.That(recovered.Retry(), Is.True, recovered.Error);
            }
            else Assert.That(recovered.ShowSuccess("display-reboot", rabbit, 100), Is.True, recovered.Error);
            Assert.That(reopened.Current.RabbitData, Is.EqualTo(18));
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(40));
            Assert.That(reopened.Current.CompletedRuns, Is.EqualTo(1));
            var saves = restartedStorage.SaveCalls;
            Assert.That(recovered.Retry(), Is.True);
            Assert.That(restartedStorage.SaveCalls, Is.EqualTo(saves));
        }

        [Test]
        public void PermanentResultsFailureShowsForfeitureAndRetainsAllPermanentStateWithoutSaving()
        {
            StartLoadout();
            var before = session.Current;
            var saves = storage.SaveCalls;
            var results = new FieldDataPermanentResults(session);
            results.ShowFailure("display-failure", rabbit, 125);
            Assert.That(results.IsSuccess, Is.False);
            Assert.That(results.IsPending, Is.False);
            Assert.That(results.CanLeave, Is.True);
            Assert.That(results.Receipt, Is.Null);
            Assert.That(results.Title, Does.Contain("failed"));
            Assert.That(results.Summary, Does.Contain("125 Field Data forfeited").And.Contain("No permanent data awarded"));
            Assert.That(results.Details, Does.Contain("Rabbit Data retained: 40").And.Contain("Research Data retained: 60"));
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(results.Retry(), Is.False);
            Assert.That(results.ClearForNextJourney(), Is.True);
        }

        [Test]
        public void PermanentResultsCannotPayAnotherLoadedProfileOrReplaceAnUnpaidJourney()
        {
            var results = new FieldDataPermanentResults(session);
            var original = profileId;
            var other = session.CreateProfile("Other results owner").ProfileId;
            Assert.That(results.ShowSuccess("display-owner", rabbit, 100), Is.False);
            Assert.That(results.CanLeave, Is.False);
            Assert.That(session.Current.RabbitData, Is.Zero);
            Assert.That(session.Current.ResearchData, Is.Zero);
            Assert.That(session.SelectProfile(original), Is.True);
            Assert.That(results.ShowSuccess("wrong-journey", rabbit, 9999), Is.False);
            Assert.That(results.Retry(), Is.True, results.Error);
            Assert.That(results.Receipt.JourneyId, Is.EqualTo("display-owner"));
            Assert.That(results.Receipt.ConversionResearchLevel, Is.EqualTo(1));
            Assert.That(session.Current.RabbitData, Is.EqualTo(18));
            Assert.That(session.SelectProfile(other), Is.True);
            Assert.That(session.Current.SettlementReceipts, Is.Empty);
        }

        [Test]
        public void GeneLabPermanentQuotesLicenseAndResearchWithoutJourneyGates()
        {
            var lab = new FieldDataGenomeLab(session);
            Assert.That(session.Current.CompletedRuns, Is.Zero);
            Assert.That(lab.CanLicense, Is.False);
            Assert.That(lab.LicenseReason, Does.Contain("Needs 10 Rabbit Data"));
            session.AddRabbitData(13);
            lab.Bind(session.Current);
            Assert.That(lab.LicenseReason, Is.EqualTo("Rabbit Data: 20 -> 10."));
            Assert.That(lab.License(), Is.True, lab.Status);
            Assert.That(lab.License(), Is.False);
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
            Assert.That(lab.ResearchReason, Is.EqualTo("Research Data: 30 -> 10."));
            Assert.That(lab.Research(), Is.True, lab.Status);
            Assert.That(session.Current.ConversionResearchLevel, Is.EqualTo(2));
            Assert.That(lab.CanResearch, Is.False);
            session.AddResearchData(20);
            lab.Bind(session.Current);
            Assert.That(lab.Research(), Is.True, lab.Status);
            Assert.That(lab.ResearchText, Does.Contain("3 / 3"));
            Assert.That(lab.Research(), Is.False);
            Assert.That(session.Current.RabbitData, Is.EqualTo(10));
        }

        [Test]
        public void GeneLabPermanentNodesUseOwnedPrerequisitesAndCatalogCapacity()
        {
            StartLoadout();
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.CapacityText, Is.EqualTo("4 / 8"));
            const string tail = "rabbit.warren-network";
            Assert.That(lab.IsOwned(tail), Is.True);
            Assert.That(lab.NodeState(tail), Is.EqualTo("OWNED · UNEQUIPPED"));
            Assert.That(lab.CanBuyNode(tail), Is.True);
            Assert.That(lab.CanToggle(tail), Is.False);
            Assert.That(lab.Reset(), Is.True, lab.Status);
            Assert.That(lab.Toggle(tail), Is.True);
            Assert.That(lab.Apply(), Is.True, lab.Status);
            Assert.That(lab.CapacityText, Is.EqualTo("1 / 8"));
            Assert.That(lab.NodeState(tail), Is.EqualTo("OWNED · EQUIPPED"));
            var saved = session.Current;
            Assert.That(lab.Toggle("rabbit.guarded-burrow"), Is.False);
            Assert.That(lab.Apply(), Is.False);
            Assert.That(session.Current, Is.SameAs(saved));
            Assert.That(session.Current.RabbitData, Is.EqualTo(40));
            Assert.That(session.Current.ResearchData, Is.EqualTo(40));
        }

        [Test]
        public void GeneLabPermanentUnappliedResetBlocksPurchasesWithoutLosingFreeSelection()
        {
            StartNodes(80);
            var lab = new FieldDataGenomeLab(session);
            var ids = lab.Catalog.SpeciesMaps.Single().Nodes.Select(node => node.Id).ToArray();
            foreach (var id in ids.Take(4)) Assert.That(lab.BuyNode(id), Is.True, lab.Status);
            Assert.That(lab.Reset(), Is.True, lab.Status);
            Assert.That(lab.Toggle(ids[1]), Is.True);
            var before = session.Current;
            var saves = storage.SaveCalls;
            Assert.That(lab.CanBuyNode(ids[4]), Is.False);
            Assert.That(lab.NodeReason(ids[4]), Does.Contain("Apply your replacement"));
            Assert.That(lab.BuyNode(ids[4]), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            Assert.That(storage.SaveCalls, Is.EqualTo(saves));
            Assert.That(lab.SelectedCapacity, Is.EqualTo(1));
            Assert.That(lab.CanApply, Is.True);
            Assert.That(lab.Apply(), Is.True, lab.Status);
            Assert.That(lab.CanBuyNode(ids[4]), Is.True);
            Assert.That(lab.BuyNode(ids[4]), Is.True, lab.Status);
            Assert.That(lab.CapacityText, Is.EqualTo("2 / 8"));
            Assert.That(lab.NodeState(ids[0]), Is.EqualTo("OWNED · UNEQUIPPED"));
        }

        [Test]
        public void GeneLabPermanentDraftSurvivesBalanceRefreshAndFitsAllSixNodes()
        {
            StartLoadout();
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.Reset(), Is.True, lab.Status);
            session.Current.TryGetGenomeProfile(rabbit, out var genome);
            foreach (var id in genome.UnlockedNodeIds) Assert.That(lab.Toggle(id), Is.True);
            Assert.That(lab.SelectedCapacity, Is.EqualTo(6));
            Assert.That(lab.CanApply, Is.True);
            session.AddResearchData(1);
            lab.Bind(session.Current);
            Assert.That(lab.SelectedCapacity, Is.EqualTo(6));
            Assert.That(lab.Toggle("rabbit.guarded-burrow"), Is.True);
            Assert.That(lab.Apply(), Is.True, lab.Status);
            Assert.That(lab.CapacityText, Is.EqualTo("5 / 8"));
        }

        [TestCase("license")]
        [TestCase("research")]
        [TestCase("node")]
        [TestCase("reset")]
        [TestCase("apply")]
        public void GeneLabPermanentSaveFailureKeepsStateAndRetryUsesSameIntent(string action)
        {
            StartLoadout();
            var lab = new FieldDataGenomeLab(session);
            if (action == "license" || action == "node")
            {
                profileId = session.CreateProfile("Fresh UI owner").ProfileId;
                session.AddRabbitData(20);
                if (action == "node") Assert.That(session.TryPurchaseRabbitGenomeLicense(profileId, out _), Is.True);
                lab = new FieldDataGenomeLab(session);
            }
            if (action == "apply")
            {
                Assert.That(lab.Reset(), Is.True);
                Assert.That(lab.Toggle("rabbit.warren-network"), Is.True);
            }
            var before = session.Current;
            System.Func<bool> attempt = action == "license" ? lab.License : action == "research" ? lab.Research
                : action == "node" ? () => lab.BuyNode("rabbit.guarded-burrow") : action == "reset" ? lab.Reset : lab.Apply;
            storage.FailOnSave = storage.SaveCalls + 1;
            Assert.That(attempt(), Is.False);
            Assert.That(lab.Status, Does.Contain("storage failure"));
            Assert.That(session.Current, Is.SameAs(before));
            storage.FailOnSave = -1;
            Assert.That(attempt(), Is.True, lab.Status);
            var reopened = NewSession(storage.Restart());
            Assert.That(reopened.Current.ResearchData, Is.EqualTo(session.Current.ResearchData));
            Assert.That(reopened.Current.CreateGenomeSnapshot().Fingerprint, Is.EqualTo(session.Current.CreateGenomeSnapshot().Fingerprint));
        }

        [Test]
        public void GeneLabPermanentRejectsChangedProfileAndClearsItsDraft()
        {
            StartLoadout();
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.Reset(), Is.True);
            Assert.That(lab.Toggle("rabbit.warren-network"), Is.True);
            session.CreateProfile("Other UI owner");
            session.AddResearchData(100);
            var before = session.Current;
            Assert.That(lab.Research(), Is.False);
            Assert.That(lab.Apply(), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            lab.Bind(session.Current);
            Assert.That(lab.SelectedCapacity, Is.Zero);
            Assert.That(lab.CanResearch, Is.False);
            Assert.That(lab.ResearchReason, Does.Contain("Reopen Gene Lab"));
        }

        [Test]
        public void GeneLabPermanentStaleSelectionCannotApplyAfterAnotherResetGeneration()
        {
            StartLoadout();
            var lab = new FieldDataGenomeLab(session);
            Assert.That(lab.Reset(), Is.True);
            Assert.That(lab.Toggle("rabbit.warren-network"), Is.True);
            Assert.That(session.TryArrangeGenomeLoadout(profileId, rabbit, 1, new[] { "rabbit.guarded-burrow" }, out _), Is.True);
            Assert.That(session.TryResetGenomeLoadout(profileId, rabbit, 1, out _), Is.True);
            var before = session.Current;
            Assert.That(lab.Apply(), Is.False);
            Assert.That(session.Current, Is.SameAs(before));
            lab.Bind(session.Current);
            Assert.That(lab.SelectedCapacity, Is.Zero);
            Assert.That(lab.CanApply, Is.False);
        }

        static void AssertPaid(Helper_ProfileSession target, long speciesData, long researchData, int receiptCount)
        {
            Assert.That(target.Current.RabbitData, Is.EqualTo(speciesData));
            Assert.That(target.Current.ResearchData, Is.EqualTo(researchData));
            Assert.That(target.Current.SettlementReceipts.Count, Is.EqualTo(receiptCount));
        }
    }
}
