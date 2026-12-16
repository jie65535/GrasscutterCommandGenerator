// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GrasscutterTools.Utils;
using Newtonsoft.Json;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private sealed class TravelPoint
        {
            public string Name { get; set; }
            public string SceneId { get; set; }
            public bool IncludeSceneId { get; set; }
            public string[] Coordinates { get; set; }

            internal bool Valid => !string.IsNullOrWhiteSpace(Name) &&
                (SceneId == null ? !IncludeSceneId : int.TryParse(SceneId, out _)) &&
                Coordinates?.Length == 3 && Coordinates.All(x => x != null && ParseCoordinate(x, out _, out _));

            public override string ToString()
            {
                string target = SceneId == null ? "" : "  ·  #" + SceneId;
                string mode = IncludeSceneId ? "" : UiText.Travel.CurrentMap + "  ·  ";
                if (Coordinates.Any(x => x.StartsWith("~", StringComparison.Ordinal)))
                    mode += UiText.Travel.Relative + "  ·  ";
                return Name + target + "\n" + mode + string.Join("  ", Coordinates);
            }
        }

        private readonly string travelFile = Common.GetAppDataFile("TravelBookmarks.json");
        private List<TravelPoint> travelPoints;
        private TravelPoint loadedDestination;
        private string travelSource;
        private string travelName = "";

        private Action AddTravelBookmarks(Entry scene, Func<string[]> readCoordinates)
        {
            Action refreshPreview = null;
            string title = UiText.Travel.Bookmarks;
            var toggle = new Button { Margin = new Thickness(2,0,2,0), Padding = new Thickness(3,6,3,6) };
            toggle.Background = System.Windows.Media.Brushes.Transparent;
            toggle.SetResourceReference(ForegroundProperty, "Accent");
            var landmarks = new Button { Content = LandmarkTitle, Margin = toggle.Margin, Padding = toggle.Padding };
            landmarks.Background = System.Windows.Media.Brushes.Transparent;
            landmarks.SetResourceReference(ForegroundProperty, "Accent");
            landmarks.Click += (_, _) => BrowseLandmarks();
            var panel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0,0,0,10) };
            Parameters.Children.Add(new UniformGrid { Rows = 1, Margin = new Thickness(-2,4,-2,6), Children = { landmarks, toggle } });
            Parameters.Children.Add(panel);
            void Caption()
            {
                var count = travelPoints?.Count > 0 ? "  ·  " + travelPoints.Count : "";
                toggle.Content = title + count + (panel.Visibility == Visibility.Visible ? "    ▴" : "    ▾");
            }
            Caption();
            toggle.Click += (_, _) =>
            {
                if (panel.Visibility != Visibility.Visible)
                {
                    if (!ReadTravelPoints()) return;
                    if (panel.Children.Count == 0) BuildPanel();
                    panel.Visibility = Visibility.Visible;
                    panel.BringIntoView();
                }
                else panel.Visibility = Visibility.Collapsed;
                Caption();
            };
            return () => refreshPreview?.Invoke();

            void BuildPanel()
            {
                var bar = new DockPanel();
                var save = new Button
                {
                    Content = UiText.Common.Save,
                    Margin = new Thickness(6,0,0,0), Padding = new Thickness(9,5,9,5)
                };
                DockPanel.SetDock(save, Dock.Right);
                save.SetResourceReference(BackgroundProperty, "Selection");
                bar.Children.Add(save);
                var name = new TextBox { Text = travelName, MaxLength = 64, MinHeight = 31 };
                var hint = UiText.Travel.BookmarkName;
                TextField.SetClearable(name, true);
                TextField.SetHint(name, hint);
                AutomationProperties.SetName(name, hint);
                name.TextChanged += (_, _) => travelName = name.Text;
                bar.Children.Add(name);
                panel.Children.Add(bar);

                var preview = new TextBlock { FontSize = 12, Margin = new Thickness(0,6,0,6), TextWrapping = TextWrapping.Wrap };
                preview.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                panel.Children.Add(preview);
                void Preview()
                {
                    string mode = position.Count(x => x.TrimStart().StartsWith("~", StringComparison.Ordinal)) switch
                    {
                        0 => UiText.Travel.FixedLocation,
                        3 => UiText.Travel.MoveFromHere,
                        _ => UiText.Travel.MixedAxes
                    };
                    preview.Text = mode + "  ·  " + (scene == null || !includeSceneId
                        ? UiText.Travel.TeleportOnCurrentMap
                        : scene.Name + "  #" + scene.Id);
                }
                refreshPreview = Preview;
                Preview();

                var list = new ListBox { BorderThickness = new Thickness(0), MaxHeight = 155, FontSize = 12 };
                list.SetResourceReference(BackgroundProperty, "Paper");
                list.SetResourceReference(ForegroundProperty, "Ink");
                list.SetResourceReference(ItemsControl.ItemTemplateProperty, "EditorItem");
                ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
                VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
                VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
                panel.Children.Add(list);
                var actions = new UniformGrid { Rows = 1, Margin = new Thickness(-2,5,-2,0) };
                var load = new Button { Margin = new Thickness(2,0,2,0), Content = UiText.Travel.Load };
                var remove = new Button { Margin = new Thickness(2,0,2,0), Content = UiText.Common.Delete };
                load.SetResourceReference(BackgroundProperty, "Selection");
                remove.SetResourceReference(BackgroundProperty, "Paper");
                actions.Children.Add(load);
                actions.Children.Add(remove);
                panel.Children.Add(actions);
                Button export = null;
                export = AddTravelExchange(panel, Refresh);

                void Refresh()
                {
                    list.ItemsSource = travelPoints;
                    export.IsEnabled = travelPoints.Count > 0;
                    list.Visibility = actions.Visibility = VisibleIf(travelPoints.Count != 0);
                    if (travelPoints.Count != 0)
                    {
                        list.SelectedIndex = 0;
                        list.ScrollIntoView(list.SelectedItem);
                    }
                    Caption();
                }
                Refresh();
                bool Confirm(string question, TravelPoint point) =>
                    F.MessageBox.Show(form, question + "\n\n" + point, title, F.MessageBoxButtons.YesNo,
                        F.MessageBoxIcon.Question, F.MessageBoxDefaultButton.Button2) == F.DialogResult.Yes;

                void Save()
                {
                    if (string.IsNullOrWhiteSpace(name.Text))
                    {
                        name.Focus();
                        Notify(hint);
                        return;
                    }
                    var coordinates = readCoordinates();
                    if (coordinates == null) return;
                    var point = new TravelPoint
                    {
                        Name = name.Text.Trim(), SceneId = scene?.Id, IncludeSceneId = scene != null && includeSceneId,
                        Coordinates = coordinates
                    };
                    var old = travelPoints.FirstOrDefault(p => string.Equals(p.Name, point.Name, StringComparison.OrdinalIgnoreCase));
                    if (old != null && !Confirm(UiText.Travel.ReplaceThisBookmark, old)) return;
                    var next = new List<TravelPoint>(travelPoints);
                    next.Remove(old);
                    next.Insert(0, point);
                    if (!WriteTravelPoints(next)) return;
                    name.Clear();
                    Refresh();
                }
                save.Click += (_, _) => Save();
                name.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    e.Handled = true;
                    Save();
                };
                remove.Click += (_, _) =>
                {
                    if (list.SelectedItem is not TravelPoint point || !Confirm(UiText.Travel.DeleteThisBookmark, point)) return;
                    var next = new List<TravelPoint>(travelPoints);
                    next.Remove(point);
                    if (WriteTravelPoints(next)) Refresh();
                };
                void Load()
                {
                    if (list.SelectedItem is TravelPoint point) RestoreTravelPoint(point);
                }
                load.Click += (_, _) => Load();
                list.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    e.Handled = true;
                    Load();
                };
            }
        }

        private void RestoreTravelPoint(TravelPoint point) => ApplyTravelPoint(point, false);

        private void ApplyTravelPoint(TravelPoint point, bool landmark)
        {
            // Restore UI only. Never write the command dock or invoke the server.
            var scene = point.SceneId == null ? null : entries.FirstOrDefault(e => e.Kind == "Scene" && e.Id == point.SceneId);
            if (point.SceneId != null && scene == null)
            {
                Notify(UiText.Travel.SceneUnavailable + " #" + point.SceneId);
                return;
            }
            point.Coordinates.CopyTo(position, 0);
            includeSceneId = point.IncludeSceneId;
            coordinateMode = true;
            editingCoordinates = landmark || !includeSceneId;
            loadedDestination = includeSceneId ? point : null;
            if (scene == null || scene == selectedEntry) ShowSelection();
            else
            {
                sceneKind = "Scene";
                catalogTools.Children.Clear();
                AddSceneTabs(catalogTools);
                scope = 0;
                subgroup = null;
                restoringCatalog = true;
                try { Filter.Clear(); }
                finally { restoringCatalog = false; }
                FilterResults(scene);
            }
            Notify((landmark ? LandmarkTitle : UiText.Travel.BookmarkLoaded) + " · " + point.Name);
        }

        private bool ReadTravelPoints()
        {
            if (travelPoints != null) return true;
            try
            {
                travelSource = File.Exists(travelFile) ? File.ReadAllText(travelFile) : null;
                var points = travelSource == null ? new List<TravelPoint>() : JsonConvert.DeserializeObject<List<TravelPoint>>(travelSource);
                if (points == null || points.Any(p => p == null || !p.Valid)) throw new InvalidDataException(travelFile);
                travelPoints = points;
                return true;
            }
            catch (Exception ex)
            {
                Logger.W(nameof(Workbench), "Cannot load travel bookmarks", ex);
                Notify(UiText.Travel.CannotReadBookmarks);
                return false;
            }
        }

        private bool WriteTravelPoints(List<TravelPoint> points)
        {
            try
            {
                if ((File.Exists(travelFile) ? File.ReadAllText(travelFile) : null) != travelSource)
                {
                    Notify(UiText.Travel.BookmarksChangedOnDiskReopenTheApp);
                    return false;
                }
                var json = JsonConvert.SerializeObject(points, Formatting.Indented);
                WriteTravelFile(travelFile, json);
                travelSource = json;
                travelPoints = points;
                return true;
            }
            catch (Exception ex)
            {
                Logger.W(nameof(Workbench), "Cannot save travel bookmarks", ex);
                Notify(UiText.Travel.CannotSaveBookmarks);
                return false;
            }
        }
    }
}
