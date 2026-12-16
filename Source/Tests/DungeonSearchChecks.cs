// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunDungeonSearchChecks()
        {
            static void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Domain search " + message);
            }
            string[] DomainIds() => Results.Items.OfType<Entry>().Where(e => e.Kind == "Dungeon").Select(e => e.Id).ToArray();
            void FollowLink() => Parameters.Children.OfType<Button>()
                .Single(button => AutomationProperties.GetAutomationId(button) == "FindDomains")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            void SelectTab(string kind) => catalogTools.Children.OfType<UniformGrid>()
                .SelectMany(grid => grid.Children.OfType<Button>()).Single(button => (string)button.Tag == kind)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            string original = form.CommandText;
            int count = form.CommandQueue.Count;
            Search();
            string[] courtyard = { "5001", "5002", "5003", "5004", "5005", "5006" };
            string[] ascension = { "2008", "2012", "2014", "2016", "2017" };
            foreach (string term in new[] { "仲夏庭园", "仲夏庭園", "Июльские сады", "Midsummer Courtyard" })
            {
                Filter.Text = term;
                Check(DomainIds().SequenceEqual(courtyard) && selectedEntry?.Key == "Dungeon/5001"
                    && SelectionType.Text.Contains(DungeonNames.Label(5001)), term);
            }
            Check(Results.Items.OfType<Entry>().Where(e => e.Kind == "Dungeon").Select(e => e.Initial)
                .SequenceEqual(new[] { "I", "II", "III", "IV", "V", "VI" }), "show printed difficulties");
            var chosen = Results.Items.OfType<Entry>().Single(e => e.Key == "Dungeon/5004");
            OpenSelectedPage(chosen);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(category == nameof(PageScene) && sceneKind == "Dungeon" && selectedEntry == chosen &&
                DomainIds().SequenceEqual(courtyard) && sceneCoordinateAction == null, "retain entrance and selected stage");
            FollowLink();
            Check(DomainIds().SequenceEqual(ascension) && catalogObjective.Text.Length != 0, "ascension separately from artifacts");
            Filter.Text = "Domain 5004";
            Check(selectedEntry?.Key == "Dungeon/5004" && Generate.Content.ToString() == GameActions.EnterDomain, "typed domain ID");
            Check(form.CollectGenerated(MakeCommand).Single().StartsWith("/dungeon 5004"), "domain draft");

            Search();
            foreach (string term in new[] { "冒险等阶突破", "冒險等階突破·一", "Adventure Rank Ascension 1",
                "AR ascention 1 dungeon", "Возвышение ранга приключений I" })
            {
                Filter.Text = term;
                Check(DomainIds().SequenceEqual(ascension) && selectedEntry?.Kind == "Dungeon", "no guessed rank " + term);
            }
            Filter.Text = chosen.Name;
            Check(selectedEntry == chosen && Results.Items.OfType<Entry>().Any(e => e.Kind == "Scene" && e.Name == chosen.Name),
                "original stage name shows both entry types");
            Filter.Text = "20026";
            Check(Results.Items.OfType<Entry>().Any(e => e.Key == "Scene/20026"), "retain original scene ID");
            sceneKind = "Scene";
            catalogVisits.Remove(nameof(PageScene));
            form.SelectPage(form.Pages[nameof(PageScene)]);
            Filter.Text = "Midsummer Courtyard";
            Check(Results.Items.Count == 0 && sceneKind == "Scene", "never substitute domains for scenes");
            FollowLink();
            Check(sceneKind == "Dungeon" && DomainIds().SequenceEqual(courtyard), "discover domains from the scene tab");
            string prompt = TextField.GetHint(Filter);
            Filter.Text = chosen.Name;
            SelectTab("Scene");
            Check(TextField.GetHint(Filter) != prompt && selectedEntry?.Kind == "Scene" && selectedEntry.Name == chosen.Name,
                "a scene can share the exact stage name");
            FollowLink();
            Check(sceneKind == "Dungeon" && selectedEntry == chosen && Filter.Text == chosen.Name &&
                TextField.GetHint(Filter) == prompt, "explicit transition from scene to same-name stage");
            Filter.Text = "太山府";
            Check(DomainIds().Length == 12, "different entrance");
            Check(form.CommandText == original && form.CommandQueue.Count == count, "navigation never sends or queues");
            form.SelectPage(form.Home);
            sceneKind = "Scene";
            catalogVisits.Remove(nameof(PageScene));
            Console.WriteLine("Domain entrance and ascension search checks passed");
        }
    }
}
