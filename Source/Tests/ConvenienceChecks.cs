// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Forms;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void RunConvenienceChecks()
        {
            static void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Convenience · " + message);
            }
            foreach (var text in new[] { "12 -34 56", "12， -34，56", "X:12 Y:-34 Z:56", "x：12, y: -34, z:56" })
                Check(TripText.Describe(TripText.Parse(text)) == "12 -34 56", "XYZ " + text);
            foreach (var text in new[] { "12 -34 56 3", "/tp 12 -34 56 3", "/tp pos 12 -34 56 3" })
                Check(TripText.Describe(TripText.Parse(text)) == "12 -34 56 3", "scene " + text);
            foreach (var text in new[] { "/tp 1 2 3 @567", "1 2 3 | /stop", "1,2,,3", "X:12 Z:3 Y:2", "1 2 3 -1",
                "2147483648 2 3", "~ 20 30", "1 2 3\n/killall", "/tp scene 3", "1 2 3 4 5" })
                Check(TripText.Parse(text) == null, "reject entire paste " + text);
            var restore = new GameOperation { Kind = OperationKind.Restore };
            var console = new OperationTarget(ServerFamily.AstaPS, 0, 123);
            Check(restore.Build(console).SequenceEqual(new[] { "/restore hp @123", "/restore energy @123" }), "console restore");
            Check(restore.Build(new OperationTarget(ServerFamily.Grasscutter, 456, 123))
                .SequenceEqual(new[] { "/heal", "/spawn 2008 x25" }), "player recharge fallback");
            Check(restore.Build(new OperationTarget(ServerFamily.LunaGC, 456, 123))
                .SequenceEqual(new[] { "/heal", "/er" }), "Luna recharge");
            Check(restore.Build(new OperationTarget(ServerFamily.OpenShen, 123)).SequenceEqual(new[] { "heal @123" }) &&
                restore.Build(new OperationTarget(ServerFamily.OpenShen, 123, capabilities:
                    ServerCapabilities.For(ServerFamily.OpenShen, ShenFeatures.Energy)))
                .SequenceEqual(new[] { "heal @123", "energy @123" }), "advertised combat features only");
            Check(FormMain.CanRepeatSpawn("/spawn 20010101 --level=90 --amount=5 @123", console) &&
                !FormMain.CanRepeatSpawn("/spawn 20010101 --unexpected=2 @123", console) &&
                !FormMain.CanRepeatSpawn("/spawn 2008 x25 @123", console) &&
                !FormMain.CanRepeatSpawn("/spawn 20010101 @456", console) &&
                !FormMain.CanRepeatSpawn("/spawn 20010101 | /kill @123", console), "repeat target");
            Check(PlayerQueries.QuestLabel("Quest 101 is unfinished (2).", 101) == UiText.Play.QuestActive &&
                PlayerQueries.QuestLabel("101 status: QUEST_STATE_FINISHED", 101) == UiText.Play.QuestDone &&
                PlayerQueries.QuestLabel("101 status: FAILED", 101) == UiText.Play.QuestFailed &&
                PlayerQueries.QuestLabel("102 status: FAILED", 101) == null &&
                PlayerQueries.QuestLabel("Quest not found.", 101) == UiText.Play.Missing, "quest labels");
            var name = new string('a', 90);
            string copy = LoadoutStudio.CopyName(name, Array.Empty<string>());
            Check(copy != name && copy.Length <= 90 && LoadoutStudio.CopyName(name, new[] { copy }) != copy, "copy naming");
            using var commands = new PageCustomCommands();
            commands.SaveEntry(null, "A", "/test-a");
            commands.SaveEntry(null, "B", "/test-b");
            commands.MoveEntry(0, 1);
            Check(commands.LibraryEntries.Select(x => x.Command).SequenceEqual(new[] { "/test-b", "/test-a" }), "card order");

            var saved = current;
            var original = form.CommandText;
            var queue = form.CommandQueue.Count;
            var oldInputs = catalogInputs.ToArray();
            var oldDefaults = usedInputs.ToArray();
            var prior = Properties.Settings.Default.QuickActions;
            try
            {
                SetQuickActions(false);
                catalogInputs.Clear();
                usedInputs.Clear();
                form.NavigateTo<PageAvatar>();
                Filter.Text = "1002";
                fields["Level"].Input.Text = "72";
                form.CollectGenerated(MakeCommand);
                Check(CatalogMenu(selectedEntry).Items.Count >= 3 && searches[SearchScope].First() == "1002", "catalog actions");
                Filter.Text = "1003";
                Check(fields["Level"].Input.Text == "72", "reuse prepared value");
                var reset = Parameters.Children.OfType<Button>().Single(b => Equals(b.Content, UiText.Commands.RestoreDefaults));
                reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(fields["Level"].Input.Text == "90", "reset suggested level");
                Check(form.CommandText == original && form.CommandQueue.Count == queue, "no side effects");
            }
            finally
            {
                SetQuickActions(prior);
                catalogInputs.Clear();
                foreach (var pair in oldInputs) catalogInputs.Add(pair.Key, pair.Value);
                usedInputs.Clear();
                foreach (var pair in oldDefaults) usedInputs.Add(pair.Key, pair.Value);
                searches.Clear();
                form.SelectPage(saved ?? form.Home);
            }
        }
    }
}
