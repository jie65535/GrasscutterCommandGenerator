// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Game;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class DropStudio
    {
        private sealed class RuleLine
        {
            public string Title { get; set; }
            public string Subtitle { get; set; }
            public string IconKey { get; set; }
            public Visibility IconVisibility => IconKey == null ? Visibility.Collapsed : Visibility.Visible;
            internal string Search;
            internal JObject Row;
            internal JObject[] Levels;
        }

        private RuleLine[] ruleLines;
        private HashSet<int> tableKeys;
        private RuleLine Group => RuleGroups.SelectedItem as RuleLine;
        private JObject Detail => (RuleDetails.SelectedItem as RuleLine)?.Row;
        private DropRules Rules => file.Rules;
        private readonly DispatcherTimer ruleDebounce = new() { Interval = TimeSpan.FromMilliseconds(155) };
        private readonly List<Action<JObject>> writeFields = new();
        private DropPreview preview;

        private void InitializeRules()
        {
            RuleSearch.TextChanged += (_, _) =>
            {
                ruleDebounce.Stop();
                if (!refreshing) ruleDebounce.Start();
            };
            ruleDebounce.Tick += (_, _) =>
            {
                ruleDebounce.Stop();
                if (Rules != null && !draft) FilterRules();
            };
            RuleGroups.SelectionChanged += (_, e) =>
            {
                if (CanChangeRule(RuleGroups, e)) ShowDetails();
            };
            RuleDetails.SelectionChanged += (_, e) =>
            {
                if (CanChangeRule(RuleDetails, e)) RenderFields();
            };
            ApplyRule.Click += (_, _) => ApplyRuleDraft();
            RevertRule.Click += (_, _) => RenderFields();
            NewRule.Click += (_, _) => AddDetail();
            DeleteRule.Click += (_, _) =>
            {
                if (Detail == null || Ask(text.ConfirmRule) != MessageBoxResult.Yes) return;
                Rules.Remove(Detail);
                ShowRules();
            };
        }

        private bool CanChangeRule(ListBox source, SelectionChangedEventArgs args)
        {
            if (refreshing) return false;
            if (!draft || Ask(text.Discard) == MessageBoxResult.Yes) return true;
            refreshing = true;
            source.SelectedItem = args.RemovedItems.Cast<RuleLine>().FirstOrDefault();
            refreshing = false;
            return false;
        }

        private void ClearRules()
        {
            refreshing = true;
            ruleLines = null;
            tableKeys = null;
            preview = null;
            RuleGroups.ItemsSource = RuleDetails.ItemsSource = null;
            RuleFields.Children.Clear();
            writeFields.Clear();
            RuleSearch.Clear();
            refreshing = false;
        }

        private void ShowRules(JObject preferred = null, int? childIndex = null)
        {
            bool nested = Rules.Children != null || Rules.Levels;
            DetailsColumn.Width = nested ? new GridLength(29, GridUnitType.Star) : new GridLength(0);
            DetailsPanel.Visibility = nested ? Visibility.Visible : Visibility.Collapsed;
            FormatTitle.Text = text.FormatName(file.Format);
            DetailsTitle.Text = Rules.Levels ? text.Levels : text.Drops;
            NewRule.Content = text.AddRow;
            ApplyRule.Content = text.EditRule;
            var rows = Rules.Data.Cast<JObject>();
            if (file.Format == DropFormat.Table) tableKeys ??= new HashSet<int>(rows.Select(x => (int)x["id"]));
            ruleLines = Rules.Levels
                ? rows.GroupBy(x => (string)x["index"]).Select(group =>
                {
                    var levels = group.OrderBy(t => (int)t["minLevel"]).ToArray();
                    return new RuleLine
                    {
                        Row = levels[0], Levels = levels, Title = group.Key,
                        Subtitle = $"{text.Levels}  × {levels.Length}   ·   Lv. {levels[0]["minLevel"]} +",
                        Search = group.Key + " " + string.Join(" ", levels.Select(t => t["dropId"]))
                    };
                }).ToArray()
                : rows.Select(SummarizeRule).ToArray();
            FilterRules(preferred ?? (Rules.Levels ? Detail : Group?.Row), childIndex ?? RuleDetails.SelectedIndex);
        }

        private RuleLine SummarizeRule(JObject row)
        {
            string key = (string)row[Rules.Key];
            string title = key;
            string subtitle;
            string search = key;
            if (Rules.Children != null)
            {
                var list = (JArray)row[Rules.Children];
                subtitle = $"{text.Drops}  × {list.Count}";
                if (file.Format == DropFormat.Table)
                {
                    subtitle += (string)row["randomType"] switch { "0" => "   ·   " + text.Weighted, "1" => "   ·   " + text.Independent, _ => "" };
                    search += " " + string.Join(" ", list.Select(x => TargetTitle((int)x["itemId"], out _)));
                }
                else if (file.Format == DropFormat.Dungeon)
                {
                    title = (string)row["comment"] ?? key;
                    subtitle = key + "   ·   " + subtitle;
                    search += " " + title + " " + string.Join(" ", list.SelectMany(x => x["items"].Values<int>()));
                }
                else search += " " + string.Join(" ", list.Select(x => x["ballId"]));
            }
            else if (file.Format == DropFormat.Material)
            {
                subtitle = key;
                title = StudioItems.Name((int)row["id"]);
                if (string.IsNullOrWhiteSpace(title) || title == ItemMap.EmptyName) title = key;
                search += " " + title;
            }
            else
            {
                subtitle = $"Lv. {row["levelLimit"]}   ·   {row["itemId"]}";
                search += " " + subtitle;
            }
            return new RuleLine { Row = row, Title = title, Subtitle = subtitle, Search = search,
                IconKey = file.Format == DropFormat.Material && title != key ? StudioItems.IconKey((int)row["id"]) : null };
        }

        private string TargetTitle(int id, out string icon)
        {
            icon = null;
            if (tableKeys.Contains(id)) return $"{text.Table}  {id}";
            string name = StudioItems.Name(id);
            if (string.IsNullOrWhiteSpace(name) || name == ItemMap.EmptyName) return id.ToString();
            icon = StudioItems.IconKey(id);
            return $"{name}  ·  {id}";
        }

        private void FilterRules(JObject preferred = null, int childIndex = 0)
        {
            refreshing = true;
            var query = RuleSearch.Text.Trim();
            var matches = query.Length == 0 ? ruleLines
                : ruleLines.Where(x => x.Search.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(x => (string)x.Row[Rules.Key] == query).ToArray();
            int previous = preferred == null ? 0 : RuleGroups.SelectedIndex;
            RuleGroups.ItemsSource = matches;
            RuleGroups.SelectedItem = matches.FirstOrDefault(x => x.Row == preferred || x.Levels?.Contains(preferred) == true)
                ?? matches.ElementAtOrDefault(Math.Min(previous, matches.Length - 1)) ?? matches.FirstOrDefault();
            if (Group != null) RuleGroups.ScrollIntoView(Group);
            RulesCount.Text = matches.Length.ToString("N0");
            NoRules.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            refreshing = false;
            ShowDetails(preferred, childIndex);
        }

        private void ShowDetails(JObject preferred = null, int index = 0)
        {
            refreshing = true;
            var lines = new List<RuleLine>();
            if (Group?.Levels != null)
            {
                for (int i = 0; i < Group.Levels.Length; i++)
                {
                    var row = Group.Levels[i];
                    string end = i == Group.Levels.Length - 1 ? " +" : " – " + ((long)Group.Levels[i + 1]["minLevel"] - 1);
                    lines.Add(new RuleLine { Row = row, Title = $"Lv. {row["minLevel"]}{end}", Subtitle = $"{text.Table}   {row["dropId"]}" });
                }
            }
            else if (Group != null && Rules.Children != null)
            {
                foreach (var child in Group.Row[Rules.Children].Cast<JObject>())
                {
                    string title = (string)(child["itemId"] ?? child["ballId"] ?? child["comment"]) ?? $"#{lines.Count + 1}";
                    string icon = null;
                    if (file.Format == DropFormat.Table) title = TargetTitle((int)child["itemId"], out icon);
                    string subtitle = file.Format switch
                    {
                        DropFormat.Table => $"× {child["countRange"]}   ·   {text.Field("weight")}  {child["weight"]}",
                        DropFormat.Energy => $"× {child["count"]}",
                        _ => $"× {string.Join("–", child["counts"])}   ·   {text.Items}  {child["items"].Count()}"
                    };
                    lines.Add(new RuleLine { Row = child, Title = title, Subtitle = subtitle, IconKey = icon });
                }
            }
            RuleDetails.ItemsSource = lines;
            RuleDetails.SelectedItem = lines.FirstOrDefault(x => x.Row == preferred) ?? lines.ElementAtOrDefault(Math.Min(index, lines.Count - 1)) ?? lines.FirstOrDefault();
            if (Detail != null) RuleDetails.ScrollIntoView(RuleDetails.SelectedItem);
            DetailsCount.Text = lines.Count.ToString("N0");
            refreshing = false;
            RenderFields();
        }

        private void UpdateRuleActions()
        {
            RevertRule.Visibility = draft ? Visibility.Visible : Visibility.Collapsed;
            ApplyRule.IsEnabled = draft && Group != null;
            RuleSearch.IsEnabled = !draft;
            DeleteRule.IsEnabled = !draft && Detail != null && (!Rules.Levels || Rules.Data.Count > 1);
            NewRule.IsEnabled = !draft && Group != null;
        }

        private void AddDetail()
        {
            try
            {
                if (Rules.Levels)
                {
                    var level = (JObject)Detail.DeepClone();
                    level["minLevel"] = checked((int)Group.Levels.Last()["minLevel"] + 1);
                    Rules.Insert(Rules.Data, level);
                    ShowRules(level);
                    return;
                }
                var entries = (JArray)Group.Row[Rules.Children];
                var child = file.Format switch
                {
                    DropFormat.Table => new JObject { ["itemId"] = tableKeys.Contains(202) ? 201 : 202, ["countRange"] = "1", ["weight"] = 1 },
                    DropFormat.Dungeon => new JObject { ["comment"] = "", ["items"] = new JArray(202), ["counts"] = new JArray(1) },
                    _ => new JObject { ["ballId"] = (int?)Detail?["ballId"] ?? 2024, ["count"] = 1 }
                };
                Rules.Insert(entries, child);
                ShowRules(Group.Row, entries.Count - 1);
            }
            catch (Exception ex) { Error(ex); }
        }

        private void RenderFields()
        {
            RuleScroller.ScrollToTop();
            RuleFields.Children.Clear();
            writeFields.Clear();
            RuleTitle.Text = Group?.Title ?? text.NoMatches;
            preview = null;
            RollPreview.Visibility = Visibility.Collapsed;
            RuleTip.Text = text.RuleTip(file.Format);
            draft = false;
            UpdateActions();
            if (Group == null) return;
            var target = Rules.Levels ? Detail : Group.Row;
            if (target == null) return;
            if (Rules.Levels)
                Fields(target, false, "index", "minLevel", "dropId", "dropCount", "type", "sourceType");
            else if (file.Format == DropFormat.Table)
            {
                if (Detail != null)
                {
                    preview = new DropPreview(target, Detail, tableKeys);
                    RuleTip.Text = preview.CountTip;
                    RollPreview.Visibility = Visibility.Visible;
                    ShowPreview(RollPreview, preview.Describe());
                    Fields(Detail, true, "itemId", "countRange", "weight");
                }
                Fields(target, false, "randomType", "dropLevel", "fallToGround");
            }
            else if (file.Format == DropFormat.Material)
                Fields(target, false, "groupId", "autoPick", "useOnGain", "dropSeparately", "disableFirstGainHint", "forceGainHint");
            else if (file.Format == DropFormat.Subfield)
                Fields(target, false, "levelLimit", "itemId");
            else if (file.Format == DropFormat.Dungeon && Detail != null)
                Fields(Detail, true, "comment", "items", "counts", "probabilities", "mpDouble");
            else if (file.Format == DropFormat.Energy && Detail != null)
                Fields(Detail, true, "ballId", "count");
        }

        private void FieldChanged(string key = null, string value = null)
        {
            if (preview != null && key != null)
            {
                preview.Edit(key, value);
                ShowPreview(RollPreview, preview.Describe());
            }
            draft = true;
            UpdateActions();
        }

        private void Fields(JObject source, bool child, params string[] keys)
        {
            foreach (var key in keys)
            {
                var token = source[key];
                if (token == null && key != "mpDouble") continue;
                var label = text.Field(key);
                var panel = new DockPanel { Margin = new Thickness(0, 0, 6, 9), ToolTip = key };
                RuleFields.Children.Add(panel);
                JObject CurrentRow(JObject root) => child ? (JObject)root[Rules.Children][RuleDetails.SelectedIndex] : root;
                if (token?.Type == JTokenType.Boolean || key == "mpDouble")
                {
                    var check = new CheckBox { Content = label, IsChecked = (bool?)token == true };
                    check.Click += (_, _) => FieldChanged();
                    panel.Children.Add(check);
                    writeFields.Add(root =>
                    {
                        if (check.IsChecked != ((bool?)token == true)) CurrentRow(root)[key] = check.IsChecked == true;
                    });
                    continue;
                }
                bool isList = token is JArray;
                var caption = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                    Style = (Style)Resources["Note"], Margin = new Thickness(0, 0, 8, isList ? 4 : 0) };
                if (isList) DockPanel.SetDock(caption, Dock.Top);
                else caption.Width = 112;
                panel.Children.Add(caption);
                if (key == "randomType" && (string)token is "0" or "1")
                {
                    var mode = new ComboBox { ItemsSource = new[] { text.Weighted, text.Independent }, SelectedIndex = (int)token };
                    mode.SelectionChanged += (_, _) => FieldChanged(key, mode.SelectedIndex.ToString());
                    panel.Children.Add(mode);
                    writeFields.Add(root =>
                    {
                        if (mode.SelectedIndex != (int)token) CurrentRow(root)[key] = mode.SelectedIndex;
                    });
                    continue;
                }
                var initial = isList ? string.Join(", ", token) : (string)token;
                var input = new TextBox { Text = initial, MinHeight = 32 };
                if (isList)
                {
                    input.TextWrapping = TextWrapping.Wrap;
                    input.MaxHeight = 100;
                    input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                }
                input.TextChanged += (_, _) => FieldChanged(key, input.Text);
                panel.Children.Add(input);
                writeFields.Add(root =>
                {
                    if (input.Text == initial) return;
                    try { CurrentRow(root)[key] = DropRules.ParseField(key, input.Text, token.Type); }
                    catch (InvalidDataException)
                    {
                        input.Focus();
                        input.SelectAll();
                        throw new InvalidDataException($"{text.InvalidRule} · {label} ({key})");
                    }
                });
            }
        }

        private bool ApplyRuleDraft()
        {
            if (!draft || Group == null) return true;
            try
            {
                var row = Rules.Levels ? Detail : Group.Row;
                var clone = (JObject)row.DeepClone();
                foreach (var write in writeFields) write(clone);
                Rules.Replace(row, clone);
                draft = false;
                ShowRules(clone.Parent != null ? clone : row);
                return true;
            }
            catch (Exception ex) { Error(ex); return false; }
        }
    }
}
