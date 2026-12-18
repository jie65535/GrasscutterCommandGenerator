// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void RunInventoryChecks()
        {
            static void Check(bool condition, string name)
            {
                if (!condition) throw new InvalidOperationException("Inventory review · " + name);
            }

            var labels = new CommandLabels();
            var items = new[] { "/give 201 x1 | /clear wp lv90 r5 5* @12345", "  CLEAR art | /clear mat" };
            var review = new InventoryReview(items);
            Check(review.Total == 4 && review.Entries.Count == 3 && review.Entries[0].Contains("@12345") &&
                review.Entries[2].Contains("/clear mat") && review.HasCleanup && !review.HasGive, "review the entire batch");
            Check(ConfirmInventoryChanges(new[] { "give 201 x1", "/clearance", "/tell clear all", "clearall", "/weather clear",
                "/tell @123 give weapons x9", "tell /give avatars", "/give 1002 lv80 c3", "give 11501 x1 lv90 r5",
                "give weaponsmith", "give avatars2", "give", "give @123", "give 201 avatars" }),
                "ordinary actions never prompt");
            Check(new InventoryReview(new[] { " ///clear @123 custom " }).Entries.Single().Contains("@123"), "unfamiliar parameters");
            var bulk = new InventoryReview(new[] { "/give avatars lv85 c2 sl7 @12345 | /give weapons x3 lv90 r5",
                " ///GIVE @23456  lv50  AVATARS c0 ", "/item weapons extra", "/give all" });
            Check(bulk.HasGive && !bulk.HasCleanup && !bulk.Notice.Contains(InventoryReview.Warning) &&
                bulk.Entries.Count == 5 && bulk.Entries[0].Contains("UID 12345") && bulk.Entries[0].Contains(labels.AllCharacters) &&
                bulk.Entries[0].Contains("Lv.85") && bulk.Entries[0].Contains("sl7 @12345"), "bulk avatar scope and target");
            Check(bulk.Entries[1].Contains(labels.AllWeapons) && bulk.Entries[1].Contains("× 3") &&
                bulk.Entries[1].Contains("Lv.90") && !bulk.Entries[1].Contains("UID 12345") &&
                bulk.Entries[2].Contains("UID 23456") && bulk.Entries[2].Contains("Lv.50") &&
                bulk.Entries[3].Contains("/item weapons extra"), "independent targets, reordered and unknown parameters");
            var mixed = new InventoryReview(new[] { "/tell name give weapons | /give avatars lv90 c6", "/clear wp | /give weapons x2 lv80 r4 @34567" });
            Check(mixed.HasCleanup && mixed.HasGive && mixed.Notice.Contains(InventoryReview.Warning) && mixed.Total == 4 &&
                mixed.Entries.Count == 3 && mixed.Entries[0].StartsWith("2.") && mixed.Entries[2].Contains("UID 34567"),
                "one review preserves positions across mixed requests");
            Check(CommandPreview.Friendly(items[0], labels).Contains(InventoryReview.Warning), "preview includes warning");
            Check(CommandPreview.Friendly("team remove 2 @12345", labels).Contains("2"), "position");
            Check(CommandPreview.Friendly("team remove last", labels) != null, "last position");
            Check(CommandPreview.Friendly("team remove 1002", labels).Contains("1002"), "check slot");
            foreach (var family in new[] { ServerFamily.Grasscutter, ServerFamily.LunaGC })
            {
                Check(CommandPreview.Friendly("team add 1002", labels, family) == null &&
                    CommandPreview.Friendly("team add 4104", labels, family) == null, "do not mislabel /give IDs");
                foreach (int id in Game.GameData.Avatars.Ids)
                {
                    int full = Game.CatalogTraits.Character(id).FullId;
                    int number = full is >= 10_000_001 and <= 10_000_999 ? full - 10_000_000 : full;
                    string name = Game.GameData.Avatars[id];
                    Check(CommandPreview.Friendly("team add " + number, labels, family)?.Contains(name) == true &&
                        CommandPreview.Friendly("team add " + full, labels, family)?.Contains(name) == true,
                        "team member " + id);
                }
            }
            Check(CommandPreview.Friendly("team remove 1-3", labels) == null, "custom syntax stays literal");

            // Exercise both answers without an API client. Position the HWND before it opens.
            foreach (var batch in new[] { review, bulk, mixed })
            foreach (bool proceed in new[] { false, true })
            {
                var dialog = InventoryNotice(batch);
                var panel = (StackPanel)dialog.Content;
                Check(dialog.Title == batch.Title && panel.Children.OfType<TextBlock>().First().Text == batch.Summary &&
                    panel.Children.OfType<TextBlock>().Last().Text == batch.Notice, "scope in confirmation");
                dialog.WindowStartupLocation = WindowStartupLocation.Manual;
                dialog.Left = SystemParameters.VirtualScreenLeft - 2000;
                dialog.Top = SystemParameters.VirtualScreenTop;
                dialog.Opacity = 0;
                var buttons = ((StackPanel)dialog.Content).Children.OfType<StackPanel>().Single().Children.OfType<Button>().ToArray();
                Check(buttons.Length == 2 && buttons[0].IsCancel && buttons[0].IsDefault && !buttons[1].IsDefault, "safe default");
                dialog.ContentRendered += (_, _) => buttons[proceed ? 1 : 0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(dialog.ShowDialog() == proceed, "review result");
            }
            Console.WriteLine("Inventory and team preview checks passed");
        }
    }
}
