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
        internal async Task RunCatalogIdentityChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Catalog identity " + name);
            }

            var quality = weaponQuality;
            var oldVisits = catalogVisits.ToArray();
            var oldQueue = form.CommandQueue.Count;
            var oldAction = form.CommandText;
            try
            {
                weaponQuality = 0;
                form.SelectPage(form.Pages[nameof(PageGiveWeapon)]);
                scope = 0;
                subgroup = null;
                Filter.Clear();
                Filter.Text = "1150";
                Check(Results.Items.Count > 1 && selectedEntry == null && !Generate.IsEnabled &&
                    SelectionName.Text == UiText.Catalog.NoExactID, "partial ID needs an explicit choice");
                QueueSelection();
                Check(form.CollectGenerated(MakeCommand).Length == 0 && form.CommandQueue.Count == oldQueue,
                    "partial ID cannot be queued or prepared");
                Results.SelectedIndex = 0;
                Check(selectedEntry?.Id.StartsWith("1150") == true && Generate.IsEnabled, "manual selection");
                foreach (var term in new[] { "#1150", "ID: 1150", "編號：１１５０" })
                {
                    Filter.Text = term;
                    Check(Results.Items.Count == 0 && Filter.Text == term && selectedEntry == null &&
                        !Generate.IsEnabled && !Generate.IsVisible, "missing exact ID " + term);
                }
                Filter.Text = "＃１１５０１";
                Check(selectedEntry?.Key == "Weapon/11501" && Results.Items.Count == 1, "exact full-width label");
                Check(SingleGrant(selectedEntry, true) && SingleGrant(selectedEntry, false),
                    "the weapon row and grant button both target one weapon");
                const string target = "UID 654321";
                ShowGrantAction(selectedEntry, target);
                Check(Generate.Content.ToString().StartsWith(UiText.Catalog.GrantNow) &&
                    actionGuidance.Text == UiText.Catalog.QuickGrantWeapon(target), "weapon double-click hint");
                var grant = CaptureCatalogAction(selectedEntry, false);
                var all = Parameters.Children.OfType<CheckBox>().Single();
                all.IsChecked = true;
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShowGrantAction(selectedEntry, target);
                Check(!SingleGrant(selectedEntry, true) && !SingleGrant(selectedEntry, false) &&
                    actionGuidance.Text.Contains(UiText.Catalog.ManualCatalogAction) &&
                    actionGuidance.Text.Contains(UiText.Catalog.BulkGrantsIgnoreTheCurrentSearchAnd) &&
                    form.CollectGenerated(grant).Length == 0, "a pending click cannot become a bulk weapon grant");
                all.IsChecked = false;
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Filter.Text = "11509";
                Check(form.CollectGenerated(grant).Length == 0, "a pending grant never follows a new selection");

                Search();
                Filter.Text = "#11501";
                Check(selectedEntry?.Key == "Weapon/11501" && !SingleGrant(selectedEntry, true) &&
                    !SingleGrant(selectedEntry, false), "global results keep their navigation gesture");
                Filter.Text = "ID: 10000106";
                Check(selectedEntry?.Key == "Avatar/4106" && catalogObjective.Text.Contains("10000106") &&
                    Results.Items.Cast<Entry>().All(entry => entry.Key != "Item/4106"), "full avatar ID");
                Filter.Text = "4106";
                Check(selectedEntry?.Key == "Avatar/4106" &&
                    Results.Items.Cast<Entry>().Any(entry => entry.Key == "Item/4106"),
                    "short ID preserves same-name item");
                form.SelectPage(form.Pages[nameof(PageGiveItem)]);
                var items = (PageGiveItem)current;
                bool drop = items.DropMode;
                try
                {
                    items.DropMode = false;
                    Filter.Text = "202";
                    ShowGrantAction(selectedEntry, target);
                    Check(SingleGrant(selectedEntry, true) && SingleGrant(selectedEntry, false),
                        "single item grant");
                    Check(actionGuidance.Text == UiText.Catalog.QuickGrantItem(target), "item double-click hint");
                    ShowGrantAction(selectedEntry, null);
                    Check(actionGuidance.Text == UiText.Catalog.PrepareHereThenClickRunBelow &&
                        Generate.Content.ToString().StartsWith(GameActions.GiveItem), "turning off auto-run restores preview");
                    var prepare = CaptureCatalogAction(selectedEntry, false);
                    items.DropMode = true;
                    ShowGrantAction(selectedEntry, target);
                    Check(!SingleGrant(selectedEntry, true) && !SingleGrant(selectedEntry, false) &&
                        actionGuidance.Text == UiText.Catalog.ManualCatalogAction &&
                        form.CollectGenerated(prepare).Length == 0, "a pending grant cannot turn into a drop");
                }
                finally { items.DropMode = drop; }
                Filter.Text = "10000106";
                Check(Results.Items.Cast<Entry>().All(entry => entry.Id == "10000106"),
                    "character lookup never substitutes an inventory item");

                form.SelectPage(form.Pages[nameof(PageAvatar)]);
                scope = 0;
                subgroup = null;
                Filter.Text = "ＩＤ：１００００００２";
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(selectedEntry?.Key == "Avatar/1002" && Filter.Text == "ＩＤ：１００００００２",
                    "old full avatar ID remains visible");
                var panel = Parameters.Children.OfType<AvatarInspector>().Single();
                var actions = (System.Windows.Controls.Primitives.UniformGrid)panel.Children[0];
                void Choose(int index) => ((System.Windows.Controls.Button)actions.Children[index])
                    .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                void CheckScope(string title)
                {
                    Check(avatarScopeTitle.IsVisible && avatarScopeTitle.Text == title && avatarScopeIcon.Child != null &&
                        !catalogArt.IsVisible && !SelectionType.IsVisible && !SelectionName.IsVisible && !catalogPin.IsVisible &&
                        !catalogObjective.IsVisible && selectedEntry.Key == "Avatar/1002" && !SingleGrant(selectedEntry, false),
                        "scope replaces selected character details · " + title);
                }
                string fullId = catalogObjective.Text;
                var pin = catalogPin.Content;
                Check(actionGuidance.Text == UiText.Catalog.TargetSelectedCharacter && SingleGrant(selectedEntry, false) &&
                    !SingleGrant(selectedEntry, true), "only the explicit grant button can give a character");
                ShowGrantAction(selectedEntry, target);
                Check(Equals(Generate.Content, UiText.Catalog.GrantNow) &&
                    actionGuidance.Text == UiText.Catalog.QuickGrantAvatar(target), "character button hint");
                Choose(1);
                CheckScope(UiText.Catalog.TargetAllCharacters);
                ShowGrantAction(selectedEntry, target);
                Check(actionGuidance.Text == UiText.Catalog.ManualCatalogAction, "bulk grant review without repeated scope");
                Choose(2);
                CheckScope(UiText.Catalog.TargetTraveler);
                var elements = ((Panel)panel.Children[2]).Children.OfType<TravelerElementPicker>().Single();
                Check(!Generate.IsEnabled && avatarScopeIcon.Child is Grid travelers && travelers.Children.Count == 2 &&
                    form.CollectGenerated(MakeCommand).Length == 0, "no implicit traveler element");
                var options = elements.Choices.Children.OfType<RadioButton>().ToArray();
                Check(options.Length == 8, "all traveler elements");
                foreach (var option in options)
                {
                    var element = (AvatarElement)option.Tag;
                    if (element != AvatarElement.Unknown)
                        Check(option.Content is Image { Source: { } icon } && icon == BuiltInImages.Element(element),
                            "traveler icon " + element);
                    option.IsChecked = true;
                    Check(options.Count(button => button.IsChecked == true) == 1 && Generate.IsEnabled &&
                        form.CommandText == oldAction && form.CommandQueue.Count == oldQueue, "explicit selection only");
                    var argument = element switch
                    {
                        AvatarElement.Pyro => "fire", AvatarElement.Hydro => "water",
                        AvatarElement.Anemo => "wind", AvatarElement.Electro => "electro",
                        AvatarElement.Dendro => "grass", AvatarElement.Cryo => "ice",
                        AvatarElement.Geo => "rock", AvatarElement.Unknown => "white",
                        _ => throw new InvalidOperationException()
                    };
                    string expected = Forms.FormMain.OpenCommandTarget(Family).WithTarget("/se " + argument);
                    Check(form.CollectGenerated(MakeCommand).Single() == expected, "traveler action " + element);
                }
                Choose(3);
                CheckScope(UiText.Catalog.TargetActiveCharacter);
                Choose(4);
                CheckScope(UiText.Catalog.TargetActiveCharacter);
                var recipients = (Panel)((Panel)panel.Children[2]).Children[0];
                ((Button)recipients.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckScope(UiText.Catalog.TargetAllCharacters);
                ((Button)recipients.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckScope(UiText.Catalog.TargetActiveCharacter);
                Choose(5);
                CheckScope(UiText.Catalog.TargetActiveCharacter);
                Choose(0);
                Check(!avatarScopeHeader.IsVisible && catalogArt.IsVisible && catalogArt.IconKey == selectedEntry.Key &&
                    catalogPin.IsVisible && Equals(catalogPin.Content, pin) && SelectionType.IsVisible &&
                    SelectionName.Text == selectedEntry.Primary && catalogObjective.IsVisible && catalogObjective.Text == fullId &&
                    SingleGrant(selectedEntry, false), "restored character, ID, pin and grant");
                Check(form.CommandQueue.Count == oldQueue && form.CommandText == oldAction,
                    "search leaves pending work unchanged");
            }
            finally
            {
                form.SelectPage(form.Home);
                weaponQuality = quality;
                catalogVisits.Clear();
                foreach (var visit in oldVisits) catalogVisits.Add(visit.Key, visit.Value);
            }
        }
    }
}
