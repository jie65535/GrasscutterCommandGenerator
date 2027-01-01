// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal static partial class ShenArtifacts
    {
        /// <summary>
        /// Return the original when exact delivery works or no safe conversion is known.
        /// Only loadout previews may substitute a piece. The editor and raw commands stay strict.
        /// </summary>
        internal static ArtifactBuild ForLoadout(ArtifactBuild source, uint uid)
        {
            if (uid == 0 || source == null || Validate(source.ForDelivery(), uid) == null) return source;
            if (!Loadout.ValidPiece(source) || source.SourceId != 0 && source.SourceId != source.ItemId ||
                source.Rolls.Count == 0 || source.Rolls.Any(r => !ArtifactRolls.Value(r.Id).HasValue)) return source;

            var piece = source.Copy();
            piece.Level = Math.Min(source.Level, ArtifactBuild.MaxLevel(source.Stars));
            piece.MainId = FitMain(source);
            if (piece.MainId == 0) return source;

            int blocked = MainGroup(piece.MainId);
            var tiers = new Dictionary<int, int[]>();
            int[] Options(int group)
            {
                if (!tiers.TryGetValue(group, out var ids))
                    tiers[group] = ids = ArtifactRolls.TierIds(piece.Stars, group)
                        .Where(id => GameData.ArtifactSubAttribution[id] != ItemMap.EmptyName).ToArray();
                return ids;
            }
            decimal MaxRoll(int group) => ArtifactRolls.Value(Options(group).Last()).Value;
            if (source.Rolls.Any(r => Options(r.Id / 10 % 100).Length == 0)) return source;

            var goals = source.Rolls.GroupBy(r => r.Id / 10 % 100).ToDictionary(g => g.Key,
                g => g.Sum(r => r.Count * ArtifactRolls.Value(r.Id).Value));
            if (goals.TryGetValue(blocked, out decimal conflict))
            {
                goals.Remove(blocked);
                // Preserve the roll strength in the related stat if it has no target of
                // its own. Do not assume a character's base HP, attack or defense.
                int partner = Partner(blocked);
                if (partner != 0 && !goals.ContainsKey(partner) && Options(partner).Length != 0)
                    goals.Add(partner, conflict / MaxRoll(blocked) * MaxRoll(partner));
            }

            int prefix = source.ItemId / 10 * 10;
            var variants = Enumerable.Range(prefix, 5).Where(id => GameData.Artifacts[id] != ItemMap.EmptyName)
                .OrderByDescending(id => id == source.ItemId).ToArray();
            if (variants.Length == 0) return source;
            int budget = variants.Max(id => id % 10) + piece.Level / 4;
            if (budget == 0) return source;

            // Keep the requested stats first. Use recharge, then crit or mastery
            // only if an extra distinct stat is necessary to make the piece rollable.
            int required = Math.Min(4, budget);
            var groups = goals.Keys.OrderByDescending(g => goals[g] / MaxRoll(g)).ThenBy(g => g)
                .Concat(new[] { 23, 20, 22, 24, 6, 3, 9, 5, 2, 8 }).Where(g => g != blocked)
                .Distinct().Where(g => Options(g).Length != 0).Take(required).ToArray();
            if (groups.Length != required) return source;
            var choices = new List<(decimal Goal, decimal Scale, ArtifactRolls.Match[] Best)>();
            foreach (int group in groups)
            {
                goals.TryGetValue(group, out decimal goal);
                var best = ArtifactRolls.NearestByCount(Options(group), piece.Stars, budget - required + 1, goal);
                if (best.Length == 0) return source;
                choices.Add((goal, MaxRoll(group), best));
            }

            // Once a stat has a roll count, its best tier combination is independent
            // of all other stats. Try every allocation (at most 56 for nine rolls).
            decimal closest = decimal.MaxValue;
            var picked = new ArtifactRolls.Match[required];
            foreach (int item in variants)
            {
                int total = item % 10 + piece.Level / 4;
                if (total < Math.Min(required, goals.Count) || total == 0) continue;
                int kinds = Math.Min(4, total);
                Search(0, total, 0);

                void Search(int index, int left, decimal cost)
                {
                    if (cost >= closest) return;
                    if (index == kinds)
                    {
                        if (left != 0) return;
                        closest = cost;
                        piece.SourceId = item;
                        piece.Rolls = picked.Take(kinds).SelectMany(m => m.Rolls).ToList();
                        return;
                    }
                    var stat = choices[index];
                    int max = left - (kinds - index - 1);
                    for (int n = index == kinds - 1 ? max : 1; n <= max; n++)
                    {
                        picked[index] = stat.Best[n];
                        decimal delta = (picked[index].Sum - stat.Goal) / stat.Scale;
                        Search(index + 1, left - n, cost + delta * delta);
                    }
                }
            }
            return closest < decimal.MaxValue && Validate(piece, uid) == null ? piece : source;
        }

        private static int Partner(int group) => group switch
        {
            2 => 3, 3 => 2, 5 => 6, 6 => 5, 8 => 9, 9 => 8, 20 => 22, 22 => 20, _ => 0
        };

        // Only switch flat and percentage forms of the same property. Never guess
        // an elemental bonus or turn an unspecified main stat into a fixed one.
        private static int FitMain(ArtifactBuild source)
        {
            int main = ResolveMain(source, source.MainId);
            if (main != 0) return main;
            int alternate = MainIdForSlot(source.Slot, source.MainId) switch
            {
                14001 => 10002, 10002 => 14001,
                12001 => 10004, 10004 => 12001,
                10005 => 10006,
                _ => 0
            };
            return ResolveMain(source, alternate);
        }
    }
}
