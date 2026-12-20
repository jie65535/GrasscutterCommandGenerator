// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Forms;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Gacha;
using GrasscutterTools.Utils;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Settings = GrasscutterTools.Properties.Settings;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class GachaStudio : UserControl, IDisposable
    {
        private readonly Core.Storage.ServerDirectory server = Core.Storage.ServerDirectory.Current;
        private readonly ComponentResourceManager labels = new(typeof(FormGachaBannersEditor3));
        private string Label(string name) => labels.GetString(name + ".Text")?.Trim();
        // Preserve unknown server fields and omitted defaults. Only edited keys are written back.
        private static readonly JObject Defaults = JObject.FromObject(new GachaBanner3());
        private sealed class Banner : INotifyPropertyChanged
        {
            public JObject Json { get; }
            public Banner(JObject json) => Json = json;
            public JToken this[string field] => Json[field] ?? Defaults[field];
            public int Schedule => (int)this["scheduleId"];
            public string Title => string.IsNullOrWhiteSpace((string)this["comment"])
                ? (string)this["prefabPath"] ?? Details : (string)this["comment"];
            public string Details => $"{this["gachaType"]}  ·  #{Schedule}   {this["bannerType"]}";
            public string Summary => "5★  " + Up(5) + "      4★  " + Up(4);
            public bool HasEmptyThree => Json["fallbackItems3"] is JArray { Count: 0 };
            public IEnumerable<int> PoolIds => PoolKeys.SelectMany(key => this[key].Values<int>());
            public string ListTitle => HasEmptyThree || PoolIds.Any(id => LocalName(id) == null) ? "⚠  " + Title : Title;
            public string Hint
            {
                get
                {
                    var missing = PoolIds.Where(id => LocalName(id) == null).Distinct().Select(id => "#" + id).ToArray();
                    var review = missing.Length == 0 ? "" : Unlisted + "  " + string.Join(", ", missing) + "\n" + CheckId + "\n";
                    return (HasEmptyThree ? EmptyThree + "\n" : "") + review + Summary;
                }
            }
            public string IconKey
            {
                get
                {
                    int first = this["rateUpItems5"].Values<int>().Concat(this["rateUpItems4"].Values<int>()).FirstOrDefault();
                    return first == 0 ? "Item/" + this["costItemId"] : PrizeKey(first);
                }
            }
            private string Up(int rank)
            {
                var items = (this["rateUpItems" + rank] as JArray)?.Values<int>().Select(id => LocalName(id) ?? "#" + id);
                return items?.Any() == true ? string.Join(", ", items) : "—";
            }

            public event PropertyChangedEventHandler PropertyChanged;
            public void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        }

        private Window owner;
        private List<Banner> banners;
        private Banner current;
        private int tab;
        private string originalFile, originalText;
        private bool dirty;
        private readonly Dictionary<TextBox, string> errors = new();

        public GachaStudio()
        {
            InitializeComponent();
            StudioIcon.Attach(this);
            SetupWishes();
            OpenFile.Content = UiText.Wishes.Open;
            SaveFile.Content = Label("BtnSave");
            SaveAs.Content = UiText.Wishes.SaveAs;
            Add.Content = Empty.Content = "＋ " + UiText.Common.New;
            Copy.Content = UiText.Wishes.Clone;
            Delete.Content = Label("BtnDelete");
            ClearAll.Content = Label("BtnClear");
            Old.Content = Label("LnkOpenOldEditor");
            var hint = Localization.LocalizationService.WorkbenchText("Filter");
            TextField.SetHint(FindBanner, hint);
            TextField.SetHint(FindItem, hint);
            NoPrizesText.Text = UiText.Wishes.NoMatchingCandidates;
            ResetPrizes.Content = RestoreBanner.Content = UiText.Common.ClearFilters;
            RestoreBanner.Click += (_, _) => { FindBanner.Clear(); FindBanner.Focus(); };
            ResetPrizes.Click += (_, _) => { Quality.SelectedIndex = 0; FindItem.Clear(); FindItem.Focus(); };
            AutomationProperties.SetName(FindBanner, UiText.Wishes.SearchBanners);
            AutomationProperties.SetName(FindItem, UiText.Wishes.SearchCandidates);
            WeightAxis.Text = UiText.Wishes.TheXAxisCountsPullsSinceThe;
            Help.Content = Label("LnkWeightHelp") + " ↗";
            var captions = new[] { Label("GrpBannerValues"), Label("GrpUpPool"), Label("GrpFallbackPool"),
                UiText.Wishes.WeightsPity };
            foreach (var caption in captions)
            {
                int index = Tabs.Children.Count;
                var button = new Button { Content = caption, Padding = new Thickness(3, 7, 3, 7), FontSize = 14 };
                button.Click += (_, _) => Switch(index);
                Tabs.Children.Add(button);
            }

            Old.Click += (_, _) => { using var old = new FormGachaBannerEditor(); old.ShowDialog(); };
            Help.Click += (_, _) => UIUtil.OpenURL("https://github.com/Grasscutters/Grasscutter/pull/639");
            OpenFile.Click += (_, _) => Open();
            FilePath.TextChanged += (_, _) => FileHint.Visibility = FilePath.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            FilePath.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Open(FilePath.Text.Trim());
            };
            SaveFile.Click += (_, _) => Save(FilePath.Text.Trim());
            SaveAs.Click += (_, _) => Save(null);
            Add.Click += (_, _) => Create(false);
            Empty.Click += (_, _) => Create(false);
            Copy.Click += (_, _) => Create(true);
            Delete.Click += (_, _) => Remove(false);
            ClearAll.Click += (_, _) => Remove(true);
            Banners.SelectionChanged += (_, _) =>
            {
                if (Banners.SelectedItem is Banner entry && entry != current) SelectBanner(entry);
            };
            FindBanner.TextChanged += (_, _) => FilterBanners();
            FindItem.TextChanged += (_, _) => RefreshItems();
            Quality.SelectionChanged += (_, _) => RefreshItems();
            ConnectList(Available);
            ConnectList(Chosen);
            Plot.SizeChanged += (_, _) => DrawChart();
            PreviewKeyDown += (_, e) =>
            {
                if (WishView.Visibility == Visibility.Visible)
                {
                    if (e.Key == Key.Escape && !WishKind.IsDropDownOpen) { ShowWishes(false); e.Handled = true; }
                    if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                    { WishSearch.Focus(); WishSearch.SelectAll(); e.Handled = true; }
                    return;
                }
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    var search = PoolPage.IsKeyboardFocusWithin ? FindItem : FindBanner;
                    if (search.Focus()) { search.SelectAll(); e.Handled = true; }
                }
                else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    e.Handled = true;
                    Save(FilePath.Text.Trim());
                }
            };
            Loaded += Start;
        }

        private void Start(object sender, RoutedEventArgs args)
        {
            if (owner != null) return;
            owner = Window.GetWindow(this);
            if (owner != null) owner.Closing += Closing;
            BuildCatalog();
            var path = server.Banners;
            if (!File.Exists(path) || !Read(path))
            {
                LoadDocument(GameText.ReadDefaultBanners(), "");
                ShowWishes(true);
            }
        }

        private void Closing(object sender, CancelEventArgs e)
        {
            if (!e.Cancel) e.Cancel = !CanLeave();
        }

        public void Dispose()
        {
            StudioIcon.Detach(this);
            Loaded -= Start;
            if (owner != null) owner.Closing -= Closing;
        }

        private bool CanLeave()
        {
            if (!dirty) return true;
            var target = string.IsNullOrEmpty(originalFile) ? SaveAs.Content : originalFile;
            var answer = WorkbenchDialog.Ask(owner, UiText.Wishes.SaveChangesToTheBanners + "\n" + target, Strings.Tips,
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            return FinishEditing(answer);
        }

        // The path box may already name the next document the user wants to open.
        private bool FinishEditing(MessageBoxResult answer) =>
            answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && Save(originalFile);

        private const string JsonFilter = "Banners.json (*.json)|*.json|*.*|*.*";

        private void Open(string path = null)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                var dialog = new OpenFileDialog { InitialDirectory = server.DataFolder, FileName = "Banners.json", Filter = JsonFilter };
                if (dialog.ShowDialog(owner) != true) return;
                path = dialog.FileName;
            }
            if (!CanLeave() || !Read(path)) FilePath.Text = originalFile;
        }

        private bool Read(string path)
        {
            try
            {
                var full = Path.GetFullPath(path);
                if (!LoadDocument(File.ReadAllText(full), full)) return false;
                if (!server.Bound) Settings.Default.BannersJsonPath = full;
                return true;
            }
            catch (Exception ex)
            {
                WorkbenchDialog.Ask(owner, ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private bool? ConfirmPrice(string question) => WorkbenchDialog.Ask(owner, question, Strings.Tips,
            MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) switch
        {
            MessageBoxResult.Yes => true,
            MessageBoxResult.No => false,
            _ => null
        };

        private List<Banner> ParseRows(JArray data)
        {
            var loaded = new List<Banner>();
            foreach (var row in data)
            {
                if (row is not JObject json || json["scheduleId"] == null || json["gachaType"] == null)
                    throw new InvalidDataException($"Banners.json [{loaded.Count}] · gachaType / scheduleId");
                var entry = new Banner(json);
                // Validate field shapes before switching away from the active document.
                json.ToObject<GachaBanner3>();
                foreach (var key in PoolKeys)
                    if (entry[key] is not JArray) throw new InvalidDataException($"{key} [{loaded.Count}]");
                foreach (var key in WeightKeys)
                    if (!ValidWeights(entry[key] as JArray)) throw new InvalidDataException($"{key} [{loaded.Count}]");
                loaded.Add(entry);
            }
            return loaded;
        }

        private void TrackFile(bool saved = false) =>
            (owner as StudioWindow)?.Document(originalFile, () => dirty, () => File.ReadAllText(originalFile) == originalText,
                p => ParseRows(GachaDocument.Read(File.ReadAllText(p), _ => true)), p => Read(p), saved);

        private bool LoadDocument(string text, string path, Func<string, bool?> useServerPrice = null)
        {
            bool resolvedPrice = false;
            var data = GachaDocument.Read(text, question =>
            {
                resolvedPrice = true;
                return (useServerPrice ?? ConfirmPrice)(question);
            });
            if (data == null) return false;
            var loaded = ParseRows(data);
            banners = loaded;
            originalText = text;
            FilePath.Text = originalFile = path;
            errors.Clear();
            Mark(resolvedPrice);
            TrackFile();
            SelectBanner(banners.FirstOrDefault());
            FindBanner.Clear();
            FilterBanners();
            return true;
        }

        private bool Save(string path)
        {
            if (errors.Count != 0)
            {
                var field = errors.Keys.First();
                Switch(field.IsDescendantOf(Weights) ? 3 : 0);
                UpdateLayout();
                field.Focus();
                field.BringIntoView();
                return false;
            }
            try
            {
                var dialogUsed = string.IsNullOrEmpty(path);
                if (dialogUsed)
                {
                    var dialog = new SaveFileDialog { InitialDirectory = server.DataFolder, FileName = "Banners.json", Filter = JsonFilter, DefaultExt = ".json" };
                    if (dialog.ShowDialog(owner) != true) return false;
                    path = dialog.FileName;
                }
                path = Path.GetFullPath(path);
                bool sameFile = path.Equals(originalFile, StringComparison.OrdinalIgnoreCase);
                bool exists = File.Exists(path);
                if (sameFile && (!dirty || !exists && !dialogUsed))
                {
                    bool unchanged = exists && File.ReadAllText(path) == originalText;
                    Status.Text = unchanged ? UiText.Editors.FileUnchanged : UiText.Editors.FileChangedOnDiskSaveAsA;
                    Status.ToolTip = Status.Text;
                    return unchanged;
                }
                if (!dialogUsed && exists && (!sameFile || File.ReadAllText(path) != originalText) &&
                    WorkbenchDialog.Ask(owner, UiText.Wishes.OverwriteDifferentContentOnDisk + "\n" + path,
                        Strings.Tips, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return false;

                var json = new JArray(banners.Select(b => b.Json)).ToString(Formatting.Indented);
                Core.Storage.ServerFileHistory.Save(path, json);
                FilePath.Text = originalFile = path;
                if (!server.Bound) Settings.Default.BannersJsonPath = path;
                originalText = json;
                Mark(false);
                TrackFile(true);
                Status.Text = UiText.Settings.SavedCheck;
                Status.ToolTip = UiText.Wishes.BannersSaved(banners.Count) + Environment.NewLine + path;
                return true;
            }
            catch (Exception ex)
            {
                WorkbenchDialog.Ask(owner, ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private void Mark(bool changed = true)
        {
            dirty = changed;
            Status.Text = errors.Count != 0 ? "⚠  " + errors.Values.First() :
                dirty ? "●  " + UiText.Wishes.UnsavedChanges + "   Ctrl+S" :
                string.IsNullOrEmpty(originalFile) ? UiText.Wishes.BuiltInSample + "  ·  Banners.json" :
                UiText.Editors.FileLoaded + "  ·  " + Path.GetFileName(originalFile);
            Status.ToolTip = Status.Text;
            SaveFile.IsEnabled = SaveAs.IsEnabled = Add.IsEnabled = BrowseWishes.IsEnabled =
                Banners.IsEnabled = FindBanner.IsEnabled = errors.Count == 0;
            UpdateSelection();
        }

        private void Create(bool copy)
        {
            if (!(copy ? Copy : Add).IsEnabled) return;
            var json = copy ? (JObject)current.Json.DeepClone() : JObject.FromObject(new GachaBanner3 { CostItemId10 = 224 });
            InsertBanner(json);
        }

        private void InsertBanner(JObject json)
        {
            int schedule = 1;
            var taken = new HashSet<int>(banners.Select(b => b.Schedule));
            while (taken.Contains(schedule)) schedule++;
            json["scheduleId"] = schedule;
            var entry = new Banner(json);
            banners.Insert(0, entry);
            FindBanner.Clear();
            SelectBanner(entry);
            FilterBanners();
            Switch(0);
            Mark();
        }

        private void Remove(bool all)
        {
            if (!(all ? ClearAll : Delete).IsEnabled) return;
            if (WorkbenchDialog.Ask(owner, (all ? ClearAll.Content + " · " + banners.Count : current.Title) +
                "\n" + Strings.AskConfirmDeletion, Strings.Tips, MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var index = banners.IndexOf(current);
            if (all) banners.Clear(); else banners.Remove(current);
            errors.Clear();
            SelectBanner(banners.Count == 0 ? null : banners[Math.Min(index, banners.Count - 1)]);
            FindBanner.Clear();
            FilterBanners();
            Mark();
        }

        private void FilterBanners()
        {
            var filter = FindBanner.Text.Trim().ToLower();
            bool byId = int.TryParse(filter.TrimStart('#'), out int id);
            var rows = banners.Where(b => filter.Length == 0 || (byId && b.PoolIds.Contains(id)) ||
                UIUtil.Contains(b.Title + " " + b.Details + " " + b.Summary, filter, Encoding.Default.CodePage == 936)).ToList();
            BannerCount.Text = Label("GrpBanners") + "  " + rows.Count;
            Banners.ItemsSource = rows;
            if (current != null && rows.Contains(current))
            {
                Banners.SelectedItem = current;
                Banners.ScrollIntoView(current);
            }
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            bool selected = current != null && Banners.SelectedItem == current;
            bool filtered = !string.IsNullOrWhiteSpace(FindBanner.Text);
            Delete.IsEnabled = selected;
            Copy.IsEnabled = selected && errors.Count == 0;
            ClearAll.IsEnabled = selected && !filtered;
            Editor.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            Empty.Visibility = current == null && !filtered ? Visibility.Visible : Visibility.Collapsed;
            FilteredBanner.Visibility = filtered && !selected ? Visibility.Visible : Visibility.Collapsed;
            if (filtered && !selected)
                FilteredText.Text = Banners.Items.Count == 0
                    ? UiText.Wishes.NoMatchingBanners
                    : UiText.Wishes.SelectABanner;
        }

        private void SelectBanner(Banner banner)
        {
            current = banner;
            UpdateSelection();
            if (current == null) return;
            UpdateHeading(true);
            BuildFields();
            Switch(tab);
        }

        private void UpdateHeading(bool refreshIcons)
        {
            Title.Text = current.Title;
            Summary.Text = current.Summary;
            Summary.ToolTip = current.Hint;
            Badge.Text = current.Details;
            if (refreshIcons)
                Featured.ItemsSource = current["rateUpItems5"].Values<int>().Select(id => new Prize(id, 5, 0))
                    .Concat(current["rateUpItems4"].Values<int>().Select(id => new Prize(id, 4, 1))).Take(5).ToList();
        }

        private void Set(string key, JToken value)
        {
            current.Json[key] = value;
            current.Notify();
            UpdateHeading(key is "rateUpItems4" or "rateUpItems5");
            Mark();
        }

        private void Switch(int index)
        {
            tab = index;
            for (int i = 0; i < Tabs.Children.Count; i++)
                ((Button)Tabs.Children[i]).SetResourceReference(BackgroundProperty, i == index ? "Selection" : "Paper");
            GeneralPage.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
            WeightsPage.Visibility = tab == 3 ? Visibility.Visible : Visibility.Collapsed;
            PoolPage.Visibility = tab is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
            if (tab is 1 or 2)
            {
                var avatars = UiText.Wishes.Heroes;
                var weapons = UiText.Wishes.Weapons;
                var filters = new List<string> { Strings.All, "5★", "4★", avatars, weapons, "5★ " + avatars, "5★ " + weapons,
                    "4★ " + avatars, "4★ " + weapons };
                if (tab == 2) filters.Add("3★ " + weapons);
                Quality.ItemsSource = filters;
                Quality.SelectedIndex = 0;
                RefreshItems();
            }
            else if (tab == 3) DrawChart();
        }
    }
}
