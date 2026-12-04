using System;
using UnityEngine;

namespace SaltyGame
{
    [CreateAssetMenu(menuName = "Salty Game/Species/Creature Name Library", fileName = "CreatureNameLibrary")]
    public sealed class CreatureNameLibraryAsset : ScriptableObject
    {
        [Serializable]
        struct SpeciesNames
        {
            [SerializeField] internal string speciesId;
            [SerializeField] internal string[] names;
        }

        [SerializeField] SpeciesNames[] speciesNames = Array.Empty<SpeciesNames>();

        public string GetName(SpeciesId species, long entityId)
        {
            if (!species.IsValid || entityId <= 0) return null;

            foreach (var pool in speciesNames)
            {
                if (!string.Equals(pool.speciesId, species.Value, StringComparison.Ordinal)
                    || pool.names == null || pool.names.Length == 0)
                {
                    continue;
                }

                // Mix the stable ID so naming does not consume any simulation randomness.
                var mixedId = unchecked((ulong)entityId * 11400714819323198485UL);
                var index = (int)((mixedId >> 32) % (ulong)pool.names.Length);
                for (var checkedNames = 0; checkedNames < pool.names.Length; checkedNames++)
                {
                    var candidate = pool.names[index];
                    if (!string.IsNullOrWhiteSpace(candidate)) return candidate.Trim();
                    index = (index + 1) % pool.names.Length;
                }
            }

            return null;
        }
    }
}
