// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class AboutHeader : UserControl
    {
        internal const string ProjectUrl = "https://github.com/jie65535/GrasscutterCommandGenerator";

        internal AboutHeader(bool showGroup)
        {
            InitializeComponent();
            Version.Text = "v" + Common.AppVersion.ToString(3);
            Summary.Text = UiText.Settings.AFreeOpenSourceGMToolkitFor;
            CheckLabel.Text = UiText.Common.CheckForUpdates;
            AutomationProperties.SetName(Check, CheckLabel.Text);

            void AddLink(string icon, string label, string url)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock
                {
                    FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = icon, FontSize = 16,
                    Margin = new Thickness(0,0,8,0), VerticalAlignment = VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
                var button = new Button { Content = row, ToolTip = url, Margin = new Thickness(0,0,7,0) };
                button.SetResourceReference(ForegroundProperty, "Accent");
                AutomationProperties.SetName(button, label);
                button.Click += (_, _) => UIUtil.OpenURL(url);
                Actions.Children.Add(button);
            }
            AddLink("\uE734", UiText.Settings.StarOnGitHub, ProjectUrl);
            AddLink("\uE939", UiText.Settings.IssuesAndIdeas, ProjectUrl + "/issues");
            AddLink("\uE8BD", UiText.Settings.ServerChatPlugin,
                "https://github.com/jie65535/gc-openchat-plugin");
            if (!showGroup) return;
            Community.Visibility = Visibility.Visible;
            GroupHint.Text = "入群需回答验证问题";
            AutomationProperties.SetName(GroupNumber, "复制内测 QQ 群号 " + Number.Text);
            GroupNumber.Click += (_, _) =>
            {
                try { Clipboard.SetText(Number.Text); GroupHint.Text = "已复制群号，入群需回答验证问题"; }
                catch (System.Runtime.InteropServices.ExternalException) { GroupHint.Text = "剪贴板被占用，请重试"; }
            };
        }
    }

    internal sealed partial class PageEditor
    {
        internal AboutHeader About { get; private set; }

        internal void AboutProject(bool showGroup)
        {
            About = new AboutHeader(showGroup);
            columns[0].Children.Add(About);
        }
    }
}
