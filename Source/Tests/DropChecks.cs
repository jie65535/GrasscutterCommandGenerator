// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void RunDropChecks()
        {
            var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "GcDrops-" + Guid.NewGuid().ToString("N")));
            try
            {
                var input = Path.Combine(root.FullName, "custom.json");
                var output = Path.Combine(root.FullName, "saved.json");
                void Check(bool success, string name)
                {
                    if (!success) throw new InvalidOperationException("Drops · " + name);
                }
                DropStudioFile Read(string json, DropFormat format)
                {
                    File.WriteAllText(input, json, new UTF8Encoding(true));
                    var loaded = DropStudioFile.Read(input);
                    Check(loaded.Format == format, "detect " + format);
                    loaded.Write(output);
                    Check(File.ReadAllBytes(input).SequenceEqual(File.ReadAllBytes(output)), "unchanged " + format);
                    return loaded;
                }
                void Reject(Action test)
                {
                    try { test(); }
                    catch (InvalidDataException) { return; }
                    catch (JsonException) { return; }
                    throw new InvalidOperationException("Drops · invalid input accepted");
                }

                var file = Read(@"[
                  {""monsterId"":11,""region"":""X"",""dropDataList"":[
                    {""itemId"":201,""give"":true,""share"":false,""ext"":[""2040-03-04T12:00:00+05:00""]}]},
                  {""monsterId"":12,""dropDataList"":[{""itemId"":201,""give"":false}]}
                ]", DropFormat.Legacy);
                Check(!file.Common(new[] { 11, 12 }).Any(), "different flags");
                var ids = new[] { 11 };
                var current = file.Common(ids).Single();
                var change = new DropStudioFile.Entry(JObject.Parse("{itemId:201,maxCount:8,share:true}"));
                file.Upsert(ids, new[] { change }, current);
                Check(file.Common(ids).Single().Give && file.Common(ids).Single().Share, "flags");
                file.Undo();
                Check(!file.Dirty && !file.Common(ids).Single().Share, "legacy undo");
                file.Upsert(ids, new[] { change }, current);
                file.Write(output);
                Check(File.ReadAllBytes(input).SequenceEqual(File.ReadAllBytes(output + ".bak")), "backup");
                var reread = DropStudioFile.Read(output);
                Check(reread.Common(ids).Single().Data.MaxCount == 8 && File.ReadAllText(output).Contains("2040-03-04T12:00:00+05:00") &&
                      File.ReadAllText(output).Contains("region"), "legacy metadata");
                File.AppendAllText(output, "\n");
                Check(reread.ExternallyChanged(output), "external change");

                var levels = Read("[{index:'A',minLevel:1,dropCount:1,dropId:111,meta:true},{index:'A',minLevel:20,dropId:222}]", DropFormat.Monster).Rules;
                var rule = (JObject)levels.Data[0];
                var edit = (JObject)rule.DeepClone();
                edit["minLevel"] = 20;
                Reject(() => levels.Replace(rule, edit));
                Reject(() => levels.Insert(levels.Data, edit));
                edit["minLevel"] = 10;
                levels.Replace(rule, edit);
                levels.Remove(edit);
                levels.Undo();
                levels.Undo();
                Check(!levels.Dirty && (int)levels.Data[0]["minLevel"] == 1, "threshold undo");

                Read("[{index:'X',minLevel:1,dropId:30,sourceType:24,type:'a'}]", DropFormat.Chest);
                Read("[{dungeonId:20,drops:[{items:[1,2,3],counts:[1,2],probabilities:[90,10]}]}]", DropFormat.Dungeon);
                Read("[{dropId:30,dropList:[{ballId:2024,count:1}]}]", DropFormat.Energy);
                Read("[{id:202,autoPick:false,useOnGain:true}]", DropFormat.Material);
                Read("[{dropId:5,levelLimit:10,itemId:201}]", DropFormat.Subfield);

                var table = Read("[{id:4,randomType:0,flags:{custom:true},dropVec:[{itemId:201,weight:90000,countRange:'1.5',x:4},{itemId:201,weight:1,countRange:'1'}]}]", DropFormat.Table);
                var parent = (JObject)table.Rules.Data[0];
                var list = (JArray)parent["dropVec"];
                table.Rules.Insert(list, (JObject)list.First.DeepClone());
                var updated = (JObject)parent.DeepClone();
                updated["dropVec"][1]["countRange"] = DropRules.ParseField("countRange", "2;3", JTokenType.String);
                table.Rules.Replace(parent, updated);
                table.Undo();
                table.Undo();
                Check(!table.Dirty && list.Count == 2, "nested undo");
                table.Rules.Replace(parent, updated);
                table.Write(output);
                Check(!table.CanUndo && JToken.DeepEquals(DropStudioFile.Read(output).Rules.Data[0], updated), "nested save");
                var chain = Read("[{id:100,dropVec:[{itemId:201,weight:1,countRange:'1'}]},{id:101,dropVec:[{itemId:100,weight:1,countRange:'1'}]}]", DropFormat.Table).Rules;
                var loop = (JObject)chain.Data[0].DeepClone();
                loop["dropVec"][0]["itemId"] = 101;
                Reject(() => chain.Replace((JObject)chain.Data[0], loop));
                Check(!chain.Dirty, "cycle rejected");
                Reject(() => DropRules.ParseField("countRange", "3;1", JTokenType.String));
                Reject(() => DropRules.ParseField("items", "2, x", JTokenType.Array));
                Reject(() => DropRules.ParseField("weight", "-1", JTokenType.Integer));
                Reject(() => DropRules.ParseField("counts", "4, 2", JTokenType.Array));
                var sample = Read("[{id:5,randomType:0,dropVec:[{itemId:201,weight:10000,countRange:'114'},{itemId:201,weight:90000,countRange:2}]}]", DropFormat.Table);
                var group = (JObject)sample.Rules.Data[0];
                var entry = (JObject)group["dropVec"][0];
                var keys = new HashSet<int> { 5, 6 };
                var preview = new DropPreview(group, entry, keys);
                Check(preview.Describe().Text.Contains("10%"), "per-row relative weight");
                preview.Edit("weight", "90000");
                Check(preview.Describe().Text.Contains("50%"), "replace selected weight once");
                preview.Edit("randomType", "1");
                Check(preview.Describe().Warning, "independent weight beyond full range");
                preview.Edit("weight", "10000");
                preview.Edit("countRange", "11400");
                var changeText = preview.Describe().Text;
                Check(changeText.Contains("100%") && changeText.Contains("114 → × 11400"), "independent and changed amount");
                preview.Edit("countRange", "2;3");
                Check(preview.CountTip.Contains("2;3") && preview.Describe().Text.Contains("2–3"), "string range");
                preview.Edit("itemId", "6");
                Check(!preview.Describe().Text.Contains("%"), "subtable has no inferred yield");
                preview.Edit("itemId", "201");
                preview.Edit("randomType", "2");
                Check(!preview.Describe().Text.Contains("%"), "unknown draw mode");
                sample.Write(output);
                Check(!sample.Dirty && File.ReadAllBytes(input).SequenceEqual(File.ReadAllBytes(output)), "preview never edits data");

                var integer = new DropPreview(group, (JObject)group["dropVec"][1], keys);
                integer.Edit("countRange", "1.5");
                Check(!integer.CountTip.Contains("1.5") && integer.Describe().Warning, "integer count format");
                var singleton = JObject.Parse("{id:6,randomType:0,dropVec:[{itemId:202,weight:0,countRange:1.5}]}");
                var fractional = new DropPreview(singleton, (JObject)singleton["dropVec"][0], keys);
                Check(fractional.Describe().Warning && !fractional.Describe().Text.Contains("%"), "zero total");
                fractional.Edit("weight", "1");
                Check(fractional.CountTip.Contains("1.5") && !fractional.Describe().Warning, "fractional count format");
                fractional.Edit("countRange", "2;3");
                Check(!fractional.CountTip.Contains("2;3") && fractional.Describe().Warning, "numeric range rejected");
                Check(DropPreview.Legacy("1", "1", "1", "1").Warning, "empty weight interval");
                var range = DropPreview.Legacy("11400", "114", "5000", "0");
                Check(range.Text.Contains("50%") && range.Text.Contains("114–11400"), "legacy interval follows sorted bounds");
                foreach (var bad in new[] { "[{other:1}]", "[{id:1,id:2,dropVec:[]}]", "[{id:1,dropVec:[{}]}]",
                    "[{monsterId:1,dropDataList:[]},{monsterId:1}]", "[] []", "[{monsterId:2,dropDataList:[]},{index:'A',dropId:10,minLevel:1}]" })
                {
                    File.WriteAllText(input, bad);
                    Reject(() => DropStudioFile.Read(input));
                    Check(File.ReadAllText(input) == bad, "invalid file untouched");
                }
            }
            finally { root.Delete(true); }
        }
    }
}
