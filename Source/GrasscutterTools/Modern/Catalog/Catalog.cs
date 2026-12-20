// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static readonly string[] Categories =
            { nameof(PageGiveItem), nameof(PageAvatar), nameof(PageGiveWeapon), nameof(PageScene) };

        private List<Entry> entries;
        private List<Entry> featuredOrder;
        private readonly CatalogPreferences catalogPrefs = CatalogPreferences.Load();
        private CatalogImages catalogImages;
        private Entry selectedEntry;
        private string subgroup;
        private int scope;
        private bool useCards;
        private int cardColumns;
        private readonly ListBox cards = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        private readonly Button catalogPin = new(), catalogLayout = new(), catalogGroup = new();
        private readonly Button[] scopes = { new(), new(), new() };
        private readonly StudioIcon catalogArt = new() { Width = 62, Height = 62, Margin = new Thickness(0,0,10,0) };
        private readonly TextBlock catalogObjective = new()
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 0, 0, 14)
        };
        private readonly TextBlock catalogCounter = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock catalogEmpty = new()
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsHitTestVisible = false
        };
        private string category;
        private bool restoringCatalog;
        private int operation;
        private readonly ComponentResourceManager quests = new(typeof(PageQuest));
        private readonly ComponentResourceManager achievements = new(typeof(PageAchievement));
        private readonly Dictionary<string, (TextBox Input, int Min, int Max)> fields = new();
        private readonly Dictionary<(string Item, string Field), string> catalogInputs = new();
        private readonly Dictionary<(ServerFamily, string Kind, string Field), int> usedInputs = new();

        private static bool RememberField(Entry item, string key) => item.Page switch
        {
            PageGiveItem => key == "Amount",
            PageGiveWeapon => key is "Level" or "Refine",
            PageAvatar => key is "Level" or "Constellation" or "Skill",
            _ => false
        };

        private DataTemplate catalogLine, sceneLine;

        private void SetupLibrary()
        {
            var templates = new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/GrasscutterTools;component/Modern/Catalog/CatalogTemplates.xaml")
            };
            OnlineIcons.Enabled = catalogPrefs.Online;
            ResetIconLoader();
            var body = (DockPanel)Results.Parent;
            var search = (Grid)Filter.Parent;
            var searchLine = new DockPanel { Margin = new Thickness(0,0,0,10) };
            DockPanel.SetDock(searchLine, Dock.Top);
            body.Children.Remove(search);
            body.Children.Insert(0, searchLine);
            search.Margin = new Thickness(0);
            catalogLayout.FontFamily = new FontFamily("Segoe MDL2 Assets");
            catalogLayout.FontSize = 16;
            catalogLayout.Width = 36;
            catalogLayout.Padding = new Thickness(0);
            DockPanel.SetDock(catalogLayout, Dock.Right);
            searchLine.Children.Add(catalogLayout);
            searchLine.Children.Add(search);
            catalogLayout.Click += (_, _) =>
            {
                pendingVisit = null;
                useCards = !useCards;
                catalogPrefs.Views[category ?? "Global"] = useCards;
                catalogPrefs.Save();
                UpdateCatalogView();
                ScrollToEntry();
            };
            var tabs = new DockPanel { Margin = new Thickness(0,0,0,9) };
            DockPanel.SetDock(tabs, Dock.Top);
            body.Children.Insert(1, tabs);
            DockPanel.SetDock(catalogTools, Dock.Top);
            body.Children.Insert(2, catalogTools);
            WireCatalogHistory(body);
            var labels = new[]
            {
                Properties.Resources.All,
                UiText.Catalog.Saved,
                UiText.Catalog.Recent
            };
            for (int i = 0; i < scopes.Length; ++i)
            {
                int value = i;
                var tab = scopes[i];
                tab.Content = labels[i];
                tab.Padding = new Thickness(7,5,7,5);
                tab.FontSize = 13;
                tab.Click += (_, _) => { scope = value; FilterResults(); };
                tabs.Children.Add(tab);
            }
            catalogCounter.SetResourceReference(ForegroundProperty, "Subtle");
            catalogCounter.Margin = new Thickness(7,0,4,0);
            DockPanel.SetDock(catalogCounter, Dock.Right);
            tabs.Children.Add(catalogCounter);
            catalogGroup.Click += (_, _) => ChooseGroup();
            catalogGroup.HorizontalAlignment = HorizontalAlignment.Right;
            catalogGroup.Padding = new Thickness(7,4,7,4);
            tabs.Children.Add(catalogGroup);
            tabs.SizeChanged += (_, _) =>
            {
                bool narrow = tabs.ActualWidth < 365;
                catalogCounter.Visibility = VisibleIf(!narrow || catalogGroup.Visibility != Visibility.Visible);
                foreach (var tab in scopes)
                    tab.Padding = new Thickness(narrow ? 4 : 7, 5, narrow ? 4 : 7, 5);
            };

            body.Children.Remove(Results);
            var host = new Grid();
            body.Children.Add(host);
            host.Children.Add(Results);
            host.Children.Add(cards);
            SetupEmptyResults(host);
            Results.ItemTemplate = catalogLine = (DataTemplate)templates["CatalogLine"];
            sceneLine = (DataTemplate)templates["SceneLine"];
            Results.ItemContainerStyle = (Style)templates["CatalogListItem"];
            cards.ItemTemplate = (DataTemplate)templates["CatalogCards"];
            cards.ItemContainerStyle = (Style)templates["CatalogRow"];
            VirtualizingPanel.SetIsVirtualizing(cards, true);
            VirtualizingPanel.SetVirtualizationMode(cards, VirtualizationMode.Recycling);
            VirtualizingPanel.SetCacheLength(cards, new VirtualizationCacheLength(0));
            VirtualizingPanel.SetCacheLength(Results, new VirtualizationCacheLength(0));
            ScrollViewer.SetCanContentScroll(cards, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(cards, ScrollBarVisibility.Disabled);
            cards.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) =>
            {
                if (e.OriginalSource is Button { DataContext: Entry item })
                {
                    Results.SelectedItem = item;
                    RememberSearch(item);
                }
            }));
            cards.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                if (e.Key == Key.Space && category == nameof(PageAchievement) && selectedEntry != null)
                {
                    if (e.OriginalSource is CheckBox) return;
                    e.Handled = true;
                    if (!e.IsRepeat) selectedEntry.Marked = !selectedEntry.Marked;
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    AcceptSelection(e);
                    return;
                }
                int rowHeight = category switch
                {
                    nameof(PageAvatar) => 98,
                    nameof(PageGiveItem) or nameof(PageGiveWeapon) => 114,
                    _ => 131
                };
                int page = Math.Max(1, (int)(cards.ActualHeight / rowHeight)) * cardColumns;
                int delta = e.Key switch
                {
                    Key.Right => 1, Key.Left => -1, Key.Up => -cardColumns, Key.Down => cardColumns,
                    Key.Home => -Results.Items.Count, Key.End => Results.Items.Count, Key.PageDown => page,
                    Key.PageUp => -page, _ => 0
                };
                if (delta == 0 || Results.Items.Count == 0) return;
                e.Handled = true;
                Results.SelectedIndex = Results.SelectedIndex < 0 ? 0 :
                    Math.Min(Results.Items.Count - 1, Math.Max(0, Results.SelectedIndex + delta));
                ScrollToEntry();
            };
            cards.SizeChanged += (_, _) =>
            {
                if (useCards && cardColumns != ColumnsForCards())
                {
                    RebuildCards();
                    if (pendingVisit == null) ScrollToEntry();
                }
            };

            var inspector = (StackPanel)Parameters.Parent;
            // Keep the action accessible while tall parameter panels scroll.
            var scroller = (ScrollViewer)inspector.Parent;
            var frame = (Border)scroller.Parent;
            frame.Child = null;
            inspector.Children.Remove(Generate);
            var actions = new DockPanel { Margin = new Thickness(0,12,0,0) };
            DockPanel.SetDock(actions, Dock.Bottom);
            Generate.Margin = new Thickness(0);
            Generate.Padding = new Thickness(6, 3, 6, 3);
            Generate.ContentTemplate = (DataTemplate)templates["CatalogAction"];
            var enqueue = new Button
            {
                Content = "\uE710", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16,
                ToolTip = UiText.Common.AddToQueue + "   Ctrl+Enter",
                Width = 40, Padding = new Thickness(0), Margin = new Thickness(6,0,0,0)
            };
            AutomationProperties.SetName(enqueue, (string)enqueue.ToolTip);
            enqueue.SetResourceReference(BackgroundProperty, "Selection");
            enqueue.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding("IsEnabled") { Source = Generate });
            enqueue.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = Generate });
            enqueue.Click += (_, _) => QueueSelection();
            DockPanel.SetDock(enqueue, Dock.Right);
            actions.Children.Add(enqueue);
            actionGuidance.SetResourceReference(ForegroundProperty, "Subtle");
            actionGuidance.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = Generate });
            DockPanel.SetDock(actionGuidance, Dock.Top);
            actions.Children.Insert(0, actionGuidance);
            actions.Children.Add(Generate);
            inspectorLayout.Children.Add(actions);
            // A scope that differs from the list selection stays visible while parameters scroll.
            DockPanel.SetDock(avatarScopeHeader, Dock.Top);
            avatarScopeIcon.SetResourceReference(Border.BackgroundProperty, "Paper");
            avatarScopeHeader.Children.Add(avatarScopeIcon);
            avatarScopeHeader.Children.Add(avatarScopeTitle);
            inspectorLayout.Children.Add(avatarScopeHeader);
            inspectorLayout.Children.Add(scroller);
            frame.Child = inspectorLayout;
            var header = new DockPanel { Margin = new Thickness(0,0,0,12) };
            inspector.Children.Remove(SelectionType);
            inspector.Children.Remove(SelectionName);
            SelectionType.TextWrapping = TextWrapping.Wrap;
            SelectionType.TextTrimming = TextTrimming.CharacterEllipsis;
            SelectionType.FontSize = 12;
            SelectionName.TextTrimming = TextTrimming.CharacterEllipsis;
            void AdaptHeader()
            {
                bool compact = frame.ActualWidth < 300 || frame.ActualHeight < 450;
                SelectionName.FontSize = compact ? 17 : 20;
                avatarScopeTitle.FontSize = compact ? 16 : 18;
                avatarScopeHeader.MinHeight = compact ? 48 : 62;
                catalogArt.Width = catalogArt.Height = compact ? 48 : 62;
                frame.Padding = new Thickness(compact ? 14 : 20);
                if (body.Parent is Border sheet) sheet.Padding = new Thickness(compact ? 12 : 16);
            }
            frame.SizeChanged += (_, _) => AdaptHeader();
            AdaptHeader();
            SelectionName.Margin = new Thickness(0,4,0,0);
            catalogPin.VerticalAlignment = VerticalAlignment.Top;
            catalogPin.Padding = new Thickness(4);
            catalogPin.FontSize = 23;
            catalogPin.Foreground = Paint("#CC9539");
            catalogPin.Click += (_, _) => ToggleCatalogPin();
            DockPanel.SetDock(catalogPin, Dock.Right);
            header.Children.Add(catalogPin);
            header.Children.Add(catalogArt);
            header.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { SelectionType, SelectionName } });
            catalogIdentity.Children.Add(header);
            catalogObjective.SetResourceReference(ForegroundProperty, "Ink");
            catalogIdentity.Children.Add(catalogObjective);
            inspector.Children.Insert(0, catalogIdentity);
            var divider = new Border { Height = 1 };
            divider.SetResourceReference(Border.BackgroundProperty, "Line");
            inspector.Children.Insert(1, divider);
        }

        private void ToggleCatalogPin()
        {
            if (selectedEntry is null or Feature) return;
            if (!catalogPrefs.Pinned.Add(selectedEntry.Key)) catalogPrefs.Pinned.Remove(selectedEntry.Key);
            catalogPrefs.Save();
            selectedEntry.PinChanged();
            UpdatePin();
            if (scope == 1) FilterResults();
        }

        private void UpdatePin()
        {
            bool pinned = selectedEntry?.Pin == Visibility.Visible;
            catalogPin.Content = pinned ? "★" : "☆";
            catalogPin.ToolTip = pinned ? UiText.Catalog.Unsave
                : UiText.Catalog.Save;
            AutomationProperties.SetName(catalogPin, (string)catalogPin.ToolTip);
        }

        private void UpdateArt()
        {
            var item = selectedEntry;
            if (item is null or Feature)
            {
                catalogArt.IconKey = null;
                catalogArt.Fallback = null;
                return;
            }
            string fallback = item.Page switch
            {
                PageGiveItem => "Treasure", PageAvatar => "Crown", PageGiveWeapon => "Blade",
                PageScene => "Island", _ => null
            };
            catalogArt.Fallback = fallback == null ? null : BuiltInImages.Catalog(fallback);
            catalogArt.IconKey = item.Key;
            catalogArt.Visibility = VisibleIf(fallback != null || OnlineIcons.AssetName(item.Key) != null);
        }

        private static bool ShowGlobalEntry(Entry item) => item.Kind != "Cutscene" &&
            (item.Kind != "Dungeon" || item.Name.IndexOf("(test)", StringComparison.OrdinalIgnoreCase) < 0);

        private void ChooseGroup()
        {
            var groups = entries.Where(e => category == null ? ShowGlobalEntry(e) : e.Page.Name == category)
                .Select(e => category == null ? e.Category : e.Group)
                .Where(v => v != null).GroupBy(v => v).Select(g => (Label: g.Key, Count: g.Count())).ToList();
            var content = new DockPanel { Width = 245 };
            System.Windows.Documents.TextElement.SetFontFamily(content, FontFamily);
            var groupsView = new ListBox { BorderThickness = new Thickness(0), MaxHeight = 275 };
            groupsView.SetResourceReference(ForegroundProperty, "Ink");
            groupsView.SetResourceReference(BackgroundProperty, "Card");
            var search = new TextBox { Margin = new Thickness(3), MinHeight = 30, ToolTip = TextField.GetHint(Filter) };
            AutomationProperties.SetName(search, TextField.GetHint(Filter));
            TextField.SetHint(search, TextField.GetHint(Filter));
            TextField.SetClearable(search, true);
            if (groups.Count > 10)
            {
                DockPanel.SetDock(search, Dock.Top);
                content.Children.Add(search);
            }
            content.Children.Add(groupsView);
            var popup = new Popup
            {
                Child = new Border { Child = content, Background = (Brush)FindResource("Card"), BorderBrush = (Brush)FindResource("Line"),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(6) },
                PlacementTarget = catalogGroup, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true
            };
            void RefreshGroups()
            {
                string query = search.Text.Trim();
                groupsView.Items.Clear();
                foreach (var group in groups.Prepend((Label: Properties.Resources.All, Count: groups.Sum(g => g.Count))))
                {
                    if (query.Length > 0 && group.Label.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                    var row = new DockPanel { Tag = group.Label, ToolTip = group.Label };
                    var count = new TextBlock { Text = group.Count.ToString("N0"), FontSize = 12,
                        Margin = new Thickness(8,0,0,0), VerticalAlignment = VerticalAlignment.Center };
                    count.SetResourceReference(ForegroundProperty, "Subtle");
                    DockPanel.SetDock(count, Dock.Right);
                    row.Children.Add(count);
                    row.Children.Add(new TextBlock { Text = group.Label, TextTrimming = TextTrimming.CharacterEllipsis });
                    groupsView.Items.Add(row);
                    if (group.Label == (subgroup ?? Properties.Resources.All)) groupsView.SelectedItem = row;
                }
                if (groupsView.SelectedIndex < 0 && groupsView.Items.Count > 0) groupsView.SelectedIndex = 0;
                if (groupsView.SelectedItem != null) groupsView.ScrollIntoView(groupsView.SelectedItem);
            }
            RefreshGroups();
            search.TextChanged += (_, _) => RefreshGroups();
            void Choose()
            {
                if (groupsView.SelectedItem is not DockPanel { Tag: string label }) return;
                subgroup = label == Properties.Resources.All ? null : label;
                popup.IsOpen = false;
                FilterResults();
                Filter.Focus();
            }
            RowActivation.Bind(groupsView, Choose);
            content.PreviewKeyDown += (_, e) =>
            {
                if (search.IsKeyboardFocusWithin && e.Key is Key.Down or Key.Up && groupsView.Items.Count > 0)
                {
                    e.Handled = true;
                    groupsView.SelectedIndex = Math.Max(0, Math.Min(groupsView.Items.Count - 1,
                        groupsView.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                    groupsView.ScrollIntoView(groupsView.SelectedItem);
                }
                if (e.Key == Key.Enter) { e.Handled = true; Choose(); }
                if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; }
            };
            popup.Opened += (_, _) =>
            {
                if (groups.Count > 10) search.Focus();
                else groupsView.Focus();
            };
            popup.IsOpen = true;
        }

        private int ColumnsForCards()
        {
            bool story = category is nameof(PageQuest) or nameof(PageAchievement);
            int width = category is nameof(PageGiveItem) or nameof(PageGiveWeapon) ? 98 : 110;
            return Math.Max(story ? 1 : 2, (int)((cards.ActualWidth - 18) / (story ? 166 : width)));
        }

        private void RebuildCards()
        {
            if (Results.ItemsSource is not List<Entry> list) return;
            cardColumns = ColumnsForCards();
            cards.ItemsSource = Enumerable.Range(0, (list.Count + cardColumns - 1) / cardColumns)
                .Select(index => new CatalogRow(list, index * cardColumns, cardColumns)).ToArray();
        }

        private static ScrollViewer Viewport(DependencyObject element)
        {
            if (element is ScrollViewer viewport) return viewport;
            if (element is ItemsPresenter) return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                if (Viewport(VisualTreeHelper.GetChild(element, i)) is { } child) return child;
            return null; // A new template has no scroll offset until the first layout.
        }

        private void ScrollToEntry()
        {
            if (Results.SelectedIndex < 0) return;
            if (!useCards) Results.ScrollIntoView(Results.SelectedItem);
            else if (cardColumns > 0) cards.ScrollIntoView(cards.Items[Results.SelectedIndex / cardColumns]);
        }

        private void UpdateCatalogView()
        {
            UpdateEmptyResults();
            catalogLayout.Content = useCards ? "\uE8FD" : "\uE80A";
            catalogLayout.ToolTip = useCards ? UiText.Catalog.List : UiText.Catalog.Grid;
            AutomationProperties.SetName(catalogLayout, (string)catalogLayout.ToolTip);
            for (int i = 0; i < scopes.Length; i++)
            {
                scopes[i].SetResourceReference(BackgroundProperty, scope == i ? "Selection" : "Card");
                scopes[i].FontWeight = scope == i ? FontWeights.SemiBold : FontWeights.Normal;
                scopes[i].SetResourceReference(ForegroundProperty, scope == i ? "Accent" : "Ink");
            }
            catalogGroup.Visibility = VisibleIf(category == null || category is nameof(PageGiveItem) or nameof(PageGiveWeapon) or nameof(PageAvatar));
            var group = subgroup ?? UiText.Catalog.Type;
            catalogGroup.Content = new TextBlock { Text = group + "  ⌄", TextTrimming = TextTrimming.CharacterEllipsis };
            catalogGroup.ToolTip = group;
            AutomationProperties.SetName(catalogGroup, group);
            catalogCounter.Visibility = VisibleIf(((DockPanel)catalogGroup.Parent).ActualWidth >= 365 || catalogGroup.Visibility != Visibility.Visible);
            catalogGroup.SetResourceReference(BackgroundProperty, subgroup == null ? "Card" : "Selection");
            catalogGroup.SetResourceReference(ForegroundProperty, subgroup == null ? "Ink" : "Accent");
            cards.Visibility = VisibleIf(useCards);
            Results.Visibility = VisibleIf(!useCards);
            if (useCards) RebuildCards();
            else cards.ItemsSource = null;
        }

        private void WireCatalog()
        {
            SetupLibrary();
            WireSearchShortcuts();
            avatarFilters.Changed += () => FilterResults(selectedEntry, keepDetails: true);
            Filter.TextChanged += (_, _) => { if (!restoringCatalog) FilterResults(); };
            Results.SelectionChanged += (_, _) =>
            {
                if (restoringCatalog) return;
                pendingVisit = null;
                if (category == nameof(PageAchievement) && Results.SelectedItem != null) awaitingAchievement = false;
                ShowSelection();
            };
            Generate.Content = T("Make");
            WireCatalogActions();
            Filter.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && Filter.Text.Length > 0)
                {
                    e.Handled = true;
                    Filter.Clear();
                }
                else if (e.Key == Key.Down || e.Key == Key.Up)
                {
                    Results.SelectedIndex = Math.Min(Results.Items.Count - 1,
                        Math.Max(0, Results.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                    ScrollToEntry();
                    e.Handled = true;
                }
            };
            CatalogView.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter && !avatarFilters.IsKeyboardFocusWithin)
                {
                    AcceptSelection(e);
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (current == null) GoBack();
                    else form.SelectPage(form.Home);
                }
            };
        }

        internal void Search() => ShowSearch(null);

        private void ShowSearch(CatalogVisit resume)
        {
            if (current == null && CatalogView.IsVisible)
            {
                Filter.Focus();
                Filter.SelectAll();
                return;
            }
            if (EditorSlot.Content != null)
            {
                suspendedPage = current;
                suspendedFocus = EditorSlot.IsKeyboardFocusWithin ? Keyboard.FocusedElement : null;
            }
            RememberCatalog();
            current = null;
            TravelBar.Visibility = Visibility.Collapsed;
            DockBar.Visibility = Connection.Visibility = Visibility.Visible;
            Dashboard.Visibility = Visibility.Collapsed;
            Title.Text = T("Quick");
            // Searching is temporary. Keep the editor tree alive until actual navigation.
            EditorSlot.Visibility = Visibility.Collapsed;
            CatalogView.Visibility = Visibility.Visible;
            Highlight();
            OpenCatalog(null, resume);
            EnterPage();
        }

        private void ResetIconLoader()
        {
            if (catalogImages != null) StudioIcon.Detach(CatalogView);
            catalogImages = CatalogImages.Reset();
            StudioIcon.Attach(CatalogView, catalogImages);
        }

        private bool ShowCardsByDefault(string key)
        {
            if (key == nameof(PageScene)) return false;
            if (catalogPrefs.Views.TryGetValue(key ?? "Global", out bool view)) return view;
            return key switch
            {
                nameof(PageGiveItem) or nameof(PageAvatar) or nameof(PageGiveWeapon) => true,
                _ => false
            };
        }

        private void PrepareCatalog()
        {
            if (entries != null) return;
            entries = new List<Entry>();
            void Add(string page, string folder, ItemMap map, string group = null)
            {
                for (int i = 0; i < map.Ids.Length; ++i)
                {
                    var name = map.Names[i];
                    var id = map.Ids[i];
                    var classification = group;
                    if (folder == "Dungeon")
                    {
                        classification = DungeonNames.Label(id);
                        if (classification != null) knownDomainTitles.Add(name);
                    }
                    if (page == nameof(PageAvatar) && int.TryParse(GameData.AvatarColors[id], out var stars) && stars > 0 && stars <= 5)
                        classification = new string('★', stars);
                    if (page == nameof(PageGiveWeapon))
                        classification = (id / 1000) switch
                        {
                            11 => UiText.Catalog.Sword,
                            12 => UiText.Catalog.Claymore,
                            13 => UiText.Catalog.Polearm,
                            14 => UiText.Catalog.Catalyst,
                            15 => UiText.Catalog.Bow,
                            _ => null
                        };
                    entries.Add(new Entry(this, form.Pages[page], folder, name, id.ToString(), classification));
                }
            }
            foreach (var type in GameData.Items) Add(nameof(PageGiveItem), "Item", type.Value, type.Key);
            // Keep the original entry order for global searches, categories and exact matches.
            var common = new Entry[FeaturedItems.Length];
            var positions = FeaturedItems.Select((id, index) => (id, index)).ToDictionary(p => p.id, p => p.index);
            var remaining = new List<Entry>(entries.Count);
            foreach (var item in entries)
            {
                if (positions.TryGetValue(item.Id, out int i) && common[i] == null) common[i] = item;
                else remaining.Add(item);
            }
            featuredOrder = common.Where(item => item != null).Concat(remaining).ToList();
            Add(nameof(PageAvatar), "Avatar", GameData.Avatars);
            Add(nameof(PageGiveWeapon), "Weapon", GameData.Weapons);
            Add(nameof(PageScene), "Scene", GameData.Scenes);
            Add(nameof(PageScene), "Dungeon", GameData.Dungeons);
            Add(nameof(PageScene), "Cutscene", GameData.CutScenes);
            Add(nameof(PageQuest), "Quest", GameData.Quests);
            Add(nameof(PageAchievement), "Achievement", GameData.Achievements);
            IndexCatalog();
        }

        private void OpenCatalog(string key, CatalogVisit visit = null)
        {
            ServerHint.Visibility = Visibility.Collapsed;
            PrepareCatalog();
            category = key;
            refreshSearchHistory?.Invoke();
            catalogTools.Children.Clear();
            if (key == nameof(PageAvatar)) catalogTools.Children.Add(avatarFilters);
            bool raw = key == nameof(PageScene);
            catalogLayout.Visibility = VisibleIf(!raw);
            Results.ItemTemplate = raw ? sceneLine : catalogLine;
            if (raw) UpdateTravelBar();
            if (key == nameof(PageQuest)) AddQuestFilters();
            if (key == nameof(PageGiveWeapon)) AddWeaponFilters();
            if (key == nameof(PageAchievement))
            {
                awaitingAchievement = false;
                AddAchievementToolbar();
            }
            // A new search starts fresh. Back from a build restores only the search that opened it.
            if (visit == null && !catalogVisits.TryGetValue(key ?? "", out visit)) visit = new CatalogVisit();
            scope = visit.Scope;
            subgroup = visit.Group;
            if (key == nameof(PageAvatar)) avatarFilters.Restore(visit.AvatarFilters);
            useCards = ShowCardsByDefault(key);
            UpdateFilterPrompt();
            restoringCatalog = true;
            try { Filter.Text = visit.Query ?? ""; }
            finally { restoringCatalog = false; }
            FilterResults(visit.Selection, visit);
            Filter.Focus();
            Filter.SelectAll();
        }

        private void UpdateFilterPrompt()
        {
            var fieldHint = category != null ? T("Filter") : UiText.Catalog.NameIDPinyinOrTool;
            if (category == nameof(PageScene) && sceneKind == "Dungeon")
                fieldHint = UiText.Catalog.EntranceStageOrDomainID;
            TextField.SetHint(Filter, fieldHint);
            AutomationProperties.SetName(Filter, fieldHint);
            Filter.ToolTip = fieldHint + "    ·    Ctrl+C   ID    ·    Ctrl+Enter   " +
                UiText.Common.AddToQueue;
        }

        private void FilterResults(Entry previous = null, CatalogVisit visit = null, bool keepDetails = false)
        {
            pendingVisit = null;
            string input = Filter.Text.Trim();
            var query = IdQuery.Normalize(input);
            var list = category == nameof(PageGiveItem) && query.Length == 0 && subgroup == null && scope == 0
                ? featuredOrder : entries.Where(it => category == null || it.Page.Name == category);
            if (category == nameof(PageScene))
            {
                list = list.Where(ShowSceneEntry);
                if (sceneKind == "Scene" && query.Length == 0 && scope == 0)
                    list = list.OrderByDescending(it => it.Id == "3");
            }
            if (category == null || (category == nameof(PageScene) && sceneKind == "Dungeon"))
            {
                if (category == null) list = list.Where(ShowGlobalEntry);
                int space = query.IndexOf(' ');
                string prefix = space < 0 ? query : query.Substring(0, space);
                // Preserve exact localized names such as "Domain of Mastery: ...".
                if ((space < 0 || query.Substring(space + 1).TrimStart().All(char.IsDigit)) &&
                    prefix.ToLowerInvariant() is "秘境" or "祕境" or "domain" or "domains" or
                        "dungeon" or "dungeons" or "подземелье" or "подземелья")
                {
                    list = list.Where(e => e.Kind == "Dungeon");
                    query = space < 0 ? "" : query.Substring(space + 1).TrimStart();
                }
            }
            if (category == null || category == nameof(PageQuest)) list = list.Where(ShowQuestEntry);
            if (category == nameof(PageGiveWeapon) && weaponQuality != 0)
                list = list.Where(e => e.WeaponQuality == weaponQuality);
            if (HasAvatarFilters)
                list = list.Where(e => int.TryParse(e.Id, out int id) && avatarFilters.Matches(id));
            if (subgroup != null) list = list.Where(it => (category == null ? it.Category : it.Group) == subgroup);
            if (scope == 1) list = list.Where(it => catalogPrefs.Pinned.Contains(it.Key));
            if (scope == 2)
            {
                var recent = new HashSet<string>(catalogPrefs.Recent);
                list = list.Where(it => recent.Contains(it.Key)).OrderBy(it => catalogPrefs.Recent.IndexOf(it.Key));
            }
            bool numeric = query.Length > 0 && query.All(char.IsDigit);
            string avatar = numeric ? AvatarAlias(query) : null;
            bool exact = numeric && (avatar != null || !input.All(char.IsDigit));
            if (exact)
            {
                // An explicit label (ID, #, "Domain 1") identifies one number.
                // Never turn a full avatar ID into a grant for the same-numbered item.
                list = list.Where(e => e.Id == query || e.Kind == "Avatar" && e.Id == avatar)
                    .OrderByDescending(e => category == null && e.Kind is "Avatar" or "Weapon");
            }
            else if (query.Length > 0)
                list = Matches(list, query);
            // A review includes selections made under other filters. Restore those filters on exit.
            if (ReviewingMarks) list = markedAchievements;
            Filter.IsEnabled = !ReviewingMarks;
            foreach (var button in scopes) button.IsEnabled = !ReviewingMarks;
            var source = list.ToList();
            AddFeatureMatch(source);
            int anchor = visit?.FirstVisible == null ? -1 : source.IndexOf(visit.FirstVisible);
            restoringCatalog = true;
            try
            {
                Results.ItemsSource = source;
                if (category == nameof(PageAchievement)) UpdateMarks();
                catalogCounter.Text = source.Count.ToString("N0");
                UpdateCatalogView();
                if (category == nameof(PageAchievement) && awaitingAchievement) Results.SelectedIndex = -1;
                else if (source.Count > 0)
                {
                    int restored = previous == null ? -1 : source.IndexOf(previous);
                    // Plain digits can still narrow the list. A partial ID never
                    // arms an unrelated row for Enter or Ctrl+Enter.
                    bool partial = numeric && !exact && !ReviewingMarks && source[0] is not Feature &&
                        source[0].Id != query;
                    // A filter can hide a character whose action was "skills only". Do not
                    // silently arm a different character's default grant in its place.
                    bool choosingAvatar = HasAvatarFilters && query.Length == 0;
                    Results.SelectedIndex = restored >= 0 ? restored : partial || choosingAvatar ? -1 : 0;
                    // Replacing ItemsSource can retain a deep scroll offset. Queue a
                    // reset on the viewport instead of forcing row layout during input.
                    if (anchor < 0 || Results.SelectedItem != visit.Selection)
                    {
                        if (Results.SelectedIndex <= 0) Viewport(useCards ? cards : Results)?.ScrollToTop();
                        else ScrollToEntry();
                    }
                }
            }
            finally { restoringCatalog = false; }
            if (!keepDetails || selectedEntry == null || selectedEntry != Results.SelectedItem) ShowSelection();
            if (visit != null && selectedEntry == visit.Selection && source.Count != 0)
                RestoreCatalogPosition(visit, source, anchor);
        }

        private readonly DockPanel inspectorLayout = new();
        private readonly StackPanel catalogIdentity = new();
        private readonly TextBlock actionGuidance = new()
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0,0,0,6)
        };

        internal ArtifactBuild BasicArtifactDraft { get; set; }

        private void RefreshGrantCapabilities()
        {
            // Global search can cover an open editor during startup reconnection.
            if (studio is ArtifactStudio artifacts) artifacts.RefreshCapabilities();
            if (current == null && CatalogView.Visibility == Visibility.Visible &&
                selectedEntry?.Page is PageGiveItem or PageGiveWeapon or PageAvatar)
                ShowSelection();
        }

        private bool shenSkillsOnly;

        private void ShowSelection()
        {
            inspectorLayout.VerticalAlignment = VerticalAlignment.Stretch;
            actionGuidance.Text = UiText.Catalog.PrepareHereThenClickRunBelow;
            Parameters.Children.Clear();
            ShowAvatarScope(AvatarScope.Selected);
            shenSkillsOnly = false;
            sceneCoordinateAction = null;
            Generate.Content = T("Make");
            Generate.Visibility = Visibility.Visible;
            Generate.ToolTip = GameActions.ActionHint;
            fields.Clear();
            var item = Results.SelectedItem as Entry;
            CatalogDetails.ScrollToTop();

            bool changed = item != null && selectedEntry != item;
            if (selectedEntry != null) selectedEntry.IsSelected = false;
            selectedEntry = item;
            if (item != null) item.IsSelected = true;
            SelectionType.IsHitTestVisible = item != null && item is not Feature;
            if (item is Feature feature)
            {
                ShowFeature(feature);
                return;
            }
            catalogPin.Visibility = VisibleIf(item != null);
            catalogArt.Visibility = VisibleIf(item != null);
            UpdatePin();
            UpdateArt();
            Generate.IsEnabled = item != null;
            // Mirror both catalog templates. Quest rows lead with the objective,
            // achievement rows with the title. Plain entries already have a type above.
            SelectionName.Text = item?.Primary ?? T("NoResults");
            catalogObjective.Text = item?.Objective.Length > 0 ? item.Secondary : "";
            if (item?.Kind == "Avatar")
            {
                string full = IdQuery.Normalize(Filter.Text.Trim());
                if (AvatarAlias(full) == item.Id)
                    catalogObjective.Text = UiText.Catalog.FullAvatarID + " " + full;
            }
            catalogObjective.Visibility = VisibleIf(!string.IsNullOrWhiteSpace(catalogObjective.Text));
            SelectionName.ToolTip = item?.Name;
            SelectionType.Text = item == null ? "" : $"{(category != null && item.Group != null && item.Kind != "Dungeon" ? item.Group : item.Detail)}   ·   ID {item.Id}";
            if (item?.WeaponQuality > 0) SelectionType.Text = $"{item.Group}  {item.QualityLabel}  ·  ID {item.Id}";
            if (changed && category is nameof(PageGiveItem) or nameof(PageGiveWeapon) or nameof(PageQuest) or nameof(PageAchievement))
            {
                var now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (now - lastCatalogChange > System.Diagnostics.Stopwatch.Frequency / 4)
                    Motion.Enter((FrameworkElement)SelectionName.Parent, 3);
                lastCatalogChange = now;
            }
            if (item == null)
            {
                if (HasAvatarFilters && string.IsNullOrWhiteSpace(Filter.Text) && Results.Items.Count != 0)
                {
                    SelectionName.Text = UiText.Builds.ChooseACharacter;
                    Generate.Visibility = Visibility.Collapsed;
                    return;
                }
                if (category == nameof(PageAchievement) && awaitingAchievement && Results.Items.Count != 0)
                {
                    SelectionName.Text = UiText.Catalog.ChooseAnAchievement;
                    catalogObjective.Text = UiText.Catalog.SelectOneOrCheckSeveral;
                    catalogObjective.Visibility = Visibility.Visible;
                    Generate.Visibility = Visibility.Collapsed;
                    AddAchievementTools((PageAchievement)form.Pages[category]);
                    return;
                }
                if (category != nameof(PageAchievement) || markedAchievements.Count == 0)
                {
                    ShowSearchHelp();
                    if (category == nameof(PageScene)) AddSceneTools((PageScene)form.Pages[category], null);
                    return;
                }
                item = markedAchievements[0];
                SelectionName.Text = markedCount.Text;
            }
            var defaults = new Dictionary<string, int>();
            void Field(string key, int min, int max, int initial, Panel host = null)
            {
                var controls = (host ?? Parameters).Children;
                var id = (item.Key, key);
                string title = key == "Progress" ? achievements.GetString("BtnProgress.Text") : T(key);
                var label = new TextBlock { Text = FieldHint(key, title, min, max), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,10,0,5) };
                if (item.Page is PageGiveWeapon) label.Margin = new Thickness(0,6,0,3);
                label.SetResourceReference(ForegroundProperty, "Subtle");
                controls.Add(label);
                defaults[key] = initial;
                // Keep unfinished edits attached to their own item. Only completed
                // selections set defaults for other entries in this category.
                int suggested = RememberField(item, key) && usedInputs.TryGetValue((Family, item.Kind, key), out var used)
                    && used >= min && used <= max && !AutoExecute ? used : initial;
                var input = new TextBox { Text = catalogInputs.TryGetValue(id, out var value) ? value : suggested.ToString(), Height = 35, TextAlignment = TextAlignment.Center };
                AutomationProperties.SetName(input, title);
                input.TextChanged += (_, _) =>
                {
                    catalogInputs[id] = input.Text;
                    if (key == "Amount" && selectedEntry == item)
                    {
                        RefreshAction(item);
                        RefreshCatalogQuickHint();
                    }
                };
                fields.Add(key, (input, min, max));
                var warning = RangeWarning(input, min, max);
                var row = new DockPanel();
                foreach (int step in new[] { -1, 1 })
                {
                    var adjust = new Button { Content = step < 0 ? "−" : "+", Width = 36, FontSize = 16, Padding = new Thickness(0) };
                    AutomationProperties.SetName(adjust, $"{title}  {adjust.Content} 1");
                    adjust.SetResourceReference(BackgroundProperty, "Paper");
                    adjust.Click += (_, _) =>
                    {
                        long n = int.TryParse(input.Text, out var currentValue) ? currentValue : initial;
                        input.Text = Math.Max(min, Math.Min(max, n + step)).ToString();
                    };
                    DockPanel.SetDock(adjust, step < 0 ? Dock.Left : Dock.Right);
                    row.Children.Add(adjust);
                }
                input.Margin = new Thickness(5,0,5,0);
                row.Children.Add(input);
                bool compactAmount = item.Page is PageGiveWeapon && key == "Amount";
                if (compactAmount)
                {
                    // Leave room for the level and refinement presets on smaller windows.
                    controls.Remove(label);
                    label.VerticalAlignment = VerticalAlignment.Center;
                    label.Text = title;
                    label.ToolTip = FieldHint(key, title, min, max);
                    label.MaxWidth = 98;
                    label.Margin = new Thickness(0,0,6,0);
                    var inline = new DockPanel { Margin = new Thickness(0,6,0,0) };
                    inline.Children.Add(label);
                    inline.Children.Add(row);
                    controls.Add(inline);
                }
                if (key == "Level" && item.Page is PageGiveItem)
                {
                    // Most items only need a quantity. Keep a changed or invalid level visible on return.
                    controls.Remove(label);
                    var level = new Expander
                    {
                        Header = label, Content = new StackPanel { Children = { row, warning } },
                        IsExpanded = input.Text != initial.ToString(),
                        Margin = new Thickness(0,6,0,0)
                    };
                    label.Margin = new Thickness(0,2,0,4);
                    row.IsEnabledChanged += (_, _) => level.Visibility = VisibleIf(row.IsEnabled);
                    var defaultLabel = label.Text;
                    void UpdateLevelCaption() => label.Text = level.IsExpanded || input.Text == initial.ToString()
                        ? defaultLabel : title + "   ·   " + input.Text;
                    level.Collapsed += (_, _) => UpdateLevelCaption();
                    level.Expanded += (_, _) => UpdateLevelCaption();
                    input.TextChanged += (_, _) => UpdateLevelCaption();
                    input.Tag = level;
                    controls.Add(level);
                    return;
                }
                if (!compactAmount) controls.Add(row);
                controls.Add(warning);
                if (key == "Progress")
                {
                    input.IsEnabledChanged += (_, _) => label.Visibility = row.Visibility = VisibleIf(input.IsEnabled);
                    return;
                }
                int[] presets = key switch
                {
                    "Amount" when item.Id == "201" => new[] { 1, 160, 1600, 16000 },
                    "Amount" when item.Id == "202" && max >= 100000 => new[] { 1, 1000, 10000, 100000 },
                    "Amount" when item.Page is PageGiveItem && item.Id is "223" or "224" => new[] { 1, 10, 90, 180 },
                    "Amount" when max == 100 => new[] { 1, 5, 10, 100 },
                    "Amount" => new[] { 1, 10, 100, 999 },
                    "Level" when max == 90 => new[] { 1, 70, 80, 90 },
                    "Constellation" => new[] { 0, 1, 2, 6 },
                    "Refine" => new[] { 1, 2, 3, 4, 5 },
                    "Skill" => new[] { 1, 6, 8, 9, 10 },
                    _ => Array.Empty<int>()
                };
                if (presets.Length == 0) return;
                var choices = new UniformGrid { Rows = 1, Margin = new Thickness(-2,4,-2,0) };
                foreach (int amount in presets)
                {
                    var caption = key == "Amount" && item.Id == "201" ? WishAmount(amount) : amount.ToString();
                    var preset = new Button
                    {
                        Content = new Viewbox { StretchDirection = StretchDirection.DownOnly,
                            Child = new TextBlock { Text = caption, TextAlignment = TextAlignment.Center, FontSize = 12.5 } },
                        ToolTip = caption, MinHeight = 27, Padding = new Thickness(2,4,2,4), Margin = new Thickness(2,0,2,0)
                    };
                    AutomationProperties.SetName(preset, $"{title}  {caption}");
                    void HighlightPreset()
                    {
                        bool active = input.Text == amount.ToString();
                        preset.SetResourceReference(BackgroundProperty, active ? "Selection" : "Paper");
                        preset.SetResourceReference(ForegroundProperty, active ? "Accent" : "Ink");
                        preset.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                    HighlightPreset();
                    input.TextChanged += (_, _) => HighlightPreset();
                    preset.Click += (_, _) => input.Text = amount.ToString();
                    choices.Children.Add(preset);
                }
                controls.Add(choices);
            }

            void Options(params string[] labels)
            {
                operation = item.Page is PageQuest ? questChoice.Action :
                    category == nameof(PageAchievement) ? achievementAction : 0;
                for (int i = 0; i < labels.Length; ++i)
                {
                    var index = i;
                    var option = new RadioButton
                    {
                        Content = new TextBlock { Text = labels[i], TextWrapping = TextWrapping.Wrap }, IsChecked = i == operation,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 5)
                    };
                    option.SetResourceReference(ForegroundProperty, "Ink");
                    option.Checked += (_, _) =>
                    {
                        operation = index;
                        RefreshAction(item);
                        if (item.Page is PageQuest) questChoice = (item.Id, index);
                        if (category == nameof(PageAchievement)) achievementAction = index;
                        if (fields.TryGetValue("Progress", out var field)) field.Input.IsEnabled = index == 2;
                    };
                    Parameters.Children.Add(option);
                }
            }

            if (IsShen && (item.Page is PageAchievement || item.Kind == "Cutscene" ||
                item.Page is PageGiveItem && (!int.TryParse(item.Id, out int itemId) ||
                ShenActions.Build(new GameOperation { Kind = OperationKind.Item, Id = itemId }, ShenUid).Length == 0)))
            {
                Generate.IsEnabled = false;
                Generate.Visibility = Visibility.Collapsed;
                catalogObjective.Text = item.Page is PageGiveItem ? UiText.Catalog.UseEquipmentOrCharacterPage : UnsupportedAction;
                catalogObjective.Visibility = Visibility.Visible;
                return;
            }

            if (item.Page is PageQuest)
            {
                // A refresh of the same quest preserves intent. A different ID must never
                // inherit a completion action, even when both entries share a title.
                if (questChoice.Id != item.Id) questChoice = (item.Id, 0);
                Options(GameActions.Quest(0), GameActions.Quest(1), GameActions.Quest(2));
                AddQuestTools(item);
                if (category == nameof(PageQuest)) AddRelatedQuests(item);
            }
            else if (item.Page is PageAchievement)
            {
                Options(GameActions.Achievement(0), GameActions.Achievement(1), GameActions.Achievement(2));
                Field("Progress", 0, int.MaxValue, 10);
                fields["Progress"].Input.IsEnabled = operation == 2;
                if (category != null) AddAchievementTools((PageAchievement)item.Page);
            }
            else if (item.Page is PageGiveItem)
            {
                Field("Amount", 1, 1000000, 1);
                if (Capabilities.UsesOpenCommand)
                {
                    Field("Level", 1, 21, 1);
                    if (category != null) AddItemTools((PageGiveItem)item.Page);
                }
                else actionGuidance.Text = UiText.Catalog.DirectItemOnly;
            }
            else if (item.Page is PageGiveWeapon)
            {
                Field("Amount", 1, 100, 1);
                if (Capabilities.WeaponUpgrades)
                {
                    Field("Level", 1, 90, 90);
                    Field("Refine", 1, 5, 5);
                    if (category != null && Capabilities.UsesOpenCommand) AddAllWeapons();
                }
                else actionGuidance.Text = UiText.Catalog.InitialLevelAndRefinement;
            }
            else if (item.Page is PageAvatar)
            {
                void GrantFields(Panel host = null)
                {
                    Field("Level", 1, 90, 90, host);
                    Field("Constellation", 0, 6, 6, host);
                }
                if (IsShen && Capabilities.AvatarSkills)
                {
                    var owned = new CheckBox
                    {
                        Content = UiText.Catalog.OwnedSkillsOnly,
                        Margin = new Thickness(0, 6, 0, 4)
                    };
                    var grant = new StackPanel();
                    var talents = new StackPanel();
                    Parameters.Children.Add(owned);
                    Parameters.Children.Add(grant);
                    Parameters.Children.Add(talents);
                    GrantFields(grant);
                    Field("Skill", 0, 10, 10, talents);
                    owned.Click += (_, _) =>
                    {
                        shenSkillsOnly = owned.IsChecked == true;
                        grant.IsEnabled = !shenSkillsOnly;
                        grant.Visibility = VisibleIf(!shenSkillsOnly);
                        // Zero skips the optional talent command when granting a new avatar.
                        talents.Children.Clear();
                        fields.Remove("Skill");
                        Field("Skill", shenSkillsOnly ? 1 : 0, 10, 10, talents);
                        RefreshAction(item);
                        RefreshCatalogQuickHint();
                    };
                }
                else
                {
                    GrantFields();
                    if (Capabilities.AvatarSkills) Field("Skill", 0, 16, 10);
                    else actionGuidance.Text = UiText.Catalog.NewAvatarsOnlyLevelAndConstellationsAre;
                }
                if (Capabilities.AvatarSkills || Capabilities.BasicLoadouts)
                {
                    var outfit = new Button
                    {
                        Content = UiText.Catalog.CharacterLoadouts,
                        Margin = new Thickness(0, 4, 0, 0), Padding = new Thickness(5,7,5,7)
                    };
                    outfit.SetResourceReference(BackgroundProperty, "Selection");
                    outfit.Click += (_, _) => OpenLoadout(int.Parse(item.Id));
                    Parameters.Children.Insert(0, outfit);
                    if (category != null && Capabilities.UsesOpenCommand) AddAvatarTools((PageAvatar)item.Page, outfit);
                }
            }
            else if (item.Page is PageScene scene)
            {
                if (item.Kind == "Dungeon") ShowDomainContext(item);
                if (category != null) AddSceneTools(scene, item);
            }
            if (defaults.Keys.Any(k => RememberField(item, k)))
            {
                var reset = ToolButton(Parameters, UiText.Commands.RestoreDefaults);
                void RefreshReset() => reset.Visibility = VisibleIf(fields.Any(kv =>
                    defaults.TryGetValue(kv.Key, out int value) && kv.Value.Input.Text != value.ToString()));
                foreach (var field in fields.Values) field.Input.TextChanged += (_, _) => RefreshReset();
                reset.Click += (_, _) =>
                {
                    foreach (var pair in defaults)
                    {
                        usedInputs.Remove((Family, item.Kind, pair.Key));
                        if (fields.TryGetValue(pair.Key, out var field)) field.Input.Text = pair.Value.ToString();
                        catalogInputs.Remove((item.Key, pair.Key));
                    }
                    RefreshReset();
                };
                RefreshReset();
            }
            RefreshAction(item);
            RefreshCatalogQuickHint();
        }

        private void MakeCommand()
        {
            if (!Generate.IsEnabled) return;
            if (category == nameof(PageAchievement) && (current is not PageAchievement || awaitingAchievement)) return;
            if (category == nameof(PageScene) && sceneCoordinateAction != null)
            {
                sceneCoordinateAction();
                return;
            }
            var item = Results.SelectedItem as Entry;
            if (category == nameof(PageAchievement) && markedAchievements.Count != 0) item = markedAchievements[0];
            if (item == null || !int.TryParse(item.Id, out var id)) return;
            if (Capabilities.UsesOpenCommand && item.Page is PageAvatar avatar && category != null && UseAvatarTools(avatar)) return;
            foreach (var field in fields.Values)
            {
                if (!field.Input.IsEnabled) continue;
                if (int.TryParse(field.Input.Text, out var n) && n >= field.Min && n <= field.Max) continue;
                if (field.Input.Tag is Expander expander)
                {
                    // The content might not yet have a visual parent on first expansion.
                    expander.IsExpanded = true;
                    expander.UpdateLayout();
                }
                field.Input.Focus();
                field.Input.BringIntoView();
                field.Input.SelectAll();
                Notify($"{T("Limits")}  ({field.Min} – {field.Max})");
                return;
            }
            int Value(string name) => fields.TryGetValue(name, out var field) ? int.Parse(field.Input.Text) : 0;
            if (!AutoExecute && !shenSkillsOnly && !(item.Page is PageGiveWeapon && allWeapons))
                foreach (var pair in fields)
                    if (RememberField(item, pair.Key) && pair.Value.Input.IsEnabled)
                        usedInputs[(Family, item.Kind, pair.Key)] = Value(pair.Key);
            RememberSearch(item);
            catalogPrefs.Record(item.Key);
            if (item.Page is PageGiveItem items)
            {
                if (Capabilities.UsesOpenCommand && category != null && UseItemTools(items, id, Value("Amount"), Value("Level"))) return;
                PrepareAction(new GameOperation { Kind = OperationKind.Item, Id = id, Count = Value("Amount"),
                    Level = Capabilities.UsesOpenCommand ? Value("Level") : 1 });
            }
            else if (item.Page is PageGiveWeapon weapon)
            {
                if (Capabilities.UsesOpenCommand && category != null && allWeapons) weapon.GiveAll(Value("Amount"), Value("Level"), Value("Refine"));
                else PrepareAction(new GameOperation { Kind = OperationKind.Weapon, Id = id, Count = Value("Amount"),
                    Level = Capabilities.WeaponUpgrades ? Value("Level") : 1,
                    Refinement = Capabilities.WeaponUpgrades ? Value("Refine") : 1 });
            }
            else if (item.Page is PageAvatar && shenSkillsOnly)
            {
                PrepareAction(new GameOperation { Kind = OperationKind.AvatarSkills, Id = id, Skill = Value("Skill") });
            }
            else if (item.Page is PageAvatar)
                PrepareAction(new GameOperation { Kind = OperationKind.Avatar, Id = id, Level = Value("Level"),
                    Constellation = Value("Constellation"), Skill = Capabilities.AvatarSkills ? Value("Skill") : 0 });
            else if (item.Page is PageScene)
                PrepareAction(new GameOperation { Id = id, Kind = item.Kind switch
                {
                    "Scene" => OperationKind.Scene, "Dungeon" => OperationKind.Dungeon, _ => OperationKind.Cutscene
                }});
            else if (item.Page is PageQuest)
                PrepareAction(new GameOperation { Id = id, Kind = operation switch
                {
                    0 => OperationKind.QuestAdd, 1 => OperationKind.QuestFinish, _ => OperationKind.QuestBoth
                }});
            else if (item.Page is PageAchievement achievement)
            {
                string command = operation switch { 0 => "grant", 1 => "revoke", _ => "progress" };
                var ids = category != null && markedAchievements.Count > 0
                    ? markedAchievements.Select(entry => int.Parse(entry.Id)).ToArray() : new[] { id };
                achievement.GenerateAchievement(ids, "/achievement " + command,
                    operation == 2 ? Value("Progress").ToString() : "");
            }
        }
    }
}
