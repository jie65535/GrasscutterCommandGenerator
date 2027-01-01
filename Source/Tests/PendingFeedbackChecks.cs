// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunPendingFeedbackChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Command feedback " + detail);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            const string first = "/prop is_game_time_locked on", next = "/prop is_game_time_locked off";
            var dock = DockBar;
            var labels = new CommandLabels();
            var mode = Motion.Mode;
            var input = dock.Command.Text;
            var visibility = dock.Visibility;
            try
            {
                Motion.Select("Off");
                dock.Command.Text = first;
                dock.SetBusy(true);
                dock.ReportAction(1, 1, first);
                var pending = dock.Status.Text;
                Check(pending.Contains(labels.Sending) && !dock.Run.IsEnabled && !dock.WaitMarker.IsVisible, "start");
                // A temporary message must never replace the outstanding action, even at expiry.
                dock.Notify(labels.Copied);
                Check(dock.Status.Text.Contains(pending), "notice while waiting");
                await Task.Delay(4300);
                Check(dock.Status.Text == pending && !dock.Run.IsEnabled, "slow reply");
                Check(dock.WaitMarker.IsVisible && !dock.WaitMarker.HasAnimatedProperties, "static wait indicator");
                dock.SetConnection(true);
                dock.SetConnection(false);
                Check(dock.Status.Text == pending && !dock.Run.IsEnabled, "connection lost while waiting");
                dock.Command.Clear();
                Check(dock.Status.Text == pending && !dock.Run.IsEnabled, "cleared input");
                dock.Command.Text = next;
                dock.Prepared();
                Check(dock.Status.Text == pending && !dock.Run.IsEnabled, "new prepared action");
                dock.ReportAction(1, 1, first, "fixture");
                Check(dock.Status.Text.Contains(CommandPreview.Friendly(first, labels)) &&
                    dock.Status.Text.Contains("fixture") && !dock.WaitMarker.IsVisible, "reply identifies previous action");
                dock.SetBusy(false);
                Check(dock.Run.IsEnabled && dock.Command.Text == next, "next input retained");

                Motion.Select("On");
                dock.SetBusy(true);
                dock.ReportAction(1, 1, next);
                dock.ReportAction(1, 1, next, "fast");
                dock.SetBusy(false);
                await Task.Delay(350);
                Check(!dock.WaitMarker.IsVisible && dock.Status.Text.Contains("fast"), "no delayed flash");

                dock.SetBusy(true);
                dock.ReportAction(1, 3, first);
                dock.ShowLog();
                await Task.Delay(350);
                // Opening the log can queue layout work ahead of the background wait timer.
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(dock.WaitMarker.IsVisible && dock.Status.Text.Contains("1/3"), "batch start");
                dock.ReportAction(1, 3, first, "one");
                dock.ReportAction(2, 3, next);
                Check(dock.WaitMarker.IsVisible && dock.Status.Text.Contains("2/3"), "continuous batch");
                Click(dock.StopBatch);
                Check(dock.StopRequested && dock.WaitMarker.IsVisible && !dock.Run.IsEnabled, "wait for current reply");
                dock.ReportAction(2, 3, next, "two");
                dock.BatchStopped(2, 3, false);
                dock.SetBusy(false);
                Check(!dock.WaitMarker.IsVisible && !dock.StopBatch.IsVisible &&
                    dock.Status.Text == dock.Hint.Text && dock.Status.Text.Contains("2"), "stop receipt");

                dock.SetBusy(true);
                dock.ReportAction(1, 2, first);
                Check(!dock.StopRequested && dock.StopBatch.IsEnabled, "next batch resets stop");
                dock.ReportAction(1, 2, first, "error", true);
                dock.BatchStopped(0, 2, true);
                dock.SetBusy(false);
                Check(!dock.WaitMarker.IsVisible && !dock.StopBatch.IsVisible &&
                    dock.Status.Text == dock.Hint.Text && dock.Status.Text.Contains("0"), "failure receipt");
                Click(dock.Close);

                dock.SetBusy(true);
                dock.ReportAction(1, 1, next);
                dock.Visibility = Visibility.Collapsed;
                await Task.Delay(350);
                Check(dock.WaitMarker.Visibility == Visibility.Collapsed, "hidden dock");
                dock.Visibility = Visibility.Visible;
                await Task.Delay(350);
                Check(dock.WaitMarker.IsVisible && dock.Status.Text.Contains(labels.Sending), "restored dock");
                dock.SetBusy(false);
                Check(!dock.WaitMarker.IsVisible && dock.Status.Text == labels.Failed, "interrupted host");
            }
            finally
            {
                dock.SetBusy(false);
                dock.Visibility = visibility;
                dock.Command.Text = input;
                Motion.Select(mode);
            }
            Console.WriteLine("Pending command feedback checks passed");
        }
    }
}
