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
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using Keys = System.Windows.Forms.Keys;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunHotKeyChecks()
        {
            static void Check(bool value, string detail)
            {
                if (!value) throw new InvalidOperationException("Shortcut capture · " + detail);
            }
            static FrameworkElement Find(FrameworkElement node, string id)
            {
                if (AutomationProperties.GetAutomationId(node) == id) return node;
                foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<FrameworkElement>())
                    if (Find(child, id) is { } match) return match;
                return null;
            }
            var local = new KeyGo(IntPtr.Zero);
            local.Items.Add(new HotKeyItem("invalid", "", "notakey"));
            local.Items.Add(new HotKeyItem("plain", "", "A"));
            local.Items.Add(new HotKeyItem("combined", "", "Shift+Ctrl+A"));
            local.Items.Add(new HotKeyItem("windows", "", "Win + J"));
            Check(local.MatchLocal(Keys.A, false)?.Tag == "plain" && local.MatchLocal(Keys.Control | Keys.A, false) == null,
                "Select all cannot trigger plain A");
            Check(local.MatchLocal(Keys.Control | Keys.Shift | Keys.A, false)?.Tag == "combined" &&
                local.MatchLocal(Keys.Control | Keys.Shift | Keys.Alt | Keys.A, false) == null, "Exact modifier set");
            Check(local.MatchLocal(Keys.J, false) == null && local.MatchLocal(Keys.J, true)?.Tag == "windows",
                "Windows modifier must be present");
            int triggered = 0;
            local.HotKeyTriggerEvent += (_, _) => triggered++;
            local.ProcessHotKey(0);
            local.Items[1].HotKeyId = 42;
            local.ProcessHotKey(42);
            Check(triggered == 0, "unregistered IDs and late global events cannot execute a local shortcut");
            Check(form.HandleShortcut(Keys.F5, repeat: true), "Held run shortcut is consumed");
            var page = (PageHotKey)form.Pages[nameof(PageHotKey)];
            var previous = current;
            var get = page.GetCommand;
            var set = page.SetCommand;
            var source = Common.KeyGo;
            int count = source.Items.Count;
            Check(!source.IsEnabled, "requires an offline fixture");
            string draft = "";
            page.GetCommand = () => draft;
            page.SetCommand = (verb, _) => draft = verb;
            try
            {
                form.SelectPage(page);
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var name = (TextBox)Find(editor.View, "TxtTag");
                var keys = (TextBox)Find(editor.View, "TxtHotKey");
                var apply = (Button)Find(editor.View, "BtnAddOrUpdate");
                var remove = (Button)Find(editor.View, "BtnRemove");
                var list = (ListBox)Find(editor.View, "LvHotKeyList");
                var hint = (TextBlock)Find(editor.View, "ShortcutFeedback");
                void Click(Button action) => action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                void Press(Key key) => keys.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(keys), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Check(keys.IsReadOnly && TextField.GetClearable(name) && TextField.GetClearable(keys) &&
                    new[] { name, keys }.All(box => TextField.GetHint(box).Length != 0 &&
                        AutomationProperties.GetLabeledBy(box) is TextBlock { IsVisible: true }), "visible labels and hints");
                name.Clear();
                keys.Clear();
                Check(new[] { name, keys }.All(box => TextField.Of(box)?.Children.OfType<TextBlock>()
                    .Any(t => t.IsVisible && t.Text == TextField.GetHint(box)) == true), "visible template hints");
                Click(apply);
                Check(source.Items.Count == count && !remove.IsEnabled, "empty name");
                name.Text = "Fixture A";
                keys.Focus();
                Check(IsEditingHotKey && hint.Text.Contains("Esc"), "recording");
                Press(Key.LeftShift);
                Check(keys.Text.Length == 0, "modifier alone");
                // Synthetic KeyEventArgs still report modifiers held on the physical keyboard.
                for (int i = 0; i < 80 && Keyboard.Modifiers != ModifierKeys.None; ++i)
                    await Task.Delay(25);
                Check(Keyboard.Modifiers == ModifierKeys.None, "physical modifiers still held");
                Press(Key.F8);
                Check(keys.Text == "F8", "ordinary key, received " + keys.Text);
                Check(TextField.Of(keys).ClearButton.IsVisible, "show clear button while recording");
                Click(TextField.Of(keys).ClearButton);
                Check(keys.Text.Length == 0 && keys.IsKeyboardFocused, "clear and resume recording");
                Press(Key.F8);
                Press(Key.Escape);
                Check(keys.Text.Length == 0, "cancel");
                keys.Focus();
                Press(Key.F8);
                Click(apply);
                Check(source.Items.Count == count, "empty command");
                draft = "/fixture-a";
                keys.Text = "Shift + Ctrl + J";
                Click(apply);
                Check(source.Items.Count == count + 1 && source.Items.Last().HotKeyId == 0 && remove.IsEnabled, "local add");
                var item = source.Items.Last();
                name.Text = "Fixture B";
                keys.Text = "Ctrl+Shift+J";
                Click(apply);
                Check(source.Items.Count == count + 1 && hint.Text.Contains(item.Tag), "duplicate modifiers in another order");
                keys.Focus();
                item.HotKeyId = 731;
                try { PreviewRegisteredHotKey(731); }
                finally { item.HotKeyId = 0; }
                Check(keys.Text == item.HotKey, "preview a registered chord without execution");
                name.Text = "Fixture A";
                keys.Clear();
                Click(apply);
                Check(source.Items.Last().HotKey == "Shift + Ctrl + J", "clear leaves the saved binding alone");
                keys.Text = "F9";
                draft = "/fixture-b";
                Click(apply);
                Check(source.Items.Count == count + 1 && source.Items.Last().Commands == draft && source.Items.Last().HotKey == "F9",
                    "same-name update");
                draft = "";
                name.Clear();
                keys.Clear();
                list.SelectedIndex = count;
                Check(name.Text == "Fixture A" && keys.Text == "F9" && draft == "/fixture-b" && source.Items.Last().IsEnabled,
                    "selecting a shortcut restores its fields without disabling it");
                var check = (CheckBox)((DockPanel)list.Items[count]).Children[0];
                check.IsChecked = false;
                check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Check(!source.Items.Last().IsEnabled, "checkbox alone disables a shortcut");
                page.AddNewHotKey("Fixture A");
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(keys.Text.Length == 0, "entry from the command library starts without a stale key");
                Click(remove);
                Check(source.Items.Count == count && !remove.IsEnabled, "remove");
            }
            finally
            {
                page.GetCommand = get;
                page.SetCommand = set;
                form.SelectPage(previous);
            }
        }
    }
}
