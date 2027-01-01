// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Google.Protobuf;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void RunShenDiscoveryChecks()
        {
            ShenRuntime.EnsureLoaded();
            CheckShenDiscoveryWire();
            using var client = new ShenClient("http://127.0.0.1", new string('x', 32));
            ShenCheck(client.Capabilities.Features == ShenFeatures.None, "new session has no optional features");
            var cancelled = client.DiscoverAsync(new CancellationToken(true));
            ShenCheck(cancelled.IsCanceled, "discovery respects caller cancellation");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CheckShenDiscoveryWire()
        {
            const string weapon = "give <player> <item> [count] [lv=<level>] [asc=<ascension>] [r=<refinement>]";
            const string artifact = "artifact give <player> <artifact> <main_stat> [sub_stats...] [lv=<level>]";
            const string skill = "avatar skill <player> <avatar> <normal> <elemental> <burst>";

            static byte[] Field(byte tag, byte[] value)
            {
                using var bytes = new MemoryStream();
                using var output = new CodedOutputStream(bytes, true);
                output.WriteRawTag(tag);
                output.WriteBytes(ByteString.CopyFrom(value));
                output.Flush();
                return bytes.ToArray();
            }

            static byte[] Text(byte tag, string value) => Field(tag, System.Text.Encoding.UTF8.GetBytes(value));
            static byte[] Entry(string name, params string[] usage) =>
                Field(10, Text(10, name).Concat(usage.SelectMany(line => Text(34, line))).ToArray());

            var combat = Entry("energy", "energy <player>").Concat(Entry("killall", "killall <player> all [force]"));
            var flags = ShenDiscovery.Decode(combat.ToArray());
            var target = new OperationTarget(ServerFamily.OpenShen, 12345, capabilities: ServerCapabilities.For(ServerFamily.OpenShen, flags));
            ShenCheck(new GameOperation { Kind = OperationKind.Energy }.Build(target).Single() == "energy @12345" &&
                new GameOperation { Kind = OperationKind.ClearEnemies }.Build(target).Single() == "killall @12345 all" &&
                ShenDiscovery.Decode(Entry("killall", "killall <player>")) == ShenFeatures.None, "combat scope");
            var give = Entry("give", weapon);
            var relic = Entry("artifact", artifact);
            var avatar = Entry("avatar", "avatar level <player> <avatar> <level>", skill);
            var all = give.Concat(relic).Concat(avatar).ToArray();
            ShenCheck(ShenDiscovery.Decode(give) == ShenFeatures.Weapon, "weapon discovery alone");
            ShenCheck(ShenDiscovery.Decode(relic) == ShenFeatures.Artifact, "artifact discovery alone");
            ShenCheck(ShenDiscovery.Decode(avatar) == ShenFeatures.Skill, "repeated avatar paths");
            ShenCheck(ShenDiscovery.Decode(all) == (ShenFeatures.Weapon | ShenFeatures.Artifact | ShenFeatures.Skill),
                "all three paths on one server");
            var reversed = Field(10, Text(34, artifact).Concat(Text(10, "artifact")).ToArray());
            ShenCheck(ShenDiscovery.Decode(reversed) == ShenFeatures.Artifact, "field order is immaterial");

            var metadata = Field(10, Text(10, "avatar").Concat(Text(18, skill)).Concat(Text(26, skill)).ToArray());
            var unsupported = metadata.Concat(Entry("give", "give <player> <item> [count]", artifact))
                .Concat(Entry("artifact", "artifact give <player> <item> [level=<level>] [main=<main>]"))
                .Concat(Entry("avatar", skill + " <extra>", skill.Replace("<burst>", "<level>")))
                .Concat(Entry("unrelated", weapon)).ToArray();
            ShenCheck(ShenDiscovery.Decode(unsupported) == ShenFeatures.None, "ignore summaries, aliases and partial paths");
            ShenCheck(ShenDiscovery.Decode(Array.Empty<byte>()) == ShenFeatures.None, "empty command list");
            try
            {
                ShenDiscovery.Decode(all.Take(all.Length - 1).ToArray());
                throw new InvalidOperationException("Truncated ListCommands reply accepted");
            }
            catch (InvalidProtocolBufferException) { }
        }
    }
}
