// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private readonly Dictionary<string, CatalogVisit> catalogVisits = new();
        private readonly AvatarFilters avatarFilters = new() { Margin = new Thickness(0, 0, 0, 6) };
        private bool HasAvatarFilters => category == nameof(PageAvatar) && avatarFilters.Active;
        private CatalogVisit pendingVisit;

        private sealed class CatalogVisit
        {
            internal string Query, Group;
            internal int Scope;
            internal Entry Selection, FirstVisible;
            internal double DetailOffset;
            internal bool LevelExpanded;
            internal AvatarFilters.State AvatarFilters;

            // Direct links from search, travel and the guide start a new visit.
            public static implicit operator CatalogVisit((string Query, int Scope, string Group, Entry Selection) link) =>
                new() { Query = link.Query, Scope = link.Scope, Group = link.Group, Selection = link.Selection };
        }

        private ScrollViewer CatalogDetails => (ScrollViewer)((StackPanel)Parameters.Parent).Parent;

        private CatalogVisit CaptureCatalog()
        {
            var visit = new CatalogVisit
            {
                Query = Filter.Text, Scope = scope, Group = subgroup, Selection = selectedEntry,
                AvatarFilters = HasAvatarFilters ? avatarFilters.Selection : default,
                DetailOffset = pendingVisit?.DetailOffset ?? CatalogDetails.VerticalOffset,
                LevelExpanded = fields.TryGetValue("Level", out var level) && level.Input.Tag is Expander { IsExpanded: true }
            };
            // Both virtualizing panels scroll in rows. Saving the first item in
            // the row keeps it visible when a resized grid has a different width.
            if (pendingVisit != null) visit.FirstVisible = pendingVisit.FirstVisible;
            else if (Viewport(useCards ? cards : Results) is { } view)
            {
                int first = (int)view.VerticalOffset * (useCards ? cardColumns : 1);
                if (first >= 0 && first < Results.Items.Count) visit.FirstVisible = Results.Items[first] as Entry;
            }
            return visit;
        }

        private void RememberCatalog()
        {
            if (CatalogView.Visibility == Visibility.Visible && category != null)
            {
                catalogVisits[category] = CaptureCatalog();
                if (category == nameof(PageAchievement)) ResetAchievementBatch();
            }
            pendingVisit = null;
        }

        private void RestoreCatalogPosition(CatalogVisit visit, List<Entry> source, int index)
        {
            if (visit.LevelExpanded && fields.TryGetValue("Level", out var level) && level.Input.Tag is Expander expander)
                expander.IsExpanded = true;
            if (index < 0 && visit.DetailOffset <= 0) return;
            pendingVisit = visit;
            // Let WPF measure the virtualized rows and compute the new grid width.
            Dispatcher.InvokeAsync(() =>
            {
                if (pendingVisit != visit || Results.ItemsSource != source) return;
                pendingVisit = null;
                if (CatalogView.Visibility != Visibility.Visible || selectedEntry != visit.Selection) return;
                if (index >= 0)
                    Viewport(useCards ? cards : Results)?.ScrollToVerticalOffset(index / (useCards ? cardColumns : 1));
                if (visit.DetailOffset > 0) CatalogDetails.ScrollToVerticalOffset(visit.DetailOffset);
            }, DispatcherPriority.Loaded);
        }
    }
}
