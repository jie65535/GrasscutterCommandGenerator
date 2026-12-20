// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using GrasscutterTools.Modern;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain
    {
        internal bool? StartupLayout { get; set; }

        private Button switchLayout;
        private ElementHost modernHost;
        private Workbench workbench;
        internal Workbench ActiveWorkbench => workbench;
        private BasePage currentPage;
        private Size classicMinimum;
        private Rectangle classicBounds;
        private bool IsModern => workbench != null;

        internal void ShowUpdates(ReleaseDownload info = null)
        {
            Home.Updates.OpenDetails();
            var dialog = new UpdateWindow(Home, workbench, info);
            new System.Windows.Interop.WindowInteropHelper(dialog) { Owner = Handle };
            dialog.ShowDialog();
            if (dialog.RestartRequested)
            {
                Close();
                // An unsaved editor may veto closing. Do not restart later without consent.
                if (!IsDisposed) UpdateInstall.Pending?.Schedule(false);
            }
        }

        internal PageHome Home => (PageHome)Pages[nameof(PageHome)];
        internal string CommandText { get => CmbCommand.Text; set => CmbCommand.Text = value; }
        private readonly System.Collections.Generic.Dictionary<string, CommandOrigin> historyOrigins = new();
        internal CommandOrigin HistoryOrigin(string text) => historyOrigins.TryGetValue(text, out var source) ? source : null;
        internal string[] History => CmbCommand.Items.Cast<string>().Reverse().Distinct().ToArray();
        // Retain drafts through layout and language changes, without writing commands to disk.
        internal ObservableCollection<CommandDraft> CommandQueue { get; } = new();
        internal CommandReceipts Receipts { get; } = new();
        // Catalog generation is synchronous. Ctrl+Enter must bypass the legacy Ctrl+click
        // execution path, history and the clipboard, including for multi-command actions.
        private System.Collections.Generic.List<string> collectedDrafts;
        private string boundPreview;
        private CommandOrigin origin;
        internal CommandOrigin PreviewOrigin => boundPreview == CommandText ? origin : null;
        internal CommandOrigin CollectedOrigin { get; private set; }
        internal object CurrentSession => workbench?.CurrentSession;

        internal void BindPreview(string text, CommandOrigin source)
        {
            boundPreview = text;
            origin = source;
            workbench?.DockBar.PreviewChanged();
        }

        internal void PrepareLines(string[] commands, object endpoint)
        {
            var source = CommandOrigin.Generated(endpoint, commands);
            if (collectedDrafts == null)
            {
                SetPreparedCommand(string.Join(" | ", commands), source);
                return;
            }
            CollectedOrigin = collectedDrafts.Count == 0 ? source :
                CommandOrigin.Combine(new[] { CollectedOrigin, source });
            collectedDrafts.AddRange(commands);
        }

        internal string[] CollectGenerated(Action generate)
        {
            CollectedOrigin = null;
            var batch = collectedDrafts = new();
            try { generate(); }
            finally { collectedDrafts = null; }
            return batch.ToArray();
        }

        internal string MergedQueueText { get; set; }
        internal bool AutoCopy { get => ChkAutoCopy.Checked; set => ChkAutoCopy.Checked = value; }
        internal bool AutoExecute => IsModern && Settings.Default.QuickActions && CurrentSession != null;

        // Only explicit controls opt in. Never execute the text left in the dock when
        // validation, a cancelled picker or a stale session produced no new command.
        internal async void QuickAction(Action prepare)
        {
            if (collectedDrafts != null || !AutoExecute || ModifierKeys != Keys.None)
            {
                prepare();
                return;
            }
            var session = CaptureOperationSession();
            var commands = CollectGenerated(prepare);
            if (commands.Length == 0) return;
            if (!session.IsCurrent(CaptureOperationSession()))
            {
                workbench?.Notify(CommandDock.ChangedConnection);
                return;
            }
            await ExecuteQuickAsync(commands, CollectedOrigin);
        }

        private string lastQuick;
        private int lastQuickTick;

        internal async Task<bool> ExecuteQuickAsync(string[] commands, CommandOrigin source)
        {
            if (!AutoExecute || confirming || !BtnInvokeOpenCommand.Enabled || commands.Length == 0 ||
                source?.Matches(CurrentSession) != true) return false;
            string text = string.Join(" | ", commands);
            int now = Environment.TickCount;
            if (lastQuick == text && unchecked((uint)(now - lastQuickTick)) < SystemInformation.DoubleClickTime)
                return false;
            lastQuick = text;
            lastQuickTick = now;
            var session = CaptureOperationSession();
            FillLoadout(text, source);
            if (CommandText != text || !AutoExecute || !session.IsCurrent(CaptureOperationSession()))
                return false;
            var dock = workbench.DockBar;
            bool completed = await InvokePreview(quick: true);
            if (completed && workbench?.DockBar == dock) dock.QuickReply(source);
            return completed;
        }
        internal void FillLoadout(string text, CommandOrigin source)
        {
            // A dialog confirmation never inherits the Ctrl/Alt execution modifiers.
            AddCommandToList(text, source);
            BindPreview(text, source);
            if (AutoCopy) CopyCommand();
        }

        internal void Execute() => OnOpenCommandInvoke();
        internal void Copy() => CopyCommand();
        internal string CopyLabel => BtnCopy.Text;
        internal string RunLabel => BtnInvokeOpenCommand.Text;
        internal string KeyTips => GrpCommand.Text;

        private void InitializeLayout()
        {
            if (switchLayout == null)
            {
                Disposed += (_, _) => editorState.Dispose();
                switchLayout = new Button { Dock = DockStyle.Bottom, AutoSize = true };
                switchLayout.Click += (_, _) => ChangeLayout(true);
                NavContainer.Panel1.Controls.Add(switchLayout);
                Home.Updates.Changed += () => workbench?.ShowUpdate();
                FormClosed += (_, _) => Home.Updates.Dispose();
                BtnInvokeOpenCommand.EnabledChanged += (_, _) => workbench?.SetBusy(!BtnInvokeOpenCommand.Enabled);
                if (StartupLayout ?? !Settings.Default.UseClassicUI)
                {
                    ShowWorkbench();
                    if (workbench != null) _ = workbench.RestoreLastConnection();
                }
            }
            switchLayout.Text = Resources.ResourceManager.GetString("WorkbenchModern");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && workbench?.CloseTools() == false) e.Cancel = true;
        }

        internal void ChangeLayout(bool modern)
        {
            if (modern == IsModern) return;
            if (confirming || !BtnInvokeOpenCommand.Enabled || workbench?.Connecting == true)
            {
                if (IsModern) workbench.Notify(UiText.Commands.FinishBeforeSwitching);
                else ShowTip(UiText.Commands.FinishBeforeSwitching, BtnInvokeOpenCommand);
                return;
            }
            if (workbench?.CloseTools() == false) return;
            if (modern)
                ShowWorkbench();
            else
                ShowClassic();
            Settings.Default.UseClassicUI = !modern;
        }

        private bool changingLanguage;

        internal void ChangeLanguage(int index)
        {
            if (changingLanguage || index < 0 || index >= MultiLanguage.Languages.Length ||
                index == Localization.LocalizationService.SelectedIndex) return;
            if (confirming || !BtnInvokeOpenCommand.Enabled || workbench?.Connecting == true)
            {
                Home.SyncLanguage();
                if (IsModern) workbench.Notify(UiText.Settings.LanguageBusy);
                else ShowTip(UiText.Settings.LanguageBusy, BtnInvokeOpenCommand);
                return;
            }
            if (workbench?.CloseTools() == false) return;
            var page = currentPage ?? Home;
            var preview = CommandText;
            var source = PreviewOrigin;
            changingLanguage = true;
            SuspendLayout();
            try
            {
                BindEditor(null);
                MultiLanguage.SetDefaultLanguage(MultiLanguage.Languages[index]);
                MultiLanguage.LoadLanguage(this, GetType());
                Reload();
                Home.SyncLanguage();
                CommandText = preview;
                BindPreview(preview, source);
                if (IsModern)
                {
                    // Keep the host alive. Recreate controls which still read text once in their
                    // constructors without navigating to, or creating handles for, classic pages.
                    var previous = workbench;
                    workbench = new Workbench(this);
                    workbench.TakeConnection(previous);
                    workbench.DockBar.TakeReceipts(previous.DockBar);
                    previous.Stop();
                    modernHost.Child = workbench;
                    RefreshNavigation();
                    workbench.UpdateLog(TxtCommandRunLog?.Text);
                    workbench.SetBusy(!BtnInvokeOpenCommand.Enabled);
                }
            }
            finally
            {
                changingLanguage = false;
                ResumeLayout();
            }
            SelectPage(page);
        }

        private void ShowWorkbench()
        {
            classicBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (TxtCommandRunLog != null)
                classicBounds.Height -= TxtCommandRunLogMinHeight;
            classicMinimum = MinimumSize;
            var area = Screen.FromControl(this).WorkingArea;
            MinimumSize = WindowPlacement.Fit(910, 545, DeviceDpi, area.Size);
            var size = Settings.Default.ModernSize;
            if (size.Width <= 0 || size.Height <= 0) size = WindowPlacement.Fit(1150, 790, DeviceDpi, area.Size);
            if (WindowState == FormWindowState.Normal)
            {
                Size = WindowPlacement.Restore(new Rectangle(area.Location, size), area, MinimumSize).Size;
                Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
            }

            NavContainer.Hide();
            GrpCommand.Hide();

            SetModernRegistration(true);
            workbench = new Workbench(this);
            workbench.DockBar.TakeReceipts();
            modernHost = new ElementHost { Dock = DockStyle.Fill, Child = workbench };
            Controls.Add(modernHost);
            modernHost.BringToFront();
            modernHost.Focus();
            RefreshNavigation();
            SelectPage(currentPage ?? Home);
            workbench.UpdateLog(TxtCommandRunLog?.Text);
            workbench.SetBusy(!BtnInvokeOpenCommand.Enabled);
        }

        private void SaveModernSize()
        {
            Settings.Default.ModernSize = WindowState == FormWindowState.Normal ? Size : RestoreBounds.Size;
            Settings.Default.MainFormSize = classicBounds.Size;
            Settings.Default.MainFormLocation = classicBounds.Location;
            Settings.Default.NavContainerSplitterDistance = NavContainer.SplitterDistance;
        }

        // Keep a non-displayed parent for data binding and control event handlers.
        // It has no parent window and is never placed over the WPF surface.
        private readonly Panel editorState = new Panel { Size = new Size(646, 239) };

        internal void BindEditor(BasePage page)
        {
            editorState.Controls.Clear();
            if (page == null) return;
            // Creating a WinForms list handle inserts every row into the native widget.
            // Keep the managed items for command handlers, and let WPF realize visible rows.
            page.ResourceList?.UseManagedItems();
            page.Parent = null;
            if (page is PageTasks or PageHotKey or PageSpawn or PageMail)
            {
                editorState.Controls.Add(page);
                editorState.CreateControl();
                page.CreateControl();
            }
        }

        private void ShowClassic()
        {
            SaveModernSize();
            BindEditor(null);
            workbench.Stop();
            modernHost.Child = null;
            modernHost.Dispose();
            modernHost = null;
            workbench = null;
            SetModernRegistration(false);
            MinimumSize = classicMinimum;
            if (WindowState == FormWindowState.Normal)
            {
                var bounds = classicBounds;
                if (TxtCommandRunLog != null && GrpCommand.Height >= TxtCommandRunLogMinHeight)
                    bounds.Height += TxtCommandRunLogMinHeight;
                Bounds = WindowPlacement.Restore(bounds, Screen.FromRectangle(bounds).WorkingArea, MinimumSize);
            }
            NavContainer.Show();
            GrpCommand.Show();
            if (TxtCommandRunLog != null) ExpandCommandRunLog();
            SelectPage(currentPage ?? Home);
        }

        internal void SelectPage(BasePage page)
        {
            int index = PageTabOrders.Where(it => it.Item2).ToList().FindIndex(it => it.Item1 == page.Name);
            if (index < 0 || ListPages.SelectedIndex == index)
                ShowPage(page);
            else
                ListPages.SelectedIndex = index;
        }

        private void RefreshNavigation()
        {
            workbench?.PopulateNavigation(PageTabOrders.Where(it => it.Item2).Select(it => Pages[it.Item1]));
        }
    }
}
