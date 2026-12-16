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
using System.Windows.Forms;

using GrasscutterTools.Forms;
using GrasscutterTools.Modern;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Pages
{
    internal partial class PageHome : BasePage
    {
        public override string Text => Resources.PageHomeTitle;

        /// <summary>
        /// 初始化首页设置
        /// </summary>
        public PageHome()
        {
            InitializeComponent();
            if (DesignMode) return;

            // 初始化多语言
            CmbLanguage.DataSource = MultiLanguage.LanguageNames;
            SyncLanguage();
            CmbLanguage.SelectionChangeCommitted += CmbLanguage_SelectedIndexChanged;
            Updates.Changed += SyncUpdateLink;
            Disposed += (_, _) => Updates.Dispose();
        }

        internal string[] EditorTitles => new[]
        {
            BtnOpenGachaBannerEditor.Text, BtnOpenShopEditor.Text, BtnOpenDropEditor.Text,
            BtnActivityEditor.Text, BtnOpenTextMap.Text
        };

        internal void SyncLanguage()
        {
            CmbLanguage.SelectedIndex = Localization.LocalizationService.SelectedIndex;
            // ApplyResources resets the link even when the update session hasn't changed.
            SyncUpdateLink();
        }

        private void SyncUpdateLink()
        {
            LnkNewVersion.Text = Updates.Label;
            LnkNewVersion.Visible = Updates.ShowBadge;
        }

        internal UpdateSession Updates { get; } = new();

        internal void ViewUpdate() => FormMain.Instance.ShowUpdates(Updates.Available);

        private static void ToTop(Form form)
        {
            form.TopMost = true;
            form.TopMost = false;
        }

        private readonly Dictionary<string, Form> MyForms = new();

        private void ShowForm<T>(string tag) where T : Form, new()
        {
            if (!MyForms.TryGetValue(tag, out var form) || form.IsDisposed)
                form = new T();
            MyForms[tag] = form;
            if (form.IsHandleCreated)
                ToTop(form);
            else
                form.Show();
        }

        /// <summary>
        /// 点击打开卡池编辑器时触发
        /// </summary>
        private void BtnOpenGachaBannerEditor_Click(object sender, EventArgs e)
            => ShowForm<FormGachaBannersEditor3>("BannersEditor");

        /// <summary>
        /// 点击打开文本浏览器时触发
        /// </summary>
        private void BtnOpenTextMap_Click(object sender, EventArgs e)
            => ShowForm<FormTextMapBrowser>("TextMapBrowser");

        /// <summary>
        /// 点击打开掉落物编辑器时触发
        /// </summary>
        private void BtnOpenDropEditor_Click(object sender, EventArgs e)
            => ShowForm<FormDropEditor>("DropEditor");

        /// <summary>
        /// 点击打开商店编辑器时触发
        /// </summary>
        private void BtnOpenShopEditor_Click(object sender, EventArgs e)
            => ShowForm<FormShopEditor>("ShopEditor");

        /// <summary>
        /// 点击打开活动编辑器时触发
        /// </summary>
        private void BtnActivityEditor_Click(object sender, EventArgs e)
            => ShowForm<FormActivityEditor>("ActivityEditor");
        
        /// <summary>
        /// 语言选中项改变时触发
        /// </summary>
        private void CmbLanguage_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (CmbLanguage.SelectedIndex >= 0)
                FormMain.Instance.ChangeLanguage(CmbLanguage.SelectedIndex);
        }

        /// <summary>
        /// 点击检查更新时触发
        /// </summary>
        private void LnkNewVersion_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e) => ViewUpdate();
    }
}
