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
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using GrasscutterTools.Forms;
using GrasscutterTools.Properties;

using GrasscutterTools.Utils;

namespace GrasscutterTools.Pages
{
    internal partial class PageCustomCommands : BasePage
    {
        public override string Text => Resources.PageCustomCommandsTitle;

        public PageCustomCommands()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 自定义命令保存位置
        /// </summary>
        private readonly string CustomCommandsFilePath = Common.GetAppDataFile("CustomCommands.txt");

        /// <summary>
        /// 自定义命令是否存在更改
        /// </summary>
        private bool CustomCommandsChanged;

        /// <summary>
        /// 加载自定义命令
        /// </summary>
        public override void OnLoad()
        {
            // A language switch reloads every page. Keep unsaved command edits intact.
            if (CustomCommandsChanged) return;
            if (File.Exists(CustomCommandsFilePath))
                LoadCustomCommandControls(File.ReadAllText(CustomCommandsFilePath));
            else
                LoadCustomCommandControls(Resources.CustomCommands);
            CustomCommandsChanged = false;
        }

        /// <summary>
        /// 加载自定义命令控件列表
        /// </summary>
        /// <param name="commands">命令集（示例："标签1\n命令1\n标签2\n命令2"）</param>
        private void LoadCustomCommandControls(string commands)
        {
            FLPCustomCommands.Controls.Clear();
            var lines = commands.Split('\n');
            for (int i = 0; i < lines.Length - 1; i += 2)
                AddCustomCommand(lines[i].Trim(), lines[i + 1].Trim());
        }

        /// <summary>
        /// 保存自定义命令
        /// </summary>
        public override void OnClosed()
        {
            if (CustomCommandsChanged)
                Core.Storage.AtomicFile.WriteText(CustomCommandsFilePath, SaveCustomCommandControls());
        }

        internal (string Name, string Command)[] LibraryEntries =>
            FLPCustomCommands.Controls.OfType<LinkLabel>().Select(link => (link.Text, (string)link.Tag)).ToArray();

        internal void MoveEntry(int from, int to)
        {
            var items = FLPCustomCommands.Controls;
            if (from == to || from < 0 || to < 0 || from >= items.Count || to >= items.Count) return;
            items.SetChildIndex(items[from], to);
            CustomCommandsChanged = true;
        }

        internal void SaveEntry(string original, string name, string command)
        {
            var link = FLPCustomCommands.Controls.OfType<LinkLabel>().FirstOrDefault(item => item.Text == original);
            if (link == null) AddCustomCommand(name, command);
            else
            {
                link.Text = name;
                link.Tag = command;
            }
            TxtCustomName.Text = name;
            CustomCommandsChanged = true;
        }

        internal bool RemoveEntry(string name)
        {
            var link = FLPCustomCommands.Controls.OfType<LinkLabel>().FirstOrDefault(item => item.Text == name);
            if (link == null)
            {
                Modern.WorkbenchDialog.ShowForm(Resources.CommandNotFound, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            if (Modern.WorkbenchDialog.ShowForm(Resources.AskConfirmDeletion + Environment.NewLine + name, Resources.Tips,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return false;
            FLPCustomCommands.Controls.Remove(link);
            link.Dispose();
            if (TxtCustomName.Text == name) TxtCustomName.Clear();
            CustomCommandsChanged = true;
            return true;
        }

        internal void ImportCommands() => BtnImport_Click(null, EventArgs.Empty);
        internal void ExportCommands() => BtnExport_Click(null, EventArgs.Empty);
        internal void RestoreCommands() => LnkResetCustomCommands_LinkClicked(null, null);

        /// <summary>
        /// 保存自定义命令控件列表
        /// </summary>
        /// <returns>命令集（示例："标签1\n命令1\n标签2\n命令2"）</returns>
        private string SaveCustomCommandControls()
        {
            StringBuilder builder = new StringBuilder();
            foreach (LinkLabel lnk in FLPCustomCommands.Controls)
            {
                builder.AppendLine(lnk.Text);
                builder.AppendLine(lnk.Tag as string);
            }
            return builder.ToString();
        }

        /// <summary>
        /// 自定义命令点击时触发
        /// </summary>
        private void CustomCommand_Click(object sender, LinkLabelLinkClickedEventArgs e)
        {
            if (sender is LinkLabel lnk && lnk.Tag is string command)
            {
                TxtCustomName.Text = lnk.Text;
                SetCommand(command);
            }
        }

        /// <summary>
        /// 自定义命令文本框回车时触发
        /// </summary>
        private void TxtCustomName_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) BtnSaveCustomCommand_Click(BtnSaveCustomCommand, e);
        }

        /// <summary>
        /// 点击保存自定义命令列表时触发
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void BtnSaveCustomCommand_Click(object sender, EventArgs e)
        {
            var name = TxtCustomName.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                Modern.WorkbenchDialog.ShowForm(Resources.CommandTagCannotBeEmpty, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            var command = GetCommand().Trim();
            if (string.IsNullOrEmpty(command))
            {
                Modern.WorkbenchDialog.ShowForm(Resources.CommandContentCannotBeEmpty, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            SaveEntry(name, name, command);
            await UIUtil.ButtonComplete(BtnSaveCustomCommand);
        }

        /// <summary>
        /// 添加自定义命令
        /// </summary>
        /// <param name="name">标签</param>
        /// <param name="command">命令</param>
        private void AddCustomCommand(string name, string command)
        {
            var lnk = new LinkLabel
            {
                Text = name,
                Tag = command,
                AutoSize = true,
            };
            lnk.LinkClicked += CustomCommand_Click;
            FLPCustomCommands.Controls.Add(lnk);
        }

        /// <summary>
        /// 点击移除自定义命令按钮时触发
        /// </summary>
        private async void BtnRemoveCustomCommand_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtCustomName.Text))
            {
                Modern.WorkbenchDialog.ShowForm(Resources.CommandTagCannotBeEmpty, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            var name = TxtCustomName.Text.Trim();

            if (RemoveEntry(name))
                await UIUtil.ButtonComplete(BtnRemoveCustomCommand);
        }

        /// <summary>
        /// 点击导入自定义命令时触发
        /// </summary>
        internal static List<(string Name, string Command)> ReadImport(string text)
        {
            var rows = new List<(string, string)>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            using var input = new StringReader(text.TrimEnd('\r', '\n'));
            while (input.ReadLine() is string row)
            {
                string name = row.Trim();
                string command = input.ReadLine()?.Trim();
                if (name.Length == 0) throw new InvalidDataException(Resources.CommandTagCannotBeEmpty);
                if (string.IsNullOrEmpty(command)) throw new InvalidDataException(Resources.CommandContentCannotBeEmpty);
                if (!names.Add(name)) throw new InvalidDataException(UiText.Commands.ThisNameIsAlreadyInUse);
                rows.Add((name, command));
            }
            if (rows.Count == 0) throw new InvalidDataException(Resources.CommandContentCannotBeEmpty);
            return rows;
        }

        private void BtnImport_Click(object sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog
            {
                Filter = "txt files (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            try
            {
                var rows = ReadImport(File.ReadAllText(dialog.FileName, new UTF8Encoding(false, true)));
                if (Modern.WorkbenchDialog.ShowForm(UiText.Commands.ImportingWillReplaceYourCurrentCommandsContinue,
                    UiText.Common.Import, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                FLPCustomCommands.Controls.Clear();
                foreach (var (name, command) in rows) AddCustomCommand(name, command);
                TxtCustomName.Clear();
                CustomCommandsChanged = true;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                Modern.WorkbenchDialog.ShowForm(ex.Message, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 点击导出自定义命令时触发
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void BtnExport_Click(object sender, EventArgs e)
        {
            using var dialog = new SaveFileDialog
            {
                FileName = "Commands.txt",
                Filter = "txt files (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog() == DialogResult.OK)
                Core.Storage.AtomicFile.WriteText(dialog.FileName, SaveCustomCommandControls());
        }

        /// <summary>
        /// 点击重置链接按钮时触发
        /// </summary>
        private void LnkResetCustomCommands_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            if (Modern.WorkbenchDialog.ShowForm(Resources.RestoreCustomCommands, Resources.Tips, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                if (File.Exists(CustomCommandsFilePath))
                    File.Delete(CustomCommandsFilePath);
                LoadCustomCommandControls(Resources.CustomCommands);
                CustomCommandsChanged = false;
            }
        }

        /// <summary>
        /// 点击添加快捷键时触发
        /// </summary>
        private void BtnAddHotKey_Click(object sender, EventArgs e)
        {
            var name = TxtCustomName.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                Modern.WorkbenchDialog.ShowForm(Resources.CommandTagCannotBeEmpty, Resources.Error, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 跳转到快捷键界面
            FormMain.Instance.NavigateTo<PageHotKey>()?
                .AddNewHotKey(name); // 设置标签
        }

        /// <summary>
        /// 标签栏文本改变时触发
        /// </summary>
        private void TxtCustomName_TextChanged(object sender, EventArgs e)
        {
            LblClearFilter.Visible = TxtCustomName.Text.Length > 0;
        }

        /// <summary>
        /// 点击清空标签栏标签时触发
        /// </summary>
        private void LblClearFilter_Click(object sender, EventArgs e)
        {
            TxtCustomName.Clear();
        }

    }
}
