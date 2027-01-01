// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal static partial class ShenArtifacts
    {
        internal static int RollBudget(ArtifactBuild piece) => piece.ItemId % 10 + piece.Level / 4;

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
        private static int ResolveMain(ArtifactBuild piece, int main)
        {
            int id = MainIdForSlot(piece.Slot, main);
            return CanRoll(piece.Slot, id) ? id : 0;
        }

        private static int MainIdForSlot(int slot, int main)
        {
            return main switch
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
            id / 10 % 100 != MainGroup(ResolveMain(piece, piece.MainId));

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
            var ids = initial.Concat(upgrades).Select(id => id.ToString(CultureInfo.InvariantCulture));
            string subs = initial.Count == 0 ? "" : " " + string.Join(" ", ids);
            return FormattableString.Invariant($"artifact give @{uid} {piece.ItemId} {main}{subs} lv={piece.Level}");
        }

        // The raw form supplies individual rolls in server order. Unlike an imported build,
        // it must already contain the right main ID and all distinct stats before upgrades.
        internal static bool AcceptsRolls(uint uid, int item, int main, string[] rolls, int level)
        {
            if (rolls.Length > 9 || rolls.Length != item % 10 + level / 4) return false;
            var piece = new ArtifactBuild
            {
                SourceId = item, SetId = item / 1000, Stars = item / 100 % 10, Slot = item / 10 % 10,
                MainId = main, Level = level
            };
            var initial = new HashSet<int>();
            foreach (string value in rolls)
            {
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ||
                    initial.Count < 4 && !initial.Add(id / 10 % 100)) return false;
                piece.Rolls.Add(new ArtifactBuild.Roll { Id = id, Count = 1 });
            }
            return Validate(piece, uid, out int resolved) == null && resolved == main;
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
                if (group == MainGroup(main))
                    return UiText.Catalog.ArtifactStatConflict(GameData.ArtifactMainAttribution[piece.MainId]);
                groups.Add(group);
                count += roll.Count;
            }

            // For standard item IDs the last digit is appendPropNum. addPropLevels
            // start at internal level 5, i.e. displayed +4, and repeat every four levels.
            int initial = item % 10;
            int upgrades = piece.Level / 4;
            if (initial > 4 || count != initial + upgrades)
                return UiText.Catalog.ArtifactRollBudget(initial, upgrades, initial + upgrades, count);
            int required = (int)Math.Min(4, count);
            if (groups.Count != required) return UiText.Catalog.ArtifactDistinctStats(required, groups.Count);
            return null;
        }
    }
}
