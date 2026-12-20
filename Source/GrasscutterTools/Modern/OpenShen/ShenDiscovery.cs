// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using Google.Protobuf;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal static class ShenDiscovery
    {
        // ListCommands returns only paths allowed for the current token. A command's
        // summary is localized, while each usage line comes from the command tree.
        internal static ShenFeatures Decode(byte[] bytes)
        {
            using var input = new CodedInputStream(bytes);
            var features = ShenFeatures.None;
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                if (tag == 10) features |= ReadEntry(input.ReadBytes());
                else input.SkipLastField();
            }
            return features;
        }

        private static ShenFeatures ReadEntry(ByteString record)
        {
            using var input = record.CreateCodedInput();
            string name = null;
            var paths = ShenFeatures.None;
            uint tag;
            while ((tag = input.ReadTag()) != 0)
            {
                switch (tag)
                {
                    case 10:
                        if (name != null) return ShenFeatures.None;
                        name = input.ReadString();
                        break;
                    case 34:
                        string usage = input.ReadString();
                        if (usage == "energy <player>") paths |= ShenFeatures.Energy;
                        if (usage is "killall <player> all" or "killall <player> all [force]")
                            paths |= ShenFeatures.ClearEnemies;
                        paths |= usage switch
                        {
                            "give <player> <item> [count] [lv=<level>] [asc=<ascension>] [r=<refinement>]" => ShenFeatures.Weapon,
                            "artifact give <player> <item> [level=<level>] [main=<main>] [sub=<sub>]" => ShenFeatures.Artifact,
                            "avatar skill <player> <avatar> <normal> <elemental> <burst>" => ShenFeatures.Skill,
                            "gacha reload" => ShenFeatures.GachaReload,
                            "team set <player> <avatars>..." => ShenFeatures.TeamSet,
                            _ => ShenFeatures.None
                        };
                        break;
                    default:
                        input.SkipLastField();
                        break;
                }
            }

            // A matching path must belong to its own command, regardless of field order.
            return name switch
            {
                "energy" => paths & ShenFeatures.Energy,
                "killall" => paths & ShenFeatures.ClearEnemies,
                "give" => paths & ShenFeatures.Weapon,
                "artifact" => paths & ShenFeatures.Artifact,
                "avatar" => paths & ShenFeatures.Skill,
                "gacha" => paths & ShenFeatures.GachaReload,
                "team" => paths & ShenFeatures.TeamSet,
                _ => ShenFeatures.None
            };
        }
    }
}
