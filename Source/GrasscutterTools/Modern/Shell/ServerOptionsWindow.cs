// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Game;
using Newtonsoft.Json.Linq;
using static GrasscutterTools.Core.Storage.ServerConfiguration;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void ShowServerSettings()
        {
            var server = ServerDirectory.Current;
            if (server.Root == null || server.IsShen) return;
            try
            {
                var config = new ServerConfiguration(Path.Combine(server.Root, "config.json"));
                if (!config.Supported) throw new InvalidDataException();
                var dialog = new ServerOptionsWindow(this, config);
                new WindowInteropHelper(dialog) { Owner = form.Handle };
                if (dialog.ShowDialog() == true) Notify(UiText.Settings.SavedRestart);
            }
            catch (Exception) { WorkbenchDialog.Ask(UiText.Settings.ConfigReadError, UiText.Settings.ConfigureServer); }
        }
    }

    internal sealed class ServerOptionsWindow : Window
    {
        private readonly ServerConfiguration config;
        private readonly StackPanel sections = new();
        private readonly TextBlock note = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly List<Action> collect = new();
        private bool changed, done;

        internal ServerOptionsWindow(Workbench owner, ServerConfiguration file)
        {
            config = file;
            Title = UiText.Settings.ConfigureServer;
            Language = owner.Language;
            Resources.MergedDictionaries.Add(owner.Resources);
            Width = Math.Min(610, SystemParameters.WorkArea.Width);
            Height = Math.Min(730, SystemParameters.WorkArea.Height);
            MinWidth = 430;
            MinHeight = 360;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontSize = 14;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            SetResourceReference(BackgroundProperty, "Paper");
            SetResourceReference(ForegroundProperty, "Ink");
            var panel = new DockPanel { Margin = new Thickness(18) };
            Content = panel;
            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(header);
            var location = ButtonFor(Path.GetFileName(Path.GetDirectoryName(file.FileName)) + "  /  config.json   ↗",
                () => ServerPaths.Reveal(file.FileName));
            location.ToolTip = file.FileName;
            location.HorizontalAlignment = HorizontalAlignment.Left;
            location.SetResourceReference(ForegroundProperty, "Accent");
            header.Children.Add(location);
            if (owner.OtherLocalServer(Path.GetDirectoryName(file.FileName)) != null)
                header.Children.Add(new TextBlock { Text = UiText.Settings.FolderMismatch, TextWrapping = TextWrapping.Wrap });
            header.Children.Add(new TextBlock { Text = UiText.Settings.ConfigScope, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 6, 4, 0) });
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(footer, Dock.Bottom);
            panel.Children.Add(footer);
            var save = ButtonFor(UiText.Common.Save, () => Finish(false));
            AutomationProperties.SetAutomationId(save, "SaveServerSettings");
            save.SetResourceReference(StyleProperty, "PrimaryAction");
            var cancel = ButtonFor(UiText.Common.Cancel, Close);
            cancel.IsCancel = true;
            var restore = ButtonFor(UiText.Settings.BackupRestore, () => Finish(true));
            restore.Visibility = File.Exists(ServerFileHistory.Backup(file.FileName)) ? Visibility.Visible : Visibility.Collapsed;
            restore.HorizontalAlignment = HorizontalAlignment.Left;
            foreach (var item in new[] { save, cancel })
            {
                DockPanel.SetDock(item, Dock.Right);
                item.Margin = new Thickness(8, 0, 0, 0);
                footer.Children.Add(item);
            }
            footer.Children.Add(note);
            panel.Children.Add(new ScrollViewer { Content = sections, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            Build();
            sections.Children.Add(restore);
            Closing += (_, e) => e.Cancel = !done && changed && !Confirm(UiText.Settings.DiscardChanges);
            Closed += (_, _) => Resources.MergedDictionaries.Remove(owner.Resources);
        }

        private static Button ButtonFor(string title, Action click)
        {
            var button = new Button { Content = title, MinHeight = 32, Padding = new Thickness(10, 5, 10, 5) };
            button.Click += (_, _) => click();
            return button;
        }

        private bool Confirm(string text) => WorkbenchDialog.Ask(this, text, Title, MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

        private void Finish(bool restore)
        {
            try
            {
                if (!config.Unchanged()) { note.Text = UiText.Settings.ExternalChange; return; }
                if (restore)
                {
                    if (changed && !Confirm(UiText.Settings.DiscardChanges)) return;
                    if (!Confirm(UiText.Settings.RestoreConfirm(config.FileName))) return;
                    config.Restore();
                }
                else
                {
                    foreach (var apply in collect) apply();
                    if (config.Dirty) config.Save();
                }
                done = true;
                DialogResult = restore || config.Dirty;
            }
            catch (FormatException) { note.Text = UiText.Settings.PositiveValue; }
            catch (Exception) { note.Text = restore ? UiText.Settings.RestoreFailed : UiText.Settings.ConfigWriteError; }
        }

        private void Section(string title, Action<StackPanel> fill, bool expanded = false)
        {
            var body = new StackPanel();
            fill(body);
            if (body.Children.Count == 0) return;
            var box = new Border { Padding = new Thickness(12), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 6, 10) };
            box.SetResourceReference(BackgroundProperty, "Card");
            box.Child = new Expander { Header = title, Content = body, IsExpanded = expanded || sections.Children.Count == 0 };
            sections.Children.Add(box);
        }

        private void Build()
        {
            Section(UiText.Settings.GameRules, panel =>
            {
                Field(panel, Options + "staminaUsage", UiText.Settings.UseStamina);
                Field(panel, Options + "energyUsage", UiText.Settings.UseEnergy);
                Field(panel, Options + "resinOptions.resinUsage", UiText.Settings.UseResin);
                Field(panel, Options + "resinOptions.cap", UiText.Settings.ResinCap);
                Field(panel, Options + "resinOptions.rechargeTime", UiText.Settings.ResinTime);
                Field(panel, Join + "welcomeMessage", UiText.Settings.ServerWelcome, true);
            }, true);
            Section(UiText.Settings.WelcomeMail, panel =>
            {
                Field(panel, Mail + "title", UiText.Settings.MailSubject);
                Field(panel, Mail + "sender", UiText.Settings.MailSender);
                Field(panel, Mail + "content", UiText.Settings.MailBody, true);
                if (config[Attachments] is JArray items && items.All(x => x is JObject &&
                    x["itemId"]?.Type == JTokenType.Integer && x["itemCount"]?.Type == JTokenType.Integer))
                    MailEditor(panel, items);
            });
            Section(UiText.Settings.ServerIdentity, panel =>
            {
                Field(panel, AutoCreate, UiText.Settings.AutoAccount);
                Field(panel, Account + "nickName", UiText.Settings.ConsoleName);
                Field(panel, Account + "signature", UiText.Settings.ConsoleSignature);
                if (config[Account + "avatarId"] is JToken id)
                {
                    int selected = (int)id;
                    var avatar = new TextBlock();
                    void Show() => avatar.Text = UiText.Settings.ConsoleAvatar + "   ·   " +
                        GameData.Avatars[QuickCommands.AvatarCatalogId(selected)] + "   " + selected;
                    Show();
                    panel.Children.Add(avatar);
                    Picker(panel, UiText.Settings.ConsoleAvatar, GameData.Avatars.Lines, value => { selected = QuickCommands.AvatarId(value); Show(); changed = true; });
                    collect.Add(() => config[Account + "avatarId"] = selected);
                }
            });
        }

        private void Field(StackPanel panel, string key, string title, bool multi = false)
        {
            var token = config[key];
            if (token == null) return;
            if (token.Type == JTokenType.Boolean)
            {
                var toggle = new CheckBox { Content = title, IsChecked = (bool)token, Margin = new Thickness(2, 9, 0, 4) };
                toggle.Click += (_, _) => changed = true;
                panel.Children.Add(toggle);
                collect.Add(() => config[key] = toggle.IsChecked == true);
                return;
            }
            var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var input = new TextBox { Text = token.ToString(), MinHeight = multi ? 64 : 32,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
            AutomationProperties.SetName(input, title);
            AutomationProperties.SetAutomationId(input, key);
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 2) };
            if (token.Type == JTokenType.Integer)
            {
                DockPanel.SetDock(input, Dock.Right);
                input.Width = 94;
                row.Children.Add(input);
                row.Children.Add(label);
            }
            else
            {
                DockPanel.SetDock(label, Dock.Top);
                label.Margin = new Thickness(0, 0, 0, 4);
                row.Children.Add(label);
                row.Children.Add(input);
            }
            panel.Children.Add(row);
            bool touched = false;
            input.TextChanged += (_, _) => touched = changed = true;
            collect.Add(() =>
            {
                if (!touched) return;
                if (token.Type == JTokenType.Integer) config[key] = Number(input);
                else config[key] = input.Text;
            });
        }

        private static int Number(TextBox input)
        {
            if (int.TryParse(input.Text, out int n) && n > 0) return n;
            input.BringIntoView();
            input.Focus();
            throw new FormatException();
        }

        private void MailEditor(StackPanel panel, JArray items)
        {
            panel.Children.Add(new TextBlock { Text = UiText.Settings.MailItems, Margin = new Thickness(0, 8, 0, 4) });
            var rows = new StackPanel();
            panel.Children.Add(rows);
            var amounts = new Dictionary<JToken, TextBox>();
            void Add(JToken entry)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var count = new TextBox { Text = entry["itemCount"].ToString(), Width = 82, ToolTip = UiText.Common.Quantity };
                count.TextChanged += (_, _) => changed = true;
                amounts.Add(entry, count);
                var remove = ButtonFor(UiText.Common.Delete, () =>
                {
                    rows.Children.Remove(row);
                    amounts.Remove(entry);
                    entry.Remove();
                    changed = true;
                });
                DockPanel.SetDock(remove, Dock.Right);
                DockPanel.SetDock(count, Dock.Right);
                row.Children.Add(remove);
                row.Children.Add(count);
                row.Children.Add(new TextBlock { Text = StudioItems.Name((int)entry["itemId"]) + "  ·  " + entry["itemId"],
                    VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                rows.Children.Add(row);
            }
            foreach (var item in items) Add(item);
            Picker(panel, UiText.Settings.AddItem, StudioItems.Lines(), value =>
            {
                var item = new JObject { ["itemId"] = value, ["itemCount"] = 1, ["itemLevel"] = 1 };
                items.Add(item);
                Add(item);
                changed = true;
                amounts[item].Focus();
                amounts[item].SelectAll();
            });
            collect.Add(() =>
            {
                foreach (var pair in amounts) pair.Key["itemCount"] = Number(pair.Value);
                config[Attachments] = items;
            });
        }

        private static void Picker(StackPanel panel, string title, IEnumerable<string> lines, Action<int> select)
        {
            var search = new TextBox { MinHeight = 32, Margin = new Thickness(0, 6, 0, 4) };
            AutomationProperties.SetName(search, title);
            TextField.SetHint(search, title + "  ·  " + UiText.Editors.NameOrID);
            var list = new ListBox { MaxHeight = 155, Visibility = Visibility.Collapsed };
            list.SetResourceReference(BackgroundProperty, "Paper");
            list.SetResourceReference(ForegroundProperty, "Ink");
            search.TextChanged += (_, _) =>
            {
                var query = search.Text.Trim();
                list.ItemsSource = query.Length == 0 ? null : lines.Where(x =>
                    x.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).Take(60).ToArray();
                list.Visibility = list.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            };
            list.SelectionChanged += (_, _) =>
            {
                if (list.SelectedItem is not string line) return;
                search.Clear();
                select(ItemMap.ToId(line));
            };
            panel.Children.Add(search);
            panel.Children.Add(list);
        }
    }
}
