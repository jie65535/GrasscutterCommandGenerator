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
using GrasscutterTools.Servers;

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
            int discoveries = 0;
            static byte[] CommandEntry(string name, string path)
            {
                var record = new byte[] { 10, checked((byte)name.Length) }.Concat(Encoding.ASCII.GetBytes(name))
                    .Concat(new byte[] { 34, checked((byte)path.Length) }).Concat(Encoding.ASCII.GetBytes(path)).ToArray();
                return new byte[] { 10, checked((byte)record.Length) }.Concat(record).ToArray();
            }
            var upgrades = CommandEntry("give", "give <player> <item> [count] [lv=<level>] [asc=<ascension>] [r=<refinement>]");
            var fullCatalog = upgrades.Concat(ShenForms.SelectMany(line => CommandEntry(line.Split(' ')[0], line)))
                .Concat(CommandEntry("avatar", "avatar skill <player> <avatar> <normal> <elemental> <burst>")).ToArray();
            var gear = new System.Collections.Concurrent.ConcurrentQueue<string>();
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
                    .AddMethod(Rpc("ListCommands"), (byte[] request, ServerCallContext context) =>
                    {
                        Auth(context);
                        ShenCheck(request.SequenceEqual(region), "command list is scoped to the active region");
                        return Interlocked.Increment(ref discoveries) switch
                        {
                            1 => throw new RpcException(new Status(StatusCode.Unimplemented, "legacy")),
                            2 => Task.FromResult(fullCatalog),
                            3 => Task.FromResult(upgrades),
                            _ => throw new RpcException(new Status(StatusCode.PermissionDenied, "limited"))
                        };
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
                        if (request.SequenceEqual(region.Concat(new byte[] { 26, 4, 108, 105, 115, 116 })))
                            return new byte[] { 10, 1, 53, 24, 1 };
                        var prefix = region.Concat(new byte[] {16}).Concat(uid).Concat(new byte[] {26}).ToArray();
                        ShenCheck(request.Take(prefix.Length).SequenceEqual(prefix), "RunCommand target");
                        ShenCheck(request[prefix.Length] == request.Length - prefix.Length - 1, "RunCommand length");
                        var line = Encoding.UTF8.GetString(request, prefix.Length + 1, request.Length - prefix.Length - 1);
                        if (gear.TryDequeue(out var expected))
                        {
                            ShenCheck(line == expected, "loadout RPC order and target");
                            return new byte[] { 10, 2, 79, 75, 24, 1 };
                        }
                        switch (line)
                        {
                            case "give @100000001 201 1600":
                            case "tp @100000001 2281 221 -868 3":
                            case "quest accept @100000001 100000":
                            case "quest finish @100000001 100000":
                            case "help":
                                return new byte[] { 10, 2, 79, 75, 10, 1, 33, 24, 1 };
                            case "tp @100000001 scene 1234":
                                var refusal = Encoding.UTF8.GetBytes("Use dungeon @100000001 42");
                                return new byte[] { 10, (byte)refusal.Length }.Concat(refusal).Concat(new byte[] { 24, 4 }).ToArray();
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
                foreach (string invalid in new[] { "", "~", "~10", "NaN", "Infinity", "-Infinity", "1e39", "2,5", "1 2" })
                    ShenCheck(!ShenActions.IsAbsoluteCoordinate(invalid), "reject invalid coordinate");
                ShenCheck(ShenActions.IsAbsoluteCoordinate("-120.5") && ShenActions.IsAbsoluteCoordinate("2.5e1") &&
                    calls == 0, "absolute coordinates need no RPC");

                ShenCheck((await client.ProbeAsync()).Contains("6/12"), "server load");
                ShenCheck((await client.PlayerStatusAsync(100000001)).Contains("Game #8"), "player status");
                ShenCheck(await client.ExecuteAsync("help", 100000001) == "OK" + Environment.NewLine + "!", "plain reply");
                ShenCheck((await client.ExecuteAsync("warning", 100000001)).Contains("!"), "warning");
                await ExpectShenFailure<InvalidOperationException>(() => client.ExecuteAsync("error", 100000001));
                try
                {
                    await client.ExecuteAsync("tp @100000001 scene 1234", 100000001);
                    ShenCheck(false, "dungeon teleport should fail");
                }
                catch (InvalidOperationException ex)
                {
                    ShenCheck(ex.Message.Contains(UiText.Shen.DungeonHint) && ex.Message.Contains("dungeon @100000001 42"),
                        "dungeon hint retains server IDs");
                }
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
                ShenCheck(connections.Connected && !connections.InTool && connections.Tool.Content == null && Utils.Common.OC == null &&
                    connections.SessionText.Text.Contains("test") && discoveries == 1 && Capabilities.Features == ShenFeatures.None,
                    "connect through workbench");
                var accounts = new ServerVault().Accounts;
                ShenCheck(accounts.Count == previousCount + 1 && connections.Saved.Children.Count == accounts.Count &&
                    accounts[0].Family == ServerFamily.OpenShen && accounts[0].Address == address &&
                    accounts[0].Uid == 100000001 && accounts[0].Region == "test" && accounts[0].Secret == token,
                    "autosave target ahead of other servers");
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                ShenCheck(connections.SessionBar.IsVisible && connections.Setup.IsVisible && !connections.SecretHint.IsVisible &&
                    !connections.Connect.IsEnabled, "Open-Shen stays on connection settings without plugin hints");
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
                var visits = catalogVisits.ToArray();
                try { CheckShenGrantPages(); }
                finally
                {
                    catalogVisits.Clear();
                    foreach (var visit in visits) catalogVisits.Add(visit.Key, visit.Value);
                }
                ShowLoadout(new Loadout { AvatarId = 1033, IncludeAvatar = false });
                for (int i = 0; i < 240 && !loadoutEditor.Generate.IsEnabled; i++) await Task.Delay(25);
                loadoutEditor.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(loadoutEditor.ReviewTarget.Text == "UID 100000001" &&
                    loadoutEditor.ArtifactGroup.Visibility == Visibility.Visible, "loadout review uses the active player");
                loadoutEditor.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var gearLines = form.CommandText.Split('|').Select(line => line.Trim()).ToArray();
                ShenCheck(gearLines.Length == 6 && gearLines[0] == "give @100000001 15507 1" &&
                    gearLines.Distinct().Count() == 6 && gearLines.All(line => line.StartsWith("give @100000001 ") &&
                    line.EndsWith(" 1") && line.Split(' ').Length == 4) && form.PreviewOrigin?.Native == true &&
                    calls == beforeWalk, "review prepares six native base items without sending");
                foreach (var line in gearLines) gear.Enqueue(line);
                ShenCheck(await form.InvokePreview() && gear.IsEmpty && calls == beforeWalk + 6 &&
                    DockBar.Results.Items.Count == 6, "six separate loadout deliveries and receipts");
                var baseline = calls;
                form.NavigateTo<Pages.PageGiveItem>();
                Filter.Text = "201";
                Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Item/201");
                fields["Amount"].Input.Text = "1600";
                ShenCheck(!fields.ContainsKey("Level"), "hide unsupported item level");
                MakeCommand();
                ShenCheck(form.CommandText == "give @100000001 201 1600" && calls == baseline,
                    $"item targets Shen without sending ({form.CommandText}, calls {calls}/{baseline})");
                ShenCheck(await form.InvokePreview() && calls == baseline + 1, "send item via shared dock");
                QueueSelection();
                Search();
                Filter.Text = "蒙德城";
                OpenSelectedPage(selectedEntry);
                ShenCheck(current is Pages.PageScene && EditorSlot.Content == landmarkPage, "landmark result opens its page");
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
                ShenCheck(connections.Connected && !connections.InTool && connections.Tool.Content == null &&
                    new ServerVault().Accounts.Count == previousCount + 1, "reconnect without duplicating history");
                int afterReconnect = calls;
                ShenCheck(!timerTarget() && calls == afterReconnect && !DockBar.PrepareUnsent.IsEnabled,
                    "old delayed actions and unsent requests cannot resume even for the same Open-Shen UID");
                ShenCheck(!await form.InvokePreview() && calls == afterReconnect, "reconnect requires fresh selection");
                ShenCheck(discoveries == 2 && Capabilities.WeaponUpgrades && Capabilities.AvatarSkills &&
                    Capabilities.CustomArtifacts, "all available operations discovered after reconnect");
                await CheckShenPages(() => Volatile.Read(ref calls), gear);
                ShenCheck(calls == afterReconnect + 5, "two shared F5 actions and three read-only queries");
                afterReconnect = calls;
                CheckShenArtifactEditor();
                ShowLoadout(new Loadout { AvatarId = 1033, IncludeAvatar = false });
                ShenCheck(loadoutEditor.Generate.IsEnabled, "recommended gear can be granted exactly: " +
                    loadoutEditor.BasicHint.Text + " / " + loadoutEditor.Status.Text);
                if (loadoutEditor.ReviewView.Visibility != Visibility.Visible)
                    loadoutEditor.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                loadoutEditor.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var exact = form.CommandText.Split('|').Select(line => line.Trim()).ToArray();
                ShenCheck(exact.Length == 6 && exact[0] == "give @100000001 15507 1 lv=90 r=5" &&
                    exact.Skip(1).All(line => line.StartsWith("artifact give @100000001 ") &&
                        line.EndsWith(" lv=20") && line.Split(' ').Length is 14 or 15) &&
                    form.PreviewOrigin?.Native == true && calls == afterReconnect,
                    "the same selection uses all available stats after reconnect");
                foreach (var line in exact) gear.Enqueue(line);
                ShenCheck(await form.InvokePreview() && gear.IsEmpty && calls == afterReconnect + 6,
                    "exact gear sent once per selected item");
                int afterLoadout = calls;
                var library = await CommunityBuilds.Bundled.Value;
                int validSets = 0, exactGcSets = 0, exactSets = 0, changedPieces = 0;
                foreach (var preset in library.Sets)
                {
                    var plan = new Loadout { AvatarId = preset.Avatar, IncludeAvatar = false, Pieces = preset.Pieces };
                    var beforeGrant = plan.Commands();
                    if (preset.Pieces.All(p => Loadout.DeliveryNote(p) == null)) exactGcSets++;
                    var prepared = plan.ShenCommands(ShenUid, Capabilities, out var problem, out var delivery);
                    int changes = delivery.Except(preset.Pieces).Count();
                    if (changes == 0) exactSets++;
                    changedPieces += changes;
                    ShenCheck(prepared.Length == preset.Pieces.Count, "could not fit " + preset.Name + " " + problem);
                    ShenCheck(plan.Commands().SequenceEqual(beforeGrant), "preserve bundled build " + preset.Name);
                    validSets++;
                    foreach (var piece in preset.Pieces)
                    {
                        var fit = delivery.Single(p => p.Slot == piece.Slot);
                        string exactLine = ShenArtifacts.Artifact(piece.ForDelivery(), ShenUid, out _);
                        ShenCheck(exactLine == null ? fit != piece : fit == piece && prepared.Contains(exactLine),
                            "only adjust incompatible pieces: " + preset.Name);
                        ShenCheck(fit.SetId == piece.SetId && fit.Stars == piece.Stars &&
                            fit.Level == Math.Min(piece.Level, ArtifactBuild.MaxLevel(piece.Stars)) &&
                            ShenArtifacts.Validate(fit.ForDelivery(), ShenUid) == null, "valid delivery: " + preset.Name);
                        var part = new Loadout { AvatarId = preset.Avatar, IncludeAvatar = false, Pieces = new() { piece } };
                        var line = part.ShenCommands(ShenUid, Capabilities, out _).Single();
                        ShenCheck(prepared.Contains(line), "unchanged when selected alone: " + preset.Name);
                    }
                }
                Console.WriteLine($"GC bundled sets without random fill or level caps: {exactGcSets}/{library.Sets.Count}");
                Console.WriteLine($"Open-Shen: {validSets} loadouts, {exactSets} exact, {changedPieces} adjusted pieces");
                ShenCheck(validSets == library.Sets.Count && exactSets == 244 && exactGcSets >= 438, "bundled preset coverage");
                form.NavigateTo<Pages.PageGiveWeapon>();
                Filter.Text = "15507";
                Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Weapon/15507");
                fields["Amount"].Input.Text = "1";
                fields["Level"].Input.Text = "90";
                fields["Refine"].Input.Text = "5";
                MakeCommand();
                const string bow = "give @100000001 15507 1 lv=90 r=5";
                ShenCheck(form.CommandText == bow && calls == afterLoadout, "upgraded weapon preview");
                gear.Enqueue(bow);
                ShenCheck(await form.InvokePreview() && gear.IsEmpty, "upgraded weapon delivery");

                form.NavigateTo<Pages.PageAvatar>();
                Filter.Text = "1033";
                Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Avatar/1033");
                fields["Level"].Input.Text = "70";
                fields["Constellation"].Input.Text = "4";
                fields["Skill"].Input.Text = "9";
                var only = Parameters.Children.OfType<CheckBox>().Single(c => Equals(c.Content, UiText.Catalog.OwnedSkillsOnly));
                only.IsChecked = true;
                only.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(fields["Skill"].Min == 1 && fields["Skill"].Input.Text == "9" &&
                    !fields["Level"].Input.IsEnabled && !fields["Constellation"].Input.IsEnabled,
                    "talents only skips level and constellation and requires a positive skill level");
                only.IsChecked = false;
                only.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(fields["Skill"].Min == 0 && fields["Skill"].Input.Text == "9" &&
                    fields["Level"].Input.IsEnabled && fields["Level"].Input.Text == "70" &&
                    fields["Constellation"].Input.Text == "4", "restore the new avatar settings");
                only.IsChecked = true;
                only.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                MakeCommand();
                const string skill = "avatar skill @100000001 10000033 9 9 9";
                ShenCheck(form.CommandText == skill && !fields["Level"].Input.IsEnabled, "existing avatar skips grant");
                gear.Enqueue(skill);
                ShenCheck(await form.InvokePreview() && gear.IsEmpty && calls == afterLoadout + 2, "native skills only");

                form.NavigateTo<Pages.PageOpenCommand>();
                connections.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await connections.Submit(false);
                ShenCheck(discoveries == 3 && Capabilities.WeaponUpgrades &&
                    !Capabilities.CustomArtifacts && !Capabilities.AvatarSkills && !await form.InvokePreview(),
                    "partial permissions never inherit capabilities or a previous login's preview");
                var previewBefore = form.CommandText;
                form.NavigateTo<Pages.PageSpawn>();
                ShenCheck(editor.Available.CanSpawn == false && ServerHint.IsVisible && ServerHint.Text == UiText.Shen.BrowseOnly &&
                    IndexFeatures(true)["spawn"].Description == UiText.Shen.BrowseOnly && !IndexFeatures(true).ContainsKey("godmode") &&
                    new ShenRequest(ShenUsage.Kick).Build(PlayerSession) == null && form.CommandText == previewBefore,
                    "restricted login restores the original editor without stale actions or drafts");
                form.NavigateTo<Pages.PageOpenCommand>();
                // Let the previous visit's deferred Unloaded run before starting a new handshake.
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
                connections.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await connections.Submit(false);
                ShenCheck(discoveries == 4 && IsShen && Capabilities.Features == ShenFeatures.None,
                    "permission refusal leaves a basic connection " + discoveries + " / " + Family + " / " + Capabilities.Features);
                await CheckShenQuickGrants(() => Volatile.Read(ref calls), gear);
                catalogVisits.Clear();
                foreach (var visit in visits) catalogVisits.Add(visit.Key, visit.Value);
                form.CommandQueue.Clear();
                foreach (var draft in earlierQueue) form.CommandQueue.Add(draft);
                form.MergedQueueText = earlierLink;
                form.CommandText = earlierText;
                connections.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { await server.ShutdownAsync(); }
            Console.WriteLine("Open-Shen RPC and WPF checks passed.");
        }

        private async Task CheckShenQuickGrants(Func<int> requests,
            System.Collections.Concurrent.ConcurrentQueue<string> expected)
        {
            int baseline = requests();
            var inputs = catalogInputs.ToArray();
            void Click() => Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            async Task CheckDelivery(string command, int sent)
            {
                bool Delivered() => DockBar.Results.Items.Count == 1 &&
                    DockBar.Results.Items[0] is ExecutionReceipt receipt && receipt.Command == command &&
                    receipt.Reply == "OK" && !receipt.NeedsReview;
                // QuickReply folds the dock only after the batch has returned its receipt.
                for (int i = 0; i < 200 && (!Delivered() || DockBar.LastAction.Visibility != Visibility.Visible); ++i)
                    await Task.Delay(20);
                ShenCheck(Delivered() && expected.IsEmpty && requests() == baseline + sent,
                    $"one successful quick delivery for {command}, RPCs {requests() - baseline}/{sent}");
            }

            try
            {
                ShenCheck(!AutoExecute && expected.IsEmpty, "quick actions start disabled");
                DockBar.Close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                catalogVisits.Remove(nameof(Pages.PageGiveItem));
                form.NavigateTo<Pages.PageGiveItem>();
                Filter.Text = "#201";
                fields["Amount"].Input.Text = "11";
                Click();
                const string preview = "give @100000001 201 11";
                ShenCheck(form.CommandText == preview && requests() == baseline, "default button prepares only");

                SetQuickActions(true);
                Filter.Text = "#202";
                Results.SelectedIndex = -1;
                Results.SelectedIndex = 0;
                fields["Amount"].Input.Text = "17";
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                ShenCheck(AutoExecute && selectedEntry?.Key == "Item/202" && form.CommandText == preview &&
                    requests() == baseline && actionGuidance.Text.Contains("100000001"),
                    "enabling, selecting and changing the amount cannot grant items");

                // Change only the active target between press and release, keeping the
                // same client, catalog, item and input so no unrelated guard can mask it.
                var stale = CaptureCatalogAction(selectedEntry, true);
                var profile = connections.Active;
                var uid = profile.Uid;
                try
                {
                    profile.Uid = 100000002;
                    stale();
                }
                finally { profile.Uid = uid; }
                ShenCheck(form.CommandText == preview && requests() == baseline, "changed UID cancels the pending gesture");

                const string item = "give @100000001 202 17";
                expected.Enqueue(item);
                int started = Environment.TickCount;
                Click();
                Click();
                await CheckDelivery(item, 1);
                // Also test a repeated click after the reply when the loopback
                // round trip fits inside the user's configured double-click time.
                if (unchecked((uint)(Environment.TickCount - started)) < System.Windows.Forms.SystemInformation.DoubleClickTime / 2)
                    Click();

                // Invoke the same deferred callback as the second mouse release.
                fields["Amount"].Input.Text = "18";
                const string row = "give @100000001 202 18";
                expected.Enqueue(row);
                var activate = CaptureCatalogAction(selectedEntry, true);
                activate();
                activate();
                await CheckDelivery(row, 2);
                ShenCheck(DockBar.LastAction.Visibility == Visibility.Visible &&
                    DockBar.ActionBar.Visibility == Visibility.Collapsed, "collapse a confirmed quick action");
                ShenCheck(!await form.InvokePreview() && DockBar.ActionBar.Visibility == Visibility.Visible &&
                    requests() == baseline + 2, "F5 reveals a folded action without sending it again");

                fields["Amount"].Input.Text = "19";
                var pending = CaptureCatalogAction(selectedEntry, true);
                SetQuickActions(false);
                pending();
                ShenCheck(!AutoExecute && form.CommandText == row, "disabling cancels deferred quick actions");
                Click();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                ShenCheck(form.CommandText == "give @100000001 202 19" && requests() == baseline + 2,
                    "disabled quick actions return to preview without an RPC");
            }
            finally
            {
                SetQuickActions(false);
                form.NavigateTo<Pages.PageOpenCommand>();
                catalogInputs.Clear();
                foreach (var input in inputs) catalogInputs.Add(input.Key, input.Value);
            }
        }
    }
}
