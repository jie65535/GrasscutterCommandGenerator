// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Core.Storage
{
    /// <summary>Edit supported values in place without rewriting unrelated fields, secrets or comments.</summary>
    internal sealed class ServerConfiguration
    {
        internal const string Options = "server.game.gameOptions.";
        internal const string Join = "server.game.joinOptions.";
        internal const string Mail = Join + "welcomeMail.";
        internal const string Account = "server.game.serverAccount.";
        internal const string AutoCreate = "account.autoCreate";
        internal const string Attachments = Mail + "items";
        private static readonly Dictionary<string, JTokenType> Types = new()
        {
            [Options + "staminaUsage"] = JTokenType.Boolean,
            [Options + "energyUsage"] = JTokenType.Boolean,
            [Options + "resinOptions.resinUsage"] = JTokenType.Boolean,
            [Options + "resinOptions.cap"] = JTokenType.Integer,
            [Options + "resinOptions.rechargeTime"] = JTokenType.Integer,
            [AutoCreate] = JTokenType.Boolean,
            [Join + "welcomeMessage"] = JTokenType.String,
            [Mail + "title"] = JTokenType.String,
            [Mail + "sender"] = JTokenType.String,
            [Mail + "content"] = JTokenType.String,
            [Attachments] = JTokenType.Array,
            [Account + "nickName"] = JTokenType.String,
            [Account + "signature"] = JTokenType.String,
            [Account + "avatarId"] = JTokenType.Integer
        };

        private readonly string source;
        private readonly Encoding encoding;
        private readonly JObject original;
        private readonly Dictionary<string, JToken> edits = new();
        internal readonly string FileName;
        internal bool Dirty => edits.Count > 0;
        internal bool Supported => Types.Keys.Any(key => this[key] != null);

        internal ServerConfiguration(string file)
        {
            FileName = file;
            ServerDirectory.RequireLocal(file, false);
            using var input = File.OpenRead(file);
            if (input.Length > 1048576) throw new InvalidDataException();
            using var reader = new StreamReader(input, new UTF8Encoding(false, true), true);
            source = reader.ReadToEnd();
            encoding = reader.CurrentEncoding;
            original = Parse(source);
        }

        private static JObject Parse(string data)
        {
            using var reader = Reader(data);
            var json = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            while (reader.Read()) if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException();
            if (json["server"]?["game"] is not JObject) throw new InvalidDataException();
            return json;
        }

        private static JsonTextReader Reader(string data) => new(new StringReader(data))
            { DateParseHandling = DateParseHandling.None, MaxDepth = 64 };

        internal JToken this[string key]
        {
            get
            {
                if (edits.TryGetValue(key, out var edited)) return edited.DeepClone();
                var token = original.SelectToken(key);
                return Types.TryGetValue(key, out var type) && token?.Type == type ? token.DeepClone() : null;
            }
            set
            {
                if (!Types.TryGetValue(key, out var type) || value?.Type != type ||
                    original.SelectToken(key)?.Type != type) throw new InvalidDataException();
                if (JToken.DeepEquals(original.SelectToken(key), value)) { edits.Remove(key); return; }
                if (type == JTokenType.Integer && (int)value <= 0) throw new InvalidDataException();
                if (value is JArray items)
                    foreach (var item in items)
                        if (item is not JObject || !Positive(item["itemId"]) || !Positive(item["itemCount"]) ||
                            item["itemLevel"] != null && !Positive(item["itemLevel"])) throw new InvalidDataException();
                edits[key] = value.DeepClone();
            }
        }

        private static bool Positive(JToken value) => value?.Type == JTokenType.Integer && (int)value > 0;

        // JsonTextReader reports the position just after a property colon or the end of a value.
        // Splice only the changed values, then verify the entire result before writing.
        internal string Render()
        {
            var lines = new List<int> { 0 };
            for (int i = 0; i < source.Length; i++)
                if (source[i] == '\n' || source[i] == '\r' && (i + 1 == source.Length || source[i + 1] != '\n'))
                    lines.Add(i + 1);
            var result = new StringBuilder();
            using var reader = Reader(source);
            int Offset() => lines[reader.LineNumber - 1] + reader.LinePosition;
            int previous = 0;
            var expected = (JObject)original.DeepClone();
            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.PropertyName || !edits.TryGetValue(reader.Path, out var replacement)) continue;
                expected.SelectToken(reader.Path).Replace(replacement.DeepClone());
                int start = Offset();
                while (start < source.Length && char.IsWhiteSpace(source[start])) start++;
                if (!reader.Read() || reader.TokenType == JsonToken.Comment) throw new InvalidDataException();
                reader.Skip();
                result.Append(source, previous, start - previous).Append(replacement.ToString(Formatting.None));
                previous = Offset();
            }
            string next = result.Append(source, previous, source.Length - previous).ToString();
            if (!JToken.DeepEquals(Parse(next), expected) || encoding.GetByteCount(next) > 1048576) throw new InvalidDataException();
            return next;
        }

        internal bool Unchanged()
        {
            ServerDirectory.RequireLocal(FileName, false);
            if (new FileInfo(FileName).Length > 1048576) return false;
            using var input = new StreamReader(FileName, new UTF8Encoding(false, true), true);
            return input.ReadToEnd() == source && encoding.CodePage == input.CurrentEncoding.CodePage &&
                encoding.GetPreamble().SequenceEqual(input.CurrentEncoding.GetPreamble());
        }

        internal void Save()
        {
            if (!Dirty) return;
            string text = Render();
            if (!Unchanged()) throw new IOException();
            ServerFileHistory.Save(FileName, text, encoding);
        }

        internal void Restore() => ServerFileHistory.Restore(FileName, Unchanged, staged =>
        {
            if (!new ServerConfiguration(staged).Supported) throw new InvalidDataException();
        });
    }
}
