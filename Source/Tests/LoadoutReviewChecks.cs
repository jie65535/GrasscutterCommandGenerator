// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Properties;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal partial class LoadoutStudio
    {
        internal static async Task CheckReview()
        {
            static void Check(bool value, string failure)
            {
                if (!value) throw new InvalidOperationException("Loadout: " + failure);
            }
            using var editor = new LoadoutStudio(new Loadout { AvatarId = 1002, IncludeAvatar = false });
            for (int i = 0; i < 240 && !editor.ready; ++i) await Task.Delay(25);
            Check(editor.ready && editor.preview.Length == 6, "default gear");
            void Toggle(int slot)
            {
                var box = editor.reviewChecks[slot];
                box.IsChecked = box.IsChecked != true;
                box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            var before = editor.preview;
            var session = new object();
            int prepared = 0;
            void Observe(string[] commands, bool fill)
            {
                Check(commands.SequenceEqual(editor.preview) && fill == (prepared == 0), "basic action and preview");
                prepared++;
            }
            editor.Prepared += Observe;
            editor.SetShenTarget(session, 12345);
            Check(editor.preview.Length == 6 && editor.preview.All(line => line.StartsWith("give @12345 ")) &&
                editor.Queue.Visibility == Visibility.Collapsed && !editor.WeaponFields.IsEnabled &&
                !editor.SkillPanel.IsEnabled && editor.WeaponStats.Text == UiText.Builds.BasicWeapon,
                "Open-Shen basic gear, no automatic preparation");
            editor.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(prepared == 0 && editor.ReviewView.Visibility == Visibility.Visible &&
                editor.ReviewTarget.Text == "UID 12345" && editor.ArtifactGroup.Visibility == Visibility.Visible &&
                !editor.ArtifactGroup.IsExpanded && editor.ArtifactRows.Children.Count == 5,
                "review the UID and collapsed artifact group before preparing");
            editor.ArtifactGroup.IsExpanded = true;
            Toggle(4);
            Check(editor.ArtifactGroup.IsExpanded && editor.ArtifactGroupLabel.Text.Contains("4/5") &&
                editor.preview.Length == 5, "individual artifact selection");
            Toggle(-1);
            Check(editor.QuickLevel.Text.Contains(UiText.Builds.BasicNoTalents) &&
                editor.preview.Any(line => line.StartsWith("avatar add @12345 ")), "optional character");
            Toggle(-1);
            Check(editor.preview.Length == 5 && editor.preview.All(line => line.StartsWith("give @12345 ")),
                "exclude character");
            Toggle(4);
            editor.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(prepared == 1 && editor.Current().Commands().Select(Forms.FormMain.WithTarget).SequenceEqual(before),
                "basic delivery preserves the original build");
            editor.SetShenTarget(new object(), 12345);
            editor.Accept(false);
            Check(prepared == 1 && editor.ReviewView.Visibility == Visibility.Visible,
                "reconnecting with the same UID requires review");
            editor.SetShenTarget(session, 23456);
            editor.Accept(false);
            Check(prepared == 1 && editor.ReviewTarget.Text == "UID 23456" &&
                editor.preview.All(line => line.Contains("@23456 ")), "changed target requires review");
            editor.Queue.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(prepared == 2, "explicitly enqueue reviewed gear");
            editor.SetShenTarget(session, 0);
            Check(!editor.Generate.IsEnabled && !editor.Queue.IsEnabled && editor.preview.Length == 0, "missing UID");
            editor.Prepared -= Observe;
            editor.SetShenTarget(null, 0);
            editor.SwitchView(false, true);
            Check(editor.preview.SequenceEqual(before) && editor.WeaponFields.IsEnabled &&
                editor.ArtifactGroup.Visibility == Visibility.Collapsed && editor.ReviewRows.Children.Count == 7,
                "restore full offline build when leaving Open-Shen");
            editor.ReviewAllPieces.IsChecked = false;
            editor.ReviewAllPieces.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(editor.preview.Length == 1 && editor.ReviewAllPieces.IsChecked == false, "exclude group in review");
            editor.ReviewAllPieces.IsChecked = true;
            editor.ReviewAllPieces.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(editor.preview.SequenceEqual(before), "restore group in review");
            editor.GivePieces.IsChecked = false;
            editor.GivePieces.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Toggle(4);
            editor.SwitchView(true);
            editor.SwitchView(false, true);
            Check(editor.reviewChecks.Count == 7, "bulk removal then restore just one piece");
            foreach (int slot in SlotOrder.Skip(1)) Toggle(slot);
            Check(editor.preview.SequenceEqual(before), "bulk restoration");
            Toggle(4);
            Toggle(0);
            Check(editor.preview.Length == 4 && !editor.preview.Contains(before[1]) &&
                !editor.preview.Contains(before[0]), "exclude weapon and flower");
            editor.SwitchCharacter(1003);
            Check(editor.CharacterId == 1003 && editor.omitted.Count == 0, "draft separation");
            editor.SwitchCharacter(1002);
            Check(editor.reviewChecks[4].IsChecked == false && editor.reviewChecks[0].IsChecked == false,
                "excluded items available after switching");
            Toggle(4);
            Toggle(0);
            Check(editor.preview.SequenceEqual(before), "restored items");
            foreach (var key in SlotOrder) Toggle(key);
            Toggle(0);
            Check(!editor.Generate.IsEnabled && !editor.Queue.IsEnabled, "empty checklist");
            Toggle(5);
            Check(editor.preview.Length == 1 && editor.preview[0] == before[3], "single item only");
            int commits = 0;
            editor.Prepared += (commands, fill) =>
            {
                Check(commands.SequenceEqual(editor.preview), "stale commands");
                commits++;
            };
            bool uid = Settings.Default.IsIncludeUID;
            try
            {
                Settings.Default.IsIncludeUID = !uid;
                editor.Accept(true);
                Check(commits == 0, "target changed");
                editor.Accept(false);
                Check(commits == 1, "enqueue after review");
            }
            finally { Settings.Default.IsIncludeUID = uid; }
            editor.CheckShenLoadouts(Check);
            Check(commits == 1, "capability changes and invalid selections never run or enqueue commands");
            // The previous editor deliberately changed targets and still requires a review.
            using var fresh = new LoadoutStudio(new Loadout { AvatarId = 1002, IncludeAvatar = false });
            for (int i = 0; i < 240 && !fresh.ready; ++i) await Task.Delay(25);
            Check(fresh.ready, "fresh loadout for explicit delivery");
            fresh.CheckLoadoutDelivery(Check);
            using var picker = new LoadoutStudio(new Loadout { AvatarId = 1002, IncludeAvatar = true });
            for (int i = 0; i < 240 && !picker.ready; ++i) await Task.Delay(25);
            Check(picker.ready, "community choices ready");
            picker.CheckCommunitySelection(Check);
        }

        private void CheckCommunitySelection(Action<bool, string> check)
        {
            static void Toggle(CheckBox box)
            {
                box.IsChecked = box.IsChecked != true;
                box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            var plan = Current();
            check(plan.IncludeAvatar && plan.WeaponId != 0 && plan.Pieces.Count == 5, "fresh full build");
            int otherWeapon = weapons.First(w => w.Id / 1000 == plan.WeaponId / 1000 && w.Id != plan.WeaponId).Id;
            var first = new CommunityBuilds.Set { Avatar = 1002, Name = "First", Weapon = plan.WeaponId, Pieces = plan.Pieces };
            var second = new CommunityBuilds.Set
            {
                Avatar = 1002, Name = "Second", Weapon = otherWeapon, Pieces = plan.Pieces.Select(p => p.Copy()).ToList()
            };
            foreach (var piece in second.Pieces) piece.Level = 16;
            var saved = new Loadout { AvatarId = 1002, Name = "Saved", WeaponId = otherWeapon, WeaponLevel = 40, Refinement = 2 };
            Community.ItemsSource = new[] { first, second };
            RefreshSaved(new() { saved }, null);
            void Choose(CommunityBuilds.Set set) =>
                Choices.SelectedItem = Choices.Items.OfType<Choice>().Single(c => c.Set == set);

            Choose(first);
            WeaponLevel.SelectedItem = 70;
            Refinement.SelectedItem = 3;
            Toggle(GiveAvatar);
            Toggle(GiveWeapon);
            SwitchView(false, true);
            Toggle(reviewChecks[4]);
            SwitchView(true);
            Choose(second);
            check(Current().Pieces.Count == 4 && omitted[4].Level == 16 && preview.Length == 4 &&
                GiveWeapon.IsChecked == false && lastWeapon.Id == otherWeapon && GiveAvatar.IsChecked == false &&
                ((Choice)Choices.SelectedItem)?.Set == second, "switch gear without rechecking disabled items");
            SwitchView(false, true);
            Toggle(reviewChecks[0]);
            Toggle(reviewChecks[4]);
            var restored = Current();
            check(restored.WeaponId == otherWeapon && restored.WeaponLevel == 70 && restored.Refinement == 3 &&
                restored.Pieces.Count == 5 && restored.Pieces.All(p => p.Level == 16), "restore new items and keep weapon settings");
            Weapon.SelectedItem = weapons.First(w => w.Id == first.Weapon);
            check(Choices.SelectedItem == null, "manual weapon change clears the full build highlight");

            SwitchView(true);
            Toggle(GivePieces);
            Choose(first);
            check(Current().Pieces.Count == 0 && omitted.Count == 5 && !Current().IncludeAvatar, "keep the whole set off");
            Toggle(GivePieces);
            check(Current().Pieces.Select(Loadout.PieceCommand).SequenceEqual(plan.Pieces.Select(Loadout.PieceCommand)),
                "restore the newly selected set");
            slots[4].SelectedIndex = 0;
            Choose(second);
            check(Current().Pieces.Count == 4 && omitted[4].Level == 16, "custom editor exclusions survive a set change");
            Choices.SelectedItem = Choices.Items.OfType<Choice>().Single(c => c.SavedPlan == saved);
            check(Current().Commands().SequenceEqual(saved.Commands()) && omitted.Count == 0 &&
                ((Choice)Choices.SelectedItem)?.SavedPlan == saved, "explicit saved plan restores its own choices");
        }

        private void CheckLoadoutDelivery(Action<bool, string> check)
        {
            int grants = 0, drafts = 0, queued = 0;
            Prepared += (commands, fill) =>
            {
                check(commands.SequenceEqual(preview), "dispatch only the current selection");
                if (!fill) queued++;
                else if (autoExecute) grants++;
                else drafts++;
            };
            void Click() => Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            var api = new OpenCommandAPI("http://localhost", "fixture");
            var console = new OperationTarget(ServerFamily.Grasscutter, 0, 12345);
            var plan = new Loadout { AvatarId = 1002, WeaponId = 15507 };
            SwitchView(true);
            SetDeliveryTarget(api, console, true);
            Apply(plan);
            Level.SelectedItem = 80;
            check(grants == 0 && drafts == 0 && queued == 0 && Equals(Generate.Content, UiText.Builds.GrantNow)
                && preview.All(s => s.EndsWith("@12345")), "changing a build only updates the preview");
            Click();
            check(grants == 1 && ReviewView.Visibility != Visibility.Visible, "one explicit click for a supported build");
            SetDelivering(true);
            Level.SelectedItem = 90;
            Click();
            check(!Generate.IsEnabled && grants == 1, "editing during delivery cannot repeat the batch");
            SetDelivering(false);
            Queue.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(queued == 1 && grants == 1, "queue never invokes the auto action");
            SetDeliveryTarget(api, console, false);
            Click();
            check(drafts == 1 && grants == 1, "manual mode still prepares a draft");

            SetDeliveryTarget(api, console, true);
            api.Token = "replacement";
            api.RestorePlayerSession();
            check(!MatchesDelivery(api, console, true), "same endpoint with a new login invalidates the old recipient");
            SetDeliveryTarget(api, console, true);
            Click();
            check(grants == 1 && ReviewView.Visibility == Visibility.Visible, "same UID after reconnect requires review");
            var other = new OperationTarget(ServerFamily.Grasscutter, 0, 23456);
            check(!MatchesDelivery(api, other, true), "console target is part of the review");
            SetDeliveryTarget(api, other, true);
            Click();
            check(grants == 1 && ReviewTarget.Text == "UID 23456" && preview.All(s => s.EndsWith("@23456")),
                "review uses the new target without sending");
            Click();
            check(grants == 2, "confirmed console delivery");

            SwitchView(true);
            plan.Pieces.Add(new ArtifactBuild
            {
                SetId = 20, Stars = 5, Slot = 4, Level = 20, MainId = 14001,
                Rolls = new() { new() { Id = 501224, Count = 1 } }
            });
            Apply(plan);
            Click();
            check(grants == 2 && ReviewView.Visibility == Visibility.Visible && BasicHint.Text.Length > 0,
                "randomly filled stats need explicit review");

            // Open-Shen requires an exact set of rolls, including at maximum level.
            plan.Pieces[0].Rolls[0].Count = 6;
            plan.Pieces[0].Rolls.Add(new() { Id = 501034, Count = 1 });
            plan.Pieces[0].Rolls.Add(new() { Id = 501094, Count = 1 });
            plan.Pieces[0].Rolls.Add(new() { Id = 501234, Count = 1 });
            Apply(plan);
            var shen = new object();
            var caps = ServerCapabilities.For(ServerFamily.OpenShen,
                ShenFeatures.Artifact | ShenFeatures.Weapon | ShenFeatures.Skill);
            var full = new OperationTarget(ServerFamily.OpenShen, 12345, capabilities: caps);
            SetDeliveryTarget(shen, full, true);
            Click();
            check(grants == 2 && ReviewView.Visibility == Visibility.Visible, "switching to Open-Shen requires review");
            Click();
            SwitchView(true);
            check(grants == 3 && Equals(Generate.Content, UiText.Builds.GrantNow), "fully supported Open-Shen build");
            Click();
            check(grants == 4 && Queue.Visibility == Visibility.Visible, "Open-Shen also offers direct delivery and queue");
            plan.Pieces[0].Rolls[0].Count = 7;
            Apply(plan);
            Click();
            check(grants == 4 && ReviewView.Visibility == Visibility.Visible && ArtifactGroup.IsExpanded &&
                BasicHint.Text.Contains(UiText.Builds.ShenFitted(1)) && Current().Pieces[0].Rolls[0].Count == 7,
                "adjustments always require review before direct delivery");
            plan.Pieces[0].Rolls[0].Count = 6;
            Apply(plan);
            var partial = ServerCapabilities.For(ServerFamily.OpenShen, ShenFeatures.Weapon);
            SetDeliveryTarget(shen, new OperationTarget(ServerFamily.OpenShen, 12345, capabilities: partial), true);
            Click();
            check(grants == 4 && Equals(Generate.Content, UiText.Builds.ConfirmGrant), "review reduced capabilities");
            Click();
            SwitchView(true);
            Click();
            check(grants == 5 && ReviewView.Visibility == Visibility.Visible,
                "basic items always need review even on the same session");
        }

        private void CheckShenLoadouts(Action<bool, string> check)
        {
            var plan = new Loadout { AvatarId = 1002, WeaponId = 15507, Name = "Shen fixture" };
            int[] main = { 15008, 12001, 13007, 14001, 10004 };
            foreach (int slot in SlotOrder)
            {
                plan.Pieces.Add(new ArtifactBuild
                {
                    SetId = 20, Stars = 5, Slot = slot, Level = 20, SourceId = 20504 + slot * 10,
                    MainId = main[slot - 1],
                    Rolls = new()
                    {
                        new() { Id = 501224, Count = 6 }, new() { Id = 501034, Count = 1 },
                        new() { Id = 501094, Count = 1 }, new() { Id = 501234, Count = 1 }
                    }
                });
            }
            var original = plan.Commands();
            var alternate = plan.Pieces[0].Copy();
            alternate.SourceId = alternate.ItemId - 1;
            check(alternate.ForDelivery().ItemId == plan.Pieces[0].ItemId &&
                alternate.ItemId == plan.Pieces[0].ItemId - 1, "equivalent initial roll count preserves the preset");
            var eight = plan.Pieces.Single(p => p.Slot == 1).Copy();
            eight.Rolls[0].Count--;
            var single = new Loadout { AvatarId = plan.AvatarId, IncludeAvatar = false, Pieces = new() { eight } };
            check(single.Commands().Single().StartsWith("/give 20513 lv20 ") &&
                Loadout.PieceCommand(eight).StartsWith("/give 20514 lv20 ") && Loadout.DeliveryNote(eight) == null,
                "avoid GC random fill without changing the exported ID");
            eight.Rolls[0].Count--;
            Apply(single);
            check(BasicHint.Text.Contains(UiText.Builds.RandomFill) && Generate.IsEnabled,
                "GC can still give the piece, with a visible random fill warning");
            var session = new object();
            Apply(plan);
            var all = ShenFeatures.Artifact | ShenFeatures.Weapon | ShenFeatures.Skill;
            foreach (var features in new[]
            {
                ShenFeatures.None, ShenFeatures.Weapon, ShenFeatures.Artifact, ShenFeatures.Skill,
                ShenFeatures.Weapon | ShenFeatures.Artifact, ShenFeatures.Weapon | ShenFeatures.Skill,
                ShenFeatures.Artifact | ShenFeatures.Skill, all
            })
            {
                var caps = ServerCapabilities.For(ServerFamily.OpenShen, features);
                SetShenTarget(session, 12345, caps);
                check(ReviewView.Visibility != Visibility.Visible && Queue.Visibility == Visibility.Collapsed,
                    "review reset for " + features);
                Accept(true);
                check(ReviewView.Visibility == Visibility.Visible && Generate.IsEnabled &&
                    Queue.IsEnabled && ReviewTarget.Text == "UID 12345", "review " + features + " " + BasicHint.Text);
                bool skills = (features & ShenFeatures.Skill) != 0;
                bool weapon = (features & ShenFeatures.Weapon) != 0;
                bool artifacts = (features & ShenFeatures.Artifact) != 0;
                check(SkillPanel.IsEnabled == skills && Skill.Items.Count == (skills ? 11 : 17) &&
                    QuickLevel.Text.Contains(UiText.Builds.BasicNoTalents) != skills &&
                    preview.Contains("avatar skill @12345 10000002 10 10 10") == skills, "skill " + features);
                check(WeaponFields.IsEnabled == weapon && (WeaponStats.Text == UiText.Builds.BasicWeapon) != weapon &&
                    preview.Contains("give @12345 15507 1" + (weapon ? " lv=90 r=5" : "")), "weapon " + features);
                check(ArtifactGroupLabel.Text.Contains(artifacts ? UiText.Builds.ShenArtifacts : UiText.Builds.BasicArtifacts) &&
                    preview.Count(line => line.StartsWith("artifact give @12345 ")) == (artifacts ? 5 : 0) &&
                    preview.Count(line => line.StartsWith("give @12345 205")) == (artifacts ? 0 : 5), "artifacts " + features);
                check(Current().Commands().SequenceEqual(original), "preserve draft " + features);
            }
            plan.Skill = 11;
            Apply(plan);
            check(preview.Length == 0 && !Generate.IsEnabled && !Queue.IsEnabled &&
                BasicHint.Text == UiText.Builds.ShenTalentRange && Current().Skill == 11, "reject excess talent levels");
            Skill.SelectedItem = 0;
            check(preview.Length != 0 && !preview.Any(line => line.StartsWith("avatar skill ")), "zero keeps talents unchanged");
            plan.Skill = 10;
            plan.Pieces[0].Rolls[0].Count = 12;
            Apply(plan);
            check(preview.Length > 0 && Generate.IsEnabled && BasicHint.Text.Contains(UiText.Builds.ShenFitted(1)) &&
                Current().Pieces[0].Rolls[0].Count == 12 && preview.Any(s => s.StartsWith("artifact give @12345 20544 ") &&
                s.Split(' ').Count(t => t == "501224") == 6), "fit an oversized roll count without editing the draft");
            plan.Pieces[0].Rolls[0].Count = 6;
            plan.Pieces[plan.Pieces.FindIndex(p => p.Slot == 1)] = new ArtifactBuild
            {
                SetId = 57, Stars = 4, Slot = 1, Level = 16, MainId = 50980, SourceId = 57414,
                Rolls = new() { new() { Id = 501024, Count = 2 } }
            };
            var lower = plan.Pieces.Single(p => p.Slot == 1);
            lower.Level = 20;
            Apply(plan);
            SwitchView(false, true);
            var adjusted = preview.Single(s => s.StartsWith("artifact give @12345 5741"));
            var row = System.Windows.Automation.AutomationProperties.GetName(reviewChecks[1]);
            check(Generate.IsEnabled && Queue.IsEnabled && ArtifactGroup.IsExpanded &&
                ArtifactGroupLabel.Text.Contains(UiText.Builds.ShenFitGroup) && row.Contains("+20 → +16") &&
                adjusted.EndsWith("lv=16") && adjusted.Split(' ').Skip(5).TakeWhile(s => !s.StartsWith("lv=")).All(s => s.StartsWith("401")) &&
                SkipIncompatible.Visibility == Visibility.Collapsed, "review actual level and tier changes");
            var fitted = reviewChecks[1];
            fitted.IsChecked = false;
            fitted.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(!preview.Contains(adjusted) && BasicHint.Visibility == Visibility.Collapsed, "omit adjusted piece");
            fitted.IsChecked = true;
            fitted.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(preview.Contains(adjusted) && Current().Pieces.Single(p => p.Slot == 1).Level == 20 &&
                Current().Pieces.Single(p => p.Slot == 1).Rolls.Single().Id == 501024, "restore the original draft and stable fit");

            // Unknown trial affixes have no reliable value. Do not invent a replacement.
            lower.Rolls[0].Id = 961004;
            Apply(plan);
            SwitchView(false, true);
            check(!Generate.IsEnabled && !Queue.IsEnabled && ArtifactGroup.IsExpanded &&
                BasicHint.Text.Contains(UiText.Builds.TierMismatch(4)) && Status.Text == UiText.Builds.SkipArtifact &&
                System.Windows.Automation.AutomationProperties.GetName(reviewChecks[1]).Contains(UiText.Builds.TierMismatch(4)),
                "explain which artifact cannot be sent without exposing numeric affix IDs");
            var invalid = reviewChecks[1];
            invalid.IsChecked = false;
            invalid.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(Generate.IsEnabled && Queue.IsEnabled && preview.Count(s => s.StartsWith("artifact give ")) == 4 &&
                BasicHint.Visibility == Visibility.Collapsed, "omit the incompatible item without changing the others");
            invalid.IsChecked = true;
            invalid.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(preview.Length == 0 && !Queue.IsEnabled, "restore the incompatible item and block delivery again");
            plan.Pieces.Single(p => p.Slot == 3).MainId = 0;
            Apply(plan);
            check(BasicHint.Text == UiText.Builds.SeveralIncompatible(2) &&
                SkipIncompatible.Visibility == Visibility.Visible, "show all incompatible pieces together");
            SkipIncompatible.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(Generate.IsEnabled && preview.Count(s => s.StartsWith("artifact give ")) == 3 &&
                SkipIncompatible.Visibility == Visibility.Collapsed && reviewChecks[1].IsChecked == false &&
                reviewChecks[3].IsChecked == false && reviewChecks[5].IsChecked == true,
                "skip only incompatible pieces and keep them available for undo");
            Apply(plan);
            SetShenTarget(null, 0);
            check(Generate.IsEnabled && preview.Any(s => s.Contains("57414")), "switching to GC preserves the original piece");
        }
    }
}
