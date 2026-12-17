using System;
using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    public enum SecondWindEscapeKind { OpenGround, Burrow }

    public readonly struct SecondWindRefund
    {
        internal SecondWindRefund(long rabbitId, SecondWindEscapeKind escapeKind, int round, int tick,
            Vector2Int location, int energyBefore, int energyGained)
        {
            RabbitId = rabbitId;
            EscapeKind = escapeKind;
            Round = round;
            Tick = tick;
            Location = location;
            EnergyBefore = energyBefore;
            EnergyGained = energyGained;
        }

        public long RabbitId { get; }
        public SecondWindEscapeKind EscapeKind { get; }
        public int Round { get; }
        public int Tick { get; }
        public Vector2Int Location { get; }
        public int EnergyBefore { get; }
        public int EnergyGained { get; }
    }

    internal sealed class SecondWind
    {
        readonly List<SecondWindRefund> refunds = new List<SecondWindRefund>();
        readonly HashSet<long> refundedThisRound = new HashSet<long>();
        readonly SortedDictionary<long, SecondWindRefund> candidates = new SortedDictionary<long, SecondWindRefund>();
        int round;
        int tick;
        int energyLimit;

        internal SecondWind(int energyRefund)
        {
            EnergyRefund = energyRefund;
            Refunds = refunds.AsReadOnly();
        }

        internal int EnergyRefund { get; }
        internal IReadOnlyList<SecondWindRefund> Refunds { get; }
        internal void BeginTick(int round, int tick, int maximumEnergy)
        {
            if (this.round != round) refundedThisRound.Clear();
            this.round = round;
            this.tick = tick;
            energyLimit = maximumEnergy > 0 ? maximumEnergy : int.MaxValue;
            candidates.Clear();
        }

        internal void Consider(SpeciesCell rabbit, Vector2Int location, SecondWindEscapeKind kind)
        {
            var amount = Math.Min(EnergyRefund, energyLimit - rabbit.Energy);
            if (amount <= 0 || refundedThisRound.Contains(rabbit.EntityId))
                return;

            // A Rabbit can escape more than one Fox on the same tick. Keep one candidate per identity.
            candidates.TryAdd(rabbit.EntityId,
                new SecondWindRefund(rabbit.EntityId, kind, round, tick, location, rabbit.Energy, amount));
        }

        internal void Apply(Grid<SpeciesCell> cells, RabbitBurrows burrows)
        {
            foreach (var refund in candidates.Values)
            {
                var location = refund.Location;
                if (refund.EscapeKind == SecondWindEscapeKind.Burrow)
                {
                    if (burrows?.TryApplySecondWind(refund, energyLimit) != true) continue;
                }
                else
                {
                    var rabbit = cells.GetCell(location.x, location.y);
                    if (rabbit.EntityId != refund.RabbitId) continue;
                    cells.SetCell(location.x, location.y, RestoreEnergy(rabbit, refund.EnergyGained, energyLimit));
                }

                refundedThisRound.Add(refund.RabbitId);
                refunds.Add(refund);
                Debug.Log($"Second Wind · Rabbit {refund.RabbitId} · {refund.EscapeKind} at {location.x},{location.y}"
                    + $" · round {refund.Round}, tick {refund.Tick} · +{refund.EnergyGained} energy");
            }
            candidates.Clear();
        }

        internal static SpeciesCell RestoreEnergy(SpeciesCell rabbit, int gain, int limit)
        {
            var energy = rabbit.Energy + gain;
            return rabbit.WithEntity(rabbit.SpeciesId, rabbit.Health, energy, rabbit.Age,
                rabbit.FoodEaten, rabbit.FoodReserve, rabbit.IsAlpha,
                energyRemainder: energy >= limit ? 0f : rabbit.EnergyRemainder);
        }

        internal void Restart()
        {
            refunds.Clear();
            refundedThisRound.Clear();
            candidates.Clear();
            round = 0;
        }

        internal SecondWind Copy()
        {
            var copy = new SecondWind(EnergyRefund) { round = round };
            copy.refunds.AddRange(refunds);
            copy.refundedThisRound.UnionWith(refundedThisRound);
            return copy;
        }
    }
}
