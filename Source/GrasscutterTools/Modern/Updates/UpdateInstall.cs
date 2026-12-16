// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    // Only the normal GUI shutdown path can consume a staged release.
    internal sealed class UpdateInstall
    {
        private static string Executable => typeof(UpdateInstall).Assembly.Location;
        internal static UpdateInstall Pending { get; private set; }
        internal static string NewPath() => Executable + "." + Guid.NewGuid().ToString("N") + ".download";
        internal readonly ReleaseDownload Release;
        private readonly string file;
        private bool restart;

        internal UpdateInstall(ReleaseDownload release, string path)
        {
            Release = release;
            file = path;
        }

        internal void Schedule(bool restartAfterExit)
        {
            restart = restartAfterExit;
            Pending = this;
        }

        internal static void Cancel()
        {
            var update = Pending;
            Pending = null;
            if (update != null) Discard(update.file);
        }

        internal static void Finish()
        {
            var update = Pending;
            if (update == null) return;
            Pending = null;
            try
            {
                update.Install(Executable, Common.AppVersion, update.restart ? Launch : null);
            }
            catch (Exception ex)
            {
                Logger.W(nameof(UpdateInstall), "Could not install release", ex);
                System.Windows.Forms.MessageBox.Show(
                    UiText.Settings.UpdateDidNotCompleteCheckFolderPermissions +
                    Environment.NewLine + ex.Message, "Grasscutter Tools");
            }
            finally { Discard(update.file); }
        }

        internal static void Discard(string path)
        {
            try { File.Delete(path); }
            catch (Exception ex) { Logger.W(nameof(UpdateInstall), "Cannot remove staged update", ex); }
        }

        private static int? Launch(string path)
        {
            using var process = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(path)
            });
            if (process == null) throw new IOException(path);
            // Process.Start also succeeds for a program that fails during CLR startup.
            // Only an observed early failure warrants rollback. Never kill a slow launch.
            return process.WaitForExit(1500) ? process.ExitCode : null;
        }

        // The previous executable remains next to the new one for manual recovery.
        // A failed process launch rolls back immediately. No command line or token is forwarded.
        internal string Install(string target, Version current, Func<string, int?> launch)
        {
            if (Release.Version <= current || !Release.CanDownload ||
                !ReleaseDownload.Verify(file, Release.Version, Release.Sha256))
                throw new InvalidDataException(UiText.Settings.VersionOrChecksumMismatch);
            var installed = AssemblyName.GetAssemblyName(target);
            if (installed.Name != typeof(UpdateInstall).Assembly.GetName().Name || installed.Version != current)
                throw new InvalidDataException(UiText.Settings.VersionOrChecksumMismatch);

            string backup = target + ".v" + current.ToString(3) + ".bak";
            if (File.Exists(backup)) backup += "." + Guid.NewGuid().ToString("N");
            File.Replace(file, target, backup);
            try
            {
                if (!ReleaseDownload.Verify(target, Release.Version, Release.Sha256))
                    throw new InvalidDataException(UiText.Settings.VersionOrChecksumMismatch);
                if (launch?.Invoke(target) is int exitCode && exitCode != 0)
                    throw new IOException($"{Path.GetFileName(target)} (0x{exitCode:X8})");
            }
            catch (Exception failure)
            {
                try
                {
                    // ReplaceFile requires an existing destination. A quarantined
                    // download can disappear before the new process starts.
                    if (File.Exists(target)) File.Replace(backup, target, null);
                    else File.Move(backup, target);
                }
                catch (Exception rollback)
                {
                    throw new IOException(failure.Message + Environment.NewLine + backup,
                        new AggregateException(failure, rollback));
                }
                throw;
            }
            return backup;
        }
    }
}
