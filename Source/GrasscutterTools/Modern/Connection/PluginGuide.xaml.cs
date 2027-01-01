// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static GrasscutterTools.Core.Storage.ServerDirectory;

namespace GrasscutterTools.Modern
{
    internal partial class PluginGuide : UserControl, IDisposable
    {
        private const string PluginRoot = "https://github.com/jie65535/gc-opencommand-plugin/";
        private const string MainClass = "com.github.jie65535.opencommand.OpenCommandPlugin";
        private const string InstalledName = "opencommand-plugin.jar";
        private readonly string family;
        private bool Shen => report?.IsShen ?? (family == "OpenShen");
        private string SourceUrl => Shen
            ? "https://github.com/KingRainbow44/Open-Shen/blob/9fdc74e6d/docs/wiki/ADMINISTRATION.md"
            : PluginRoot + "releases/latest";

        internal sealed class Inspection
        {
            internal string Root, Host, PluginDirectory, Note, PluginNote, Installed, Version, Snapshot;
            internal bool CanInstall, IsShen, CanEnable, CanLogin, MissingConfig;
            internal bool CanUpgrade => Installed != null && System.Version.Parse(Version) < System.Version.Parse(BundledVersion);
            internal bool CanPrepare => CanInstall || CanUpgrade || CanEnable || MissingConfig;
        }

        private Inspection report;
        internal PluginGuide(string family, Action<string> useHost, Func<ServerProfile, Task> login = null)
        {
            if (family is not ("Grasscutter" or "LunaGC" or "OpenShen" or "AstaPS"))
                throw new ArgumentOutOfRangeException(nameof(family));
            this.family = family;
            InitializeComponent();
            this.login = login;
            Heading.Text = UiText.Help.LocalServer;
            Find.Text = UiText.Help.LocalDrop;
            Intro.Text = UiText.Connection.FolderExamples;
            Markers.Text = UiText.Help.LocalFolder;
            ChangeRoot.Content = UiText.Connection.ChangeFolder;
            ShowRoot.ToolTip = UiText.Help.OpenFolder;
            System.Windows.Automation.AutomationProperties.SetName(ShowRoot, (string)ShowRoot.ToolTip);
            ShowPlugins.Content = UiText.Help.OpenPlugins;
            Install.Content = UiText.Help.CheckAndCopyLocalJAR;
            UseAddress.Content = UiText.Help.UseAddress;
            TargetLabel.Text = UiText.Connection.TargetUID;
            System.Windows.Automation.AutomationProperties.SetName(Target, TargetLabel.Text);
            ConfigureLocal.Click += async (_, _) => await PrepareServer();
            LocalLogin.Click += async (_, _) => await ConnectLocal();
            IsVisibleChanged += (_, _) => { if (!IsVisible) StopWatching(); };
            UseAddress.Click += (_, _) => { if (report.Host != null) useHost(report.Host); };
            FolderInput.Attach(Folder, SelectRoot, Refresh, UiText.Help.ChooseServerFolder,
                async root => await ScanSelection(root), ChangeRoot);
            SelectRoot.Content = UiText.Connection.ChooseFolder;
            Folder.RequestBringIntoView += (_, _) => Options.IsExpanded = true;
            Target.PreviewKeyDown += async (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                e.Handled = true;
                if (!e.IsRepeat) await ConnectLocal();
            };
            Folder.TextChanged += (_, _) =>
            {
                if (report?.Root == Folder.Text) return;
                // Invalidate the old address and installation path as soon as editing starts.
                StopWatching();
                Target.Clear();
                Present(new Inspection { IsShen = family == "OpenShen" });
            };
            ShowRoot.Click += (_, _) => Open(report.Root, true);
            ShowPlugins.Click += (_, _) => Open(report.PluginDirectory, true);
            Visit.Click += (_, _) => Open(SourceUrl, false);
            Install.Click += async (_, _) => await InstallLocal();
            Present(new Inspection { IsShen = family == "OpenShen" });
        }

        private void Open(string location, bool directory)
        {
            try
            {
                if (directory) RequireLocal(location, true);
                Process.Start(new ProcessStartInfo(location) { UseShellExecute = true });
            }
            catch (Exception)
            {
                InstallStatus.Text = UiText.Help.CannotOpenCheckThePathOrDefault;
            }
        }

        private void Present(Inspection result)
        {
            report = result;
            static Visibility Show(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
            bool found = result.Root != null && result.PluginNote != null;
            DropZone.Visibility = Show(!found);
            ChangeRoot.Visibility = Details.Visibility = Show(found);
            Location.Text = result.Root;
            Location.ToolTip = result.Root;
            Options.Header = found ? UiText.Connection.ConnectionDetails : UiText.Connection.EnterFolderPath;
            candidates = null;
            Choices.Children.Clear();
            ShowRoot.Visibility = Show(result.Root != null);
            ShowPlugins.Visibility = Show(result.PluginDirectory != null && Directory.Exists(result.PluginDirectory));
            Install.Visibility = Show(result.CanInstall);
            if (result.Root != null) Folder.Text = result.Root;
            Refresh.IsEnabled = !string.IsNullOrWhiteSpace(Folder.Text);
            Refresh.Content = result.Root == null ? UiText.Help.Check : UiText.Help.CheckAgain;
            Detected.Text = result.Note;
            Detected.Visibility = Show(result.Host == null && !string.IsNullOrEmpty(result.Note));
            Prepare.Text = Shen ? "Open-Shen" : "OpenCommand";
            ConfigureLocal.SetResourceReference(StyleProperty, result.CanLogin ? (object)typeof(Button) : "PrimaryAction");
            Instruction.Text = result.CanEnable ? UiText.Help.LocalShenOff : result.PluginNote;
            if (result.CanEnable) Detected.Visibility = Visibility.Collapsed;
            InstallStatus.Text = "";
            InstallStatus.ToolTip = null;
            Visit.Content = Shen ? UiText.Help.OfficialExample : UiText.Help.PluginReleases;
            Visit.ToolTip = SourceUrl;
            Actions.Visibility = Show(result.Root != null && (result.Host != null || result.CanPrepare));
            UseAddress.IsEnabled = result.Host != null;
            UseAddress.Visibility = Show(result.Host != null);
            ConfigureLocal.Visibility = Show(result.CanPrepare);
            ConfigureLocal.Content = ActionName(result);
            LocalLogin.Visibility = Show(result.CanLogin && login != null);
            LocalLogin.Content = UiText.Common.Connect;
            TargetPanel.Visibility = Show(Shen && result.CanLogin);
            Visit.Visibility = Show(!result.CanLogin && !result.CanInstall && !result.CanEnable);
            Endpoint.Text = result.Host;
            AddressHint.Text = UiText.Help.LocalCredentials + (Shen ? "\n" + UiText.Help.ShenNewAccount : "");
            AddressHint.Visibility = Show(result.CanLogin);
        }

        internal async Task Scan(string root, bool watch = true)
        {
            StopWatching();
            if (root != report.Root) Target.Clear();
            int id = ++scanId;
            Folder.Text = root;
            SetBusy(true);
            Detected.Text = UiText.Help.Checking;
            Detected.Visibility = Visibility.Visible;
            var result = await Task.Run(() => Inspect(family, root));
            if (disposed || id != scanId) return;
            Present(result);
            SetBusy(false);
            if (result.CanLogin && result.IsShen && Target.Text.Length == 0 && LastUid?.Invoke(result.Root) is uint uid)
                Target.Text = uid.ToString();
            if (watch && result.CanLogin && IsVisible) Watch(result);
        }

        private static string LocalAddress(string address, int port, bool tls)
        {
            if (port is < 1 or > 65535) return null;
            string host = address switch
            {
                "localhost" or "0.0.0.0" or "127.0.0.1" => "127.0.0.1",
                "::" or "[::]" or "::1" or "[::1]" => "[::1]",
                _ => null
            };
            return host == null ? null : (tls ? "https://" : "http://") + host + ":" + port;
        }

        private static string InspectConfig(string family, Stream file, string root, out string folder)
        {
            const string prefix = "server.http.";
            const string tlsKey = prefix + "encryption.useEncryption";
            var fields = Fields(file, "folderStructure.plugins", prefix + "bindPort", prefix + "bindAddress", tlsKey);
            folder = Subfolder(root, fields, "plugins");
            if (!fields.TryGetValue(prefix + "bindPort", out var rawPort)) return null;
            if (!int.TryParse(rawPort, out int port)) return null;
            bool tls = family == "Grasscutter";
            if (fields.TryGetValue(tlsKey, out var flag) && !bool.TryParse(flag, out tls)) return null;
            return LocalAddress(fields.TryGetValue(prefix + "bindAddress", out var host) ? host : "0.0.0.0", port, tls);
        }

        private static byte[] SmallEntry(ZipArchiveEntry entry)
        {
            if (entry.Length is <= 0 or > 131072) throw new InvalidDataException();
            using var stream = entry.Open();
            var data = new byte[entry.Length];
            int n = 0;
            while (n < data.Length)
            {
                var chunk = stream.Read(data, n, data.Length - n);
                if (chunk <= 0) throw new InvalidDataException();
                n += chunk;
            }
            if (stream.ReadByte() != -1) throw new InvalidDataException();
            return data;
        }

        private static string CheckJar(Stream file)
        {
            if (file.Length > 67108864) throw new InvalidDataException();
            using var jar = new ZipArchive(file, ZipArchiveMode.Read, true);
            if (jar.Entries.Count > 8192) throw new InvalidDataException();
            ZipArchiveEntry Entry(string name) => jar.Entries.SingleOrDefault(e => e.FullName == name);
            var descriptor = Entry("plugin.json");
            if (descriptor == null) return null;
            var meta = Fields(new MemoryStream(SmallEntry(descriptor)), "name", "version", "api", "mainClass");
            meta.TryGetValue("name", out string name);
            meta.TryGetValue("mainClass", out string main);
            if (name != "opencommand-plugin" && main != MainClass) return null;
            if (name != "opencommand-plugin" || main != MainClass ||
                !meta.TryGetValue("api", out string api) || api != "2" ||
                !meta.TryGetValue("version", out string version) || !Regex.IsMatch(version, @"\A\d{1,4}\.\d{1,4}\.\d{1,4}\z"))
                throw new InvalidDataException();
            var bytes = SmallEntry(Entry(MainClass.Replace('.', '/') + ".class") ?? throw new InvalidDataException());
            if (bytes.Length < 12 || bytes[0] != 0xca || bytes[1] != 0xfe || bytes[2] != 0xba || bytes[3] != 0xbe)
                throw new InvalidDataException();
            var references = Encoding.ASCII.GetString(bytes);
            if (!references.Contains("emu/grasscutter/plugin/Plugin")) throw new InvalidDataException();
            return version;
        }

        internal static Inspection Inspect(string family, string path)
        {
            var result = new Inspection { Root = path };
            try
            {
                RequireLocal(path, true);
                path = result.Root = Path.GetFullPath(path);
                string toml = Path.Combine(path, "open-shen.toml");
                string json = Path.Combine(path, "config.json");
                bool shen = result.IsShen = File.Exists(toml) ? family == "OpenShen" || !File.Exists(json) || Resolve(path, path).IsShen
                    : family == "OpenShen" && !File.Exists(json);
                string file = shen ? toml : json;
                if (!File.Exists(file))
                {
                    var folderName = new DirectoryInfo(path).Name;
                    result.Note = !shen && (folderName.Equals("plugins", StringComparison.OrdinalIgnoreCase) ||
                                             folderName.Equals("resources", StringComparison.OrdinalIgnoreCase))
                        ? UiText.Help.GoUpOneLevelAndSelectThe
                        : UiText.Help.NoHereOnANewServerStart(Path.GetFileName(file));
                    return result;
                }
                RequireLocal(file, false);
                using var config = File.OpenRead(file);
                if (config.Length > 1048576) throw new InvalidDataException();
                result.Snapshot = Fingerprint(config);
                if (shen)
                {
                    InspectShen(result, config);
                    return result;
                }
                result.Host = InspectConfig(family, config, path, out string folder);
                result.Note = result.Host == null ? UiText.Help.NoLocalHTTPPortRecognizedCheckServer :
                    Path.GetFileName(file) + "   ·   " + result.Host;
                if (result.Host == null) return result;
                if (folder == null)
                {
                    result.PluginNote = UiText.Help.CustomPluginPathCheckFolderStructurePluginsAnd;
                    return result;
                }

                if (!Directory.Exists(folder))
                {
                    if (File.Exists(folder)) throw new IOException();
                    result.CanInstall = result.MissingConfig = true;
                    result.PluginDirectory = folder;
                    result.PluginNote = UiText.Help.LocalMissing;
                    return result;
                }
                RequireLocal(folder, true);
                result.PluginDirectory = folder;
                var versions = new List<string>();
                bool unknown = false;
                var jars = Directory.EnumerateFiles(folder, "*.jar").Take(129).ToArray();
                bool tooMany = jars.Length > 128;
                foreach (var filename in jars)
                {
                    try
                    {
                        RequireLocal(filename, false);
                        using var stream = File.OpenRead(filename);
                        string version = CheckJar(stream);
                        if (version != null)
                        {
                            versions.Add(version);
                            result.Installed = filename;
                            result.Version = version;
                            result.Snapshot += Fingerprint(stream);
                        }
                        else if (Path.GetFileName(filename).IndexOf("opencommand", StringComparison.OrdinalIgnoreCase) >= 0) unknown = true;
                    }
                    catch (Exception) { unknown = true; }
                }
                result.CanInstall = versions.Count == 0 && !unknown && !tooMany;
                result.PluginNote = versions.Count > 1 ? UiText.Help.MultipleOpenCommandJARsStopTheServerAnd
                    : unknown || tooMany ? UiText.Help.UnrecognizedOrIncompatibleJARCheckTheGame
                    : versions.Count == 1 ? "OpenCommand " + versions[0] : UiText.Help.LocalMissing;
                if (unknown || versions.Count > 1 || tooMany)
                {
                    result.Installed = result.Version = null;
                    result.CanInstall = false;
                    return result;
                }
                CheckConsoleConfig(result);
            }
            catch (Exception)
            {
                return new Inspection { Root = path, IsShen = result.IsShen, Note = UiText.Help.CheckIncompleteChooseALocalFolderWith };
            }
            return result;
        }

        private static (string path, string version, string hash) CheckSource(string path)
        {
            using var input = OpenCandidate(path);
            string version = CheckJar(input) ?? throw new InvalidDataException();
            return (path, version, Fingerprint(input));
        }

        private static FileStream OpenCandidate(string file)
        {
            RequireLocal(file, false);
            if (!string.Equals(Path.GetExtension(file), ".jar", StringComparison.OrdinalIgnoreCase)) throw new IOException();
            return File.OpenRead(file);
        }

        private async Task InstallLocal()
        {
            if (!report.CanInstall) return;
            var dialog = new OpenFileDialog { Filter = "OpenCommand (*.jar)|*.jar", CheckFileExists = true };
            if (dialog.ShowDialog() != true) return;
            SetBusy(true);
            try
            {
                var file = dialog.FileName;
                var candidate = await Task.Run(() => CheckSource(file));
                if (IsVisible && !disposed) await PrepareServer(candidate);
            }
            catch (Exception)
            {
                InstallStatus.Text = UiText.Help.NotInstalledCheckCompatibilityExistingFilesAnd;
            }
            finally
            {
                SetBusy(false);
            }
        }
    }
}
