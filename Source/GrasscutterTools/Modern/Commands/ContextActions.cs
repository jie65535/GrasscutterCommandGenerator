// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal static MenuItem MenuAction(string label, Action action)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => action();
            return item;
        }

        internal static bool CopyTextValue(string value)
        {
            try { Clipboard.SetText(value); return true; }
            catch (ExternalException) { return false; }
        }

        private void CopyValue(string value) =>
            Notify(CopyTextValue(value) ? UiText.Play.Copied : UiText.Catalog.ClipboardBusy);

        internal static void RowMenu(ListBox list, Func<object, ContextMenu> build, bool useSource = false)
        {
            list.ContextMenu = new ContextMenu();
            list.ContextMenuOpening += (_, e) =>
            {
                var row = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
                object value = useSource ? (e.OriginalSource as FrameworkElement)?.DataContext : row?.DataContext;
                if (value == null && e.CursorLeft < 0) value = list.SelectedItem;
                var menu = value == null ? null : build(value);
                if (menu == null) { e.Handled = true; return; }
                list.ContextMenu = menu;
            };
        }
    }
}
