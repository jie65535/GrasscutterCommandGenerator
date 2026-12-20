// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using GrasscutterTools.Modern;

namespace GrasscutterTools.Servers
{
    [Flags]
    internal enum ShenFeatures
    {
        None = 0, Weapon = 1, Artifact = 2, Skill = 4, TeamSet = 8, Energy = 16, ClearEnemies = 32, GachaReload = 64
    }

    /// <summary>Actions the selected adapter can express. Server permissions still apply.</summary>
    internal readonly struct ServerCapabilities
    {
        private readonly ServerFamily family;

        private ServerCapabilities(ServerFamily family, ShenFeatures features)
        {
            this.family = family;
            Features = family == ServerFamily.OpenShen ? features : ShenFeatures.None;
        }

        internal static ServerCapabilities For(ServerFamily family, ShenFeatures features = ShenFeatures.None) =>
            new(family, features);

        internal ShenFeatures Features { get; }

        internal bool UsesOpenCommand => family is ServerFamily.Grasscutter or ServerFamily.LunaGC or ServerFamily.AstaPS;
        internal bool NativeOnly => family == ServerFamily.OpenShen;
        internal bool SceneCommand => family is ServerFamily.LunaGC or ServerFamily.AstaPS;
        internal bool AvatarSkills => UsesOpenCommand || (Features & ShenFeatures.Skill) != 0;
        internal bool WeaponUpgrades => UsesOpenCommand || (Features & ShenFeatures.Weapon) != 0;
        internal bool CustomArtifacts => UsesOpenCommand || (Features & ShenFeatures.Artifact) != 0;
        internal bool BasicLoadouts => NativeOnly;
        internal bool TeamSet => (Features & ShenFeatures.TeamSet) != 0;

        // Check at the command boundary too. A cached or hidden control must not
        // silently turn a request for upgraded equipment into a base item.
        internal bool Supports(GameOperation action)
        {
            if (action == null || !(NativeOnly || UsesOpenCommand)) return false;
            return action.Kind switch
            {
                OperationKind.Energy => UsesOpenCommand || Features.HasFlag(ShenFeatures.Energy),
                OperationKind.ClearEnemies => UsesOpenCommand || Features.HasFlag(ShenFeatures.ClearEnemies),
                OperationKind.QuestStatus or OperationKind.Position => UsesOpenCommand,
                OperationKind.QuestList or OperationKind.QuestSkip or OperationKind.DpsStart or OperationKind.DpsStop
                    or OperationKind.OwnedAvatar or OperationKind.Waypoints => family == ServerFamily.AstaPS,
                OperationKind.Avatar => AvatarSkills || action.Skill == 0,
                OperationKind.AvatarSkills => NativeOnly && AvatarSkills && action.Skill is >= 1 and <= 10,
                OperationKind.Weapon => WeaponUpgrades || action.Level == 1 && action.Refinement == 1,
                OperationKind.Artifact => BasicLoadouts && action.Level == 1 && action.Count == 1,
                OperationKind.Cutscene => UsesOpenCommand,
                OperationKind.Weather => NativeOnly,
                OperationKind.TeamAdd or OperationKind.TeamReplace or
                    OperationKind.TeamRemove or OperationKind.TeamRemoveLast => UsesOpenCommand,
                OperationKind.TeamSet => TeamSet,
                _ => true
            };
        }
    }
}
