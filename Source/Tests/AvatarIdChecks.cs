// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;

using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void RunAvatarIdChecks()
        {
            static void Check(bool condition, string name)
            {
                if (!condition) throw new InvalidOperationException("Avatar IDs · " + name);
            }

            var labels = new CommandLabels();
            Check(GameData.Avatars.Ids.Count(CatalogTraits.Formal) == 128 &&
                GameData.Avatars.Ids.Count(id => !CatalogTraits.Formal(id)) == 43, "complete formal and prototype catalogs");
            Check(CatalogTraits.Formal(4117) && CatalogTraits.Formal(4118), "both playable Manekins are formal");
            Check(GameData.Avatars.Ids.Select(CommunityBuilds.AvatarKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() ==
                GameData.Avatars.Count, "shared prototype portraits cannot collide in build libraries");
            Check(GameData.AvatarColors.Count == 126 && GameData.AvatarColors.Ids.All(CatalogTraits.Formal),
                "only formal avatars in the prize list");
            foreach (int id in GameData.Avatars.Ids)
            {
                var traits = CatalogTraits.Character(id);
                Check(traits != null && traits.Stars is 4 or 5, "rarity of " + id);
                if (traits.Formal && id is not (4117 or 4118)) Check(GameData.AvatarColors[id] is "4" or "5", "prize rarity of " + id);
                else Check(GameData.AvatarColors[id] == ItemMap.EmptyName, "prototype excluded from prizes " + id);
                int full = traits.FullId;
                int commandId = id is >= 1002 and <= 1099 ? id : full;
                Check(QuickCommands.AvatarId(id) == commandId && QuickCommands.AvatarId(full) == full &&
                    QuickCommands.AvatarCatalogId(full) == id && QuickCommands.AvatarFullId(id) == full &&
                    TeamActions.FullId(id) == full, "round trip " + id);

                var build = new Loadout { AvatarId = id, Level = 80, Constellation = 2, Skill = 7 };
                string expected = $"/give {commandId} lv80 c2 sl7";
                var lines = build.Commands();
                Check(lines.Length == 1 && lines[0] == expected && build.AvatarId == id, "loadout " + id);
                Check(CommandPreview.Friendly(expected, labels)?.Contains(GameData.Avatars[id]) == true &&
                    CommandPreview.Describe(expected, labels).Contains(GameData.Avatars[id]), "grant preview " + id);
                Check(ShenActions.Build(new GameOperation { Kind = OperationKind.Avatar, Id = id, Level = 1 }, 12345)
                    .SequenceEqual(new[] { $"avatar add @12345 {full}" }), "native ID " + id);
                foreach (string native in new[] { $"avatar add @12345 {full}", $"avatar skill @12345 {full} 7 7 7" })
                    Check(CommandPreview.Friendly(native, labels, ServerFamily.OpenShen)?.Contains(GameData.Avatars[id]) == true,
                        "native preview " + id);
            }

            Check(GameData.Weapons.Ids.All(id => CatalogTraits.Weapon(id) is >= 11 and <= 16), "every weapon has a source family");
            foreach (var (weapon, type) in new[] { (10009, 11), (10010, 11), (10011, 16), (10012, 11) })
                Check(CatalogTraits.Weapon(weapon) == type, "special weapon " + weapon);
            Check(GameData.Avatars.Ids.Where(id => CatalogTraits.AvatarWeapon(id) == 16)
                .OrderBy(id => id).SequenceEqual(new[] { 4134, 4135, 11000047, 11000134, 11000135 }), "all crossbow avatars");
            Check(LoadoutWeapons.Type(11000048) == 15 && LoadoutWeapons.Type(11000043) == 12,
                "source family takes precedence over initial weapon and ID suffix");
            Check(OnlineIcons.AssetName("Avatar/11000134") == "UI_AvatarIcon_PlayerBoy" &&
                OnlineIcons.AssetName("Avatar/11000043") == "UI_AvatarIcon_Qin", "prototype portraits do not alias normal IDs");

            foreach (var command in new[] { "/give 10000100 lv80 c2 sl7 @10001", "/givechar 10000100 80" })
            {
                string name = GameData.Avatars[4100];
                Check(CommandPreview.Friendly(command, labels)?.Contains(name) == true &&
                    CommandPreview.Describe(command, labels).Contains(name), "name in preview " + command);
            }

            string item = null;
            QuickCommands.Item((verb, args) => item = verb + " " + args, 4100, 2, 1);
            Check(item == "/give 4100 x2 lv1", "item ID stays unchanged");
            Check(QuickCommands.AvatarCatalogId(10_001_100) == 10_001_100, "unknown IDs do not alias a character");
        }
    }
}
