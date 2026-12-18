// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private async Task RunFullQuestCatalogChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Full quest catalog · " + detail);
            }
            var page = (PageQuest)form.Pages[nameof(PageQuest)];
            T Find<T>(string name) where T : F.Control => (T)page.Controls.Find(name, true).Single();
            var classicFilter = Find<F.TextBox>("TxtQuestFilter");
            var classicList = Find<F.ListBox>("ListQuest");
            var classicFlags = new[] { "HIDDEN", "UNRELEASED", "TEST" }
                .Select(key => Find<F.CheckBox>("ChkQuestFilter" + key)).ToArray();
            var auto = Find<F.CheckBox>("ChkAddAndFinishQuest");
            var previousAuto = auto.Checked;
            var previousFlags = classicFlags.Select(flag => flag.Checked).ToArray();
            var previousFilter = classicFilter.Text;
            var previousAllowed = allowedQuests.ToArray();
            var previousPage = current;
            var draft = form.CommandText;
            var queue = form.CommandQueue.ToArray();
            var expected = Enumerable.Range(703301, 61).Concat(Enumerable.Range(703401, 26)).ToArray();
            var markers = new[] { "$HIDDEN", "$UNRELEASED", "(test)" };
            var visible = expected.Where(id => !markers.Any(GameData.Quests[id].Contains)).ToArray();
            try
            {
                auto.Checked = false;
                form.SelectPage(page);
                scope = 0;
                subgroup = null;
                allowedQuests.Clear();
                Filter.Text = "致无垢的黎明";
                FilterResults();
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                Check(visible.Length > 0 && visible.Length < 87 && Results.Items.Cast<Entry>()
                    .Select(row => int.Parse(row.Id)).OrderBy(id => id).SequenceEqual(visible),
                    "modern chapter search respects default hidden/test filters");
                allowedQuests.UnionWith(markers);
                FilterResults();
                Check(Results.Items.Cast<Entry>().Select(row => int.Parse(row.Id)).OrderBy(id => id).SequenceEqual(expected),
                    "modern chapter search returns all 87 source IDs when included");
                foreach (var query in new[] { "临别赠礼", "终末渐近", "返回至冬堡", "703301", "她所眷爱的世界" })
                {
                    Filter.Text = query;
                    Check(Results.Items.Count > 0 && Results.Items.Cast<Entry>().All(row => row.Name.Contains(query) || row.Id.Contains(query)),
                        "modern search by chapter, main title, short objective and ID: " + query);
                }
                Filter.Text = "703301";
                Check(selectedEntry?.Id == "703301" && selectedEntry.Objective == "返回至冬堡", "real executable subId and objective");
                foreach (var flag in classicFlags) flag.Checked = false;
                classicFilter.Text = "致无垢的黎明";
                Check(classicList.Items.Cast<string>().Select(ItemMap.ToId).OrderBy(id => id).SequenceEqual(visible),
                    "classic chapter search and default filters");
                foreach (var flag in classicFlags) flag.Checked = true;
                Check(classicList.Items.Cast<string>().Select(ItemMap.ToId).OrderBy(id => id).SequenceEqual(expected),
                    "classic chapter search includes all 87 source IDs");
                classicFilter.Text = "返回至冬堡";
                Check(classicList.Items.Cast<string>().Any(line => ItemMap.ToId(line) == 703301), "classic objective search");
                classicFilter.Text = "703301";
                Check(classicList.Items.Count == 1 && ItemMap.ToId(classicList.Items[0].ToString()) == 703301,
                    "classic exact ID search");
                Search();
                Filter.Text = "致无垢的黎明";
                Check(Results.Items.Cast<Entry>().Where(row => row.Page is PageQuest)
                    .Select(row => int.Parse(row.Id)).OrderBy(id => id).SequenceEqual(visible),
                    "global chapter search respects hidden filters");
                Check(form.CommandText == draft && form.CommandQueue.SequenceEqual(queue),
                    "search and filtering leave the draft and queue unchanged");
            }
            finally
            {
                for (int i = 0; i < classicFlags.Length; ++i) classicFlags[i].Checked = previousFlags[i];
                classicFilter.Text = previousFilter;
                auto.Checked = previousAuto;
                allowedQuests.Clear();
                allowedQuests.UnionWith(previousAllowed);
                Filter.Clear();
                form.SelectPage(previousPage ?? form.Home);
            }
        }
    }
}
