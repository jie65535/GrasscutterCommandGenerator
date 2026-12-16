// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private bool SingleGrant(Entry item, bool fromRow)
        {
            if (item == null || item.Page != current || category == null || category != item.Page.Name ||
                CatalogView.Visibility != Visibility.Visible) return false;
            return item.Page switch
            {
                PageGiveItem page => !Capabilities.UsesOpenCommand || !page.DropMode,
                PageGiveWeapon => !Capabilities.UsesOpenCommand || !allWeapons,
                PageAvatar when !fromRow && !shenSkillsOnly => IsShen ||
                    Parameters.Children.Count > 0 && Parameters.Children[0] is AvatarInspector { GrantSelected: true },
                _ => false
            };
        }

        private void RefreshCatalogQuickHint()
        {
            var item = selectedEntry;
            if (category == null || item?.Page is not (PageGiveItem or PageGiveWeapon or PageAvatar) ||
                item.Page != current || Generate.Visibility != Visibility.Visible ||
                CatalogView.Visibility != Visibility.Visible) return;
            string target = !AutoExecute ? null : IsShen ? "UID " + ShenUid :
                Forms.FormMain.TargetLabel ?? UiText.Catalog.ServerDefaultTarget;
            ShowGrantAction(item, target);
        }

        private void ShowGrantAction(Entry item, string target)
        {
            bool grant = SingleGrant(item, false);
            string note = item.Page switch
            {
                PageAvatar when shenSkillsOnly => UiText.Catalog.BaseSkillLevels,
                PageAvatar when !IsShen && Parameters.Children.Count > 0 &&
                    Parameters.Children[0] is AvatarInspector inspector =>
                        inspector.GrantSelected ? UiText.Catalog.TargetSelectedCharacter : null,
                PageAvatar when !Capabilities.AvatarSkills => UiText.Catalog.NewAvatarsOnlyLevelAndConstellationsAre,
                PageGiveWeapon when !grant => UiText.Catalog.BulkGrantsIgnoreTheCurrentSearchAnd,
                PageGiveWeapon when !Capabilities.WeaponUpgrades => UiText.Catalog.InitialLevelAndRefinement,
                PageGiveItem when !Capabilities.UsesOpenCommand => UiText.Catalog.DirectItemOnly,
                _ => null
            };
            if (target == null)
            {
                if (grant) RefreshAction(item);
                Generate.ToolTip = GameActions.ActionHint;
                actionGuidance.Text = note ?? UiText.Catalog.PrepareHereThenClickRunBelow;
                return;
            }
            var hint = !grant ? UiText.Catalog.ManualCatalogAction : item.Page switch
            {
                PageGiveItem => UiText.Catalog.QuickGrantItem(target),
                PageGiveWeapon => UiText.Catalog.QuickGrantWeapon(target),
                _ => UiText.Catalog.QuickGrantAvatar(target)
            };
            if (grant)
            {
                if (item.Page is PageAvatar && !IsShen) note = null;
                string amount = fields.TryGetValue("Amount", out var field) && int.TryParse(field.Input.Text, out int n) &&
                    n >= field.Min && n <= field.Max ? "  × " + n : "";
                Generate.Content = UiText.Catalog.GrantNow + amount;
            }
            Generate.ToolTip = hint;
            actionGuidance.Text = note == null ? hint : note + "\n" + hint;
        }

        private Action CaptureCatalogAction(Entry item, bool fromRow)
        {
            var source = Results.ItemsSource;
            bool grant = SingleGrant(item, fromRow);
            return QuickInput.Capture(this, () =>
            {
                if (Results.ItemsSource != source || item != selectedEntry || item != Results.SelectedItem ||
                    !Generate.IsVisible || !Generate.IsEnabled || grant != SingleGrant(item, fromRow)) return;
                if (grant && AutoExecute) QuickAction(MakeCommand);
                else if (!fromRow) MakeCommand();
            });
        }

        private void WireCatalogActions()
        {
            Action pending = null;
            Generate.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount > 1) e.Handled = true;
                else pending = CaptureCatalogAction(selectedEntry, false);
            };
            Generate.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Space or Key.Enter)) return;
                if (e.IsRepeat) e.Handled = true;
                else pending = CaptureCatalogAction(selectedEntry, false);
            };
            Generate.Click += (_, _) =>
            {
                var run = pending ?? CaptureCatalogAction(selectedEntry, false);
                pending = null;
                run();
            };
            BindGrantRows(Results);
            BindGrantRows(cards);
        }

        private void BindGrantRows(ListBox view)
        {
            Entry first = null;
            Action apply = null;
            bool released = false, second = false;
            void Reset()
            {
                first = null;
                apply = null;
                released = second = false;
            }
            Entry Hit(MouseButtonEventArgs e) => e.ChangedButton == MouseButton.Left &&
                Keyboard.Modifiers == ModifierKeys.None &&
                view.InputHitTest(e.GetPosition(view)) is FrameworkElement { DataContext: Entry entry } ? entry : null;
            view.MouseLeave += (_, _) => Reset();
            view.IsVisibleChanged += (_, _) => Reset();
            view.PreviewMouseDown += (_, e) =>
            {
                var item = AutoExecute ? Hit(e) : null;
                second = e.ClickCount == 2 && released && item != null && item == first && item == selectedEntry;
                released = false;
                if (second) return;
                first = e.ClickCount == 1 && SingleGrant(item, true) ? item : null;
                apply = first == null ? null : CaptureCatalogAction(first, true);
            };
            view.PreviewMouseUp += (_, e) =>
            {
                if (first == null) return;
                released = Hit(e) == first;
                if (released && !second) return;
                // Let WPF finish selection and release the card button's capture.
                if (released) Dispatcher.InvokeAsync(apply, DispatcherPriority.Input);
                Reset();
            };
        }
    }
}
