// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    // Store resource IDs so saved builds work across all UI languages.
    internal sealed class ArtifactBuild
    {
        public string Name { get; set; }
        public int SetId { get; set; }
        public int Slot { get; set; }
        public int Stars { get; set; }
        public int Level { get; set; }
        public int MainId { get; set; }
        public List<Roll> Rolls { get; set; } = new();

        internal sealed class Roll
        {
            public int Id { get; set; }
            public int Count { get; set; }
        }

        internal ArtifactBuild Copy()
        {
            var result = (ArtifactBuild)MemberwiseClone();
            result.Rolls = Rolls.Select(r => new Roll { Id = r.Id, Count = r.Count }).ToList();
            return result;
        }

        internal int[] AvailableStars(int slot) => GameData.Artifacts.Ids
            .Where(id => id / 1000 == SetId && id / 10 % 10 == slot)
            .Select(id => id / 100 % 10).Distinct().ToArray();

        internal bool Available => GameData.ArtifactCats.Ids.Contains(SetId)
            && AvailableStars(Slot).Contains(Stars)
            && (MainId == 0 || GameData.ArtifactMainAttribution.Ids.Contains(MainId))
            && Rolls != null && Rolls.All(r => r != null && r.Count is >= 1 and <= 1000
                && GameData.ArtifactSubAttribution.Ids.Contains(r.Id));

        // Names can vary between rolls even in the same language. Prefer the
        // highest initial affix count actually present for this exact piece.
        internal static int ResolveId(int setId, int stars, int slot)
        {
            int prefix = setId * 100 + stars * 10 + slot;
            return GameData.Artifacts.Ids.LastOrDefault(id => id / 10 == prefix);
        }

        // Imported builds can specify a lower initial affix count than the editor default.
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int SourceId { get; set; }

        internal int ItemId => SourceId != 0 && SourceId / 10 == SetId * 100 + Stars * 10 + Slot
            && GameData.Artifacts[SourceId] != ItemMap.EmptyName ? SourceId : ResolveId(SetId, Stars, Slot);
        internal string PartName => GameData.Artifacts[ItemId];

        internal static int MaxLevel(int stars) => stars switch { 5 => 20, 4 => 16, 3 => 12, _ => 4 };

        /// <summary>Match a loadout's specified rolls without changing the stored piece or its export.</summary>
        internal ArtifactBuild ForDelivery()
        {
            // GC randomly fills missing rolls. The final digit selects the number
            // of starting stats within the same set, rarity and slot.
            if (Stars != 5 || Level is < 0 or > 20 || MainId == 0 || Rolls == null) return this;
            int item = ItemId;
            if (SourceId != 0 && SourceId != item) return this;
            long initial = Rolls.Sum(r => (long)r.Count) - Level / 4;
            if (initial is not (3 or 4) || item % 10 == initial) return this;
            int equivalent = item / 10 * 10 + (int)initial;
            if (GameData.Artifacts[equivalent] == ItemMap.EmptyName) return this;
            var copy = Copy();
            copy.SourceId = equivalent;
            return copy;
        }
    }
}
