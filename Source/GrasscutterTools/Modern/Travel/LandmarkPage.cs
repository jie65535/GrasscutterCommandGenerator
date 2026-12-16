// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private sealed class LandmarkPage : DockPanel
        {
            internal TextBox Search { get; set; }
            internal Action<string, Landmark> Reveal { get; set; }
        }

        private LandmarkPage landmarkPage;

        private void BrowseLandmarks(string kind = null, Landmark destination = null)
        {
            form.SelectPage(form.Pages[nameof(PageLandmarks)]);
            if (kind != null || destination != null) landmarkPage?.Reveal(kind ?? "", destination);
        }

        private FrameworkElement GetLandmarkPage()
        {
            // Preserve the player's filters, position in the list and selection between visits.
            try { return landmarkPage ??= CreateLandmarkPage(); }
            catch (Exception ex)
            {
                Logger.W(nameof(Workbench), "Cannot open community landmarks", ex);
                return new TextBlock { Text = UiText.Travel.CannotLoadLandmarks };
            }
        }

        private static string LandmarkGlyph(string kind) => kind switch
        {
            "viewpoint" => "\uE722", "waypoint" => "\uE707", "statue" => "\uE734",
            "domain" => "\uE80F", "special" => "\uE728", _ => "\uE80A"
        };

        private static DataTemplate LandmarkTemplate()
        {
            var row = new FrameworkElementFactory(typeof(DockPanel));
            row.SetBinding(ToolTipProperty, new Binding(nameof(Landmark.Hint)));
            var icon = new FrameworkElementFactory(typeof(TextBlock), "KindIcon");
            icon.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            icon.SetValue(TextBlock.FontSizeProperty, 18d);
            icon.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            icon.SetValue(MarginProperty, new Thickness(2,0,14,0));
            icon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            row.AppendChild(icon);
            var lines = new FrameworkElementFactory(typeof(StackPanel));
            var name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(Landmark.Name)));
            lines.AppendChild(name);
            var caption = new FrameworkElementFactory(typeof(TextBlock));
            caption.SetValue(TextBlock.FontSizeProperty, 12.5d);
            caption.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            caption.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            caption.SetBinding(TextBlock.TextProperty, new MultiBinding
            {
                StringFormat = "{0}  ·  #{1}  ·  {2}",
                Bindings = { new Binding(nameof(Landmark.KindTitle)), new Binding(nameof(Landmark.PointId)), new Binding(nameof(Landmark.SceneName)) }
            });
            lines.AppendChild(caption);
            row.AppendChild(lines);
            var template = new DataTemplate { VisualTree = row };
            foreach (var kind in LandmarkKinds)
                template.Triggers.Add(new DataTrigger
                {
                    Binding = new Binding(nameof(Landmark.Kind)), Value = kind,
                    Setters = { new Setter(TextBlock.TextProperty, LandmarkGlyph(kind), "KindIcon") }
                });
            template.Triggers.Add(new DataTrigger
            {
                Binding = new Binding(nameof(Landmark.Visited)), Value = true,
                Setters = { new Setter(TextBlock.TextProperty, "\uE73E", "KindIcon") }
            });
            return template;
        }

        private static readonly string[] LandmarkKinds = { "viewpoint", "waypoint", "statue", "domain", "special" };

        private LandmarkPage CreateLandmarkPage()
        {
            var places = ReadLandmarks();
            var body = new LandmarkPage();
            NameScope.SetNameScope(body, new NameScope());
            TControl Identify<TControl>(TControl control, string id, string title = null) where TControl : FrameworkElement
            {
                body.RegisterName("Landmark" + id, control);
                AutomationProperties.SetAutomationId(control, "Landmark" + id);
                if (title != null) AutomationProperties.SetName(control, title);
                return control;
            }
            TextBlock Label(string text, double size = 13, string color = "Subtle")
            {
                var label = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
                label.SetResourceReference(TextBlock.ForegroundProperty, color);
                return label;
            }
            Border Card(UIElement child, int padding, string color = "Card")
            {
                var card = new Border { Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(11) };
                card.SetResourceReference(Border.BackgroundProperty, color);
                return card;
            }

            var filters = new Grid();
            foreach (double width in new[] { 2.2, 1.35, 1.15 })
                filters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
            DockPanel.SetDock(filters, Dock.Top);
            body.Children.Add(filters);
            string hint = UiText.Travel.SearchPlacesRegionsOrID;
            var search = body.Search = Identify(new TextBox { MinHeight = 37, TabIndex = 0 }, "Search", hint);
            TextField.SetHint(search, hint);
            TextField.SetClearable(search, true);
            search.ToolTip = hint + "    Ctrl+F";
            filters.Children.Add(search);
            ComboBox AddFilter(int index, string id, string title)
            {
                var combo = Identify(new ComboBox { Margin = new Thickness(9,0,0,0), TabIndex = index }, id, title);
                combo.SetBinding(ToolTipProperty, new Binding(nameof(ComboBox.SelectedItem)) { Source = combo });
                Grid.SetColumn(combo, index);
                filters.Children.Add(combo);
                return combo;
            }
            var scene = AddFilter(1, "Scene", UiText.Travel.Map);
            var region = AddFilter(2, "Region", UiText.Travel.Region);
            var scenes = places.GroupBy(x => x.Point.SceneId).Select(g => g.First()).ToList();
            scene.Items.Add(UiText.Travel.AllMaps);
            foreach (var item in scenes) scene.Items.Add(item.SceneName + "  #" + item.Point.SceneId);
            scene.SelectedIndex = 0;
            string SceneId() => scene.SelectedIndex <= 0 ? null : scenes[scene.SelectedIndex - 1].Point.SceneId;
            var tabs = new WrapPanel { Margin = new Thickness(0,11,0,6) };
            DockPanel.SetDock(tabs, Dock.Top);
            body.Children.Add(tabs);
            string kind = "";
            foreach (var key in new[] { "" }.Concat(LandmarkKinds))
            {
                string title = key == "" ? UiText.Common.All : places.FirstOrDefault(p => p.Kind == key)?.KindTitle;
                if (string.IsNullOrEmpty(title)) continue;
                var tab = Identify(new Button
                {
                    Tag = key, Content = key == "" ? title : WithIcon(LandmarkGlyph(key), title),
                    Margin = new Thickness(0,0,4,5), Padding = new Thickness(10,5,10,5), TabIndex = 3
                }, "Kind" + key, title);
                tabs.Children.Add(tab);
            }
            void SelectKind(string value)
            {
                kind = value;
                foreach (var tab in tabs.Children.OfType<Button>())
                {
                    bool selected = (string)tab.Tag == kind;
                    tab.SetResourceReference(ForegroundProperty, selected ? "Accent" : "Ink");
                    if (selected) tab.SetResourceReference(BackgroundProperty, "Selection");
                    else tab.ClearValue(BackgroundProperty);
                    tab.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                    AutomationProperties.SetItemStatus(tab, selected ? UiText.Common.Selected : "");
                }
            }
            SelectKind("");

            var counter = Identify(Label("", 12), "Count");
            counter.Margin = new Thickness(8,0,4,5);
            counter.VerticalAlignment = VerticalAlignment.Center;
            counter.ToolTip = UiText.Travel.Sources +
                "\nWaypoints · BetterGI (GPL-3.0)\nViewpoints · Dimbreath + AstaPS-Resource (MIT)";
            tabs.Children.Add(counter);
            var unvisited = Identify(new CheckBox
            {
                Content = UiText.Travel.UnvisitedOnly,
                Margin = new Thickness(10,0,2,5), VerticalAlignment = VerticalAlignment.Center
            }, "Unvisited");
            unvisited.SetResourceReference(ForegroundProperty, "Ink");
            tabs.Children.Add(unvisited);

            var main = new Grid();
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            main.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 245 });
            body.Children.Add(main);
            var list = Identify(new ListBox
            {
                ItemTemplate = LandmarkTemplate(), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                TabIndex = 4, IsSynchronizedWithCurrentItem = false
            }, "List", LandmarkTitle);
            list.SetResourceReference(ForegroundProperty, "Ink");
            AutomationProperties.SetHelpText(list, UiText.Travel.DoubleClickToTeleport);
            TextSearch.SetTextPath(list, nameof(Landmark.Name));
            VirtualizingPanel.SetIsVirtualizing(list, true);
            VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
            ScrollViewer.SetCanContentScroll(list, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            var results = Card(list, 5);
            main.Children.Add(results);

            var details = new StackPanel();
            var glyph = Symbol("", 22);
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var emblem = Card(glyph, 11, "Selection");
            emblem.Margin = new Thickness(0,0,11,0);
            var type = Label("", 14, "Accent");
            type.FontWeight = FontWeights.SemiBold;
            type.VerticalAlignment = VerticalAlignment.Center;
            details.Children.Add(new DockPanel { Children = { emblem, type } });
            var name = Identify(Label("", 20, "Ink"), "Name");
            name.FontWeight = FontWeights.SemiBold;
            name.Margin = new Thickness(0,16,0,6);
            details.Children.Add(name);
            var location = Label("");
            details.Children.Add(location);
            var visited = Identify(new CheckBox
            {
                Content = UiText.Travel.Visited,
                Margin = new Thickness(0,12,0,0),
                ToolTip = UiText.Travel.SavedOnThisDeviceUncheckToUndo
            }, "Visited");
            visited.SetResourceReference(ForegroundProperty, "Ink");
            details.Children.Add(visited);
            var positionLabels = new WrapPanel { Orientation = Orientation.Vertical };
            var coordinates = new TextBlock[3];
            for (int i = 0; i < 3; i++)
            {
                var axis = Label("XYZ"[i].ToString(), 14, "Accent");
                axis.Width = 27;
                axis.FontWeight = FontWeights.SemiBold;
                var value = coordinates[i] = Identify(Label("", 15, "Ink"), axis.Text);
                value.FontFamily = new FontFamily("Consolas");
                value.VerticalAlignment = VerticalAlignment.Center;
                positionLabels.Children.Add(new DockPanel { Margin = new Thickness(4,3,0,3), Children = { axis, value } });
            }
            var positionCard = Card(positionLabels, 10, "Paper");
            positionCard.Margin = new Thickness(0,18,0,17);
            details.Children.Add(positionCard);
            var photoTip = Label(UiText.Travel.ThisMarksTheArchiveInteractionPointAdjust);
            photoTip.Margin = new Thickness(0, 0, 0, 10);
            details.Children.Add(photoTip);
            var scroll = new ScrollViewer
            {
                Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
            };
            var actions = new DockPanel { Margin = new Thickness(0,10,0,0) };
            var queue = Identify(new Button
            {
                Content = Symbol("\uE710"), Width = 40, Margin = new Thickness(6,0,0,0), Padding = new Thickness(0),
                TabIndex = 7, ToolTip = UiText.Common.AddToQueue + "   Ctrl+Enter"
            }, "Queue");
            AutomationProperties.SetName(queue, (string)queue.ToolTip);
            queue.SetResourceReference(BackgroundProperty, "Selection");
            DockPanel.SetDock(queue, Dock.Right);
            actions.Children.Add(queue);
            var go = Identify(new Button
            {
                Content = UiText.Travel.GoHere,
                MinHeight = 40, Padding = new Thickness(4,4,4,4), TabIndex = 6
            }, "Go");
            go.SetResourceReference(StyleProperty, "PrimaryAction");
            actions.Children.Add(go);
            var edit = Identify(new Button
            {
                Content = UiText.Travel.AdjustCoordinates,
                ToolTip = UiText.Travel.EditCoordinatesOnTheScenePageWithout,
                Margin = new Thickness(0,10,0,0), TabIndex = 5
            }, "Edit");
            edit.SetResourceReference(ForegroundProperty, "Accent");
            DockPanel.SetDock(actions, Dock.Bottom);
            DockPanel.SetDock(edit, Dock.Bottom);
            DockPanel.SetDock(positionCard, Dock.Bottom);
            var layout = new DockPanel { Children = { actions, edit, scroll } };
            var preview = Identify(Card(layout, 16), "Preview");
            Identify(scroll, "Details");
            preview.Margin = new Thickness(12,0,0,0);
            Grid.SetColumn(preview, 1);
            main.Children.Add(preview);

            // Keep coordinates above the actions on short displays. A long value
            // can wrap as one axis/value pair without clipping or losing digits.
            var editGlyph = Symbol("\uE70F");
            AutomationProperties.SetName(edit, UiText.Travel.AdjustCoordinates);
            var normalEditPadding = edit.Padding;
            preview.SizeChanged += (_, e) =>
            {
                bool compact = e.NewSize.Height < 355 || e.NewSize.Width < 290;
                // A prepared command or queue reduces the page height. Keep the
                // destination beside its action even if the title needs to scroll.
                if (compact && positionCard.Parent == details)
                {
                    details.Children.Remove(positionCard);
                    layout.Children.Insert(layout.Children.IndexOf(scroll), positionCard);
                }
                else if (!compact && positionCard.Parent == layout)
                {
                    layout.Children.Remove(positionCard);
                    details.Children.Insert(details.Children.IndexOf(photoTip), positionCard);
                }
                bool shortPanel = e.NewSize.Height < 180;
                if (shortPanel && edit.Parent == layout)
                {
                    details.Children.Remove(name);
                    details.Children.Insert(0, name);
                    layout.Children.Remove(edit);
                    DockPanel.SetDock(edit, Dock.Left);
                    actions.Children.Insert(0, edit);
                    edit.Content = editGlyph;
                    edit.Width = queue.Width = 32;
                    edit.Padding = new Thickness(0);
                }
                else if (!shortPanel && edit.Parent == actions)
                {
                    details.Children.Remove(name);
                    details.Children.Insert(1, name);
                    actions.Children.Remove(edit);
                    DockPanel.SetDock(edit, Dock.Bottom);
                    layout.Children.Insert(1, edit);
                    edit.Content = UiText.Travel.AdjustCoordinates;
                    edit.Width = double.NaN;
                    queue.Width = 40;
                    edit.Padding = normalEditPadding;
                }
                go.MinHeight = shortPanel ? 32 : 40;
                preview.Padding = new Thickness(shortPanel ? 5 : compact ? 11 : 16);
                glyph.FontSize = compact ? 17 : 22;
                emblem.Padding = new Thickness(compact ? 6 : 11);
                name.FontSize = compact ? 16 : 20;
                name.Margin = compact ? new Thickness(0,5,0,2) : new Thickness(0,16,0,6);
                positionCard.Padding = new Thickness(shortPanel ? 1 : compact ? 4 : 10);
                positionCard.Margin = shortPanel ? new Thickness(0,2,0,3) :
                    compact ? new Thickness(0,7,0,5) : new Thickness(0,18,0,17);
                positionLabels.Orientation = compact ? Orientation.Horizontal : Orientation.Vertical;
                foreach (DockPanel pair in positionLabels.Children)
                {
                    pair.Margin = compact ? new Thickness(4,1,5,1) : new Thickness(4,3,0,3);
                    ((TextBlock)pair.Children[0]).Width = compact ? 15 : 27;
                    ((TextBlock)pair.Children[1]).FontSize = compact ? 14 : 15;
                }
                actions.Margin = new Thickness(0, shortPanel ? 0 : compact ? 4 : 10, 0, 0);
                edit.Margin = shortPanel ? new Thickness(0,0,6,0) : actions.Margin;
            };
            var empty = Label(T("NoResults"), 16, "Ink");
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            var reset = Identify(new Button
            {
                Content = UiText.Common.ClearFilters,
                Margin = new Thickness(0,9,0,0), HorizontalAlignment = HorizontalAlignment.Center, TabIndex = 4
            }, "Reset");
            reset.SetResourceReference(ForegroundProperty, "Accent");
            var recovery = Card(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { empty, reset } }, 10);
            Grid.SetColumnSpan(recovery, 2);
            main.Children.Add(recovery);

            bool changing = false;
            void UpdateRegions()
            {
                changing = true;
                string previous = region.SelectedIndex > 0 ? (string)region.SelectedItem : null;
                string sceneId = SceneId();
                region.Items.Clear();
                region.Items.Add(UiText.Travel.AllRegions);
                foreach (var area in places.Where(p => sceneId == null || p.Point.SceneId == sceneId)
                    .Select(p => p.Region).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().OrderBy(s => s))
                    region.Items.Add(area);
                region.SelectedIndex = previous == null ? 0 : Math.Max(0, region.Items.IndexOf(previous));
                changing = false;
                Refresh();
            }
            void Refresh()
            {
                if (changing) return;
                string sceneId = SceneId();
                string area = region.SelectedIndex > 0 ? (string)region.SelectedItem : null;
                string[] terms = search.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                bool Matches(Landmark p)
                {
                    if ((sceneId != null && p.Point.SceneId != sceneId) || (area != null && p.Region != area)
                        || (kind != "" && p.Kind != kind)) return false;
                    foreach (var term in terms)
                    {
                        if (term[0] == '#')
                        {
                            if (!term.Equals("#" + p.PointId, StringComparison.OrdinalIgnoreCase)
                                && !(p.Kind == "viewpoint" && term == "#" + p.PointId.TrimStart('v'))) return false;
                        }
                        else if (p.Search.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) return false;
                    }
                    return true;
                }
                var matches = places.Where(Matches).ToArray();
                bool photos = kind == "viewpoint";
                unvisited.Visibility = VisibleIf(photos);
                if (photos)
                {
                    counter.Text = UiText.Travel.VisitedMarker + $"  {matches.Count(x => x.Visited)} / {matches.Length}";
                    if (unvisited.IsChecked == true) matches = matches.Where(x => !x.Visited).ToArray();
                }
                else counter.Text = matches.Length + " / " + places.Count;
                var previous = list.SelectedItem as Landmark;
                int index = list.SelectedIndex;
                list.ItemsSource = matches;
                results.Visibility = preview.Visibility = VisibleIf(matches.Length > 0);
                recovery.Visibility = VisibleIf(matches.Length == 0);
                go.IsEnabled = queue.IsEnabled = edit.IsEnabled = matches.Length > 0;
                if (matches.Length == 0) return;
                int keep = Array.IndexOf(matches, previous);
                list.SelectedIndex = keep >= 0 ? keep : photos && previous?.Visited == true && unvisited.IsChecked == true
                    ? Math.Min(index, matches.Length - 1) : 0;
                list.ScrollIntoView(list.SelectedItem);
            }
            list.SelectionChanged += (_, _) =>
            {
                go.IsEnabled = queue.IsEnabled = edit.IsEnabled = list.SelectedItem != null;
                preview.Visibility = VisibleIf(go.IsEnabled);
                if (list.SelectedItem is not Landmark place) return;
                glyph.Text = LandmarkGlyph(place.Kind);
                photoTip.Visibility = visited.Visibility = VisibleIf(place.Kind == "viewpoint");
                visited.IsChecked = place.Visited;
                type.Text = place.KindTitle + (place.Name.EndsWith("#" + place.PointId, StringComparison.Ordinal)
                    ? "" : "  ·  #" + place.PointId);
                name.Text = place.Name;
                location.Text = place.SceneName + "  #" + place.Point.SceneId;
                if (!string.IsNullOrWhiteSpace(place.Region) && !place.Name.Contains(place.Region))
                    location.Text += "  ·  " + place.Region;
                for (int i = 0; i < 3; i++) coordinates[i].Text = place.Point.Coordinates[i];
                scroll.ScrollToTop();
            };
            foreach (var tab in tabs.Children.OfType<Button>())
                tab.Click += (_, _) => { SelectKind((string)tab.Tag); Refresh(); };
            scene.SelectionChanged += (_, _) => { if (!changing) UpdateRegions(); };
            region.SelectionChanged += (_, _) => Refresh();
            search.TextChanged += (_, _) => Refresh();
            unvisited.Click += (_, _) => Refresh();
            visited.Click += (_, _) =>
            {
                if (list.SelectedItem is not Landmark { Kind: "viewpoint" } place) return;
                place.Visited = visited.IsChecked == true;
                if (place.Visited) catalogPrefs.VisitedViewpoints.Add(place.Key);
                else catalogPrefs.VisitedViewpoints.Remove(place.Key);
                catalogPrefs.Save();
                Refresh();
            };
            body.Reveal = (filter, destination) =>
            {
                changing = true;
                unvisited.IsChecked = false;
                SelectKind(filter);
                search.Clear();
                scene.SelectedIndex = region.SelectedIndex = 0;
                UpdateRegions();
                if (destination == null) return;
                list.SelectedItem = destination;
                list.ScrollIntoView(destination);
            };
            reset.Click += (_, _) =>
            {
                body.Reveal("", null);
                search.Focus();
            };
            void Teleport()
            {
                if (list.SelectedItem is not Landmark place) return;
                var point = place.Point;
                catalogPrefs.Record("Scene/" + point.SceneId);
                PrepareAction(new GameOperation
                {
                    Kind = OperationKind.Teleport, Coordinates = point.Coordinates, Map = int.Parse(point.SceneId)
                });
            }
            edit.Click += (_, _) =>
            {
                if (list.SelectedItem is not Landmark place) return;
                OpenWorldMap();
                ApplyTravelPoint(place.Point, true);
            };
            void Go()
            {
                if (current is PageLandmarks && EditorSlot.Content == body && list.SelectedItem is Landmark)
                    QuickAction(Teleport);
            }
            QuickInput.Bind(go, this, Go);
            Action secondClick = null;
            list.Unloaded += (_, _) => secondClick = null;
            list.PreviewMouseDown += (_, e) =>
            {
                if (e.ClickCount != 1) return;
                secondClick = null;
                if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject source &&
                    list.ContainerFromElement(source) is ListBoxItem { Content: Landmark first })
                    secondClick = QuickInput.Capture(this, () => { if (list.SelectedItem == first) Go(); });
            };
            list.PreviewMouseDoubleClick += (_, e) =>
            {
                var activate = secondClick;
                secondClick = null;
                if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source ||
                    list.ContainerFromElement(source) is not ListBoxItem { IsSelected: true, Content: Landmark place } ||
                    place != list.SelectedItem) return;
                e.Handled = true;
                activate?.Invoke();
            };
            queue.Click += (_, _) => QueueAction(Teleport);
            body.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control || scene.IsDropDownOpen || region.IsDropDownOpen) return;
                e.Handled = true;
                if (!e.IsRepeat) QueueAction(Teleport);
            };
            search.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Up or Key.Down) || list.Items.Count == 0) return;
                e.Handled = true;
                int next = list.SelectedIndex + (e.Key == Key.Up ? -1 : 1);
                list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, next));
                list.ScrollIntoView(list.SelectedItem);
            };
            search.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || list.SelectedItem == null) return;
                e.Handled = true;
                if (!e.IsRepeat) go.Focus();
            };
            UpdateRegions();
            return body;
        }
    }
}
