// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Shop;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Core.Storage
{
    // Both editors commit the new collection only after every row has been validated.
    internal sealed class ShopImport
    {
        internal readonly Dictionary<int, List<ShopInfo>> Stores = new();
        internal readonly Dictionary<int, JObject> Originals = new();
        internal bool Imported { get; private set; }

        private List<ShopInfo> Get(int id)
        {
            if (!Stores.TryGetValue(id, out var store)) Stores.Add(id, store = new List<ShopInfo>());
            return store;
        }

        internal static ShopImport Parse(string path, string source)
        {
            var doc = new ShopImport();
            if (!source.TrimStart().StartsWith("[", StringComparison.Ordinal))
            {
                doc.Imported = true;
                doc.ReadTsv(source);
                return doc;
            }

            using var reader = new JsonTextReader(new StringReader(source)) { DateParseHandling = DateParseHandling.None };
            var rows = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            while (reader.Read())
                if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException(path);
            doc.Imported = rows.Count > 0 && rows[0]["shopType"] != null;
            foreach (JObject row in rows)
            {
                if (doc.Imported)
                {
                    if (row["shopType"] == null || row["itemId"] == null || row["goodsId"] == null)
                        throw new InvalidDataException("ShopGoodsExcelConfigData.json");
                    var data = row.ToObject<ShopGoodsData>();
                    data.CostItems ??= new List<ItemParamData>();
                    if (row["costMcoin"] != null) data.CostMcion = (int)row["costMcoin"];
                    var info = new ShopInfo(data);
                    if (data.BeginTime.HasValue) info.BeginTime = Seconds(data.BeginTime.Value);
                    if (data.EndTime.HasValue) info.EndTime = Seconds(data.EndTime.Value);
                    doc.Get(data.ShopType).Add(info);
                }
                else
                {
                    if (row["shopId"] == null || row["items"] is not JArray products)
                        throw new InvalidDataException("Shop.json");
                    int id = (int)row["shopId"];
                    var store = new List<ShopInfo>();
                    doc.Stores.Add(id, store);
                    doc.Originals.Add(id, row);
                    foreach (JObject product in products)
                    {
                        if (product["goodsItem"] is not JObject) throw new InvalidDataException("goodsItem");
                        store.Add(product.ToObject<ShopInfo>());
                    }
                }
            }
            return doc;
        }

        private static int Seconds(DateTime date) => checked((int)new DateTimeOffset(date).ToUnixTimeSeconds());

        private void ReadTsv(string source)
        {
            using var input = new StringReader(source);
            input.ReadLine();
            while (input.ReadLine() is string line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var cells = line.Split('\t');
                if (cells.Length < 31) throw new InvalidDataException("ShopGoodsData.txt");
                int Number(int i) => int.TryParse(cells[i], out int n) ? n : 0;
                int Time(int i) => Seconds(DateTime.TryParse(cells[i], CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date) ? date : DateTime.Parse(cells[i], CultureInfo.CurrentCulture));
                var data = new ShopInfo
                {
                    GoodsId = int.Parse(cells[0]),
                    GoodsItem = new ItemParamData(int.Parse(cells[2]), int.Parse(cells[4])),
                    HCoin = Number(5), SCoin = Number(6), MCoin = Number(7),
                    CostItemList = new List<ItemParamData>(),
                    BuyLimit = Number(16), RefreshType = (ShopRefreshType)Number(17), ShopRefreshParam = Number(18),
                    MinLevel = Number(29), MaxLevel = Number(30),
                    BeginTime = Time(20), EndTime = Time(21)
                };
                for (int i = 8; i < 16; i += 2)
                    if (Number(i) != 0) data.CostItemList.Add(new ItemParamData(Number(i), Number(i + 1)));
                Get(int.Parse(cells[1])).Add(data);
            }
            if (Stores.Count == 0) throw new InvalidDataException("ShopGoodsData.txt");
        }
    }
}
