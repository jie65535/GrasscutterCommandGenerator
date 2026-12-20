// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void AddServerFolder(StackPanel body)
        {
            var field = new TextBox { MinHeight = 35, Margin = new Thickness(0, 0, 6, 0), AllowDrop = true };
            var browse = new Button { MinHeight = 35 };
            var apply = new Button { Content = UiText.Help.Check, Margin = new Thickness(6, 0, 0, 0), MinHeight = 35 };
            AutomationProperties.SetAutomationId(field, "ServerFolder");
            AutomationProperties.SetAutomationId(apply, "ApplyServerFolder");
            var note = PreferenceNote("");
            var links = new StackPanel { Orientation = Orientation.Horizontal };
            var open = PreferenceLink("OpenServerFolder", UiText.Help.OpenFolder, () => ServerPaths.Reveal(ServerDirectory.Current.Root));
            var configure = PreferenceLink("ConfigureServer", UiText.Settings.ConfigureServer, () => ShowServerSettings());
            var auto = PreferenceLink("ServerAuto", UiText.Settings.FindServer, () =>
            {
                Settings.Default.ServerFolder = "";
                Refresh();
            });
            links.Children.Add(configure);
            links.Children.Add(open);
            links.Children.Add(auto);
            body.Children.Add(PreferencePair(new TextBlock { Text = UiText.Settings.ServerFolder }, links));
            var bar = new DockPanel();
            DockPanel.SetDock(browse, Dock.Right);
            DockPanel.SetDock(apply, Dock.Right);
            bar.Children.Add(apply);
            bar.Children.Add(browse);
            bar.Children.Add(field);
            body.Children.Add(bar);
            body.Children.Add(note);

            string shown = "";
            void Refresh()
            {
                var location = ServerDirectory.Current;
                apply.Tag = null;
                shown = location.Root ?? Settings.Default.ServerFolder;
                field.Text = shown;
                field.ToolTip = shown;
                configure.IsEnabled = open.IsEnabled = true;
                field.CaretIndex = shown.Length;
                apply.Visibility = Visibility.Collapsed;
                note.Text = location.Manual && location.Root == null ? UiText.Settings.FolderMissing :
                    location.Candidates.Length > 1 ? UiText.Settings.MultipleServers :
                    location.Root == null ? UiText.Settings.ServerHint :
                    (location.Manual ? "" : UiText.Settings.DetectedServer + "   ·   ") + UiText.Settings.FolderUsed;
                open.Visibility = VisibleIf(location.Root != null);
                configure.Visibility = VisibleIf(!location.IsShen && location.Root != null &&
                    File.Exists(Path.Combine(location.Root, "config.json")));
                if (location.Candidates.Length > 1) Offer(location);
                if (location.Suggestion != null)
                {
                    note.Text = UiText.Settings.FolderMoved(location.Suggestion);
                    apply.Content = UiText.Settings.UseFolder;
                    apply.Tag = location.Suggestion;
                    apply.Visibility = Visibility.Visible;
                }
            }

            void Offer(ServerDirectory location)
            {
                string[] candidates = location.Candidates;
                if (candidates.Length < 2) return;
                field.ToolTip = string.Join("\n", candidates);
                apply.Content = UiText.Settings.ChooseServer;
                apply.Visibility = Visibility.Visible;
                apply.Tag = candidates;
            }

            void Choose(string path)
            {
                var match = ServerDirectory.Select(path);
                if (match.Root == null)
                {
                    note.Text = match.Candidates.Length > 1 ? UiText.Settings.MultipleServers : UiText.Settings.FolderMissing;
                    Offer(match);
                    return;
                }
                Settings.Default.ServerFolder = match.Root;
                Refresh();
            }

            field.TextChanged += (_, _) =>
            {
                apply.Tag = null;
                configure.IsEnabled = open.IsEnabled = field.Text == shown;
                apply.Content = UiText.Help.Check;
                apply.Visibility = field.Text == shown || string.IsNullOrWhiteSpace(field.Text)
                    ? Visibility.Collapsed : Visibility.Visible;
            };
            FolderInput.Attach(field, browse, null, UiText.Settings.ServerFolder, Choose);
            apply.Click += (_, _) =>
            {
                if (apply.Tag is string[] choices)
                    Menu(apply, choices.Select(Path.GetFileName).ToArray(), index => Choose(choices[index]), -1);
                else if (apply.Tag is string suggestion) Choose(suggestion);
                else Choose(FolderInput.PathText(field.Text));
            };
            field.PreviewDragOver += PluginGuide.DragFolder;
            field.PreviewDrop += (_, e) =>
            {
                e.Handled = true;
                if (PluginGuide.DroppedPath(e) is string root) Choose(root);
            };
            field.Loaded += (_, _) => Refresh();
            field.LostKeyboardFocus += (_, _) => { if (string.IsNullOrWhiteSpace(field.Text)) Refresh(); };
        }
    }
}
