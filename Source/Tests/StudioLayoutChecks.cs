// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Documents;
using GrasscutterTools.Pages;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void CheckEmbeddedNotices()
        {
            static Stream Resource(string name) =>
                typeof(Workbench).Assembly.GetManifestResourceStream("GrasscutterTools." + name)
                ?? throw new InvalidDataException("Missing embedded resource " + name);

            static void Require(Stream stream, params string[] markers)
            {
                using var reader = new StreamReader(stream);
                string text = reader.ReadToEnd();
                foreach (string marker in markers)
                    if (!text.Contains(marker)) throw new InvalidDataException("Missing notice for " + marker);
            }

            const string mit = "Permission is hereby granted";
            Require(Resource("NewtonsoftLicense"), "James Newton-King", mit);
            Require(Resource("EavesdropLicense"), "ArachisH", mit);
            Require(Resource("ShenNotices"), "Http2DotNet", "Http2DotNet.Hpack", "Google.Protobuf",
                "System.Memory", "System.Buffers", "System.Numerics.Vectors", "System.Runtime.CompilerServices.Unsafe",
                "System.Threading.Tasks.Extensions", "Microsoft.Extensions.Logging.Abstractions");
            using var archive = new ZipArchive(Resource("GameText"), ZipArchiveMode.Read);
            Stream Packed(string path) => archive.Entries.Single(e => e.FullName.Replace('\\', '/') == "Resources/" + path).Open();
            Require(Packed("Search/Pinyin.txt"), "mozillazg", mit);
            Require(Packed("Travel/LICENSE.txt"), "GNU GENERAL PUBLIC LICENSE", "END OF TERMS AND CONDITIONS");
            Require(Packed("Travel/SOURCE.md"), "BetterGI", "Landmarks.tsv");
            Require(Packed("Travel/Domains.md"), "theBowja", mit);
            Require(Packed("Travel/Viewpoints.md"), "2026 Asta", mit);
        }

        internal async Task RunStudioLayoutChecks()
        {
            static void Check(bool valid, string message)
            {
                if (!valid) throw new InvalidOperationException("Studio layout " + message);
            }

            CheckEmbeddedNotices();
            var previous = current;
            try
            {
                foreach (var type in new[] { typeof(PageSetProp), typeof(PageProxy), typeof(PageManagement), typeof(PageAbout) })
                {
                    form.SelectPage(form.Pages[type.Name]);
                    Check(editor.View.ColumnDefinitions.Count == 1, type.Name + " single column");
                    if (type == typeof(PageProxy))
                    {
                        var proxy = editor.Proxy;
                        var address = (TextBox)proxy.HostBox.Content;
                        var auto = (CheckBox)proxy.AutoBox.Content;
                        var page = (PageProxy)current;
                        Check(!proxy.More.IsExpanded && address.IsEnabled && proxy.Toggle.IsEnabled &&
                            proxy.State.Text.Contains("未开启"), "proxy default state");
                        Check(AutomationProperties.GetAutomationId(address) == "TxtHost" &&
                            AutomationProperties.GetAutomationId(proxy.Remove) == "BtnDestroyCert", "proxy controls");
                        bool previousAuto = page.StartWithApp;
                        try
                        {
                            auto.IsChecked = !previousAuto;
                            Check(page.StartWithApp != previousAuto, "proxy startup preference");
                        }
                        finally { auto.IsChecked = previousAuto; }
                        // Exercise the presentation only. Never touch system proxy or certificates in UI tests.
                        proxy.Display(true);
                        Check(proxy.State.Text.Contains("运行中") && proxy.Trail.StrokeDashArray == null, "running presentation");
                        proxy.Display(false);
                        Check(proxy.FindName("Connect") == null, "no duplicate sign-in shortcut");
                    }
                }

                var about = (StackPanel)((ScrollViewer)editor.View.Children[0]).Content;
                var support = about.Children.OfType<Border>().Select(card => card.Child).OfType<Expander>().Single();
                Check(!support.IsExpanded, "support code initially collapsed");
                support.IsExpanded = true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var code = ((StackPanel)support.Content).Children.OfType<Grid>()
                    .SelectMany(panel => panel.Children.OfType<Image>()).Single();
                Check(code.ActualWidth is > 0 and <= 180 && code.ActualHeight is > 0 and <= 180, "support code size");

                var culture = System.Globalization.CultureInfo.CurrentUICulture;
                var aboutPage = (PageAbout)form.Pages[nameof(PageAbout)];
                try
                {
                    foreach (string language in MultiLanguage.Languages)
                    {
                        Localization.LocalizationService.Apply(new System.Globalization.CultureInfo(language));
                        aboutPage.OnEnter();
                        using var localized = new PageEditor(aboutPage);
                        var cards = (StackPanel)((ScrollViewer)localized.View.Children[0]).Content;
                        var sections = cards.Children.OfType<Border>().ToArray();
                        var top = localized.About;
                        Check(cards.Children[0] == top && top.Version.Text == "v" + Utils.Common.AppVersion.ToString(3) &&
                            top.Actions.Children.Count == 3 && top.Check.IsEnabled && !string.IsNullOrEmpty(top.CheckLabel.Text) &&
                            top.Community.Visibility == (language == "zh-CN" ? Visibility.Visible : Visibility.Collapsed),
                            "project and community " + language);
                        Check(sections.Count(c => c.Child is Expander) == (language == "zh-CN" ? 1 : 0), "WeChat support " + language);
                        var credit = sections.Single(c => AutomationProperties.GetAutomationId(c) == "AboutCredits");
                        string heading = language switch
                        {
                            "en-US" => "Acknowledgements", "ru-RU" => "Благодарности", "zh-TW" => "致謝", _ => "致谢"
                        };
                        var body = (StackPanel)credit.Child;
                        Check(body.Children.OfType<TextBlock>().First().Text == heading, "credit heading " + language);
                        var names = body.Children.OfType<WrapPanel>().Single();
                        var labels = names.Children.OfType<TextBlock>()
                            .SelectMany(t => t.Inlines.OfType<Hyperlink>())
                            .SelectMany(link => link.Inlines.OfType<Run>()).Select(run => run.Text).ToArray();
                        Check(!body.Children.OfType<Expander>().Any() &&
                            labels.Contains("DeepSeek") && labels.Contains("OpenAI Codex (Astra)"),
                            "compact credits " + language);
                        var links = body.Children.OfType<TextBlock>().Concat(names.Children.OfType<TextBlock>())
                            .SelectMany(t => t.Inlines.OfType<Hyperlink>()).Select(link => link.NavigateUri).ToArray();
                        Check(links.All(url => url?.Scheme == Uri.UriSchemeHttps) &&
                            new[] { "/graphs/contributors", "/better-genshin-impact", "/CharacterBuilderUpdate",
                                "/Dimbreath/animegamedata2", "/AstaPS-Resource", "/Meloong-Git/PCL", "/KingRainbow44/Open-Shen",
                                "/jie65535/gc-opencommand-plugin", "/theBowja/genshin-db", "/Andrewthe13th/Inventory_Kamera" }
                            .All(path => links.Any(url => url.AbsolutePath.EndsWith(path, StringComparison.Ordinal))),
                            "credit links " + language);
                    }
                }
                finally
                {
                    Localization.LocalizationService.Apply(culture);
                    aboutPage.OnEnter();
                }

                form.NavigateTo<PageSceneTag>();
                var view = editor.View;
                var stack = (StackPanel)((ScrollViewer)view.Children[0]).Content;
                var card = (Border)stack.Children[0];
                var rows = (StackPanel)card.Child;
                var tree = rows.Children.OfType<Grid>().SelectMany(row => row.Children.OfType<TreeView>()).Single();
                Check(AutomationProperties.GetAutomationId(tree) == "TvSceneTags", "scene list");
                foreach (var height in new[] { 380, 750, 420 })
                {
                    view.Height = height;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Check(tree.ActualHeight >= height - 160 && Math.Abs(stack.DesiredSize.Height - height) <= 2,
                        "scene list fits " + height);
                }
                view.ClearValue(HeightProperty);
            }
            finally { form.SelectPage(previous ?? form.Home); }

            var list = new ListBox { ItemsSource = Enumerable.Range(0, 10000), SelectedIndex = 2 };
            var window = new StudioWindow(this, "Layout", null, new UserControl { Content = list })
            {
                ShowActivated = false, ShowInTaskbar = false, Opacity = 0, Width = 760, Height = 470
            };
            try
            {
                window.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                double shortHeight = list.ActualHeight;
                Check(shortHeight >= window.Body.MinHeight && window.EditorViewport.ScrollableHeight > 0 &&
                    window.EditorViewport.ScrollableWidth > 0, "small window scrolls both axes");
                window.Width = 1050;
                window.Height = 740;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(list.ActualHeight > shortHeight + 100 && window.EditorViewport.ScrollableHeight < 1 &&
                    window.EditorViewport.ScrollableWidth < 1, "lists expand after resizing");
                Check(list.SelectedIndex == 2 && list.ItemContainerGenerator.ContainerFromIndex(2) != null &&
                    list.ItemContainerGenerator.ContainerFromIndex(9000) == null, "selection and virtualization");

                // Measure the editors detached so their Loaded handlers never open a saved file.
                void Resize(UserControl editor, params ListBox[] lists)
                {
                    editor.Resources.MergedDictionaries.Add(window.Resources);
                    void Layout(double w, double h)
                    {
                        editor.Measure(new Size(w, h));
                        editor.Arrange(new Rect(0, 0, w, h));
                        editor.UpdateLayout();
                    }
                    Layout(window.Body.MinWidth, window.Body.MinHeight);
                    double[] heights = lists.Select(item => item.ActualHeight).ToArray();
                    Layout(1140, 800);
                    for (int i = 0; i < lists.Length; i++)
                        Check(heights[i] >= 64 && lists[i].ActualHeight > heights[i] + 100, lists[i].Name);
                }

                using var drop = new DropStudio();
                drop.IntervalPreview.Visibility = Visibility.Visible;
                drop.IntervalPreview.Text = new string('测', 155);
                Resize(drop, drop.Targets, drop.Drops, drop.Inventory);
                using var activity = new ActivityStudio();
                Resize(activity, activity.Catalog, activity.Entries);
                activity.Group.SelectedIndex = 1;
                activity.Search.Text = "non-matching activity fixture";
                Check(activity.NoMatch.Visibility == Visibility.Visible, "empty activity search");
                activity.ClearFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(activity.Group.SelectedIndex == 0 && activity.Search.Text == "" && activity.Catalog.Items.Count > 0 &&
                    activity.NoMatch.Visibility == Visibility.Collapsed, "clear activity filters");
                using var shop = new ShopStudio();
                Resize(shop, shop.Stores, shop.Products);
                using var gacha = new GachaStudio();
                Resize(gacha, gacha.Banners);
                using var text = new TextStudio();
                Resize(text, text.Rows);
            }
            finally { window.Close(); }
        }
    }
}
