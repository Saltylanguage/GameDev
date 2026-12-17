using UnityEngine;

namespace SaltyGame
{
    [CreateAssetMenu(fileName = "Trinket", menuName = "Salty Game/Trinket")]
    public sealed class TrinketDefinitionAsset : ScriptableObject
    {
        [SerializeField] string trinketId;
        [SerializeField] string displayName;
        [SerializeField] JourneyTrinketEffect effect;
        [SerializeField, Min(0), Tooltip("Field Data charged at the Rest Stop. Zero uses the node's default price.")]
        int fieldDataPrice;
        [SerializeField, Min(1)] int rewardFieldData = 10;
        [SerializeField, Min(1)] int energyRefund = 4;

        public bool TryResolve(out JourneyTrinket trinket, out string error)
        {
            trinket = null;
            if (string.IsNullOrWhiteSpace(trinketId) || string.IsNullOrWhiteSpace(displayName))
            {
                error = "A Trinket needs a stable ID and a display name.";
                return false;
            }

            if (fieldDataPrice < 0)
            {
                error = "Set a positive Field Data price, or use zero for the Rest Stop default.";
                return false;
            }

            var validEffect = effect switch
            {
                JourneyTrinketEffect.FieldDataOnDecliningRoundSkip or JourneyTrinketEffect.FieldDataOnFirstLitter
                    => rewardFieldData > 0,
                JourneyTrinketEffect.EnergyOnEscape => energyRefund > 0,
                _ => false,
            };
            if (!validEffect)
            {
                error = "Choose a supported Trinket effect and a positive amount for that effect.";
                return false;
            }

            trinket = new JourneyTrinket(trinketId.Trim(), displayName.Trim(), effect,
                effect is JourneyTrinketEffect.FieldDataOnDecliningRoundSkip or JourneyTrinketEffect.FieldDataOnFirstLitter
                    ? rewardFieldData : 0,
                effect == JourneyTrinketEffect.EnergyOnEscape ? energyRefund : 0,
                fieldDataPrice);
            error = string.Empty;
            return true;
        }
    }
}
