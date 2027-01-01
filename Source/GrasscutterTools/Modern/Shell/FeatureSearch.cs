// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using GrasscutterTools.Pages;
using GrasscutterTools.Utils;


namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // Navigation results live only in global search. They have no game ID,
        // inventory icon, queue operation or command to send.
        private sealed class Feature : Entry
        {
            internal Action Open { get; }
            internal string Glyph { get; }
            internal string Description { get; }

            internal Feature(Workbench view, string name, string glyph, string description, Action open)
                : base(view, view.form.Home, "Feature", name, "", null)
            {
                Glyph = glyph;
                Description = description;
                Open = open;
            }
        }

        private static string FeatureLabel => UiText.Help.Tool;
        private static string AutoCopyDescription => UiText.Help.AutomaticallyCopyGeneratedCommandsToTheClipboard;
        private Dictionary<string, Feature> featureNames;
        private bool indexedShen;

        private Dictionary<string, Feature> IndexFeatures(bool shen)
        {
            var names = new Dictionary<string, Feature>(StringComparer.OrdinalIgnoreCase);
            void Add(string title, string symbol, string hint, Action open, string aliases)
            {
                var feature = new Feature(this, title, symbol, hint, open);
                names[title] = feature;
                foreach (string alias in aliases.Split('|'))
                    if (alias.Length != 0) names[alias] = feature;
            }

            foreach (var page in visiblePages)
            {
                if (page is PageHome) continue;
                var (title, hint) = HomeAction(page, page.Text, shen);
                if (shen) hint = ShenPageHint(page) ?? hint;
                string terms = page switch
                {
                    PageGiveItem => "发物品|發物品|give item|give items|выдать предмет",
                    PageAvatar => "获取角色|取得角色|角色|characters|avatars|персонажи",
                    PageGiveWeapon => "武器|weapons|оружие",
                    PageGiveArtifact => "圣遗物|聖遺物|artifact|artifacts|артефакты",
                    PageSpawn => "刷怪|生成魔物|召唤怪物|召喚怪物|spawn|monsters|монстры",
                    PageTeams => "编队|編隊|配队|配隊|队伍|隊伍|上场|出队|teams|party|roster|squad|отряд|команда",
                    PageSetProp => "账号属性|帳號屬性|player properties|свойства игрока",
                    PageQuest => "任务|任務|quests|задания",
                    PageAchievement => "成就|achievements|достижения",
                    PageOpenCommand => "连接|連線|验证码|驗證碼|opencommand|gc-opencommand|token|connect|connect to server|код подтверждения|подключение",
                    PageWeather when shen && !HasShen(ShenUsage.Clock) => "天气|天氣|weather|погода",
                    PageWeather => "天气|天氣|weather|погода|天气与时间|天氣與時間|weather and time|weather & time|погода и время",
                    PageMail => "邮件|郵件|mail|почта",
                    PageSettings => "设置|設定|settings|настройки",
                    _ => ""
                };
                Add(title, Icon(page), hint, () => form.SelectPage(page), page.Text + "|" + terms);
            }

            if (visiblePages.Any(p => p is PageAvatar))
                Add(LoadoutEntry, "\uE8A5", LoadoutStudio.Caption, PickLoadoutCharacter,
                    "配装|配裝|角色配装|角色配裝|毕业套|畢業套|loadout|loadouts|builds|character builds|сборки|сборки персонажей");

            if (visiblePages.Any(p => p is PageGiveItem))
                Add(WishExampleTitle, "\uE734",
                    UiText.Help.StartWith1600PrimogemsYouCanAdjust,
                    OpenWishExample, "十连|十連|领十连|領十連|10 wishes|ten pulls|10 pulls|10 молитв");

            if (visiblePages.Any(p => p is PageScene))
                Add(UiText.Help.MapAndTeleport, "\uE707",
                    UiText.Help.StartInTeyvatChooseASceneA,
                    OpenWorldMap, "地图|地圖|旅行地图|旅行地圖|传送|傳送|提瓦特|map|travel map|teleport|teyvat|карта|телепорт|тейват");

            if (visiblePages.Any(p => p is PageScene))
            {
                Add(LandmarkTitle, "\uE81D", UiText.Help.BrowseBySceneRegionOrType,
                    () => BrowseLandmarks(),
                    "旅行地标|旅行地標|社区地标|社群地標|地标|地標|landmarks|waypoints|ориентиры");
                Add(UiText.Help.Viewpoints, "\uE722",
                    UiText.Help.FindScenicSpotsFromTheArchive,
                    () => BrowseLandmarks("viewpoint"),
                    "观景点|观景|风景|拍照|摄影|觀景點|風景|拍照|viewpoints|viewpoint|photography|точки обзора");
                foreach (var landmark in ReadLandmarks())
                {
                    var point = landmark.Point;
                    void Open() => BrowseLandmarks(destination: landmark);
                    // A dungeon's short name opens its stages. Its full landmark name opens the entrance.
                    if (!names.ContainsKey(point.Name))
                        Add(point.Name, "\uE707", LandmarkTitle + "  ·  " + string.Join("  ", point.Coordinates),
                            Open, landmark.Kind == "domain" ? "" : string.Join("|", landmark.Names.Where(n => !names.ContainsKey(n))));

                    // Stable scene and waypoint IDs, independent of language and file order.
                    if (point.SceneId != "3" || landmark.PointId != "10") continue;
                    Add(UiText.Help.ReturnToTeyvat, "\uE707",
                        UiText.Help.PreviewAWaypointInMondstadtConfirmingOnly,
                        Open, "回到提瓦特|返回提瓦特|回到大世界|返回大世界|回大世界|离开秘境|離開秘境|退出秘境|離開祕境|退出祕境|卡在秘境|卡在祕境|离开深渊|離開深淵|退出深渊|退出深淵|卡在深渊|卡在深淵|卡住了|脱困|脫困|return to teyvat|leave domain|exit domain|leave dungeon|exit dungeon|leave abyss|exit abyss|stuck|unstuck|вернуться в тейват|выйти из подземелья|выйти из бездны|застрял");
                }
            }

            // Only reveal a section. In particular, searching for "unlock" or
            // "clear cache" must never invoke the matching operation.
            void Section<T>(string name, string control, string terms) where T : BasePage
            {
                var page = visiblePages.OfType<T>().FirstOrDefault();
                if (page == null) return;
                if (shen && page is PageSetProp)
                {
                    bool enabled = control switch
                    {
                        "NUDWorldLevel" => HasShen(ShenUsage.Prop),
                        "LblGodMode" => HasShen(ShenUsage.GodOn),
                        "BtnUnlockMap" => ShenUsage.Maps.Any(HasShen),
                        "NUDOpenStateValue" => HasShen(ShenUsage.State),
                        _ => false
                    };
                    if (!enabled) return;
                }
                Add(name, Icon(page), page.Text, () =>
                {
                    form.SelectPage(page);
                    editor?.Reveal(control);
                }, terms);
            }
            if (shen)
            {
                Section<PageManagement>(UiText.Shen.PlayerStatus, "PlayerStatus",
                    "玩家状态|玩家狀態|在线状态|player status|статус игрока");
                Section<PageManagement>(UiText.Shen.Servers, "ServerNodes",
                    "服务节点|服務節點|server nodes|listservers|узлы сервера");
                Section<PageManagement>(UiText.Shen.NativeCommand, "NativeCommand",
                    "原生命令|native command|консольная команда" +
                    (ActiveShen?.Catalog.Commands.Count > 0 ? "|" + UiText.Shen.Commands + "|可用命令|available commands" : ""));
                if (HasShen(ShenUsage.List))
                    Section<PageManagement>(UiText.Shen.OnlineCount, "OnlineCount", "在线人数|線上人數|online count");
            }
            Section<PageSetProp>(UiText.Common.WorldLevel, "NUDWorldLevel",
                "世界等级|世界等級|world level|уровень мира");
            Section<PageSetProp>(UiText.Common.Invincibility, "LblGodMode",
                "无敌|無敵|无敌模式|無敵模式|godmode|god mode|invincibility|неуязвимость");
            Section<PageSetProp>(UiText.Common.UnlimitedStamina, "LblUnlimitedStamina",
                "无限体力|無限體力|体力不消耗|體力不消耗|不耗体力|不耗體力|无限耐力|無限耐力|免体力消耗|infinite stamina|unlimited stamina|no stamina cost|бесконечная выносливость");
            Section<PageSetProp>(UiText.Common.UnlimitedEnergy, "LblUnlimitedEnergy",
                "无限能量|無限能量|无限大招|無限大招|infinite energy|unlimited energy|бесконечная энергия");
            Section<PageSetProp>(UiText.Common.FreezeGameTime, "ChkTimeFreeze",
                "时间冻结|時間凍結|冻结时间|凍結時間|锁定游戏时间|鎖定遊戲時間|恢复时间|恢復時間|freeze time|resume time|остановить время");
            if ((!shen || HasShen(ShenUsage.Clock)) && visiblePages.OfType<PageWeather>().FirstOrDefault() is PageWeather weather)
            {
                Add(WeatherStudio.GameTime, Icon(weather), WeatherStudio.Caption, () =>
                {
                    form.SelectPage(weather);
                    if (EditorSlot.Content is WeatherStudio view)
                        view.TimePanel.SetResourceReference(Border.BorderBrushProperty, "Accent");
                }, shen ? "游戏时间|遊戲時間|调时间|調時間|game time|clock|игровое время" : "游戏时间|遊戲時間|暂停游戏时间|暫停遊戲時間|暂停时间|暫停時間|恢复时间|恢復時間|恢复游戏时间|恢復遊戲時間|game time|pause time|pause game time|resume time|resume game time|игровое время|возобновить ход времени|возобновить время");
            }
            Section<PageSetProp>(UiText.Common.MapAndUnlocks, "BtnUnlockMap",
                "解锁地图|解鎖地圖|地图解锁|地圖解鎖|解锁锚点|解鎖錨點|传送锚点|傳送錨點|unlock map|unlock waypoints|открыть карту|точки телепортации");
            Section<PageSetProp>(UiText.Help.OpenStates, "NUDOpenStateValue",
                "开放状态|開放狀態|openstate|open state|открыть функцию");
            Section<PageSettings>(UiText.Help.ThemeAndBackground, "ThemeSystem",
                "外观|外觀|外观与导航|主题|主題|背景|深色|浅色|深色模式|夜间模式|浅色模式|theme|appearance|background|dark mode|light mode|тема|фон");
            Section<PageSettings>(UiText.Help.InterfaceAnimations, "MotionSystem",
                "动效|動效|动画|動畫|animation|animations|motion|анимация");
            Section<PageSettings>(UiText.Common.CheckForUpdates, "CheckUpdates",
                "更新|检查更新|檢查更新|版本更新|升级|升级工具|update|check for updates|обновления|проверить обновления");
            Section<PageSettings>(UiText.Settings.ServerFolder, "ServerFolder",
                "服务端目录|服务器路径|伺服器目錄|server folder|server path|папка сервера|服务端设置|伺服器設定|server settings|настройки сервера|树脂上限|欢迎邮件|樹脂上限|歡迎郵件|resin cap|welcome mail|config.json");
            Section<PageSettings>(UiText.Common.General, "Language",
                "语言|語言|切换语言|经典版|經典版|旧版|舊版|language|classic|язык|классический вид");
            Section<PageSettings>(AutoCopyDescription, "AutoCopy",
                "自动复制|自動複製|剪贴板|剪貼簿|auto copy|clipboard|автокопирование|буфер обмена");
            Section<PageSettings>(UiText.Common.Window, "ChkTopMost",
                "窗口置顶|視窗置頂|置顶|置頂|透明度|不透明度|always on top|opacity|transparency|поверх окон|прозрачность");
            Section<PageSettings>(UiText.Common.CatalogIcons, "OnlineIcons",
                "图标|圖示|图标缓存|圖示快取|清理图标缓存|在线图标|線上圖示|icons|icon cache|online icons|значки|кэш значков");
            Section<PageSettings>(UiText.Common.NavigationAndHome, "CompactRail",
                "侧栏|侧边栏|側欄|側邊欄|收起侧边栏|收合側邊欄|展开侧边栏|展開側邊欄|分组导航|分組導覽|首页常用功能|首頁常用功能|sidebar|collapse sidebar|expand sidebar|home shortcuts|боковая панель|навигация|свернуть боковую панель|развернуть боковую панель");
            Section<PageSettings>(UiText.Common.EditSidebarPages, "ChkListPages",
                "编辑侧栏页面|編輯側邊欄頁面|edit sidebar pages|настроить страницы|页面列表|頁面清單|page list|список страниц|拖动排序|拖动页面|页面排序|页面顺序|隐藏页面|显示页面|拖曳排序|拖曳頁面|頁面順序|隱藏頁面|顯示頁面|page order|drag to reorder|hidden pages|порядок страниц");
            const string uidTerms = "UID|玩家UID|玩家 UID|指定玩家|目标UID|目標UID|目标 UID|目標 UID|player uid|target uid|uid игрока";
            var uidTitle = UiText.Common.PlayerUID;
            if (shen)
            {
                var connection = form.Pages[nameof(PageOpenCommand)];
                Add(uidTitle, Icon(connection),
                    UiText.Help.OpenShenUsesTheConnectedUIDReconnect,
                    () =>
                    {
                        form.SelectPage(connection);
                        if (connections.InTool) connections.CloseTool();
                        connections.RevealTarget();
                    }, uidTerms);
            }
            else Section<PageSettings>(uidTitle, "ChkIncludeUID", uidTerms);
            Section<PageSettings>(UiText.Help.AdvancedSettings, "GlobalKeys",
                "全局快捷键|全域快速鍵|自动启动代理|自動啟動代理|global hotkeys|start proxy on launch|глобальные горячие клавиши");
            foreach (var (title, art) in EditorShortcuts())
            {
                string terms = art switch
                {
                    "Wish" => "卡池|祈愿|祈願|gacha|banners|баннеры",
                    "Market" => "商店|shop|магазин",
                    "Loot" => "掉落|掉落物|掉落编辑器|掉落編輯器|drops|drop editor|дроп",
                    "Calendar" => "活动|活動|activities|события",
                    "Lens" => "文本查询|文字查詢|text map|textmap",
                    _ => ""
                };
                Add(title, "\uE70F", T("Editors"), () => OpenTool(title, art), terms);
            }
            return names;
        }

        private void OpenWorldMap()
        {
            travelSection = TravelSection.Raw;
            sceneKind = "Scene";
            catalogVisits.Remove(nameof(PageScene));
            form.SelectPage(form.Pages[nameof(PageScene)]);
        }

        private void AddFeatureMatch(List<Entry> matches)
        {
            if (category != null || scope != 0 || subgroup != null) return;
            string term = IdQuery.Normalize(Filter.Text.Trim());
            if (term.Length == 0) return;
            if (Capabilities.UsesOpenCommand || ActiveShen?.Catalog.CanSpawn == true) AddSpawnMatches(matches, term);
            if (term.All(char.IsDigit)) return;
            if (featureNames == null || indexedShen != IsShen)
            {
                indexedShen = IsShen;
                featureNames = IndexFeatures(indexedShen);
            }
            if (!featureNames.TryGetValue(term, out var feature)) return;
            // A literal item name retains priority, including over a page title.
            int index = matches.FindIndex(it => !it.Name.Equals(term, StringComparison.OrdinalIgnoreCase));
            matches.Insert(index < 0 ? matches.Count : index, feature);
        }

        private void ShowFeature(Feature feature)
        {
            catalogPin.Visibility = catalogArt.Visibility = Generate.Visibility = Visibility.Collapsed;
            Generate.IsEnabled = false;
            SelectionType.Text = FeatureLabel;
            SelectionName.Text = feature.Name;
            SelectionName.ToolTip = feature.Name;
            catalogObjective.Text = feature.Description;
            catalogObjective.Visibility = VisibleIf(!string.IsNullOrWhiteSpace(feature.Description));
            var open = new Button
            {
                Content = WithIcon("\uE72A", UiText.Common.Open),
                Style = (Style)FindResource("PrimaryAction"), HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0,12,0,0), MinWidth = 118
            };
            open.Click += (_, _) => feature.Open();
            Parameters.Children.Add(open);
        }

        private void AcceptSelection(KeyEventArgs e)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (selectedEntry is Feature feature) feature.Open();
            else MakeCommand();
        }
    }
}
