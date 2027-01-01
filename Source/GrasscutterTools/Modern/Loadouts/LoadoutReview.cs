// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class LoadoutStudio
    {
        // The slot stays unchecked when changing community sets. Its item follows the active set.
        private readonly Dictionary<int, ArtifactBuild> omitted = new();
        private readonly Dictionary<int, CheckBox> reviewChecks = new();
        private bool reviewing;

        private void AddPieceLink(ArtifactBuild piece)
        {
            var panel = new DockPanel();
            panel.Children.Add(new StudioIcon
            {
                Width = 32, Height = 32, IconKey = "Artifact/" + piece.ItemId,
                Fallback = (ImageSource)slots[piece.Slot].Tag, Margin = new Thickness(0, 0, 8, 0)
            });
            var arrow = new TextBlock
            {
                Text = "\uE76C", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 10, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(arrow, Dock.Right);
            panel.Children.Add(arrow);
            panel.Children.Add(new TextBlock
            {
                Text = MainStat(piece), FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            var button = new Button
            {
                Content = panel, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(6, 2, 8, 2),
                ToolTip = LoadoutStats.Detail(piece), IsEnabled = ready
            };
            AutomationProperties.SetName(button, piece.PartName + " · " + MainStat(piece));
            button.SetResourceReference(BackgroundProperty, "Paper");
            button.Click += (_, _) =>
            {
                SwitchView(false, true);
                if (reviewChecks.TryGetValue(piece.Slot, out var check))
                {
                    ReviewView.UpdateLayout();
                    check.Focus();
                    ((FrameworkElement)check.Parent).BringIntoView();
                }
            };
            PieceStrip.Children.Add(button);
        }

        private void UpdateReview(Loadout plan, List<ArtifactBuild> delivery, int adjusted)
        {
            foreach (var piece in plan.Pieces) omitted.Remove(piece.Slot);
            int selectedCount = plan.Pieces.Count + (plan.WeaponId == 0 ? 0 : 1) + (plan.IncludeAvatar ? 1 : 0);
            ReviewTab.Content = UiText.Builds.Review + "  " + (ShenMode ? selectedCount : preview.Length);
            ReviewTarget.Text = DeliveryTarget ?? UiText.Builds.NoUIDSpecified;
            if (ShenMode)
            {
                // Each unchecked piece can still be restored from its row.
                int total = (lastPieces ?? Enumerable.Empty<ArtifactBuild>()).Select(p => p.Slot)
                    .Union(omitted.Keys).Count();
                string label = (RandomArtifacts ? UiText.Builds.BasicArtifacts :
                    adjusted > 0 ? UiText.Builds.ShenFitGroup : UiText.Builds.ShenArtifacts) + $"   ·   {plan.Pieces.Count}/{total}";
                BasicPieces.Text = ArtifactGroupLabel.Text = label;
                AutomationProperties.SetName(ReviewPieces, label);
                AutomationProperties.SetName(ArtifactGroup, label);
            }
            if (ReviewView.Visibility != Visibility.Visible || reviewing) return;
            if (adjusted > 0 || SkipIncompatible.Visibility == Visibility.Visible) ArtifactGroup.IsExpanded = true;
            ReviewRows.Children.Clear();
            ArtifactRows.Children.Clear();
            reviewChecks.Clear();
            ReviewTitle.Text = AvatarName.Text + "   ·   " +
                UiText.Builds.CheckedItemsOnly;
            ReviewRow(-1, QuickPortrait.IconKey, null, Include.Content.ToString(), CharacterStats(plan), plan.IncludeAvatar,
                value => { Include.IsChecked = value; UpdatePreview(); });
            if (lastWeapon != null)
                ReviewRow(0, lastWeapon.IconKey, null, GameData.Weapons[lastWeapon.Id], WeaponDetails(plan),
                    plan.WeaponId != 0, ToggleWeapon);

            foreach (int slot in SlotOrder)
            {
                var selected = plan.Pieces.FirstOrDefault(p => p.Slot == slot);
                var piece = selected ?? lastPieces?.FirstOrDefault(p => p.Slot == slot);
                if (piece == null) omitted.TryGetValue(slot, out piece);
                if (piece == null) continue;
                // Display what will be sent, but always toggle the unmodified source piece.
                var actual = delivery.FirstOrDefault(p => p.Slot == slot) ?? DeliveryPiece(piece);
                string detail = LoadoutStats.Review(actual);
                if (RandomArtifacts) detail = UiText.Builds.BasicReference + $" +{Loadout.PieceLevel(piece)}   ·   " + detail;
                ReviewRow(slot, "Artifact/" + actual.ItemId, (ImageSource)slots[slot].Tag,
                    actual.PartName + $"   ·   {actual.Stars}★  +{(RandomArtifacts ? 0 : Loadout.PieceLevel(actual))}", detail, selected != null,
                    value => SetIncluded(piece, value), actual == piece ? PieceIssue(piece) : LoadoutStats.Changes(piece, actual));
            }
            UpdatePieceSelection();
            ArtifactGroup.Visibility = ArtifactRows.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        // Rebuild the review from the current selection. Omitted pieces stay on the
        // checklist for undo, and preparing the remaining gear is a separate action.
        private void SkipUnavailablePieces()
        {
            if (!ShenMode || !ready) return;
            var plan = Current();
            var unavailable = plan.Pieces.Where(p => PieceIssue(DeliveryPiece(p)) != null).ToList();
            if (unavailable.Count == 0) return;
            foreach (var piece in unavailable)
            {
                omitted[piece.Slot] = piece;
                plan.Pieces.Remove(piece);
            }
            updating = true;
            try { SetPieces(plan); }
            finally { updating = false; }
            SwitchView(false, true);
            ArtifactGroup.IsExpanded = true;
        }

        private void UpdatePieceSelection()
        {
            var pieces = reviewChecks.Where(p => p.Key > 0).Select(p => p.Value.IsChecked == true).ToArray();
            ReviewAllPieces.Visibility = pieces.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ReviewAllPieces.IsChecked = pieces.All(p => p) ? true : pieces.Any(p => p) ? (bool?)null : false;
        }

        private void SetIncluded(ArtifactBuild piece, bool value)
        {
            var plan = Current();
            plan.Pieces.RemoveAll(p => p.Slot == piece.Slot);
            if (value) plan.Pieces.Add(piece.Copy());
            else omitted[piece.Slot] = piece;
            updating = true;
            try { SetPieces(plan); }
            finally { updating = false; }
            UpdatePreview();
        }

        private void ReviewRow(int slot, string icon, ImageSource fallback, string name, string detail, bool included,
            Action<bool> change, string issue = null)
        {
            var check = new CheckBox
            {
                Style = (Style)Resources["PickGear"], IsChecked = included,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 2, 0)
            };
            AutomationProperties.SetName(check, name + "   " + detail + (issue == null ? "" : "   " + issue));
            reviewChecks[slot] = check;
            var row = new DockPanel();
            DockPanel.SetDock(check, Dock.Right);
            row.Children.Add(check);
            row.Children.Add(new StudioIcon
            {
                Width = 44, Height = 44, Margin = new Thickness(0, 0, 12, 0), IconKey = icon, Fallback = fallback
            });
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            labels.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var note = new TextBlock { Text = detail, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            note.SetResourceReference(ForegroundProperty, "Subtle");
            labels.Children.Add(note);
            if (issue != null)
            {
                var warning = new TextBlock { Text = issue, FontSize = 13, TextWrapping = TextWrapping.Wrap };
                warning.SetResourceReference(ForegroundProperty, "Accent");
                labels.Children.Add(warning);
            }
            row.Children.Add(labels);
            var card = new Border
            {
                CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(10, 6, 10, 6), Child = row, Cursor = System.Windows.Input.Cursors.Hand
            };
            void Highlight(bool active)
            {
                card.SetResourceReference(Border.BackgroundProperty, active ? "Paper" : "Card");
                labels.Opacity = active ? 1 : .7;
            }
            void Toggle()
            {
                reviewing = true;
                try { change(check.IsChecked == true); }
                finally { reviewing = false; }
                UpdatePieceSelection();
                Highlight(check.IsChecked == true);
            }
            Highlight(included);
            check.Click += (_, _) => Toggle();
            bool pressed = false;
            card.MouseLeftButtonDown += (_, e) =>
            {
                if (check.IsMouseOver) return;
                pressed = true;
                e.Handled = true;
            };
            card.MouseLeave += (_, _) => pressed = false;
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (!pressed) return;
                pressed = false;
                if (check.IsMouseOver) return;
                check.Focus();
                check.IsChecked = check.IsChecked != true;
                Toggle();
                e.Handled = true;
            };
            (ShenMode && slot > 0 ? ArtifactRows : ReviewRows).Children.Add(card);
        }
    }
}
