// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunHomeChecks()
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Home · " + name);
            }
            static IEnumerable<DependencyObject> Parts(DependencyObject root)
            {
                yield return root;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                    foreach (var part in Parts(VisualTreeHelper.GetChild(root, i))) yield return part;
            }
            async Task Layout()
            {
                UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                UpdateLayout();
            }

            var original = pins.ToArray();
            var savedPins = Settings.Default.JournalPins;
            var history = visits.ToArray();
            bool expanded = ToolShelf.IsExpanded;
            double width = Width, height = Height;
            try
            {
                form.SelectPage(form.Home);
                Width = 915;
                Height = 558;
                pins.Clear();
                pins.AddRange(new[] { nameof(PageGiveItem), nameof(PageAvatar), nameof(PageGiveArtifact), nameof(PageGiveWeapon) });
                RefreshCards();
                ToolShelf.IsExpanded = false;
                await Layout();
                Check(Dashboard.ScrollableHeight <= 1, "four shortcuts and tools header fit");
                var icons = Parts(Launchers).OfType<StudioIcon>().ToList();
                Check(icons.Select(i => i.IconKey.Split('/')[0]).SequenceEqual(new[] { "Item", "Avatar", "Artifact", "Weapon" }),
                    "shortcut icon categories");
                var cards = Launchers.Children.Cast<Button>().ToArray();
                form.NavigateTo<PageSettings>();
                form.SelectPage(form.Home);
                await Layout();
                Check(Launchers.Children.Cast<Button>().SequenceEqual(cards), "preserve shortcuts on return");
                ToolShelf.IsExpanded = true;
                await Layout();
                icons.AddRange(Parts(Editors).OfType<StudioIcon>());
                Check(icons.Count == 10 && icons.All(i => OnlineIcons.IsBundled(i.IconKey)), "embedded icons");
                for (int i = 0; i < 80 && icons.Any(icon => icon.Source == null); i++) await Task.Delay(25);
                Check(icons.All(i => i.Source != null), "offline decoding");
                Check(Editors.TranslatePoint(new Point(0, Editors.ActualHeight), Dashboard).Y <= Dashboard.ActualHeight + 1,
                    "tools revealed on expand");
                var defaults = pins.ToArray();
                pins.Clear();
                pins.AddRange(visiblePages.Where(p => !(p is PageHome)).Select(p => p.Name));
                RefreshCards();
                await Layout();
                var all = Parts(Launchers).OfType<StudioIcon>().ToList();
                Check(all.Count == pins.Count && all.Count >= 20 && all.All(i => OnlineIcons.IsBundled(i.IconKey)),
                    "every pinnable module has a local game icon");
                Check(all.Select(i => i.IconKey).Distinct().Count() == pins.Count, "distinct game icons for pinned modules");
                for (int i = 0; i < 80 && all.Any(icon => icon.Source == null); i++) await Task.Delay(25);
                Check(all.All(i => i.Source != null), "all pinned game icons decode offline");
                pins.Clear();
                pins.AddRange(defaults);
                pins.RemoveAt(2);
                RefreshCards();
                await Layout();
                Check(Launchers.Columns == 3, "three pins");
                pins.Clear();
                RefreshCards();
                Check(Launchers.Children.Count == 1, "empty dashboard customization");
                var shortcut = form.Pages[nameof(PageHotKey)];
                TogglePin(shortcut);
                Check(Launchers.Children.OfType<Button>().Single().Tag == shortcut, "pin a shortcut");
                var pages = visiblePages.ToArray();
                try
                {
                    PopulateNavigation(pages.Where(p => p != shortcut));
                    Check(Launchers.Children.OfType<Button>().Single().Tag == null, "hide a pinned module");
                }
                finally { PopulateNavigation(pages); }
                Check(Launchers.Children.OfType<Button>().Single().Tag == shortcut, "restore a pinned module");
                TogglePin(shortcut);
                Check(Launchers.Children.OfType<Button>().Single().Tag == null, "unpin a shortcut");

                form.SelectPage(form.Pages[nameof(PageSpawn)]);
                await Layout();
                T Field<T>(string id) where T : FrameworkElement =>
                    Parts(EditorSlot).OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == id);
                var positionPanel = Field<Expander>("SpawnPosition");
                var combatPanel = Field<Expander>("SpawnCombat");
                Check(!positionPanel.IsExpanded && !combatPanel.IsExpanded, "optional spawn settings begin folded");
                positionPanel.IsExpanded = true;
                await Layout();
                TextBox[] VisibleAxes() => Parts(EditorSlot).OfType<TextBox>()
                    .Where(b => b.IsVisible && AutomationProperties.GetLabeledBy(b) is TextBlock { Text: "X" or "Y" or "Z" }).ToArray();
                var axes = VisibleAxes();
                Check(axes.Length == 3 && axes.All(b => b.ActualWidth >= 100), "readable coordinates");
                Check(axes.Select(b => b.TranslatePoint(new Point(), EditorSlot).Y).Distinct().Count() == 3, "stacked axes");
                Width = 1550;
                await Layout();
                Check(axes.All(b => b.IsVisible && b.ActualWidth >= 100) &&
                    axes.Select(b => b.TranslatePoint(new Point(), EditorSlot).Y).Distinct().Count() == 1, "same inputs in one row");
                Width = 915;
                var tabs = Parts(EditorSlot).OfType<StackPanel>().Single(p => AutomationProperties.GetAutomationId(p) == "TCSpawnSettings");
                var buttons = ((Panel)tabs.Children[0]).Children.OfType<Button>().ToArray();
                buttons.Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Layout();
                var rotation = VisibleAxes();
                Check(rotation.Length == 3 && rotation.All(b => b.ActualWidth >= 100) && !rotation.Intersect(axes).Any(),
                    "rotation controls on the third tab");
                buttons.First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Layout();
                Check(VisibleAxes().SequenceEqual(axes), "coordinate controls survive tab changes");
                form.CollectGenerated(() => axes[0].Text = "123");
                positionPanel.IsExpanded = false;
                Check(AutomationProperties.GetName(positionPanel).Contains("123"), "collapsed coordinates disclose active values");
                form.SelectPage(form.Pages[nameof(PageMail)]);
                await Layout();
                var recipient = Parts(EditorSlot).OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == "LblMailRecipientLabel");
                Check(recipient.ActualHeight <= recipient.FontSize * 2, "recipient label stays on one line");
                var uid = Field<TextBox>("NUDMailRecipient");
                var prepare = Field<Button>("BtnSendMail");
                var player = Field<RadioButton>("RbMailSendToPlayer");
                var everyone = Field<RadioButton>("RbMailSendToAll");
                string Caption() => ((TextBlock)prepare.Content).Text;
                string broadcast = Caption();
                Check(everyone.IsChecked == true && !uid.IsVisible && !broadcast.Contains("UID"), "broadcast hides UID");
                player.IsChecked = true;
                await Layout();
                Check(uid.IsVisible && Caption().Contains("UID"), "single player address");
                string originalAddress = uid.Text;
                foreach (var invalid in new[] { "0", "", "42x", "2147483648" })
                {
                    uid.Text = invalid;
                    Check(!prepare.IsEnabled && Caption() != broadcast, "invalid UID cannot become a broadcast");
                }
                uid.Text = "12345";
                Check(prepare.IsEnabled && Caption().Contains("12345"), "specific mail names recipient");
                uid.Text = originalAddress;
                everyone.IsChecked = true;
                Check(!uid.IsVisible && Caption() == broadcast, "return to broadcast explicitly");
                var available = Field<ListBox>("ListMailSelectableItems");
                var expectedItems = GameData.Items.AllLines.Concat(GameData.Weapons.Lines)
                    .Concat(GameData.Artifacts.Lines).OrderBy(ItemMap.ToId).ToArray();
                Check(available.Items.Cast<string>().SequenceEqual(expectedItems) &&
                    form.Pages[nameof(PageMail)].ResourceList.Items.Cast<string>().SequenceEqual(expectedItems),
                    "complete localized mail attachment list in numeric ID order");
                var attach = Field<Button>("BtnAddMailItem");
                var attachments = Field<ListBox>("ListMailItems");
                var remove = Field<Button>("BtnDeleteMailItem");
                Check(!attachments.IsVisible && !remove.IsVisible, "no empty attachment list");
                available.SelectedIndex = 0;
                Check(attach.IsEnabled && attach.TranslatePoint(new Point(), EditorSlot).X >= EditorSlot.ActualWidth / 2,
                    "attach alongside item options");
                attach.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Layout();
                Check(attachments.IsVisible && attachments.Items.Count == 1, "attached to draft");
                attachments.SelectedIndex = 0;
                remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!attachments.IsVisible && attachments.Items.Count == 0, "remove from draft");
                form.SelectPage(form.Pages[nameof(PageSpawn)]);
                await Layout();
                Check(Field<Expander>("SpawnPosition").IsExpanded && VisibleAxes()[0].Text == "123",
                    "existing coordinates remain obvious after a page change");
                form.CollectGenerated(() => VisibleAxes()[0].Text = "0");
            }
            finally
            {
                pins.Clear();
                pins.AddRange(original);
                Settings.Default.JournalPins = savedPins;
                Width = width;
                Height = height;
                ToolShelf.IsExpanded = expanded;
                form.SelectPage(form.Home);
                RefreshCards();
                visits.Clear();
                visits.AddRange(history);
                await Layout();
            }
        }
    }
}
