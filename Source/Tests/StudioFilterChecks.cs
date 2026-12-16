// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Controls;

using GrasscutterTools.Game.Shop;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void RunStudioFilterChecks()
        {
            // Detached editors use only the fixtures below, never the configured files.
            using var shop = new ShopStudio();
            shop.CheckFilteredShop();
            using var gacha = new GachaStudio();
            gacha.CheckFilteredBanner();
        }
    }

    internal partial class ShopStudio
    {
        internal void CheckFilteredShop()
        {
            static void Check(bool ok, string context)
            {
                if (!ok) throw new InvalidOperationException("Shop filter · " + context);
            }

            var fixture = new Document();
            var source = fixture.Get(87654321);
            var other = fixture.Get(98765432);
            var original = new Product(new ShopInfo { GoodsId = 455001, GoodsItem = new ItemParamData(201, 1) });
            source.Products.Add(original);
            source.Products.Add(new Product(new ShopInfo { GoodsId = 455002, GoodsItem = new ItemParamData(202, 1) }));
            SetDocument(fixture);
            SelectStore(source);
            count.Text = "37";
            StoreQuery.Text = "unmatched-shop-fixture";
            Check(Stores.Items.Count == 0 && FilteredSelection.Visibility == Visibility.Visible &&
                ProductPanel.Visibility == Visibility.Collapsed && !string.IsNullOrEmpty(FilteredText.Text) &&
                !AddProduct.IsEnabled && !DeleteProduct.IsEnabled && !ClearStore.IsEnabled &&
                !Apply.IsEnabled && !Duplicate.IsEnabled && !SaveFile.IsEnabled, "empty shop list");
            Check(!Commit() && !Save(false) && original.Data.GoodsItem.Count == 1, "hidden draft cannot be applied");
            StoreQuery.Text = other.Id.ToString();
            Check(Stores.Items.Count == 1 && Stores.SelectedItem == null && !ClearStore.IsEnabled, "only another shop matches");
            RestoreSelection.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Stores.SelectedItem == source && Products.SelectedItem == original && draft &&
                count.Text == "37" && ClearStore.IsEnabled && SaveFile.IsEnabled, "restore shop draft");
            ProductQuery.Text = "455002";
            Check(Products.Items.Count == 1 && Products.SelectedItem == null && !ClearStore.IsEnabled &&
                !DeleteProduct.IsEnabled && !Duplicate.IsEnabled && !Apply.IsEnabled && !Commit(), "hidden product");
            ProductQuery.Text = "unmatched-product-fixture";
            Check(Products.Items.Count == 0 && FilteredSelection.Visibility == Visibility.Visible, "empty product list");
            StoreQuery.Text = other.Id.ToString();
            RestoreSelection.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Stores.SelectedItem == source && Products.SelectedItem == original && Apply.IsEnabled &&
                DeleteProduct.IsEnabled && count.Text == "37" && draft && !dirty, "restore both filters");
            ItemQuery.Text = "unmatched-picker-fixture";
            Check(NoItems.Visibility == Visibility.Visible, "empty item picker");
            ResetItems.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(NoItems.Visibility == Visibility.Collapsed && Items.Items.Count > 0, "restore item picker");
        }
    }

    internal partial class GachaStudio
    {
        internal void CheckFilteredBanner()
        {
            static void Check(bool ok, string context)
            {
                if (!ok) throw new InvalidOperationException("Gacha filter · " + context);
            }

            BuildCatalog();
            LoadDocument(@"[{""scheduleId"":10,""gachaType"":301,""comment"":""First""},
                {""scheduleId"":20,""gachaType"":302,""comment"":""Second""}]", "");
            var original = current;
            Set("comment", "Fixture draft");
            Switch(1);
            Quality.SelectedIndex = 1;
            FindItem.Text = "unmatched-prize-fixture";
            Check(NoPrizes.Visibility == Visibility.Visible, "empty candidates");
            FindBanner.Text = "unmatched-banner-fixture";
            Check(Banners.Items.Count == 0 && FilteredBanner.Visibility == Visibility.Visible &&
                Editor.Visibility == Visibility.Collapsed && !Copy.IsEnabled && !Delete.IsEnabled &&
                !ClearAll.IsEnabled && !string.IsNullOrEmpty(FilteredText.Text), "empty banner list");
            Create(true);
            Check(banners.Count == 2 && current == original, "hidden banner cannot be cloned");
            FindBanner.Text = "Second";
            Check(Banners.Items.Count == 1 && Banners.SelectedItem == null && !Copy.IsEnabled &&
                !Delete.IsEnabled && !ClearAll.IsEnabled, "only another banner matches");
            RestoreBanner.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Banners.SelectedItem == original && current.Title == "Fixture draft" && dirty &&
                tab == 1 && Quality.SelectedIndex == 1 && FindItem.Text.Length > 0 &&
                Copy.IsEnabled && Delete.IsEnabled && ClearAll.IsEnabled, "restore banner and pool filters");
            ResetPrizes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(FindItem.Text == "" && Quality.SelectedIndex == 0 && Available.Items.Count > 0 &&
                NoPrizes.Visibility == Visibility.Collapsed, "restore candidates");
            FindBanner.Text = "Second";
            Banners.SelectedIndex = 0;
            Check(current == banners[1] && Editor.Visibility == Visibility.Visible && Copy.IsEnabled &&
                Delete.IsEnabled && !ClearAll.IsEnabled, "selected match only");
        }
    }
}
