// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunOpenStateChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Open state " + name);
            }
            static IEnumerable<DependencyObject> Descendants(DependencyObject node)
            {
                yield return node;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Descendants(VisualTreeHelper.GetChild(node, i))) yield return child;
            }

            var drafts = new List<string>();
            using var page = new PageSetProp
            {
                SetCommand = (command, args) => drafts.Add(command + " " + args),
                RunCommands = _ => throw new InvalidOperationException("Open state checks cannot dispatch")
            };
            page.CreateControl();
            using var projection = new PageEditor(page);
            using var overlay = AddTestOverlay(projection.View);
            projection.Reveal("NUDOpenStateValue");
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            T Find<T>(string id) where T : FrameworkElement => Descendants(projection.View).OfType<T>()
                .Single(x => AutomationProperties.GetAutomationId(x) == id);
            var picker = Find<StackPanel>("NUDOpenStateValue");
            var select = picker.Children.OfType<ComboBox>().Single();
            var number = picker.Children.OfType<DockPanel>().Single();
            var box = number.Children.OfType<TextBox>().Single();
            var open = Find<Button>("BtnSetOpenState");
            var close = Find<Button>("BtnUnsetOpenState");
            bool Ready(bool expected) => open.IsEnabled == expected && close.IsEnabled == expected;

            Check(select.SelectedIndex < 0 && Ready(false), "no default action");
            select.SelectedValue = 42;
            Check(Ready(true) && !number.IsVisible, "named state");
            select.SelectedValue = -1;
            Check(number.IsVisible && box.Text == "" && Ready(false), "no inherited ID");
            box.Text = "321";
            select.SelectedValue = 42;
            select.SelectedValue = -1;
            Check(box.Text == "321" && Ready(true), "independent custom draft");
            foreach (string invalid in new[] { "", " ", "1.5", "1,2", "-1", "2147483648", "42x" })
            {
                box.Focus();
                box.Text = invalid;
                select.Focus();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(!box.IsKeyboardFocused && box.Text == invalid && Ready(false), "invalid after blur " + invalid);
            }
            box.Text = "42";
            Check(AutomationProperties.GetHelpText(box) == PlayerActions.States()[42], "known custom ID has a name");
            box.Text = "2147483647";
            Check(Ready(true) && !number.Children.OfType<Button>().Last().IsEnabled, "upper bound");
            box.Text = "0";
            Check(Ready(true) && !number.Children.OfType<Button>().First().IsEnabled && drafts.Count == 0, "explicit zero");
            open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            box.Clear();
            Check(Ready(false), "clearing zero also clears readiness");
            select.SelectedValue = 42;
            close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(drafts.SequenceEqual(new[] { "/prop SetOpenState 0", "/prop UnsetOpenState 42" }), "explicit actions only");
            Console.WriteLine("Open state checks passed");
        }
    }
}
