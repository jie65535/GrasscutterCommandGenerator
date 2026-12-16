// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Forms;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunConnectionStartupChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Startup connection " + detail);
            }

            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var host = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port;
            var legacy = Common.GetAppDataFile("Servers.json");
            var file = Common.GetAppDataFile("Connections.dat");
            var oldHost = Settings.Default.Host;
            var oldToken = Settings.Default.TokenCache;
            var oldTarget = Settings.Default.Uid;
            var oldRemote = Settings.Default.RemoteUid;
            var oldInclude = Settings.Default.IsIncludeUID;
            var page = (PageOpenCommand)form.Pages[nameof(PageOpenCommand)];
            var initial = current;
            var preview = form.CommandText;
            void Reset()
            {
                connections?.Dispose();
                connections = null;
                page.UseModernProfile(null, null);
                RefreshConnection();
            }
            try
            {
                using (var first = new ConnectionCenter(page, () => { }, System.Windows.Media.Brushes.Transparent, new ServerVault()))
                {
                    Check(first.Address.Text == "http://127.0.0.1:443" && first.PlayerId.Text == "",
                        "fresh login offers the local address without guessing the player's UID");
                    await first.Submit(false);
                    Check(first.Feedback.Text == UiText.Connection.EnterTheUIDShownInTheGame &&
                        first.CodeFields.Visibility == Visibility.Collapsed, "an empty UID stays on the first step");
                }
                var vault = new ServerVault();
                vault.Store(new ServerProfile { Address = host, Uid = 12345, Secret = "fixture-previous" });
                vault.Store(new ServerProfile { Address = host, Console = true, Family = ServerFamily.LunaGC, Secret = "fixture-owner" });
                var history = "[{\"Host\":\"" + host + "\",\"Uid\":12345,\"Token\":\"fixture-classic\"}]";
                File.WriteAllText(legacy, history);
                Settings.Default.Host = host;
                Settings.Default.TokenCache = "fixture-classic";
                using (var classic = new PageOpenCommand())
                {
                    var original = Common.OC;
                    Check(original?.PlayerUid == 12345, "classic player restored before opening the workbench");
                    classic.KeepClassicLogin(vault);
                    Check(new ServerVault().Accounts.First().Uid == 12345, "keep cached classic player");
                    var player = classic.CurrentProfile();
                    Check(original?.CanInvoke == true && Common.OC == original && !server.Pending() &&
                        !player.Console && player.Uid == 12345, "keep classic player and identity");
                    Check(classic.RecentProfiles(Array.Empty<ServerProfile>()).Single().Address == host &&
                        classic.RecentProfiles(vault.Accounts).Count() == 2 && File.ReadAllText(legacy) == history,
                        "classic history available without duplicates or rewrites");
                }
                Settings.Default.TokenCache = "fixture-classic-console";
                using (var classicConsole = new PageOpenCommand())
                {
                    await RestoreLastConnection();
                    Check(new ServerVault().Accounts.First().Secret == "fixture-classic-console" && !server.Pending(),
                        "cache-only classic console survives disconnect");
                }
                Reset();
                vault.Store(new ServerProfile { Address = host, Console = true, Family = ServerFamily.LunaGC, Secret = "fixture-owner" });
                var ping = ReplyOnce(server, 200, "ping", "", "1.7.0");
                var verify = ReplyOnce(server, 200, "verify", "fixture-owner");
                await RestoreLastConnection();
                await ping;
                Check(await verify == "0" && connections.Active?.Family == ServerFamily.LunaGC && Common.OC?.CanInvoke == true &&
                    !server.Pending() && current == initial && preview == form.CommandText, "resume last console without navigation");
                connections.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await RestoreLastConnection();
                Check(Common.OC == null && !server.Pending(), "no second restore while running");
                Reset();

                vault.Store(new ServerProfile { Address = host, Uid = 12345, Secret = "fixture-player" });
                ping = ReplyOnce(server, 200, "ping", "", "1.7.0");
                await RestoreLastConnection();
                await ping;
                Check(Common.OC?.Token == "fixture-player" && connections.Active?.Uid == 12345 && !server.Pending(),
                    "resume player with no code request or command");
                Reset();

                ping = ReplyOnce(server, 404, "ping", "");
                await RestoreLastConnection();
                await ping;
                Check(!connections.Connected && Common.OC == null && !server.Pending() && new ServerVault().Accounts.Count == 2,
                    "failed resume keeps history without trying a different account");
                Reset();

                Settings.Default.Host = host;
                Settings.Default.IsIncludeUID = true;
                Settings.Default.Uid = 22222;
                using (var classic = new PageOpenCommand())
                {
                    var session = Common.OC = new OpenCommandAPI(host);
                    var send = ReplyOnce(server, 200, "sendCode", "", "fixture-player");
                    await session.SendCode(12345);
                    Check(await send == "12345", "player requested the code");
                    verify = ReplyOnce(server, 200, "verify", "fixture-player");
                    await classic.VerifyWithEditedUid(null);
                    Check(await verify == "4321" && classic.CurrentProfile() is { Console: false, Uid: 12345 },
                        "editing the UID after sending the code cannot change the player");
                    classic.OnClosed();
                }
                using (var classic = new PageOpenCommand())
                {
                    Check(Common.OC.PlayerUid == 12345 && FormMain.WithTarget("/give 201 x1") == "/give 201 x1",
                        "saved player still overrides the console target");
                    verify = ReplyOnce(server, 200, "verify", "fixture-console");
                    await classic.VerifyWithEditedUid("fixture-console");
                    Check(await verify == "0" && classic.CurrentProfile() is { Console: true, Uid: 0 } &&
                        FormMain.WithTarget("/give 201 x1") == "/give 201 x1 @22222", "console ignores player input");
                    classic.OnClosed();
                }
                using (var restored = new PageOpenCommand())
                    Check(restored.CurrentProfile() is { Console: true, Uid: 0, Secret: "fixture-console" } &&
                        !server.Pending(), "restored console retains its identity without another request");
            }
            finally
            {
                server.Stop();
                Reset();
                File.Delete(legacy);
                File.Delete(file);
                Settings.Default.Host = oldHost;
                Settings.Default.TokenCache = oldToken;
                Settings.Default.Uid = oldTarget;
                Settings.Default.RemoteUid = oldRemote;
                Settings.Default.IsIncludeUID = oldInclude;
            }
            Console.WriteLine("Classic history and automatic connection checks passed");
        }
    }
}

namespace GrasscutterTools.Pages
{
    internal partial class PageOpenCommand
    {
        internal Task VerifyWithEditedUid(string token)
        {
            NUDRemotePlayerId.Value = 11111;
            NUDVerificationCode.Value = 4321;
            return VerifyLogin(token == null ? BtnConnectOpenCommand : BtnConsoleConnect, token);
        }
    }
}
