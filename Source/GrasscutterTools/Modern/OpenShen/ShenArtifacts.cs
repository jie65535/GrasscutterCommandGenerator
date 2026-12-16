// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal static class ShenArtifacts
    {
        internal const int MaxCustomRolls = 13;

        internal static bool IsMaxLevel(ArtifactBuild piece) => piece.Level == ArtifactBuild.MaxLevel(piece.Stars);

        // Offer each stat once, preferring the ID used by this slot.
        internal static bool MainAllowed(ArtifactBuild piece, int main) =>
            main > 0 && ResolveMain(piece, main) == main;

        // Regular ReliquaryMainProp depots. Trial-only IDs use different depots.
        private static bool CanRoll(int slot, int main) => slot switch
        {
            1 => main is 15002 or 15004 or >= 15006 and <= 15015,
            2 => main == 12001,
            3 => main is 13002 or 13004 or >= 13006 and <= 13010,
            4 => main == 14001,
            5 => main is 10002 or 10004 or 10006 or 10007 or 10008,
            _ => false
        };

        // Preserve the property type when translating trial and community IDs.
        // A finished piece never rolls again, so it may use another slot's stat.
        private static int ResolveMain(ArtifactBuild piece, int main)
        {
            int slot = piece.Slot;
            int id = main switch
            {
                10001 or 13001 or 14001 or 15001 => 14001,
                10003 or 12001 or 13003 or 15003 => 12001,
                10002 or 13002 or 15002 or 10980 or 30980 or 50980 => slot == 1 ? 15002 : slot == 3 ? 13002 : 10002,
                10004 or 13004 or 15004 or 10990 or 30990 or 50990 => slot == 1 ? 15004 : slot == 3 ? 13004 : 10004,
                10005 or 13005 or 15005 => 10005,
                10006 or 13006 or 15006 or 10970 or 30970 or 50970 => slot == 1 ? 15006 : slot == 3 ? 13006 : 10006,
                10008 or 13010 or 15007 or 10950 or 30930 or 50880 => slot == 1 ? 15007 : slot == 3 ? 13010 : 10008,
                10960 => 10007,
                30960 => 13007,
                30950 => 13008,
                30940 => 13009,
                50960 => 15008,
                50950 => 15009,
                50940 => 15010,
                50930 => 15011,
                50920 => 15012,
                50910 => 15013,
                50900 => 15014,
                50890 => 15015,
                _ => main
            };
            if (CanRoll(slot, id)) return id;
            if (!IsMaxLevel(piece)) return 0;
            // Only fire resistance has a value in the standard level tables.
            return id is 14001 or 12001 or 10005 or 10009 ||
                CanRoll(1, id) || CanRoll(3, id) || CanRoll(5, id) ? id : 0;
        }

        // Compare property types by ID. Translations can share names for flat and percentage stats.
        private static int MainGroup(int main) => main switch
        {
            14001 => 2,
            12001 => 5,
            10002 or 13002 or 15002 => 3,
            10004 or 13004 or 15004 => 6,
            10006 or 13006 or 15006 => 9,
            13007 => 20,
            13008 => 22,
            10007 => 23,
            10008 or 13010 or 15007 => 24,
            _ => 0
        };

        internal static bool SubAllowed(ArtifactBuild piece, int id) =>
            id / 100000 == piece.Stars && ArtifactRolls.Value(id).HasValue &&
            (IsMaxLevel(piece) || id / 10 % 100 != MainGroup(ResolveMain(piece, piece.MainId)));

        /// <summary>Validates one exact piece and orders the rolls without changing the saved build.</summary>
        internal static string Artifact(ArtifactBuild piece, uint uid, out string error)
        {
            error = Validate(piece, uid, out int main);
            if (error != null) return null;

            var groups = new HashSet<int>();
            var initial = new List<int>();
            var upgrades = new List<int>();
            foreach (var roll in piece.Rolls)
            {
                int first = groups.Add(roll.Id / 10 % 100) ? 1 : 0;
                if (first == 1) initial.Add(roll.Id);
                for (int i = first; i < roll.Count; i++) upgrades.Add(roll.Id);
            }
            var line = FormattableString.Invariant($"artifact give @{uid} {piece.ItemId} level={piece.Level} main={main}");
            if (initial.Count == 0) return line;
            var ids = initial.Concat(upgrades).Select(id => id.ToString(CultureInfo.InvariantCulture));
            return line + " sub=" + string.Join(",", ids);
        }

        internal static string Validate(ArtifactBuild piece, uint uid) => Validate(piece, uid, out _);

        private static string Validate(ArtifactBuild piece, uint uid, out int main)
        {
            main = 0;
            if (uid == 0) return UiText.Connection.EnterTheUIDShownInTheGame;
            if (piece == null || piece.Stars is < 1 or > 5 || piece.Slot is < 1 or > 5 ||
                GameData.ArtifactCats[piece.SetId] == ItemMap.EmptyName)
                return UiText.Catalog.ArtifactInvalidPiece;
            int item = piece.ItemId;
            if (GameData.Artifacts[item] == ItemMap.EmptyName || piece.SourceId != 0 && piece.SourceId != item)
                return UiText.Catalog.ArtifactInvalidPiece;

            int cap = ArtifactBuild.MaxLevel(piece.Stars);
            if (piece.Level < 0 || piece.Level > cap) return UiText.Catalog.ArtifactLevelRange(piece.Stars, cap);
            main = ResolveMain(piece, piece.MainId);
            if (main == 0 || GameData.ArtifactMainAttribution[piece.MainId] == ItemMap.EmptyName ||
                GameData.ArtifactMainAttribution[main] == ItemMap.EmptyName)
                return UiText.Catalog.ArtifactChooseMain;

            if (piece.Rolls == null) return UiText.Catalog.ArtifactInvalidPiece;
            var groups = new HashSet<int>();
            long count = 0;
            foreach (var roll in piece.Rolls)
            {
                if (roll == null || roll.Count is < 1 or > 1000) return UiText.Artifacts.EnterAWholeNumberFrom1To;
                var stat = GameData.ArtifactSubAttribution[roll.Id];
                if (stat == ItemMap.EmptyName) return UiText.Catalog.ArtifactInvalidPiece;
                if (roll.Id / 100000 != piece.Stars || !ArtifactRolls.Value(roll.Id).HasValue)
                    return UiText.Catalog.ArtifactWrongTier(stat.Trim(), piece.Stars);
                int group = roll.Id / 10 % 100;
                if (!IsMaxLevel(piece) && group == MainGroup(main))
                    return UiText.Catalog.ArtifactStatConflict(GameData.ArtifactMainAttribution[piece.MainId]);
                groups.Add(group);
                count += roll.Count;
            }

            if (IsMaxLevel(piece))
            {
                if (count is < 1 or > MaxCustomRolls) return UiText.Catalog.ArtifactCustomRolls(MaxCustomRolls, count);
                return groups.Count > 4 ? UiText.Catalog.ArtifactTooManyStats : null;
            }

            // For standard item IDs the last digit is appendPropNum. addPropLevels
            // start at internal level 5, i.e. displayed +4, and repeat every four levels.
            int initial = item % 10;
            int upgrades = piece.Level / 4;
            if (initial <= 4 && count != initial + upgrades)
                return UiText.Catalog.ArtifactRollBudget(initial, upgrades, initial + upgrades, count);
            int required = (int)Math.Min(4, count);
            if (groups.Count != required) return UiText.Catalog.ArtifactDistinctStats(required, groups.Count);
            return null;
        }
    }
}
