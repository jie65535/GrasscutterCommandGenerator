// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Configuration;
using System.Threading;
using System.Threading.Tasks;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Properties
{
    internal sealed partial class Settings
    {
        [UserScopedSetting, DefaultSettingValue("0")]
        public int UpdateMode
        {
            get => (int)this[nameof(UpdateMode)];
            set => this[nameof(UpdateMode)] = value;
        }

        [UserScopedSetting, DefaultSettingValue("")]
        public string LastRunVersion
        {
            get => (string)this[nameof(LastRunVersion)];
            set => this[nameof(LastRunVersion)] = value;
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal enum UpdateMode { Automatic, Notify, Manual }

    // Owned by the main window's home page. Dialogs and replacement workbenches
    // observe the same transfer. Closing a view must never cancel it.
    internal sealed class UpdateSession : IDisposable
    {
        private readonly Func<CancellationToken, Task<ReleaseDownload>> query;
        private CancellationTokenSource checking, downloading;
        private bool disposed, automatic;
        internal event Action Changed;
        internal ReleaseDownload Available { get; private set; }
        internal Exception Failure { get; private set; }
        internal int Percent { get; private set; }
        internal bool Downloading => downloading != null;
        internal bool Updated { get; private set; }
        internal bool ShowBadge => Available != null || Updated;
        internal string Label => Downloading ? UiText.Settings.Downloading + "  " + Percent + "%" :
            UpdateInstall.Pending != null ? UiText.Settings.InstallOnExit + "  v" + Available?.Version :
            Failure != null ? UiText.Settings.UpdateNotCompleted :
            Available != null ? Resources.CheckToNewVersion :
            UiText.Settings.UpdatedTo + "  v" + Common.AppVersion.ToString(3);
        internal UpdateMode Mode => (UpdateMode)Settings.Default.UpdateMode switch
        {
            UpdateMode.Automatic => UpdateMode.Automatic,
            UpdateMode.Notify => UpdateMode.Notify,
            _ => UpdateMode.Manual
        };

        internal UpdateSession(Func<CancellationToken, Task<ReleaseDownload>> query = null) =>
            this.query = query ?? ReleaseDownload.CheckAsync;

        internal void SetMode(UpdateMode mode)
        {
            if (mode == Mode) return;
            Settings.Default.UpdateMode = (int)mode;
            if (mode == UpdateMode.Manual) checking?.Cancel();
            if (mode != UpdateMode.Automatic && automatic) Cancel();
            if (mode == UpdateMode.Manual && !Downloading && UpdateInstall.Pending == null)
                Available = null;
            Changed?.Invoke();
        }

        internal async Task Start()
        {
            Updated = Version.TryParse(Settings.Default.LastRunVersion, out var last) && last < Common.AppVersion;
            Settings.Default.LastRunVersion = Common.AppVersion.ToString();
            if (Updated) Changed?.Invoke();
            if (Mode == UpdateMode.Manual || disposed || checking != null || Downloading || UpdateInstall.Pending != null) return;
            using var check = checking = new CancellationTokenSource();
            try
            {
                var release = await query(check.Token);
                if (disposed || check.IsCancellationRequested || release.Version <= Common.AppVersion ||
                    Version.TryParse(Settings.Default.CheckedLastVersion, out var ignored) && ignored >= release.Version)
                    return;
                release = Offer(release);
                if (Mode == UpdateMode.Automatic && release.CanDownload)
                    await Download(release, true);
            }
            catch (Exception ex)
            {
                if (!check.IsCancellationRequested) Logger.W(nameof(UpdateSession), "Update check failed", ex);
            }
            finally { checking = null; }
        }

        internal void OpenDetails()
        {
            checking?.Cancel();
            Updated = false;
            Changed?.Invoke();
        }

        // The window, its buttons and the badge must refer to the same release.
        // An older mirror cannot supersede a newer announcement, and an equal
        // version must retain the digest we have already received from GitHub.
        internal ReleaseDownload Offer(ReleaseDownload release)
        {
            if (disposed || Downloading || UpdateInstall.Pending != null) return Available;
            if (release?.FromMirror == true && Available != null &&
                (Available.Version > release.Version || Available.Version == release.Version && Available.CanDownload))
                return Available;
            Available = release;
            Failure = null;
            Changed?.Invoke();
            return release;
        }

        internal void Skip(ReleaseDownload release)
        {
            if (disposed || release == null || release != Available) return;
            if (!Version.TryParse(Settings.Default.CheckedLastVersion, out var previous) || previous < release.Version)
                Settings.Default.CheckedLastVersion = release.Version.ToString();
            Available = null;
            Cancel();
        }

        internal async Task Download(ReleaseDownload release, bool inBackground = false)
        {
            if (disposed || Downloading || UpdateInstall.Pending != null || !release.CanDownload ||
                release.Version <= Common.AppVersion) return;
            string path = UpdateInstall.NewPath();
            using var operation = downloading = new CancellationTokenSource();
            automatic = inBackground;
            Available = release;
            Failure = null;
            Percent = 0;
            Changed?.Invoke();
            var progress = new Progress<int>(value =>
            {
                if (disposed || operation != downloading || operation.IsCancellationRequested) return;
                Percent = value;
                Changed?.Invoke();
            });
            try
            {
                await Task.Run(() => release.StageAsync(path, progress, operation.Token));
                if (disposed || operation.IsCancellationRequested)
                    UpdateInstall.Discard(path);
                else
                    new UpdateInstall(release, path).Schedule(false);
            }
            catch (Exception ex)
            {
                if (operation.IsCancellationRequested)
                {
                    if (!disposed) UpdateInstall.Discard(release.PartialPath(path));
                }
                else
                {
                    Failure = ex;
                    Logger.W(nameof(UpdateSession), "Update download failed", ex);
                }
            }
            finally
            {
                downloading = null;
                if (operation.IsCancellationRequested && Mode == UpdateMode.Manual) Available = null;
                if (!disposed) Changed?.Invoke();
            }
        }

        internal void Cancel()
        {
            downloading?.Cancel();
            UpdateInstall.Cancel();
            Failure = null;
            automatic = false;
            Changed?.Invoke();
        }

        public void Dispose()
        {
            disposed = true;
            checking?.Cancel();
            downloading?.Cancel();
            Changed = null;
        }
    }
}
