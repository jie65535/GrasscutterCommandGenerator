// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GrasscutterTools.Game;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    /// <summary>One permitted usage from ListCommands. Only the player slot can emit a selector.</summary>
    internal sealed class ShenCommand
    {
        internal sealed class Field
        {
            internal readonly string Name, Prefix;
            internal readonly bool Optional, Many, Switch;

            internal Field(string name, string prefix, bool optional, bool many, bool toggle)
            {
                Name = name;
                Prefix = prefix;
                Optional = optional;
                Many = many;
                Switch = toggle;
            }
        }

        internal const string ArtifactUsage = "artifact give <player> <artifact> <main_stat> [sub_stats...] [lv=<level>]";
        internal const string BattleUsage = "sceneplay battle <player> <play> <step>";
        internal const string BattleProgressUsage = BattleUsage + " <progress>";

        private static readonly Regex Token = new(
            @"\A(?:([a-zA-Z0-9_-]+)|<(\w+)>(\.\.\.)?|<(\w+)\.\.\.>|\[(\w+)(\.\.\.)?\]|\[(\w+)=<(\w+)>\])\z",
            RegexOptions.CultureInvariant);

        private readonly object[] parts;
        internal string Usage { get; }
        internal string Summary { get; }
        internal string Name { get; }
        internal string Action { get; }
        internal bool Player { get; }
        internal IReadOnlyList<Field> Fields { get; }

        private ShenCommand(string name, string usage, string summary, object[] tokens)
        {
            Name = name;
            Usage = usage;
            Summary = summary;
            parts = tokens;
            Player = tokens.Contains("<player>");
            Fields = tokens.OfType<Field>().ToArray();
            Action = string.Join(" ", tokens.OfType<string>().Where(x => x != "<player>"));
        }

        internal static ShenCommand Parse(string name, string usage, string summary = "")
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(usage) || usage.Length > 512 ||
                usage.Any(char.IsControl)) return null;
            if (name == "artifact" && usage != ArtifactUsage) return null;
            var words = usage.Replace("<player|x y z [scene]>", "<destination>").Split(' ');
            if (words[0] != name || !Regex.IsMatch(name, @"\A[a-zA-Z][a-zA-Z0-9_-]*\z") ||
                words.Length > 32 || words.Count(w => w == "<player>") > 1) return null;

            var parts = new List<object>();
            foreach (string word in words)
            {
                var match = Token.Match(word);
                if (!match.Success) return null;
                var g = match.Groups;
                if (word == "<player>" || g[1].Success)
                {
                    parts.Add(word);
                    continue;
                }
                bool optional = g[5].Success || g[7].Success;
                string key = g[7].Success ? g[8].Value : g[5].Success ? g[5].Value :
                    g[4].Success ? g[4].Value : g[2].Value;
                // The group variant must never fall back to killing everything in view.
                if (name == "killall" && key == "group") optional = false;
                // In usage text both optional literals and optional arguments use square brackets.
                bool toggle = g[5].Success && key is "force" or "all" or "waypoints" or "statues"
                    or "domains" or "world" or "json" or "opponent" or "hard";
                parts.Add(new Field(key, g[7].Value, optional, g[3].Success || g[6].Success, toggle));
            }
            return new ShenCommand(name, usage, summary, parts.ToArray());
        }

        internal string Build(OperationTarget target, IReadOnlyList<string> input)
        {
            if (!target.Capabilities.NativeOnly || Player != (target.PlayerUid != 0) || input.Count != Fields.Count)
                return null;
            var words = new List<string>();
            int index = 0;
            bool gap = false;
            foreach (var part in parts)
            {
                if (part is string literal)
                {
                    words.Add(literal == "<player>" ? "@" + target.PlayerUid.ToString(CultureInfo.InvariantCulture) : literal);
                    continue;
                }

                var field = (Field)part;
                string value = input[index++] ?? "";
                if (value.Any(char.IsControl) || value.Contains('|')) return null;
                value = value.Trim();
                if (value.Length == 0)
                {
                    if (!field.Optional) return null;
                    if (!field.Switch && field.Prefix.Length == 0) gap = true;
                    continue;
                }
                if (field.Switch)
                {
                    if (value != field.Name) return null;
                    words.Add(value);
                    continue;
                }
                if (field.Name == "destination")
                {
                    var axes = Split(value);
                    if (axes.Length == 1 && Positive(axes[0].TrimStart('@')) && !value.StartsWith("@@"))
                        words.Add("@" + axes[0].TrimStart('@'));
                    else if (axes.Length is 3 or 4 && axes.Take(3).All(ShenActions.IsAbsoluteCoordinate)
                        && (axes.Length == 3 || Positive(axes[3]))) words.AddRange(axes);
                    else return null;
                    continue;
                }

                if (gap && field.Prefix.Length == 0) return null;
                var values = field.Many ? Split(value) : new[] { value };
                if (field.Name == "attachments" && values.Length > 10) return null;
                foreach (var item in values)
                {
                    if (!Valid(field.Name, item)) return null;
                    if (field.Prefix.Length != 0)
                    {
                        if (!Regex.IsMatch(item, @"\A[\w.+,-]+\z")) return null;
                        words.Add(field.Prefix + "=" + item);
                    }
                    else words.Add(Quote(item, field.Name is "title" or "body" or "text"));
                }
            }
            // Names and IDs unknown to this tool are resolved by the server's pack.
            if (Usage == ArtifactUsage && int.TryParse(input[0], out int itemId) &&
                GameData.Artifacts != null && GameData.Artifacts[itemId] != ItemMap.EmptyName)
            {
                int level = string.IsNullOrWhiteSpace(input[3]) ? 0 : int.Parse(input[3], CultureInfo.InvariantCulture);
                if (!int.TryParse(input[1], out int main) ||
                    !ShenArtifacts.AcceptsRolls(target.PlayerUid, itemId, main, Split(input[2] ?? ""), level)) return null;
            }
            string line = string.Join(" ", words);
            return Encoding.UTF8.GetByteCount(line) <= 65536 ? line : null;
        }

        private static string[] Split(string value) => value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        private static bool Positive(string value) =>
            uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint n) && n > 0;

        internal static bool ValidMute(string value) => Duration(value, 1, uint.MaxValue);
        internal static bool ValidClock(string value) =>
            Regex.IsMatch(value, @"\A(?:[01]?[0-9]|2[0-3])(?::[0-5]?[0-9])?\z");

        private bool Valid(string key, string value)
        {
            bool Range(int min, int max) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                && n >= min && n <= max;
            return (Name, key) switch
            {
                ("announce", "text") => value.Count(c => !char.IsLowSurrogate(c)) <= 500,
                ("chatban", "seconds") => ValidMute(value),
                ("announce", "seconds") => Duration(value, 1, 3600),
                ("time", "duration") => Duration(value[0] is '+' or '-' ? value.Substring(1) : value, 0, long.MaxValue / 1000),
                ("clock", "time") => ValidClock(value),
                ("spawn", "level") => Range(1, 200),
                ("spawn", "count") => Range(1, 50),
                ("spawn", "ahead") => Range(0, 100),
                ("give", "count") => Range(1, 1_000_000),
                ("give", "ascension") => Range(0, 6),
                ("give", "refinement") => Range(1, 5),
                ("give" or "avatar", "level") => Range(1, 90),
                ("avatar", "normal" or "elemental" or "burst") => Range(1, 10),
                ("sceneplay", "step") when Usage == BattleUsage => Range(1, 3),
                ("sceneplay", "step") when Usage == BattleProgressUsage => Range(4, 4),
                ("sceneplay", "progress") when Usage == BattleProgressUsage =>
                    uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
                ("talent", "count") => Range(0, 6),
                ("hp", "percent") => Range(1, 100),
                ("killall", "group") => Positive(value),
                ("openstate", "open_state") => value != "all" && value != "reset",
                ("prop", "value") => long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
                ("openstate", "value") => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
                ("mail", "attachments") => ValidAttachment(value),
                ("artifact", "level") => Range(0, 20),
                ("artifact", "main_stat" or "sub_stats") => Positive(value),
                ("quest-report", "main") => Positive(value),
                ("time", "time") => Regex.IsMatch(value, @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}[Tt][0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]+)?(?:[Zz]|[+-][0-9]{2}:[0-9]{2})\z") &&
                    DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) &&
                    time.ToUnixTimeMilliseconds() >= 0,
                _ => true
            };
        }

        private static bool ValidAttachment(string value)
        {
            string[] pair = value.Split(':');
            return pair.Length == 2 && Positive(pair[0]) &&
                uint.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint amount) &&
                amount is >= 1 and <= 1_000_000;
        }

        // Open-Shen accepts a seconds count or ordered units, e.g. 1h30m.
        private static bool Duration(string value, long minimum, long maximum)
        {
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds))
                return seconds >= minimum && seconds <= maximum;
            if (value.Length == 0) return false;
            var groups = Regex.Match(value, @"\A(?:([0-9]+)d)?(?:([0-9]+)h)?(?:([0-9]+)m)?(?:([0-9]+)s)?\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!groups.Success) return false;
            int[] factors = { 86400, 3600, 60, 1 };
            long total = 0;
            for (int i = 0; i < factors.Length; i++)
            {
                var group = groups.Groups[i + 1];
                if (!group.Success) continue;
                if (!long.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out long amount) ||
                    amount > (maximum - total) / factors[i]) return false;
                total += amount * factors[i];
            }
            return total >= minimum;
        }

        // Match open-shen-commands/reader.rs. Trailing backslashes belong outside
        // the quotes or they escape the closing quote. Never interpolate raw options.
        private static string Quote(string text, bool force)
        {
            if (!force && !text.Any(char.IsWhiteSpace) && text.IndexOfAny(new[] { '@', '"', '=' }) < 0 &&
                !Regex.IsMatch(text, @"\A(?:x|lv|r|asc|ah)[+-]?\d", RegexOptions.IgnoreCase)) return text;
            string body = text.TrimEnd('\\');
            return "\"" + body.Replace("\"", "\\\"") + "\"" + text.Substring(body.Length);
        }
    }
}
