// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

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
            Check(GameData.AvatarColors.Count == GameData.Avatars.Count, "only playable avatars in the prize list");
            foreach (int id in GameData.Avatars.Ids)
            {
                Check(GameData.AvatarColors[id] is "4" or "5", "rarity of " + id);
                int full = 10_000_000 + id % 1000;
                int commandId = id < 1100 ? id : full;
                Check(QuickCommands.AvatarId(id) == commandId && QuickCommands.AvatarId(full) == full &&
                    QuickCommands.AvatarCatalogId(full) == id, "round trip " + id);

                var build = new Loadout { AvatarId = id, Level = 80, Constellation = 2, Skill = 7 };
                string expected = $"/give {commandId} lv80 c2 sl7";
                var lines = build.Commands();
                Check(lines.Length == 1 && lines[0] == expected && build.AvatarId == id, "loadout " + id);
            }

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
