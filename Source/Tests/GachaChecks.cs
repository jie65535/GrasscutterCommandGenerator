// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GrasscutterTools.Utils;
using Newtonsoft.Json.Linq;
using Ellipse = System.Windows.Shapes.Ellipse;
using Settings = GrasscutterTools.Properties.Settings;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunGachaChecks()
        {
            var previous = Settings.Default.BannersJsonPath;
            var file = Common.GetAppDataFile($"banners-{Guid.NewGuid():N}.json");
            var copy = Path.ChangeExtension(file, ".copy.json");
            using var studio = new GachaStudio();
            var window = new Window
            {
                Content = studio, Width = 1080, Height = 725, Opacity = 0,
                WindowStartupLocation = WindowStartupLocation.Manual, Top = -24000, Left = -24000,
                ShowInTaskbar = false, ShowActivated = false
            };
            try
            {
                File.WriteAllText(file, @"[
                    {""scheduleId"":10,""gachaType"":301,""comment"":""First"",""removeC6FromPool"":false,
                     ""costItemAmount"":1,""costItemAmount10"":8,
                     ""rateUpItems5"":[],""fallbackItems5Pool1"":[998877,""0777777"",1003],""extra"":""keep""},
                    {""scheduleId"":20,""gachaType"":302,""comment"":""Second"",""rateUpItems5"":[883311],
                     ""coseItemAmount"":100,""coseItemAmount10"":1,
                     ""fallbackItems3"":[],""weights4"":[[1,600],[10,12600]],""weights5"":[[1,100],[80,10000]]}]");
                Settings.Default.BannersJsonPath = file;
                window.Resources.MergedDictionaries.Add(Resources);
                window.Show();
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                studio.CheckBannerEdits(file, copy);
                window.Close();
                using var classic = new Forms.FormGachaBannersEditor3();
                classic.CheckBannerPrices(file);
            }
            finally
            {
                // Detach the close prompt even when a check failed with pending changes.
                studio.Dispose();
                if (window.IsVisible) window.Close();
                window.Resources.MergedDictionaries.Remove(Resources);
                Settings.Default.BannersJsonPath = previous;
                File.Delete(file);
                File.Delete(copy);
            }
        }
    }

    internal partial class GachaStudio
    {
        internal void CheckBannerEdits(string file, string copy)
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Gacha studio · " + detail);
            }
            static TextBox InputField(Panel panel, string key) => panel.Children.OfType<UniformGrid>()
                .SelectMany(row => row.Children.OfType<StackPanel>()).SelectMany(cell => cell.Children.OfType<TextBox>())
                .Single(box => Equals(box.Tag, key));
            static void ClearSearch(TextBox input)
            {
                input.UpdateLayout();
                var clear = TextField.Of(input)?.ClearButton;
                Check(clear?.IsVisible == true && !clear.Focusable && !string.IsNullOrEmpty(TextField.GetHint(input)),
                    input.Name + " inline clear");
                clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(input.Text.Length == 0 && clear.Visibility == Visibility.Collapsed, input.Name + " cleared");
            }
            static void TogglePrize(ListBox list)
            {
                list.SelectedIndex = 0;
                list.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), 0, Key.Enter)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            }

            Check(current.Title == "First" && !dirty, "initial document");
            Check(InputField(Fields, "costItemAmount10").Text == "8", "discounted ten wishes");
            FindBanner.Text = "#998877";
            Check(Banners.Items.Count == 1 && current.Hint.Contains("#998877"), "search a base pool ID across banners");
            ClearSearch(FindBanner);
            Check(Banners.Items.Count == 2 && !dirty, "clearing the search keeps both banners");
            Switch(2);
            FindItem.Text = "998877";
            Check(Chosen.Items.Count == 1 && ((Prize)Chosen.Items[0]).IsUnlisted && SelectedCount.Text.Contains(Unlisted)
                && PoolHint.Visibility == Visibility.Collapsed && !dirty, "review IDs without changing an omitted pool");
            ClearSearch(FindItem);
            Check(Available.Items.Count > 0 && !dirty, "clearing the search keeps the prize pool");
            Quality.SelectedIndex = 5;
            TogglePrize(Available);
            Switch(0);
            var option = Fields.Children.OfType<UniformGrid>().SelectMany(row => row.Children.OfType<CheckBox>()).First();
            option.IsChecked = true;
            option.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Switch(1);
            Check(PoolHint.Text.Contains("5★") && PoolHint.Text.Contains("4★"), "both featured groups empty");
            Quality.SelectedIndex = 1;
            int id = ((Prize)Available.Items[0]).Id;
            TogglePrize(Available);
            Check(!PoolHint.Text.Contains("5★") && PoolHint.Text.Contains("4★"), "only one group empty");
            Banners.SelectedIndex = 1;
            Check(((Prize)Chosen.Items[0]).Id == 883311 && SelectedCount.Text.Contains(Unlisted), "unlisted featured ID");
            Switch(2);
            Check(PoolHint.Text == EmptyThree && SaveFile.IsEnabled, "empty 3-star pool is advisory");
            Switch(3);
            UpdateLayout();
            var hints = Plot.Children.OfType<Ellipse>().Select(dot => (string)dot.ToolTip).ToArray();
            Check(hints.Any(t => t.Contains("4★") && t.Contains("12600")) && !hints.Any(t => t.Contains("%")) &&
                Plot.Children.OfType<TextBlock>().Any(label => label.Text == "12600"), "weights can exceed the 10000-unit budget");
            string title = WeightTitle.Text;
            Switch(0);
            InputField(Fields, "comment").Text = "Edited";
            Check(InputField(Fields, "costItemAmount").Text == "100" &&
                InputField(Fields, "costItemAmount10").Text == "1", "read legacy costs");
            InputField(Fields, "costItemAmount").Text = "0";
            InputField(Fields, "costItemAmount10").Text = "31";
            Banners.SelectedIndex = 0;
            Switch(1);
            Check(Chosen.Items.Cast<Prize>().Any(p => p.Id == id) && dirty, "selection after switching banners");
            SaveFile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var saved = JArray.Parse(File.ReadAllText(file));
            Check((int)saved[0]["costItemAmount10"] == 8 && (int)saved[1]["costItemAmount"] == 0 &&
                (int)saved[1]["costItemAmount10"] == 31 && saved[1]["coseItemAmount"] == null &&
                saved[1]["coseItemAmount10"] == null, "write only server price keys");
            Check(!dirty && saved[0]["rateUpItems5"].Values<int>().Contains(id) && (bool)saved[0]["removeC6FromPool"] &&
                (string)saved[0]["extra"] == "keep" && (string)saved[1]["comment"] == "Edited", "save all banners");
            var pool = saved[0]["fallbackItems5Pool1"];
            Check(pool.Count() == 4 && (int)pool[0] == 998877 && (string)pool[1] == "0777777" && (int)pool[2] == 1003 &&
                saved[0]["fallbackItems3"] == null && saved[1]["fallbackItems3"] is JArray { Count: 0 } &&
                (int)saved[1]["rateUpItems5"][0] == 883311, "preserve unlisted entries, order and explicit empty pools");

            TogglePrize(Chosen);
            FilePath.Text = copy;
            Check(!FinishEditing(MessageBoxResult.Cancel) && dirty, "cancel closing");
            Check(FinishEditing(MessageBoxResult.Yes) && !dirty && !File.Exists(copy) &&
                !JArray.Parse(File.ReadAllText(file))[0]["rateUpItems5"].Any(), "save the document being left");
            var original = File.ReadAllText(file);
            Switch(3);
            Check(WeightTitle.Text != title && !dirty, "identify the local weight preview");
            var weights = InputField(Weights, "weights5");
            weights.Text = "?";
            Switch(1);
            Check(!Save(file) && weights.IsVisible && !SaveFile.IsEnabled && File.ReadAllText(file) == original,
                "return to the invalid field without writing");
            weights.Text = "[[1,75],[90,10000]]";
            FilePath.Text = copy;
            SaveFile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!dirty && originalFile == copy && Settings.Default.BannersJsonPath == copy &&
                File.ReadAllText(file) == original && (int)JArray.Parse(File.ReadAllText(copy))[0]["weights5"][1][0] == 90,
                "save to an explicit destination");

            const string conflict = @"[{""gachaType"":301,""scheduleId"":47,""coseItemAmount"":9,""costItemAmount"":7,
                ""costItemAmount10"":36,""coseItemAmount10"":48,""extra"":{""x"":true}}]";
            var previous = current;
            int prompts = 0;
            Check(!LoadDocument(conflict, file, _ => ++prompts == 1 ? true : null) && prompts == 2 &&
                current == previous && originalFile == copy && File.ReadAllText(file) == original,
                "cancel second price conflict without changing active document");
            File.WriteAllText(copy, conflict);
            prompts = 0;
            Check(LoadDocument(conflict, copy, question =>
            {
                Check(question.Contains("47"), "identify the conflicting schedule");
                return ++prompts == 1;
            }) && prompts == 2 && dirty && Save(copy), "resolve each conflict independently");
            Check(Read(copy) && InputField(Fields, "costItemAmount").Text == "7" &&
                InputField(Fields, "costItemAmount10").Text == "48" && (bool)current.Json["extra"]["x"],
                "reopen resolved single and ten prices");
            Check(!File.ReadAllText(copy).Contains("coseItemAmount"), "remove conflicting aliases");
            CheckWishHistory(copy);
            Console.WriteLine("Gacha studio price checks passed");
        }

        private void CheckWishHistory(string file)
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Wish history · " + detail);
            }
            static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var before = File.ReadAllText(file);
            var expected = (JObject)current.Json.DeepClone();
            Press(BrowseWishes);
            Check(wishes.Length == 135 && wishes.GroupBy(w => w.Phase).All(g =>
                g.Select(w => w.Type).OrderBy(t => t).SequenceEqual(new[] { 301, 302, 400 })) &&
                wishes.All(w => w.Items.All(p => !p.IsUnlisted)), "complete phases, local names");
            WishSearch.Text = "7.3 #4149";
            Check(WishList.Items.Count == 1 && UseWish.IsEnabled, "phase and ID");
            WishSearch.Text = "no-such-banner";
            Check(!NewWish.IsEnabled && !UseWish.IsEnabled && WishList.Items.Count == 0, "empty selection");
            Press(ResetWishes);
            Press(CloseWishes);
            Check(!dirty && JToken.DeepEquals(expected, current.Json), "cancel without changes");
            Press(BrowseWishes);
            Press(UseWish);
            expected["rateUpItems5"] = new JArray(4149);
            expected["rateUpItems4"] = new JArray(4148, 1074, 1043);
            Check(dirty && JToken.DeepEquals(expected, current.Json) && File.ReadAllText(file) == before,
                "only rate-ups changed, disk intact");
            Press(BrowseWishes);
            WishKind.SelectedIndex = 2;
            Check(WishList.Items.Count == 45 && UseWish.Visibility == Visibility.Collapsed, "no weapon overwrite");
            WishSearch.Text = "4.7.1";
            var first = current;
            Press(NewWish);
            Check(banners.Count == 2 && current != first && first.Schedule != current.Schedule &&
                (int)current["gachaType"] == 302 && (string)current["prefabPath"] == "GachaShowPanel_A189" &&
                !current.Json.ContainsKey("phase") && JToken.DeepEquals(expected, first.Json), "new weapon banner");
            Check(Save(file) && Read(file) && banners.Count == 2 && JToken.DeepEquals(banners[1].Json, expected),
                "server file round trip");
        }
    }
}

namespace GrasscutterTools.Forms
{
    public partial class FormGachaBannersEditor3
    {
        internal void CheckBannerPrices(string file)
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Classic gacha · " + name);
            }
            const string sample = @"[{""gachaType"":301,""scheduleId"":25,""coseItemAmount"":5,""costItemAmount"":5,
                ""coseItemAmount10"":12,""costItemId"":224,""costItemId10"":223,""gachaTimesLimit"":41,
                ""rateUpItems5"":[998877],""previewPrefabPath"":""keep"",""comment"":""original"",
                ""extra"":{""date"":""2022-01-01T08:00:00Z""}}]";
            bool? Unexpected(string question) => throw new InvalidOperationException(question);
            Check(LoadBanners(sample, Unexpected), "equal values and legacy ten-wish cost");
            Check(ListBanners.SelectedIndex == 0 && NUDCostItemAmount1.Value == 5 && NUDCostItemAmount10.Value == 12 &&
                displayedFields != null, "load both controls");
            NUDCostItemAmount1.Value = 1;
            NUDCostItemAmount10.Value = 8;
            BtnAddOrUpdate_Click(this, EventArgs.Empty);
            File.WriteAllText(file, Banners.ToString(Newtonsoft.Json.Formatting.Indented));
            Check(LoadBanners(File.ReadAllText(file), Unexpected), "reload edited prices");
            var row = Banners[0];
            Check((int)row["costItemAmount"] == 1 && (int)row["costItemAmount10"] == 8 &&
                row["coseItemAmount"] == null && row["coseItemAmount10"] == null, "standard prices only");
            Check((int)row["costItemId10"] == 223 && (int)row["rateUpItems5"][0] == 998877 &&
                (int)row["gachaTimesLimit"] == 41 && (string)row["comment"] == "original" &&
                (string)row["previewPrefabPath"] == "keep" && (string)row["extra"]["date"] == "2022-01-01T08:00:00Z",
                "preserve unrelated data when changing costs");
            string conflict = sample.Replace(@"""coseItemAmount"":5", @"""coseItemAmount"":13");
            Check(!LoadBanners(conflict, _ => null) && Banners[0] == row, "cancel keeps the old banner");
            Check(LoadBanners(conflict, _ => false) && (int)Banners[0]["costItemAmount"] == 13, "keep legacy price");
            const string custom = @"[{""gachaType"":301,""scheduleId"":17,""costItemAmount10"":7},
                {""gachaType"":301,""scheduleId"":17,""costItemAmount10"":8,""costItemId"":202,
                 ""prefabPath"":""custom"",""titlePath"":""specific"",""rateUpItems5"":[998877]}]";
            Check(LoadBanners(custom, Unexpected) && NUDCostItemAmount10.Value == 7, "switch document");
            ListBanners.SelectedIndex = 1;
            var expected = Banners.DeepClone();
            NUDCostItemAmount10.Value = 19;
            BtnAddOrUpdate_Click(this, EventArgs.Empty);
            Check((int)Banners[0]["costItemAmount10"] == 7 && (int)Banners[1]["costItemAmount10"] == 19,
                "use the selected row for duplicate identifiers");
            NUDCostItemAmount10.Value = 8;
            BtnAddOrUpdate_Click(this, EventArgs.Empty);
            Check(JToken.DeepEquals(expected, Banners), "revert price without disturbing custom fields or unlisted IDs");
            Console.WriteLine("Classic gacha price checks passed");
        }
    }
}
