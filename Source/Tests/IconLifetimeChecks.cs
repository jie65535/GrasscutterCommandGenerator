// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunIconLifetimeChecks()
        {
            static void Check(bool ok, string issue)
            {
                if (!ok) throw new InvalidOperationException("Icon lifetime " + issue);
            }
            static async Task Wait(Task signal)
            {
                if (await Task.WhenAny(signal, Task.Delay(3000)) != signal)
                    throw new TimeoutException("An unused icon request remained active");
                await signal;
            }

            var first = OnlineIcons.BundledThumbnail("Item/201");
            var second = OnlineIcons.BundledThumbnail("Avatar/1002");
            Check(first?.IsFrozen == true && second?.IsFrozen == true, "offline fixture");
            var pending = new TaskCompletionSource<ImageSource>();
            CancellationToken worker = default;
            int calls = 0;
            var images = new CatalogImages((name, token) =>
            {
                calls++;
                worker = token;
                return pending.Task;
            }, 2);

            using var left = new CancellationTokenSource();
            using var right = new CancellationTokenSource();
            var one = images.Get("Avatar/1002", left.Token);
            var two = images.Get("Avatar/10000002", right.Token);
            Check(calls == 1, "same asset requested twice");
            left.Cancel();
            await Wait(one);
            Check(await one == null && !worker.IsCancellationRequested, "other row still visible");
            right.Cancel();
            await Wait(two);
            Check(await two == null && worker.IsCancellationRequested, "last reader");

            var old = pending;
            pending = new TaskCompletionSource<ImageSource>();
            var retry = images.Get("Avatar/1002");
            old.SetResult(first);
            pending.SetResult(second);
            Check(await retry == second && calls == 2 && await images.Get("Avatar/10000002") == second,
                "recycle and retry");

            pending = new TaskCompletionSource<ImageSource>();
            var late = images.Get("Item/201");
            images.Clear();
            Check(worker.IsCancellationRequested, "clear interrupts pending reads");
            pending.SetResult(first);
            Check(await late == null && !images.TryGet("Item/201", out _) && !images.TryGet("Avatar/1002", out _),
                "late result repopulated the cache");

            var recent = new CatalogImages((_, _) => Task.FromResult(first), 2);
            await recent.Get("Item/201");
            await recent.Get("Item/202");
            await recent.Get("Item/201");
            await recent.Get("Item/203");
            Check(recent.TryGet("Item/201", out _) && recent.TryGet("Item/203", out _) &&
                !recent.TryGet("Item/202", out _), "bounded cache retains frequently reused icons");

            // Exercise real inherited properties, recycling, hiding and unloading with
            // a blocked loader. No network access or file cache is involved.
            var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var rows = new CatalogImages((asset, token) =>
            {
                if (asset == OnlineIcons.AssetName("Avatar/1002")) return Task.FromResult(second);
                var waiting = new TaskCompletionSource<ImageSource>(TaskCreationOptions.RunContinuationsAsynchronously);
                var signal = canceled;
                token.Register(() => { waiting.TrySetCanceled(); signal.TrySetResult(true); });
                return waiting.Task;
            });
            var icon = new StudioIcon { IconKey = "Item/201", Width = 36, Height = 36 };
            var panel = new StackPanel { Children = { icon } };
            StudioIcon.Attach(panel, rows);
            using (AddTestOverlay(panel))
            {
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                icon.IconKey = "Avatar/1002";
                await Wait(canceled.Task);
                Check(icon.Source == second, "recycled cell shows current artwork");

                canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                icon.IconKey = "Item/201";
                panel.Visibility = Visibility.Collapsed;
                await Wait(canceled.Task);
                Check(icon.Source == null, "hidden page releases its bitmap");
                canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                panel.Visibility = Visibility.Visible;
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            }
            await Wait(canceled.Task);
            StudioIcon.Detach(panel);
        }
    }
}
