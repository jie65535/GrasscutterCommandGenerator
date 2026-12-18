// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal sealed partial class CommunityBuilds
    {
        // foxievi / calciumcat lists: English title, one weapon and five pieces.
        // Parse data only. Never store a command, target, separator or free-form argument.
        internal static CommunityBuilds ParseText(string text)
        {
            if (text.Length > MaxSize) throw new InvalidDataException("TXT > 2 MiB");
            var result = new CommunityBuilds();
            var names = new ItemMap(Properties.Resources.ResourceManager.GetString("Avatar", CultureInfo.GetCultureInfo("en-US")));
            var aliases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (int i in Enumerable.Range(0, names.Ids.Length).OrderByDescending(i => CatalogTraits.Formal(names.Ids[i])))
            {
                string name = names.Names[i];
                // A trial copy can have exactly the same name as the normal character.
                if (aliases.ContainsKey(name)) continue;
                aliases[name] = names.Ids[i];
                var last = name.Split(' ').Last();
                if (last is "Kazuha" or "Heizou" or "Mizuki" or "Itto" or "Kokomi" or "Ayato" or "Ayaka")
                    aliases[last] = names.Ids[i];
                if (name == "Xingqiu") aliases["Xingqui"] = names.Ids[i];
            }
            var sorted = aliases.Keys.OrderByDescending(k => k.Length).ToArray();
            var seen = new HashSet<(int, string)>();
            var rows = new List<string[]>();
            string title = null;
            using var reader = new StringReader(text);
            while (reader.ReadLine() is string raw)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("/", StringComparison.Ordinal))
                {
                    if (rows.Count <= 6) rows.Add(line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                    continue;
                }
                Finish();
                title = line;
            }
            Finish();
            return result;

            void Finish()
            {
                if (rows.Count == 0) return;
                var issue = ParseSet();
                if (issue != null) result.Skipped.Add(issue + " · " + title);
                rows.Clear();
            }

            string ParseSet()
            {
                var invalid = UiText.Builds.InvalidFormat;
                if (title == null || !ValidTextTitle(title) || rows.Count != 6 ||
                    rows.Any(row => row.Length < 5 || row[0] != "/give")) return invalid;
                var name = sorted.FirstOrDefault(n => title.StartsWith(n + " ", StringComparison.OrdinalIgnoreCase));
                if (name == null || !aliases.TryGetValue(name, out int avatar) || AvatarKey(avatar) == null)
                    return UiText.Builds.UnknownCharacter;
                var gear = rows[0];
                if (gear.Length != 5 || gear[2] != "x1" || gear[3] != "lv90" || gear[4] != "r5" ||
                    !Number(gear[1], out int weapon) || !ValidWeapon(avatar, weapon))
                    return UiText.Builds.WeaponMismatch;
                var pieces = new List<ArtifactBuild>();
                foreach (var row in rows.Skip(1))
                {
                    if (row[3] != "x1" || !row[2].StartsWith("lv", StringComparison.Ordinal) ||
                        !Number(row[2].Substring(2), out int level)) return invalid;
                    if (level > 20) return UiText.Builds.LevelAbove20;
                    if (row.Length > 9) return UiText.Builds.OverFourSubstats;
                    var piece = ParsePiece(string.Join(" ", row.Skip(1).Where((_, i) => i != 2)), title);
                    if (piece == null || !piece.Available || pieces.Any(p => p.Slot == piece.Slot)) return invalid;
                    pieces.Add(piece);
                }
                if (!seen.Add((avatar, title))) return invalid;
                result.Sets.Add(new Set { Avatar = avatar, Weapon = weapon, Name = title, Pieces = pieces });
                return null;
            }
        }

        private static bool ValidWeapon(int avatar, int weapon) =>
            GameData.Weapons.Ids.Contains(weapon) &&
            (LoadoutWeapons.Type(avatar) == 0 || LoadoutWeapons.Type(avatar) == CatalogTraits.Weapon(weapon));

        private static bool ValidTextTitle(string title) => title.Length is > 0 and <= 90 &&
            title.All(c => char.IsLetterOrDigit(c) || " -_/.()+'✦".Contains(c));
    }
}
