// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // Keep actions on the current inspector. Changing selection always returns to
        // giving one character, so bulk operations cannot carry into global search.
        private sealed class AvatarInspector : StackPanel
        {
            public Action<PageAvatar> GenerateAction { get; set; }
        }

        private bool UseAvatarTools(PageAvatar page)
        {
            if (category != nameof(PageAvatar) || Parameters.Children.Count == 0 ||
                Parameters.Children[0] is not AvatarInspector { GenerateAction: { } generate }) return false;
            generate(page);
            return true;
        }

        private readonly ComponentResourceManager avatarLabels = new(typeof(PageAvatar));

        private static TextBlock AvatarHint(string text)
        {
            var block = new TextBlock
            {
                Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13,
                Margin = new Thickness(1, 8, 1, 5)
            };
            block.SetResourceReference(ForegroundProperty, "Subtle");
            return block;
        }

        private static UniformGrid AvatarChoices(string[] titles, int columns, int selected, Action<int> pick)
        {
            var grid = new UniformGrid { Columns = columns, Margin = new Thickness(-2, 2, -2, 3) };
            void Highlight(int active)
            {
                for (int i = 0; i < grid.Children.Count; i++)
                {
                    var button = (Button)grid.Children[i];
                    button.SetResourceReference(BackgroundProperty, i == active ? "Selection" : "Paper");
                    button.SetResourceReference(BorderBrushProperty, i == active ? "Accent" : "Line");
                    button.FontWeight = i == active ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }

            foreach (var title in titles)
            {
                int index = grid.Children.Count;
                var button = new Button
                {
                    Content = new TextBlock
                    {
                        Text = title, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center, MinHeight = 19
                    },
                    Padding = new Thickness(3, 5, 3, 5), Margin = new Thickness(2), ToolTip = title
                };
                AutomationProperties.SetName(button, title);
                button.Click += (_, _) => { Highlight(index); pick(index); };
                grid.Children.Add(button);
            }
            Highlight(selected);
            if (columns == 3)
            {
                // A short translation fits three across. Use two columns when
                // a label would break in the middle of a word in the inspector.
                double widest = 0;
                foreach (Button option in grid.Children)
                {
                    var label = (TextBlock)option.Content;
                    label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    widest = Math.Max(widest, label.DesiredSize.Width);
                }
                grid.SizeChanged += (_, e) => grid.Columns = e.NewSize.Width < (widest + 14) * columns ? 2 : columns;
            }
            return grid;
        }

        private static TextBox AvatarNumber(Panel host, string name, int initial, int max)
        {
            var input = new TextBox { Text = initial.ToString(), TextAlignment = TextAlignment.Center, Margin = new Thickness(5, 0, 5, 0) };
            AutomationProperties.SetName(input, name);
            var row = new DockPanel { Height = 35 };
            foreach (int step in new[] { -1, 1 })
            {
                var adjust = new Button { Content = step < 0 ? "−" : "+", Width = 36, Padding = new Thickness(0), FontSize = 16 };
                adjust.SetResourceReference(BackgroundProperty, "Paper");
                DockPanel.SetDock(adjust, step < 0 ? Dock.Left : Dock.Right);
                adjust.Click += (_, _) =>
                {
                    long current = int.TryParse(input.Text, out int n) ? n : initial;
                    input.Text = Math.Max(0, Math.Min(max, current + step)).ToString();
                };
                row.Children.Add(adjust);
            }
            row.Children.Add(input);
            host.Children.Add(row);
            return input;
        }

        private bool AvatarValue(TextBox input, int min, int max, out int value)
        {
            if (int.TryParse(input.Text, out value) && value >= min && value <= max) return true;
            input.Focus();
            input.SelectAll();
            Notify($"{T("Limits")}  ({min} – {max})");
            return false;
        }

        private void AddAvatarTools(PageAvatar page, Button outfit)
        {
            var inspector = new AvatarInspector();
            var grant = new StackPanel();
            var extra = new StackPanel();
            var original = Parameters.Children.Cast<UIElement>().ToArray();
            Parameters.Children.Clear();
            foreach (var child in original) grant.Children.Add(child);
            Parameters.Children.Add(inspector);
            var titles = new[]
            {
                UiText.Catalog.Give,
                UiText.Catalog.GiveAll,
                UiText.Catalog.Element,
                UiText.Common.Talents,
                UiText.Catalog.Const,
                UiText.Catalog.Stats
            };

            var active = UiText.Catalog.TargetActiveCharacter;
            var all = UiText.Catalog.TargetAllCharacters;
            var reset = UiText.Catalog.Reset;
            string Label(string name) => avatarLabels.GetString(name + ".Text");
            void SetTarget(string target, string action)
            {
                // The selected row does not necessarily identify the recipient.
                // Keep the scope visible beside the action even after scrolling.
                actionGuidance.Text = target;
                Generate.Content = action;
            }

            void GiveAll()
            {
                SetTarget(all, titles[1]);
                // v1.2.1 has no constellation argument for /givechar, but /give avatars accepts one.
                TextBox constellation;
                if (fields.TryGetValue("Constellation", out var field)) constellation = field.Input;
                else
                {
                    extra.Children.Add(AvatarHint(T("Constellation") + "   ·   0 – 6"));
                    constellation = AvatarNumber(extra, T("Constellation"), 6, 6);
                }
                inspector.GenerateAction = target =>
                {
                    if (!AvatarValue(fields["Level"].Input, 1, 90, out int level) ||
                        !AvatarValue(constellation, 0, 6, out int value)) return;
                    int skill = 0;
                    if (fields.TryGetValue("Skill", out var talent) && !AvatarValue(talent.Input, 0, 16, out skill)) return;
                    target.GiveAllCharacters(level, value, skill);
                };
            }

            void Element()
            {
                SetTarget(UiText.Catalog.TargetTraveler, titles[2]);
                var elements = Enumerable.Range(0, 8).Select(i =>
                    avatarLabels.GetString("CmbSwitchElement.Items" + (i == 0 ? "" : i.ToString()))).ToArray();
                int element = -1;
                Generate.IsEnabled = false;
                extra.Children.Add(AvatarChoices(elements, 2, element, index =>
                {
                    element = index;
                    Generate.IsEnabled = true;
                }));
                var link = new Button
                {
                    Content = UiText.Catalog.RequiresSwitchElement,
                    Margin = new Thickness(0, 6, 0, 0), FontSize = 13
                };
                link.Click += (_, _) => UIUtil.OpenURL("https://github.com/Penelopeep/SwitchElementTraveller");
                if (Family == ServerFamily.LunaGC)
                {
                    var warning = new TextBlock
                    {
                        Text = UiText.Catalog.BuiltIntoLunaGCRenewed70Changing,
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
                    };
                    warning.SetResourceReference(TextBlock.ForegroundProperty, "WarningText");
                    extra.Children.Add(warning);
                }
                else extra.Children.Add(link);
                inspector.GenerateAction = target =>
                {
                    if (element < 0) return;
                    target.SetTravellerElement(element);
                };
            }

            void Talent()
            {
                SetTarget(active, UiText.Catalog.SetTalent);
                string[] keys = { "n", "e", "q", "all" };
                int talent = 0;
                extra.Children.Add(AvatarChoices(new[] { Label("LnkTalentNormalATK"), Label("LnkTalentE"),
                    Label("LnkTalentQ"), Label("LnkTalentAll") }, 2, talent, index => talent = index));
                extra.Children.Add(AvatarHint(Label("GrpTalentLevel") + "   ·   0 – 16"));
                var level = AvatarNumber(extra, Label("GrpTalentLevel"), 10, 16);
                inspector.GenerateAction = target =>
                {
                    if (!AvatarValue(level, 0, 16, out int n)) return;
                    target.SetTalent(keys[talent], n);
                };
            }

            void Constellation()
            {
                bool everyone = false;
                int value = 6;
                void Refresh()
                {
                    string action = value < 0 ? UiText.Catalog.ResetConst :
                        UiText.Catalog.SetConst + " C" + value;
                    SetTarget(everyone ? all : active, everyone ? action + " · " + UiText.Common.All : action);
                }
                extra.Children.Add(AvatarChoices(new[] { Label("LnkSetConst"), Label("LnkSetAllConst") }, 2, 0,
                    index => { everyone = index == 1; Refresh(); }));
                var levels = Enumerable.Range(0, 7).Select(i => "C" + i).Concat(new[] { reset }).ToArray();
                extra.Children.Add(AvatarChoices(levels, 4, value, index => { value = index == 7 ? -1 : index; Refresh(); }));
                Refresh();
                inspector.GenerateAction = target =>
                {
                    target.SetConstellation(value, everyone);
                };
            }

            void Stats()
            {
                if (SetStatsCommand.Stats == null) SetStatsCommand.InitStats();
                var stats = SetStatsCommand.Stats;
                var dropdown = new ComboBox
                {
                    ItemsSource = stats, DisplayMemberPath = nameof(SetStatsCommand.Stat.Name),
                    SelectedIndex = 0, Height = 36, MaxDropDownHeight = 320, Margin = new Thickness(0, 4, 0, 4)
                };
                AutomationProperties.SetName(dropdown, Label("GrpSetStats"));
                var choices = new[]
                {
                    UiText.Catalog.Set,
                    UiText.Catalog.Lock,
                    UiText.Catalog.Unlock
                };
                var action = PageAvatar.StatAction.Set;
                extra.Children.Add(dropdown);
                var numbers = new StackPanel();
                var unit = AvatarHint("");
                numbers.Children.Add(unit);
                var input = AvatarNumber(numbers, Label("GrpSetStats"), 100, 100000000);
                var tip = AvatarHint("");
                void Refresh()
                {
                    if (dropdown.SelectedItem is not SetStatsCommand.Stat stat) return;
                    SetTarget(active, choices[(int)action] + " · " + stat.ArgName);
                    numbers.Visibility = VisibleIf(action != PageAvatar.StatAction.Unlock);
                    unit.Text = stat.ArgName + (stat.Percent ? "  %" : "") + "   ·   0 – 100000000";
                    tip.Text = stat.Tip;
                    tip.Visibility = VisibleIf(!string.IsNullOrWhiteSpace(stat.Tip));
                }
                extra.Children.Add(AvatarChoices(choices, 3, 0, index => { action = (PageAvatar.StatAction)index; Refresh(); }));
                extra.Children.Add(numbers);
                extra.Children.Add(tip);
                dropdown.SelectionChanged += (_, _) => Refresh();
                Refresh();
                inspector.GenerateAction = target =>
                {
                    if (dropdown.SelectedItem is not SetStatsCommand.Stat stat) return;
                    int value = 0;
                    if (action != PageAvatar.StatAction.Unlock && !AvatarValue(input, 0, 100000000, out value)) return;
                    target.SetStat(stat, value, action);
                };
            }

            void Switch(int mode)
            {
                Generate.IsEnabled = true;
                inspector.GenerateAction = null;
                grant.Visibility = VisibleIf(mode < 2);
                outfit.Visibility = VisibleIf(mode == 0);
                extra.Children.Clear();
                switch (mode)
                {
                    case 0:
                        SetTarget(UiText.Catalog.TargetSelectedCharacter, GameActions.GiveAvatar);
                        break;
                    case 1: GiveAll(); break;
                    case 2: Element(); break;
                    case 3: Talent(); break;
                    case 4: Constellation(); break;
                    case 5: Stats(); break;
                }
            }

            inspector.Children.Add(AvatarChoices(titles, 3, 0, Switch));
            inspector.Children.Add(grant);
            inspector.Children.Add(extra);
            Switch(0);
        }
    }
}
