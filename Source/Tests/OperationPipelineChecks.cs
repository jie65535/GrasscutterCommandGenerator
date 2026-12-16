// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GrasscutterTools.Core.Operations;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal static class OperationPipelineChecks
    {
        private static void Check(bool valid, string name)
        {
            if (!valid) throw new InvalidOperationException("Operation pipeline: " + name);
        }

        // No window, saved settings, live connection or local server.
        internal static async Task RunAsync()
        {
            var console = new OperationTarget(ServerFamily.Grasscutter, 0, 42);
            var player = new OperationTarget(ServerFamily.LunaGC, 99, 42);
            var native = new OperationTarget(ServerFamily.OpenShen, 99, 42);
            var avatar = new GameOperation { Kind = OperationKind.Avatar, Id = 4100, Level = 80, Skill = 5 };
            Check(avatar.Build(console).Single() == "/give 10000100 lv80 c0 sl5 @42", "console targeting");
            Check(avatar.Build(player).Single() == "/give 10000100 lv80 c0 sl5", "player targeting");
            Check(console.WithTarget("/heal @123") == "/heal @123", "explicit target preserved");
            var scene = new GameOperation { Kind = OperationKind.Scene, Id = 3 };
            Check(scene.Build(console).Single() == "/tp 0 400 0 3 @42" &&
                  scene.Build(player).Single() == "/scene 3" &&
                  scene.Build(native).Single() == "tp @99 scene 3", "scene variants");
            Check(scene.Build(new OperationTarget((ServerFamily)99, 42)).Length == 0 &&
                  scene.Build(new OperationTarget(ServerFamily.OpenShen, 0)).Length == 0, "unsupported target");
            var quest = new GameOperation { Kind = OperationKind.QuestBoth, Id = 100000 };
            Check(native.AcceptsNativeBatch(quest.Build(native)) &&
                  !native.AcceptsNativeBatch(new[] { "heal @99", "heal @990" }) &&
                  !native.AcceptsNativeBatch(new[] { "heal @99\nsecond" }) &&
                  !native.AcceptsNativeBatch(new[] { "heal" }) &&
                  !console.AcceptsNativeBatch(new[] { "heal @99" }), "native target preflight");

            var api = new OpenCommandAPI("http://localhost", "fixture");
            api.RestorePlayerIdentity(99);
            var origin = CommandOrigin.Bind(api);
            var session = new OperationSession(player, api);
            var replacement = new OpenCommandAPI("http://localhost", "fixture");
            replacement.RestorePlayerIdentity(99);
            Check(origin.Matches(api) && !origin.Matches(replacement) &&
                session.IsCurrent(session) && !session.IsCurrent(new OperationSession(player, replacement)),
                "fresh login at same address");
            Check(!session.IsCurrent(new OperationSession(new OperationTarget(ServerFamily.Grasscutter, 99), api)) &&
                  !session.IsCurrent(new OperationSession(player, null)), "server family or connection changed");
            var admin = new OpenCommandAPI("http://localhost", "fixture");
            var adminSession = new OperationSession(console, admin);
            Check(adminSession.IsCurrent(adminSession) &&
                !adminSession.IsCurrent(new OperationSession(new OperationTarget(console.Family, 0, 98), admin)),
                "console target changed");
            var adminOrigin = CommandOrigin.Bind(admin);
            admin.Token = "replacement";
            Check(!admin.CanInvoke, "changing a token requires a new verification");
            admin.RestorePlayerSession();
            var newLogin = new OperationSession(console, admin);
            Check(newLogin.IsCurrent(newLogin) && !adminSession.IsCurrent(newLogin) && !adminOrigin.Matches(admin),
                "a replacement console token does not inherit an existing preview or batch");
            var calls = new List<string>();
            var pending = new TaskCompletionSource<string>();
            var lines = quest.Build(player);
            var batch = new CommandBatch(lines, command =>
            {
                calls.Add(command);
                return pending.Task;
            }, () => session.IsCurrent(new OperationSession(player, api)));
            var running = batch.RunAsync(() => false, _ => false, (_, _) => { }, (_, _, _, _) => { });
            Check(!running.IsCompleted && calls.Single() == "quest add 100000", "sequential dispatch");
            api.RestorePlayerIdentity(100);
            pending.SetResult("ok");
            var result = await running;
            Check(result.Status == BatchStatus.Stopped && result.Replied == 1 && calls.Count == 1 && !origin.Matches(api),
                "identity changed while awaiting reply");
            api.RestorePlayerIdentity(99);
            Check(!session.IsCurrent(new OperationSession(player, api)) && !origin.Matches(api),
                "changing back to the same UID does not restore a stale preview");
            bool blocked = false;
            try { await batch.RunAsync(() => false, _ => false, (_, _) => { }, (_, _, _, _) => { }); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked && calls.Count == 1, "same batch cannot be replayed");

            foreach (var expected in new[] { BatchStatus.Completed, BatchStatus.Stopped, BatchStatus.Denied, BatchStatus.Failed })
            {
                calls.Clear();
                int receipts = 0;
                var input = quest.Build(player);
                var test = new CommandBatch(input, command =>
                {
                    calls.Add(command);
                    if (expected == BatchStatus.Failed) throw new TimeoutException();
                    return Task.FromResult(expected == BatchStatus.Denied ? "你没有权限执行此命令。" : "");
                }, () => true);
                input[1] = "modified";
                result = await test.RunAsync(() => expected == BatchStatus.Stopped, PermissionReply.IsDenied,
                    (_, _) => { }, (_, _, _, _) => receipts++);
                Check(result.Status == expected && result.Replied == receipts &&
                    receipts == (expected == BatchStatus.Completed ? 2 : expected == BatchStatus.Failed ? 0 : 1) &&
                    calls.Count == (expected == BatchStatus.Completed ? 2 : 1) &&
                    (calls.Count == 1 || calls.Last() == "quest finish 100000"), "dispatch " + expected);
            }
        }
    }
}
