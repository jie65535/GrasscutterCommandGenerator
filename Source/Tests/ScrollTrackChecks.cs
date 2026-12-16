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
        internal async Task RunScrollTrackChecks()
        {
            static void Check(bool result, string issue)
            {
                if (!result) throw new InvalidOperationException("Scroll track " + issue);
            }

            static Point At(Track track, double fraction)
            {
                var thumb = track.Thumb;
                return track.Orientation == Orientation.Horizontal
                    ? new Point(thumb.ActualWidth / 2 + fraction * (track.ActualWidth - thumb.ActualWidth), track.ActualHeight / 2)
                    : new Point(track.ActualWidth / 2, thumb.ActualHeight / 2 + fraction * (track.ActualHeight - thumb.ActualHeight));
            }

            static void Drag(Thumb thumb, double x, double y)
            {
                thumb.RaiseEvent(new DragStartedEventArgs(0, 0));
                thumb.RaiseEvent(new DragDeltaEventArgs(x, y));
                thumb.RaiseEvent(new DragCompletedEventArgs(x, y, false));
            }

            var viewer = new ScrollViewer
            {
                Width = 270, Height = 180,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new Border { Width = 30000, Height = 20000 }
            };
            var slider = new Slider { Width = 210, Maximum = 100, Value = 20, IsSnapToTickEnabled = true };
            var upright = new Slider { Orientation = Orientation.Vertical, Width = 28, Height = 180, Maximum = 100 };
            var panel = new StackPanel { Children = { viewer, slider, upright } };
            using (AddTestOverlay(panel))
            {
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var horizontal = (ScrollBar)Motion.Part(viewer, "PART_HorizontalScrollBar");
                var vertical = (ScrollBar)Motion.Part(viewer, "PART_VerticalScrollBar");
                var h = (ScrollTrack)Motion.Part(horizontal, "PART_Track");
                var v = (ScrollTrack)Motion.Part(vertical, "PART_Track");
                Check(h.JumpTo(At(h, .80)) && v.JumpTo(At(v, .72)), "both axes accept a track press");
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(Math.Abs(viewer.HorizontalOffset / viewer.ScrollableWidth - .80) < .01 &&
                    Math.Abs(viewer.VerticalOffset / viewer.ScrollableHeight - .72) < .01, "scroll to the clicked point");
                Check(!v.JumpTo(v.Thumb.TranslatePoint(new Point(2, 2), v)) && !h.JumpTo(new Point(-1, 5)),
                    "thumb and off-track input stay native");
                Check(v.JumpTo(At(v, .1)), "press above the thumb");
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(Math.Abs(viewer.VerticalOffset / viewer.ScrollableHeight - .1) < .01, "jump backward");

                var across = (Track)Motion.Part(slider, "PART_Track");
                var up = (Track)Motion.Part(upright, "PART_Track");
                Check(slider.IsMoveToPointEnabled && upright.IsMoveToPointEnabled && up.ActualHeight > 160 &&
                    Math.Abs(across.ValueFromPoint(At(across, .75)) - 75) < 1 &&
                    Math.Abs(up.ValueFromPoint(At(up, .25)) - 75) < 1, "native slider positioning");
                Slider.IncreaseSmall.Execute(null, slider);
                Check(slider.Value == 21, "slider keyboard step");
                Drag(across.Thumb, 10, 0);
                Drag(v.Thumb, 0, 8);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(slider.Value > 21 && viewer.VerticalOffset > viewer.ScrollableHeight * .13, "native thumb drag");
                upright.IsDirectionReversed = true;
                upright.UpdateLayout();
                Check(Math.Abs(up.ValueFromPoint(At(up, .25)) - 25) < 1, "reversed vertical slider");
            }

            var bar = new ScrollBar { Minimum = 10, Maximum = 110, Height = 235 };
            var window = new StudioWindow(this, "Scroll track", null, new UserControl { Content = bar })
                { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
            try
            {
                window.Show();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var track = (ScrollTrack)Motion.Part(bar, "PART_Track");
                Check(track.JumpTo(At(track, .6)) && Math.Abs(bar.Value - 70) < 1, "standalone window and nonzero minimum");
                bar.IsEnabled = false;
                Check(!track.JumpTo(At(track, .1)), "disabled");
            }
            finally { window.Close(); }
        }
    }
}
