// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private CancellationTokenSource homeCheck;
        private PluginGuide.Inspection homePlan;
        private bool homeReady;

        private void InitializeLocalCard()
        {
            LocalFolder.Content = UiText.Help.OpenFolder;
            LocalFolder.Click += (_, _) => ServerPaths.Reveal(homePlan?.Root);
            LocalAction.Click += (_, _) =>
            {
                var plan = homePlan;
                bool ready = homeReady;
                if (plan == null || CurrentSession != null) return;
                if (!ServerDirectory.Same(plan.Root, ServerDirectory.Current.Root)) { RefreshLocalCard(); return; }
                form.NavigateTo<PageOpenCommand>();
                connections?.OpenGuide(shortcut: plan, ready: ready);
            };
        }

        private void CancelLocalCard()
        {
            homeCheck?.Cancel();
            homeCheck = null;
            homePlan = null;
            homeReady = false;
            LocalCard.Visibility = Visibility.Collapsed;
        }

        // Probe only the local listener. Authentication and configuration require an explicit click.
        private async void RefreshLocalCard()
        {
            CancelLocalCard();
            if (current is not PageHome || CurrentSession != null || OnConnectionPage) return;
            using var check = new CancellationTokenSource();
            homeCheck = check;
            var token = check.Token;
            var family = Family.ToString();
            try
            {
                string saved = Properties.Settings.Default.ServerFolder;
                var plan = await Task.Run(() =>
                {
                    var folder = ServerDirectory.Resolve(saved, AppDomain.CurrentDomain.BaseDirectory);
                    token.ThrowIfCancellationRequested();
                    return folder.Root == null ? null : PluginGuide.Inspect(family, folder.Root);
                });
                if (token.IsCancellationRequested || plan == null) return;
                homePlan = plan;
                LocalCard.ToolTip = plan.Root;
                LocalTitle.Text = UiText.Settings.LocalInstance + "   ·   " + Path.GetFileName(plan.Root);
                string label = plan.IsShen ? "Open-Shen" : "OpenCommand " + plan.Version;
                LocalState.Text = plan.CanLogin ? label + "   ·   " + UiText.Help.LocalWaiting :
                    plan.CanEnable ? UiText.Help.LocalShenOff : plan.CanInstall ? UiText.Help.LocalMissing : UiText.Help.LocalMissingConfig;
                if (!plan.CanPrepare && !plan.CanLogin) LocalState.Text = plan.PluginNote ?? plan.Note;
                LocalAction.Content = plan.CanLogin || !plan.CanPrepare ? UiText.Help.Check : PluginGuide.ActionName(plan);
                LocalAction.ToolTip = plan.Host;
                LocalCard.Visibility = Visibility.Visible;
                if (!plan.CanLogin || !Uri.TryCreate(plan.Host, UriKind.Absolute, out var uri) || !uri.IsLoopback) return;
                check.CancelAfter(TimeSpan.FromMinutes(2));
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        string state = await PluginGuide.ProbeLocal(plan, token);
                        if (token.IsCancellationRequested) return;
                        LocalState.Text = label + "   ·   " + state;
                        LocalAction.Content = plan.IsShen ? UiText.Common.Connect : UiText.Help.LocalConsole;
                        homeReady = true;
                        return;
                    }
                    catch (Exception) when (!token.IsCancellationRequested) { await Task.Delay(3000, token); }
                }
            }
            catch (Exception) { }
            finally
            {
                if (homeCheck == check)
                {
                    homeCheck = null;
                    if (token.IsCancellationRequested) LocalState.Text = UiText.Help.LocalTimeout;
                }
            }
        }
    }
}
