// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace GrasscutterTools.Modern
{
    internal partial class PluginGuide : UserControl
    {
        private const string PluginRoot = "https://github.com/jie65535/gc-opencommand-plugin/";
        private const string MainClass = "com.github.jie65535.opencommand.OpenCommandPlugin";
        private const string InstalledName = "opencommand-plugin.jar";
        private readonly string family;
        private bool Shen => family == "OpenShen";
        private string NameForDisplay => Shen ? "Open-Shen" : family;
        private string SourceUrl => Shen
            ? "https://github.com/KingRainbow44/Open-Shen/blob/cfa932429fb3e323df0bfa539fae0cf815f26a4b/resources/open-shen.example.toml#L83"
            : PluginRoot + "releases/latest";
        private string DefaultHost => family switch
        {
            "OpenShen" => "http://127.0.0.1:22400",
            "LunaGC" or "AstaPS" => "http://127.0.0.1:8088",
            _ => "https://127.0.0.1:443"
        };

        private sealed class Inspection
        {
            internal string Root, Host, PluginDirectory, Note, PluginNote;
            internal bool CanInstall;
        }

        private Inspection report;
        internal PluginGuide(string family, Action back, Action<string> useHost)
        {
            if (family is not ("Grasscutter" or "LunaGC" or "OpenShen" or "AstaPS"))
                throw new ArgumentOutOfRangeException(nameof(family));
            this.family = family;
            InitializeComponent();
            Heading.Text = NameForDisplay + "   ·   " + UiText.Help.ServerSetup;
            Return.Content = UiText.Help.Back;
            Find.Text = "01    " + UiText.Help.WhereIsYourServerFolder;
            Intro.Text = Shen
                ? UiText.Help.ChooseTheFolderWithOpenShenToml
                : UiText.Help.ChooseTheFolderWhereYouSeeConfig;
            ShowRoot.ToolTip = UiText.Help.OpenFolder;
            System.Windows.Automation.AutomationProperties.SetName(ShowRoot, (string)ShowRoot.ToolTip);
            Prepare.Text = "02    " + (Shen
                ? UiText.Help.EnableTheBuiltInAdminService
                : UiText.Help.SetUpTheOpenCommandPlugin);
            Instruction.Text = Shen
                ? UiText.Help.NoJARNeededFollowTheExampleTo
                : UiText.Help.StopTheServerUnderAssetsDownloadThe;
            Visit.Content = Shen ? UiText.Help.OfficialExample
                : UiText.Help.PluginReleases;
            Visit.ToolTip = SourceUrl;
            ShowPlugins.Content = UiText.Help.OpenPlugins;
            Install.Content = UiText.Help.CheckAndCopyLocalJAR;
            Next.Text = "03    " + UiText.Help.StartTheServerAndReturn;
            NextHint.Text = Shen
                ? UiText.Help.CheckTheAdminEndpointAndEnterYour
                : UiText.Help.StartTheServerAndUseTestAddress;
            UseAddress.Content = UiText.Help.UseAddress;
            Return.Click += (_, _) => back();
            UseAddress.Click += (_, _) => { if (report.Host != null) useHost(report.Host); };
            FolderInput.Attach(Folder, SelectRoot, Refresh,
                UiText.Help.ChooseServerFolder,
                async root => await Scan(root));
            Folder.TextChanged += (_, _) =>
            {
                if (report?.Root == Folder.Text) return;
                // Invalidate the old address and installation path as soon as editing starts.
                Present(new Inspection { Host = Folder.Text.Length == 0 ? DefaultHost : null });
            };
            ShowRoot.Click += (_, _) => Open(report.Root, true);
            ShowPlugins.Click += (_, _) => Open(report.PluginDirectory, true);
            Visit.Click += (_, _) => Open(SourceUrl, false);
            Install.Click += async (_, _) => await InstallLocal();
            Present(new Inspection { Host = DefaultHost });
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
            ShowRoot.Visibility = result.Root == null ? Visibility.Collapsed : Visibility.Visible;
            ShowPlugins.Visibility = result.PluginDirectory == null ? Visibility.Collapsed : Visibility.Visible;
            Install.Visibility = result.CanInstall ? Visibility.Visible : Visibility.Collapsed;
            if (result.Root != null) Folder.Text = result.Root;
            Refresh.IsEnabled = !string.IsNullOrWhiteSpace(Folder.Text);
            Refresh.Content = result.Root == null ? UiText.Help.Check :
                UiText.Help.CheckAgain;
            Detected.Text = result.Note;
            InstallStatus.Text = result.PluginNote;
            UseAddress.IsEnabled = result.Host != null;
            Endpoint.Text = result.Host;
            AddressHint.Text = result.Host == null && result.Root == null
                ? UiText.Help.PressEnterToCheckTheFolder
                : result.Host == null ?
                UiText.Help.ReturnToEnterTheAddressManually :
                (result.Root == null ? UiText.Help.LocalDefault
                                    : UiText.Help.LocalSettings)
                + UiText.Help.FillsTheAddressOnly;
        }

        private async Task Scan(string root)
        {
            Body.IsEnabled = UseAddress.IsEnabled = false;
            Detected.Text = UiText.Help.Checking;
            Present(await Task.Run(() => Inspect(family, root)));
            Body.IsEnabled = true;
        }

        private static void RequireLocal(string path, bool directory)
        {
            var full = Path.GetFullPath(path);
            if (!Regex.IsMatch(full, @"^[A-Za-z]:\\") || full.IndexOf(':', 2) >= 0 ||
                new DriveInfo(Path.GetPathRoot(full)).DriveType != DriveType.Fixed) throw new IOException();
            for (string part = full; part != null; part = Path.GetDirectoryName(part))
            {
                var flags = File.GetAttributes(part);
                if ((flags & FileAttributes.ReparsePoint) != 0 ||
                    ((flags & FileAttributes.Directory) != 0) != directory) throw new IOException();
                directory = true;
            }
        }

        // Never open plugin config.json or authentication stores. Keep only the
        // whitelisted fields, and never render JSON exceptions or arbitrary values.
        private static Dictionary<string, string> Fields(Stream stream, params string[] allowed)
        {
            using var reader = new JsonTextReader(new StreamReader(stream)) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 };
            var result = new Dictionary<string, string>();
            if (!reader.Read() || reader.TokenType != JsonToken.StartObject) throw new InvalidDataException();
            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.EndObject && reader.Depth == 0)
                {
                    if (reader.Read()) throw new InvalidDataException();
                    return result;
                }
                if (reader.TokenType == JsonToken.PropertyName && !allowed.Any(k => k == reader.Path || k.StartsWith(reader.Path + ".", StringComparison.Ordinal)))
                {
                    reader.Skip();
                    continue;
                }
                if (reader.TokenType is JsonToken.Integer or JsonToken.String or JsonToken.Boolean && allowed.Contains(reader.Path))
                    result.Add(reader.Path, reader.Value.ToString());
            }
            throw new InvalidDataException();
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

        // Only the simple section form used by open-shen.example.toml is recognized.
        private static string ShenAddress(Stream file)
        {
            using var reader = new StreamReader(file);
            bool admin = false, tls = false;
            string listen = null;
            while (reader.ReadLine() is string raw)
            {
                var line = raw.Split('#')[0].Trim();
                if (line.StartsWith("[", StringComparison.Ordinal))
                {
                    admin = line == "[admin]";
                    if (line == "[admin.tls]") tls = true;
                }
                if (admin && line.StartsWith("listen", StringComparison.Ordinal))
                {
                    if (listen != null) return null;
                    var match = Regex.Match(line, @"^listen\s*=\s*[""']([0-9a-fA-F.:\[\]]+)[""']$");
                    if (!match.Success) return null;
                    listen = match.Groups[1].Value;
                }
            }
            if (listen == null) return null;
            var split = listen.LastIndexOf(':');
            if (split < 0 || !int.TryParse(listen.Substring(split + 1), out int port)) return null;
            var address = listen.Substring(0, split);
            if (!tls && address != "127.0.0.1" && address != "[::1]") return null;
            return LocalAddress(address, port, tls);
        }

        private static string InspectConfig(string family, Stream file, out bool defaultPlugins)
        {
            const string prefix = "server.http.";
            const string tlsKey = prefix + "encryption.useEncryption";
            var fields = Fields(file, "folderStructure.plugins", prefix + "bindPort", prefix + "bindAddress", tlsKey);
            defaultPlugins = !fields.TryGetValue("folderStructure.plugins", out string pluginPath) ||
                pluginPath.Replace('\\', '/').TrimEnd('/') is "./plugins" or "plugins";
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

        private static Inspection Inspect(string family, string path)
        {
            var result = new Inspection { Root = path };
            try
            {
                RequireLocal(path, true);
                bool shen = family == "OpenShen";
                string file = Path.Combine(path, shen ? "open-shen.toml" : "config.json");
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
                bool standard = false;
                result.Host = shen ? ShenAddress(config) : InspectConfig(family, config, out standard);
                result.Note = result.Host == null ?
                    (shen ? UiText.Help.NoLocalAdminListenerRecognizedCheckThe :
                     UiText.Help.NoLocalHTTPPortRecognizedCheckServer)
                    : Path.GetFileName(file) + "   ·   " + result.Host;
                if (shen || result.Host == null) return result;
                if (!standard)
                {
                    result.PluginNote = UiText.Help.CustomPluginPathCheckFolderStructurePluginsAnd;
                    return result;
                }

                string folder = Path.Combine(path, "plugins");
                if (!Directory.Exists(folder))
                {
                    result.PluginNote = UiText.Help.NoPluginsFolderStartTheServerOnce;
                    return result;
                }
                RequireLocal(folder, true);
                result.PluginDirectory = folder;
                var versions = new List<string>();
                bool unknown = false;
                foreach (var filename in Directory.EnumerateFiles(folder, "*.jar").Take(129))
                {
                    try
                    {
                        RequireLocal(filename, false);
                        using var stream = File.OpenRead(filename);
                        string version = CheckJar(stream);
                        if (version != null) versions.Add(version);
                        else if (Path.GetFileName(filename).IndexOf("opencommand", StringComparison.OrdinalIgnoreCase) >= 0) unknown = true;
                    }
                    catch (Exception) { unknown = true; }
                }
                result.CanInstall = versions.Count == 0 && !unknown && !Directory.EnumerateFiles(folder, "*.jar").Skip(128).Any();
                result.PluginNote =
                    versions.Count > 1 ? UiText.Help.MultipleOpenCommandJARsStopTheServerAnd :
                    unknown || versions.Count == 0 && !result.CanInstall ?
                        UiText.Help.UnrecognizedOrIncompatibleJARCheckTheGame :
                    versions.Count == 1 ? "OpenCommand " + versions[0] + " · " +
                        UiText.Help.FileFoundRestartAndCheckTheConnection :
                    UiText.Help.OpenCommandMissingChooseATrustedLocalJAR;
            }
            catch (Exception)
            {
                result.Note = UiText.Help.CheckIncompleteChooseALocalFolderWith;
                result.CanInstall = false;
                result.Host = null;
            }
            return result;
        }

        private static (string version, byte[] checksum) CheckSource(Stream input)
        {
            string version = CheckJar(input) ?? throw new InvalidDataException();
            input.Position = 0;
            using var hash = SHA256.Create();
            return (version, hash.ComputeHash(input));
        }

        private static FileStream OpenCandidate(string file)
        {
            RequireLocal(file, false);
            if (!string.Equals(Path.GetExtension(file), ".jar", StringComparison.OrdinalIgnoreCase)) throw new IOException();
            return File.OpenRead(file);
        }

        private static void CopyConfirmed(string family, string root, string file, byte[] checksum)
        {
            var current = Inspect(family, root);
            if (!current.CanInstall) throw new IOException();
            using var input = OpenCandidate(file);
            if (!CheckSource(input).checksum.SequenceEqual(checksum)) throw new IOException();
            input.Position = 0;
            string destination = Path.Combine(current.PluginDirectory, InstalledName);
            string stage = Path.Combine(current.PluginDirectory, Guid.NewGuid().ToString("N") + ".tmp");
            using var target = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                input.CopyTo(target);
                target.Dispose();
                RequireLocal(current.PluginDirectory, true);
                File.Move(stage, destination); // Fails if an existing file appeared during confirmation.
            }
            catch
            {
                target.Dispose();
                File.Delete(stage);
                throw;
            }
        }

        private async Task InstallLocal()
        {
            if (!report.CanInstall) return;
            var dialog = new OpenFileDialog { Filter = "OpenCommand (*.jar)|*.jar", CheckFileExists = true };
            if (dialog.ShowDialog() != true) return;
            Body.IsEnabled = UseAddress.IsEnabled = Return.IsEnabled = false;
            try
            {
                var source = dialog.FileName;
                var candidate = await Task.Run(() =>
                {
                    using var input = OpenCandidate(source);
                    return CheckSource(input);
                });
                if (!IsVisible) return;
                var warning = UiText.Help.TypeCheckedOriginCannotBeVerifiedConfirm;
                var message = NameForDisplay + " · OpenCommand " + candidate.version + "\n\n" + warning +
                              "\n\n" + source + "\n→ " + Path.Combine(report.PluginDirectory, InstalledName);
                if (WorkbenchDialog.Ask(message, Heading.Text, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                var root = report.Root;
                await Task.Run(() => CopyConfirmed(family, root, source, candidate.checksum));
                await Scan(root);
            }
            catch (Exception)
            {
                InstallStatus.Text = UiText.Help.NotInstalledCheckCompatibilityExistingFilesAnd;
            }
            finally
            {
                Return.IsEnabled = Body.IsEnabled = true;
                UseAddress.IsEnabled = report.Host != null;
            }
        }
    }
}
