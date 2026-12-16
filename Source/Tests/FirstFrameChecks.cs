// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // The root Grid's first column is the navigation rail. Temporary controls
        // need the same content bounds and resources as the page being exercised.
        private IDisposable AddTestOverlay(FrameworkElement child)
        {
            var overlay = new TestOverlay { Child = child };
            overlay.SetResourceReference(BackgroundProperty, "Paper");
            PageArea.Children.Add(overlay);
            return overlay;
        }

        private sealed class TestOverlay : Border, IDisposable
        {
            public void Dispose()
            {
                (Parent as Panel)?.Children.Remove(this);
                Child = null;
            }
        }

        private ConnectionCenter NewVerificationFixture()
        {
            var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixture", Guid.NewGuid() + ".dat");
            return new ConnectionCenter((PageOpenCommand)form.Pages[nameof(PageOpenCommand)],
                () => { }, Brushes.Transparent, new ServerVault(file));
        }

        internal async Task RunFirstFrameChecks()
        {
            string previous = Motion.Mode;
            var original = current;
            var history = visits.ToArray();
            var pages = new[] { nameof(PageSpawn), nameof(PageTasks), nameof(PageHotKey), nameof(PageMail) };
            try
            {
                foreach (var mode in Motion.Enabled ? new[] { "On", "Off" } : new[] { "Off", "On" })
                {
                    Motion.Select(mode);
                    form.SelectPage(form.Home);
                    foreach (string name in pages)
                        await CheckFirstRender(() => Navigate(name), () => CheckEditor(name));
                    await CheckFirstRender(() => Array.ForEach(pages, Navigate), () => CheckEditor(pages.Last()));

                    using var center = NewVerificationFixture();
                    using (AddTestOverlay(center))
                        await CheckFirstRender(null, () => CheckBounds(center));
                    if (center.Parent != null) throw new InvalidOperationException("Fixture still attached");
                }
            }
            finally
            {
                Motion.Select(previous);
                visits.Clear();
                visits.AddRange(history);
                form.SelectPage(original);
            }
            Console.WriteLine("First-frame checks passed");

            void Navigate(string name) => form.SelectPage(form.Pages[name]);

            void CheckBounds(FrameworkElement view)
            {
                var origin = view.TranslatePoint(new Point(), this);
                var area = PageArea.TranslatePoint(new Point(), this);
                if (!view.IsVisible || !view.IsArrangeValid || area.X < RailWidth.ActualWidth ||
                    view.ActualWidth <= 0 || view.ActualHeight <= 0 ||
                    Math.Abs(origin.X - area.X) > 1 || Math.Abs(origin.Y - area.Y) > 8 ||
                    view.ActualWidth < PageArea.ActualWidth - 1 || view.ActualHeight < PageArea.ActualHeight - 1)
                    throw new InvalidOperationException($"First frame {Motion.Mode} {current.Name} at {origin}, size {view.RenderSize}");
            }

            void CheckEditor(string name)
            {
                if (current.Name != name || editor == null || EditorSlot.Content != editor.View || current.FindForm() != null)
                    throw new InvalidOperationException("Unexpected source page or editor");
                var view = editor.View;
                CheckBounds(view);
                var columns = view.Children.OfType<ScrollViewer>().ToArray();
                if (columns.Length != 2 || columns.Any(c => c.ActualWidth < view.ActualWidth / 3 ||
                    c.Content is not StackPanel { ActualHeight: > 0 }) ||
                    columns[1].TranslatePoint(new Point(), view).X < columns[0].ActualWidth)
                    throw new InvalidOperationException($"First frame {Motion.Mode} {current.Name} missing or overlapping columns");
            }
        }

        // Observe the first layout about to be painted. Calling UpdateLayout or
        // waiting for idle here could hide a one-frame regression.
        private static async Task CheckFirstRender(Action navigate, Action inspect)
        {
            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Capture(object sender, EventArgs args)
            {
                CompositionTarget.Rendering -= Capture;
                try { inspect(); completed.SetResult(true); }
                catch (Exception e) { completed.SetException(e); }
            }
            CompositionTarget.Rendering += Capture;
            try
            {
                navigate?.Invoke();
                if (await Task.WhenAny(completed.Task, Task.Delay(5000)) != completed.Task)
                    throw new TimeoutException("No WPF frame rendered");
                await completed.Task;
            }
            finally { CompositionTarget.Rendering -= Capture; }
        }
    }
}
