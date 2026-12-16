// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal bool IsEditingHotKey => current is PageHotKey && editor?.EditingShortcut == true;

        // Registered combinations arrive as WM_HOTKEY, bypassing the WPF key event.
        internal void PreviewRegisteredHotKey(int id)
        {
            if (IsEditingHotKey && id > 0)
                editor.PreviewShortcut(Common.KeyGo.Items.Find(item => item.HotKeyId == id)?.HotKey);
        }
    }

    internal sealed partial class PageEditor
    {
        private TextBox shortcutName, shortcutKeys;
        internal bool EditingShortcut => shortcutName?.IsKeyboardFocusWithin == true || shortcutKeys?.IsKeyboardFocusWithin == true;

        internal void PreviewShortcut(string keys)
        {
            if (shortcutKeys?.IsKeyboardFocused == true && !string.IsNullOrWhiteSpace(keys)) shortcutKeys.Text = keys;
        }

        internal void HotKeyList(F.CheckBox global, F.ListView source)
        {
            var body = SectionCard(0, UiText.Automation.Shortcuts);
            var toggle = (CheckBox)Switch(global);
            toggle.Margin = new Thickness(0,0,0,4);
            AutomationProperties.SetAutomationId(toggle, global.Name);
            body.Children.Add(toggle);
            var empty = EmptyAutomationList(body, "Item/107",
                UiText.Automation.NoShortcutsYet,
                UiText.Automation.VisitAFavoriteSpotOftenAssignA);
            var info = TaskLabel(UiText.Automation.SelectANameToEditCheckThe);
            info.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            body.Children.Add(info);
            var list = NewList(double.NaN);
            list.Margin = new Thickness(0,8,0,0);
            FillList(list, 0);
            AutomationProperties.SetAutomationId(list, source.Name);
            body.Children.Add(list);

            // Selecting the text loads a shortcut for editing. Only its checkbox toggles it.
            list.SelectionChanged += (_, _) => Change(() =>
            {
                source.SelectedIndices.Clear();
                if (list.SelectedIndex >= 0) source.Items[list.SelectedIndex].Selected = true;
            });
            source.ItemChecked += Schedule;
            detach.Add(() => source.ItemChecked -= Schedule);
            bindings.Add(() =>
            {
                string label = UiText.Common.EnableGlobalHotkeys;
                ((TextBlock)toggle.Content).Text = label;
                AutomationProperties.SetName(toggle, label);
                toggle.IsEnabled = global.Enabled && (usesOpenCommand || global.Checked);
                list.Visibility = source.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                info.Visibility = usesOpenCommand ? list.Visibility : Visibility.Collapsed;
                empty.Visibility = source.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                while (list.Items.Count > source.Items.Count) list.Items.RemoveAt(list.Items.Count - 1);
                for (int i = 0; i < source.Items.Count; i++)
                {
                    if (list.Items.Count == i)
                    {
                        int index = i;
                        var check = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,9,0) };
                        check.Click += (_, _) => Change(() =>
                        {
                            if (usesOpenCommand || check.IsChecked != true) source.Items[index].Checked = check.IsChecked == true;
                        });
                        var command = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
                        command.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                        var details = new StackPanel { Children = { new TextBlock { TextWrapping = TextWrapping.Wrap }, command } };
                        list.Items.Add(new DockPanel { Children = { check, details } });
                    }
                    var entry = source.Items[i];
                    var row = (DockPanel)list.Items[i];
                    var enabled = (CheckBox)row.Children[0];
                    enabled.IsChecked = entry.Checked;
                    enabled.IsEnabled = usesOpenCommand || entry.Checked;
                    AutomationProperties.SetName(enabled, entry.Text);
                    var title = entry.Text + "  ·  " + entry.SubItems[1].Text;
                    var labels = ((StackPanel)row.Children[1]).Children;
                    ((TextBlock)labels[0]).Text = title;
                    ((TextBlock)labels[1]).Text = entry.SubItems[2].Text;
                    row.ToolTip = entry.SubItems[2].Text;
                    AutomationProperties.SetName(row, title);
                }
                list.SelectedIndex = source.SelectedIndices.Count == 0 ? -1 : source.SelectedIndices[0];
            });
        }

        internal void HotKeyForm(F.TextBox tag, F.TextBox keys, Func<string> command,
            Action<string, string, string> save, F.Button remove)
        {
            Capture = keys;
            var body = SectionCard(1, UiText.Automation.AssignAShortcut);

            var showAction = ActionPreview(body, "ShortcutCommand");
            TextBox FieldWithLabel(F.TextBox source, string label, string hint)
            {
                var caption = TaskLabel(label);
                caption.Margin = new Thickness(0,9,0,4);
                caption.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                var input = (TextBox)Input(source);
                TextField.SetHint(input, hint);
                TextField.SetClearable(input, true);
                AutomationProperties.SetAutomationId(input, source.Name);
                AutomationProperties.SetLabeledBy(input, caption);
                AutomationProperties.SetHelpText(input, hint);
                body.Children.Add(caption);
                body.Children.Add(input);
                source.TextChanged += Schedule;
                detach.Add(() => source.TextChanged -= Schedule);
                return input;
            }
            shortcutName = FieldWithLabel(tag, UiText.Automation.Name,
                UiText.Automation.EGReturnToTown);
            shortcutKeys = FieldWithLabel(keys, UiText.Automation.Shortcut,
                UiText.Automation.ClickAndPressKeysEGCtrl);
            InputMethod.SetIsInputMethodEnabled(shortcutKeys, false);
            TextField.AllowReadOnlyClear(shortcutKeys);
            string before = "";
            var feedback = new TextBlock { Margin = new Thickness(1,8,1,0), FontSize = 13, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(feedback, "ShortcutFeedback");
            body.Children.Add(feedback);
            var actions = new UniformGrid { Rows = 1, Margin = new Thickness(0,12,0,0) };
            Button apply = null, delete = null;
            apply = ActionButton("", Apply, true);
            delete = ActionButton(UiText.Automation.Remove, () =>
            {
                remove.PerformClick();
                if (Existing() != null) return;
                shortcutKeys.Clear();
                shortcutName.Clear();
                Tell(UiText.Automation.ShortcutRemoved);
            });
            apply.Margin = new Thickness(0,0,4,0);
            delete.Margin = new Thickness(4,0,0,0);
            AutomationProperties.SetAutomationId(apply, "BtnAddOrUpdate");
            AutomationProperties.SetAutomationId(delete, remove.Name);
            actions.Children.Add(apply);
            actions.Children.Add(delete);
            body.Children.Add(actions);

            HotKeyItem Existing() => Common.KeyGo.Items.Find(item => item.Tag == shortcutName.Text.Trim());
            void Tell(string text, bool problem = false)
            {
                feedback.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
                feedback.SetResourceReference(TextBlock.ForegroundProperty, problem ? "WarningText" : "Subtle");
                if (feedback.Text == text) return;
                feedback.Text = text;
                if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                    UIElementAutomationPeer.CreatePeerForElement(feedback)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            void UpdateActions()
            {
                var item = Existing();
                var draft = usesOpenCommand ? command() : item?.Commands;
                bool exists = item != null;
                body.IsEnabled = usesOpenCommand || exists;
                shortcutName.IsReadOnly = !usesOpenCommand;
                // Updating an enabled binding immediately registers the replacement with Windows.
                shortcutKeys.IsEnabled = usesOpenCommand || item?.IsEnabled == false;
                showAction(draft, exists && item.Commands == draft);
                apply.IsEnabled = shortcutKeys.IsEnabled && !string.IsNullOrWhiteSpace(draft);
                ((TextBlock)apply.Content).Text = exists ? UiText.Common.Update : UiText.Automation.Add;
                delete.IsEnabled = exists;
            }
            string Conflict()
            {
                if (!KeyGo.ReadShortcut(shortcutKeys.Text, out var code))
                    return UiText.Automation.PressAKeyOptionallyWithCtrlAlt;
                var duplicate = Common.KeyGo.Items.Find(item => item.Tag != shortcutName.Text.Trim() &&
                    KeyGo.ReadShortcut(item.HotKey, out var other) && other == code);
                return duplicate == null ? null : UiText.Automation.AlreadyAssignedToChooseAnother(duplicate.Tag);
            }
            void Describe()
            {
                UpdateActions();
                if (shortcutKeys.Text.Length != 0 && Conflict() is { } issue) Tell(issue, true);
                else if (shortcutKeys.IsKeyboardFocused)
                    Tell(UiText.Automation.ListeningPressNewKeysToReplaceEsc);
                else Tell("");
            }
            void Apply()
            {
                if (!usesOpenCommand && Existing()?.IsEnabled != false) return;
                string name = shortcutName.Text.Trim();
                if (name.Length == 0)
                {
                    shortcutName.Focus();
                    Tell(UiText.Automation.EnterAShortcutName, true);
                    return;
                }
                if (Conflict() is { } error)
                {
                    shortcutKeys.Focus();
                    Tell(error, true);
                    return;
                }
                var text = usesOpenCommand ? command() : Existing()?.Commands;
                if (string.IsNullOrWhiteSpace(text))
                {
                    Tell(UiText.Automation.ChooseEditCommandsBelowAndEnterA, true);
                    return;
                }
                try
                {
                    var original = Existing()?.HotKey;
                    bool unchanged = KeyGo.ReadShortcut(original, out var previous) &&
                        KeyGo.ReadShortcut(shortcutKeys.Text, out var next) && previous == next;
                    save(name, text, unchanged ? original : shortcutKeys.Text);
                    UpdateActions();
                    Tell(UiText.Automation.ShortcutAssigned);
                }
                catch (Exception ex)
                {
                    Logger.E(nameof(PageHotKey), "Failed to assign shortcut", ex);
                    Tell(UiText.Automation.CouldNotAssignTheShortcutCheckWhether, true);
                }
            }

            bindings.Add(UpdateActions);
            shortcutName.TextChanged += (_, _) => Describe();
            shortcutKeys.TextChanged += (_, _) => Describe();
            shortcutKeys.GotKeyboardFocus += (_, _) => { before = shortcutKeys.Text; Describe(); };
            shortcutKeys.LostKeyboardFocus += (_, _) => Describe();
            shortcutKeys.PreviewKeyDown += (_, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return;
                e.Handled = true;
                if (key == Key.Escape)
                {
                    shortcutKeys.Text = before;
                    shortcutName.Focus();
                    Tell(UiText.Automation.RecordingCancelled);
                    return;
                }
                if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt)
                {
                    Tell(UiText.Automation.NowPressTheMainKey);
                    return;
                }
                var modifiers = Keyboard.Modifiers;
                var code = (F.Keys)KeyInterop.VirtualKeyFromKey(key);
                if (modifiers.HasFlag(ModifierKeys.Windows) || key is Key.LWin or Key.RWin or Key.ImeProcessed or Key.DeadCharProcessed ||
                    code == F.Keys.None)
                {
                    Tell(UiText.Automation.ChooseAnotherKey, true);
                    return;
                }
                shortcutKeys.Text = (modifiers.HasFlag(ModifierKeys.Alt) ? "Alt + " : "") +
                    (modifiers.HasFlag(ModifierKeys.Shift) ? "Shift + " : "") +
                    (modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl + " : "") + code;
                Describe();
            };
            Describe();
        }
    }
}
