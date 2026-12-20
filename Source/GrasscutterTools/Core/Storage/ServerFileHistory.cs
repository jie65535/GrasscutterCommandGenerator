// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Text;

namespace GrasscutterTools.Core.Storage
{
    /// <summary>Keep exactly the previous bytes. Restoring also backs up the displaced version.</summary>
    internal static class ServerFileHistory
    {
        internal static string Backup(string path) => string.IsNullOrEmpty(path) ? null : path + ".bak";

        internal static void Save(string path, string text, Encoding encoding = null)
        {
            string backup = Backup(path);
            if (File.Exists(backup) && File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException();
            AtomicFile.WriteText(path, text, encoding, backup);
        }

        internal static void Restore(string path, Func<bool> unchanged, Action<string> validate)
        {
            string backup = Backup(path);
            if (!File.Exists(path) || !File.Exists(backup) ||
                File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint) ||
                File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            string staged = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),
                "." + Guid.NewGuid().ToString("N") + Path.GetExtension(path));
            File.Copy(backup, staged);
            try
            {
                validate(staged);
                if (!unchanged() || !File.ReadAllBytes(staged).SequenceEqual(File.ReadAllBytes(backup)))
                    throw new IOException();
                File.Replace(staged, path, backup);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
    }
}
