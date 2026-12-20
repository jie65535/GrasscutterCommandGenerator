// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using GrasscutterTools.Game;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal static class ShenActions
    {
        private static readonly string[] Climates = { "clear", "sunny", "cloudy", "rain", "thunderstorm", "snow", "mist" };

        // Each line is a separate RunCommand. Stop on failure, particularly if the avatar is already owned.
        internal static string[] Build(GameOperation op, uint uid) =>
            Build(op, uid, ServerCapabilities.For(ServerFamily.OpenShen));

        internal static string[] Build(GameOperation op, uint uid, ServerCapabilities capabilities)
        {
            if (uid == 0 || !capabilities.NativeOnly || !capabilities.Supports(op)) return Array.Empty<string>();
            int id = op.Id;
            string target = "@" + uid.ToString(CultureInfo.InvariantCulture);
            switch (op.Kind)
            {
                case OperationKind.Item when op.Level == 1 && OrdinaryItem(id):
                case OperationKind.Weapon when Known(GameData.Weapons, id):
                case OperationKind.Artifact when Known(GameData.Artifacts, id):
                    if (op.Count is < 1 or > 1_000_000) break;
                    if (op.Kind == OperationKind.Weapon && (op.Level != 1 || op.Refinement != 1))
                    {
                        if (op.Level is < 1 or > 90 || op.Refinement is < 1 or > 5) break;
                        return new[] { $"give {target} {id} {op.Count} level={op.Level} refinement={op.Refinement}" };
                    }
                    return new[] { $"give {target} {id} {op.Count}" };

                case OperationKind.Avatar:
                case OperationKind.AvatarSkills:
                    // Material IDs use two ranges, e.g. 1002 and 4100. The command takes an avatar ID.
                    if (op.Count != 1 || id is not (>= 1002 and <= 1099 or >= 4100 and <= 4999) || !Known(GameData.Avatars, id) ||
                        op.Level is < 1 or > 90 || op.Constellation is < 0 or > 6 || op.Skill is < 0 or > 10) break;
                    int avatar = 10_000_000 + id % 1000;
                    string skill = $"avatar skill {target} {avatar} {op.Skill} {op.Skill} {op.Skill}";
                    if (op.Kind == OperationKind.AvatarSkills) return new[] { skill };
                    var lines = new List<string> { $"avatar add {target} {avatar}" };
                    if (op.Level > 1) lines.Add($"avatar level {target} {avatar} {op.Level}");
                    if (op.Constellation > 0) lines.Add($"talent unlock {target} {avatar} {op.Constellation}");
                    if (op.Skill > 0) lines.Add(skill);
                    return lines.ToArray();

                case OperationKind.TeamSet when op.TeamMembers is { Length: >= 1 and <= 5 }:
                    var members = op.TeamMembers.Select(TeamActions.FullId).ToArray();
                    if (members.Contains(0) || members.Distinct().Count() != members.Length) break;
                    return new[] { $"team set {target} " + string.Join(" ", members) };

                case OperationKind.Scene when id > 0:
                    return new[] { $"tp {target} scene {id}" };
                case OperationKind.Teleport:
                    if (op.Map is <= 0 || op.Coordinates is not { Length: 3 } || !op.Coordinates.All(IsAbsoluteCoordinate)) break;
                    string scene = op.Map.HasValue ? $" {op.Map.Value}" : "";
                    return new[] { $"tp {target} {string.Join(" ", op.Coordinates)}{scene}" };
                case OperationKind.Dungeon when id > 0:
                    return new[] { $"dungeon {target} {id}" };

                case OperationKind.QuestAdd when id > 0:
                    return new[] { $"quest accept {target} {id}" };
                case OperationKind.QuestFinish when id > 0:
                    return new[] { $"quest finish {target} {id}" };
                case OperationKind.QuestBoth when id > 0:
                    return new[] { $"quest accept {target} {id}", $"quest finish {target} {id}" };
                case OperationKind.Energy: return new[] { $"energy {target}" };
                case OperationKind.ClearEnemies: return new[] { $"killall {target} all" };
                case OperationKind.Heal:
                    return new[] { $"heal {target}" };
                case OperationKind.Weather when id >= 0 && id < Climates.Length:
                    return new[] { $"weather {target} {Climates[id]}" };
            }
            return Array.Empty<string>();
        }

        private static bool Known(ItemMap map, int id) => id > 0 && map != null && map[id] != ItemMap.EmptyName;

        // The general item list also contains avatar materials.
        private static bool OrdinaryItem(int id) =>
            id > 0 && GameData.Items != null && GameData.Items[id] != ItemMap.EmptyName &&
            !Known(GameData.Avatars, id) && !Known(GameData.Weapons, id) && !Known(GameData.Artifacts, id);

        // The admin caller has no position. Even a player target does not make relative axes valid.
        internal static bool IsAbsoluteCoordinate(string text) =>
            float.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture, out var value) && !float.IsInfinity(value) && !float.IsNaN(value) &&
            !text.Any(char.IsControl);
    }
}
