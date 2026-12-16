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
            foreach (int language in (mode == "all" ? new[] { 0, 2, 3, 1 } : new[] { 0, 3 }))
            {
                ChangeLanguage(language);
                workbench.ApplyTestTheme(language % 2 == 0 ? "Light" : "Dark");
                foreach (int width in new[] { 910, 1150 })
                {
                    int height = width == 910 ? 545 : 790;
                    Size = new System.Drawing.Size(width * DeviceDpi / 96, height * DeviceDpi / 96);
                    foreach (var page in Pages.Values.ToArray())
                    {
                        var clock = Stopwatch.StartNew();
                        SelectPage(page);
                        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                        workbench.UpdateLayout();
                        clock.Stop();
                        int w = (int)Math.Ceiling(workbench.ActualWidth);
                        int h = (int)Math.Ceiling(workbench.ActualHeight);
                        string name = page.GetType().Name;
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
    }
}
