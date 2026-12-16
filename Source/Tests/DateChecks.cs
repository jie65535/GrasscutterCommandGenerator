// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunDateChecks()
        {
            static void Check(bool condition, string name)
            {
                if (!condition) throw new InvalidOperationException("Calendar · " + name);
            }
            static IEnumerable<DependencyObject> Descendants(DependencyObject node)
            {
                yield return node;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Descendants(VisualTreeHelper.GetChild(node, i))) yield return child;
            }
            var day = new DateTime(2028, 2, 29);
            var picker = new DatePicker { Width = 144, SelectedDate = day };
            DateControls.Configure(picker);
            var timestamp = new TextBox { Text = "2028-02-29 13:14:15" };
            var button = DateControls.ForTimestamp(timestamp, "yyyy-MM-dd HH:mm:ss", utc: true);
            var panel = new StackPanel { Children = { picker, timestamp, button } };
            var host = new Window { Width = 320, Height = 440, Content = panel, Opacity = 0, ShowInTaskbar = false };
            host.Resources.MergedDictionaries.Add(Resources);
            try
            {
                host.Show();
                host.UpdateLayout();
                picker.IsDropDownOpen = true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var popup = picker.Template.FindName("PART_Popup", picker) as Popup;
                var calendar = popup?.Child as Calendar;
                Check(calendar?.SelectedDate == day && calendar.CalendarDayButtonStyle != null, "selected date");
                Check(Descendants(calendar).OfType<CalendarDayButton>().Count() == 42, "six weeks");
                var item = Descendants(calendar).OfType<CalendarItem>().Single();
                var header = (Button)item.Template.FindName("PART_HeaderButton", item);
                foreach (var mode in new[] { CalendarMode.Year, CalendarMode.Decade })
                {
                    header.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    calendar.UpdateLayout();
                    Check(calendar.DisplayMode == mode && Descendants(calendar).OfType<CalendarButton>().Any(b => b.IsVisible), "month/year navigation");
                }
                picker.IsDropDownOpen = false;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                foreach (var key in new[] { Key.Escape, Key.Enter })
                {
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var active = PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>()
                        .Where(s => s.RootVisual != null).SelectMany(s => Descendants(s.RootVisual))
                        .OfType<Calendar>().First(c => c.IsVisible && c.SelectedDate == day);
                    active.SelectedDate = day.AddDays(1);
                    active.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(active),
                        Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                    Check(timestamp.Text == (key == Key.Escape ? "2028-02-29 13:14:15" : "2028-03-01 13:14:15"), "keep time " + key);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }
            }
            finally
            {
                picker.IsDropDownOpen = false;
                host.Close();
            }
        }
    }
}
