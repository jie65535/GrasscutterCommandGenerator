// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GrasscutterTools.Core.Storage;

namespace GrasscutterTools.Modern
{
    internal partial class ConnectionCenter
    {
        private enum Entry { Local, Manual, Recent }
        private Entry entry;
        private bool switching;
        private string suggestedFolder;
        internal PluginGuide Local => (PluginGuide)LocalSlot.Content;

        private void InitializeEntry()
        {
            entry = vault.Accounts.Count > 0 ? Entry.Recent : Entry.Local;
            ChooseLocal.Click += (_, _) => OpenGuide();
            ChooseManual.Click += (_, _) => ShowManual();
            CancelRequest.Click += (_, _) => request?.Cancel();
            SwitchServer.Click += (_, _) =>
            {
                switching = !switching;
                if (switching && entry == Entry.Recent)
                    entry = string.IsNullOrEmpty(Active.LocalRoot) ? Entry.Manual : Entry.Local;
                RefreshEntry();
                FormScroll.ScrollToTop();
            };
            Reconnect.Click += async (_, _) =>
            {
                if (request != null || vault.Accounts.Count == 0) return;
                LoadProfile(vault.Accounts[0]);
                await Submit(false);
            };
            LocalSlot.IsVisibleChanged += async (_, _) =>
            {
                if (!LocalSlot.IsVisible) return;
                // Home and file drops supply an explicit directory during navigation.
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                if (closed || !LocalSlot.IsVisible || request != null) return;
                if (NeedsGuide) SuggestDirectory();
                else Local.ResumeWatching();
            };
            Setup.PreviewDragLeave += (_, _) => DropHighlight.Visibility = Visibility.Collapsed;
            Setup.PreviewDragOver += (_, e) =>
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                PluginGuide.DragFolder(Setup, e);
                if (!CanSelectFolder) e.Effects = DragDropEffects.None;
                DropHighlight.Visibility = Show(e.Effects == DragDropEffects.Copy);
            };
            Setup.PreviewDrop += async (_, e) =>
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                DropHighlight.Visibility = Visibility.Collapsed;
                e.Handled = true;
                if (PluginGuide.DroppedPath(e) is string root) await SelectFolder(root);
            };
        }

        private bool NeedsGuide => Local == null || suggestedFolder != Properties.Settings.Default.ServerFolder;
        private bool CanSelectFolder => !closed && request == null && Local?.Body.IsEnabled != false;

        internal async Task SelectFolder(string path)
        {
            if (!CanSelectFolder) return;
            ShowLocal();
            await Local.ScanSelection(path);
        }

        private void ShowManual(ServerProfile profile = null)
        {
            if (request != null) return;
            if (profile != null) LoadProfile(profile);
            else Notice("");
            switching = Connected;
            entry = Entry.Manual;
            RefreshEntry();
            FormScroll.ScrollToTop();
            Address.Focus();
        }

        internal async void RevealTarget()
        {
            if (request != null) return;
            if (Active?.Family == ServerFamily.OpenShen && !string.IsNullOrEmpty(Active.LocalRoot))
            {
                if (!CanSelectFolder) return;
                var current = Active;
                ShowLocal();
                var guide = Local;
                await guide.Scan(current.LocalRoot);
                if (closed || Active != current || !guide.Target.IsVisible) return;
                guide.Target.Text = current.Uid.ToString();
                guide.Target.Focus();
                guide.Target.SelectAll();
                return;
            }
            ShowManual();
            PlayerId.BringIntoView();
            PlayerId.Focus();
        }

        internal void FocusEntry()
        {
            if (ManualCard.IsVisible) Address.Focus();
            else if (LastCard.IsVisible) Reconnect.Focus();
            else if (SessionBar.IsVisible) SwitchServer.Focus();
            else if (Local?.Target.IsVisible == true) Local.Target.Focus();
            else if (Local?.SelectRoot.IsVisible == true) Local.SelectRoot.Focus();
            else Local?.ChangeRoot.Focus();
        }

        private void ShowLocal()
        {
            if (InTool) CloseTool();
            switching = Connected;
            entry = Entry.Local;
            Notice("");
            if (NeedsGuide) CreateGuide();
            RefreshEntry();
            FormScroll.ScrollToTop();
        }

        private void CreateGuide()
        {
            Local?.Dispose();
            suggestedFolder = Properties.Settings.Default.ServerFolder;
            LocalSlot.Content = new PluginGuide(Family.ToString(), host =>
            {
                var family = Local.IsOpenShen ? ServerFamily.OpenShen : Grpc ? ServerFamily.Grasscutter : Family;
                ShowManual(new ServerProfile { Family = family, Address = host });
            }, async profile =>
            {
                if (closed || request != null || !LocalSlot.IsVisible) return;
                LoadProfile(profile);
                if (IsActiveDraft)
                {
                    switching = false;
                    RefreshEntry();
                }
                else await Submit(false);
            })
            {
                LastUid = root => vault.Accounts.FirstOrDefault(p => p.Family == ServerFamily.OpenShen &&
                    p.Uid > 0 && ServerDirectory.Same(p.LocalRoot, root))?.Uid
            };
        }

        internal void OpenGuide(PluginGuide.Inspection shortcut = null, bool ready = false)
        {
            if (!CanSelectFolder) return;
            bool suggest = NeedsGuide;
            ShowLocal();
            if (shortcut != null && ServerDirectory.Same(ServerDirectory.Current.Root, shortcut.Root))
                _ = Local.FromHome(shortcut, ready);
            else if (suggest) SuggestDirectory();
        }

        private void SuggestDirectory()
        {
            if (NeedsGuide) CreateGuide();
            var location = ServerDirectory.Current;
            if (location.Root != null) _ = Local.Scan(location.Root);
            else if (location.Candidates.Length > 1) Local.OfferServers(location.Candidates);
            else if (location.Manual)
            {
                Local.Suggest(suggestedFolder);
                Local.DetectedMissing();
            }
            else if (vault.Accounts.FirstOrDefault(p => !string.IsNullOrEmpty(p.LocalRoot)) is { } last)
                _ = Local.Scan(last.LocalRoot);
        }

        private void RefreshEntry()
        {
            bool connected = Active != null && Connected;
            bool editing = !connected || switching;
            bool recent = editing && entry == Entry.Recent;
            SwitchServer.Content = switching ? UiText.Common.Cancel : UiText.Connection.SwitchServer;
            LastCard.Visibility = Show(recent);
            ChooseLocal.Visibility = Show(editing && entry != Entry.Local);
            LocalSlot.Visibility = Show(editing && entry == Entry.Local);
            ChooseManual.Visibility = Show(editing && entry != Entry.Manual);
            ManualCard.Visibility = ManualHelp.Visibility = Show(editing && entry == Entry.Manual);
            if (Saved.Children.Count != 0) Saved.Children[0].Visibility = Show(!recent);
            RecentCard.Visibility = Show(editing && Saved.Children.Count > (recent ? 1 : 0));
            Utilities.Visibility = Show(connected ? Active.Family != ServerFamily.OpenShen : entry == Entry.Manual && !Grpc);
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            Status.Visibility = Show(ManualCard.Visibility != Visibility.Visible && Feedback.Visibility == Visibility.Visible);
            CancelRequest.Visibility = Show(request != null);
        }

        private void SetRequestBusy(bool busy)
        {
            SessionBar.IsEnabled = Inputs.IsEnabled = RecentCard.IsEnabled = LastCard.IsEnabled =
                ChooseLocal.IsEnabled = LocalSlot.IsEnabled = ChooseManual.IsEnabled = Trouble.IsEnabled = Utilities.IsEnabled = !busy;
            RefreshStatus();
        }
    }
}
