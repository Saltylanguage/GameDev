using UnityEngine;

namespace SaltyGame
{
    [CreateAssetMenu(menuName = "Salty Game/Journey/Terrain Upgrade", fileName = "Terrain Upgrade")]
    public sealed class TerrainUpgradeAsset : ScriptableObject
    {
        [SerializeField] string upgradeId;
        [SerializeField] string displayName;
        [SerializeField, Range(1, TerrainUpgrade.MaxShrubCount),
            Tooltip("How many shelter shrubs to plant in one Rest Stop choice.")]
        int shrubCount = 3;

        public bool TryResolve(out TerrainUpgrade upgrade, out string error)
        {
            upgrade = null;
            if (string.IsNullOrWhiteSpace(upgradeId) || string.IsNullOrWhiteSpace(displayName))
            {
                error = "Set a stable upgrade ID and display name.";
                return false;
            }

            if (shrubCount < 1 || shrubCount > TerrainUpgrade.MaxShrubCount)
            {
                error = $"Set Shrub Count between 1 and {TerrainUpgrade.MaxShrubCount}.";
                return false;
            }

            upgrade = new TerrainUpgrade(upgradeId.Trim(), displayName.Trim(), shrubCount);
            error = string.Empty;
            return true;
        }
    }
}
