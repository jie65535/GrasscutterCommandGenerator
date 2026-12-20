// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Diagnostics;
using System.IO;

namespace GrasscutterTools.Modern
{
    internal static class ServerPaths
    {
        internal static void Reveal(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                else if (File.Exists(path))
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        "explorer.exe"), "/select,\"" + Path.GetFullPath(path) + "\"") { UseShellExecute = false });
                else throw new FileNotFoundException();
            }
            catch (Exception) { WorkbenchDialog.Ask(UiText.Help.CannotOpenCheckThePathOrDefault, UiText.Help.OpenFolder); }
        }
    }
}
