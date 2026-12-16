// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Configuration;
using System.IO;
using System.Xml;

namespace GrasscutterTools.Core.Storage
{
    // Read before the first Settings.Default lookup. The framework caches a failed
    // load inside its provider, which can otherwise prevent the shell from loading.
    internal static class SettingsRecovery
    {
        internal static string Probe(Action readConfiguration, string root, Func<string, bool> confirm)
        {
            try
            {
                readConfiguration();
                return null;
            }
            catch (ConfigurationErrorsException error)
            {
                string source = error.Filename;
                if (!IsBrokenUserFile(source, root)) throw;
                if (!confirm(source)) throw new OperationCanceledException();
                // Recheck after the prompt. Another instance may have repaired the file.
                if (!IsBrokenUserFile(source, root))
                {
                    readConfiguration();
                    return null;
                }
                string backup = source + "." + Guid.NewGuid().ToString("N") + ".bak";
                File.Move(source, backup);
                readConfiguration();
                return backup;
            }
        }

        private static bool IsBrokenUserFile(string file, string root)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(file) || !File.Exists(file)) return false;
            string fullPath = Path.GetFullPath(file);
            string folder = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFileName(fullPath), "user.config", StringComparison.OrdinalIgnoreCase) ||
                !Version.TryParse(Path.GetFileName(Path.GetDirectoryName(fullPath)), out _)) return false;
            try
            {
                using var xml = XmlReader.Create(fullPath, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
                });
                while (xml.Read()) { }
                return false;
            }
            catch (XmlException) { return true; }
        }
    }
}
