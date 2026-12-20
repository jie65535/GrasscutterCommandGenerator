// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Game;
using GrasscutterTools.Modern;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;
using P = GrasscutterTools.UiText.Play;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        private OperationSession spawnSession;
        private string lastSpawn;

        internal string RepeatableSpawn
        {
            get
            {
                if (lastSpawn != null && !spawnSession.IsCurrent(CaptureOperationSession())) lastSpawn = null;
                return lastSpawn;
            }
        }

        internal event Action SpawnChanged;

        // Only retain single, numeric spawn requests for the active recipient.
        // Exclude the energy orbs used as the Grasscutter recharge fallback.
        internal static bool CanRepeatSpawn(string line, OperationTarget target)
        {
            if (!target.UsesOpenCommand || string.IsNullOrEmpty(line) || line.Length > 512) return false;
            var match = Regex.Match(line, @"\A/?spawn (?!2008\b)[1-9]\d*(?: (?:--(?:level|amount|hp|max-hp|atk|def|ai|pos)=|lv|x|hp|maxhp|atk|def|ai)?-?\d+)*(?: @(\d+))?\z");
            return match.Success && int.TryParse(line.Split(' ')[1], out _) && match.Groups[1].Value == (target.ConsoleUid?.ToString() ?? "");
        }

        private void RememberAction(OperationSession session, string line)
        {
            if (CanRepeatSpawn(line, session.Target))
            {
                spawnSession = session;
                lastSpawn = line;
                SpawnChanged?.Invoke();
            }
            else
            {
                RememberTrip(session, line);
                workbench?.InvalidateQuest(line);
            }
        }

        internal string[] SpawnLines(string line, bool restore)
        {
            var target = CaptureOperationSession().Target;
            if (!target.UsesOpenCommand) return Array.Empty<string>();
            return restore ? new GameOperation { Kind = OperationKind.Restore }.Build(target).Concat(new[] { line }).ToArray()
                : new[] { line };
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal string EnergyLabel => Family == ServerFamily.Grasscutter ? P.Orbs : P.Energy;
        internal string RestoreHint => Capabilities.Supports(new GameOperation { Kind = OperationKind.Energy })
            ? P.Heal + " + " + EnergyLabel : P.Heal;

        internal void BindRestore()
        {
            var session = form.CaptureOperationSession();
            if (!session.Target.UsesOpenCommand) return;
            var lines = new GameOperation { Kind = OperationKind.Restore }.Build(session.Target);
            form.FillLoadout(string.Join(" | ", lines), CommandOrigin.Generated(CurrentSession, lines));
            form.NavigateTo<PageHotKey>()?.AddNewHotKey(P.Ready);
        }

        private bool restoreBeforeSpawn;

        internal void SpawnOptions(StackPanel panel, PageEditor editor, PageSpawn page)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var restore = new CheckBox { Content = P.ReadySpawn, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(restore);
            var again = ToolButton(row, P.Again);
            var reset = ToolButton(row, UiText.Commands.RestoreDefaults);
            reset.Click += (_, _) =>
            {
                restoreBeforeSpawn = page.RestoreBeforeSpawn = false;
                var lines = form.CollectGenerated(page.ResetSpawn);
                if (lines.Length > 0) form.FillLoadout(string.Join(" | ", lines), form.CollectedOrigin);
                Refresh();
            };
            panel.Children.Insert(0, row);
            void Refresh()
            {
                row.Visibility = VisibleIf(Capabilities.UsesOpenCommand && page.OnSpawnParameters);
                restore.IsChecked = page.RestoreBeforeSpawn = restoreBeforeSpawn;
                reset.Visibility = VisibleIf(page.HasCustomSpawn || restoreBeforeSpawn);
                restore.ToolTip = RestoreHint;
                var line = form.RepeatableSpawn;
                again.Visibility = VisibleIf(line != null);
                if (line == null || Equals(again.ToolTip, line)) return;
                var args = line.Split(' ');
                var count = Regex.Match(line, @" (?:x|--amount=)(\d+)\b");
                var name = GameData.Monsters[int.Parse(args[1])];
                again.Content = new TextBlock
                {
                    Text = P.Again + " · " + (name == ItemMap.EmptyName ? args[1] : name) +
                        " ×" + (count.Success ? count.Groups[1].Value : "1"),
                    TextWrapping = TextWrapping.Wrap, MaxWidth = 220
                };
                again.ToolTip = line;
            }
            restore.Click += (_, _) =>
            {
                restoreBeforeSpawn = page.RestoreBeforeSpawn = restore.IsChecked == true;
                Refresh();
                // Only update the existing spawn draft. Never inherit Ctrl/Alt here.
                if (page.LastSpawnArgs == null || !Capabilities.UsesOpenCommand) return;
                var target = form.CaptureOperationSession().Target;
                var line = target.WithTarget("/spawn " + page.LastSpawnArgs);
                if (form.CommandText != string.Join(" | ", form.SpawnLines(line, !page.RestoreBeforeSpawn)) ||
                    form.PreviewOrigin != null && !form.PreviewOrigin.Matches(CurrentSession)) return;
                var lines = form.SpawnLines(line, page.RestoreBeforeSpawn);
                form.FillLoadout(string.Join(" | ", lines), CommandOrigin.Generated(CurrentSession, lines));
            };
            QuickInput.Bind(again, this, () =>
            {
                if (form.RepeatableSpawn is not string line) { Refresh(); return; }
                QuickAction(() => form.PrepareLines(form.SpawnLines(line, page.RestoreBeforeSpawn), CurrentSession));
            });
            again.ContextMenu = new ContextMenu();
            again.ContextMenu.Opened += (_, _) =>
            {
                var line = form.RepeatableSpawn;
                again.ContextMenu.Items.Clear();
                if (line == null) return;
                var lines = form.SpawnLines(line, page.RestoreBeforeSpawn);
                again.ContextMenu.Items.Add(MenuAction(P.BindKey, QuickInput.Capture(this, () =>
                {
                    form.FillLoadout(string.Join(" | ", lines), CommandOrigin.Generated(CurrentSession, lines));
                    form.NavigateTo<PageHotKey>()?.AddNewHotKey(P.Again);
                })));
            };
            form.SpawnChanged += Refresh;
            editor.TrackSpawn(Refresh, () =>
            {
                form.SpawnChanged -= Refresh;
                page.RestoreBeforeSpawn = false;
            });
            Refresh();
        }
    }

    internal sealed partial class PageEditor
    {
        internal void TrackSpawn(Action update, Action dispose)
        {
            bindings.Add(update);
            detach.Add(dispose);
        }
    }
}
