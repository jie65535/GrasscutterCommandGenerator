// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace GrasscutterTools.Modern
{
    internal static class ServerFileMenu
    {
        internal static void Open(Button anchor, string[] paths, string current, Action<string> select, Action browse,
            Func<string, string> label = null)
        {
            var files = paths.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (files.Length == 0 || files.Length == 1 && string.Equals(files[0], current, StringComparison.OrdinalIgnoreCase))
            {
                browse();
                return;
            }
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            foreach (string file in files)
            {
                var item = new MenuItem
                {
                    Header = label?.Invoke(Path.GetFileName(file)) ?? Path.GetFileName(file), ToolTip = file,
                    IsChecked = string.Equals(file, current, StringComparison.OrdinalIgnoreCase)
                };
                item.Click += (_, _) => select(file);
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var other = new MenuItem { Header = UiText.Editors.Browse };
            other.Click += (_, _) => browse();
            menu.Items.Add(other);
            menu.IsOpen = true;
        }
    }
}
