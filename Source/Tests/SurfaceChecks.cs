// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunSurfaceChecks()
        {
            static void Check(bool ok, string issue)
            {
                if (!ok) throw new InvalidOperationException("Shared controls · " + issue);
            }

            var viewer = new ScrollViewer
            {
                Height = 145, Width = 268, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new Border { Width = 30000, Height = 40000 }
            };
            var text = new TextBox();
            var secret = new PasswordBox();
            var list = new ListBox { Items = { "First", "Second" } };
            var panel = new StackPanel { Children = { viewer, text, secret, list }, Width = 280 };
            using var overlay = AddTestOverlay(panel);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            var vertical = (ScrollBar)Motion.Part(viewer, "PART_VerticalScrollBar");
            var horizontal = (ScrollBar)Motion.Part(viewer, "PART_HorizontalScrollBar");
            var v = (Track)Motion.Part(vertical, "PART_Track");
            var h = (Track)Motion.Part(horizontal, "PART_Track");
            Check(v?.Orientation == Orientation.Vertical && v.IsDirectionReversed &&
                v.IncreaseRepeatButton.Command == ScrollBar.PageDownCommand && v.Thumb.ActualWidth >= 11, "vertical track");
            Check(h?.Orientation == Orientation.Horizontal && !h.IsDirectionReversed &&
                h.IncreaseRepeatButton.Command == ScrollBar.PageRightCommand && h.Thumb.ActualHeight >= 11, "horizontal track");
            Check(v.Thumb.ActualHeight >= 22 && h.Thumb.ActualWidth >= 22, "thumb minimum on long pages");
            Check(Motion.Part(v.Thumb, "Rest") is Border && Motion.Part(h.Thumb, "Active") is Border, "shared template");
            ScrollBar.PageRightCommand.Execute(null, horizontal);
            ScrollBar.PageDownCommand.Execute(null, vertical);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(viewer.HorizontalOffset > 0 && viewer.VerticalOffset > 0, "native paging in both axes");

            text.Focus();
            Check(EditingInput && !form.HandleShortcut(System.Windows.Forms.Keys.A), "text entry owns letters");
            secret.Focus();
            Check(EditingInput && Motion.Part(secret, "Underline") is { } line && Motion.GetMarked(line),
                "password editor owns keys and shows focus");
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
            row.Focus();
            Check(!EditingInput && Motion.Part(row, "FocusRing")?.IsVisible == true, "keyboard focus on a list row");
            var tip = new ToolTip { PlacementTarget = text, Content = new string('文', 80) };
            text.ToolTip = tip;
            try
            {
                tip.IsOpen = true;
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(Motion.Part(tip, "TipFrame") is Border tipFrame && tipFrame.Background == FindResource("Card") &&
                    tip.ActualWidth <= 408 && tip.ActualHeight > 48, "wrapped help follows the active theme");
            }
            finally { tip.IsOpen = false; }
            var menu = new ContextMenu();
            menu.PlacementTarget = text;
            var option = new MenuItem { Header = "简体中文", IsChecked = true };
            menu.Items.Add(option);
            try
            {
                menu.IsOpen = true;
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(Motion.Part(menu, "MenuBody") is Border frame && frame.Background == FindResource("Card") &&
                    Motion.Part(option, "Check")?.IsVisible == true && option.Foreground == FindResource("Ink"),
                    "action menu shows current option using active palette");
            }
            finally { menu.IsOpen = false; }
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(!menu.IsMouseCaptureWithin && !menu.IsOpen, "popup releases pointer");
            Console.WriteLine("Shared surface checks passed");
        }
    }
}
