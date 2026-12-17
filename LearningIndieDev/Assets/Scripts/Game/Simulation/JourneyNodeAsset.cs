using System;
using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    [CreateAssetMenu(menuName = "Salty Game/Journey/Node", fileName = "JourneyNode")]
    public sealed class JourneyNodeAsset : ScriptableObject
    {
        [SerializeField] string nodeId;
        [SerializeField] string displayName;
        [SerializeField, TextArea] string description;
        [SerializeField] JourneyNodeKind kind;
        [SerializeField, Min(0)] int row;
        [SerializeField, Min(0)] int column;
        [SerializeField] bool playableInPrototype;
        [SerializeField] SpeciesUpgradeAsset conditionUpgrade;
        [SerializeField] string[] rewardMutationIds = Array.Empty<string>();
        [SerializeField, Min(0)] int dataReward;
        [SerializeField] JourneyNodeAsset[] nextNodes = Array.Empty<JourneyNodeAsset>();
        [SerializeField, Min(1)] int refreshRabbits = 10;
        [SerializeField, Min(1)] int refreshPlants = 10;
        [SerializeField, Min(1)] int eventPlantGain = 10;
        [SerializeField, Min(1)] int eventPlantLoss = 5;
        [SerializeField, Range(0, 100)] int eventGainPercent = 50;
        [SerializeField] TrinketDefinitionAsset trinketOffer;
        [SerializeField] TrinketDefinitionAsset[] additionalTrinketOffers = Array.Empty<TrinketDefinitionAsset>();
        [SerializeField, Min(1), Tooltip("Default Field Data price for Trinkets without their own price.")]
        int trinketPrice = 20;
        [SerializeField, Tooltip("Optional terrain alternative to the normal Rest Stop refresh choices.")]
        TerrainUpgradeAsset terrainUpgrade;

        public string NodeId => nodeId;
        public string DisplayName => displayName;
        public string Description => description;
        public JourneyNodeKind Kind => kind;
        public int Row => row;
        public int Column => column;
        public bool PlayableInPrototype => playableInPrototype;
        public IReadOnlyList<string> RewardMutationIds => rewardMutationIds;
        public int DataReward => dataReward;
        public IReadOnlyList<JourneyNodeAsset> NextNodes => nextNodes;

        public JourneyPopulationEncounter CreatePopulationEncounter()
        {
            if (!playableInPrototype || (kind != JourneyNodeKind.Refresh && kind != JourneyNodeKind.Event)
                || refreshRabbits < 1 || refreshPlants < 1 || eventPlantGain < 1 || eventPlantLoss < 1
                || eventGainPercent < 0 || eventGainPercent > 100)
                throw new InvalidOperationException($"Invalid population encounter '{nodeId}'.");
            var offers = new List<JourneyTrinket>();
            if (trinketOffer != null) AddOffer(trinketOffer);
            foreach (var additional in additionalTrinketOffers ?? Array.Empty<TrinketDefinitionAsset>())
                AddOffer(additional);
            TerrainUpgrade resolvedTerrainUpgrade = null;
            if (terrainUpgrade != null)
            {
                if (kind != JourneyNodeKind.Refresh)
                    throw new InvalidOperationException($"Terrain upgrade on '{nodeId}' needs a refresh node.");
                if (!terrainUpgrade.TryResolve(out resolvedTerrainUpgrade, out var error))
                    throw new InvalidOperationException($"Terrain upgrade on '{nodeId}' is invalid: {error}");
            }
            return new JourneyPopulationEncounter(nodeId, displayName, description, kind,
                refreshRabbits, refreshPlants, eventPlantGain, eventPlantLoss, eventGainPercent, offers, trinketPrice,
                resolvedTerrainUpgrade);

            void AddOffer(TrinketDefinitionAsset asset)
            {
                if (kind != JourneyNodeKind.Refresh)
                    throw new InvalidOperationException($"Trinket offer '{nodeId}' needs a refresh node.");
                if (asset == null)
                    throw new InvalidOperationException($"Trinket offer '{nodeId}' contains an empty item.");
                if (!asset.TryResolve(out var offer, out var error))
                    throw new InvalidOperationException($"Trinket offer '{nodeId}' is invalid: {error}");
                if (offer.FieldDataPrice == 0 && trinketPrice <= 0)
                    throw new InvalidOperationException($"Set a positive price for '{offer.DisplayName}' at '{nodeId}'.");
                if (offers.Exists(existing => string.Equals(existing.Id, offer.Id, StringComparison.Ordinal)))
                    throw new InvalidOperationException($"Trinket offer '{nodeId}' contains duplicate item '{offer.Id}'.");
                offers.Add(offer);
            }
        }

        public bool TryCreateCondition(out SpeciesUpgradeSnapshot condition, out string error)
        {
            condition = null;
            error = string.Empty;
            if (kind != JourneyNodeKind.Condition || !playableInPrototype)
            {
                error = "This journey node is not a playable condition.";
                return false;
            }

            if (conditionUpgrade == null)
            {
                error = "This journey condition has no authored effect.";
                return false;
            }

            return conditionUpgrade.TryCreateSnapshot(out condition, out error);
        }
    }

    // Resolved once when preparing a journey; later asset edits cannot change it.
    public sealed class JourneyPopulationEncounter
    {
        public JourneyPopulationEncounter(string id, string name, string description, JourneyNodeKind kind,
            int rabbits, int plants, int gain, int loss, int gainPercent,
            IEnumerable<JourneyTrinket> trinketOffers = null, int trinketPrice = 0, TerrainUpgrade terrainUpgrade = null)
        {
            Id = id; Name = name; Description = description; Kind = kind;
            Rabbits = rabbits; Plants = plants; Gain = gain; Loss = loss; GainPercent = gainPercent;
            TrinketOffers = new List<JourneyTrinket>(trinketOffers ?? Array.Empty<JourneyTrinket>()).AsReadOnly();
            TrinketPrice = trinketPrice;
            TerrainUpgrade = terrainUpgrade;
        }
        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public JourneyNodeKind Kind { get; }
        public int Rabbits { get; }
        public int Plants { get; }
        public int Gain { get; }
        public int Loss { get; }
        public int GainPercent { get; }
        public IReadOnlyList<JourneyTrinket> TrinketOffers { get; }
        public int TrinketPrice { get; }
        public TerrainUpgrade TerrainUpgrade { get; }

        public int GetTrinketPrice(JourneyTrinket trinket) =>
            trinket.FieldDataPrice > 0 ? trinket.FieldDataPrice : TrinketPrice;

        public int EventAmount(int runSeed)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (var character in Id) hash = (hash ^ character) * 16777619;
                return new System.Random(runSeed ^ (int)hash).Next(100) < GainPercent ? Gain : -Loss;
            }
        }
    }
}
