using System;
using UnityEditor;
using UnityEngine;

namespace SaltyGame.EditorTools
{
    public sealed class ProceduralWaterPreviewWindow : EditorWindow
    {
        ScenarioDefinitionAsset scenario;
        int seed = 10100;
        ProceduralWaterMap map;
        IGridTopology topology;
        string error;
        string warning;

        [MenuItem("Salty Game/Simulation/Procedural Water Preview")]
        static void Open()
        {
            var window = GetWindow<ProceduralWaterPreviewWindow>("Water Preview");
            window.scenario = Selection.activeObject as ScenarioDefinitionAsset;
            window.Rebuild();
        }

        void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            scenario = (ScenarioDefinitionAsset)EditorGUILayout.ObjectField(
                "Scenario", scenario, typeof(ScenarioDefinitionAsset), false);
            seed = EditorGUILayout.IntField("Journey seed", seed);
            var changed = EditorGUI.EndChangeCheck();
            if (GUILayout.Button("Use selected scenario"))
            {
                scenario = Selection.activeObject as ScenarioDefinitionAsset;
                changed = true;
            }
            if (GUILayout.Button("Reroll seed"))
            {
                seed = unchecked(seed + 1);
                changed = true;
            }

            if (scenario != null)
            {
                var serialized = new SerializedObject(scenario);
                serialized.Update();
                EditorGUILayout.PropertyField(serialized.FindProperty("proceduralWater"), true);
                if (serialized.ApplyModifiedProperties()) changed = true;
            }
            if (changed) Rebuild();
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Warning);
            if (warning != null) EditorGUILayout.HelpBox(warning, MessageType.Warning);
            if (map == null) return;

            EditorGUILayout.LabelField(topology.WrapEdges ? "Wrapped scenario" : "Bounded scenario");
            EditorGUILayout.LabelField("Green = land   ·   Sand = shore   ·   Blue = water", EditorStyles.miniLabel);
            var available = GUILayoutUtility.GetRect(0, Mathf.Max(80, position.height - 220),
                GUILayout.ExpandWidth(true));
            var size = Mathf.Min(available.width / map.Width, available.height / map.Height);
            if (size <= 0 || Event.current.type != EventType.Repaint) return;
            for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
            {
                var kind = map.GetCell(x, y);
                var color = kind == WaterMapCell.Water ? new Color(0.13f, 0.45f, 0.65f)
                    : kind == WaterMapCell.Shore ? new Color(0.78f, 0.69f, 0.43f)
                    : new Color(0.24f, 0.55f, 0.28f);
                EditorGUI.DrawRect(new Rect(available.x + x * size,
                    available.y + (map.Height - 1 - y) * size, size, size), color);
            }
        }

        void Rebuild()
        {
            map = null;
            topology = null;
            error = null;
            warning = null;
            if (scenario == null)
            {
                error = "Select a scenario to preview its water preset.";
                return;
            }
            try
            {
                var data = scenario.CreateRuntimeData();
                if (data.ProceduralWater == null)
                {
                    error = "Choose a water preset to generate a preview.";
                    return;
                }
                topology = data.Topology;
                map = ProceduralWaterGenerator.Generate(topology, data.ProceduralWater, seed);
                var land = 0;
                var shore = 0;
                foreach (var position in topology.PlayableCoordinates)
                {
                    var cell = map.GetCell(position.x, position.y);
                    if (cell == WaterMapCell.Land) land++;
                    else if (cell == WaterMapCell.Shore) shore++;
                }
                var plants = 0L;
                var total = 0L;
                foreach (var entry in data.StartingPopulations)
                {
                    total += entry.Value;
                    if (data.SpeciesRules[entry.Key].IsPlant || entry.Key == SpeciesIds.Plant) plants += entry.Value;
                }
                if (plants > land || total > land + shore)
                    warning = "The starting population does not fit this seed. Increase the map size or reduce the starting populations.";
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                error = exception.Message;
            }
        }
    }
}
