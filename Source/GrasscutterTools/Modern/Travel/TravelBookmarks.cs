// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
        private string travelSource;

        private bool ConfirmBookmark(string question, TravelPoint point) =>
            WorkbenchDialog.ShowForm(form, question + "\n\n" + point, UiText.Travel.Bookmarks, F.MessageBoxButtons.YesNo,
                F.MessageBoxIcon.Question, F.MessageBoxDefaultButton.Button2) == F.DialogResult.Yes;

        private bool SaveBookmark(string name, GameOperation trip)
        {
            if (trip == null || !ReadTravelPoints()) return false;
            var point = new TravelPoint
            {
                Name = name.Trim(), SceneId = trip.Map?.ToString(), IncludeSceneId = trip.Map.HasValue,
                Coordinates = trip.Coordinates.ToArray()
            };
            if (!point.Valid || point.Name.Length > 64 || point.Name.Any(char.IsControl)) return false;
            var old = travelPoints.FirstOrDefault(p => string.Equals(p.Name, point.Name, StringComparison.OrdinalIgnoreCase));
            if (old != null && !ConfirmBookmark(UiText.Travel.ReplaceThisBookmark, old)) return false;
            var next = new List<TravelPoint>(travelPoints);
            next.Remove(old);
            next.Insert(0, point);
            if (!WriteTravelPoints(next)) return false;
            Notify(UiText.Common.Saved + " · " + point.Name);
            if (travelSection == TravelSection.Bookmarks) landmarkPage?.RefreshList();
            return true;
        }

        private void RemoveBookmark(TravelPoint point)
        {
            if (point == null || !travelPoints.Contains(point) || !ConfirmBookmark(UiText.Travel.DeleteThisBookmark, point)) return;
            var next = new List<TravelPoint>(travelPoints);
            next.Remove(point);
            if (WriteTravelPoints(next)) landmarkPage?.RefreshList();
        }

        private StackPanel TravelActions(Func<GameOperation> read, Func<string> title, Action remove = null)
        {
            var panel = new StackPanel();
            var bar = new WrapPanel();
            panel.Children.Add(bar);
            var copy = TripCopy(read);
            bar.Children.Add(copy);
            var save = ToolButton(bar, UiText.Travel.BookmarkHere);
            foreach (var button in bar.Children.OfType<Button>())
            {
                button.SetResourceReference(BackgroundProperty, "Paper");
                button.MinHeight = 31;
                button.Padding = new Thickness(10,4,10,4);
            }
            if (remove != null) ToolButton(bar, UiText.Common.Delete).Click += (_, _) => remove();
            var input = new DockPanel { Visibility = Visibility.Collapsed };
            var name = new TextBox { MaxLength = 64, Margin = new Thickness(0,4,4,3) };
            TextField.SetHint(name, UiText.Travel.BookmarkName);
            AutomationProperties.SetName(name, UiText.Travel.BookmarkName);
            var confirm = ToolButton(input, UiText.Common.Save);
            DockPanel.SetDock(confirm, Dock.Right);
            input.Children.Add(name);
            panel.Children.Add(input);
            save.Click += (_, _) =>
            {
                if (input.IsVisible) { input.Visibility = Visibility.Collapsed; return; }
                if (read() == null) return;
                string proposed = title() ?? "";
                name.Text = proposed.Substring(0, Math.Min(proposed.Length, name.MaxLength));
                input.Visibility = Visibility.Visible;
                name.Focus();
                name.SelectAll();
                name.BringIntoView();
            };
            void Save()
            {
                if (string.IsNullOrWhiteSpace(name.Text)) { name.Focus(); Notify(UiText.Travel.BookmarkName); return; }
                if (SaveBookmark(name.Text, read())) input.Visibility = Visibility.Collapsed;
            }
            name.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; if (!e.IsRepeat) Save(); }
                if (e.Key == Key.Escape) { e.Handled = true; input.Visibility = Visibility.Collapsed; }
            };
            confirm.Click += (_, _) => Save();
            return panel;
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
