// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal sealed class UpdateWindow : Window
    {
        private readonly PageHome home;
        private readonly TextBlock status = new() { FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock notes = new() { TextWrapping = TextWrapping.Wrap, LineHeight = 23 };
        private readonly WrapPanel actions = new() { HorizontalAlignment = HorizontalAlignment.Right };
        private readonly ProgressBar progress = new() { Minimum = 0, Maximum = 100, Height = 6, Margin = new Thickness(0, 8, 0, 6) };
        private readonly CancellationTokenSource lifetime = new();
        private bool closed;
        internal bool RestartRequested { get; private set; }

        internal UpdateWindow(PageHome home, Workbench owner, ReleaseDownload announcement)
        {
            Language = System.Windows.Markup.XmlLanguage.GetLanguage(Localization.LocalizationService.Language.IetfLanguageTag);
            this.home = home;
            Title = UiText.Settings.SoftwareUpdate;
            Width = Math.Min(548, SystemParameters.WorkArea.Width);
            Height = Math.Min(385, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(Width, 365);
            MinHeight = Math.Min(Height, 270);
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = owner?.FontFamily ?? new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 14;
            if (owner != null)
            {
                Resources.MergedDictionaries.Add(owner.Resources);
                SetResourceReference(BackgroundProperty, "Paper");
                SetResourceReference(ForegroundProperty, "Ink");
            }
            var panel = new DockPanel { Margin = new Thickness(22, 18, 22, 16) };
            Content = panel;
            var version = new TextBlock { Text = "Grasscutter Tools  ·  v" + Common.AppVersion.ToString(3),
                Margin = new Thickness(0, 0, 0, 8), Opacity = .8 };
            DockPanel.SetDock(version, Dock.Top);
            DockPanel.SetDock(status, Dock.Top);
            DockPanel.SetDock(actions, Dock.Bottom);
            DockPanel.SetDock(progress, Dock.Bottom);
            panel.Children.Add(version);
            panel.Children.Add(status);
            panel.Children.Add(actions);
            panel.Children.Add(progress);
            panel.Children.Add(new ScrollViewer
            {
                Content = notes, Margin = new Thickness(0, 14, 0, 10), VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            Loaded += async (_, _) =>
            {
                if (UpdateInstall.Pending != null || home.Updates.Downloading ||
                    announcement != null && home.Updates.Failure != null) ShowTransfer();
                else if (announcement != null) Present(announcement);
                else await Check();
            };
            Closed += (_, _) =>
            {
                closed = true;
                home.Updates.Changed -= RefreshTransfer;
                lifetime.Cancel();
                lifetime.Dispose();
            };
        }

        private void Display(string headline, string body, bool busy = false)
        {
            status.Text = headline;
            notes.Text = body;
            progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            progress.IsIndeterminate = busy;
            actions.Children.Clear();
        }

        private void Button(string text, Action click, bool primary = false, bool cancel = false)
        {
            var button = new Button
            {
                Content = text, MinWidth = 80, MinHeight = 34, Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(5, 5, 0, 0), IsCancel = cancel
            };
            if (primary && TryFindResource("PrimaryAction") is Style style) button.Style = style;
            button.Click += (_, _) => click();
            actions.Children.Add(button);
        }

        private void Dismiss() => Button(UiText.Common.Close, Close, cancel: true);

        private void ReleasePages(bool includeMirror = true)
        {
            Button("GitHub", () => UIUtil.OpenURL(ReleaseDownload.ReleasePage));
            if (includeMirror) Button("Gitee", () => UIUtil.OpenURL(ReleaseDownload.MirrorPage));
        }

        private async Task Check()
        {
            Display(UiText.Settings.CheckingForUpdates, "", true);
            Dismiss();
            try
            {
                var release = await ReleaseDownload.CheckAsync(lifetime.Token);
                if (!closed) Present(release);
            }
            catch (Exception ex)
            {
                if (closed) return;
                Logger.W(nameof(UpdateWindow), "Release check failed", ex);
                Display(ex is TimeoutException
                        ? UiText.Settings.UpdateCheckTimedOut
                        : UiText.Settings.CouldNotCheckForUpdates,
                    UiText.Settings.TryAgainLaterOrVisitGitHubOr);
                ReleasePages();
                Dismiss();
                Button(UiText.Settings.Retry, async () => await Check(), true);
            }
        }

        private void Present(ReleaseDownload release)
        {
            if (release.Version > Common.AppVersion || release.FromMirror && home.Updates.Available != null)
                release = home.Updates.Offer(release);
            if (release.Version <= Common.AppVersion)
            {
                // A lagging mirror must not clear an update already found on GitHub.
                if (!release.FromMirror) home.Updates.Offer(null);
                Display(release.FromMirror ? UiText.Settings.NoUpdateOnMirror :
                    UiText.Settings.YouReUpToDate,
                    (release.FromMirror
                        ? "Gitee  ·  v" + release.Version + "\n" + UiText.Settings.GitHubWasUnavailableTheMirrorMayBe
                        : UiText.Settings.LatestStableRelease + "  v" + release.Version) +
                    (release.Version.ToString() == Common.AppVersion.ToString(3) ? "\n\n" + release.Notes.Trim() : ""));
                ReleasePages(release.FromMirror);
                Dismiss();
                return;
            }
            string title = UiText.Settings.UpdateAvailable + "  v" + release.Version;
            Display(title, release.Notes.Trim());
            if (!release.CanDownload)
            {
                string notice = release.FromMirror
                    ? UiText.Settings.AnnouncementFromTheGiteeMirrorVisitReleases
                    : UiText.Settings.ThisVersionCannotBeVerifiedInThe;
                notes.Text = notice + "\n\n" + notes.Text;
                ReleasePages();
            }
            SkipButton(release);
            Button(UiText.Settings.Later, Close, cancel: true);
            if (release.CanDownload)
                Button(UiText.Settings.DownloadUpdate + $"  ·  {release.Size / 1048576d:0.0} MiB",
                    () => StartDownload(release), true);
        }

        private void SkipButton(ReleaseDownload release) =>
            Button(UiText.Settings.SkipVersion, () =>
            {
                Close();
                home.Updates.Skip(release);
            });

        private void StartDownload(ReleaseDownload release)
        {
            _ = home.Updates.Download(release);
            Close();
        }

        private void ShowTransfer()
        {
            var session = home.Updates;
            if (session.Downloading)
            {
                Display(TransferTitle, session.Available.Notes, true);
                progress.IsIndeterminate = false;
                progress.Value = session.Percent;
                SkipButton(session.Available);
                Button(UiText.Settings.CancelDownload, () => { Close(); session.Cancel(); });
                Button(UiText.Settings.ContinueInBackground, Close, true, true);
                session.Changed += RefreshTransfer;
            }
            else if (session.Failure is Exception ex)
            {
                Display(ex is TimeoutException ? UiText.Settings.DownloadTimedOut : UiText.Settings.UpdateNotCompleted,
                    ex is UnauthorizedAccessException
                    ? UiText.Settings.ThisFolderIsnTWritableDownloadThe
                    : UiText.Settings.DownloadOrVerificationFailedYourCurrentVersion);
                ReleasePages();
                Dismiss();
                Button(UiText.Settings.Retry, () => StartDownload(session.Available), true);
            }
            else if (UpdateInstall.Pending != null) Ready(UpdateInstall.Pending);
            else Close();
        }

        private string TransferTitle => $"v{home.Updates.Available.Version}  ·  {home.Updates.Label}";

        private void RefreshTransfer()
        {
            if (closed) return;
            if (home.Updates.Downloading)
            {
                progress.Value = home.Updates.Percent;
                status.Text = TransferTitle;
                return;
            }
            home.Updates.Changed -= RefreshTransfer;
            ShowTransfer();
        }

        private void Ready(UpdateInstall update)
        {
            update.Schedule(false);
            Display("v" + update.Release.Version + "  ·  " + UiText.Settings.Verified,
                UiText.Settings.TheUpdateWillInstallOnExitA);
            SkipButton(update.Release);
            Button(UiText.Settings.CancelUpdate, () =>
            {
                home.Updates.Cancel();
                Close();
            });
            Button(UiText.Settings.InstallOnExit, Close, cancel: true);
            Button(UiText.Settings.RestartNow, () =>
            {
                RestartRequested = true;
                update.Schedule(true);
                Close();
            }, true);
        }
    }
}
