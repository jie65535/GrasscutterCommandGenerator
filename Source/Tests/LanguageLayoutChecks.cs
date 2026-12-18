// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        internal async Task CheckLanguageLayout()
        {
            string Describe() => $"modern={IsModern}, state={WindowState}, bounds={Bounds}, restore={RestoreBounds}, " +
                $"client={ClientSize}, host={modernHost?.Bounds}, " +
                $"WPF={workbench?.ActualWidth}x{workbench?.ActualHeight}, " +
                $"scale={AutoScaleDimensions}/{CurrentAutoScaleDimensions}, dpi={DeviceDpi}";
            var original = Bounds;
            var originalMaximum = MaximizedBounds;
            var originalPage = currentPage;
            var originalOpacity = Opacity;
            try
            {
                // Compatibility overrides can ignore offscreen maximized bounds.
                // Keep the real HWND transparent as well, so the fixture never flashes.
                Opacity = 0;
                foreach (bool modern in new[] { true, false })
                {
                    ChangeLayout(modern);
                    foreach (bool maximized in new[] { true, false })
                    {
                        WindowState = FormWindowState.Normal;
                        Bounds = new Rectangle(original.Location, new Size(
                            Math.Max(original.Width, MinimumSize.Width), Math.Max(original.Height, MinimumSize.Height)));
                        if (maximized)
                        {
                            // A real maximized HWND, kept outside the entire desktop.
                            var desktop = SystemInformation.VirtualScreen;
                            MaximizedBounds = new Rectangle(desktop.Left - 4096, desktop.Top, 1920, 1080);
                            WindowState = FormWindowState.Maximized;
                        }
                        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                        var bounds = Bounds;
                        var restore = RestoreBounds;
                        var client = ClientSize;
                        var minimum = MinimumSize;
                        var dimensions = AutoScaleDimensions;
                        foreach (int language in new[] { 2, 3, 1, 0, 1, 3, 2, 0 })
                        {
                            ChangeLanguage(language);
                            // Let normal layout settle without resizing or explicitly refreshing it.
                            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                            if (WindowState != (maximized ? FormWindowState.Maximized : FormWindowState.Normal) ||
                                Bounds != bounds || RestoreBounds != restore || ClientSize != client ||
                                MinimumSize != minimum || AutoScaleDimensions != dimensions)
                                throw new InvalidOperationException("Language changed the window layout: " + Describe());
                            if (!modern) continue;
                            if (modernHost.Bounds != ClientRectangle)
                                throw new InvalidOperationException("Language changed the host layout: " + Describe());
                            var scale = System.Windows.PresentationSource.FromVisual(workbench).CompositionTarget.TransformToDevice;
                            if (Math.Abs(workbench.ActualWidth * scale.M11 - modernHost.ClientSize.Width) > 1 ||
                                Math.Abs(workbench.ActualHeight * scale.M22 - modernHost.ClientSize.Height) > 1)
                                throw new InvalidOperationException("Language changed the WPF viewport: " + Describe());
                        }
                        Console.WriteLine("Language layout preserved: " + Describe());
                        WindowState = FormWindowState.Normal;
                        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                        if (Bounds != restore)
                            throw new InvalidOperationException("Language changed the restored window: " + Describe());
                    }
                }
            }
            finally
            {
                WindowState = FormWindowState.Normal;
                MaximizedBounds = originalMaximum;
                ChangeLayout(true);
                Bounds = original;
                SelectPage(originalPage);
                Opacity = originalOpacity;
            }
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal Task RunLanguageLayoutChecks() => form.CheckLanguageLayout();
    }
}
