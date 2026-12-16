// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Text;
using GrasscutterTools.Game;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal static void CheckTeamCommands()
        {
            static void Check(bool condition, string reason)
            {
                if (!condition) throw new InvalidOperationException("Team command · " + reason);
            }

            var labels = new CommandLabels();
            int[] members = { 4104, 1002, 1060, 1030 };
            var team = TeamActions.Set(members);
            Array.Reverse(members);
            foreach (var family in new[] { ServerFamily.Grasscutter, ServerFamily.LunaGC })
            {
                var console = new OperationTarget(family, 0, 12345);
                var player = new OperationTarget(family, 88888, 12345);
                Check(TeamActions.Add(1002).Build(player).Single() == "/team add 10000002", "add to signed-in player");
                Check(TeamActions.Remove(5).Build(console).Single() == "/team remove 5 @12345", "remove by live slot");
                var removeLast = TeamActions.RemoveLast();
                var last = removeLast.Build(console).Single();
                Check(console.Capabilities.Supports(removeLast) && last == "/team remove last @12345" &&
                    removeLast.Build(player).Single() == "/team remove last", "server resolves last slot for current recipient");
                var lastPreview = CommandPreview.Friendly(last, labels, family);
                Check(lastPreview != null && lastPreview.Contains(UiText.Commands.LastSlot) && lastPreview.Contains("12345"),
                    "last slot preview includes target");
                var replace = TeamActions.Replace(2, 4104).Build(console).Single();
                Check(replace == "/team set 2 10000104 @12345", "replace one slot, full avatar ID");
                var preview = CommandPreview.Friendly(replace, labels, family);
                Check(preview != null && preview.Contains(GameData.Avatars[4104]) && preview.Contains("12345"),
                    "slot replacement preview");
                Check(CommandPreview.Friendly("/team set 1 1002", labels, family) == null, "material ID stays literal");
                Check(TeamActions.Remove(0).Build(player).Length == 0 && TeamActions.Replace(-1, 1002).Build(player).Length == 0,
                    "reject invalid slot instead of falling back to the lead");
                Check(TeamActions.Add(2002).Build(player).Length == 0 && TeamActions.Replace(1, 10000002).Build(player).Length == 0,
                    "do not reinterpret other IDs");
                Check(!console.Capabilities.Supports(team) && team.Build(console).Length == 0, "never emulate whole-team replacement");
            }

            ShenRuntime.EnsureLoaded();
            // A single short CommandEntry with name (1) and usage (4) inside ListCommandsReply.
            static byte[] Listing(string path) => Encoding.ASCII.GetBytes(
                $"\x0a{(char)(8 + path.Length)}\x0a\x04team\x22{(char)path.Length}{path}");
            var features = ShenDiscovery.Decode(Listing("team set <player> <avatars>..."));
            Check(features == ShenFeatures.TeamSet &&
                ShenDiscovery.Decode(Listing("team set <player> <slot> <avatar>")) == ShenFeatures.None,
                "whole-team support requires the permitted command path");
            const ServerFamily shen = ServerFamily.OpenShen;
            var caps = ServerCapabilities.For(shen, features);
            var target = new OperationTarget(shen, 55555, capabilities: caps);
            Check(team.Build(new OperationTarget(shen, 55555)).Length == 0 &&
                team.Build(new OperationTarget(shen, 0, capabilities: caps)).Length == 0, "require capability and recipient");
            var lines = team.Build(target);
            Check(lines.Single() == "team set @55555 10000104 10000002 10000060 10000030" &&
                target.AcceptsNativeBatch(lines), "preserve original order and lead, one native command");
            var summary = CommandPreview.Friendly(lines[0], labels, shen);
            Check(summary != null && summary.Contains("55555") && summary.Contains(GameData.Avatars[4104]) &&
                summary.Contains(GameData.Avatars[1002]), "native team preview");
            Check(TeamActions.Set(new[] { 1002 }).Build(target).Single() == "team set @55555 10000002" &&
                TeamActions.Set(new[] { 1002, 1003, 1060, 1030, 4104 }).Build(target).Length == 1, "one to five members");
            Check(!caps.Supports(TeamActions.RemoveLast()), "native team set does not allow slot removal");
            foreach (var invalid in new[] { TeamActions.Add(1002), TeamActions.Replace(1, 1002), TeamActions.Remove(1), TeamActions.RemoveLast(),
                TeamActions.Set(Array.Empty<int>()), TeamActions.Set(new[] { 1002, 1002 }), TeamActions.Set(new[] { 1002, 2002 }),
                TeamActions.Set(new[] { 1002, 1003, 1060, 1030, 4104, 1046 }) })
                Check(invalid.Build(target).Length == 0, "invalid native action " + invalid.Kind);
            foreach (string raw in new[] { "team set @55555 1002", "team set @55555 10000002 10000002", "team set @55555" })
                Check(CommandPreview.Friendly(raw, labels, shen) == null, "preserve unexpected input " + raw);
        }
    }
}
