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
        // An unchecked piece remains recoverable until the player applies another set.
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

        private void UpdateReview(Loadout plan)
        {
            foreach (var piece in plan.Pieces) omitted.Remove(piece.Slot);
            ReviewTab.Content = UiText.Builds.Review + "  " + preview.Length;
            ReviewTarget.Text = Forms.FormMain.TargetLabel ??
                UiText.Builds.NoUIDSpecified;
            if (ReviewView.Visibility != Visibility.Visible || reviewing) return;
            ReviewRows.Children.Clear();
            reviewChecks.Clear();
            ReviewTitle.Text = AvatarName.Text + "   ·   " +
                UiText.Builds.CheckedItemsOnly;
            var character = "Lv." + plan.Level +
                (ConstPanel.Visibility == Visibility.Visible ? "   ·   " + ConstLabel.Text + " " + plan.Constellation : "") +
                (SkillPanel.Visibility == Visibility.Visible ? "   ·   " + SkillLabel.Text + " " + plan.Skill : "");
            ReviewRow(-1, QuickPortrait.IconKey, null, Include.Content.ToString(), character, plan.IncludeAvatar,
                value => { Include.IsChecked = value; UpdatePreview(); });
            if (lastWeapon != null)
                ReviewRow(0, lastWeapon.IconKey, null, GameData.Weapons[lastWeapon.Id],
                    "Lv." + plan.WeaponLevel + "   ·   " + RefineLabel.Text + " " + plan.Refinement,
                    plan.WeaponId != 0, ToggleWeapon);

            foreach (int slot in SlotOrder)
            {
                var selected = plan.Pieces.FirstOrDefault(p => p.Slot == slot);
                var piece = selected ?? lastPieces?.FirstOrDefault(p => p.Slot == slot);
                if (piece == null) omitted.TryGetValue(slot, out piece);
                if (piece == null) continue;
                string detail = LoadoutStats.Review(piece);
                ReviewRow(slot, "Artifact/" + piece.ItemId, (ImageSource)slots[slot].Tag,
                    piece.PartName + $"   ·   {piece.Stars}★  +{Loadout.PieceLevel(piece)}", detail, selected != null,
                    value => SetIncluded(piece, value));
            }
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

        private void ReviewRow(int slot, string icon, ImageSource fallback, string name, string detail, bool included, Action<bool> change)
        {
            var check = new CheckBox
            {
                Style = (Style)Resources["PickGear"], IsChecked = included,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 2, 0)
            };
            AutomationProperties.SetName(check, name + "   " + detail);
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
            ReviewRows.Children.Add(card);
        }
    }
}
