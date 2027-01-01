// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Forms;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static readonly string[] ShenForms =
        {
            "spawn monster <player> <monster> [affixes...] [x=<count>] [lv=<level>] [ah=<ahead>]",
            "spawn gadget <player> <gadget> [x=<count>] [ah=<ahead>]",
            "mail <player> <title> <body> [attachments...] [limit=<limit_type>]",
            "godmode <player> on", "hp <player> <percent>", "prop <player> <prop> <value>",
            "killall <player> [all] [force]", "unlockmap <player> [domains]",
            "serverbuff add <player> <buff>", "openstate <player> <open_state> [value]",
            "quest accept <player> <quest> [force]", "quest rollback <player> <main_quest>",
            "quest state <player> <quest> running", "quest-report live [json] [m=<main>]",
            "tp <player> <player|x y z [scene]>", "relog <player>", "list",
            "clock <player> <time>", "time set <time>", "time shift <duration>", "time reset",
            "announce <seconds> <text...>", "team set <player> <avatars>...", ShenCommand.ArtifactUsage,
            "sceneplay battle <player> <play> <step>", "sceneplay battle <player> <play> <step> <progress>",
            "quest fail <player> <quest>", "kick <player>", "chatban <player> <seconds>", "chatban <player> off",
            "quest clear <player> <main_quest>", "quest finish-parent <player> <main_quest>"
        };

        internal void RunShenCommandChecks()
        {
            ShenCheck(FormMain.ShenQuestChange("quest accept @12345 10001", out _) == null &&
                FormMain.ShenQuestChange("quest finish @12345 10001", out _) == null &&
                FormMain.ShenQuestChange("quest accept @12345 10001 force", out _).Contains(UiText.Shen.ForceAccept) &&
                FormMain.ShenQuestChange("quest fail @12345 10001", out _).Contains(UiText.Shen.Fail),
                "only force and fail require extra confirmation for a single step");
            ShenCheck(FormMain.ShenQuestChange("quest clear @4321 351", out var explicitTarget).Contains(UiText.Shen.ClearQuest) &&
                explicitTarget == "UID 4321" && FormMain.ShenQuestChange("quest finish-parent 352", out var fallback)
                    .Contains(UiText.Shen.FinishMain) && fallback == null, "review the actual explicit player or keep the invocation default");
            var catalog = new ShenCatalog(ShenForms.Select(usage => ShenCommand.Parse(usage.Split(' ')[0], usage)));
            ShenCheck(catalog.Features.HasFlag(ShenFeatures.ClearEnemies), "optional all enables scene clear");
            ShenCheck(ShenCommand.Parse("mail", "give <player> <item>") == null &&
                ShenCommand.Parse("give", "give <player> | kick") == null &&
                ShenCommand.Parse("artifact", "artifact give <player> <item> [level=<level>] [main=<main>] [sub=<sub>]") == null,
                "reject mismatched or unpublished usage");
            var group = ShenCommand.Parse("killall", "killall <player> [group] [force]");
            var player = new OperationTarget(ServerFamily.OpenShen, 12345);
            ShenCheck(group.Build(player, new[] { "", "force" }) == null &&
                group.Build(player, new[] { "all", "" }) == null &&
                group.Build(player, new[] { "123", "force" }) == "killall @12345 123 force",
                "group clear never widens the scope");
            void Check(int index, string expected, params string[] values)
            {
                var command = catalog.Commands[index];
                var target = new OperationTarget(ServerFamily.OpenShen, command.Player ? 12345u : 0u);
                string line = GameOperation.ShenLine(target, catalog, command, values);
                ShenCheck(line == expected, $"{command.Usage} -> {line}, expected {expected}");
                ShenCheck(GameOperation.ShenLine(target, ShenCatalog.Empty, command, values) == null &&
                    command.Build(new OperationTarget(ServerFamily.Grasscutter, 12345), values) == null &&
                    command.Build(new OperationTarget(ServerFamily.OpenShen, command.Player ? 0u : 12345u), values) == null,
                    "never borrow a grant or cross command scope");
            }
            Check(0, "spawn monster @12345 20010301 2 3 x=4 lv=90 ah=10", "20010301", "2 3", "4", "90", "10");
            Check(0, null, "20010301", "", "51", "", "");
            Check(1, "spawn gadget @12345 70300001 ah=0", "70300001", "", "0");
            Check(2, "mail @12345 \"A B\" \"a \\\"b\\\"\" 202:3 201:1", "A B", "a \"b\"", "202:3 201:1", "");
            Check(2, null, "A", "hello | kick @a", "", "");
            Check(2, null, "A", "B", "202:0", "");
            Check(2, null, "A", "B", "202:1000001", "");
            Check(2, null, "A", "B", string.Join(" ", Enumerable.Repeat("201:1", 11)), "");
            Check(3, "godmode @12345 on");
            Check(4, null, "101");
            Check(5, "prop @12345 player_level 60", "player_level", "60");
            Check(6, "killall @12345 all", "all", "");
            Check(7, "unlockmap @12345 domains", "domains");
            Check(8, "serverbuff add @12345 123", "123");
            Check(9, "openstate @12345 10 0", "10", "0");
            Check(10, "quest accept @12345 10001 force", "10001", "force");
            Check(11, "quest rollback @12345 100", "100");
            Check(12, "quest state @12345 10001 running", "10001");
            Check(13, "quest-report live json m=100", "json", "100");
            Check(14, "tp @12345 1 -20 3 4", "1 -20 3 4");
            Check(14, "tp @12345 @98765", "98765");
            Check(14, null, "1 ~ 3");
            Check(15, "relog @12345");
            Check(16, "list");
            Check(17, "clock @12345 23:00", "23:00");
            Check(17, null, "24:00");
            Check(17, null, "12:60");
            Check(18, null, "1969-12-31T23:59:59Z");
            Check(18, null, "2026-12-31T15:30:00");
            Check(18, "time set 2026-12-31T18:30:00+08:00", "2026-12-31T18:30:00+08:00");
            Check(19, "time shift -2h", "-2h");
            Check(19, null, "1s1m");
            Check(20, "time reset");
            Check(21, null, "1h1s", "hello");
            Check(21, null, "0", "hello");
            Check(21, "announce 59m60s \"hello\"", "59m60s", "hello");
            Check(21, "announce 30 \"A B\"", "30", "A B");
            Check(22, "team set @12345 10000002 10000003", "10000002 10000003");
            Check(23, "artifact give @12345 20543 14001 501224 501034 501094", "20543", "14001", "501224 501034 501094", "");
            Check(23, null, "20543", "14001", "501224 501034 501094", "20");
            Check(23, null, "20543", "14001", "501224 501034 501094 501224 501234", "8");
            Check(24, "sceneplay battle @12345 2 1", "2", "1");
            Check(24, "sceneplay battle @12345 2 3", "2", "3");
            Check(24, null, "2", "0");
            Check(24, null, "2", "4");
            Check(25, null, "2", "1", "300");
            Check(25, null, "2", "4", "-1");
            Check(25, null, "2", "4", "4294967296");
            Check(25, "sceneplay battle @12345 2 4 0", "2", "4", "0");
            Check(25, "sceneplay battle @12345 2 4 4294967295", "2", "4", "4294967295");
        }

        private async Task CheckShenPages(Func<int> calls, System.Collections.Concurrent.ConcurrentQueue<string> expected)
        {
            static IEnumerable<FrameworkElement> Parts(DependencyObject node)
            {
                if (node is FrameworkElement part) yield return part;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Parts(VisualTreeHelper.GetChild(node, i))) yield return child;
            }
            T Find<T>(string id) where T : FrameworkElement =>
                Parts(EditorSlot).Where(x => AutomationProperties.GetAutomationId(x) == id)
                    .SelectMany(Parts).OfType<T>().FirstOrDefault() ?? throw new InvalidOperationException("Missing " + id);
            void Click(Button button)
            {
                ShenCheck(button.IsEnabled && button.IsVisible, "action available " + AutomationProperties.GetAutomationId(button));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            void Open<T>() where T : BasePage
            {
                form.SelectPage(form.Pages[typeof(T).Name]);
                UpdateLayout();
                ShenCheck(PageArea.IsVisible && DockBar.IsVisible && !connections.InTool, typeof(T).Name);
            }
            void Preview(string line) => ShenCheck(form.CommandText == line && form.PreviewOrigin?.Matches(CurrentSession) == true,
                "shared preview expected " + line + ", got " + form.CommandText);
            int start = calls();
            Open<PageSpawn>();
            ShenCheck(!ServerHint.IsVisible && IndexFeatures(true)["spawn"].Description != UiText.Shen.BrowseOnly,
                "available spawn actions have no restricted login hint");
            var list = Find<ListBox>("ListEntity");
            Find<TextBox>("TxtEntityFilter").Text = "20010301";
            list.SelectedIndex = 0;
            var count = Find<TextBox>("NUDEntityAmout");
            count.Text = "2";
            Find<TextBox>("NUDEntityLevel").Text = "90";
            Preview("spawn monster @100000001 20010301 x=2 lv=90");
            count.Focus();
            count.Text = "51";
            Find<TextBox>("SpawnDistance").Focus();
            ShenCheck(count.Text == "51" && !Find<Button>("SpawnEntity").IsEnabled &&
                form.PreviewOrigin == null, "invalid quantity clears owned draft even after focus leaves the field");
            count.Text = "5";
            count.Text = "0";
            ShenCheck(!Find<Button>("SpawnEntity").IsEnabled && form.PreviewOrigin == null, "zero is not the previous count");
            count.Text = "5";
            const string spawn = "spawn monster @100000001 20010301 x=5 lv=90";
            Preview(spawn);
            ShenCheck(calls() == start, "editing never sends");
            expected.Enqueue(spawn);
            form.HandleShortcut(System.Windows.Forms.Keys.F5);
            for (int i = 0; i < 100 && (expected.Count > 0 || !DockBar.Run.IsEnabled); i++) await Task.Delay(20);
            ShenCheck(expected.IsEmpty && calls() == start + 1 && DockBar.Results.Items.Count == 1, "F5 uses latest count, single receipt");
            Find<TextBox>("TxtEntityFilter").Text = "77204021";
            list.SelectedIndex = 0;
            Preview("spawn gadget @100000001 77204021 x=5");
            Find<TextBox>("SpawnDistance").Text = "7";
            Preview("spawn gadget @100000001 77204021 x=5 ah=7");

            Open<PageMail>();
            Find<TextBox>("TxtMailTitle").Text = "Gift";
            Find<TextBox>("TxtMailContent").Text = "Hello there";
            var items = Find<ListBox>("ListMailSelectableItems");
            items.SelectedItem = items.Items.Cast<string>().First(row => Game.ItemMap.ToId(row) == 202);
            Find<TextBox>("NUDMailItemCount").Text = "15";
            Click(Find<Button>("BtnAddMailItem"));
            Click(Find<Button>("BtnSendMail"));
            Preview("mail @100000001 \"Gift\" \"Hello there\" 202:15");
            Find<TextBox>("TxtMailContent").Text = "Changed";
            Preview("mail @100000001 \"Gift\" \"Changed\" 202:15");
            Find<TextBox>("TxtMailContent").Text = "bad | line";
            ShenCheck(form.PreviewOrigin == null && !Find<Button>("BtnSendMail").IsEnabled, "reject mail batch delimiters");
            Find<ListBox>("ListMailItems").SelectedIndex = 0;
            Click(Find<Button>("BtnDeleteMailItem"));

            Open<PageSetProp>();
            Click(Find<Button>("LblGodMode"));
            Preview("godmode @100000001 on");
            Find<TextBox>("PartyHealth").Text = "65";
            Preview("hp @100000001 65");
            Find<TextBox>("NUDWorldLevel").Text = "4";
            Preview("prop @100000001 player_world_level 4");
            foreach (var expander in Parts(EditorSlot).OfType<Expander>().ToArray()) expander.IsExpanded = true;
            UpdateLayout();
            Click(Find<Button>("BtnUnlockMap"));
            Preview("unlockmap @100000001 domains");

            Open<PageWeather>();
            var weather = (WeatherStudio)EditorSlot.Content;
            weather.ClockValue.Text = "25:00";
            ShenCheck(!weather.ApplyClock.IsEnabled, "invalid hour");
            weather.ClockValue.Text = "18:30";
            Click(weather.ApplyClock);
            Preview("clock @100000001 18:30");
            weather.ClockValue.Text = "19:00";
            Preview("clock @100000001 19:00");

            Open<PageQuest>();
            Filter.Text = "100000";
            Results.SelectedItem = Results.Items.OfType<Entry>().First(it => it.Key == "Quest/100000");
            UpdateLayout();
            Click(Parts(Parameters).OfType<Button>().Single(b => Equals(b.Content, UiText.Shen.ForceAccept)));
            Preview("quest accept @100000001 100000 force");
            Click(Parts(Parameters).OfType<Button>().Single(b => Equals(b.Content, UiText.Shen.Fail)));
            Preview("quest fail @100000001 100000");
            var main = Parameters.Children.OfType<Expander>().Single(e => Equals(e.Header, UiText.Shen.MainQuestId));
            main.IsExpanded = true;
            UpdateLayout();
            var rollback = Parts(main).OfType<Button>().Single(b => Equals(b.Content, UiText.Shen.Rollback));
            ShenCheck(!rollback.IsEnabled, "main ID must be explicit");
            var mainId = Parts(main).OfType<TextBox>().Single();
            var clear = Parts(main).OfType<Button>().Single(b => Equals(b.Content, UiText.Shen.ClearQuest));
            var finish = Parts(main).OfType<Button>().Single(b => Equals(b.Content, UiText.Shen.FinishMain));
            mainId.Text = "351";
            Preview("quest fail @100000001 100000");
            Click(rollback);
            Preview("quest rollback @100000001 351");
            mainId.Text = "352";
            Preview("quest rollback @100000001 352");
            Click(clear);
            mainId.Text = "353";
            Preview("quest clear @100000001 353");
            Click(finish);
            mainId.Text = "354";
            Preview("quest finish-parent @100000001 354");
            foreach (string invalid in new[] { "", "0", "4294967296", "oops" })
            {
                mainId.Text = invalid;
                ShenCheck(CurrentPreview == null && form.CommandText == "" && !rollback.IsEnabled && !clear.IsEnabled &&
                    !finish.IsEnabled && !DockBar.Run.IsEnabled, "invalid main quest ID clears its preview");
                mainId.Text = "351";
                Click(rollback);
            }
            Click(Parts(Parameters).OfType<Button>().Single(b => Equals(b.Content, UiText.Shen.Fail)));
            mainId.Text = "352";
            Preview("quest fail @100000001 100000");
            mainId.Text = "351";
            Click(rollback);
            mainId.Text = "352";
            const string revised = "quest rollback @100000001 352";
            Preview(revised);
            ShenCheck(calls() == start + 1, "main quest edits cannot execute an action");
            var cancel = AnswerQuestReview(false);
            ShenCheck(!await form.InvokePreview() && await cancel && calls() == start + 1, "declined rollback sends nothing");
            Preview(revised);
            expected.Enqueue(revised);
            var confirm = AnswerQuestReview(true);
            form.HandleShortcut(System.Windows.Forms.Keys.F5);
            for (int i = 0; i < 100 && (expected.Count > 0 || !DockBar.Run.IsEnabled); i++) await Task.Delay(20);
            ShenCheck(await confirm && expected.IsEmpty && calls() == start + 2 && DockBar.Results.Items.Count == 1 &&
                DockBar.Results.Items[0] is ExecutionReceipt { Command: revised, Reply: "OK", NeedsReview: false },
                "F5 reviews and sends the latest main quest ID once");

            Task<bool> AnswerQuestReview(bool accept, string target = "100000001") =>
                Dispatcher.InvokeAsync(() =>
                {
                    var dialog = PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>()
                        .Select(s => s.RootVisual).OfType<WorkbenchDialog>().Single();
                    var buttons = dialog.Actions.Children.OfType<Button>().ToArray();
                    string text = dialog.Message.Text;
                    bool correct = text.Contains("UID " + target) && text.Contains(UiText.Shen.Rollback) && text.Contains("352") &&
                        !text.Contains("351") && text.Contains(UiText.Shen.QuestProgressWarning) &&
                        buttons.Length == 2 && buttons[1].IsDefault && buttons[1].IsCancel;
                    buttons[accept ? 0 : 1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return correct;
                }, System.Windows.Threading.DispatcherPriority.ContextIdle).Task;

            Open<PageManagement>();
            Click(Find<Button>("Kick"));
            Preview("kick @100000001");
            Click(Find<Button>("ChatBan"));
            Preview("chatban @100000001 10m");
            Find<TextBox>("ChatDuration").Text = "20m";
            Preview("chatban @100000001 20m");
            Click(Find<Button>("Unmute"));
            Preview("chatban @100000001 off");
            ShenCheck(calls() == start + 2, "management buttons prepare without sending");
            async Task Query(string id, string text)
            {
                var button = Find<Button>(id);
                Click(button);
                for (int i = 0; i < 100 && !button.IsEnabled; i++) await Task.Delay(20);
                ShenCheck(button.IsEnabled && Find<TextBox>("StatusReply").Text.Contains(text), "management query " + id);
                Preview("chatban @100000001 off");
            }
            var statusUid = Find<TextBox>("StatusUid");
            statusUid.Text = "0";
            ShenCheck(!Find<Button>("PlayerStatus").IsEnabled, "zero UID rejected");
            statusUid.Text = "100000002";
            ShenCheck(ShenUid == 100000001, "lookup never changes the connected target");
            Click(Find<Button>("Kick"));
            Preview("kick @100000001");
            Click(Find<Button>("Unmute"));
            statusUid.Text = "100000001";
            await Query("PlayerStatus", "Game #8");
            await Query("ServerNodes", "6/12");
            await Query("OnlineCount", "5");

            var more = Parts(EditorSlot).OfType<Expander>().Single();
            ShenCheck(!more.IsExpanded, "native input is folded");
            editor.Reveal("NativeCommand");
            UpdateLayout();
            var native = Find<ShenCommandForm>("NativeCommand");
            var inputs = native.Children.OfType<TextBox>().Single();
            var uid = native.Children.OfType<DockPanel>().Single().Children.OfType<TextBox>().Single();
            var filter = Parts(native.Children.OfType<Grid>().First()).OfType<TextBox>().First();
            var options = Parts(native).OfType<ComboBox>().Single();
            var prepare = native.Children.OfType<Button>().Single();
            ShenCheck(more.IsExpanded && options.Items.Count == ShenForms.Length + 3, "management shows permitted commands");
            inputs.Text = "heal @100000002";
            Preview("chatban @100000001 off");
            Click(prepare);
            Preview("heal @100000002");
            var origin = CurrentPreview;
            ShenCheck(origin.Invocation is { Manual: true, Uid: 100000001 } && !DockBar.Add.IsEnabled &&
                PlayerSession.AllowsNativePreview(origin, new[] { inputs.Text }) &&
                !PlayerSession.AllowsNativePreview(origin, new[] { "heal @100000001" }) &&
                !PlayerSession.AllowsNativePreview(origin, new[] { inputs.Text, inputs.Text }) &&
                CommandOrigin.Combine(new[] { origin, CommandOrigin.Bind(CurrentSession) }) == CommandOrigin.Invalid,
                "one exact manual line only, no merging or queue");
            inputs.Text = "quest rollback @100000002 352";
            var manual = AnswerQuestReview(false, "100000002");
            ShenCheck(!await form.InvokePreview() && await manual && calls() == start + 5,
                "manual review uses the explicit player and does not send on cancel");
            uid.Text = "";
            ShenCheck(CurrentPreview.Invocation.Uid == 0, "omit optional default target");
            inputs.Text = "help | kick @a";
            ShenCheck(!prepare.IsEnabled && CurrentPreview == null, "single input rejects a batch and invalidates its preview");
            uid.Text = "100000001";
            filter.Text = "<progress>";
            UpdateLayout();
            var battle = Parts(native).OfType<TextBox>().Where(x => x.Tag is string).ToArray();
            ShenCheck(battle.Length == 3 && battle[1].IsReadOnly && battle[1].Text == "4", "only step four takes progress");
            battle[0].Text = "2";
            battle[2].Text = "300";
            Click(prepare);
            Preview("sceneplay battle @100000001 2 4 300");
            battle[2].Text = "301";
            Preview("sceneplay battle @100000001 2 4 301");
            filter.Text = "time reset";
            ShenCheck(CurrentPreview == null && !uid.IsVisible, "changing action clears owned preview");
            Click(prepare);
            Preview("time reset");
            ShenCheck(CurrentPreview.Invocation is { Uid: 0, Manual: false } && calls() == start + 5,
                "server command preview has no default UID, no sends");
            form.NavigateTo<PageOpenCommand>();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
            UpdateLayout();
            ShenCheck(!DockBar.IsVisible && !connections.InTool && connections.Setup.IsVisible, "return to connection settings");
        }
    }
}
