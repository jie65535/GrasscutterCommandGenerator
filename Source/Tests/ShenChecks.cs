// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

using Grpc.Core;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void ShenCheck(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Open-Shen " + name);
        }

        private static async Task ExpectShenFailure<T>(Func<Task> action) where T : Exception
        {
            try { await action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        internal async Task RunShenChecks()
        {
            await Task.Run(ShenRuntime.EnsureLoaded);
            await CheckShenRpc();
        }

        // Keep gRPC type references outside the bootstrap method. No installed DLLs,
        // real endpoint, game data or user tokens are required by these checks.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private async Task CheckShenRpc()
        {
            ShenCheck(Environment.Is64BitProcess, "64-bit workbench");
            using (var resource = typeof(ShenClient).Assembly.GetManifestResourceStream("GrasscutterTools.ShenNotices"))
            using (var reader = new System.IO.StreamReader(resource))
            {
                string notices = reader.ReadToEnd();
                ShenCheck(notices.Contains("Http2DotNet.Hpack") && notices.Contains("Google.Protobuf") &&
                    notices.Contains("Microsoft.Extensions.Logging.Abstractions"), "transport notices");
            }
            using (var pack = typeof(ShenClient).Assembly.GetManifestResourceStream("GrasscutterTools.Shen"))
            using (var archive = new System.IO.Compression.ZipArchive(pack))
            {
                ShenCheck(pack.Length < 512 * 1024 && archive.Entries.All(entry =>
                    entry.Name == entry.FullName && entry.Name.EndsWith(".dll") &&
                    !entry.Name.StartsWith("grpc", StringComparison.OrdinalIgnoreCase)), "managed dependencies only");
            }
            const string token = "0123456789abcdef0123456789abcdef";
            const string service = "open_shen.admin.v1.AdminService";
            foreach (var endpoint in new[] { "http://example.org", "http://localhost@invalid.org", "http://127.0.0.1/x",
                         "http://127.0.0.1?x", "ftp://127.0.0.1", "http://127.0.0.1:0" })
                await ExpectShenFailure<ArgumentException>(() => new ShenClient(endpoint, token).ProbeAsync());
            await ExpectShenFailure<ArgumentException>(() => new ShenClient("http://127.0.0.1", token + "\r\n").ProbeAsync());
            foreach (string invalid in new[] { "global", "invalid.region", "UPPER", "1region", new string('a',33) })
                await ExpectShenFailure<ArgumentException>(() => new ShenClient("http://127.0.0.1", token, invalid).ProbeAsync());

            var bytes = Marshallers.Create<byte[]>(value => value, value => value);
            Method<byte[],byte[]> Rpc(string method) => new(MethodType.Unary, service, method, bytes, bytes);
            var region = new byte[] { 10, 4, 116, 101, 115, 116 };
            var uid = new byte[] { 129, 194, 215, 47 }; // 100000001
            var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int calls = 0;
            // A field with a multi-byte length crosses DATA frames and the initial HTTP/2 flow-control window.
            static byte[] LongReply(int length)
            {
                var bytes = new byte[length + 5];
                int pos = 0;
                bytes[pos++] = 10;
                for (int n = length; ; n >>= 7)
                {
                    bytes[pos++] = (byte)((n & 127) | (n >= 128 ? 128 : 0));
                    if (n < 128) break;
                }
                for (int i = 0; i < length; i++) bytes[pos++] = (byte)'a';
                Array.Resize(ref bytes, pos);
                return bytes;
            }
            void Auth(ServerCallContext context)
            {
                Interlocked.Increment(ref calls);
                if (context.RequestHeaders.Single(h => h.Key == "authorization").Value != "Bearer " + token)
                    throw new RpcException(new Status(StatusCode.Unauthenticated, "test token"));
            }

            var server = new Server
            {
                Ports = { new ServerPort("127.0.0.1", 0, ServerCredentials.Insecure) },
                Services = {
                    ServerServiceDefinition.CreateBuilder()
                    .AddMethod(Rpc("ListServers"), (byte[] request, ServerCallContext context) =>
                    {
                        Auth(context);
                        ShenCheck(request.SequenceEqual(region), "ListServers request");
                        return Task.FromResult(new byte[] { 10, 12, 10, 4, 103, 97, 109, 101, 16, 1, 24, 6, 32, 12, 88, 1 });
                    })
                    .AddMethod(Rpc("GetPlayerStatus"), (byte[] request, ServerCallContext context) =>
                    {
                        Auth(context);
                        ShenCheck(request.SequenceEqual(region.Concat(new byte[] {18,4}).Concat(uid)), "packed UID");
                        return Task.FromResult(new byte[] { 10, 11, 8, 129, 194, 215, 47, 16, 2, 24, 8, 32, 7 });
                    })
                    .AddMethod(Rpc("RunCommand"), async (byte[] request, ServerCallContext context) =>
                    {
                        Auth(context);
                        var prefix = region.Concat(new byte[] {16}).Concat(uid).Concat(new byte[] {26}).ToArray();
                        ShenCheck(request.Take(prefix.Length).SequenceEqual(prefix), "RunCommand target");
                        ShenCheck(request[prefix.Length] == request.Length - prefix.Length - 1, "RunCommand length");
                        var line = Encoding.UTF8.GetString(request, prefix.Length + 1, request.Length - prefix.Length - 1);
                        switch (line)
                        {
                            case "give @100000001 201 1600":
                            case "tp @100000001 2281 221 -868 3":
                            case "quest accept @100000001 100000":
                            case "quest finish @100000001 100000":
                            case "help":
                                return new byte[] { 10, 2, 79, 75, 10, 1, 33, 24, 1 };
                            case "warning":
                                return new byte[] { 10, 1, 33, 24, 3 };
                            case "avatar add @100000001 10000002":
                            case "error":
                                return new byte[] { 10, 1, 33, 24, 4 };
                            case "stream":
                                return LongReply(128 * 1024);
                            case "oversize":
                                return LongReply(4 * 1024 * 1024);
                            case "unicode":
                                throw new RpcException(new Status(StatusCode.PermissionDenied, "权限  %  " + token));
                            case "bad":
                                return new byte[] { 10, 5, 0 };
                            case "wait":
                                entered.TrySetResult(true);
                                await Task.Delay(3000, context.CancellationToken);
                                return Array.Empty<byte>();
                            default:
                                throw new RpcException(new Status(StatusCode.PermissionDenied, "denied " + token));
                        }
                    }).Build()
                }
            };
            server.Start();
            try
            {
                string address = "http://127.0.0.1:" + server.Ports.Single().BoundPort;
                using var client = new ShenClient(address, token, "test");
                using (var panel = new ShenStudio(client, 100000001))
                {
                    panel.Measure(new Size(640, 360));
                    panel.Arrange(new Rect(0,0,640,360));
                    ShenCheck(panel.Preview.Text.Contains("100000001") && calls == 0, "passive status preview");
                    ((Button)panel.Choices.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ShenCheck(panel.Preview.Text == "give @100000001 202 1" && calls == 0, "give preview");
                    panel.Item.Text = "202 @123";
                    ShenCheck(!panel.Submit.IsEnabled, "invalid item");
                    panel.Player.Text = "0";
                    ShenCheck(!panel.Submit.IsEnabled, "zero UID");
                    panel.Player.Text = "100000001";
                    ((Button)panel.Choices.Children[4]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ShenCheck(panel.X.Text == "" && panel.Y.Text == "" && panel.Z.Text == "" &&
                        !panel.Submit.IsEnabled, "no implicit teleport destination");
                    panel.X.Text = "-120.5";
                    panel.Y.Text = "30";
                    panel.Z.Text = "0";
                    ShenCheck(panel.Preview.Text == "tp @100000001 -120.5 30 0" && panel.Submit.IsEnabled,
                        "absolute teleport preview");
                    foreach (var axis in new[] { panel.X, panel.Y, panel.Z })
                    {
                        string valid = axis.Text;
                        foreach (string invalid in new[] { "", "~", "~10", "NaN", "Infinity", "-Infinity", "1e39", "2,5", "1 2" })
                        {
                            axis.Text = invalid;
                            ShenCheck(!panel.Submit.IsEnabled && panel.Preview.Text == "—", "reject invalid coordinate");
                        }
                        axis.Text = valid;
                    }
                    panel.Y.Text = "2.5e1";
                    ShenCheck(panel.Submit.IsEnabled && calls == 0, "finite exponent in passive preview");
                    ((Button)panel.Choices.Children[5]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    panel.Native.Text = "heal @100000002";
                    ShenCheck(panel.Preview.Text == panel.Native.Text && calls == 0, "explicit target");
                }

                ShenCheck((await client.ProbeAsync()).Contains("6/12"), "server load");
                ShenCheck((await client.PlayerStatusAsync(100000001)).Contains("Game #8"), "player status");
                ShenCheck(await client.ExecuteAsync("help", 100000001) == "OK" + Environment.NewLine + "!", "plain reply");
                ShenCheck((await client.ExecuteAsync("warning", 100000001)).Contains("!"), "warning");
                await ExpectShenFailure<InvalidOperationException>(() => client.ExecuteAsync("error", 100000001));
                await ExpectShenFailure<System.IO.IOException>(() => client.ExecuteAsync("bad", 100000001));
                try
                {
                    await client.ExecuteAsync("denied", 100000001);
                    ShenCheck(false, "permission");
                }
                catch (InvalidOperationException ex)
                {
                    ShenCheck(ex.Message.Contains("denied") && !ex.Message.Contains(token), "error redaction");
                }
                ShenCheck(await client.ExecuteAsync("stream", 100000001) == new string('a', 128 * 1024), "multiple DATA frames");
                await ExpectShenFailure<System.IO.InvalidDataException>(() => client.ExecuteAsync("oversize", 100000001));
                try
                {
                    await client.ExecuteAsync("unicode", 100000001);
                    ShenCheck(false, "UTF-8 status");
                }
                catch (InvalidOperationException ex)
                {
                    ShenCheck(ex.Message.Contains("权限  %") && !ex.Message.Contains(token), "UTF-8 error redaction");
                }
                ShenCheck(!AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name is "Http2" or "Hpack")
                    .Any(a => a.Location.Length > 0 || a.GetName().GetPublicKeyToken().Length == 0), "signed in-memory transport");
                using var rejected = new ShenClient(address, new string('x',32));
                await ExpectShenFailure<InvalidOperationException>(() => rejected.ProbeAsync());
                int before = calls;
                await ExpectShenFailure<ArgumentOutOfRangeException>(() => client.PlayerStatusAsync(0));
                await ExpectShenFailure<ArgumentException>(() => client.ExecuteAsync("one\ntwo"));
                await ExpectShenFailure<OperationCanceledException>(() => client.ProbeAsync(new CancellationToken(true)));
                ShenCheck(calls == before, "rejected locally");

                using var cancel = new CancellationTokenSource();
                var waiting = client.ExecuteAsync("wait", 100000001, cancel.Token);
                ShenCheck(await Task.WhenAny(entered.Task, Task.Delay(5000)) == entered.Task, "wait started");
                cancel.Cancel();
                await ExpectShenFailure<OperationCanceledException>(() => waiting);
                client.Dispose();
                await ExpectShenFailure<ObjectDisposedException>(() => client.ProbeAsync());
                ShenCheck(calls == before + 1, "no command retry");

                form.NavigateTo<Pages.PageOpenCommand>();
                int previousCount = new ServerVault().Accounts.Count;
                connections.ServerType.SelectedIndex = 2;
                connections.Address.Text = address;
                connections.PlayerId.Text = "100000001";
                connections.Region.Text = "test";
                connections.KeyBox.Password = token;
                await connections.Submit(false);
                ShenCheck(connections.Connected && connections.Tool.Content is ShenStudio && Utils.Common.OC == null &&
                    connections.SessionText.Text.Contains("test"),
                    "connect through workbench");
                var accounts = new ServerVault().Accounts;
                ShenCheck(accounts.Count == previousCount + 1 && connections.Saved.Children.Count == accounts.Count &&
                    accounts[0].Family == ServerFamily.OpenShen && accounts[0].Address == address &&
                    accounts[0].Uid == 100000001 && accounts[0].Region == "test" && accounts[0].Secret == token,
                    "autosave target ahead of other servers");
                connections.CloseTool();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                ShenCheck(connections.Resume.IsVisible && !connections.SecretHint.IsVisible &&
                    !connections.Connect.IsEnabled, "admin tools, no plugin hints or duplicate connection");
                connections.Resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(connections.Tool.Content is ShenStudio, "reopen admin tools");
                int beforeWalk = calls;
                var weatherPage = form.Pages[nameof(Pages.PageWeather)];
                ShenCheck(links[weatherPage].ToolTip as string == weatherPage.Text, "sidebar matches local weather");
                Search();
                Filter.Text = "UID";
                ShenCheck(selectedEntry is Feature target && target.Description.Contains("Open-Shen"), "UID search explains target");
                OpenSelectedPage(selectedEntry);
                ShenCheck(current is Pages.PageOpenCommand && !connections.InTool && connections.Connected &&
                    connections.PlayerId.Text == "100000001" && ShenUid == 100000001, "UID search reveals the current connection");
                await WalkServerPages(ServerFamily.OpenShen);
                ShenCheck(beforeWalk == calls, "page navigation cannot send a management request");
                var earlierText = form.CommandText;
                var earlierQueue = form.CommandQueue.ToList();
                var earlierLink = form.MergedQueueText;
                form.CommandQueue.Clear();
                var baseline = calls;
                form.NavigateTo<Pages.PageGiveItem>();
                Filter.Text = "201";
                Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Item/201");
                fields["Amount"].Input.Text = "1600";
                ShenCheck(!fields.ContainsKey("Level"), "hide unsupported item level");
                MakeCommand();
                ShenCheck(form.CommandText == "give @100000001 201 1600" && calls == baseline, "item targets Shen without sending");
                ShenCheck(await form.InvokePreview() && calls == baseline + 1, "send item via shared dock");
                QueueSelection();
                Search();
                Filter.Text = "蒙德城";
                OpenSelectedPage(selectedEntry);
                ShenCheck(current is Pages.PageLandmarks, "landmark result opens its page");
                ((Button)landmarkPage.FindName("LandmarkQueue")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                DockBar.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(await form.InvokePreview() && calls == baseline + 3 && DockBar.Results.Items.Count == 2,
                    "shared queue issues one targeted RPC per action");
                form.CommandQueue.Last().Text = "give @100000001 201 1600";
                DockBar.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(!await form.InvokePreview() && calls == baseline + 3, "reject edited queue before first send");
                form.CommandText = "heal @100000001";
                ShenCheck(!await form.InvokePreview() && calls == baseline + 3, "no handwritten input to shared RPC");
                PrepareAction(new GameOperation { Kind = OperationKind.QuestBoth, Id = 100000 });
                ShenCheck(await form.InvokePreview() && calls == baseline + 5, "two-stage quest command");
                form.NavigateTo<Pages.PageAvatar>();
                Filter.Text = "1002";
                Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Avatar/1002");
                fields["Level"].Input.Text = "80";
                fields["Constellation"].Input.Text = "3";
                MakeCommand();
                ShenCheck(form.CommandText == "avatar add @100000001 10000002 | avatar level @100000001 10000002 80 | talent unlock @100000001 10000002 3",
                    "shared avatar action uses explicit target and separate upgrades");
                ShenCheck(!await form.InvokePreview() && calls == baseline + 6 && DockBar.Results.Items.Count == 3 &&
                    ((ExecutionReceipt)DockBar.Results.Items[0]).NeedsReview &&
                    !((ExecutionReceipt)DockBar.Results.Items[1]).Sent && !((ExecutionReceipt)DockBar.Results.Items[2]).Sent,
                    "refused avatar add does not level or unlock the existing avatar");
                form.NavigateTo<Pages.PageAchievement>();
                ShenCheck(!Generate.IsEnabled && !Generate.IsVisible, "unsupported achievement disabled");
                var timerTarget = ((Pages.PageTasks)form.Pages[nameof(Pages.PageTasks)]).BindTarget();
                form.NavigateTo<Pages.PageOpenCommand>();
                connections.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(!connections.Connected && connections.KeyBox.Password == token && connections.Connect.IsEnabled,
                    "disconnect keeps endpoint details");
                ShenCheck(links[weatherPage].ToolTip as string == WeatherStudio.Caption, "restore weather and time after disconnect");
                connections.PlayerId.Text = "100000002";
                ShenCheck(connections.KeyBox.Password.Length == 0 && new ServerVault().Accounts.First().Uid == 100000001,
                    "changing the target detaches saved access without editing history");
                ((Button)connections.Saved.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(!connections.Connected && connections.PlayerId.Text == "100000001" &&
                    connections.KeyBox.Password == token && connections.Region.Text == "test", "select saved target");
                await connections.Submit(false);
                ShenCheck(connections.Connected && connections.Tool.Content is ShenStudio &&
                    new ServerVault().Accounts.Count == previousCount + 1, "reconnect without duplicating history");
                int afterReconnect = calls;
                ShenCheck(!timerTarget() && calls == afterReconnect && !DockBar.PrepareUnsent.IsEnabled,
                    "old delayed actions and unsent requests cannot resume even for the same Open-Shen UID");
                ShenCheck(!await form.InvokePreview() && calls == afterReconnect, "reconnect requires fresh selection");
                form.CommandQueue.Clear();
                foreach (var draft in earlierQueue) form.CommandQueue.Add(draft);
                form.MergedQueueText = earlierLink;
                form.CommandText = earlierText;
                connections.CloseTool();
                connections.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { await server.ShutdownAsync(); }
            Console.WriteLine("Open-Shen RPC and WPF checks passed.");
        }
    }
}
