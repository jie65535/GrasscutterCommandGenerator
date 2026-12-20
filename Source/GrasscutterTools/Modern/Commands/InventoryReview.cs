// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace GrasscutterTools.Modern
{
    internal sealed class InventoryReview
    {
        internal static string Scope(string kind) => kind?.ToLowerInvariant() switch
        {
            "wp" => UiText.Catalog.RemoveMatchingWeapons,
            "art" => UiText.Catalog.RemoveMatchingArtifacts,
            "mat" => UiText.Catalog.RemoveMatchingMaterials,
            "all" => UiText.Catalog.RemoveAllMatchingInventoryItems,
            _ => null
        };

        internal static string Warning => UiText.Catalog.OneOfEachItemWillNotBe;

        internal static string Preview(string[] args)
        {
            var action = Scope(args.ElementAtOrDefault(1));
            if (action == null) return null;
            return action + "  ·  " + Warning + (args.Length > 2 ? "  " + string.Join(" ", args.Skip(2)) : "");
        }

        internal readonly List<string> Entries = new();
        internal int Total { get; }
        internal bool HasCleanup { get; }
        internal bool HasGive { get; }

        // Grasscutter's GiveCommand extracts tagged values before reading the item
        // or collection. Keep the verb and collection checks exact, even in chat.
        private static readonly Regex GiveOption = new(@"^(?:(?:l(?:vl?)?|r|x|c|sl)[0-9]+|[0-9]+x)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static string BulkGive(string[] parts)
        {
            int index = Array.FindIndex(parts, 1, p => p[0] != '@' && !GiveOption.IsMatch(p));
            if (index < 0) return null;
            string kind = parts[index].ToLowerInvariant();
            if (kind == "all")
                return UiText.Catalog.GiveAllCharactersWeaponsAndMaterials;
            if (kind is not ("avatars" or "weapons")) return null;
            var labels = new CommandLabels();
            var parameters = parts.Where((p, i) => i > 0 && i != index && p[0] != '@');
            return CommandPreview.Friendly("give " + kind + " " + string.Join(" ", parameters), labels)
                ?? (kind == "avatars" ? labels.AllCharacters : labels.AllWeapons);
        }

        private static string Target(string[] parts)
        {
            var targets = parts.Skip(1).Where(p => p[0] == '@').ToArray();
            if (targets.Length == 0)
                return UiText.Catalog.ServerDefaultTarget;
            if (targets.Length == 1 && targets[0].Length > 1 && targets[0].Skip(1).All(c => c >= '0' && c <= '9'))
                return "UID " + targets[0].Substring(1);
            return UiText.Catalog.CheckTarget + "  " + string.Join(" ", targets);
        }

        // A batch can arrive as one pipe-joined string or separate requests.
        // Build one review before sending anything. Preserve the original input.
        internal InventoryReview(IEnumerable<string> commands)
        {
            foreach (string batch in commands)
            {
                foreach (var line in batch.Split('|'))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    Total++;
                    var parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    var verb = parts[0].TrimStart('/').ToLowerInvariant();
                    string action;
                    if (verb == "clear")
                    {
                        HasCleanup = true;
                        action = parts.Skip(1).Select(Scope).FirstOrDefault(x => x != null) ??
                            UiText.Catalog.CheckTheCustomClearCommand;
                    }
                    else if (verb is "give" or "g" or "item" or "giveitem")
                    {
                        action = BulkGive(parts);
                        if (action == null) continue;
                        HasGive = true;
                    }
                    else continue;
                    Entries.Add($"{Total}.  {Target(parts)}  ·  {action}" + Environment.NewLine + line.Trim());
                }
            }
        }

        internal string Title => !HasGive
            ? UiText.Catalog.ConfirmInventoryCleanup
            : HasCleanup
                ? UiText.Catalog.ConfirmGrantsAndCleanup
                : UiText.Catalog.ConfirmBulkGrants;

        internal string Summary => UiText.Catalog.ReviewActions(Total, Entries.Count);

        internal string Notice =>
            (HasGive ? UiText.Catalog.BulkGrantsIgnoreTheCurrentSearchAnd + " " : "") +
            (HasCleanup ? UiText.Catalog.AllMatchingItemsMayBeRemoved + Warning + " " : "") +
            UiText.Catalog.TheServerDeterminesTheFinalScopeCancel;
    }

    internal partial class Workbench
    {
        private bool reviewingInventory;

        internal bool ConfirmInventoryChanges(string[] commands)
        {
            if (reviewingInventory) return false;
            var review = new InventoryReview(commands);
            if (review.Entries.Count == 0) return true;
            reviewingInventory = true;
            try
            {
                var window = InventoryNotice(review);
                var session = form.CaptureOperationSession();
                // Older GC versions can ignore unfamiliar flags and actually remove items.
                // Manual dialect selection alone cannot establish dry-run support.
                if (session.Http?.DetectedFamily == ServerFamily.AstaPS && commands.Length == 1 &&
                    !commands[0].Any(char.IsControl) && Servers.AstaCommands.Cleanup(commands[0].Trim()) is string cleanup)
                    AddCleanupPreview(window, session, cleanup);
                new WindowInteropHelper(window) { Owner = form.Handle };
                return window.ShowDialog() == true;
            }
            finally { reviewingInventory = false; }
        }

        private void AddCleanupPreview(Window window, Servers.OperationSession session, string cleanup)
        {
            var panel = (StackPanel)window.Content;
            var actions = (StackPanel)panel.Children[panel.Children.Count - 1];
            var proceed = (Button)actions.Children[actions.Children.Count - 1];
            var output = ResponseBox(panel);
            panel.Children.Remove(output);
            panel.Children.Insert(panel.Children.Count - 1, output);
            var preview = ToolButton(actions, UiText.Play.DryRun);
            actions.Children.Remove(preview);
            actions.Children.Insert(0, preview);
            preview.Click += async (_, _) =>
            {
                bool Current() => window.IsVisible && session.IsCurrent(form.CaptureOperationSession());
                if (!Current()) { window.Close(); return; }
                proceed.IsEnabled = preview.IsEnabled = false;
                output.Visibility = Visibility.Visible;
                output.Text = UiText.Commands.Sending;
                try
                {
                    string reply = await session.SendAsync(cleanup.TrimStart('/') + " --dry-run");
                    if (!Current()) return;
                    var counts = Regex.Match(reply ?? "", @"would remove (\d+) item stacks \((\d+) total items\)\. No items changed\.\s*$");
                    output.Text = counts.Success ? UiText.Play.Total(counts.Groups[1].Value, counts.Groups[2].Value)
                        : PlayerQueries.Reply(reply);
                    if (!counts.Success) proceed.Visibility = Visibility.Collapsed;
                    else proceed.Visibility = Visibility.Visible;
                }
                catch (Exception ex) { if (Current()) { output.Text = ex.Message; proceed.Visibility = Visibility.Collapsed; } }
                finally
                {
                    if (Current()) proceed.IsEnabled = preview.IsEnabled = true;
                    else if (window.IsVisible) window.Close();
                }
            };
        }

        private Window InventoryNotice(InventoryReview review)
        {
            var panel = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            var window = new Window
            {
                Title = review.Title, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.Height, Width = 486, Content = panel,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                FontFamily = FontFamily, FontSize = 14, UseLayoutRounding = true
            };
            window.Resources.MergedDictionaries.Add(Resources);
            window.Closed += (_, _) => window.Resources.MergedDictionaries.Remove(Resources);
            window.SetResourceReference(BackgroundProperty, "Paper");
            window.SetResourceReference(ForegroundProperty, "Ink");
            panel.Children.Add(new TextBlock
            {
                Text = review.Summary, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(new TextBlock
            {
                Text = review.Notice,
                Margin = new Thickness(0, 7, 0, 12), TextWrapping = TextWrapping.Wrap
            });
            var list = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = string.Join("\n\n", review.Entries) };
            var card = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(12),
                Child = new ScrollViewer { Content = list, MaxHeight = 154, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            };
            card.SetResourceReference(Border.BackgroundProperty, "Card");
            panel.Children.Add(card);
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0)
            };
            var cancel = new Button
            {
                Content = UiText.Common.Cancel, IsDefault = true, IsCancel = true, MinWidth = 92,
                Margin = new Thickness(0, 0, 10, 0)
            };
            cancel.SetResourceReference(StyleProperty, "PrimaryAction");
            var proceed = new Button
            {
                Content = UiText.Catalog.SendBatch, MinWidth = 98
            };
            cancel.Click += (_, _) => window.DialogResult = false;
            proceed.Click += (_, _) => window.DialogResult = true;
            actions.Children.Add(cancel);
            actions.Children.Add(proceed);
            panel.Children.Add(actions);
            window.ContentRendered += (_, _) => cancel.Focus();
            return window;
        }
    }
}
