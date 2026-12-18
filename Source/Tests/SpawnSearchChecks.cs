// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunSpawnSearchChecks()
        {
            static void Check(bool ok, string test)
            {
                if (!ok) throw new InvalidOperationException("Spawn search " + test);
            }

            string previous = form.CommandText;
            int queued = form.CommandQueue.Count;
            const string draft = "/give 201 x19";
            try
            {
                Search();
                DockBar.Command.Text = draft;
                Filter.Text = GameData.Monsters[20010101];
                Check(selectedEntry is Feature && selectedEntry.Name.Contains("20010101") &&
                    !Generate.IsVisible, "exact creature before partial item match");
                Filter.Text = "Slime_Grass_02_Simplified";
                Check(!Results.Items.OfType<Feature>().Any(), "ignore partial internal names");
                Filter.Text = "slime_grass_02_simplifiedai";
                Check(selectedEntry is Feature && selectedEntry.Name.Contains("20010102"), "complete internal alias");
                Check(HasSpawnAlias("Slime_Grass_02_SimplifiedAI - Dendro Slime", "slime_grass_02_simplifiedai") &&
                    !HasSpawnAlias("Slime_Grass_02_SimplifiedAI - Dendro Slime", "Slime_Grass_02") &&
                    !HasSpawnAlias("Dendro Slime - variant", "Dendro Slime"),
                    "localized metadata keeps complete internal aliases without accepting ordinary prefixes");
                Filter.Text = "SceneObj_Beyond_Test";
                var variants = Results.Items.OfType<Feature>().ToArray();
                Check(variants.Length == 2 && variants[0].Name.Contains("80000000") &&
                    variants[1].Name.Contains("80000001"), "bounded source order");

                Filter.Text = "373309";
                Check(selectedEntry?.Key == "Item/373309", "inventory ID still opens item");
                Filter.Text = "1002";
                Check(selectedEntry is not Feature && selectedEntry?.Id == "1002", "real game ID priority");
                var exact = new Entry(this, form.Pages[nameof(PageGiveItem)], "Item", GameData.Gadgets[77204021], "373309", null);
                var matches = new List<Entry> { exact };
                AddSpawnMatches(matches, exact.Name);
                Check(matches.Count > 1 && matches[0] == exact && matches[1] is Feature, "literal item name stays first");

                Filter.Text = "ID: #７７２０４０２１";
                Check(selectedEntry is Feature && selectedEntry.Name.Contains("77204021"), "normalized object ID");
                ((Feature)selectedEntry).Open();
                await Task.Yield();
                Check(current is PageSpawn page && page.ResourceList.Items.Count == 1 &&
                    page.ResourceList.SelectedIndex < 0 && page.ResourceList.Items[0].ToString().StartsWith("77204021:") &&
                    form.CommandText == draft && form.CommandQueue.Count == queued, "open only locates the target");
                form.NavigateTo<PageGiveItem>();
                Filter.Text = "77204021";
                Check(!Results.Items.OfType<Feature>().Any(), "feature limited to global scope");
                Console.WriteLine("Spawn search checks passed");
            }
            finally
            {
                DockBar.Command.Text = previous;
                form.SelectPage(form.Home);
            }
        }
    }
}
