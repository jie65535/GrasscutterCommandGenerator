// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal Task RunPopupChecks() => CheckPopups(null);

        internal async Task CheckPopups(Action<string, FrameworkElement> capture)
        {
            static void Check(bool ok, string issue)
            {
                if (!ok) throw new InvalidOperationException("Popups · " + issue);
            }

            static IEnumerable<DependencyObject> Descendants(DependencyObject node)
            {
                yield return node;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Descendants(VisualTreeHelper.GetChild(node, i))) yield return child;
            }

            var text = new TextBox { Text = "test" };
            var secret = new PasswordBox();
            using var overlay = AddTestOverlay(new StackPanel { Children = { text, secret } });
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            text.SelectAll();
            foreach (Control field in new Control[] { text, secret })
            {
                field.Focus();
                // Ask WPF itself to build the editing menu, just like a keyboard invocation.
                var opening = (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs),
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { field, true }, null);
                field.RaiseEvent(opening);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var menu = PresentationSource.CurrentSources.OfType<HwndSource>()
                    .Where(s => s.RootVisual != null).SelectMany(s => Descendants(s.RootVisual))
                    .OfType<ContextMenu>().Single(m => m.IsOpen);
                try
                {
                    var entries = menu.Items.OfType<MenuItem>().ToList();
                    Check(Motion.Part(menu, "MenuBody") is Border panel && panel.Background == FindResource("Card"),
                        field.GetType().Name + " menu");
                    Check(entries.Count > 0 && entries.All(item => Motion.Part(item, "Gesture") != null),
                        "editor menu items " + entries.FirstOrDefault()?.GetType().Name);
                    Check(entries.Any(i => i.Command == ApplicationCommands.Paste && Equals(i.Header, UiText.Common.Paste)), "paste command");
                    Check(entries.Any(i => i.Command == ApplicationCommands.Copy && i.IsEnabled) == (field == text),
                        "copy follows selection and password protection");
                    if (field == text) capture?.Invoke("TextMenu", menu);
                }
                finally { menu.IsOpen = false; }
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            }

            var history = new ContextMenu { PlacementTarget = text };
            foreach (var title in new[] { UiText.Play.EditLine, UiText.Play.CopyCommand, UiText.Common.AddToQueue })
                history.Items.Add(MenuAction(title, () => { }));
            try
            {
                history.IsOpen = true;
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                capture?.Invoke("HistoryMenu", history);
                var item = new MenuItem { Header = new string('W', 140), IsEnabled = false };
                history.Items.Add(item);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(item.ActualHeight > 34 && history.ActualWidth < 500 && item.Opacity < 1, "wrap long disabled labels");
            }
            finally { history.IsOpen = false; }

            var sample = new TravelImport(new List<TravelPoint>())
            {
                Additions = { ParseTravelLine("A /tp 12 16 78 3"), ParseTravelLine("B /tp 90 16 23 3") }
            };
            var preview = TravelImportWindow(sample, "travel.txt");
            preview.WindowStartupLocation = WindowStartupLocation.Manual;
            preview.Left = preview.Top = -10000;
            try
            {
                preview.Show();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(Motion.Part(preview, "Surface") is Border surface && surface.Background == FindResource("Paper"),
                    "import dialog palette");
                capture?.Invoke("TravelImport", Motion.Part(preview, "Frame"));
                preview.Width = preview.MinWidth;
                preview.Height = preview.MinHeight;
                preview.UpdateLayout();
                Check(Descendants((Visual)preview.Content).OfType<Button>().All(b => b.ActualWidth > 0),
                    "resizable dialog actions");
            }
            finally { preview.Close(); }

            foreach (var buttons in new[] { MessageBoxButton.YesNo, MessageBoxButton.YesNoCancel, MessageBoxButton.OK })
            {
                var dialog = new WorkbenchDialog(this, UiText.Commands.RemoveAllCommandsFromTheQueue,
                    UiText.Commands.ClearQueue, buttons, MessageBoxImage.Question)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000
                };
                var expected = buttons == MessageBoxButton.YesNo ? MessageBoxResult.No :
                    buttons == MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.Cancel;
                try
                {
                    dialog.Show();
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    var actions = dialog.Actions.Children.OfType<Button>().ToList();
                    Check(dialog.Result == expected && actions.Last().IsDefault && actions.Last().IsCancel,
                        "safe default " + buttons);
                    Check(dialog.Message.Foreground == FindResource("Ink"), "message theme");
                    if (buttons == MessageBoxButton.YesNo) capture?.Invoke("Prompt", Motion.Part(dialog, "Frame"));
                    if (buttons == MessageBoxButton.YesNoCancel)
                    {
                        dialog.Message.Text = new string('W', 6000);
                        dialog.UpdateLayout();
                        Check(dialog.Message.ExtentHeight > dialog.Message.ViewportHeight && actions.All(b => b.IsVisible), "long message");
                        actions.First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(dialog.Result == MessageBoxResult.Yes, "explicit confirmation");
                    }
                    else
                    {
                        var dismiss = (Button)Motion.Part(dialog, "Dismiss");
                        ((RoutedCommand)dismiss.Command).Execute(null, dismiss);
                        Check(!dialog.IsVisible, "dismiss prompt");
                        Check(dialog.Result == expected, "close result");
                    }
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }
        }
    }
}
