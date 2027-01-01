// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Mail;
using F = System.Windows.Forms;
using S = GrasscutterTools.UiText.Shen;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        private Button PlayerButton(Panel panel, string id, string label, Action action)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                MinHeight = 36, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(4)
            };
            button.SetResourceReference(Control.BackgroundProperty,
                id is "SpawnEntity" or "BtnSendMail" ? "Selection" : "Paper");
            AutomationProperties.SetAutomationId(button, id);
            QuickInput.Bind(button, workbench, () =>
            {
                if (!disposed && View.IsVisible && button.IsEnabled) action();
            });
            panel.Children.Add(button);
            return button;
        }

        private TextBox Parameter(StackPanel panel, string id, string label, string value)
        {
            var box = new TextBox { Text = value, Margin = new Thickness(4), MinHeight = 34, MaxLength = 10 };
            AutomationProperties.SetAutomationId(box, id);
            AutomationProperties.SetName(box, label);
            panel.Children.Add(PlayerActions.Help(label));
            panel.Children.Add(box);
            box.TextChanged += (_, _) => Refresh();
            return box;
        }

        private readonly HashSet<F.NumericUpDown> invalidSpawnFields = new();

        internal void SpawnParameters(F.ListBox entities, F.Label amountLabel, F.NumericUpDown amount,
            F.Label levelLabel, F.NumericUpDown level)
        {
            var panel = SectionCard(1, UiText.Help.Spawn);
            bool IsMonster(int id) => GameData.Monsters[id] != ItemMap.EmptyName;
            int Selected() => entities.SelectedItem is string item && ItemMap.TryToId(item, out int id) ? id : 0;
            bool ShowLevel() => Available.Has(ShenUsage.Monster) && (Selected() == 0 || IsMonster(Selected()));
            ShowWhen(levelLabel, ShowLevel);
            ShowWhen(level, ShowLevel);
            AddRows(panel, new[] { Row(amountLabel, amount), Row(levelLabel, level) });
            var distance = Parameter(panel, "SpawnDistance", S.Distance, "0");
            var help = PlayerActions.Help(S.SpawnRange);
            panel.Children.Add(help);
            bool Invalid() => invalidSpawnFields.Contains(amount) || ShowLevel() && invalidSpawnFields.Contains(level);
            ShenRequest Request() => Invalid() ? default : ShenRequest.Spawn(Selected(), amount.Value, level.Value, distance.Text);
            CommandOrigin draft = null;
            var spawn = PlayerButton(panel, "SpawnEntity", UiText.Help.Spawn, () =>
            {
                var request = Request();
                workbench.QuickAction(() => workbench.PrepareShen(request));
                draft = workbench.OwnedPreview(request);
            });
            (int, decimal, decimal, string, bool) State() => (Selected(), amount.Value, level.Value, distance.Text, Invalid());
            var previous = State();
            bindings.Add(() =>
            {
                var state = State();
                var request = Request();
                string line = request.Build(workbench.PlayerSession);
                spawn.IsEnabled = line != null;
                var usage = IsMonster(Selected()) ? ShenUsage.Monster : ShenUsage.Gadget;
                help.Text = Selected() != 0 && !Available.Has(usage) ? S.MissingCommand : S.SpawnRange;
                help.SetResourceReference(TextBlock.ForegroundProperty, Selected() != 0 && line == null ? "WarningText" : "Subtle");
                if (state == previous) return;
                previous = state;
                if (View.IsVisible) draft = workbench.EditShenDraft(request, draft);
            });
        }

        internal void PlayerMail(F.TextBox title, F.TextBox body, List<MailItem> attachments, params F.Control[][] rows)
        {
            var panel = SectionCard(0, UiText.Player.ComposeMail + "  ·  UID " + workbench.ShenUid);
            AddRows(panel, rows);
            var hint = PlayerActions.Help(S.MailLimits);
            panel.Children.Add(hint);
            ShenRequest Request() => ShenRequest.Mail(title.Text, body.Text, attachments);
            CommandOrigin draft = null;
            var prepare = PlayerButton(panel, "BtnSendMail", UiText.Player.PrepareMail, () =>
            {
                var request = Request();
                workbench.PrepareShen(request);
                draft = workbench.OwnedPreview(request);
            });
            bindings.Add(() =>
            {
                var request = Request();
                var line = request.Build(workbench.PlayerSession);
                prepare.IsEnabled = line != null;
                hint.SetResourceReference(TextBlock.ForegroundProperty, line == null && title.TextLength > 0 &&
                    body.TextLength > 0 ? "WarningText" : "Subtle");
                if (draft != null && draft == workbench.CurrentPreview && View.IsVisible)
                    draft = workbench.EditShenDraft(request, draft);
            });
        }

        private void StatusQueries()
        {
            var panel = SectionCard(0, S.Query);
            var actions = new StackPanel();
            panel.Children.Add(actions);
            var server = new UniformGrid { Rows = 1 };
            actions.Children.Add(server);
            var player = new DockPanel();
            actions.Children.Add(player);
            var uid = new TextBox { Text = workbench.ShenUid.ToString(CultureInfo.InvariantCulture),
                MaxLength = 10, MinHeight = 34, Margin = new Thickness(4) };
            AutomationProperties.SetAutomationId(uid, "StatusUid");
            AutomationProperties.SetName(uid, UiText.Common.PlayerUID);
            TextField.SetHint(uid, UiText.Common.PlayerUID);
            var reply = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 160,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(4), Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(reply, "StatusReply");
            AutomationProperties.SetName(reply, S.ServerResponse);
            panel.Children.Add(reply);
            CancellationTokenSource pending = null;
            detach.Add(() => pending?.Cancel());
            var cancel = PlayerButton(panel, "CancelQuery", UiText.Common.Cancel, () => pending?.Cancel());
            cancel.Visibility = Visibility.Collapsed;

            // Queries never replace a prepared action or change the connected player.
            var session = workbench.PlayerSession;
            var client = (ShenClient)session.Endpoint;
            async Task Query(Func<CancellationToken, Task<string>> read)
            {
                if (pending != null || !session.IsCurrent(workbench.PlayerSession)) return;
                using var request = new CancellationTokenSource();
                pending = request;
                actions.IsEnabled = false;
                cancel.Visibility = reply.Visibility = Visibility.Visible;
                reply.Text = S.WaitingForReply;
                string result;
                try { result = PlayerQueries.Reply(await read(request.Token)); }
                catch (OperationCanceledException) { result = S.StoppedWaiting; }
                catch (Exception ex) { result = ex.Message; }
                pending = null;
                if (disposed || !session.IsCurrent(workbench.PlayerSession)) return;
                cancel.Visibility = Visibility.Collapsed;
                actions.IsEnabled = true;
                reply.Text = result;
                reply.ScrollToHome();
            }

            PlayerButton(server, "ServerNodes", S.Servers, async () => await Query(client.ProbeAsync))
                .ToolTip = S.ListThisRegionSNodesLoadAnd;
            if (Available.Has(ShenUsage.List))
                PlayerButton(server, "OnlineCount", S.OnlineCount, async () =>
                    await Query(token => PlayerQueries.OnlineCount(session, token)));
            bool ReadUid(out uint value) => uint.TryParse(uid.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out value) && value > 0;
            var status = PlayerButton(player, "PlayerStatus", S.PlayerStatus, async () =>
            {
                if (ReadUid(out var value)) await Query(token => client.PlayerStatusAsync(value, token));
            });
            DockPanel.SetDock(status, Dock.Right);
            status.ToolTip = S.CheckPlayerAvailabilityAndGameNode;
            player.Children.Add(new TextBlock { Text = "UID", VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 0) });
            player.Children.Add(uid);
            uid.TextChanged += (_, _) =>
            {
                status.IsEnabled = ReadUid(out _);
                reply.Visibility = Visibility.Collapsed;
            };
        }

        internal void PlayerManagement()
        {
            StatusQueries();
            var sessionActions = new UniformGrid { Rows = 1 };
            if (Available.Has(ShenUsage.Relog) || Available.Has(ShenUsage.Kick))
                SectionCard(0, UiText.Connection.TargetUID + " " + workbench.ShenUid).Children.Add(sessionActions);
            void ActionFor(string path, string id, string label)
            {
                if (Available.Has(path)) PlayerButton(sessionActions, id, label, () => workbench.PrepareShen(path));
            }
            ActionFor(ShenUsage.Relog, "Relog", S.Relog);
            ActionFor(ShenUsage.Kick, "Kick", S.Kick);
            if (Available.Has(ShenUsage.Mute) || Available.Has(ShenUsage.Unmute))
            {
                var moderation = SectionCard(1, S.ChatBan + "  ·  UID " + workbench.ShenUid);
                if (Available.Has(ShenUsage.Mute))
                {
                    var duration = Parameter(moderation, "ChatDuration", S.ChatDuration, "10m");
                    CommandOrigin draft = null;
                    var mute = PlayerButton(moderation, "ChatBan", S.ChatBan, () =>
                    {
                        var request = new ShenRequest(ShenUsage.Mute, duration.Text);
                        workbench.PrepareShen(request);
                        draft = workbench.OwnedPreview(request);
                    });
                    bindings.Add(() =>
                    {
                        var request = new ShenRequest(ShenUsage.Mute, duration.Text);
                        mute.IsEnabled = request.Build(workbench.PlayerSession) != null;
                        if (draft != null && draft == workbench.CurrentPreview && View.IsVisible)
                            draft = workbench.EditShenDraft(request, draft);
                    });
                }
                if (Available.Has(ShenUsage.Unmute))
                    PlayerButton(moderation, "Unmute", S.Unmute, () => workbench.PrepareShen(ShenUsage.Unmute));
            }
            SectionCard(1, S.NativeCommand, folded: true).Children.Add(new ShenCommandForm(workbench));
        }
    }
}
