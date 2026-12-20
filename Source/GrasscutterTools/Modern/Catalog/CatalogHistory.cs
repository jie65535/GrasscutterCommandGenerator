// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using P = GrasscutterTools.UiText.Play;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private readonly Dictionary<string, List<string>> searches = new();
        private Action refreshSearchHistory;
        private string SearchScope => category ?? "";

        private void RememberSearch(Entry entry)
        {
            string query = Filter.Text.Trim();
            if (entry is null or Feature || query.Length is 0 or > 48 || query.Any(char.IsControl) ||
                query.IndexOfAny(new[] { '/', '\\', '@', ':', '|', '=' }) >= 0) return;
            if (!searches.TryGetValue(SearchScope, out var recent)) searches[SearchScope] = recent = new List<string>();
            recent.RemoveAll(text => string.Equals(text, query, StringComparison.CurrentCultureIgnoreCase));
            recent.Insert(0, query);
            if (recent.Count > 5) recent.RemoveAt(5);
        }

        private ContextMenu CatalogMenu(object item)
        {
            if (item is not Entry entry || entry is Feature) return null;
            var menu = new ContextMenu();
            void Copy(string label, string text) => menu.Items.Add(MenuAction(label, () => CopyValue(text)));
            string id = entry.Id;
            if (entry.Page is PageAvatar && int.TryParse(id, out int local) && TeamActions.FullId(local) > 0)
            {
                id = TeamActions.FullId(local).ToString();
                Copy(P.CopyAvatar + " · " + id, id);
                string grant = QuickCommands.AvatarId(local).ToString();
                if (grant != id) Copy(P.CopyGrant + " · " + grant, grant);
            }
            else Copy(UiText.Catalog.CopyID, id);
            Copy(P.CopyName, entry.Name);
            Copy(P.CopyItem, id + " " + entry.Name);
            return menu;
        }

        private void WireCatalogHistory(DockPanel body)
        {
            RowMenu(Results, CatalogMenu);
            RowMenu(cards, CatalogMenu, true);
            Results.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is FrameworkElement { DataContext: Entry entry } && Results.SelectedItem == entry)
                    RememberSearch(entry);
            };
            var shelf = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 5) };
            AutomationProperties.SetName(shelf, P.Queries);
            DockPanel.SetDock(shelf, Dock.Top);
            body.Children.Insert(1, shelf);
            void Refresh()
            {
                shelf.Children.Clear();
                shelf.Visibility = Visibility.Collapsed;
                if (!Filter.IsKeyboardFocusWithin || Filter.Text.Length != 0 ||
                    !searches.TryGetValue(SearchScope, out var recent) || recent.Count == 0) return;
                shelf.Visibility = Visibility.Visible;
                foreach (string term in recent)
                {
                    var button = ToolButton(shelf, term);
                    button.Focusable = false;
                    button.MaxWidth = 130;
                    button.ToolTip = term;
                    button.Click += (_, _) => { Filter.Text = term; Filter.CaretIndex = term.Length; };
                    button.ContextMenu = new ContextMenu();
                    button.ContextMenu.Items.Add(MenuAction(UiText.Common.Delete, () =>
                    {
                        recent.Remove(term);
                        Filter.Focus();
                        Refresh();
                    }));
                }
            }
            refreshSearchHistory = Refresh;
            Filter.GotKeyboardFocus += (_, _) => Refresh();
            Filter.LostKeyboardFocus += (_, _) => shelf.Visibility = Visibility.Collapsed;
            Filter.TextChanged += (_, _) => Refresh();
            Filter.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && shelf.IsVisible)
                {
                    shelf.Visibility = Visibility.Collapsed;
                    e.Handled = true;
                }
            };
        }
    }
}
