using System;
using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    public readonly struct LitterTrinketPayout
    {
        internal LitterTrinketPayout(JourneyTrinket trinket, int round, SpeciesBirthEvent birth)
        {
            Trinket = trinket;
            Round = round;
            Birth = birth;
        }

        public JourneyTrinket Trinket { get; }
        public int Round { get; }
        public SpeciesBirthEvent Birth { get; }
        public int FieldData => Trinket.RewardFieldData;
    }

    internal sealed class LitterTrinket
    {
        readonly JourneyTrinket trinket;
        readonly List<LitterTrinketPayout> payouts = new List<LitterTrinketPayout>();

        internal LitterTrinket(JourneyTrinket trinket)
        {
            this.trinket = trinket;
            Payouts = payouts.AsReadOnly();
        }

        internal IReadOnlyList<LitterTrinketPayout> Payouts { get; }

        internal void PayFirstLitter(int round, SpeciesBirthEvent birth, Action<int> creditFieldData)
        {
            if (birth.ChildEntityId <= 0 || (payouts.Count > 0 && payouts[payouts.Count - 1].Round >= round))
                return;

            var payout = new LitterTrinketPayout(trinket, round, birth);
            creditFieldData?.Invoke(payout.FieldData);
            payouts.Add(payout);
            Debug.Log($"{trinket.DisplayName} · Rabbit {birth.ParentEntityId} · round {round}, tick {birth.Tick}"
                + $" · +{payout.FieldData} FD");
        }

        internal void Restart() => payouts.Clear();

        internal LitterTrinket Copy()
        {
            var copy = new LitterTrinket(trinket);
            copy.payouts.AddRange(payouts);
            return copy;
        }
    }
}
