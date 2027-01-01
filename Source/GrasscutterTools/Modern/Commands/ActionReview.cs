// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using GrasscutterTools.Modern;
using GrasscutterTools.Servers;
using P = GrasscutterTools.UiText.Play;
using S = GrasscutterTools.UiText.Shen;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        internal static string ScopeWarning(string line)
        {
            string key = Regex.Replace(line.Trim().TrimStart('/', '!').ToLowerInvariant(), @"\s+", " ");
            var tokens = key.Split(' ');
            string sub = tokens.ElementAtOrDefault(1);
            return tokens[0] switch
            {
                "say" or "sendmessage" or "sendservmsg" or "sendservermessage" or "broadcast" or "announce" or "a" => P.Broadcast,
                "stop" or "shutdown" => P.Shutdown,
                "kick" => P.Kick,
                "account" when sub is "delete" or "remove" => P.Delete,
                "killall" or "dpsstop" or "kill_all_monster" => P.Scene,
                "dps" when sub == "stop" => P.Scene,
                "kill" when sub == "all" => P.Scene,
                "tpall" or "teleportall" => P.World,
                "tp" or "teleport" when sub == "all" => P.World,
                "mail" or "sendmail" or "sendmailall" or "sysmail" or "systemmail" or "smail"
                    when tokens.Any(x => x is "all" or "@all" or "--all" or "system" or "sendmailall") => P.Broadcast,
                "quest" or "q" when sub == "skip" || tokens.Contains("all") => P.Bulk,
                "unlockall" or "unlock" or "waypoints" when sub != "list" => P.Bulk,
                "prop" when sub == "unlockmap" => P.Bulk,
                "achievement" or "ach" or "tag" or "avatar" or "setconst" or "resetconst"
                    when tokens.Any(x => x is "grantall" or "revokeall" or "unlockall" or "all" or "--all") => P.Bulk,
                _ => null
            };
        }

        // Read the final command, including queued actions. A manual selector overrides the default UID.
        internal static string ShenQuestChange(string line, out string player)
        {
            player = null;
            var match = Regex.Match(line.Trim(),
                @"\A[!/]?quest\s+(rollback|clear|finish-parent|fail|accept)\s+(?:@([0-9]+)\s+)?([0-9]+)(\s+force)?\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) return null;
            string verb = match.Groups[1].Value.ToLowerInvariant();
            string action = verb switch
            {
                "rollback" => S.Rollback,
                "clear" => S.ClearQuest,
                "finish-parent" => S.FinishMain,
                "fail" => S.Fail,
                "accept" when match.Groups[4].Success => S.ForceAccept,
                _ => null
            };
            if (action == null) return null;
            if (match.Groups[2].Success) player = "UID " + match.Groups[2].Value;
            string label = verb is "fail" or "accept" ? S.QuestId : S.MainQuestId;
            return $"{action}  ·  {label} {match.Groups[3].Value}";
        }

        // Only one explicit subquest is eligible for the assisted skip flow.
        private static readonly Regex SkipStep = new(
            @"\A/?quest skip ([1-9][0-9]*) --steps 1(?: --tp)?(?: @([1-9][0-9]*))?\z", RegexOptions.CultureInvariant);

        private async Task<(bool Continue, int Quest)> ReviewActions(OperationSession session, string[] commands, ShenInvocation single)
        {
            var lines = commands.SelectMany(s => Regex.Split(s, @"\||\n(?=[/!])")).Select(s => s.Trim()).ToArray();
            var warnings = new List<string>();
            int quest = 0;
            string target = PlayerQueries.Heading(session.Target);
            if (single != null)
            {
                var client = (ShenClient)session.Endpoint;
                var region = string.IsNullOrEmpty(client.Region) ? client.Endpoint.Authority : client.Region;
                var change = ShenQuestChange(single.Line, out string player);
                var question = $"{S.SendThisCommand}\n{region}  ·  {player ?? single.Scope}\n\n{single.Line}";
                if (change != null) question += $"\n\n{change}\n{S.QuestProgressWarning}";
                if (single.Manual) question += "\n\n" + UiText.Shen.OneOpenShenCommandAnExplicitTarget;
                if (ScopeWarning(single.Line) is string warning) question += "\n\n" + warning;
                return (WorkbenchDialog.ShowForm(this, question, "Open-Shen", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes, 0);
            }
            if (session.Target.Family == ServerFamily.AstaPS)
            {
                if (lines.Any(AstaCommands.UnsafeTarget))
                {
                    WorkbenchDialog.ShowForm(this, P.Unsafe, P.Risk, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return (false, 0);
                }
                if (lines.Length > 1 && lines.Any(line => SkipStep.IsMatch(line)))
                {
                    WorkbenchDialog.ShowForm(this, P.SingleStep, P.Skip);
                    return (false, 0);
                }
                var step = lines.SingleOrDefault(s => SkipStep.IsMatch(s));
                if (step != null)
                {
                    var match = SkipStep.Match(step);
                    string uid = session.Target.PlayerUid != 0 ? session.Target.PlayerUid.ToString() : session.Target.ConsoleUid?.ToString();
                    if (string.IsNullOrEmpty(uid) || match.Groups[2].Value != (session.Target.PlayerUid == 0 ? uid : "") ||
                        !int.TryParse(match.Groups[1].Value, out quest))
                    {
                        WorkbenchDialog.ShowForm(this, UiText.Catalog.CheckTarget, P.Skip);
                        return (false, 0);
                    }
                    var reply = await QueryProgress(session, quest);
                    if (!session.IsCurrent(CaptureOperationSession())) return (false, 0);
                    string progress = PlayerQueries.Progress(reply, quest, false);
                    if (PlayerQueries.QuestState(reply, quest) != 2)
                    {
                        WorkbenchDialog.ShowForm(this, progress, P.Progress + " #" + quest);
                        return (false, 0);
                    }
                    warnings.Add(progress);
                }
            }
            var changes = new List<string>();
            foreach (string line in lines)
            {
                if (session.Native && ShenQuestChange(line, out _) is string change)
                    changes.Add(change);
                string warning = ScopeWarning(line);
                if (warning != null) warnings.Add(warning + "\n" + line);
            }
            if (lines.Count(line => Regex.IsMatch(line, @"(?i)^[/!]?(?:q|quest|achievement) +(add|finish|grant|revoke)\b")) > 2)
                warnings.Add(P.Bulk + "\n" + string.Join("\n", lines.Take(5)));
            if (changes.Count > 0)
                warnings.Insert(0, string.Join("\n", changes) + "\n\n" + S.QuestProgressWarning);
            if (warnings.Count == 0) return (true, 0);
            var summary = string.Join("\n\n", warnings.Take(6));
            if (warnings.Count > 6) summary += "\n… +" + (warnings.Count - 6);
            return (WorkbenchDialog.ShowForm(this, target + "\n\n" + summary, P.Risk, MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes, quest);
        }

        private async Task<string> QueryProgress(OperationSession session, int quest)
        {
            string reply;
            try
            {
                reply = await PlayerQueries.Read(session, new GameOperation { Kind = OperationKind.QuestStatus, Id = quest });
            }
            catch (Exception ex)
            {
                if (session.IsCurrent(CaptureOperationSession())) workbench?.Notify(ex.Message);
                return null;
            }
            if (!session.IsCurrent(CaptureOperationSession())) return null;
            var text = PlayerQueries.Heading(session.Target) + " · #" + quest + "\n" + PlayerQueries.Progress(reply, quest, false);
            workbench?.QuestUpdated(quest, text, reply);
            TxtCommandRunLog.AppendText(text + Environment.NewLine);
            return reply;
        }
    }
}
