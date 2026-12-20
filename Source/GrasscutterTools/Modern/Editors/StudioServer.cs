// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal string OtherLocalServer(string root)
        {
            var active = connections?.Active;
            if (connections?.Connected != true || string.IsNullOrEmpty(active?.LocalRoot) ||
                !Uri.TryCreate(active.Address, UriKind.Absolute, out var uri) || !uri.IsLoopback ||
                ServerDirectory.Same(root, active.LocalRoot)) return null;
            return active.LocalRoot;
        }

        internal bool UsesBundledTables(string root) => Family == ServerFamily.AstaPS &&
            CurrentSession != null && ServerDirectory.Same(root, connections?.Active?.LocalRoot);

        internal void ChooseServerFolder()
        {
            form.NavigateTo<PageSettings>();
            editor?.Reveal("ServerFolder");
        }

        internal (OpenCommandAPI api, string command) LocalReload(string root, string file)
        {
            if (CurrentSession is not OpenCommandAPI api || api.PlayerUid != 0 || !api.CanInvoke ||
                connections?.Connected != true || connections.Active is not { Console: true } profile ||
                !ServerDirectory.Same(root, profile.LocalRoot) || !ServerDirectory.Same(root, ServerDirectory.Current.Root) ||
                !Uri.TryCreate(api.Host, UriKind.Absolute, out var uri) || !uri.IsLoopback || api.Host != profile.Address ||
                api.DetectedFamily is not (ServerFamily.Grasscutter or ServerFamily.AstaPS) ||
                api.DetectedFamily != profile.Family) return default;
            var server = ServerDirectory.Resolve(root, root);
            var command = GameOperation.Reload(new OperationTarget(profile.Family, 0), server, file);
            if (command == null || !PluginGuide.MatchesEndpoint(profile.Family, root, api.Host)) return default;
            return (api, command);
        }
    }

    internal partial class PluginGuide
    {
        internal static bool MatchesEndpoint(ServerFamily family, string root, string host)
        {
            try
            {
                string file = Path.Combine(root, "config.json");
                ServerDirectory.RequireLocal(file, false);
                using var input = File.OpenRead(file);
                return input.Length <= 1048576 && InspectConfig(family.ToString(), input, root, out _) == host;
            }
            catch (Exception) { return false; }
        }
    }

    internal partial class StudioWindow
    {
        private Workbench workbench;
        internal Action Reopen;
        private string filePath, expectedFile;
        private Func<bool> dirty, unchanged;
        private Action<string> validate, read;
        private CommandOrigin savedSession;
        private string savedCommand;
        private bool reloading;
        private string restoring;

        private void InitializeServer(Workbench owner, UserControl tool)
        {
            workbench = owner;
            expectedFile = tool switch
            {
                GachaStudio => "Banners.json",
                ShopStudio => "Shop.json",
                DropStudio => "Drop.json",
                ActivityStudio => "ActivityConfig.json",
                TextStudio => "TextMap",
                _ => null
            };
            if (expectedFile == null) return;
            FileMore.ToolTip = UiText.Settings.FileActions;
            System.Windows.Automation.AutomationProperties.SetName(FileMore, UiText.Settings.FileActions);
            FileMore.Click += (_, _) => FileMenu();
            LocateFile.Click += (_, _) => ServerPaths.Reveal(filePath);
            ReloadData.Content = UiText.Settings.ReloadServer;
            ReloadData.Click += (_, _) => ApplySaved();
            ResolveFolder.Click += (_, _) => ChangeFolder();
            Loaded += (_, _) => RefreshServer();
            Activated += (_, _) => RefreshServer();
        }

        internal void Document(string file, Func<bool> modified = null, Func<bool> matches = null,
            Action<string> check = null, Action<string> reopen = null, bool saved = false)
        {
            bool restored = ServerDirectory.Same(file, restoring);
            restoring = null;
            saved |= restored;
            filePath = file;
            dirty = modified;
            unchanged = matches;
            validate = check;
            read = reopen;
            bool exists = !string.IsNullOrEmpty(file);
            LocateFile.Visibility = exists ? Visibility.Visible : Visibility.Collapsed;
            LocateFile.ToolTip = file;
            LocateFile.Content = new TextBlock { Text = (exists ? Path.GetFileName(file) : "") + "  ↗",
                TextTrimming = TextTrimming.CharacterEllipsis };
            FileMore.Visibility = exists && read != null ? Visibility.Visible : Visibility.Collapsed;
            savedCommand = null;
            savedSession = null;
            if (saved && exists)
            {
                var request = workbench.LocalReload(ServerRoot, file);
                savedCommand = request.command;
                savedSession = CommandOrigin.Bind(request.api);
            }
            RefreshServer();
            if (restored) WorkbenchDialog.Ask(this, UiText.Settings.RestoredFile, Title);
        }

        internal void RefreshServer()
        {
            if (expectedFile == null) return;
            string other = workbench.OtherLocalServer(ServerRoot);
            string note = null;
            string action = null;
            if (other != null)
            {
                note = UiText.Settings.FolderMismatch + "   " + ServerRoot;
                action = UiText.Settings.SwitchFolder;
            }
            else if (workbench.UsesBundledTables(ServerRoot) &&
                expectedFile is "ActivityConfig.json" or "Banners.json")
                note = UiText.Settings.BundledData;
            else if (string.IsNullOrEmpty(filePath))
            {
                note = location.Candidates.Length > 1 ? UiText.Settings.MultipleServers :
                    ServerRoot != null ? UiText.Settings.NoServerFile(expectedFile) :
                    location.Manual ? UiText.Settings.FolderMissing : UiText.Settings.ServerHint;
                if (ServerRoot == null) action = UiText.Settings.ChooseServer;
            }
            FileNotice.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
            FileHint.Text = note;
            ResolveFolder.Content = action;
            ResolveFolder.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
            ReloadData.Visibility = other == null && savedCommand != null && savedSession?.Matches(workbench.CurrentSession) == true
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool Confirm(string question) => WorkbenchDialog.Ask(this, question, Title,
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

        private void ChangeFolder()
        {
            string target = workbench.OtherLocalServer(ServerRoot);
            if (target == null)
            {
                Close();
                if (!IsVisible) workbench.ChooseServerFolder();
                return;
            }
            if (!Confirm(UiText.Settings.SwitchTo(target)) || !ServerDirectory.Same(target, workbench.OtherLocalServer(ServerRoot))) return;
            if (ServerDirectory.Resolve(target, target).Root == null)
            {
                WorkbenchDialog.Ask(this, UiText.Settings.FolderMissing, Title);
                return;
            }
            Close();
            if (IsVisible || !ServerDirectory.Same(target, workbench.OtherLocalServer(ServerRoot))) return;
            Properties.Settings.Default.ServerFolder = target;
            Reopen?.Invoke();
        }

        private void FileMenu()
        {
            if (read == null || Body.Content is not UserControl { IsEnabled: true }) return;
            var menu = new ContextMenu { PlacementTarget = FileMore, Placement = PlacementMode.Bottom };
            string path = filePath;
            void Add(string label, bool restore)
            {
                var item = new MenuItem { Header = label };
                item.Click += (_, _) =>
                {
                    if (path != filePath || dirty() && !Confirm(UiText.Settings.DiscardChanges)) return;
                    if (restore)
                    {
                        if (!Confirm(UiText.Settings.RestoreConfirm(path))) return;
                        try { ServerFileHistory.Restore(path, unchanged, validate); }
                        catch (Exception) { WorkbenchDialog.Ask(this, UiText.Settings.RestoreFailed, Title); return; }
                    }
                    restoring = restore ? path : null;
                    read(path);
                };
                menu.Items.Add(item);
            }
            Add(UiText.Settings.ReopenFile, false);
            if (validate != null && File.Exists(ServerFileHistory.Backup(path))) Add(UiText.Settings.BackupRestore, true);
            menu.IsOpen = true;
        }

        internal static System.Threading.Tasks.Task<string> SendReload(OpenCommandAPI api, string command) =>
            api.Invoke(command.TrimStart('/'));

        private async void ApplySaved()
        {
            if (reloading || savedCommand == null || savedSession?.Matches(workbench.CurrentSession) != true) return;
            if (!Confirm(filePath + "\n\n" + (savedCommand == "/reload shop" ? UiText.Settings.ReloadShop : UiText.Settings.ReloadAll))) return;
            var request = workbench.LocalReload(ServerRoot, filePath);
            if (!IsVisible || request.command == null || request.command != savedCommand ||
                savedSession?.Matches(request.api) != true) return;
            try
            {
                if (dirty()) { WorkbenchDialog.Ask(this, UiText.Settings.SavedDirty, Title); return; }
                if (!unchanged()) { WorkbenchDialog.Ask(this, UiText.Settings.ExternalChange, Title); return; }
                reloading = true;
                ReloadData.IsEnabled = false;
                savedCommand = null;
                string reply = await SendReload(request.api, request.command);
                if (IsVisible) WorkbenchDialog.Ask(this, string.IsNullOrWhiteSpace(reply) ? UiText.Settings.ReloadUnknown : reply, Title);
            }
            catch (Exception) { if (IsVisible) WorkbenchDialog.Ask(this, UiText.Settings.ReloadUnknown, Title); }
            finally { reloading = false; ReloadData.IsEnabled = true; RefreshServer(); }
        }
    }
}
