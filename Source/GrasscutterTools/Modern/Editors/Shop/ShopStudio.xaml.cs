// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

using GrasscutterTools.Game;
using GrasscutterTools.Game.Shop;
using GrasscutterTools.Properties;

using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class ShopStudio : UserControl, IDisposable
    {
        private readonly Core.Storage.ServerDirectory server = Core.Storage.ServerDirectory.Current;
        private Window owner;
        private Document doc = new();
        private Store store;
        private Product product, template;
        private bool updating, draft, dirty, disposed;
        private TextBox target;
        private PickerItem[] choices;
        private readonly TextBox goods = new(), item = new(), count = new(), limit = new(), min = new(), max = new(),
            start = new(), end = new(), interval = new(), hcoin = new(), scoin = new(), mcoin = new();
        private readonly ComboBox refresh = new();
        private readonly TextBox[] cost = new TextBox[4], amount = new TextBox[4];
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";
        public ShopStudio()
        {
            InitializeComponent();
            StudioIcon.Attach(this);
            Browse.Content = UiText.Common.Open;
            SaveAs.Content = UiText.Common.SaveAs;
            SaveFile.Content = UiText.Editors.SaveFile;
            SaveFile.ToolTip = "Ctrl + S";
            StoreTitle.Text = UiText.Editors.Shops;
            ProductTitle.Text = UiText.Editors.Goods;
            PickerTitle.Text = UiText.Editors.ChooseAnItem;
            var hint = UiText.Editors.SearchByNameOrId;
            TextField.SetHint(StoreQuery, hint);
            TextField.SetHint(ProductQuery, hint);
            TextField.SetHint(ItemQuery, hint);
            NoItemsText.Text = Localization.LocalizationService.WorkbenchText("NoResults");
            RestoreSelection.Content = ResetItems.Content = UiText.Common.ClearFilters;
            RestoreSelection.Click += (_, _) => RevealSelection();
            ResetItems.Click += (_, _) => { ItemQuery.Clear(); ItemQuery.Focus(); };
            AddProduct.Content = UiText.Editors.New;
            DeleteProduct.Content = UiText.Common.Delete;
            ClearStore.Content = UiText.Editors.ClearShop;
            Duplicate.Content = UiText.Editors.Duplicate;
            Reset.Content = UiText.Editors.Reset;
            Apply.Content = UiText.Editors.ApplyProduct;
            BuildEditor();
            Loaded += OnLoaded;
            Browse.Click += (_, _) => ServerFileMenu.Open(Browse, new[] { server.Shop, server.ShopSource }, doc.Path,
                selected => { if (CanLeave()) _ = LoadFile(selected); }, () =>
            {
                var dialog = new OpenFileDialog { InitialDirectory = server.DataFolder, Filter = "Shop.json / ShopGoodsExcelConfigData.json / ShopGoodsData.txt|*.json;*.txt|*.*|*.*" };
                if (dialog.ShowDialog(owner) == true && CanLeave()) _ = LoadFile(dialog.FileName);
            });
            SaveAs.Click += (_, _) => Save(true);
            SaveFile.Click += (_, _) => Save(false);
            StoreQuery.TextChanged += (_, _) => FilterStores();
            ProductQuery.TextChanged += (_, _) => FilterProducts();
            Stores.SelectionChanged += (_, _) =>
            {
                if (updating || Stores.SelectedItem is not Store current || current == store) return;
                if (ChangeProduct()) SelectStore(current);
                else Stores.SelectedItem = Stores.Items.Contains(store) ? store : null;
            };
            Products.SelectionChanged += (_, _) =>
            {
                if (updating || Products.SelectedItem is not Product current || current == product) return;
                if (ChangeProduct()) Edit(current);
                else Products.SelectedItem = Products.Items.Contains(product) ? product : null;
            };
            AddProduct.Click += (_, _) => { if (AddProduct.IsEnabled && ChangeProduct()) Edit(null); };
            Duplicate.Click += (_, _) => { if (Duplicate.IsEnabled && ChangeProduct()) Edit(null, product); };
            Reset.Click += (_, _) => { if (Reset.IsEnabled && (!draft || ConfirmDiscard())) Edit(product); };
            Apply.Click += (_, _) => Commit();
            DeleteProduct.Click += (_, _) => Remove(false);
            ClearStore.Click += (_, _) => Remove(true);
            Back.Click += (_, _) => ClosePicker();
            ItemQuery.TextChanged += (_, _) => FilterItems();
            Items.SelectionChanged += (_, _) =>
            {
                if (Items.SelectedItem is not PickerItem choice || target == null) return;
                target.Text = choice.Id.ToString();
                if (target == item && product == null) GenerateId();
                ClosePicker();
            };
            ItemQuery.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter && Items.Items.Count > 0)
                {
                    Items.SelectedIndex = 0;
                    e.Handled = true;
                }
            };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    var search = Picker.IsVisible ? ItemQuery
                        : Products.IsKeyboardFocusWithin || ProductQuery.IsKeyboardFocused ? ProductQuery : StoreQuery;
                    if (search.Focus()) { search.SelectAll(); e.Handled = true; }
                }
                else if (e.Key == Key.Escape && Picker.IsVisible) { ClosePicker(); e.Handled = true; }
                if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && IsEnabled)
                {
                    Save(false);
                    e.Handled = true;
                }
            };
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            owner = Window.GetWindow(this);
            owner.Closing += OnClosing;
            SetDocument(doc);
            var source = server.Shop ?? server.ShopSource;
            if (File.Exists(source)) await LoadFile(source);
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (!e.Cancel) e.Cancel = !CanLeave();
        }

        public void Dispose()
        {
            disposed = true;
            StudioIcon.Detach(this);
            if (owner != null) owner.Closing -= OnClosing;
        }

        private async Task LoadFile(string path)
        {
            IsEnabled = false;
            Status.Text = UiText.Editors.Loading;
            try
            {
                var loaded = await Task.Run(() => Document.Read(path));
                if (!disposed)
                {
                    SetDocument(loaded);
                    if (!server.Bound) Settings.Default.ShopJsonPath = path;
                }
            }
            catch (Exception ex)
            {
                if (!disposed) Error(ex.Message);
            }
            finally
            {
                IsEnabled = true;
                UpdateStatus();
            }
        }

        private void TrackFile(bool saved = false) =>
            (owner as StudioWindow)?.Document(doc.Path, () => draft || dirty,
                () => File.ReadAllText(doc.Path) == doc.Source, doc.Imported ? null : p =>
                {
                    if (Document.Read(p).Imported) throw new InvalidDataException();
                }, p => _ = LoadFile(p), saved);

        private void SetDocument(Document file)
        {
            doc = file;
            TrackFile();
            dirty = draft = false;
            foreach (int id in GameData.ShopType.Ids) doc.Get(id);
            StoreQuery.Clear();
            FilterStores();
            SelectStore((Store)Stores.Items[0]);
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            SaveFile.IsEnabled = SaveAs.IsEnabled = !draft || FilteredSelection.Visibility != Visibility.Visible;
            FileName.Text = (dirty || draft ? "●  " : "") + (Path.GetFileName(doc.Path) ?? "Shop.json");
            Status.Text = draft ? UiText.Editors.UnappliedProductChanges
                : dirty ? UiText.Editors.UnsavedFileChanges
                : doc.Imported ? UiText.Editors.ShopImported
                : doc.Path == null ? UiText.Editors.CreateAShopOrOpenAnExisting : UiText.Editors.FileLoaded + "  ·  " + doc.Path;
            FileName.ToolTip = doc.Path;
        }

        private bool Save(bool choose)
        {
            if (draft && !Commit()) return false;
            try
            {
                var path = doc.Path;
                if (choose || doc.Imported || path == null)
                {
                    var dialog = new SaveFileDialog { InitialDirectory = server.DataFolder, FileName = "Shop.json", Filter = "Shop.json|*.json", DefaultExt = ".json" };
                    if (dialog.ShowDialog(owner) != true) return false;
                    path = dialog.FileName;
                }
                if (string.Equals(path, doc.Path, StringComparison.OrdinalIgnoreCase))
                {
                    if (doc.Imported || !File.Exists(path) || File.ReadAllText(path) != doc.Source)
                        return Error(UiText.Editors.TheSourceIsImportedOrChangedOn);
                    if (!dirty)
                    {
                        Status.Text = UiText.Editors.FileUnchanged;
                        return true;
                    }
                }
                if (File.Exists(path) && !string.Equals(Path.GetFileName(path), "Shop.json", StringComparison.OrdinalIgnoreCase)
                    && !Confirm(Properties.Resources.ShopJsonOverrideWarning + "\n" + path)) return false;
                doc.Write(path);
                dirty = false;
                if (!server.Bound) Settings.Default.ShopJsonPath = path;
                UpdateStatus();
                TrackFile(true);
                Status.Text = UiText.Editors.FileSavedLocally;
                return true;
            }
            catch (Exception ex) { return Error(ex.Message); }
        }

        private bool CanLeave()
        {
            if (draft) RevealSelection();
            return (!draft && !dirty) || Ask(UiText.Editors.SaveChangesToTheFile, () => Save(false));
        }

        private bool ChangeProduct()
        {
            if (!draft) return true;
            RevealSelection();
            return Ask(UiText.Editors.ApplyProductChanges
                + "\n" + Title.Text + "  ·  " + goods.Text, Commit);
        }
        private bool ConfirmDiscard() => Confirm(UiText.Editors.DiscardChangesToThisProduct);
        private bool Ask(string text, Func<bool> save) => WorkbenchDialog.Ask(owner, text, "Shop.json", MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => save(), MessageBoxResult.No => true, _ => false
        };
        private bool Confirm(string message) => WorkbenchDialog.Ask(owner, message, "Shop.json", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        private bool Error(string message)
        {
            WorkbenchDialog.Ask(owner, message, Properties.Resources.Error, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        private static bool Matches(string value, string text) => value.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;

        private void FilterStores()
        {
            updating = true;
            string q = StoreQuery.Text.Trim();
            Stores.ItemsSource = doc.Stores.Values.Where(s => Matches(s.Name,q) || s.Id.ToString().Contains(q))
                .OrderByDescending(s => s.Id.ToString() == q).ThenByDescending(s => s.Products.Count > 0).ThenBy(s => s.Id).ToArray();
            Stores.SelectedItem = Stores.Items.Contains(store) ? store : null;
            StoreCount.Text = Stores.Items.Count.ToString();
            updating = false;
            UpdateSelection();
        }

        private void SelectStore(Store current)
        {
            store = current;
            Stores.SelectedItem = current;
            ProductQuery.Clear();
            Edit(store.Products.FirstOrDefault());
        }

        private void FilterProducts()
        {
            updating = true;
            string q = ProductQuery.Text.Trim();
            Products.ItemsSource = store.Products.Where(p => Matches(p.Name,q) || p.Data.GoodsId.ToString().Contains(q)
                || p.Data.GoodsItem.Id.ToString().Contains(q)).ToArray();
            Products.SelectedItem = Products.Items.Contains(product) ? product : null;
            Empty.Visibility = Products.Items.Count == 0 && product == null ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = q == "" ? UiText.Editors.ChooseAnItemThenApply
                : UiText.Editors.NoMatches;
            updating = false;
            UpdateSelection();
        }

        // Keep the draft controls intact until the user selects a different result.
        private void UpdateSelection()
        {
            if (store == null) return;
            bool hasStore = Stores.SelectedItem == store;
            bool hasProduct = hasStore && product != null && Products.SelectedItem == product;
            bool editable = hasStore && (product == null || hasProduct);
            AddProduct.IsEnabled = hasStore;
            ClearStore.IsEnabled = hasStore && store.Products.Count > 0 && string.IsNullOrWhiteSpace(ProductQuery.Text);
            DeleteProduct.IsEnabled = Duplicate.IsEnabled = hasProduct;
            Apply.IsEnabled = Reset.IsEnabled = editable;
            ProductPanel.Visibility = hasStore ? Visibility.Visible : Visibility.Collapsed;
            EditorPanel.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
            FilteredSelection.Visibility = editable ? Visibility.Collapsed : Visibility.Visible;
            UpdateStatus();
            if (editable) return;
            ClosePicker();
            Grid.SetColumn(FilteredSelection, hasStore ? 2 : 1);
            Grid.SetColumnSpan(FilteredSelection, hasStore ? 1 : 2);
            FilteredText.Text = hasStore
                ? Products.Items.Count == 0 ? UiText.Editors.NoMatchingProducts
                    : UiText.Editors.SelectAProduct
                : Stores.Items.Count == 0 ? UiText.Editors.NoMatchingShops
                    : UiText.Editors.SelectAShop;
        }

        private void RevealSelection()
        {
            if (FilteredSelection.Visibility != Visibility.Visible) return;
            if (!Stores.Items.Contains(store)) StoreQuery.Clear();
            if (product != null && !Products.Items.Contains(product)) ProductQuery.Clear();
            Stores.ScrollIntoView(store);
            if (product != null) Products.ScrollIntoView(product);
        }

        private void Remove(bool all)
        {
            if (!(all ? ClearStore : DeleteProduct).IsEnabled) return;
            if (draft && !ConfirmDiscard()) return;
            string what = all ? $"{store.Name} × {store.Products.Count}" : product.Data.ToString();
            if (!Confirm(Properties.Resources.AskConfirmDeletion + "\n" + what)) return;
            if (all) store.Products.Clear();
            else store.Products.Remove(product);
            dirty = true;
            FilterStores();
            ProductQuery.Clear();
            Edit(store.Products.FirstOrDefault());
        }

        private void BuildEditor()
        {
            var idLabel = UiText.Editors.ProductID;
            string quantity = UiText.Common.Quantity;
            var auto = new Button { Content = UiText.Editors.Auto, Padding = new Thickness(8,4,8,4) };
            auto.SetResourceReference(BackgroundProperty, "Paper");
            auto.Click += (_, _) => GenerateId();
            Row(Field(UiText.Editors.Item, item, Search(item)), Field(idLabel, goods, auto));
            Row(Field(quantity,count), Field(UiText.Editors.BuyLimit,limit),
                Field(UiText.Editors.MinLevel,min), Field(UiText.Editors.MaxLevel,max));
            start.FontSize = end.FontSize = 12;
            Row(Field(UiText.Editors.StartsLocalTime,start,DateButton(start)),
                Field(UiText.Editors.EndsLocalTime,end,DateButton(end)));
            start.ToolTip = end.ToolTip = DateFormat;
            refresh.ItemsSource = new[] { UiText.Editors.Never, UiText.Editors.Daily,
                UiText.Editors.Weekly, UiText.Editors.Monthly };
            refresh.SelectionChanged += (_, _) =>
            {
                interval.IsEnabled = refresh.SelectedIndex > 0;
                if (updating) return;
                if (refresh.SelectedIndex == 0) interval.Text = "0";
                else if (interval.Text == "0") interval.Text = "1";
                Changed();
            };
            Row(Field(UiText.Editors.Refresh,refresh),
                Field(UiText.Editors.RefreshParameter,interval));
            Row(Field(GameData.Items[202],scoin), Field(GameData.Items[201],hcoin), Field(GameData.Items[203],mcoin));
            for (int i = 0; i < cost.Length; i += 2)
            {
                FrameworkElement Cost(int index)
                {
                    cost[index] = new TextBox();
                    amount[index] = new TextBox { MinHeight = 31, Width = 55 };
                    amount[index].TextChanged += (_, _) => Changed();
                    amount[index].Tag = amount[index].ToolTip = quantity;
                    var panel = new DockPanel();
                    DockPanel.SetDock(amount[index], Dock.Right);
                    panel.Children.Add(amount[index]);
                    var times = new TextBlock { Text = "×", Style = (Style)Resources["Label"], Margin = new Thickness(3,0,3,7), VerticalAlignment = VerticalAlignment.Bottom };
                    DockPanel.SetDock(times, Dock.Right);
                    panel.Children.Add(times);
                    panel.Children.Add(Field(UiText.Editors.CostItem + " " + (index+1),
                        cost[index], Search(cost[index])));
                    amount[index].VerticalAlignment = VerticalAlignment.Bottom;
                    return panel;
                }
                Row(Cost(i), Cost(i + 1));
            }
        }

        private void Row(params FrameworkElement[] fields)
        {
            var row = new UniformGrid { Columns = fields.Length, Margin = new Thickness(-4,0,-4,11) };
            foreach (var field in fields)
            {
                field.Margin = new Thickness(4,0,4,0);
                row.Children.Add(field);
            }
            Fields.Children.Add(row);
        }

        private FrameworkElement Field(string name, Control input, Button action = null)
        {
            var panel = new DockPanel();
            var caption = new TextBlock { Text = name, ToolTip = name, Style = (Style)Resources["Label"], Margin = new Thickness(1,0,0,4) };
            var header = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(header);
            bool isItem = input == item || cost.Contains(input);
            int currency = input == hcoin ? 201 : input == scoin ? 202 : input == mcoin ? 203 : 0;
            StudioIcon icon = null;
            if (isItem || currency != 0)
            {
                icon = new StudioIcon { Width = 18, Height = 18, Margin = new Thickness(0,0,3,3), IconKey = StudioItems.IconKey(currency) };
                header.Children.Add(icon);
            }
            header.Children.Add(caption);
            input.Tag = name;
            input.MinHeight = 31;
            if (action != null)
            {
                DockPanel.SetDock(action, Dock.Right);
                action.Margin = new Thickness(4,0,0,0);
                panel.Children.Add(action);
            }
            panel.Children.Add(input);
            if (input is TextBox text)
            {
                text.TextChanged += (_, _) =>
                {
                    if (isItem)
                    {
                        var title = int.TryParse(text.Text, out int id) && id > 0 ? name + " · " + StudioItems.Name(id) : name;
                        icon.IconKey = StudioItems.IconKey(id);
                        caption.Text = title;
                        caption.ToolTip = title;
                    }
                    Changed();
                };
            }
            return panel;
        }

        private static Button DateButton(TextBox field) => DateControls.ForTimestamp(field, DateFormat);

        private Button Search(TextBox field)
        {
            var button = new Button
            {
                Content = "\uE721", FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                Width = 31, Padding = new Thickness(2), ToolTip = PickerTitle.Text
            };
            button.SetResourceReference(BackgroundProperty,"Paper");
            button.Click += (_, _) =>
            {
                target = field;
                Picker.Visibility = Visibility.Visible;
                Editor.Visibility = Visibility.Collapsed;
                ItemQuery.Clear();
                FilterItems();
                ItemQuery.Focus();
            };
            return button;
        }

        private void ClosePicker()
        {
            Picker.Visibility = Visibility.Collapsed;
            Editor.Visibility = Visibility.Visible;
            target = null;
        }

        private sealed class PickerItem
        {
            public PickerItem(string line)
            {
                Line = line;
                Id = ItemMap.ToId(line);
            }

            public int Id { get; }
            public string Line { get; }
            public string IconKey => StudioItems.IconKey(Id);
            public override string ToString() => Line;
        }

        private void FilterItems()
        {
            string q = ItemQuery.Text.Trim();
            Items.SelectedIndex = -1;
            choices ??= StudioItems.Lines().Select(line => new PickerItem(line)).ToArray();
            Items.ItemsSource = q.Length == 0 ? choices : choices.Where(s => Matches(s.Line,q))
                .OrderByDescending(s => s.Line.StartsWith(q + ":", StringComparison.Ordinal)).ToArray();
            NoItems.Visibility = q.Length != 0 && Items.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (Items.Items.Count > 0) Items.ScrollIntoView(Items.Items[0]);
        }

        private void GenerateId()
        {
            if (int.TryParse(item.Text, out int id) && id > 0)
                goods.Text = ((long)store.Id * 1000 + id % 1000).ToString();
            else item.Focus();
        }

        private void Changed()
        {
            if (updating || draft) return;
            draft = true;
            UpdateStatus();
        }

        private void Edit(Product current, Product copy = null)
        {
            ClosePicker();
            product = current;
            template = current ?? copy;
            FilterProducts();
            updating = true;
            Title.Text = store.Name + "  ·  " + store.Id;
            Title.ToolTip = Title.Text;
            var value = template?.Data ?? new ShopInfo { MinLevel = 1, BuyLimit = 100,
                GoodsItem = new ItemParamData(0,1),
                BeginTime = (int)new DateTimeOffset(new DateTime(2022, 1, 1)).ToUnixTimeSeconds(),
                EndTime = (int)new DateTimeOffset(new DateTime(2035, 1, 1)).ToUnixTimeSeconds() };
            goods.Text = current == null ? "" : value.GoodsId.ToString();
            item.Text = template == null ? "" : value.GoodsItem.Id.ToString();
            count.Text = value.GoodsItem.Count.ToString();
            limit.Text = value.BuyLimit.ToString();
            min.Text = value.MinLevel.ToString();
            max.Text = value.MaxLevel.ToString();
            string Local(int seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime.ToString(DateFormat, CultureInfo.InvariantCulture);
            start.Text = Local(value.BeginTime);
            end.Text = Local(value.EndTime);
            refresh.SelectedIndex = (int)value.RefreshType;
            interval.Text = value.ShopRefreshParam.ToString();
            hcoin.Text = value.HCoin.ToString();
            scoin.Text = value.SCoin.ToString();
            mcoin.Text = value.MCoin.ToString();
            for (int i = 0; i < cost.Length; i++)
            {
                var price = value.CostItemList?.ElementAtOrDefault(i) ?? default;
                cost[i].Text = price.Id.ToString();
                amount[i].Text = price.Count.ToString();
            }
            Scroller.ScrollToHome();
            if (current != null) Products.ScrollIntoView(current);
            draft = copy != null;
            updating = false;
            UpdateStatus();
        }

        private bool Commit()
        {
            if (FilteredSelection.Visibility == Visibility.Visible) return false;
            ClosePicker();
            int Number(TextBox field, int minimum = 0)
            {
                if (int.TryParse(field.Text, out int value) && value >= minimum) return value;
                field.Focus();
                throw new FormatException(field.Tag + " ≥ " + minimum);
            }
            int Time(TextBox field)
            {
                if (DateTime.TryParseExact(field.Text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var value))
                {
                    long seconds = new DateTimeOffset(value).ToUnixTimeSeconds();
                    if (seconds >= int.MinValue && seconds <= int.MaxValue) return (int)seconds;
                }
                field.Focus();
                throw new FormatException(field.Tag + " · " + DateFormat + " (1902–2038)");
            }
            try
            {
                if (product == null && string.IsNullOrWhiteSpace(goods.Text)) GenerateId();
                int id = Number(goods, 1);
                if (doc.Stores.Values.Any(s => s.Products.Any(p => p != product && p.Data.GoodsId == id)))
                {
                    goods.Focus();
                    return Error(UiText.Editors.ThatProductIDIsInUseChoose);
                }
                var raw = template == null ? new JObject() : template.Original == null
                    ? JObject.FromObject(template.Data) : (JObject)template.Original.DeepClone();
                raw["goodsId"] = id;
                var sold = raw["goodsItem"] as JObject ?? new JObject();
                sold["id"] = Number(item,1);
                sold["count"] = Number(count,1);
                raw["goodsItem"] = sold;
                raw["buyLimit"] = Number(limit);
                raw["minLevel"] = Number(min);
                raw["maxLevel"] = Number(max);
                raw["beginTime"] = Time(start);
                raw["endTime"] = Time(end);
                if ((int)raw["minLevel"] > (int)raw["maxLevel"] && (int)raw["maxLevel"] > 0)
                    return Error(min.Tag + " ≤ " + max.Tag);
                if ((int)raw["beginTime"] > (int)raw["endTime"] && (int)raw["endTime"] != 0)
                    return Error(start.Tag + " ≤ " + end.Tag);
                if (refresh.SelectedIndex >= 0) raw["refreshType"] = ((ShopRefreshType)refresh.SelectedIndex).ToString();
                raw["shopRefreshParam"] = Number(interval);
                raw["scoin"] = Number(scoin);
                raw["hcoin"] = Number(hcoin);
                raw["mcoin"] = Number(mcoin);
                var prices = raw["costItemList"] as JArray ?? new JArray();
                // Edit visible slots in reverse so removing a slot preserves later items and
                // custom costs beyond the four slots supported by the original shop editor.
                for (int i = cost.Length - 1; i >= 0; --i)
                {
                    int key = Number(cost[i]), n = Number(amount[i]);
                    if (key == 0 && n == 0)
                    {
                        if (i < prices.Count) prices.RemoveAt(i);
                        continue;
                    }
                    if (key == 0 || n == 0) return Error(cost[i].Tag + " × " + amount[i].Tag + " > 0");
                    while (prices.Count <= i) prices.Add(new JObject());
                    prices[i]["id"] = key;
                    prices[i]["count"] = n;
                }
                raw["costItemList"] = prices;
                var next = new Product(raw.ToObject<ShopInfo>(), raw);
                if (product == null) store.Products.Add(next);
                else store.Products[store.Products.IndexOf(product)] = next;
                dirty = true;
                FilterStores();
                ProductQuery.Clear();
                Edit(next);
                return true;
            }
            catch (Exception ex) { return Error(ex.Message); }
        }
    }
}
