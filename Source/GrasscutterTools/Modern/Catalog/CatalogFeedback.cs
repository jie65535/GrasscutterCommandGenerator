// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

using GrasscutterTools.Pages;
using GrasscutterTools.Utils;


namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private readonly StackPanel emptyResults = new()
        {
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(10), Visibility = Visibility.Collapsed
        };
        private readonly Button retrySearch = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,12,0,0) };
        private bool CanBroaden => scope != 0 || subgroup != null || HasAvatarFilters ||
            category == nameof(PageGiveWeapon) && weaponQuality != 0;

        private void SetupEmptyResults(Grid host)
        {
            catalogEmpty.SetResourceReference(ForegroundProperty, "Subtle");
            emptyResults.Children.Add(catalogEmpty);
            retrySearch.SetResourceReference(BackgroundProperty, "Selection");
            retrySearch.SetResourceReference(ForegroundProperty, "Accent");
            retrySearch.Click += (_, _) =>
            {
                if (ReviewingMarks) return;
                if (CanBroaden)
                {
                    scope = 0;
                    subgroup = null;
                    if (HasAvatarFilters) avatarFilters.Restore(default);
                    if (category == nameof(PageGiveWeapon) && weaponQuality != 0)
                    {
                        weaponQuality = 0;
                        catalogTools.Children.Clear();
                        AddWeaponFilters();
                    }
                    FilterResults();
                }
                else Filter.Clear();
                Filter.Focus();
                Filter.SelectAll();
            };
            emptyResults.Children.Add(retrySearch);
            host.Children.Add(emptyResults);
        }

        private void UpdateEmptyResults()
        {
            bool entering = emptyResults.Visibility != Visibility.Visible;
            bool empty = Results.Items.Count == 0;
            emptyResults.Visibility = VisibleIf(empty);
            if (!empty) return;

            bool hasQuery = !string.IsNullOrWhiteSpace(Filter.Text);
            catalogEmpty.Text = !hasQuery && subgroup == null && !HasAvatarFilters ? scope switch
            {
                1 => UiText.Catalog.SelectOnAnEntryToSaveIt,
                2 => UiText.Catalog.YourRecentlyUsedEntriesWillAppearHere,
                _ => T("NoResults")
            } : T("NoResults");

            string action = !CanBroaden
                ? UiText.Catalog.ClearSearch
                : hasQuery
                    ? UiText.Catalog.KeepSearchAndClearFilters
                    : UiText.Catalog.ShowAll;
            retrySearch.Content = new TextBlock { Text = action, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            AutomationProperties.SetName(retrySearch, action);
            retrySearch.Visibility = VisibleIf((CanBroaden || hasQuery) && !ReviewingMarks);
            if (entering) Motion.Enter(emptyResults, 4);
        }

        private void ShowSearchHelp()
        {
            // Use the detail area for a way forward. No disabled "Generate" button
            // or suggestion to execute a previous action while nothing is selected.
            Generate.Visibility = Visibility.Collapsed;
            SelectionName.Text = UiText.Catalog.SearchTips;
            catalogObjective.Visibility = Visibility.Visible;
            if (Results.Items.Count > 0)
            {
                SelectionName.Text = UiText.Catalog.NoExactID;
                catalogObjective.Text = UiText.Catalog.SelectPartialID;
                return;
            }
            catalogObjective.Text = category switch
            {
                nameof(PageQuest) => UiText.Catalog.SearchByQuestNameObjectiveOrID,
                nameof(PageScene) => UiText.Catalog.ScenesDomainsAndCutscenesHaveSeparateLists,
                _ when !string.IsNullOrWhiteSpace(Filter.Text) && IdQuery.Normalize(Filter.Text.Trim()).All(char.IsDigit) =>
                    UiText.Catalog.ThisIDHasNoMatchHereInventory,
                null => UiText.Catalog.TryAShorterNameOrAnID,
                _ => UiText.Catalog.TryPartOfTheNameOrThe
            };

            if (category == null || string.IsNullOrWhiteSpace(Filter.Text)) return;
            var lookup = new Button
            {
                Content = UiText.Catalog.SearchAllCategories,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,8,0,0)
            };
            lookup.SetResourceReference(BackgroundProperty, "Paper");
            lookup.Click += (_, _) =>
            {
                string query = Filter.Text;
                Search();
                Filter.Text = query;
                Filter.SelectAll();
            };
            Parameters.Children.Add(lookup);
        }

        private static TextBlock RangeWarning(TextBox input, int min, int max)
        {
            var text = new TextBlock
            {
                Text = $"{T("Limits")}  ({min} – {max})", TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed
            };
            text.SetResourceReference(ForegroundProperty, "WarningText");
            void Check()
            {
                bool invalid = input.IsEnabled &&
                    (!int.TryParse(input.Text, out int value) || value < min || value > max);
                if (invalid == (text.Visibility == Visibility.Visible)) return;
                text.Visibility = VisibleIf(invalid);
                input.SetResourceReference(ForegroundProperty, invalid ? "WarningText" : "Ink");
                AutomationProperties.SetHelpText(input, invalid ? text.Text : $"{min} – {max}");
                if (invalid && input.IsLoaded) Motion.Enter(text, -3);
            }
            AutomationProperties.SetHelpText(input, $"{min} – {max}");
            input.TextChanged += (_, _) => Check();
            input.IsEnabledChanged += (_, _) => Check();
            Check();
            return text;
        }
    }
}
