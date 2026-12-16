// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace GrasscutterTools.Modern
{
    internal static class ScrollMotion
    {
        private const double LineHeight = 16; // WPF's physical scroll line, in DIPs
        private static ScrollViewer active;
        private static double position, target, remaining;
        private static long lastFrame;

        internal static bool IsScrolling => active != null;

        // Bubble after the content has had a chance to handle the wheel, just
        // before the enclosing ScrollViewer applies its usual instant jump.
        internal static void Install()
        {
            EventManager.RegisterClassHandler(typeof(ScrollContentPresenter), Mouse.MouseWheelEvent,
                new MouseWheelEventHandler(Wheel));
            EventManager.RegisterClassHandler(typeof(ComboBox), Mouse.PreviewMouseWheelEvent,
                new MouseWheelEventHandler(ScrollPastChoice));
        }

        private static void ScrollPastChoice(object sender, MouseWheelEventArgs e)
        {
            // A closed ComboBox keeps keyboard focus after choosing. Wheel input
            // should scroll the page without silently changing that choice.
            if (sender is not ComboBox { IsDropDownOpen: false, IsKeyboardFocusWithin: true } combo ||
                Parent(combo) is not UIElement parent) return;
            Forward(parent, e);
        }

        private static void Forward(UIElement parent, MouseWheelEventArgs e)
        {
            e.Handled = true;
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                { RoutedEvent = Mouse.MouseWheelEvent });
        }

        private static ScrollViewer FindScroller(DependencyObject source, bool down)
        {
            ScrollViewer destination = null;
            for (var node = source; node != null; node = Parent(node))
            {
                if (node is Workbench or StudioWindow) return destination;
                if (node is ComboBox or RangeBase) return null;
                if (node is not ScrollViewer viewer) continue;
                if (viewer.TemplatedParent is not (null or ListBox or TreeView or PasswordBox)) return null;
                if (destination == null && viewer.IsVisible && viewer.IsEnabled && viewer.ViewportHeight > 0 &&
                    viewer.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled &&
                    (down ? viewer.VerticalOffset < viewer.ScrollableHeight : viewer.VerticalOffset > 0))
                    destination = viewer;
            }
            return null;
        }

        private static DependencyObject Parent(DependencyObject node) =>
            node is Visual ? VisualTreeHelper.GetParent(node) : (node as FrameworkContentElement)?.Parent;

        private static void Wheel(object sender, MouseWheelEventArgs e)
        {
            // TextBoxBase already bubbles at the edge of its own content. Start
            // at the current presenter so the page can handle that same event.
            if (sender is not ScrollContentPresenter { TemplatedParent: ScrollViewer page } ||
                page.TemplatedParent is TextBoxBase) return;
            var destination = FindScroller(page, e.Delta < 0);
            if (active != destination) Stop();
            if (destination == null) return;
            if (e.Delta == 0 || e.StylusDevice != null || Keyboard.Modifiers != ModifierKeys.None || Mouse.Captured != null)
            {
                Stop();
                return;
            }

            // ScrollViewer consumes the wheel even at the end of a list. Resume
            // bubbling above it so intervening controls still get first refusal.
            if (destination != page)
            {
                if (Parent(page) is UIElement parent) Forward(parent, e);
                return;
            }

            // Keep item virtualization, high-resolution input and instant scrolling native.
            int lines = SystemParameters.WheelScrollLines;
            int notch = Mouse.MouseWheelDeltaForOneLine;
            if (page.TemplatedParent != null || page.CanContentScroll || page.VerticalScrollBarVisibility == ScrollBarVisibility.Hidden ||
                e.Delta % notch != 0 || lines <= 0 || !Motion.Enabled)
            {
                Stop();
                return;
            }

            e.Handled = true;
            if (active == null)
            {
                active = page;
                position = target = page.VerticalOffset;
                lastFrame = Stopwatch.GetTimestamp();
                active.ScrollChanged += Changed;
                active.PreviewKeyDown += Interrupt;
                active.PreviewMouseDown += Interrupt;
                active.PreviewTouchDown += Interrupt;
                active.RequestBringIntoView += Interrupt;
                active.IsVisibleChanged += VisibilityChanged;
                active.Unloaded += Interrupt;
                CompositionTarget.Rendering += Render;
            }

            // Accumulate detents in one destination. A reversal starts from the
            // visible offset, discarding any outstanding travel immediately.
            double step = -LineHeight * lines * (e.Delta / notch);
            if ((target - position) * step < 0) target = position = page.VerticalOffset;
            target = Math.Max(0, Math.Min(page.ScrollableHeight, target + step));
            remaining = 140;
        }

        private static void Render(object sender, EventArgs e)
        {
            if (active == null) return;
            long now = Stopwatch.GetTimestamp();
            double elapsed = (now - lastFrame) * 1000.0 / Stopwatch.Frequency;
            lastFrame = now;
            // Cubic ease-out for the distance left since the previous frame.
            double fraction = Math.Max(0, 1 - elapsed / remaining);
            remaining -= elapsed;
            position = target + (position - target) * fraction * fraction * fraction;
            if (Math.Abs(position - target) < .5) position = target;
            else if (Math.Abs(position - active.VerticalOffset) < .5) return;
            active.ScrollToVerticalOffset(position);
            if (position == target) Stop();
        }

        private static void Changed(object sender, ScrollChangedEventArgs e)
        {
            if (sender == e.OriginalSource && (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0 ||
                e.VerticalChange != 0 && Math.Abs(e.VerticalOffset - position) > 1))
                Stop();
        }

        private static void Interrupt(object sender, RoutedEventArgs e) => Stop();
        private static void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => Stop();

        internal static void Stop()
        {
            if (active == null) return;
            CompositionTarget.Rendering -= Render;
            active.ScrollChanged -= Changed;
            active.PreviewKeyDown -= Interrupt;
            active.PreviewMouseDown -= Interrupt;
            active.PreviewTouchDown -= Interrupt;
            active.RequestBringIntoView -= Interrupt;
            active.IsVisibleChanged -= VisibilityChanged;
            active.Unloaded -= Interrupt;
            active = null;
        }
    }
}
