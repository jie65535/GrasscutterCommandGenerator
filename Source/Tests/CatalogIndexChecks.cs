// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GrasscutterTools.Core.Search;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunCatalogIndexChecks()
        {
            var item = new CatalogDocument("Item", "Ayaka", "1002");
            var avatar = new CatalogDocument("Avatar", "Ayaka", "1002");
            var currency = new CatalogDocument("Item", "Fate", "223");
            var scene = new CatalogDocument("Scene", "Courtyard", "3");
            var domain = new CatalogDocument("Dungeon", "Courtyard", "3", "entrance");
            var stage = new CatalogDocument("Dungeon", "Stage II", "30", "entrance");
            var source = new[] { item, avatar, scene, domain, stage, currency };
            var index = CatalogIndex.Basic;
            void Expect(string query, params CatalogDocument[] expected)
            {
                if (!index.Find(source, row => row, query, true).SequenceEqual(expected))
                    throw new InvalidOperationException("Search order " + query);
            }

            Expect("1002", avatar, item);
            Expect("3", scene, domain, stage, currency);
            Expect("粉球", currency);
            Expect("Courtyard", domain, scene);
            Expect("sllh");
            if (!index.Find(source, row => row, "Midsummer", false, new HashSet<string> { "entrance" })
                .SequenceEqual(new[] { domain, stage }))
                throw new InvalidOperationException("Domain group");

            const string sounds = "shen 神\nli 里\nling 绫\nhua 华";
            using var reader = new StringReader(sounds);
            index = CatalogIndex.Build(source, reader, row => ("神里绫华", "Kamisato Ayaka"), CancellationToken.None);
            Expect("sllh", avatar);
            Expect("linghua", avatar);
            Expect("神里绫华", avatar);
            Expect("kamisato", avatar);
            Expect("Ayaka", avatar, item);

            using var cancellation = new CancellationTokenSource();
            try
            {
                using var empty = new StringReader("");
                CatalogIndex.Build(source, empty, row =>
                {
                    cancellation.Cancel();
                    return default;
                }, cancellation.Token);
                throw new InvalidOperationException("A canceled index was published");
            }
            catch (OperationCanceledException ex) when (ex.CancellationToken == cancellation.Token) { }

            PrepareCatalog();
            await searchIndexReady;
            if (searchIndex == CatalogIndex.Basic ||
                searchIndex.Find(entries, entry => entry.Document, "sllh", true).FirstOrDefault()?.Key != "Avatar/1002")
                throw new InvalidOperationException("Bundled search data");
        }
    }
}
