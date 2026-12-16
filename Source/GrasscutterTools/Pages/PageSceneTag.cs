/**
 *  Grasscutter Tools
 *  Copyright (C) 2023 jie65535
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
using System.Windows.Forms;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Data.Excels;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Pages
{
    internal partial class PageSceneTag : BasePage
    {
        public override string Text => Resources.PageSceneTagTitle;

        public PageSceneTag()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 初始化场景标签
        /// </summary>
        public override void OnLoad()
        {
            TvSceneTags.BeginUpdate();
            TvSceneTags.Nodes.Clear();

            foreach (var sceneTagGroup in GameData.SceneTags)
            {
                // 将场景作为标签分类
                var sceneName = int.TryParse(sceneTagGroup.Key, out var sceneId)
                    ? GameData.Scenes[sceneId]
                    : sceneTagGroup.Key;
                var node = TvSceneTags.Nodes.Add(sceneTagGroup.Key, sceneName);

                // 添加所有标签
                var tags = sceneTagGroup.Value;
                for (var i = 0; i < tags.Count; i++)
                {
                    var tag = SceneTagData.FromResource(sceneId, tags.Ids[i], tags.Names[i]);
                    node.Nodes.Add(tag.Id.ToString(), tags.Names[i]).Tag = tag;
                }
            }
            TvSceneTags.EndUpdate();
        }

        /// <summary>
        /// 点击解锁全部时触发
        /// </summary>
        private void BtnUnlockAll_Click(object sender, EventArgs e)
        {
            SetCommand("/tag", "unlockall");
        }

        /// <summary>
        /// 点击还原预设时触发
        /// </summary>
        private void BtnResetAll_Click(object sender, EventArgs e)
        {
            SetCommand("/tag", "reset");
        }

        /// <summary>
        /// 场景标签节点点击时触发
        /// </summary>
        private void TvSceneTags_NodeMouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            // 处理根节点选中
            var selectedNode = e.Node;
            if (selectedNode.Level == 0)
            {
                if (ChkOnSceneSelectedEnter.Checked)
                {
                    SetCommand("/tp", $"0 400 0 {selectedNode.Name}");
                }
            }
            else if (selectedNode.Tag is SceneTagData tag)
            {
                // 经典界面和 WPF 共用节点数据，操作与显示文字无关。
                var isAdd = tag.IsDefaultValid ? RbOnDefaultSelectedCheck.Checked : RbOnSelectedCheck.Checked;
                // 如果是右键则相反
                if (e.Button == MouseButtons.Right)
                    isAdd = !isAdd;
                var sub = isAdd ? "add" : "remove";
                SetCommand("/tag", $"{sub} {tag.Id}");
                // 设置为选中节点
                TvSceneTags.SelectedNode = selectedNode;
            }
        }
    }
}
