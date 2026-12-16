// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;


namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void AddSpawnMatches(List<Entry> matches, string query)
        {
            if (visiblePages.Find(p => p is PageSpawn) is not PageSpawn page) return;
            int position = 0;
            while (position < matches.Count && (matches[position].Id == query ||
                matches[position].Name.Equals(query, StringComparison.OrdinalIgnoreCase))) position++;

            void Add(int id, bool gadget, string name)
            {
                var kind = gadget ? UiText.Catalog.Object
                    : UiText.Catalog.Creature;
                string hint = UiText.Catalog.OpenSpawnSelectTheEntryThereTo;
                matches.Insert(position++, new Feature(this, $"{kind} {id} · {name}", Icon(page), hint, () =>
                {
                    form.SelectPage(page);
                    page.LocateEntity(id, gadget);
                }));
            }

            if (int.TryParse(query, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                if (number.ToString(CultureInfo.InvariantCulture) != query) return;
                var monster = GameData.Monsters[number];
                var gadget = GameData.Gadgets[number];
                if (monster != ItemMap.EmptyName) Add(number, false, monster);
                if (gadget != ItemMap.EmptyName) Add(number, true, gadget);
                return;
            }

            // Compare the loaded name arrays directly. Do not parse lines, allocate
            // substrings or create a catalog entry for every entity on each keypress.
            int remaining = 2;
            void Find(ItemMapGroup groups, bool gadget)
            {
                foreach (var map in groups.Values)
                {
                    for (int i = 0; i < map.Names.Length; i++)
                    {
                        string name = map.Names[i];
                        if (name.Length != query.Length && !HasSpawnAlias(name, query)) continue;
                        if (!name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) continue;
                        Add(map.Ids[i], gadget, name);
                        if (--remaining == 0) return;
                    }
                }
            }
            Find(GameData.Monsters, false);
            if (remaining > 0) Find(GameData.Gadgets, true);
        }

        // Only the complete label before a known metadata suffix is an alias.
        private static bool HasSpawnAlias(string name, string query)
        {
            int n = query.Length;
            if (n >= name.Length) return false;
            return name[n] switch
            {
                ' ' => string.CompareOrdinal(name, n, " - [N/A] ", 0, 9) == 0,
                '-' when name.Length == n + 5 => name.EndsWith("-家园物件", StringComparison.Ordinal)
                    || name.EndsWith("-家園物件", StringComparison.Ordinal),
                _ => false
            };
        }
    }
}
