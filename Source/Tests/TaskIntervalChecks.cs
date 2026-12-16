// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Core.Automation;
using GrasscutterTools.Pages;
using F = System.Windows.Forms;

namespace GrasscutterTools.Pages
{
    internal partial class PageTasks
    {
        // Exercise the real timer and UI completion logic. The command sink is
        // local to this detached page, and never points at a connection.
        internal async Task CheckTimer()
        {
            CreateControl();
            var probe = new LoopTask { Tag = "Timer check", Content = "/offline-test", DelayS = 1, TriggerCount = 2 };
            Tasks.Add(probe);
            var row = ListTasks.Items.Add(TaskToViewItem(probe));
            int calls = 0;
            int thread = Environment.CurrentManagedThreadId;
            bool ui = true;
            RunCommands = args =>
            {
                ui &= thread == Environment.CurrentManagedThreadId && args.Single() == probe.Content;
                calls++;
                return Task.FromResult(true);
            };
            try
            {
                row.Checked = true;
                await Task.Delay(100);
                if (calls != 0 || !row.Checked) throw new InvalidOperationException("No immediate dispatch");
                row.Checked = false;
                row.Checked = true;
                for (int i = 0; row.Checked && i < 140; i++) await Task.Delay(50);
                if (!ui || calls != 2 || row.Checked || RunningTasks.Count != 0)
                    throw new InvalidOperationException("Timed restart and completion, calls=" + calls + " active=" + RunningTasks.Count);
                probe.TriggerCount = -1;
                RunCommands = _ => { calls++; return Task.FromResult(false); };
                row.Checked = true;
                for (int i = 0; row.Checked && i < 70; i++) await Task.Delay(50);
                if (calls != 3 || row.Checked || RunningTasks.Count != 0)
                    throw new InvalidOperationException("Failed commands stop an indefinite loop");
                int account = 1;
                BindTarget = () =>
                {
                    int original = account;
                    return () => original == account;
                };
                row.Checked = true;
                account++;
                for (int i = 0; row.Checked && i < 70; i++) await Task.Delay(50);
                if (calls != 3 || row.Checked || RunningTasks.Count != 0)
                    throw new InvalidOperationException("Changing accounts during the initial delay must stop the timer");
                probe.DelayS = 0;
                row.Checked = true;
                if (row.Checked || RunningTasks.Count != 0) throw new InvalidOperationException("Zero delay cannot be started");
            }
            finally { row.Checked = false; }
        }

        internal void ReplaceTaskRunnerForChecks(F.ItemCheckedEventHandler observe)
        {
            ListTasks.ItemChecked -= ListTasks_ItemChecked;
            ListTasks.ItemChecked += observe;
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal static async Task RunTaskIntervalChecks()
        {
            static void Check(bool condition, string name)
            {
                if (!condition) throw new InvalidOperationException("Task interval · " + name);
            }
            static IEnumerable<DependencyObject> Descendants(DependencyObject node)
            {
                yield return node;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Descendants(VisualTreeHelper.GetChild(node, i))) yield return child;
            }

            var validIntervals = new[] { ("15", 15), ("00:05", 300), ("00:00:15", 15),
                ("1:02:03", 3723), ("1", 1), ("23:59:59", 86399), ("86399", 86399) };
            var invalidIntervals = new[] { "", "0", "00:00:00", "-5", "12:", "00:60", "24:00:00", "86400",
                "00:00:00.5", "00:00:01.5", "999999999999", "15x", "abc" };
            var invalidCounts = new[] { "0", "-1", "1.5", "1001", "", "abc", "2147483648" };
            foreach (var (text, seconds) in validIntervals)
                Check(TaskInput.TryInterval(text, out var delay) && delay == TimeSpan.FromSeconds(seconds), "parse " + text);
            foreach (var text in invalidIntervals) Check(!TaskInput.TryInterval(text, out _), "reject " + text);
            foreach (var text in invalidCounts) Check(!TaskInput.TryCount(text, 1000, out _), "reject count " + text);
            Check(TaskInput.TryCount("1", 1000, out int min) && min == 1 &&
                TaskInput.TryCount("1000", 1000, out int max) && max == 1000, "count limits");

            // Reproduce a single keyboard edit without relying on the foreground HWND.
            var edit = new TaskIntervalDraft();
            var previousDelay = new DateTime(2024, 1, 1, 0, 1, 0);
            edit.Load(previousDelay);
            Check(edit.Edit("1", true) && edit.Edit("15", true) && !edit.Edit("15x", true) &&
                edit.Value == previousDelay, "invalid suffix rolls back the whole edit");
            Check(edit.Edit("15", true), "correct interval");
            edit.Commit();
            Check(!edit.Edit("x", true) && edit.Value == previousDelay.Date.AddSeconds(15), "commit on focus loss");
            Check(edit.Edit("25", false) && !edit.Edit("", false) && edit.Value == previousDelay.Date.AddSeconds(25),
                "programmatic change is already committed");

            // Replace the real scheduler before testing the start and stop controls.
            string draft = "";
            int starts = 0;
            using var page = new PageTasks
            {
                SetCommand = (text, _) => draft = text,
                GetCommand = () => draft,
                RunCommands = _ => throw new InvalidOperationException("A task must never run in this test")
            };
            page.ReplaceTaskRunnerForChecks((_, e) => { if (e.Item.Checked) starts++; });
            page.CreateControl();
            using var editor = new PageEditor(page);
            var host = new Window { Width = 680, Height = 430, Content = editor.View, Opacity = 0, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = -24000, ShowActivated = false };
            try
            {
                host.Show();
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
                var fields = Descendants(editor.View).OfType<FrameworkElement>().Where(x => x.Tag is F.Control).ToList();
                T Find<T>(string name) where T : FrameworkElement =>
                    fields.OfType<T>().Single(x => ((F.Control)x.Tag).Name == name);
                var time = Find<TextBox>("DTPDelay");
                var picker = (F.DateTimePicker)time.Tag;
                var tag = Find<TextBox>("TxtTag");
                var save = Find<Button>("BtnAccept");
                var remove = Find<Button>("BtnRemove");
                var list = Find<ListBox>("ListTasks");
                var count = Find<TextBox>("NUDTriggerCount");
                var counter = (F.NumericUpDown)count.Tag;
                // This offscreen window is deliberately not activated. Focus() may fail if another
                // control owns keyboard focus, so send the routed event that normalizes the field.
                void LeaveInterval() => time.RaiseEvent(new KeyboardFocusChangedEventArgs(
                    Keyboard.PrimaryDevice, Environment.TickCount, time, tag) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                var repeat = Descendants(editor.View).OfType<CheckBox>().Single(box =>
                    AutomationProperties.GetAutomationId(box) == "RepeatUntilStopped");
                var preview = Descendants(editor.View).OfType<TextBlock>().Single(block =>
                    AutomationProperties.GetAutomationId(block) == "TaskCommand");
                var source = (F.ListView)list.Tag;
                int start = source.Items.Count;
                Check(time.Text == "00:01:00" && !save.IsEnabled && repeat.IsChecked == true &&
                    count.Text == "∞" && !count.IsEnabled && starts == 0, "one-minute default, manual start");
                Check(AutomationProperties.GetLabeledBy(time) is TextBlock, "visible units");
                tag.Text = "fixture";
                Check(!save.IsEnabled && preview.Text.Length != 0, "missing command");
                draft = "/offline-test";
                tag.Clear();
                Check(!save.IsEnabled && preview.Text.Contains(draft), "missing task name");
                tag.Text = "fixture";
                repeat.IsChecked = false;
                repeat.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Check(count.IsEnabled && count.Text == "1", "finite mode");
                count.Text = "1000";
                Check(save.IsEnabled && counter.Value == 1000, "maximum finite count");
                foreach (var invalid in invalidCounts)
                {
                    count.Text = invalid;
                    Check(!save.IsEnabled && counter.Value == 1000, "invalid count " + invalid);
                }
                count.Text = "3";

                foreach (var (text, seconds) in validIntervals)
                {
                    time.Text = text;
                    var span = TimeSpan.FromSeconds(seconds);
                    Check(save.IsEnabled && picker.Value.TimeOfDay == span, "classic picker " + text);
                    LeaveInterval();
                    Check(save.IsEnabled && time.Text == span.ToString() && picker.Value.TimeOfDay == span, "format " + text);
                }
                var previous = picker.Value;
                foreach (string text in invalidIntervals)
                {
                    time.Text = text;
                    LeaveInterval();
                    tag.Text = "test-" + Guid.NewGuid().ToString("N");
                    Check(!save.IsEnabled && !remove.IsEnabled && time.Text == text && picker.Value == previous &&
                        AutomationProperties.GetHelpText(time).Contains("00:00:15"), "invalid " + text);
                }

                time.Text = "15";
                Check(save.IsEnabled, "correction");
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(source.Items.Count == start + 1 && !source.Items[start].Checked &&
                    source.Items[start].SubItems[2].Text == "00:00:15" && source.Items[start].SubItems[3].Text == "3" &&
                    starts == 0, "saved seconds and finite count without starting");
                time.Text = "invalid";
                draft = "";
                list.SelectedIndex = start;
                Check(save.IsEnabled && time.Text == "00:00:15" && draft == "/offline-test" && starts == 0,
                    "selection replaces invalid draft without starting");
                var toggle = Descendants((DependencyObject)list.Items[start]).OfType<Button>().Single();
                count.Text = "5";
                Check(!toggle.IsEnabled && save.IsEnabled, "unsaved changes cannot launch an old task");
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(toggle.IsEnabled && starts == 0 && source.Items[start].SubItems[3].Text == "5", "update while stopped");
                toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(starts == 1 && !save.IsEnabled && !remove.IsEnabled && toggle.IsEnabled, "running task is protected");
                toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(starts == 1 && save.IsEnabled && remove.IsEnabled, "manual stop");
                remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(source.Items.Count == start && !remove.IsEnabled, "delete when stopped");
            }
            finally { host.Close(); }
            using (var timeCheck = new PageTasks()) await timeCheck.CheckTimer();
            Console.WriteLine("Task interval and local timer checks passed");
        }
    }
}
