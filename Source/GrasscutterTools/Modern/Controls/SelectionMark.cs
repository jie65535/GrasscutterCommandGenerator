// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GrasscutterTools.Modern
{
    /// <summary>A selection indicator that stays legible over both light and dark portrait art.</summary>
    internal sealed class SelectionMark : Border
    {
        private static readonly Geometry Tick = Geometry.Parse("M2 6 L5 9 L11 2.5");

        public static Brush Fill { get; } = new SolidColorBrush(Color.FromRgb(32, 76, 137));

        static SelectionMark()
        {
            Fill.Freeze();
            Tick.Freeze();
        }

        public SelectionMark()
        {
            IsHitTestVisible = false;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Top;
            Width = Height = 22;
            CornerRadius = new CornerRadius(16);
            BorderThickness = new Thickness(1.5);
            BorderBrush = Brushes.White;
            Background = Fill;
            Child = new Viewbox
            {
                Margin = new Thickness(2),
                Child = new Path
                {
                    Width = 13, Height = 12, Data = Tick, Stroke = Brushes.White, StrokeThickness = 2.4,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                }
            };
        }
    }
}
