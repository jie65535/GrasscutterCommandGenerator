// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal enum DropFormat { Legacy, Monster, Chest, Table, Energy, Dungeon, Material, Subfield }

    // Level maps refer to tables, not to items. Retain the actual JSON tree to
    // preserve repeated rows, source ordering, optional flags and fork extensions.
    internal sealed class DropRules
    {
        internal readonly JArray Data;
        internal readonly DropFormat Format;
        internal string Children => Format switch
        {
            DropFormat.Table => "dropVec",
            DropFormat.Dungeon => "drops",
            DropFormat.Energy => "dropList",
            _ => null
        };
        internal bool Levels => Format == DropFormat.Monster || Format == DropFormat.Chest;
        internal string Key => Format switch
        {
            DropFormat.Dungeon => "dungeonId",
            DropFormat.Energy or DropFormat.Subfield => "dropId",
            DropFormat.Monster or DropFormat.Chest => "index",
            _ => "id"
        };

        private readonly LinkedList<Action> undo = new();
        private bool trimmed;
        internal bool CanUndo => undo.Count != 0;
        internal bool Dirty => CanUndo || trimmed;

        internal static DropFormat Detect(JObject row)
        {
            if (row == null) throw new InvalidDataException("JSON");
            if (row.GetValue("monsterId", StringComparison.OrdinalIgnoreCase) != null) return DropFormat.Legacy;
            if (row["index"] != null && row["minLevel"] != null && row["dropId"] != null)
                return row["sourceType"] != null || row["type"] != null ? DropFormat.Chest : DropFormat.Monster;
            if (row["id"] != null && row["dropVec"] != null) return DropFormat.Table;
            if (row["dropId"] != null && row["dropList"] != null) return DropFormat.Energy;
            if (row["dungeonId"] != null && row["drops"] != null) return DropFormat.Dungeon;
            if (row["id"] != null && row["autoPick"] != null && row["useOnGain"] != null) return DropFormat.Material;
            if (row["dropId"] != null && row["levelLimit"] != null && row["itemId"] != null) return DropFormat.Subfield;
            throw new InvalidDataException(DropStudioLabels.UnknownFormat);
        }

        internal DropRules(JArray data, DropFormat format)
        {
            Data = data;
            Format = format;
            foreach (var token in Data)
            {
                var row = token as JObject;
                var actual = Detect(row);
                if (actual != format && !(Levels && (actual == DropFormat.Monster || actual == DropFormat.Chest)))
                    throw new InvalidDataException(token.Path);
                if (Levels)
                {
                    if (row["index"].Type != JTokenType.String) throw new InvalidDataException(row.Path + ".index");
                    Require(row, "minLevel", "dropId");
                    if (row["dropCount"] != null) Require(row, "dropCount");
                    if (row["type"] != null && row["type"].Type != JTokenType.String) throw new InvalidDataException(row.Path + ".type");
                    continue;
                }
                Require(row, Key);
                if (format == DropFormat.Subfield) Require(row, "levelLimit", "itemId");
                if (format == DropFormat.Material && (row["autoPick"].Type != JTokenType.Boolean ||
                    row["useOnGain"].Type != JTokenType.Boolean)) throw new InvalidDataException(row.Path + ".autoPick / useOnGain");
                if (format == DropFormat.Table && row["randomType"] != null) Require(row, "randomType");
                if (format == DropFormat.Dungeon && row["comment"] != null && row["comment"].Type != JTokenType.String)
                    throw new InvalidDataException(row.Path + ".comment");
                if (Children == null) continue;
                if (row[Children] is not JArray list) throw new InvalidDataException(row.Path + "." + Children);
                foreach (var child in list)
                {
                    if (child is not JObject obj) throw new InvalidDataException(child.Path);
                    if (format == DropFormat.Table)
                    {
                        Require(obj, "itemId", "weight");
                        if (obj["countRange"] is not JValue) throw new InvalidDataException(obj.Path + ".countRange");
                    }
                    else if (format == DropFormat.Energy) Require(obj, "ballId", "count");
                    else
                    {
                        RequireArray(obj, "items");
                        RequireArray(obj, "counts");
                        if (obj["probabilities"] != null) RequireArray(obj, "probabilities");
                        if (obj["mpDouble"] != null && obj["mpDouble"].Type != JTokenType.Boolean)
                            throw new InvalidDataException(obj.Path + ".mpDouble");
                        if (obj["comment"] != null && obj["comment"].Type != JTokenType.String)
                            throw new InvalidDataException(obj.Path + ".comment");
                    }
                }
            }
        }

        private static void Require(JObject row, params string[] fields)
        {
            foreach (var field in fields)
                if (row[field] is not JValue || !int.TryParse((string)row[field], out _))
                    throw new InvalidDataException(row.Path + "." + field);
        }

        private static void RequireArray(JObject row, string field)
        {
            if (row[field] is not JArray values || values.Any(value => value is not JValue || !int.TryParse((string)value, out _)))
                throw new InvalidDataException(row.Path + "." + field);
        }

        internal static bool ValidRange(string value)
        {
            bool Integer(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _);
            var bounds = value.Split(';');
            if (bounds.Length == 2) return Integer(bounds[0]) && Integer(bounds[1]) &&
                int.Parse(bounds[1], CultureInfo.InvariantCulture) >= int.Parse(bounds[0], CultureInfo.InvariantCulture) &&
                int.Parse(bounds[1], CultureInfo.InvariantCulture) < int.MaxValue;
            return Integer(value) || (value.Contains(".") && decimal.TryParse(value, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount) && amount <= int.MaxValue);
        }

        internal static JToken ParseField(string key, string value, JTokenType type)
        {
            if (key == "comment") return value;
            value = value.Trim();
            if (key is "index" or "type")
                return value.Length > 0 ? new JValue(value) : throw new InvalidDataException(key);
            if (key == "countRange")
            {
                if (!ValidRange(value)) throw new InvalidDataException(key);
                if (type == JTokenType.String) return value;
                if (type == JTokenType.Float && decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                    return number;
            }
            int Number(string input)
            {
                if (!int.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var num) ||
                    num == 0 && (key is "items" or "itemId" or "dropId" or "ballId" or "minLevel"))
                    throw new InvalidDataException(key);
                return num;
            }
            if (type == JTokenType.Array)
            {
                var values = value.Split(',', '，').Select(Number).ToArray();
                if (key == "counts" && (values.Length > 2 || values[0] > values.Last()))
                    throw new InvalidDataException(key);
                return new JArray(values);
            }
            var result = Number(value);
            return type == JTokenType.String ? new JValue(value) : new JValue(result);
        }

        internal void Replace(JObject row, JObject replacement)
        {
            if (JToken.DeepEquals(row, replacement)) return;
            var parent = (JArray)row.Parent;
            int index = parent.IndexOf(row);
            if (parent == Data)
            {
                if (Format == DropFormat.Table) CheckTable(replacement);
                if (Format == DropFormat.Dungeon)
                {
                    foreach (var child in replacement[Children])
                    {
                        if (child["probabilities"] is not JArray probability || child["counts"] is not JArray counts) continue;
                        if (counts.Count == 2 && probability.Count != (long)counts[1] - (long)counts[0] + 1)
                            throw new InvalidDataException(DropStudioLabels.InvalidDistribution);
                    }
                }
                bool changed = !JToken.DeepEquals(row[Key], replacement[Key]) ||
                    Levels && !JToken.DeepEquals(row["minLevel"], replacement["minLevel"]);
                if (changed && Data.Cast<JObject>().Any(other => other != row &&
                    (string)other[Key] == (string)replacement[Key] &&
                    (!Levels || (int)other["minLevel"] == (int)replacement["minLevel"])))
                    throw new InvalidDataException(DropStudioLabels.ConflictKey);
            }
            parent[index] = replacement;
            Remember(() => parent[index] = row);
        }

        // Same-file child references can recurse indefinitely on the server.
        private void CheckTable(JObject replacement)
        {
            var children = replacement[Children];
            if ((string)replacement["randomType"] == "0" && children.Sum(x => (long)x["weight"]) > int.MaxValue)
                throw new InvalidDataException("Σ weight > " + int.MaxValue);
            int id = (int)replacement[Key];
            var tables = Data.ToLookup(x => (int)x[Key]);
            var seen = new HashSet<int>();
            var queue = new Queue<int>(children.Select(child => (int)child["itemId"]));
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (current == id) throw new InvalidDataException(DropStudioLabels.CircularTable);
                if (!seen.Add(current)) continue;
                foreach (var nested in tables[current])
                    foreach (var entry in nested[Children]) queue.Enqueue((int)entry["itemId"]);
            }
        }

        internal void Insert(JArray parent, JObject row)
        {
            if (parent == Data && Levels && Data.Cast<JObject>().Any(other =>
                    (string)other[Key] == (string)row[Key] && (int)other["minLevel"] == (int)row["minLevel"]))
                throw new InvalidDataException(DropStudioLabels.ConflictKey);
            if (Format == DropFormat.Table && parent.Parent?.Parent is JObject table)
            {
                var clone = (JObject)table.DeepClone();
                ((JArray)clone[Children]).Add(row.DeepClone());
                CheckTable(clone);
            }
            parent.Add(row);
            Remember(() => parent.RemoveAt(parent.Count - 1));
        }

        internal void Remove(JObject row)
        {
            var parent = (JArray)row.Parent;
            int index = parent.IndexOf(row);
            parent.RemoveAt(index);
            Remember(() => parent.Insert(index, row));
        }

        private void Remember(Action revert)
        {
            undo.AddLast(revert);
            if (undo.Count <= 50) return;
            undo.RemoveFirst();
            trimmed = true;
        }

        internal void Undo()
        {
            if (!CanUndo) return;
            undo.Last.Value();
            undo.RemoveLast();
        }

        internal void Saved()
        {
            undo.Clear();
            trimmed = false;
        }
    }
}
