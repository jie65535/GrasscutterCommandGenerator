// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Text.RegularExpressions;

namespace GrasscutterTools.Modern
{
    internal static class PermissionReply
    {
        // commands.generic.permission_error in GC fd6ad97e and LunaGC-Renewed 136c3f1d.
        // Match the whole reply. A message or a mixed batch can quote a denial.
        internal static bool IsDenied(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply) || reply.Length > 512) return false;
            string plain = Regex.Replace(reply,
                @"<color=(?:#[0-9a-f]{6}(?:[0-9a-f]{2})?|[a-z]+)>|</color>|§[0-9a-fr]|\x1B\[[0-9;]*m", "",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return Regex.Replace(plain.Trim(), @"\s+", " ") is
                "你没有权限执行此命令。" or "您沒有執行此指令的權限。" or
                "You do not have permission to run this command." or "У вас нет доступа к этой команде.";
        }

        // For a player connection only. With no caller UID we cannot establish
        // whether an explicit target is the caller. Never suggest a targeted node.
        internal static string ForSelf(string command)
        {
            if (string.IsNullOrWhiteSpace(command) || command.Length > 512) return null;
            string line = command.Trim(' ', '\t');
            if (line.Length == 0 || !Regex.IsMatch(line, @"\A[/!]?[a-zA-Z0-9_.,~+ -]+\z")) return null;
            if (line[0] is '/' or '!') line = line.Substring(1);
            int space = line.IndexOf(' ');
            string label = (space < 0 ? line : line.Substring(0, space)).ToLowerInvariant();
            string args = space < 0 ? "" : Regex.Replace(line.Substring(space + 1).TrimStart(), " +", " ").ToLowerInvariant();
            bool Match(string format) => Regex.IsMatch(args, @"\A(?:" + format + @")\z");
            const string id = "[1-9][0-9]*";
            const string coordinate = @"(?:~|~?[+-]?[0-9]+(?:\.[0-9]+)?)";

            // Named commands and aliases come from the two servers' @Command
            // annotations. Only recognize single-player forms used by the tool.
            return label switch
            {
                "give" or "g" or "item" or "giveitem" when Match(id + @"(?: (?:(?:x|lv|r|c|sl)?[0-9]+(?:,[0-9]+)?))*") => "player.give",
                "tp" or "teleport" when Match(coordinate + "(?: " + coordinate + "){2}(?: " + id + ")?") => "player.teleport",
                // LunaGC-Renewed's SceneTeleporterCommand uses the teleport permission.
                "scene" or "sc" or "sceneteleport" or "sceneteleporter" when Match(id) => "player.teleport",
                "prop" or "setprop" when Match(@"[a-z][a-z0-9_]* (?:-?[0-9]+|on|off)") => "player.setprop",
                "enter_dungeon" or "enterdungeon" or "dungeon" when Match(id) => "player.enterdungeon",
                "cutscene" or "c" when Match(id) => "player.cutscene",
                "heal" or "h" when args.Length == 0 => "player.heal",
                "quest" or "q" when Match("(?:add|finish) " + id) => "player.quest",
                "talent" when Match(@"(?:(?:n|e|q|all)|set [0-9]+) [0-9]+") => "player.settalent",
                "setfetterlevel" or "setfetterlvl" or "setfriendship" when Match(id) => "player.setfetterlevel",
                _ => null
            };
        }
    }
}
