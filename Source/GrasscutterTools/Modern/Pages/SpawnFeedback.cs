// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using F = System.Windows.Forms;

namespace GrasscutterTools.Pages
{
    internal partial class PageSpawn
    {
        private readonly F.LinkLabel emptySpawn = new()
        {
            Dock = F.DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
            Padding = new F.Padding(10), Visible = false, AutoSize = false, UseMnemonic = false
        };

        internal event EventHandler SpawnListUpdated;

        private void InitSpawnFeedback()
        {
            BtnSaveSpawnLog.Enabled = false;
            TPSpawnItems.Controls.Add(emptySpawn);
            emptySpawn.BringToFront();
            emptySpawn.LinkClicked += (_, _) => { RetrySpawnSearch(); TxtEntityFilter.Focus(); };
        }

        internal string SpawnHint { get; private set; }
        internal string SpawnRetry { get; private set; }
        internal bool OnSpawnParameters => TCSpawnSettings.SelectedTab == TPSpawnArgs;

        internal void RetrySpawnSearch()
        {
            if (CmbFilterEntity.SelectedIndex > 0) CmbFilterEntity.SelectedIndex = 0;
            else TxtEntityFilter.Clear();
        }

        private void UpdateSpawnFeedback()
        {
            BtnSaveSpawnLog.Enabled = ListEntity.SelectedIndex >= 0;
            bool empty = ListEntity.Items.Count == 0;
            if (empty)
            {
                var query = IdQuery.Normalize(TxtEntityFilter.Text);
                bool item = int.TryParse(query, out int id) && GameData.Items[id] != ItemMap.EmptyName;
                SpawnHint = item
                    ? UiText.Catalog.ThisIDAppearsInTheItemList
                    : UiText.Catalog.NoCreaturesOrSceneObjectsFoundTry;
                if (!string.IsNullOrWhiteSpace(GetCommand?.Invoke()))
                    SpawnHint += UiText.Catalog.TheCurrentCommandIsUnchanged;
                SpawnRetry = CmbFilterEntity.SelectedIndex > 0
                    ? UiText.Catalog.KeepQueryAndSearchAll
                    : UiText.Catalog.ClearSearch;
                emptySpawn.Text = SpawnHint + Environment.NewLine + Environment.NewLine + SpawnRetry;
                emptySpawn.LinkArea = new F.LinkArea(emptySpawn.Text.Length - SpawnRetry.Length, SpawnRetry.Length);
            }
            // Only the classic view has a native list. WPF keeps it handle-free.
            if (ListEntity.IsHandleCreated) ListEntity.Visible = !empty;
            emptySpawn.Visible = empty;
            SpawnListUpdated?.Invoke(this, EventArgs.Empty);
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        private Grid SpawnResults(ListBox list, PageSpawn page)
        {
            var host = new Grid();
            FillList(host, 0);
            list.Height = double.NaN;
            host.Children.Add(list);
            var message = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14) };
            var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            var retry = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,10,0,0) };
            retry.SetResourceReference(Control.BackgroundProperty, "Selection");
            retry.SetResourceReference(Control.ForegroundProperty, "Accent");
            retry.Click += (_, _) => Change(page.RetrySpawnSearch);
            AutomationProperties.SetAutomationId(retry, "RetrySpawnSearch");
            message.Children.Add(hint);
            message.Children.Add(retry);
            host.Children.Add(message);
            bindings.Add(() =>
            {
                bool empty = list.Items.Count == 0;
                bool single = page.OnSpawnParameters && list.Items.Count == 1 && list.SelectedIndex < 0;
                message.Visibility = empty || single ? Visibility.Visible : Visibility.Collapsed;
                if (!empty && !single) return;
                hint.Text = empty ? page.SpawnHint :
                    UiText.Catalog.SelectTheEntryAboveToUpdateThe;
                retry.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                if (empty)
                {
                    label.Text = page.SpawnRetry;
                    AutomationProperties.SetName(retry, page.SpawnRetry);
                }
            });
            page.SpawnListUpdated += Schedule;
            detach.Add(() => page.SpawnListUpdated -= Schedule);
            return host;
        }
    }
}
