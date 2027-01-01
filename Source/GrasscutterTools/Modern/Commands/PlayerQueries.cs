// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GrasscutterTools.Servers;
using P = GrasscutterTools.UiText.Play;

namespace GrasscutterTools.Modern
{
    internal static class PlayerQueries
    {
        internal static string Heading(OperationTarget target) => target.PlayerUid > 0
            ? "UID " + target.PlayerUid : target.ConsoleUid.HasValue ? "UID " + target.ConsoleUid : UiText.Catalog.ServerDefaultTarget;

        internal static async Task<string> Read(OperationSession session, GameOperation operation)
        {
            if (!session.Connected || session.Native ||
                operation.Kind is not (OperationKind.QuestStatus or OperationKind.QuestList or OperationKind.Position) &&
                !(operation.Kind == OperationKind.Waypoints && operation.Id == 0)) return null;
            var line = operation.Build(session.Target).SingleOrDefault();
            return line == null ? null : await session.SendAsync(line.TrimStart('/'));
        }

        // A server query has no player selector. Never put it in a player's batch.
        internal static Task<string> OnlineCount(OperationSession session, CancellationToken cancellation)
        {
            if (!session.Connected || session.Endpoint is not ShenClient client ||
                !client.Catalog.Has(ShenUsage.List)) throw new InvalidOperationException(Workbench.UnsupportedAction);
            return client.ExecuteAsync(ShenUsage.List, cancellationToken: cancellation);
        }

        internal static string Reply(string reply) => string.IsNullOrWhiteSpace(reply)
            ? UiText.Commands.NoDetailsReturnedCheckInGame
            : PermissionReply.IsDenied(reply) ? CommandDock.PermissionDenied + "\n" + reply : reply;

        internal static int QuestState(string reply, int id)
        {
            if (string.IsNullOrWhiteSpace(reply)) return -1;
            var m = Regex.Match(reply.Trim(), @"^(?:Quest|任务|任務|Квест)\s*" + id +
                @"(?!\d)[^\r\n]*\(([0-4])\)[。.]?$", RegexOptions.IgnoreCase);
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        internal static string QuestLabel(string reply, int id)
        {
            if (string.IsNullOrWhiteSpace(reply) || PermissionReply.IsDenied(reply)) return null;
            var state = QuestState(reply, id);
            if (state < 0)
            {
                var match = Regex.Match(reply.Trim(), "^" + id + @" status: (?:QUEST_STATE_)?([A-Z]+)$");
                state = match.Groups[1].Value switch
                {
                    "NONE" or "UNSTARTED" => 1, "UNFINISHED" => 2, "FINISHED" => 3, "FAILED" => 4, _ => -1
                };
            }
            return state switch
            {
                0 or 1 => P.Inactive, 2 => P.QuestActive, 3 => P.QuestDone, 4 => P.QuestFailed,
                _ => Progress(reply, id, false).StartsWith(P.Missing + "\n", StringComparison.Ordinal) ? P.Missing : null
            };
        }

        internal static string Progress(string reply, int id, bool main)
        {
            if (string.IsNullOrWhiteSpace(reply) || PermissionReply.IsDenied(reply)) return Reply(reply);
            var key = (main ? "m" : "") + id;
            int state = QuestState(reply, id);
            string note = Regex.IsMatch(reply, @"(?i)^(?:任务不存在|任務不存在|未找到任務|Quest (?:not found|does not exist)|Квест не найден|" +
                key + @" status: Not found)[。.]?\s*$") ? P.Missing :
                state is 0 or 1 || Regex.IsMatch(reply, "^" + key + @" status: (?:QUEST_STATE_)?(?:NONE|UNSTARTED)\b") ? P.Inactive :
                state < 0 && !reply.StartsWith(key + " status: ", StringComparison.Ordinal) ? P.Unknown : "";
            return note.Length == 0 ? reply : note + "\n" + reply;
        }

        // The trip editor accepts whole coordinates. Ignore the separate rotation
        // vector and never infer a scene from a partial response.
        internal static bool Position(string reply, out int scene, out string[] xyz)
        {
            scene = 0;
            xyz = null;
            var rows = (reply ?? "").Trim().Replace("\r", "").Split('\n');
            if (rows.Length != 3 || !Regex.IsMatch(rows[1], @"^(?:Rotation|旋转|旋轉|Поворот)\s*[:：]", RegexOptions.IgnoreCase))
                return false;
            var coords = Regex.Match(rows[0], @"^(?:Coordinates|坐标|坐標|Координаты)\s*[:：]\s*(.+)$", RegexOptions.IgnoreCase);
            var map = Regex.Match(rows[2], @"^(?:Scene\s*ID|场景\s*ID|場景\s*ID|ID сцены)\s*[:：]\s*(\d+)$", RegexOptions.IgnoreCase);
            if (!coords.Success || !int.TryParse(map.Groups[1].Value, out scene) || scene <= 0) return false;
            var values = coords.Groups[1].Value.Split(',');
            if (values.Length != 3) return false;
            for (int i = 0; i < 3; i++)
            {
                if (!decimal.TryParse(values[i].Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal value) || value < int.MinValue || value > int.MaxValue) return false;
                values[i] = Math.Round(value, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
            }
            xyz = values;
            return true;
        }
    }

    internal partial class Workbench
    {
        private static Button ToolButton(Panel parent, string label)
        {
            var button = new Button { Content = label, Margin = new Thickness(0, 4, 5, 3), Padding = new Thickness(7, 4, 7, 4) };
            parent?.Children.Add(button);
            return button;
        }

        private static TextBox NumberInput(Panel parent, string label)
        {
            var input = new TextBox { Width = 108, MaxLength = 10, Margin = new Thickness(0, 4, 5, 3) };
            TextField.SetHint(input, label);
            AutomationProperties.SetName(input, label);
            parent.Children.Add(input);
            return input;
        }

        private static TextBox ResponseBox(Panel parent)
        {
            var box = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 135,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
            parent.Children.Add(box);
            return box;
        }

        private async Task Query(Panel actions, TextBox output, GameOperation operation, Action<OperationSession, string> after = null)
        {
            var session = form.CaptureOperationSession();
            if (!session.Connected) { RequestSignIn(); return; }
            actions.IsEnabled = false;
            output.Visibility = Visibility.Visible;
            output.Text = UiText.Commands.Sending;
            bool Current() => output.IsVisible && session.IsCurrent(form.CaptureOperationSession());
            try
            {
                var reply = await PlayerQueries.Read(session, operation);
                if (!Current()) { output.Text = CommandDock.ChangedConnection; return; }
                var detail = operation.Kind == OperationKind.QuestStatus
                    ? PlayerQueries.Progress(reply, operation.Id, operation.MainQuest) : PlayerQueries.Reply(reply);
                output.Text = PlayerQueries.Heading(session.Target) + (operation.Id > 0 ? " · #" + (operation.MainQuest ? "m" : "") + operation.Id : "") +
                    "\n" + detail;
                if (!string.IsNullOrWhiteSpace(reply) && !PermissionReply.IsDenied(reply)) after?.Invoke(session, reply);
            }
            catch (Exception ex) { output.Text = Current() ? ex.Message : CommandDock.ChangedConnection; }
            finally { actions.IsEnabled = true; }
        }

        private Action<int, string> showQuestUpdate;
        private readonly Dictionary<int, string> questReplies = new();
        private OperationSession questOwner;

        private string QuestReply(int id)
        {
            if (questReplies.Count > 0 && !questOwner.IsCurrent(form.CaptureOperationSession())) questReplies.Clear();
            return questReplies.TryGetValue(id, out var reply) ? reply : null;
        }

        private void RecordQuest(int id, string reply)
        {
            var session = form.CaptureOperationSession();
            if (!session.Connected) return;
            if (!questOwner.IsCurrent(session)) questReplies.Clear();
            questOwner = session;
            if (PlayerQueries.QuestLabel(reply, id) == null || reply.Length > 2048) questReplies.Remove(id);
            else questReplies[id] = reply;
        }

        private void AddShenQuestTools(Entry item)
        {
            var actions = new WrapPanel();
            bool limited = false;
            void Add(string path, string title, params string[] values)
            {
                if (!HasShen(path)) { limited = true; return; }
                var button = ToolButton(actions, title);
                button.SetResourceReference(BackgroundProperty, "Paper");
                QuickInput.Bind(button, this, () =>
                {
                    if (selectedEntry == item && button.IsVisible) PrepareShen(path, values);
                });
            }
            Add(ShenUsage.Force, UiText.Shen.ForceAccept, item.Id, "force");
            Add(ShenUsage.Fail, UiText.Shen.Fail, item.Id);
            if (actions.Children.Count > 0) Parameters.Children.Add(actions);

            // A main quest ID cannot be inferred reliably from a step number.
            var mains = new WrapPanel();
            var main = NumberInput(mains, UiText.Shen.MainQuestId);
            void MainAction(string path, string label)
            {
                if (!HasShen(path)) { limited = true; return; }
                var button = ToolButton(mains, label);
                button.SetResourceReference(BackgroundProperty, "Paper");
                button.IsEnabled = false;
                CommandOrigin draft = null;
                main.TextChanged += (_, _) =>
                {
                    button.IsEnabled = uint.TryParse(main.Text, NumberStyles.None, CultureInfo.InvariantCulture,
                        out var id) && id > 0;
                    // Only the last action prepared by this field may update the dock.
                    if (draft == null || draft != CurrentPreview || !draft.Matches(ActiveShen) || selectedEntry != item) return;
                    draft = EditShenDraft(button.IsEnabled ? new ShenRequest(path, main.Text) : default, draft);
                };
                QuickInput.Bind(button, this, () =>
                {
                    if (selectedEntry != item || !button.IsVisible) return;
                    var request = new ShenRequest(path, main.Text);
                    PrepareShen(request);
                    draft = OwnedPreview(request);
                });
            }
            MainAction(ShenUsage.Rollback, UiText.Shen.Rollback);
            MainAction(ShenUsage.FinishMain, UiText.Shen.FinishMain);
            MainAction(ShenUsage.Clear, UiText.Shen.ClearQuest);
            if (mains.Children.Count > 1)
                Parameters.Children.Add(new Expander { Header = UiText.Shen.MainQuestId, Content = mains, Margin = new Thickness(0, 5, 0, 0) });
            if (limited) Parameters.Children.Add(PlayerActions.Help(UiText.Shen.LimitedCommands));
        }

        private void AddQuestTools(Entry item)
        {
            if (!int.TryParse(item.Id, out int id) || id <= 0) return;
            if (IsShen)
            {
                AddShenQuestTools(item);
                return;
            }
            if (!Capabilities.UsesOpenCommand) return;
            var bar = new WrapPanel();
            Parameters.Children.Add(bar);
            var output = ResponseBox(Parameters);
            var status = new GameOperation { Kind = OperationKind.QuestStatus, Id = id };
            var badge = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 5, 0, 2) };
            Parameters.Children.Insert(Parameters.Children.IndexOf(bar), badge);
            void ShowBadge(string reply)
            {
                var label = PlayerQueries.QuestLabel(reply, id);
                badge.Visibility = VisibleIf(label != null);
                badge.Text = label;
                badge.ToolTip = reply;
                badge.SetResourceReference(ForegroundProperty, label == P.QuestActive ? "Accent" :
                    label == P.QuestFailed ? "WarningText" : "Subtle");
                if (label == P.QuestDone) badge.Foreground = System.Windows.Media.Brushes.SeaGreen;
            }
            ShowBadge(QuestReply(id));
            ToolButton(bar, P.Progress).Click += async (_, _) =>
            {
                ShowBadge(null);
                questReplies.Remove(id);
                await Query(bar, output, status, (_, reply) => { RecordQuest(id, reply); ShowBadge(reply); });
            };
            if (Family == ServerFamily.LunaGC)
            {
                var main = NumberInput(bar, P.Main);
                ToolButton(bar, P.Main).Click += async (_, _) =>
                {
                    if (!int.TryParse(main.Text, out int parent) || parent <= 0) { main.Focus(); return; }
                    await Query(bar, output, new GameOperation { Kind = OperationKind.QuestStatus, MainQuest = true, Id = parent });
                };
            }
            if (Family != ServerFamily.AstaPS) return;
            ToolButton(bar, P.QuestList).Click += async (_, _) =>
                await Query(bar, output, new GameOperation { Kind = OperationKind.QuestList });
            var skip = ToolButton(bar, P.Skip);
            var travel = new CheckBox { Content = P.Teleport, VerticalAlignment = VerticalAlignment.Center };
            bar.Children.Add(travel);
            QuickInput.Bind(skip, this, () => QuickAction(() => PrepareAction(new GameOperation
                { Kind = OperationKind.QuestSkip, Id = id, TravelAfterSkip = travel.IsChecked == true })));
            showQuestUpdate = (quest, text) =>
            {
                if (id != quest || selectedEntry != item || !bar.IsVisible) return;
                output.Visibility = Visibility.Visible;
                output.Text = text;
                ShowBadge(QuestReply(id));
            };
        }

        internal void InvalidateQuest(string command)
        {
            if (questReplies.Count == 0) return;
            var change = Regex.Match(command, @"^[/!]?(?:q|quest) +(?:add|finish|remove|skip|reset) +(all|[0-9]+)\b", RegexOptions.IgnoreCase);
            if (!change.Success) return;
            if (int.TryParse(change.Groups[1].Value, out int id))
            {
                if (!questReplies.Remove(id)) return;
            }
            else questReplies.Clear();
            if (selectedEntry?.Page is Pages.PageQuest && CatalogView.IsVisible) ShowSelection();
        }

        internal void QuestUpdated(int id, string text, string reply)
        {
            RecordQuest(id, reply);
            showQuestUpdate?.Invoke(id, text);
        }

        private void AddPositionTools(WrapPanel bar)
        {
            if (!Capabilities.UsesOpenCommand) return;
            var output = ResponseBox(TravelBar);
            output.MaxHeight = 70;
            ToolButton(bar, P.Current).Click += async (_, _) =>
                await Query(bar, output, new GameOperation { Kind = OperationKind.Position }, (session, reply) =>
                {
                    if (!PlayerQueries.Position(reply, out var scene, out var xyz))
                    {
                        output.Text = P.InvalidPosition + "\n" + output.Text;
                        return;
                    }
                    var point = new TravelPoint { Name = P.Current, SceneId = scene.ToString(), Coordinates = xyz, IncludeSceneId = true };
                    if (!point.Valid) return;
                    form.RememberPosition(session, new GameOperation { Kind = OperationKind.Teleport, Map = scene, Coordinates = xyz });
                    output.Visibility = Visibility.Collapsed;
                    ShowTravelInput(point, session);
                    Notify(P.Saved);
                });
            var back = ToolButton(bar, P.Return);
            back.Visibility = VisibleIf(form.ReturnPosition() != null);
            QuickInput.Bind(back, this, () =>
            {
                var point = form.ReturnPosition();
                if (point != null) QuickAction(() => PrepareAction(point));
                else Notify(CommandDock.ChangedConnection);
            });
            if (Family != ServerFamily.AstaPS) return;
            var areas = new WrapPanel { Visibility = Visibility.Collapsed };
            TravelBar.Children.Add(areas);
            ToolButton(bar, UiText.Travel.LocationTools + " ▾").Click += (_, _) =>
                areas.Visibility = VisibleIf(areas.Visibility != Visibility.Visible);
            ToolButton(areas, P.Areas).Click += async (_, _) =>
                await Query(areas, output, new GameOperation { Kind = OperationKind.Waypoints });
            var area = NumberInput(areas, P.Area);
            var unlock = ToolButton(areas, P.Unlock);
            unlock.IsEnabled = false;
            area.TextChanged += (_, _) => unlock.IsEnabled = int.TryParse(area.Text, out int id) && id > 0;
            QuickInput.Bind(unlock, this, () =>
            {
                if (int.TryParse(area.Text, out int id) && id > 0)
                    QuickAction(() => PrepareAction(new GameOperation { Kind = OperationKind.Waypoints, Id = id }));
            });
        }
    }
}

namespace GrasscutterTools.Forms
{
    using GrasscutterTools.Modern;

    internal partial class FormMain
    {
        private OperationSession locationOwner;
        private GameOperation returnPosition;

        internal void RememberPosition(OperationSession session, GameOperation position)
        {
            locationOwner = session;
            returnPosition = position;
        }

        internal GameOperation ReturnPosition() => returnPosition != null &&
            locationOwner.IsCurrent(CaptureOperationSession()) ? returnPosition : null;
    }
}
