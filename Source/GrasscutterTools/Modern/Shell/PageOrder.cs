// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private Expander PageOrderEditor(PageSettings settings)
        {
            var body = new StackPanel();
            var groups = new StackPanel();
            AutomationProperties.SetAutomationId(groups, "ChkListPages");
            body.Children.Add(PreferenceNote(UiText.Settings.CheckPagesToShowAndDragNames));
            body.Children.Add(groups);

            void Populate()
            {
                groups.Children.Clear();
                foreach (var group in form.PageTabOrders.GroupBy(entry => Group(form.Pages[entry.Item1])).OrderBy(g => g.Key))
                {
                    if (group.Key < 0) continue; // Home is pinned above all groups.
                    var title = group.Key < Sections.Length ? T(Sections[group.Key]) :
                        UiText.Settings.SidebarFooter;
                    var heading = PreferenceNote(title);
                    heading.FontWeight = FontWeights.SemiBold;
                    heading.Margin = new Thickness(5, 12, 4, 5);
                    groups.Children.Add(heading);
                    var rows = new StackPanel();
                    var section = new Border { Child = rows, CornerRadius = new CornerRadius(9), Padding = new Thickness(2) };
                    section.SetResourceReference(Border.BackgroundProperty, "Paper");
                    groups.Children.Add(section);
                    foreach (var entry in group)
                        AddPageOrderRow(rows, settings, form.Pages[entry.Item1], entry.Item2);
                }
            }

            Populate();
            var reset = PreferenceLink("BtnResetPageList",
                UiText.Settings.RestoreDefaultPagesAndOrder, () =>
                {
                    settings.ResetPageList();
                    Populate();
                });
            reset.Margin = new Thickness(0, 6, 0, 0);
            body.Children.Add(reset);
            var edit = new Expander
            {
                Header = UiText.Common.EditSidebarPages,
                Content = body, Margin = new Thickness(3, 4, 3, 0)
            };
            AutomationProperties.SetAutomationId(edit, "EditPages");
            return edit;
        }

        private void AddPageOrderRow(StackPanel rows, PageSettings settings, BasePage page, bool shown)
        {
            const double height = 40;
            string caption = page is PageAvatar
                ? UiText.Settings.CharactersAndLoadouts
                : PageCaption(page);
            var grid = new DockPanel();
            var row = new Border
            {
                Child = grid, Height = height, Tag = page.Name,
                CornerRadius = new CornerRadius(7), RenderTransform = new TranslateTransform()
            };
            rows.Children.Add(row);
            var check = new CheckBox
            {
                IsChecked = shown, IsEnabled = page is not PageSettings,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 5, 0)
            };
            AutomationProperties.SetName(check, caption);
            AutomationProperties.SetAutomationId(check, "Show" + page.Name);
            int Index(string key) => form.PageTabOrders.FindIndex(item => item.Item1 == key);
            check.Click += (_, _) => settings.SetPageVisible(Index(page.Name), check.IsChecked == true);
            grid.Children.Add(check);

            var face = new DockPanel { Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var grip = Symbol("\uE700", 14);
            grip.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            DockPanel.SetDock(grip, Dock.Right);
            face.Children.Add(grip);
            var label = new TextBlock { Text = caption, TextTrimming = TextTrimming.CharacterEllipsis };
            void ReflectVisibility() => label.SetResourceReference(TextBlock.ForegroundProperty, check.IsChecked == true ? "Ink" : "Subtle");
            check.Click += (_, _) => ReflectVisibility();
            ReflectVisibility();
            face.Children.Add(label);
            var handle = new Thumb
            {
                Opacity = 0, Focusable = true, IsTabStop = true, Cursor = Cursors.SizeNS,
                ToolTip = caption + "\n" + UiText.Settings.DragToReorder + "  ·  Ctrl + ↑ / ↓"
            };
            AutomationProperties.SetAutomationId(handle, "Move" + page.Name);
            AutomationProperties.SetName(handle, caption);
            grid.Children.Add(new Grid { Children = { face, handle } });

            void Move(int target)
            {
                int index = rows.Children.IndexOf(row);
                if (target < 0 || target >= rows.Children.Count || target == index) return;
                var other = (Border)rows.Children[target];
                settings.MovePageOrder(Index(page.Name), Index((string)other.Tag));
                rows.Children.RemoveAt(index);
                rows.Children.Insert(target, row);
                handle.Focus();
                row.BringIntoView();
            }

            void Highlight()
            {
                if (handle.IsDragging || handle.IsKeyboardFocused || handle.IsMouseOver)
                    row.SetResourceReference(Border.BackgroundProperty, "Selection");
                else row.ClearValue(Border.BackgroundProperty);
            }
            handle.MouseEnter += (_, _) => Highlight();
            handle.MouseLeave += (_, _) => Highlight();
            handle.IsKeyboardFocusedChanged += (_, _) => Highlight();
            handle.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && handle.IsDragging) handle.CancelDrag();
                else if (!handle.IsDragging && Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Up or Key.Down)
                    Move(rows.Children.IndexOf(row) + (e.Key == Key.Up ? -1 : 1));
                else return;
                e.Handled = true;
            };

            int start = 0, target = 0;
            handle.DragStarted += (_, _) =>
            {
                handle.Focus();
                start = target = rows.Children.IndexOf(row);
                Panel.SetZIndex(row, 1);
                Highlight();
            };
            handle.DragDelta += (_, e) =>
            {
                // Thumb reports the pointer relative to its translated origin.
                var offset = (TranslateTransform)row.RenderTransform;
                offset.Y = Math.Max(-start * height, Math.Min((rows.Children.Count - 1 - start) * height,
                    offset.Y + e.VerticalChange));
                target = start + (int)Math.Round(offset.Y / height);
                for (int i = 0; i < rows.Children.Count; i++)
                {
                    if (i == start) continue;
                    var sibling = (TranslateTransform)rows.Children[i].RenderTransform;
                    sibling.Y = i > start && i <= target ? -height : i < start && i >= target ? height : 0;
                }
            };
            handle.DragCompleted += (_, e) =>
            {
                Panel.SetZIndex(row, 0);
                foreach (UIElement child in rows.Children) ((TranslateTransform)child.RenderTransform).Y = 0;
                if (!e.Canceled) Move(target);
                Highlight();
            };
        }
    }
}
