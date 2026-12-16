// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunInteractionChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException(name);
            }
            static FrameworkElement Part(Control control, string name) =>
                Motion.Part(control, name) ?? throw new InvalidOperationException("Missing " + name);
            static void Space(Button button, RoutedEvent keyEvent) =>
                button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(button),
                    Environment.TickCount, Key.Space) { RoutedEvent = keyEvent });

            // ButtonBase reads physical input even for synthetic key events.
            static async Task WaitForIdleInput()
            {
                for (int i = 0; i < 100 && (Mouse.LeftButton == MouseButtonState.Pressed ||
                    Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) || Mouse.Captured != null); i++) await Task.Delay(20);
            }

            int clicks = 0;
            var action = new Button { Content = "Action", Width = 260, Height = 40 };
            action.Click += (_, _) => clicks++;
            var field = new TextBox();
            var list = new ListBox { Items = { "First", "Second" } };
            var fixture = new StackPanel { Width = 270, Children = { action, field, list } };
            var mode = Motion.Mode;
            try
            {
                Motion.Select("On");
                using var overlay = AddTestOverlay(fixture);
                fixture.UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
                var face = Part(action, "Face");
                var hover = Part(action, "Hover");
                var focus = Part(field, "Underline");
                var size = action.RenderSize;
                // Avoid holding a real mouse capture across an animation frame on the user's desktop.
                var held = new Border { Width = size.Width, Height = size.Height };
                fixture.Children.Add(held);
                fixture.UpdateLayout();
                Motion.SetPressed(held, true);
                await Task.Delay(160);
                Check(held.RenderTransform is ScaleTransform { ScaleX: < 1 and > .98 }, "Long press holds");
                Motion.SetPressed(held, false);
                fixture.Children.Remove(held);
                await WaitForIdleInput();
                Space(action, Keyboard.KeyDownEvent);
                Check(action.IsPressed && Motion.GetPressed(face) && clicks == 0 &&
                    face.RenderTransform.HasAnimatedProperties && action.RenderSize == size,
                    "Pressed feedback precedes the action without resizing the target");
                Space(action, Keyboard.KeyUpEvent);
                Check(clicks == 1 && !action.IsPressed && !Motion.GetPressed(face),
                    $"Space release invokes once (clicks={clicks}, pressed={action.IsPressed}, face={Motion.GetPressed(face)}, mouse={Mouse.LeftButton}, captured={action.IsMouseCaptured})");
                for (int i = 0; i < 6; i++)
                {
                    Space(action, Keyboard.KeyDownEvent);
                    Space(action, Keyboard.KeyUpEvent);
                }
                Check(clicks == 7, "Repeated actions are independent of animation timing");
                Motion.SetHot(hover, true);
                Motion.SetHot(hover, false);
                Motion.SetHot(hover, true);
                Check(hover.HasAnimatedProperties && !hover.IsHitTestVisible, "Hover remains interruptible");
                field.Focus();
                Check(field.IsKeyboardFocused && focus.Opacity == 1 && focus.RenderTransform.HasAnimatedProperties,
                    "Keyboard focus has a distinct marker");
                list.SelectedIndex = 0;
                var first = Part((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0), "Stripe");
                var second = Part((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1), "Stripe");
                Check(first.Opacity == 1 && first.RenderTransform.HasAnimatedProperties && second.Opacity == 0,
                    "The current row has its own selection marker");
                list.SelectedIndex = 1;
                Check(first.Opacity == 0 && second.Opacity == 1, "Previous selection disappears immediately");
                Motion.Select("Off");
                Motion.SetHot(hover, false);
                list.SelectedIndex = 0;
                await Task.Delay(100);
                Check(face.RenderTransform.Value.IsIdentity && hover.Opacity == 0 && first.RenderTransform.Value.IsIdentity &&
                    second.Opacity == 0 && focus.RenderTransform.Value.IsIdentity, "Interrupted layers stop cleanly");
                await WaitForIdleInput();
                Space(action, Keyboard.KeyDownEvent);
                Space(action, Keyboard.KeyUpEvent);
                Check(clicks == 8 && !face.RenderTransform.HasAnimatedProperties && face.RenderTransform.Value.IsIdentity,
                    $"Disabled motion does not delay input (clicks={clicks}, pressed={action.IsPressed}, mouse={Mouse.LeftButton})");
                overlay.Dispose();

                form.NavigateTo<PageGiveItem>();
                UpdateLayout();
                Motion.Select("On");
                form.SelectPage(form.Home);
                Check(Hero.RenderTransform.HasAnimatedProperties && Launchers.RenderTransform.HasAnimatedProperties,
                    "Home transitions in groups");
                form.NavigateTo<PageGiveItem>();
                Filter.Text = "201";
                Check(CatalogChoices.RenderTransform.HasAnimatedProperties && CatalogDetail.RenderTransform.HasAnimatedProperties
                    && TextField.Of(Filter).ClearButton.IsVisible, "Filter is usable during entry");
                TextField.Of(Filter).ClearButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Filter.Text == "" && Filter.IsKeyboardFocused && !TextField.Of(Filter).ClearButton.IsVisible,
                    "Clear returns to input before the next keystroke");
                form.NavigateTo<PageGiveWeapon>();
                form.SelectPage(form.Home);
                Search();
                Filter.Text = "202";
                Motion.Select("Off");
                await Task.Delay(130);
                Check(CatalogView.IsVisible && Filter.Text == "202" && CatalogChoices.RenderTransform.Value.IsIdentity
                    && CatalogDetail.RenderTransform.Value.IsIdentity && CatalogDetail.Opacity == 1,
                    "Rapid navigation leaves no delayed transition");
                Check(FocusPageSearch() && Filter.SelectedText == "202", "Find selects the current query");
                Filter.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Filter),
                    Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
                Check(CatalogView.IsVisible && Filter.Text.Length == 0, "Escape clears the search before leaving the catalog");
                foreach (var key in new[] { nameof(PageSpawn), nameof(PageCustomCommands), nameof(PageWeather) })
                {
                    form.SelectPage(form.Pages[key]);
                    await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    Check(FocusPageSearch() && Keyboard.FocusedElement is TextBox, key + " focuses a visible search");
                    var search = (TextBox)Keyboard.FocusedElement;
                    string query = search.Text;
                    search.Text = new string('x', 80);
                    UpdateLayout();
                    var body = TextField.Of(search);
                    var clear = body.ClearButton;
                    var end = clear.TranslatePoint(new Point(clear.ActualWidth, clear.ActualHeight), search);
                    var area = (ScrollViewer)search.Template.FindName("PART_ContentHost", search);
                    var textRight = area.TranslatePoint(new Point(area.ActualWidth, 0), clear).X;
                    Check(clear.IsVisible && !clear.Focusable && end.X < search.ActualWidth && end.Y <= search.ActualHeight
                        && textRight <= 1, key + " clear action stays inside without overlapping text");
                    clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(search.IsKeyboardFocused && search.Text.Length == 0 && !clear.IsVisible, key + " clear retains focus");
                    search.Text = query;
                }
                Console.WriteLine("Interaction checks passed");
            }
            finally
            {
                if (action.IsMouseCaptured) action.ReleaseMouseCapture();
                Motion.Select(mode);
            }
        }
    }
}
