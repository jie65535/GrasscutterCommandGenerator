// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunPointerChecks()
        {
            var first = new ComboBox { Items = { "A", "B" }, SelectedIndex = 0, Height = 34 };
            var second = new ComboBox { Items = { "C", "D" }, SelectedIndex = 1, Height = 34 };
            var next = new Button { Content = "Next", Height = 34 };
            var fixture = new StackPanel { Width = 225, Children = { first, second, next } };
            using var overlay = AddTestOverlay(fixture);
            fixture.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Loaded);

            static void MouseEvent(UIElement target, RoutedEvent type) =>
                target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = type });

            // Use the rendered hit target and WPF's own toggle provider. Never move the
            // player's pointer or send system-wide input to an offscreen test window.
            async Task Press(ComboBox choice, double x, bool expected)
            {
                var toggle = (ToggleButton)Motion.Part(choice, "Toggle");
                var hit = (DependencyObject)choice.InputHitTest(new Point(x, choice.ActualHeight / 2));
                if (toggle.ClickMode != ClickMode.Press || hit == null || (hit != toggle && !toggle.IsAncestorOf(hit)))
                    throw new InvalidOperationException("Wrong pointer target");
                MouseEvent(toggle, Mouse.PreviewMouseDownEvent);
                ((IToggleProvider)new ToggleButtonAutomationPeer(toggle)).Toggle();
                MouseEvent(toggle, Mouse.PreviewMouseUpEvent);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                if (choice.IsDropDownOpen != expected || ((Popup)Motion.Part(choice, "PART_Popup")).IsOpen != expected ||
                    (!expected && choice.IsMouseCaptureWithin))
                    throw new InvalidOperationException("Unstable popup or stale mouse capture");
            }

            try
            {
                first.Focus();
                await Press(first, 16, true);
                await Press(first, first.ActualWidth - 14, false);
                first.Focus();
                MouseEvent(next, Mouse.PreviewMouseDownEvent);
                next.Focus();
                MouseEvent(next, Mouse.PreviewMouseUpEvent);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                if (first.IsDropDownOpen || first.IsMouseCaptureWithin || first.SelectedIndex != 0)
                    throw new InvalidOperationException("The focused selector intercepted a neighboring click");
                await Press(second, second.ActualWidth - 14, true);
                await Press(second, 16, false);
                if (first.IsDropDownOpen || first.IsMouseCaptureWithin || second.SelectedIndex != 1)
                    throw new InvalidOperationException("Two adjacent selectors interfered");
            }
            finally
            {
                first.IsDropDownOpen = second.IsDropDownOpen = false;
            }
        }
    }
}
