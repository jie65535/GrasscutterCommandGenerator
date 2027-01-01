// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    /// <summary>One immutable discovery result for one region and token.</summary>
    internal sealed class ShenCatalog
    {
        internal static readonly ShenCatalog Empty = new(Array.Empty<ShenCommand>());
        internal IReadOnlyList<ShenCommand> Commands { get; }
        internal ShenFeatures Features { get; }

        internal ShenCommand Find(string usage) => Commands.FirstOrDefault(c => c.Usage == usage);
        internal bool Has(string usage) => Find(usage) != null;
        internal bool CanSpawn => Has(ShenUsage.Monster) || Has(ShenUsage.Gadget);
        private static readonly string[] PlayerTools =
            { ShenUsage.Prop, ShenUsage.State, ShenUsage.Hp, ShenUsage.GodOn, ShenUsage.GodOff };
        private static readonly string[] ManagementTools =
            { ShenUsage.List, ShenUsage.Relog, ShenUsage.Kick, ShenUsage.Mute, ShenUsage.Unmute };
        internal bool CanEditPlayer => PlayerTools.Any(Has) || ShenUsage.Maps.Any(Has);
        internal bool HasAllPlayerTools => PlayerTools.All(Has) && ShenUsage.Maps.All(Has);
        internal bool HasAllManagementTools => ManagementTools.All(Has);

        internal ShenCatalog(IEnumerable<ShenCommand> commands)
        {
            Commands = commands.ToArray();
            foreach (var command in Commands)
                Features |= command.Usage switch
                {
                    "energy <player>" => ShenFeatures.Energy,
                    "killall <player> all" or "killall <player> all [force]" or
                    "killall <player> [all]" or "killall <player> [all] [force]" => ShenFeatures.ClearEnemies,
                    "give <player> <item> [count] [lv=<level>] [asc=<ascension>] [r=<refinement>]" => ShenFeatures.Weapon,
                    ShenCommand.ArtifactUsage => ShenFeatures.Artifact,
                    "avatar skill <player> <avatar> <normal> <elemental> <burst>" => ShenFeatures.Skill,
                    "gacha reload" => ShenFeatures.GachaReload,
                    "team set <player> <avatars>..." => ShenFeatures.TeamSet,
                    _ => ShenFeatures.None
                };
        }
    }

    internal static class ShenDiscovery
    {
        internal static ShenFeatures Decode(byte[] bytes) => Read(bytes).Features;

        internal static ShenCatalog Read(byte[] bytes, Func<string, string> redact = null)
        {
            using var input = new CodedInputStream(bytes);
            var commands = new List<ShenCommand>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                if (tag == 10) ReadEntry(input.ReadBytes(), commands, seen, redact);
                else input.SkipLastField();
            }
            return new ShenCatalog(commands);
        }

        private static void ReadEntry(ByteString record, List<ShenCommand> commands, HashSet<string> seen,
            Func<string, string> redact)
        {
            using var input = record.CreateCodedInput();
            string name = null, summary = "";
            var paths = new List<string>();
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                switch (tag)
                {
                    case 10:
                        if (name != null) return;
                        name = input.ReadString();
                        break;
                    case 26:
                        summary = input.ReadString();
                        if (redact != null) summary = redact(summary);
                        break;
                    case 34:
                        paths.Add(input.ReadString());
                        break;
                    default:
                        input.SkipLastField();
                        break;
                }
            }

            // Summary and aliases are never executable. Check the owning name even
            // when the server serializes the usage fields before it.
            foreach (var usage in paths)
                if (ShenCommand.Parse(name, usage, summary) is { } command && seen.Add(usage))
                    commands.Add(command);
        }
    }
}
