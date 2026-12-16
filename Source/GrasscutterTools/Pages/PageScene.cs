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

using GrasscutterTools.Game;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Pages
{
    internal partial class PageScene : BasePage
    {
        public override string Text => Resources.PageSceneTitle;

        public PageScene()
        {
            InitializeComponent();
        }

        private string[] _scenes;

        private string[] Scenes
        {
            get => _scenes;
            set
            {
                if (_scenes == value)
                    return;
                _scenes = value;
                ListScenes.Items.Clear();
                ListScenes.Items.AddRange(value);
            }
        }

        /// <summary>
        /// 初始化场景列表
        /// </summary>
        public override void OnLoad()
        {
            Scenes = GameData.Scenes.Lines;
        }

        /// <summary>
        /// 选中场景时触发
        /// </summary>
        private void RbListScene_CheckedChanged(object sender, EventArgs e)
        {
            if (RbListScene.Checked)
                Scenes = GameData.Scenes.Lines;
        }

        /// <summary>
        /// 选中秘境时触发
        /// </summary>
        private void RbListDungeons_CheckedChanged(object sender, EventArgs e)
        {
            if (RbListDungeons.Checked)
                Scenes = GameData.Dungeons.Lines;
        }

        /// <summary>
        /// 选中过场时触发
        /// </summary>
        private void RbListCutScene_CheckedChanged(object sender, EventArgs e)
        {
            if (RbListCutScene.Checked)
                Scenes = GameData.CutScenes.Lines;
        }

        /// <summary>
        /// 场景列表过滤器输入项改变时触发
        /// </summary>
        private void TxtSceneFilter_TextChanged(object sender, EventArgs e)
        {
            UIUtil.ListBoxFilter(ListScenes, Scenes, TxtSceneFilter.Text);
            LblClearFilter.Visible = TxtSceneFilter.Text.Length > 0;
        }

        /// <summary>
        /// 点击清空过滤栏标签时触发
        /// </summary>
        private void LblClearFilter_Click(object sender, EventArgs e)
        {
            TxtSceneFilter.Clear();
        }

        /// <summary>
        /// 场景列表选中项改变时触发
        /// </summary>
        private void ListScenes_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ListScenes.SelectedIndex < 0)
            {
                ChkIncludeSceneId.Enabled = false;
                return;
            }
            ChkIncludeSceneId.Enabled = true;

            var id = ItemMap.ToId((string)ListScenes.SelectedItem);
            if (RbListScene.Checked) GenerateDestination("Scene", id);
            else if (RbListDungeons.Checked) GenerateDestination("Dungeon", id);
            else if (RbListCutScene.Checked) GenerateDestination("Cutscene", id);
        }

        internal void GenerateDestination(string kind, int id)
        {
            switch (kind)
            {
                case "Scene": QuickCommands.Scene(SetCommand, id); break;
                case "Dungeon": SetCommand("/dungeon", id.ToString()); break;
                case "Cutscene": SetCommand("/cutscene", id.ToString()); break;
            }
        }

        /// <summary>
        /// 点击传送按钮时触发
        /// </summary>
        private void BtnTeleport_Click(object sender, EventArgs e)
        {
            // A filtered list index no longer corresponds to the full scene table.
            int? scene = ChkIncludeSceneId.Checked && RbListScene.Checked && ListScenes.SelectedItem is string selected
                ? ItemMap.ToId(selected) : null;
            GenerateTeleport($"{NUDTpX.Value} {NUDTpY.Value} {NUDTpZ.Value}", scene);
        }

        internal void GenerateTeleport(string coordinates, int? scene) =>
            SetCommand("/tp", scene.HasValue ? $"{coordinates} {scene}" : coordinates);

        /// <summary>
        /// 冻结游戏时间
        /// </summary>
        private void BtnFreezeTime_Click(object sender, EventArgs e)
        {
            GenerateTimeLock(true);
        }

        internal void GenerateTimeLock(bool locked) =>
            SetCommand("/prop", "is_game_time_locked " + (locked ? "on" : "off"));

        private void ListScenes_MeasureItem(object sender, System.Windows.Forms.MeasureItemEventArgs e)
        {
            e.ItemHeight = ListScenes.Font.Height * 3 / 2;
        }
    }
}
