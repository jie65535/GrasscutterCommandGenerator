// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    // Both editors use the same import path. Only the document being opened is
    // changed, so cancelling any price choice leaves the current banners intact.
    internal static class GachaDocument
    {
        internal static JArray Read(string text, Func<string, bool?> useServerPrice)
        {
            using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
            var data = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            while (reader.Read())
                if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException("Banners.json");

            for (int index = 0; index < data.Count; index++)
            {
                if (data[index] is not JObject row) throw new InvalidDataException($"Banners.json [{index}]");
                if (!ReadPrice(row, index, false, useServerPrice) || !ReadPrice(row, index, true, useServerPrice))
                    return null;
            }
            return data;
        }

        private static bool ReadPrice(JObject row, int index, bool ten, Func<string, bool?> useServerPrice)
        {
            string key = ten ? "costItemAmount10" : "costItemAmount";
            string old = ten ? "coseItemAmount10" : "coseItemAmount";
            if (row[key] == null && row[old] == null) return true;
            int Amount(string name)
            {
                var token = row[name];
                if (token.Type is JTokenType.Integer or JTokenType.String &&
                    int.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0)
                    return n;
                throw new InvalidDataException($"Banners.json [{index}] · {name}  (0 – {int.MaxValue})");
            }

            int price = Amount(row[key] == null ? old : key);
            if (row[old] != null && row[key] != null)
            {
                int previous = Amount(old);
                if (price != previous)
                {
                    string title = ten ? UiText.Wishes.TenWishes
                        : UiText.Wishes.OneWish;
                    string question = UiText.Wishes.TwoPricesFoundKeepTheStandardValue(price, previous);
                    var choice = useServerPrice($"#{index + 1}   ·   {row["gachaType"]} / {row["scheduleId"]}   ·   {title}\n\n{question}");
                    if (choice == null) return false;
                    if (!choice.Value) price = previous;
                }
            }
            row[key] = price;
            row.Remove(old);
            return true;
        }
    }
}
