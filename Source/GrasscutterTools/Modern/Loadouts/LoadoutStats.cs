// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal static class LoadoutStats
    {
        private static string SubLabel => UiText.Builds.Substats;

        private static string Lookup(ItemMap map, int id) =>
            map[id] == ItemMap.EmptyName ? "#" + id : map[id];

        // Parse only the distinct affix IDs in use. ItemMap already indexes the localized resources.
        private static IEnumerable<(string Name, bool Percent, decimal? Value, long Count)> Rolls(IEnumerable<ArtifactBuild> pieces)
        {
            foreach (var group in pieces.Where(p => p.MainId != 0 && p.Rolls != null)
                .SelectMany(p => p.Rolls).Where(r => r != null && r.Count > 0).GroupBy(r => r.Id))
            {
                var text = Lookup(GameData.ArtifactSubAttribution, group.Key);
                int split = text.LastIndexOf('+');
                var name = split > 0 ? text.Substring(0, split).Trim() : text;
                // Resolve known tiers before reading captions such as "7.8%". Apply rounding only after summing.
                if (ArtifactRolls.Value(group.Key) is decimal precise)
                {
                    yield return (name, ArtifactRolls.Percent(group.Key), precise, group.Sum(r => (long)r.Count));
                    continue;
                }
                var raw = split > 0 ? text.Substring(split + 1).Trim() : "";
                bool percent = raw.EndsWith("%", StringComparison.Ordinal);
                if (percent) raw = raw.Substring(0, raw.Length - 1).Trim();
                decimal? value = null;
                // Some translations encode flat DEF 961010 as 5787.0%. Show the roll count in that case.
                if (!(group.Key == 961010 && percent) &&
                    decimal.TryParse(raw.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n))
                    value = n;
                yield return (name, percent, value, group.Sum(r => (long)r.Count));
            }
        }

        private static string Format(decimal value, bool percent) =>
            "+" + value.ToString("0.############################", Localization.LocalizationService.Language) + (percent ? "%" : "");

        internal static string Summary(IEnumerable<ArtifactBuild> pieces, bool full = false)
        {
            var equipped = pieces?.Where(p => p != null).ToArray();
            if (equipped == null || equipped.Length == 0) return "";
            string sets = string.Join("  ·  ", equipped.GroupBy(p => p.SetId).OrderByDescending(g => g.Count())
                .Select(g => $"{Lookup(GameData.ArtifactCats, g.Key)} ×{g.Count()}"));
            var stats = Rolls(equipped).GroupBy(r => (r.Name, r.Percent))
                .OrderByDescending(g => g.Sum(r => r.Count)).ToArray();
            if (stats.Length == 0) return sets;
            var terms = stats.Select(g => g.Key.Name + " " + (g.All(r => r.Value.HasValue)
                ? Format(g.Sum(r => r.Value.Value * r.Count), g.Key.Percent)
                : "×" + g.Sum(r => r.Count)));
            return sets + Environment.NewLine + SubLabel + "  " + string.Join(full ? Environment.NewLine : "  ·  ", terms);
        }

        // Sum tiers by property before comparing. A change of roll order alone
        // does not change the value shown in the review.
        internal static string Changes(ArtifactBuild before, ArtifactBuild after)
        {
            var changes = new List<string>();
            if (before.Level != after.Level) changes.Add($"+{before.Level} → +{after.Level}");
            string oldMain = Lookup(GameData.ArtifactMainAttribution, before.MainId).Trim();
            string newMain = Lookup(GameData.ArtifactMainAttribution, after.MainId).Trim();
            if (oldMain != newMain) changes.Add(UiText.Builds.MainStat + " " + oldMain + " → " + newMain);

            static Dictionary<int, decimal> Totals(ArtifactBuild piece) => piece.Rolls
                .GroupBy(r => r.Id / 10 % 100).ToDictionary(g => g.Key, g => g.Sum(r => ArtifactRolls.Value(r.Id).Value * r.Count));
            var oldValues = Totals(before);
            var newValues = Totals(after);
            foreach (var group in before.Rolls.Concat(after.Rolls).GroupBy(r => r.Id / 10 % 100))
            {
                oldValues.TryGetValue(group.Key, out decimal oldValue);
                newValues.TryGetValue(group.Key, out decimal newValue);
                if (oldValue == newValue) continue;
                int id = group.First().Id;
                bool percent = ArtifactRolls.Percent(id);
                var name = Lookup(GameData.ArtifactSubAttribution, id).Split('+')[0].Trim();
                changes.Add(name + " " + ArtifactRolls.Format(oldValue, percent) + " → " + ArtifactRolls.Format(newValue, percent));
            }
            if (changes.Count == 0) return UiText.Builds.ShenFitSameTotal;
            return UiText.Builds.ShenFitChanges + "  ·  " + string.Join("  ·  ", changes);
        }

        internal static string Review(ArtifactBuild piece)
        {
            var lines = Detail(piece).Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 3) return lines.LastOrDefault() ?? "";
            if (lines[2] != SubLabel) return string.Join(Environment.NewLine, lines.Skip(1));
            return lines[1] + Environment.NewLine + SubLabel + "   " +
                string.Join("   ·   ", lines.Skip(3).Select(x => x.Trim()));
        }

        internal static string Detail(ArtifactBuild piece)
        {
            if (piece == null) return "";
            var main = piece.MainId == 0 ? UiText.Builds.Random :
                Lookup(GameData.ArtifactMainAttribution, piece.MainId);
            var lines = new List<string>
            {
                Lookup(GameData.ArtifactCats, piece.SetId) + "  ·  " + piece.PartName,
                UiText.Builds.MainStat + "  " + main
            };
            if (piece.MainId == 0 && piece.Rolls?.Count > 0)
                lines.Add(UiText.Builds.RandomMainStatOmitsSubstatsFromThe);
            foreach (var roll in Rolls(new[] { piece }))
            {
                if (lines.Count == 2) lines.Add(SubLabel);
                var value = roll.Value;
                string line = "  " + roll.Name;
                if (value.HasValue) line += " " + Format(value.Value, roll.Percent);
                line += " ×" + roll.Count;
                if (value.HasValue && roll.Count > 1) line += "  =  " + Format(value.Value * roll.Count, roll.Percent);
                lines.Add(line);
            }
            return string.Join(Environment.NewLine, lines);
        }
    }
}
