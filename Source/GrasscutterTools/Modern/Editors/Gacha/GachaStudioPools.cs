// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class GachaStudio
    {
        private static readonly string[] PoolKeys =
        {
            "rateUpItems5", "rateUpItems4", "fallbackItems5Pool1", "fallbackItems5Pool2",
            "fallbackItems4Pool1", "fallbackItems4Pool2", "fallbackItems3"
        };

        private static string LocalName(int id)
        {
            string name = GameData.Avatars[id];
            if (name == ItemMap.EmptyName) name = GameData.Weapons[id];
            return name == ItemMap.EmptyName ? null : name;
        }

        private static string Unlisted => UiText.Wishes.UnlistedLocally;
        private static string CheckId => UiText.Wishes.CheckTheseIDsAgainstTheServerData;
        private static string EmptyThree => UiText.Wishes.The3PoolIsEmptyA3;

        private string FeaturedHint()
        {
            var stars = string.Join(" / ", new[] { 5, 4 }.Where(rank => !current["rateUpItems" + rank].Any())
                .Select(rank => rank + "★"));
            if (stars.Length == 0) return "";
            return UiText.Wishes.NoFeaturedItemsGrasscutterNormallyDrawsFrom(stars);
        }

        private static string PrizeKey(int id)
        {
            if (GameData.Avatars[id] != ItemMap.EmptyName) return "Avatar/" + id;
            if (GameData.Weapons[id] != ItemMap.EmptyName) return "Weapon/" + id;
            return "Item/" + id;
        }

        internal sealed class Prize
        {
            public int Id { get; }
            public int Stars { get; }
            public int Pool { get; }
            public string Name { get; }
            public bool IsUnlisted { get; }
            public string Hint => IsUnlisted ? $"#{Id}  ·  {Name}\n{CheckId}" : Name;
            public string IconKey => PrizeKey(Id);
            public bool Chosen { get; }
            public string Action => Chosen ? "−" : "＋";
            public string Rank => Stars + "★";
            public Brush Color => Stars == 5 ? Brushes.DarkGoldenrod : Stars == 4 ? Brushes.MediumPurple : Brushes.SteelBlue;

            public Prize(int id, int stars, int pool, bool chosen = false)
            {
                Id = id;
                Stars = stars;
                Pool = pool;
                var name = LocalName(id);
                IsUnlisted = name == null;
                Name = name ?? Unlisted;
                Chosen = chosen;
            }
        }

        private readonly List<Prize> catalog = new();

        private void BuildCatalog()
        {
            void Register(ItemMap colors, string name, int rank, int pool)
            {
                for (int i = 0; i < colors.Count; i++)
                    if (colors.Names[i] == name)
                        catalog.Add(new Prize(colors.Ids[i], rank, pool));
            }
            Register(GameData.AvatarColors, "5", 5, 2);
            Register(GameData.WeaponColors, "yellow", 5, 3);
            Register(GameData.AvatarColors, "4", 4, 4);
            Register(GameData.WeaponColors, "purple", 4, 5);
            Register(GameData.WeaponColors, "blue", 3, 6);
        }

        private void RefreshItems()
        {
            if (current == null || tab is not (1 or 2)) return;
            var selected = new List<Prize>();
            for (int pool = tab == 1 ? 0 : 2; pool < (tab == 1 ? 2 : PoolKeys.Length); pool++)
            {
                var stars = pool switch { 0 or 2 or 3 => 5, 6 => 3, _ => 4 };
                foreach (int id in current[PoolKeys[pool]].Values<int>())
                    selected.Add(new Prize(id, stars, pool, true));
            }
            var selectedIds = new HashSet<int>(selected.Select(it => it.Id));
            string query = FindItem.Text.Trim().ToLower();
            bool Matches(Prize prize) => Quality.SelectedIndex switch
            {
                <= 0 => true,
                1 or 2 => prize.Stars == 6 - Quality.SelectedIndex,
                3 => prize.Pool is 2 or 4,
                4 => prize.Pool is 3 or 5 or 6,
                _ => prize.Pool == Quality.SelectedIndex - 3
            };
            bool Found(Prize it) => query.Length == 0 ||
                UIUtil.Contains("#" + it.Id + " " + it.Name, query, Encoding.Default.CodePage == 936);
            Available.ItemsSource = catalog.Where(it => (tab == 2 || it.Stars >= 4) &&
                Matches(it) && !selectedIds.Contains(it.Id) && Found(it)).ToList();
            NoPrizes.Visibility = Available.Items.Count == 0 && (query.Length != 0 || Quality.SelectedIndex > 0)
                ? Visibility.Visible : Visibility.Collapsed;
            var visible = selected.Where(Found).ToList();
            Chosen.ItemsSource = visible;
            var count = visible.Count == selected.Count ? selected.Count.ToString() : $"{visible.Count}/{selected.Count}";
            int unknown = selected.Count(p => p.IsUnlisted);
            SelectedCount.Text = UiText.Common.Selected + "  " + count +
                (unknown == 0 ? "" : $"   ·   {Unlisted} {unknown}");
            SelectedCount.ToolTip = unknown == 0 ? null : CheckId;
            PoolHint.Text = tab == 1 ? FeaturedHint() : current.HasEmptyThree ? EmptyThree : "";
            PoolHint.Visibility = PoolHint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ConnectList(ListBox list)
        {
            RowActivation.Bind(list, () =>
            {
                if (list.SelectedItem is Prize item) MovePrize(item);
            });
            list.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Space) || list.SelectedItem is not Prize item) return;
                e.Handled = true;
                if (e.IsRepeat) return;
                int index = list.SelectedIndex;
                MovePrize(item);
                list.SelectedIndex = System.Math.Min(index, list.Items.Count - 1);
                if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            };
        }

        private void MovePrize(Prize item)
        {
            if (current == null || Banners.SelectedItem != current) return;
            bool remove = item.Chosen;
            if (remove && item.IsUnlisted && WorkbenchDialog.Ask(owner,
                UiText.Wishes.RemoveYouCannotAddItBackFrom(item.Id),
                Unlisted, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            int pool = remove || tab == 2 ? item.Pool : 5 - item.Stars;
            var key = PoolKeys[pool];
            // Retain other entries exactly as supplied, including IDs absent from the local catalog.
            var ids = (JArray)current[key].DeepClone();
            if (remove) ids.First(id => (int)id == item.Id).Remove();
            else ids.Add(item.Id);
            Set(key, ids);
            RefreshItems();
        }
    }
}
