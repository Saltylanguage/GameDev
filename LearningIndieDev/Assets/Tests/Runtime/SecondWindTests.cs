using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace SaltyGame.Tests
{
    [Category("Simulation")]
    public sealed class SecondWindTests
    {
        static readonly SpeciesId Rabbit = new SpeciesId("rabbit");
        static readonly SpeciesId Fox = new SpeciesId("fox");
        static readonly GridPattern None = new GridPattern(Array.Empty<Vector2Int>());
        static readonly GridPattern Right = new GridPattern(new[] { Vector2Int.right });

        static readonly IReadOnlyDictionary<SpeciesId, SpeciesRules> Rules = new Dictionary<SpeciesId, SpeciesRules>
        {
            [Fox] = new SpeciesRules(0f, None, Right, 1, None, 0, Right, Rabbit, None, 0,
                reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Carnivore,
                awareness: new SpeciesAwarenessRules(visionRange: 2), forageBelowEnergy: 5),
            [Rabbit] = new SpeciesRules(0f, None, None, 0, None, 0, None, null, None, 0,
                reproductionChance: 0f, metabolism: 0, role: SpeciesRole.Herbivore, maximumEnergy: 20),
        };

        static SimulationRunState CreateRun(Grid<SpeciesCell> cells, int roundLength, bool equipped = true)
        {
            var run = new SimulationRunState(cells, Rabbit, 23, 100f, enableCreatureProgression: true);
            run.ConfigureContinuousPhases(roundLength);
            if (equipped) Assert.That(run.TryEquipSecondWind(4), Is.True);
            return run;
        }

        static IReadOnlyList<SpeciesUpgradeSnapshot> BurrowingUpgrades() => SpeciesUpgradeCatalog.ResolveFieldDataOrdinaryRewardPool(
            Rabbit, Array.Empty<SpeciesUpgradeSnapshot>(), id => id == SpeciesUpgradeCatalog.BurrowingId);

        static SpeciesSimulationRunner CreateRunner(SimulationRunState run, bool burrows = false) =>
            new SpeciesSimulationRunner(run, Rules, 0.1f, upgradeLoadout: burrows ? BurrowingUpgrades() : null);

        static void AdvanceTo(SpeciesSimulationRunner runner, int tick)
        {
            while (runner.Run.Tick < tick) Assert.That(runner.AdvanceOneTick(), Is.True);
        }

        static void Move(SimulationRunState run, int oldX, int y, int newX)
        {
            var cell = run.Cells.GetCell(oldX, y);
            Assert.That(cell.IsCreature, Is.True);
            run.Cells.SetCell(oldX, y, SpeciesCell.Empty);
            run.Cells.SetCell(newX, y, cell);
        }

        static void ConfirmGroundEscape(SpeciesSimulationRunner runner, int y)
        {
            var run = runner.Run;
            var rabbit = run.Cells.GetCell(2, y);
            AdvanceTo(runner, run.Tick + 7);
            Assert.That(run.TryGetCreatureHunt(rabbit.EntityId, out var hunt), Is.True);
            Assert.That(hunt.GetStage(run.Tick), Is.EqualTo(CreatureHuntStage.Pursuing));
            Move(run, 2, y, 6);
            AdvanceTo(runner, run.Tick + CreatureHuntTiming.EscapeConfirmationTicks);
        }

        [Test]
        public void BriefFoxContactCanRegisterAnEscapeWithoutPayingSecondWind()
        {
            var cells = new Grid<SpeciesCell>(10, 1);
            var rabbit = new SpeciesCell(Rabbit, health: 2, energy: 9);
            cells.SetCell(2, 0, rabbit);
            cells.SetCell(0, 0, new SpeciesCell(Fox, energy: 1));
            var run = CreateRun(cells, 9);
            var runner = CreateRunner(run);
            Assert.That(runner.AdvanceOneTick(), Is.True);
            Assert.That(run.TryGetCreatureHunt(rabbit.EntityId, out var hunt), Is.True);
            Assert.That(hunt.GetStage(run.Tick), Is.EqualTo(CreatureHuntStage.Sniffing));

            Move(run, 2, 0, 6);
            AdvanceTo(runner, 9);

            Assert.That(run.GetCreatureBoardCues(rabbit.EntityId).HasFlag(CreatureBoardCue.Escape), Is.True);
            Assert.That(run.SecondWindRefunds, Is.Empty);
            Assert.That(run.Cells.GetCell(6, 0).Energy, Is.EqualTo(9));
        }

        [TestCase(true, 17, 3)]
        [TestCase(true, 9, 4)]
        [TestCase(false, 17, 0)]
        public void ConfirmedOpenGroundEscapeUsesTheRabbitsExistingEnergyCap(bool equipped, int energy, int gain)
        {
            var cells = new Grid<SpeciesCell>(10, 1);
            var rabbit = new SpeciesCell(Rabbit, health: 2, energy: energy);
            cells.SetCell(2, 0, rabbit);
            cells.SetCell(0, 0, new SpeciesCell(Fox, energy: 1));
            var run = CreateRun(cells, 15, equipped);
            var runner = CreateRunner(run);
            ConfirmGroundEscape(runner, 0);

            Assert.That(run.Status, Is.EqualTo(SimulationRunStatus.AwaitingDecision));
            Assert.That(run.Cells.GetCell(6, 0).Energy, Is.EqualTo(energy + gain));
            if (!equipped)
            {
                Assert.That(run.SecondWindRefunds, Is.Empty);
                return;
            }

            var receipt = run.SecondWindRefunds.Single();
            Assert.That(receipt.RabbitId, Is.EqualTo(rabbit.EntityId));
            Assert.That(receipt.Round, Is.EqualTo(1));
            Assert.That(receipt.Tick, Is.EqualTo(15), "The final tick belongs to the closing round.");
            Assert.That(receipt.Location, Is.EqualTo(new Vector2Int(6, 0)));
            Assert.That(receipt.EscapeKind, Is.EqualTo(SecondWindEscapeKind.OpenGround));
            Assert.That(receipt.EnergyBefore, Is.EqualTo(energy));
            Assert.That(receipt.EnergyGained, Is.EqualTo(gain));
        }

        [Test]
        public void FullEnergyEscapeLeavesCreditForTheNextEscapeAndCheckpointKeepsRoundHistory()
        {
            var cells = new Grid<SpeciesCell>(10, 1);
            cells.SetCell(0, 0, new SpeciesCell(Fox, energy: 1));
            var rabbit = new SpeciesCell(Rabbit, health: 2, energy: 20);
            cells.SetCell(2, 0, rabbit);
            var run = CreateRun(cells, 45);
            var runner = CreateRunner(run);

            ConfirmGroundEscape(runner, 0);
            Assert.That(run.SecondWindRefunds, Is.Empty);
            var escaped = run.Cells.GetCell(6, 0);
            run.Cells.SetCell(6, 0, escaped.WithEntity(escaped.SpeciesId, escaped.Health, 9, escaped.Age,
                escaped.FoodEaten, escaped.FoodReserve, escaped.IsAlpha));
            Move(run, 6, 0, 2);
            ConfirmGroundEscape(runner, 0);
            var firstRefund = run.SecondWindRefunds.Single();
            Assert.That(firstRefund.RabbitId, Is.EqualTo(rabbit.EntityId));
            Assert.That(firstRefund.EnergyGained, Is.EqualTo(4));

            Move(run, 6, 0, 2);
            ConfirmGroundEscape(runner, 0);
            Assert.That(run.SecondWindRefunds.Count, Is.EqualTo(1));
            AdvanceTo(runner, 45);
            var restored = runner.CreateCheckpoint().Restore();
            Assert.That(restored.GetRabbitJourneyStateFingerprint(), Is.EqualTo(run.GetRabbitJourneyStateFingerprint()));

            foreach (var branch in new[] { run, restored })
            {
                Assert.That(branch.ContinueWithoutUpgrade(), Is.True);
                Move(branch, 6, 0, 2);
                ConfirmGroundEscape(CreateRunner(branch), 0);
                Assert.That(branch.SecondWindRefunds.Select(refund => refund.Round), Is.EqualTo(new[] { 1, 2 }));
                Assert.That(branch.SecondWindRefunds.Last().RabbitId, Is.EqualTo(rabbit.EntityId));
                Assert.That(branch.SecondWindRefunds.Last().EnergyGained, Is.EqualTo(4));
                Assert.That(branch.Cells.GetCell(6, 0).Energy, Is.EqualTo(17));
            }
        }

        [Test]
        public void RabbitsCanEachEarnARefundOnDifferentTicksOfTheSameRound()
        {
            var cells = new Grid<SpeciesCell>(10, 7);
            var first = new SpeciesCell(Rabbit, health: 2, energy: 9);
            var second = new SpeciesCell(Rabbit, health: 2, energy: 12);
            cells.SetCell(2, 0, first);
            cells.SetCell(2, 6, second);
            cells.SetCell(0, 0, new SpeciesCell(Fox, energy: 1));
            var run = CreateRun(cells, 30);
            var runner = CreateRunner(run);

            ConfirmGroundEscape(runner, 0);
            run.Cells.SetCell(0, 6, new SpeciesCell(Fox, energy: 1));
            ConfirmGroundEscape(runner, 6);

            Assert.That(run.SecondWindRefunds.Select(refund => (refund.RabbitId, refund.Round, refund.Tick)),
                Is.EqualTo(new[] { (first.EntityId, 1, 15), (second.EntityId, 1, 30) }));
            Assert.That(run.Cells.GetCell(6, 0).Energy, Is.EqualTo(13));
            Assert.That(run.Cells.GetCell(6, 6).Energy, Is.EqualTo(16));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SameTickBurrowAndOpenGroundEscapesUseStableRabbitOrder(bool burrowFirst)
        {
            var cells = new Grid<SpeciesCell>(12, 8);
            var first = new SpeciesCell(Rabbit, health: 2, energy: burrowFirst ? 41 : 17);
            var second = new SpeciesCell(Rabbit, health: 2, energy: burrowFirst ? 17 : 41);
            var owner = burrowFirst ? first : second;
            var surface = burrowFirst ? second : first;
            cells.SetCell(7, 5, owner);
            cells.SetCell(2, 1, surface);
            cells.SetCell(0, 1, new SpeciesCell(Fox, energy: 1));
            var data = new CellularSimData(12, 8, new Dictionary<SpeciesId, float> { [Rabbit] = 0f, [Fox] = 0f },
                Rules, 100f, 0.1f, topology: cells.Topology);
            var run = CreateRun(cells, 14);
            var runner = new SpeciesSimulationRunner(run, data, upgradeLoadout: BurrowingUpgrades());

            AdvanceTo(runner, 7);
            Assert.That(run.Cells.GetCell(7, 5).Energy, Is.EqualTo(17));
            Move(run, 2, 1, 6);
            run.Cells.SetCell(5, 5, new SpeciesCell(Fox, energy: 1));
            AdvanceTo(runner, 14);
            Assert.That(run.TryGetCreatureHunt(owner.EntityId, out var hunt), Is.True);
            Assert.That(hunt.ClearTicks, Is.Zero);
            var replay = SpeciesSimulationRunner.RestoreCheckpoint(runner.CreateCheckpoint(), data);
            foreach (var branch in new[] { runner, replay })
            {
                var branchRun = branch.Run;
                Assert.That(branchRun.ContinueWithoutUpgrade(), Is.True);
                Move(branchRun, 5, 5, 6);
                AdvanceTo(branch, 15);

                Assert.That(branchRun.HiddenRabbitCount, Is.EqualTo(1));
                var refunds = branchRun.SecondWindRefunds;
                Assert.That(refunds.Select(refund => refund.RabbitId), Is.EqualTo(new[] { first.EntityId, second.EntityId }));
                Assert.That(refunds.All(refund => refund.Round == 2 && refund.Tick == 15 && refund.EnergyGained == 3),
                    Is.True);
                var burrowRefund = refunds.Single(refund => refund.RabbitId == owner.EntityId);
                Assert.That(burrowRefund.EscapeKind, Is.EqualTo(SecondWindEscapeKind.Burrow));
                Assert.That(burrowRefund.Location, Is.EqualTo(new Vector2Int(7, 5)));
                var surfaceRefund = refunds.Single(refund => refund.RabbitId == surface.EntityId);
                Assert.That(surfaceRefund.EscapeKind, Is.EqualTo(SecondWindEscapeKind.OpenGround));
                Assert.That(surfaceRefund.Location, Is.EqualTo(new Vector2Int(6, 1)));
                Assert.That(branchRun.Cells.GetCell(6, 1).Energy, Is.EqualTo(20));

                branchRun.Cells.SetCell(6, 5, SpeciesCell.Empty);
                AdvanceTo(branch, 16);
                Assert.That(branchRun.Cells.GetCell(7, 5).EntityId, Is.EqualTo(owner.EntityId));
                Assert.That(branchRun.Cells.GetCell(7, 5).Energy, Is.EqualTo(20));
            }
            Assert.That(replay.Run.GetRabbitJourneyStateFingerprint(), Is.EqualTo(run.GetRabbitJourneyStateFingerprint()));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BurrowEntryWithoutAnEstablishedPursuitGrantsNothing(bool brieflyTargeted)
        {
            var cells = new Grid<SpeciesCell>(8, 7);
            cells.SetCell(4, 3, new SpeciesCell(Rabbit, health: 2, energy: 41));
            var run = CreateRun(cells, 9);
            var runner = CreateRunner(run, burrows: true);
            AdvanceTo(runner, 1);
            var fox = new SpeciesCell(Fox, energy: 1);
            if (brieflyTargeted)
            {
                run.Cells.SetCell(2, 3, fox);
                AdvanceTo(runner, 2);
                Assert.That(run.TryGetCreatureHunt(fox.EntityId, out _), Is.True);
                Move(run, 2, 3, 3);
            }
            else run.Cells.SetCell(3, 3, fox);
            Assert.That(runner.AdvanceOneTick(), Is.True);

            Assert.That(run.HiddenRabbitCount, Is.EqualTo(1));
            Assert.That(run.SecondWindRefunds, Is.Empty);
        }
    }
}
