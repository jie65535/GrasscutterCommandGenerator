// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunSceneLayoutChecks()
        {
            static void Check(bool valid, string name)
            {
                if (!valid) throw new InvalidOperationException("Scene layout " + name);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            void SelectTab(string id)
            {
                Button[] Tabs() => ((Panel)TravelBar.Children[0]).Children.OfType<Button>().ToArray();
                var tabs = Tabs();
                Check(tabs.Length == 6 && tabs.All(b => b.IsVisible), "six visible travel tabs");
                string target = "TravelTab" + id;
                Click(tabs.Single(b => AutomationProperties.GetAutomationId(b) == target));
                var selected = Tabs().Single(b => AutomationProperties.GetItemStatus(b) == UiText.Common.Selected);
                Check(AutomationProperties.GetAutomationId(selected) == target, "selected tab " + id);
            }
            Button Action(string id) => (Button)landmarkPage.FindName("Landmark" + id);
            string Draft() => form.CollectGenerated(() => Click(Action("Go"))).Single().Split('@')[0].Trim();
            var previous = form.CommandText;
            int queue = form.CommandQueue.Count;
            Search();
            Filter.Text = "蒙德城";
            OpenSelectedPage(selectedEntry);
            Check(current is PageScene && travelSection == TravelSection.Landmarks && TravelBar.IsVisible, "landmark search destination");
            Click(Action("Edit"));
            var editor = landmarkPage.Editor;
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            UpdateLayout();
            Check(editor.IsVisible && Action("Go").IsVisible && Draft() == "/tp 2281 221 -868 3", "inline coordinate draft");
            editor.Map.Clear();
            editor.Axes[0].Text = "~";
            editor.Axes[1].Text = "330";
            Check(Draft() == "/tp ~ 330 -868", "custom current map");
            void Paste(TextBox field, string text)
            {
                var paste = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), false, DataFormats.UnicodeText);
                field.RaiseEvent(paste);
                Check(paste.CommandCancelled, "whole coordinate paste handled");
            }
            Paste(editor.Axes[1], "/tp pos 13 42 -7 3");
            Check(Draft() == "/tp 13 42 -7 3" && form.CommandText == previous, "paste fills coordinates only");
            Paste(editor.Axes[2], "/tp 1 2 3 @999");
            Check(Draft() == "/tp 13 42 -7 3", "invalid paste leaves draft intact");
            Click(Action("Edit"));
            Check(Draft() == "/tp 2281 221 -868 3", "editing cannot change source");
            Paste(landmarkPage.Search, "1，2，3");
            Check(Draft() == "/tp 1 2 3", "search paste without a scene");
            Click(Action("Edit"));
            landmarkPage.Search.Text = "3";
            Check(Draft() is "/tp 0 400 0 3" or "/scene 3", "exact scene ID ahead of landmarks");
            landmarkPage.Search.Text = "清泉镇";
            var before = ((ListBox)landmarkPage.FindName("LandmarkList")).SelectedItem;
            SelectTab("Recent");
            Check(!Action("Go").IsEnabled, "empty history cannot replay selection");
            SelectTab("Bookmarks");
            Check(ReadTravelPoints(), "bookmark storage");
            var saved = travelPoints;
            try
            {
                travelPoints = new() { new TravelPoint { Name = "Sample", Coordinates = new[] { "~", "~20", "~" } } };
                landmarkPage.RefreshList();
                Check(Draft() == "/tp ~ ~20 ~", "relative bookmark");
            }
            finally { travelPoints = saved; landmarkPage.RefreshList(); }
            SelectTab("Landmarks");
            Check(landmarkPage.Search.Text == "清泉镇" && ((ListBox)landmarkPage.FindName("LandmarkList")).SelectedItem == before,
                "restore search and selection");
            catalogVisits.Remove(nameof(PageScene));
            SelectTab("Scene");
            Check(!useCards && !catalogLayout.IsVisible && selectedEntry.Key == "Scene/3", "compact raw list");
            Click(Parameters.Children.OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "SceneCoordinates"));
            var sceneEditor = Parameters.Children.OfType<TravelEditor>().Single();
            Paste(sceneEditor.Axes[1], "4 5 6 3");
            Check(form.CollectGenerated(MakeCommand).Single().StartsWith("/tp 4 5 6 3"), "custom raw landing");
            Results.SelectedItem = Results.Items.OfType<Entry>().First(e => e.Id == "5");
            Check(sceneCoordinateAction == null, "switching scene cannot inherit a coordinate draft");
            foreach (var kind in new[] { "Dungeon", "Cutscene" })
            {
                SelectTab(kind);
                Check(sceneCoordinateAction == null && !Parameters.Children.OfType<TravelEditor>().Any() &&
                    form.CollectGenerated(MakeCommand).Single().StartsWith(kind == "Dungeon" ? "/dungeon " : "/cutscene "), kind);
            }
            Check(form.CommandText == previous && form.CommandQueue.Count == queue, "no implicit send or queue");
            BrowseLandmarks("");
            sceneKind = "Scene";
            catalogVisits.Remove(nameof(PageScene));
            form.NavigateTo<PageHome>();
            Console.WriteLine("Scene layout checks passed");
        }
    }
}
