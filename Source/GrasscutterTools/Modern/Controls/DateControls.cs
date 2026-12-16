// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Calendar = System.Windows.Controls.Calendar;

namespace GrasscutterTools.Modern
{
    internal static class DateControls
    {
        private static string Choose => UiText.Editors.ChooseDate;

        internal static void Configure(DatePicker picker)
        {
            var culture = Localization.LocalizationService.Language;
            picker.Language = XmlLanguage.GetLanguage(culture.IetfLanguageTag);
            picker.FirstDayOfWeek = culture.DateTimeFormat.FirstDayOfWeek;
            picker.ToolTip = Choose + "   ·   " + culture.DateTimeFormat.ShortDatePattern + "   ·   Alt+↓";
            AutomationProperties.SetName(picker, Choose);
        }

        // Structured timestamps must keep the exact wall-clock time, including seconds.
        // Navigate the calendar independently until a day is clicked or confirmed.
        internal static Button ForTimestamp(TextBox field, string format, bool utc = false)
        {
            var button = new Button { ToolTip = Choose + (utc ? "   ·   UTC" : "") + "   ·   Alt+↓" };
            button.SetResourceReference(FrameworkElement.StyleProperty, "DateOpen");
            AutomationProperties.SetName(button, Choose);
            Popup popup = null;
            void Open()
            {
                if (popup?.IsOpen == true) return;
                if (!DateTime.TryParseExact(field.Text, format, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var date))
                    date = utc ? DateTime.UtcNow.Date : DateTime.Today;
                var culture = Localization.LocalizationService.Language;
                var calendar = new Calendar
                {
                    DisplayDate = date, SelectedDate = date.Date, FirstDayOfWeek = culture.DateTimeFormat.FirstDayOfWeek,
                    Language = XmlLanguage.GetLanguage(culture.IetfLanguageTag)
                };
                calendar.SetResourceReference(FrameworkElement.StyleProperty, typeof(Calendar));
                popup = new Popup
                {
                    Child = calendar, PlacementTarget = field, Placement = PlacementMode.Bottom,
                    AllowsTransparency = true, StaysOpen = false
                };
                var active = popup;
                void Confirm()
                {
                    if (!active.IsOpen || calendar.SelectedDate is not DateTime selected) return;
                    field.Text = (selected + date.TimeOfDay).ToString(format, CultureInfo.InvariantCulture);
                    active.IsOpen = false;
                    field.Focus();
                }
                calendar.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Escape)
                    {
                        e.Handled = true;
                        active.IsOpen = false;
                        field.Focus();
                    }
                    else if (e.Key is Key.Enter or Key.Space && calendar.DisplayMode == CalendarMode.Month)
                    {
                        e.Handled = true;
                        Confirm();
                    }
                };
                calendar.PreviewMouseLeftButtonUp += (_, e) =>
                {
                    // CalendarItem captures the mouse during selection. Hit-test the release
                    // point so a click on a date still works when the routed source is the grid.
                    var hit = calendar.InputHitTest(e.GetPosition(calendar)) as Visual;
                    for (var node = hit; node != null && node != calendar; node = VisualTreeHelper.GetParent(node) as Visual)
                    {
                        if (node is not CalendarDayButton day) continue;
                        if (day.IsEnabled && !day.IsBlackedOut)
                            calendar.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(Confirm));
                        break;
                    }
                };
                active.Opened += (_, _) =>
                {
                    Motion.Enter(calendar, -4);
                    calendar.Focus();
                };
                active.Closed += (_, _) => { if (active == popup) popup = null; };
                active.IsOpen = true;
            }
            button.Click += (_, _) => Open();
            field.Unloaded += (_, _) => { if (popup != null) popup.IsOpen = false; };
            field.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Alt || e.SystemKey != Key.Down) return;
                e.Handled = true;
                Open();
            };
            return button;
        }
    }
}
