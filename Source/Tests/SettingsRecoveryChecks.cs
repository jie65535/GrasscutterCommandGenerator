// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Configuration;
using System.IO;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void RunSettingsRecoveryChecks()
        {
            var root = Common.GetAppDataFile("ConfigFixture");
            string version = Path.Combine(root, "FakeApp", "2.0.0.0");
            Directory.CreateDirectory(version);
            string user = Path.Combine(version, "user.config");
            string config = Path.Combine(root, "fake.exe.config");
            File.WriteAllText(config, "<configuration/>");
            var map = new ExeConfigurationFileMap
            {
                LocalUserConfigFilename = user,
                RoamingUserConfigFilename = Path.Combine(root, "roaming.config"),
                ExeConfigFilename = config
            };
            const string partial = "<configuration><userSettings>";
            void Open() => ConfigurationManager.OpenMappedExeConfiguration(map,
                ConfigurationUserLevel.PerUserRoamingAndLocal);
            File.WriteAllText(user, partial);
            try
            {
                SettingsRecovery.Probe(Open, root, _ => false);
                throw new InvalidOperationException("Expected recovery cancellation");
            }
            catch (OperationCanceledException) { }
            if (File.ReadAllText(user) != partial) throw new InvalidOperationException("Cancelled recovery changed file");

            var backup = SettingsRecovery.Probe(Open, root, path => path == user);
            if (backup == null || File.Exists(user) || File.ReadAllText(backup) != partial)
                throw new InvalidOperationException("Original settings were not preserved");
            File.WriteAllText(user, "<configuration/>");
            if (SettingsRecovery.Probe(Open, root, _ => throw new InvalidOperationException("Unexpected recovery")) != null)
                throw new InvalidOperationException("Valid settings changed");

            foreach (var file in new[] { config, user, backup })
            {
                try
                {
                    SettingsRecovery.Probe(() => throw new ConfigurationErrorsException("test", file, 1),
                        root, _ => throw new InvalidOperationException("Unrelated file offered for recovery"));
                    throw new InvalidOperationException("Suppressed unrelated exception");
                }
                catch (ConfigurationErrorsException) { }
            }
        }
    }
}
