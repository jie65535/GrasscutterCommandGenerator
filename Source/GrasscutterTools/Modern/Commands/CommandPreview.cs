// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using GrasscutterTools.Core.Operations;
using GrasscutterTools.Game;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    // Descriptions are advisory. The original text remains the sole execution input.
    internal static class CommandPreview
    {

        internal static string Friendly(string text, CommandLabels labels, ServerFamily family = ServerFamily.Grasscutter) =>
            Translate(text, labels, false, family);
        internal static string FriendlyDetails(string text, CommandLabels labels, ServerFamily family = ServerFamily.Grasscutter) =>
            Translate(text, labels, true, family);

        private static bool Number(string s, out int value) =>
            int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);

        private static bool DecimalValue(string s) => decimal.TryParse(s,
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);

        private static bool Coordinate(string value) => value == "~" ||
            DecimalValue(value.StartsWith("~", StringComparison.Ordinal) ? value.Substring(1) : value);

        private static string Known(string name) => string.IsNullOrWhiteSpace(name) || name == ItemMap.EmptyName ? null : name;

        // Treat a batch as one preview. An unrecognised argument in any row means the
        // full input must remain visible, including all of its original target selectors.
        private static string Translate(string text, CommandLabels labels, bool details, ServerFamily family)
        {
            if (string.IsNullOrWhiteSpace(text) || text.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0) return null;
            var lines = text.Split('|');
            var targets = new string[lines.Length];
            var descriptions = new string[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                // Several commands accept the same prefix in both dialects. Only use
                // the Shen grammar when the caller knows this operation's origin.
                if (family == ServerFamily.OpenShen)
                {
                    descriptions[i] = ShenLine(lines[i].Trim(' '), labels, out targets[i]);
                    if (descriptions[i] == null) return null;
                    continue;
                }
                var args = lines[i].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (args.Length == 0) return null;
                if (args[args.Length - 1].StartsWith("@", StringComparison.Ordinal))
                {
                    var uid = args[args.Length - 1].Substring(1);
                    if (uid.Length == 0 || uid.Any(c => c < '0' || c > '9')) return null;
                    targets[i] = "UID " + uid;
                    Array.Resize(ref args, args.Length - 1);
                }
                if (args.Length == 0 || args.Any(p => p.Contains('@'))) return null;
                var verb = args[0].ToLowerInvariant();
                args[0] = verb.StartsWith("/", StringComparison.Ordinal) ? verb.Substring(1) : verb;
                if (family == ServerFamily.AstaPS && args[0] == "give")
                {
                    for (int j = 2; j < args.Length; j++)
                    {
                        int split = args[j].IndexOf('=');
                        if (split < 0) continue;
                        var prefix = args[j].Substring(0, split) switch
                        {
                            "--amount" => "x", "--level" => "lv", "--refinement" => "r",
                            "--skill-level" => "sl", "--constellation" => "c",
                            "--main-stat" or "--substat" => "", _ => null
                        };
                        if (prefix == null) return null;
                        args[j] = prefix + args[j].Substring(split + 1);
                    }
                }
                if (family == ServerFamily.AstaPS && args[0] == "tp" && args.Length > 1)
                {
                    if (args[1] == "pos" && args.Length is 5 or 6) args = new[] { "tp" }.Concat(args.Skip(2)).ToArray();
                    else if (args[1] == "scene" && args.Length == 3) args = new[] { "scene", args[2] };
                }
                descriptions[i] = TranslateLine(args, labels);
                if (descriptions[i] == null) return null;
            }
            if (lines.Length == 1)
                return targets[0] == null ? descriptions[0] : targets[0] + "  ·  " + descriptions[0];

            var distinct = targets.Distinct().ToArray();
            var fallback = UiText.Commands.DefaultTarget;
            if (details)
                return string.Join(Environment.NewLine, descriptions.Select((description, i) =>
                    $"{i + 1}.  " + (targets[i] == null && distinct.Length == 1 ? "" : (targets[i] ?? fallback) + "  ·  ") + description));

            string target = distinct.Length == 1 ? distinct[0] : labels.MixedTargets + "  " +
                string.Join(" / ", distinct.Select(t => t ?? fallback));
            var count = UiText.Commands.CommandCount(lines.Length);
            if (family == ServerFamily.OpenShen)
            {
                // Keep the individual upgrades visible and pair each step with its own UID if mixed.
                return count + "  ·  " + (distinct.Length == 1
                    ? target + "  ·  " + string.Join("  /  ", descriptions)
                    : labels.MixedTargets + "  ·  " + string.Join("  /  ",
                        descriptions.Select((description, i) => targets[i] + "  ·  " + description)));
            }
            var summary = descriptions.Distinct().Take(3).ToArray();
            if (summary.Length > 1 && descriptions.All(s => s.StartsWith(GameActions.GiveAvatar, StringComparison.Ordinal) ||
                s.StartsWith(GameActions.GiveWeapon, StringComparison.Ordinal) || s.StartsWith(GameActions.GiveArtifact, StringComparison.Ordinal)))
            {
                var groups = descriptions.GroupBy(s => s.StartsWith(GameActions.GiveAvatar, StringComparison.Ordinal) ? GameActions.GiveAvatar
                    : s.StartsWith(GameActions.GiveWeapon, StringComparison.Ordinal) ? GameActions.GiveWeapon : GameActions.GiveArtifact);
                return count + (target == null ? "" : "  ·  " + target) + "  ·  " +
                    string.Join("  /  ", groups.Select(g => g.Key + " " +
                        UiText.Commands.CountInParentheses(g.Count())));
            }
            return count + (target == null ? "" : "  ·  " + target) + "  ·  " +
                string.Join("  /  ", summary.Take(2)) + (summary.Length > 2 ? "  …" : "");
        }

        private static string ShenLine(string line, CommandLabels labels, out string target)
        {
            target = null;
            var a = line.Split(' ');
            int at = a[0] is "avatar" or "talent" or "quest" or "artifact" or "team" or "spawn" ? 2 : 1;
            if (a.Length <= at || a[at].Length < 2 || a[at][0] != '@' || a[at][1] == '0' ||
                !uint.TryParse(a[at].Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out uint uid) || uid == 0)
                return null;
            target = "UID " + a[at].Substring(1);

            static bool Id(string s, out int id) => Number(s, out id) && id > 0 && s[0] != '0';
            static string Destination(ItemMap map, string id, string action) =>
                Named(map, id, action) ?? action + "  #" + id;

            switch (a[0])
            {
                case "team" when a.Length is >= 4 and <= 8 && a[1] == "set":
                    var members = new string[a.Length - 3];
                    for (int i = 0; i < members.Length; i++)
                    {
                        if (!Id(a[i + 3], out int member) || TeamMember(member) is not string memberName)
                            return null;
                        members[i] = memberName;
                    }
                    if (a.Skip(3).Distinct().Count() != members.Length) return null;
                    return UiText.Commands.ReplaceEntireTeam + "  ·  " + string.Join(" → ", members);
                case "give" when a.Length == 6 && Id(a[2], out int weaponId) && Id(a[3], out int amount):
                    if (amount > 1_000_000 || Known(GameData.Weapons?[weaponId]) is not string weaponName ||
                        !(Option(a[4], "lv=", out int level) || Option(a[4], "level=", out level)) || level is < 1 or > 90 ||
                        !(Option(a[5], "r=", out int rank) || Option(a[5], "refinement=", out rank)) || rank is < 1 or > 5) return null;
                    return $"{GameActions.GiveWeapon}  {weaponName} × {amount}  ·  Lv.{level}  ·  " +
                        UiText.Commands.Refinement + " " + rank;
                case "artifact" when a.Length >= 6 && a[1] == "give" && Id(a[3], out int piece):
                    return ShenArtifact(a, piece, uid);
                case "avatar" when a.Length == 7 && a[1] == "skill" && Id(a[3], out int skillAvatar):
                    int skillId = QuickCommands.AvatarCatalogId(skillAvatar);
                    if (skillId == skillAvatar || Known(GameData.Avatars?[skillId]) is not string owner ||
                        !a.Skip(4).All(x => Id(x, out int n) && n <= 10)) return null;
                    return UiText.Catalog.SetSkills + $"  {owner} → {a[4]}/{a[5]}/{a[6]}";
                case "give" when a.Length == 4 && Id(a[2], out int item) && Id(a[3], out int count):
                    bool weapon = Known(GameData.Weapons?[item]) != null;
                    bool artifact = Known(GameData.Artifacts?[item]) != null;
                    var kind = weapon ? OperationKind.Weapon : artifact ? OperationKind.Artifact : OperationKind.Item;
                    var op = new GameOperation { Id = item, Kind = kind, Count = count };
                    // Use the generator's catalog exclusions and quantity limits. Never
                    // substitute regenerated text into a draft, history or execution.
                    if (!ShenActions.Build(op, uid).Contains(line)) return null;
                    var action = weapon ? GameActions.GiveWeapon : artifact ? GameActions.GiveArtifact : GameActions.GiveItem;
                    var name = weapon ? GameData.Weapons[item] : artifact ? GameData.Artifacts[item] : GameData.Items[item];
                    return $"{action}  {name} × {count}";
                case "avatar":
                case "talent":
                    if (a.Length is not (4 or 5) || !Id(a[3], out int full)) return null;
                    int catalogId = QuickCommands.AvatarCatalogId(full);
                    string avatar = Known(GameData.Avatars?[catalogId]);
                    if (full == catalogId || avatar == null) return null;
                    if (a.Length == 4)
                        return a[0] == "avatar" && a[1] == "add" ? GameActions.GiveAvatar + "  " + avatar : null;
                    if (!Id(a[4], out int value)) return null;
                    if (a[0] == "avatar" && a[1] == "level" && value is >= 2 and <= 90)
                        return UiText.Commands.SetLevel + $"  {avatar} → Lv.{value}";
                    if (a[0] == "talent" && a[1] == "unlock" && value <= 6)
                        return UiText.Commands.UnlockConstellations +
                            "  " + avatar + " → " + Constellation(value);
                    return null;
                case "tp" when a.Length == 4 && a[2] == "scene" && Id(a[3], out _):
                    return Teleport(new[] { "scene", a[3] }, 2, true) + "  ·  " +
                        UiText.Commands.SpawnPoint;
                case "tp" when a.Length is 5 or 6:
                    if (a.Length == 6 && !Id(a[5], out _)) return null;
                    return Teleport(a.Skip(1).ToArray(), a.Length - 1, true, shen: true);
                case "dungeon" when a.Length == 3 && Id(a[2], out _):
                    return Destination(GameData.Dungeons, a[2], labels.Domain);
                case "quest" when a.Length == 4 && a[1] is "accept" or "finish" && Id(a[3], out _):
                    return Destination(GameData.Quests, a[3], GameActions.Quest(a[1] == "accept" ? 0 : 1));
                case "quest" when a.Length == 5 && a[1] == "accept" && a[4] == "force" && Id(a[3], out _):
                    return Destination(GameData.Quests, a[3], GameActions.Quest(0)) + "  ·  " + UiText.Shen.Force;
                case "quest" when a.Length == 4 && a[1] == "fail" && Id(a[3], out _):
                    return Destination(GameData.Quests, a[3], UiText.Shen.Fail);
                case "quest" when a.Length == 4 && Id(a[3], out _):
                    return a[1] switch
                    {
                        "clear" => UiText.Shen.ClearQuest + "  #" + a[3],
                        "rollback" => UiText.Shen.Rollback + "  #" + a[3],
                        "finish-parent" => UiText.Shen.FinishMain + "  #" + a[3],
                        _ => null
                    };
                case "mail":
                    return ShenMail(line, a[1]);
                case "spawn" when a.Length is >= 5 and <= 7 && Id(a[3], out int entity):
                    bool monster = a[1] == "monster";
                    if (!monster && a[1] != "gadget") return null;
                    int end = monster ? 6 : 5;
                    if (a.Length < end || a.Length > end + 1 ||
                        !Option(a[4], "x=", out int quantity) || quantity is < 1 or > 50) return null;
                    string entityName = Known(monster ? GameData.Monsters?[entity] : GameData.Gadgets?[entity]);
                    var spawn = (monster ? UiText.Shen.Monster : UiText.Shen.Gadget) + "  " + (entityName ?? "#" + entity) + " × " + quantity;
                    if (monster)
                    {
                        if (!Option(a[5], "lv=", out int lv) || lv is < 1 or > 200) return null;
                        spawn += "  ·  Lv." + lv;
                    }
                    if (a.Length == end) return spawn;
                    return Option(a[end], "ah=", out int ahead) && ahead is >= 0 and <= 100
                        ? spawn + "  ·  " + UiText.Shen.Distance + " " + ahead : null;
                case "clock" when a.Length == 3 && ShenCommand.ValidClock(a[2]):
                    return UiText.Shen.Clock + "  →  " + a[2];
                case "kick" when a.Length == 2:
                    return UiText.Shen.Kick;
                case "chatban" when a.Length == 3:
                    return a[2] == "off" ? UiText.Shen.Unmute :
                        ShenCommand.ValidMute(a[2]) ? UiText.Shen.ChatBan + "  ·  " + a[2] : null;
                case "prop" when a.Length == 4 && int.TryParse(a[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _):
                    return PlayerActions.Describe(a[2], a[3]);
                case "openstate" when a.Length == 4 && a[3] is "0" or "1" && Id(a[2], out _):
                    return PlayerActions.Describe(a[3] == "1" ? "setopenstate" : "unsetopenstate", a[2]);
                case "unlockmap" when a.Length == 3:
                    string scope = a[2] switch
                    {
                        "waypoints" => UiText.Shen.WaypointsOnly, "statues" => UiText.Shen.StatuesOnly,
                        "domains" => UiText.Shen.DomainsOnly, "world" => UiText.Shen.WorldMap, _ => null
                    };
                    return scope == null ? null : UiText.Shen.Unlock + "  ·  " + scope;
                case "energy" when a.Length == 2:
                    return UiText.Play.Energy;
                case "relog" when a.Length == 2:
                    return UiText.Shen.Relog;
                case "godmode" when a.Length == 3:
                    return a[2] switch { "on" => UiText.Shen.GodOn, "off" => UiText.Shen.GodOff, _ => null };
                case "hp" when a.Length == 3 && Id(a[2], out int percent) && percent <= 100:
                    return UiText.Shen.Health.Replace("%", percent + "%");
                case "killall" when a.Length is 3 or 4 && a[2] == "all" && (a.Length == 3 || a[3] == "force"):
                    return UiText.Shen.ClearEnemies + "  ·  " + UiText.Shen.WholeScene +
                        (a.Length == 4 ? "  ·  " + UiText.Shen.Force : "");
                case "heal" when a.Length == 2:
                    return UiText.Commands.ReviveAndHealTheParty;
                case "weather" when a.Length == 3:
                    string weather = a[2] switch
                    {
                        "clear" => UiText.Commands.RestoreLocalWeather,
                        "sunny" or "cloudy" or "rain" or "thunderstorm" or "snow" or "mist" => Weather(new[] { "weather", a[2] }),
                        _ => null
                    };
                    return weather == null ? null : weather + "  ·  " +
                        UiText.Commands.AffectsAllPlayersInTheArea;
                default: return null;
            }
        }

        // Only summarize the exact single-recipient format emitted by the mail editor.
        // Show the original command if either quoted field needs escape processing.
        private static string ShenMail(string line, string player)
        {
            var fields = line.Substring(5 + player.Length).Split('"');
            if (fields.Length != 5 || fields[0] != " " || fields[2] != " " ||
                string.IsNullOrWhiteSpace(fields[1]) || string.IsNullOrWhiteSpace(fields[3]) ||
                fields[1].Contains('@') || fields[3].Contains('@')) return null;
            var text = UiText.Shen.Mail + "  ·  " + fields[1] + "  ·  " + fields[3];
            if (fields[4] == "") return text;
            var items = fields[4].Split(' ');
            if (items[0] != "" || items.Length > 11) return null;
            foreach (var item in items.Skip(1))
            {
                var pair = item.Split(':');
                if (pair.Length != 2 || !Number(pair[0], out int id) || id <= 0 ||
                    !Number(pair[1], out int amount) || amount is < 1 or > 1_000_000) return null;
                var name = Known(GameData.Items?[id]) ?? Known(GameData.Weapons?[id]) ?? Known(GameData.Artifacts?[id]);
                text += $"  ·  {name ?? "#" + id} × {amount}";
            }
            return text;
        }

        private static bool Option(string text, string prefix, out int value)
        {
            value = 0;
            return text.StartsWith(prefix, StringComparison.Ordinal) &&
                Number(text.Substring(prefix.Length), out value) &&
                text == prefix + value.ToString(CultureInfo.InvariantCulture);
        }

        private static string ShenArtifact(string[] parts, int id, uint uid)
        {
            if (Known(GameData.Artifacts?[id]) is not string name) return null;
            if (!Option(parts[parts.Length - 1], "lv=", out int level) ||
                !Number(parts[4], out int main) || parts[4].StartsWith("0", StringComparison.Ordinal)) return null;
            var rolls = parts.Skip(5).Take(parts.Length - 6).ToArray();
            if (level is < 0 or > 20 || Known(GameData.ArtifactMainAttribution?[main]) is not string stat) return null;
            var text = $"{GameActions.GiveArtifact}  {name} (#{id})  ·  +{level}  ·  {stat}";
            if (!ShenArtifacts.AcceptsRolls(uid, id, main, rolls, level)) return null;
            foreach (var group in rolls.GroupBy(s => s))
            {
                if (!Number(group.Key, out int sub) || sub <= 0 || group.Key[0] == '0' ||
                    Known(GameData.ArtifactSubAttribution?[sub]) is not string label) return null;
                text += "  ·  " + label + (group.Count() > 1 ? " × " + group.Count() : "");
            }
            return text;
        }

        private static string TranslateLine(string[] a, CommandLabels labels)
        {
            switch (a[0])
            {
                case "clear": return InventoryReview.Preview(a);
                case "team": return Team(a);
                case "give":
                case "giveart":
                case "givechar":
                case "spawn":
                case "drop":
                    return TranslateGive(a, labels);
                case "quest" when a.Length == 3 && a[1] is "add" or "finish":
                    return Named(GameData.Quests, a[2], GameActions.Quest(a[1] == "add" ? 0 : 1));
                case "achievement" when a.Length == 2:
                    return a[1] switch
                    {
                        "grantall" => UiText.Commands.GrantAllAchievements,
                        "revokeall" => UiText.Commands.RevokeAllAchievements,
                        _ => null
                    };
                case "achievement" when a.Length == 3 && a[1] is "grant" or "revoke":
                    return Named(GameData.Achievements, a[2], GameActions.Achievement(a[1] == "grant" ? 0 : 1));
                case "achievement" when a.Length == 4 && a[1] == "progress" && Number(a[3], out _):
                    var progress = Named(GameData.Achievements, a[2], GameActions.Achievement(2));
                    return progress == null ? null : progress + " → " + a[3];
                case "dungeon" when a.Length == 2: return Named(GameData.Dungeons, a[1], labels.Domain);
                case "cutscene" when a.Length == 2: return Named(GameData.CutScenes, a[1], labels.Cutscene);
                case "scene" when a.Length == 2:
                case "tp" when a.Length is 4 or 5:
                    return Teleport(a, a.Length);
                case "weather":
                    return Weather(a);
                case "unlockall" when a.Length == 1:
                    return UiText.Commands.UnlockAll;
                case "prop" when a.Length == 3:
                    bool enabled = a[2] == "on";
                    if (a[1] == "is_weather_locked" && a[2] is "on" or "off")
                        return enabled ? UiText.Commands.LockWeather
                            : UiText.Commands.UnlockWeather;
                    if (a[1].Equals("is_game_time_locked", StringComparison.OrdinalIgnoreCase) && a[2] is "on" or "off")
                        return enabled ? UiText.Commands.FreezeGameTime
                            : UiText.Common.ResumeGameTime;
                    return PlayerActions.Describe(a[1], a[2]);
                default:
                    return CharacterAction(a);
            }
        }

        // /scene id and /tp X Y Z [scene] share a destination. Never infer a
        // missing scene from Z, even if the number happens to be a known ID.
        private static string Teleport(string[] args, int end, bool allowUnknownScene = false, bool shen = false)
        {
            string scene, name = null;
            if (end == 4)
                scene = UiText.Commands.CurrentScene;
            else
            {
                string token = args[end - 1];
                if (!Number(token, out int id)) return null;
                name = Known(GameData.Scenes?[id]);
                if (name == null && !allowUnknownScene) return null;
                scene = UiText.Commands.Scene + " #" + token;
            }

            string result = GameActions.Teleport + " · " + scene;
            if (end > 2)
            {
                int offsets = 0;
                for (int i = 1; i <= 3; i++)
                {
                    if (!(shen ? ShenActions.IsAbsoluteCoordinate(args[i]) : Coordinate(args[i]))) return null;
                    if (args[i][0] == '~') offsets++;
                }
                result += $" · X={args[1]}  Y={args[2]}  Z={args[3]}";
                if (offsets == 3)
                    result += " · " + UiText.Commands.RelativeCoordinates;
                else if (offsets != 0)
                    result += " · " + UiText.Commands.MixedCoordinatesForOffsets;
            }
            return name == null ? result : result + " · " + name;
        }

        private static string TeamMember(int full)
        {
            int id = QuickCommands.AvatarCatalogId(full);
            return id == full ? null : Known(GameData.Avatars?[id]);
        }

        private static string Team(string[] args)
        {
            // GC and Luna add the base to every short number for both add and set.
            // Unlike /give, 1002 here resolves to 10001002, not 10000002.
            static string Member(int id) => TeamMember(id < 10_000_000 ? 10_000_000 + id : id);
            if (args.Length == 4 && args[1] == "set" && Number(args[2], out int position) && position > 0 &&
                Number(args[3], out int replacement) && Member(replacement) is string next)
                return UiText.Commands.ReplaceTeamSlot(args[2], next) + "  " + UiText.Commands.Character + " #" + args[3];
            if (args.Length != 3) return null;
            if (args[1] == "add" && Number(args[2], out int avatar))
            {
                if (Member(avatar) is not string name) return null;
                return UiText.Commands.AddToTeam + "  ·  " + name + "  " + UiText.Commands.Character + " #" + args[2];
            }
            if (args[1] != "remove") return null;
            var slot = args[2];
            var move = UiText.Commands.RemoveFromTeam;
            if (slot == "first") slot = UiText.Commands.FirstSlot;
            else if (slot == "last") slot = UiText.Commands.LastSlot;
            else if (Number(slot, out int index) && index > 0)
            {
                if (Known(GameData.Avatars?[index]) != null || index >= 10000000)
                    return UiText.Commands.CheckRemovingACharacterRequiresATeam(slot);
                slot = UiText.Commands.Slot(slot);
            }
            else return null;
            return move + "  ·  " + slot + "  ·  " + UiText.Commands.CharacterRetained;
        }

        private static string Named(ItemMap map, string token, string action) =>
            Number(token, out int id) && Known(map?[id]) is string name ? $"{action}  {name} (#{id})" : null;

        private static string TranslateGive(string[] a, CommandLabels labels)
        {
            if (a.Length < 2) return null;
            bool allAvatars = a[0] == "give" && a[1] == "avatars";
            bool allWeapons = a[0] == "give" && a[1] == "weapons";
            if (!Number(a[1], out int id) && !allWeapons && !allAvatars) return null;
            if (a[0] == "givechar")
            {
                if (a.Length != 3 || !Number(a[2], out _) || id < 10000000) return null;
                var name = Known(GameData.Avatars?[QuickCommands.AvatarCatalogId(id)]);
                return name == null ? null : $"{GameActions.GiveAvatar}  {name}  ·  Lv.{a[2]}";
            }
            var artifact = Known(GameData.Artifacts?[id]);
            if (a[0] == "giveart" || a[0] == "give" && artifact != null)
                return artifact == null ? null : Artifact(a, artifact);

            bool drop = a[0] is "spawn" or "drop";
            string item = Known(GameData.Items?[id]);
            string weapon = Known(GameData.Weapons?[id]);
            string avatar = Known(GameData.Avatars?[QuickCommands.AvatarCatalogId(id)]);
            bool isAvatar = allAvatars || !drop && avatar != null &&
                (a.Skip(2).Any(t => t.StartsWith("c", StringComparison.Ordinal)) || item == null);
            bool isWeapon = allWeapons || !drop && weapon != null;
            string title;
            if (allAvatars) title = labels.AllCharacters;
            else if (allWeapons) title = labels.AllWeapons;
            else if (isAvatar) title = GameActions.GiveAvatar + "  " + avatar;
            else if (isWeapon) title = GameActions.GiveWeapon + "  " + weapon;
            else if (item != null) title = (drop ? GameActions.DropItem : GameActions.GiveItem) + "  " + item;
            else return null;

            int? count = null, level = null, constellation = null, skill = null, refinement = null;
            for (int i = 2; i < a.Length; i++)
            {
                string token = a[i].ToLowerInvariant();
                int start = 0;
                while (start < token.Length && token[start] >= 'a' && token[start] <= 'z') start++;
                if (!Number(token.Substring(start), out int value)) return null;
                string key = token.Substring(0, start);
                if (key == "")
                {
                    if (isAvatar || allWeapons || a.Skip(2).Any(t => !Number(t, out _))) return null;
                    key = i switch { 2 => "x", 3 => "lv", 4 => "r", _ => "" };
                }
                switch (key)
                {
                    case "x" when !isAvatar && count == null && value > 0: count = value; break;
                    case "lv" when level == null && a[0] != "drop": level = value; break;
                    case "c" when isAvatar && constellation == null: constellation = value; break;
                    case "sl" when isAvatar && skill == null: skill = value; break;
                    case "r" when isWeapon && refinement == null: refinement = value; break;
                    default: return null;
                }
            }
            if (count.HasValue) title += $" × {count}";
            if (level.HasValue && (level != 1 || isAvatar || isWeapon)) title += $"  ·  Lv.{level}";
            if (constellation.HasValue) title += "  ·  " + Constellation(constellation.Value);
            if (skill.HasValue) title += "  ·  " + UiText.Common.Talents + " " + skill;
            if (refinement.HasValue) title += "  ·  " + UiText.Commands.Refinement + " " + refinement;
            return title;
        }

        private static string Artifact(string[] a, string name)
        {
            bool legacy = a[0] == "giveart";
            if (a.Length < 3 || !legacy && !a[2].StartsWith("lv", StringComparison.Ordinal)) return null;
            if (!Number(legacy ? a[a.Length - 1] : a[2].Substring(2), out int level)) return null;
            if (legacy) level--;
            if (level < 0 || level > 20) return null;
            var title = $"{GameActions.GiveArtifact}  {name} (#{a[1]})  ·  +{level}";
            if (a.Length == 3) return title;
            int start = legacy ? 2 : 3;
            if (!Number(a[start], out int main) || Known(GameData.ArtifactMainAttribution?[main]) is not string mainName) return null;
            title += "  ·  " + mainName;
            for (int i = start + 1; i < a.Length - (legacy ? 1 : 0); i++)
            {
                var parts = a[i].Split(',');
                if (parts.Length > 2 || !Number(parts[0], out int sub) ||
                    Known(GameData.ArtifactSubAttribution?[sub]) is not string stat) return null;
                title += "  ·  " + stat;
                if (parts.Length == 2)
                {
                    if (!Number(parts[1], out int rolls) || rolls < 1) return null;
                    title += " × " + rolls;
                }
            }
            return title;
        }

        private static string Constellation(int value) =>
            UiText.Commands.Constellation(value);

        private static string CharacterAction(string[] a)
        {
            string active = UiText.Commands.ActiveCharacter;
            string everyone = UiText.Commands.AllCharacters;
            switch (a[0])
            {
                case "setconst" when (a.Length == 2 || a.Length == 3 && a[2] == "all") && Number(a[1], out int c):
                    return (a.Length == 3 ? everyone : active) + " → " + Constellation(c);
                case "resetconst" when a.Length == 1 || a.Length == 2 && a[1] == "all":
                    return (a.Length == 2 ? everyone : active) + "  ·  " +
                        UiText.Commands.ResetConstellations;
                case "talent" when a.Length == 3 && Number(a[2], out int level):
                    var talent = a[1] switch
                    {
                        "n" => UiText.Commands.NormalAttack,
                        "e" => UiText.Commands.ElementalSkill,
                        "q" => UiText.Commands.ElementalBurst,
                        "all" => UiText.Commands.AllTalents,
                        _ => null
                    };
                    return talent == null ? null : $"{active}  ·  {talent} → Lv.{level}";
                case "se" when a.Length == 2:
                    var choice = TravelerElements.ClassicOrder.FirstOrDefault(item => item.Argument == a[1]);
                    return choice.Argument == null ? null : UiText.Commands.TravelerElement + " → " + CommandLabels.ElementName(choice.Element);
                case "setstats" when a.Length is 3 or 4:
                    bool unlock = a[1] == "unlock";
                    bool locked = a[1] == "lock";
                    if (a.Length != (locked ? 4 : 3)) return null;
                    string key = a[locked || unlock ? 2 : 1];
                    if (SetStatsCommand.Stats == null) SetStatsCommand.InitStats();
                    var stat = SetStatsCommand.Stats?.FirstOrDefault(s => s.ArgName == key);
                    if (stat == null) return null;
                    var title = $"{active}  ·  {stat.Name}";
                    if (unlock) return title + "  ·  " + UiText.Commands.Unlock;
                    string value = a[a.Length - 1];
                    var percent = value.EndsWith("%", StringComparison.Ordinal);
                    if (percent != stat.Percent || !DecimalValue((percent ? value.Substring(0, value.Length - 1) : value).Replace(',', '.'))) return null;
                    return title + " → " + value + (locked ? "  ·  " + UiText.Commands.Lock : "");
                default: return null;
            }
        }

        private static string Weather(string[] a)
        {
            if (a.Length == 1) return UiText.Commands.CheckWeather;
            string type;
            if (a.Length == 3 && a[1] == "0" && Number(a[2], out int index) && index <= 6)
                type = new[] { "none", "sunny", "cloudy", "rain", "thunderstorm", "snow", "mist" }[index];
            else if (a.Length == 2) type = a[1];
            else return null;
            string weather = type switch
            {
                "none" => UiText.Commands.NoValue,
                "sunny" => UiText.Commands.Sunny,
                "cloudy" => UiText.Commands.Cloudy,
                "rain" => UiText.Commands.Rain,
                "thunderstorm" => UiText.Commands.Thunderstorm,
                "snow" => UiText.Commands.Snow,
                "mist" => UiText.Commands.Mist,
                _ => Number(type, out int id) && Known(GameData.Weathers?[id]) is string name ? $"{name} (#{id})" : null
            };
            return weather == null ? null : UiText.Commands.Weather + " → " + weather;
        }

        internal static string Describe(string text, CommandLabels labels, ServerFamily family = ServerFamily.Grasscutter)
        {
            if (family == ServerFamily.OpenShen) return Friendly(text, labels, family) ?? text;
            if (text.Contains('|'))
            {
                var lines = text.Split('|').Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
                // Report only explicit trailing UID arguments. Never rewrite user commands.
                string Target(string line)
                {
                    line = line.TrimEnd();
                    int at = line.LastIndexOf(" @", StringComparison.Ordinal);
                    if (at < 0) return null;
                    string value = line.Substring(at + 2);
                    return value.Length > 0 && value.All(char.IsDigit) ? value : null;
                }
                var targets = lines.Select(Target).Distinct().Take(2).ToArray();
                string summary = $"{labels.Title}   ×   {lines.Length}";
                if (targets.Length > 1) return summary + "    ·    " + labels.MixedTargets;
                return targets.FirstOrDefault() is string target ? summary + "    ·    UID " + target : summary;
            }

            var parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return labels.Title;
            string verb = parts[0].TrimStart('/').ToLowerInvariant();
            var uid = parts.LastOrDefault(t => t.Length > 1 && t[0] == '@');
            string suffix = uid == null ? "" : "    ·    UID " + uid.Substring(1);
            string description = labels.Title + "    /" + verb;
            int end = uid != null && parts.Last() == uid ? parts.Length - 1 : parts.Length;

            string Resolve(ItemMap map, int index, string title)
            {
                if (index >= end || !int.TryParse(parts[index], out int id)) return title;
                string name = map?[map == GameData.Avatars ? QuickCommands.AvatarCatalogId(id) : id];
                return name == null || name == ItemMap.EmptyName ? title + "  #" + id : title + "   ·   " + name;
            }

            if (verb == "give" && end >= 2 && parts[1] == "avatars")
                description = labels.AllCharacters;
            else if (verb == "give" && end >= 2 && parts[1] == "weapons")
                description = labels.AllWeapons;
            else if (verb == "give" && end >= 2 && int.TryParse(parts[1], out int id))
            {
                if (QuickCommands.AvatarCatalogId(id) != id || parts.Skip(2).Any(t => t.StartsWith("c", StringComparison.OrdinalIgnoreCase)))
                    description = Resolve(GameData.Avatars, 1, GameActions.GiveAvatar);
                else if (GameData.Weapons?[id] is string weapon && weapon != ItemMap.EmptyName)
                    description = GameActions.GiveWeapon + "   ·   " + weapon;
                else if (GameData.Artifacts?[id] is string artifact && artifact != ItemMap.EmptyName)
                    description = GameActions.GiveArtifact + "   ·   " + artifact;
                else if (GameData.Items?[id] is string item && item != ItemMap.EmptyName)
                    description = GameActions.GiveItem + "   ·   " + item;
                else if (GameData.Avatars?[id] is string avatar && avatar != ItemMap.EmptyName)
                    description = GameActions.GiveAvatar + "   ·   " + avatar;

                foreach (var token in parts.Skip(2))
                {
                    if (token.StartsWith("x", StringComparison.OrdinalIgnoreCase) && int.TryParse(token.Substring(1), out int amount))
                        description += " × " + amount;
                    else if (token.StartsWith("lv", StringComparison.OrdinalIgnoreCase) && int.TryParse(token.Substring(2), out int level))
                    {
                        if (level != 1 || GameData.Items?[id] == ItemMap.EmptyName) description += "   ·   Lv." + level;
                    }
                    else if (token.StartsWith("c", StringComparison.OrdinalIgnoreCase) && int.TryParse(token.Substring(1), out int constellation))
                        description += "   ·   C" + constellation;
                    else if (token.StartsWith("r", StringComparison.OrdinalIgnoreCase) && int.TryParse(token.Substring(1), out int refinement))
                        description += "   ·   R" + refinement;
                }
            }
            else if (verb == "quest" && end >= 3)
                description = Resolve(GameData.Quests, 2, parts[1] switch
                {
                    "add" => GameActions.Quest(0), "finish" => GameActions.Quest(1), _ => Strings.PageQuestTitle
                });
            else if (verb == "achievement" && end >= 3)
                description = Resolve(GameData.Achievements, 2, parts[1] switch
                {
                    "grant" => GameActions.Achievement(0), "revoke" => GameActions.Achievement(1),
                    "progress" => GameActions.Achievement(2), _ => Strings.PageAchievementTitle
                });
            else if ((verb == "scene" && end == 2) || (verb == "tp" && end is 4 or 5))
                description = Teleport(parts, end, allowUnknownScene: true) ?? description;
            else if (verb == "dungeon")
                description = Resolve(GameData.Dungeons, 1, labels.Domain);
            else if (verb == "cutscene")
                description = Resolve(GameData.CutScenes, 1, labels.Cutscene);
            else if (verb == "giveart")
                description = Resolve(GameData.Artifacts, 1, GameActions.GiveArtifact);
            else if (verb == "givechar")
                description = Resolve(GameData.Avatars, 1, GameActions.GiveAvatar);
            return description + suffix;
        }
    }

    internal sealed class CommandLabels
    {
        private static string T(string key) => Localization.LocalizationService.WorkbenchText(key);
        internal static string ElementName(AvatarElement element) => element switch
        {
            AvatarElement.Pyro => UiText.Commands.Pyro,
            AvatarElement.Hydro => UiText.Commands.Hydro,
            AvatarElement.Anemo => UiText.Commands.Anemo,
            AvatarElement.Cryo => UiText.Commands.Cryo,
            AvatarElement.Geo => UiText.Commands.Geo,
            AvatarElement.Electro => UiText.Commands.Electro,
            AvatarElement.Dendro => UiText.Commands.Dendro,
            _ => UiText.Commands.None
        };

        public string Auto => T("Auto");
        public string Prompt => T("Command");
        public string History => T("History");
        public string Log => T("Log");
        public string Clear => T("Clear");
        public string Copied => T("Copied");
        public string Title => UiText.Commands.CommandPreview;
        public string AllCharacters => UiText.Commands.GiveAllCharacters;
        public string AllWeapons => UiText.Commands.GiveAllWeapons;
        public string Domain => UiText.Common.EnterDomain;
        public string Cutscene => UiText.Common.PlayCutscene;
        public string Prepared => UiText.Commands.Ready;
        public string Sending => UiText.Commands.Running;
        public string Reply => UiText.Commands.ServerReply;
        public string Failed => UiText.Commands.Stopped;
        public string MixedTargets => UiText.Commands.MixedTargetUIDs;
        public string HistoryShort => UiText.Commands.History;
        public string LogShort => UiText.Commands.Log;
        public string Queue => UiText.Commands.Queue;
        public string QueueHint => UiText.Commands.SelectAndOrderActionsThenCombine;
        public string Add => UiText.Common.AddToQueue;
        public string Apply => UiText.Commands.CombineSelected;
        public string ApplyHint => UiText.Commands.ReplaceThePreviewWithoutRunningAnything;
        public string Include => UiText.Commands.IncludeAction;
        public string Up => UiText.Commands.MoveUp;
        public string Down => UiText.Commands.MoveDown;
        public string Undo => UiText.Commands.UndoRemoval;
        public string Remove => UiText.Common.Remove;
        public string Empty => UiText.Commands.PrepareAnActionThenClickAddTo;
        public string Close => UiText.Common.Collapse;
        public string Load => UiText.Commands.ChooseAnActionToReview;
        public string RequireDraft => UiText.Commands.CheckActionsAndEditOrRemoveBlank;
    }
}
