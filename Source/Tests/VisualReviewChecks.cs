// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GrasscutterTools.Modern;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        // Explicitly requested in an isolated fixture only. Render the WPF tree, never the desktop.
        private async Task ReviewPages(string mode)
        {
            Motion.Select("Off");
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Review");
            Directory.CreateDirectory(path);
            using var results = new StreamWriter(Path.Combine(path, "review.tsv"));
            results.WriteLine("Language\tWidth\tHeight\tPage\tMilliseconds");
            foreach (int language in (mode is "all" or "travel" or "popups" ? new[] { 0, 2, 3, 1 } : new[] { 0, 3 }))
            {
                ChangeLanguage(language);
                workbench.ApplyTestTheme(language % 2 == 0 ? "Light" : "Dark");
                if (mode == "popups")
                {
                    await workbench.CheckPopups((name, view) =>
                    {
                        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth) + 24,
                            (int)Math.Ceiling(view.ActualHeight) + 24, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(view);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(path, $"{CultureInfo.CurrentUICulture.Name}-{name}.png"));
                        encoder.Save(file);
                    });
                    continue;
                }
                foreach (int width in new[] { 910, 1150 })
                {
                    int height = width == 910 ? 545 : 790;
                    Size = new System.Drawing.Size(width * DeviceDpi / 96, height * DeviceDpi / 96);
                    foreach (var page in Pages.Values.ToArray())
                    {
                        if (mode == "travel" && page is not PageScene) continue;
                        var clock = Stopwatch.StartNew();
                        SelectPage(page);
                        async Task Capture(string name)
                        {
                            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                            workbench.UpdateLayout();
                            clock.Stop();
                            int w = (int)Math.Ceiling(workbench.ActualWidth);
                            int h = (int)Math.Ceiling(workbench.ActualHeight);
                            if (w <= 0 || h <= 0 || currentPage != page) throw new InvalidOperationException(name);
                            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                            bitmap.Render(workbench);
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(bitmap));
                            string culture = CultureInfo.CurrentUICulture.Name;
                            using (var file = File.Create(Path.Combine(path, $"{culture}-{width}-{name}.png")))
                                encoder.Save(file);
                            results.WriteLine($"{culture}\t{w}\t{h}\t{name}\t{clock.ElapsedMilliseconds}");
                        }
                        await Capture(page.GetType().Name);
                        if (mode == "travel")
                        {
                            workbench.ReviewTravel("edit");
                            await Capture("TravelEdit");
                            workbench.ReviewTravel("raw");
                            await Capture("TravelRaw");
                            workbench.ReviewTravel("reset");
                        }
                    }
                }
            }
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void ApplyTestTheme(string theme) => SetTheme(theme);

        internal void ReviewTravel(string state)
        {
            if (state == "edit")
                ((System.Windows.Controls.Button)landmarkPage.FindName("LandmarkEdit"))
                    .RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            else if (state == "raw") OpenWorldMap();
            else BrowseLandmarks("");
        }
    }
}
