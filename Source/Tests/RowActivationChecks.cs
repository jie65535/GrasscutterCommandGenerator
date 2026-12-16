// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunRowActivationChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Row activation " + name);
            }
            static void Pointer(UIElement target, RoutedEvent phase, MouseButton button = MouseButton.Left) =>
                target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
                    { RoutedEvent = phase });
            static void Leave(UIElement target) =>
                target.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                    { RoutedEvent = Mouse.MouseLeaveEvent });

            var caption = new TextBlock { Text = "Preset" };
            var remove = new Button { Content = "Remove" };
            var first = new ListBoxItem { Content = new StackPanel { Children = { caption, remove } } };
            var second = new ListBoxItem { Content = "Other" };
            var list = new ListBox { Items = { first, second }, SelectedIndex = 0 };
            var header = new TextBlock { Text = "Scene" };
            using var overlay = AddTestOverlay(new StackPanel { Children = { list, header } });
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            int clicks = 0;
            RowActivation.Bind(list, () => clicks++);
            void Down(UIElement target) => Pointer(target, Mouse.PreviewMouseDownEvent);
            void Up(UIElement target) => Pointer(target, Mouse.PreviewMouseUpEvent);
            Up(caption);
            Down(first);
            Leave(first);
            Up(caption);
            Down(first);
            list.SelectedIndex = 1;
            Up(second);
            list.SelectedIndex = 0;
            Down(caption);
            Up(list);
            Down(remove);
            Up(remove);
            Down(caption);
            Up(remove);
            Down(first);
            list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                { RoutedEvent = Mouse.LostMouseCaptureEvent });
            Up(first);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(clicks == 0, "ignore bare release, drag, nested actions and lost capture");
            Down(caption);
            Up(first);
            Check(clicks == 0, "finish native release before changing the view");
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(clicks == 1, "same row exactly once");
            Down(first);
            first.Content = "Recycled";
            Up(first);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(clicks == 1, "recycled container");

            MouseButton? action = null;
            RowActivation.BindHeader(header, button => action = button);
            Pointer(header, Mouse.MouseDownEvent);
            Leave(header);
            Pointer(header, Mouse.MouseUpEvent);
            Pointer(header, Mouse.MouseDownEvent, MouseButton.Middle);
            Pointer(header, Mouse.MouseUpEvent, MouseButton.Middle);
            Check(action == null, "do not apply a tag on drag-out or middle click");
            foreach (var button in new[] { MouseButton.Left, MouseButton.Right })
            {
                action = null;
                Pointer(header, Mouse.MouseDownEvent, button);
                Check(action == null, "no changes on press");
                Pointer(header, Mouse.MouseUpEvent, button);
                Check(action == button, "preserve tag action " + button);
            }
            Console.WriteLine("Row activation checks passed");
        }
    }
}
