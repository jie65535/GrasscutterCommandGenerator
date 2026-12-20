// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace GrasscutterTools.Servers
{
    /// <summary>Translate tool-generated arguments before adding the recipient. Never rewrite pasted command text.</summary>
    internal static class AstaCommands
    {
        private static readonly Regex Packed = new(@"^(lv|x|r|sl|c|hp|maxhp|atk|def|ai|state)([0-9]+)$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        internal static string Format(string command)
        {
            if (string.IsNullOrWhiteSpace(command) || command.IndexOfAny(new[] { '|', '\r', '\n' }) >= 0) return command;
            var args = command.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var verb = args[0].TrimStart('/').ToLowerInvariant();
            var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            string Tail(int start) => start < args.Length ? " " + string.Join(" ", args.Skip(start)) : "";
            switch (verb)
            {
                case "clear": return Cleanup(command) ?? command;
                case "give":
                case "spawn":
                    if (args.Length < 2 || args.Skip(1).Any(t => t.Contains("@") || t.StartsWith("--", StringComparison.Ordinal)))
                        return command;
                    var fields = new List<string> { "/" + verb, args[1] };
                    var values = new List<string>();
                    foreach (string arg in args.Skip(2))
                    {
                        var m = Packed.Match(arg);
                        if (!m.Success) { values.Add(arg); continue; }
                        var key = m.Groups[1].Value.ToLowerInvariant() switch
                        {
                            "lv" => "level", "x" => "amount", "r" => "refinement", "sl" => "skill-level",
                            "c" => "constellation", "maxhp" => "max-hp", var name => name
                        };
                        fields.Add($"--{key}={m.Groups[2].Value}");
                    }
                    if (verb == "give")
                    {
                        if (values.Any(v => !Regex.IsMatch(v, @"^[0-9]+(,[0-9]+)?$"))) return command;
                        fields.AddRange(values.Select((v, i) => (i == 0 ? "--main-stat=" : "--substat=") + v));
                    }
                    else if (values.Count == 3) fields.Add("--pos=" + string.Join(" ", values));
                    else if (values.Count != 0) return command;
                    return string.Join(" ", fields);
                case "tp" when args.Length is 4 or 5 && sub is not ("pos" or "scene" or "all"):
                    return "/tp pos" + Tail(1);
                case "scene": return "/tp scene" + Tail(1);
                case "tpall": return "/tp all";
                case "h":
                case "heal": return sub == "all" ? "/restore hp --all" : "/restore hp";
                case "killall": return "/kill all" + Tail(1);
                case "kill" when sub == "0": return "/kill";
                case "unlockall": return "/unlock all";
                case "prop" when sub is "setopenstate" or "unsetopenstate" && args.Length == 3:
                    return $"/openstate {args[2]} " + (sub == "setopenstate" ? "true" : "false");
                case "prop" when sub == "unlockmap": return "/unlock map";
                case "tag" when sub == "unlockall": return "/tag unlock all";
                case "achievement" when sub is "grantall" or "revokeall":
                    return sub == "grantall" ? "/achievement grant all" : "/achievement revoke all";
                case "talent": return "/avatar talent" + Tail(1);
                case "setfetterlevel": return "/avatar friendship set" + Tail(1);
                case "setconst": return "/avatar constellation set" + Tail(1).Replace(" all", " --all");
                case "resetconst": return "/avatar constellation reset" + (sub == "all" ? " --all" : "");
                case "setstats": return "/avatar stat" + (sub is "lock" or "unlock" or "set" ? "" : " set") + Tail(1);
                case "list": return "/player list";
                case "account" when sub == "create" && args.Length == 4 && int.TryParse(args[3], out _):
                    return $"/account create {args[2]} @{args[3]}";
                default: return command;
            }
        }

        // Asta's legacy unpacker drops options and selectors after the first packed
        // filter. Never mix packed filters with --dry-run, even for saved templates.
        internal static string Cleanup(string line)
        {
            if (line == null || !Regex.IsMatch(line,
                @"\A/?clear +(?:all|wp|weapons?|art|artifacts?|mat|materials?)(?: +(?:lv[0-9]+|r[0-9]+|[0-9]+\*|--(?:level|rarity|refinement)=[0-9]+))*(?: +@[1-9][0-9]*)?\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
            string Expand(string token)
            {
                if (token.StartsWith("lv")) return "--level=" + token.Substring(2);
                if (token.StartsWith("r")) return "--refinement=" + token.Substring(1);
                if (token.EndsWith("*")) return "--rarity=" + token.TrimEnd('*');
                return token;
            }
            return "/clear " + string.Join(" ", line.ToLowerInvariant().Split(new[] { ' ' },
                StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(Expand));
        }

        internal static bool UnsafeCleanup(string command) =>
            Regex.IsMatch(command, @"(?i)^\s*[/!]*clear\s") &&
            Regex.IsMatch(command, @"(?i)\s(?:lv?[0-9]+|lvl[0-9]+|r[0-9]+|[0-9]+\*)\s.*(?:--|@)");

        internal static bool UnsafeTarget(string command) => UnsafeCleanup(command) ||
            Regex.IsMatch(command, @"(?i)^[/!]*(?:g|give|giveitem|item|spawn|drop)\s.*\s(?:lv?|lvl|r|sl|c|x|hp|maxhp|atk|def|ai|state|blk|grp|cfg)[0-9]+\s.*(?:--|@)");

        internal static string WithoutHints(string reply) => reply == null ? null :
            Regex.Replace(reply, @"(?im)^Old syntax; current form:[^\n]*(?:\n|$)", "").Trim();

        internal static bool ConfirmedGrant(string command, string reply) =>
            !command.Contains('|') && Regex.IsMatch(command, @"(?i)^/?give\s") &&
            Regex.IsMatch(WithoutHints(reply) ?? "", @"^(?:Given .+ to .+\.|Выдано .+ игроку .+\.|已(?:经|經)?[将將].+(?:给予|给与|給予).+。?)$");

        internal static bool Rejected(string reply) =>
            Regex.IsMatch(WithoutHints(reply) ?? "",
                @"(?i)^(?:avatar not owned: |avatar operations require an online player|dps operations require an online player|no active character|usage: |unknown command[.: ]|unmatched argument|missing required |invalid value for |command execution failed\.|command executor is unavailable\.|未知命令|未知指令|неизвестная команда)");

        internal static bool IsSyntaxHint(string reply) =>
            !string.IsNullOrWhiteSpace(reply) && reply.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .All(s => s.TrimStart().StartsWith("Old syntax; current form:", StringComparison.OrdinalIgnoreCase));
    }
}
