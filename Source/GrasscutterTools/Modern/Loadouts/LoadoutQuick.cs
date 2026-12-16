// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
            public string Title { get; set; }
            public string Main { get; set; }
            public string Stats { get; set; }
            public string Icon { get; set; }
            public string Hint { get; set; }
        }

        private static string MainStat(ArtifactBuild piece) => piece.MainId == 0
            ? UiText.Builds.Random
            : GameData.ArtifactMainAttribution[piece.MainId].Trim();

        private static Choice Describe(CommunityBuilds.Set set, Loadout saved)
        {
            var pieces = set?.Pieces ?? saved.Pieces;
            var summary = LoadoutStats.Summary(pieces).Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            var main = new[] { 5, 1, 3 }.Select(slot => pieces.FirstOrDefault(p => p.Slot == slot)).Where(p => p != null);
            var flower = pieces.FirstOrDefault(p => p.Slot == 4) ?? pieces.FirstOrDefault();
            return new Choice
            {
                Set = set, SavedPlan = saved,
                Title = set != null && set.Weapon != 0 ? GameData.Weapons[set.Weapon] + "  ·  " + summary[0]
                    : saved == null ? summary[0] : "★  " + saved.Name,
                Main = string.Join("   /   ", main.Select(MainStat)),
                Stats = saved == null ? summary.ElementAtOrDefault(1) : summary[0],
                Hint = (set?.Name ?? saved.Name) + Environment.NewLine + LoadoutStats.Summary(pieces, true),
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
            Generate.Content = UiText.Builds.Prepare;
            Generate.ToolTip = UiText.Builds.ReplaceTheInputPressF5To;
            Generate.Click += (_, _) => Accept(true);
            Queue.Click += (_, _) => Accept(false);

            foreach (var pair in new[] { (GiveAvatar, (string)Include.Content), (GiveWeapon, WeaponLabel.Text),
                (GivePieces, PiecesLabel.Text) })
            {
                pair.Item1.ToolTip = pair.Item2;
                AutomationProperties.SetName(pair.Item1, pair.Item2);
            }
            GiveAvatar.Click += (_, _) => { Include.IsChecked = GiveAvatar.IsChecked; UpdatePreview(); };
            GiveWeapon.Click += (_, _) => ToggleWeapon(GiveWeapon.IsChecked == true);
            ReviewTab.Click += (_, _) => SwitchView(false, true);
            GivePieces.Click += (_, _) =>
            {
                if (GivePieces.IsChecked != true && lastPieces != null)
                    foreach (var piece in lastPieces) omitted[piece.Slot] = piece;
                updating = true;
                try { SetPieces(new Loadout { Pieces = GivePieces.IsChecked == true ? lastPieces : new() }); }
                finally { updating = false; }
                UpdatePreview();
            };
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
            var choices = Community.Items.OfType<CommunityBuilds.Set>().Select(s => Describe(s, null))
                .Concat(Saved.Items.OfType<Loadout>().Where(s => s != initial && s.Available).Select(s => Describe(null, s))).ToList();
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
            ReviewTab.IsEnabled = ChangeAvatar.IsEnabled = true;
            DetailTab.IsEnabled = OpenDetails.IsEnabled = ChangeWeapon.IsEnabled = true;
            if (Choices.Items.Count > 0 && ((Choice)Choices.Items[0]).Set != null && initial.Pieces.Count == 0)
                Choices.SelectedIndex = 0;
            else UpdatePreview();
        }

        private void UpdateQuick(Loadout plan)
        {
            GiveAvatar.IsChecked = plan.IncludeAvatar;
            QuickLevel.Text = !plan.IncludeAvatar ? UiText.Builds.CharacterExcluded : "Lv." + plan.Level +
                (ConstPanel.Visibility == Visibility.Visible ? "   ·   " + ConstLabel.Text + " " + plan.Constellation : "") +
                (SkillPanel.Visibility == Visibility.Visible ? "   ·   " + SkillLabel.Text + " " + plan.Skill : "");
            QuickPortrait.Opacity = plan.IncludeAvatar ? 1 : .8;
            bool hasWeapon = plan.WeaponId != 0;
            if (hasWeapon) lastWeapon = (Option)Weapon.SelectedItem;
            GiveWeapon.IsChecked = hasWeapon;
            GiveWeapon.IsEnabled = lastWeapon != null;
            QuickWeapon.IconKey = lastWeapon?.IconKey;
            QuickWeapon.Opacity = hasWeapon ? 1 : .55;
            WeaponName.Text = lastWeapon == null ? None : GameData.Weapons[lastWeapon.Id];
            WeaponName.ToolTip = WeaponName.Text;
            WeaponStats.Text = hasWeapon ? "Lv." + plan.WeaponLevel + "   ·   " + RefineLabel.Text + " " + plan.Refinement : None;
            bool hasPieces = plan.Pieces.Count != 0;
            if (hasPieces) lastPieces = plan.Pieces;
            GivePieces.IsChecked = hasPieces;
            GivePieces.IsEnabled = lastPieces != null;
            QuickPiecesTitle.Text = hasPieces ? LoadoutStats.Summary(plan.Pieces).Split('\n')[0].Trim() : PiecesLabel.Text;
            QuickPiecesTitle.ToolTip = LoadoutStats.Summary(plan.Pieces, true);
            PieceStrip.Opacity = hasPieces ? 1 : .65;
            PieceStrip.Children.Clear();
            foreach (var piece in lastPieces ?? Enumerable.Empty<ArtifactBuild>()) AddPieceLink(piece);
            MatchChoice(plan);
            QuickStats.Text = hasPieces ? LoadoutStats.Summary(plan.Pieces).Split('\n').ElementAtOrDefault(1) ?? "" : None;
            QuickStats.ToolTip = Summary.ToolTip;
            UpdateReview(plan);
            bool enabled = ready && preview.Length != 0;
            Queue.IsEnabled = Generate.IsEnabled = enabled;
            Status.Text = preview.Length == 0
                ? UiText.Builds.SelectAtLeastOneItem
                : (Forms.FormMain.TargetLabel is string target ? target + "   ·   " : "") +
                    UiText.Builds.NoAutoRunEquipItemsInGame;
        }

        private void MatchChoice(Loadout plan)
        {
            // The custom editor and the quick cards represent the same draft.
            // Changing an individual piece must not leave an unrelated set highlighted.
            bool SamePieces(IEnumerable<ArtifactBuild> pieces) => pieces.OrderBy(p => p.Slot)
                .Select(Loadout.PieceCommand).SequenceEqual(plan.Pieces.OrderBy(p => p.Slot)
                    .Select(Loadout.PieceCommand));
            var choices = Choices.Items.OfType<Choice>();
            var selected = choices.FirstOrDefault(c => c.SavedPlan != null && c.SavedPlan == Saved.SelectedItem &&
                c.SavedPlan.Commands().SequenceEqual(plan.Commands()));
            selected ??= choices.FirstOrDefault(c => c.Set != null && c.Set.Name == plan.Name && SamePieces(c.Set.Pieces));
            selected ??= choices.FirstOrDefault(c => c.Set != null && SamePieces(c.Set.Pieces));
            choosing = true;
            try { Choices.SelectedItem = selected; }
            finally { choosing = false; }
        }

        private void Accept(bool fill)
        {
            var old = preview;
            UpdatePreview();
            if (!ready || preview.Length == 0) return;
            if (!old.SequenceEqual(preview))
            {
                SwitchView(false, true);
                Status.Text = UiText.Builds.TargetOrCommandsChangedReviewAgain;
                return;
            }
            Prepared?.Invoke(preview, fill);
        }
    }
}
