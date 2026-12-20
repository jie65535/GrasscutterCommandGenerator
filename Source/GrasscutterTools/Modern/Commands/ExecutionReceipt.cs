// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    // One row represents one actual request. A pipe-separated plugin response
    // gives no reliable information about the individual commands inside it.
    internal sealed class ExecutionReceipt : INotifyPropertyChanged
    {
        private readonly ServerFamily syntax;
        internal ExecutionReceipt(string command, int number, ServerFamily syntax)
        {
            this.syntax = syntax;
            Command = command;
            Number = number;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public string Command { get; }
        public int Number { get; }
        public string Caption => CommandPreview.Friendly(Command, new CommandLabels(), syntax) ?? Command;
        private enum Outcome { Unsent, Sending, Denied, Rejected, Failed, NoDetails, Replied, Confirmed }
        private Outcome outcome;
        private string reply;
        // A language change should translate the presentation, never the server's reply.
        public string State => outcome switch
        {
            Outcome.Unsent => UiText.Commands.Unsent,
            Outcome.Sending => UiText.Commands.Sending,
            Outcome.Denied => CommandDock.PermissionDenied,
            Outcome.Rejected => UiText.Play.Rejected,
            Outcome.Failed => UiText.Commands.Unconfirmed,
            Outcome.Confirmed => UiText.Play.Confirmed,
            Outcome.NoDetails => UiText.Commands.Unconfirmed,
            _ => Command.Contains("|") ? UiText.Commands.GroupReply : UiText.Commands.Replied
        };
        public string Reply => outcome == Outcome.NoDetails ? UiText.Commands.NoDetailsReturnedCheckInGame +
            (Servers.AstaCommands.IsSyntaxHint(reply) ? "\n" + reply : "") : reply;
        public bool NeedsReview => outcome is Outcome.Failed or Outcome.NoDetails or Outcome.Denied or Outcome.Rejected;
        internal bool Sent => outcome != Outcome.Unsent;
        internal bool Denied => outcome == Outcome.Denied;
        internal bool Failed => outcome == Outcome.Failed;

        internal void Update(string reply, bool failed, bool noDetails, bool denied = false)
        {
            outcome = denied ? Outcome.Denied : failed ? Outcome.Failed
                : reply == null ? Outcome.Sending : noDetails ? Outcome.NoDetails :
                Servers.AstaCommands.Rejected(reply) ? Outcome.Rejected :
                Servers.AstaCommands.ConfirmedGrant(Command, reply) ? Outcome.Confirmed : Outcome.Replied;
            this.reply = reply;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    // The window owns the execution state. Switching layout or language replaces
    // its controls, but must never make a previously sent request look unsent.
    internal sealed class CommandReceipts
    {
        internal ExecutionReceipt[] Rows { get; private set; } = Array.Empty<ExecutionReceipt>();
        internal ServerFamily Syntax { get; private set; }
        internal CommandOrigin Session { get; private set; }
        internal string Input { get; private set; }
        internal Remainder Unsent { get; private set; }
        internal Remainder Prepared { get; set; }
        private string interruptedInput, interruptedQueue, uncertainInput;

        // A hotkey or timer may run while the interrupted input is still in the dock.
        // Keep the unsent requests independent of the most recent log rows.
        internal sealed class Remainder
        {
            public string Source;
            public string[] Commands;
            public string Preview;
            public CommandOrigin Session;
            public bool CanResume(object endpoint) => Session?.Matches(endpoint) == true;
        }

        internal static bool Matches(string text, string reference) => reference != null &&
            (text == reference || text != null && text.Split('|').Select(c => c.Trim())
                .SequenceEqual(reference.Split('|').Select(c => c.Trim())));

        internal void Begin(string[] commands, object session, string preview)
        {
            if (preview != null)
            {
                if (Matches(preview, interruptedInput)) interruptedInput = null;
                if (Matches(preview, interruptedQueue)) interruptedQueue = null;
                if (Matches(preview, uncertainInput)) uncertainInput = null;
                if (Matches(preview, Unsent?.Source) || Matches(preview, Unsent?.Preview)) Unsent = null;
                if (Matches(preview, Prepared?.Preview)) Prepared = null;
            }
            Syntax = session is ShenClient ? ServerFamily.OpenShen : (session as OpenCommandAPI)?.Dialect ?? ServerFamily.Grasscutter;
            Rows = commands.Select((command, i) => new ExecutionReceipt(command, i + 1, Syntax)).ToArray();
            Session = CommandOrigin.Bind(session);
            Input = preview;
        }

        internal void MarkUncertain() => uncertainInput = Input ?? uncertainInput;

        internal void Interrupted(string mergedQueue, bool failed)
        {
            if (Rows.Length <= 1)
            {
                if (failed && Input != null) uncertainInput = Input;
                return;
            }
            if (Input != null)
            {
                interruptedInput = Input;
                // A second interruption while resuming must not remove the warning
                // on the original queue that can still be applied in one click.
                if (Input == mergedQueue) interruptedQueue = Input;
            }
            var rest = Rows.Where(row => !row.Sent).Select(row => row.Command).ToArray();
            if (rest.Length == 0) return;
            Unsent = new Remainder
            {
                Source = Input,
                Commands = rest,
                Preview = string.Join(" | ", rest).Replace("\r", "\\r").Replace("\n", "\\n"),
                Session = this.Session
            };
        }

        internal bool StaleRecovery(string text, object endpoint) =>
            Matches(text, Prepared?.Preview) && !Prepared.CanResume(endpoint);

        internal string[] PreparedCommands(string text) => Matches(text, Prepared?.Preview) ? Prepared.Commands : null;

        internal string RepeatWarning(string text) => Matches(text, uncertainInput)
            ? UiText.Commands.RepeatUnconfirmedAction
            : Matches(text, interruptedInput) || Matches(text, interruptedQueue)
                ? UiText.Commands.SomeActionsMayAlreadyHaveTakenEffect : null;
    }

    internal partial class CommandDock
    {
        private CommandReceipts Receipts => form.Receipts;
        private bool showRawLog;

        internal void TakeReceipts(CommandDock previous = null)
        {
            showRawLog = previous?.showRawLog == true;
            Results.ItemsSource = Receipts.Rows;

            int total = Receipts.Rows.Length;
            var last = Receipts.Rows.LastOrDefault(row => row.Sent);
            if (last?.Denied == true)
            {
                receipt = PermissionReceipt(last.Number, total);
                if ((previous == null || previous.SamePermissionSession) && form.CurrentSession is OpenCommandAPI api &&
                    Receipts.Session?.Matches(api) == true)
                {
                    ConfigurePermissionHelp(total, last.Command, api);
                    if (previous?.PermissionSteps.Visibility == Visibility.Visible)
                    {
                        PermissionSteps.Visibility = Visibility.Visible;
                        TogglePermission.Content = UiText.Common.Collapse;
                    }
                }
            }
            else if (last != null)
            {
                receipt = last.Failed || last.Number < total
                    ? StoppedReceipt(last.Number - (last.Failed ? 1 : 0), total, last.Failed)
                    : labels.Reply + (total > 1 ? $"  {total}/{total}" : "");
            }
            if (previous?.active == Panel.Permission && SamePermissionSession) Show(Panel.Permission);
            else if (previous?.active == Panel.Log) ShowLog();
            else RefreshReceipts();
        }

        internal void BeginReceipts(string[] commands, object session, string preview)
        {
            ClearPermissionHelp();
            Receipts.Begin(commands, session, preview);
            showRawLog = false;
            Results.ItemsSource = Receipts.Rows;
            RefreshReceipts();
        }

        private void RefreshReceipts()
        {
            bool log = active == Panel.Log;
            bool hasRows = Receipts.Rows.Length > 0;
            SwitchResults.Visibility = VisibleIf(log && hasRows);
            SwitchResults.Content = showRawLog ? UiText.Commands.Results
                : UiText.Commands.RawLog;
            Output.Visibility = VisibleIf(log && (showRawLog || !hasRows));
            Results.Visibility = VisibleIf(log && !showRawLog && hasRows);
            bool recover = log && !busy && Receipts.Unsent != null;
            PrepareUnsent.Visibility = VisibleIf(recover);
            if (!recover) return;
            int count = Receipts.Unsent.Commands.Length;
            PrepareUnsent.Content = Receipts.Rows.Any(row => !row.Sent)
                ? UiText.Commands.PrepareUnsent(count)
                : UiText.Commands.EarlierUnsent(count);
            PrepareUnsent.IsEnabled = Receipts.Unsent.CanResume(form.CurrentSession);
            ToolTipService.SetShowOnDisabled(PrepareUnsent, true);
            PrepareUnsent.ToolTip = PrepareUnsent.IsEnabled
                ? UiText.Commands.PreviewOnlyUnconfirmedRequestsAreExcluded
                : ChangedConnection;
        }

        internal static string ChangedConnection => UiText.Commands.ConnectionChangedCheckTheTargetAndSelect;

        private void ToggleResults(object sender, RoutedEventArgs args)
        {
            showRawLog = !showRawLog;
            RefreshReceipts();
            if (showRawLog) Output.ScrollToEnd();
        }

        private void PreviewUnsent(object sender, RoutedEventArgs args)
        {
            if (busy || Receipts.Unsent == null) return;
            if (!Receipts.Unsent.CanResume(form.CurrentSession))
            {
                Notify(ChangedConnection);
                RefreshReceipts();
                return;
            }
            if (!string.IsNullOrWhiteSpace(Command.Text) && !CommandReceipts.Matches(Command.Text, Receipts.Unsent.Source) &&
                !CommandReceipts.Matches(Command.Text, Receipts.Unsent.Preview))
            {
                Notify(UiText.Commands.FinishOrClearTheNewActionFirst);
                return;
            }
            Receipts.Prepared = Receipts.Unsent;
            Edit(Receipts.Prepared.Preview);
            form.BindPreview(Receipts.Prepared.Preview, Receipts.Prepared.Session);
            Show(Panel.Preview);
            Prepared();
        }

        // Only an explicit, synchronized queue requests per-row delivery.
        // Raw user commands and other plugin callers keep their native grouping.
        internal bool IsAppliedQueue(string text) => text == form.MergedQueueText && Combine(out _) == text;

        internal string[] PreparedCommands(string text) => Receipts.PreparedCommands(text);
        internal bool RepeatsInterruptedBatch => Receipts.RepeatWarning(Command.Text) != null;

        internal bool CanRunPreview()
        {
            if (Receipts.StaleRecovery(Command.Text, form.CurrentSession))
            {
                Notify(ChangedConnection);
                return false;
            }
            var preview = Command.Text;
            var message = Receipts.RepeatWarning(preview);
            if (message == null || form.CurrentSession == null) return true;
            var session = form.CurrentSession;
            ShowLog();
            return WorkbenchDialog.Ask(message, labels.Log, MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes && session == form.CurrentSession &&
                Command.Text == preview && CanInvokeCurrent();
        }
    }
}
