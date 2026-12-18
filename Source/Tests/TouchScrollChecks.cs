// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunTouchScrollChecks()
        {
            static void Check(bool value, string message)
            {
                if (!value) throw new InvalidOperationException("Touch scrolling: " + message);
            }

            static async Task Pan(ScrollViewer viewer, int contacts)
            {
                // Exercise WPF's manipulation pipeline without requiring a touch
                // device or injecting input into the user's desktop.
                var fingers = Enumerable.Range(0, contacts)
                    .Select(i => new ScrollManipulator(viewer, i, new Point(100 + i * 30, 100))).ToArray();
                try
                {
                    foreach (var finger in fingers) Manipulation.AddManipulator(viewer, finger);
                    await Task.Delay(40);
                    for (int step = 0; step < 5; step++)
                    {
                        foreach (var finger in fingers) finger.Move(new Vector(-10, -12));
                        await Task.Delay(30);
                    }
                }
                finally
                {
                    Manipulation.CompleteManipulation(viewer);
                }
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            }

            var viewer = new ScrollViewer
            {
                Width = 260, Height = 160,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new Border { Width = 900, Height = 1800 }
            };
            var list = new ListBox
            {
                Width = 260, Height = 140, ItemsSource = Enumerable.Range(0, 10000)
            };
            var text = new TextBox { Width = 260, Text = "Select this text" };
            var password = new PasswordBox { Width = 260 };
            var disabled = new ScrollViewer { PanningMode = PanningMode.None, Height = 30 };
            var panel = new StackPanel { Children = { viewer, list, text, password, disabled } };
            var outer = new ScrollViewer
            {
                Width = 300, Height = 460,
                Content = new StackPanel { Children = { panel, new Border { Height = 800 } } }
            };
            string mode = Motion.Mode;
            try
            {
                using (AddTestOverlay(outer))
                {
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    Check(viewer.PanningMode == PanningMode.Both && viewer.IsManipulationEnabled,
                        "page viewport enables native panning");
                    Check(viewer.InputHitTest(new Point(200, 120)) != null,
                        "blank content remains a touch target");
                    Check(NavScroll.PanningMode == PanningMode.Both && Dashboard.PanningMode == PanningMode.Both,
                        "navigation and home use the shared scrolling policy");
                    Check(disabled.PanningMode == PanningMode.None && !disabled.IsManipulationEnabled,
                        "explicit opt-out is respected");

                    foreach (string setting in new[] { "On", "Off" })
                    {
                        Motion.Select(setting);
                        viewer.ScrollToHome();
                        viewer.UpdateLayout();
                        await Pan(viewer, setting == "On" ? 1 : 2);
                        Check(viewer.VerticalOffset > 0 && viewer.HorizontalOffset > 0,
                            setting + ": finger movement scrolls both axes");
                        Check(outer.VerticalOffset == 0, "nested pan leaves its enclosing page in place");
                    }

                    var listScroll = Viewport(list);
                    Check(listScroll.PanningMode == ScrollViewer.GetPanningMode(list) && listScroll.IsManipulationEnabled,
                        "list retains its native panning policy");
                    await Pan(listScroll, 1);
                    Check(listScroll.VerticalOffset > 0 && list.SelectedIndex == -1 &&
                        list.ItemContainerGenerator.ContainerFromIndex(9000) == null,
                        "touch scrolls the list without selecting or disabling virtualization");

                    Check(Viewport(text).PanningMode == ScrollViewer.GetPanningMode(text) &&
                        Viewport(password).PanningMode == ScrollViewer.GetPanningMode(password),
                        "text and password templates retain their editing policies");
                    text.Select(0, 6);
                    Check(text.SelectedText == "Select", "text selection remains available");
                }

                panel.Children.Remove(viewer);
                var window = new StudioWindow(this, "Touch scrolling", null,
                    new UserControl { Content = viewer })
                    { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
                try
                {
                    window.Show();
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    viewer.ScrollToHome();
                    viewer.UpdateLayout();
                    await Pan(viewer, 1);
                    Check(viewer.VerticalOffset > 0 && viewer.HorizontalOffset > 0,
                        "standalone editors inherit touch scrolling");
                }
                finally { window.Close(); }
            }
            finally { Motion.Select(mode); }
            Console.WriteLine("Touch scrolling checks passed");
        }

        private sealed class ScrollManipulator : IManipulator
        {
            private readonly UIElement owner;
            private Point position;

            internal ScrollManipulator(UIElement owner, int id, Point position)
            {
                this.owner = owner;
                Id = id;
                this.position = position;
            }

            public int Id { get; }
            public event EventHandler Updated;
            public Point GetPosition(IInputElement relativeTo) => owner.TranslatePoint(position, (UIElement)relativeTo);
            public void ManipulationEnded(bool cancel) { }

            internal void Move(Vector delta)
            {
                position += delta;
                Updated?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}
