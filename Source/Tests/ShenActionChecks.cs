// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal static void RunShenActionChecks()
        {
            static void Expect(GameOperation op, params string[] expected)
            {
                var actual = ShenActions.Build(op, 100000001);
                if (!actual.SequenceEqual(expected))
                    throw new InvalidOperationException($"Open-Shen {op.Kind} {op.Id} generated [{string.Join(", ", actual)}]");
            }

            if (ShenActions.Build(null, 100000001).Length != 0 ||
                ShenActions.Build(new GameOperation { Kind = OperationKind.Heal }, 0).Length != 0)
                throw new InvalidOperationException("Open-Shen requires an operation and a target");

            var item = new GameOperation { Kind = OperationKind.Item, Id = 202, Count = 1_000_000, Level = 1 };
            Expect(item, "give @100000001 202 1000000");
            item.Count++;
            Expect(item);
            item.Count = 0;
            Expect(item);
            item.Count = 1;
            item.Level = 2;
            Expect(item);
            item.Level = 1;
            foreach (int id in new[] { 0, -1, 1002, 4100, 10000002, 11101, 20412, int.MaxValue })
            {
                item.Id = id;
                Expect(item);
            }

            var weapon = new GameOperation { Kind = OperationKind.Weapon, Id = 11101, Count = 2, Level = 1, Refinement = 1 };
            Expect(weapon, "give @100000001 11101 2");
            weapon.Refinement = 5;
            Expect(weapon);
            weapon.Refinement = 1;
            weapon.Level = 90;
            Expect(weapon);
            weapon.Level = 1;
            weapon.Id = 202;
            Expect(weapon);

            var avatar = new GameOperation { Kind = OperationKind.Avatar, Id = 1002, Level = 1 };
            Expect(avatar, "avatar add @100000001 10000002");
            avatar.Id = 4100;
            avatar.Level = 90;
            avatar.Constellation = 6;
            Expect(avatar, "avatar add @100000001 10000100", "avatar level @100000001 10000100 90",
                "talent unlock @100000001 10000100 6");
            avatar.Skill = 10;
            Expect(avatar);
            avatar.Skill = 0;
            avatar.Constellation = 7;
            Expect(avatar);
            avatar.Constellation = 0;
            avatar.Id = 10000002;
            Expect(avatar);

            Expect(new GameOperation { Kind = OperationKind.Scene, Id = 3 }, "tp @100000001 scene 3");
            var tp = new GameOperation { Kind = OperationKind.Teleport, Coordinates = new[] { "-12.5", "300", "0" } };
            Expect(tp, "tp @100000001 -12.5 300 0");
            tp.Map = 5;
            Expect(tp, "tp @100000001 -12.5 300 0 5");
            tp.Map = 0;
            Expect(tp);
            tp.Map = null;
            foreach (var axis in new[] { null, "", "~", "~10", "NaN", "Infinity", "1e99", "1,5", "0 3", "0\n", "0\0", "@2" })
            {
                tp.Coordinates[2] = axis;
                Expect(tp);
            }
            tp.Coordinates = new[] { "1", "2" };
            Expect(tp);
            Expect(new GameOperation { Kind = OperationKind.Dungeon, Id = 1 }, "dungeon @100000001 1");
            Expect(new GameOperation { Kind = OperationKind.Cutscene, Id = 1 });
            Expect(new GameOperation { Kind = OperationKind.QuestAdd, Id = 100000 }, "quest accept @100000001 100000");
            Expect(new GameOperation { Kind = OperationKind.QuestFinish, Id = 100000 }, "quest finish @100000001 100000");
            Expect(new GameOperation { Kind = OperationKind.QuestBoth, Id = 100000 },
                "quest accept @100000001 100000", "quest finish @100000001 100000");
            Expect(new GameOperation { Kind = OperationKind.QuestBoth, Id = 0 });
            Expect(new GameOperation { Kind = OperationKind.Heal }, "heal @100000001");
            var climates = new[] { "clear", "sunny", "cloudy", "rain", "thunderstorm", "snow", "mist" };
            for (int i = 0; i < climates.Length; i++)
                Expect(new GameOperation { Kind = OperationKind.Weather, Id = i }, "weather @100000001 " + climates[i]);
            Expect(new GameOperation { Kind = OperationKind.Weather, Id = 1000 });
        }
    }
}
