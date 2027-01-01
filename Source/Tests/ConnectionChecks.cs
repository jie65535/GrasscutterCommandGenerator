// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // The fixture only accepts ASCII requests on an ephemeral loopback port.
        private static async Task<string> ReplyOnce(TcpListener server, int code,
            string action = "command", string token = "fixture", string data = "OK", string family = null)
        {
            var pending = server.AcceptTcpClientAsync();
            if (await Task.WhenAny(pending, Task.Delay(5000)) != pending)
                throw new TimeoutException("Expected a OpenCommand request.");
            using var client = await pending;
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            var first = await reader.ReadLineAsync();
            if (first != "POST /opencommand/api HTTP/1.1") throw new Exception("Unexpected OpenCommand request");
            int length = 0;
            while (await reader.ReadLineAsync() is string line && line.Length > 0)
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    length = int.Parse(line.Substring(15).Trim());
                if (line.StartsWith("Expect:", StringComparison.OrdinalIgnoreCase))
                {
                    var interim = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                    await stream.WriteAsync(interim, 0, interim.Length);
                }
            }
            if (length <= 0 || length > 1024) throw new Exception("Unexpected OpenCommand body size");
            var payload = new char[length];
            await reader.ReadBlockAsync(payload, 0, length);
            var request = JObject.Parse(new string(payload));
            if ((string)request["action"] != action || (string)request["token"] != token)
                throw new Exception("Unexpected OpenCommand action or token");
            var response = new JObject { ["retcode"] = code, ["message"] = "fixture", ["data"] = data };
            if (family != null)
            {
                response["serverFamily"] = family;
                response["gameVersion"] = "7.3.0";
            }
            byte[] body = Encoding.UTF8.GetBytes(response.ToString(Newtonsoft.Json.Formatting.None));
            byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nConnection: close\r\nContent-Length: " +
                body.Length + "\r\n\r\n");
            await stream.WriteAsync(header, 0, header.Length);
            await stream.WriteAsync(body, 0, body.Length);
            return (string)request["data"];
        }

        internal async Task RunConnectionChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Connection center " + detail);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            void CheckTranslatedDock(Action<CommandDock> verify)
            {
                var original = CultureInfo.CurrentUICulture;
                try
                {
                    Localization.LocalizationService.Apply(CultureInfo.GetCultureInfo("en-US"));
                    var dock = new CommandDock();
                    dock.Initialize(form);
                    dock.TakeReceipts(DockBar);
                    verify(dock);
                }
                finally { Localization.LocalizationService.Apply(original); }
            }
            Check(new[] { "你没有权限执行此命令。", "您沒有執行此指令的權限。",
                "You do not have permission to run this command.", "У вас нет доступа к этой команде.",
                "  <color=#FF6666>你没有权限执行此命令。</color>\r\n", "§c你没有权限执行此命令。§r" }.All(PermissionReply.IsDenied)
                && !new[] { null, "forbidden", "HTTP 403", "Player not found", "玩家说 你没有权限执行此命令。",
                    "OK\n你没有权限执行此命令。" }.Any(PermissionReply.IsDenied), "exact localized permission replies");
            Check(PermissionReply.ForSelf("/give 201 x1 lv1") == "player.give" &&
                PermissionReply.ForSelf("/tp ~ 40 50 3") == "player.teleport" &&
                PermissionReply.ForSelf("/prop worldlevel 8") == "player.setprop" &&
                new[] { "/give 201 @6789", "/give 201 | /tp 1 2 3", "/permission list", "/unknown", "/give 201\n/give 202" }
                    .All(command => PermissionReply.ForSelf(command) == null), "only known self actions can suggest a grant");
            static void CheckRecipient(bool player, string detail)
            {
                bool include = Settings.Default.IsIncludeUID;
                var uid = Settings.Default.Uid;
                try
                {
                    Settings.Default.IsIncludeUID = true;
                    Settings.Default.Uid = 67890;
                    Check(Forms.FormMain.WithTarget("/give 201 x1 lv1") ==
                        (player ? "/give 201 x1 lv1" : "/give 201 x1 lv1 @67890"), detail);
                    Check(Forms.FormMain.WithTarget("/give 201 x1 lv1 @45678") == "/give 201 x1 lv1 @45678",
                        "preserve explicit target");
                }
                finally
                {
                    Settings.Default.Uid = uid;
                    Settings.Default.IsIncludeUID = include;
                }
            }
            Check(ServerProfile.Normalize(" 127.0.0.1:443/opencommand/api/ ", false) == "http://127.0.0.1:443", "paste plugin URL");
            Check(ServerProfile.Normalize("example.invalid/path/", false) == "https://example.invalid/path", "remote scheme");
            foreach (string address in new[] { "", "ftp://localhost", "http://password@localhost", "host?key=test", "host/#test", "localhost:0" })
            {
                try { ServerProfile.Normalize(address, false); throw new InvalidOperationException("Accepted " + address); }
                catch (FormatException) { }
            }

            var testFile = Common.GetAppDataFile($"ProfileCheck-{Guid.NewGuid():N}.dat");
            try
            {
                var vault = new ServerVault(testFile);
                using (var fresh = new ConnectionCenter((PageOpenCommand)form.Pages[nameof(PageOpenCommand)],
                    () => { }, System.Windows.Media.Brushes.Transparent, vault))
                {
                    Check(fresh.PlayerFields.Visibility == Visibility.Visible &&
                        fresh.PlayerHint.Visibility == Visibility.Visible && fresh.PlayerHint.Text.Contains("发送验证码") &&
                        fresh.CodeFields.Visibility == Visibility.Collapsed && fresh.TokenFields.Visibility == Visibility.Collapsed,
                        "first connection requests the player UID before showing the code field");
                }
                ServerProfile Player(uint uid, string secret) => new()
                {
                    Family = ServerFamily.Grasscutter, Address = "http://localhost", Uid = uid, Secret = secret
                };
                vault.Store(Player(12345, "fixture-first"));
                vault.Store(Player(12346, "fixture-second"));
                Check(new ServerVault(testFile).Accounts.First().Uid == 12346, "most recent account first");
                vault.Store(Player(12345, "fixture-updated"));
                var saved = new ServerVault(testFile).Accounts;
                Check(saved.Count == 2 && saved[0].Uid == 12345 && saved[0].Secret == "fixture-updated" &&
                    saved[1].Uid == 12346 && saved[1].Secret == "fixture-second", "update and promote only the same account");
            }
            finally { File.Delete(testFile); }

            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            try
            {
                var host = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port;
                // Keep the original response pending until the classic client has a new login.
                var reused = new OpenCommand.OpenCommandAPI(host, "fixture-old");
                var late = reused.Invoke("fixture");
                reused.Token = "fixture-new";
                reused.RestorePlayerSession();
                Check(await ReplyOnce(server, 401, "command", "fixture-old") == "fixture", "late reply fixture");
                try { await late; throw new InvalidOperationException("401 unexpectedly succeeded"); }
                catch (OpenCommand.OpenCommandAPI.InvokeException ex) when (ex.Code == 401) { }
                Check(reused.CanInvoke && reused.Token == "fixture-new" && !server.Pending(),
                    "an old unauthorized reply cannot sign out a newer login");
                var remote = form.NavigateTo<PageOpenCommand>();
                var center = (ConnectionCenter)EditorSlot.Content;
                // Let the content presenter attach the new view. Loopback responses
                // on an optimized build may all arrive before the next layout pass.
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
                Check(center.IsVisible && current == remote, "connection page attached before input");
                int previousCount = new ServerVault().Accounts.Count;
                void SelectAccount(int index) => Click((Button)center.Saved.Children[index]);
                async Task ReconnectConsole()
                {
                    var probe = ReplyOnce(server, 200, "ping", "", "1.7.0");
                    var verified = ReplyOnce(server, 200, "verify", "fixture-owner");
                    await center.Submit(false);
                    await probe;
                    Check(await verified == "0" && center.Connected, "console reconnect");
                }
                Check(OnConnectionPage && DockBar.Visibility == Visibility.Collapsed, "navigation");
                Click(center.Trouble);
                var guide = (SupportGuide)center.Tool.Content;
                foreach (string query in new[] { "4201", "MongoDB", "MonsterDrop", "任务", "收不到验证码", "找不到玩家", "没有权限" })
                {
                    guide.Query.Text = query;
                    Check(guide.Cards.Children.OfType<Border>().Count(row => row.Visibility == Visibility.Visible) == 1, "guide " + query);
                }
                Check(!server.Pending(), "offline guidance");
                GoBack();
                center.OpenGuide();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
                Check(!center.InTool && center.Local.IsVisible && !center.Address.IsVisible &&
                    center.ChooseManual.IsVisible && center.Setup.AllowDrop, "inline local setup");
                Click(center.ChooseManual);
                Check(current == remote && center.Address.IsVisible && center.ChooseLocal.IsVisible, "manual setup");
                center.ServerType.SelectedIndex = 0;
                Click(center.ByPlayer);
                center.Address.Text = host;
                CheckRecipient(false, "offline uses saved target");
                center.PlayerId.Text = "0";
                await center.Submit(false);
                Check(!server.Pending() && !center.Connected && center.Feedback.Text.Contains("UID") &&
                    !center.CodeFields.IsVisible, "invalid UID is rejected locally");
                center.PlayerId.Text = "12345";
                var offlinePing = ReplyOnce(server, 200, "ping", "", "1.7.0");
                var missing = ReplyOnce(server, 404, "sendCode", "");
                await center.Submit(false);
                await offlinePing;
                await missing;
                Check(!center.Connected && !center.CodeFields.IsVisible && center.Feedback.Text.Contains("UID"), "offline player hint");
                center.PlayerId.Text = "54321";
                var firstPing = ReplyOnce(server, 200, "ping", "", "1.7.0");
                var firstCode = ReplyOnce(server, 200, "sendCode", "", "fixture-expired");
                var sendingCode = center.Submit(false);
                await center.Submit(false);
                await sendingCode;
                await firstPing;
                var requestedUid = await firstCode;
                Check(requestedUid == "54321", "account selected for verification");
                Check(!server.Pending(), "duplicate submission during sign-in does not send a second code");
                Check(center.CodeFields.IsVisible, $"verification field visibility {center.CodeFields.Visibility}, " +
                    $"parent {center.IsVisible}, notice {center.Feedback.Text}");
                center.Code.Text = "4321";
                var expired = ReplyOnce(server, 401, "verify", "fixture-expired");
                await center.Submit(false);
                Check(await expired == "4321" && !center.Connected && center.Code.Text == "" &&
                    !center.CodeFields.IsVisible && !center.Connect.IsEnabled && center.Test.IsEnabled &&
                    center.Feedback.Text == UiText.Connection.PlayerVerificationFailedRequestANewCode,
                    "expired verification removes the code and moves the countdown to the send button");
                await center.Submit(false);
                Check(!server.Pending(), "a code still on cooldown needs no network probe");
                center.PlayerId.Text = "12345";
                Check(center.Connect.IsEnabled && center.Connect.Content.Equals(UiText.Connection.SendCode),
                    "a different player can request a code immediately");
                var ping = ReplyOnce(server, 200, "ping", "", "1.7.0");
                var send = ReplyOnce(server, 200, "sendCode", "", "fixture-player");
                await center.Submit(false);
                await ping;
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Check(await send == "12345" && Common.OC == null && center.CodeFields.IsVisible &&
                    !center.Test.IsEnabled && center.Connect.IsEnabled && center.Feedback.Text.Contains("游戏"),
                    "send code, wait before resending but allow immediate verification");
                center.Code.Text = "0123";
                var wrong = ReplyOnce(server, 400, "verify", "fixture-player");
                await center.Submit(false);
                Check(await wrong == "123" && !center.Connected && center.CodeFields.IsVisible, "retry");
                Check(new ServerVault().Accounts.Count == previousCount && center.Saved.Children.Count == previousCount,
                    "unverified player is not saved");
                center.Code.Text = "1234";
                var verify = ReplyOnce(server, 200, "verify", "fixture-player");
                await center.Submit(false);
                Check(await verify == "1234" && Common.OC?.CanInvokeMultipleCmd == true && center.Connected &&
                    Common.OC.PlayerUid == 12345 && center.Active.Uid == 12345 && !center.Active.Console &&
                    center.SessionText.Text.Contains("12345") && !center.CodeFields.IsVisible, "verified identity");
                CheckRecipient(true, "player account ignores the saved console UID");
                Check(center.Code.Text == "" && !center.Connect.IsEnabled && !center.InTool,
                    "clear one-time code and no redundant navigation or duplicate connection");
                var file = Common.GetAppDataFile("Connections.dat");
                var accounts = new ServerVault().Accounts;
                Check(accounts.Count == previousCount + 1 && center.Saved.Children.Count == accounts.Count &&
                    accounts[0].SameAccount(center.Active) && accounts[0].Uid == 12345 && accounts[0].Secret == "fixture-player" &&
                    !Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("fixture-player"), "protected player autosave");
                remote.OnClosed();
                Check(string.IsNullOrEmpty(Settings.Default.TokenCache), "no plaintext cache");
                await WalkServerPages(ServerFamily.Grasscutter);
                Check(!server.Pending(), "no GC request from navigation");
                var initial = Common.OC;
                Check(center.ServerType.Items.Count == 4 && (string)center.ServerType.Items[0] == "Grasscutter" &&
                    (string)center.ServerType.Items[1] == "LunaGC / LunaGC-Renewed" &&
                    (string)center.ServerType.Items[2] == "Open-Shen" && (string)center.ServerType.Items[3] == "AstaPS", "supported server names");
                Check(center.SessionBar.IsVisible && !center.Address.IsVisible && !center.LocalSlot.IsVisible, "compact connected view");
                Click(center.SwitchServer);
                Check(center.Address.IsVisible && Common.OC == initial, "switch keeps the current account online");
                center.ServerType.SelectedIndex = 1;
                Check(center.Address.Text == "http://127.0.0.1:8088", "LunaGC default");
                Click(center.ByKey);
                Check(center.SecretHint.Text.Contains("plugins/opencommand-plugin/config.json") &&
                    center.SecretHint.Text.Contains("consoleToken") && center.SecretHint.IsVisible, "console hint");
                center.KeyBox.Password = "must-clear";
                center.Address.Text = host;
                Check(center.KeyBox.Password.Length == 0, "binding to address");
                center.KeyBox.Password = "fixture-owner";
                center.PlayerId.Text = "12345";
                foreach (int result in new[] {401, 200})
                {
                    ping = ReplyOnce(server, 200, "ping", "", "1.0.0");
                    verify = ReplyOnce(server, result, "verify", "fixture-owner");
                    await center.Submit(false);
                    await ping;
                    Check(await verify == "0", "console verification");
                    if (result != 200)
                    {
                        accounts = new ServerVault().Accounts;
                        Check(Common.OC == initial && Common.OC.PlayerUid == 12345 && !center.InTool && accounts.Count == previousCount + 1 &&
                            accounts[0].Secret == "fixture-player", "failed switch preserves session and history");
                    }
                }
                Check(Common.OC != initial && Common.OC?.Token == "fixture-owner" && center.Connected &&
                    Common.OC.PlayerUid == 0 && center.Active.Console && center.Active.Family == ServerFamily.LunaGC &&
                    !center.InTool && center.SessionText.Text.Contains("控制台"), "LunaGC console session");
                CheckRecipient(false, "console retains saved target");
                await WalkServerPages(ServerFamily.LunaGC);
                Check(!server.Pending(), "no Luna request from navigation");
                var lunaScene = form.CollectGenerated(() => PrepareAction(new GameOperation { Kind = OperationKind.Scene, Id = 3 }));
                Check(lunaScene.Single() == Forms.FormMain.WithTarget("/scene 3"), "Luna default spawn uses scene");
                var lunaAvatar = form.CollectGenerated(() => PrepareAction(new GameOperation
                    { Kind = OperationKind.Avatar, Id = 4100, Level = 90, Constellation = 3, Skill = 9 }));
                Check(lunaAvatar.Single() == Forms.FormMain.WithTarget("/give 10000100 lv90 c3 sl9") && !server.Pending(),
                    "Luna role syntax uses avatar ID and skill");
                var owner = Common.OC;
                accounts = new ServerVault().Accounts;
                Check(accounts.Count == previousCount + 2 && center.Saved.Children.Count == accounts.Count &&
                    accounts[0].SameAccount(center.Active) && accounts[0].Secret == "fixture-owner" &&
                    accounts[1].Secret == "fixture-player" && !Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("fixture-owner"),
                    "protected console autosave ahead of player");
                await center.Submit(false);
                Check(!server.Pending() && Common.OC == owner && !center.Connect.IsEnabled, "no duplicate submission");
                Click(center.Disconnect);
                Check(!center.Connected && center.Connect.IsEnabled && center.KeyBox.Password == "fixture-owner" &&
                    new ServerVault().Accounts.First().Secret == "fixture-owner", "disconnect retains console profile");
                var deniedProbe = ReplyOnce(server, 401, "ping", "");
                await center.Submit(false);
                await deniedProbe;
                Check(center.KeyBox.Password == "fixture-owner" && center.Connect.Content.Equals(UiText.Connection.Reconnect) &&
                    center.Feedback.Text.Contains(UiText.Connection.NoOpenCommandResponseCheckThePluginAddress) &&
                    !server.Pending(), "anonymous probe failure preserves credentials and identifies the endpoint");
                await ReconnectConsole();
                SelectAccount(1);
                Check(center.Connected && Common.OC?.Token == "fixture-owner" && !server.Pending(),
                    "selecting history does not switch the live session");
                Click(center.Disconnect);
                Check(center.ServerType.SelectedIndex == 0 && center.PlayerId.Text == "12345" && center.KeyBox.Password == "" &&
                    center.Connect.IsEnabled, "disconnect preserves another selected server");
                SelectAccount(0);
                Check(center.ServerType.SelectedIndex == 1 && center.Address.Text == host &&
                    center.KeyBox.Password == "fixture-owner", "select saved console");
                await ReconnectConsole();
                Check(new ServerVault().Accounts.Count == previousCount + 2 && center.Saved.Children.Count == previousCount + 2,
                    "console reconnect does not duplicate history");
                SelectAccount(1);
                center.PlayerId.Text = "0";
                await center.Submit(false);
                Common.OC.Invalidate();
                center.CheckExpiry();
                Check(center.Active == null && center.PlayerId.Text == "0" &&
                    center.Feedback.Text == UiText.Connection.EnterTheUIDShownInTheGame,
                    "expiry of another live account leaves the current draft and its guidance intact");
                SelectAccount(1);
                ping = ReplyOnce(server, 200, "ping", "", "1.7.0");
                await center.Submit(false);
                await ping;
                accounts = new ServerVault().Accounts;
                Check(Common.OC?.Token == "fixture-player" && Common.OC.CanInvoke && Common.OC.PlayerUid == 12345 &&
                    accounts.Count == previousCount + 2 &&
                    accounts[0].Secret == "fixture-player" && accounts[1].Secret == "fixture-owner",
                    "resumed player moves to the front without duplicating history");
                SelectAccount(0);
                Check(center.ServerType.SelectedIndex == 0 && center.PlayerId.Text == "12345" && !center.Connect.IsEnabled,
                    "history buttons follow the new order");
                var beforeReceipt = form.CommandText;
                var originalDrafts = form.CommandQueue.ToArray();
                var linked = form.MergedQueueText;
                form.CommandQueue.Clear();
                DockBar.AppendDrafts(new[] { @"/one\nline", "/two", "/three" });
                Click(DockBar.Apply);
                string applied = form.CommandText;
                var appliedReply = ReplyOnce(server, 200, "command", "fixture-player");
                var applying = form.InvokePreview();
                Click(DockBar.StopBatch);
                Check(await appliedReply == "one\nline" && !await applying && !server.Pending(),
                    "applied queue sends individual requests on 1.7");
                CheckTranslatedDock(dock => Check(dock.RepeatsInterruptedBatch &&
                    dock.Results.Items.Count == 3 && dock.PrepareUnsent.IsEnabled &&
                    ((ExecutionReceipt)dock.Results.Items[1]).State == UiText.Commands.Unsent &&
                    dock.Hint.Text == UiText.Commands.BatchSummary(1, 2) && !server.Pending(),
                    "language change keeps the interrupted queue warning and translates the receipt"));
                var background = ReplyOnce(server, 200, "command", "fixture-player");
                Check(await remote.RunCommands("/background") && await background == "background" &&
                    DockBar.RepeatsInterruptedBatch, "unrelated command preserves interrupted batch");
                Click(DockBar.PrepareUnsent);
                Check(form.CommandText == "/two | /three" && !server.Pending(), "recover after a background action");
                CheckTranslatedDock(dock => Check(dock.PreparedCommands(form.CommandText)?.SequenceEqual(
                    new[] { "/two", "/three" }) == true && !server.Pending(),
                    "language change keeps unsent requests separate after an unrelated reply"));
                var second = ReplyOnce(server, 200, "command", "fixture-player");
                var resume = form.InvokePreview();
                Click(DockBar.StopBatch);
                Check(!await resume && await second == "two" && !server.Pending(), "stop inside a resumed batch");
                Click(DockBar.PrepareUnsent);
                Check(form.CommandText == "/three", "second recovery excludes both sent requests");
                var third = ReplyOnce(server, 200, "command", "fixture-player");
                Check(await form.InvokePreview() && await third == "three" &&
                    !server.Pending() && DockBar.PrepareUnsent.Visibility == Visibility.Collapsed, "send only the remainder");
                Click(DockBar.Apply);
                Check(form.CommandText == applied && DockBar.RepeatsInterruptedBatch, "reapplying original queue still warns");
                CheckTranslatedDock(dock => Check(dock.RepeatsInterruptedBatch && !server.Pending(),
                    "original queue warning survives a language change after resuming"));
                form.CommandQueue.Clear();
                foreach (var draft in originalDrafts) form.CommandQueue.Add(draft);
                form.MergedQueueText = linked;
                form.CommandText = "/single-uncertain";
                var uncertain = ReplyOnce(server, 500, "command", "fixture-player");
                Check(!await form.InvokePreview() && await uncertain == "single-uncertain" &&
                    DockBar.RepeatsInterruptedBatch && DockBar.Hint.Text == UiText.Commands.CheckBeforeRetry &&
                    DockBar.PrepareUnsent.Visibility != Visibility.Visible && !server.Pending(),
                    "a single unconfirmed request needs explicit confirmation before resending");
                CheckTranslatedDock(dock => Check(dock.RepeatsInterruptedBatch &&
                    dock.Hint.Text == UiText.Commands.CheckBeforeRetry, "single action warning survives language change"));
                form.CommandText = "/manual | /group";
                Check(!DockBar.RepeatsInterruptedBatch, "an unrelated action can run without a repeat warning");
                var grouped = ReplyOnce(server, 200, "command", "fixture-player");
                Check(await form.InvokePreview() && await grouped == "manual | /group" &&
                    DockBar.Results.Items.Count == 1, "handwritten group keeps a single reply");
                // Use the same delegate as a page-generated multi-action preview.
                // A plugin 1.7 group would conceal which request failed.
                var savedUid = Settings.Default.Uid;
                bool includeUid = Settings.Default.IsIncludeUID;
                bool autoCopy = form.AutoCopy;
                try
                {
                    Settings.Default.IsIncludeUID = true;
                    Settings.Default.Uid = 67890;
                    form.AutoCopy = false;
                    SetQuickActions(true);
                    try
                    {
                        remote.SetCommandBatch(new[] { "/give 202 x4 lv1" });
                        Check(!server.Pending(), "ordinary previews stay manual even with quick actions enabled");
                        QuickAction(() => { });
                        Check(!server.Pending(), "invalid input never invokes the preceding preview");
                        var fromButton = ReplyOnce(server, 200, "command", "fixture-player", "OK");
                        QuickAction(() => remote.SetCommandBatch(new[] { "/give 202 x5 lv1" }));
                        Check(await Task.WhenAny(fromButton, Task.Delay(3000)) == fromButton &&
                            await fromButton == "give 202 x5 lv1", "explicit action uses authenticated GC player");
                        // The receipt is updated before RunBatch re-enables the next action.
                        for (int i = 0; i < 100 && (!DockBar.Run.IsEnabled ||
                            DockBar.Results.Items[0] is ExecutionReceipt { Reply: null }); i++)
                            await Task.Delay(20);
                        Check(DockBar.Run.IsEnabled && DockBar.Results.Items[0] is ExecutionReceipt { Reply: "OK" } && !server.Pending(),
                            "the new action ran once and returned a receipt");
                    }
                    finally { SetQuickActions(false); }
                    async Task ExecuteOnce(string line)
                    {
                        remote.SetCommandBatch(new[] { "/" + line });
                        var response = ReplyOnce(server, 200, "command", "fixture-player");
                        Check(await form.InvokePreview() && await response == line && !server.Pending(), "session record " + line);
                    }
                    await ExecuteOnce("spawn 20010101 x2 lv90");
                    await ExecuteOnce("spawn 2008 x25");
                    Check(form.RepeatableSpawn?.TrimStart('/') == "spawn 20010101 x2 lv90", "energy does not replace spawn");
                    await ExecuteOnce("tp 10 20 30 3");
                    await ExecuteOnce("tp 11 20 30 3");
                    await ExecuteOnce("tp 10 20 30 3");
                    await ExecuteOnce("tp ~ ~10 ~");
                    Check(form.Trips().Select(TripText.Describe).SequenceEqual(new[] { "10 20 30 3", "11 20 30 3" }),
                        "recent absolute destinations in last-used order");
                    var offline = CommandOrigin.Generated(null, new[] { "/give 201 @67890" });
                    Check(!offline.Matches(Common.OC) &&
                        !CommandOrigin.Combine(new[] { offline, CommandOrigin.Bind(Common.OC) }).Matches(Common.OC),
                        "draft with a different offline UID cannot be sent with player credentials");
                    remote.SetCommandBatch(new[] { "/give 201 x1 lv1", "/give 202 x2 lv1" });
                    Check(form.CommandText == "/give 201 x1 lv1 | /give 202 x2 lv1" && !server.Pending(),
                        "generated preview targets the restored player, not a stored UID");
                    const string denied = "你没有权限执行此命令。";
                    var refusal = ReplyOnce(server, 200, "command", "fixture-player", denied);
                    var run = form.InvokePreview();
                    Check(await refusal == "give 201 x1 lv1", "first generated request sent separately on 1.7");
                    Check(await Task.WhenAny(run, Task.Delay(3000)) == run && !await run,
                        "a permission refusal in a successful HTTP response stops the batch");
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Check(DockBar.Results.Items.Count == 2 &&
                        DockBar.Results.Items[0] is ExecutionReceipt { Sent: true, State: "权限不足", NeedsReview: true } &&
                        DockBar.Results.Items[1] is ExecutionReceipt { Sent: false } &&
                        Common.OC?.PlayerUid == 12345 && !server.Pending(),
                        "permission result identifies the failed action with no retry or follow-up request");
                    Check(DockBar.PermissionCard.Visibility == Visibility.Visible &&
                        DockBar.PermissionSteps.Visibility == Visibility.Collapsed &&
                        DockBar.GrantText.Text == "permission add @12345 player.give", "grant uses the current player UID");
                    Click(DockBar.TogglePermission);
                    Check(DockBar.PermissionSteps.Visibility == Visibility.Visible, "open contextual permission help");
                    Click(DockBar.PermissionLog);
                    Check(DockBar.ReopenPermission.Visibility == Visibility.Visible &&
                        DockBar.Output.Text.Contains(denied), "original reply and permission help retained");
                    Click(DockBar.ReopenPermission);
                    Check(DockBar.PermissionSteps.Visibility == Visibility.Visible && !server.Pending(),
                        "reopening help never executes the grant or retries the action");
                    CheckTranslatedDock(dock => Check(dock.PermissionCard.Visibility == Visibility.Visible &&
                        dock.PermissionSteps.Visibility == Visibility.Visible && dock.GrantText.Text == DockBar.GrantText.Text &&
                        dock.Results.Items[0] is ExecutionReceipt row && row.State == UiText.Connection.PermissionDenied &&
                        row.State != "权限不足" && row.Reply == denied && !server.Pending(),
                        "permission help follows the language and preserves the original server reply"));
                    var originalSession = Common.OC;
                    var timerTarget = ((PageTasks)form.Pages[nameof(PageTasks)]).BindTarget();
                    Check(timerTarget(), "delayed actions keep the authenticated session");
                    Common.OC = new OpenCommand.OpenCommandAPI(originalSession.Host, "other-fixture");
                    Check(form.RepeatableSpawn == null && form.Trips().Count == 0, "new login clears repeat actions");
                    Check(!timerTarget() && !server.Pending(), "a delayed action cannot follow another login");
                    CheckTranslatedDock(dock => Check(dock.GrantText.Text == "" && !server.Pending(),
                        "a language change does not move permission help to a different session"));
                    DockBar.SetConnection(true);
                    Check(DockBar.PermissionCard.Visibility == Visibility.Collapsed && DockBar.GrantText.Text == "",
                        "no authorization helper carried into another connection");
                    Common.OC = originalSession;
                    DockBar.SetConnection(true);
                }
                finally
                {
                    form.AutoCopy = autoCopy;
                    Settings.Default.Uid = savedUid;
                    Settings.Default.IsIncludeUID = includeUid;
                    form.CommandText = "/manual | /group";
                }
                var stopReply = ReplyOnce(server, 200, "command", "fixture-player");
                var stopTask = remote.RunCommands("/now", "/later");
                Click(DockBar.StopBatch);
                Check(await stopReply == "now" && !await stopTask && !server.Pending(), "stop after current");
                Check(DockBar.Hint.Text.Contains("1") && !DockBar.StopBatch.IsVisible, "stop receipt");
                Check(DockBar.Results.Items.Count == 2 && ((ExecutionReceipt)DockBar.Results.Items[0]).Sent &&
                    !((ExecutionReceipt)DockBar.Results.Items[1]).Sent && DockBar.PrepareUnsent.IsEnabled, "stopped remainder");
                Click(DockBar.SwitchResults);
                Check(DockBar.Output.Visibility == Visibility.Visible && DockBar.Results.Visibility == Visibility.Collapsed, "raw log retained");
                Click(DockBar.SwitchResults);
                Click(DockBar.PrepareUnsent);
                Check(form.CommandText == "/manual | /group", "unrelated input kept");
                form.CommandText = "";
                Click(DockBar.PrepareUnsent);
                Check(form.CommandText == "/later" && !server.Pending() && form.CommandQueue.Count == originalDrafts.Length,
                    "preparing unsent only updates preview");
                form.CommandText = "";
                var failedReply = ReplyOnce(server, 500, "command", "fixture-player");
                var failedTask = remote.RunCommands("/failed", "/still-unsent");
                Check(await failedReply == "failed" && !await failedTask && !server.Pending(), "remote error halts batch");
                Check(DockBar.Hint.Text.Contains("0") && DockBar.Output.Text.Contains("fixture"), "failure receipt");
                var failure = (ExecutionReceipt)DockBar.Results.Items[0];
                Check(failure.Sent && failure.NeedsReview && !((ExecutionReceipt)DockBar.Results.Items[1]).Sent,
                    "a request with no confirmation is not unsent");
                Click(DockBar.PrepareUnsent);
                Check(form.CommandText == "/still-unsent" && !server.Pending(), "unknown request excluded");
                form.CommandText = "/temporary";
                form.CommandText = "/still-unsent ";
                var first = ReplyOnce(server, 200, "command", "fixture-player");
                var queue = remote.RunCommands("/first", "/second");
                // Change sessions before the first command can complete on the UI thread.
                Click(center.Disconnect);
                Check(await first == "first" && !await queue, "stop batch on session change");
                Check(!server.Pending(), "no redirected request");
                Check(!DockBar.PrepareUnsent.IsEnabled && !DockBar.CanRunPreview() && !await form.InvokePreview() &&
                    !server.Pending(), "restored preview cannot be sent after changing sessions");
                var replacement = new OpenCommand.OpenCommandAPI(host, "fixture-replacement");
                Common.OC = replacement;
                CheckTranslatedDock(dock =>
                {
                    dock.ShowLog();
                    Check(!dock.PrepareUnsent.IsEnabled && !dock.CanRunPreview() && !server.Pending(),
                        "a language change cannot rebind unsent or prepared requests to a different session");
                });
                Check(!await form.InvokePreview() && !server.Pending(), "old preview blocked on another live session");
                DockBar.Prepared();
                Check(DockBar.CanRunPreview() && !server.Pending(), "explicit new selection releases old reservation");
                Common.OC = null;
                form.CommandText = beforeReceipt;
                var attempt = center.Submit(true);
                Click(center.Connect);
                await attempt;
                Check(!center.Connected && center.Inputs.IsEnabled, "cancel");
                var delayed = new TcpListener(IPAddress.Loopback, 0);
                delayed.Start();
                try
                {
                    center.Address.Text = "http://127.0.0.1:" + ((IPEndPoint)delayed.LocalEndpoint).Port;
                    center.PlayerId.Text = "11111";
                    var probing = center.Submit(false);
                    center.PlayerId.Text = "22222";
                    await probing;
                    Check(!center.Connected && center.Inputs.IsEnabled && center.PlayerId.Text == "22222" &&
                        center.Feedback.Text == "", "a delayed callback cannot overwrite a changed draft");
                }
                finally { delayed.Stop(); }
                // A cancelled probe may still occupy the old listener's accept queue.
                server.Stop();
                server = new TcpListener(IPAddress.Loopback, 0);
                server.Start();
                center.ServerType.SelectedIndex = 0;
                Click(center.ByKey);
                center.Address.Text = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port;
                center.KeyBox.Password = "fixture-asta";
                ping = ReplyOnce(server, 200, "ping", "", "1.8.0", "AstaPS");
                var verifyAsta = ReplyOnce(server, 200, "verify", "fixture-asta");
                await center.Submit(false);
                await ping;
                await verifyAsta;
                Check(center.Active?.Family == ServerFamily.AstaPS && center.ServerType.SelectedIndex == 3 &&
                    form.ConnectedHttpFamily == ServerFamily.AstaPS && new ServerVault().Accounts[0].Family == ServerFamily.AstaPS,
                    "Asta discovery and profile");
                await WalkServerPages(ServerFamily.AstaPS);
                Check(!server.Pending(), "no Asta request from navigation");
                var snapshot = form.CaptureOperationSession();
                var cleanup = new[] { "/clear wp --level=90 --refinement=5 --rarity=5 @12345" };
                var dialog = InventoryNotice(new InventoryReview(cleanup));
                AddCleanupPreview(dialog, snapshot, cleanup[0]);
                dialog.ShowActivated = false;
                dialog.WindowStartupLocation = WindowStartupLocation.Manual;
                dialog.Left = -4096;
                dialog.Top = -4096;
                dialog.Show();
                try
                {
                    var panel = (StackPanel)dialog.Content;
                    var bar = panel.Children.OfType<StackPanel>().Single();
                    var dry = bar.Children.OfType<Button>().Single(b => Equals(b.Content, UiText.Play.DryRun));
                    var dryReply = ReplyOnce(server, 200, "command", "fixture-asta",
                        "Dry run for Player (weapons): would remove 4 item stacks (9 total items). No items changed.");
                    Click(dry);
                    Check(await dryReply == cleanup[0].TrimStart('/') + " --dry-run", "dry run only");
                    for (int tick = 0; tick < 100 && !dry.IsEnabled; tick++) await Task.Delay(15);
                    Check(panel.Children.OfType<TextBox>().Single().Text == UiText.Play.Total("4", "9") &&
                        !server.Pending(), "preview counts without deletion");
                }
                finally { dialog.Close(); }
                Click(center.Disconnect);
                form.NavigateTo<PageHome>();
                Check(DockBar.IsVisible, "restore dock");
            }
            finally { server.Stop(); }
            Console.WriteLine("Connection center checks passed");
        }
    }
}
