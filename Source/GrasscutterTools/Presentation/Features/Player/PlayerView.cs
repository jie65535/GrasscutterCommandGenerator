// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using GrasscutterTools.Core.Player;
using GrasscutterTools.Game.Props;
using GrasscutterTools.Modern;
using GrasscutterTools.Pages;
using GrasscutterTools.Presentation.Features.Player;
using S = GrasscutterTools.UiText.Shen;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        internal void PlayerEditor(PlayerState player)
        {
            var labels = new ComponentResourceManager(typeof(PageSetProp));
            var native = Available.CanEditPlayer ? workbench : null;
            if (native != null)
            {
                void SetValue(PlayerNumber number, int value)
                {
                    if (disposed || !View.IsVisible) return;
                    native.EditShenDraft(ShenRequest.Property(number, value));
                }
                void SetState(int id, bool value)
                {
                    if (!disposed && View.IsVisible)
                        native.PrepareShen(ShenUsage.State, id.ToString(CultureInfo.InvariantCulture), value ? "1" : "0");
                }
                player = new PlayerState(SetValue, SetState);
            }
            var view = new PlayerView(player, id => labels.GetString(id + ".Text"), ChangeText, native);
            bindings.Add(() => view.SetCommandAvailability(UsesOpenCommand || native != null));
            columns[0].Children.Add(view);
            detach.Add(view.Dispose);
        }
    }
}

namespace GrasscutterTools.Presentation.Features.Player
{
    internal sealed class PlayerView : StackPanel, IDisposable
    {
        private readonly PlayerViewModel model;
        private readonly Action<Action> editText;
        private ComboBox properties;
        private readonly List<FrameworkElement> commandControls = new();
        private readonly TextBlock prepareHint;
        private bool commandsAvailable = true;
        private readonly Dictionary<int, string> states = PlayerActions.States();
        private bool disposed;

        internal PlayerView(PlayerState player, Func<string, string> label, Action<Action> editText, Workbench native)
        {
            this.editText = editText;
            DataContext = model = new PlayerViewModel(player, states);
            prepareHint = PlayerActions.Help(PlayerActions.PrepareHint);
            bool props = native == null || native.HasShen(ShenUsage.Prop);
            if (props || native.HasShen(ShenUsage.Hp) || native.HasShen(ShenUsage.GodOn) || native.HasShen(ShenUsage.GodOff))
            {
                var account = PageEditor.SectionCard(this, label("LblSetPropTitle"));
                account.Children.Add(prepareHint);
                void Level(string key, PlayerNumber field) =>
                    Row(account, Caption(label("Lbl" + key)), Number("NUD" + key, field, label("Lbl" + key)));
                if (props) Level("WorldLevel", player.World);
                if (native == null)
                {
                    Level("TowerLevel", player.Tower);
                    Level("BPLevel", player.Pass);
                    Row(account, Flag("LblGodMode", "godmode", label("LblGodMode")),
                        Flag("LblUnlimitedStamina", "unlimitedstamina", label("LblUnlimitedStamina")));
                    Row(account, Flag("LblUnlimitedEnergy", "unlimitedenergy", label("LblUnlimitedEnergy")),
                        Flag("ChkTimeFreeze", "IS_GAME_TIME_LOCKED", PlayerActions.FreezeTime));
                    Row(account, Flag("ChkFly", "fly", label("ChkFly")), Flag("ChkDive", "dive", label("ChkDive")));
                }
                else
                {
                    if (native.HasShen(ShenUsage.Hp))
                        Row(account, Caption(S.Health), Number("PartyHealth", new PlayerNumber("hp", 1, 100, 100), S.Health));
                    var toggles = new WrapPanel();
                    void God(string id, string title, string usage)
                    {
                        if (!native.HasShen(usage)) return;
                        var button = MakeButton(id, title, () =>
                        {
                            if (!disposed && IsVisible) native.PrepareShen(usage);
                        });
                        button.Margin = new Thickness(0, 0, 6, 0);
                        toggles.Children.Add(button);
                    }
                    God("LblGodMode", S.GodOn, ShenUsage.GodOn);
                    God("GodOff", S.GodOff, ShenUsage.GodOff);
                    if (toggles.Children.Count > 0) Row(account, toggles);
                }
            }
            if (props) AddProperties(player, label);
            if (native == null || native.HasShen(ShenUsage.State)) AddStates(player, label);
            if (native != null)
            {
                AddMapActions(native);
                return;
            }
            var maps = PageEditor.SectionCard(this, PlayerActions.UnlockTitle, true);
            commandControls.Add(Row(maps, MakeButton("BtnUnlockMap", label("BtnUnlockMap"), player.RevealMap),
                MakeButton("BtnUnlockMapBarrier", label("BtnUnlockMapBarrier"), player.UnlockBoundaries)));
            commandControls.Add(Row(maps, MakeButton("BtnUnlockAll", label("BtnUnlockAll"), player.UnlockAll)));
        }

        private void AddProperties(PlayerState player, Func<string, string> label)
        {
            var attrs = PageEditor.SectionCard(this, label("LblPlayerProperty"));
            properties = PropertyPicker(label("LblPlayerProperty"));
            var value = Number("NUDPlayerPropertyValue", player.Attribute, label("LblPlayerProperty"));
            ShowWhen(value, nameof(model.Numeric));
            Row(attrs, properties, value);
            var description = Caption("");
            description.SetBinding(TextBlock.TextProperty, nameof(model.Description));
            ShowWhen(description, nameof(model.HasDescription));
            Row(attrs, description);
            var binary = Row(attrs,
                MakeButton("BtnPlayerPropertyOn", PlayerActions.Enable, () => model.SetBinary(true)),
                MakeButton("BtnPlayerPropertyOff", PlayerActions.Disable, () => model.SetBinary(false)));
            ShowWhen(binary, nameof(model.Binary));
            commandControls.Add(binary);
        }

        private void AddStates(PlayerState player, Func<string, string> label)
        {
            var open = PageEditor.SectionCard(this, label("LblOpenState"), true);
            Row(open, StatePicker());
            var apply = MakeButton("BtnSetOpenState", PlayerActions.Open, () => player.SetOpenState(true));
            var remove = MakeButton("BtnUnsetOpenState", PlayerActions.Close, () => player.SetOpenState(false));
            apply.SetBinding(IsEnabledProperty, nameof(model.CanApplyState));
            remove.SetBinding(IsEnabledProperty, nameof(model.CanApplyState));
            commandControls.Add(Row(open, apply, remove));
        }

        private void AddMapActions(Workbench native)
        {
            var options = ShenUsage.Maps.Where(native.HasShen).ToArray();
            if (options.Length == 0) return;
            var maps = PageEditor.SectionCard(this, PlayerActions.UnlockTitle, true);
            var scope = new ComboBox { MinHeight = 36 };
            AutomationProperties.SetName(scope, S.ScopeHint);
            var labels = new[] { S.WaypointsOnly, S.StatuesOnly, S.DomainsOnly, S.WorldMap };
            foreach (var path in options) scope.Items.Add(labels[Array.IndexOf(ShenUsage.Maps, path)]);
            scope.SelectedIndex = 0;
            Row(maps, scope, MakeButton("BtnUnlockMap", S.Unlock, () =>
            {
                if (disposed || !IsVisible || scope.SelectedIndex < 0) return;
                var path = options[scope.SelectedIndex];
                native.PrepareShen(path, native.ActiveShen.Catalog.Find(path).Fields[0].Name);
            }));
        }

        internal void SetCommandAvailability(bool enabled)
        {
            if (commandsAvailable == enabled) return;
            commandsAvailable = enabled;
            prepareHint.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            // Disable the command rows without replacing the per-field validation bindings.
            foreach (var control in commandControls) control.IsEnabled = enabled;
        }

        private static void ShowWhen(FrameworkElement control, string property) =>
            control.SetBinding(VisibilityProperty, new Binding(property) { Converter = new BooleanToVisibilityConverter() });

        private static Grid Row(Panel parent, FrameworkElement first, FrameworkElement second = null)
        {
            var row = new Grid();
            first.Margin = new Thickness(4,5,4,5);
            row.Children.Add(first);
            if (second != null)
            {
                bool number = second is StackPanel;
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = number ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
                second.Margin = first.Margin;
                Grid.SetColumn(second, 1);
                row.Children.Add(second);
            }
            parent.Children.Add(row);
            return row;
        }

        private static TextBlock Caption(string text)
        {
            var label = new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            return label;
        }

        private static Button MakeButton(string id, string title, Action click)
        {
            var button = new Button { MinHeight = 36, Padding = new Thickness(9,7,9,7),
                Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } };
            button.SetResourceReference(Control.BackgroundProperty, "Paper");
            if (id != null) AutomationProperties.SetAutomationId(button, id);
            button.Click += (_, _) => { if (button.IsEnabled) click(); };
            return button;
        }

        private void Observe(Action refresh)
        {
            model.PropertyChanged += (_, _) => refresh();
            refresh();
        }

        private CheckBox Flag(string id, string key, string title)
        {
            var box = new CheckBox { Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap },
                MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(box, id);
            Observe(() => box.IsChecked = model.Player.IsEnabled(key));
            commandControls.Add(box);
            box.Click += (_, _) =>
            {
                if (box.IsEnabled) model.Player.SetFlag(key, box.IsChecked == true);
            };
            return box;
        }

        private ComboBox PropertyPicker(string name)
        {
            var box = new ComboBox
            {
                MinHeight = 36, IsSynchronizedWithCurrentItem = false, IsTextSearchEnabled = false,
                ItemsSource = PlayerProperty.Values.ToArray(), DisplayMemberPath = nameof(PlayerProperty.Name)
            };
            TextSearch.SetTextPath(box, nameof(PlayerProperty.Name));
            VirtualizingPanel.SetScrollUnit(box, ScrollUnit.Pixel);
            AutomationProperties.SetName(box, name);
            AutomationProperties.SetAutomationId(box, "CmbPlayerProperty");
            bool filtering = false;
            void Read()
            {
                box.SelectedItem = model.Player.Selected;
                box.ToolTip = model.Player.Selected.Name;
            }
            Observe(() => { if (!box.IsDropDownOpen) Read(); });
            box.SelectionChanged += (_, _) =>
            {
                if (!filtering && box.SelectedItem is PlayerProperty property) model.Select(property);
            };
            box.Unloaded += (_, _) => box.IsDropDownOpen = false;
            PageEditor.AttachChoiceSearch(box, () => PlayerProperty.Values.Count,
                item => ((PlayerProperty)item).ToString(), active => filtering = active, Read, () => disposed);
            return box;
        }

        public void Dispose()
        {
            disposed = true;
            if (properties != null) properties.IsDropDownOpen = false;
            model.Dispose();
        }

        private static DockPanel Stepper(TextBox box, Action<int> step, out Button minus, out Button plus)
        {
            box.TextAlignment = TextAlignment.Center;
            box.MinHeight = 36;
            box.SetResourceReference(Control.BackgroundProperty, "Paper");
            minus = MakeButton(null, "−", () => step(-1));
            plus = MakeButton(null, "+", () => step(1));
            minus.Width = plus.Width = 29;
            DockPanel.SetDock(plus, Dock.Right);
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down)) return;
                step(e.Key == Key.Up ? 1 : -1);
                e.Handled = true;
            };
            return new DockPanel { Children = { minus, plus, box } };
        }

        private StackPanel Number(string id, PlayerNumber field, string name)
        {
            var box = new TextBox();
            AutomationProperties.SetName(box, name);
            var row = Stepper(box, delta =>
            {
                if (commandsAvailable) model.Player.Step(field, delta);
                else editText(() => model.Player.Step(field, delta));
            }, out var minus, out var plus);
            var feedback = PlayerActions.Help("");
            feedback.Margin = new Thickness(1,4,1,0);
            AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
            var panel = new StackPanel { Width = 248, Children = { row, feedback } };
            AutomationProperties.SetAutomationId(panel, id);
            bool reading = false;
            void Describe()
            {
                bool invalid = !field.TryParse(box.Text, out _);
                feedback.Text = PlayerActions.NumberHint(field.Minimum, field.Maximum, field == model.Player.Attribute, invalid);
                feedback.Visibility = feedback.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                feedback.SetResourceReference(TextBlock.ForegroundProperty, invalid ? "WarningText" : "Subtle");
                AutomationProperties.SetHelpText(box, feedback.Text);
            }
            void Reset()
            {
                reading = true;
                try { box.Text = field.Value.ToString(CultureInfo.CurrentCulture); }
                finally { reading = false; }
                Describe();
            }
            string key = null;
            Observe(() =>
            {
                if (key != field.Key || !box.IsKeyboardFocused || field.TryParse(box.Text, out int n) && n != field.Value)
                    Reset();
                key = field.Key;
                box.ToolTip = $"{field.Minimum} – {field.Maximum}  ·  " + PlayerActions.PrepareHint;
                minus.IsEnabled = field.Value > field.Minimum;
                plus.IsEnabled = field.Value < field.Maximum;
            });
            box.TextChanged += (_, _) =>
            {
                if (reading) return;
                editText(() => model.Edit(field, box.Text));
                Describe();
            };
            box.LostKeyboardFocus += (_, _) => Reset();
            // A dropdown can consume the press and leave an unmatched mouse-up.
            box.PreviewMouseLeftButtonUp += (_, _) =>
            {
                if (commandsAvailable && box.IsKeyboardFocused && box.IsMouseCaptured && box.IsMouseOver)
                    model.Edit(field, box.Text, true);
            };
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (commandsAvailable && !e.IsRepeat) model.Edit(field, box.Text, true);
            };
            return panel;
        }

        private StackPanel StatePicker()
        {
            states[PlayerViewModel.Custom] = PlayerActions.CustomState;
            var select = new ComboBox
            {
                ItemsSource = states, SelectedValuePath = "Key", DisplayMemberPath = "Value", SelectedValue = model.Choice
            };
            AutomationProperties.SetName(select, PlayerActions.SelectState);
            var box = new TextBox { Text = model.CustomText };
            AutomationProperties.SetName(box, PlayerActions.CustomState);
            TextField.SetHint(box, PlayerActions.StateHint);
            TextField.SetClearable(box, true);
            var number = Stepper(box, delta =>
            {
                model.StepCustom(delta);
                box.SelectAll();
            }, out var minus, out var plus);
            number.Margin = new Thickness(0,6,0,0);
            var prompt = PlayerActions.Help(PlayerActions.StatePrompt);
            ShowWhen(prompt, nameof(model.NeedsChoice));
            ShowWhen(number, nameof(model.IsCustom));
            var detail = PlayerActions.Help("");
            detail.Margin = new Thickness(4,4,4,0);
            AutomationProperties.SetLiveSetting(detail, AutomationLiveSetting.Polite);
            var panel = new StackPanel { Children = { prompt, select, number, detail } };
            AutomationProperties.SetAutomationId(panel, "NUDOpenStateValue");
            Observe(() =>
            {
                if (box.Text != model.CustomText) box.Text = model.CustomText;
                var entered = model.CustomId;
                minus.IsEnabled = entered > 0;
                plus.IsEnabled = entered < int.MaxValue;
                bool invalid = model.IsCustom && !entered.HasValue && !string.IsNullOrWhiteSpace(box.Text);
                detail.Text = invalid ? PlayerActions.InvalidState
                    : model.IsCustom && entered is int value && states.TryGetValue(value, out var name) ? name : "";
                detail.Visibility = detail.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                detail.SetResourceReference(TextBlock.ForegroundProperty, invalid ? "WarningText" : "Subtle");
                AutomationProperties.SetHelpText(box, detail.Text);
            });
            select.SelectionChanged += (_, _) => model.ChooseState(select.SelectedValue as int?);
            box.TextChanged += (_, _) => { if (box.Text != model.CustomText) model.EditCustom(box.Text); };
            return panel;
        }
    }
}
