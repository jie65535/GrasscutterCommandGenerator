// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using Send = GrasscutterTools.Pages.BasePage.SetCommandHandler;

namespace GrasscutterTools.Game
{
    // Shared by the compact WPF catalog and the full WinForms pages.
    internal static class QuickCommands
    {
        internal static void Item(Send send, int id, int count, int level) =>
            send("/give", $"{id} x{count} lv{level}");

        internal static void Weapon(Send send, int id, int count, int level, int refinement) =>
            send("/give", $"{id} x{count} lv{level} r{refinement}");

        // GC and Luna expand only 1001–1099 as short avatar IDs. 4100+ is a material
        // ID in the catalog, so expand it only when the user is granting a character.
        internal static int AvatarId(int id) => id == 1001 || id is >= 4100 and <= 4999 ? AvatarFullId(id) : id;

        internal static int AvatarFullId(int id) => id switch
        {
            >= 1001 and <= 1099 => 10_000_000 + id - 1000,
            >= 4100 and <= 4999 => 10_000_000 + id - 4000,
            _ => id
        };

        internal static int AvatarCatalogId(int id) => id switch
        {
            >= 10_000_001 and <= 10_000_099 => id - 10_000_000 + 1000,
            >= 10_000_100 and <= 10_000_999 => id - 10_000_000 + 4000,
            _ => id
        };

        internal static void Avatar(Send send, int id, int level, int constellation, int skill) =>
            send("/give", $"{AvatarId(id)} lv{level} c{constellation} sl{skill}");

        internal static void Scene(Send send, int id) => send("/tp", $"0 400 0 {id}");
    }
}
