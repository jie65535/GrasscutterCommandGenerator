// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Game.Data;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunQuestActionChecks()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Quest selection · " + detail);
            }
            Check(GameResources.FillQuestName("[N/A] 3086338855 - Talk to everyone", "Chasmic Maze", "Long story")
                == "Chasmic Maze - Talk to everyone", "preserve the short objective when filling a title");
            Check(GameResources.FillQuestName("Chapter - Part 2 - [N/A] 0", "[N/A] 1", "Talk")
                == "Chapter - Part 2 - Talk", "preserve a curated title even if the new title is missing");
            Check(GameResources.FillQuestName("[N/A] 7 - [N/A] 8", "[N/A] 0", "[N/A] 0")
                == "[N/A] 7 - [N/A] 8", "preserve unresolved text hashes");

            RadioButton[] Options() => Parameters.Children.OfType<RadioButton>().ToArray();
            void CheckAction(int index, Entry quest)
            {
                var choices = Options();
                Check(choices.Length == 3 && choices.Count(x => x.IsChecked == true) == 1 &&
                    choices[index].IsChecked == true && operation == index && selectedEntry == quest, "radio state");
                Check(Equals(Generate.Content, GameActions.Quest(index)) && actionGuidance.Text.Contains(quest.Id) &&
                    actionGuidance.Text == GameActions.QuestHint(index, quest.Id), "matching action and hint");
            }

            var page = (PageQuest)form.Pages[nameof(PageQuest)];
            var old = current;
            var previous = questChoice;
            var original = form.CommandText;
            int queue = form.CommandQueue.Count;
            var dispatch = page.SetCommand;
            var batch = page.SetCommandBatch;
            var execute = page.RunCommands;
            var generated = Array.Empty<string>();
            page.SetCommand = (verb, args) => generated = new[] { verb + " " + args };
            page.SetCommandBatch = lines => generated = lines;
            page.RunCommands = _ => throw new InvalidOperationException("Navigation must not execute commands");
            try
            {
                form.SelectPage(page);
                Filter.Clear();
                scope = 0;
                subgroup = null;
                FilterResults();
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
                var entries = Results.Items.Cast<Entry>().ToList();
                int pair = Enumerable.Range(0, entries.Count - 1).First(i => entries[i].Objective.Length > 0 &&
                    entries[i + 1].Objective.Length > 0 && entries[i].LineTitle == entries[i + 1].LineTitle &&
                    entries[i].Id != entries[i + 1].Id);
                var first = entries[pair];
                var second = entries[pair + 1];
                Results.SelectedItem = first;
                Options()[2].IsChecked = true;
                FilterResults(first);
                CheckAction(2, first);
                var next = Parameters.Children.OfType<Button>().Single(b => b.ToolTip as string == second.Hint);
                next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckAction(0, second);
                Options()[1].IsChecked = true;
                Filter.Text = second.Id;
                CheckAction(1, second);
                Filter.Text = "__no_such_quest__";
                Check(Results.Items.Count == 0 && !Generate.IsEnabled, "no stale action on empty search");
                Filter.Text = second.Id;
                CheckAction(1, second);
                Filter.Text = first.Id;
                CheckAction(0, first);
                Check(generated.Length == 0 && form.CommandText == original && form.CommandQueue.Count == queue,
                    "search and navigation leave drafts unchanged");

                generated = form.CollectGenerated(MakeCommand);
                Check(generated.SequenceEqual(new[] { Forms.FormMain.WithTarget("/quest add " + first.Id) }), "accept");
                Options()[1].IsChecked = true;
                generated = form.CollectGenerated(MakeCommand);
                Check(generated.SequenceEqual(new[] { Forms.FormMain.WithTarget("/quest finish " + first.Id) }), "finish");
                Options()[2].IsChecked = true;
                generated = form.CollectGenerated(MakeCommand);
                Check(generated.SequenceEqual(new[] { Forms.FormMain.WithTarget("/quest add " + first.Id), Forms.FormMain.WithTarget("/quest finish " + first.Id) }), "ordered pair");

                generated = Array.Empty<string>();
                Search();
                Filter.Text = second.Id;
                Results.SelectedItem = second;
                CheckAction(0, second);
                OpenSelectedPage(second);
                CheckAction(0, second);
                Check(generated.Length == 0 && form.CommandText == original && form.CommandQueue.Count == queue,
                    "opening quest from global search is passive");
                form.SelectPage(form.Pages[nameof(PageGiveItem)]);
                Check(!actionGuidance.Text.Contains(second.Id), "quest guidance cleared");
            }
            finally
            {
                page.SetCommand = dispatch;
                page.SetCommandBatch = batch;
                page.RunCommands = execute;
                questChoice = previous;
                form.SelectPage(old ?? form.Home);
            }
            Console.WriteLine("Quest action checks passed");
        }
    }
}
