// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
            Button Target(string id) => Parameters.Children.OfType<UniformGrid>().SelectMany(g => g.Children.OfType<Button>())
                .Single(b => AutomationProperties.GetAutomationId(b) == id);
            var previous = form.CommandText;
            int queue = form.CommandQueue.Count;
            Search();
            Filter.Text = "蒙德城";
            OpenSelectedPage(selectedEntry);
            Check(current is PageLandmarks, "landmark search destination");
            Click((Button)landmarkPage.FindName("LandmarkEdit"));
            Check(editingCoordinates, "coordinates expanded on edit");
            Click(Parameters.Children.OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "EditCoordinates"));
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            UpdateLayout();
            var summary = Parameters.Children.OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "EditCoordinates");
            double gap = Generate.TranslatePoint(new Point(), this).Y - summary.TranslatePoint(new Point(0, summary.ActualHeight), this).Y;
            Check(summary.IsVisible && gap >= 0 && gap < 72, "action stays adjacent to destination");
            Check(form.CollectGenerated(MakeCommand).Single().StartsWith("/tp 2281 221 -868 3"), "landmark");
            Click(Target("SceneDefault"));
            var command = form.CollectGenerated(MakeCommand).Single();
            Check(!summary.IsVisible && (command.StartsWith("/tp 0 400 0 3") || command.StartsWith("/scene 3")), "default");
            Click(Target("SceneCoordinates"));
            Click(summary);
            var details = Parameters.Children.OfType<StackPanel>().Single(p => p.IsVisible && p.Children.OfType<CheckBox>().Any());
            var include = details.Children.OfType<CheckBox>().Single();
            include.IsChecked = false;
            include.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var axes = details.Children.OfType<UniformGrid>().SelectMany(g => g.Children.OfType<StackPanel>())
                .SelectMany(p => p.Children.OfType<TextBox>()).ToArray();
            axes[0].Text = "~";
            axes[1].Text = "330";
            Check(form.CollectGenerated(MakeCommand).Single().Split('@')[0].Trim() == "/tp ~ 330 -868", "custom current map");
            RestoreTravelPoint(new TravelPoint { Name = "Sample", Coordinates = new[] { "~", "~20", "~" } });
            Check(form.CollectGenerated(MakeCommand).Single().Split('@')[0].Trim() == "/tp ~ ~20 ~", "relative bookmark");
            foreach (var kind in new[] { "Dungeon", "Cutscene" })
            {
                Click(catalogTools.Children.OfType<UniformGrid>().SelectMany(g => g.Children.OfType<Button>()).Single(b => (string)b.Tag == kind));
                Check(sceneCoordinateAction == null && !Parameters.Children.OfType<UniformGrid>().Any() &&
                    form.CollectGenerated(MakeCommand).Single().StartsWith(kind == "Dungeon" ? "/dungeon " : "/cutscene "), kind);
            }
            Check(form.CommandText == previous && form.CommandQueue.Count == queue, "no implicit send or queue");
            coordinateMode = editingCoordinates = includeSceneId = false;
            sceneKind = "Scene";
            catalogVisits.Remove(nameof(PageScene));
            form.NavigateTo<PageHome>();
            Console.WriteLine("Scene layout checks passed");
        }
    }
}
