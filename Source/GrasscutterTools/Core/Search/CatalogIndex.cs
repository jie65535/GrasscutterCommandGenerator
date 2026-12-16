// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace GrasscutterTools.Core.Search
{
    // Detached from the page and its controls. Duplicate IDs may have different names.
    internal sealed class CatalogDocument
    {
        internal string Id { get; }
        internal string Kind { get; }
        internal string Name { get; }
        internal string? Group { get; }
        internal string Key { get; }

        internal CatalogDocument(string kind, string name, string id, string? group = null)
        {
            Kind = kind;
            Name = name;
            Id = id;
            Group = group;
            Key = kind + "/" + id;
        }
    }

    internal sealed class CatalogIndex
    {
        // A basic search is always available, even when the optional name index fails.
        internal static readonly CatalogIndex Basic = new(0);
        private readonly Dictionary<CatalogDocument, string> termsByDocument;

        private CatalogIndex(int count) => termsByDocument = new(count);

        internal static CatalogIndex Build(IReadOnlyList<CatalogDocument> source, TextReader reader,
            Func<CatalogDocument, (string Chinese, string English)> names, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var sounds = new Dictionary<char, string>();
            while (reader.ReadLine() is string line)
            {
                token.ThrowIfCancellationRequested();
                if (line.StartsWith("#") || line.Length == 0) continue;
                int split = line.IndexOf(' ');
                if (split <= 0) continue;
                var sound = line.Substring(0, split);
                for (int i = split + 1; i < line.Length; i++) sounds[line[i]] = sound;
            }

            var index = new CatalogIndex(source.Count);
            var full = new StringBuilder();
            var initials = new StringBuilder();
            foreach (var item in source)
            {
                token.ThrowIfCancellationRequested();
                string name = item.Name;
                string extra = "";
                if (item.Kind is "Avatar" or "Weapon")
                {
                    var pair = names(item);
                    name = pair.Chinese ?? name;
                    extra = (name + "|" + pair.English).ToLowerInvariant();
                }
                full.Clear();
                initials.Clear();
                foreach (char ch in name)
                {
                    if (!sounds.TryGetValue(ch, out var syllable)) continue;
                    full.Append(syllable);
                    initials.Append(syllable[0]);
                }
                if (full.Length != 0 || extra.Length != 0)
                    index.termsByDocument[item] = $"{initials}|{full}|{extra}";
            }
            token.ThrowIfCancellationRequested();
            return index;
        }

        private static string? Nicknames(string key) => key switch
        {
            "Item/223" => "粉球 粉纠缠 纠缠 粉糾纏 糾纏 fenqiu",
            "Item/224" => "蓝球 藍球 相遇 lanqiu",
            "Item/201" => "原石 primogem primogems",
            "Item/202" => "金币 金幣 mora",
            "Item/106" => "体力 體力 树脂 樹脂",
            "Item/104003" => "紫书 紫書 大经验书 大經驗書",
            "Item/107009" => "月亮 小月亮",
            "Avatar/1022" => "风神 風神 巴巴托斯",
            "Avatar/1030" => "岩神 岩王帝君 帝君 摩拉克斯",
            "Avatar/1033" => "公子",
            "Avatar/1036" => "chongyun cy",
            "Avatar/1052" => "雷神 雷电影 雷電影 影",
            "Avatar/1073" => "草神 小草神 小吉祥草王",
            "Avatar/1075" => "散兵 阿帽",
            "Avatar/1087" => "水龙王 水龍王 那维 那維",
            "Avatar/1089" => "水神 芙芙",
            "Avatar/4106" => "火神",
            _ => null
        };

        internal IEnumerable<T> Find<T>(IEnumerable<T> source, Func<T, CatalogDocument> document,
            string query, bool global, ISet<string>? domains = null)
        {
            bool digits = query.All(char.IsDigit);
            string key = query.ToLowerInvariant();
            bool latin = key.All(ch => ch >= 'a' && ch <= 'z');
            int Rank(CatalogDocument item)
            {
                if (item.Id == query || item.Name.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
                if (domains != null && item.Kind == "Dungeon" && item.Group != null && domains.Contains(item.Group)) return 1;
                if (digits && item.Id.Contains(query)) return item.Id.StartsWith(query, StringComparison.Ordinal) ? 2 : 4;
                int hit = item.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                if (hit == 0) return 2;
                if (hit > 0 && item.Kind == "Avatar" && item.Name[hit - 1] == ' ' && hit + query.Length == item.Name.Length) return 1;
                if (hit > 0) return 3;
                if (digits) return -1;
                if (Nicknames(item.Key)?.Split(' ').Contains(key) == true) return 1;
                if (!termsByDocument.TryGetValue(item, out string terms)) return -1;
                if (!latin && item.Kind != "Avatar" && item.Kind != "Weapon") return -1;
                int start = terms.IndexOf(key, StringComparison.Ordinal);
                if (start < 0) return -1;
                bool prefix = start == 0 || terms[start - 1] == '|';
                int end = start + key.Length;
                if ((prefix || (item.Kind == "Avatar" && terms[start - 1] == ' ')) &&
                    (end == terms.Length || terms[end] == '|')) return 1;
                if (prefix || terms[start - 1] == ' ') return 4;
                return key.Length > 1 ? 5 : -1;
            }
            return source.Select(item => (item, rank: Rank(document(item)))).Where(hit => hit.rank >= 0)
                .OrderBy(hit => hit.rank)
                .ThenBy(hit => PreferSpecialized(document(hit.item), hit.rank) ? 0 : 1)
                .Select(hit => hit.item);

            // Keep stable order except for the specialized global inspector or an exact
            // domain name that is also a scene. A numeric ID keeps the original order.
            bool PreferSpecialized(CatalogDocument item, int rank) =>
                global && (item.Kind is "Avatar" or "Weapon" ||
                    (!digits && rank == 0 && item.Kind == "Dungeon" && item.Group != null));
        }
    }
}
