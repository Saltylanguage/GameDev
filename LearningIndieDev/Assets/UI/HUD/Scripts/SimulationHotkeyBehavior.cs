using Noesis;
using NoesisApp;

namespace SaltyGame
{
    public sealed class SimulationHotkeyBehavior : Behavior<UserControl>
    {
        FrameworkElement options;
        UIElement previousFocus;

        protected override void OnAttached()
        {
            AssociatedObject.Loaded += OnLoaded;
            AssociatedObject.PreviewKeyDown += OnPreviewKeyDown;
        }

        protected override void OnDetaching()
        {
            AssociatedObject.Loaded -= OnLoaded;
            AssociatedObject.PreviewKeyDown -= OnPreviewKeyDown;
            if (options != null)
            {
                options.IsVisibleChanged -= OnOptionsVisibilityChanged;
            }
        }

        void OnLoaded(object sender, RoutedEventArgs args)
        {
            if (options == null && AssociatedObject.FindName("SimulationOptions") is FrameworkElement menu)
            {
                options = menu;
                options.IsVisibleChanged += OnOptionsVisibilityChanged;
            }

            if (AssociatedObject.Keyboard.FocusedElement == null)
            {
                AssociatedObject.Focus();
            }
        }

        void OnOptionsVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            if (options.IsVisible)
            {
                previousFocus = AssociatedObject.Keyboard.FocusedElement;
                // Focus after visibility has propagated to the menu's children.
                AssociatedObject.Dispatcher.BeginInvoke(() =>
                {
                    if (options.IsVisible)
                    {
                        (AssociatedObject?.FindName("CloseSimulationOptions") as Button)?.Focus();
                    }
                });
            }
            else
            {
                if (previousFocus?.Focus() != true)
                {
                    AssociatedObject.Focus();
                }

                previousFocus = null;
            }
        }

        void OnPreviewKeyDown(object sender, KeyEventArgs args)
        {
            var keyboard = AssociatedObject.Keyboard;
            if (!(AssociatedObject.DataContext is VM_SimulationShell shell))
            {
                return;
            }

            if (args.Key == Key.Escape && keyboard.Modifiers == ModifierKeys.None)
            {
                args.Handled = true;
                if (!args.IsRepeat) shell.ToggleOptionsCommand.Execute(null);
                return;
            }

            if (options?.IsVisible == true && !options.IsKeyboardFocusWithin)
            {
                args.Handled = true;
                return;
            }

            if (keyboard.Modifiers != ModifierKeys.None || !shell.CanUsePlaybackShortcuts
                || keyboard.FocusedElement is TextBoxBase)
            {
                return;
            }

            switch (args.Key)
            {
                case Key.Space:
                    if (!args.IsRepeat) shell.TogglePlayback();
                    break;
                case Key.Tab:
                    if (shell.RecentFieldUpdates.Count == 0) return;
                    if (!args.IsRepeat && shell.SelectNextFieldUpdate() is SimulationFieldUpdate selected)
                    {
                        var window = (HeaderedContentControl)AssociatedObject.FindName("SimulationWindow");
                        var panel = (FrameworkElement)window.Content;
                        var feed = (ListBox)(AssociatedObject.FindName("HabitatFieldUpdates") ?? panel.FindName("HabitatFieldUpdates"));
                        feed.ScrollIntoView(selected);
                    }
                    break;
                case Key.D1 or Key.NumPad1:
                    shell.SetPlaybackSpeedCommand.Execute("1");
                    break;
                case Key.D2 or Key.NumPad2:
                    shell.SetPlaybackSpeedCommand.Execute("2");
                    break;
                case Key.D3 or Key.NumPad3:
                    shell.SetPlaybackSpeedCommand.Execute("3");
                    break;
                case Key.D4 or Key.NumPad4:
                    shell.SetPlaybackSpeedCommand.Execute("4");
                    break;
                default:
                    return;
            }

            args.Handled = true;
        }
    }
}
