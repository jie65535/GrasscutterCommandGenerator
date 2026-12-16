// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace GrasscutterTools.Modern
{
    // Delay assembly resolution until an Open-Shen connection is actually used.
    internal static class ShenRuntime
    {
        private static readonly object Gate = new();
        private static readonly Dictionary<string, Assembly> Libraries = new(StringComparer.OrdinalIgnoreCase);
        private static bool loaded;

        internal static void EnsureLoaded()
        {
            lock (Gate)
            {
                if (loaded) return;
                using var packed = typeof(ShenRuntime).Assembly.GetManifestResourceStream("GrasscutterTools.Shen")
                    ?? throw new InvalidDataException("Shen.zip");
                using var archive = new ZipArchive(packed, ZipArchiveMode.Read);
                foreach (var entry in archive.Entries)
                {
                    using var source = entry.Open();
                    using var bytes = new MemoryStream((int)entry.Length);
                    source.CopyTo(bytes);
                    var library = Assembly.Load(bytes.ToArray());
                    Libraries[library.GetName().Name] = library;
                }
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                loaded = true;
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs e)
        {
            var wanted = new AssemblyName(e.Name);
            if (!Libraries.TryGetValue(wanted.Name, out var library)) return null;
            var actual = library.GetName();
            var token = wanted.GetPublicKeyToken();
            return token?.Length > 0 && token.SequenceEqual(actual.GetPublicKeyToken()) ? library : null;
        }
    }
}
