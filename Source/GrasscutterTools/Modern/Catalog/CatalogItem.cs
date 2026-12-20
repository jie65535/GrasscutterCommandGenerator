// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private bool showItemRecords;

        private bool UseItemTools(PageGiveItem page, int id, int amount, int level)
        {
            if (category != nameof(PageGiveItem)) return false;
            page.SyncItemInputs(amount, level);
            if (!page.DropMode) return false;
            page.BuildItemCommand(page.SetCommand, id, amount, level);
            return true;
        }

        private void AddItemTools(PageGiveItem page)
        {
            if (category != nameof(PageGiveItem) || selectedEntry is not Entry item || !int.TryParse(item.Id, out int id)) return;
            var amount = fields["Amount"];
            var level = fields["Level"];
            Button ActionButton(string caption)
            {
                var button = new Button
                {
                    Content = caption, FontSize = 13, Margin = new Thickness(2,0,2,0),
                    Padding = new Thickness(4,6,4,6)
                };
                button.SetResourceReference(BackgroundProperty, "Paper");
                return button;
            }

            var give = ActionButton(UiText.Catalog.GiveItem);
            var drop = ActionButton(UiText.Catalog.Drop);
            Parameters.Children.Insert(0, new UniformGrid
            {
                Rows = 1, Margin = new Thickness(-2,8,-2,0), Children = { give, drop }
            });

            var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
            Parameters.Children.Insert(1, new Border
            {
                Child = preview, Margin = new Thickness(2,5,2,0)
            });
            var save = ActionButton(UiText.Catalog.SavePreset);
            var capture = ActionButton(UiText.Catalog.SaveAction);
            capture.ToolTip = UiText.Catalog.SaveTheExactTextInTheCommand;
            var savedPanel = new StackPanel();
            var expand = new Expander { Content = savedPanel, Margin = new Thickness(0,5,0,0), IsExpanded = showItemRecords };
            expand.Expanded += (_, _) => showItemRecords = true;
            expand.Collapsed += (_, _) => showItemRecords = false;
            Parameters.Children.Add(expand);
            savedPanel.Children.Add(new UniformGrid
            {
                Rows = 1, Margin = new Thickness(-2,0,-2,12), Children = { save, capture }
            });

            string PreviewCommand()
            {
                if (!int.TryParse(amount.Input.Text, out int count) || count < amount.Min || count > amount.Max ||
                    !int.TryParse(level.Input.Text, out int lv) || lv < level.Min || lv > level.Max) return null;
                string command = null;
                page.BuildItemCommand((verb, args) => command = $"{verb} {args}", id, count, lv);
                return Forms.FormMain.OpenCommandTarget(Family).WithTarget(command);
            }

            void UpdatePreview()
            {
                var command = PreviewCommand();
                save.IsEnabled = command != null;
                preview.SetResourceReference(ForegroundProperty, "Subtle");
                preview.Text = page.DropMode
                    ? UiText.Catalog.PickUpTheItemsNearYourCharacter
                    : UiText.Catalog.ThePlayerGetsTheItemsDirectly;
                preview.ToolTip = command;
            }

            void Mode(bool useDrop)
            {
                page.DropMode = useDrop;
                RefreshAction(item);
                RefreshCatalogQuickHint();
                give.SetResourceReference(BackgroundProperty, useDrop ? "Paper" : "Selection");
                drop.SetResourceReference(BackgroundProperty, useDrop ? "Selection" : "Paper");
                give.SetResourceReference(ForegroundProperty, useDrop ? "Ink" : "Accent");
                drop.SetResourceReference(ForegroundProperty, useDrop ? "Accent" : "Ink");
                give.FontWeight = useDrop ? FontWeights.Normal : FontWeights.SemiBold;
                drop.FontWeight = useDrop ? FontWeights.SemiBold : FontWeights.Normal;
                UpdatePreview();
            }

            amount.Input.TextChanged += (_, _) => UpdatePreview();
            level.Input.TextChanged += (_, _) => UpdatePreview();
            give.Click += (_, _) => Mode(false);
            drop.Click += (_, _) => Mode(true);
            Mode(page.DropMode);

            var title = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var clear = ActionButton(UiText.Common.Clear);
            DockPanel.SetDock(clear, Dock.Right);
            var header = new Border
            {
                BorderThickness = new Thickness(0,1,0,0), Padding = new Thickness(0,9,0,5),
                Child = new DockPanel { Children = { clear, title } }
            };
            header.SetResourceReference(BorderBrushProperty, "Line");
            savedPanel.Children.Add(header);

            var records = new ListBox
            {
                DisplayMemberPath = nameof(GameCommand.Name), MaxHeight = 150, BorderThickness = new Thickness(0)
            };
            records.SetResourceReference(BackgroundProperty, "Paper");
            records.SetResourceReference(ForegroundProperty, "Ink");
            ScrollViewer.SetHorizontalScrollBarVisibility(records, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetVirtualizationMode(records, VirtualizationMode.Recycling);
            var selected = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(2,6,2,8),
                TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 58
            };
            selected.SetResourceReference(ForegroundProperty, "Subtle");
            var reuse = ActionButton(UiText.Catalog.UseAgain);
            var remove = ActionButton(UiText.Common.Delete);
            var actions = new UniformGrid { Rows = 1, Margin = new Thickness(-2,0,-2,6), Children = { reuse, remove } };
            savedPanel.Children.Add(records);
            savedPanel.Children.Add(selected);
            savedPanel.Children.Add(actions);

            void Reload()
            {
                var count = page.ItemRecords.Count;
                expand.Header = UiText.Catalog.SaveAndReuse + (count == 0 ? "" : $"  ·  {count}");
                header.Visibility = VisibleIf(count > 0);
                title.Text = UiText.Catalog.SavedItems + "  ·  " + count;
                clear.Visibility = records.Visibility = actions.Visibility = selected.Visibility = VisibleIf(count > 0);
                records.ItemsSource = page.ItemRecords.Reverse().ToList();
                records.SelectedIndex = count == 0 ? -1 : 0;
                if (count > 0) records.ScrollIntoView(records.SelectedItem);
            }

            bool Persist(List<GameCommand> updated)
            {
                try
                {
                    page.SaveItemRecords(updated);
                    Reload();
                    return true;
                }
                catch (Exception ex)
                {
                    WorkbenchDialog.Ask(ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }
            }

            void Save(string command, bool fromBar)
            {
                if (string.IsNullOrWhiteSpace(command) || command.Contains('\r') || command.Contains('\n'))
                {
                    Notify(UiText.Catalog.EnterASingleCommandLineFirst);
                    return;
                }
                var name = fromBar && command != PreviewCommand()
                    ? command
                    : $"{item.Id}:{item.Name} ×{amount.Input.Text}  ·  {command.Split(' ')[0]}";
                var next = page.ItemRecords.ToList();
                next.Add(new GameCommand(name, command));
                if (Persist(next)) Notify(UiText.Catalog.ItemSaved);
            }

            void Reuse()
            {
                if (records.SelectedItem is not GameCommand record) return;
                // Copy the saved line verbatim. SetCommand would append the current UID
                // a second time and may run the command if a modifier key is held.
                form.CommandText = record.Command;
                Notify(UiText.Catalog.ReadyForReview);
            }

            save.Click += (_, _) => Save(PreviewCommand(), false);
            capture.Click += (_, _) => Save(form.CommandText, true);
            records.SelectionChanged += (_, _) =>
            {
                selected.Text = (records.SelectedItem as GameCommand)?.Command;
                selected.ToolTip = selected.Text;
                reuse.IsEnabled = remove.IsEnabled = records.SelectedItem != null;
            };
            records.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                Reuse();
                e.Handled = true;
            };
            reuse.Click += (_, _) => Reuse();
            remove.Click += (_, _) =>
            {
                if (records.SelectedItem is not GameCommand record) return;
                var next = page.ItemRecords.ToList();
                next.Remove(record);
                Persist(next);
            };
            clear.Click += (_, _) =>
            {
                if (WorkbenchDialog.Ask(Strings.AskConfirmDeletion, title.Text, MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) Persist(new List<GameCommand>());
            };
            Reload();
        }
    }
}
