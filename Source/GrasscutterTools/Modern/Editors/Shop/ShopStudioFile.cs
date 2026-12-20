// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using GrasscutterTools.Game;
using GrasscutterTools.Game.Shop;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class ShopStudio
    {
        private sealed class Store
        {
            public int Id { get; }
            public string Name => GameData.ShopType[Id] is var name && name != ItemMap.EmptyName ? name : UiText.Editors.CustomShop;
            public List<Product> Products { get; } = new();
            public string Total => Products.Count == 0 ? "" : Products.Count.ToString();
            public JObject Original { get; }

            public Store(int id, JObject original = null)
            {
                Id = id;
                Original = original;
            }
        }

        private sealed class Product
        {
            public ShopInfo Data { get; }
            public string Name => StudioItems.Name(Data.GoodsItem.Id) is var name && name != ItemMap.EmptyName ? name : "ID " + Data.GoodsItem.Id;
            public string IconKey => StudioItems.IconKey(Data.GoodsItem.Id);
            public string Amount => "× " + Data.GoodsItem.Count;
            public JObject Original { get; }

            public Product(ShopInfo data, JObject original = null)
            {
                Data = data;
                Original = original;
            }
        }

        private sealed class Document
        {
            public string Path;
            public bool Imported;
            public string Source;
            public readonly Dictionary<int, Store> Stores = new();

            public Store Get(int id)
            {
                if (!Stores.TryGetValue(id, out var store)) Stores.Add(id, store = new Store(id));
                return store;
            }

            public static Document Read(string path)
            {
                var doc = new Document { Path = path, Source = File.ReadAllText(path) };
                var data = Core.Storage.ShopImport.Parse(path, doc.Source);
                doc.Imported = data.Imported;
                foreach (var pair in data.Stores)
                {
                    data.Originals.TryGetValue(pair.Key, out var original);
                    var store = new Store(pair.Key, original);
                    for (int i = 0; i < pair.Value.Count; i++)
                        store.Products.Add(new Product(pair.Value[i], (JObject)original?["items"]?[i]));
                    doc.Stores.Add(pair.Key, store);
                }
                return doc;
            }

            // Keep the original JSON for every untouched product, including server extension fields.
            public string Serialize()
            {
                var rows = new JArray();
                foreach (var store in Stores.Values)
                {
                    if (store.Products.Count == 0 && store.Original == null) continue;
                    var row = new JObject();
                    if (store.Original == null) row["shopId"] = store.Id;
                    else
                        foreach (var property in store.Original.Properties())
                            if (property.Name != "items") row.Add(property.Name, property.Value);
                    row["items"] = new JArray(store.Products.Select(p => p.Original ?? JObject.FromObject(p.Data)));
                    rows.Add(row);
                }
                return rows.ToString(Formatting.Indented);
            }

            public void Write(string path)
            {
                var text = Serialize();
                Core.Storage.ServerFileHistory.Save(path, text);
                Path = path;
                Source = text;
                Imported = false;
            }
        }
    }
}
