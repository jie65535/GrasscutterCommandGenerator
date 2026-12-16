// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunChoiceMotionChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException(name);
            }
            static FrameworkElement Part(Control control, string name) =>
                Motion.Part(control, name) ?? throw new InvalidOperationException("Missing template part " + name);
            static void Space(ToggleButton toggle, RoutedEvent keyEvent) =>
                toggle.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(toggle),
                    Environment.TickCount, Key.Space) { RoutedEvent = keyEvent });

            var check = new CheckBox { Content = "Check", IsThreeState = true };
            var first = new RadioButton { Content = "One", IsChecked = true };
            var second = new RadioButton { Content = "Two" };
            var expander = new Expander { Header = "More", Content = new TextBox(), IsExpanded = true };
            var combo = new ComboBox { IsEditable = true, Items = { "A", "B" }, SelectedIndex = 0 };
            var fixture = new StackPanel
            {
                Width = 165, LayoutTransform = new ScaleTransform(1.5, 1.5),
                Children = { check, first, second, expander, combo }
            };
            var previous = Motion.Mode;
            try
            {
                Motion.Select("On");
                using var overlay = AddTestOverlay(fixture);
                fixture.UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
                var ring = Part(check, "Ring");
                var indicator = Part(check, "Indicator");
                var mark = Part(check, "Mark");
                var dash = Part(check, "Dash");
                var header = (ToggleButton)Part(expander, "HeaderToggle");
                var arrow = Part(header, "Chevron");
                var body = Part(expander, "Body");
                Check(arrow.RenderTransform is RotateTransform { Angle: 180, HasAnimatedProperties: false },
                    "Initially expanded chevron");

                var size = check.RenderSize;
                Space(check, Keyboard.KeyDownEvent);
                Check(check.IsPressed && indicator.RenderTransform is ScaleTransform { HasAnimatedProperties: true } &&
                    ring.RenderTransform.Value.IsIdentity && !check.IsChecked.Value, "Keyboard press stays on the glyph");
                Space(check, Keyboard.KeyUpEvent);
                Check(check.IsChecked == true && mark.IsVisible && mark.RenderTransform.HasAnimatedProperties &&
                    check.RenderSize == size, "Space selects without resizing");
                check.IsChecked = null;
                Check(dash.IsVisible && !mark.IsVisible && dash.RenderTransform.HasAnimatedProperties, "Indeterminate mark");
                check.IsChecked = false;
                Check(!dash.IsVisible && !mark.IsVisible, "Rapid uncheck");
                second.IsChecked = true;
                Check(first.IsChecked == false && !Part(first, "Mark").IsVisible &&
                    Part(second, "Mark").RenderTransform.HasAnimatedProperties, "Radio selection moves immediately");

                expander.IsExpanded = false;
                Check(!body.IsVisible && arrow.RenderTransform.HasAnimatedProperties, "Immediate collapse");
                expander.IsExpanded = true;
                Check(body.IsVisible && body.RenderTransform.HasAnimatedProperties, "Expanded content enters");
                expander.IsExpanded = false;
                combo.IsDropDownOpen = true;
                var menu = (Popup)Part(combo, "PART_Popup");
                var dropArrow = Part((ToggleButton)Part(combo, "Toggle"), "Chevron");
                Check(menu.IsOpen && menu.Child.RenderTransform.HasAnimatedProperties && dropArrow.RenderTransform.HasAnimatedProperties,
                    "Combo opens with native popup");
                combo.IsDropDownOpen = false;
                Check(!menu.IsOpen && combo.SelectedIndex == 0 && Part(combo, "PART_EditableTextBox").IsVisible,
                    "Combo closes without changing editable selection");

                Motion.Select("Off");
                await Task.Delay(260);
                Check(arrow.RenderTransform.Value.IsIdentity && dropArrow.RenderTransform.Value.IsIdentity &&
                    indicator.RenderTransform.Value.IsIdentity, "Closing wins over interrupted animations");
                expander.IsExpanded = true;
                check.IsChecked = true;
                Check(arrow.RenderTransform is RotateTransform { Angle: 180, HasAnimatedProperties: false } &&
                    body.IsVisible && mark.IsVisible && !mark.RenderTransform.HasAnimatedProperties,
                    "Off keeps the selected state and arrow");
                Console.WriteLine("Choice motion checks passed");
            }
            finally
            {
                combo.IsDropDownOpen = false;
                if (check.IsMouseCaptured) check.ReleaseMouseCapture();
                Motion.Select(previous);
            }
        }
    }
}
