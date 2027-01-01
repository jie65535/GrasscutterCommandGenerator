// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void CheckShenArtifactEditor()
        {
            CheckShenArtifactMainIds();
            CheckShenArtifactFit();
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var oldDraft = BasicArtifactDraft;
            var piece = new ArtifactBuild
            {
                SetId = 20, Slot = 4, Stars = 5, Level = 20, MainId = 14001,
                Rolls =
                {
                    new ArtifactBuild.Roll { Id = 501224, Count = 5 },
                    new ArtifactBuild.Roll { Id = 501223, Count = 1 },
                    new ArtifactBuild.Roll { Id = 501034, Count = 1 },
                    new ArtifactBuild.Roll { Id = 501094, Count = 1 },
                    new ArtifactBuild.Roll { Id = 501234, Count = 1 }
                }
            };
            string expected = $"artifact give @{ShenUid} 20544 14001 " +
                "501224 501034 501094 501234 501224 501224 501224 501224 501223 lv=20";
            ShenCheck(ShenArtifacts.Artifact(piece, ShenUid, out var error) == expected && error == null &&
                piece.Rolls[0].Count == 5 && piece.Rolls[1].Id == 501223, "four groups before upgrades without mutating the build");
            ShenCheck(ShenArtifacts.Artifact(piece, 0, out error) == null && !string.IsNullOrWhiteSpace(error), "missing UID");

            void Reject(System.Action<ArtifactBuild> change, string why)
            {
                var invalid = piece.Copy();
                change(invalid);
                ShenCheck(ShenArtifacts.Artifact(invalid, ShenUid, out var message) == null &&
                    !string.IsNullOrWhiteSpace(message), "reject " + why);
            }
            Reject(p => p.SourceId = 20542, "unknown initial roll variant");
            Reject(p => p.SourceId = 20524, "piece from a different slot");
            Reject(p => p.Level = 21, "excessive level");
            Reject(p => p.MainId = 0, "missing main stat");
            Reject(p => p.MainId = 10010, "main stat without level data");
            Reject(p => p.Rolls[2].Id = 401034, "wrong affix depot");
            Reject(p => p.Rolls[2].Id = 961004, "custom affix");
            Reject(p => p.Rolls[1].Id = 501204, "fifth group");
            Reject(p => p.Rolls[0].Count = 0, "zero rolls");
            Reject(p => p.Rolls[0].Count = int.MaxValue, "oversized count");
            Reject(p => p.Rolls.Clear(), "missing all rolls on a max-level piece");
            Reject(p => p.Rolls[0].Count = 10, "fourteen rolls");

            Reject(p => p.MainId = 30960, "wrong slot at +20");
            Reject(p => p.Rolls[2].Id = 501024, "matching main and substat at +20");
            Reject(p => p.Rolls[0].Count--, "missing roll at +20");
            Reject(p => p.Rolls[0].Count++, "extra roll at +20");

            // An unfinished piece must still survive ordinary future upgrades.
            piece.Level = 19;
            piece.Rolls[0].Count--;
            ShenCheck(ShenArtifacts.Artifact(piece, ShenUid, out error) != null, "ordinary +19 baseline");
            Reject(p => p.MainId = 12001, "unfinished cross-slot main");
            Reject(p => p.MainId = 10002, "HP percentage cannot replace flat HP");
            Reject(p => { p.MainId = 15001; p.Rolls[2].Id = 501024; }, "flat HP conflict after mapping the flower stat");
            Reject(p => p.Rolls[2].Id = 501024, "flat HP matching the flower main stat");
            Reject(p => p.Rolls[2].Id = 501221, "missing fourth group");
            Reject(p => p.SourceId = 20543, "too many rolls for the lower starting count");
            Reject(p => p.Rolls[0].Count--, "missing roll");
            piece.Level = 20;
            piece.Rolls[0].Count++;

            var lower = piece.Copy();
            lower.SourceId = 20543;
            lower.Level = 3;
            lower.Rolls[0].Count = 1;
            lower.Rolls.RemoveAt(1);
            lower.Rolls.RemoveAt(3);
            ShenCheck(ShenArtifacts.Artifact(lower, ShenUid, out error) ==
                $"artifact give @{ShenUid} 20543 14001 501224 501034 501094 lv=3",
                "lower starting count and exact item ID before the first upgrade");
            lower.Level++;
            ShenCheck(ShenArtifacts.Artifact(lower, ShenUid, out error) == null &&
                error == UiText.Catalog.ArtifactRollBudget(3, 1, 4, 3), "first upgrade is at displayed +4");

            var empty = new ArtifactBuild { SetId = 51, Slot = 1, Stars = 1, MainId = 15008, SourceId = 51110 };
            ShenCheck(ShenArtifacts.Artifact(empty, ShenUid, out error) == $"artifact give @{ShenUid} 51110 15008 lv=0",
                "omit sub for zero starting rolls");
            empty.Level = 5;
            ShenCheck(ShenArtifacts.Artifact(empty, ShenUid, out error) == null &&
                error == UiText.Catalog.ArtifactLevelRange(1, 4), "one-star cap");

            try
            {
                BasicArtifactDraft = piece.Copy();
                form.NavigateTo<PageGiveArtifact>();
                var editor = (ArtifactStudio)EditorSlot.Content;
                var page = (PageGiveArtifact)current;
                var original = page.ReadBuild();
                ShenCheck(editor.PickInitial.Visibility == Visibility.Visible && editor.Generate.IsEnabled &&
                    editor.PickMain.Visibility == Visibility.Visible, "exact artifact controls");
                Click(editor.Generate);
                ShenCheck(form.CommandText == expected, "prepare exact artifact for current UID");
                editor.Level.Text = "21";
                ShenCheck(!editor.Generate.IsEnabled && editor.BasicNotice.Text == UiText.Catalog.ArtifactLevelRange(5, 20),
                    "typed level cannot fall back to a legal value");
                editor.Level.Text = "20";
                Click(editor.LevelMinus);
                ShenCheck(BasicArtifactDraft.Level == 19 && page.ReadBuild().Level == original.Level &&
                    !editor.Generate.IsEnabled && editor.BasicNotice.Text == UiText.Catalog.ArtifactRollBudget(4, 4, 8, 9) &&
                    form.CommandText == expected, "draft changes cannot publish invalid stats");
                editor.RandomArtifact.IsChecked = true;
                Click(editor.Generate);
                ShenCheck(form.CommandText == $"give @{ShenUid} 20544 1" && BasicArtifactDraft.Level == 19,
                    "explicit random grant preserves exact draft");
                editor.RandomArtifact.IsChecked = false;
                Click(editor.MaxLevel);
                Click(editor.Generate);
                ShenCheck(form.CommandText == expected, "restoring exact stats restores the original preview");
                editor.CheckShenRollControls(ShenCheck);
                ShenCheck(form.CommandText == expected && page.ReadBuild().Level == original.Level,
                    "editing the finished piece does not publish or overwrite a classic build");
            }
            finally
            {
                form.NavigateTo<PageOpenCommand>();
                BasicArtifactDraft = oldDraft;
            }
        }

        private static void CheckShenArtifactFit()
        {
            var source = new ArtifactBuild
            {
                SetId = 20, Slot = 4, Stars = 5, Level = 20, MainId = 14001, SourceId = 20544,
                Rolls = new()
                {
                    new() { Id = 501204, Count = 2 }, new() { Id = 501224, Count = 2 },
                    new() { Id = 501064, Count = 2 }, new() { Id = 501234, Count = 1 }
                }
            };
            var fit = ShenArtifacts.ForLoadout(source, 12345);
            // At eight rolls, 3 × 2.72% is closer to 2 × 3.89% in roll units
            // than changing the ATK% or damage rolls. A ninth roll only adds error.
            ShenCheck(fit.ItemId == 20543 && fit.Rolls.Single(r => r.Id == 501201).Count == 3 &&
                fit.Rolls.Single(r => r.Id == 501224).Count == 2 && fit.Rolls.Single(r => r.Id == 501064).Count == 2 &&
                fit.Rolls.Single(r => r.Id == 501234).Count == 1, "compare tier sums across all initial counts");
            ShenCheck(source.ItemId == 20544 && source.Rolls[0].Count == 2 && ShenArtifacts.ForLoadout(fit, 12345) == fit,
                "fitting is stable and leaves the requested item intact");

            source.Rolls[0].Count = source.Rolls[2].Count = 1;
            source.Rolls[1].Count = 4;
            fit = ShenArtifacts.ForLoadout(source, 12345);
            ShenCheck(fit.ItemId == 20543 && fit.Rolls.Where(r => r.Id / 10 == 50122)
                .Sum(r => ArtifactRolls.Value(r.Id).Value * r.Count) == 31.08m &&
                LoadoutStats.Changes(source, fit) == UiText.Builds.ShenFitSameTotal, "mixed tiers can preserve exact totals");

            source.Rolls[0].Id = 501024;
            source.Rolls[1].Count = 6;
            fit = ShenArtifacts.ForLoadout(source, 12345);
            ShenCheck(fit.Rolls.Any(r => r.Id == 501034 && r.Count == 1) && fit.Rolls.All(r => r.Id != 501024),
                "same-property conflict uses its percentage counterpart");
            source.MainId = 13007;
            ShenCheck(ShenArtifacts.ForLoadout(source, 12345) == source && ShenArtifacts.Validate(source, 12345) != null,
                "cannot infer an unrelated main stat");
        }

        private void CheckShenArtifactMainIds()
        {
            void Check(int slot, int expected, params int[] aliases)
            {
                int item = 51100 + slot * 10;
                foreach (int id in aliases)
                {
                    var piece = new ArtifactBuild { SetId = 51, Stars = 1, Slot = slot, SourceId = item, MainId = id };
                    string line = ShenArtifacts.Artifact(piece, ShenUid, out var error);
                    bool valid = expected > 0
                        ? line == $"artifact give @{ShenUid} {item} {expected} lv=0" && error == null
                        : line == null && error == UiText.Catalog.ArtifactChooseMain;
                    ShenCheck(valid && piece.MainId == id, $"slot {slot}, main {id} maps to {expected} without changing the build");
                }
            }

            Check(4, 14001, 10001, 13001, 15001);
            Check(2, 12001, 10003, 13003, 15003);
            Check(5, 10007, 10960);
            Check(3, 13007, 30960);
            Check(3, 13008, 30950);
            Check(3, 13009, 30940);
            for (int i = 0; i < 8; i++) Check(1, 15008 + i, 50960 - 10 * i);
            foreach (int slot in new[] { 1, 3, 5 })
            {
                int depot = slot == 1 ? 15000 : slot == 3 ? 13000 : 10000;
                Check(slot, depot + 2, 10002, 13002, 15002, 10980, 30980, 50980);
                Check(slot, depot + 4, 10004, 13004, 15004, 10990, 30990, 50990);
                Check(slot, depot + 6, 10006, 13006, 15006, 10970, 30970, 50970);
                Check(slot, slot == 1 ? 15007 : slot == 3 ? 13010 : 10008, 10008, 13010, 15007, 10950, 30930, 50880);
            }
            Check(1, 0, 13007, 10001, 10009);
            Check(2, 0, 10004);
            Check(3, 0, 15005, 50940);
            Check(4, 0, 10002, 10003, 10008, 501024);
            Check(5, 0, 30960, 50890);
        }

        private void CheckShenGrantPages()
        {
            form.NavigateTo<PageAvatar>();
            Filter.Text = "1002";
            Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Avatar/1002");
            ShenCheck(!fields.ContainsKey("Skill") && Parameters.Children.OfType<Button>()
                .Any(button => Equals(button.Content, UiText.Catalog.CharacterLoadouts)),
                "basic loadouts reachable without offering talent levels");

            form.NavigateTo<PageGiveWeapon>();
            Filter.Text = "11509";
            Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Weapon/11509");
            ShenCheck(fields.Count == 1 && fields.ContainsKey("Amount") &&
                actionGuidance.Text == UiText.Catalog.InitialLevelAndRefinement, "base weapon only");
            fields["Amount"].Input.Text = "2";
            MakeCommand();
            ShenCheck(form.CommandText == $"give @{ShenUid} 11509 2",
                "weapon preview has no upgrade parameters");

            var oldDraft = BasicArtifactDraft;
            try
            {
                form.NavigateTo<PageGiveArtifact>();
                var editor = (ArtifactStudio)EditorSlot.Content;
                var page = (PageGiveArtifact)current;
                var original = page.ReadBuild();
                ShenCheck(editor.LevelControls.Visibility == Visibility.Collapsed &&
                    editor.PickMain.Visibility == Visibility.Collapsed &&
                    editor.BasicNotice.Visibility == Visibility.Visible && editor.Enhancement.Text == "+0",
                    "basic artifact shows what the server will actually deliver");
                var previous = form.CommandText;
                editor.EditPreset.IsChecked = true;
                bool lower = editor.Level.Text != page.MinLevel.ToString();
                (lower ? editor.LevelMinus : editor.LevelPlus).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(BasicArtifactDraft != null && page.ReadBuild().Level == original.Level &&
                    form.CommandText == previous, "local edits leave the classic build and preview untouched");
                editor.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShenCheck(form.CommandText == $"give @{ShenUid} {BasicArtifactDraft.ItemId} 1",
                    "local artifact levels and stats stay out of the native command");
            }
            finally { BasicArtifactDraft = oldDraft; }
        }
    }

    internal partial class ArtifactStudio
    {
        internal void CheckShenRollControls(System.Action<bool, string> check)
        {
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var options = PrimaryOptions().Select(it => it.Id).ToArray();
            check(options.SequenceEqual(new[] { 14001 }), "flower has only flat HP");
            check(!StatOptions().Any(it => it.Id / 10 % 100 == 2), "no duplicate main stat");
            check(!AddRoll.IsEnabled && !CountPlus.IsEnabled, "full roll budget");
            var original = build.Rolls.Select(r => (r.Id, r.Count)).ToArray();
            Click(LevelMinus);
            check(!Generate.IsEnabled && original.SequenceEqual(build.Rolls.Select(r => (r.Id, r.Count))),
                "level changes keep the original rolls for correction");
            Click(MaxLevel);
            check(Generate.IsEnabled, "max restores the roll budget");
            Click((Button)Stars.Children[3]);
            Click(MaxLevel);
            check(build.Level == 16 && !Generate.IsEnabled && StatOptions().All(it => it.Id / 100000 == 4) &&
                original.SequenceEqual(build.Rolls.Select(r => (r.Id, r.Count))), "new rarity keeps existing tiers and offers only its own");
            Click((Button)Stars.Children[4]);
            Click(MaxLevel);
            check(Generate.IsEnabled && build.Level == 20 && build.MainId == 14001, "restored rarity keeps the original stat");
        }
    }
}
