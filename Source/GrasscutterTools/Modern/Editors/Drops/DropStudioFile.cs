// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GrasscutterTools.Game.Drop;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    // Keep the source tokens alongside the fields exposed by the editor. Plug-ins may
    // attach their own metadata at either level (e.g. give, share).
    internal sealed class DropStudioFile
    {
        internal sealed class Entry
        {
            internal readonly JObject Token;
            internal readonly DropData Data;
            internal bool Give => (bool?)Token.GetValue("give", StringComparison.OrdinalIgnoreCase) == true;
            internal bool Share => (bool?)Token.GetValue("share", StringComparison.OrdinalIgnoreCase) == true;
            internal (DropData, bool, bool) Signature => (Data, Give, Share);

            public Entry(JObject token)
            {
                Token = token;
                Data = token.ToObject<DropData>();
                if (token.GetValue("itemId", StringComparison.OrdinalIgnoreCase) == null)
                    throw new InvalidDataException("itemId");
                foreach (var name in new[] { "give", "share" })
                    if (token.GetValue(name, StringComparison.OrdinalIgnoreCase) is JToken value &&
                        value.Type != JTokenType.Boolean && value.Type != JTokenType.Null)
                        throw new InvalidDataException(value.Path);
            }

            internal Entry WithValues(Entry values)
            {
                var result = (JObject)Token.DeepClone();
                foreach (var field in values.Token.Properties().Where(x =>
                    x.Name.ToLowerInvariant() is "itemid" or "mincount" or "maxcount" or "minweight" or "maxweight" or "give" or "share"))
                {
                    var old = result.GetValue(field.Name, StringComparison.OrdinalIgnoreCase);
                    if (old == null && field.Value.Type == JTokenType.Boolean && !(bool)field.Value) continue;
                    if (old == null) result[field.Name] = field.Value.DeepClone();
                    else if (!JToken.DeepEquals(old, field.Value)) old.Replace(field.Value.DeepClone());
                }
                return new Entry(result);
            }
        }

        private readonly Dictionary<int, JObject> monsters = new();
        private readonly Dictionary<int, List<Entry>> pools = new();
        private readonly LinkedList<Dictionary<int, List<Entry>>> history = new();
        private string original;
        private Encoding encoding = new UTF8Encoding(false, true);
        internal DropRules Rules { get; private set; }
        internal DropFormat Format => Rules?.Format ?? DropFormat.Legacy;
        internal IEnumerable<int> Ids => pools.Keys;
        private bool historyTrimmed;
        internal bool CanUndo => Rules?.CanUndo ?? history.Count > 0;
        internal bool Dirty => Rules?.Dirty ?? (historyTrimmed || CanUndo);
        internal int Count(int id) => pools.TryGetValue(id, out var list) ? list.Count : 0;

        internal static DropStudioFile Read(string path)
        {
            var result = new DropStudioFile();
            using (var input = new StreamReader(path, result.encoding, true))
            {
                result.original = input.ReadToEnd();
                result.encoding = input.CurrentEncoding;
            }
            using var reader = new JsonTextReader(new StringReader(result.original))
                { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal, MaxDepth = 96 };
            var data = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            while (reader.Read())
                if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException("Drop.json");
            var kind = data.Count > 0 ? DropRules.Detect(data[0] as JObject) : DropFormat.Legacy;
            if (kind != DropFormat.Legacy)
            {
                result.Rules = new DropRules(data, kind);
                return result;
            }
            if (data.Count > 0 && !data.OfType<JObject>().Any(row =>
                row.GetValue("dropDataList", StringComparison.OrdinalIgnoreCase) is JArray))
                throw new InvalidDataException(DropStudioLabels.UnknownFormat);
            foreach (JObject obj in data)
            {
                var id = (int?)obj.GetValue("monsterId", StringComparison.OrdinalIgnoreCase) ?? throw new InvalidDataException("monsterId");
                var drops = obj.GetValue("dropDataList", StringComparison.OrdinalIgnoreCase) ?? new JArray();
                if (drops is not JArray list) throw new InvalidDataException($"dropDataList · {id}");
                if (result.monsters.ContainsKey(id)) throw new InvalidDataException($"monsterId × 2 · {id}");
                result.monsters.Add(id, obj);
                result.pools.Add(id, list.Cast<JObject>().Select(x => new Entry(x)).ToList());
            }
            return result;
        }

        internal bool ExternallyChanged(string path)
        {
            if (original == null) return false;
            if (!File.Exists(path)) return true;
            using var input = new StreamReader(path, new UTF8Encoding(false, true), true);
            return original != input.ReadToEnd() || encoding.CodePage != input.CurrentEncoding.CodePage ||
                   !encoding.GetPreamble().SequenceEqual(input.CurrentEncoding.GetPreamble());
        }

        private JArray LegacyData()
        {
            var result = new JArray();
            foreach (var pair in pools)
            {
                var monster = monsters.TryGetValue(pair.Key, out var source)
                    ? (JObject)source.DeepClone() : new JObject { ["monsterId"] = pair.Key };
                var list = new JArray(pair.Value.Select(x => x.Token.DeepClone()));
                var target = monster.GetValue("dropDataList", StringComparison.OrdinalIgnoreCase);
                if (target == null && (source == null || list.Count > 0)) monster["dropDataList"] = list;
                else if (target == null) { result.Add(monster); continue; }
                else target.Replace(list);
                result.Add(monster);
            }
            return result;
        }

        internal void Write(string path)
        {
            string json = !Dirty && original != null ? original : (Rules?.Data ?? LegacyData()).ToString(Formatting.Indented);
            Core.Storage.AtomicFile.WriteText(path, json, encoding, path + ".bak");
            original = json;
            Rules?.Saved();
            history.Clear();
            historyTrimmed = false;
        }

        internal List<Entry> Common(int[] ids)
        {
            if (ids.Length == 0 || !pools.TryGetValue(ids[0], out var first)) return new();
            if (ids.Length == 1) return first.ToList();
            var shared = new HashSet<(DropData, bool, bool)>(first.Select(x => x.Signature));
            foreach (int id in ids.Skip(1))
            {
                if (shared.Count == 0 || !pools.TryGetValue(id, out var list)) return new();
                shared.IntersectWith(list.Select(x => x.Signature));
            }
            return first.Where(x => shared.Remove(x.Signature)).ToList();
        }

        // Rows are immutable. Save just the lists affected by a single bulk operation.
        private void Change(int[] ids, Action<List<Entry>> edit)
        {
            var before = new Dictionary<int, List<Entry>>();
            foreach (var id in ids)
            {
                pools.TryGetValue(id, out var current);
                before.Add(id, current);
                var list = current == null ? new List<Entry>() : new List<Entry>(current);
                edit(list);
                pools[id] = list;
            }
            history.AddLast(before);
            if (history.Count > 50)
            {
                history.RemoveFirst();
                historyTrimmed = true;
            }
        }

        internal void Upsert(int[] ids, IEnumerable<Entry> rows, Entry selected = null) => Change(ids, list =>
        {
            foreach (var row in rows)
            {
                int i;
                if (selected != null && selected.Data.ItemId == row.Data.ItemId)
                {
                    i = list.IndexOf(selected);
                    if (i < 0) i = list.FindIndex(x => x.Signature.Equals(selected.Signature));
                }
                else i = list.FindIndex(x => x.Data.ItemId == row.Data.ItemId);
                if (i < 0) list.Add(row);
                else list[i] = list[i].WithValues(row);
            }
        });

        internal void Remove(int[] ids, IEnumerable<Entry> rows) => Change(ids, list =>
        {
            foreach (var row in rows)
                if (!list.Remove(row)) list.Remove(list.FirstOrDefault(x => x.Signature.Equals(row.Signature)));
        });

        internal void Undo()
        {
            if (Rules != null) { Rules.Undo(); return; }
            if (!CanUndo) return;
            foreach (var pair in history.Last.Value)
                if (pair.Value == null) pools.Remove(pair.Key);
                else pools[pair.Key] = pair.Value;
            history.RemoveLast();
        }
    }
}
