// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunLandmarkPageChecks()
        {
            static void Check(bool value, string name)
            {
                if (!value) throw new InvalidOperationException("Landmark page: " + name);
            }
            BrowseLandmarks("");
            string command = form.CommandText;
            int queue = form.CommandQueue.Count;
            var link = form.Pages[nameof(PageScene)];
            Check(Group(link) == 1 && links.ContainsKey(link), "navigation entry in world section");
            links[link].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(current == link && EditorSlot.Content == landmarkPage, "embedded page");
            TControl Find<TControl>(string id) => (TControl)landmarkPage.FindName("Landmark" + id);
            void Click(string id) => Find<Button>(id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var size = form.Size;
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var list = Find<ListBox>("List");
                var search = Find<TextBox>("Search");
                var scene = Find<ComboBox>("Scene");
                var region = Find<ComboBox>("Region");
                var all = list.Items.Cast<Landmark>().ToArray();
                Check(FocusPageSearch() && search.IsKeyboardFocused, "Ctrl+F");
                Check(all.Length == ReadLandmarks().Count && all.Length > 900, "all points by default");
                list.ScrollIntoView(list.SelectedItem);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                UpdateLayout();
                Check(list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) != null &&
                    Enumerable.Range(0, all.Length).Count(i => list.ItemContainerGenerator.ContainerFromIndex(i) != null) < 100,
                    "virtualized results at restored selection");
                var kinds = Find<ComboBox>("Kind");
                foreach (var kind in LandmarkKinds)
                {
                    kinds.SelectedIndex = Array.IndexOf(LandmarkKinds, kind) + 1;
                    Check(list.Items.Count > 0 && list.Items.Cast<Landmark>().SequenceEqual(all.Where(p => p.Kind == kind)), kind);
                }
                kinds.SelectedIndex = 0;
                search.Text = "springvale 清泉镇";
                Check(list.Items.Count > 0 && list.Items.Count < all.Length, "multiple tokens in different languages");
                search.Clear();
                var sample = all.First(p => p.Kind == "waypoint" && !string.IsNullOrWhiteSpace(p.Region));
                list.SelectedItem = sample;
                scene.SelectedIndex = 1 + Array.IndexOf(all.Select(p => p.Point.SceneId).Distinct().ToArray(), sample.Point.SceneId);
                region.SelectedItem = sample.Region;
                var expected = all.Where(p => p.Point.SceneId == sample.Point.SceneId && p.Region == sample.Region).ToArray();
                Check(region.SelectedIndex > 0 && list.Items.Cast<Landmark>().SequenceEqual(expected), "scene and region");
                search.Text = "#" + sample.PointId;
                Check(list.Items.Cast<Landmark>().SequenceEqual(expected.Where(p => p.PointId == sample.PointId)), "exact point id");
                Check(list.SelectedItem == sample && Find<TextBlock>("Name").Text == sample.Name &&
                    "XYZ".Select(axis => Find<TextBlock>(axis.ToString()).Text).SequenceEqual(sample.Point.Coordinates),
                    "selection and coordinate precision");
                kinds.SelectedIndex = Array.IndexOf(LandmarkKinds, "waypoint") + 1;
                search.Text = "no-such-landmark-78fc";
                Check(list.Items.Count == 0 && !Find<Button>("Edit").IsEnabled && !Find<Button>("Go").IsEnabled &&
                    !Find<Button>("Queue").IsEnabled && Find<Button>("Reset").IsVisible,
                    "no stale action");
                Click("Reset");
                Check(list.Items.Count == all.Length && scene.SelectedIndex == 0 && region.SelectedIndex == 0 &&
                    search.Text == "" && Find<Button>("Go").IsEnabled, "one-click recovery");
                form.Size = form.MinimumSize;
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                UpdateLayout();
                Check(list.ActualHeight > 70 && list.ActualWidth > 180, "compact layout");
                Check(Find<Button>("Go").IsVisible && Find<Button>("Go").ActualWidth > 100, "compact teleport");
                var x = Find<TextBlock>("X");
                var z = Find<TextBlock>("Z");
                var editor = Find<Button>("Edit");
                var preview = Find<Border>("Preview");
                var scroll = Find<ScrollViewer>("Details");
                double overlap = z.TranslatePoint(new Point(0, z.ActualHeight), editor).Y;
                double stagger = x.TranslatePoint(new Point(), z).Y;
                Console.WriteLine($"Landmark compact layout: form={form.Width}x{form.Height}, " +
                    $"dock={DockBar.ActualHeight:F0}, preview={preview.ActualWidth:F0}x{preview.ActualHeight:F0}, " +
                    $"details={scroll.ViewportHeight:F0}/{scroll.ExtentHeight:F0}, overlap={overlap:F1}, " +
                    $"axis offset={stagger:F1}, point={(list.SelectedItem as Landmark)?.Key}");
                Check(overlap <= 1 && Math.Abs(stagger) < 1, "compact coordinates fit above the action");
                // Reproduce the reduced height of a populated command dock when run alone.
                double previousMaximum = preview.MaxHeight;
                try
                {
                    preview.MaxHeight = 105;
                    UpdateLayout();
                    scroll.ScrollToBottom();
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    UpdateLayout();
                    Check(scroll.VerticalOffset > 0 && !scroll.IsAncestorOf(z) &&
                        z.TranslatePoint(new Point(0, z.ActualHeight), editor).Y <= 1 &&
                        Math.Abs(x.TranslatePoint(new Point(), z).Y) < 1,
                        "coordinates stay visible while details scroll");
                }
                finally { preview.MaxHeight = previousMaximum; }
                Check(landmarkPage.Editor == null, "browsing does not start editing");
                Search();
                Filter.Text = "观景点";
                OpenSelectedPage(selectedEntry);
                Check(current == link && list.Items.Cast<Landmark>().All(p => p.Kind == "viewpoint"), "photo search");
                var choice = (Landmark)list.Items[list.Items.Count - 1];
                list.SelectedItem = choice;
                void Toggle(string id, bool state)
                {
                    var box = Find<CheckBox>(id);
                    box.IsChecked = state;
                    box.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                }
                Toggle("Visited", true);
                Check(choice.Visited && CatalogPreferences.Load().VisitedViewpoints.Contains(choice.Key), "local visit");
                Toggle("Unvisited", true);
                Check(!list.Items.Contains(choice) && Find<TextBlock>("Count").Text.Contains("1 / "), "unvisited filter");
                Toggle("Unvisited", false);
                list.SelectedItem = choice;
                Toggle("Visited", false);
                Check(!choice.Visited && !CatalogPreferences.Load().VisitedViewpoints.Contains(choice.Key), "undo visit");
                var draft = form.CollectGenerated(() => Click("Go"));
                Check(draft.Single().StartsWith("/tp " + string.Join(" ", choice.Point.Coordinates) +
                    " " + choice.Point.SceneId), "direct teleport draft");
                list.ScrollIntoView(choice);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                UpdateLayout();
                var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(choice);
                void FirstClick() => row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,
                    Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });
                void DoubleClick(DependencyObject source, MouseButton button) =>
                    list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
                        { RoutedEvent = Control.PreviewMouseDoubleClickEvent, Source = source });
                Check(row?.IsSelected == true && form.CollectGenerated(() =>
                {
                    FirstClick();
                    DoubleClick(list, MouseButton.Left);
                    FirstClick();
                    DoubleClick(row, MouseButton.Right);
                    DoubleClick(row, MouseButton.Left);
                    list.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list),
                        Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                }).Length == 0, "ignore blank space, right-click, unmatched click and Enter");
                var settings = Properties.Settings.Default;
                bool previousUidMode = settings.IsIncludeUID;
                try
                {
                    FirstClick();
                    settings.IsIncludeUID = !previousUidMode;
                    Check(form.CollectGenerated(() => DoubleClick(row, MouseButton.Left)).Length == 0,
                        "the second click cannot teleport a different target");
                }
                finally { settings.IsIncludeUID = previousUidMode; }
                Check(form.CollectGenerated(() =>
                {
                    FirstClick();
                    DoubleClick(row, MouseButton.Left);
                    DoubleClick(row, MouseButton.Left);
                }).SequenceEqual(draft), "only a complete left double-click on the selected row teleports once");
                Click("Edit");
                Check(current == link && EditorSlot.Content == landmarkPage &&
                    landmarkPage.Editor.Read().Coordinates.SequenceEqual(choice.Point.Coordinates), "adjust in place");
                Check(form.CollectGenerated(() => Click("Go")).SequenceEqual(draft), "edit keeps the same target");
                Click("Edit");
                Check(landmarkPage.Editor == null && list.SelectedItem == choice && list.Items.Count < all.Length, "return to selection");
                form.SelectPage(form.Home);
                Check(form.CollectGenerated(() => Click("Go")).Length == 0, "hidden landmark page cannot teleport");
                form.SelectPage(link);
                Check(form.CommandText == command && form.CommandQueue.Count == queue, "no implicit command");
            }
            finally { form.Size = size; }
        }
    }
}
