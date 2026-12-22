using System;
using System.Collections.Generic;
using System.Globalization;
using Noesis;
using UnityEngine;
using UnityEngine.Rendering;

namespace SaltyGame
{
    public sealed partial class VM_GalapagOS_Desktop
    {
        IReadOnlyList<ScenarioDefinitionAsset> plannerWaterScenarios;
        string plannerWaterChoice = "Scenario";
        string plannerSeedText = VM_ExpeditionSetup.DefaultSeed.ToString(CultureInfo.InvariantCulture);
        int plannerWaterSize = 60;
        int plannerRiverWidth = 2;
        bool plannerRiverVertical;
        bool plannerWaterValid;
        string plannerWaterStatus = string.Empty;
        Texture2D plannerWaterTexture;
        TextureSource plannerWaterPreview;

        public DelegateCommand SelectPlannerWaterCommand { get; private set; }
        public DelegateCommand AdjustPlannerWaterSizeCommand { get; private set; }
        public DelegateCommand AdjustPlannerRiverWidthCommand { get; private set; }
        public DelegateCommand RerollPlannerSeedCommand { get; private set; }

        public string PlannerSeedText
        {
            get => plannerSeedText;
            set
            {
                if (plannerSeedText == value) return;
                plannerSeedText = value ?? string.Empty;
                OnPropertyChanged();
                RefreshPlannerWaterPreview();
            }
        }

        public int PlannerSeed => int.TryParse(plannerSeedText, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var seed) ? seed : VM_ExpeditionSetup.DefaultSeed;
        public string PlannerWaterChoiceLabel => "Water · " + (plannerWaterChoice == "Scenario" ? "Scenario default" : plannerWaterChoice);
        public string PlannerWaterSizeText => $"Size · {plannerWaterSize}%";
        public string PlannerRiverWidthText => $"Width · {plannerRiverWidth} cells";
        public bool PlannerRiverVertical
        {
            get => plannerRiverVertical;
            set
            {
                if (plannerRiverVertical == value) return;
                plannerRiverVertical = value;
                OnPropertyChanged();
                RefreshPlannerWaterPreview();
            }
        }
        public Visibility PlannerWaterSizeVisibility => plannerWaterChoice == "Pond"
            || plannerWaterChoice == "Lake" || plannerWaterChoice == "Island" ? Visibility.Visible : Visibility.Collapsed;
        public Visibility PlannerRiverVisibility => plannerWaterChoice == "River" ? Visibility.Visible : Visibility.Collapsed;
        public string PlannerWaterStatus => plannerWaterStatus;
        public TextureSource PlannerWaterPreview => plannerWaterPreview;
        public bool CanLaunchPlannerWater => plannerWaterValid;
        public string PlannerWaterSignature => FormattableString.Invariant(
            $"{plannerWaterChoice}|{plannerWaterSize}|{plannerRiverWidth}|{plannerRiverVertical}");

        public ProceduralWaterSettings CreatePlannerWaterOverride()
        {
            if (plannerWaterChoice == "Scenario") return null;
            var preset = plannerWaterChoice == "Dry" ? WaterMapPreset.None
                : (WaterMapPreset)Enum.Parse(typeof(WaterMapPreset), plannerWaterChoice);
            return new ProceduralWaterSettings(preset, plannerWaterSize, plannerRiverWidth, plannerRiverVertical);
        }

        public void BindPlannerWaterScenarios(IReadOnlyList<ScenarioDefinitionAsset> scenarios)
        {
            plannerWaterScenarios = scenarios;
            RefreshPlannerWaterPreview();
        }

        void InitializePlannerWaterCommands()
        {
            SelectPlannerWaterCommand = new DelegateCommand(parameter =>
            {
                var choice = parameter?.ToString();
                if (choice != "Scenario" && choice != "Dry" && choice != "Pond"
                    && choice != "Lake" && choice != "River" && choice != "Island") return;
                if (choice == "Island" && plannerWaterChoice != "Island") plannerWaterSize = 90;
                else if (plannerWaterChoice == "Island" && choice != "Island") plannerWaterSize = 60;
                plannerWaterChoice = choice;
                NotifyPlannerWaterControls();
            });
            AdjustPlannerWaterSizeCommand = new DelegateCommand(parameter =>
            {
                if (int.TryParse(parameter?.ToString(), out var change))
                {
                    plannerWaterSize = Mathf.Clamp(plannerWaterSize + change, 10, 90);
                    NotifyPlannerWaterControls();
                }
            });
            AdjustPlannerRiverWidthCommand = new DelegateCommand(parameter =>
            {
                if (int.TryParse(parameter?.ToString(), out var change))
                {
                    plannerRiverWidth = Mathf.Clamp(plannerRiverWidth + change, 1, 12);
                    NotifyPlannerWaterControls();
                }
            });
            RerollPlannerSeedCommand = new DelegateCommand(() =>
                PlannerSeedText = unchecked(PlannerSeed + 1).ToString(CultureInfo.InvariantCulture));
        }

        void NotifyPlannerWaterControls()
        {
            OnPropertyChanged(nameof(PlannerWaterChoiceLabel));
            OnPropertyChanged(nameof(PlannerWaterSizeText));
            OnPropertyChanged(nameof(PlannerRiverWidthText));
            OnPropertyChanged(nameof(PlannerWaterSizeVisibility));
            OnPropertyChanged(nameof(PlannerRiverVisibility));
            RefreshPlannerWaterPreview();
        }

        void RefreshPlannerWaterPreview()
        {
            plannerWaterValid = false;
            ReleasePlannerWaterPreview();
            try
            {
                if (!int.TryParse(plannerSeedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
                    throw new ArgumentException("Enter a whole-number Journey seed.");
                ScenarioDefinitionAsset scenario = null;
                if (plannerWaterScenarios != null)
                    foreach (var candidate in plannerWaterScenarios)
                        if (candidate != null && string.Equals(candidate.name, plannerScenarioId, StringComparison.OrdinalIgnoreCase))
                        {
                            scenario = candidate;
                            break;
                        }
                if (scenario == null) throw new InvalidOperationException("The selected scenario is unavailable.");

                var scenarioData = scenario.CreateRuntimeData();
                var waterOverride = CreatePlannerWaterOverride();
                if (waterOverride?.Preset == WaterMapPreset.Island && scenarioData.WrapEdges)
                    throw new InvalidOperationException("Island requires a bounded scenario. Go back to step 1 and choose Five Species Sandbox.");
                var data = scenarioData.WithLaunchWater(waterOverride);
                var map = ProceduralWaterGenerator.Generate(data.Topology,
                    data.ProceduralWater ?? new ProceduralWaterSettings(), seed);
                var land = 0;
                var shore = 0;
                var water = 0;
                // Give the UI a larger, pixel-preserving texture so its sampler keeps
                // the cell boundaries legible when the preview is displayed.
                var pixelScale = Mathf.Clamp(2048 / Math.Max(map.Width, map.Height), 1, 8);
                var textureWidth = checked(map.Width * pixelScale);
                var textureHeight = checked(map.Height * pixelScale);
                var pixels = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                    ? null : new Color32[checked(textureWidth * textureHeight)];
                for (var y = 0; y < map.Height; y++)
                for (var x = 0; x < map.Width; x++)
                {
                    var kind = data.Topology.IsPlayableCell(x, y) ? map.GetCell(x, y) : WaterMapCell.Water;
                    if (kind == WaterMapCell.Land) land++;
                    else if (kind == WaterMapCell.Shore) shore++;
                    else water++;
                    if (pixels != null)
                    {
                        var color = kind == WaterMapCell.Land ? new Color32(91, 145, 66, 255)
                            : kind == WaterMapCell.Shore ? new Color32(199, 174, 106, 255)
                            : new Color32(35, 107, 153, 255);
                        for (var dy = 0; dy < pixelScale; dy++)
                        for (var dx = 0; dx < pixelScale; dx++)
                            pixels[x * pixelScale + dx + (y * pixelScale + dy) * textureWidth] = color;
                    }
                }
                long plants = 0, population = 0;
                foreach (var entry in data.StartingPopulations)
                {
                    population += entry.Value;
                    if (data.SpeciesRules[entry.Key].IsPlant || entry.Key == SpeciesIds.Plant) plants += entry.Value;
                }
                if (plants > land || population > land + shore)
                    throw new InvalidOperationException("The starting population does not fit this map. Change the water size or seed.");

                if (pixels != null)
                {
                    plannerWaterTexture = new Texture2D(textureWidth, textureHeight, UnityEngine.TextureFormat.RGBA32, false)
                    {
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp,
                        hideFlags = HideFlags.DontSave,
                    };
                    plannerWaterTexture.SetPixels32(pixels);
                    plannerWaterTexture.Apply(false, false);
                    if (plannerWaterTexture.GetNativeTexturePtr() != IntPtr.Zero)
                        plannerWaterPreview = new TextureSource(plannerWaterTexture);
                }
                plannerWaterStatus = $"{(data.WrapEdges ? "Wrapped" : "Bounded")} · {land} land · {shore} shore · {water} water";
                plannerWaterValid = true;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                plannerWaterStatus = exception.Message;
            }
            OnPropertyChanged(nameof(PlannerWaterStatus));
            OnPropertyChanged(nameof(PlannerWaterPreview));
            OnPropertyChanged(nameof(CanLaunchPlannerWater));
            LaunchPlannerCommand?.RaiseCanExecuteChanged();
        }

        void ReleasePlannerWaterPreview()
        {
            plannerWaterPreview = null;
            if (plannerWaterTexture == null) return;
            if (Application.isPlaying) Destroy(plannerWaterTexture);
            else DestroyImmediate(plannerWaterTexture);
            plannerWaterTexture = null;
        }
    }
}
