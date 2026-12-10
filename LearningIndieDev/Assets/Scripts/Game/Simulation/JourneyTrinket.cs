namespace SaltyGame
{
    public enum JourneyTrinketEffect
    {
        None = 0,
        FieldDataOnDecliningRoundSkip = 1,
    }

    /// <summary>Authored Trinket settings frozen for a single journey.</summary>
    public sealed class JourneyTrinket
    {
        internal JourneyTrinket(string id, string displayName, JourneyTrinketEffect effect, int rewardFieldData)
        {
            Id = id;
            DisplayName = displayName;
            Effect = effect;
            RewardFieldData = rewardFieldData;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public JourneyTrinketEffect Effect { get; }
        public int RewardFieldData { get; }
    }
}
