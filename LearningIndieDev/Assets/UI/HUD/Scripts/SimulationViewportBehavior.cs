using System;
using Noesis;
using NoesisApp;

namespace SaltyGame
{
    public sealed class SimulationViewportBehavior : Behavior<UserControl>
    {
        const float DesignWidth = 1280f;
        const float DesignHeight = 720f;

        protected override void OnAttached()
        {
            AssociatedObject.SizeChanged += OnSizeChanged;
            FitDesignSurface();
        }

        protected override void OnDetaching()
        {
            AssociatedObject.SizeChanged -= OnSizeChanged;
        }

        void OnSizeChanged(object sender, SizeChangedEventArgs e) => FitDesignSurface();

        void FitDesignSurface()
        {
            var width = AssociatedObject.ActualWidth;
            var height = AssociatedObject.ActualHeight;
            if (width <= 0f || height <= 0f
                || !(AssociatedObject.Content is Viewbox viewbox) || !(viewbox.Child is FrameworkElement surface)) return;

            // Preserve the design scale and use the extra space on wider or taller viewports.
            var scale = Math.Min(width / DesignWidth, height / DesignHeight);
            surface.Width = width / scale;
            surface.Height = height / scale;
        }
    }
}
