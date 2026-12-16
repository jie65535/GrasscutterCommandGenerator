// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Drawing;

namespace GrasscutterTools.Forms
{
    internal static class WindowPlacement
    {
        // Working coordinates can be negative. Keep the full title bar reachable
        // even if the saved monitor was unplugged or its taskbar moved.
        internal static Rectangle Restore(Rectangle saved, Rectangle area, Size minimum)
        {
            int width = Math.Min(area.Width, Math.Max(minimum.Width, saved.Width));
            int height = Math.Min(area.Height, Math.Max(minimum.Height, saved.Height));
            return new Rectangle(
                Math.Max(area.Left, Math.Min(area.Right - width, saved.X)),
                Math.Max(area.Top, Math.Min(area.Bottom - height, saved.Y)),
                width, height);
        }

        internal static Size Fit(int width, int height, int dpi, Size area)
        {
            int Scale(int pixels) => (int)Math.Round(pixels * (dpi / 96d));
            return new Size(Math.Min(area.Width, Scale(width)), Math.Min(area.Height, Scale(height)));
        }
    }
}
