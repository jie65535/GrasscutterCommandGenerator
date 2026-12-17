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
using System.Linq;
using System.Windows.Forms;

using GrasscutterTools.Core.Operations;
using GrasscutterTools.Game;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Pages
{
    internal partial class PageAvatar : BasePage
    {
        private readonly CheckBox formalAvatars = new() { Name = "FormalAvatars", AutoSize = true, Checked = true };
        private readonly CheckBox unofficialAvatars = new() { Name = "UnofficialAvatars", AutoSize = true };
        private readonly FlowLayoutPanel avatarKinds = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        private readonly int avatarGroupHeight;
        private int[] visibleAvatarIds = Array.Empty<int>();
        private bool updatingAvatarList;

        public override string Text => Resources.PageAvatarTitle;

        public PageAvatar()
        {
            InitializeComponent();
            NUDAvatarLevel.Maximum = 100;
            avatarGroupHeight = GrpGiveAvatar.Height;
            avatarKinds.Location = new System.Drawing.Point(12, avatarGroupHeight);
            avatarKinds.Controls.Add(formalAvatars);
            avatarKinds.Controls.Add(unofficialAvatars);
            GrpGiveAvatar.Controls.Add(avatarKinds);
            formalAvatars.CheckedChanged += (_, _) => InitAvatars();
            unofficialAvatars.CheckedChanged += (_, _) => InitAvatars();
            AutoScroll = true;
        }

        public override void OnLoad()
        {
            formalAvatars.Text = UiText.Catalog.FormalAvatars;
            unofficialAvatars.Text = UiText.Catalog.UnofficialAvatars;
            GrpGiveAvatar.Height = avatarGroupHeight + avatarKinds.PreferredSize.Height + 8;
            InitAvatars();
            InitStatList();
        }

        #region -- 获取角色 --

        /// <summary>
        /// 初始化角色列表
        /// </summary>
        private void InitAvatars()
        {
            int selected = CmbAvatar.SelectedIndex >= 0 && CmbAvatar.SelectedIndex < visibleAvatarIds.Length
                ? visibleAvatarIds[CmbAvatar.SelectedIndex] : 0;
            updatingAvatarList = true;
            CmbAvatar.Items.Clear();
            visibleAvatarIds = GameData.Avatars.Ids.Where(id => CatalogTraits.Formal(id)
                ? formalAvatars.Checked : unofficialAvatars.Checked).ToArray();
            CmbAvatar.Items.AddRange(visibleAvatarIds.Select(id => GameData.Avatars[id]).ToArray());
            CmbAvatar.SelectedIndex = Array.IndexOf(visibleAvatarIds, selected);
            updatingAvatarList = false;
        }

        /// <summary>
        /// 角色页面输入改变时触发
        /// </summary>
        private void GiveAvatarInputChanged(object sender, EventArgs e)
        {
            if (!updatingAvatarList && CmbAvatar.SelectedIndex >= 0)
                GenAvatar((int)NUDAvatarLevel.Value, (int)NUDAvatarConstellation.Value, (int)NUDAvatarSkillLevel.Value);
        }

        /// <summary>
        /// 获取角色命令
        /// </summary>
        /// <param name="level">等级</param>
        private void GenAvatar(int level, int constellation, int skillLevel)
        {
            QuickCommands.Avatar(SetCommand, visibleAvatarIds[CmbAvatar.SelectedIndex], level, constellation, skillLevel);
        }

        /// <summary>
        /// 点击获取所有角色按钮时触发
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void BtnGiveAllChar_Click(object sender, EventArgs e)
        {
            GiveAllCharacters((int)NUDAvatarLevel.Value, (int)NUDAvatarConstellation.Value, (int)NUDAvatarSkillLevel.Value);
        }

        internal void GiveAllCharacters(int level, int constellation, int skillLevel)
        {
            SetCommand("/give avatars", $"lv{level} c{constellation} sl{skillLevel}");
        }

        #endregion -- 获取角色 --

        #region -- 切换主角元素 --

        /// <summary>
        /// 点击切换主角元素链接标签时触发
        /// </summary>
        private void LnkSwitchElement_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            UIUtil.OpenURL("https://github.com/Penelopeep/SwitchElementTraveller");
        }

        /// <summary>
        /// 切换元素下拉框选中项改变时触发
        /// </summary>
        private void CmbSwitchElement_SelectedIndexChanged(object sender, EventArgs e)
        {
            int index = CmbSwitchElement.SelectedIndex;
            if (index >= 0 && index < TravelerElements.ClassicOrder.Count)
                SetTravellerElement(TravelerElements.ClassicOrder[index].Element);
        }

        internal void SetTravellerElement(AvatarElement element)
        {
            string argument = TravelerElements.ClassicOrder.FirstOrDefault(item => item.Element == element).Argument;
            if (argument != null) SetCommand("/se", argument);
        }

        #endregion -- 切换主角元素 --

        #region -- 设置角色属性 --

        /// <summary>
        /// 初始化数据列表
        /// </summary>
        private void InitStatList()
        {
            LblStatTip.Text = "";
            SetStatsCommand.InitStats();
            CmbStat.Items.Clear();
            CmbStat.Items.AddRange(SetStatsCommand.Stats.Select(s => s.Name).ToArray());
        }

        /// <summary>
        /// 数据页面输入改变时触发
        /// </summary>
        private void SetStatsInputChanged(object sender, EventArgs e)
        {
            if (CmbStat.SelectedIndex < 0)
                return;
            else
                BtnLockStat.Enabled = BtnUnlockStat.Enabled = true;

            var stat = SetStatsCommand.Stats[CmbStat.SelectedIndex];
            LblStatPercent.Visible = stat.Percent;
            LblStatTip.Text = stat.Tip;

            SetStat(stat, NUDStat.Value, StatAction.Set);
        }

        /// <summary>
        /// 点击锁定按钮时触发
        /// </summary>
        private void BtnLockStat_Click(object sender, EventArgs e)
        {
            var stat = SetStatsCommand.Stats[CmbStat.SelectedIndex];
            SetStat(stat, NUDStat.Value, StatAction.Lock);
        }

        /// <summary>
        /// 点击解锁按钮时触发
        /// </summary>
        private void BtnUnlockStat_Click(object sender, EventArgs e)
        {
            var stat = SetStatsCommand.Stats[CmbStat.SelectedIndex];
            SetStat(stat, NUDStat.Value, StatAction.Unlock);
        }

        internal enum StatAction { Set, Lock, Unlock }

        internal void SetStat(SetStatsCommand.Stat stat, decimal value, StatAction action)
        {
            string args = $"{stat.ArgName} {value}{(stat.Percent ? "%" : "")}";
            SetCommand("/setstats", action switch
            {
                StatAction.Lock => "lock " + args,
                StatAction.Unlock => "unlock " + stat.ArgName,
                _ => args
            });
        }

        #endregion -- 设置角色属性 --

        #region -- 设置技能等级 --

        /// <summary>
        /// 点击设置技能按钮时触发
        /// </summary>
        private void LnkSetTalentClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            SetTalent((string)((LinkLabel)sender).Tag, (int)NUDTalentLevel.Value);
        }

        internal void SetTalent(string target, int level) => SetCommand("/talent", $"{target} {level}");

        #endregion -- 设置技能等级 --

        #region -- 设置命座 --

        /// <summary>
        /// 设置命座链接标签点击时触发
        /// </summary>
        private void LnkSetConst_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            SetConstellation((int)NUDSetConstellation.Value, sender == LnkSetAllConst);
        }

        internal void SetConstellation(int value, bool all)
        {
            if (value >= 0)
                SetCommand("/setConst", $"{value}" + (all ? " all" : string.Empty));
            else
                SetCommand("/resetConst", all ? "all" : string.Empty);
        }

        #endregion -- 设置命座 --
    }
}
