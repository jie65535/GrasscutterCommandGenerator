// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal static void RunShenPreviewChecks()
        {
            const ServerFamily family = ServerFamily.OpenShen;
            var labels = new CommandLabels();

            static void Check(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException("Open-Shen preview · " + message);
            }

            void Preview(GameOperation op, params string[] fragments)
            {
                var lines = ShenActions.Build(op, 12345);
                var text = string.Join(" | ", lines);
                var brief = CommandPreview.Friendly(text, labels, family);
                var detail = CommandPreview.FriendlyDetails(text, labels, family);
                Check(brief != null && detail != null && brief.Contains("UID 12345") &&
                    fragments.All(f => brief.Contains(f) && detail.Contains(f)), "summary " + text);
                var rows = detail.Split('\n');
                Check(rows.Length == lines.Length && rows.All(row => row.Contains("UID 12345")) &&
                    CommandPreview.Describe(text, labels, family) == brief, "details " + text);
            }

            Preview(new GameOperation { Kind = OperationKind.Item, Id = 202, Count = 120 },
                GameActions.GiveItem, GameData.Items[202], "× 120");
            Preview(new GameOperation { Kind = OperationKind.Weapon, Id = 11101, Count = 2 },
                GameActions.GiveWeapon, GameData.Weapons[11101], "× 2");
            Preview(new GameOperation { Kind = OperationKind.Avatar, Id = 4100, Level = 80, Constellation = 6 },
                GameActions.GiveAvatar, GameData.Avatars[4100], "Lv.80", "6");
            Preview(new GameOperation { Kind = OperationKind.Avatar, Id = 1002 }, GameData.Avatars[1002]);
            var build = CommandPreview.FriendlyDetails("give @12345 15507 1 level=90 refinement=5 | " +
                "artifact give @12345 20544 14001 501224 501034 501094 501234 501224 501224 501224 501224 501224 lv=20 | " +
                "avatar skill @12345 10000033 8 9 10", labels, family);
            Check(build != null && build.Contains("Lv.90") && build.Contains(GameData.Weapons[15507]) &&
                build.Contains("+20") && build.Contains("× 6") && build.Contains("8/9/10"), "native upgrades");
            Check(CommandPreview.FriendlyDetails("artifact give @12345 20544 14001 501024 lv=20", labels, family) == null,
                "insufficient affix rolls");
            Preview(new GameOperation { Kind = OperationKind.Scene, Id = 3 }, GameActions.Teleport, GameData.Scenes[3], "#3");
            Preview(new GameOperation { Kind = OperationKind.Teleport, Coordinates = new[] { "+1.0", "-2", "3" } },
                "X=+1.0", "Y=-2", "Z=3");
            Preview(new GameOperation { Kind = OperationKind.Teleport, Coordinates = new[] { "1", "2.3e2", "-4" }, Map = 3 },
                "X=1", "Y=2.3e2", "Z=-4", "#3");
            Preview(new GameOperation { Kind = OperationKind.Dungeon, Id = 123456789 }, labels.Domain, "#123456789");
            Preview(new GameOperation { Kind = OperationKind.QuestBoth, Id = 123456789 },
                GameActions.Quest(0), GameActions.Quest(1), "#123456789");
            Preview(new GameOperation { Kind = OperationKind.Heal });
            for (int i = 0; i < 7; i++)
                Preview(new GameOperation { Kind = OperationKind.Weather, Id = i });

            const string more = "give @12345 15507 1 lv=90 r=5 | energy @12345 | killall @12345 all force | " +
                "hp @12345 70 | godmode @12345 on | quest rollback @12345 100 | relog @12345";
            var expanded = CommandPreview.FriendlyDetails(more, labels, family);
            Check(expanded != null && expanded.Contains("70%") && expanded.Contains(UiText.Shen.WholeScene) &&
                expanded.Contains(UiText.Shen.Force) && expanded.Contains(UiText.Shen.Rollback), "native command details");

            const string actions = "spawn monster @12345 20010301 x=5 lv=90 | spawn gadget @12345 77204021 x=2 ah=7 | " +
                "chatban @12345 10m | clock @12345 18:30 | unlockmap @12345 domains | openstate @12345 1 1 | " +
                "prop @12345 player_world_level 4 | kick @12345";
            var activity = CommandPreview.FriendlyDetails(actions, labels, family);
            Check(activity != null && activity.Contains("× 5") && activity.Contains("18:30") &&
                activity.Contains(UiText.Shen.DomainsOnly) && activity.Contains(UiText.Shen.Kick), "shared player actions");

            var mail = CommandPreview.Friendly("mail @12345 \"Gift\" \"Hello there\" 202:15", labels, family);
            Check(mail != null && mail.Contains("Hello there") && mail.Contains("× 15") && mail.Contains("UID 12345"),
                "mail subject, text and attachments");
            const string mixed = "heal @12345 | tp @98765 scene 3";
            var summary = CommandPreview.Friendly(mixed, labels, family);
            var details = CommandPreview.FriendlyDetails(mixed, labels, family)?.Split('\n');
            Check(summary?.Contains(labels.MixedTargets) == true && summary.Contains("UID 12345") &&
                summary.Contains("UID 98765") && details?.Length == 2 && details[0].Contains("UID 12345") &&
                details[1].Contains("UID 98765") && details[1].Contains("#3"), "keep each target");

            foreach (var text in new[]
            {
                "/give @1 202 3", "give 202 x3 @1", "give @1 202 x3", "give @1 1002 1",
                "give @1 202 0", "give @1 202 1000001", "give @1 11101 1 r5", "give @1 202 1 @2",
                "heal @0", "heal @0001", "heal @4294967296", "heal @1 extra", "heal @1 | ", "heal @1\nheal @2",
                "avatar add @1 1002", "avatar add @1 10000002 1", "avatar level @1 10000002 1",
                "avatar level @1 10000002 91", "talent unlock @1 10000002 7", "talent level @1 10000002 2",
                "give @1 15507 1 level=90 refinement=6", "avatar skill @1 10000002 1 10 11",
                "artifact give @1 20544 level=20 main=14001 sub=501224,unknown",
                "quest add @1 12", "quest finish @1 1 extra", "dungeon @1 0", "dungeon @1 1 2",
                "tp @1 1 ~ 3", "tp @1 1 NaN 2", "tp @1 1 2 3 0", "tp @1 scene 3 extra",
                "spawn monster @1 20010301 x=51 lv=90", "spawn gadget @1 77204021 x=1 lv=7",
                "clock @1 25:00", "chatban @1 0", "unlockmap @1 wrong", "kick @1 extra",
                "weather @1 none", "weather @1 1", "heal @1 | weather @1 unknown"
            })
                Check(CommandPreview.Friendly(text, labels, family) == null &&
                    CommandPreview.FriendlyDetails(text, labels, family) == null &&
                    CommandPreview.Describe(text, labels, family) == text, "preserve unsupported text " + text);

            Check(CommandPreview.Friendly("give @12345 202 1", labels) == null &&
                CommandPreview.Friendly("tp @12345 scene 3", labels, ServerFamily.LunaGC) == null &&
                CommandPreview.Friendly("/give 202 x1 @12345", labels)?.Contains("UID 12345") == true,
                "don't infer a server from the text");
        }
    }
}
