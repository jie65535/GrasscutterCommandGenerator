// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        // Opt-in. Exercise the actual host and theme resources with animations
        // both enabled and disabled. Never send commands, including via auto-run.
        private async Task ExerciseLifetime(int rounds)
        {
            Settings.Default.AutoCopy = false;
            // A nonzero interval exercises real idle time, timers and cache expiration.
            int.TryParse(Environment.GetEnvironmentVariable("GCT_SOAK_PAUSE_MS"), out int pause);
            var previous = new List<WeakReference>();
            using var process = Process.GetCurrentProcess();
            var pages = new[] { nameof(PageGiveItem), nameof(PageGiveWeapon), nameof(PageSetProp),
                nameof(PageScene), nameof(PageLandmarks), nameof(PageOpenCommand), nameof(PageSettings), nameof(PageHome) };
            var elapsed = new List<long>();
            for (int i = 0; i < rounds; i++)
            {
                Modern.Motion.Select(i % 2 == 0 ? "Off" : "On");
                foreach (string page in pages)
                {
                    var timer = Stopwatch.StartNew();
                    SelectPage(Pages[page]);
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    workbench.UpdateLayout();
                    elapsed.Add(timer.ElapsedMilliseconds);
                }
                previous.Add(new WeakReference(workbench));
                ChangeLanguage((i + 1) % MultiLanguage.Languages.Length);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (pause > 0) await Task.Delay(pause);
                if (i % 4 != 3 && i + 1 != rounds) continue;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                long memory = GC.GetTotalMemory(true);
                process.Refresh();
                Console.WriteLine($"Lifetime round {i + 1}: alive={string.Join(",", Enumerable.Range(0, previous.Count).Where(k => previous[k].IsAlive))} " +
                    $"heapMiB={memory / 1048576} privateMiB={process.PrivateMemorySize64 / 1048576} " +
                    $"handles={process.HandleCount} visits={elapsed.Count} p95ms={elapsed.OrderBy(n => n).ElementAt(elapsed.Count * 95 / 100)}");
            }
            // Drain queued callbacks, including short transitions and dispatcher timers.
            Modern.Motion.Select("Off");
            for (int i = 0; i < 4 && previous.Any(w => w.IsAlive); i++)
            {
                await Task.Delay(250);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Console.WriteLine($"Retained shells: {previous.Count(w => w.IsAlive)}");
            if (previous.Count(w => w.IsAlive) > 2)
                throw new InvalidOperationException("Old workbenches still rooted after language changes");
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void RunCommandLineChecks()
        {
            const string host = "https://server.invalid/path";
            if (!Program.CanReuseToken(host, "https://SERVER.invalid:443/path/opencommand/api/") ||
                new[] { "http://server.invalid/path", "https://server.invalid/Path", "https://server.invalid:4430/path",
                    "https://another.invalid/path", "https://user@server.invalid/path", "", null }
                    .Any(other => Program.CanReuseToken(host, other)))
                throw new InvalidOperationException("Command-line server matching");
        }
    }
}
