// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Data;
using GrasscutterTools.Game.Data.Excels;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void RunQuestImportChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Quest import · " + detail);
            }
            var root = Path.Combine(Path.GetTempPath(), "GctQuestImport-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "ExcelBinOutput"));
            var bins = Directory.CreateDirectory(Path.Combine(root, "BinOutput", "Quest")).FullName;
            var maps = Directory.CreateDirectory(Path.Combine(root, "TextMap")).FullName;
            try
            {
                File.WriteAllText(Path.Combine(root, "ExcelBinOutput", "ChapterExcelConfigData.json"),
                    "[{\"id\":1706,\"chapterTitleTextMapHash\":3}]");
                File.WriteAllText(Path.Combine(maps, "TextMapCHS.json"),
                    "{\"1\":\"Title\",\"2\":\"Short objective\",\"3\":\"Chapter\",\"4\":\"Long story\"}");
                var parent = new Dictionary<int, MainQuestData> { [9] = new() { Id = 9 } };
                var sub = new Dictionary<int, QuestData> {
                    [901] = new() { Id = 901, MainId = 9 },
                    [4201] = new() { Id = 4201, MainId = 42, StepDescTextMapHash = 4 }
                };
                File.WriteAllText(Path.Combine(bins, "70666845680362270.json"),
                    "{\"id\":42,\"chapterId\":1706,\"titleTextMapHash\":1,\"subQuests\":[" +
                    "{\"subId\":4201,\"mainId\":42,\"descTextMapHash\":2,\"stepDescTextMapHash\":4}," +
                    "{\"subId\":4202,\"descTextMapHash\":2}]}");
                var chapters = GameResources.LoadQuestDefinitions(root, parent, sub);
                Check(parent.Count == 2 && sub.Count == 3 && sub[4202].MainId == 42 && sub.ContainsKey(901),
                    "Bin-only quests, hashed filenames, omitted parent IDs and Excel-only records");
                var texts = new TextMapData(root);
                Check(GameResources.QuestName(ItemMap.EmptyName, sub[4201], parent[42], chapters, texts)
                    == "Chapter · Title - Short objective", "searchable chapter and short objective");
                Check(GameResources.QuestName("Custom - ???", sub[4201], parent[42], chapters, texts)
                    == "Custom - Short objective", "only missing fields change");
                Check(GameResources.FillQuestName("??? - [N/A] 0", "Title", "Objective - suffix")
                    == "Title - Objective - suffix", "independently missing fields and embedded separators");

                // Malformed imports must fail before either destination changes.
                foreach (var invalid in new[] {
                    "{\"id\":42}",
                    "{\"id\":43,\"subQuests\":[{\"subId\":4201,\"mainId\":43}]}",
                    "{\"id\":43,\"subQuests\":[{\"subId\":4301,\"mainId\":99}]}"
                })
                {
                    File.WriteAllText(Path.Combine(bins, "conflict.json"), invalid);
                    var original = parent[42];
                    bool rejected = false;
                    try { GameResources.LoadQuestDefinitions(root, parent, sub); }
                    catch (InvalidDataException) { rejected = true; }
                    Check(rejected && ReferenceEquals(original, parent[42]) && parent.Count == 2 && sub.Count == 3,
                        "reject duplicate IDs or wrong parents atomically");
                }
                Directory.Delete(bins, true);
                GameResources.LoadQuestDefinitions(root, parent, sub);
                Check(sub.Count == 3, "older Excel-only dumps remain supported");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
