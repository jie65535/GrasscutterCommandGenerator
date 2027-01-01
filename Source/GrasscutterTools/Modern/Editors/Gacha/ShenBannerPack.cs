// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GrasscutterTools.Core.Storage;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    /// <summary>Read-only subset of the Open-Shen resource pack. IDs are item (card) IDs, not avatar IDs.</summary>
    internal sealed class ShenBannerPack
    {
        internal string Folder;
        internal readonly List<ShenBanner> Banners = new();
        internal readonly HashSet<uint> Permanent = new() { 803, 893 };
        internal int Skipped;

        private static string Resolve(string root)
        {
            ServerDirectory.RequireLocal(root, true);
            string config = Path.Combine(root, "open-shen.toml");
            if (File.Exists(config))
            {
                root = ServerDirectory.ShenResources(root, readOnlyPack: true) ?? root;
                ServerDirectory.RequireLocal(root, true);
            }
            if (File.Exists(Path.Combine(root, "GachaScheduleConfig.json"))) return root;
            var folder = Path.Combine(root, "Server");
            ServerDirectory.RequireLocal(folder, true);
            return folder;
        }

        // Only the 7.2 codec lacks panel A316 onwards. Prefer the pack manifest
        // over the installation directory, including when Server was picked directly.
        private static bool Uses72Panels(string folder)
        {
            var pack = new DirectoryInfo(folder);
            if (pack.Name.Equals("Server", StringComparison.OrdinalIgnoreCase)) pack = pack.Parent;
            if (pack == null) return true;
            string manifest = Path.Combine(pack.FullName, "pack.toml");
            if (!File.Exists(manifest)) return !Regex.IsMatch(pack.Name, @"^7\.3(?:\.|$)");
            ServerDirectory.RequireLocal(manifest, false);
            using var input = File.OpenRead(manifest);
            if (input.Length > 1024 * 1024) throw new InvalidDataException();
            using var reader = new StreamReader(input);
            bool inPack = false;
            while (reader.ReadLine() is string raw)
            {
                string line = raw.Trim();
                if (line.StartsWith("[")) inPack = Regex.IsMatch(line, @"^\[pack\]\s*(?:#.*)?$");
                if (!inPack) continue;
                var version = Regex.Match(line, @"^client_version\s*=\s*([""'])(\d+\.\d+(?:\.\d+)?)\1\s*(?:#.*)?$");
                if (version.Success && Version.TryParse(version.Groups[2].Value, out var client))
                    return client.Major == 7 && client.Minor == 2;
            }
            return true;
        }

        internal static ShenBannerPack Read(string root)
        {
            var pack = new ShenBannerPack { Folder = Resolve(root) };
            JArray Rows(string name)
            {
                string file = Path.Combine(pack.Folder, name + ".json");
                ServerDirectory.RequireLocal(file, false);
                using var input = File.OpenRead(file);
                if (input.Length > 32 * 1024 * 1024) throw new InvalidDataException();
                using var text = new StreamReader(input);
                using var reader = new JsonTextReader(text) { MaxDepth = 32 };
                var rows = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new InvalidDataException();
                return rows;
            }

            var pools = Rows("GachaPool").GroupBy(r => (uint)r["poolId"]).ToDictionary(g => g.Key,
                g => g.Select(r => new ShenBanner.Item((int)r["itemId"], (string)r["itemType"], (uint)r["weight"])).ToArray());
            var rules = Rows("GachaProbRuleConfig").ToDictionary(r => (uint)r["gachaProbRuleId"],
                r => r["itemTypes"].Select(t => (string)t["gachaItemType"]).ToArray());
            bool use72 = Uses72Panels(pack.Folder);
            var ids = new HashSet<uint>();
            foreach (var row in Rows("GachaScheduleConfig"))
            {
                uint id = (uint)row["id"];
                if (id == 0 || !ids.Add(id)) throw new InvalidDataException();
                if (row["permanentScheduleId"]?.Value<uint?>() is uint permanent && permanent != 0)
                {
                    pack.Permanent.Add(permanent);
                    continue;
                }
                int type = (string)row["gachaType"] switch
                {
                    "GACHA_TYPE_ACTIVITY_AVATAR" => 301,
                    "GACHA_TYPE_ACTIVITY_WEAPON" => 302,
                    "GACHA_TYPE_SPECIAL_ACTIVITY_AVATAR" => 400,
                    _ => 0
                };
                if (type == 0) continue;

                int[] Up(int stars) => row["gachaUpConfig"].SingleOrDefault(r =>
                    (string)r["itemParentType"] == "GACHA_ITEM_PARENT_S" + stars)?["itemList"]?.Values<int>().ToArray() ?? Array.Empty<int>();
                var banner = new ShenBanner
                {
                    Id = id, Type = type, Five = Up(5), Four = Up(4),
                    Pool = pools[(uint)row["gachaPoolId"]], Draws = rules[(uint)row["gachaProbRuleId"]]
                };
                // Same client art cutoff as open-shen-feature-gacha::banner::client_ships.
                bool Missing(string path)
                {
                    if (!use72) return false;
                    var hit = Regex.Match(path ?? "", @"^(?:UI_Tab_)?GachaShowPanel_A(\d+)$");
                    return uint.TryParse(hit.Groups[1].Value, out uint n) && n >= 316;
                }
                if (Missing((string)row["gachaPrefabPath"]) || Missing((string)row["gachaPreviewPrefabPath"]) ||
                    !banner.Accepts(banner.Five, banner.Four)) pack.Skipped++;
                else pack.Banners.Add(banner);
            }
            if (pack.Banners.Count == 0) throw new InvalidDataException();
            return pack;
        }
    }

    internal sealed class ShenBanner
    {
        internal sealed class Item
        {
            internal readonly int Id, Stars;
            internal readonly string Type;
            internal readonly uint Weight;
            internal Item(int id, string type, uint weight)
            {
                Id = id;
                Type = type;
                Weight = weight;
                Stars = type switch
                {
                    "GACHA_ITEM_AVATAR_S5" or "GACHA_ITEM_WEAPON_S5" => 5,
                    "GACHA_ITEM_AVATAR_S4" or "GACHA_ITEM_WEAPON_S4" => 4,
                    _ => 3
                };
            }
        }

        internal uint Id;
        internal int Type;
        internal int[] Five, Four;
        internal Item[] Pool;
        internal string[] Draws;

        /// <summary>Mirror check_draws. Each probability branch still needs a weighted non-featured result.</summary>
        internal bool Accepts(int[] five, int[] four)
        {
            bool Valid(int[] items, int stars) => items.All(id => id > 0 && Pool.Any(p => p.Id == id && p.Stars == stars));
            var up = new HashSet<int>(five.Concat(four));
            if (five.Length != Five.Length || four.Length != Four.Length || up.Count != five.Length + four.Length ||
                !Valid(five, 5) || !Valid(four, 4) || Draws.Length == 0) return false;
            return Draws.All(t => Pool.Where(p => p.Type == t && !up.Contains(p.Id)).Sum(p => (long)p.Weight)
                is > 0 and <= uint.MaxValue);
        }
    }
}
