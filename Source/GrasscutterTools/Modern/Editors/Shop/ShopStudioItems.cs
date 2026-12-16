// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    // Shop.json and Drop.json both refer to equipment by its inventory ID.
    internal static class StudioItems
    {
        internal static string Name(int id) => GameData.Items[id] is var name && name != ItemMap.EmptyName
            ? name : GameData.Weapons[id];

        internal static string IconKey(int id) => id <= 0 ? null :
            GameData.Weapons[id] != ItemMap.EmptyName ? "Weapon/" + id : "Item/" + id;

        internal static IEnumerable<string> Lines()
        {
            var known = new HashSet<int>(GameData.Items.AllIds);
            return GameData.Items.Lines.Concat(GameData.Weapons.Lines.Where(line => !known.Contains(ItemMap.ToId(line))));
        }
    }
}
