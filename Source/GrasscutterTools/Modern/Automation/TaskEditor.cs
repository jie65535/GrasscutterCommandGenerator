// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GrasscutterTools.Core.Automation;
using GrasscutterTools.Pages;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void RefreshAutomationCapabilities()
        {
            if (current is PageTasks or PageHotKey)
                editor?.SetAutomationEnabled(Capabilities.UsesOpenCommand, current);
            if (studio is CommandLibrary library) library.SetAutomationEnabled(Capabilities.UsesOpenCommand);
        }
    }

    internal sealed partial class PageEditor
    {
        private bool usesOpenCommand = true;
        private BasePage automationPage;

        internal void SetAutomationEnabled(bool enabled, BasePage page)
        {
            if (usesOpenCommand == enabled) return;
            usesOpenCommand = enabled;
            if (automationPage == null)
            {
                automationPage = page;
                // Classic reuses these page instances after the WPF editor is disposed.
                detach.Add(() => LocalEditing(false));
            }
            LocalEditing(!enabled);
            Refresh();

            void LocalEditing(bool local)
            {
                if (page is PageTasks tasks) tasks.LocalEditingOnly = local;
                if (page is PageHotKey keys) keys.LocalEditingOnly = local;
            }
        }

        private static string Unlimited => UiText.Automation.UntilStopped;

        private static TextBlock TaskLabel(string text = "") => new()
        {
            Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
        };

        private FrameworkElement EmptyAutomationList(StackPanel parent, string iconKey, string title, string hint)
        {
            var empty = AutomationEmptyState(iconKey, TaskLabel(title));
            var description = TaskLabel(hint);
            description.TextAlignment = TextAlignment.Center;
            description.LineHeight = 21;
            description.MaxWidth = 270;
            description.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            empty.Children.Add(description);
            bindings.Add(() => description.Visibility = usesOpenCommand ? Visibility.Visible : Visibility.Collapsed);
            detach.Add(() => StudioIcon.Detach(empty));
            parent.Children.Add(empty);
            return empty;
        }

        internal static StackPanel AutomationEmptyState(string iconKey, TextBlock heading)
        {
            var icon = new StudioIcon { Width = 64, Height = 64, IconKey = iconKey };
            var badge = new Border
            {
                Child = icon, CornerRadius = new CornerRadius(40), Padding = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            badge.SetResourceReference(Border.BackgroundProperty, "Paper");
            heading.Margin = new Thickness(0,12,0,5);
            heading.FontWeight = FontWeights.SemiBold;
            heading.FontSize = 15;
            heading.TextAlignment = TextAlignment.Center;
            heading.TextWrapping = TextWrapping.Wrap;
            var empty = new StackPanel
            {
                Margin = new Thickness(0,24,0,26), Children = { badge, heading }
            };
            StudioIcon.Attach(empty);
            return empty;
        }

        // The preview is advisory. Both editors still save the original command.
        private Action<string, bool> ActionPreview(StackPanel body, string id)
        {
            Workbench workbench = null;
            var caption = TaskLabel();
            caption.FontWeight = FontWeights.SemiBold;
            var search = ActionButton(UiText.Automation.SearchTools,
                () => workbench?.Search(), true);
            search.Margin = new Thickness(8,0,0,0);
            search.MinHeight = 28;
            search.Padding = new Thickness(9,4,9,4);
            search.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(search, id + "Search");
            DockPanel.SetDock(search, Dock.Right);
            var heading = new DockPanel { Children = { search, caption } };
            var preview = TaskLabel();
            preview.Margin = new Thickness(0,4,0,0);
            preview.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            AutomationProperties.SetAutomationId(preview, id);
            var panel = new Border
            {
                Margin = new Thickness(0,0,0,2), Padding = new Thickness(12,9,12,10),
                CornerRadius = new CornerRadius(9),
                Child = new StackPanel { Children = { heading, preview } }
            };
            panel.SetResourceReference(Border.BackgroundProperty, "Paper");
            body.Children.Add(panel);
            void Attach(object sender, RoutedEventArgs args)
            {
                for (DependencyObject parent = View; parent != null; parent = VisualTreeHelper.GetParent(parent))
                    if (parent is Workbench host)
                    {
                        workbench = host;
                        host.DockBar.Command.TextChanged += Schedule;
                        View.Loaded -= Attach;
                        Schedule(sender, args);
                        break;
                    }
            }
            View.Loaded += Attach;
            detach.Add(() =>
            {
                View.Loaded -= Attach;
                if (workbench != null) workbench.DockBar.Command.TextChanged -= Schedule;
            });
            return (command, saved) =>
            {
                bool empty = string.IsNullOrWhiteSpace(command);
                panel.Visibility = usesOpenCommand || !empty ? Visibility.Visible : Visibility.Collapsed;
                search.Visibility = usesOpenCommand && empty && workbench != null ? Visibility.Visible : Visibility.Collapsed;
                caption.Text = empty ? UiText.Automation.ChooseAnAction
                    : saved ? UiText.Automation.AssignedAction
                    : UiText.Automation.ActionToAssign;
                var bar = usesOpenCommand ? workbench?.DockBar : null;
                preview.TextWrapping = empty ? TextWrapping.Wrap : TextWrapping.NoWrap;
                preview.TextTrimming = empty ? TextTrimming.None : TextTrimming.CharacterEllipsis;
                preview.Text = empty
                    ? UiText.Automation.PrepareAnActionOnItsPageThen
                    : bar?.Command.Text == command && !string.IsNullOrWhiteSpace(bar.ActionText.Text) ? bar.ActionText.Text : command;
                preview.ToolTip = empty ? null : command;
            };
        }

        internal void TaskPanels(F.ListView source, F.TextBox tag, F.DateTimePicker delay, F.NumericUpDown count,
            F.Button accept, F.Button remove, Func<string> getCommand)
        {
            TaskFields(delay, accept, source);
            var saved = SectionCard(0, UiText.Automation.RepeatingTasks);
            var empty = EmptyAutomationList(saved, "Artifact/73550",
                UiText.Automation.NoRepeatingTasksYet,
                UiText.Automation.AfterAddingATaskClickStartThe);
            var help = TaskLabel(UiText.Automation.SelectANameToEditTheFirst);
            help.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            saved.Children.Add(help);
            var list = NewList(double.NaN);
            list.Tag = source;
            list.Margin = new Thickness(0,8,0,0);
            FillList(list, 0);
            AutomationProperties.SetAutomationId(list, source.Name);
            saved.Children.Add(list);

            var body = SectionCard(1, UiText.Automation.TaskSettings);
            var showAction = ActionPreview(body, "TaskCommand");
            var nameLabel = TaskLabel(UiText.Automation.TaskName);
            nameLabel.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            nameLabel.Margin = new Thickness(0,9,0,4);
            var name = (TextBox)Input(tag);
            TextField.SetHint(name, UiText.Automation.EGReminder);
            TextField.SetClearable(name, true);
            AutomationProperties.SetAutomationId(name, tag.Name);
            AutomationProperties.SetLabeledBy(name, nameLabel);
            body.Children.Add(nameLabel);
            body.Children.Add(name);
            body.Children.Add(TaskInterval(delay));

            var repeat = new CheckBox { Content = Unlimited, VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(repeat, "RepeatUntilStopped");
            var label = TaskLabel(UiText.Automation.Runs);
            label.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            var times = Field(count);
            times.Width = 64;
            times.Margin = new Thickness(7,0,8,0);
            times.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetLabeledBy(times, label);
            AutomationProperties.SetAutomationId(times, count.Name);
            body.Children.Add(new WrapPanel { Margin = new Thickness(0,8,0,0), Children = { label, times, repeat } });
            var status = TaskLabel();
            status.Margin = new Thickness(0,8,0,0);
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(status, "TaskStatus");
            body.Children.Add(status);

            F.ListViewItem Existing() => source.Items.Cast<F.ListViewItem>().FirstOrDefault(row => row.Text == name.Text.Trim());
            // Local edits keep the saved OpenCommand action, never the current native preview.
            string Draft() => usesOpenCommand ? getCommand() : Existing()?.SubItems[1].Text;
            bool ValidCount() => repeat.IsChecked == true || TaskInput.TryCount(times.Text, (int)count.Maximum, out _);
            bool CanSave() => taskIntervalValid && ValidCount() && name.Text.Trim().Length > 0 &&
                !string.IsNullOrWhiteSpace(Draft()) && Existing()?.Checked != true;
            var apply = ActionButton("", () =>
            {
                if (!CanSave()) return;
                if (usesOpenCommand) accept.PerformClick();
                else ((PageTasks)automationPage).SaveTask(Draft());
            }, true);
            var delete = ActionButton(UiText.Automation.Remove, () =>
            {
                if (Existing() is not { Checked: false }) return;
                remove.PerformClick();
                if (Existing() == null) name.Clear();
            });
            apply.Tag = accept;
            delete.Tag = remove;
            AutomationProperties.SetAutomationId(apply, accept.Name);
            AutomationProperties.SetAutomationId(delete, remove.Name);
            apply.Margin = new Thickness(0,0,4,0);
            delete.Margin = new Thickness(4,0,0,0);
            body.Children.Add(new UniformGrid { Rows = 1, Margin = new Thickness(0,12,0,0), Children = { apply, delete } });

            bool reset = true;
            int lastCount = 1;
            repeat.Click += (_, _) => Change(() =>
            {
                if (count.Value > 0) lastCount = (int)count.Value;
                count.Value = repeat.IsChecked == true ? -1 : lastCount;
                reset = true;
            });
            times.TextChanged += (_, _) => Change(() =>
            {
                if (repeat.IsChecked != true && TaskInput.TryCount(times.Text, (int)count.Maximum, out var number))
                    count.Value = number;
            });
            list.SelectionChanged += (_, _) => Change(() =>
            {
                source.SelectedIndices.Clear();
                if (list.SelectedIndex < 0) return;
                reset = true;
                source.Items[list.SelectedIndex].Selected = true;
            });
            source.ItemChecked += Schedule;
            detach.Add(() => source.ItemChecked -= Schedule);

            bool Changed(F.ListViewItem row) => row.Text == name.Text.Trim() &&
                (!taskIntervalValid || !ValidCount() || row.SubItems[1].Text != Draft() ||
                 row.SubItems[2].Text != delay.Value.TimeOfDay.ToString() || row.SubItems[3].Text != count.Value.ToString());
            bool CanStart(F.ListViewItem row) => usesOpenCommand && !Changed(row) && !string.IsNullOrWhiteSpace(row.Text) &&
                !string.IsNullOrWhiteSpace(row.SubItems[1].Text) && TimeSpan.TryParse(row.SubItems[2].Text, out var span) &&
                span > TimeSpan.Zero && span < TimeSpan.FromDays(1);
            bindings.Add(() =>
            {
                if (reset)
                {
                    reset = false;
                    repeat.IsChecked = count.Value <= 0;
                    times.IsEnabled = count.Value > 0;
                    times.Text = times.IsEnabled ? ((int)count.Value).ToString() : "∞";
                }
                var existing = Existing();
                bool running = existing?.Checked == true;
                bool modified = existing != null && Changed(existing);
                string command = Draft();
                body.IsEnabled = usesOpenCommand || existing != null;
                name.IsReadOnly = !usesOpenCommand;
                apply.IsEnabled = CanSave();
                delete.IsEnabled = existing != null && !running;
                ((TextBlock)apply.Content).Text = existing == null
                    ? UiText.Automation.AddTask
                    : UiText.Automation.UpdateTask;
                showAction(command, existing != null && existing.SubItems[1].Text == command);
                status.SetResourceReference(TextBlock.ForegroundProperty, !ValidCount() ? "WarningText" : "Subtle");
                status.Text = running ? UiText.Automation.StopTheTaskBeforeEditing
                    : !ValidCount() ? UiText.Automation.Enter11000Runs
                    : !usesOpenCommand ? ""
                    : string.IsNullOrWhiteSpace(command) || !taskIntervalValid ? ""
                    : name.Text.Trim().Length == 0 ? UiText.Automation.EnterATaskName
                    : modified ? UiText.Automation.UpdateThisTaskBeforeStarting
                    : existing == null ? ""
                    : UiText.Automation.SavedStartTheTaskOnTheLeft;

                list.Visibility = source.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                help.Visibility = usesOpenCommand ? list.Visibility : Visibility.Collapsed;
                empty.Visibility = source.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                while (list.Items.Count > source.Items.Count) list.Items.RemoveAt(list.Items.Count - 1);
                for (int i = 0; i < source.Items.Count; i++)
                {
                    if (list.Items.Count == i)
                    {
                        int index = i;
                        var toggle = ActionButton("", () =>
                        {
                            var row = source.Items[index];
                            if (row.Checked || CanStart(row)) row.Checked = !row.Checked;
                        });
                        list.Items.Add(new TaskEntry(toggle));
                    }
                    var item = source.Items[i];
                    ((TaskEntry)list.Items[i]).Show(item, item.Checked || CanStart(item));
                }
                list.SelectedIndex = source.SelectedIndices.Count == 0 ? -1 : source.SelectedIndices[0];
            });
        }

        private sealed class TaskEntry : DockPanel
        {
            private readonly TextBlock title = TaskLabel();
            private readonly TextBlock details = TaskLabel();
            private readonly TextBlock command = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            private readonly Button toggle;

            public TaskEntry(Button button)
            {
                toggle = button;
                toggle.VerticalAlignment = VerticalAlignment.Center;
                toggle.Margin = new Thickness(5,0,0,0);
                SetDock(toggle, Dock.Right);
                Children.Add(toggle);
                details.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                command.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                Children.Add(new StackPanel { Children = { title, details, command } });
            }

            public void Show(F.ListViewItem item, bool enabled)
            {
                title.Text = item.Text;
                command.Text = item.SubItems[1].Text;
                ToolTip = command.Text;
                int runs = int.Parse(item.SubItems[3].Text);
                details.Text = item.SubItems[2].Text + "  ·  " + (runs <= 0 ? Unlimited : "× " + runs);
                toggle.IsEnabled = enabled;
                string action = item.Checked ? UiText.Automation.Stop : UiText.Automation.Start;
                ((TextBlock)toggle.Content).Text = action;
                AutomationProperties.SetName(toggle, action + " " + item.Text);
                AutomationProperties.SetAutomationId(toggle, "ToggleTask");
            }
        }
    }
}
