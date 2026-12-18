// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace GrasscutterTools.Game
{
    /// <summary>Source-table traits; prototype IDs and weapon families must not be inferred from ID suffixes.</summary>
    internal static class CatalogTraits
    {
        internal sealed class Avatar
        {
            public int FullId { get; set; }
            public bool Formal { get; set; }
            public int WeaponType { get; set; }
            public int Stars { get; set; }
        }

        private sealed class Data
        {
            public Dictionary<int, Avatar> Avatars { get; set; }
            public Dictionary<int, int> Weapons { get; set; }
        }

        private static readonly Data Traits = Read();
        private static Data Read()
        {
            using var input = typeof(CatalogTraits).Assembly.GetManifestResourceStream("GrasscutterTools.CatalogTraits");
            using var reader = new StreamReader(input);
            return JsonConvert.DeserializeObject<Data>(reader.ReadToEnd());
        }

        internal static Avatar Character(int id) => Traits.Avatars.TryGetValue(QuickCommands.AvatarCatalogId(id), out var value) ? value : null;
        internal static bool Formal(int id) => Character(id)?.Formal == true;
        internal static int AvatarWeapon(int id) => Character(id)?.WeaponType ?? 0;
        internal static int Weapon(int id) => Traits.Weapons.TryGetValue(id, out int type) ? type : 0;

        internal static int ParseWeaponType(string type) => type switch
        {
            "WEAPON_SWORD_ONE_HAND" => 11, "WEAPON_CLAYMORE" => 12,
            "WEAPON_POLE" => 13, "WEAPON_CATALYST" => 14,
            "WEAPON_BOW" => 15, "WEAPON_CROSSBOW" => 16, _ => 0
        };
    }
}
