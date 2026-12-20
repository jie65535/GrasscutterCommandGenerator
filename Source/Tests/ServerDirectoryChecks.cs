// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private T ServerPreference<T>(string id) where T : FrameworkElement
        {
            static IEnumerable<DependencyObject> Tree(DependencyObject node)
            {
                yield return node;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    foreach (var child in Tree(VisualTreeHelper.GetChild(node, i))) yield return child;
            }
            return Tree(editor.View).OfType<T>().Single(x => AutomationProperties.GetAutomationId(x) == id);
        }

        internal void ReviewServerFolder()
        {
            var field = ServerPreference<TextBox>("ServerFolder");
            field.BringIntoView(new Rect(0, 0, 1, 160));
        }

        internal async Task RunServerDirectoryChecks()
        {
            static void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Server folder · " + message);
            }
            var settings = Settings.Default;
            string saved = settings.ServerFolder, previous = settings.BannersJsonPath, language = settings.TextMapFileName;
            string bundle = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "GcTools pack " + Guid.NewGuid())).FullName;
            const string config = @"{""server"":{""http"":{""bindPort"":8088}},""folderStructure"":{
                ""data"":""./custom/db/"",""resources"":""./custom/res"",""plugins"":""./custom/mods""}}";
            try
            {
                string root = Directory.CreateDirectory(Path.Combine(bundle, "测试服")).FullName;
                string data = Directory.CreateDirectory(Path.Combine(root, "custom", "db")).FullName;
                string resources = Directory.CreateDirectory(Path.Combine(root, "custom", "res")).FullName;
                string maps = Directory.CreateDirectory(Path.Combine(resources, "TextMap")).FullName;
                string banners = Path.Combine(data, "Banners.json");
                File.WriteAllText(Path.Combine(bundle, "config.json"), @"{""launcher"":true}");
                File.WriteAllText(Path.Combine(root, "config.json"), config);
                File.WriteAllText(banners, @"[{""scheduleId"":1,""gachaType"":301,""comment"":""test""}]");
                File.WriteAllText(Path.Combine(data, "Shop.json"), @"[{""shopId"":1004,""items"":[]}]");
                File.WriteAllText(Path.Combine(data, "Drop.json"), "[]");
                File.WriteAllText(Path.Combine(data, "MonsterDrop.json"), @"[{""index"":""test"",""minLevel"":1,""dropId"":10}]");
                File.WriteAllText(Path.Combine(data, "ActivityConfig.json"), "[]");
                File.WriteAllText(Path.Combine(maps, "TextMapCHS.json"), @"{""123"":""test""}");
                var location = ServerDirectory.Resolve("", bundle);
                Check(location.Root == root && !location.Manual && location.Data == data &&
                    location.Resources == resources && location.Drops.Length == 2 && location.TextMaps == resources, "one-level discovery");
                Check(ServerDirectory.Resolve("", root).Root == root && ServerDirectory.Select(bundle).Root == root, "direct and bundle paths");
                using var shen = new BannerFixture();
                Check(ServerDirectory.Resolve("", shen.Root).IsShen &&
                    ServerDirectory.Resolve("", shen.Root).Resources == Path.Combine(shen.Root, "pack", "7.2"), "Open-Shen pack");
                File.WriteAllText(Path.Combine(shen.Root, "config.json"), @"{""launcher"":true}");
                Check(ServerDirectory.Resolve("", shen.Root).IsShen, "launcher configuration beside Open-Shen");
                string second = Directory.CreateDirectory(Path.Combine(bundle, "another")).FullName;
                File.WriteAllText(Path.Combine(second, "config.json"), @"{""server"":{""http"":{""bindPort"":443}}}");
                settings.BannersJsonPath = banners;
                var many = ServerDirectory.Resolve("", bundle);
                Check(many.Candidates.Length == 2 && many.Root == null && many.Banners == null, "ambiguous servers");
                var pinned = ServerDirectory.Resolve(second, root);
                Check(pinned.Root == second && pinned.Manual && pinned.Banners == null, "missing table never falls through");
                Check(ServerDirectory.Resolve(Path.Combine(bundle, "gone"), root).Banners == null, "missing pinned folder");
                Check(ServerDirectory.Resolve("", second).Data == Path.Combine(second, "data"), "default data folder");
                File.WriteAllText(Path.Combine(second, "config.json"), config.Replace("./custom/db/", "../测试服/custom/db"));
                Check(ServerDirectory.Resolve(second, bundle).Data == null, "no traversal");
                Check(ServerDirectory.Resolve("", data).Root == null, "no parent guessing");

                settings.BannersJsonPath = "standalone-file.json";
                form.NavigateTo<PageSettings>();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var input = ServerPreference<TextBox>("ServerFolder");
                input.Text = "\"" + root + "\"";
                ServerPreference<Button>("ApplyServerFolder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(settings.ServerFolder == root && ServerDirectory.Current.Banners == banners, "set from settings");
                input.Text = Path.Combine(root, "invalid");
                ServerPreference<Button>("ApplyServerFolder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(settings.ServerFolder == root, "invalid selection keeps last valid root");

                async Task Editor(UserControl tool, Func<bool> loaded)
                {
                    var window = new StudioWindow(this, "Fixture", OnlineIcons.BundledThumbnail(HomeIcon(null, "Wish")), tool)
                    {
                        WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000,
                        ShowInTaskbar = false, ShowActivated = false
                    };
                    try
                    {
                        window.Show();
                        for (int i = 0; i < 150 && !loaded(); i++) await Task.Delay(25);
                        Check(loaded(), tool.GetType().Name);
                        Check(window.LocateFile.Visibility == Visibility.Visible &&
                            window.FileNotice.Visibility == Visibility.Collapsed, "file location and no warning");
                        if (tool is not TextStudio) Check(window.FileMore.Visibility == Visibility.Visible, "file menu");
                    }
                    finally { window.Close(); }
                }
                var wish = new GachaStudio();
                await Editor(wish, () => wish.FilePath.Text == banners);
                var shop = new ShopStudio();
                await Editor(shop, () => shop.Status.Text.Contains(data));
                var drop = new DropStudio();
                await Editor(drop, () => drop.IsEnabled && drop.PathLabel.ToolTip as string == Path.Combine(data, "Drop.json"));
                var activity = new ActivityStudio();
                await Editor(activity, () => activity.FileLabel.ToolTip as string == Path.Combine(data, "ActivityConfig.json"));
                var text = new TextStudio();
                await Editor(text, () => text.DirectoryLabel.Text == resources);
                Check(settings.BannersJsonPath == "standalone-file.json", "do not rewrite previous standalone file");
                ServerPreference<Button>("ServerAuto").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(settings.ServerFolder == "" && location.Banners == banners, "reset and stable snapshot");
            }
            finally
            {
                settings.ServerFolder = saved;
                settings.BannersJsonPath = previous;
                settings.TextMapFileName = language;
                form.NavigateTo<PageHome>();
                Directory.Delete(bundle, true);
            }
        }
    }
}
