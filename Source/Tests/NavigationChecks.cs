// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

using GrasscutterTools.Game.Props;
using GrasscutterTools.Pages;
using F = System.Windows.Forms;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunNavigationChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Navigation " + name);
            }

            Search();
            var oldCommand = form.CommandText;
            int oldCount = form.CommandQueue.Count;
            foreach (string keyword in new[] { "角色配装", "配裝", "Loadouts", "Сборки", "地图", "Teyvat", "掉落编辑器", "连接", "10 pulls" })
            {
                Filter.Text = keyword;
                Check(selectedEntry is Feature && !Generate.IsVisible && !catalogPin.IsVisible, keyword);
                QueueSelection();
            }
            Filter.Text = "地图";
            Check(Results.Items.Count > 1, "Keep regular results alongside features");
            OpenSelectedPage(selectedEntry);
            Check(category == nameof(PageScene) && selectedEntry?.Key == "Scene/3", "Map opens on Teyvat");
            void LandmarkAction(string name) => ((Button)landmarkPage.FindName("Landmark" + name))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (string term in new[] { "离开秘境", "卡在深淵", "leave domain", "выйти из бездны", "蒙德城" })
            {
                Search();
                Filter.Text = term;
                Check(selectedEntry is Feature && !Generate.IsVisible, "Preview " + term);
                if (term == "离开秘境")
                    Check(Results.Items.OfType<Entry>().Any(e => e.Page is PageQuest), "Leave domain quest results retained");
                OpenSelectedPage(selectedEntry);
                Check(current is PageLandmarks && EditorSlot.Content == landmarkPage, "Return destination " + term);
                Check(form.CommandText == oldCommand && form.CommandQueue.Count == oldCount, "Preview only " + term);
                var draft = form.CollectGenerated(() => LandmarkAction("Go"));
                Check(draft.Length == 1 && draft[0].StartsWith("/tp 2281 221 -868 3"), "Request just the landmark teleport " + term);
            }
            Search();
            Filter.Text = "Dainichi Mikoshi";
            OpenSelectedPage(selectedEntry);
            Check(current is PageLandmarks && form.CollectGenerated(() => LandmarkAction("Go")).Single()
                .StartsWith("/tp 420 220 283 5"), "Cross-map landmark action");
            LandmarkAction("Edit");
            Check(selectedEntry?.Key == "Scene/5" && loadedDestination != null &&
                form.CollectGenerated(MakeCommand).Single().StartsWith("/tp 420 220 283 5"), "Cross-map landmark");
            Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Scene/3");
            Check(loadedDestination == null && sceneCoordinateAction == null && !includeSceneId,
                "A different scene cannot inherit the landmark action");
            Search();
            Filter.Text = "角色配装";
            OpenSelectedPage(selectedEntry);
            Check(EditorSlot.Content is LoadoutPicker, "Loadouts open without issuing a command");
            Check(form.CommandText == oldCommand && form.CommandQueue.Count == oldCount, "No side effects");
            Search();
            foreach (string keyword in new[] { "ＩＤ：１００２", "ID: #1002", "编号 1002", "#１００２" })
            {
                Filter.Text = keyword;
                Check(selectedEntry?.Key == "Avatar/1002", "Normalize pasted " + keyword);
            }
            foreach (string keyword in new[] { "ID", "abc 1002", "domain 1", "1,234", "/give 201" })
                Check(IdQuery.Normalize(keyword) == keyword, "No partial conversion " + keyword);

            static FrameworkElement FindRendered(DependencyObject parent, string control)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    if (child is FrameworkElement field && AutomationProperties.GetAutomationId(field) == control) return field;
                    if (FindRendered(child, control) is { } found) return found;
                }
                return null;
            }
            foreach (var (term, id) in new[]
            {
                ("地图解锁", "BtnUnlockMap"), ("openstate", "NUDOpenStateValue"), ("图标缓存", "OnlineIcons"),
                ("視窗置頂", "ChkTopMost"), ("глобальные горячие клавиши", "GlobalKeys"), ("动画", "MotionSystem"),
                ("page order", "ChkListPages"), ("自动复制", "AutoCopy"), ("clipboard", "AutoCopy"), ("UID", "ChkIncludeUID"),
                ("编辑侧栏页面", "ChkListPages"), ("編輯側邊欄頁面", "ChkListPages"),
                ("Edit sidebar pages", "ChkListPages"), ("Настроить страницы", "ChkListPages"),
                ("收起侧边栏", "CompactRail"), ("收合側邊欄", "CompactRail"),
                ("Collapse sidebar", "CompactRail"), ("Свернуть боковую панель", "CompactRail"),
                ("无限体力", "LblUnlimitedStamina"), ("不耗體力", "LblUnlimitedStamina"),
                ("unlimited stamina", "LblUnlimitedStamina"), ("остановить время", "ChkTimeFreeze"),
                ("god mode", "LblGodMode"), ("无限能量", "LblUnlimitedEnergy"), ("world level", "NUDWorldLevel")
            })
            {
                Search();
                Filter.Text = term;
                Check(selectedEntry is Feature, "Find " + term);
                OpenSelectedPage(selectedEntry);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var destination = FindRendered(EditorSlot, id);
                Check(destination != null && destination.IsVisible, "Reveal " + term);
                var point = destination.TranslatePoint(new Point(), EditorSlot);
                Check(point.Y < EditorSlot.ActualHeight && point.Y + destination.ActualHeight > 0, "Scroll to " + term);
                Check(!destination.IsKeyboardFocused && oldCommand == form.CommandText && form.CommandQueue.Count == oldCount, "No action for " + term);
            }

            form.SelectPage(form.Pages[nameof(PageSetProp)]);
            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
            var props = form.Pages[nameof(PageSetProp)];
            var list = (F.ComboBox)props.Controls.Find("CmbPlayerProperty", true).Single();
            var number = (F.NumericUpDown)props.Controls.Find("NUDPlayerPropertyValue", true).Single();
            int oldIndex = list.SelectedIndex;
            decimal oldValue = number.Value;
            void SelectProp(string id) => list.SelectedIndex = PlayerProperty.Values.FindIndex(v => v.Id == id);
            var changed = form.CollectGenerated(() =>
            {
                SelectProp("MAX_STAMINA");
                number.Value = 22000;
            });
            Check(changed.Length == 1 && changed[0].StartsWith("/prop max_stamina 22000"), "Change maximum deliberately");
            var clamped = form.CollectGenerated(() => SelectProp("IS_GAME_TIME_LOCKED"));
            Check(number.Value <= 1 && clamped.Length == 0, "Browsing an attribute with a smaller range never sends or prepares it");
            form.CollectGenerated(() =>
            {
                list.SelectedIndex = oldIndex;
                number.Value = oldValue;
            });
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            var choice = (ComboBox)FindRendered(EditorSlot, "CmbPlayerProperty");
            var toggle = (ToggleButton)Motion.Part(choice, "Toggle");
            var popup = (Popup)Motion.Part(choice, "PART_Popup");
            var numeric = ((StackPanel)FindRendered(EditorSlot, "NUDWorldLevel")).Children.OfType<DockPanel>()
                .Single().Children.OfType<TextBox>().Single();
            static void Press(UIElement target, Key key)
            {
                var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target),
                    Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                target.RaiseEvent(e);
                if (!e.Handled)
                {
                    e.RoutedEvent = Keyboard.KeyDownEvent;
                    target.RaiseEvent(e);
                }
            }
            TextBox SearchBox() => ((StackPanel)((ContentPresenter)Motion.Part(choice, "SearchHeader")).Content)
                .Children.OfType<TextBox>().Single();
            Check(!choice.IsEditable && choice.Items.Count == list.Items.Count && choice.Text == list.Text, "Projected choices");

            // Both the label and chevron must hit the same native button. After
            // closing, keyboard focus must not keep the pointer captured.
            foreach (var x in new[] { 15d, choice.ActualWidth - 14 })
            {
                var hit = (DependencyObject)choice.InputHitTest(new Point(x, choice.ActualHeight / 2));
                Check(hit == toggle || toggle.IsAncestorOf(hit), "Whole face has one toggle");
                var peer = new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(toggle);
                var button = (System.Windows.Automation.Provider.IToggleProvider)peer;
                button.Toggle();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(choice.IsDropDownOpen && popup.IsOpen && SearchBox().IsVisible, "Open selector");
                button.Toggle();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(!choice.IsDropDownOpen && !popup.IsOpen && !choice.IsMouseCaptureWithin, "Release on close");
                choice.Focus();
                var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
                    { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                choice.RaiseEvent(wheel);
                Check(wheel.Handled && list.SelectedIndex == oldIndex, "Scrolling a closed choice leaves the property alone");
                numeric.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = Mouse.PreviewMouseUpEvent });
                Check(form.CommandText == oldCommand, "Release after outside click does not apply a number");
                numeric.Focus();
                Check(!choice.IsDropDownOpen && !choice.IsMouseCaptureWithin && list.SelectedIndex == oldIndex,
                    "Focus elsewhere after closing");
            }

            Press(choice, Key.Down);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            var search = SearchBox();
            search.Text = "___unknown___";
            Check(!choice.HasItems && list.SelectedIndex == oldIndex, "No results leaves source unchanged");
            Press(search, Key.Escape);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(!choice.IsDropDownOpen && choice.SelectedIndex == oldIndex && choice.Text == list.Text &&
                choice.Items.Count == list.Items.Count && !choice.IsMouseCaptureWithin, "Cancel restores options and selection");

            Press(choice, Key.Space);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            search = SearchBox();
            var stamina = PlayerProperty.Values.Single(p => p.Id == "MAX_STAMINA");
            search.Text = stamina.Name;
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(choice.IsDropDownOpen && choice.Items.Count == 1 && list.SelectedIndex == oldIndex, "Filter does not commit");
            Press(search, Key.Enter);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(!choice.IsDropDownOpen && list.SelectedItem == stamina && choice.Text == stamina.Name &&
                choice.SelectedIndex == list.SelectedIndex && !choice.IsMouseCaptureWithin, "Commit original item by keyboard");

            var valuePanel = (StackPanel)FindRendered(EditorSlot, "NUDPlayerPropertyValue");
            var valueBox = valuePanel.Children.OfType<DockPanel>().Single().Children.OfType<TextBox>().Single();
            var on = FindRendered(EditorSlot, "BtnPlayerPropertyOn");
            var off = FindRendered(EditorSlot, "BtnPlayerPropertyOff");
            Check(valuePanel.IsVisible && !on.IsVisible && !off.IsVisible, "Numeric property only offers a number");
            valueBox.Focus();
            foreach (string invalid in new[] { "1,2", "1.5", "24001" })
            {
                valueBox.Text = invalid;
                Check(number.Value == oldValue && AutomationProperties.GetHelpText(valueBox).Contains("24000"),
                    "Invalid value keeps the old draft and shows the range");
            }
            bool edited = false;
            EventHandler observe = (_, _) => edited = EditingText;
            number.ValueChanged += observe;
            var typed = form.CollectGenerated(() => valueBox.Text = "22000");
            number.ValueChanged -= observe;
            Check(edited && !EditingText && typed.Length == 1 && typed[0].StartsWith("/prop max_stamina 22000"),
                "Text editing cannot request modifier-key execution");
            choice.Focus();
            SelectProp("IS_GAME_TIME_LOCKED");
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(!valuePanel.IsVisible && on.IsVisible && off.IsVisible, "Binary property offers explicit on and off");
            form.CollectGenerated(() => { list.SelectedIndex = oldIndex; number.Value = oldValue; });
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(form.CommandText == oldCommand && form.CommandQueue.Count == oldCount, "Browsing never invokes");
            choice.IsDropDownOpen = true;
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            form.SelectPage(form.Home);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(!choice.IsDropDownOpen && !popup.IsOpen && !choice.IsMouseCaptureWithin, "Release when changing page");
            using var management = new PageManagement();
            management.CreateControl();
            management.OnLoad();
            var permissions = (F.ComboBox)management.Controls.Find("CmbPerm", true).Single();
            using var projection = new PageEditor(management);
            using var overlay = AddTestOverlay(projection.View);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            var editable = (ComboBox)FindRendered(projection.View, "CmbPerm");
            var input = (TextBox)Motion.Part(editable, "PART_EditableTextBox");
            editable.SelectedIndex = 0;
            var first = permissions.GetItemText(permissions.Items[0]);
            Check(input.Text == first, "Editable selection");
            input.Focus();
            input.Text = "custom.permission";
            Check(permissions.Text == input.Text && editable.SelectedIndex == -1, "Editing clears stale selection");
            editable.SelectedIndex = 0;
            Check(input.Text == first && permissions.Text == first, "Reselect same permission after editing");
            Console.WriteLine("Global navigation and dropdown checks passed");
        }
    }
}
