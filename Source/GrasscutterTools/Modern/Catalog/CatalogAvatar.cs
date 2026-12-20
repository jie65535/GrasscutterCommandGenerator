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
        private enum AvatarScope { Selected, All, Traveler, Active, Owned }

        private readonly DockPanel avatarScopeHeader = new()
        {
            Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12)
        };
        private readonly Border avatarScopeIcon = new()
        {
            Width = 48, Height = 44, CornerRadius = new CornerRadius(11),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
        };
        private readonly TextBlock avatarScopeTitle = new()
        {
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
        };

        // Keep the selected character's portrait, pin and ID together, out of view
        // for operations whose recipient is determined by the game.
        private void ShowAvatarScope(AvatarScope scope)
        {
            bool selected = scope is AvatarScope.Selected or AvatarScope.Owned;
            catalogIdentity.Visibility = VisibleIf(selected);
            avatarScopeHeader.Visibility = VisibleIf(!selected);
            if (selected)
            {
                avatarScopeIcon.Child = null;
                avatarScopeTitle.Text = "";
                return;
            }

            avatarScopeTitle.Text = scope switch
            {
                AvatarScope.All => UiText.Catalog.TargetAllCharacters,
                AvatarScope.Traveler => UiText.Catalog.TargetTraveler,
                _ => UiText.Catalog.TargetActiveCharacter
            };
            if (scope == AvatarScope.Traveler)
            {
                avatarScopeIcon.Child = new Grid
                {
                    Children =
                    {
                        new StudioIcon { IconKey = "Avatar/1005", Width = 30, Height = 30, Margin = new Thickness(0, 0, 15, 8) },
                        new StudioIcon { IconKey = "Avatar/1007", Width = 30, Height = 30, Margin = new Thickness(15, 8, 0, 0) }
                    }
                };
            }
            else
            {
                var symbol = Symbol(Icons[scope == AvatarScope.All ? nameof(PageTeams) : nameof(PageAvatar)], 24);
                symbol.SetResourceReference(ForegroundProperty, "Accent");
                avatarScopeIcon.Child = symbol;
            }
        }

        // Keep actions on the current inspector. Changing selection always returns to
        // giving one character, so bulk operations cannot carry into global search.
        private sealed class AvatarInspector : StackPanel
        {
            public Action<PageAvatar> GenerateAction { get; set; }
            public AvatarScope Scope { get; set; }
            public bool GrantSelected => Scope == AvatarScope.Selected;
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

            bool owned = Family == ServerFamily.AstaPS && int.TryParse(selectedEntry?.Id, out _);
            int avatar = owned ? int.Parse(selectedEntry.Id) : 0;
            void Modify(string command) => PrepareAction(new GameOperation
                { Kind = OperationKind.OwnedAvatar, Id = avatar, AvatarCommand = command });
            if (owned) titles = titles.Append(UiText.Play.Friendship).ToArray();

            var reset = UiText.Catalog.Reset;
            string Label(string name) => avatarLabels.GetString(name + ".Text");
            void SetTarget(AvatarScope scope, string action)
            {
                if (owned && scope == AvatarScope.Active)
                {
                    scope = AvatarScope.Owned;
                    action += " · " + (Forms.FormMain.TargetLabel ?? UiText.Catalog.ServerDefaultTarget);
                }
                if (inspector.Scope != scope)
                {
                    inspector.Scope = scope;
                    ShowAvatarScope(scope);
                }
                Generate.Content = action;
                RefreshCatalogQuickHint();
            }

            void GiveAll()
            {
                SetTarget(AvatarScope.All, titles[1]);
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
                SetTarget(AvatarScope.Traveler, titles[2]);
                var elements = new TravelerElementPicker();
                Generate.IsEnabled = false;
                elements.Changed += element =>
                {
                    Generate.Content = titles[2] + " → " + CommandLabels.ElementName(element);
                    Generate.IsEnabled = true;
                };
                extra.Children.Add(elements);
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
                    if (elements.Selected is AvatarElement element) target.SetTravellerElement(element);
                };
            }

            void Talent()
            {
                SetTarget(AvatarScope.Active, UiText.Catalog.SetTalent);
                string[] keys = { "n", "e", "q", "all" };
                int talent = 0;
                extra.Children.Add(AvatarChoices(new[] { Label("LnkTalentNormalATK"), Label("LnkTalentE"),
                    Label("LnkTalentQ"), Label("LnkTalentAll") }, 2, talent, index => talent = index));
                extra.Children.Add(AvatarHint(Label("GrpTalentLevel") + "   ·   0 – 16"));
                var level = AvatarNumber(extra, Label("GrpTalentLevel"), 10, 16);
                var presets = new UniformGrid { Rows = 1 };
                foreach (int preset in new[] { 1, 6, 8, 9, 10 })
                    ToolButton(presets, preset.ToString()).Click += (_, _) => level.Text = preset.ToString();
                extra.Children.Add(presets);
                inspector.GenerateAction = target =>
                {
                    if (!AvatarValue(level, 0, 16, out int n)) return;
                    if (owned) Modify($"talent {keys[talent]} {n}");
                    else target.SetTalent(keys[talent], n);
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
                    SetTarget(everyone ? AvatarScope.All : AvatarScope.Active, everyone ? action + " · " + UiText.Common.All : action);
                }
                extra.Children.Add(AvatarChoices(new[] { Label("LnkSetConst"), Label("LnkSetAllConst") }, 2, 0,
                    index => { everyone = index == 1; Refresh(); }));
                var levels = Enumerable.Range(0, 7).Select(i => "C" + i).Concat(new[] { reset }).ToArray();
                extra.Children.Add(AvatarChoices(levels, 4, value, index => { value = index == 7 ? -1 : index; Refresh(); }));
                Refresh();
                inspector.GenerateAction = target =>
                {
                    if (owned && !everyone) Modify(value < 0 ? "constellation reset" : "constellation set " + value);
                    else target.SetConstellation(value, everyone);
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
                    SetTarget(AvatarScope.Active, choices[(int)action] + " · " + stat.ArgName);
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
                    if (owned)
                    {
                        string arg = action == PageAvatar.StatAction.Unlock ? "" : " " + value + (stat.Percent ? "%" : "");
                        Modify($"stat {action.ToString().ToLowerInvariant()} {stat.ArgName}{arg}");
                    }
                    else target.SetStat(stat, value, action);
                };
            }

            var training = new Button { Content = UiText.Play.Training + " ▾", Margin = new Thickness(0, 4, 0, 0) };
            training.Click += (_, _) =>
            {
                if (selectedEntry == null || selectedEntry.Page != page) return;
                var menu = new ContextMenu { PlacementTarget = training };
                string recipient = owned ? GameData.Avatars[avatar] : UiText.Catalog.TargetActiveCharacter;
                menu.Items.Add(new MenuItem { Header = recipient + " · " +
                    (Forms.FormMain.TargetLabel ?? UiText.Catalog.ServerDefaultTarget), IsEnabled = false });
                var selected = selectedEntry;
                void Option(string title, bool constellation, bool skills, bool friendship)
                {
                    var run = QuickInput.Capture(this, () =>
                    {
                        if (selectedEntry != selected || !training.IsVisible) return;
                        var actions = form.CollectGenerated(() =>
                        {
                            if (constellation)
                            {
                                if (owned) Modify("constellation set 6");
                                else page.SetConstellation(6, false);
                            }
                            if (skills)
                            {
                                if (owned) Modify("talent all 10");
                                else page.SetTalent("all", 10);
                            }
                            if (friendship)
                            {
                                if (owned) Modify("friendship set 10");
                                else page.SetCommand("/setfetterlevel", "10");
                            }
                        });
                        if (actions.Length > 0) form.FillLoadout(string.Join(" | ", actions), form.CollectedOrigin);
                    });
                    menu.Items.Add(MenuAction(title, run));
                }
                Option(UiText.Play.FullSkills, false, true, false);
                Option(UiText.Play.MaxConst, true, false, false);
                Option(UiText.Play.MaxFriend, false, false, true);
                Option(UiText.Play.MaxConst + " + " + UiText.Play.FullSkills, true, true, false);
                menu.IsOpen = true;
            };
            void Switch(int mode)
            {
                Generate.IsEnabled = true;
                inspector.GenerateAction = null;
                grant.Visibility = VisibleIf(mode < 2);
                training.Visibility = outfit.Visibility = VisibleIf(mode == 0);
                extra.Children.Clear();
                switch (mode)
                {
                    case 0:
                        SetTarget(AvatarScope.Selected, GameActions.GiveAvatar);
                        break;
                    case 1: GiveAll(); break;
                    case 2: Element(); break;
                    case 3: Talent(); break;
                    case 4: Constellation(); break;
                    case 5: Stats(); break;
                    case 6:
                        SetTarget(AvatarScope.Active, UiText.Play.Friendship);
                        var level = AvatarNumber(extra, UiText.Play.Friendship, 10, 10);
                        inspector.GenerateAction = _ =>
                        {
                            if (AvatarValue(level, 1, 10, out int n)) Modify("friendship set " + n);
                        };
                        break;
                }
            }

            inspector.Children.Add(AvatarChoices(titles, 3, 0, Switch));
            inspector.Children.Add(grant);
            inspector.Children.Add(extra);
            inspector.Children.Add(training);
            Switch(0);
        }
    }
}
