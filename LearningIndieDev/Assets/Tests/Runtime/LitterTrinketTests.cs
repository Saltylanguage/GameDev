using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace SaltyGame.Tests
{
    [Category("Simulation")]
    public sealed class LitterTrinketTests
    {
        static readonly SpeciesId Rabbit = new SpeciesId("rabbit");
        static readonly GridPattern Empty = new GridPattern(Array.Empty<Vector2Int>());
        static readonly GridPattern BirthTiles = new GridPattern(new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up });

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyTheFirstSuccessfulRabbitLitterPerRoundPays(bool equipped)
        {
            var cells = new Grid<SpeciesCell>(18, 3);
            var run = new SimulationRunState(cells, Rabbit, 23, 0.9f, targetTicks: 9);
            run.ConfigureContinuousPhases(3);
            var rules = new SpeciesRules(0f, Empty, Empty, 0, Empty, 0, Empty, null, BirthTiles, 0,
                reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Herbivore);
            var data = new CellularSimData(18, 3, new Dictionary<SpeciesId, float> { [Rabbit] = 0f },
                new Dictionary<SpeciesId, SpeciesRules> { [Rabbit] = rules }, 0.9f, 0.1f, topology: cells.Topology);
            var wallet = new SpeciesProgression(new SpeciesDefinition(Rabbit, rules));
            var asset = ScriptableObject.CreateInstance<TrinketDefinitionAsset>();

            try
            {
                SetField(asset, "trinketId", "litter-trinket");
                SetField(asset, "displayName", "Litter Trinket");
                SetField(asset, "effect", JourneyTrinketEffect.FieldDataOnFirstLitter);
                SetField(asset, "rewardFieldData", 5);
                Assert.That(asset.TryResolve(out var trinket, out var error), Is.True, error);
                wallet.AddCurrency(40);
                if (equipped)
                {
                    Assert.That(wallet.TrySpend(20), Is.True);
                    Assert.That(run.TryEquipLitterTrinket(trinket), Is.True);
                    Assert.That(run.TryEquipLitterTrinket(trinket), Is.False);
                    Assert.That(run.TryEquipSecondWind(4), Is.False);
                }
                var runner = new SpeciesSimulationRunner(run, data, creditTrinketFieldData: wallet.AddCurrency);

                // Existing gestation with zero kits produces no payout.
                cells.SetCell(1, 1, ParentWithGestation(0, 0));
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.LitterTrinketPayouts, Is.Empty);

                // Two litters of three become due on the last tick of round one.
                var first = ParentWithGestation(2, 3);
                run.Cells.SetCell(4, 1, first);
                run.Cells.SetCell(7, 1, ParentWithGestation(2, 3));
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.LitterTrinketPayouts, Is.Empty, "Pending gestation earns no Field Data.");
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Metrics.BirthEvents.Count(birth => birth.Tick == 3), Is.EqualTo(6));
                if (equipped)
                {
                    var payout = run.LitterTrinketPayouts.Single();
                    Assert.That(payout.Round, Is.EqualTo(1));
                    Assert.That(payout.Birth.Tick, Is.EqualTo(3));
                    Assert.That(payout.Birth.ParentEntityId, Is.EqualTo(first.EntityId));
                    Assert.That(wallet.Currency, Is.EqualTo(25));
                }
                else Assert.That(run.LitterTrinketPayouts, Is.Empty);

                runner = SpeciesSimulationRunner.RestoreCheckpoint(runner.CreateCheckpoint(), data,
                    creditTrinketFieldData: wallet.AddCurrency);
                run = runner.Run;
                Assert.That(run.LitterTrinketPayouts.Count, Is.EqualTo(equipped ? 1 : 0));
                Assert.That(run.ContinueWithoutUpgrade(), Is.True);
                run.Cells.SetCell(10, 1, ParentWithGestation(0, 1));
                Assert.That(runner.AdvanceOneTick(), Is.True);
                run.Cells.SetCell(13, 1, ParentWithGestation(0, 1));
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(runner.AdvanceOneTick(), Is.True);
                Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision),
                    "The restored journey should pause at the next round boundary.");
                Assert.That(run.ContinueWithoutUpgrade(), Is.True);
                run.Cells.SetCell(16, 1, ParentWithGestation(0, 1));
                while (run.Tick < 9) Assert.That(runner.AdvanceOneTick(), Is.True);

                if (equipped)
                {
                    Assert.That(run.LitterTrinketPayouts.Select(payout => payout.Round), Is.EqualTo(new[] { 1, 2, 3 }));
                    Assert.That(run.LitterTrinketPayouts.Select(payout => payout.Birth.Tick), Is.EqualTo(new[] { 3, 4, 7 }));
                }
                else Assert.That(run.LitterTrinketPayouts, Is.Empty);
                wallet.AddCurrency(40);
                Assert.That(wallet.Currency, Is.EqualTo(equipped ? 75 : 80));
                Assert.That(FieldDataSettlement.TryCalculate(FieldDataPermanentProgressionDefinition.CreateStarter(),
                    "litter-test", FieldDataJourneyFlowState.Succeeded, Rabbit, wallet.Currency, 0,
                    new Dictionary<SpeciesId, long> { [Rabbit] = 14 }, 0, out var settlement, out error), Is.True, error);
                Assert.That(settlement.SpeciesDataDeposit, Is.EqualTo(equipped ? 7 : 8));
                Assert.That(settlement.ResearchDataBonus, Is.EqualTo(10));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        static SpeciesCell ParentWithGestation(int ticks, int kits)
        {
            var method = typeof(SpeciesCell).GetMethod("WithGestation", BindingFlags.Instance | BindingFlags.NonPublic);
            var pending = Activator.CreateInstance(method.GetParameters()[0].ParameterType, ticks, kits, 0L, 12, null);
            return (SpeciesCell)method.Invoke(new SpeciesCell(Rabbit, health: 2, energy: 20), new[] { pending });
        }

        static void SetField(TrinketDefinitionAsset asset, string name, object value) =>
            typeof(TrinketDefinitionAsset).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(asset, value);
    }
}
