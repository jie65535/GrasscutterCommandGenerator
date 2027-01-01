// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GrasscutterTools.Game;
using GrasscutterTools.Servers;
using S = GrasscutterTools.UiText.Shen;

namespace GrasscutterTools.Modern
{
    /// <summary>Optional native command inputs in Management. The workbench owns execution and results.</summary>
    internal sealed class ShenCommandForm : StackPanel
    {
        private readonly Workbench owner;
        private readonly OperationSession session;
        private readonly List<Func<string>> inputs = new();
        private readonly TextBox filter = new() { MinHeight = 34, Margin = new Thickness(0, 0, 6, 0) };
        private readonly ComboBox commands = new() { MinHeight = 34, MaxDropDownHeight = 320 };
        private readonly TextBlock description = PlayerActions.Help("");
        private readonly TextBox player = new() { MaxLength = 10, MinHeight = 34 };
        private readonly DockPanel target = new() { Margin = new Thickness(0, 6, 0, 6) };
        private readonly TextBox raw = new() { MaxLength = 65536, MinHeight = 34 };
        private readonly UniformGrid fields = new() { Columns = 1 };
        private readonly Button prepare = new() { Content = UiText.Play.EditLine, MinHeight = 34, Margin = new Thickness(0, 6, 0, 0) };
        private CommandOrigin draft;
        private ShenClient Client => (ShenClient)session.Endpoint;
        private ShenCommand SelectedCommand => (commands.SelectedItem as ComboBoxItem)?.Tag as ShenCommand;
        private bool Manual => SelectedCommand == null && filter.Text.Trim().Length == 0;

        internal ShenCommandForm(Workbench owner)
        {
            this.owner = owner;
            session = owner.PlayerSession;
            AutomationProperties.SetAutomationId(this, "NativeCommand");
            if (Client.Catalog.Commands.Count > 0)
            {
                var search = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                search.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                search.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                filter.ToolTip = S.FilterCommands;
                TextField.SetHint(filter, S.CommandSearch);
                AutomationProperties.SetName(filter, S.CommandSearch);
                AutomationProperties.SetName(commands, S.Commands);
                Grid.SetColumn(commands, 1);
                search.Children.Add(filter);
                search.Children.Add(commands);
                Children.Add(search);
                filter.TextChanged += (_, _) => Filter();
            }
            Children.Add(description);
            target.Children.Add(new TextBlock { Text = "UID", VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0) });
            player.Text = owner.ShenUid.ToString();
            AutomationProperties.SetName(player, UiText.Common.PlayerUID);
            target.Children.Add(player);
            Children.Add(target);
            AutomationProperties.SetName(raw, S.NativeCommand);
            TextField.SetHint(raw, S.NativeCommand);
            Children.Add(raw);
            Children.Add(fields);
            fields.SizeChanged += (_, _) => UpdateColumns();
            prepare.SetResourceReference(BackgroundProperty, "Selection");
            prepare.ToolTip = UiText.Catalog.ClickToPrepareThenPressF5;
            QuickInput.Bind(prepare, owner, () => RefreshPreview(true));
            Children.Add(prepare);
            player.TextChanged += (_, _) => RefreshPreview();
            raw.TextChanged += (_, _) => RefreshPreview();
            Filter();
        }

        private void Filter()
        {
            string query = filter.Text.Trim();
            var previous = SelectedCommand;
            commands.SelectionChanged -= SelectionChanged;
            commands.Items.Clear();
            if (query.Length == 0) commands.Items.Add(S.ManualInput);
            foreach (var command in Client.Catalog.Commands)
            {
                string title = TitleFor(command);
                string search = title + " " + command.Usage + " " + command.Summary;
                if (search.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var item = new ComboBoxItem { Content = title, Tag = command, ToolTip = command.Usage };
                commands.Items.Add(item);
                if (command == previous && query.Length > 0) commands.SelectedItem = item;
            }
            if (commands.SelectedIndex < 0 && commands.Items.Count > 0) commands.SelectedIndex = 0;
            commands.IsEnabled = commands.Items.Count > 0;
            commands.SelectionChanged += SelectionChanged;
            if (previous == null || previous != SelectedCommand) SetFields();
        }

        private void SelectionChanged(object sender, SelectionChangedEventArgs e) => SetFields();

        private static string TitleFor(ShenCommand command)
        {
            string title = command.Action switch
            {
                "chatban" => S.ChatBan, "chatban off" => S.Unmute, "mpblock" => S.BlockCoop,
                "daily refresh" => S.Daily, "dailytask claim" => S.Claim, "lockpoint" => S.LockPoints,
                "leveltag" => S.SwitchTag, "team set" => S.SetTeam, "avatar add" => S.GrantCharacter,
                "avatar level" => S.ChangeLevel, "talent unlock" => S.Constellations, "tp scene" => S.ToScene,
                "godmode on" => S.GodOn, "godmode off" => S.GodOff, "hp" => S.Health,
                "prop" => S.Property, "openstate" => S.OpenState, "openstate all" => S.OpenAll,
                "openstate reset" => S.ResetStates, "unlockmap" => S.Unlock,
                "serverbuff add" => S.AddBuff, "serverbuff del" => S.RemoveBuff,
                "spawn monster" => S.Monster, "spawn gadget" => S.Gadget,
                "killall" => S.ClearEnemies, "mail" => S.Mail, "relog" => S.Relog,
                "announce" => S.Announce, "clock" => S.Clock, "time set" => S.SetTime,
                "time shift" => S.ShiftTime, "time reset" => S.ResetTime,
                "quest accept" => S.Accept, "quest finish" => S.Finish, "quest rollback" => S.Rollback,
                "quest clear" => S.ClearQuest, "quest fail" => S.Fail, "quest finish-parent" => S.FinishMain,
                "quest-report live" => S.Report, "give" => UiText.Common.GiveItem,
                "avatar skill" => UiText.Catalog.SetSkills, "artifact give" => S.Artifact,
                "heal" => S.Heal, "tp" => S.ToPlayer, "dungeon" => S.Dungeon,
                "energy" => UiText.Play.Energy, "kick" => S.Kick, "list" => S.OnlineCount,
                _ => null
            };
            // Some paths have identical literals and distinct optional arguments.
            if (command.Name is "killall" or "unlockmap")
            {
                var field = command.Fields.FirstOrDefault();
                return title + " · " + (field?.Name switch
                {
                    "waypoints" => S.WaypointsOnly, "statues" => S.StatuesOnly,
                    "domains" => S.DomainsOnly, "world" => S.WorldMap,
                    "all" => S.WholeScene, "group" => S.WorldGroup, _ => S.DefaultRange
                });
            }
            if (command.Name is "sceneplay" or "help" or "actdungeon")
                return (title == null ? "" : title + " · ") + command.Usage.Replace(" <player>", "");
            return title == null ? command.Action : title + " · " + command.Action;
        }

        private void UpdateColumns()
        {
            fields.Columns = fields.ActualWidth >= 490 && fields.Children.Count > 1 ? 2 : 1;
        }

        private void SetFields()
        {
            // Filtering is navigation, never permission to execute a different operation.
            if (draft != null && owner.CurrentPreview == draft && IsVisible && session.IsCurrent(owner.PlayerSession))
                owner.PreviewInvocation(null);
            draft = null;
            inputs.Clear();
            fields.Children.Clear();
            var command = SelectedCommand;
            description.Text = command?.Action switch
            {
                null => Manual ? S.OneOpenShenCommandAnExplicitTarget : S.NoCommands,
                "spawn monster" => S.SpawnRange,
                _ when command.Name == "time" => S.ServerClockNote,
                _ => command.Summary
            };
            raw.Visibility = Show(Manual);
            target.Visibility = Show(Manual || command?.Player == true);
            if (command?.Player == false)
                description.Text = (string.IsNullOrEmpty(description.Text) ? "" : description.Text + "\n") + S.ServerScope;
            description.ToolTip = command?.Usage;
            description.Visibility = Show(!string.IsNullOrWhiteSpace(description.Text));
            if (command != null)
                foreach (var field in command.Fields) AddField(command, field);
            UpdateColumns();
            RefreshPreview();
        }

        private void AddField(ShenCommand command, ShenCommand.Field field)
        {
            string label = field.Name switch
            {
                "step" when command.Usage == ShenCommand.BattleUsage => field.Name + " (1–3)",
                "scene" => S.SceneId, "points" => S.Points, "level_tag" => S.LevelTag,
                "main_stat" => S.MainStat, "sub_stats" => S.SubStats, "artifact" => S.ArtifactId,
                "waypoints" => S.WaypointsOnly, "statues" => S.StatuesOnly,
                "domains" => S.DomainsOnly, "world" => S.WorldMap,
                "title" => S.MailTitle, "body" => S.Body, "attachments" => S.Attachments,
                "monster" => S.MonsterId, "gadget" => S.GadgetId, "level" => S.Level, "count" => UiText.Common.Quantity,
                "ahead" => S.Distance, "affixes" => S.Affixes, "prop" => S.PropertyName, "value" => S.Value,
                "open_state" => S.OpenState, "buff" => S.BuffId, "percent" => S.Health,
                "quest" => S.QuestId, "main_quest" or "main" when command.Name.StartsWith("quest") => S.MainQuestId,
                "force" => S.Force, "all" => S.WholeScene, "duration" => S.Duration,
                "time" => command.Name == "clock" ? S.TimeOfDay : S.Timestamp,
                "avatar" => S.AvatarId, "normal" => S.Attack, "elemental" => S.Skill, "burst" => S.Burst,
                "ascension" => S.Ascension, "refinement" => UiText.Commands.Refinement,
                "item" => S.ItemID, "destination" => S.Destination, "dungeon" => S.Dungeon,
                "text" => S.Body, "seconds" => S.Seconds, "limit_type" => S.LimitType,
                _ => field.Name
            };
            var cell = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
            fields.Children.Add(cell);
            if (field.Switch)
            {
                if (command.Name == "unlockmap")
                {
                    // An omitted category unlocks the entire map. Require an explicit scope.
                    var scope = new ComboBox { MinHeight = 32, Margin = new Thickness(0, 0, 0, 6) };
                    scope.Items.Add(label);
                    scope.Items.Add(S.AllMap);
                    scope.SelectedIndex = 0;
                    AutomationProperties.SetName(scope, S.ScopeHint);
                    scope.SelectionChanged += (_, _) => RefreshPreview();
                    inputs.Add(() => scope.SelectedIndex == 1 ? "" : field.Name);
                    cell.Children.Add(scope);
                    return;
                }
                var box = new CheckBox
                {
                    Content = label, Margin = new Thickness(0, 2, 0, 5), IsChecked = field.Name == "all"
                };
                inputs.Add(() => box.IsChecked == true ? field.Name : "");
                box.Checked += (_, _) => RefreshPreview();
                box.Unchecked += (_, _) => RefreshPreview();
                cell.Children.Add(box);
                return;
            }

            var caption = new TextBlock
            {
                Text = label + (field.Optional ? "  ·  " + S.Optional : "") + (field.Many ? "  ·  " + S.SpaceSeparated : ""),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 3)
            };
            caption.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            cell.Children.Add(caption);
            var input = new TextBox { Height = 32, Margin = new Thickness(0, 0, 0, 6), MaxLength = 4096, Tag = field.Name };
            if (field.Name == "step" && command.Usage == ShenCommand.BattleProgressUsage)
            {
                input.Text = "4";
                input.IsReadOnly = true;
            }
            AutomationProperties.SetName(input, caption.Text);
            inputs.Add(() => input.Text);
            input.TextChanged += (_, _) => RefreshPreview();
            cell.Children.Add(input);
            // Keep manual IDs usable with newer packs. Only resolve a name on an explicit choice.
            IEnumerable<string> source = field.Name switch
            {
                "monster" => GameData.Monsters?.Lines, "gadget" => GameData.Gadgets?.Lines,
                "item" => GameData.Items?.Lines.Concat(GameData.Weapons.Lines), "quest" => GameData.Quests?.Lines,
                "dungeon" => GameData.Dungeons?.Lines, "artifact" => GameData.Artifacts?.Lines,
                "scene" => GameData.Scenes?.Lines, "avatar" => GameData.Avatars?.Lines,
                _ => null
            };
            if (source != null) Suggest(cell, input, source, field.Name == "avatar");
        }

        private void Suggest(StackPanel cell, TextBox input, IEnumerable<string> source, bool avatar)
        {
            var matches = new ListBox { MaxHeight = 128, Visibility = Visibility.Collapsed };
            cell.Children.Add(matches);
            input.ToolTip = S.SearchId;
            input.TextChanged += (_, _) =>
            {
                string key = input.Text.Trim();
                matches.Visibility = Visibility.Collapsed;
                if (key.Length == 0 || uint.TryParse(key, out _)) return;
                matches.ItemsSource = source.Where(x => x.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0).Take(30).ToArray();
                matches.Visibility = Show(matches.Items.Count != 0);
            };
            matches.SelectionChanged += (_, _) =>
            {
                if (matches.SelectedItem is not string line || !ItemMap.TryToId(line, out int id)) return;
                input.Text = (avatar ? TeamActions.FullId(id) : id).ToString();
                matches.Visibility = Visibility.Collapsed;
            };
        }

        private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

        private void RefreshPreview(bool publish = false)
        {
            var invocation = Manual || SelectedCommand != null
                ? ShenInvocation.Create(Client, player.Text, raw.Text, SelectedCommand, inputs.Select(read => read()).ToArray())
                : null;
            prepare.IsEnabled = invocation != null;
            if (!IsVisible || !session.IsCurrent(owner.PlayerSession)) return;
            if (!publish && (draft == null || owner.CurrentPreview != draft)) return;
            draft = owner.PreviewInvocation(invocation);
        }
    }
}
