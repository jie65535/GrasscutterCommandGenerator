// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using GrasscutterTools.Core.Search;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using Newtonsoft.Json;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static readonly string[] FeaturedItems =
        {
            "201", "202", "203", "223", "224", "106", "107", "104003",
            "104013", "101", "102", "105", "104001", "104002", "104011", "104012",
            "221", "222", "204", "107009", "107012", "220007", "104319", "104201",
            "105002", "105003", "113021", "101101", "101102", "101103", "101104", "101105"
        };

        // Store stable page + ID pairs. Names and classifications change with the UI language.
        private sealed class CatalogPreferences
        {
            public HashSet<string> Pinned { get; } = new();
            public HashSet<string> VisitedViewpoints { get; } = new();
            public List<string> Recent { get; } = new();
            public Dictionary<string, bool> Views { get; } = new();
            public bool Online { get; set; } = true;

            private static string FilePath => Common.GetAppDataFile("Catalog.json");

            public static CatalogPreferences Load()
            {
                try
                {
                    if (File.Exists(FilePath))
                        return JsonConvert.DeserializeObject<CatalogPreferences>(File.ReadAllText(FilePath)) ?? new CatalogPreferences();
                }
                catch (Exception ex) { Logger.W(nameof(CatalogPreferences), "Cannot read catalog preferences", ex); }
                return new CatalogPreferences();
            }

            public void Save()
            {
                try { Core.Storage.AtomicFile.WriteText(FilePath, JsonConvert.SerializeObject(this)); }
                catch (Exception ex) { Logger.W(nameof(CatalogPreferences), "Cannot save catalog preferences", ex); }
            }

            public void Record(string key)
            {
                if (Recent.FirstOrDefault() == key) return;
                Recent.Remove(key);
                Recent.Insert(0, key);
                if (Recent.Count > 60) Recent.RemoveRange(60, Recent.Count - 60);
                Save();
            }
        }

        private class Entry : INotifyPropertyChanged
        {
            private readonly Workbench owner;
            private bool selected;
            public BasePage Page { get; }
            public string Category => Kind == "Dungeon" ? owner.sceneLabels.GetString("RbListDungeons.Text") : Page.Text;
            public CatalogDocument Document { get; }
            public string Name => Document.Name;
            public string Id => Document.Id;
            public string Group => Document.Group;
            public string Key => Document.Key;
            public string Picture => this is Feature ? null : Key;
            public string Kind => Document.Kind;
            public bool AvatarTile => owner.category == nameof(PageAvatar);
            public System.Windows.Media.Imaging.BitmapImage ElementIcon =>
                AvatarTile && int.TryParse(Id, out int id) ? BuiltInImages.ElementForAvatar(id) : null;
            public bool CompactTile => AvatarTile || owner.category is nameof(PageGiveItem) or nameof(PageGiveWeapon);
            public int WeaponQuality { get; }
            public string QualityLabel => WeaponQuality == 0 ? "" : WeaponQuality == 3 ? "≤3★" : WeaponQuality + "★";
            public string QualityColor => WeaponQuality switch
            {
                5 => "#FFDCA858", 4 => "#FFC3A3F1", _ => "#FF90BDEB"
            };
            public Visibility MarkVisibility => VisibleIf(Page is PageAchievement && owner.category == nameof(PageAchievement));
            public bool Marked
            {
                get => owner.markedAchievements.Contains(this);
                set => owner.MarkAchievement(this, value);
            }
            public void MarkChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Marked)));
            private readonly int separator;
            public string LineTitle => separator < 0 ? Name : Name.Substring(0, separator);
            public string LineDetail => separator < 0 ? Detail : Name.Substring(separator + 3);
            public bool Narrative => Page is PageQuest or PageAchievement;
            public string Objective => separator < 0 ? "" : LineDetail;
            public string Primary => Page is PageQuest && Objective.Length > 0 ? Objective : LineTitle;
            public string Secondary => Page is PageQuest && Objective.Length > 0 ? LineTitle :
                separator >= 0 ? LineDetail : owner.category != null && Group != null ? Group : Detail;
            public string Hint => this is Feature ? Name : Name + "\n" + Detail + "  ·  " + Id;
            public string Detail => this is Feature ? FeatureLabel : Group == null ? Category : Category + "  ·  " + Group;
            public string Initial => this is Feature feature ? feature.Glyph : Page is PageQuest ? "◇" : Page is PageAchievement ? "✦" :
                Name.Length == 0 ? "✦" : Kind == "Dungeon" ? DomainMarker() : StringInfo.GetNextTextElement(Name);

            // The first character is often the same throughout a domain.
            // Use only a difficulty actually printed in the localized title.
            private string DomainMarker()
            {
                int space = Name.LastIndexOf(' ');
                if (space > 0 && space >= Name.Length - 5)
                {
                    var suffix = Name.Substring(space + 1);
                    if (suffix is "I" or "II" or "III" or "IV" or "V" or "VI" or "VII" or "VIII" or "IX" or "X")
                        return suffix;
                }
                return StringInfo.GetNextTextElement(Name);
            }

            public string Tint => Page switch
            {
                PageAvatar => "#3A9D87DF", PageGiveWeapon => "#46EDB859", PageScene => "#3971AEF0",
                PageQuest => "#45CF8390", PageAchievement => "#44DBAC66", _ => "#3F55BBAD"
            };

            public Entry(Workbench owner, BasePage page, string folder, string name, string id, string group)
            {
                this.owner = owner;
                Page = page;
                Document = new CatalogDocument(folder, name, id, group);
                if (page is PageGiveWeapon && int.TryParse(id, out var weaponId))
                    WeaponQuality = Game.GameData.WeaponColors[weaponId] switch
                    {
                        "yellow" => 5, "purple" => 4, "blue" => 3, _ => 0
                    };
                separator = page is PageQuest or PageAchievement ? name.IndexOf(" - ", StringComparison.Ordinal) : -1;
                if (separator == 0 || separator + 3 == name.Length) separator = -1;
            }

            public bool IsSelected
            {
                get => selected;
                set
                {
                    selected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                }
            }

            public Visibility Pin => VisibleIf(owner.catalogPrefs.Pinned.Contains(Key));

            public void PinChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Pin)));
            public event PropertyChangedEventHandler PropertyChanged;
        }

        // Grid items are lightweight rows. Cells are enumerated only for realized rows.
        private sealed class CatalogRow
        {
            private readonly List<Entry> entries;
            private readonly int first;
            public int Columns { get; }
            public CatalogRow(List<Entry> entries, int first, int columns)
            {
                this.entries = entries;
                this.first = first;
                Columns = columns;
            }
            public IEnumerable<Entry> Cells
            {
                get
                {
                    for (int i = first; i < first + Columns && i < entries.Count; i++)
                        yield return entries[i];
                }
            }
        }
    }
}
