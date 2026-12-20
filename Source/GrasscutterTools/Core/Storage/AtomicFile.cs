// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Text;

namespace GrasscutterTools.Core.Storage
{
    /// <summary>Stages file updates beside the destination so failed writes leave the original intact.</summary>
    internal static class AtomicFile
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        /// <summary>Flushes the new text to disk before replacing the destination.</summary>
        /// <param name="path">The destination file. Its parent directory must exist.</param>
        /// <param name="text">The complete replacement content.</param>
        /// <param name="encoding">Defaults to strict UTF-8 without a byte order mark.</param>
        /// <param name="backup">Optional path for the previous file when replacing an existing destination.</param>
        /// <param name="createNew">Fail rather than overwrite a file created by another process.</param>
        internal static void WriteText(string path, string text, Encoding encoding = null, string backup = null, bool createNew = false)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            string destination = Path.GetFullPath(path);
            string temp = Path.Combine(Path.GetDirectoryName(destination), "." + Guid.NewGuid().ToString("N") + ".tmp");
            bool staged = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    staged = true;
                    using (var writer = new StreamWriter(stream, encoding ?? Utf8, 4096, true))
                        writer.Write(text);
                    stream.Flush(true);
                }

                if (!createNew && File.Exists(destination)) File.Replace(temp, destination, backup);
                else File.Move(temp, destination);
                staged = false;
            }
            finally
            {
                if (staged)
                {
                    // If cleanup also fails, preserve the original exception.
                    try { File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
