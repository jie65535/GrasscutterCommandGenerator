// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using GrasscutterTools.Core.Operations;
using GrasscutterTools.Forms;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private async Task RunAstaChecks()
        {
            static void Check(bool value, string label)
            {
                if (!value) throw new InvalidOperationException("AstaPS · " + label);
            }
            var console = new OperationTarget(ServerFamily.AstaPS, 0, 12345);
            var player = new OperationTarget(ServerFamily.AstaPS, 23456, 12345);
            foreach (var sample in new[]
            {
                ("/prop unlockmap 1", "/unlock map"), ("/prop SetOpenState 47", "/openstate 47 true"),
                ("/prop UnsetOpenState 48", "/openstate 48 false"), ("/kill 0", "/kill"),
                ("/give 202 x3", "/give 202 --amount=3"),
                ("/give 11509 lv90 r5", "/give 11509 --level=90 --refinement=5"),
                ("/give 94513 10001 501201,6 lv20", "/give 94513 --level=20 --main-stat=10001 --substat=501201,6"),
                ("/spawn 21010101 x5 lv90 -1 2 3", "/spawn 21010101 --amount=5 --level=90 --pos=-1 2 3"),
                ("/scene 3", "/tp scene 3"), ("/tp 1 2 3 4", "/tp pos 1 2 3 4"),
                ("/clear wp lv90 r5 5*", "/clear wp --level=90 --refinement=5 --rarity=5")
            })
            {
                Check(console.WithTarget(sample.Item1) == sample.Item2 + " @12345", sample.Item1 + " console");
                Check(player.WithTarget(sample.Item1) == sample.Item2, sample.Item1 + " player");
            }
            Check(console.WithTarget("/account delete bob") == "/account delete bob" &&
                console.WithTarget("/say hello") == "/say hello" &&
                console.WithTarget("/sayto @34567 hello") == "/sayto @34567 hello" &&
                console.Address("/give 202 x3 @99999", false) == "/give 202 x3 @99999" &&
                console.WithTarget("/list uid") == "/player list", "scope");
            Check(FormMain.ScopeWarning("say hi @12345") == UiText.Play.Broadcast &&
                FormMain.ScopeWarning("sayto @12345 hello") == null && FormMain.ScopeWarning("/kill all") == UiText.Play.Scene &&
                FormMain.ScopeWarning("/kill") == null && FormMain.ScopeWarning("account delete bob") != null, "warnings");
            Check(AstaCommands.Cleanup("/clear art lv20 5* @12345") == "/clear art --level=20 --rarity=5 @12345" &&
                AstaCommands.Cleanup("/clear art | clear all") == null && AstaCommands.Cleanup("clear all\n") == null &&
                AstaCommands.UnsafeCleanup("clear art lv20 5* --dry-run @12345"), "cleanup allowlist");
            string Build(OperationKind kind, int id = 0) =>
                new GameOperation { Kind = kind, Id = id, TravelAfterSkip = true }.Build(player).Single();
            Check(Build(OperationKind.Heal) == "/restore hp" && Build(OperationKind.Energy) == "/restore energy" &&
                Build(OperationKind.ClearEnemies) == "/kill all" && Build(OperationKind.Waypoints, 12) == "/waypoints 12", "actions");
            var dps = new GameOperation { Kind = OperationKind.DpsStart, Level = 60 };
            Check(dps.Build(console).Single() == "/dps start 60 1 @12345" &&
                !dps.Build(new OperationTarget(ServerFamily.Grasscutter, 0)).Any(), "DPS scope");
            dps.Count = 11;
            Check(!dps.Build(player).Any(), "DPS bounds");
            var owned = new GameOperation { Kind = OperationKind.OwnedAvatar, Id = 1002, AvatarCommand = "friendship set 10" };
            Check(owned.Build(console).Single() == "/avatar friendship set 10 --avatar 10000002 @12345", "owned character");
            var status = new GameOperation { Kind = OperationKind.QuestStatus, Id = 10101, MainQuest = true };
            Check(!status.Build(console).Any() && status.Build(new OperationTarget(ServerFamily.LunaGC, 1)).Single() ==
                "/quest status m10101", "main quest");
            status.MainQuest = false;
            Check(Build(OperationKind.QuestSkip, 10101) == "/quest skip 10101 --steps 1 --tp" &&
                PlayerQueries.QuestState("任务 10101 的状态为 未完成(已开始，未结束) (2)。", 10101) == 2 &&
                PlayerQueries.QuestState("Quest 101011 is unfinished (2).", 10101) < 0 &&
                PlayerQueries.QuestState("Unknown (2)", 10101) < 0, "subquest");
            Check(PlayerQueries.Position("坐标：-1.6, 20.1, 30\n旋转：90, 0, 180\n场景 ID：3", out int map, out var xyz)
                && map == 3 && xyz.SequenceEqual(new[] { "-2", "20", "30" }) &&
                !PlayerQueries.Position("Rotation: 10,20,30\nScene ID: 3", out _, out _), "position");
            const string hint = "Old syntax; current form: /restore hp";
            Check(AstaCommands.IsSyntaxHint(hint) && !AstaCommands.IsSyntaxHint(hint + "\nOK") &&
                AstaCommands.Rejected(hint + "\nUsage: give"), "server replies");
            Check(AstaCommands.ConfirmedGrant("/give 202 --amount=3", "Given 3 of Mora to Tester.") &&
                !AstaCommands.ConfirmedGrant("/give 202 --amount=3", "OK"), "grant confirmation");
            var receipts = new CommandReceipts();
            var commands = new[] { "first", "invalid", "third" };
            receipts.Begin(commands, null, "draft");
            var batch = new CommandBatch(commands, s => Task.FromResult(s == "invalid" ? "Usage: give" : hint), () => true);
            var result = await batch.RunAsync(() => false, _ => false, (_, _) => { },
                (i, _, msg, _) => receipts.Rows[i - 1].Update(msg, false, AstaCommands.IsSyntaxHint(msg)), AstaCommands.Rejected);
            receipts.Interrupted("", false);
            Check(result.Status == BatchStatus.Rejected && receipts.Rows[0].NeedsReview &&
                receipts.Rows[1].State == UiText.Play.Rejected &&
                receipts.Unsent.Commands.SequenceEqual(new[] { "third" }), "recover unsent only");

            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            try
            {
                string host = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port;
                var api = new OpenCommandAPI(host);
                var ping = ReplyOnce(server, 200, "ping", "", "1.8.0", "AstaPS");
                await api.Ping();
                await ping;
                Check(api.DetectedFamily == ServerFamily.AstaPS && api.GameVersion == "7.3.0", "ping");
                var old = new OpenCommandAPI(host) { SelectedFamily = ServerFamily.AstaPS };
                ping = ReplyOnce(server, 200, "ping", "", "1.8.0");
                await old.Ping();
                await ping;
                Check(old.DetectedFamily == null && old.Dialect == ServerFamily.AstaPS, "legacy manual selection");
                var http = new OpenCommandAPI(host, "fixture");
                http.CopyDiscovery(api);
                var session = new OperationSession(console, http);
                var response = ReplyOnce(server, 200, data: "Quest 10101 is unfinished (2).");
                var pending = PlayerQueries.Read(session, status);
                http.RestorePlayerIdentity(23456);
                Check(await response == "quest running 10101 @12345" && await pending != null &&
                    !session.IsCurrent(new OperationSession(player, http)), "late query after identity change");
                Check(await PlayerQueries.Read(new OperationSession(player, http), owned) == null && !server.Pending(),
                    "queries cannot mutate");
            }
            finally { server.Stop(); }
        }
    }
}
