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
using GrasscutterTools.Game;
using GrasscutterTools.Servers;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private sealed class LandmarkPage : DockPanel
        {
            internal TextBox Search { get; set; }
            internal Action<string, Landmark> Reveal { get; set; }
            internal Action<TravelSection> ShowSection { get; set; }
            internal Action<TravelPoint, OperationSession?> Input { get; set; }
            internal Action RefreshList { get; set; }
            internal Action ForgetSession { get; set; }
            internal TravelEditor Editor { get; set; }
        }

        private LandmarkPage landmarkPage;

        private void BrowseLandmarks(string kind = null, Landmark destination = null)
        {
            OpenTravel(TravelSection.Landmarks);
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
            "bookmark" => "\uE734", "recent" => "\uE81C", "scene" => "\uE81D",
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
            caption.SetBinding(TextBlock.TextProperty, new Binding(nameof(Landmark.Caption)));
            lines.AppendChild(caption);
            row.AppendChild(lines);
            var template = new DataTemplate { VisualTree = row };
            foreach (var kind in LandmarkKinds.Concat(new[] { "scene", "recent", "bookmark" }))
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

            var filters = new Grid { Margin = new Thickness(0,0,0,12) };
            foreach (double width in new[] { 2.55, 1.35, 1.22, 1.24 })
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
            var kinds = AddFilter(3, "Kind", UiText.Travel.AllTypes);
            kinds.Items.Add(UiText.Travel.AllTypes);
            foreach (var key in LandmarkKinds) kinds.Items.Add(places.First(p => p.Kind == key).KindTitle);
            kinds.SelectedIndex = 0;
            string kind = "";
            var photoFilters = new WrapPanel { Margin = new Thickness(0,0,0,6) };
            DockPanel.SetDock(photoFilters, Dock.Top);
            body.Children.Add(photoFilters);

            var counter = Identify(Label("", 12), "Count");
            counter.Margin = new Thickness(8,0,4,5);
            counter.VerticalAlignment = VerticalAlignment.Center;
            counter.ToolTip = UiText.Travel.Sources +
                "\nWaypoints · BetterGI (GPL-3.0)\nViewpoints · Dimbreath + AstaPS-Resource (MIT)";
            photoFilters.Children.Add(counter);
            var unvisited = Identify(new CheckBox
            {
                Content = UiText.Travel.UnvisitedOnly,
                Margin = new Thickness(10,0,2,5), VerticalAlignment = VerticalAlignment.Center
            }, "Unvisited");
            unvisited.SetResourceReference(ForegroundProperty, "Ink");
            photoFilters.Children.Add(unvisited);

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
            var badge = new DockPanel { Children = { emblem, type } };
            details.Children.Add(badge);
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
                ToolTip = UiText.Travel.AdjustCoordinates,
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
                if (e.NewSize.Height < 235 && positionCard.Parent == details)
                {
                    details.Children.Remove(positionCard);
                    layout.Children.Insert(layout.Children.IndexOf(scroll), positionCard);
                }
                else if (e.NewSize.Height >= 235 && positionCard.Parent == layout)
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
                    edit.Content = edit.ToolTip;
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
                positionLabels.Orientation = Orientation.Horizontal;
                foreach (DockPanel pair in positionLabels.Children)
                {
                    pair.Margin = compact ? new Thickness(4,1,9,1) : new Thickness(6,3,15,3);
                    ((TextBlock)pair.Children[0]).Width = 17;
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

            TravelSection source = TravelSection.Landmarks;
            var exchange = new StackPanel { Visibility = Visibility.Collapsed };
            DockPanel.SetDock(exchange, Dock.Bottom);
            body.Children.Insert(body.Children.IndexOf(main), exchange);
            var states = new System.Collections.Generic.Dictionary<TravelSection, (string Query, Landmark Selection, double Offset)>();
            var editPanel = new StackPanel();
            details.Children.Add(editPanel);
            var tools = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
            details.Children.Add(tools);
            Landmark active = null;
            OperationSession? sourceSession = null;
            bool changing = false;
            bool manual = false;
            Landmark beforeManual = null;
            Button export = null;
            export = AddTravelExchange(exchange, () =>
            {
                export.IsEnabled = travelPoints.Count > 0;
                Refresh();
            });
            bool CanUse() => current is PageScene && EditorSlot.Content == body &&
                travelSection == source && (!sourceSession.HasValue || sourceSession.Value.IsCurrent(form.CaptureOperationSession()));

            GameOperation Read(bool explain = true)
            {
                if (!CanUse()) return null;
                if (body.Editor != null) return body.Editor.Read(explain);
                if (active == null) return null;
                var point = active.Point;
                if (active.Kind == "scene") return new GameOperation { Kind = OperationKind.Scene, Id = int.Parse(point.SceneId) };
                if (!point.Valid || point.IncludeSceneId && !IsTravelSceneId(point.SceneId)) return null;
                if (IsShen && !point.Coordinates.All(ShenActions.IsAbsoluteCoordinate))
                {
                    if (explain) Notify(UiText.Travel.OpenShenNeedsAbsoluteCoordinates);
                    return null;
                }
                return new GameOperation { Kind = OperationKind.Teleport, Coordinates = point.Coordinates.ToArray(),
                    Map = point.IncludeSceneId ? int.Parse(point.SceneId) : null };
            }

            void Validate()
            {
                go.IsEnabled = queue.IsEnabled = Read(false) != null;
                if (body.Editor != null)
                {
                    location.Text = body.Editor.Destination;
                    if (active != null) name.Text = body.Editor.Map.Text.Trim() ==
                        (active.Point.IncludeSceneId ? active.Point.SceneId : "") ? active.Name : UiText.Travel.Coordinates;
                }
            }

            void Display(Landmark place, bool editing = false, bool direct = false, OperationSession? origin = null)
            {
                if (!direct) beforeManual = null;
                sourceSession = origin ?? (source == TravelSection.Recent ? form.CaptureOperationSession() : (OperationSession?)null);
                manual = direct;
                active = place;
                body.Editor = null;
                editPanel.Children.Clear();
                tools.Content = null;
                bool visible = place != null || direct;
                bool raw = place?.Kind == "scene";
                bool photo = place?.Kind == "viewpoint" && !editing;
                preview.Visibility = VisibleIf(visible);
                recovery.Visibility = VisibleIf(!visible);
                edit.IsEnabled = visible;
                go.IsEnabled = queue.IsEnabled = false;
                if (!visible) return;
                var point = place?.Point;
                name.Text = place?.Name ?? UiText.Travel.EnterCoordinates;
                glyph.Text = LandmarkGlyph(place?.Kind);
                type.Text = place?.KindTitle ?? UiText.Travel.Coordinates;
                if (!string.IsNullOrEmpty(place?.PointId) && !place.Name.EndsWith("#" + place.PointId, StringComparison.Ordinal))
                    type.Text += "  ·  #" + place.PointId;
                badge.Visibility = VisibleIf(!editing);
                photoTip.Visibility = visited.Visibility = VisibleIf(photo);
                visited.IsChecked = place?.Visited == true;
                location.Text = DestinationName(point?.IncludeSceneId == true ? point.SceneId : null);
                if (!string.IsNullOrWhiteSpace(place?.Region) && !place.Name.Contains(place.Region))
                    location.Text += "  ·  " + place.Region;
                positionCard.Visibility = VisibleIf(!editing && !raw);
                if (!editing && !raw)
                    for (int i = 0; i < 3; ++i) coordinates[i].Text = point.Coordinates[i];
                if (editing)
                {
                    var editor = body.Editor = new TravelEditor(this, point);
                    editor.Changed = Validate;
                    editPanel.Children.Add(editor);
                }
                edit.ToolTip = editing ? UiText.Common.Cancel : raw ? UiText.Travel.SpecifyPosition : UiText.Travel.AdjustCoordinates;
                AutomationProperties.SetName(edit, (string)edit.ToolTip);
                if (edit.Parent == layout) edit.Content = edit.ToolTip;
                go.Content = raw && !editing ? UiText.Travel.SwitchScene : UiText.Travel.GoHere;
                if (!raw || editing)
                    tools.Content = TravelActions(() => Read(), () => place?.Name ?? "",
                        !editing && place?.Kind == "bookmark" ? () => RemoveBookmark(point) : null);
                Validate();
                scroll.ScrollToTop();
                if (editing) body.Editor.FocusAxis();
            }

            Landmark Local(TravelPoint point, string key) => new()
            {
                Kind = key, Point = point, SceneName = DestinationName(point.IncludeSceneId ? point.SceneId : null),
                Search = point.ToString() + " " + DestinationName(point.SceneId)
            };

            Landmark[] Choices()
            {
                if (source == TravelSection.Bookmarks)
                    return travelPoints?.Select(p => Local(p, "bookmark")).ToArray() ?? Array.Empty<Landmark>();
                if (source == TravelSection.Recent)
                    return form.Trips().Select(t => Local(new TravelPoint
                    {
                        SceneId = t.Map?.ToString(), IncludeSceneId = t.Map.HasValue,
                        Coordinates = t.Coordinates.ToArray(), Name = DestinationName(t.Map?.ToString())
                    }, "recent")).ToArray();
                return places.ToArray();
            }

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
                    if (source != TravelSection.Landmarks)
                        return terms.All(t => p.Search.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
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
                var all = Choices();
                var matches = all.Where(Matches).ToArray();
                bool photos = source == TravelSection.Landmarks && kind == "viewpoint";
                photoFilters.Visibility = VisibleIf(photos);
                if (photos)
                {
                    counter.Text = UiText.Travel.VisitedMarker + $"  {matches.Count(x => x.Visited)} / {matches.Length}";
                    if (unvisited.IsChecked == true) matches = matches.Where(x => !x.Visited).ToArray();
                }
                else
                {
                    string id = search.Text.Trim();
                    if (source == TravelSection.Landmarks && sceneId == null && area == null && kind == "" &&
                        IsTravelSceneId(id) && GameData.Scenes[int.Parse(id)] != ItemMap.EmptyName)
                    {
                        var world = Local(new TravelPoint { SceneId = id, IncludeSceneId = true, Name = GameData.Scenes[int.Parse(id)],
                            Coordinates = new[] { "0", "300", "0" } }, "scene");
                        matches = new[] { world }.Concat(matches).ToArray();
                    }
                    counter.Text = matches.Length + " / " + all.Length;
                }
                search.ToolTip = hint + "    Ctrl+F\n" + counter.Text + "\n" + counter.ToolTip;
                var previous = list.SelectedItem as Landmark;
                int index = list.SelectedIndex;
                list.ItemsSource = matches;
                results.Visibility = VisibleIf(matches.Length > 0);
                reset.Visibility = VisibleIf(search.Text.Length > 0 || source == TravelSection.Landmarks);
                empty.Text = search.Text.Length != 0 ? T("NoResults") : source switch
                {
                    TravelSection.Bookmarks => UiText.Travel.NoBookmarks,
                    TravelSection.Recent => UiText.Travel.NoRecent,
                    _ => T("NoResults")
                };
                if (matches.Length == 0) { Display(null); return; }
                int keep = Array.FindIndex(matches, x => x == previous || x.Point == previous?.Point);
                list.SelectedIndex = matches[0].Kind == "scene" ? 0 : keep >= 0 ? keep :
                    photos && previous?.Visited == true && unvisited.IsChecked == true ? Math.Min(index, matches.Length - 1) : 0;
                list.ScrollIntoView(list.SelectedItem);
            }
            list.SelectionChanged += (_, _) => Display(list.SelectedItem as Landmark);
            body.ShowSection = section =>
            {
                if (source == section)
                {
                    if (section == TravelSection.Recent && !manual && body.Editor == null) Refresh();
                    else Validate();
                    return;
                }
                states[source] = (search.Text, manual ? beforeManual : list.SelectedItem as Landmark, Viewport(list)?.VerticalOffset ?? 0);
                source = section;
                states.TryGetValue(source, out var state);
                changing = true;
                search.Text = state.Query ?? "";
                changing = false;
                bool directory = section == TravelSection.Landmarks;
                kinds.Visibility = region.Visibility = scene.Visibility = VisibleIf(directory);
                Grid.SetColumnSpan(search, directory ? 1 : 4);
                exchange.Visibility = VisibleIf(source == TravelSection.Bookmarks);
                if (source == TravelSection.Bookmarks)
                {
                    bool loaded = ReadTravelPoints();
                    exchange.IsEnabled = loaded;
                    export.IsEnabled = loaded && travelPoints.Count > 0;
                }
                Refresh();
                if (state.Selection == null) return;
                var match = list.Items.OfType<Landmark>().FirstOrDefault(p => p == state.Selection || p.Point == state.Selection.Point);
                if (match == null) return;
                list.SelectedItem = match;
                Dispatcher.InvokeAsync(() =>
                {
                    if (list.SelectedItem == match) Viewport(list)?.ScrollToVerticalOffset(state.Offset);
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            };
            body.RefreshList = Refresh;
            body.ForgetSession = () =>
            {
                states.Remove(TravelSection.Recent);
                if (source == TravelSection.Recent || sourceSession.HasValue)
                {
                    Refresh();
                    Display(list.SelectedItem as Landmark);
                }
                else Validate();
            };
            body.Input = (point, owner) =>
            {
                var prior = manual ? beforeManual : list.SelectedItem as Landmark;
                list.SelectedItem = null;
                beforeManual = prior;
                Display(point == null ? null : Local(point, owner.HasValue ? "current" : "custom"), true, true, owner);
            };
            DataObject.AddPastingHandler(search, (_, e) =>
            {
                if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || TripText.Parse(text) is not GameOperation trip) return;
                e.CancelCommand();
                body.Input(new TravelPoint { Name = UiText.Travel.Coordinates, SceneId = trip.Map?.ToString(),
                    IncludeSceneId = trip.Map.HasValue, Coordinates = trip.Coordinates }, null);
            });
            kinds.SelectionChanged += (_, _) =>
            {
                kind = kinds.SelectedIndex <= 0 ? "" : LandmarkKinds[kinds.SelectedIndex - 1];
                Refresh();
            };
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
                kinds.SelectedIndex = Array.IndexOf(LandmarkKinds, filter) + 1;
                search.Clear();
                scene.SelectedIndex = region.SelectedIndex = 0;
                UpdateRegions();
                if (destination != null)
                {
                    list.SelectedItem = destination;
                    list.ScrollIntoView(destination);
                }
                Display(list.SelectedItem as Landmark);
            };
            reset.Click += (_, _) =>
            {
                if (source == TravelSection.Landmarks) body.Reveal("", null);
                else search.Clear();
                search.Focus();
            };
            void Teleport()
            {
                var trip = Read();
                if (trip?.Kind == OperationKind.Scene)
                {
                    catalogPrefs.Record("Scene/" + trip.Id);
                    PrepareAction(trip);
                }
                else PrepareTrip(trip);
            }
            edit.Click += (_, _) =>
            {
                if (manual && beforeManual != null && list.Items.Contains(beforeManual)) list.SelectedItem = beforeManual;
                else if (body.Editor != null) Display(list.SelectedItem as Landmark);
                else if (active != null) Display(active, true, false, sourceSession);
            };
            void Go()
            {
                if (CanUse() && go.IsEnabled) QuickAction(Teleport);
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
                    secondClick = QuickInput.Capture(this, () => { if (list.SelectedItem == first && first == active && body.Editor == null) Go(); });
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
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control || scene.IsDropDownOpen || region.IsDropDownOpen || kinds.IsDropDownOpen) return;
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
            form.TripChanged += UpdateRecentTrips;
            return body;
        }
    }
}
