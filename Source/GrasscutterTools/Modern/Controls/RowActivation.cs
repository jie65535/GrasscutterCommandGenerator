// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal static class RowActivation
    {
        // ListBox handles selection, drag scrolling and capture. A single-click
        // picker additionally needs a press and release on the same item.
        internal static void Bind(ListBox list, Action activate)
        {
            ListBoxItem pressed = null;
            object content = null;
            void Cancel(object sender, RoutedEventArgs e)
            {
                if (pressed == null) return;
                pressed.MouseLeave -= Cancel;
                pressed.Unloaded -= Cancel;
                pressed = null;
                content = null;
            }
            list.LostMouseCapture += (_, e) =>
            {
                if (e.OriginalSource == list) Cancel(list, e);
            };
            list.PreviewMouseDown += (_, e) =>
            {
                Cancel(list, e);
                if (e.ChangedButton != MouseButton.Left || Hit(list, e) is not ListBoxItem row) return;
                pressed = row;
                content = row.Content;
                row.MouseLeave += Cancel;
                row.Unloaded += Cancel;
            };
            list.PreviewMouseUp += (_, e) =>
            {
                var row = pressed;
                var item = content;
                Cancel(list, e);
                if (row == null || e.ChangedButton != MouseButton.Left || Hit(list, e) != row) return;
                // Allow native MouseUp to finish before a picker closes its popup,
                // replaces ItemsSource, opens a dialog or changes the current page.
                list.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (row.IsVisible && row.IsEnabled && row.IsSelected && row.Content == item &&
                        ItemsControl.ItemsControlFromItemContainer(row) == list) activate();
                }));
            };
        }

        private static ListBoxItem Hit(ListBox list, MouseButtonEventArgs e)
        {
            for (var node = e.OriginalSource as DependencyObject; node != null && node != list;
                 node = node is Visual ? VisualTreeHelper.GetParent(node) : (node as FrameworkContentElement)?.Parent)
            {
                if (node is ListBoxItem row)
                    return ItemsControl.ItemsControlFromItemContainer(row) == list ? row : null;
                // In particular the delete button in a preset row owns its click.
                if (node is ButtonBase or Hyperlink or TextBoxBase or Selector or RangeBase) return null;
            }
            return null;
        }

        internal static void BindHeader(FrameworkElement header, Action<MouseButton> activate)
        {
            MouseButton? pressed = null;
            header.MouseDown += (_, e) =>
            {
                pressed = null;
                if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
                pressed = e.ChangedButton;
                e.Handled = true;
            };
            header.MouseLeave += (_, _) => pressed = null;
            header.Unloaded += (_, _) => pressed = null;
            header.MouseUp += (_, e) =>
            {
                var button = pressed;
                pressed = null;
                if (button != e.ChangedButton) return;
                e.Handled = true;
                activate(e.ChangedButton);
            };
        }
    }
}
