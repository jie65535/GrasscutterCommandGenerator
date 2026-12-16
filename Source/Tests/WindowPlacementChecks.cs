// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Drawing;
using GrasscutterTools.Forms;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void RunWindowPlacementChecks()
        {
            HighDPIUtil.SetDpiAwareness(); // Calling after the host owns an HWND must not abort startup.
            var left = new Rectangle(-1920, -180, 1920, 1040);
            var saved = new Rectangle(-1640, -120, 1240, 750);
            if (WindowPlacement.Restore(saved, left, Size.Empty) != saved)
                throw new InvalidOperationException("Left monitor coordinates");
            foreach (var area in new[] { left, new Rectangle(0, 40, 1366, 728), new Rectangle(1920, 0, 3840, 2120) })
            foreach (int dpi in new[] { 96, 120, 144, 192 })
            {
                var min = WindowPlacement.Fit(910, 545, dpi, area.Size);
                foreach (var old in new[] { saved, new Rectangle(0, -30000, 4800, 2600), new Rectangle(-50, 20, 0, 0) })
                {
                    var restored = WindowPlacement.Restore(old, area, min);
                    if (!area.Contains(restored) || restored.Width < min.Width || restored.Height < min.Height)
                        throw new InvalidOperationException($"Unreachable window at {dpi} DPI");
                }
            }
        }
    }
}
