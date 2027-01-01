// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private readonly List<BasePage> visiblePages = new();
        private readonly List<BasePage> visits = new();
        private readonly Dictionary<BasePage, Button> links = new();
        private readonly List<string> pins = Settings.Default.JournalPins.Split(',').Select(k => k == "PageLandmarks" ? nameof(PageScene) : k).Where(k => k.Length > 0).Distinct().ToList();
        private readonly HashSet<string> folded = new(Settings.Default.FoldedGroups.Split(','));
        private bool Compact => Settings.Default.CompactRail;
        private int Scene => Math.Max(0, Math.Min(Scenes.Length - 1, Settings.Default.JournalScene));
        private static readonly (string File, string Label)[] Scenes =
            { ("Starfall", "Stars"), ("Dawn", "Dawn"), ("Ember", "Ember") };
        private static readonly string[] Sections = { "Gear", "World", "Connect", "Macros", "Admin" };

        private static int Group(BasePage p) => p switch
        {
            PageHome => -1,
            PageGiveItem or PageAvatar or PageTeams or PageGiveWeapon or PageGiveArtifact or PageSetProp => 0,
            PageScene or PageSceneTag or PageWeather or PageSpawn or PageQuest or PageAchievement => 1,
            PageOpenCommand or PageProxy => 2,
            PageCustomCommands or PageHotKey or PageTasks => 3,
            PageSettings or PageAbout => 5,
            _ => 4
        };

        private static string Icon(BasePage p) => Icons.TryGetValue(p.Name, out var icon) ? icon : "\uE90F";
        private static ImageBrush SceneBrush(int index) =>
            new(new BitmapImage(BuiltInImages.Background(Scenes[index].File))) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };

        private void SetupJournal()
        {
            StudioIcon.Attach(Dashboard);
            LabelIcon(ToggleRail, "Rail");
            ToggleRail.Click += (_, _) => SetCompact(!Compact);
            LabelIcon(Wallpaper, "Style");
            Wallpaper.Click += (_, _) => OpenAppearance();
            LabelIcon(Back, "Back");
            Back.Click += (_, _) => GoBack();
            PreviewMouseDown += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.XButton1 || visits.Count == 0) return;
                e.Handled = true;
                GoBack();
            };
            Pin.Click += (_, _) => TogglePin(current);
            EditHome.Content = WithIcon("\uE70F", T("EditHome"));
            EditHome.Click += (_, _) => CustomizeHome();
            QuickTitle.Text = "✧  " + T("Pins");
        }

        private void ApplyPalette(bool night)
        {
            string Pick(string blue, string jade, string plum) => Scene == 0 ? blue : Scene == 1 ? jade : plum;
            Resources["Rail"] = Paint(Pick("#18263E", "#143633", "#372336"));
            Resources["Paper"] = Paint(night ? Pick("#101B2F", "#102522", "#241923") : Pick("#F2F5FB", "#EFF6F1", "#FAF3F0"));
            Resources["Card"] = Paint(night ? Pick("#202F49", "#203B37", "#382834") : "#FFFFFF");
            Resources["Line"] = Paint(night ? Pick("#354761", "#36514A", "#59404C") : Pick("#DBE2EE", "#D7E6DF", "#EBDDDA"));
            Resources["Ink"] = Paint(night ? "#F4EDE0" : Pick("#21324B", "#163D36", "#422B3C"));
            Resources["Subtle"] = Paint(night ? "#B6C5D6" : Pick("#536783", "#4F6E64", "#745361"));
            Resources["Selection"] = Paint(night ? Pick("#405576", "#2E5A4D", "#674850") : Pick("#F8EBD3", "#D3EEE2", "#FBE1CA"));
            Resources["WarningText"] = Paint(night ? "#FFB5AA" : "#A43229");
            Resources["PortraitOutline"] = Paint(night ? "#86C7FF" : "#205398");
            Resources["Accent"] = Paint(night ? "#F2CD8F" : Pick("#365E98", "#15775F", "#A15039"));
            if (string.IsNullOrEmpty(Settings.Default.CoverPath)) Cover.Background = SceneBrush(Scene);
        }

        private void RecordVisit(BasePage page)
        {
            if (visits.LastOrDefault() != page) visits.Add(page);
            if (visits.Count > 40) visits.RemoveAt(0);
        }

        private void GoBack()
        {
            if (OnConnectionPage && connections?.InTool == true) { connections.CloseTool(); return; }
            if (DismissSignIn()) return;
            if (current is PageTeams && teamStudio?.CloseOverlay() == true) return;
            if (current == null && CatalogView.IsVisible && EditorSlot.Content is LoadoutPicker or LoadoutStudio)
            {
                EnterLoadout(EditorSlot.Content);
                return;
            }
            if (InLoadout && EditorSlot.Content is LoadoutStudio)
            {
                if (loadoutFromPicker)
                {
                    PickLoadoutCharacter();
                    return;
                }
                if (loadoutSearch != null)
                {
                    // Do not suspend the editor again when returning to the search results.
                    EditorSlot.Content = null;
                    ShowSearch(loadoutSearch);
                    loadoutSearch = null;
                    return;
                }
                // Character pages already have a history entry with their filters and scroll position.
            }
            if (current != null && visits.Count > 0) visits.RemoveAt(visits.Count - 1);
            form.SelectPage(visits.LastOrDefault() ?? form.Home);
        }

        internal IReadOnlyList<BasePage> NavigationPages => visiblePages;

        internal void PopulateNavigation(IEnumerable<BasePage> pages)
        {
            featureNames = null;
            visiblePages.Clear();
            visiblePages.AddRange(pages.OrderBy(Group));
            visits.RemoveAll(p => !visiblePages.Contains(p));
            RenderRail();
            RefreshCards();
        }

        private void RenderRail()
        {
            RailWidth.Width = new GridLength(Compact ? 70 : 202);
            Brand.Visibility = VisibleIf(!Compact);
            Classic.Content = Compact ? Symbol("\uE8AB") : WithIcon("\uE8AB", T("Classic"));
            Classic.ToolTip = T("Classic");
            Classic.HorizontalContentAlignment = Compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            Navigation.Children.Clear();
            UtilityNav.Children.Clear();
            links.Clear();
            loadoutLink = null;
            if (Compact)
            {
                foreach (var page in visiblePages) AddLink(page, Group(page) == 5 ? UtilityNav : Navigation);
            }
            else
            {
                foreach (var page in visiblePages.Where(p => p is PageHome)) AddLink(page, Navigation);
                for (int i = 0; i < Sections.Length; i++)
                {
                    int group = i;
                    var pages = visiblePages.Where(p => Group(p) == group).ToArray();
                    if (pages.Length == 0) continue;
                    var key = i.ToString();
                    var header = new DockPanel();
                    var arrow = Symbol("\uE76C", 10);
                    Motion.Turn(arrow, folded.Contains(key) ? 0 : 90);
                    DockPanel.SetDock(arrow, Dock.Right);
                    header.Children.Add(arrow);
                    header.Children.Add(new TextBlock { Text = T(Sections[i]), FontSize = 12, FontWeight = FontWeights.SemiBold });
                    var button = new Button
                    {
                        Content = header, Foreground = Paint("#E5C892"), Padding = new Thickness(11,7,12,6),
                        HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0,6,0,1)
                    };
                    var body = new StackPanel { Visibility = VisibleIf(!folded.Contains(key)) };
                    button.Click += (_, _) =>
                    {
                        if (!folded.Remove(key)) folded.Add(key);
                        body.Visibility = VisibleIf(!folded.Contains(key));
                        Motion.Turn(arrow, folded.Contains(key) ? 0 : 90);
                        if (body.Visibility == Visibility.Visible) Motion.Enter(body, -5);
                        Settings.Default.FoldedGroups = string.Join(",", folded);
                    };
                    Navigation.Children.Add(button);
                    Navigation.Children.Add(body);
                    foreach (var page in pages) AddLink(page, body);
                }
                foreach (var page in visiblePages.Where(p => Group(p) == 5)) AddLink(page, UtilityNav);
            }
            Highlight();
        }

        private Button loadoutLink;

        private string PageCaption(BasePage page) => page switch
        {
            PageScene => UiText.Travel.Title,
            PageOpenCommand => ConnectionCenter.Caption,
            PageWeather when !IsShen || HasShen(ShenUsage.Clock) => WeatherStudio.Caption,
            _ => page.Text
        };

        private void SetLinkCaption(BasePage page, Button button)
        {
            string caption = PageCaption(page);
            button.Content = Compact ? Symbol(Icon(page)) : WithIcon(Icon(page), caption);
            button.ToolTip = caption;
            AutomationProperties.SetName(button, caption);
        }

        private void AddLink(BasePage page, StackPanel body)
        {
            var button = new Button
            {
                HorizontalContentAlignment = Compact ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
                Height = 34, Padding = new Thickness(Compact ? 3 : 13, 0, 9, 0)
            };
            SetLinkCaption(page, button);
            button.Click += (_, _) => form.SelectPage(page);
            if (!(page is PageHome))
            {
                button.ContextMenuOpening += (_, _) =>
                {
                    ((MenuItem)button.ContextMenu.Items[0]).Header = T(pins.Contains(page.Name) ? "Unpin" : "Pin");
                };
                var item = new MenuItem();
                item.Click += (_, _) => TogglePin(page);
                button.ContextMenu = new ContextMenu();
                button.ContextMenu.Items.Add(item);
            }
            links[page] = button;
            body.Children.Add(button);
            if (page is PageAvatar)
            {
                var loadout = loadoutLink = new Button
                {
                    Content = Compact ? Symbol("\uE8A5") : WithIcon("\uE8A5", LoadoutEntry),
                    HorizontalContentAlignment = button.HorizontalContentAlignment,
                    ToolTip = LoadoutStudio.Caption, Height = button.Height, Padding = button.Padding,
                    Foreground = Paint("#DFE8F4")
                };
                AutomationProperties.SetName(loadout, LoadoutEntry);
                loadout.Click += (_, _) => PickLoadoutCharacter();
                body.Children.Add(loadout);
            }
        }

        private void Highlight()
        {
            if (SignIn.IsVisible) DismissSignIn();
            if (current != null && !Compact && folded.Remove(Group(current).ToString()))
            {
                Settings.Default.FoldedGroups = string.Join(",", folded);
                RenderRail();
                return;
            }
            foreach (var link in links)
            {
                bool active = link.Key == current;
                link.Value.Foreground = Paint(active ? "#18263E" : "#DFE8F4");
                link.Value.Background = active ? Paint("#F5DDAE") : Brushes.Transparent;
                link.Value.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                if (active) link.Value.BringIntoView();
            }
            if (loadoutLink != null)
            {
                bool active = current == null && InLoadout;
                loadoutLink.Foreground = Paint(active ? "#18263E" : "#DFE8F4");
                loadoutLink.Background = active ? Paint("#F5DDAE") : Brushes.Transparent;
                loadoutLink.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
            Back.Visibility = VisibleIf(current == null || visits.Count > 1);
            Pin.Visibility = VisibleIf(current != null && current != form.Home && visiblePages.Contains(current));
            bool pinned = current != null && pins.Contains(current.Name);
            Pin.Content = pinned ? "\uE735" : "\uE734";
            LabelIcon(Pin, pinned ? "Unpin" : "Pin");
        }

        private void TogglePin(BasePage page)
        {
            if (page == null || page == form.Home) return;
            if (!pins.Remove(page.Name)) pins.Add(page.Name);
            Settings.Default.JournalPins = string.Join(",", pins);
            Highlight();
            RefreshCards();
        }

        private bool? cardsForShen;

        // Pins and navigation changes rebuild immediately. A server change can happen away from Home.
        private void RefreshCardMode()
        {
            if (cardsForShen != IsShen) RefreshCards();
        }

        private void RefreshCards()
        {
            Launchers.Children.Clear();
            foreach (string name in pins)
            {
                if (!form.Pages.TryGetValue(name, out var page) || !visiblePages.Contains(page)) continue;
                Launchers.Children.Add(Card(PageCaption(page), null, () => form.SelectPage(page), page));
            }
            if (Launchers.Children.Count == 0)
                Launchers.Children.Add(Card(T("Pin"), "Journal", CustomizeHome, null));
            cardsForShen = IsShen;
            ArrangeLaunchers();
        }

        private void ArrangeLaunchers()
        {
            int count = Launchers.Children.Count;
            int columns = Dashboard.ActualWidth >= 810 ? 4 : 2;
            Launchers.Columns = count == 3 && Dashboard.ActualWidth >= 650 ? 3 : Math.Min(count, columns);
        }

        private IEnumerable<(string Title, string Art)> EditorShortcuts() =>
            form.Home.EditorTitles.Zip(new[] { "Wish", "Market", "Loot", "Calendar", "Lens" },
                (title, art) => (title, art));

        private void BuildTools()
        {
            foreach (var (title, icon) in EditorShortcuts())
                Editors.Children.Add(Card(title, icon, () => OpenTool(title, icon), null));
            Editors.Children.Add(Card(form.Pages[nameof(PageSettings)].Text, "Gears", () => form.NavigateTo<PageSettings>(), null));
        }

        private static string HomeIcon(BasePage page, string art) => page switch
        {
            PageGiveItem => "Item/201",
            PageAvatar => "Avatar/1007",
            PageGiveArtifact => "Artifact/73540",
            PageGiveWeapon => "Weapon/11502",
            PageSetProp => "Item/104003",
            PageSpawn => "Monster/20010301",
            PageScene => "Item/108",
            PageTeams => "Avatar/1005",
            PageSceneTag => "Item/117",
            PageQuest => "Item/150",
            PageAchievement => "Item/104319",
            PageWeather => "Item/152",
            PageOpenCommand => "Item/153",
            PageProxy => "Item/128",
            PageHotKey => "Item/107",
            PageCustomCommands => "Item/144",
            PageTasks => "Artifact/73550",
            PageManagement => "Item/135",
            PageMail => "Item/104001",
            PageSettings => "Item/126",
            PageAbout => "Item/221",
            _ => art switch
            {
                "Wish" => "Item/223",
                "Market" => "Item/202",
                "Loot" => "Item/148",
                "Calendar" => "Item/118",
                "Lens" => "Item/101104",
                "Gears" => "Item/126",
                _ => "Item/143"
            }
        };

        private Button Card(string title, string art, Action action, BasePage page)
        {
            var row = new DockPanel();
            bool large = page != null;
            var key = HomeIcon(page, art);
            int size = large ? 48 : 38;
            var image = new StudioIcon { IconKey = key, Width = size, Height = size };
            double radius = size / 2d;
            image.Clip = new EllipseGeometry(new Point(radius, radius), radius, radius);
            var badge = new Border
            {
                Child = image, CornerRadius = new CornerRadius(radius), VerticalAlignment = VerticalAlignment.Center
            };
            badge.SetResourceReference(Border.BackgroundProperty, "Paper");
            row.Children.Add(badge);
            var (caption, hint) = HomeAction(page, title, IsShen);
            if (hint == null)
            {
                var arrow = Symbol(large || art == "Gears" ? "\uE76C" : "\uE8A7", 11);
                arrow.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                DockPanel.SetDock(arrow, Dock.Right);
                row.Children.Add(arrow);
            }
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10,0,0,0) };
            copy.Children.Add(new TextBlock
            {
                Text = caption, TextWrapping = TextWrapping.Wrap, FontSize = large ? 15 : 14,
                FontWeight = large ? FontWeights.SemiBold : FontWeights.Normal
            });
            if (hint != null)
            {
                var sub = new TextBlock { Text = hint, FontSize = 12, Margin = new Thickness(0,4,0,0), TextWrapping = TextWrapping.Wrap };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                copy.Children.Add(sub);
            }
            row.Children.Add(copy);
            var card = new Button
            {
                Content = row, Tag = page, ToolTip = title, Padding = new Thickness(10,3,9,3),
                MinHeight = large ? 86 : 61, Margin = new Thickness(6,4,6,4), HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            card.SetResourceReference(Control.BackgroundProperty, "Card");
            card.SetResourceReference(Control.BorderBrushProperty, "Line");
            AutomationProperties.SetName(card, caption);
            card.Click += (_, _) => action();
            return card;
        }

        private StackPanel OpenPanel(Button anchor, string heading)
        {
            var content = new StackPanel { Width = 372 };
            var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = false };
            // A logical parent lets popups inherit the active palette and button templates.
            anchor.Tag = popup;
            var frame = new Border
            {
                Child = new ScrollViewer { Content = content, MaxHeight = Math.Min(490, ActualHeight * .62),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                BorderThickness = new Thickness(1), Padding = new Thickness(16), CornerRadius = new CornerRadius(14)
            };
            frame.Resources = Resources;
            TextElement.SetFontFamily(frame, FontFamily);
            TextElement.SetFontSize(frame, FontSize);
            frame.SetResourceReference(Border.BackgroundProperty, "Card");
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            frame.SetResourceReference(TextElement.ForegroundProperty, "Ink");
            popup.Child = frame;
            var top = new DockPanel();
            void Dismiss()
            {
                popup.IsOpen = false;
                if (anchor.IsVisible && anchor.IsEnabled) anchor.Focus();
            }
            string label = UiText.Common.Close;
            var close = new Button { Content = "×", FontSize = 17, Width = 30, Height = 30, Padding = new Thickness(0),
                ToolTip = label + "  ·  Esc" };
            AutomationProperties.SetName(close, label);
            AutomationProperties.SetAutomationId(close, "ClosePanel");
            close.Click += (_, _) => Dismiss();
            DockPanel.SetDock(close, Dock.Right);
            top.Children.Add(close);
            top.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeights.SemiBold, FontSize = 17, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(top);
            frame.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Dismiss();
            };
            popup.Closed += (_, _) =>
            {
                if (ReferenceEquals(anchor.Tag, popup)) anchor.Tag = null;
                frame.Resources = null;
            };
            popup.IsOpen = true;
            Motion.Enter(frame, -7);
            close.Focus();
            return content;
        }

        private void CustomizeHome() => CustomizeHome(EditHome);

        private void CustomizeHome(Button anchor)
        {
            var body = OpenPanel(anchor, T("Pins"));
            body.Children.Add(new TextBlock { Text = T("Shortcuts"), Margin = new Thickness(4,8,0,12), TextWrapping = TextWrapping.Wrap });
            var options = new UniformGrid { Columns = 2 };
            body.Children.Add(options);
            foreach (var page in visiblePages.Where(p => !(p is PageHome)))
            {
                var box = new CheckBox { Content = PageCaption(page), IsChecked = pins.Contains(page.Name),
                    Margin = new Thickness(5,6,0,6), VerticalContentAlignment = VerticalAlignment.Center };
                box.SetResourceReference(ForegroundProperty, "Ink");
                box.Click += (_, _) => TogglePin(page);
                options.Children.Add(box);
            }
            var reset = new Button { Content = T("RestorePins"), Margin = new Thickness(0,14,0,0) };
            reset.Click += (_, _) =>
            {
                pins.Clear();
                pins.AddRange(new[] { nameof(PageGiveItem), nameof(PageAvatar), nameof(PageGiveArtifact), nameof(PageGiveWeapon) });
                Settings.Default.JournalPins = string.Join(",", pins);
                RefreshCards();
                ((Popup)anchor.Tag).IsOpen = false;
            };
            body.Children.Add(reset);
        }

        private void OpenAppearance()
        {
            var body = OpenPanel(Wallpaper, T("Style"));
            body.Width = 330;
            var popup = (Popup)Wallpaper.Tag;
            void Close() => popup.IsOpen = false;
            AddAppearanceChoices(body, Close);
            body.Children.Add(CoverPicker(Close));
        }
    }
}
