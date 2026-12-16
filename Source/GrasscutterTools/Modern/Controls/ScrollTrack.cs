// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace GrasscutterTools.Modern
{
    internal sealed class ScrollTrack : Track
    {
        // Framework Track caches the thumb center until the next arrange pass.
        static ScrollTrack() => IsDirectionReversedProperty.OverrideMetadata(typeof(ScrollTrack),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange));

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            // Sliders handle move-to-point and tick snapping natively.
            if (!e.Handled && TemplatedParent is ScrollBar && JumpTo(e.GetPosition(this))) e.Handled = true;
        }

        internal bool JumpTo(Point point)
        {
            if (!IsEnabled || TemplatedParent is not ScrollBar bar || Thumb == null || Thumb.IsDragging ||
                Maximum <= Minimum || !new Rect(RenderSize).Contains(point) ||
                new Rect(Thumb.RenderSize).Contains(TranslatePoint(point, Thumb))) return false;

            // Track accounts for orientation, direction, the minimum thumb size and logical units.
            double offset = ValueFromPoint(point);
            if (double.IsNaN(offset) || double.IsInfinity(offset)) return false;
            if (bar.TemplatedParent is ScrollViewer viewer)
            {
                if (Orientation == Orientation.Vertical) viewer.ScrollToVerticalOffset(offset);
                else viewer.ScrollToHorizontalOffset(offset);
            }
            else bar.SetCurrentValue(RangeBase.ValueProperty, offset);
            return true;
        }
    }
}
