// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.OpenCommand;

namespace GrasscutterTools.Modern
{
    internal partial class PluginGuide
    {
        private readonly Func<ServerProfile, Task> login;
        private CancellationTokenSource watcher;
        private bool disposed;
        private int scanId;
        private string[] candidates;

        internal bool IsOpenShen => Shen;
        internal Func<string, uint?> LastUid { get; set; }

        internal void RestoreDraft(PluginGuide previous)
        {
            if (previous.candidates != null)
            {
                Suggest(previous.Folder.Text);
                OfferServers(previous.candidates);
            }
            else if (previous.report.Root != null)
            {
                _ = Scan(previous.report.Root, watch: false);
                Target.Text = previous.Target.Text;
            }
            else Suggest(previous.Folder.Text);
            Options.IsExpanded = previous.Options.IsExpanded;
        }

        internal void Suggest(string root)
        {
            Folder.Text = root;
            Folder.CaretIndex = root.Length;
        }

        internal static string DroppedPath(DragEventArgs e) =>
            e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files ? files[0] : null;

        internal static void DragFolder(object sender, DragEventArgs e)
        {
            e.Effects = DroppedPath(e) == null ? DragDropEffects.None : DragDropEffects.Copy;
            e.Handled = true;
        }

        internal void DetectedMissing()
        {
            Detected.Text = UiText.Settings.FolderMissing;
            Detected.Visibility = Visibility.Visible;
        }

        internal void OfferServers(string[] paths)
        {
            candidates = paths;
            Detected.Text = UiText.Settings.MultipleServers;
            Detected.Visibility = Visibility.Visible;
            Choices.Children.Clear();
            foreach (var path in paths)
            {
                var choice = new Button { Content = Path.GetFileName(path), ToolTip = path, Margin = new Thickness(0,8,8,0) };
                choice.SetResourceReference(BackgroundProperty, "Paper");
                choice.SetResourceReference(ForegroundProperty, "Accent");
                choice.Click += async (_, _) => await Scan(path);
                Choices.Children.Add(choice);
            }
        }

        internal async Task ScanSelection(string path)
        {
            var selection = Core.Storage.ServerDirectory.Select(path);
            if (selection.Candidates.Length > 1)
            {
                Folder.Text = path;
                OfferServers(selection.Candidates);
                return;
            }
            await Scan(selection.Root ?? path);
        }

        private void SetBusy(bool busy)
        {
            Body.IsEnabled = !busy;
        }

        internal static string ActionName(Inspection plan) =>
            plan.CanEnable ? UiText.Help.EnableTheBuiltInAdminService :
            plan.CanInstall ? UiText.Help.LocalInstall + " " + BundledVersion :
            plan.CanUpgrade ? UiText.Help.LocalUpdate + " " + BundledVersion : UiText.Help.LocalCreate;

        private async Task PrepareServer((string path, string version, string hash)? candidate = null)
        {
            var plan = report;
            if (!plan.CanPrepare || disposed) return;
            string change = plan.IsShen ? UiText.Help.LocalShenPlan :
                (plan.MissingConfig ? UiText.Help.LocalCreateNote : UiText.Help.LocalKeep) +
                (plan.CanUpgrade ? "\n" + UiText.Help.LocalBackup : "");
            string destination = plan.IsShen ? Path.Combine(plan.Root, "open-shen.toml") : "";
            if (plan.CanInstall || plan.CanUpgrade)
                destination = plan.Installed ?? Path.Combine(plan.PluginDirectory, InstalledName);
            if (plan.MissingConfig)
                destination += (destination.Length > 0 ? "\n" : "") + ConsoleFile(plan);
            string message = UiText.Help.LocalStop + "\n\n" + destination + "\n\n" + change;
            string title = ActionName(plan);
            if (candidate.HasValue)
            {
                title = "OpenCommand " + candidate.Value.version;
                message = candidate.Value.path + "\n" + UiText.Help.TypeCheckedOriginCannotBeVerifiedConfirm + "\n\n" + message;
            }
            if (WorkbenchDialog.Ask(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                != MessageBoxResult.Yes || disposed || plan != report) return;
            StopWatching();
            SetBusy(true);
            try
            {
                string backup = await Task.Run(() => ApplySetup(family, plan, candidate));
                if (disposed) return;
                await Scan(plan.Root);
                if (disposed) return;
                InstallStatus.Text = UiText.Help.LocalRestart;
                InstallStatus.ToolTip = backup;
            }
            catch (Exception)
            {
                if (!disposed)
                {
                    await Scan(plan.Root);
                    InstallStatus.Text = UiText.Help.LocalFailed;
                }
            }
            finally { SetBusy(false); }
        }

        private async Task ConnectLocal()
        {
            var plan = report;
            if (disposed || !IsEnabled || !Body.IsEnabled || login == null || !plan.CanLogin) return;
            uint uid = 0;
            if (plan.IsShen && (!uint.TryParse(Target.Text.Trim(), out uid) || uid == 0))
            {
                InstallStatus.Text = UiText.Connection.EnterTheUIDShownInTheGame;
                Target.Focus();
                return;
            }
            StopWatching();
            InstallStatus.Text = "";
            SetBusy(true);
            ServerProfile profile;
            try { profile = await Task.Run(() => LocalProfile(family, plan, uid)); }
            catch (Exception)
            {
                InstallStatus.Text = UiText.Help.LocalNoToken;
                return;
            }
            finally { SetBusy(false); }
            if (disposed || !IsVisible || report != plan) return;
            await login(profile);
            if (IsVisible && report == plan) ResumeWatching();
        }

        internal async Task FromHome(Inspection expected, bool ready)
        {
            await Scan(expected.Root, watch: false);
            if (disposed || !IsVisible || report.Root != expected.Root || report.Host != expected.Host ||
                report.Snapshot != expected.Snapshot || report.CanLogin != expected.CanLogin) return;
            if (report.CanLogin)
            {
                if (ready && !report.IsShen) await ConnectLocal();
                else
                {
                    if (report.IsShen) Target.Focus();
                    Watch(report);
                }
            }
            else if (report.CanPrepare && ActionName(expected) == ActionName(report)) await PrepareServer();
        }

        internal void ResumeWatching()
        {
            if (!disposed && Body.IsEnabled && report.CanLogin && watcher == null && Reachable.Text.Length == 0)
                Watch(report);
        }

        private void StopWatching()
        {
            watcher?.Cancel();
            watcher = null;
            Reachable.Text = "";
        }

        // Poll without credentials. For gRPC only check whether the local port is listening.
        internal static async Task<string> ProbeLocal(Inspection plan, CancellationToken cancel)
        {
            var uri = new Uri(plan.Host);
            if (!uri.IsLoopback) throw new InvalidDataException();
            if (plan.IsShen)
            {
                using var socket = new TcpClient(uri.HostNameType == UriHostNameType.IPv6
                    ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork);
                using var stop = cancel.Register(socket.Close);
                await socket.ConnectAsync(uri.DnsSafeHost, uri.Port);
                return UiText.Help.LocalListening;
            }
            var api = new OpenCommandAPI(plan.Host);
            await api.Ping(cancel);
            return (api.DetectedFamily?.ToString() ?? "OpenCommand") + "  ·  " + UiText.Help.LocalReady;
        }

        private async void Watch(Inspection plan)
        {
            using var source = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            watcher = source;
            var cancel = source.Token;
            Reachable.Text = UiText.Help.LocalWaiting;
            try
            {
                while (!cancel.IsCancellationRequested)
                {
                    try
                    {
                        var state = await ProbeLocal(plan, cancel);
                        if (!cancel.IsCancellationRequested) Reachable.Text = state;
                        return;
                    }
                    catch (Exception) when (!cancel.IsCancellationRequested)
                    {
                        Reachable.Text = UiText.Help.LocalRetry;
                        await Task.Delay(2500, cancel);
                    }
                }
            }
            catch (Exception) when (cancel.IsCancellationRequested) { }
            finally
            {
                if (watcher == source)
                {
                    watcher = null;
                    if (cancel.IsCancellationRequested) Reachable.Text = UiText.Help.LocalTimeout;
                }
            }
        }

        public void Dispose()
        {
            disposed = true;
            scanId++;
            StopWatching();
        }
    }
}
