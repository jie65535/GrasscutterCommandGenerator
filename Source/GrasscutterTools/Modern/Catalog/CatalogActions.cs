// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private readonly StackPanel catalogTools = new();
        private readonly List<Entry> markedAchievements = new();
        private readonly HashSet<string> allowedQuests = new();
        private readonly ComponentResourceManager weapons = new(typeof(PageGiveWeapon));
        private TextBlock markedCount;
        private Button clearMarks;
        private CheckBox onlyMarked;
        private bool ReviewingMarks => category == nameof(PageAchievement) && onlyMarked?.IsChecked == true;
        private bool awaitingAchievement;
        private bool allWeapons;
        private (string Id, int Action) questChoice;
        private int achievementAction;
        private int weaponQuality;
        private long lastCatalogChange;

        private void AddWeaponFilters()
        {
            var row = new UniformGrid { Rows = 1, Margin = new Thickness(0,0,0,6) };
            void Update()
            {
                foreach (Button button in row.Children)
                {
                    bool active = (int)button.Tag == weaponQuality;
                    button.SetResourceReference(BackgroundProperty, active ? "Selection" : "Paper");
                    button.SetResourceReference(ForegroundProperty, active ? "Accent" : "Ink");
                    button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }
            foreach (int rank in new[] { 0, 5, 4, 3 })
            {
                var button = new Button
                {
                    Content = rank switch
                    {
                        0 => UiText.Catalog.AllRanks,
                        3 => "≤ 3★",
                        _ => rank + "★"
                    },
                    Tag = rank, Padding = new Thickness(2,4,2,4), FontSize = 12,
                    Margin = new Thickness(3,0,3,0)
                };
                button.Click += (_, _) =>
                {
                    weaponQuality = weaponQuality == rank ? 0 : rank;
                    Update();
                    FilterResults(selectedEntry);
                };
                row.Children.Add(button);
            }
            Update();
            catalogTools.Children.Add(row);
        }

        // Only link neighbouring entries under the same title in the visible list.
        // The order is a browse aid, not an assertion about quest prerequisites.
        private void AddRelatedQuests(Entry entry)
        {
            if (entry.Objective.Length == 0) return;
            int current = Results.SelectedIndex;
            bool Matches(int pos) => pos >= 0 && pos < Results.Items.Count && Results.Items[pos] is Entry other &&
                other.Objective.Length != 0 && entry.LineTitle == other.LineTitle;
            if (!Matches(current - 1) && !Matches(current + 1)) return;
            var title = new TextBlock
            {
                Text = UiText.Catalog.SameQuestTitle,
                FontSize = 12, Margin = new Thickness(0,14,0,6)
            };
            title.SetResourceReference(ForegroundProperty, "Subtle");
            Parameters.Children.Add(title);
            foreach (int pos in new[] { current - 1, current + 1 })
            {
                if (!Matches(pos)) continue;
                var other = (Entry)Results.Items[pos];
                var state = int.TryParse(other.Id, out int questId) ? PlayerQueries.QuestLabel(QuestReply(questId), questId) : null;
                var code = new TextBlock { Text = state == null ? other.Id : state + " · " + other.Id, Margin = new Thickness(8,0,0,0), FontSize = 12 };
                code.SetResourceReference(ForegroundProperty, "Subtle");
                DockPanel.SetDock(code, Dock.Right);
                var jump = new Button
                {
                    Content = new DockPanel { Children =
                    {
                        code, new TextBlock { Text = (pos < current ? "↑  " : "↓  ") + other.Primary, TextTrimming = TextTrimming.CharacterEllipsis }
                    } },
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8,6,8,6),
                    ToolTip = other.Hint, FontSize = 13, Margin = new Thickness(0,0,0,4)
                };
                jump.SetResourceReference(BackgroundProperty, "Paper");
                jump.Click += (_, _) => { Results.SelectedItem = other; ScrollToEntry(); };
                Parameters.Children.Add(jump);
            }
        }

        private void AddQuestFilters()
        {
            var bar = new WrapPanel { Margin = new Thickness(3,0,0,6) };
            void Include(string key, string marker)
            {
                var check = new CheckBox
                {
                    Content = quests.GetString("ChkQuestFilter" + key + ".Text"),
                    IsChecked = allowedQuests.Contains(marker),
                    ToolTip = marker,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    FontSize = 13, Margin = new Thickness(3,3,13,6)
                };
                check.SetResourceReference(ForegroundProperty, "Ink");
                check.Click += (_, _) =>
                {
                    if (check.IsChecked == true) allowedQuests.Add(marker);
                    else allowedQuests.Remove(marker);
                    FilterResults(selectedEntry);
                };
                bar.Children.Add(check);
            }
            Include("HIDDEN", "$HIDDEN");
            Include("UNRELEASED", "$UNRELEASED");
            Include("TEST", "(test)");
            catalogTools.Children.Add(bar);
        }

        private bool ShowQuestEntry(Entry entry)
        {
            if (entry.Page is not PageQuest) return true;
            bool Show(string marker) => !entry.Name.Contains(marker) || (category != null && allowedQuests.Contains(marker));
            return Show("$HIDDEN") && Show("$UNRELEASED") && Show("(test)");
        }

        private void AddAllWeapons()
        {
            allWeapons = false;
            var all = new CheckBox
            {
                Content = weapons.GetString("BtnGiveAllWeapons.Text"),
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1,9,0,4)
            };
            all.SetResourceReference(ForegroundProperty, "Ink");
            all.Click += (_, _) =>
            {
                allWeapons = all.IsChecked == true;
                RefreshAction(selectedEntry);
                RefreshCatalogQuickHint();
            };
            Parameters.Children.Add(all);
        }

        private void AddAchievementToolbar()
        {
            var bar = new WrapPanel { Margin = new Thickness(4,0,0,7) };
            markedCount = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            markedCount.Margin = new Thickness(0,3,12,3);
            bar.Children.Add(markedCount);
            clearMarks = new Button();
            clearMarks.Content = UiText.Catalog.ClearSelection;
            clearMarks.Padding = new Thickness(7,4,7,4);
            clearMarks.Click += (_, _) => ClearMarks();
            onlyMarked = new CheckBox
            {
                Content = UiText.Catalog.CheckedOnly,
                VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            onlyMarked.SetResourceReference(ForegroundProperty, "Ink");
            onlyMarked.Click += (_, _) => FilterResults(selectedEntry);
            bar.Children.Add(onlyMarked);
            bar.Children.Add(clearMarks);
            catalogTools.Children.Add(bar);
        }

        private void UpdateMarks()
        {
            int count = markedAchievements.Count;
            clearMarks.Visibility = VisibleIf(count > 0);
            onlyMarked.Visibility = VisibleIf(count > 0);
            if (count == 0) onlyMarked.IsChecked = false;
            markedCount.Text = count == 0
                ? UiText.Catalog.CheckToSelectShiftSelectsARange
                : UiText.Catalog.Checked + "   " + count;
            if (count > 0 && !ReviewingMarks)
            {
                var hidden = new HashSet<Entry>(markedAchievements);
                hidden.ExceptWith(Results.Items.Cast<Entry>());
                if (hidden.Count > 0)
                    markedCount.Text += "  ·  " + UiText.Catalog.Hidden + " " + hidden.Count;
            }
            markedCount.ToolTip = count == 0 ? null : string.Join("\n", markedAchievements.Take(20).Select(a => a.Name));
            markedCount.TextWrapping = TextWrapping.Wrap;
            markedCount.FontSize = 13;
            markedCount.SetResourceReference(ForegroundProperty, count == 0 ? "Subtle" : "Accent");
        }

        private void MarkAchievement(Entry entry, bool mark) =>
            MarkAchievement(entry, mark, System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift);

        private void MarkAchievement(Entry entry, bool mark, bool extend)
        {
            if (current is not PageAchievement || entry.Page != current || markedAchievements.Contains(entry) == mark) return;
            if (!ReviewingMarks && extend && mark && markedAchievements.Count > 0)
            {
                int from = Results.Items.IndexOf(markedAchievements.Last());
                int to = Results.Items.IndexOf(entry);
                if (from >= 0 && to >= 0 && from != to)
                {
                    var existing = new HashSet<Entry>(markedAchievements);
                    int step = Math.Sign(to - from);
                    for (int i = from + step; i != to; i += step)
                    {
                        if (Results.Items[i] is not Entry other || !existing.Add(other)) continue;
                        markedAchievements.Add(other);
                        other.MarkChanged();
                    }
                }
            }
            if (!mark && markedAchievements.Count == 1)
            {
                ClearMarks();
                return;
            }
            awaitingAchievement = false;
            if (mark) markedAchievements.Add(entry);
            else markedAchievements.Remove(entry);
            bool review = ReviewingMarks;
            entry.MarkChanged();
            UpdateMarks();
            if (review) FilterResults(selectedEntry);
            else if (mark && Results.SelectedItem != entry) Results.SelectedItem = entry;
            else ShowSelection();
        }

        private void ResetAchievementBatch()
        {
            achievementAction = 0;
            if (markedAchievements.Count == 0) return;
            var old = markedAchievements.ToArray();
            markedAchievements.Clear();
            foreach (var item in old) item.MarkChanged();
        }

        private void ClearMarks()
        {
            if (current is not PageAchievement || markedAchievements.Count == 0) return;
            bool review = ReviewingMarks;
            awaitingAchievement = true;
            ResetAchievementBatch();
            UpdateMarks();
            if (review) FilterResults();
            else if (Results.SelectedIndex >= 0) Results.SelectedIndex = -1;
            else ShowSelection();
        }

        private void AddAchievementTools(PageAchievement page)
        {
            if (markedAchievements.Count > 0)
            {
                Generate.IsEnabled = true;
                if (markedAchievements.Count == 1 && markedAchievements[0] == selectedEntry) return;
                var names = new TextBlock
                {
                    Text = markedCount.Text + "\n" + string.Join("  ·  ", markedAchievements.Take(4).Select(a => a.LineTitle))
                        + (markedAchievements.Count > 4 ? " …" : ""),
                    TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(8)
                };
                var summary = new Border { CornerRadius = new CornerRadius(8), Child = names, Margin = new Thickness(0,10,0,6) };
                summary.SetResourceReference(BackgroundProperty, "Selection");
                Parameters.Children.Insert(0, summary);
                // Never offer the all-achievements operation beside a checked subset.
                return;
            }
            var tools = new Expander
            {
                Header = UiText.Catalog.AllAchievements,
                Margin = new Thickness(0, 10, 0, 0)
            };
            // While inspecting global actions Enter/Ctrl+Enter must not prepare
            // the previous individual achievement or silently enqueue it.
            tools.Expanded += (_, _) =>
            {
                if (Parameters.Children.Contains(tools)) Generate.IsEnabled = false;
            };
            tools.Collapsed += (_, _) =>
            {
                if (Parameters.Children.Contains(tools)) Generate.IsEnabled = selectedEntry != null && !awaitingAchievement;
            };
            var notice = new TextBlock
            {
                Text = UiText.Catalog.AppliesToEveryAchievementForThisPlayer,
                TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 6, 0, 0)
            };
            notice.SetResourceReference(ForegroundProperty, "Subtle");
            var row = new UniformGrid { Rows = 1, Margin = new Thickness(-3,6,-3,0) };
            void WholeList(bool grant)
            {
                var button = new Button
                {
                    Content = new TextBlock
                    {
                        Text = achievements.GetString(grant ? "LnkGrantAll.Text" : "LnkRevokeAll.Text"),
                        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
                    },
                    FontSize = 13, Margin = new Thickness(3), Padding = new Thickness(4,8,4,8)
                };
                button.SetResourceReference(BackgroundProperty, "Paper");
                button.Click += (_, _) =>
                {
                    if (current != page || !tools.IsExpanded || !Parameters.Children.Contains(tools) ||
                        markedAchievements.Count != 0) return;
                    page.GenerateAll(grant);
                };
                row.Children.Add(button);
            }
            WholeList(true);
            WholeList(false);
            tools.Content = new StackPanel { Children = { notice, row } };
            Parameters.Children.Add(tools);
        }
    }
}
