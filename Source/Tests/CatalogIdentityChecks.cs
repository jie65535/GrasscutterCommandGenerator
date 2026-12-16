// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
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

                Search();
                Filter.Text = "ID: 10000106";
                Check(selectedEntry?.Key == "Avatar/4106" && catalogObjective.Text.Contains("10000106") &&
                    Results.Items.Cast<Entry>().All(entry => entry.Key != "Item/4106"), "full avatar ID");
                Filter.Text = "4106";
                Check(selectedEntry?.Key == "Avatar/4106" &&
                    Results.Items.Cast<Entry>().Any(entry => entry.Key == "Item/4106"),
                    "short ID preserves same-name item");
                form.SelectPage(form.Pages[nameof(PageGiveItem)]);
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
                Check(actionGuidance.Text == UiText.Catalog.TargetSelectedCharacter, "selected avatar scope");
                Choose(1);
                Check(actionGuidance.Text == UiText.Catalog.TargetAllCharacters, "all avatars scope");
                Choose(3);
                Check(actionGuidance.Text == UiText.Catalog.TargetActiveCharacter, "active avatar scope");
                Choose(0);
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
