// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

using GrasscutterTools.Game;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private async Task CheckAvatarFilters()
        {
            static void Check(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException("Character filters · " + message);
            }

            static void Toggle(Panel panel, object tag)
            {
                var button = panel.Children.OfType<ToggleButton>().Single(child => Equals(child.Tag, tag));
                ((IToggleProvider)new ToggleButtonAutomationPeer(button)).Toggle();
            }

            var page = form.Pages[nameof(PageAvatar)];
            bool Has(int id) => Results.Items.OfType<Entry>().Any(item => item.Id == id.ToString());
            form.SelectPage(form.Home);
            var visits = catalogVisits.ToArray();
            var command = form.CommandText;
            int count = form.CommandQueue.Count;
            try
            {
                catalogVisits.Clear();
                form.SelectPage(page);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var bar = avatarFilters;
                Check(bar.IsVisible && !bar.Active && Has(1005) && Has(1007), "unfiltered travelers");
                foreach (int id in GameData.Avatars.Ids.Where(id => id is not (1005 or 1007)))
                    Check(AvatarTags.Element(id) != AvatarElement.Unknown && AvatarTags.Roles(id) != AvatarRole.None,
                        "missing metadata for " + id);
                Toggle(bar.Weapons, 15);
                Check(Has(1060) && !Has(1054) && !Has(1005) && bar.Reset.IsEnabled, "bow only");
                Toggle(bar.Weapons, 14);
                Check(Has(1060) && Has(1054) && !Has(1002), "bow or catalyst");
                bar.Clear();
                Toggle(bar.Elements, AvatarElement.Hydro);
                Check(Has(1054) && Has(1060) && !Has(1002) && !Has(1007), "Hydro only");
                Check(selectedEntry == null && !Generate.IsEnabled, "a different grant must not be armed");
                Toggle(bar.Roles, AvatarRole.Heal);
                Check(Has(1014) && Has(1054) && !Has(1060), "Hydro and healing");
                Toggle(bar.Elements, AvatarElement.Anemo);
                Check(Has(1003) && Has(1014) && !Has(1022), "Hydro or Anemo and healing");
                Toggle(bar.Roles, AvatarRole.Support);
                Check(Has(1022) && Has(1003) && !Has(1030), "role alternatives");
                Toggle(bar.Roles, AvatarRole.Support);
                Toggle(bar.Weapons, 14);
                Check(!Has(1003) && Has(1014) && Has(1054) && !Has(1060), "combine element, role and weapon");
                Filter.Text = "10000054";
                Check(selectedEntry?.Id == "1054", "full ID plus filters");
                form.SelectPage(form.Pages[nameof(PageGiveWeapon)]);
                Check(!bar.IsVisible, "weapon scope");
                form.SelectPage(page);
                Check(bar.Active && selectedEntry?.Id == "1054" && Filter.Text == "10000054", "return to filtered page");
                Check(bar.Selection.Includes(14) && !bar.Matches(1003), "restore weapon choice");
                Filter.Text = "1002";
                Check(selectedEntry == null && Results.Items.Count == 0 && retrySearch.IsVisible, "no stale action");
                retrySearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!bar.Active && selectedEntry?.Id == "1002" && Filter.Text == "1002", "clear filters only");

                Toggle(bar.Elements, AvatarElement.Cryo);
                Search();
                Check(!bar.IsVisible && !HasAvatarFilters, "global search does not inherit filters");
                Filter.Text = "10000054";
                OpenSelectedPage(Results.Items.OfType<Entry>().Single(e => e.Key == "Avatar/1054"));
                Check(!bar.Active && selectedEntry?.Id == "1054", "direct link clears filters");

                PickLoadoutCharacter();
                var picker = loadoutPicker;
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Toggle(picker.AvatarFacetBar.Elements, AvatarElement.Hydro);
                Toggle(picker.AvatarFacetBar.Roles, AvatarRole.Heal);
                picker.Query.Text = "1054";
                Toggle(picker.AvatarFacetBar.Weapons, 15);
                Check(picker.Characters.Items.Count == 0, "exclude Kokomi while filtering for bows");
                Toggle(picker.AvatarFacetBar.Weapons, 14);
                Check(picker.Characters.Items.Count == 1, "allow catalyst users in the picker");
                picker.Query.Text = "1002";
                Check(picker.Characters.SelectedIndex == -1 && picker.Characters.Items.Count == 0, "no hidden picker row");
                picker.Query.Text = "1054";
                SelectLoadoutCharacter(1054);
                Check(EditorSlot.Content == loadoutEditor && loadoutEditor.CharacterId == 1054, "open build");
                Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(EditorSlot.Content == picker && picker.AvatarFacetBar.Active && picker.Query.Text == "1054" &&
                    picker.FirstMatch == 1054, "back restores character list, query and filters");
                picker.Query.Text = "1002";
                picker.AvatarFacetBar.Clear();
                Check(picker.Characters.Items.Count == 1 && picker.FirstMatch == 1002,
                    "picker keeps query when clearing facets");
                picker.Query.Text = "10000054";
                Check(picker.Characters.Items.Count == 1 && picker.FirstMatch == 1054,
                    "full avatar ID in loadout picker");
                Toggle(picker.AvatarFacetBar.Elements, AvatarElement.Cryo);
                Check(picker.Empty.IsVisible, "no matching loadout character");
                picker.Clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!picker.AvatarFacetBar.Active && picker.Query.Text.Length == 0 && !picker.Empty.IsVisible &&
                    picker.MatchCount == GameData.Avatars.Ids.Count(), "clear all loadout search criteria");
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var rows = picker.Characters;
                Check(rows.Items.Count > 1 && rows.ItemContainerGenerator.ContainerFromIndex(0) != null &&
                    rows.ItemContainerGenerator.ContainerFromIndex(rows.Items.Count - 1) == null, "only visible rows are built");
                var last = rows.Items[rows.Items.Count - 1];
                rows.ScrollIntoView(last);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(rows.ItemContainerGenerator.ContainerFromItem(last) != null, "last row accessible");
                SelectLoadoutCharacter(1002);
                Check(EditorSlot.Content == loadoutEditor && loadoutEditor.CharacterId == 1002, "switch to a second build");
                Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(EditorSlot.Content == picker && rows.ItemContainerGenerator.ContainerFromItem(last) != null &&
                    rows.ItemContainerGenerator.ContainerFromIndex(0) == null, "back keeps scroll position");
                Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!InLoadout, "back from list exits loadouts");
                Check(current == page && selectedEntry?.Key == "Avatar/1054", "picker returns to character page");
                Toggle(bar.Elements, AvatarElement.Hydro);
                Filter.Text = "1054";
                OpenLoadout(1054);
                Check(EditorSlot.Content == loadoutEditor && loadoutEditor.CharacterId == 1054, "open from catalog");
                Search();
                Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(EditorSlot.Content == loadoutEditor && InLoadout, "global search suspends editor");
                Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(current == page && bar.Active && selectedEntry?.Key == "Avatar/1054" && Filter.Text == "1054",
                    "direct navigation restores catalog instead of an unrelated picker");
                Search();
                Filter.Text = "10000002";
                Results.SelectedItem = Results.Items.OfType<Entry>().Single(e => e.Key == "Avatar/1002");
                OpenLoadout(1002);
                Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(CatalogView.IsVisible && current == null && selectedEntry?.Key == "Avatar/1002" && Filter.Text == "10000002",
                    "return to original search result");
                Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(current == page && !InLoadout, "no editor loop on a second back");
                Check(form.CommandText == command && form.CommandQueue.Count == count, "no change to command or queue");
            }
            finally
            {
                form.SelectPage(form.Home);
                catalogVisits.Clear();
                foreach (var visit in visits) catalogVisits[visit.Key] = visit.Value;
            }
        }
    }
}
