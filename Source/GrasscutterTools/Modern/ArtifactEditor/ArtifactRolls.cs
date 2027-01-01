// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GrasscutterTools.Modern
{
    internal static class ArtifactRolls
    {
        // ReliquaryAffixExcelConfigData, regular depots 101, 201, 301, 401 and 501.
        // Keys omit the last digit (tier, starting at 1). Values are hundredths of
        // a point or percentage point. The translated captions are already rounded.
        private static readonly Dictionary<int, int[]> Tiers = new()
        {
            [10102] = new[] { 2390, 2988 },
            [10103] = new[] { 117, 146 },
            [10105] = new[] { 156, 195 },
            [10106] = new[] { 117, 146 },
            [10108] = new[] { 185, 231 },
            [10109] = new[] { 146, 182 },
            [10120] = new[] { 78, 97 },
            [10122] = new[] { 155, 194 },
            [10123] = new[] { 130, 162 },
            [10124] = new[] { 466, 583 },
            [20102] = new[] { 5019, 6095, 7170 },
            [20103] = new[] { 163, 198, 233 },
            [20105] = new[] { 327, 397, 467 },
            [20106] = new[] { 163, 198, 233 },
            [20108] = new[] { 389, 472, 556 },
            [20109] = new[] { 204, 248, 291 },
            [20120] = new[] { 109, 132, 155 },
            [20122] = new[] { 218, 264, 311 },
            [20123] = new[] { 181, 220, 259 },
            [20124] = new[] { 653, 793, 933 },
            [30102] = new[] { 10038, 11472, 12906, 14340 },
            [30103] = new[] { 245, 280, 315, 350 },
            [30105] = new[] { 654, 747, 840, 934 },
            [30106] = new[] { 245, 280, 315, 350 },
            [30108] = new[] { 778, 889, 1000, 1111 },
            [30109] = new[] { 306, 350, 393, 437 },
            [30120] = new[] { 163, 186, 210, 233 },
            [30122] = new[] { 326, 373, 420, 466 },
            [30123] = new[] { 272, 311, 350, 389 },
            [30124] = new[] { 979, 1119, 1259, 1399 },
            [40102] = new[] { 16730, 19120, 21510, 23900 },
            [40103] = new[] { 326, 373, 420, 466 },
            [40105] = new[] { 1089, 1245, 1400, 1556 },
            [40106] = new[] { 326, 373, 420, 466 },
            [40108] = new[] { 1296, 1482, 1667, 1852 },
            [40109] = new[] { 408, 466, 525, 583 },
            [40120] = new[] { 218, 249, 280, 311 },
            [40122] = new[] { 435, 497, 560, 622 },
            [40123] = new[] { 363, 414, 466, 518 },
            [40124] = new[] { 1306, 1492, 1679, 1865 },
            [50102] = new[] { 20913, 23900, 26888, 29875 },
            [50103] = new[] { 408, 466, 525, 583 },
            [50105] = new[] { 1362, 1556, 1751, 1945 },
            [50106] = new[] { 408, 466, 525, 583 },
            [50108] = new[] { 1620, 1852, 2083, 2315 },
            [50109] = new[] { 510, 583, 656, 729 },
            [50120] = new[] { 272, 311, 350, 389 },
            [50122] = new[] { 544, 622, 699, 777 },
            [50123] = new[] { 453, 518, 583, 648 },
            [50124] = new[] { 1632, 1865, 2098, 2331 },
        };

        internal static bool Percent(int id) => id / 10 % 100 is 3 or 6 or 9 or 20 or 22 or 23;

        internal static int[] TierIds(int stars, int group)
        {
            int key = (stars * 100 + 1) * 100 + group;
            return Tiers.TryGetValue(key, out var values) ? Enumerable.Range(key * 10 + 1, values.Length).ToArray() : Array.Empty<int>();
        }

        internal static decimal? Value(int id)
        {
            int tier = id % 10;
            return Tiers.TryGetValue(id / 10, out var values) && tier >= 1 && tier <= values.Length
                ? values[tier - 1] / 100m : null;
        }

        internal static string Format(decimal value, bool percent) =>
            value.ToString("0.##", Localization.LocalizationService.Language) + (percent ? "%" : "");

        internal static bool TryTarget(string text, bool percent, out decimal target)
        {
            text = text.Trim();
            if (percent && (text.EndsWith("%") || text.EndsWith("％")))
                text = text.Substring(0, text.Length - 1).TrimEnd();
            return decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out target) && target > 0;
        }

        internal sealed class Match
        {
            internal decimal Sum;
            internal List<ArtifactBuild.Roll> Rolls;
        }

        internal static Match Nearest(IEnumerable<int> candidates, int stars, int limit, decimal target)
        {
            if (target <= 0) return null;
            return NearestByCount(candidates, stars, limit, target).Where(m => m != null)
                .OrderBy(m => Math.Abs(m.Sum - target)).FirstOrDefault();
        }

        // Four tiers yield only 209 combinations through six rolls. Keep the closest
        // sum for each length so a loadout can share a fixed budget across stats.
        internal static Match[] NearestByCount(IEnumerable<int> candidates, int stars, int limit, decimal target)
        {
            var options = candidates.Distinct().Where(id => id / 100000 == stars && Value(id).HasValue)
                .OrderByDescending(id => id).ToArray();
            if (options.Length is < 1 or > 4 || limit is < 1 or > 6 || target < 0)
                return Array.Empty<Match>();
            var values = options.Select(id => Value(id).Value).ToArray();
            var used = new int[options.Length];
            var best = new Match[limit + 1];
            void Search(int start, int length, int kinds, decimal sum)
            {
                for (int i = start; i < options.Length; i++)
                {
                    decimal next = sum + values[i];
                    int distinct = kinds + (used[i]++ == 0 ? 1 : 0);
                    var previous = best[length];
                    decimal difference = Math.Abs(next - target);
                    if (previous == null || difference < Math.Abs(previous.Sum - target) ||
                        difference == Math.Abs(previous.Sum - target) && distinct < previous.Rolls.Count)
                    {
                        best[length] = new Match
                        {
                            Sum = next,
                            Rolls = options.Select((id, n) => new ArtifactBuild.Roll { Id = id, Count = used[n] })
                                .Where(r => r.Count > 0).ToList()
                        };
                    }
                    if (length < limit) Search(i, length + 1, distinct, next);
                    used[i]--;
                }
            }
            Search(0, 1, 0, 0);
            return best;
        }
    }
}
