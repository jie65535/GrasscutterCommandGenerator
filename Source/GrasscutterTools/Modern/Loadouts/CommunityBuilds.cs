// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    // CharacterBuilder's own format is used for the bundled, imported and shared libraries.
    // No text from a build is ever forwarded to the command bar.
    internal sealed partial class CommunityBuilds
    {
        internal const int MaxSize = 2 * 1024 * 1024;
        internal static string LocalPath => Common.GetAppDataFile("CharacterBuilder.imports.json");
        internal static string UpdatesPath => Common.GetAppDataFile("CharacterBuilder.updates.json");
        internal const string Upstream = "https://raw.githubusercontent.com/kaedari1/CharacterBuilderUpdate/main/src/main/resources/builds.json";

        internal static async Task<CommunityBuilds> Download()
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxSize };
            return Parse(await client.GetStringAsync(Upstream).ConfigureAwait(false));
        }

        // A single known upstream revision omits the final root brace. Never silently
        // repair other truncated downloads or a user's unfinished file.
        private static string FixKnownSnapshot(string text)
        {
            string canonical = text.Replace("\r\n", "\n").Trim();
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace("-", "");
            return hash == "C3700A5A8D5EDA3F33588D32E3B8F9A9AAB7440478CA6B0ED4BE1353F1499CA4"
                ? canonical + "}" : text;
        }

        internal static readonly Lazy<Task<CommunityBuilds>> Bundled = new(() => Task.Run(() =>
        {
            using var resources = new GameText();
            var library = Parse(resources.ReadBuilds());
            var equipment = Parse(resources.ReadEquipmentBuilds());
            library.Sets.AddRange(equipment.Sets);
            library.Skipped.AddRange(equipment.Skipped);
            return library;
        }));

        internal sealed class Set
        {
            internal int Avatar;
            internal int Weapon;
            internal string Name;
            internal List<ArtifactBuild> Pieces;
            public override string ToString() => Name + "   ·   " + LoadoutStats.Summary(Pieces).Split('\n')[0].Trim();
        }

        internal readonly List<Set> Sets = new();
        internal readonly List<string> Skipped = new();

        internal static string AvatarKey(int id)
        {
            // Prototypes reuse normal portraits. Their library key must retain
            // identity instead of colliding with another character's icon name.
            if (CatalogTraits.Character(id) is { Formal: false } prototype)
                return "Avatar_" + prototype.FullId.ToString(CultureInfo.InvariantCulture);
            const string prefix = "UI_AvatarIcon_";
            var icon = OnlineIcons.AssetName("Avatar/" + id);
            return icon?.StartsWith(prefix, StringComparison.Ordinal) == true ? icon.Substring(prefix.Length) : null;
        }

        internal static CommunityBuilds Read(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxSize) throw new InvalidDataException("builds.json > 2 MiB");
            using var reader = new StreamReader(stream);
            return Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase)
                ? ParseText(reader.ReadToEnd()) : Parse(reader.ReadToEnd());
        }

        internal static CommunityBuilds Parse(string text)
        {
            if (text.Length > MaxSize) throw new InvalidDataException("builds.json > 2 MiB");
            using var reader = new JsonTextReader(new StringReader(FixKnownSnapshot(text)))
            {
                MaxDepth = 8, DateParseHandling = DateParseHandling.None
            };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new InvalidDataException("builds.json");
            var result = new CommunityBuilds();
            var ids = GameData.Avatars.Ids.Where(id => AvatarKey(id) != null)
                .ToDictionary(AvatarKey, id => id, StringComparer.OrdinalIgnoreCase);
            foreach (var avatar in root.Properties())
            {
                if (avatar.Name == "If you want to add new builds name this field character name") continue;
                if (avatar.Value is not JObject options) throw new InvalidDataException("builds.json");
                foreach (var option in options.Properties())
                {
                    int weapon = 0;
                    JToken data = option.Value;
                    // Only our local library carries optional weapon metadata.
                    if (data is JObject extra && extra["weapon"]?.Type == JTokenType.Integer &&
                        Number(extra["weapon"].ToString(), out weapon)) data = extra["pieces"];
                    if (ids.TryGetValue(avatar.Name, out int id) &&
                        (weapon == 0 ? ValidName(option.Name) : ValidTextTitle(option.Name) && ValidWeapon(id, weapon)) &&
                        data is JArray { Count: 5 } lines && lines.All(x => x.Type == JTokenType.String))
                    {
                        var pieces = lines.Select(x => ParsePiece((string)x, option.Name)).ToList();
                        if (pieces.All(x => x != null) && pieces.Select(x => x.Slot).Distinct().Count() == 5)
                        {
                            result.Sets.Add(new Set { Avatar = id, Weapon = weapon, Name = option.Name, Pieces = pieces });
                            continue;
                        }
                    }
                    result.Skipped.Add(avatar.Name + " / " + option.Name);
                }
            }
            return result;
        }

        internal static CommunityBuilds Merge(params CommunityBuilds[] libraries)
        {
            var result = new CommunityBuilds();
            result.Sets.AddRange(libraries.SelectMany(lib => lib.Sets)
                .GroupBy(build => (build.Avatar, build.Name)).Select(g => g.Last()));
            return result;
        }

        internal void Save(string path)
        {
            var root = new JObject();
            foreach (var avatar in Sets.GroupBy(s => s.Avatar))
            {
                var options = new JObject();
                foreach (var build in avatar)
                    options[build.Name] = build.Weapon == 0 ? Codes(build.Pieces)
                        : new JObject { ["weapon"] = build.Weapon, ["pieces"] = Codes(build.Pieces) };
                root[AvatarKey(avatar.Key)] = options;
            }
            var json = root.ToString(Formatting.Indented);
            if (Encoding.UTF8.GetByteCount(json) > MaxSize) throw new InvalidDataException("builds.json > 2 MiB");
            Loadout.SaveText(path, json);
        }

        private static JArray Codes(IEnumerable<ArtifactBuild> pieces) =>
            new(pieces.Select(piece => Loadout.PieceCommand(piece).Substring("/give ".Length)));

        private static bool ValidName(string name) => name.Length is > 0 and <= 90 &&
            name.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-');

        // Trial five-star pieces use a separate ID range excluded by GameResources.
        // These mappings match setId and equipType in ReliquaryExcelConfigData.
        private static int ResolvePiece(int id)
        {
            if (GameData.Artifacts[id] != ItemMap.EmptyName) return id;
            int set = (id / 10) switch
            {
                2362 => 20, 2363 => 21, 2337 => 79, 2345 => 71, 2351 => 57, 2352 => 55, 2353 => 90,
                2354 => 91, 2355 => 92, 2356 => 93, 2377 => 40,
                2378 => 41, 2379 => 42, 2465 => 76, 2467 => 81, 2476 => 75,
                _ => 0
            };
            return set == 0 ? 0 : set * 1000 + 500 + id % 10 * 10 + 4;
        }

        private static bool Number(string text, out int n) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n);

        private static ArtifactBuild ParsePiece(string line, string name)
        {
            if (string.IsNullOrEmpty(line) || line.Length > 300) return null;
            var tokens = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2 || !Number(tokens[0], out int raw)) return null;
            int id = ResolvePiece(raw);
            if (id == 0 || GameData.Artifacts[id] == ItemMap.EmptyName) return null;
            var piece = new ArtifactBuild
            {
                Name = name, SourceId = id, SetId = id / 1000, Stars = id / 100 % 10, Slot = id / 10 % 10, Level = -1
            };
            if (piece.Slot is < 1 or > 5 || GameData.ArtifactCats[piece.SetId] == ItemMap.EmptyName) return null;
            foreach (var token in tokens.Skip(1))
            {
                if (token.StartsWith("lv", StringComparison.OrdinalIgnoreCase))
                {
                    if (piece.Level >= 0 || !Number(token.Substring(2), out int level) || level > 21) return null;
                    piece.Level = level;
                }
                else if (piece.MainId == 0)
                {
                    if (!Number(token, out int main) || GameData.ArtifactMainAttribution[main] == ItemMap.EmptyName) return null;
                    piece.MainId = main;
                }
                else
                {
                    // The community "echoes" set has a stray comma after its last count.
                    string[] roll = token.EndsWith(",", StringComparison.Ordinal) && token.IndexOf(',') != token.Length - 1
                        ? token.Substring(0, token.Length - 1).Split(',') : token.Split(',');
                    if (roll.Length > 2 || !Number(roll[0], out int stat) ||
                        GameData.ArtifactSubAttribution[stat] == ItemMap.EmptyName) return null;
                    int count = 1;
                    if (roll.Length == 2 && (!Number(roll[1], out count) || count is < 1 or > 1000)) return null;
                    var existing = piece.Rolls.FirstOrDefault(r => r.Id == stat);
                    if (existing != null)
                    {
                        if (existing.Count + count > 1000) return null;
                        existing.Count += count;
                    }
                    else
                    {
                        if (piece.Rolls.Count == 4) return null;
                        piece.Rolls.Add(new ArtifactBuild.Roll { Id = stat, Count = count });
                    }
                }
            }
            return piece.MainId == 0 || piece.Level < 0 ? null : piece;
        }

        internal static string Export(Loadout plan, string name)
        {
            // CharacterBuilder routes non-lv20 strings to a different parser (Snoo).
            if (!ValidName(name) || plan.Pieces.Count != 5 || !plan.Available || AvatarKey(plan.AvatarId) == null
                || plan.Pieces.Any(p => p.Level != 20 || p.MainId == 0))
                throw new InvalidDataException("CharacterBuilder");
            var data = new JObject { [AvatarKey(plan.AvatarId)] = new JObject { [name] = Codes(plan.Pieces) } };
            var json = data.ToString(Formatting.Indented);
            if (Parse(json).Sets.Count != 1) throw new InvalidDataException("CharacterBuilder");
            return json;
        }
    }
}
