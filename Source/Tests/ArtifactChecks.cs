// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunArtifactChecks()
        {
            var original = current;
            var page = (PageGiveArtifact)form.Pages[nameof(PageGiveArtifact)];
            var previous = page.ReadBuild();
            try
            {
                form.SelectPage(page);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                ((ArtifactStudio)EditorSlot.Content).CheckTargets();
            }
            finally
            {
                page.ApplyBuild(previous);
                form.SelectPage(original ?? form.Home);
            }
        }
    }

    internal partial class ArtifactStudio
    {
        internal void CheckTargets()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Artifact · " + name);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var regular = GameData.ArtifactSubAttribution.Ids.Where(id => id < 600000).ToArray();
            Check(regular.Length == 170 && regular.All(id => ArtifactRolls.Value(id) > 0), "standard tiers");
            Check(ArtifactRolls.Value(501204) == 3.89m && ArtifactRolls.Value(501024) == 298.75m &&
                ArtifactRolls.Value(961004) == null, "table precision and custom tiers");
            var rates = stats[Stat(501204)];
            var mixed = ArtifactRolls.Nearest(rates, 5, 6, 6.61m);
            Check(mixed.Sum == 6.61m && mixed.Rolls.Count == 2, "different rates");
            Check(ArtifactRolls.Nearest(rates, 5, 6, 90m).Sum == 23.34m, "six-roll limit");
            Check(ArtifactRolls.Nearest(rates, 4, 5, 90m).Sum == 15.55m, "four-star tiers");
            Check(!ArtifactRolls.TryTarget("-5", false, out _) && !ArtifactRolls.TryTarget("5%", false, out _), "invalid total");
            Check(ArtifactRolls.TryTarget("46,6 %", true, out var value) && value == 46.6m, "decimal comma");

            Click(PickSet);
            Filter.Text = "20002";
            Check(Options.Items.Count == 0 && NoItems.Visibility == Visibility.Visible, "excluded trial piece");
            Filter.Text = GameData.Artifacts[35544];
            Check(Options.Items.Cast<Choice>().Any(c => c.Id == 35544), "piece by name");
            Filter.Text = "35543";
            Check(((Choice)Options.SelectedItem).Id == 35544 && ((Choice)Options.SelectedItem).Note.Contains("35543 → 35544"),
                "canonical piece ID");
            AcceptChoice();
            Check(build.SetId == 35 && build.Slot == 4 && build.Stars == 5 && build.ItemId == 35544, "name to piece");
            Check(!((Button)Stars.Children[2]).IsEnabled, "missing rarity");
            build.Level = page.MaxLevel;
            build.MainId = 14001;
            build.Rolls.Clear();
            build.Rolls.Add(new ArtifactBuild.Roll { Id = 501222, Count = 2 });
            build.Rolls.Add(new ArtifactBuild.Roll { Id = 501204, Count = 1 });
            selectedStat = Stat(501224);
            ResetEdit();
            Render(false);
            Click(ToggleTarget);
            TargetValue.Text = "46.6%";
            Check(suggestion?.Sum == 46.62m && suggestion.Rolls.Single().Count == 6 &&
                TargetResult.Text.Contains("≈") && build.Rolls[0].Count == 2, "rounded suggestion without changing rolls");
            Click(ApplyTarget);
            Check(build.Rolls.Count == 2 && build.Rolls[0].Id == 501224 && build.Rolls[0].Count == 6 &&
                build.Rolls[1].Id == 501204 && page.ReadBuild().Rolls[0].Count == 6, "only selected stat replaced");
            build.Level = page.MinLevel;
            Click(ToggleTarget);
            TargetValue.Text = "46.6";
            Check(suggestion.Sum == 7.77m, "level zero cap");
            TargetValue.Text = "";
            Check(!ApplyTarget.IsEnabled, "empty target");
            Click(ToggleTarget);
            Count.Text = "1000";
            Click(AddRoll);
            Check(build.Rolls.Last().Count == 1000, "manual rolls remain unrestricted");
            Click(Clear);
            Check(!matching && !SubEditor.IsVisible, "random mode");
        }
    }
}
