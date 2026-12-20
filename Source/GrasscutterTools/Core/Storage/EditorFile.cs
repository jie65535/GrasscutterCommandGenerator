// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;

namespace GrasscutterTools.Core.Storage
{
    // A failed import must not turn the attempted file into the next save destination.
    internal sealed class EditorFile
    {
        internal string FileName { get; private set; } = "";
        private string source;

        internal void Accept(string path, string text)
        {
            FileName = Path.GetFullPath(path);
            source = text;
        }

        internal bool Conflicts(string path)
        {
            string full = Path.GetFullPath(path);
            bool same = string.Equals(FileName, full, StringComparison.OrdinalIgnoreCase);
            return File.Exists(full) ? !same || File.ReadAllText(full) != source : same;
        }

        internal void Save(string path, string text, bool backup = false)
        {
            if (backup) ServerFileHistory.Save(path, text);
            else AtomicFile.WriteText(path, text);
            Accept(path, text);
        }
    }
}
