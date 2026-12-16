// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunWeatherTimeChecks()
        {
            static void Check(bool condition, string name)
            {
                if (!condition) throw new InvalidOperationException("Weather and time · " + name);
            }
            string Draft(Button button) => form.CollectGenerated(() =>
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))).Single();
            var before = form.CommandText;
            var previousFilters = WeatherFilters;
            int count = form.CommandQueue.Count;
            try
            {
                foreach (string keyword in new[] { "游戏时间", "恢復時間", "resume game time", "игровое время" })
                {
                    Search();
                    Filter.Text = keyword;
                    Check(selectedEntry is Feature && !Generate.IsEnabled, "find " + keyword);
                    OpenSelectedPage(selectedEntry);
                    Check(current is PageWeather && Title.Text == WeatherStudio.Caption &&
                        EditorSlot.Content is WeatherStudio, "open " + keyword);
                }
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var view = (WeatherStudio)EditorSlot.Content;
                view.MaxWidth = 610;
                UpdateLayout();
                Check(view.TimePanel.IsVisible && view.FreezeTime.ActualWidth > 0 && view.ResumeTime.ActualWidth > 0 &&
                    view.ClimateTiles.ActualWidth > 350 && view.WeatherList.ActualHeight > 0 &&
                    view.Search.ActualWidth >= 100 && view.ApplyWeather.ActualWidth >= 50, "narrow view");
                Check(!view.FreezeTime.IsKeyboardFocused && !view.ResumeTime.IsKeyboardFocused &&
                    AutomationProperties.GetName(view.FreezeTime) != AutomationProperties.GetName(view.ResumeTime),
                    "navigation never focuses a time action");
                var size = form.Size;
                bool drawerWasOpen = DockBar.Drawer.IsVisible;
                try
                {
                    form.Size = form.MinimumSize;
                    if (!drawerWasOpen) DockBar.ShowLog();
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    UpdateLayout();
                    var viewport = view.WeatherViewport;
                    double compactExtent = viewport.ExtentHeight;
                    double compact = view.WeatherList.ActualHeight;
                    Console.WriteLine($"Weather layout form={form.Width}x{form.Height} dock={DockBar.ActualHeight:F0} " +
                        $"viewport={viewport.ViewportHeight:F0}/{viewport.ExtentHeight:F0} " +
                        $"scenes={view.Scenes.ActualHeight:F0} weather={compact:F0}");
                    Check(DockBar.Drawer.IsVisible && viewport.ScrollableHeight > 0 &&
                        view.Scenes.ActualHeight >= 60 && compact >= 60, "expanded drawer keeps both lists available");
                    viewport.ScrollToBottom();
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    UpdateLayout();
                    foreach (var list in new[] { view.Scenes, view.WeatherList })
                    {
                        double top = list.TranslatePoint(new Point(), viewport).Y;
                        Check(top >= -1 && top + list.ActualHeight <= viewport.ActualHeight + 1,
                            list.Name + " is reachable by scrolling");
                        Check(list.Items.Count > 100 && list.ItemContainerGenerator.ContainerFromIndex(0) != null &&
                            list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) == null,
                            list.Name + " stays virtualized");
                    }
                    form.Size = new System.Drawing.Size(1150 * form.DeviceDpi / 96, 790 * form.DeviceDpi / 96);
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    UpdateLayout();
                    Console.WriteLine($"Weather expanded form={form.Width}x{form.Height} dock={DockBar.ActualHeight:F0} " +
                        $"viewport={viewport.ViewportHeight:F0}/{viewport.ExtentHeight:F0} " +
                        $"scenes={view.Scenes.ActualHeight:F0} weather={view.WeatherList.ActualHeight:F0}");
                    // A full receipt log grows with the window. Only the space left
                    // over after that and the minimum content height goes to the lists.
                    var growth = viewport.ViewportHeight - compactExtent;
                    Check(viewport.ScrollableHeight < 1 && growth > 0 && view.WeatherList.ActualHeight >= compact + growth - 1,
                        "weather lists grow in a larger window");
                }
                finally
                {
                    if (!drawerWasOpen) DockBar.Close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    form.Size = size;
                }
                Check(FocusPageSearch() && view.Search.IsKeyboardFocused, "Ctrl+F still targets weather");
                view.Scenes.SelectedIndex = 1;
                view.Search.Text = "3";
                int matches = view.WeatherList.Items.Count;
                Check(Draft(view.FreezeTime).StartsWith("/prop is_game_time_locked on") &&
                    Draft(view.ResumeTime).StartsWith("/prop is_game_time_locked off"), "freeze and resume");
                Check(view.Search.Text == "3" && view.Scenes.SelectedIndex == 1 && view.WeatherList.Items.Count == matches,
                    "weather filters survive time changes");
                Check(Draft(view.Lock).StartsWith("/prop is_weather_locked ") &&
                    Draft(view.Unlock).StartsWith("/prop is_weather_locked ") &&
                    Draft((Button)view.ClimateTiles.Children[1]).StartsWith("/weather "), "independent weather controls");
                Check(Draft((Button)view.ClimateTiles.Children[0]).Split('@')[0].Trim() ==
                    "/weather 0", "clear climate without sending none");

                var weather = (PageWeather)current;
                view.Search.Text = "1";
                Check(view.WeatherList.Items.Count > 0, "region search has results");
                Check(form.CollectGenerated(() => view.WeatherList.SelectedIndex = 0).Length == 0,
                    "selection alone is not a weather action");
                view.WeatherList.ScrollIntoView(view.WeatherList.SelectedItem);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                UpdateLayout();
                var row = (ListBoxItem)view.WeatherList.ItemContainerGenerator.ContainerFromIndex(0);
                void Pointer(RoutedEvent phase) => row.RaiseEvent(
                    new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = phase });
                string[] browsing = form.CollectGenerated(() =>
                {
                    Pointer(Mouse.PreviewMouseDownEvent);
                    Pointer(Mouse.PreviewMouseUpEvent);
                    view.Search.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(view.Search),
                        Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
                });
                Check(browsing.Length == 0 && view.ApplyWeather.IsEnabled &&
                    Draft(view.ApplyWeather).StartsWith("/weather "), "only Apply acts on a selected weather");
                view.Search.Text = "unknown-weather-78fc";
                Check(!view.ApplyWeather.IsEnabled && form.CollectGenerated(() =>
                    view.ApplyWeather.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))).Length == 0,
                    "filtering away the selected weather disables Apply");
                view.Search.Text = "1";
                view.WeatherList.SelectedIndex = 0;
                var settings = Properties.Settings.Default;
                bool includeUid = settings.IsIncludeUID;
                try
                {
                    var release = QuickInput.Capture(this, () => weather.GenerateClimate(1));
                    settings.IsIncludeUID = !includeUid;
                    Check(form.CollectGenerated(release).Length == 0, "target change cancels a pending gesture");
                }
                finally { settings.IsIncludeUID = includeUid; }
                form.SelectPage(form.Home);
                Check(form.CollectGenerated(() => view.FreezeTime.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))).Length == 0,
                    "discarded view cannot act");
                form.SelectPage(weather);
                var restored = (WeatherStudio)EditorSlot.Content;
                Check(restored.Search.Text == "1" && restored.Scenes.SelectedIndex == 1 &&
                    restored.WeatherList.SelectedIndex == 0 && restored.ApplyWeather.IsEnabled && form.CommandText == before,
                    "weather filters and selection restored silently");
                var scene = (PageScene)form.Pages[nameof(PageScene)];
                using var luna = new WeatherStudio(weather, scene, ServerFamily.LunaGC, null);
                Check(Draft((Button)luna.ClimateTiles.Children[0]).Split('@')[0].Trim() == "/weather 0" &&
                    Draft((Button)luna.ClimateTiles.Children[3]).StartsWith("/weather rain"), "LunaGC climate syntax");
                var shenFeatures = IndexFeatures(true);
                Check(shenFeatures.ContainsKey("天气") && !shenFeatures.ContainsKey("游戏时间") &&
                    !shenFeatures.ContainsKey("resume game time") && !shenFeatures.ContainsKey("冻结时间"),
                    "Open-Shen search excludes unavailable game time controls");
                int prepared = 0;
                GameOperation action = null;
                using var shen = new WeatherStudio(weather, scene, ServerFamily.OpenShen, op => { prepared++; action = op; });
                Check(shen.TimePanel.Visibility == Visibility.Collapsed && shen.RegionPanel.Visibility == Visibility.Collapsed &&
                    shen.WeatherTools.Visibility == Visibility.Collapsed && shen.AreaHint.Visibility == Visibility.Visible &&
                    shen.Scenes.Items.Count == 0 && shen.ClimateTiles.Children.Count == 7 && prepared == 0,
                    "Open-Shen only exposes the current area climates");
                for (int i = 0; i < shen.ClimateTiles.Children.Count; i++)
                {
                    var button = (Button)shen.ClimateTiles.Children[i];
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(prepared == i + 1 && action.Kind == OperationKind.Weather && action.Id == i,
                        "Open-Shen climate action " + i);
                }
                Check(form.CollectGenerated(() =>
                {
                    foreach (var button in new[] { shen.Query, shen.Lock, shen.Unlock, shen.FreezeTime, shen.ResumeTime })
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }).Length == 0 && prepared == 7, "hidden Java actions cannot send");
                Check(form.CommandText == before && form.CommandQueue.Count == count, "no implicit action");
                Console.WriteLine("Weather and time checks passed");
            }
            finally
            {
                form.SelectPage(form.Home);
                WeatherFilters = previousFilters;
            }
        }
    }
}
