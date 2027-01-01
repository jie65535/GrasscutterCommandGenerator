// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Globalization;
using System.Windows.Data;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GrasscutterTools.Forms;

namespace GrasscutterTools.Modern
{
    internal sealed class ActionCaption : IValueConverter
    {
        private readonly CommandLabels labels = new();

        public object Convert(object value, Type type, object parameter, CultureInfo culture) =>
            value is string text && !string.IsNullOrWhiteSpace(text) ? CommandPreview.Friendly(text, labels) ?? text : value;

        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    internal sealed class CommandDraft : INotifyPropertyChanged
    {
        private bool included = true;
        private string text;
        internal CommandOrigin Origin { get; set; }
        public string Caption => CommandPreview.Friendly(Text, new CommandLabels(), Origin?.Syntax ?? ServerFamily.Grasscutter) ?? Text;
        public event PropertyChangedEventHandler PropertyChanged;

        public bool Included
        {
            get => included;
            set
            {
                if (included == value) return;
                included = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Included)));
            }
        }

        public string Text
        {
            get => text;
            set
            {
                if (text == value) return;
                if (Origin?.Native == true) Origin = CommandOrigin.Invalid;
                text = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Caption)));
            }
        }
    }

    internal partial class CommandDock : UserControl, INotifyPropertyChanged
    {
        private enum Panel { None, Queue, History, Log, Preview, Permission }
        private Panel active;
        private readonly List<(int Index, CommandDraft Draft)> removed = new();
        private readonly HashSet<CommandDraft> observed = new();
        private bool watching, adding, editing, busy;
        private CommandOrigin acknowledged;
        public string ReviewLast => UiText.Commands.ReviewDetails;
        public event PropertyChangedEventHandler PropertyChanged;
        public Visibility CommandVisibility => VisibleIf(editing);
        public Visibility SummaryVisibility => VisibleIf(!editing);
        private FormMain form;
        private readonly CommandLabels labels = new();
        private readonly DispatcherTimer notice = new() { Interval = TimeSpan.FromSeconds(4) };
        private readonly DispatcherTimer waitDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private string pendingMessage, pendingInput;

        public CommandDock()
        {
            InitializeComponent();
            DataContext = labels;
            notice.Tick += (_, _) => ResetStatus();
            waitDelay.Tick += (_, _) =>
            {
                waitDelay.Stop();
                if (pendingMessage == null || !IsVisible || !IsLoaded) return;
                WaitMarker.Visibility = Visibility.Visible;
                Motion.Enter(WaitMarker, 3);
            };
            Loaded += (_, _) => { ObserveQueue(); RefreshWaitMarker(); };
            IsVisibleChanged += (_, _) => RefreshWaitMarker();
            Unloaded += (_, _) =>
            {
                notice.Stop();
                waitDelay.Stop();
                WaitMarker.Visibility = Visibility.Collapsed;
                if (!watching) return;
                CollectionChangedEventManager.RemoveHandler(form.CommandQueue, QueueChanged);
                StopObservingDrafts();
                watching = false;
            };
            SizeChanged += (_, _) => AddLabel.Visibility = VisibleIf(ActualWidth >= 800);
        }

        internal void Initialize(FormMain form)
        {
            this.form = form;
            Drafts.ItemsSource = form.CommandQueue;
            ObserveQueue();
            CopyButton.ToolTip = CopyText.Text = form.CopyLabel;
            AutomationProperties.SetName(CopyButton, form.CopyLabel);
            PreviewAction.ToolTip = UiText.Commands.ReviewDetails;
            PreviewAction.Click += (_, _) => Toggle(Panel.Preview);
            WriteCommand.Content = UiText.Commands.EditCommands;
            LastAction.Click += (_, _) => RevealLastAction();
            EditRaw.Click += StartEditing;
            RunText.Text = form.RunLabel;
            Auto.IsChecked = form.AutoCopy;
            Auto.Click += (_, _) => form.AutoCopy = Auto.IsChecked == true;
            CopyButton.Click += (_, _) =>
            {
                if (Command.Text.Length == 0) return;
                form.Copy();
                Notify(labels.Copied);
            };
            StopBatch.Click += (_, _) =>
            {
                StopRequested = true;
                StopBatch.IsEnabled = false;
                StopBatch.Content = UiText.Commands.Finishing;
            };
            Run.Click += (_, _) => form.Execute();
            Clear.Click += (_, _) => { Command.Clear(); FocusInput(); };
            Add.Click += (_, _) => AddCommand();
            Apply.Click += (_, _) => ApplyDrafts();
            KeepInput.Content = UiText.Commands.KeepInput;
            KeepInput.Click += (_, _) =>
            {
                form.MergedQueueText = null;
                RefreshDrafts();
                FocusInput();
            };
            SyncQueue.Click += (_, _) => ApplyDrafts(allowClear: true);
            var clearTitle = UiText.Commands.ClearQueue;
            ClearQueue.ToolTip = clearTitle;
            AutomationProperties.SetName(ClearQueue, clearTitle);
            ClearQueue.Click += (_, _) =>
            {
                var confirm = UiText.Commands.RemoveAllCommandsFromTheQueue;
                if (WorkbenchDialog.Ask(confirm, clearTitle, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                    == MessageBoxResult.Yes) form.CommandQueue.Clear();
            };
            UndoRemove.Click += (_, _) =>
            {
                if (removed.Count == 0) return;
                var entry = removed[removed.Count - 1];
                removed.RemoveAt(removed.Count - 1);
                form.CommandQueue.Insert(Math.Min(entry.Index, form.CommandQueue.Count), entry.Draft);
                Drafts.ScrollIntoView(entry.Draft);
            };
            Close.Click += (_, _) => Show(Panel.None);
            QueueButton.Click += (_, _) => Toggle(Panel.Queue);
            Recent.PreviewMouseRightButtonDown += (_, e) => e.Handled = true;
            Workbench.RowMenu(Recent, value =>
            {
                if (value is not string line) return null;
                var menu = new ContextMenu();
                menu.Items.Add(Workbench.MenuAction(UiText.Play.EditLine, () => EditHistory(line)));
                menu.Items.Add(Workbench.MenuAction(UiText.Play.CopyCommand, () => CopyLine(line)));
                menu.Items.Add(Workbench.MenuAction(UiText.Common.AddToQueue, () =>
                    AppendDrafts(line.Split('|').Where(s => !string.IsNullOrWhiteSpace(s)).ToArray(), form.HistoryOrigin(line))));
                return menu;
            });
            Workbench.RowMenu(Results, value =>
            {
                if (value is not ExecutionReceipt row) return null;
                var menu = new ContextMenu();
                menu.Items.Add(Workbench.MenuAction(UiText.Play.CopyCommand, () => CopyLine(row.Command)));
                if (!string.IsNullOrWhiteSpace(row.Reply))
                {
                    menu.Items.Add(Workbench.MenuAction(UiText.Play.CopyReply, () => CopyLine(row.Reply)));
                    menu.Items.Add(Workbench.MenuAction(UiText.Play.CopyBoth, () =>
                        CopyLine(row.Command + Environment.NewLine + row.Reply)));
                }
                return menu;
            });
            History.Click += (_, _) => Toggle(Panel.History);
            LogButton.Click += (_, _) => Toggle(Panel.Log);
            Recent.SelectionChanged += (_, _) =>
            {
                if (Recent.SelectedItem is string text) EditHistory(text);
            };
            Command.TextChanged += (_, _) =>
            {
                if (Command.Text != form.CommandText) form.CommandText = Command.Text;
                UpdateWarning();
                ResetStatus();
            };
            Command.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (!e.IsRepeat) form.Execute();
            };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || active == Panel.None) return;
                Show(Panel.None);
                FocusInput();
                e.Handled = true;
            };
            SyncCommand(form.CommandText);
            RefreshDrafts();
        }

        private static Visibility VisibleIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        internal void SyncCommand(string text)
        {
            if (text != Command.Text) Command.Text = text;
            History.IsEnabled = form.History.Length > 0;
            if (active == Panel.History) Recent.ItemsSource = form.History;
            if (!notice.IsEnabled) ResetStatus();
        }

        private void StartEditing(object sender, RoutedEventArgs e)
        {
            editing = !editing;
            if (active == Panel.Preview) Show(Panel.None);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CommandVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SummaryVisibility)));
            ResetStatus();
            FocusInput();
        }

        private void FocusInput()
        {
            if (editing) Command.Focus();
            else if (PreviewAction.IsVisible) PreviewAction.Focus();
            else WriteCommand.Focus();
        }

        private bool? connected;

        internal void SetConnection(bool ready)
        {
            if (permissionSession != null && !SamePermissionSession) ClearPermissionHelp();
            if (connected == ready)
            {
                if (Receipts.Unsent != null && PrepareUnsent.IsEnabled != Receipts.Unsent.CanResume(form.CurrentSession)) RefreshReceipts();
                return;
            }
            RefreshReceipts();
            connected = ready;
            RunText.Text = ready ? form.RunLabel : UiText.Common.Connect;
            RunGlyph.Text = ready ? "\uE768" : "\uE968";
            Run.ToolTip = NextStep;
            AutomationProperties.SetName(Run, RunText.Text);
            if (!notice.IsEnabled) ResetStatus();
        }

        private string NextStep => connected == false
            ? UiText.Commands.ConnectToReviewThisActionNothingSent
            : UiText.Commands.ReviewThenClickRunOrPressF;

        private string PreviewBlock()
        {
            if (form.CurrentSession is ShenClient && form.PreviewOrigin?.Native != true) return Workbench.NativeOnly;
            if (form.CurrentSession != null && form.PreviewOrigin != null && !form.PreviewOrigin.Matches(form.CurrentSession))
                return ChangedConnection;
            return null;
        }

        private ServerFamily PreviewSyntax => form.PreviewOrigin?.Syntax ?? ServerFamily.Grasscutter;
        private bool Folded => acknowledged != null && acknowledged == form.PreviewOrigin && form.AutoExecute &&
            !editing && acknowledged.Matches(form.CurrentSession);

        // A transport reply can contain an error. Fold only an explicit OK for every
        // step, and never replace another preview prepared while this one was in flight.
        internal void QuickReply(CommandOrigin source)
        {
            if (form.PreviewOrigin != source || busy || active != Panel.None || editing ||
                Receipts.Rows.Length == 0 || Receipts.Rows.Any(row => row.NeedsReview ||
                    !string.Equals(row.Reply?.Trim(), "OK", StringComparison.OrdinalIgnoreCase))) return;
            acknowledged = source;
            ResetStatus();
            if (Folded) Motion.Enter(LastAction, 3);
        }

        private void RevealLastAction()
        {
            acknowledged = null;
            ResetStatus();
            FocusInput();
        }

        internal void PreviewChanged()
        {
            acknowledged = null;
            ResetStatus();
        }

        internal void ResetStatus()
        {
            notice.Stop();
            var text = Command.Text;
            bool empty = string.IsNullOrWhiteSpace(text);
            bool folded = Folded;
            if (!folded) acknowledged = null;
            LastAction.Visibility = VisibleIf(folded);
            ActionBar.Visibility = VisibleIf(!folded && (editing || !empty));
            WriteCommand.Visibility = VisibleIf(!editing && empty);
            Auto.Visibility = CommandVisibility;
            CopyButton.Visibility = CommandVisibility;
            Command.Visibility = CopyText.Visibility = CommandVisibility;
            EditRaw.Content = editing ? UiText.Commands.Preview
                : UiText.Commands.EditCommands;
            Placeholder.Visibility = VisibleIf(editing && text.Length == 0);
            PreviewAction.Visibility = VisibleIf(!editing && !empty);
            Clear.Visibility = VisibleIf(!editing && text.Length > 0);
            string blocked = empty ? null : PreviewBlock();
            Run.IsEnabled = !busy && !empty && blocked == null;
            Run.ToolTip = blocked ?? NextStep;
            ToolTipService.SetShowOnDisabled(Run, true);
            Add.IsEnabled = !empty && form.PreviewOrigin?.Invocation == null;
            CopyButton.IsEnabled = !empty;
            var summary = empty ? null : CommandPreview.Friendly(text, labels, PreviewSyntax);
            ActionText.Text = summary ?? text;
            if (active == Panel.Preview)
            {
                if (empty) Show(Panel.None);
                else RefreshDetails();
            }
            // The editor may already contain the next command while a reply is outstanding.
            if (pendingMessage != null)
            {
                Status.ToolTip = Status.Text = pendingMessage;
                return;
            }
            Status.Text = folded ? labels.Reply + "   ·   " + (summary ?? UiText.Commands.Replied) :
                blocked != null ? blocked :
                active == Panel.Permission && !editing && CommandReceipts.Matches(text, Receipts.Input)
                    ? UiText.Commands.ActionKeptRetryAfterAuthorization
                : editing ? (empty ? form.KeyTips : CommandPreview.Describe(text, labels, PreviewSyntax))
                : empty ? UiText.Commands.CtrlKToSearchGameDataAnd
                : summary == null ? UiText.Commands.CustomCommandCheckTheOriginalBeforeRunning
                : NextStep;
            Status.ToolTip = Status.Text + Environment.NewLine + form.KeyTips;
        }

        private void RefreshDetails()
        {
            Details.Text = CommandPreview.FriendlyDetails(Command.Text, labels, PreviewSyntax) ?? Command.Text;
            Details.ScrollToHome();
        }

        internal void Notify(string message)
        {
            notice.Stop();
            Status.ToolTip = Status.Text = pendingMessage == null ? message : pendingMessage + "   ·   " + message;
            if (IsLoaded) notice.Start();
        }

        private void RefreshWaitMarker()
        {
            waitDelay.Stop();
            bool show = pendingMessage != null && IsLoaded && IsVisible;
            // Reserve the space immediately so the text stays put when the dots appear.
            WaitMarker.Visibility = show ? Visibility.Hidden : Visibility.Collapsed;
            if (show) waitDelay.Start();
        }

        private void EndWait()
        {
            pendingMessage = pendingInput = null;
            RefreshWaitMarker();
        }

        internal void Prepared()
        {
            if (string.IsNullOrWhiteSpace(Command.Text)) return;
            if (active == Panel.Permission && !CommandReceipts.Matches(Command.Text, Receipts.Input)) Show(Panel.None);
            // Re-selecting an action on the new server is an explicit fresh choice.
            // Plain edits and Undo must retain the old recovery's session check.
            if (Receipts.StaleRecovery(Command.Text, form.CurrentSession)) Receipts.Prepared = null;
            ResetStatus();
            if (pendingMessage != null) return;
            Motion.Enter(Status, 3);
            Notify(labels.Prepared + "   ·   " + Status.Text);
        }

        internal bool StopRequested { get; private set; }
        private string receipt = "";
        private bool canStop;
        private static string StoppedReceipt(int replied, int total, bool failed)
        {
            if (failed && total == 1) return UiText.Commands.CheckBeforeRetry;
            int left = total - replied - (failed ? 1 : 0);
            string detail = UiText.Commands.BatchSummary(replied, left);
            return failed
                ? UiText.Commands.UnconfirmedAction(replied + 1) + " · " + detail
                : detail;
        }

        internal void BatchStopped(int replied, int total, bool failed)
        {
            EndWait();
            Receipts.Interrupted(form.MergedQueueText, failed);
            receipt = StoppedReceipt(replied, total, failed);
            canStop = false;
            ShowLog();
            Notify(receipt);
        }

        internal string ReplyText(string message) => string.IsNullOrWhiteSpace(message)
            ? UiText.Commands.NoDetailsReturnedCheckInGame
            : message;

        internal void ReportAction(int current, int total, string command, string result = null, bool failed = false, bool noDetails = false, bool denied = false)
        {
            bool sending = !failed && result == null;
            bool hasRow = current > 0 && total == Receipts.Rows.Length && Receipts.Rows[current - 1].Command == command;
            var syntax = hasRow ? Receipts.Syntax : ServerFamily.Grasscutter;
            if (hasRow)
            {
                var row = Receipts.Rows[current - 1];
                row.Update(result, failed, noDetails, denied);
                if (sending && Results.IsVisible) Results.ScrollIntoView(row);
            }
            string phase = denied ? PermissionDenied : failed || noDetails ? UiText.Commands.Unconfirmed
                : Servers.AstaCommands.Rejected(result) ? UiText.Play.Rejected
                : result != null && Servers.AstaCommands.ConfirmedGrant(command, result) ? UiText.Play.Confirmed
                : result == null ? labels.Sending : labels.Reply;
            if (total > 1) phase += $"  {current}/{total}";
            var text = result == null ? CommandPreview.Friendly(command, labels, syntax) ?? command : result.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (current == 1 && sending)
            {
                pendingInput = Command.Text;
                StopRequested = false;
                StopBatch.IsEnabled = true;
                StopBatch.Content = UiText.Commands.StopAfterThis;
            }
            canStop = !failed && !denied && current < total;
            receipt = phase;
            if (active == Panel.Log)
            {
                Hint.ToolTip = Hint.Text = receipt;
                StopBatch.Visibility = VisibleIf(canStop);
            }
            if (!sending && pendingInput != null && pendingInput != Command.Text)
                text = (CommandPreview.Friendly(command, labels, syntax) ?? command) + "   ·   " + text;

            var message = phase + "   ·   " + text;
            // Keep one indicator across a batch. Only the final receipt is a timed notice.
            if (sending || (canStop && !StopRequested && pendingMessage != null))
            {
                notice.Stop();
                bool starting = pendingMessage == null;
                Status.ToolTip = Status.Text = pendingMessage = message;
                if (starting) RefreshWaitMarker();
                return;
            }
            EndWait();
            Notify(message);
        }

        internal void ShowLog() => Show(Panel.Log);
        internal void OpenQueue() => Show(Panel.Queue);

        internal bool CanInvokeCurrent()
        {
            // F5 must not silently repeat an action hidden behind the receipt.
            if (Folded)
            {
                RevealLastAction();
                return false;
            }
            // Recheck against the actual input even when F5 comes from outside WPF.
            // A manually edited input is independent of the queue. Undoing that edit
            // restores the warning if it brings the old merged text back.
            if (form.MergedQueueText == null || form.CommandText != form.MergedQueueText || Combine(out _) == form.MergedQueueText) return true;
            OpenQueue();
            return false;
        }
        internal void SetBusy(bool value)
        {
            busy = value;
            RefreshReceipts();
            Run.IsEnabled = !busy && !string.IsNullOrWhiteSpace(Command.Text) && PreviewBlock() == null;
            // The host can end an operation without a receipt, e.g. after changing layouts.
            if (!busy && pendingMessage != null)
            {
                EndWait();
                canStop = false;
                StopBatch.Visibility = Visibility.Collapsed;
                receipt = labels.Failed;
                if (active == Panel.Log) Hint.ToolTip = Hint.Text = receipt;
                Notify(receipt);
            }
        }

        internal void UpdateLog(string text)
        {
            Output.Text = text ?? "";
            if (active == Panel.Log) Output.ScrollToEnd();
        }

        // An open drawer should shrink with the host, leaving room for the page controls.
        internal void FitDrawer(double height) =>
            Drawer.Height = Math.Max(114, Math.Min(200, Math.Min(height * 0.28, height - 380)));

        private void Toggle(Panel panel) => Show(active == panel ? Panel.None : panel);

        private void Show(Panel panel)
        {
            var opening = active != panel;
            bool updateHint = opening && (active == Panel.Permission || panel == Panel.Permission);
            active = panel;
            if (updateHint) ResetStatus();
            PreviewArrow.Text = panel == Panel.Preview ? "\uE70D" : "\uE70E";
            Drawer.Visibility = VisibleIf(panel != Panel.None && panel != Panel.Permission);
            PermissionCard.Visibility = VisibleIf(panel == Panel.Permission);
            ReopenPermission.Visibility = VisibleIf(panel == Panel.Log && SamePermissionSession);
            StopBatch.Visibility = VisibleIf(panel == Panel.Log && canStop);
            Hint.ToolTip = null;
            UndoRemove.Visibility = VisibleIf(panel == Panel.Queue && removed.Count > 0);
            ClearQueue.Visibility = VisibleIf(panel == Panel.Queue && form.CommandQueue.Count > 0);
            Drafts.Visibility = Apply.Visibility = VisibleIf(panel == Panel.Queue);
            Recent.Visibility = VisibleIf(panel == Panel.History);
            Details.Visibility = VisibleIf(panel == Panel.Preview);
            RefreshReceipts();
            MarkActive(QueueButton, panel == Panel.Queue);
            MarkActive(History, panel == Panel.History);
            MarkActive(LogButton, panel == Panel.Log);
            if (panel == Panel.None) return;
            if (panel == Panel.Permission)
            {
                if (opening) Motion.Enter(PermissionCard, 6);
                return;
            }
            if (opening) Motion.Enter(Drawer, 10);

            Empty.Visibility = Visibility.Collapsed;
            Hint.Text = "";
            switch (panel)
            {
                case Panel.Preview:
                    Heading.Text = (string)PreviewAction.ToolTip;
                    RefreshDetails();
                    break;
                case Panel.Queue:
                    Heading.Text = labels.Queue;
                    Hint.Text = labels.QueueHint;
                    Empty.Text = labels.Empty;
                    RefreshDrafts();
                    break;
                case Panel.History:
                    Heading.Text = labels.History;
                    Hint.Text = labels.Load;
                    Recent.SelectedIndex = -1;
                    Recent.ItemsSource = form.History;
                    if (Recent.Items.Count > 0) Recent.ScrollIntoView(Recent.Items[0]);
                    break;
                case Panel.Log:
                    Heading.Text = labels.Log;
                    Hint.ToolTip = Hint.Text = receipt;
                    Output.ScrollToEnd();
                    break;
            }
            Hint.ToolTip = Hint.Text;
        }

        private static void MarkActive(Button button, bool active)
        {
            if (active) button.SetResourceReference(BackgroundProperty, "Selection");
            else button.ClearValue(BackgroundProperty);
        }

        private void ObserveQueue()
        {
            if (form == null || watching) return;
            watching = true;
            CollectionChangedEventManager.AddHandler(form.CommandQueue, QueueChanged);
            foreach (var draft in form.CommandQueue) Observe(draft);
            RefreshDrafts();
        }

        private void Observe(CommandDraft draft)
        {
            if (observed.Add(draft)) PropertyChangedEventManager.AddHandler(draft, DraftChanged, "");
        }

        private void StopObservingDrafts()
        {
            foreach (var draft in observed) PropertyChangedEventManager.RemoveHandler(draft, DraftChanged, "");
            observed.Clear();
        }

        private void DraftChanged(object sender, PropertyChangedEventArgs e) => RefreshDrafts();

        private void QueueChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                removed.Clear();
                StopObservingDrafts();
                foreach (var draft in form.CommandQueue) Observe(draft);
            }
            else if (e.Action != NotifyCollectionChangedAction.Move)
            {
                if (e.OldItems != null)
                    foreach (CommandDraft draft in e.OldItems)
                        if (!form.CommandQueue.Contains(draft) && observed.Remove(draft))
                            PropertyChangedEventManager.RemoveHandler(draft, DraftChanged, "");
                if (e.NewItems != null)
                    foreach (CommandDraft draft in e.NewItems) Observe(draft);
            }
            if (!adding) RefreshDrafts();
        }

        private void RefreshDrafts()
        {
            UndoRemove.Visibility = VisibleIf(active == Panel.Queue && removed.Count > 0);
            var count = form.CommandQueue.Count;
            ClearQueue.Visibility = VisibleIf(active == Panel.Queue && count > 0);
            Count.Text = count.ToString();
            Empty.Visibility = VisibleIf(count == 0 && active == Panel.Queue);
            UpdateWarning();
        }

        // An empty result means no checks. Null means at least one incomplete command.
        private string Combine(out int commandCount) => Combine(form.CommandQueue, out commandCount);

        internal static string Combine(IEnumerable<CommandDraft> drafts, out int commandCount)
        {
            commandCount = 0;
            var lines = new List<string>();
            foreach (var draft in drafts)
            {
                if (!draft.Included) continue;
                var text = draft.Text?.Trim();
                if (string.IsNullOrEmpty(text)) return null;
                var commands = text.Split('|');
                if (commands.Any(string.IsNullOrWhiteSpace)) return null;
                commandCount += commands.Length;
                lines.Add(text);
            }
            return string.Join(" | ", lines);
        }

        private void UpdateWarning()
        {
            // Don't rebuild a long queue while typing an unrelated command.
            bool linked = form.MergedQueueText != null && Command.Text == form.MergedQueueText;
            if (!linked && active != Panel.Queue)
            {
                SyncWarning.Visibility = Visibility.Collapsed;
                return;
            }
            var combined = Combine(out int count);
            bool stale = linked && combined != form.MergedQueueText;
            SyncWarning.Visibility = VisibleIf(stale);
            if (active == Panel.Queue)
            {
                Apply.IsEnabled = form.CommandQueue.Count > 0;
                Apply.Content = combined != null && count > 0 ? $"{labels.Apply}  ·  {count}" : labels.Apply;
                Hint.Text = combined == null ? labels.RequireDraft : labels.QueueHint;
                Hint.ToolTip = Hint.Text;
            }
            if (!stale) return;
            WarningText.Text = combined == null
                ? UiText.Commands.InputIsOutdatedFillInTheBlank
                : count > 0
                ? UiText.Commands.QueueChangedTheInputStillContainsThe
                : UiText.Commands.NothingSelectedTheInputStillContainsThe;
            SyncQueue.Content = combined == ""
                ? UiText.Commands.ClearInput
                : UiText.Commands.SyncInput;
            SyncQueue.IsEnabled = combined != null;
        }

        private void AddCommand()
        {
            // Use the same delimiter as FormMain.RunRawCommands. Editing and joining
            // drafts must never trigger Shift/Ctrl/Alt behavior in FormMain.SetCommand.
            AppendDrafts(Command.Text.Split('|').Where(s => !string.IsNullOrWhiteSpace(s)).ToArray(), form.PreviewOrigin);
        }

        internal void AppendDrafts(string[] commands, CommandOrigin origin = null)
        {
            if (commands.Length == 0 || origin?.Invocation != null) return;
            adding = true;
            try
            {
                foreach (string text in commands)
                    form.CommandQueue.Add(new CommandDraft { Text = text.Trim(), Origin = origin });
            }
            finally { adding = false; }
            OpenQueue();
            Drafts.ScrollIntoView(form.CommandQueue.Last());
        }

        private void ApplyDrafts(bool allowClear = false)
        {
            var combined = Combine(out _);
            if (combined == null || (!allowClear && combined.Length == 0))
            {
                Notify(labels.RequireDraft);
                return;
            }
            form.MergedQueueText = combined.Length == 0 ? null : combined;
            Edit(combined);
            form.BindPreview(combined, CommandOrigin.Combine(form.CommandQueue.Where(d => d.Included).Select(d => d.Origin)));
            UpdateWarning();
        }

        private void CopyLine(string text) => Notify(Workbench.CopyTextValue(text) ? UiText.Play.Copied : UiText.Catalog.ClipboardBusy);

        private void EditHistory(string text)
        {
            var source = form.HistoryOrigin(text);
            Edit(text);
            form.BindPreview(text, source);
            if (source != null && !source.Matches(form.CurrentSession)) Notify(ChangedConnection);
        }

        private void Edit(string text)
        {
            Command.Text = text;
            Show(Panel.None);
            FocusInput();
            if (editing) Command.CaretIndex = Command.Text.Length;
        }

        private void MoveUp(object sender, RoutedEventArgs e) => Move((Button)sender, -1);
        private void MoveDown(object sender, RoutedEventArgs e) => Move((Button)sender, 1);

        private void Move(Button button, int offset)
        {
            if (!(button.DataContext is CommandDraft draft)) return;
            var queue = form.CommandQueue;
            int index = queue.IndexOf(draft);
            int target = index + offset;
            if (index < 0 || target < 0 || target >= queue.Count) return;
            queue.Move(index, target);
            Drafts.ScrollIntoView(draft);
        }

        private void RemoveDraft(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is not CommandDraft draft) return;
            int index = form.CommandQueue.IndexOf(draft);
            if (index < 0) return;
            removed.Add((index, draft));
            if (removed.Count > 32) removed.RemoveAt(0);
            form.CommandQueue.RemoveAt(index);
        }
    }
}
