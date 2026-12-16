// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunScrollMotionChecks()
        {
            static void Check(bool value, string message)
            {
                if (!value) throw new InvalidOperationException("Wheel: " + message);
            }
            static void Wheel(UIElement source, int delta = -120) =>
                source.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
                    { RoutedEvent = Mouse.MouseWheelEvent });
            static string State() => $"motion={ScrollMotion.IsScrolling}, modifiers={Keyboard.Modifiers}, " +
                $"capture={Mouse.Captured?.GetType().Name ?? "none"}";

            static async Task AwaitIdle()
            {
                // Stop() detaches the rendering callback before the final queued
                // ScrollToVerticalOffset reaches layout. Drain that layout as well.
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    // Synthetic wheel events also consult the desktop's actual
                    // modifier keys and capture. Wait without changing either.
                    if (!ScrollMotion.IsScrolling && Mouse.Captured == null && Keyboard.Modifiers == ModifierKeys.None)
                        return;
                    if (clock.ElapsedMilliseconds >= 3000)
                        throw new TimeoutException("Wheel did not become idle: " + State());
                    await Task.Delay(15);
                }
            }

            static bool Near(double x, double y) => Math.Abs(x - y) < 1;
            static ScrollContentPresenter Presenter(DependencyObject root)
            {
                if (root is ScrollContentPresenter content) return content;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                    if (Presenter(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
                return null;
            }

            int lines = SystemParameters.WheelScrollLines;
            if (lines <= 0)
            {
                Console.WriteLine("Scroll motion checks skipped for system page scrolling or disabled wheel");
                return;
            }
            double step = 16.0 * lines;
            var mode = Motion.Mode;
            var surface = new Border { Height = 160 + 4 * step };
            var inner = new ScrollViewer { Height = 160, Content = surface };
            var list = new ListBox { Height = 100, ItemsSource = Enumerable.Range(0, 10000) };
            var text = new TextBox
            {
                Height = 64, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Text = string.Join("\n", Enumerable.Range(0, 50))
            };
            var password = new PasswordBox { Height = 36 };
            var body = new StackPanel { Children = { inner, list, text, password, new Border { Height = 320 + 4 * step } } };
            var outer = new ScrollViewer { Height = 320, Content = body };
            var window = new StudioWindow(this, "Scroll", OnlineIcons.BundledThumbnail(HomeIcon(null, "Wish")), new UserControl { Content = outer })
                { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
            try
            {
                Motion.Select("On");
                window.Show();
                await AwaitIdle();
                int changes = 0;
                inner.ScrollChanged += (_, e) => { if (e.VerticalChange != 0) changes++; };
                Wheel(surface);
                Wheel(surface);
                Check(ScrollMotion.IsScrolling, "nested scroll did not start, " + State());
                await AwaitIdle();
                Check(Near(inner.VerticalOffset, step * 2) && outer.VerticalOffset == 0,
                    $"nested destination {inner.VerticalOffset} / {outer.VerticalOffset}, expected {step * 2}, changes={changes}");
                Check(changes > 1, "smooth movement");

                Wheel(surface);
                Wheel(surface, 120);
                await AwaitIdle();
                Check(Near(inner.VerticalOffset, step), "reverse from visible offset");
                inner.ScrollToBottom();
                inner.UpdateLayout();
                Wheel(surface);
                await AwaitIdle();
                Check(Near(outer.VerticalOffset, step), "pass boundary to parent");

                outer.ScrollToTop();
                outer.UpdateLayout();
                var first = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
                bool listMoved = false;
                list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
                    listMoved |= e.VerticalChange > 0));
                Wheel(first);
                list.UpdateLayout();
                Check(listMoved && outer.VerticalOffset == 0 && list.ItemContainerGenerator.ContainerFromIndex(9000) == null,
                    "native list and virtualization");

                var listScroll = Viewport(list);
                listScroll.ScrollToTop();
                outer.ScrollToVerticalOffset(2 * step);
                outer.UpdateLayout();
                Wheel(Presenter(list), 120);
                await AwaitIdle();
                Check(Near(outer.VerticalOffset, step) && listScroll.VerticalOffset == 0 && list.SelectedIndex == -1,
                    "list at top passes upward wheel to page");

                outer.ScrollToTop();
                outer.UpdateLayout();
                Wheel(Presenter(text));
                outer.UpdateLayout();
                Check(text.VerticalOffset > 0 && outer.VerticalOffset == 0, "multiline input scrolls first");
                text.ScrollToEnd();
                outer.UpdateLayout();
                Wheel(Presenter(text));
                Wheel(Presenter(text));
                await AwaitIdle();
                Check(Near(outer.VerticalOffset, 2 * step), "input at bottom keeps the page's accumulated motion");

                outer.ScrollToTop();
                outer.UpdateLayout();
                Wheel(Presenter(password), -20);
                outer.UpdateLayout();
                Check(outer.VerticalOffset > 0, "fine wheel over password field reaches page");
                outer.ScrollToTop();
                outer.UpdateLayout();
                Wheel(body, -20);
                outer.UpdateLayout();
                Check(outer.VerticalOffset > 0, "native fine wheel");
                outer.ScrollToTop();
                outer.UpdateLayout();

                void Consume(object sender, MouseWheelEventArgs e) => e.Handled = true;
                body.MouseWheel += Consume;
                Wheel(body);
                Wheel(surface);
                body.MouseWheel -= Consume;
                Check(!ScrollMotion.IsScrolling, "child consumed the wheel");
                await AwaitIdle();
                Check(outer.VerticalOffset == 0, "child wheel priority");

                Wheel(body);
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(body),
                    Environment.TickCount, Key.PageDown) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                body.RaiseEvent(key);
                Check(!ScrollMotion.IsScrolling, "keyboard cancellation");
                await AwaitIdle();
                Check(!key.Handled && outer.VerticalOffset == 0, "keyboard interrupts wheel");

                Wheel(body);
                outer.ScrollToVerticalOffset(12);
                outer.UpdateLayout();
                await AwaitIdle();
                Check(Near(outer.VerticalOffset, 12), "explicit positioning interrupts wheel");
                outer.ScrollToTop();
                outer.UpdateLayout();

                Wheel(body);
                Motion.Select("Off");
                Check(!ScrollMotion.IsScrolling, "immediate cancellation when disabled");
                await AwaitIdle();
                Check(outer.VerticalOffset == 0, "cancel when disabled");
                Wheel(surface);
                outer.UpdateLayout();
                Check(outer.VerticalOffset > 0 && Near(inner.VerticalOffset, inner.ScrollableHeight), "nested boundary with motion disabled");
                Wheel(Presenter(list), 120);
                outer.UpdateLayout();
                Check(outer.VerticalOffset == 0, "list boundary with motion disabled");
                Wheel(body);
                outer.UpdateLayout();
                Check(outer.VerticalOffset > 0, "native wheel when disabled");

                Motion.Select("On");
                double before = outer.VerticalOffset;
                Wheel(body);
                outer.Visibility = Visibility.Collapsed;
                await AwaitIdle();
                Check(Near(outer.VerticalOffset, before), "stop on page change");
                Console.WriteLine("Scroll motion checks passed");
            }
            finally
            {
                window.Close();
                Motion.Select(mode);
            }
        }
    }
}
