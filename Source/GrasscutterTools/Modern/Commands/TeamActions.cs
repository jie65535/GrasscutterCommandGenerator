// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    /// <summary>
    /// A slot refers to the live player's team and starts at one. OpenCommand can edit
    /// a slot but cannot safely reconstruct an unknown team using a series of edits.
    /// </summary>
    internal static class TeamActions
    {
        internal static GameOperation Add(int avatarId) =>
            new() { Kind = OperationKind.TeamAdd, Id = avatarId };

        internal static GameOperation Replace(int slot, int avatarId) =>
            new() { Kind = OperationKind.TeamReplace, TeamSlot = slot, Id = avatarId };

        internal static GameOperation Remove(int slot) =>
            new() { Kind = OperationKind.TeamRemove, TeamSlot = slot };

        // The server knows the live team's size. A saved lineup can have a different length.
        internal static GameOperation RemoveLast() => new() { Kind = OperationKind.TeamRemoveLast };

        // Capture the order when the player confirms. Later edits must not change the draft.
        internal static GameOperation Set(IReadOnlyList<int> members) =>
            new() { Kind = OperationKind.TeamSet, TeamMembers = members?.ToArray() };

        // Both team dialects accept full avatar IDs. GC's /give shorthand is not
        // valid here, and an unknown ID must never be normalized to a different hero.
        internal static int FullId(int catalogId)
        {
            if (catalogId is not (>= 1002 and <= 1099 or >= 4100 and <= 4999) ||
                GameData.Avatars == null || GameData.Avatars[catalogId] == ItemMap.EmptyName)
                return 0;
            return 10_000_000 + catalogId % 1000;
        }
    }
}
