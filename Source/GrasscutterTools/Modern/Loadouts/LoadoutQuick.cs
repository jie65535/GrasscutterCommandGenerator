// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal partial class LoadoutStudio
    {
        private bool ready, choosing;
        private Option lastWeapon;
        private List<ArtifactBuild> lastPieces;

        private sealed class Choice
        {
            internal CommunityBuilds.Set Set;
            internal Loadout SavedPlan;
            internal bool NeedsChanges, Adjusted;
            public string Title { get; set; }
            public string Main { get; set; }
            public string Stats { get; set; }
            public string Icon { get; set; }
            public string Hint { get; set; }
        }

        private static string MainStat(ArtifactBuild piece) => piece.MainId == 0
            ? UiText.Builds.Random
            : GameData.ArtifactMainAttribution[piece.MainId].Trim();

        private ArtifactBuild DeliveryPiece(ArtifactBuild piece) =>
            ShenMode && ShenCapabilities.CustomArtifacts ? ShenArtifacts.ForLoadout(piece, ShenUid) : piece;

        private string PieceIssue(ArtifactBuild piece)
        {
            if (!ShenMode) return piece.MainId == 0 ? UiText.Builds.RandomMainStatOmitsSubstatsFromThe
                : piece.Level > Loadout.PieceLevel(piece) ? UiText.Builds.LevelCap(Loadout.PieceLevel(piece))
                : Loadout.DeliveryNote(piece);
            if (!ShenCapabilities.CustomArtifacts || ShenUid == 0) return null;
            return Loadout.ShenIssue(piece, ShenArtifacts.Validate(piece.ForDelivery(), ShenUid));
        }

        private string FirstIssue(IEnumerable<ArtifactBuild> pieces)
        {
            foreach (var piece in pieces)
                if (PieceIssue(piece) is string error) return piece.PartName + "  ·  " + error;
            return null;
        }

        private Choice Describe(CommunityBuilds.Set set, Loadout saved)
        {
            var source = set?.Pieces ?? saved.Pieces;
            var pieces = source.Select(DeliveryPiece).ToList();
            int adjusted = pieces.Except(source).Count();
            var summary = LoadoutStats.Summary(pieces).Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            var main = new[] { 5, 1, 3 }.Select(slot => pieces.FirstOrDefault(p => p.Slot == slot)).Where(p => p != null);
            var flower = pieces.FirstOrDefault(p => p.Slot == 4) ?? pieces.FirstOrDefault();
            string problem = FirstIssue(pieces);
            return new Choice
            {
                Set = set, SavedPlan = saved,
                NeedsChanges = problem != null, Adjusted = adjusted != 0,
                Title = set != null && set.Weapon != 0 ? GameData.Weapons[set.Weapon] + "  ·  " + summary[0]
                    : saved == null ? summary[0] : "★  " + saved.Name,
                Main = string.Join("   /   ", main.Select(MainStat)),
                Stats = problem != null ? (ShenMode ? UiText.Builds.ShenNeedsChanges : UiText.Builds.PartialStats)
                    : adjusted != 0 ? UiText.Builds.ShenFitted(adjusted)
                    : saved == null ? summary.ElementAtOrDefault(1) : summary[0],
                Hint = (problem == null ? "" : problem + Environment.NewLine) +
                    (set?.Name ?? saved.Name) + Environment.NewLine + LoadoutStats.Summary(pieces, true),
                Icon = flower == null ? "Avatar/" + saved.AvatarId : "Artifact/" + flower.ItemId
            };
        }

        private void InitializeQuick()
        {
            QuickTab.Content = UiText.Builds.QuickSetup;
            DetailTab.Content = UiText.Builds.Customize;
            OpenDetails.Content = UiText.Builds.ChooseArtifacts;
            QuickTab.Click += (_, _) => SwitchView(true);
            DetailTab.Click += (_, _) => SwitchView(false);
            OpenDetails.Click += (_, _) => SwitchView(false);
            ChangeWeapon.Content = UiText.Builds.Change;
            ChangeWeapon.Click += (_, _) =>
            {
                SwitchView(false);
                Weapon.BringIntoView();
                Weapon.Focus();
                Weapon.IsDropDownOpen = true;
            };
            QuickWeaponTitle.Text = WeaponLabel.Text;
            NoSetsText.Text = UiText.Builds.LoadingBuilds;
            ChooseSet.Text = UiText.Builds.ChooseABuild;
            // The same button opens the checklist and confirms it. A double-click
            // must not accept the checklist before the player has read it.
            Generate.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount > 1) e.Handled = true;
            };
            Generate.PreviewKeyDown += (_, e) =>
            {
                if (e.IsRepeat && e.Key is Key.Enter or Key.Space) e.Handled = true;
            };
            Generate.Click += (_, _) => Accept(true);
            SkipIncompatible.Click += (_, _) => SkipUnavailablePieces();
            Queue.Click += (_, _) => Accept(false);
            ReviewPieces.Click += (_, _) =>
            {
                SwitchView(false, true);
                ArtifactGroup.IsExpanded = true;
                ReviewView.UpdateLayout();
                var first = SlotOrder.FirstOrDefault(reviewChecks.ContainsKey);
                if (first != 0) reviewChecks[first].Focus();
                ArtifactGroupLabel.BringIntoView();
            };

            foreach (var pair in new[] { (GiveAvatar, (string)Include.Content), (GiveWeapon, WeaponLabel.Text),
                (GivePieces, PiecesLabel.Text) })
            {
                pair.Item1.ToolTip = pair.Item2;
                AutomationProperties.SetName(pair.Item1, pair.Item2);
            }
            GiveAvatar.Click += (_, _) => { Include.IsChecked = GiveAvatar.IsChecked; UpdatePreview(); };
            GiveWeapon.Click += (_, _) => ToggleWeapon(GiveWeapon.IsChecked == true);
            ReviewTab.Click += (_, _) => SwitchView(false, true);
            GivePieces.Click += (_, _) => TogglePieces(GivePieces.IsChecked == true);
            Choices.SelectionChanged += (_, _) =>
            {
                if (choosing || Choices.SelectedItem is not Choice choice) return;
                if (choice.Set != null)
                {
                    Community.SelectedItem = choice.Set;
                    ApplyCommunity();
                }
                else
                {
                    if (Saved.SelectedItem == choice.SavedPlan) Apply(choice.SavedPlan);
                    else Saved.SelectedItem = choice.SavedPlan;
                }
            };
            SwitchView(true);
            DetailTab.IsEnabled = OpenDetails.IsEnabled = ChangeWeapon.IsEnabled = false;
        }

        private void TogglePieces(bool include)
        {
            if (lastPieces == null) return;
            if (!include)
                foreach (var piece in lastPieces) omitted[piece.Slot] = piece;
            updating = true;
            try { SetPieces(new Loadout { Pieces = include ? lastPieces : new() }); }
            finally { updating = false; }
            UpdatePreview();
        }

        private void ToggleWeapon(bool include)
        {
            var option = include ? lastWeapon : weapons[0];
            if (option == null) return;
            if (!Weapon.Items.Contains(option))
            {
                Search.Clear();
                if (!Weapon.Items.Contains(option)) { AllWeapons.IsChecked = true; FilterWeapons(); }
            }
            Weapon.SelectedItem = option;
        }

        private void SwitchView(bool quick, bool review = false)
        {
            FrameworkElement next = quick ? QuickView : review ? ReviewView : DetailView;
            bool animate = IsLoaded && next.Visibility != Visibility.Visible;
            QuickView.Visibility = quick ? Visibility.Visible : Visibility.Collapsed;
            ReviewView.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
            UpdateDeliveryAction();
            SavedBar.Visibility = DetailView.Visibility = quick || review ? Visibility.Collapsed : Visibility.Visible;
            Button active = quick ? QuickTab : review ? ReviewTab : DetailTab;
            foreach (var tab in new[] { QuickTab, DetailTab, ReviewTab })
            {
                tab.SetResourceReference(BackgroundProperty, tab == active ? "Selection" : "Paper");
                tab.SetResourceReference(ForegroundProperty, tab == active ? "Accent" : "Ink");
                tab.FontWeight = tab == active ? FontWeights.SemiBold : FontWeights.Normal;
            }
            if (review)
            {
                UpdatePreview();
                ReviewScroll.ScrollToTop();
            }
            ModeHint.Text = review
                ? UiText.Builds.OnlyCheckedItemsAreIncluded
                : quick
                ? UiText.Builds.CheckWhatYouWantPickABuild
                : UiText.Builds.EditLevelsAndGearImportSaveOr;
            ModeHint.ToolTip = ModeHint.Text;
            if (animate) Motion.Enter(next);
        }

        private void RefreshChoices()
        {
            var choices = Saved.Items.OfType<Loadout>().Where(s => s != initial && s.Available).Select(s => Describe(null, s))
                .Concat(Community.Items.OfType<CommunityBuilds.Set>().Select(s => Describe(s, null))
                    .OrderBy(c => c.NeedsChanges).ThenBy(c => c.Adjusted)).ToList();
            choosing = true;
            Choices.ItemsSource = choices;
            choosing = false;
            NoSets.Visibility = choices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoSetsText.Text = UiText.Builds.NoBuildsForThisCharacterYetGet;
        }

        private void FinishLoading()
        {
            if (closed) return;
            ready = true;
            ReviewTab.IsEnabled = true;
            DetailTab.IsEnabled = OpenDetails.IsEnabled = ChangeWeapon.IsEnabled = true;
            if (Choices.Items.Count > 0 && ((Choice)Choices.Items[0]).Set != null && initial.Pieces.Count == 0)
                Choices.SelectedIndex = 0;
            else UpdatePreview();
        }

        private string CharacterStats(Loadout plan) => "Lv." + plan.Level +
            (ConstPanel.Visibility == Visibility.Visible ? "   ·   " + ConstLabel.Text + " " + plan.Constellation : "") +
            (ShenMode && (!ShenCapabilities.AvatarSkills || plan.Skill == 0) ? "   ·   " + UiText.Builds.BasicNoTalents :
                SkillPanel.Visibility == Visibility.Visible ? "   ·   " + T("Skill") + " " + plan.Skill : "");

        private string WeaponDetails(Loadout plan) => ShenMode && !ShenCapabilities.WeaponUpgrades ? UiText.Builds.BasicWeapon :
            "Lv." + plan.WeaponLevel + "   ·   " + RefineLabel.Text + " " + plan.Refinement;

        private void UpdateQuick(Loadout plan, List<ArtifactBuild> delivery, int adjusted)
        {
            GiveAvatar.IsChecked = plan.IncludeAvatar;
            QuickLevel.Text = !plan.IncludeAvatar ? UiText.Builds.CharacterExcluded : CharacterStats(plan);
            QuickPortrait.Opacity = plan.IncludeAvatar ? 1 : .8;
            bool hasWeapon = plan.WeaponId != 0;
            if (hasWeapon) lastWeapon = (Option)Weapon.SelectedItem;
            GiveWeapon.IsChecked = hasWeapon;
            GiveWeapon.IsEnabled = lastWeapon != null;
            QuickWeapon.IconKey = lastWeapon?.IconKey;
            QuickWeapon.Opacity = hasWeapon ? 1 : .55;
            WeaponName.Text = lastWeapon == null ? None : GameData.Weapons[lastWeapon.Id];
            WeaponName.ToolTip = WeaponName.Text;
            WeaponStats.Text = hasWeapon ? WeaponDetails(plan) : None;
            bool hasPieces = plan.Pieces.Count != 0;
            if (hasPieces) lastPieces = plan.Pieces;
            GivePieces.IsChecked = hasPieces;
            GivePieces.IsEnabled = lastPieces != null;
            QuickPiecesTitle.Text = hasPieces ? Summary.Text.Split('\n')[0].Trim() : PiecesLabel.Text;
            QuickPiecesTitle.ToolTip = Summary.ToolTip;
            PieceStrip.Opacity = hasPieces ? 1 : .65;
            PieceStrip.Children.Clear();
            if (!ShenMode)
                foreach (var piece in lastPieces ?? Enumerable.Empty<ArtifactBuild>()) AddPieceLink(piece);
            ReviewPieces.Visibility = ShenMode && lastPieces != null ? Visibility.Visible : Visibility.Collapsed;
            ReviewPieces.IsEnabled = ready;
            MatchChoice(plan);
            QuickStats.Text = hasPieces ? Summary.Text.Split('\n').ElementAtOrDefault(1) ?? "" : None;
            if (RandomArtifacts && hasPieces && QuickStats.Text.Length != 0)
                QuickStats.Text = UiText.Builds.BasicReference + "   ·   " + QuickStats.Text;
            QuickStats.ToolTip = Summary.ToolTip;
            UpdateReview(plan, delivery, adjusted);
            UpdateDeliveryAction();
            if (preview.Length == 0)
                Status.Text = ShenMode && ShenUid == 0 ? UiText.Builds.NoUIDSpecified
                : SkipIncompatible.Visibility == Visibility.Visible ? UiText.Builds.SkipArtifact
                : ShenMode && (plan.IncludeAvatar || hasWeapon || hasPieces) ? UiText.Builds.BasicUnsupported
                : UiText.Builds.SelectAtLeastOneItem;
        }

        private bool NeedsReview => ReviewView.Visibility != Visibility.Visible &&
            (autoExecute ? targetChanged || DeliveryTarget == null || adjustedDelivery : ShenMode);

        private void UpdateDeliveryAction()
        {
            bool review = NeedsReview;
            bool enabled = ready && preview.Length != 0;
            Queue.Visibility = ShenMode && review ? Visibility.Collapsed : Visibility.Visible;
            Queue.IsEnabled = enabled;
            Generate.IsEnabled = enabled && !delivering;
            if (review) Generate.Content = BasicGear ? UiText.Builds.BasicReview : UiText.Builds.ShenReview;
            else if (autoExecute) Generate.Content = ReviewView.Visibility == Visibility.Visible
                ? UiText.Builds.ConfirmGrant : UiText.Builds.GrantNow;
            else Generate.Content = BasicGear ? UiText.Builds.BasicPrepare : UiText.Builds.Prepare;
            Generate.ToolTip = review ? UiText.Builds.OnlyCheckedItemsAreIncluded
                : autoExecute ? UiText.Builds.EquipAfterGrant : UiText.Builds.ReplaceTheInputPressF5To;
            if (!enabled) return;
            string note = !autoExecute ? UiText.Builds.NoAutoRunEquipItemsInGame
                : review && targetChanged ? UiText.Builds.TargetOrCommandsChangedReviewAgain
                : review ? UiText.Builds.CheckDelivery : UiText.Builds.EquipAfterGrant;
            Status.Text = DeliveryTarget is string target ? target + "   ·   " + note : note;
        }

        private void MatchChoice(Loadout plan)
        {
            // The custom editor and the quick cards represent the same draft.
            // Changing an individual piece must not leave an unrelated set highlighted.
            var equipped = plan.Pieces.Concat(omitted.Values).GroupBy(p => p.Slot)
                .OrderBy(g => g.Key).Select(g => Loadout.PieceCommand(g.First())).ToArray();
            bool SameGear(CommunityBuilds.Set set) =>
                (set.Weapon == 0 || set.Weapon == lastWeapon?.Id) &&
                set.Pieces.OrderBy(p => p.Slot).Select(Loadout.PieceCommand).SequenceEqual(equipped);
            var choices = Choices.Items.OfType<Choice>();
            var selected = choices.FirstOrDefault(c => c.SavedPlan != null && c.SavedPlan == Saved.SelectedItem &&
                c.SavedPlan.Commands().SequenceEqual(plan.Commands()));
            if (Saved.SelectedItem == initial)
            {
                selected = choices.FirstOrDefault(c => c.Set != null && c.Set.Name == plan.Name && SameGear(c.Set));
                selected ??= choices.FirstOrDefault(c => c.Set != null && SameGear(c.Set));
            }
            choosing = true;
            try { Choices.SelectedItem = selected; }
            finally { choosing = false; }
        }

        private void Accept(bool fill)
        {
            if (!ready || closed || delivering && fill) return;
            if (NeedsReview && (fill || ShenMode))
            {
                SwitchView(false, true);
                return;
            }
            var origin = DeliveryOrigin;
            var session = ShenSession;
            var uid = ShenUid;
            var features = ShenCapabilities.Features;
            var old = preview;
            UpdatePreview();
            if (!ready || preview.Length == 0) return;
            if (fill && NeedsReview || !ReferenceEquals(origin, DeliveryOrigin) ||
                !ReferenceEquals(session, ShenSession) || uid != ShenUid ||
                features != ShenCapabilities.Features || !old.SequenceEqual(preview))
            {
                ReviewChanges();
                return;
            }
            if (ReviewView.Visibility == Visibility.Visible && fill) targetChanged = false;
            Prepared?.Invoke(preview, fill);
        }
    }
}
