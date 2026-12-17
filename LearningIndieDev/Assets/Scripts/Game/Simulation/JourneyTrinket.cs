namespace SaltyGame
{
    public enum JourneyTrinketEffect
    {
        None = 0,
        FieldDataOnDecliningRoundSkip = 1,
        EnergyOnEscape = 2,
        FieldDataOnFirstLitter = 3,
    }

    /// <summary>Authored Trinket settings frozen for a single journey.</summary>
    public sealed class JourneyTrinket
    {
        internal JourneyTrinket(string id, string displayName, JourneyTrinketEffect effect, int rewardFieldData,
            int energyRefund, int fieldDataPrice)
        {
            Id = id;
            DisplayName = displayName;
            Effect = effect;
            RewardFieldData = rewardFieldData;
            EnergyRefund = energyRefund;
            FieldDataPrice = fieldDataPrice;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public JourneyTrinketEffect Effect { get; }
        public int RewardFieldData { get; }
        public int EnergyRefund { get; }
        public int FieldDataPrice { get; }
    }

    public sealed class JourneyTrinketPurchaseReceipt
    {
        internal JourneyTrinketPurchaseReceipt(JourneyTrinket trinket, int fieldDataBefore, int fieldDataAfter)
        {
            Trinket = trinket;
            FieldDataBefore = fieldDataBefore;
            FieldDataAfter = fieldDataAfter;
        }

        public JourneyTrinket Trinket { get; }
        public int FieldDataBefore { get; }
        public int FieldDataAfter { get; }
    }
}
