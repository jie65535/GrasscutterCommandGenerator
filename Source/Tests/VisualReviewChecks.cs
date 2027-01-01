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
            string fixture = mode == "server-options" ? Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
                "GcTools-" + Guid.NewGuid().ToString("N").Substring(0, 8), "LocalServer")).FullName : null;
            var prior = Settings.Default.ServerFolder;
            try
            {
                if (fixture != null)
                {
                    File.WriteAllText(Path.Combine(fixture, "config.json"), Workbench.ExampleServer);
                    Settings.Default.ServerFolder = fixture;
                }
                await Review(fixture);
            }
            finally
            {
                Settings.Default.ServerFolder = prior;
                if (fixture != null)
                {
                    File.Delete(Path.Combine(fixture, "config.json"));
                    Directory.Delete(fixture);
                    Directory.Delete(Path.GetDirectoryName(fixture));
                }
            }

            async Task Review(string directory)
            {
                results.WriteLine("Language\tWidth\tHeight\tPage\tMilliseconds");
                foreach (int language in (mode is "all" or "travel" or "popups" or "local" or "banners" or "server-folder" or "server-options" ? new[] { 0, 2, 3, 1 } : new[] { 0, 3 }))
                {
                    ChangeLanguage(language);
                    workbench.ApplyTestTheme(language % 2 == 0 ? "Light" : "Dark");
                    if (mode == "server-options")
                    {
                        await workbench.ReviewOptions(Path.Combine(directory, "config.json"), view =>
                        {
                            int w = (int)view.ActualWidth + 36, h = (int)view.ActualHeight + 36;
                            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                            var bg = new DrawingVisual();
                            using (var draw = bg.RenderOpen())
                                draw.DrawRectangle((Brush)view.FindResource("Paper"), null, new System.Windows.Rect(0, 0, w, h));
                            bitmap.Render(bg);
                            bitmap.Render(view);
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(bitmap));
                            using var file = File.Create(Path.Combine(path, $"{CultureInfo.CurrentUICulture.Name}-ServerOptions.png"));
                            encoder.Save(file);
                        });
                    }
                    if (mode == "banners")
                    {
                        int index = 0;
                        await workbench.ReviewShenBanners(view =>
                        {
                            var bitmap = new RenderTargetBitmap((int)view.ActualWidth + 36, (int)view.ActualHeight + 26, 96, 96, PixelFormats.Pbgra32);
                            var background = new DrawingVisual();
                            using (var draw = background.RenderOpen())
                                draw.DrawRectangle((Brush)view.FindResource("Paper"), null, new System.Windows.Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
                            bitmap.Render(background);
                            bitmap.Render(view);
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(bitmap));
                            using var file = File.Create(Path.Combine(path, $"{CultureInfo.CurrentUICulture.Name}-{++index}-ShenBanners.png"));
                            encoder.Save(file);
                        });
                        continue;
                    }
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
                            if (mode == "server-options" && page is not (PageSettings or PageHome)) continue;
                            if (mode == "server-folder" && page is not PageSettings) continue;
                            if (mode == "travel" && page is not PageScene) continue;
                            if (mode == "local" && page is not PageOpenCommand) continue;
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
                            if (mode == "server-options" && page is PageHome) await Task.Delay(150);
                            if (mode is "server-folder" or "server-options" && page is PageSettings)
                            {
                                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                                workbench.ReviewServerFolder();
                            }
                            await Capture((mode == "server-options" ? "Local" : "") + page.GetType().Name);
                            if (mode == "local") await workbench.ReviewLocal(Capture);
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
}

namespace GrasscutterTools.Modern
{
    internal partial class PluginGuide
    {
        internal void ReviewFixture(bool shen, bool ready)
        {
            Present(new Inspection
            {
                Root = shen ? @"D:\Servers\Open-Shen" : @"D:\Servers\AstaPS",
                IsShen = shen, CanLogin = ready, CanEnable = shen && !ready, CanInstall = !shen,
                Host = !shen ? "http://127.0.0.1:8088" : ready ? "http://127.0.0.1:22400" : null,
                Note = !shen ? "config.json   ·   http://127.0.0.1:8088" :
                    ready ? "open-shen.toml   ·   http://127.0.0.1:22400" : UiText.Help.LocalShenOff,
                PluginNote = !shen ? UiText.Help.LocalMissing : ready ? UiText.Help.LocalShenReady : UiText.Help.LocalShenPlan
            });
            if (ready) Reachable.Text = UiText.Help.LocalListening;
        }
    }

    internal partial class Workbench
    {
        internal void ApplyTestTheme(string theme) => SetTheme(theme);

        internal async Task ReviewLocal(Func<string, Task> capture)
        {
            var center = (ConnectionCenter)EditorSlot.Content;
            center.OpenGuide();
            var guide = center.Local;
            await capture("LocalFolder");
            guide.ReviewFixture(false, false);
            await capture("LocalPlugin");
            guide.ReviewFixture(true, false);
            await capture("LocalShen");
            guide.ReviewFixture(true, true);
            await capture("LocalReady");
            guide.Folder.Clear();
            center.ChooseManual.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await capture("ManualConnection");
        }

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
