using System.ComponentModel;
using Noesis;
using UnityEngine;
using UnityEngine.U2D;

namespace SaltyGame
{
    public sealed class SpeciesSimulationNoesisHost : MonoBehaviour
    {
        [Header("Serialized Composition")]
        [SerializeField] SpeciesSimulationPreview preview;
        [SerializeField] Camera uiCamera;
        [SerializeField] NoesisView view;
        [SerializeField] VM_SimulationShell viewModel;
        [SerializeField] VM_SimulationBoard boardViewModel;
        [SerializeField] Helper_ProfileSession profileSession;
        [SerializeField] Helper_SceneTransition sceneTransition;

        [Header("UI Assets")]
        [SerializeField] NoesisXaml xaml;
        [SerializeField] SpriteAtlas animalAtlas;
        [SerializeField] SpriteAtlas terrainAtlas;
        [SerializeField] Sprite foxSprite;
        [SerializeField] Sprite rabbitSprite;
        [SerializeField] bool enableNoesisUi = true;

        SpeciesSimulationBoard simulationBoard;
        int lastReactionTick = -1;
        SimulationRunState lastReactionRun;
        bool profileLaunchActive;
        SimulationRunState trackedProfileRun;
        int trackedProfileTick;

        void Start()
        {
            if (!enableNoesisUi || xaml == null)
            {
                return;
            }

            if (preview == null
                || uiCamera == null
                || view == null
                || viewModel == null
                || boardViewModel == null)
            {
                Debug.LogError(
                    "SpeciesSimulationNoesisHost requires serialized preview, camera, view, shell VM, and board VM references.",
                    this);
                return;
            }

            view.enabled = false;
            view.Xaml = xaml;
            view.enabled = true;

            if (view.Content == null)
            {
                Debug.LogError("SpeciesSimulationNoesisHost could not load its XAML content.", this);
                return;
            }

            var hasLaunchRequest = Helper_SceneTransition.TryConsumeSimulationLaunch(out var launch);
            if (hasLaunchRequest)
            {
                if (profileSession == null
                    || !profileSession.Current.HasLoadedProfile
                    || profileSession.Current.ProfileId != launch.ProfileId)
                {
                    RecoverProfileSelection("The selected profile could not be loaded for Simulation launch.");
                    return;
                }

                if (!preview.TryApplyLaunchRequest(launch, out var validationMessage))
                {
                    RecoverProfileSelection($"Simulation launch request was rejected: {validationMessage}");
                    return;
                }

                profileLaunchActive = true;
                profileSession.SetPlaytimeTracking(true);
                trackedProfileRun = preview.Run;
                trackedProfileTick = trackedProfileRun?.Tick ?? 0;
            }

            viewModel.Initialize(preview, animalAtlas, terrainAtlas, foxSprite, rabbitSprite, boardViewModel);
            viewModel.BindSceneTransition(sceneTransition, profileSession);

            boardViewModel.Initialize(preview);
            simulationBoard = FindSimulationBoard(view.Content);
            if (simulationBoard == null)
            {
                Debug.LogError("SpeciesSimulationNoesisHost could not find the SimulationBoard control in its XAML content.", this);
                return;
            }

            simulationBoard.ZoomRequested += HandleBoardZoomRequested;
            simulationBoard.CellSelected += HandleCellSelected;
            simulationBoard.DataContext = boardViewModel;
            view.Content.DataContext = viewModel;
            simulationBoard.SetSpriteVisuals(
                viewModel.AnimalSprites,
                viewModel.GrassTerrainTiles,
                viewModel.DesertTerrainTiles,
                viewModel.WaterTerrainTiles,
                viewModel.ShoreTerrainTiles);
            boardViewModel.PropertyChanged += HandleBoardPropertyChanged;
            viewModel.PropertyChanged += HandleViewModelPropertyChanged;
            ApplyBoardSnapshot();
            SimulationSoundPalette.StartBed(gameObject);

            // Journey launch requests begin on the map; direct test scenes still open live.
            if (preview.State == SpeciesPreviewState.Results)
            {
                preview.PlayNextSimulation(startImmediately: !preview.JourneyActive);
                boardViewModel.Initialize(preview);
                if (preview.JourneyActive)
                {
                    viewModel.OpenJourneyMapCommand.Execute(null);
                }
            }
            else if (preview.State == SpeciesPreviewState.Ready && viewModel.CanStart)
            {
                if (hasLaunchRequest && preview.JourneyActive)
                {
                    viewModel.OpenJourneyMapCommand.Execute(null);
                }
                else
                {
                    viewModel.StartCommand.Execute(null);
                }
            }

            ApplyBoardSnapshot();
        }

        void OnDestroy()
        {
            SimulationSoundPalette.StopBed(gameObject);
            TrackSimulationTicks();
            if (profileLaunchActive && profileSession != null)
            {
                profileSession.Flush();
            }

            if (simulationBoard != null)
            {
                simulationBoard.ZoomRequested -= HandleBoardZoomRequested;
                simulationBoard.CellSelected -= HandleCellSelected;
            }

            if (boardViewModel != null)
            {
                boardViewModel.PropertyChanged -= HandleBoardPropertyChanged;
            }

            if (viewModel != null)
            {
                viewModel.PropertyChanged -= HandleViewModelPropertyChanged;
            }
        }

        void Update()
        {
            TrackSimulationTicks();
            simulationBoard?.UpdateSelectionMarker();
            simulationBoard?.UpdateFoxHuntCue();
            simulationBoard?.UpdateMatingCue(
                preview != null && preview.State == SpeciesPreviewState.Paused);
        }

        void TrackSimulationTicks()
        {
            if (!profileLaunchActive || profileSession == null || preview == null)
            {
                return;
            }

            var run = preview.Run;
            if (!ReferenceEquals(run, trackedProfileRun))
            {
                trackedProfileRun = run;
                trackedProfileTick = 0;
            }

            if (run != null && run.Tick > trackedProfileTick)
            {
                profileSession.RecordSimulationTicks(run.Tick - trackedProfileTick);
                trackedProfileTick = run.Tick;
            }
        }

        void RecoverProfileSelection(string message)
        {
            Debug.LogError(message, this);
            if (sceneTransition == null || !sceneTransition.ReturnToProfileSelection())
            {
                Debug.LogError("Simulation profile recovery could not open Profile Selection.", this);
            }
        }

        void HandleBoardPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(VM_SimulationBoard.Snapshot))
            {
                ApplyBoardSnapshot();
            }
            else if (args.PropertyName == nameof(VM_SimulationBoard.HasSelection))
            {
                simulationBoard?.SetSelectedCell(boardViewModel.SelectedX, boardViewModel.SelectedY,
                    boardViewModel.IsTrackingCreature, boardViewModel.RelatedCreatureId);
            }
        }

        void HandleViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(VM_SimulationShell.BoardZoom))
            {
                ApplyBoardZoom();
            }
        }

        void ApplyBoardSnapshot()
        {
            if (simulationBoard == null || boardViewModel == null)
            {
                return;
            }

            var currentRun = preview != null ? preview.Run : null;
            if (!ReferenceEquals(lastReactionRun, currentRun)
                || (currentRun != null && currentRun.Tick < lastReactionTick))
            {
                lastReactionRun = currentRun;
                lastReactionTick = currentRun?.Tick ?? -1;
                viewModel?.ResetRunActivity();
            }

            simulationBoard.SetSnapshot(boardViewModel.Snapshot);
            simulationBoard.SetSelectedCell(boardViewModel.SelectedX, boardViewModel.SelectedY,
                boardViewModel.IsTrackingCreature, boardViewModel.RelatedCreatureId);
            simulationBoard.SetForestEdgeFlourishes(viewModel.ForestEdgeFlourishes);
            ApplyBoardZoom();
            simulationBoard.SetFoxHuntCue(
                boardViewModel.FoxHuntCueX,
                boardViewModel.FoxHuntCueY,
                boardViewModel.FoxHuntCueTick);
            simulationBoard.SetHuntFootprints(boardViewModel.HuntFootprints);
            simulationBoard.SetMatingCue(
                boardViewModel.MatingCueX,
                boardViewModel.MatingCueY,
                boardViewModel.MatingCueMateX,
                boardViewModel.MatingCueMateY,
                boardViewModel.MatingCueOffspringX,
                boardViewModel.MatingCueOffspringY,
                boardViewModel.MatingCueTick);
            simulationBoard.SetBirthCues(boardViewModel.RecentBirths);
            if (currentRun != null && currentRun.Tick > lastReactionTick)
            {
                viewModel?.PresentRunActivity(
                    currentRun, lastReactionTick, boardViewModel.FoxHuntCueTick > lastReactionTick);
                lastReactionTick = currentRun.Tick;
            }
        }

        void ApplyBoardZoom()
        {
            if (simulationBoard != null && viewModel != null)
            {
                simulationBoard.Zoom = viewModel.BoardZoom;
            }
        }

        void HandleBoardZoomRequested(float zoom)
        {
            viewModel?.SetBoardZoom(zoom);
        }

        void HandleCellSelected(int x, int y)
        {
            if (boardViewModel?.SelectCell(x, y) != true) return;
            if (viewModel != null) viewModel.SelectedFieldUpdate = null;
            SimulationSoundPalette.Play(gameObject, SimulationSound.Selection);
        }

        static SpeciesSimulationBoard FindSimulationBoard(FrameworkElement root)
        {
            if (root == null)
            {
                return null;
            }

            var board = root.FindName("SimulationBoard") as SpeciesSimulationBoard;
            if (board != null)
            {
                return board;
            }

            var window = root.FindName("SimulationWindow") as HeaderedContentControl;
            var windowContent = window?.Content as FrameworkElement;
            return windowContent?.FindName("SimulationBoard") as SpeciesSimulationBoard;
        }
    }
}
