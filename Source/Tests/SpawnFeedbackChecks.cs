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
        internal async Task RunSpawnFeedbackChecks()
        {
            static void Check(bool value, string detail)
            {
                if (!value) throw new InvalidOperationException("Spawn " + detail);
            }
            static IEnumerable<FrameworkElement> Parts(DependencyObject node)
            {
                if (node is FrameworkElement part) yield return part;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Parts(VisualTreeHelper.GetChild(node, i))) yield return child;
            }
            T Part<T>(string name) where T : FrameworkElement =>
                Parts(EditorSlot).Where(x => AutomationProperties.GetAutomationId(x) == name)
                    .SelectMany(Parts).OfType<T>().First();

            string previous = form.CommandText;
            var page = form.NavigateTo<PageSpawn>();
            try
            {
                EditorSlot.UpdateLayout();
                var query = Part<TextBox>("TxtEntityFilter");
                var list = Part<ListBox>("ListEntity");
                var retry = Part<Button>("RetrySpawnSearch");
                var save = Part<Button>("BtnSaveSpawnLog");
                const string draft = "/give 201 x17";
                DockBar.Command.Text = draft;
                Check(page.LocateEntity(77204021, true), "locate gadget");
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
                Check(list.Items.Count == 1 && list.SelectedIndex == -1 && query.Text == "77204021" &&
                    form.CommandText == draft && !save.IsEnabled, "locate without preparing");
                Check(!page.LocateEntity(77204021, false) && query.Text == "77204021", "wrong kind preserves filter");
                list.SelectedIndex = 0;
                string prepared = form.CommandText;
                Check(prepared.StartsWith("/spawn ") && prepared.Contains("77204021") && save.IsEnabled,
                    "explicit choice prepares entity");
                query.Text = "ID: 373309";
                Check(list.Items.Count == 0 && retry.IsVisible && !save.IsEnabled && form.CommandText == prepared,
                    "inventory ID gives guidance and keeps draft");
                retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(query.Text == "ID: 373309" && retry.IsVisible, "clear only the category first");
                retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(query.Text.Length == 0 && list.Items.Count > 1 && !retry.IsVisible, "clear query");
                foreach (string input in new[] { "#77204021", "ID: 77204021", "７７２０４０２１" })
                {
                    query.Text = input;
                    Check(list.Items.Count == 1 && list.SelectedIndex == -1 && form.CommandText == prepared,
                        "normalized search retains command " + input);
                }
                Check(page.LocateEntity(20010101, false), "locate monster");
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
                Check(list.Items.Count == 1 && query.Text == "20010101" && list.SelectedIndex == -1 &&
                    !save.IsEnabled && form.CommandText == prepared, "monster navigation retains command");
                Console.WriteLine("Spawn feedback checks passed");
            }
            finally
            {
                DockBar.Command.Text = previous;
                form.SelectPage(form.Home);
            }
        }
    }
}
