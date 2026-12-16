// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        private static string PlayerIdLabel => UiText.Common.PlayerUID;

        private static (StackPanel Left, StackPanel Right) FieldPair(StackPanel parent)
        {
            var left = new StackPanel { Margin = new Thickness(0,0,5,0) };
            var right = new StackPanel { Margin = new Thickness(5,0,0,0) };
            parent.Children.Add(new UniformGrid { Rows = 1, Children = { left, right } });
            return (left, right);
        }

        internal void PermissionPanel(string title, F.NumericUpDown uid, F.ComboBox permission,
            F.Button list, F.Button grant, F.Button revoke, F.Button clear)
        {
            var body = SectionCard(0, title);
            var heading = (DockPanel)body.Children[0];
            var reset = ActionButton(actions[clear].Title(), () =>
            {
                if (UsesOpenCommand && actions[clear].Ready()) clear.PerformClick();
            });
            reset.SetResourceReference(Control.ForegroundProperty, "WarningText");
            reset.Background = System.Windows.Media.Brushes.Transparent;
            reset.MinHeight = 26;
            reset.FontSize = 12;
            reset.Padding = new Thickness(8,3,8,3);
            reset.Tag = clear;
            AutomationProperties.SetAutomationId(reset, clear.Name);
            DockPanel.SetDock(reset, Dock.Right);
            heading.Children.Insert(0, reset);
            bindings.Add(() => reset.IsEnabled = UsesOpenCommand && clear.Enabled && actions[clear].Ready());

            var (player, access) = FieldPair(body);
            void Field(StackPanel parent, F.Control source, string label)
            {
                var caption = PlayerActions.Help(label);
                caption.Margin = new Thickness(4,0,4,0);
                parent.Children.Add(caption);
                AddRows(parent, new[] { Row(source) }, (_, control) =>
                {
                    control.Width = double.NaN;
                    control.HorizontalAlignment = HorizontalAlignment.Stretch;
                    AutomationProperties.SetLabeledBy(control, caption);
                });
            }
            Field(player, uid, PlayerIdLabel);
            Field(access, permission, UiText.Player.Permission);
            void StyleAction(F.Control source, FrameworkElement button)
            {
                if (source != grant) button.SetResourceReference(Control.BackgroundProperty, "Paper");
            }
            AddRows(player, new[] { Row(list) }, StyleAction);
            AddRows(access, new[] { Row(grant, revoke) }, StyleAction);
        }

        private static (StackPanel First, StackPanel Second) ActionPanels(StackPanel parent,
            string first, string second, string secondId)
        {
            var group = Guid.NewGuid().ToString("N");
            RadioButton Option(string name) => new()
            {
                Content = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap },
                GroupName = group, VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 34
            };
            var left = Option(first);
            var right = Option(second);
            AutomationProperties.SetAutomationId(right, secondId);
            var a = new StackPanel();
            var b = new StackPanel { Visibility = Visibility.Collapsed };
            left.IsChecked = true;
            // Switching modes never presses an action or transfers input to the other form.
            left.Checked += (_, _) => { a.Visibility = Visibility.Visible; b.Visibility = Visibility.Collapsed; };
            right.Checked += (_, _) => { a.Visibility = Visibility.Collapsed; b.Visibility = Visibility.Visible; };
            parent.Children.Add(new UniformGrid { Rows = 1, Children = { left, right } });
            parent.Children.Add(a);
            parent.Children.Add(b);
            return (a, b);
        }

        private static void DescribeInput(StackPanel body, Control input, string label, string id)
        {
            var caption = PlayerActions.Help(label);
            caption.Margin = new Thickness(4,8,4,4);
            input.Margin = new Thickness(4,0,4,4);
            AutomationProperties.SetLabeledBy(input, caption);
            AutomationProperties.SetAutomationId(input, id);
            body.Children.Add(caption);
            body.Children.Add(input);
        }

        internal void AccountPanel(string title, F.CheckBox specifyUid, F.NumericUpDown uid, Action<bool, string> prepare)
        {
            string create = UiText.Player.CreateAccount;
            string remove = UiText.Player.DeleteAccount;
            var (creation, deletion) = ActionPanels(SectionCard(0, title), create, remove, "DeleteAccountMode");
            ShowWhen(uid, () => specifyUid.Checked);

            void Editor(StackPanel body, bool deleting)
            {
                var name = new TextBox { MinHeight = 36 };
                TextField.SetClearable(name, true);
                DescribeInput(body, name, deleting
                    ? UiText.Player.AccountToDelete
                    : UiText.Player.NewAccountName,
                    deleting ? "DeleteAccountName" : "TxtAccountUserName");
                if (!deleting) AddRows(body, new[] { Row(specifyUid, uid) });
                bool Ready() => UsesOpenCommand && body.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(name.Text) &&
                    (deleting || !specifyUid.Checked || uid.Value > 0);
                var action = ActionButton(deleting ? remove : create, () =>
                {
                    if (Ready()) prepare(deleting, name.Text.Trim());
                }, !deleting);
                action.HorizontalAlignment = HorizontalAlignment.Right;
                action.MinWidth = 132;
                action.Margin = new Thickness(4,6,4,4);
                if (deleting) action.SetResourceReference(Control.ForegroundProperty, "WarningText");
                AutomationProperties.SetAutomationId(action, deleting ? "BtnDeleteAccount" : "BtnCreateAccount");
                body.Children.Add(action);
                bindings.Add(() => action.IsEnabled = Ready());
                name.TextChanged += (_, _) => Refresh();
                body.IsVisibleChanged += (_, _) => action.IsEnabled = Ready();
            }
            Editor(creation, false);
            Editor(deletion, true);
        }

        internal void ModerationPanel(string title, F.Label target, F.NumericUpDown uid, F.DateTimePicker end,
            F.TextBox reason, F.Button ban, F.Button unban)
        {
            var panel = SectionCard(0, title);
            var (suspend, restore) = ActionPanels(panel, ban.Text, unban.Text, "UnbanMode");
            var targetPanel = new StackPanel();
            AddRows(targetPanel, new[] { Row(target, uid) });
            panel.Children.Insert(2, targetPanel);
            // The classic designer's fixed date may have expired. Require a deliberate
            // future choice, and never use a previous valid time for an invalid draft.
            var day = new DatePicker { DisplayDateStart = DateTime.Today, DisplayDateEnd = end.MaxDate.Date };
            DateControls.Configure(day);
            if (end.Value > DateTime.Now) day.SelectedDate = end.Value.Date;
            var (datePanel, timePanel) = FieldPair(suspend);
            DescribeInput(datePanel, day, UiText.Player.BanEndsOn, end.Name);
            var time = new TextBox { Text = end.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture), MinHeight = 36 };
            DescribeInput(timePanel, time, UiText.Player.LocalTime + "  ·  HH:mm:ss", "BanTime");
            var note = (TextBox)Input(reason);
            TextField.SetClearable(note, true);
            DescribeInput(suspend, note, UiText.Player.ReasonOptional, reason.Name);
            var warning = PlayerActions.Help(UiText.Player.ChooseADateAndTimeInThe);
            warning.SetResourceReference(TextBlock.ForegroundProperty, "WarningText");
            suspend.Children.Add(warning);
            bool ValidEnd(out DateTime until)
            {
                until = default;
                if (day.SelectedDate is not DateTime date ||
                    !DateTime.TryParseExact(time.Text.Trim(), new[] { "H:mm", "H:mm:ss" }, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var parsed)) return false;
                until = date.Date + parsed.TimeOfDay;
                return until > DateTime.Now && until <= end.MaxDate && !TimeZoneInfo.Local.IsInvalidTime(until);
            }
            void Validate()
            {
                bool valid = ValidEnd(out var until);
                warning.Visibility = !valid && day.SelectedDate.HasValue ? Visibility.Visible : Visibility.Collapsed;
                if (valid) end.Value = until;
                Refresh();
            }
            day.SelectedDateChanged += (_, _) => Validate();
            time.TextChanged += (_, _) => Validate();
            ButtonState(ban, () => ban.Text + "  ·  UID " + uid.Value, () => suspend.Visibility == Visibility.Visible && uid.Value > 0 &&
                ValidEnd(out var until) && until == end.Value);
            ButtonState(unban, () => unban.Text + "  ·  UID " + uid.Value, () => restore.Visibility == Visibility.Visible && uid.Value > 0);
            restore.IsVisibleChanged += (_, _) => Refresh();
            void AlignAction(F.Control source, FrameworkElement action)
            {
                action.HorizontalAlignment = HorizontalAlignment.Right;
                action.MinWidth = 132;
            }
            AddRows(suspend, new[] { Row(ban) }, AlignAction);
            AddRows(restore, new[] { Row(unban) }, AlignAction);
        }
    }
}
