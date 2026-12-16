// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunCatalogFeedbackChecks()
        {
            await CheckCatalogReturns();
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException(name);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            var items = (PageGiveItem)form.Pages[nameof(PageGiveItem)];
            form.SelectPage(items);
            var oldMode = useCards;
            var oldSelection = selectedEntry;
            Filter.Clear();
            scope = 0;
            subgroup = null;
            foreach (var grid in new[] { false, true })
            {
                useCards = grid;
                FilterResults();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var view = grid ? cards : Results;
                int last = view.Items.Count - 1;
                Check(last > 50, "Long catalog expected");
                view.ScrollIntoView(view.Items[last]);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(view.ItemContainerGenerator.ContainerFromIndex(last) != null, "Deep row realized");
                FilterResults();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var top = view.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
                Check(Results.SelectedIndex == 0 && top != null && top.IsVisible &&
                    top.TranslatePoint(new Point(), view).Y >= -1, "First result visible after reset · grid " + grid);
                var saved = (Entry)Results.Items[Results.Items.Count - 4];
                FilterResults(saved);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                int row = grid ? Results.SelectedIndex / cardColumns : Results.SelectedIndex;
                Check(selectedEntry == saved && view.ItemContainerGenerator.ContainerFromIndex(row) != null, "Restore deep result");
            }
            useCards = oldMode;
            FilterResults(oldSelection);
            Filter.Text = "202";
            form.SelectPage(form.Home);
            form.SelectPage(items);
            Check(selectedEntry?.Key == "Item/202", "Ordinary navigation remembers the previous keyword");

            items.DropMode = true;
            Click(scopes[1]);
            form.SelectPage(form.Home);
            string previous = form.CommandText;
            int count = form.CommandQueue.Count;
            Click(Guide);
            var popup = (Popup)Guide.Tag;
            var guide = (StackPanel)((ScrollViewer)((Border)popup.Child).Child).Content;
            Click(guide.Children.OfType<Button>().Single(b => b.Content is StackPanel row &&
                row.Children.OfType<TextBlock>().Any(t => t.Text.Contains("1600"))));
            Check(!popup.IsOpen && scope == 0 && selectedEntry?.Key == "Item/201" &&
                !items.DropMode && fields["Amount"].Input.Text == "1600", "Guide opens the ten-wish example");
            Check(form.CommandText == previous && form.CommandQueue.Count == count,
                "The example leaves the command bar and queue intact");

            var amount = fields["Amount"].Input;
            amount.Text = "1000001";
            Check(AutomationProperties.GetHelpText(amount).Contains(T("Limits")) &&
                form.CollectGenerated(MakeCommand).Length == 0 && amount.IsKeyboardFocused,
                "Invalid amount stays visible and prevents execution");
            amount.Text = "1600";
            Check(!AutomationProperties.GetHelpText(amount).Contains(T("Limits")), "Corrected amount clears its warning");
            var level = fields["Level"].Input;
            var section = (Expander)level.Tag;
            section.IsExpanded = true;
            level.Text = "0";
            section.IsExpanded = false;
            Check(form.CollectGenerated(MakeCommand).Length == 0 && section.IsExpanded &&
                level.IsKeyboardFocused, "Submitting reopens the invalid field");
            level.Text = "1";

            string query = Filter.Text;
            subgroup = "__unavailable__";
            FilterResults();
            Check(retrySearch.IsVisible && !Generate.IsVisible, "Empty results hide stale actions");
            Click(retrySearch);
            Check(Filter.Text == query && selectedEntry?.Key == "Item/201" && subgroup == null && scope == 0,
                "Broaden keeps the search");
            form.SelectPage(form.Pages[nameof(PageGiveWeapon)]);
            weaponQuality = 3;
            Filter.Text = "11509";
            Check(emptyResults.IsVisible && !Generate.IsVisible, "Incompatible rank is recoverable");
            Click(retrySearch);
            Check(weaponQuality == 0 && selectedEntry?.Key == "Weapon/11509" && Filter.Text == "11509", "Reset weapon rank");
            weaponQuality = 3;
            Search();
            Filter.Text = "11509";
            OpenSelectedPage(selectedEntry);
            Check(category == nameof(PageGiveWeapon) && selectedEntry?.Key == "Weapon/11509",
                "Explicit global destination wins over the previous rank");

            Filter.Text = "__missing__";
            Click(Parameters.Children.OfType<Button>().Single());
            Check(category == null && Filter.Text == "__missing__" && Filter.IsKeyboardFocused,
                "Global lookup keeps the original text");
            Click(retrySearch);
            Check(Filter.Text == "" && Results.Items.Count > 0, "Clearing an unrestricted search restores results");

            form.SelectPage(form.Pages[nameof(PageAchievement)]);
            Filter.Clear();
            var first = selectedEntry;
            var second = (Entry)Results.Items[1];
            string previousAction = form.CommandText;
            int previousQueue = form.CommandQueue.Count;
            void NoTarget(string step)
            {
                QueueSelection();
                Check(!Generate.IsEnabled && selectedEntry == null && form.CollectGenerated(MakeCommand).Length == 0 &&
                    form.CommandText == previousAction && form.CommandQueue.Count == previousQueue, step);
            }
            first.Marked = true;
            var countVisible = markedCount.Text;
            Filter.Text = "__missing__";
            Check(markedAchievements.Contains(first) && Generate.IsEnabled && Generate.IsVisible &&
                markedCount.Text.StartsWith(countVisible) && markedCount.Text.Length > countVisible.Length,
                "Keep and count checked achievements outside the filter");
            Click(retrySearch);
            Check(markedAchievements.Contains(first) && markedCount.Text == countVisible, "Search recovery keeps the selection");
            first.Marked = false;
            NoTarget("Unchecking the final row leaves no active target");
            Filter.Text = first.Id;
            NoTarget("Filtering cannot restore an unchecked target");
            Filter.Clear();
            Results.SelectedItem = first;
            Check(form.CollectGenerated(MakeCommand).Single().StartsWith("/achievement grant " + first.Id),
                "Choosing an individual achievement resumes single actions");

            var whole = Parameters.Children.OfType<Expander>().Single();
            var buttons = ((StackPanel)whole.Content).Children.OfType<UniformGrid>().Single().Children.OfType<Button>().ToArray();
            Check(!whole.IsExpanded && buttons.Length == 2 && form.CollectGenerated(() => Click(buttons[0])).Length == 0,
                "Whole account actions are opt-in");
            whole.IsExpanded = true;
            QueueSelection();
            Check(!Generate.IsEnabled && form.CommandQueue.Count == previousQueue && form.CollectGenerated(MakeCommand).Length == 0,
                "Global actions cannot queue the previously selected row");
            Check(form.CollectGenerated(() => Click(buttons[0])).Single().StartsWith("/achievement grantall") &&
                form.CollectGenerated(() => Click(buttons[1])).Single().StartsWith("/achievement revokeall"),
                "Explicit whole account actions remain available");
            first.Marked = true;
            second.Marked = true;
            Filter.Text = first.Id;
            var batch = form.CollectGenerated(MakeCommand);
            Check(batch.Length == 2 && batch[0].StartsWith("/achievement grant " + first.Id) &&
                batch[1].StartsWith("/achievement grant " + second.Id) && markedCount.Text.Contains("2") &&
                markedCount.Text.Contains("1") && form.CollectGenerated(() => Click(buttons[0])).Length == 0,
                "Count one hidden selection, keep both explicit targets and reject detached global actions");
            onlyMarked.IsChecked = true;
            onlyMarked.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(ReviewingMarks && Results.Items.Count == 2 && !markedCount.Text.Contains("1"), "Review the whole subset");
            Click(clearMarks);
            NoTarget("Clearing the review does not reselect a search hit");
            Check(Filter.IsEnabled && !ReviewingMarks && Filter.Text == first.Id, "Keep the previous search");
            Filter.Clear();
            first.Marked = true;
            second.Marked = true;
            Parameters.Children.OfType<RadioButton>().ElementAt(1).IsChecked = true;
            form.SelectPage(form.Home);
            Check(form.CollectGenerated(MakeCommand).Length == 0, "No hidden achievement action after leaving");
            form.SelectPage(form.Pages[nameof(PageAchievement)]);
            Check(!first.Marked && !second.Marked && operation == 0 && form.CommandText == previousAction &&
                form.CommandQueue.Count == previousQueue, "Do not restore an old batch or revoke mode on another visit");
            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
            Console.WriteLine("Catalog feedback checks passed");
        }

        private async Task CheckCatalogReturns()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Catalog restore: " + detail);
            }

            var items = form.Pages[nameof(PageGiveItem)];
            var weaponsPage = form.Pages[nameof(PageGiveWeapon)];
            var avatars = form.Pages[nameof(PageAvatar)];
            var visits = catalogVisits.ToArray();
            var inputs = catalogInputs.ToArray();
            var oldQuality = weaponQuality;
            bool configured = catalogPrefs.Views.TryGetValue(items.Name, out bool oldMode);
            string command = form.CommandText;
            int queueSize = form.CommandQueue.Count;
            try
            {
                form.SelectPage(form.Home);
                catalogVisits.Clear();
                catalogInputs.Clear();
                weaponQuality = 0;
                foreach (bool grid in new[] { false, true })
                {
                    catalogPrefs.Views[items.Name] = grid;
                    form.SelectPage(items);
                    Filter.Clear();
                    FilterResults();
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    var view = grid ? cards : Results;
                    var selected = selectedEntry;
                    var viewport = Viewport(view);
                    viewport.ScrollToVerticalOffset(23);
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    double offset = viewport.VerticalOffset;
                    Check(offset > 0 && selected == selectedEntry, "scroll independently of selection");
                    fields["Amount"].Input.Text = "863";
                    ((Expander)fields["Level"].Input.Tag).IsExpanded = true;
                    form.SelectPage(avatars);
                    form.SelectPage(items);
                    form.SelectPage(weaponsPage);
                    form.SelectPage(items);
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    Check(selectedEntry == selected && useCards == grid && Math.Abs(Viewport(view).VerticalOffset - offset) < 1,
                        $"rapid page changes, grid {grid}, offset {offset} -> {Viewport(view).VerticalOffset}");
                    Check(fields["Amount"].Input.Text == "863" && ((Expander)fields["Level"].Input.Tag).IsExpanded,
                        "item input and expanded level");

                    form.SelectPage(avatars);
                    form.SelectPage(items);
                    Filter.Text = "202";
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    Check(selectedEntry?.Key == "Item/202" && Viewport(view).VerticalOffset == 0,
                        "a new query supersedes the pending scroll");
                    form.SelectPage(form.Home);
                }

                form.SelectPage(weaponsPage);
                Filter.Text = "11509";
                fields["Level"].Input.Text = "72";
                fields["Refine"].Input.Text = "3";
                form.SelectPage(avatars);
                Filter.Text = "1002";
                fields["Level"].Input.Text = "81";
                fields["Constellation"].Input.Text = "4";
                var level = fields["Level"].Input;
                RefreshIndexedResults();
                Check(fields["Level"].Input == level && selectedEntry?.Key == "Avatar/1002",
                    "index refresh keeps the active form");
                Filter.Text = "1003";
                Check(selectedEntry?.Key == "Avatar/1003" && fields["Level"].Input.Text != "81",
                    "another avatar does not inherit the previous level");
                Filter.Text = "1002";
                form.SelectPage(weaponsPage);
                Check(Filter.Text == "11509" && fields["Level"].Input.Text == "72" && fields["Refine"].Input.Text == "3",
                    "weapon query and upgrades");
                form.SelectPage(avatars);
                Check(Filter.Text == "1002" && fields["Level"].Input.Text == "81" && fields["Constellation"].Input.Text == "4",
                    "avatar query and constellation");
                Check(form.CommandText == command && form.CommandQueue.Count == queueSize, "navigation never prepares an action");
            }
            finally
            {
                form.SelectPage(form.Home);
                if (configured) catalogPrefs.Views[items.Name] = oldMode;
                else catalogPrefs.Views.Remove(items.Name);
                catalogVisits.Clear();
                foreach (var visit in visits) catalogVisits.Add(visit.Key, visit.Value);
                catalogInputs.Clear();
                foreach (var input in inputs) catalogInputs.Add(input.Key, input.Value);
                weaponQuality = oldQuality;
            }
        }
    }
}
