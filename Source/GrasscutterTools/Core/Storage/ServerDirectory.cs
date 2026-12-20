// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GrasscutterTools.Properties;
using Newtonsoft.Json;

namespace GrasscutterTools.Properties
{
    internal sealed partial class Settings
    {
        [UserScopedSetting, DefaultSettingValue("")]
        public string ServerFolder
        {
            get => (string)this[nameof(ServerFolder)];
            set => this[nameof(ServerFolder)] = value;
        }
    }
}

namespace GrasscutterTools.Core.Storage
{
    /// <summary>A snapshot for one editor. Changing the preference must never retarget an open document.</summary>
    internal sealed class ServerDirectory
    {
        internal string Root { get; private set; }
        internal string Data { get; private set; }
        internal string Resources { get; private set; }
        internal bool IsShen { get; private set; }
        internal bool Manual { get; private set; }
        internal string[] Candidates { get; private set; } = Array.Empty<string>();
        internal string Suggestion { get; private set; }
        internal bool Bound => Manual || Root != null || Candidates.Length > 0;

        internal static ServerDirectory Current =>
            Resolve(Settings.Default.ServerFolder, AppDomain.CurrentDomain.BaseDirectory);

        internal static ServerDirectory Resolve(string saved, string executableDirectory)
        {
            if (string.IsNullOrWhiteSpace(saved)) return Nearby(executableDirectory);
            var found = Inspect(saved) ?? new ServerDirectory();
            found.Manual = true;
            if (found.Root == null)
            {
                var nearby = Nearby(executableDirectory);
                found.Suggestion = nearby.Root;
                found.Candidates = nearby.Candidates;
            }
            return found;
        }

        private static ServerDirectory Nearby(string path)
        {
            var match = Discover(path);
            if (match.Bound) return match;
            try
            {
                var dir = new DirectoryInfo(path);
                // A copy in a tools subfolder may belong to the installation directly above it.
                if (dir.Parent != null && Regex.IsMatch(dir.Name, @"^(?:gm|gc|grasscutter)?[ _-]*(?:tools?|工具|工具箱|管理工具)$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    return Inspect(dir.Parent.FullName) ?? match;
            }
            catch (Exception) { }
            return match;
        }

        internal static bool Same(string a, string b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
            string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        // Only examine the program's own directory and the immediate children of a bundle.
        // Explicit selections are never silently redirected to a different server.
        internal static ServerDirectory Discover(string path)
        {
            var direct = Inspect(path);
            if (direct != null) return direct;
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")) return new ServerDirectory();
                RequireLocal(path, true);
                var candidates = Directory.EnumerateDirectories(path).Take(129).ToArray();
                if (candidates.Length > 128) return new ServerDirectory();
                var matches = candidates.Select(Inspect).Where(d => d != null).ToArray();
                if (matches.Length == 1) return matches[0];
                return new ServerDirectory { Candidates = matches.Select(d => d.Root).OrderBy(p => p).ToArray() };
            }
            catch (Exception) { return new ServerDirectory(); }
        }

        internal static ServerDirectory Select(string folder)
        {
            try
            {
                if (Path.GetFileName(folder)?.ToLowerInvariant() is "open-shen.toml" or "config.json" && File.Exists(folder))
                    folder = Path.GetDirectoryName(folder);
            }
            catch (Exception) { return new ServerDirectory(); }
            var selected = Discover(folder);
            if (selected.Root != null || selected.Candidates.Length != 0) return selected;
            try
            {
                var dir = new DirectoryInfo(folder);
                if (dir.Name.ToLowerInvariant() is "data" or "resources" or "plugins" && dir.Parent != null)
                    return Inspect(dir.Parent.FullName) ?? selected;
            }
            catch (Exception) { }
            return selected;
        }

        private static ServerDirectory Inspect(string folder)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(folder) || !Regex.IsMatch(folder, @"^[A-Za-z]:[\\/]")) return null;
                var root = new DirectoryInfo(folder).FullName;
                string json = Path.Combine(root, "config.json");
                string toml = Path.Combine(root, "open-shen.toml");
                if (!File.Exists(json) && !File.Exists(toml) && !Directory.Exists(Path.Combine(root, "data"))) return null;
                RequireLocal(root, true);
                bool shen = File.Exists(toml);
                if (shen)
                {
                    RequireLocal(toml, false);
                    if (new FileInfo(toml).Length > 1048576 || !File.ReadLines(toml).Any(line =>
                        Regex.IsMatch(line, @"^\s*\[\s*(server|admin|resources)\s*\]\s*(#.*)?$"))) return null;
                    if (File.Exists(json))
                    {
                        // A launcher can have its own config.json next to Open-Shen.
                        RequireLocal(json, false);
                        using var other = File.OpenRead(json);
                        if (other.Length > 1048576 || Fields(other, "server.http.bindPort", "folderStructure.data").Count != 0)
                            return null;
                    }
                    return new ServerDirectory { Root = root, IsShen = true, Resources = ShenResources(root) };
                }

                var fields = new Dictionary<string, string>();
                if (File.Exists(json))
                {
                    RequireLocal(json, false);
                    using var config = File.OpenRead(json);
                    if (config.Length > 1048576) return null;
                    fields = Fields(config, "server.http.bindPort", "folderStructure.data", "folderStructure.resources");
                }
                string data = Subfolder(root, fields, "data");
                string resources = Subfolder(root, fields, "resources");
                // A generic config.json beside the launcher is not a server marker.
                if (!fields.ContainsKey("server.http.bindPort") &&
                    !(fields.ContainsKey("folderStructure.data") && fields.ContainsKey("folderStructure.resources")) &&
                    !(Existing(data, "Banners.json", "Shop.json", "Drop.json", "ActivityConfig.json", "MonsterDrop.json") != null &&
                      (File.Exists(json) || resources != null && Directory.Exists(resources)))) return null;
                return new ServerDirectory { Root = root, Data = data, Resources = resources };
            }
            catch (Exception) { return null; }
        }

        // Never follow a server-supplied path outside its installation for automatic edits.
        internal static string Subfolder(string root, Dictionary<string, string> fields, string name)
        {
            if (!fields.TryGetValue("folderStructure." + name, out var raw)) raw = name;
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var path = Path.GetFullPath(Path.Combine(root, raw)).TrimEnd('\\');
            string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                for (string part = path; part != null; part = Path.GetDirectoryName(part))
                {
                    if (File.Exists(part)) return null;
                    if (!Directory.Exists(part)) continue;
                    RequireLocal(part, true);
                    return path;
                }
            }
            catch (Exception) { }
            return null;
        }

        internal static string ShenResources(string root, bool readOnlyPack = false)
        {
            string config = Path.Combine(root, "open-shen.toml");
            RequireLocal(config, false);
            if (new FileInfo(config).Length > 1048576) throw new InvalidDataException();
            bool resources = false;
            foreach (var line in File.ReadLines(config).Select(s => s.Trim()))
            {
                if (line.StartsWith("[")) resources = Regex.IsMatch(line, @"^\[\s*resources\s*\]\s*(#.*)?$");
                if (!resources) continue;
                var match = Regex.Match(line, @"^path\s*=\s*([""'])(.+?)\1\s*(#.*)?$");
                if (!match.Success) continue;
                var path = match.Groups[2].Value;
                if (match.Groups[1].Value == "\"") path = JsonConvert.DeserializeObject<string>("\"" + path + "\"");
                // The read-only schedule viewer also supports separately installed resource packs.
                if (readOnlyPack) return Path.GetFullPath(Path.Combine(root, path));
                return Subfolder(root, new Dictionary<string, string> { ["folderStructure.resources"] = path }, "resources");
            }
            return null;
        }

        private static string Existing(string folder, params string[] names)
        {
            if (folder == null) return null;
            foreach (var name in names)
            {
                var path = Path.Combine(folder, name);
                if (!File.Exists(path)) continue;
                try
                {
                    RequireLocal(path, false);
                    return path;
                }
                catch (Exception) { }
            }
            return null;
        }

        internal string DataFolder => Directory.Exists(Data) ? Data : Root ?? "";
        internal string Banners => Bound ? Existing(Data, "Banners.json") : Settings.Default.BannersJsonPath;
        internal string Activity => Bound ? Existing(Data, "ActivityConfig.json") : Settings.Default.ActivityConfigJsonPath;
        internal string Shop => Bound ? Existing(Data, "Shop.json") : Settings.Default.ShopJsonPath;
        internal string ShopSource => Existing(Resources, @"ExcelBinOutput\ShopGoodsExcelConfigData.json") ??
            Existing(Data, "ShopGoodsData.txt");
        internal string LegacyDrops => Bound ? Existing(Data, "Drop.json") : Settings.Default.DropJsonPath;
        internal string TextMaps
        {
            get
            {
                if (!Bound) return Settings.Default.ResourcesDirPath;
                if (Resources == null) return null;
                try
                {
                    RequireLocal(Path.Combine(Resources, "TextMap"), true);
                    return Resources;
                }
                catch (Exception) { return null; }
            }
        }

        internal string[] Drops => new[]
        {
            LegacyDrops, Existing(Data, "MonsterDrop.json"), Existing(Data, "ChestDrop.json"),
            Existing(Data, "DungeonDrop.json"), Existing(Data, "EnergyDrop.json"),
            Existing(Resources, @"Server\DropSubfieldMapping.json"),
            Existing(Resources, @"ExcelBinOutput\DropTableExcelConfigData.json"),
            Existing(Resources, @"ExcelBinOutput\DropSubTableExcelConfigData.json"),
            Existing(Resources, @"ExcelBinOutput\DropMaterialExcelConfigData.json")
        }.Where(p => !string.IsNullOrEmpty(p)).ToArray();

        internal static void RequireLocal(string path, bool directory)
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

        // Parse only explicitly requested fields. Never render configuration values or parse errors.
        internal static Dictionary<string, string> Fields(Stream stream, params string[] allowed)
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
    }
}
