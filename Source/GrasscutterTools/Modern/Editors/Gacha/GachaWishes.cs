// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class GachaStudio
    {
        private sealed class Wish
        {
            public string Phase { get; }
            public int Type { get; }
            public Prize[] Items { get; }
            public string Caption { get; }
            public string Summary { get; }
            public string Stars { get; }
            public string Panel { get; }
            public string TitlePath { get; }
            public string IconKey => Items[0].IconKey;

            public Wish(JObject row)
            {
                Type = (int)row["gachaType"];
                Phase = (string)row["phase"];
                Panel = (string)row["prefabPath"];
                TitlePath = (string)row["titlePath"];
                Items = new[] { 5, 4 }.SelectMany(rank => row["rateUpItems" + rank].Values<int>()
                    .Select(id => new Prize(id, rank, 5 - rank))).ToArray();
                Stars = string.Join(" · ", Items.Where(p => p.Stars == 5).Select(p => p.Name));
                string group = Type == 302 ? UiText.Wishes.Weapons
                    : UiText.Wishes.Characters + (Type == 301 ? " Ⅰ" : " Ⅱ");
                string half = Phase.EndsWith(".1", StringComparison.Ordinal)
                    ? UiText.Wishes.Phase1 : UiText.Wishes.Phase2;
                Caption = Phase.Substring(0, Phase.LastIndexOf('.')) + " " + half + "   ·   " + group;
                Summary = Caption + "    " + string.Join("  ", Items.Select(p => p.Name));
            }

            public void Apply(JObject target)
            {
                foreach (int rank in new[] { 5, 4 })
                    target["rateUpItems" + rank] = new JArray(Items.Where(p => p.Stars == rank).Select(p => p.Id));
            }
        }

        private Wish[] wishes;
        private void SetupWishes()
        {
            BrowseWishes.Content = UiText.Wishes.WishHistory;
            CloseWishes.Content = UiText.Wishes.BackToEditor;
            TextField.SetHint(WishSearch, UiText.Wishes.VersionCharacterWeaponOrID);
            AutomationProperties.SetName(WishSearch, TextField.GetHint(WishSearch));
            WishKind.Items.Add(UiText.Wishes.AllBanners);
            WishKind.Items.Add(UiText.Wishes.CharacterEvent);
            WishKind.Items.Add(UiText.Wishes.WeaponEvent);
            WishKind.SelectedIndex = 0;
            WishKind.SelectionChanged += (_, _) => FilterWishes();
            WishSearch.TextChanged += (_, _) => FilterWishes();
            WishList.SelectionChanged += (_, _) => PreviewWish();
            BrowseWishes.Click += (_, _) => ShowWishes(true);
            CloseWishes.Click += (_, _) => ShowWishes(false);
            NoWishLabel.Text = UiText.Wishes.NoMatchingWishes;
            ResetWishes.Content = UiText.Common.ClearFilters;
            ResetWishes.Click += (_, _) => { WishSearch.Clear(); WishKind.SelectedIndex = 0; WishSearch.Focus(); };
            NewWish.Content = UiText.Wishes.CreateBanner;
            NewWish.Click += (_, _) => ApplyWish(true);
            UseWish.Content = UiText.Wishes.ReplaceFeaturedItemsOnly;
            UseWish.Click += (_, _) => ApplyWish(false);
        }

        private void ShowWishes(bool visible)
        {
            if (visible && errors.Count != 0) return;
            DocumentView.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            WishView.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible) { BrowseWishes.Focus(); return; }
            if (wishes == null)
            {
                using var data = typeof(GachaStudio).Assembly.GetManifestResourceStream("GrasscutterTools.WishHistory");
                using var reader = new StreamReader(data);
                wishes = JArray.Parse(reader.ReadToEnd()).Cast<JObject>().Select(x => new Wish(x)).ToArray();
                FilterWishes();
            }
            PreviewWish();
            WishSearch.Focus();
            WishSearch.SelectAll();
        }

        private void FilterWishes()
        {
            if (wishes == null) return;
            var terms = WishSearch.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var matches = wishes.Where(x => (WishKind.SelectedIndex == 0 || (WishKind.SelectedIndex == 2) == (x.Type == 302))
                && terms.All(term => x.Phase == term || x.Summary.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    x.Items.Any(p => p.Id.ToString() == term.TrimStart('#')))).ToArray();
            WishCount.Text = BrowseWishes.Content + $"   {matches.Length} / {wishes.Length}";
            WishList.ItemsSource = matches;
            WishList.SelectedIndex = matches.Length == 0 ? -1 : 0;
            if (matches.Length != 0) WishList.ScrollIntoView(matches[0]);
            PreviewWish();
        }

        private bool CanReplace(Wish wish) => current != null && Banners.SelectedItem == current &&
            (wish.Type == 302 ? (int)current["gachaType"] == 302 : (int)current["gachaType"] is 301 or 400);

        private void PreviewWish()
        {
            var wish = WishList.SelectedItem as Wish;
            NoWish.Visibility = wish == null ? Visibility.Visible : Visibility.Collapsed;
            WishDetails.Visibility = wish != null ? Visibility.Visible : Visibility.Collapsed;
            UseWish.IsEnabled = NewWish.IsEnabled = wish != null && !wish.Items.Any(p => p.IsUnlisted);
            if (wish == null) return;
            WishTitle.Text = wish.Caption;
            WishPrizes.ItemsSource = wish.Items;
            bool replace = CanReplace(wish);
            UseWish.Visibility = replace ? Visibility.Visible : Visibility.Collapsed;
            WishTarget.Text = replace ? UiText.Wishes.CurrentBanner + "  ·  " + current.Title
                : UiText.Wishes.NewEventBanner;
            string keep = replace ? UiText.Wishes.OnlyThe5And4FeaturedItems + "\n" : "";
            string art = wish.Panel == null
                ? UiText.Wishes.TheArtworkIsUnverifiedNewBannersUse
                : UiText.Wishes.NewBannerArtwork + "  ·  " + wish.Panel;
            WishNote.Text = !NewWish.IsEnabled ? CheckId : keep + art + "\n" +
                UiText.Wishes.NewBannersUseSampleRulesCheckDates;
            WishScroll.ScrollToTop();
        }

        private void ApplyWish(bool create)
        {
            if (WishView.Visibility != Visibility.Visible || errors.Count != 0 ||
                WishList.SelectedItem is not Wish wish || wish.Items.Any(p => p.IsUnlisted)) return;
            if (create)
            {
                // The public data is a roster, not a server configuration. Use our own rules and schedule ID.
                var sample = GachaDocument.Read(Encoding.UTF8.GetString(Strings.Banners), _ => true)
                    .OfType<JObject>().First(x => (int)x["gachaType"] == wish.Type);
                sample["comment"] = wish.Phase + " " + wish.Stars;
                if (wish.Panel != null) sample["prefabPath"] = wish.Panel;
                if (wish.TitlePath != null) sample["titlePath"] = wish.TitlePath;
                wish.Apply(sample);
                InsertBanner(sample);
            }
            else
            {
                if (!CanReplace(wish)) return;
                wish.Apply(current.Json);
                current.Notify();
                FindBanner.Clear();
                SelectBanner(current);
                Mark();
            }
            Switch(1);
            ShowWishes(false);
        }
    }
}
