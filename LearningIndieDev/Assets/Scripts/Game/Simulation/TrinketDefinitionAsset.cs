using UnityEngine;

namespace SaltyGame
{
    [CreateAssetMenu(fileName = "Trinket", menuName = "Salty Game/Trinket")]
    public sealed class TrinketDefinitionAsset : ScriptableObject
    {
        [SerializeField] string trinketId;
        [SerializeField] string displayName;
        [SerializeField] JourneyTrinketEffect effect;
        [SerializeField, Min(1)] int rewardFieldData = 10;

        public bool TryResolve(out JourneyTrinket trinket, out string error)
        {
            trinket = null;
            if (string.IsNullOrWhiteSpace(trinketId) || string.IsNullOrWhiteSpace(displayName))
            {
                error = "A Trinket needs a stable ID and a display name.";
                return false;
            }

            if (effect != JourneyTrinketEffect.FieldDataOnDecliningRoundSkip || rewardFieldData <= 0)
            {
                error = "Choose a supported Trinket effect and a positive Field Data reward.";
                return false;
            }

            trinket = new JourneyTrinket(trinketId.Trim(), displayName.Trim(), effect, rewardFieldData);
            error = string.Empty;
            return true;
        }
    }
}
