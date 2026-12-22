using System;
using SaltyGame;
using UnityEditor;
using UnityEngine;

namespace SaltyGame.EditorTools
{
    public static class CreateFoxJourneyProof
    {
        const string Source = "Assets/Data/ProductionData/CellularSimulation/Species/Journey";
        const string Folder = "Assets/Data/TestData/ForestEdgeFoxProof";
        const string DefaultMap = Source + "/ForestEdgeJourney.asset";

        [MenuItem("Salty Game/Journey/Create Forest Edge Fox Proof")]
        public static void Create()
        {
            var defaultMap = AssetDatabase.LoadAssetAtPath<JourneyMapAsset>(DefaultMap);
            if (defaultMap == null) throw new InvalidOperationException("The Forest Edge map is missing.");
            if (AssetDatabase.IsValidFolder(Folder))
                throw new InvalidOperationException("The Fox proof folder already exists. Inspect its assets before recreating it.");

            AssetDatabase.CreateFolder("Assets/Data/TestData", "ForestEdgeFoxProof");
            var water = CloneNode("WaterTable", "FoxWaterTable", "fox-water-table", "WATER TABLE",
                "Continue the Fox expedition beside the water.");
            var grove = CloneNode("BurrowStudy", "FoxShelteredGrove", "fox-sheltered-grove", "SHELTERED GROVE",
                "Continue the Fox expedition in sheltered ground.");
            var seedfall = CloneNode("Seedfall", "FoxSeedfall", "fox-seedfall", "SEEDFALL",
                "Plants spread seeds 10 percentage points more often in the next cycle.");
            var cache = CloneNode("SeedCache", "FoxSeedCache", "fox-seed-cache", "SEED CACHE",
                "An uncertain cache could renew the food supply or spoil existing Plants. You may leave it alone.");
            var first = CloneNode("FirstCycle", "FoxFirstCycle", "fox-first-cycle", "FOREST EDGE",
                "Run the first six phases in one living ecosystem.");
            var opening = CloneNode("ForestEdgeStart", "FoxOpening", "fox-opening", "CREEK BEND",
                "Choose one Fox Mutation before the first cycle.");

            SetNext(water);
            SetNext(grove);
            SetNext(seedfall, water);
            SetNext(cache, grove);
            SetNext(first, seedfall, cache);
            SetNext(opening, first);
            var openingFields = new SerializedObject(opening);
            var mutations = openingFields.FindProperty("rewardMutationIds");
            var ids = new[]
            {
                SpeciesUpgradeCatalog.RelentlessPursuitId, SpeciesUpgradeCatalog.PiercingBiteId,
                SpeciesUpgradeCatalog.HuntUrgencyId, SpeciesUpgradeCatalog.BroodDriveId
            };
            mutations.arraySize = ids.Length;
            for (var i = 0; i < ids.Length; i++) mutations.GetArrayElementAtIndex(i).stringValue = ids[i];
            openingFields.ApplyModifiedPropertiesWithoutUndo();

            var map = ScriptableObject.CreateInstance<JourneyMapAsset>();
            map.name = "ForestEdgeFoxProof";
            AssetDatabase.CreateAsset(map, Folder + "/ForestEdgeFoxProof.asset");
            var mapFields = new SerializedObject(map);
            mapFields.FindProperty("scenarioId").stringValue = "ForestEdge";
            mapFields.FindProperty("playerSpeciesId").stringValue = "fox";
            mapFields.FindProperty("startNode").objectReferenceValue = opening;
            var nodes = new[] { opening, first, seedfall, cache, water, grove };
            var centers = new[]
            {
                new Vector2(.08f, .5f), new Vector2(.36f, .5f), new Vector2(.62f, .28f),
                new Vector2(.62f, .72f), new Vector2(.9f, .28f), new Vector2(.9f, .72f)
            };
            var entries = mapFields.FindProperty("nodes");
            var placements = mapFields.FindProperty("nodePlacements");
            entries.arraySize = nodes.Length;
            placements.arraySize = nodes.Length;
            for (var i = 0; i < nodes.Length; i++)
            {
                entries.GetArrayElementAtIndex(i).objectReferenceValue = nodes[i];
                var placement = placements.GetArrayElementAtIndex(i);
                placement.FindPropertyRelative("node").objectReferenceValue = nodes[i];
                placement.FindPropertyRelative("normalizedCenter").vector2Value = centers[i];
            }
            mapFields.ApplyModifiedPropertiesWithoutUndo();

            var defaultFields = new SerializedObject(defaultMap);
            var variants = defaultFields.FindProperty("speciesVariants");
            var index = variants.arraySize;
            variants.arraySize = index + 1;
            variants.GetArrayElementAtIndex(index).objectReferenceValue = map;
            defaultFields.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            if (!map.ValidateOverlayLayout(out var error)) throw new InvalidOperationException(error);
            Debug.Log("[Salty] Created Forest Edge Fox proof route.");
        }

        static JourneyNodeAsset CloneNode(string sourceName, string fileName, string id, string title, string description)
        {
            var source = AssetDatabase.LoadAssetAtPath<JourneyNodeAsset>(Source + "/" + sourceName + ".asset");
            if (source == null) throw new InvalidOperationException("Missing node " + sourceName);
            var node = ScriptableObject.CreateInstance<JourneyNodeAsset>();
            EditorUtility.CopySerialized(source, node);
            node.name = fileName;
            AssetDatabase.CreateAsset(node, Folder + "/" + fileName + ".asset");
            var fields = new SerializedObject(node);
            fields.FindProperty("nodeId").stringValue = id;
            fields.FindProperty("displayName").stringValue = title;
            fields.FindProperty("description").stringValue = description;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return node;
        }

        static void SetNext(JourneyNodeAsset node, params JourneyNodeAsset[] next)
        {
            var fields = new SerializedObject(node);
            var links = fields.FindProperty("nextNodes");
            links.arraySize = next.Length;
            for (var i = 0; i < next.Length; i++) links.GetArrayElementAtIndex(i).objectReferenceValue = next[i];
            fields.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
