// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunPluginChecks()
        {
            await PluginGuide.CheckFiles();
            Console.WriteLine("Plugin guide checks passed");
        }
    }

    internal partial class PluginGuide
    {
        private static void FixtureJar(string path, bool incompatible)
        {
            using var file = File.Create(path);
            using var jar = new ZipArchive(file, ZipArchiveMode.Create);
            using (var output = new StreamWriter(jar.CreateEntry("plugin.json").Open()))
                output.Write("{\"name\":\"opencommand-plugin\",\"api\":" + (incompatible ? 1 : 2) +
                    ",\"version\":\"1.0.0\",\"mainClass\":\"" + MainClass + "\"}");
            using var entry = jar.CreateEntry(MainClass.Replace('.', '/') + ".class").Open();
            entry.Write(new byte[] { 0xca, 0xfe, 0xba, 0xbe }, 0, 4);
            var sample = Encoding.ASCII.GetBytes("emu/" + (incompatible ? "other" : "grasscutter") + "/plugin/Plugin");
            entry.Write(sample, 0, sample.Length);
        }

        internal static async Task CheckFiles()
        {
            static void Check(bool test, string reason)
            {
                if (!test) throw new InvalidOperationException("Plugin check failed: " + reason);
            }

            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "PluginChecks 目录 " + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var plugins = Directory.CreateDirectory(Path.Combine(root, "plugins")).FullName;
                var config = Path.Combine(root, "config.json");
                const string gcConfig = "{\"server\":{\"http\":{\"bindAddress\":\"0.0.0.0\",\"bindPort\":8421," +
                    "\"encryption\":{\"useEncryption\":false}},\"game\":{\"bindPort\":1000}},\"arbitrary\":\"SENSITIVE_TEST_MARKER\"}";
                string applied = null;
                var view = new PluginGuide("Grasscutter", () => { }, host => applied = host);
                await view.Scan(root);
                Check(!view.UseAddress.IsEnabled, "no default on missing file");
                File.WriteAllText(config, gcConfig);
                await view.Scan(root);
                Check(view.report.CanInstall && view.report.Host == "http://127.0.0.1:8421", "HTTP not game port");
                Check(!view.Detected.Text.Contains("SENSITIVE_TEST_MARKER") && applied == null, "privacy and explicit action");
                view.UseAddress.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(applied == view.report.Host && File.ReadAllText(config) == gcConfig, "host only");
                view.Folder.Text = plugins;
                Check(!view.UseAddress.IsEnabled && view.Install.Visibility == Visibility.Collapsed &&
                    view.ShowPlugins.Visibility == Visibility.Collapsed && view.report.Host == null, "editing invalidates the previous target");
                await view.Scan(plugins);
                Check(!view.UseAddress.IsEnabled && view.Detected.Text.Contains("config.json"), "plugins is one level too deep");
                view.Folder.Text = " \"" + root + "\" ";
                view.Refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int n = 0; !view.Body.IsEnabled && n < 200; n++) await Task.Delay(10);
                Check(view.Folder.Text == root && view.UseAddress.IsEnabled && view.report.PluginDirectory == plugins,
                    "pasted Explorer path with spaces, quotes and Unicode");
                view.Folder.Clear();
                Check(view.report.Root == null && !view.Refresh.IsEnabled && view.Install.Visibility == Visibility.Collapsed,
                    "clearing a path clears the installation target");
                var candidate = Path.Combine(root, "plugin.jar");
                FixtureJar(candidate, false);
                var package = CheckSource(candidate);
                var plan = Inspect("Grasscutter", root);
                FixtureJar(candidate, true);
                bool blocked = false;
                try { ApplySetup("Grasscutter", plan, package); }
                catch (Exception) { blocked = true; }
                Check(blocked && !Directory.EnumerateFiles(plugins).Any(), "swapped source");
                FixtureJar(candidate, false);
                package = CheckSource(candidate);
                ApplySetup("Grasscutter", plan, package);
                Check(Inspect("LunaGC", root).PluginNote.Contains("1.0.0"), "GC plugin descriptor");
                string installed = Path.Combine(plugins, InstalledName);
                Check(File.ReadAllBytes(installed).SequenceEqual(File.ReadAllBytes(candidate)), "copy");
                Check(File.Exists(ConsoleFile(plan)), "setup configuration for selected JAR");
                File.WriteAllText(installed, "protected");
                blocked = false;
                try { ApplySetup("Grasscutter", plan, package); }
                catch (IOException) { blocked = true; }
                Check(blocked && File.ReadAllText(installed) == "protected", "no overwrite");
                File.Copy(candidate, installed, true);
                File.Copy(candidate, Path.Combine(plugins, "other.jar"));
                Check(!Inspect("Grasscutter", root).CanInstall && !Inspect("Grasscutter", root).PluginNote.Contains("1.0.0"), "duplicates");

                File.WriteAllText(config, "{\"httpServer\":{\"port\":8021,\"useSSL\":true}}");
                Check(Inspect("Grasscutter", root).Host == null, "cross-game config");
                File.Delete(Path.Combine(plugins, "other.jar"));
                File.WriteAllText(config, gcConfig);
                FixtureJar(installed, true);
                Check(!Inspect("LunaGC", root).CanInstall && !Inspect("LunaGC", root).PluginNote.Contains("1.0.0"), "wrong plugin API");
                File.WriteAllText(config, "{\"folderStructure\":{\"plugins\":\"./nested/mods\"},\"server\":{\"http\":{\"bindPort\":8088}}}");
                var custom = Inspect("Grasscutter", root);
                Check(custom.CanInstall && custom.PluginDirectory == Path.Combine(root, "nested", "mods"), "nested plugin folder");
                File.WriteAllText(config, "{\"folderStructure\":{\"plugins\":\"../outside\"},\"server\":{\"http\":{\"bindPort\":8088}}}");
                Check(!Inspect("LunaGC", root).CanInstall && Inspect("LunaGC", root).PluginDirectory == null, "custom folder");
                File.WriteAllText(config, "{broken:SENSITIVE_TEST_MARKER}");
                Check(!Inspect("Grasscutter", root).Note.Contains("SENSITIVE_TEST_MARKER"), "invalid file details suppressed");

                var shen = new PluginGuide("OpenShen", () => { }, _ => { });
                var toml = Path.Combine(root, "open-shen.toml");
                File.WriteAllText(toml, "# [admin]\n# listen = \"127.0.0.1:22400\"\n[game]\nlisten = \"127.0.0.1:9999\"");
                await shen.Scan(root);
                Check(!shen.UseAddress.IsEnabled, "commented example");
                File.WriteAllText(toml, "[admin]\nlisten = \"127.0.0.1:22455\"\n[admin.tls]\n");
                await shen.Scan(root);
                Check(shen.Endpoint.Text == "https://127.0.0.1:22455" && shen.Install.Visibility == Visibility.Collapsed, "admin TLS");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
