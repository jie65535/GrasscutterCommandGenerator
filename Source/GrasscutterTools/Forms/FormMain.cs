/**
 *  Grasscutter Tools
 *  Copyright (C) 2022 jie65535
 *
 *  This program is free software: you can redistribute it and/or modify
 *  it under the terms of the GNU Affero General Public License as published
 *  by the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 *
 *  This program is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU Affero General Public License for more details.
 *
 *  You should have received a copy of the GNU Affero General Public License
 *  along with this program.  If not, see <https://www.gnu.org/licenses/>.
 *
 **/

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

using GrasscutterTools.Core.Operations;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Modern;
using GrasscutterTools.Properties;
using GrasscutterTools.Servers;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Forms
{
    internal partial class FormMain : Form
    {
        private const string TAG = nameof(FormMain);

        public static FormMain Instance { get; private set; }

        #region - 初始化 Init -

        public FormMain()
        {
            Logger.I(TAG, "FormMain ctor enter");

            Instance = this;

            InitializeComponent();
            Icon = Resources.IconGrasscutter;

            if (DesignMode) return;

            Common.KeyGo = new KeyGo(Handle);
            Common.KeyGo.HotKeyTriggerEvent += OnHotKeyTrigger;

            try
            {
                var saved = new Rectangle(Settings.Default.MainFormLocation, Settings.Default.MainFormSize);
                if (saved.Width > 0 && saved.Height > 0)
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = WindowPlacement.Restore(saved, Screen.FromRectangle(saved).WorkingArea, MinimumSize);
                }

                // 还原导航容器间隔位置
                if (Settings.Default.NavContainerSplitterDistance >= NavContainer.Panel1MinSize)
                {
                    NavContainer.SplitterDistance = Settings.Default.NavContainerSplitterDistance;
                    Logger.I(TAG, "Restore NavContainer SplitterDistance: " + NavContainer.SplitterDistance);
                }

                // 还原窗口的不透明度
                var opacity = PageSettings.WindowOpacityPercent;
                if (opacity < 100)
                {
                    Opacity = opacity / 100.0;
                    Logger.I(TAG, "Restore window opacity: " + Opacity);
                }

                // 恢复自动复制选项状态
                ChkAutoCopy.Checked = Settings.Default.AutoCopy;

                // 初始化页面
                InitPages();
            }
            catch (Exception ex)
            {
                Logger.E(TAG, "Loading settings error", ex);
                MessageBox.Show(Resources.SettingLoadError + ex.Message, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            Logger.I(TAG, "FormMain ctor completed");
        }


        /// <summary>
        /// 重载界面
        /// </summary>
        public void Reload()
        {
            // Only the active page belongs to the form during a language change.
            foreach (var page in Pages.Values)
                if (page.Parent == null && !ModernAnchors.ContainsKey(page.Name))
                    MultiLanguage.LoadLanguage(page, page.GetType());
            FormMain_Load(this, null);
        }

        /// <summary>
        /// 窗体载入时触发（切换语言时会重新载入）
        /// </summary>
        private void FormMain_Load(object sender, EventArgs e)
        {
            Logger.I(TAG, "FormMain_Load enter");
            Text += "  - by jie65535  - v" + Common.AppVersion.ToString(3);
#if DEBUG
            Text += "-debug";
#endif
            if (DesignMode) return;

            // 加载页面导航
            UpdatePagesNav();

            // 加载游戏ID资源
            GameData.LoadResources();

            // 遍历每一个页面重新加载
            foreach (var page in Pages.Values)
            {
                Logger.I(TAG, $"{page.Name} OnLoad enter");
                page.OnLoad();
                Logger.I(TAG, $"{page.Name} OnLoad completed");
            }

            // 默认选中首页
            if (!changingLanguage && ListPages.SelectedIndex == -1)
                ListPages.SelectedIndex = 0;

            InitializeLayout();
            Logger.I(TAG, "FormMain_Load completed");
        }

        /// <summary>
        /// 窗口关闭后触发
        /// </summary>
        private void FormMain_FormClosed(object sender, FormClosedEventArgs e)
        {
            Logger.I(TAG, "FormMain FormClosed enter");
            var failures = SaveOnClose(Pages.Values);
            if (failures.Count > 0)
                WorkbenchDialog.ShowForm(string.Join(Environment.NewLine + Environment.NewLine, failures),
                    Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Logger.I(TAG, "FormMain FormClosed completed");
        }

        internal IReadOnlyList<string> SaveOnClose(IEnumerable<BasePage> pages)
        {
            // 各页独立保存或释放资源，最后再统一写入设置。
            var failures = new List<string>();
            foreach (var page in pages.ToArray())
            {
                try
                {
                    Logger.I(TAG, $"{page.Name} OnClosed enter");
                    page.OnClosed();
                    Logger.I(TAG, $"{page.Name} OnClosed completed");
                }
                catch (Exception ex)
                {
                    Logger.E(TAG, $"{page.Name} OnClosed failed.", ex);
                    var status = ex is IOException or UnauthorizedAccessException ? UiText.Drops.Unsaved : Resources.Error;
                    failures.Add($"{page.Text}  ·  {status}{Environment.NewLine}{ex.Message}");
                }
            }

            try
            {
                SaveSettings();
            }
            catch (Exception ex)
            {
                Logger.E(TAG, "Save settings failed.", ex);
                failures.Add(Resources.SettingSaveError + Environment.NewLine + ex.Message);
            }
            return failures;
        }

        /// <summary>
        /// 保存设置
        /// </summary>
        private void SaveSettings()
        {
            Settings.Default.AutoCopy = ChkAutoCopy.Checked;
            if (IsModern)
                SaveModernSize();
            else
            {
                // 记录窗口位置
                var saved = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Settings.Default.MainFormLocation = saved.Location;
                // 如果命令窗口已经弹出了，则不要保存多余的高度
                Settings.Default.MainFormSize = TxtCommandRunLog != null
                    ? new Size(saved.Width, saved.Height - TxtCommandRunLogMinHeight) : saved.Size;
                // 记录导航容器分隔位置
                Settings.Default.NavContainerSplitterDistance = NavContainer.SplitterDistance;
            }
            Settings.Default.Save();
        }

        #endregion - 初始化 Init -

        #region - 页面导航 Nav -

        public Dictionary<string, BasePage> Pages { get; private set; }

        /// <summary>
        /// 初始化并创建所有页面
        /// </summary>
        private void InitPages()
        {
            Logger.I(TAG, "InitPages enter");
            Pages = new Dictionary<string, BasePage>(32);
            CreatePage<PageHome>();
            var poc = CreatePage<PageOpenCommand>();
            poc.ShowTipInRunButton = msg => ShowTip(msg, BtnInvokeOpenCommand);
            CreatePage<PageProxy>();
            CreatePage<PageCustomCommands>();
            CreatePage<PageHotKey>();
            CreatePage<PageGiveArtifact>();
            CreatePage<PageSetProp>();
            CreatePage<PageSpawn>();
            CreatePage<PageGiveItem>();
            CreatePage<PageAvatar>();
            CreatePage<PageGiveWeapon>();
            CreatePage<PageScene>();
            CreatePage<PageSceneTag>();
            CreatePage<PageWeather>();
            CreatePage<PageTasks>().BindTarget = BindDeferredTarget;
            CreatePage<PageManagement>();
            CreatePage<PageMail>();
            CreatePage<PageQuest>();
            CreatePage<PageAchievement>();
            CreatePage<PageSettings>();
            CreatePage<PageAbout>();
            Logger.I(TAG, "InitPages completed");
        }

        /// <summary>
        /// 当前的页面选项卡顺序
        /// string Item1 = Page Name(Key)
        /// bool Item2 = IsVisible
        /// </summary>
        public List<Tuple<string, bool>> PageTabOrders { get; set; }

        // Save absolute positions for WPF-only pages while the classic list omits them.
        private readonly Dictionary<string, (int Index, bool Visible)> modernOrder = new();
        private static readonly Dictionary<string, string> ModernAnchors = new()
        {
            [nameof(PageTeams)] = nameof(PageAvatar)
        };

        private void InsertModernPages()
        {
            foreach (var pair in modernOrder.OrderBy(item => item.Value.Index))
                PageTabOrders.Insert(Math.Min(pair.Value.Index, PageTabOrders.Count),
                    Tuple.Create(pair.Key, pair.Value.Visible));
            foreach (var pair in ModernAnchors.Where(item => !modernOrder.ContainsKey(item.Key)))
                PageTabOrders.Insert(PageTabOrders.FindIndex(p => p.Item1 == pair.Value) + 1,
                    Tuple.Create(pair.Key, true));
        }

        private void SetModernRegistration(bool modern)
        {
            if (modern == Pages.ContainsKey(nameof(PageTeams))) return;
            if (modern)
            {
                CreatePage<PageTeams>();
                InsertModernPages();
            }
            else
            {
                modernOrder.Clear();
                for (int i = PageTabOrders.Count - 1; i >= 0; i--)
                {
                    var order = PageTabOrders[i];
                    if (!ModernAnchors.ContainsKey(order.Item1)) continue;
                    modernOrder[order.Item1] = (i, order.Item2);
                    PageTabOrders.RemoveAt(i);
                }
                foreach (var pair in ModernAnchors)
                {
                    if (currentPage == Pages[pair.Key])
                        currentPage = PageTabOrders.Any(p => p.Item1 == pair.Value && p.Item2)
                            ? Pages[pair.Value] : Home;
                    Pages[pair.Key].Dispose();
                    Pages.Remove(pair.Key);
                }
            }
            UpdatePagesNav();
            Pages[nameof(PageSettings)].OnLoad();
        }

        /// <summary>
        /// 加载页面选项卡顺序
        /// </summary>
        private List<Tuple<string, bool>> LoadPageTabOrders()
        {
            if (PageTabOrders != null) return PageTabOrders;
            List<Tuple<string, bool>> tabOrders;
            if (!(Settings.Default.PageOrders?.Count > 0))
            {
                tabOrders = new List<Tuple<string, bool>>(Pages.Count);
                // 默认状态
                foreach (var tab in Pages)
                    tabOrders.Add(new Tuple<string, bool>(tab.Key, true));
            }
            else
            {
                tabOrders = new List<Tuple<string, bool>>(Settings.Default.PageOrders.Count);
                // The merged Travel page remains reachable if only the old landmark page was visible.
                bool landmarksVisible = Settings.Default.PageOrders.Contains("PageLandmarks:1");
                foreach (var item in Settings.Default.PageOrders)
                {
                    // 冒号分隔的项   "PageHome:1"  0=隐藏 1=显示
                    var sp = item.IndexOf(':');
                    if (sp == -1 || !int.TryParse(item.Substring(sp + 1), out var isVisible)) continue;
                    var key = item.Substring(0, sp);
                    if (key == "PageLandmarks") continue;
                    if (key == nameof(PageScene) && landmarksVisible) isVisible = 1;
                if (ModernAnchors.ContainsKey(key))
                        modernOrder[key] = (tabOrders.Count + modernOrder.Count, isVisible != 0);
                    else
                        tabOrders.Add(new Tuple<string, bool>(key, isVisible != 0));
                }
            }

            return tabOrders;
        }

        /// <summary>
        /// 重置页面选项卡顺序
        /// </summary>
        public void ResetPageTabOrders()
        {
            modernOrder.Clear();
            PageTabOrders = new List<Tuple<string, bool>>(Pages.Count);
            // 默认状态
            foreach (var tab in Pages)
                if (!ModernAnchors.ContainsKey(tab.Key))
                    PageTabOrders.Add(new Tuple<string, bool>(tab.Key, true));
            if (Pages.ContainsKey(nameof(PageTeams))) InsertModernPages();
        }

        /// <summary>
        /// 保存页面选项卡顺序
        /// </summary>
        public void SavePageTabOrders()
        {
            if (PageTabOrders == null || PageTabOrders.Count == 0)
            {
                Settings.Default.PageOrders = null;
                return;
            }

            var setting = new StringCollection();
            // 冒号分隔的项   "PageHome:1"  0=隐藏 1=显示
            foreach (var pageOrder in PageTabOrders)
                setting.Add($"{pageOrder.Item1}:{(pageOrder.Item2?'1':'0')}");
            if (!Pages.ContainsKey(nameof(PageTeams)))
                foreach (var pair in modernOrder.OrderBy(item => item.Value.Index))
                    setting.Insert(Math.Min(pair.Value.Index, setting.Count), $"{pair.Key}:{(pair.Value.Visible ? '1' : '0')}");
            Settings.Default.PageOrders = setting;
        }

        /// <summary>
        /// 初始化页面导航
        /// </summary>
        public void UpdatePagesNav()
        {
            ListPages.BeginUpdate();
            ListPages.Items.Clear();

            // 以下代码主要是为了加载用户自定义顺序的选项卡
            var tabOrders = LoadPageTabOrders();
            // 程序更新后增加或减少了界面的情况
            if (tabOrders.Count != Pages.Count)
            {
                PageTabOrders = new List<Tuple<string, bool>>(Pages.Count);
                var i = 0;
                var pageKeys = Pages.Keys.ToList();
                foreach (var pageOrder in tabOrders)
                {
                    // 新增页面优先显示
                    if (i < pageKeys.Count && tabOrders.All(it => it.Item1 != pageKeys[i]))
                    {
                        PageTabOrders.Add(new Tuple<string, bool>(pageKeys[i], true));
                        ListPages.Items.Add(Pages[pageKeys[i]].Text);
                    }
                    // 尝试获取页面标题
                    if (Pages.TryGetValue(pageOrder.Item1, out var page))
                    {
                        // 仅设置为可见时添加
                        if (pageOrder.Item2)
                            ListPages.Items.Add(page.Text);
                        PageTabOrders.Add(new Tuple<string, bool>(pageOrder.Item1, pageOrder.Item2));
                    }
                    // 如果获取不到页面标题，说明在本次更新中这个页面被删掉了，因此设置项也随之更新
                    i++;
                }
                // 加上新增在最后的页面
                if (ListPages.Items.Count == i)
                {
                    while (i < Pages.Count)
                    {
                        PageTabOrders.Add(new Tuple<string, bool>(pageKeys[i], true));
                        ListPages.Items.Add(Pages[pageKeys[i]].Text);
                        i++;
                    }
                }
                // 保存页面顺序
                SavePageTabOrders();
            }
            else
            {
                // 按照设定顺序显示
                foreach (var pageOrder in tabOrders)
                {
                    if (pageOrder.Item2)
                        ListPages.Items.Add(Pages[pageOrder.Item1].Text);
                }

                PageTabOrders = tabOrders;
            }

            ListPages.EndUpdate();
            if (!changingLanguage) RefreshNavigation();
        }

        /// <summary>
        /// 导航列表选中项改变时触发
        /// </summary>
        private void ListPages_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (changingLanguage || ListPages.SelectedIndex == -1) return;
            // 根据选中索引反查选中页面Key
            var key = PageTabOrders.Where(it => it.Item2)
                .ElementAt(ListPages.SelectedIndex)
                .Item1;
            // 通过Key找到页面的父节点也就是TabPage，设置为选中项
            ShowPage(Pages[key]);
        }

        /// <summary>
        /// 展示页面
        /// </summary>
        /// <param name="page">页面实例</param>
        private void ShowPage(BasePage page)
        {
            currentPage = page;
            if (IsModern)
            {
                workbench.ShowPage(page);
                return;
            }
            NavContainer.Panel2.SuspendLayout();
            NavContainer.Panel2.Controls.Clear();
            if (page.ResourceList != null) page.ResourceList.Visible = true;
            NavContainer.Panel2.Controls.Add(page);
            NavContainer.Panel2.ResumeLayout();
        }

        /// <summary>
        /// 导航列表项居中绘制
        /// </summary>
        private void ListPages_DrawItem(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground();
            e.DrawFocusRectangle();
            var strFmt = new StringFormat
            {
                Alignment = StringAlignment.Center, //文本垂直居中
                LineAlignment = StringAlignment.Center //文本水平居中
            };
            e.Graphics.DrawString(ListPages.Items[e.Index].ToString(), e.Font, new SolidBrush(e.ForeColor), e.Bounds, strFmt);
        }

        /// <summary>
        /// 导航列表高度测量
        /// </summary>
        private void ListPages_MeasureItem(object sender, MeasureItemEventArgs e)
        {
            // 列表项高度为字体高度1.5倍
            e.ItemHeight = ListPages.Font.Height * 3 / 2;
        }

        /// <summary>
        /// 导航列表大小改变时触发
        /// </summary>
        private void ListPages_SizeChanged(object sender, EventArgs e)
        {
            // 立刻重绘列表项
            ListPages.Refresh();
        }

        /// <summary>
        /// 创建指定类型页面
        /// </summary>
        /// <typeparam name="T">页面类型，必须继承BasePage</typeparam>
        /// <returns>页面实例</returns>
        private T CreatePage<T>() where T : BasePage, new()
        {
            var page = new T
            {
                SetCommand = SetCommand,
                SetCommandBatch = SetCommandBatch,
                RunCommands = RunCommands,
                GetCommand = () => CmbCommand.Text,
                Dock = DockStyle.Fill,
                Name = typeof(T).Name,
            };
            if (page is PageSpawn spawn)
                spawn.PrepareSpawn = args =>
                {
                    if (changingLanguage || workbench?.IsShen == true) return;
                    var session = CaptureOperationSession();
                    var line = session.Target.WithTarget("/spawn " + args);
                    PrepareLines(SpawnLines(line, true), session.Connected ? session.Endpoint : null);
                };
            if (page is PageCustomCommands)
                page.SetCommand = (line, args) =>
                {
                    string input = (line + " " + args).Trim();
                    bool bundled = Resources.CustomCommands.Split('\n').Any(row => row.Trim() == input);
                    PrepareHttpLines(new[] { input }, bundled);
                };
            Pages.Add(page.Name, page);
            return page;
        }

        #endregion

        #region - 快捷键执行 HotKey -

        /// <summary>
        /// 快捷键触发时执行
        /// </summary>
        private void OnHotKeyTrigger(object sender, HotKeyTriggerEventArgs e)
        {
            QueueShortcut(e.HotKeyItem);
            e.Handle = true;
        }

        private void QueueShortcut(HotKeyItem item)
        {
            if (!BtnInvokeOpenCommand.Enabled || confirming || string.IsNullOrWhiteSpace(item.Commands)) return;
            var sameTarget = BindDeferredTarget();
            string commands = item.Commands;
            var id = item.HotKeyId;
            BeginInvoke(new Func<Task>(() =>
            {
                if (!item.IsEnabled || id != item.HotKeyId || commands != item.Commands ||
                    !Common.KeyGo.Items.Contains(item) || workbench?.IsEditingHotKey == true ||
                    !sameTarget()) return Task.CompletedTask;
                return RunRawCommands(commands);
            }));
        }

        // A deferred shortcut or recurring task must not follow a later sign-in.
        // If still offline, keep the existing hint for connecting to a server.
        private Func<bool> BindDeferredTarget()
        {
            var original = CaptureOperationSession();
            bool online = original.Connected;
            return () =>
            {
                var current = CaptureOperationSession();
                if (online ? original.IsCurrent(current) : !current.Connected) return true;
                workbench?.Notify(CommandDock.ChangedConnection);
                return false;
            };
        }

        private const int WM_SETTINGCHANGE = 0x001A;
        private const int WM_HOTKEY = 0x312;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            switch (m.Msg)
            {
                case WM_SETTINGCHANGE:
                    workbench?.RefreshSystemTheme();
                    break;
                case WM_HOTKEY:
                    if (workbench?.IsEditingHotKey == true)
                        workbench.PreviewRegisteredHotKey(m.WParam.ToInt32());
                    else Common.KeyGo.ProcessHotKey(m.WParam.ToInt32());
                    break;
            }
        }

        #endregion - 快捷键执行 HotKey -

        #region - 命令 Command -

        /// <summary>
        /// 设置命令
        /// </summary>
        /// <param name="command">命令</param>
        private void SetCommand(string command) =>
            SetPreparedCommand(command, CommandOrigin.Bind(Common.OC?.CanInvoke == true ? Common.OC : null));

        private void SetPreparedCommand(string command, CommandOrigin origin)
        {
            if (workbench?.IsShen == true && origin?.Native != true)
            {
                workbench.Notify(Workbench.UnsupportedAction);
                return;
            }
            Logger.I(TAG, "Prepared command");
            var modifiers = workbench?.EditingText == true ? Keys.None : ModifierKeys;
            var oldCommand = CmbCommand.Text;
            var previous = PreviewOrigin;
            if (modifiers == Keys.Shift && !string.IsNullOrEmpty(oldCommand))
            {
                command = $"{oldCommand} | {command}";
                origin = CommandOrigin.Combine(new[] { previous, origin });
            }
            AddCommandToList(command, origin);
            BindPreview(command, origin);
            if (ChkAutoCopy.Checked)
                CopyCommand();

            if (modifiers == Keys.Control)
            {
                OnOpenCommandInvoke();
            }
            else if (modifiers == Keys.Alt)
            {
                OnOpenCommandInvoke();
                CmbCommand.Text = oldCommand;
                BindPreview(oldCommand, previous);
            }
            else workbench?.DockBar.Prepared();
        }

        /// <summary>
        /// 添加命令到执行记录
        /// </summary>
        private void AddCommandToList(string command, CommandOrigin source)
        {
            if (string.IsNullOrEmpty(command))
                command = CmbCommand.Text;
            if (string.IsNullOrEmpty(command))
                return;
            if (CmbCommand.Items.Count > 19)
            {
                var first = (string)CmbCommand.Items[0];
                CmbCommand.Items.RemoveAt(0);
                if (!CmbCommand.Items.Contains(first)) historyOrigins.Remove(first);
            }
            historyOrigins[command] = source;
            CmbCommand.Items.Add(command);
            CmbCommand.SelectedIndex = CmbCommand.Items.Count - 1;
            workbench?.SyncCommand(CmbCommand.Text);
        }

        /// <summary>
        /// 设置带参数的命令
        /// </summary>
        /// <param name="command">命令</param>
        /// <param name="args">参数</param>
        private void SetCommand(string command, string args)
        {
            SetCommandBatch(new[] { $"{command} {args}" });
        }

        // OpenCommand already supplies the authenticated player as the default
        // recipient. A stored console UID must never override that identity.
        internal static uint SignedInPlayer => Common.OC is { CanInvoke: true } api ? api.PlayerUid : 0;
        internal static string TargetLabel => SignedInPlayer > 0 ? $"UID {SignedInPlayer}" :
            Settings.Default.IsIncludeUID ? $"UID {Settings.Default.Uid}" : null;
        internal static OperationTarget OpenCommandTarget(ServerFamily family) =>
            new(family, SignedInPlayer, Settings.Default.IsIncludeUID ? Settings.Default.Uid : null);
        internal static string WithTarget(string command) => OpenCommandTarget(ServerFamily.Grasscutter).WithTarget(command);

        private void SetCommandBatch(string[] commands) => PrepareHttpLines(commands, true);

        private void PrepareHttpLines(string[] commands, bool generated)
        {
            if (changingLanguage) return;
            if (workbench?.IsShen == true)
            {
                workbench.Notify(Workbench.UnsupportedAction);
                return;
            }
            var target = OpenCommandTarget(workbench?.Family ?? ConnectedHttpFamily);
            PrepareLines(commands.Select(line => target.Address(line, generated)).ToArray(), Common.OC?.CanInvoke == true ? Common.OC : null);
        }

        /// <summary>
        /// 点击复制按钮时触发
        /// </summary>
        private async void BtnCopy_Click(object sender, EventArgs e)
        {
            CopyCommand();
            await UIUtil.ButtonComplete(BtnCopy);
        }

        /// <summary>
        /// 复制命令
        /// </summary>
        private void CopyCommand()
        {
            if (!string.IsNullOrEmpty(CmbCommand.Text))
                Clipboard.SetText(CmbCommand.Text);
        }

        /// <summary>
        /// 在命令行内按下回车时直接执行
        /// </summary>
        private void TxtCommand_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) OnOpenCommandInvoke();
        }

        /// <summary>
        /// 开放命令执行时触发
        /// </summary>
        private void OnOpenCommandInvoke()
        {
            BtnInvokeOpenCommand_Click(BtnInvokeOpenCommand, EventArgs.Empty);
        }

        /// <summary>
        /// 点击执行开放命令按钮时触发
        /// </summary>
        private async void BtnInvokeOpenCommand_Click(object sender, EventArgs e) => await InvokePreview();

        internal Task<bool> InvokePreview() => InvokePreview(quick: false);

        private Task<bool> InvokePreview(bool quick)
        {
            if (confirming || !BtnInvokeOpenCommand.Enabled || workbench?.DockBar.CanInvokeCurrent() == false)
                return Task.FromResult(false);
            var cmd = CmbCommand.Text;
            if (cmd.Length < 2)
            {
                ShowTip(Resources.CommandContentCannotBeEmpty, CmbCommand);
                return Task.FromResult(false);
            }

            if (!IsModern) return InvokeClassicPreview(cmd);
            var dock = workbench.DockBar;
            // Reject stale targets before offering to repeat an interrupted batch.
            if (CurrentSession != null && PreviewOrigin != null && !PreviewOrigin.Matches(CurrentSession))
            {
                workbench.Notify(CommandDock.ChangedConnection);
                return Task.FromResult(false);
            }
            confirming = true;
            try { if (!dock.CanRunPreview()) return Task.FromResult(false); }
            finally { confirming = false; }
            // Keep the exact native text, including literal escapes, for review and dispatch.
            if (PreviewOrigin?.Invocation != null) return RunBatch(new[] { cmd }, cmd, quick);
            var prepared = dock.PreparedCommands(cmd);
            if (prepared != null) return RunBatch(prepared, cmd, quick);
            // Keep authored plugin groups intact. For generated player actions,
            // wait for each reply so permission errors can stop subsequent sends.
            bool stepByStep = PreviewOrigin != null && (SignedInPlayer > 0 || workbench.Family == ServerFamily.AstaPS);
            return RunBatch(FormatCommands(cmd, quick || workbench.IsShen || stepByStep || dock.IsAppliedQueue(cmd)), cmd, quick);
        }

        private Task<bool> InvokeClassicPreview(string cmd)
        {
            if (PreviewOrigin != null && !PreviewOrigin.Matches(Common.OC) || Receipts.StaleRecovery(cmd, Common.OC))
            {
                ShowTip(CommandDock.ChangedConnection, CmbCommand);
                return Task.FromResult(false);
            }
            bool queue = MergedQueueText == cmd;
            if (queue && CommandDock.Combine(CommandQueue, out _) != cmd)
            {
                ShowTip(UiText.Commands.QueueChangedTheInputStillContainsThe, CmbCommand);
                return Task.FromResult(false);
            }

            var warning = Receipts.RepeatWarning(cmd);
            var session = CaptureOperationSession();
            if (warning != null && session.Connected)
            {
                confirming = true;
                try
                {
                    if (WorkbenchDialog.ShowForm(this, warning, BtnInvokeOpenCommand.Text, MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes ||
                        !session.IsCurrent(CaptureOperationSession()) || CommandText != cmd)
                        return Task.FromResult(false);
                }
                finally { confirming = false; }
            }
            return RunBatch(Receipts.PreparedCommands(cmd) ?? FormatCommands(cmd, queue ||
                (SignedInPlayer > 0 || ConnectedHttpFamily == ServerFamily.AstaPS) && PreviewOrigin != null), cmd);
        }

        /// <summary>
        /// 运行原始命令
        /// </summary>
        /// <param name="commands">命令字符串</param>
        /// <returns>是否执行成功</returns>
        private Task<bool> RunRawCommands(string commands) => RunCommands(FormatCommands(commands, false));

        private string[] FormatCommands(string text, bool separate)
        {
            if (text.IndexOf('|') == -1 || (!separate && Common.OC?.CanInvokeMultipleCmd == true))
                return new[] { FormatCommand(text) };
            return text.Split('|').Select(FormatCommand).ToArray();
        }

        /// <summary>
        /// 格式化命令
        /// （去除收尾空白，替换换行）
        /// </summary>
        /// <param name="raw">原始输入</param>
        /// <returns>格式化后可执行命令</returns>
        private string FormatCommand(string raw)
        {
            return raw.Trim().Replace("\\r", "\r").Replace("\\n", "\n");
        }

        /// <summary>
        /// 运行命令
        /// </summary>
        /// <param name="commands">命令列表</param>
        /// <returns>是否执行成功</returns>
        private Task<bool> RunCommands(params string[] commands) => RunBatch(commands, null);

        internal ServerFamily ConnectedHttpFamily => ((PageOpenCommand)Pages[nameof(PageOpenCommand)]).ConnectedFamily
            ?? (Common.OC?.CanInvoke == true ? Common.OC.Dialect : (ServerFamily?)null) ?? ServerFamily.Grasscutter;

        internal OperationSession CaptureOperationSession()
        {
            var family = workbench?.Family ?? ConnectedHttpFamily;
            return family == ServerFamily.OpenShen
                ? new OperationSession(new OperationTarget(family, workbench.ShenUid, capabilities: workbench.Capabilities), workbench.ActiveShen)
                : new OperationSession(OpenCommandTarget(family), Common.OC);
        }

        private bool confirming;

        private async Task<bool> RunBatch(string[] commands, string preview, bool quick = false)
        {
            if (confirming || !BtnInvokeOpenCommand.Enabled) return false;
            var session = CaptureOperationSession();
            bool StillConnected() => session.IsCurrent(CaptureOperationSession());
            if (!StillConnected())
            {
                if (IsModern) workbench.RequestSignIn();
                else
                {
                    ShowTip(Resources.RequireOpenCommandTip, BtnInvokeOpenCommand);
                    NavigateTo<PageOpenCommand>();
                }
                return false;
            }

            // Only the connected workbench can prepare gRPC requests. Unbound text,
            // hotkeys and timers cannot be promoted to a native operation.
            if (session.Native && (preview == null || !session.AllowsNativePreview(PreviewOrigin, commands)))
            {
                workbench.Notify(Workbench.NativeOnly);
                return false;
            }
            if (preview != null && PreviewOrigin != null && !PreviewOrigin.Matches(session.Endpoint))
            {
                workbench?.Notify(CommandDock.ChangedConnection);
                return false;
            }
            var single = session.Native ? PreviewOrigin?.Invocation : null;
            if (single != null && (quick || preview != single.Line)) return false;
            var batch = new CommandBatch(commands, single == null ? session.SendAsync :
                _ => ((ShenClient)session.Endpoint).ExecuteAsync(single.Line, single.Uid), StillConnected);
            // Modal confirmation can pump a timer tick or a registered shortcut.
            confirming = true;
            int quest;
            try
            {
                var review = await ReviewActions(session, commands, single);
                quest = review.Quest;
                if (!review.Continue || !StillConnected() || IsModern && !workbench.ConfirmInventoryChanges(commands)) return false;
                if (single != null && PreviewOrigin?.Invocation != single) return false;
            }
            finally { confirming = false; }
            if (!StillConnected() || !BtnInvokeOpenCommand.Enabled || preview != null && CommandText != preview) return false;

            if (IsModern) workbench.DockBar.BeginReceipts(commands, session.Endpoint, preview);
            else Receipts.Begin(commands, session.Endpoint, preview);
            if (!quick) ExpandCommandRunLog(commands.Length > 1);
            try
            {
                BtnInvokeOpenCommand.Enabled = false;
                BtnInvokeOpenCommand.Cursor = Cursors.WaitCursor;
                void Sending(int i, string command)
                {
                    TxtCommandRunLog.AppendText(">");
                    TxtCommandRunLog.AppendText(command);
                    if (commands.Length > 1)
                        TxtCommandRunLog.AppendText($" ({i}/{commands.Length})");
                    if (IsModern) workbench.DockBar.ReportAction(i, commands.Length, command);
                    else Receipts.Rows[i - 1].Update(null, false, false);
                    TxtCommandRunLog.AppendText(Environment.NewLine);
                    Logger.I(TAG, "Sending command");
                }
                void Received(int i, string command, string msg, bool denied)
                {
                    bool noDetails = string.IsNullOrWhiteSpace(msg) || AstaCommands.IsSyntaxHint(msg);
                    if (noDetails) Receipts.MarkUncertain();
                    if (!denied && !noDetails && StillConnected() && !AstaCommands.Rejected(msg))
                        RememberAction(session, command);
                    if (IsModern)
                    {
                        msg = workbench.DockBar.ReplyText(msg);
                        workbench.DockBar.ReportAction(i, commands.Length, command, msg, noDetails: noDetails, denied: denied);
                    }
                    else Receipts.Rows[i - 1].Update(msg ?? "", false, noDetails, denied);
                    TxtCommandRunLog.AppendText(string.IsNullOrWhiteSpace(msg) ? UiText.Commands.NoDetailsReturnedCheckInGame : msg.Replace("\n", "\r\n"));
                    TxtCommandRunLog.AppendText(Environment.NewLine);
                    TxtCommandRunLog.ScrollToCaret();
                }
                var result = await batch.RunAsync(() => workbench?.DockBar.StopRequested == true,
                    msg => !session.Native && PermissionReply.IsDenied(AstaCommands.WithoutHints(msg)), Sending, Received, AstaCommands.Rejected);
                int replied = result.Replied;
                switch (result.Status)
                {
                    case BatchStatus.Rejected:
                    case BatchStatus.Stopped:
                        if (IsModern) workbench.DockBar.BatchStopped(replied, commands.Length, false);
                        else Receipts.Interrupted(MergedQueueText, false);
                        break;
                    case BatchStatus.Denied:
                        if (IsModern) workbench.DockBar.PermissionStopped(replied, commands.Length, commands[replied - 1], session.Http);
                        else Receipts.Interrupted(MergedQueueText, false);
                        break;
                    case BatchStatus.Failed:
                        var ex = result.Error;
                        var detail = ex switch
                        {
                            TimeoutException => UiText.Shen.RequestTimedOut + "  ·  " + UiText.Commands.CheckBeforeRetry,
                            OperationCanceledException => UiText.Shen.StoppedWaiting + "  " + UiText.Commands.CheckBeforeRetry,
                            _ => ex.Message
                        };
                        workbench?.DockBar.ReportAction(replied + 1, commands.Length, commands[replied], detail, true);
                        Logger.W(TAG, "RunCommand Error:", ex);
                        TxtCommandRunLog.AppendText("Error: " + detail + Environment.NewLine);
                        if (IsModern) workbench.DockBar.BatchStopped(replied, commands.Length, true);
                        else
                        {
                            Receipts.Rows[replied].Update(detail, true, false);
                            Receipts.Interrupted(MergedQueueText, true);
                            MessageBox.Show(detail, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        break;
                }
                if (quest > 0 && result.Status == BatchStatus.Completed && StillConnected())
                {
                    // Skip runs on a server virtual thread. Only repeat the read.
                    foreach (int delay in new[] { 450, 1200 })
                    {
                        await Task.Delay(delay);
                        if (!StillConnected() || PlayerQueries.QuestState(await QueryProgress(session, quest), quest) != 2) break;
                    }
                }
                return result.Status == BatchStatus.Completed;
            }
            finally
            {
                BtnInvokeOpenCommand.Cursor = Cursors.Default;
                BtnInvokeOpenCommand.Enabled = true;
            }
        }

        /// <summary>
        /// 命令日志最小高度
        /// </summary>
        private const int TxtCommandRunLogMinHeight = 150;

        /// <summary>
        /// 命令日志文本框
        /// </summary>
        private TextBox TxtCommandRunLog;

        /// <summary>
        /// 展开命令记录（可重入）
        /// </summary>
        private void ExpandCommandRunLog(bool expand = true)
        {
            if (IsModern)
            {
                if (expand) workbench.ShowLog();
            }
            else if (GrpCommand.Height < TxtCommandRunLogMinHeight)
            {
                if (WindowState == FormWindowState.Maximized)
                    WindowState = FormWindowState.Normal;
                NavContainer.Anchor &= ~AnchorStyles.Bottom;
                GrpCommand.Anchor |= AnchorStyles.Top;
                Size = new Size(Width, Height + TxtCommandRunLogMinHeight);
                MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + TxtCommandRunLogMinHeight);
                NavContainer.Anchor |= AnchorStyles.Bottom;
                GrpCommand.Anchor &= ~AnchorStyles.Top;
            }

            if (TxtCommandRunLog == null)
            {
                TxtCommandRunLog = new TextBox
                {
                    Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom,
                    Multiline = true,
                    Font = new Font("Consolas", 9F),
                    Location = new Point(ChkAutoCopy.Left, ChkAutoCopy.Bottom + 6),
                    Size = new Size(GrpCommand.Width - ChkAutoCopy.Left * 2, TxtCommandRunLogMinHeight),
                    ReadOnly = true,
                    BackColor = Color.White,
                    ScrollBars = ScrollBars.Vertical,
                };
                GrpCommand.Controls.Add(TxtCommandRunLog);
                TxtCommandRunLog.TextChanged += (_, _) => workbench?.UpdateLog(TxtCommandRunLog.Text);
            }
        }

        #endregion - 命令 Command -

        #region - 通用 General -

        /// <summary>
        /// 窗口按键按下时触发
        /// </summary>
        private void FormMain_KeyDown(object sender, KeyEventArgs e)
        {
            if (HandleShortcut(e.KeyData) && IsModern)
                e.SuppressKeyPress = true;
        }

        internal bool HandleShortcut(Keys keyData, bool repeat = false)
        {
            if (workbench?.IsEditingHotKey == true) return false;
            var e = new KeyEventArgs(keyData);
            if (IsModern && e.Control && e.KeyCode == Keys.K)
            {
                workbench.Search();
            }
            else if (e.KeyCode == Keys.F5)
            {
                if (repeat || workbench?.OnConnectionPage == true) return true;
                // F5 为执行命令
                OnOpenCommandInvoke();
            }
            else if ((e.Alt || e.Control) && e.KeyCode >= Keys.D0 && e.KeyCode <= Keys.D9)
            {
                // Alt|Ctrl+数字键 = 跳转到对应页面
                var i = e.KeyCode == Keys.D0 ? 9 : e.KeyCode - Keys.D1;
                if (IsModern) return NavigateModernShortcut(i);
                if (i < ListPages.Items.Count) ListPages.SelectedIndex = i;
            }
            else if (e.Control && e.KeyCode == Keys.Tab)
            {
                // 切换到下一个页面
                if (IsModern) return NavigateModernShortcut(null);
                ListPages.SelectedIndex = (ListPages.SelectedIndex + 1) % ListPages.Items.Count;
            }
            else if (!Common.KeyGo.IsEnabled && workbench?.EditingInput != true)
            {
                var item = Common.KeyGo.MatchLocal(keyData,
                    (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Windows) != 0);
                if (item == null) return false;
                if (!repeat) QueueShortcut(item);
            }
            else return false;
            return true;
        }

        private bool NavigateModernShortcut(int? position)
        {
            // Catalog pages focus and select the filter on entry. Keep consecutive
            // navigation shortcuts working there, but leave edits to the input.
            var filter = workbench.Filter;
            if (workbench.EditingInput && !(filter.IsKeyboardFocused && filter.SelectionLength == filter.Text.Length))
                return false;
            if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.ComboBox { IsDropDownOpen: true }
                or System.Windows.Controls.ComboBoxItem) return false;

            // The grouped sidebar and the classic page list have different indices.
            // Select by page identity so both layouts still track the same page.
            var pages = workbench.NavigationPages;
            if (pages.Count == 0) return false;
            int index = position ?? 0;
            if (!position.HasValue)
            {
                while (index < pages.Count && pages[index] != currentPage) index++;
                index = index + 1 < pages.Count ? index + 1 : 0;
            }
            if (index < pages.Count) SelectPage(pages[index]);
            return true;
        }

        /// <summary>
        /// 提示气泡对象
        /// </summary>
        private readonly ToolTip TTip = new ToolTip();

        /// <summary>
        /// 在指定控件上显示提示气泡
        /// </summary>
        /// <param name="message">消息</param>
        /// <param name="control">控件</param>
        private void ShowTip(string message, Control control)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => ShowTip(message, control)));
                return;
            }
            if (IsModern)
            {
                workbench.Notify(message);
                return;
            }
            TTip.Show(message, control, 0, control.Size.Height, 3000);
        }

        /// <summary>
        /// 导航到目标页面并返回该页面实例
        /// </summary>
        /// <typeparam name="TPage">页面类型</typeparam>
        public TPage NavigateTo<TPage>() where TPage : BasePage
        {
            var key = typeof(TPage).Name;
            var page = Pages[key] as TPage;
            var i = 0;
            foreach (var it in PageTabOrders.Where(it => it.Item2))
            {
                if (it.Item1 == key)
                {
                    ListPages.SelectedIndex = i;
                    return page;
                }
                i++;
            }

            ShowPage(page);
            return page;
        }

        #endregion - 通用 General -


        /// <summary>
        /// 命令栏文本改变时触发
        /// </summary>
        private void CmbCommand_TextChanged(object sender, EventArgs e)
        {
            workbench?.SyncCommand(CmbCommand.Text);
            LblClearFilter.Visible = CmbCommand.Text.Length > 0;
        }

        /// <summary>
        /// 点击清空命令栏标签时触发
        /// </summary>
        private void LblClearFilter_Click(object sender, EventArgs e)
        {
            CmbCommand.Text = "";
        }
    }
}
