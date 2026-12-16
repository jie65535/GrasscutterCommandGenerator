// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunSettingsChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Settings · " + name);
            }
            static IEnumerable<DependencyObject> Descendants(DependencyObject node)
            {
                yield return node;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Descendants(VisualTreeHelper.GetChild(node, i))) yield return child;
            }
            static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            static void Switch(CheckBox check, bool value)
            {
                check.IsChecked = value;
                Click(check);
            }
            T Find<T>(string id, DependencyObject root = null) where T : FrameworkElement =>
                Descendants(root ?? editor.View).OfType<T>().Single(x => AutomationProperties.GetAutomationId(x) == id);
            bool Selected(string id, DependencyObject root = null) =>
                AutomationProperties.GetItemStatus(Find<Button>(id, root)) == "✓";
            async Task Ready()
            {
                UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }

            var old = current;
            var theme = ThemeMode;
            var mode = Motion.Mode;
            var scene = Scene;
            var image = Settings.Default.CoverPath;
            var compact = Compact;
            var auto = form.AutoCopy;
            var proxy = (PageProxy)form.Pages[nameof(PageProxy)];
            var startup = proxy.StartWithApp;
            var keys = (PageHotKey)form.Pages[nameof(PageHotKey)];
            var global = keys.GlobalKeys;
            var picture = Common.GetAppDataFile("test-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                form.NavigateTo<PageSettings>();
                await Ready();
                foreach (string name in new[] { "Language", "Classic", "ClearIcons", "ChooseCover", "HomePins", "EditKeys", "EditProxy" })
                    Check(Find<Button>(name).Focusable, name);
                var opacity = Find<Slider>("TbWindowOpacity");
                Check(opacity.Minimum == 30 && opacity.Maximum == 100 && opacity.Value == 30, "restored opacity");
                opacity.Value = 100;
                Check(form.Opacity == 1, "full opacity");
                opacity.Value = 0;
                Check(opacity.Value == 30 && Math.Abs(form.Opacity - 0.30) < .001, "opacity lower bound");
                opacity.Value = 100;
                var editPages = Find<Expander>("EditPages");
                Check(!editPages.IsExpanded && editor.View.ColumnDefinitions.Count == 1, "single settings column");
                editPages.IsExpanded = true;
                await Ready();
                var handle = Find<Thumb>("MovePageGiveItem");
                Check(handle.InputHitTest(new Point(handle.ActualWidth / 2, handle.ActualHeight / 2)) != null, "drag surface accepts pointer input");
                var order = form.PageTabOrders.Select(p => p.Item1).ToArray();
                void Drag(double delta, bool cancel = false)
                {
                    handle.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
                    handle.RaiseEvent(new DragDeltaEventArgs(0, delta) { RoutedEvent = Thumb.DragDeltaEvent });
                    handle.RaiseEvent(new DragCompletedEventArgs(0, delta, cancel) { RoutedEvent = Thumb.DragCompletedEvent });
                }
                Drag(40, true);
                Check(form.PageTabOrders.Select(p => p.Item1).SequenceEqual(order), "cancel reorder");
                int oldPosition = visiblePages.FindIndex(p => p is PageGiveItem);
                int step = Group(visiblePages[oldPosition + 1]) == 0 ? 1 : -1;
                Drag(40 * step);
                Check(visiblePages[oldPosition + step] is PageGiveItem, "reorder in the sidebar");
                SetCompact(!compact);
                Check(visiblePages[oldPosition + step] is PageGiveItem && links[visiblePages[oldPosition + step]].IsVisible,
                    "compact sidebar keeps group order");
                SetCompact(compact);
                Drag(-40 * step);
                Check(visiblePages[oldPosition] is PageGiveItem, "restore order");
                Check(!Find<CheckBox>("ShowPageSettings").IsEnabled, "settings stays visible");
                var show = Find<CheckBox>("ShowPageSceneTag");
                Switch(show, false);
                Check(visiblePages.All(p => p is not PageSceneTag), "hide page");
                Switch(show, true);
                Check(visiblePages.Any(p => p is PageSceneTag), "show page");
                foreach (string name in new[] { "ChkTopMost", "TbWindowOpacity", "ChkIncludeUID", "NUDUid", "ChkListPages" })
                    Check(Find<FrameworkElement>(name).IsVisible, name);
                Check(Find<CheckBox>("OnlineIcons").IsChecked == catalogPrefs.Online &&
                    OnlineIcons.Enabled == catalogPrefs.Online, "online preference");
                Check(((DockPanel)catalogLayout.Parent).Children.OfType<Button>().Single() == catalogLayout,
                    "only the layout switch sits beside catalog search");
                Check(await catalogImages.Get("Item/201") != null, "bundled icons are always available");
                Check(Find<CheckBox>("GlobalKeys").IsChecked == global && Common.KeyGo.IsEnabled == global, "hotkeys");
                if (Common.KeyGo.Items.Count == 0)
                {
                    Switch(Find<CheckBox>("GlobalKeys"), !global);
                    Check(keys.GlobalKeys != global && Common.KeyGo.IsEnabled != global, "shared hotkey state");
                    Switch(Find<CheckBox>("GlobalKeys"), global);
                }
                var language = Find<Button>("Language");
                language.BringIntoView();
                Check(language.IsTabStop && (!form.ContainsFocus || language.Focus() &&
                    language.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next))), "keyboard navigation");

                Click(Find<Button>("ThemeDark"));
                Check(night && ThemeMode == "Dark" && Selected("ThemeDark"), "settings to header");
                Click(Theme);
                Check(!night && ThemeMode == "Light" && Selected("ThemeLight"), "header to settings");
                Click(Find<Button>("MotionOff"));
                Check(Motion.Mode == "Off" && Selected("MotionOff"), "motion off in settings");
                Click(Find<Button>("MotionOn"));
                Check(Motion.Mode == "On" && Selected("MotionOn"), "motion on in settings");

                Click(Wallpaper);
                var popup = (Popup)Wallpaper.Tag;
                var shortcuts = (Border)popup.Child;
                shortcuts.UpdateLayout();
                var ids = Descendants(shortcuts).OfType<ButtonBase>().Select(AutomationProperties.GetAutomationId)
                    .Where(id => !string.IsNullOrEmpty(id)).ToArray();
                Check(ids.SequenceEqual(new[] { "ClosePanel", "ThemeSystem", "ThemeLight", "ThemeDark",
                    "Cover0", "Cover1", "Cover2", "ChooseCover" }), "only quick appearance controls");
                Check(Selected("ThemeLight", shortcuts), "settings to popup");
                var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(shortcuts),
                    Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent };
                Find<Button>("ClosePanel", shortcuts).RaiseEvent(escape);
                Check(escape.Handled && !popup.IsOpen, "escape dismisses only the appearance panel");
                await Ready();
                Click(Wallpaper);
                popup = (Popup)Wallpaper.Tag;
                shortcuts = (Border)popup.Child;
                shortcuts.UpdateLayout();
                Click(Find<Button>("Cover2", shortcuts));
                Check(Scene == 2 && Selected("Cover2") && !popup.IsOpen, "scene from shortcut");
                await Ready();
                Click(Find<Button>("Cover1"));
                Check(Scene == 1 && Selected("Cover1") && !Find<Button>("ResetCover").IsEnabled, "built-in cover");
                var bitmap = new PngBitmapEncoder();
                bitmap.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgr32, null, new byte[8], 8)));
                using (var output = File.Create(picture)) bitmap.Save(output);
                SetCover(picture);
                Check(Settings.Default.CoverPath == picture && Find<Button>("ResetCover").IsEnabled && !Selected("Cover1"),
                    "custom cover");
                Click(Wallpaper);
                popup = (Popup)Wallpaper.Tag;
                shortcuts = (Border)popup.Child;
                shortcuts.UpdateLayout();
                Check(Selected("ChooseCover", shortcuts) && !Selected("Cover1", shortcuts), "custom background in popup");
                Click(Find<Button>("Cover1", shortcuts));
                Check(!popup.IsOpen && Settings.Default.CoverPath == "" && Selected("Cover1"), "restore without leaving popup");
                await Ready();
                SetCover(picture);
                Click(Find<Button>("ResetCover"));
                Check(Settings.Default.CoverPath == "" && Selected("Cover1"), "restore selected background");

                Switch(Find<CheckBox>("CompactRail"), !compact);
                Check(Compact != compact && RailWidth.Width.Value == (Compact ? 70 : 202), "sidebar width");
                Click(ToggleRail);
                Check(Compact == compact && Find<CheckBox>("CompactRail").IsChecked == compact, "sidebar shortcut");
                Check(Find<CheckBox>("AutoCopy").Content is TextBlock { Text: "生成命令后自动复制到剪贴板" }, "copy label explains trigger and destination");
                Switch(Find<CheckBox>("AutoCopy"), !auto);
                Check(form.AutoCopy != auto && DockBar.Auto.IsChecked == !auto, "auto copy");
                Switch(DockBar.Auto, auto);
                Check(form.AutoCopy == auto && Find<CheckBox>("AutoCopy").IsChecked == auto, "command bar shortcut");
                Switch(Find<CheckBox>("ProxyOnStartup"), !startup);
                Check(proxy.StartWithApp != startup && Settings.Default.AutoStartProxy != startup, "proxy preference");
                Switch(Find<CheckBox>("ProxyOnStartup"), startup);

                editor.View.Width = 420;
                await Ready();
                Check(editor.View.Children.Count == 1 && Find<Button>("Classic").IsVisible, "single column");
                editor.View.ClearValue(WidthProperty);
                await Ready();
                form.SelectPage(form.Home);
                await Ready();
                Check(PreferencesChanged == null, "detach on exit");
                form.NavigateTo<PageSettings>();
                await Ready();
                Check(Selected("Cover1") && Selected("MotionOn") && Selected("ThemeLight"), "reopen settings");
            }
            finally
            {
                proxy.StartWithApp = startup;
                keys.GlobalKeys = global;
                if (File.Exists(picture)) File.Delete(picture);
                form.AutoCopy = auto;
                DockBar.Auto.IsChecked = auto;
                Settings.Default.JournalScene = scene;
                SetCover(image);
                SetTheme(theme);
                SetCompact(compact);
                Motion.Select(mode);
                PreferencesChanged?.Invoke();
                form.SelectPage(old ?? form.Home);
            }
            Console.WriteLine("Settings checks passed");
        }
    }
}
