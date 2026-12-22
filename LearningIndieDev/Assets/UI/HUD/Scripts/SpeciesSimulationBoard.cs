using System;
using System.Collections.Generic;
using Noesis;
using UnityEngine;
using NoesisRect = Noesis.Rect;

namespace SaltyGame
{
    /// <summary>
    /// Batched Noesis renderer for the simulation grid. It deliberately draws
    /// the whole board in one control instead of creating one visual per cell.
    /// </summary>
    public sealed class SpeciesSimulationBoard : FrameworkElement
    {
        internal const float MinimumZoomScale = 0.75f;
        internal const float MaximumZoomScale = 4f;
        const float ZoomPerWheelNotch = 1.15f;
        const float FoxHuntCueDuration = 0.55f;
        const float MatingCueDuration = 1.1f;
        static readonly string[] HeartPixels =
        {
            ".##.##.",
            "#######",
            "#######",
            ".#####.",
            "..###..",
            "...#...",
        };
        static readonly string[] BirthPoofPixels =
        {
            "..##..##..",
            ".########.",
            "##########",
            ".########.",
            "...####...",
        };
        static readonly string[][] CanopyVariants =
        {
            new[]
            {
                ".......111.......",
                ".....1122211.....",
                "...11222222211...",
                "..1222222222221..",
                ".122222322222221.",
                "12222222222222221",
                "12222242222322221",
                ".122223222222221.",
                "..1222222222221..",
                "...11222222211...",
                ".....1122211.....",
            },
            new[]
            {
                "......1111.......",
                "....11222211.....",
                "..1122222222211..",
                ".122222222222221.",
                "12222222222222221",
                "12222232222422221",
                "12222222222222221",
                ".122222222222221.",
                "..1222222222221..",
                "...11222222211...",
                "....112222211....",
            },
            new[]
            {
                ".......111.......",
                "....112222211....",
                "..1122222222211..",
                ".122222222222221.",
                "12222222222222221",
                "12222322222242221",
                "12222222222222221",
                "1222222222222221.",
                "..1222222222221..",
                "...11222222211...",
                ".....1122211.....",
            },
        };
        static readonly string[] RockPixels =
        {
            "...1111...",
            ".11222211.",
            "1222222221",
            "1222323221",
            ".12222221.",
            "..111111..",
        };
        static readonly float[] CanopyPositions =
        {
            0.025f, 0.11f, 0.21f, 0.34f, 0.50f, 0.66f, 0.79f, 0.90f, 0.975f,
        };

        static readonly Dictionary<SpeciesId, int> AnimalAtlasIndexBySpecies =
            new Dictionary<SpeciesId, int>
            {
                [new SpeciesId("wolf")] = 0,
                [new SpeciesId("fox")] = 1,
                [new SpeciesId("eagle")] = 2,
                [new SpeciesId("owl")] = 8,
                [new SpeciesId("shark")] = 3,
                [new SpeciesId("deer")] = 4,
                [new SpeciesId("rabbit")] = 5,
                [new SpeciesId("cow")] = 6,
                [new SpeciesId("elephant")] = 7,
            };

        SimulationBoardSnapshot snapshot;
        CroppedBitmap[] animalSprites;
        CroppedBitmap[] grassTerrainTiles;
        CroppedBitmap[] desertTerrainTiles;
        CroppedBitmap[] waterTerrainTiles;
        CroppedBitmap[] shoreTerrainTiles;
        CroppedBitmap[] forestEdgeFlourishes;
        SpeciesId playerSpecies;
        float zoom = 1f;
        int foxHuntCueTick = -1;
        int foxHuntCueX;
        int foxHuntCueY;
        float foxHuntCueStartedAt;
        float nextFoxHuntCueFrame;
        bool foxHuntCueActive;
        int matingCueTick = -1;
        int matingCueX;
        int matingCueY;
        int matingCueMateX;
        int matingCueMateY;
        int matingCueOffspringX;
        int matingCueOffspringY;
        float matingCueStartedAt;
        float nextMatingCueFrame;
        float matingCuePauseStartedAt;
        bool matingCueActive;
        bool matingCuePaused;
        IReadOnlyList<SpeciesBirthEvent> birthCues = Array.Empty<SpeciesBirthEvent>();
        IReadOnlyList<HuntFootprint> huntFootprints = Array.Empty<HuntFootprint>();
        readonly MatrixTransform panZoomTransform;
        float panOffsetX;
        float panOffsetY;
        Point renderedOrigin;
        Point renderedUnit;
        Point lastPanPosition;
        Point panStartPosition;
        bool isPanning;
        bool panMoved;
        int selectedX = -1;
        int selectedY = -1;
        long relatedCreatureId;
        private bool isTrackingCreature;
        int selectionMarkerLift;
        readonly Pen selectionShadow = new Pen { Brush = Brushes.Black, Thickness = 3f };
        readonly Pen selectionOutline = new Pen { Brush = Brushes.White, Thickness = 1.5f };
        readonly Pen relatedCreatureOutline = new Pen
        {
            Brush = new SolidColorBrush(Noesis.Color.FromArgb(255, 241, 176, 83)),
            Thickness = 1.5f,
        };
        readonly Brush selectionMarkerShadow = new SolidColorBrush(Noesis.Color.FromArgb(255, 69, 45, 25));
        readonly Brush selectionMarkerShade = new SolidColorBrush(Noesis.Color.FromArgb(255, 196, 120, 46));
        readonly Brush selectionMarkerShine = new SolidColorBrush(Noesis.Color.FromArgb(255, 255, 247, 198));
        SolidColorBrush foxHuntShadowBrush;
        SolidColorBrush foxHuntAccentBrush;
        SolidColorBrush heartShadowBrush;
        SolidColorBrush heartFillBrush;
        SolidColorBrush sparkleBrush;
        SolidColorBrush birthPoofShadowBrush;
        SolidColorBrush birthPoofFillBrush;
        readonly Dictionary<SimulationIcon, ImageSource> feedbackImages = new Dictionary<SimulationIcon, ImageSource>();
        readonly Dictionary<int, FormattedText> secondWindLabels = new Dictionary<int, FormattedText>();
        readonly Brush secondWindBadge = new SolidColorBrush(Noesis.Color.FromArgb(255, 26, 73, 62));
        const float CamouflageFadeDuration = 0.65f;
        readonly List<CamouflageFade> camouflageFades = new List<CamouflageFade>();

        sealed class CamouflageFade
        {
            public long EntityId;
            public float StartedAt;
            public ImageBrush Brush;
        }
        SolidColorBrush canopyShadowBrush;
        SolidColorBrush canopyDeepBrush;
        SolidColorBrush canopyFillBrush;
        SolidColorBrush canopyLightBrush;
        SolidColorBrush treeBarkShadowBrush;
        SolidColorBrush treeBarkFillBrush;
        SolidColorBrush treeBarkLightBrush;
        SolidColorBrush meadowBrush;
        SolidColorBrush flowerBrush;
        SolidColorBrush pebbleBrush;
        SolidColorBrush rockShadowBrush;
        SolidColorBrush rockFillBrush;
        SolidColorBrush rockLightBrush;
        SolidColorBrush burrowBrush;
        SolidColorBrush meatShadowBrush;
        SolidColorBrush meatFillBrush;
        SolidColorBrush meatBoneBrush;

        public event Action<float> ZoomRequested;
        public event Action<int, int> CellSelected;

        public SpeciesSimulationBoard()
        {
            panZoomTransform = new MatrixTransform();
            panZoomTransform.Matrix = new Matrix(1f, 0f, 0f, 1f, 0f, 0f);
            RenderTransform = panZoomTransform;
            Focusable = true;
            MouseLeftButtonDown += OnPanStarted;
            KeyDown += OnBoardKeyDown;
            IsKeyboardFocusedChanged += (_, __) => InvalidateVisual();
            MouseWheel += OnZoom;
            LostMouseCapture += OnLostMouseCapture;
            Unloaded += OnBoardUnloaded;
            LayoutUpdated += OnBoardLayoutUpdated;
        }

        /// <summary>Multiplier applied after fitting the grid to the board area.</summary>
        public float Zoom
        {
            get => zoom;
            set
            {
                var next = Mathf.Clamp(value, MinimumZoomScale, MaximumZoomScale);
                if (Mathf.Approximately(zoom, next))
                {
                    return;
                }

                zoom = next;
                ConstrainPanToViewport();
                ApplyPanZoomTransform();
                InvalidateVisual();
            }
        }

        public void SetFoxHuntCue(int x, int y, int tick)
        {
            if (tick < 0)
            {
                foxHuntCueTick = -1;
                ClearFoxHuntCue();
                return;
            }

            if (tick == foxHuntCueTick)
            {
                return;
            }

            foxHuntCueTick = tick;
            if (VM_GalapagOS_Desktop.ReducedMotionEnabled)
            {
                ClearFoxHuntCue();
                return;
            }
            foxHuntCueX = x;
            foxHuntCueY = y;
            foxHuntCueStartedAt = Time.unscaledTime;
            nextFoxHuntCueFrame = foxHuntCueStartedAt;
            foxHuntCueActive = true;
            InvalidateVisual();
        }

        public void ClearFoxHuntCue()
        {
            if (!foxHuntCueActive)
            {
                return;
            }

            foxHuntCueActive = false;
            InvalidateVisual();
        }

        public void UpdateFoxHuntCue()
        {
            if (VM_GalapagOS_Desktop.ReducedMotionEnabled)
            {
                ClearFoxHuntCue();
                return;
            }
            if (!foxHuntCueActive)
            {
                return;
            }

            if (Time.unscaledTime - foxHuntCueStartedAt >= FoxHuntCueDuration)
            {
                ClearFoxHuntCue();
            }
            else if (Time.unscaledTime >= nextFoxHuntCueFrame)
            {
                nextFoxHuntCueFrame = Time.unscaledTime + 1f / 15f;
                InvalidateVisual();
            }
        }

        public void SetMatingCue(
            int parentX,
            int parentY,
            int mateX,
            int mateY,
            int offspringX,
            int offspringY,
            int tick)
        {
            if (tick < 0)
            {
                matingCueTick = -1;
                ClearMatingCue();
                return;
            }

            if (tick == matingCueTick)
            {
                return;
            }

            matingCueTick = tick;
            if (VM_GalapagOS_Desktop.ReducedMotionEnabled)
            {
                ClearMatingCue();
                return;
            }
            matingCueX = parentX;
            matingCueY = parentY;
            matingCueMateX = mateX;
            matingCueMateY = mateY;
            matingCueOffspringX = offspringX;
            matingCueOffspringY = offspringY;
            matingCueStartedAt = Time.unscaledTime;
            nextMatingCueFrame = matingCueStartedAt;
            matingCuePaused = false;
            matingCueActive = true;
            InvalidateVisual();
        }

        public void ClearMatingCue()
        {
            if (!matingCueActive)
            {
                return;
            }

            matingCueActive = false;
            matingCuePaused = false;
            InvalidateVisual();
        }

        public void SetBirthCues(IReadOnlyList<SpeciesBirthEvent> births)
        {
            birthCues = births ?? Array.Empty<SpeciesBirthEvent>();
            InvalidateVisual();
        }

        public void SetHuntFootprints(IReadOnlyList<HuntFootprint> footprints)
        {
            huntFootprints = footprints ?? Array.Empty<HuntFootprint>();
            InvalidateVisual();
        }

        public void UpdateMatingCue()
        {
            UpdateMatingCue(false);
        }

        public void UpdateMatingCue(bool paused)
        {
            if (VM_GalapagOS_Desktop.ReducedMotionEnabled)
            {
                ClearMatingCue();
                return;
            }
            if (!matingCueActive)
            {
                return;
            }

            if (paused)
            {
                if (!matingCuePaused)
                {
                    matingCuePauseStartedAt = Time.unscaledTime;
                    matingCuePaused = true;
                }

                return;
            }

            if (matingCuePaused)
            {
                var pausedDuration = Time.unscaledTime - matingCuePauseStartedAt;
                matingCueStartedAt += pausedDuration;
                nextMatingCueFrame += pausedDuration;
                matingCuePaused = false;
            }

            if (Time.unscaledTime - matingCueStartedAt >= MatingCueDuration)
            {
                ClearMatingCue();
            }
            else if (Time.unscaledTime >= nextMatingCueFrame)
            {
                nextMatingCueFrame = Time.unscaledTime + 1f / 30f;
                InvalidateVisual();
            }
        }

        public void SetSpriteVisuals(CroppedBitmap[] animals, CroppedBitmap[] grassTerrain,
            CroppedBitmap[] desertTerrain, CroppedBitmap[] waterTerrain, CroppedBitmap[] shoreTerrain = null)
        {
            if (ReferenceEquals(animalSprites, animals)
                && ReferenceEquals(grassTerrainTiles, grassTerrain)
                && ReferenceEquals(desertTerrainTiles, desertTerrain)
                && ReferenceEquals(waterTerrainTiles, waterTerrain)
                && ReferenceEquals(shoreTerrainTiles, shoreTerrain))
            {
                return;
            }

            animalSprites = animals;
            grassTerrainTiles = grassTerrain;
            desertTerrainTiles = desertTerrain;
            waterTerrainTiles = waterTerrain;
            shoreTerrainTiles = shoreTerrain;
            InvalidateVisual();
        }

        public void SetForestEdgeFlourishes(CroppedBitmap[] sprites)
        {
            if (ReferenceEquals(forestEdgeFlourishes, sprites)) return;
            forestEdgeFlourishes = sprites;
            InvalidateVisual();
        }

        public void SetSnapshot(SimulationBoardSnapshot nextSnapshot)
        {
            if (ReferenceEquals(snapshot, nextSnapshot))
            {
                return;
            }

            var previousTick = snapshot?.Tick ?? -1;
            if (nextSnapshot == null || nextSnapshot.Tick < previousTick)
            {
                camouflageFades.Clear();
                previousTick = -1;
            }

            if (nextSnapshot != null && !VM_GalapagOS_Desktop.ReducedMotionEnabled)
            {
                foreach (var cue in nextSnapshot.CamouflageCues)
                {
                    if (cue.Tick <= previousTick || nextSnapshot.Tick - cue.Tick > 5) continue;

                    var fade = camouflageFades.Find(item => item.EntityId == cue.EntityId);
                    if (fade == null)
                    {
                        fade = new CamouflageFade { EntityId = cue.EntityId };
                        camouflageFades.Add(fade);
                    }
                    fade.StartedAt = Time.unscaledTime;
                }
            }

            snapshot = nextSnapshot;
            playerSpecies = snapshot?.PlayerSpecies ?? default;
            ConstrainPanToViewport();
            ApplyPanZoomTransform();
            InvalidateVisual();
        }

        public void SetSelectedCell(int x, int y, bool trackCreature, long relatedEntity = 0)
        {
            if (selectedX == x && selectedY == y && isTrackingCreature == trackCreature && relatedCreatureId == relatedEntity) return;
            selectedX = x;
            selectedY = y;
            isTrackingCreature = trackCreature;
            relatedCreatureId = relatedEntity;
            KeepSelectionInView();
            InvalidateVisual();
        }

        public void UpdateSelectionMarker()
        {
            if (camouflageFades.Count > 0)
            {
                var now = Time.unscaledTime;
                if (VM_GalapagOS_Desktop.ReducedMotionEnabled) camouflageFades.Clear();
                else camouflageFades.RemoveAll(fade => now - fade.StartedAt >= CamouflageFadeDuration);
                InvalidateVisual();
            }

            var lift = 0;
            if (isTrackingCreature && !VM_GalapagOS_Desktop.ReducedMotionEnabled)
            {
                var frame = Mathf.FloorToInt(Time.unscaledTime * 5f) % 4;
                lift = 2 - Math.Abs(2 - frame);
            }

            if (selectionMarkerLift == lift) return;
            selectionMarkerLift = lift;
            InvalidateVisual();
        }

        void KeepSelectionInView()
        {
            if (snapshot == null || selectedX < 0 || selectedY < 0 || ActualWidth <= 0 || ActualHeight <= 0)
                return;

            var viewport = Parent as FrameworkElement;
            var width = viewport?.ActualWidth ?? ActualWidth;
            var height = viewport?.ActualHeight ?? ActualHeight;
            if (width <= 0 || height <= 0) return;

            GetBoardLayout(ActualWidth, ActualHeight, out var size, out var left, out var top);
            var centerX = left + (selectedX + 0.5f) * size + panOffsetX;
            var centerY = top + (snapshot.Height - selectedY - 0.5f) * size + panOffsetY;
            if (centerX >= 0 && centerX <= width && centerY >= 0 && centerY <= height) return;

            panOffsetX += width * 0.5f - centerX;
            panOffsetY += height * 0.5f - centerY;
            ConstrainPanToViewport();
            ApplyPanZoomTransform();
        }

        void OnPanStarted(object sender, MouseButtonEventArgs e)
        {
            var viewport = Parent as UIElement;
            if (viewport == null)
            {
                return;
            }

            lastPanPosition = e.GetPosition(viewport);
            panStartPosition = lastPanPosition;
            if (!CaptureMouse())
            {
                return;
            }

            isPanning = true;
            panMoved = false;
            MouseMove += OnPanMoved;
            MouseLeftButtonUp += OnPanEnded;
            e.Handled = true;
        }

        void OnPanMoved(object sender, MouseEventArgs e)
        {
            if (!isPanning)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                ReleaseMouseCapture();
                EndPan();
                return;
            }

            var viewport = Parent as UIElement;
            if (viewport == null)
            {
                return;
            }

            var position = e.GetPosition(viewport);
            if (Math.Abs(position.X - panStartPosition.X) > 3f
                || Math.Abs(position.Y - panStartPosition.Y) > 3f) panMoved = true;
            panOffsetX += position.X - lastPanPosition.X;
            panOffsetY += position.Y - lastPanPosition.Y;
            lastPanPosition = position;
            ConstrainPanToViewport();
            ApplyPanZoomTransform();
            e.Handled = true;
        }

        void OnPanEnded(object sender, MouseButtonEventArgs e)
        {
            if (!panMoved && TryGetCellAt(e.GetPosition(this), out var x, out var y))
            {
                Focus();
                CellSelected?.Invoke(x, y);
            }
            ReleaseMouseCapture();
            EndPan();
            e.Handled = true;
        }

        void OnBoardKeyDown(object sender, KeyEventArgs e)
        {
            if (snapshot == null) return;
            if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
            e.Handled = true;

            var x = Mathf.Clamp(selectedX, 0, snapshot.Width - 1);
            var y = selectedY >= 0
                ? Mathf.Clamp(selectedY, 0, snapshot.Height - 1) : snapshot.Height - 1;
            if (!snapshot.TryGetCell(x, y, out _))
            {
                SelectFirstPlayableCell();
                return;
            }

            switch (e.Key)
            {
                case Key.Left: x = Math.Max(0, x - 1); break;
                case Key.Right: x = Math.Min(snapshot.Width - 1, x + 1); break;
                case Key.Up: y = Math.Min(snapshot.Height - 1, y + 1); break;
                case Key.Down: y = Math.Max(0, y - 1); break;
            }
            if (snapshot.TryGetCell(x, y, out _))
            {
                CellSelected?.Invoke(x, y);
            }
        }

        private void SelectFirstPlayableCell()
        {
            for (var y = snapshot.Height - 1; y >= 0; y--)
            {
                for (var x = 0; x < snapshot.Width; x++)
                {
                    if (snapshot.TryGetCell(x, y, out _))
                    {
                        CellSelected?.Invoke(x, y);
                        return;
                    }
                }
            }
        }

        bool TryGetCellAt(Point position, out int x, out int y)
        {
            x = y = -1;
            if (snapshot == null || ActualWidth <= 0f || ActualHeight <= 0f) return false;
            GetBoardLayout(ActualWidth, ActualHeight, out var cellSize, out var left, out var top);
            if (cellSize <= 0f) return false;
            var column = (int)Math.Floor((position.X - left) / cellSize);
            var row = (int)Math.Floor((position.Y - top) / cellSize);
            if (!snapshot.TryGetCell(column, snapshot.Height - 1 - row, out _)) return false;
            x = column;
            y = snapshot.Height - 1 - row;
            return true;
        }

        void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            EndPan();
        }

        void OnBoardUnloaded(object sender, RoutedEventArgs e)
        {
            EndPan();
            ReleaseMouseCapture();
        }

        void EndPan()
        {
            if (!isPanning)
            {
                return;
            }

            isPanning = false;
            MouseMove -= OnPanMoved;
            MouseLeftButtonUp -= OnPanEnded;
        }

        void OnZoom(object sender, MouseWheelEventArgs e)
        {
            if (snapshot == null || e.Delta == 0)
            {
                return;
            }

            var viewport = Parent as UIElement;
            if (viewport == null)
            {
                return;
            }

            var oldZoom = Zoom;
            var nextZoom = Mathf.Clamp(
                oldZoom * Mathf.Pow(ZoomPerWheelNotch, e.Delta / 120f),
                MinimumZoomScale,
                MaximumZoomScale);
            if (Mathf.Approximately(nextZoom, oldZoom))
            {
                return;
            }

            var width = ActualWidth > 0f ? ActualWidth : Width;
            var height = ActualHeight > 0f ? ActualHeight : Height;
            if (width <= 0f || height <= 0f)
            {
                return;
            }

            GetBoardLayout(width, height, out var oldCellSize, out var oldLeft, out var oldTop);
            if (oldCellSize <= 0f)
            {
                return;
            }

            var position = e.GetPosition(viewport);
            var contentX = (position.X - panOffsetX - oldLeft) / oldCellSize;
            var contentY = (position.Y - panOffsetY - oldTop) / oldCellSize;
            if (ZoomRequested != null)
            {
                ZoomRequested(nextZoom);
            }
            else
            {
                Zoom = nextZoom;
            }

            GetBoardLayout(width, height, out var newCellSize, out var newLeft, out var newTop);
            panOffsetX = position.X - newLeft - contentX * newCellSize;
            panOffsetY = position.Y - newTop - contentY * newCellSize;
            ConstrainPanToViewport();
            ApplyPanZoomTransform();
            e.Handled = true;
        }

        void ConstrainPanToViewport()
        {
            if (snapshot == null || snapshot.Width <= 0 || snapshot.Height <= 0)
            {
                return;
            }

            var viewport = Parent as FrameworkElement;
            var viewportWidth = viewport != null ? viewport.ActualWidth : ActualWidth;
            var viewportHeight = viewport != null ? viewport.ActualHeight : ActualHeight;
            var width = ActualWidth > 0f ? ActualWidth : Width;
            var height = ActualHeight > 0f ? ActualHeight : Height;
            if (viewportWidth <= 0f || viewportHeight <= 0f || width <= 0f || height <= 0f)
            {
                return;
            }

            GetBoardLayout(width, height, out var cellSize, out var left, out var top);
            var right = left + cellSize * snapshot.Width;
            var bottom = top + cellSize * snapshot.Height;
            ConstrainOffset(viewportWidth, left, right, ref panOffsetX);
            ConstrainOffset(viewportHeight, top, bottom, ref panOffsetY);
        }

        void GetBoardLayout(float width, float height, out float cellSize, out float left, out float top)
        {
            cellSize = Math.Min(width / snapshot.Width, height / snapshot.Height) * Zoom;
            left = (width - cellSize * snapshot.Width) * 0.5f;
            top = (height - cellSize * snapshot.Height) * 0.5f;
        }

        static void ConstrainOffset(float viewportSize, float contentStart, float contentEnd, ref float offset)
        {
            var minimumOffset = viewportSize - contentEnd;
            var maximumOffset = -contentStart;
            offset = minimumOffset > maximumOffset
                ? (viewportSize - contentStart - contentEnd) * 0.5f
                : Mathf.Clamp(offset, minimumOffset, maximumOffset);
        }

        void ApplyPanZoomTransform()
        {
            panZoomTransform.Matrix = new Matrix(1f, 0f, 0f, 1f, panOffsetX, panOffsetY);
            InvalidateVisual();
        }

        void OnBoardLayoutUpdated(object sender, Noesis.EventArgs args)
        {
            if (snapshot != null
                && (!renderedOrigin.Equals(PointToScreen(new Point(0f, 0f)))
                    || !renderedUnit.Equals(PointToScreen(new Point(1f, 1f)))))
            {
                InvalidateVisual();
            }
        }

        public void SetPlayerSpecies(SpeciesId species)
        {
            if (playerSpecies == species)
            {
                return;
            }

            playerSpecies = species;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            var width = ActualWidth > 0f ? ActualWidth : Width;
            var height = ActualHeight > 0f ? ActualHeight : Height;
            context.DrawRectangle(Brushes.Transparent, null, new NoesisRect(0f, 0f, width, height));
            if (IsKeyboardFocused && width > 4f && height > 4f)
                context.DrawRectangle(null, selectionOutline, new NoesisRect(2f, 2f, width - 4f, height - 4f));

            if (snapshot == null || width <= 0f || height <= 0f)
            {
                return;
            }

            var cellSize = Math.Min(width / snapshot.Width, height / snapshot.Height) * Zoom;
            var boardWidth = cellSize * snapshot.Width;
            var boardHeight = cellSize * snapshot.Height;
            var left = (width - boardWidth) * 0.5f;
            var top = (height - boardHeight) * 0.5f;
            renderedOrigin = PointToScreen(new Point(0f, 0f));
            renderedUnit = PointToScreen(new Point(1f, 1f));
            var columns = GetPixelAlignedEdges(left, cellSize, snapshot.Width, true);
            var rows = GetPixelAlignedEdges(top, cellSize, snapshot.Height, false);
            DrawTerrain(context, columns, rows, left, top, cellSize);
            for (var y = 0; y < snapshot.Height; y++)
            {
                for (var x = 0; x < snapshot.Width; x++)
                {
                    if (!snapshot.TryGetCell(x, y, out var cell)) continue;
                    var cellRect = GetCellRect(columns, rows, x, snapshot.Height - 1 - y);

                    if (!cell.IsPassable && cell.TerrainId != TerrainIds.Water)
                        context.DrawRectangle(Brushes.Black, null, cellRect);
                    var plantedShrub = snapshot.HasPlantedShrubAt(x, y);
                    var flourishIndex = forestEdgeFlourishes == null ? -1
                        : plantedShrub ? ForestEdgeFlourishResolver.PlantedShrubSpriteIndex
                            : ForestEdgeFlourishResolver.Resolve(cell, x, y);
                    if (flourishIndex >= 0 && flourishIndex < forestEdgeFlourishes.Length)
                    {
                        var size = cellSize * (plantedShrub ? 0.9f : 0.6f);
                        var inset = (cellSize - size) * 0.5f;
                        context.DrawImage(forestEdgeFlourishes[flourishIndex], new NoesisRect(
                            cellRect.X + inset, cellRect.Y + inset, size, size));
                    }
                }
            }

            DrawForestEdge(context, left, top, cellSize);
            DrawHuntFootprints(context, left, top, cellSize);
            for (var y = 0; y < snapshot.Height; y++)
            {
                for (var x = 0; x < snapshot.Width; x++)
                {
                    if (!snapshot.TryGetCell(x, y, out var cell)) continue;
                    var cellRect = GetCellRect(columns, rows, x, snapshot.Height - 1 - y);
                    if (matingCueActive && IsBirthCueCell(x, y))
                    {
                        DrawBirthPoof(context, cellRect, cellSize);
                    }

                    if (cell.IsCreature
                        || cell.IsMeatResource
                        || (cell.IsPlantResource && !cell.IsTerrainResource))
                    {
                        DrawSpeciesSprite(context, cell, cellRect);
                        if (relatedCreatureId > 0 && cell.IsCreature && cell.EntityId == relatedCreatureId)
                        {
                            context.DrawRectangle(null, selectionShadow, cellRect);
                            context.DrawRectangle(null, relatedCreatureOutline, cellRect);
                        }
                    }

                    if (snapshot.HasBurrowAt(x, y))
                    {
                        var radius = cellRect.Width * 0.14f;
                        if (burrowBrush == null)
                        {
                            burrowBrush = new SolidColorBrush(Noesis.Color.FromArgb(235, 112, 71, 37));
                        }

                        context.DrawEllipse(burrowBrush, null,
                            new Noesis.Point(cellRect.X + cellRect.Width * 0.76f, cellRect.Y + cellRect.Height * 0.74f),
                            radius, radius);
                    }
                }
            }

            DrawFoxHuntCue(context, left, top, cellSize);
            DrawMatingCue(context, left, top, cellSize);
            if (snapshot.TryGetCell(selectedX, selectedY, out var selectedCell))
            {
                var selected = GetCellRect(columns, rows, selectedX, snapshot.Height - 1 - selectedY);
                if (selectedCell.IsCreature) DrawCreatureSelection(context, selected);
                else
                {
                    context.DrawRectangle(null, selectionShadow, selected);
                    context.DrawRectangle(null, selectionOutline, selected);
                }
            }
            DrawFeedbackIcons(context, left, top, cellSize);
        }

        void DrawCreatureSelection(DrawingContext context, NoesisRect cell)
        {
            var scale = renderedUnit.X - renderedOrigin.X;
            if (scale <= 0f) return;
            var pixel = Math.Max(1f, Mathf.Round(Math.Min(cell.Width, cell.Height) * scale / 20f)) / scale;
            var accent = TryFindResource("Simulation.MapSelectionAccent") as Brush ?? selectionMarkerShine;
            var left = cell.X - pixel;
            var top = cell.Y - pixel;
            var right = cell.X + cell.Width + pixel;
            var bottom = cell.Y + cell.Height + pixel;
            DrawCorner(left, top, 1, 1);
            DrawCorner(right, top, -1, 1);
            DrawCorner(left, bottom, 1, -1);
            DrawCorner(right, bottom, -1, -1);

            var pointerX = (Mathf.Round((cell.X + cell.Width * 0.5f - pixel * 3.5f) * scale + renderedOrigin.X)
                - renderedOrigin.X) / scale;
            var pointerY = Math.Max(-panOffsetY + pixel, top - (6 + selectionMarkerLift) * pixel);
            DrawPixels(pointerX, pointerY, 1, 1, 0, 0, 7, 2, selectionMarkerShadow);
            DrawPixels(pointerX, pointerY, 1, 1, 1, 2, 5, 1, selectionMarkerShadow);
            DrawPixels(pointerX, pointerY, 1, 1, 2, 3, 3, 1, selectionMarkerShadow);
            DrawPixels(pointerX, pointerY, 1, 1, 3, 4, 1, 1, selectionMarkerShadow);
            DrawPixels(pointerX, pointerY, 1, 1, 1, 1, 5, 1, accent);
            DrawPixels(pointerX, pointerY, 1, 1, 2, 2, 3, 1, selectionMarkerShade);
            DrawPixels(pointerX, pointerY, 1, 1, 1, 1, 2, 1, selectionMarkerShine);

            void DrawCorner(float x, float y, int horizontal, int vertical)
            {
                DrawPixels(x, y, horizontal, vertical, 2, 0, 5, 3, selectionMarkerShadow);
                DrawPixels(x, y, horizontal, vertical, 0, 2, 3, 5, selectionMarkerShadow);
                DrawPixels(x, y, horizontal, vertical, 1, 1, 3, 3, selectionMarkerShadow);
                DrawPixels(x, y, horizontal, vertical, 2, 1, 5, 1, accent);
                DrawPixels(x, y, horizontal, vertical, 1, 2, 1, 5, accent);
                DrawPixels(x, y, horizontal, vertical, 2, 2, 1, 1, selectionMarkerShade);
                DrawPixels(x, y, horizontal, vertical, 3, 1, 2, 1,
                    vertical > 0 ? selectionMarkerShine : selectionMarkerShade);
            }

            void DrawPixels(float x, float y, int horizontal, int vertical,
                int column, int row, int width, int height, Brush brush)
            {
                x += (horizontal > 0 ? column : -column - width) * pixel;
                y += (vertical > 0 ? row : -row - height) * pixel;
                context.DrawRectangle(brush, null, new NoesisRect(x, y, width * pixel, height * pixel));
            }
        }

        float[] GetPixelAlignedEdges(float start, float cellSize, int count, bool horizontal)
        {
            // Snap in screen space so Viewbox scaling and fractional panning cannot reopen tile seams.
            var edges = new float[count + 1];
            for (var i = 0; i <= count; i++)
            {
                var coordinate = start + i * cellSize;
                var point = PointToScreen(horizontal ? new Point(coordinate, 0f) : new Point(0f, coordinate));
                if (horizontal) point.X = (float)Math.Round(point.X);
                else point.Y = (float)Math.Round(point.Y);
                point = PointFromScreen(point);
                edges[i] = horizontal ? point.X : point.Y;
            }
            return edges;
        }

        static NoesisRect GetCellRect(float[] columns, float[] rows, int x, int row)
        {
            return new NoesisRect(columns[x], rows[row], columns[x + 1] - columns[x], rows[row + 1] - rows[row]);
        }

        void DrawForestEdge(DrawingContext context, float left, float top, float cellSize)
        {
            // Keep the tree trunks narrow and near the boundary. The crowns
            // carry the forest silhouette while leaving the field readable.
            var pixel = Math.Max(2f, (float)Math.Round(cellSize * 0.28f));
            var shadow = canopyShadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 47, 72, 40));
            var deep = canopyDeepBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 54, 83, 44));
            var fill = canopyFillBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 77, 112, 55));
            var light = canopyLightBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 148, 172, 83));
            shadow.Opacity = 0.98f;
            deep.Opacity = 0.98f;
            fill.Opacity = 0.94f;
            light.Opacity = 0.92f;

            var barkShadow = treeBarkShadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 67, 47, 34));
            var barkFill = treeBarkFillBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 139, 88, 48));
            var barkLight = treeBarkLightBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 191, 134, 69));
            barkShadow.Opacity = 0.98f;
            barkFill.Opacity = 0.96f;
            barkLight.Opacity = 0.90f;

            for (var index = 0; index < CanopyPositions.Length; index++)
            {
                if (index == 4)
                {
                    continue;
                }

                var centerX = left + CanopyPositions[index] * snapshot.Width * cellSize;
                var crownTop = top - pixel * (10.2f + index % 3 * 0.2f);
                DrawTreeTrunk(context, centerX, crownTop, pixel, 6,
                    barkShadow, barkFill, barkLight);
                DrawCanopy(context, centerX, crownTop, pixel, index % CanopyVariants.Length,
                    shadow, deep, fill, light);
            }

            var rockDark = rockShadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 68, 69, 59));
            var rockFill = rockFillBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 129, 127, 105));
            var rockLight = rockLightBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 174, 165, 129));
            for (var index = 0; index < 3; index++)
            {
                var centerY = top + (index + 0.5f) * snapshot.Height * cellSize / 3f;
                var centerX = left - pixel * 7.8f;
                var crownTop = centerY - pixel * (5.1f + index % 2 * 0.2f);
                DrawTreeTrunk(context, centerX, crownTop, pixel, 7,
                    barkShadow, barkFill, barkLight);
                DrawCanopy(context, centerX, crownTop, pixel, (index + 1) % CanopyVariants.Length,
                    shadow, deep, fill, light);
                if (index != 1)
                {
                    DrawRockCluster(context, left - pixel * 5.5f,
                        centerY + (index == 0 ? cellSize * 0.46f : -cellSize * 0.52f),
                        pixel, rockDark, rockFill, rockLight);
                }
            }

            var meadow = meadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 91, 130, 57));
            var flower = flowerBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 238, 215, 130));
            var pebble = pebbleBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 135, 119, 100));
            for (var y = 0; y < snapshot.Height; y++)
            {
                for (var x = 0; x < snapshot.Width; x++)
                {
                    if (!snapshot.TryGetCell(x, y, out var cell)) continue;
                    var hash = unchecked((x * 73856093) ^ (y * 19349663));
                    var centerX = left + (x + 0.5f) * cellSize;
                    var centerY = top + (snapshot.Height - y - 0.5f) * cellSize;
                    if (cell.IsTerrainResource && cell.FoodReserve > 5f && hash % 190 == 0)
                    {
                        var blade = Math.Max(1f, (float)Math.Round(cellSize * 0.08f));
                        meadow.Opacity = 0.58f;
                        flower.Opacity = 0.84f;
                        context.DrawRectangle(meadow, null, new NoesisRect(centerX - blade * 2f, centerY, blade, blade * 3f));
                        context.DrawRectangle(meadow, null, new NoesisRect(centerX + blade, centerY - blade, blade, blade * 4f));
                        context.DrawRectangle(flower, null, new NoesisRect(centerX + blade, centerY - blade * 2f, blade, blade));
                    }
                    else if (!cell.IsTerrainResource && hash % 47 == 0)
                    {
                        // Low pebbles are a traversable ground detail.
                        var stone = Math.Max(1f, (float)Math.Round(cellSize * 0.12f));
                        pebble.Opacity = 0.62f;
                        context.DrawRectangle(pebble, null, new NoesisRect(centerX - stone, centerY, stone * 2f, stone));
                        context.DrawRectangle(pebble, null, new NoesisRect(centerX + stone, centerY + stone, stone, stone));
                    }
                }
            }
        }

        static void DrawTreeTrunk(DrawingContext context, float centerX, float canopyTop,
            float pixel, int heightPixels, Brush shadow, Brush fill, Brush light)
        {
            // Draw the bark first so the foliage overlaps its upper end like a
            // real crown. A narrow highlight keeps the trunk readable at board scale.
            var trunkTop = canopyTop + pixel * 8f;
            var trunkHeight = pixel * heightPixels;
            context.DrawRectangle(shadow, null,
                new NoesisRect(centerX - pixel * 1.5f, trunkTop, pixel * 3f, trunkHeight));
            context.DrawRectangle(fill, null,
                new NoesisRect(centerX - pixel * 0.5f, trunkTop, pixel * 2f, trunkHeight));
            context.DrawRectangle(light, null,
                new NoesisRect(centerX - pixel * 0.5f, trunkTop + pixel, pixel, Math.Max(pixel, trunkHeight - pixel)));
        }

        static void DrawCanopy(DrawingContext context, float centerX, float top,
            float pixel, int variant, Brush shadow, Brush deep, Brush fill, Brush light)
        {
            var pixels = CanopyVariants[variant];
            var left = centerX - pixels[0].Length * pixel * 0.5f;
            for (var row = 0; row < pixels.Length; row++)
            {
                for (var column = 0; column < pixels[row].Length; column++)
                {
                    Brush brush;
                    switch (pixels[row][column])
                    {
                        case '1': brush = shadow; break;
                        case '2': brush = fill; break;
                        case '3': brush = light; break;
                        case '4': brush = deep; break;
                        default: continue;
                    }

                    context.DrawRectangle(brush, null,
                        new NoesisRect(left + column * pixel, top + row * pixel, pixel, pixel));
                }
            }
        }

        static void DrawRockCluster(DrawingContext context, float centerX, float top,
            float pixel, Brush shadow, Brush fill, Brush light)
        {
            var left = centerX - RockPixels[0].Length * pixel * 0.5f;
            for (var row = 0; row < RockPixels.Length; row++)
            {
                for (var column = 0; column < RockPixels[row].Length; column++)
                {
                    Brush brush;
                    switch (RockPixels[row][column])
                    {
                        case '1': brush = shadow; break;
                        case '2': brush = fill; break;
                        case '3': brush = light; break;
                        default: continue;
                    }

                    context.DrawRectangle(brush, null,
                        new NoesisRect(left + column * pixel, top + row * pixel, pixel, pixel));
                }
            }
        }

        bool IsBirthCueCell(int x, int y)
        {
            for (var index = 0; index < birthCues.Count; index++)
            {
                if (birthCues[index].ChildX == x && birthCues[index].ChildY == y)
                {
                    return true;
                }
            }

            return birthCues.Count == 0 && matingCueOffspringX == x && matingCueOffspringY == y;
        }

        void DrawHuntFootprints(DrawingContext context, float left, float top, float cellSize)
        {
            if (huntFootprints.Count == 0)
            {
                return;
            }

            var brush = GetFoxHuntShadowBrush();
            var pixel = Math.Max(1.5f, (float)Math.Round(cellSize * 0.08f));
            for (var index = 0; index < huntFootprints.Count; index++)
            {
                var footprint = huntFootprints[index];
                var age = snapshot.Tick - footprint.Tick;
                if (age < 0 || age >= 9 || !snapshot.TryGetCell(footprint.X, footprint.Y, out _))
                {
                    continue;
                }

                var stride = (index & 1) == 0 ? -1f : 1f;
                var offsetX = -footprint.DirectionY * stride * cellSize * 0.12f;
                var offsetY = -footprint.DirectionX * stride * cellSize * 0.12f;
                var centerX = left + (footprint.X + 0.5f) * cellSize + offsetX;
                var centerY = top + (snapshot.Height - footprint.Y - 0.5f) * cellSize + offsetY;
                brush.Opacity = (1f - age / 9f) * 0.78f;
                DrawPawPrint(context, centerX - pixel * 1.5f, centerY - pixel * 1.5f, pixel, brush);
            }
        }

        void DrawFoxHuntCue(DrawingContext context, float left, float top, float cellSize)
        {
            if (!foxHuntCueActive || !snapshot.TryGetCell(foxHuntCueX, foxHuntCueY, out _))
            {
                return;
            }

            var progress = Mathf.Clamp01((Time.unscaledTime - foxHuntCueStartedAt) / FoxHuntCueDuration);
            var alpha = 1f - Mathf.SmoothStep(0f, 1f, progress);
            var pixel = Math.Max(2f, (float)Math.Round(cellSize * 0.075f));
            var pawWidth = pixel * 4f;
            var x = Mathf.Clamp(
                (float)Math.Round(left + (foxHuntCueX + 0.5f) * cellSize - pawWidth * 0.5f),
                left + 1f,
                left + snapshot.Width * cellSize - pawWidth - 1f);
            var cellTop = top + (snapshot.Height - 1 - foxHuntCueY) * cellSize;
            var y = (float)Math.Round(Math.Max(
                top + pixel,
                cellTop - pixel * 3f - Mathf.SmoothStep(0f, 1f, progress) * cellSize * 0.22f));

            var shadow = GetFoxHuntShadowBrush();
            var accent = GetFoxHuntAccentBrush();
            shadow.Opacity = alpha * 0.8f;
            accent.Opacity = alpha * 0.95f;
            DrawPawPrint(context, x, y, pixel, shadow);
            DrawPawPrint(context, x + pixel * 0.35f, y - pixel * 0.15f, pixel * 0.84f, accent);
        }

        void DrawMatingCue(DrawingContext context, float left, float top, float cellSize)
        {
            if (!matingCueActive
                || !snapshot.TryGetCell(matingCueX, matingCueY, out _)
                || !snapshot.TryGetCell(matingCueOffspringX, matingCueOffspringY, out _))
            {
                return;
            }

            var progress = GetMatingCueProgress();
            var fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / 0.22f));
            var fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((progress - 0.7f) / 0.3f));
            var alpha = fadeIn * fadeOut;
            var scale = progress < 0.62f
                ? Mathf.Lerp(0.42f, 1f, Mathf.SmoothStep(0f, 1f, progress / 0.62f))
                : 1f + Mathf.Sin(Mathf.Clamp01((progress - 0.62f) / 0.38f) * Mathf.PI) * 0.18f;
            var pixel = Math.Max(2f, (float)Math.Round(cellSize * 0.16f));
            var parentTop = top + (snapshot.Height - 1 - matingCueY) * cellSize;
            var hasMateAnchor = snapshot.TryGetCell(matingCueMateX, matingCueMateY, out _);
            var mateAnchorX = hasMateAnchor ? matingCueMateX : matingCueX;
            var mateTop = hasMateAnchor
                ? top + (snapshot.Height - 1 - matingCueMateY) * cellSize
                : parentTop;
            var centerX = left + ((matingCueX + 0.5f) + (mateAnchorX + 0.5f)) * cellSize * 0.5f;
            var heartHeight = HeartPixels.Length * pixel * scale;
            var heartY = Mathf.Max(
                top + pixel,
                Mathf.Min(parentTop, mateTop) - heartHeight - pixel * 0.45f
                    - Mathf.SmoothStep(0f, 1f, progress) * cellSize * 0.10f);

            var shadow = GetHeartShadowBrush();
            var fill = GetHeartFillBrush();
            shadow.Opacity = alpha * 0.82f;
            fill.Opacity = alpha;
            if (!snapshot.UsesCreatureCues)
            {
                DrawPixelArt(context, HeartPixels, centerX + pixel * 0.45f, heartY + pixel * 0.55f, pixel * scale, shadow);
                DrawPixelArt(context, HeartPixels, centerX, heartY, pixel * scale, fill);
            }

            var sparkleProgress = Mathf.Clamp01(progress / 0.78f);
            var sparkleAlpha = (1f - sparkleProgress) * Mathf.SmoothStep(0f, 1f, sparkleProgress * 2f);
            var sparkleScale = Mathf.Lerp(0.45f, 1.15f, Mathf.SmoothStep(0f, 1f, sparkleProgress));
            var sparkle = GetSparkleBrush();
            sparkle.Opacity = sparkleAlpha;
            if (birthCues.Count == 0)
            {
                DrawBirthSparkle(context, matingCueOffspringX, matingCueOffspringY,
                    left, top, cellSize, pixel, sparkleScale, sparkle);
            }
            else
            {
                for (var index = 0; index < birthCues.Count; index++)
                {
                    DrawBirthSparkle(context, birthCues[index].ChildX, birthCues[index].ChildY,
                        left, top, cellSize, pixel, sparkleScale, sparkle);
                }
            }
        }

        void DrawFeedbackIcons(DrawingContext context, float left, float top, float cellSize)
        {
            if (!(DataContext is VM_SimulationBoard board) || !ReferenceEquals(board.Snapshot, snapshot)) return;
            var size = Mathf.Clamp(cellSize * 0.82f, 12f, 28f);
            var right = Math.Max(left, left + snapshot.Width * cellSize - size);
            var bottom = Math.Max(top, top + snapshot.Height * cellSize - size);
            foreach (var pin in board.EventIcons)
            {
                if (!feedbackImages.TryGetValue(pin.Icon, out var image))
                {
                    image = TryFindResource($"GalapagOS.Image.Simulation.Event.{pin.Icon}") as ImageSource;
                    if (image != null) feedbackImages.Add(pin.Icon, image);
                }

                if (pin.Icon == SimulationIcon.SecondWind)
                {
                    DrawSecondWindBadge(context, pin, image, left, top, cellSize);
                    continue;
                }
                if (image == null) continue;

                var x = Mathf.Clamp(left + (pin.X + 0.53f) * cellSize, left, right);
                var y = Mathf.Clamp(top + (snapshot.Height - 1 - pin.Y) * cellSize - size * 0.45f, top, bottom);
                var stampSize = size;
                if (snapshot.TryGetCell(pin.X, pin.Y, out var animal))
                {
                    if (animal.IsCreature && pin.X == selectedX && pin.Y == selectedY)
                    {
                        var tileLeft = left + pin.X * cellSize;
                        var outsideRight = tileLeft + cellSize * 1.12f;
                        var viewportWidth = (Parent as FrameworkElement)?.ActualWidth ?? ActualWidth;
                        var visibleRight = Math.Min(right, viewportWidth - panOffsetX - size);
                        x = outsideRight <= visibleRight ? outsideRight
                            : Math.Max(Math.Max(left, -panOffsetX), tileLeft - size - cellSize * 0.12f);
                    }

                    var beat = VM_GalapagOS_Desktop.ReducedMotionEnabled ? 0f : snapshot.Tick % 3 * 0.1f;
                    if ((animal.CreatureCues & CreatureBoardCue.HuntSniffing) != 0 && pin.Icon == SimulationIcon.Searching)
                    {
                        var muzzleX = left + (pin.X + 0.40f) * cellSize;
                        var muzzleY = top + (snapshot.Height - pin.Y - 0.40f) * cellSize;
                        var puffSize = Mathf.Max(1f, cellSize * 0.075f);
                        context.DrawEllipse(Brushes.WhiteSmoke, null,
                            new Point(muzzleX - cellSize * (0.18f + beat), muzzleY), puffSize, puffSize);
                        context.DrawEllipse(Brushes.WhiteSmoke, null,
                            new Point(muzzleX - cellSize * (0.36f + beat), muzzleY - cellSize * 0.12f),
                            puffSize * 0.7f, puffSize * 0.7f);
                    }
                    if ((animal.CreatureCues & CreatureBoardCue.HuntNoticed) != 0 && pin.Icon == SimulationIcon.Alert)
                    {
                        stampSize += size * beat;
                        y = Math.Max(top, y - size * beat);
                    }
                }
                context.DrawImage(image, new NoesisRect(x, y, stampSize, stampSize));
            }
        }

        void DrawSecondWindBadge(DrawingContext context, SimulationIconPin pin, ImageSource image, float left, float top, float cellSize)
        {
            const float height = 22f;
            const float padding = 6f;
            const float iconSize = 18f;
            const float iconGap = 4f;
            const float textWidth = 144f;
            var textOffset = image == null ? padding : padding + iconSize + iconGap;
            var width = textOffset + textWidth + padding;
            if (!secondWindLabels.TryGetValue(pin.EnergyGained, out var label))
            {
                var font = TryFindResource("GalapagOS.FontFamily.Monospace") as FontFamily ?? new FontFamily("Arial");
                label = new FormattedText($"Escaped · +{pin.EnergyGained} energy", font, FontWeight.Bold, FontStretch.Normal,
                    Noesis.FontStyle.Normal, 11f, Brushes.White, FlowDirection.LeftToRight, textWidth, height, 0f,
                    Noesis.TextAlignment.Center);
                secondWindLabels.Add(pin.EnergyGained, label);
            }

            var center = left + (pin.X + 0.5f) * cellSize;
            var cellTop = top + (snapshot.Height - 1 - pin.Y) * cellSize;
            var x = Mathf.Clamp(center - width * 0.5f, left, Math.Max(left, left + snapshot.Width * cellSize - width));
            var y = Math.Max(top, cellTop - height - 2f);
            context.DrawRoundedRectangle(secondWindBadge, null, new NoesisRect(x, y, width, height), 4f, 4f);
            if (image != null)
                context.DrawImage(image, new NoesisRect(x + padding, y + (height - iconSize) * 0.5f, iconSize, iconSize));
            context.DrawText(label, new NoesisRect(x + textOffset, y - 1.5f, textWidth, height));
        }

        void DrawBirthSparkle(DrawingContext context, int x, int y,
            float left, float top, float cellSize, float pixel, float scale, Brush brush)
        {
            if (!snapshot.TryGetCell(x, y, out _))
            {
                return;
            }

            DrawSparkle(context,
                left + (x + 0.5f) * cellSize,
                top + (snapshot.Height - y - 0.5f) * cellSize,
                pixel * 1.5f * scale,
                brush);
        }

        void DrawBirthPoof(DrawingContext context, NoesisRect cellRect, float cellSize)
        {
            if (!matingCueActive)
            {
                return;
            }

            var progress = GetMatingCueProgress();
            var poofProgress = Mathf.Clamp01(progress / 0.8f);
            var fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / 0.08f));
            var fadeOut = 1f - Mathf.SmoothStep(0f, 1f, poofProgress);
            var alpha = fadeIn * fadeOut;
            var scale = Mathf.Lerp(0.9f, 1.6f, Mathf.SmoothStep(0f, 1f, poofProgress));
            var pixel = Math.Max(2f, (float)Math.Round(cellSize * 0.1f));
            var centerX = cellRect.X + cellRect.Width * 0.5f;
            var height = BirthPoofPixels.Length * pixel * scale;
            var top = cellRect.Y + (cellRect.Height - height) * 0.5f;
            var shadow = GetBirthPoofShadowBrush();
            var fill = GetBirthPoofFillBrush();
            shadow.Opacity = alpha * 0.7f;
            fill.Opacity = alpha;
            DrawPixelArt(
                context,
                BirthPoofPixels,
                centerX + pixel * 0.35f,
                top + pixel * 0.35f,
                pixel * scale,
                shadow);
            DrawPixelArt(context, BirthPoofPixels, centerX, top, pixel * scale, fill);
        }

        float GetMatingCueProgress()
        {
            var currentTime = matingCuePaused ? matingCuePauseStartedAt : Time.unscaledTime;
            return Mathf.Clamp01((currentTime - matingCueStartedAt) / MatingCueDuration);
        }

        static void DrawPawPrint(DrawingContext context, float x, float y, float pixel, Brush brush)
        {
            context.DrawRectangle(brush, null,
                new NoesisRect(x, y + pixel * 1.5f, pixel * 3f, pixel * 2f));
            context.DrawRectangle(brush, null,
                new NoesisRect(x - pixel * 0.5f, y + pixel * 0.5f, pixel, pixel));
            context.DrawRectangle(brush, null,
                new NoesisRect(x + pixel, y, pixel, pixel));
            context.DrawRectangle(brush, null,
                new NoesisRect(x + pixel * 2.5f, y + pixel * 0.5f, pixel, pixel));
        }

        static void DrawPixelArt(
            DrawingContext context,
            string[] pixels,
            float centerX,
            float top,
            float pixelSize,
            Brush brush)
        {
            var width = pixels[0].Length * pixelSize;
            var left = centerX - width * 0.5f;
            for (var row = 0; row < pixels.Length; row++)
            {
                for (var column = 0; column < pixels[row].Length; column++)
                {
                    if (pixels[row][column] != '#')
                    {
                        continue;
                    }

                    context.DrawRectangle(brush, null, new NoesisRect(
                        left + column * pixelSize,
                        top + row * pixelSize,
                        pixelSize,
                        pixelSize));
                }
            }
        }

        static void DrawSparkle(DrawingContext context, float centerX, float centerY, float size, Brush brush)
        {
            context.DrawRectangle(brush, null, new NoesisRect(centerX - size * 0.25f, centerY - size, size * 0.5f, size * 2f));
            context.DrawRectangle(brush, null, new NoesisRect(centerX - size, centerY - size * 0.25f, size * 2f, size * 0.5f));
            context.DrawEllipse(brush, null, new Noesis.Point(centerX, centerY), size * 0.32f, size * 0.32f);
        }

        SolidColorBrush GetFoxHuntShadowBrush()
        {
            return foxHuntShadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 92, 47, 33));
        }

        SolidColorBrush GetFoxHuntAccentBrush()
        {
            return foxHuntAccentBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 237, 177, 77));
        }

        SolidColorBrush GetHeartShadowBrush()
        {
            return heartShadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 91, 47, 53));
        }

        SolidColorBrush GetHeartFillBrush()
        {
            return heartFillBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 240, 128, 128));
        }

        SolidColorBrush GetSparkleBrush()
        {
            return sparkleBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 255, 244, 176));
        }

        SolidColorBrush GetBirthPoofShadowBrush()
        {
            return birthPoofShadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 103, 80, 52));
        }

        SolidColorBrush GetBirthPoofFillBrush()
        {
            return birthPoofFillBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 255, 246, 215));
        }

        void DrawTerrain(DrawingContext context, float[] columns, float[] rows, float left, float top, float cellSize)
        {
            var bounds = new NoesisRect(columns[0], rows[0], columns[snapshot.Width] - columns[0], rows[snapshot.Height] - rows[0]);
            var terrainColumns = GetPixelAlignedEdges(left - cellSize * 0.5f, cellSize, snapshot.Width + 1, true);
            var terrainRows = GetPixelAlignedEdges(top - cellSize * 0.5f, cellSize, snapshot.Height + 1, false);
            var hasEmptyCells = snapshot.PlayableCellCount < snapshot.Width * snapshot.Height;
            var drawWater = snapshot.HasWaterVisuals && waterTerrainTiles != null;
            var clip = hasEmptyCells && !drawWater
                ? CreatePlayableTerrainClip(columns, rows)
                : new RectangleGeometry(bounds);
            context.PushClip(clip);
            try
            {
                context.DrawRectangle(Brushes.SaddleBrown, null, bounds);
                DrawTerrainFamily(context, grassTerrainTiles, TerrainVisualFamily.Grass, terrainColumns, terrainRows, drawWater);
                DrawTerrainFamily(context, desertTerrainTiles, TerrainVisualFamily.Desert, terrainColumns, terrainRows, drawWater);
                DrawTerrainFamily(context, shoreTerrainTiles, TerrainVisualFamily.Shore, terrainColumns, terrainRows, drawWater);
                if (drawWater)
                {
                    DrawTerrainFamily(context, waterTerrainTiles, TerrainVisualFamily.Water, terrainColumns, terrainRows, drawWater);
                }
            }
            finally { context.Pop(); }
        }

        private Noesis.Geometry CreatePlayableTerrainClip(float[] columns, float[] rows)
        {
            // Terrain sprites straddle cell edges. Clip the entire layer to contiguous runs of cells.
            var geometry = new StreamGeometry();
            using var path = geometry.Open();
            for (var row = 0; row < snapshot.Height; row++)
            {
                var y = snapshot.Height - 1 - row;
                var x = 0;
                while (x < snapshot.Width)
                {
                    if (!snapshot.TryGetCell(x, y, out _))
                    {
                        x++;
                        continue;
                    }

                    var start = x++;
                    while (x < snapshot.Width && snapshot.TryGetCell(x, y, out _))
                    {
                        x++;
                    }

                    path.BeginFigure(new Point(columns[start], rows[row]), isFilled: true, isClosed: true);
                    path.LineTo(new Point(columns[x], rows[row]), isStroked: true, isSmoothJoin: false);
                    path.LineTo(new Point(columns[x], rows[row + 1]), isStroked: true, isSmoothJoin: false);
                    path.LineTo(new Point(columns[start], rows[row + 1]), isStroked: true, isSmoothJoin: false);
                }
            }

            return geometry;
        }

        void DrawTerrainFamily(DrawingContext context, CroppedBitmap[] tiles, TerrainVisualFamily family,
            float[] columns, float[] rows, bool drawWater)
        {
            if (tiles == null) return;
            for (var y = 0; y <= snapshot.Height; y++)
            for (var x = 0; x <= snapshot.Width; x++)
            {
                var mask = snapshot.GetTerrainVertexMask(x, y, family);
                if (family != TerrainVisualFamily.Grass && mask == 0) continue;
                if (family == TerrainVisualFamily.Grass && drawWater
                    && snapshot.GetTerrainVertexMask(x, y, TerrainVisualFamily.Water) == TerrainTileResolver.FullMask)
                {
                    continue;
                }
                DrawTerrainSprite(context, tiles, mask, GetCellRect(columns, rows, x, snapshot.Height - y));
            }
        }

        void DrawSpeciesSprite(DrawingContext context, SimulationCellSnapshot cell, NoesisRect cellRect)
        {
            if (cell.IsMeatResource)
            {
                var size = Mathf.Min(cellRect.Width, cellRect.Height);
                var centerX = cellRect.X + cellRect.Width * 0.5f;
                var centerY = cellRect.Y + cellRect.Height * 0.5f;
                meatShadowBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 93, 43, 35));
                meatFillBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 186, 83, 54));
                meatBoneBrush ??= new SolidColorBrush(Noesis.Color.FromArgb(255, 239, 217, 168));
                context.DrawEllipse(meatShadowBrush, null,
                    new Noesis.Point(centerX - size * 0.025f, centerY), size * 0.28f, size * 0.18f);
                context.DrawEllipse(meatFillBrush, null,
                    new Noesis.Point(centerX - size * 0.06f, centerY), size * 0.19f, size * 0.13f);
                context.DrawRectangle(meatBoneBrush, null,
                    new NoesisRect(centerX + size * 0.04f, centerY - size * 0.035f, size * 0.2f, size * 0.07f));
                context.DrawEllipse(meatBoneBrush, null,
                    new Noesis.Point(centerX + size * 0.24f, centerY), size * 0.06f, size * 0.06f);
                return;
            }

            if (cell.IsPlantResource && !cell.IsTerrainResource)
            {
                if (grassTerrainTiles != null)
                {
                    DrawTerrainSprite(context, grassTerrainTiles, TerrainTileResolver.FullMask, cellRect);
                }

                return;
            }

            var index = GetAnimalAtlasIndex(cell);
            if (animalSprites == null
                || index < 0
                || index >= animalSprites.Length
                || animalSprites[index] == null)
            {
                return;
            }

            foreach (var fade in camouflageFades)
            {
                if (fade.EntityId != cell.EntityId) continue;

                var progress = Mathf.Clamp01((Time.unscaledTime - fade.StartedAt) / CamouflageFadeDuration);
                fade.Brush ??= new ImageBrush();
                fade.Brush.ImageSource = animalSprites[index];
                fade.Brush.Opacity = Mathf.Lerp(1f, 0.3f, progress < 0.4f
                    ? progress / 0.4f : (1f - progress) / 0.6f);
                context.DrawRectangle(fade.Brush, null, cellRect);
                return;
            }

            context.DrawImage(animalSprites[index], cellRect);
        }

        static void DrawTerrainSprite(
            DrawingContext context,
            CroppedBitmap[] sprites,
            int mask,
            NoesisRect cellRect)
        {
            if (mask >= 0 && mask < sprites.Length && sprites[mask] != null)
            {
                context.DrawImage(sprites[mask], cellRect);
            }
        }

        int GetAnimalAtlasIndex(SimulationCellSnapshot cell)
        {
            if (AnimalAtlasIndexBySpecies.TryGetValue(cell.SpeciesId, out var index))
            {
                return index;
            }

            return GetSpeciesRole(cell) == SpeciesRole.Carnivore ? 0 : 4;
        }

        SpeciesRole GetSpeciesRole(SimulationCellSnapshot cell)
        {
            if (snapshot != null && snapshot.SpeciesRoles.TryGetValue(cell.SpeciesId, out var role))
            {
                return role;
            }

            if (cell.SpeciesId == SpeciesIds.Plant)
            {
                return SpeciesRole.Plant;
            }

            return cell.SpeciesId == SpeciesIds.Carnivore
                ? SpeciesRole.Carnivore
                : SpeciesRole.Herbivore;
        }
    }
}
