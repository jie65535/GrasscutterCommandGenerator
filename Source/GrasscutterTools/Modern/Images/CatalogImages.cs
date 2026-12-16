// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // Requests and cache updates run on the UI dispatcher. Only the loader goes
        // to the worker pool. A recycled cell can leave without canceling its siblings.
        internal sealed class CatalogImages
        {
            private sealed class Pending
            {
                internal readonly CancellationTokenSource Stop = new();
                internal Task<ImageSource> Loading;
                internal int Readers;
            }

            private readonly Dictionary<string, Pending> pending = new();
            private readonly Dictionary<string, (ImageSource Image, LinkedListNode<string> Node)> cache = new();
            private readonly LinkedList<string> order = new();
            private readonly Func<string, CancellationToken, Task<ImageSource>> load;
            private readonly int capacity;

            internal CatalogImages(Func<string, CancellationToken, Task<ImageSource>> load = null, int capacity = 192)
            {
                this.load = load ?? OnlineIcons.Load;
                this.capacity = capacity;
            }

            internal static CatalogImages Shared { get; } = new();
            internal static CatalogImages Reset()
            {
                Shared.Clear();
                return Shared;
            }

            internal void Clear()
            {
                cache.Clear();
                order.Clear();
                var outstanding = new List<Pending>(pending.Values);
                pending.Clear();
                foreach (var work in outstanding) work.Stop.Cancel();
            }

            internal bool TryGet(string key, out ImageSource image)
            {
                image = null;
                if (OnlineIcons.AssetName(key) is not string name || !cache.TryGetValue(name, out var hit))
                    return false;
                order.Remove(hit.Node);
                order.AddLast(hit.Node);
                image = hit.Image;
                return true;
            }

            internal async Task<ImageSource> Get(string key, CancellationToken token = default)
            {
                if (token.IsCancellationRequested) return null;
                if (TryGet(key, out var image)) return image;
                if (OnlineIcons.AssetName(key) is not string name) return null;
                if (!pending.TryGetValue(name, out var work))
                {
                    pending[name] = work = new Pending();
                    work.Loading = LoadAsync(name, work);
                }

                work.Readers++;
                try
                {
                    if (!token.CanBeCanceled || work.Loading.IsCompleted) return await work.Loading;
                    var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var registration = token.Register(() => stopped.TrySetResult(true));
                    if (await Task.WhenAny(work.Loading, stopped.Task) != work.Loading || token.IsCancellationRequested)
                        return null;
                    return await work.Loading;
                }
                finally
                {
                    if (--work.Readers == 0 && pending.TryGetValue(name, out var current) && work == current)
                    {
                        pending.Remove(name);
                        work.Stop.Cancel();
                    }
                }
            }

            private async Task<ImageSource> LoadAsync(string name, Pending work)
            {
                try
                {
                    var image = await load(name, work.Stop.Token);
                    if (image == null || work.Stop.IsCancellationRequested) return null;
                    if (cache.Count >= capacity)
                    {
                        cache.Remove(order.First.Value);
                        order.RemoveFirst();
                    }
                    cache[name] = (image, order.AddLast(name));
                    return image;
                }
                catch (OperationCanceledException) when (work.Stop.IsCancellationRequested) { return null; }
                finally
                {
                    if (pending.TryGetValue(name, out var current) && work == current) pending.Remove(name);
                    work.Stop.Dispose();
                }
            }
        }
    }
}
