// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using GrasscutterTools.Core.Storage;
using static GrasscutterTools.Core.Storage.ServerDirectory;
using Newtonsoft.Json;

namespace GrasscutterTools.Modern
{
    internal partial class PluginGuide
    {
        private const string BundledVersion = "1.8.0";
        private const string BundledHash = "E30B8E3245A4B8ABA4B741FC646D3E40560E30E280A80F930B981957633B278A";

        private static string Fingerprint(Stream file)
        {
            using var sha = SHA256.Create();
            file.Position = 0;
            string digest = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
            file.Position = 0;
            return digest;
        }

        private static string NewSecret()
        {
            var bytes = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes);
        }

        private static string ConsoleFile(Inspection plan) =>
            Path.Combine(plan.PluginDirectory, "opencommand-plugin", "config.json");

        private static void CheckConsoleConfig(Inspection plan)
        {
            string file = ConsoleFile(plan);
            string folder = Path.GetDirectoryName(file);
            if (Directory.Exists(folder)) RequireLocal(folder, true);
            else if (File.Exists(folder)) throw new IOException();
            plan.MissingConfig = !File.Exists(file);
            if (!plan.MissingConfig) RequireLocal(file, false);
            plan.CanLogin = plan.Installed != null && !plan.MissingConfig;
            if (plan.Installed != null)
                plan.PluginNote = "OpenCommand " + plan.Version + "   ·   " +
                    (plan.MissingConfig ? UiText.Help.LocalMissingConfig :
                    plan.CanUpgrade ? UiText.Help.LocalOlder : UiText.Help.LocalInstalled);
        }

        /// <summary>Reject changes to the selected server, destination or installation between inspection and confirmation.</summary>
        private static Inspection Recheck(string family, Inspection plan)
        {
            var now = Inspect(family, plan.Root);
            if (now.Snapshot == null || now.Snapshot != plan.Snapshot || now.Host != plan.Host ||
                now.IsShen != plan.IsShen || now.Installed != plan.Installed || now.PluginDirectory != plan.PluginDirectory ||
                now.MissingConfig != plan.MissingConfig || now.CanInstall != plan.CanInstall ||
                now.CanEnable != plan.CanEnable || now.CanLogin != plan.CanLogin) throw new IOException();
            return now;
        }

        private static string Backup(string file) => file + "." + Guid.NewGuid().ToString("N") + ".bak";

        private static string ApplySetup(string family, Inspection plan,
            (string path, string version, string hash)? candidate = null)
        {
            var now = Recheck(family, plan);
            if (!now.CanPrepare || candidate.HasValue && !now.CanInstall) throw new IOException();
            if (now.IsShen) return EnableShen(now);

            var folder = now.PluginDirectory;
            Directory.CreateDirectory(folder);
            RequireLocal(folder, true);
            bool deploy = now.CanInstall || now.CanUpgrade;
            string stage = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            bool staged = false;
            try
            {
                if (deploy)
                {
                    using var source = candidate.HasValue ? OpenCandidate(candidate.Value.path) :
                        typeof(PluginGuide).Assembly.GetManifestResourceStream("GrasscutterTools.OpenCommand.jar");
                    if (source == null || Fingerprint(source) != (candidate?.hash ?? BundledHash) ||
                        CheckJar(source) != (candidate?.version ?? BundledVersion))
                        throw new InvalidDataException();
                    source.Position = 0;
                    using var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    staged = true;
                    source.CopyTo(output);
                    output.Flush(true);
                }

                // A fresh install must not depend on the plugin's first startup. Never replace
                // an existing configuration, even if the server created it during confirmation.
                if (now.MissingConfig)
                {
                    string file = ConsoleFile(now);
                    var directory = Directory.CreateDirectory(Path.GetDirectoryName(file));
                    RequireLocal(directory.FullName, true);
                    var config = new
                    {
                        consoleToken = NewSecret(), codeExpirationTime_S = 60, tempTokenExpirationTime_S = 300,
                        tokenLastUseExpirationTime_H = 48, socketPort = 5746, socketToken = "",
                        socketHost = "127.0.0.1", socketDisplayName = ""
                    };
                    AtomicFile.WriteText(file, JsonConvert.SerializeObject(config, Formatting.Indented), createNew: true);
                    now.MissingConfig = false;
                    now.CanLogin = now.Installed != null;
                }
                if (!deploy) return null;
                Recheck(family, now);
                string backup = null;
                if (now.CanInstall) File.Move(stage, Path.Combine(folder, InstalledName));
                else
                {
                    backup = Backup(now.Installed);
                    File.Replace(stage, now.Installed, backup);
                }
                staged = false;
                return backup;
            }
            finally { if (staged) File.Delete(stage); }
        }

        /// <summary>Only an explicit local login may import a secret. The caller cannot override the inspected loopback address.</summary>
        private static ServerProfile LocalProfile(string family, Inspection plan, uint uid)
        {
            var now = Recheck(family, plan);
            if (!now.CanLogin || now.Host == null || !new Uri(now.Host).IsLoopback)
                throw new InvalidDataException();
            string secret;
            if (now.IsShen)
            {
                if (uid == 0) throw new InvalidDataException();
                secret = ShenSecret(now);
            }
            else
            {
                string file = ConsoleFile(now);
                RequireLocal(file, false);
                using var input = File.OpenRead(file);
                if (input.Length > 1048576) throw new InvalidDataException();
                secret = Fields(input, "consoleToken")["consoleToken"];
            }
            if (string.IsNullOrWhiteSpace(secret) || secret.Length > 4096 || secret.Trim() != secret ||
                secret.Any(char.IsControl)) throw new InvalidDataException();
            return new ServerProfile
            {
                Address = now.Host, Console = true, LocalRoot = now.Root, Secret = secret, Uid = now.IsShen ? uid : 0,
                Family = now.IsShen ? ServerFamily.OpenShen : family == "OpenShen" ? ServerFamily.Grasscutter :
                    (ServerFamily)Enum.Parse(typeof(ServerFamily), family)
            };
        }
    }
}
