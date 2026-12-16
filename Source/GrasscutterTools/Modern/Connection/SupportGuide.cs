// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace GrasscutterTools.Modern
{
    // Deliberately offline. Matching user-entered symptoms never triggers network calls or logging.
    internal sealed class SupportGuide : DockPanel
    {
        internal static string Caption => UiText.Help.Troubleshooting;
        internal readonly TextBox Query = new() { MaxLength = 96, MinHeight = 36 };
        internal readonly StackPanel Cards = new();

        internal SupportGuide(bool grpc, Action back, Action setup)
        {
            var top = new StackPanel { Margin = new Thickness(0,0,0,9) };
            SetDock(top, Dock.Top);
            Children.Add(top);
            var placeholder = grpc
                ? UiText.Help.SearchForTokenCertificateOrErrorCode
                : UiText.Help.SearchForCodePermissionOrErrorNumber;
            AutomationProperties.SetName(Query, placeholder);
            var hint = Text(placeholder);
            hint.Margin = new Thickness(12,0,6,0);
            hint.IsHitTestVisible = false;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.TextWrapping = TextWrapping.NoWrap;
            hint.TextTrimming = TextTrimming.CharacterEllipsis;
            var box = new Grid();
            Query.SetResourceReference(BackgroundProperty, "Card");
            box.Children.Add(Query);
            box.Children.Add(hint);
            top.Children.Add(box);
            var scroll = new ScrollViewer { Content = Cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Children.Add(scroll);

            var install = UiText.Help.CheckServerFolder;
            var address = UiText.Help.BackToConnection;
            void Add(string keys, string title, string note, Action action = null, string label = null)
            {
                var content = new StackPanel();
                content.Children.Add(Text(note));
                if (action != null)
                {
                    var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,9,0,0) };
                    button.SetResourceReference(BackgroundProperty, "Selection");
                    button.Click += (_, _) => action();
                    content.Children.Add(button);
                }
                var header = Text(title);
                header.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
                header.FontWeight = FontWeights.SemiBold;
                var item = new Expander { Header = header, Content = content, IsExpanded = Cards.Children.Count == 0 };
                var frame = new Border { Child = item, CornerRadius = new CornerRadius(10), Padding = new Thickness(12,7,12,10),
                    Margin = new Thickness(0,0,6,7), Tag = keys + " " + title + " " + note };
                frame.SetResourceReference(BackgroundProperty,"Card");
                Cards.Children.Add(frame);
            }

            if (grpc)
            {
                Add("admin grpc token tls region CA PEM UID 权限 權限",
                    UiText.Help.WhichAddressAndTokenDoesOpenShen,
                    UiText.Help.AskTheHostForTheGRPCAdmin, back, address);
            }
            else
            {
                Add("400 sendCode verify verification code 收不到验证码 收不到驗證碼 验证码在哪 驗證碼在哪 验证码在哪里 认证 登入 登录 频繁 頻繁",
                    UiText.Help.WhereDoIGetTheCodeDo,
                    UiText.Help.YesOnceYouCanMoveEnterThe, back, address);

                Add("401 403 token consoleToken 令牌 密钥 金鑰 过期 過期 被拒绝 拒絕 重连 重新連線",
                    UiText.Help.DoINeedAConsoleTokenTo,
                    UiText.Help.NoChooseInGameCodeActionsApply, back, address);

                Add("player not found offline 找不到玩家 玩家不在线 玩家不在線 没有找到在线玩家 找不到線上玩家 404",
                    UiText.Help.IMInGameWhyDoesIt,
                    UiText.Help.CheckTheUIDInTheBottomRight, back, address);

                Add("ping 404 405 OpenCommand connection failed 连接失败 連線失敗 连不上 連不上 插件未安装 未安裝外掛 地址 端口 連接埠",
                    UiText.Help.ICanSeeThePlayerCountWhy,
                    UiText.Help.CheckServerAddress, back, address);

                Add("jar plugins folder OpenCommand gc-opencommand resources Grasscutter LunaGC LunaGC-Renewed 安装 安裝 插件目录 外掛目錄 文件夹 資料夾",
                    UiText.Help.WhereDoIPutOpenCommandAndThe,
                    UiText.Help.RunTheToolFromAnyFolderIf, setup, install);

                Add("permission denied cannot use this command no permission 没有权限 没权限 沒有權限 沒權限 授权 授權 cmd 控制台 主控台",
                    UiText.Help.IMConnectedWhyDoIGet,
                    UiText.Help.StaySignedInTheCodeConfirmsWho);

                Add("GM命令 GM指令 GM 命令 命令在哪输入 命令在哪裡輸入 /give command F5 原石 发物品 發物品",
                    UiText.Help.WhereDoITypeTheCommandTo,
                    UiText.Help.YouCanUseTheControlsConnectPress);

                Add("quest story abyss skill damage dungeon 开放状态 開放狀態 解锁 解鎖 主线 主線 地图 地圖 伤害 傷害 深渊 深淵",
                    UiText.Help.IUnlockedEverythingWhyIsMyQuest,
                    UiText.Help.OpenStatesUnlockFeaturesLikeSpiralAbyss);

                Add("LunaGC Renewed Drop.json MonsterDrop ChestDrop chest drops 怪物 宝箱 寶箱",
                    UiText.Help.WhyAreDropsUnchangedAfterEditingDrop,
                    UiText.Help.CheckWhichFileYourServerReadsSome);
            }

            Add("4201 502 login network 登录 登入 服务器繁忙 连接失败 超时 Android Cultivation",
                UiText.Help.TheTestPassesWhyDoesTheGame,
                UiText.Help.ThisTestChecksTheGMConnectionConfirm);

            Add("Java JDK MongoDB MongoTimeoutException resources config.json LunaGC version 部署 安装 开服 搭服",
                UiText.Help.MyServerWonTStartWhichError,
                UiText.Help.ScrollUpToTheFirstStartupError, setup, install);

            var empty = Text(UiText.Help.TryASingleKeywordOrErrorCode);
            empty.Visibility = Visibility.Collapsed;
            Cards.Children.Add(empty);
            Query.TextChanged += (_, _) =>
            {
                var filter = Query.Text.Trim();
                hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                int count = 0;
                foreach (var row in Cards.Children.OfType<Border>())
                {
                    var match = ((string)row.Tag).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                    row.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    ((Expander)row.Child).IsExpanded = match && count++ == 0;
                }
                empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
                scroll.ScrollToTop();
            };
            Query.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || Query.Text.Length == 0) return;
                Query.Clear();
                e.Handled = true;
            };
        }

        private static TextBlock Text(string text)
        {
            var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5,3,5,3), LineHeight = 22 };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            return label;
        }
    }
}
