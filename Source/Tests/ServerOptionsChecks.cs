// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;
using Newtonsoft.Json.Linq;
using static GrasscutterTools.Core.Storage.ServerConfiguration;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal const string ExampleServer = @"{
    ""account"": {""autoCreate"":false},
    ""unknown"": { ""amount"": 1.234567890123456789, ""value"": ""opaque"" },
    ""server"": {
        ""http"": { ""bindPort"":8088 },
        ""game"": {
            ""gameOptions"": { ""staminaUsage"":true, ""energyUsage"":true,
              ""resinOptions"": {""cap"":160, ""rechargeTime"":480, ""resinUsage"":false} },
            ""joinOptions"": {""welcomeMessage"":""Welcome!"",
              ""welcomeMail"":{""title"":""Hello"", ""sender"":""Admin"", ""content"":""Welcome!"",
                ""items"":[{""itemId"":201,""itemCount"":10,""extra"":1}]}},
            ""serverAccount"": {""avatarId"":10000007,""nickName"":""Server"",""signature"":""Welcome""}
        }
    }
}";

        internal async Task RunServerOptionsChecks()
        {
            static void Check(bool ok, string step)
            {
                if (!ok) throw new InvalidOperationException("Server options · " + step);
            }
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "GcTools-options-" + Guid.NewGuid())).FullName;
            string saved = Properties.Settings.Default.ServerFolder;
            try
            {
                string file = Path.Combine(root, "config.json");
                string original = ExampleServer.Replace("\r\n", "\n").Replace("\n", "\r\n");
                File.WriteAllText(file, original, new UTF8Encoding(true));
                var bytes = File.ReadAllBytes(file);
                var document = new ServerConfiguration(file);
                Check(document.Supported && !document.Dirty && document.Render() == original, "round trip");
                document[Options + "staminaUsage"] = false;
                document[Join + "welcomeMessage"] = "旅行者 \"test\"\n!";
                document[Options + "resinOptions.cap"] = 250;
                var items = (JArray)document[Attachments];
                items[0]["itemCount"] = 20;
                items.Add(new JObject { ["itemId"] = 202, ["itemCount"] = 500, ["itemLevel"] = 1 });
                document[Attachments] = items;
                document.Save();
                var after = new ServerConfiguration(file);
                var modified = File.ReadAllBytes(file);
                Check((int)after[Attachments][0]["extra"] == 1 && (int)after[Attachments][0]["itemCount"] == 20 &&
                    (int)after[Options + "resinOptions.cap"] == 250 && !(bool)after[Options + "staminaUsage"] &&
                    File.ReadAllText(file).Contains("1.234567890123456789") && modified.Take(3).SequenceEqual(bytes.Take(3)) &&
                    File.ReadAllBytes(file + ".bak").SequenceEqual(bytes), "selective settings, attachments and backup");
                try { document.Save(); throw new Exception("stale write"); } catch (IOException) { }
                try { after[Options + "resinOptions.cap"] = 0; throw new Exception("zero cap"); } catch (InvalidDataException) { }
                try { after["unknown.value"] = "changed"; throw new Exception("unknown field"); } catch (InvalidDataException) { }
                after.Restore();
                Check(File.ReadAllBytes(file).SequenceEqual(bytes) && File.ReadAllBytes(file + ".bak").SequenceEqual(modified),
                    "restore swaps files");
                File.WriteAllText(file + ".bak", "{}");
                try { new ServerConfiguration(file).Restore(); throw new Exception("bad backup"); } catch (InvalidDataException) { }
                Check(File.ReadAllBytes(file).SequenceEqual(bytes), "invalid backup preserves original");
                string tools = Directory.CreateDirectory(Path.Combine(root, "GM工具")).FullName;
                var folder = ServerDirectory.Resolve("", tools);
                Check(folder.Root == root && ServerDirectory.Select(file).Root == root &&
                    ServerDirectory.Resolve(Path.Combine(root, "gone"), tools).Suggestion == root, "pack relocation");
                Directory.CreateDirectory(folder.Data);
                foreach (string name in new[] { "Banners.json", "Shop.json", "Drop.json", "ActivityConfig.json" })
                    File.WriteAllText(Path.Combine(folder.Data, name), "[]");
                var gc = new OperationTarget(ServerFamily.Grasscutter, 0, 1234);
                var asta = new OperationTarget(ServerFamily.AstaPS, 0, 1234);
                Check(GameOperation.Reload(gc, folder, folder.LegacyDrops) == "/reload" &&
                    GameOperation.Reload(gc, folder, folder.Banners) == "/reload" &&
                    GameOperation.Reload(asta, folder, folder.Shop) == "/reload shop" &&
                    GameOperation.Reload(asta, folder, folder.Banners) == null &&
                    GameOperation.Reload(gc, folder, folder.Activity) == null &&
                    GameOperation.Reload(new OperationTarget(ServerFamily.Grasscutter, 1234), folder, folder.Shop) == null &&
                    GameOperation.Reload(new OperationTarget(ServerFamily.LunaGC, 0), folder, folder.Shop) == null &&
                    GameOperation.Reload(gc, folder, file) == null, "server-wide commands and exclusions");

                Properties.Settings.Default.ServerFolder = root;
                form.NavigateTo<PageHome>();
                RefreshLocalCard();
                for (int i = 0; i < 100 && homeCheck != null; i++) await Task.Delay(20);
                Check(LocalCard.IsVisible && homePlan?.CanInstall == true && !Directory.Exists(Path.Combine(root, "plugins")),
                    "home discovers without installing");
                form.NavigateTo<PageSettings>();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(!LocalCard.IsVisible && ServerPreference<Button>("ConfigureServer").IsVisible, "settings action");
                await ReviewOptions(file, null);
                var window = new ServerOptionsWindow(this, new ServerConfiguration(file))
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000, ShowInTaskbar = false
                };
                static System.Collections.Generic.IEnumerable<DependencyObject> Children(DependencyObject parent)
                {
                    yield return parent;
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                        foreach (var child in Children(VisualTreeHelper.GetChild(parent, i))) yield return child;
                }
                window.ContentRendered += (_, _) =>
                {
                    var fields = Children(window).OfType<TextBox>().ToArray();
                    var cap = fields.Single(x => AutomationProperties.GetAutomationId(x) == Options + "resinOptions.cap");
                    cap.Text = "190";
                    Children(window).OfType<Button>().Single(x => AutomationProperties.GetAutomationId(x) == "SaveServerSettings")
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
                Check(window.ShowDialog() == true && (int)new ServerConfiguration(file)[Options + "resinOptions.cap"] == 190,
                    "save through settings controls");
            }
            finally
            {
                Properties.Settings.Default.ServerFolder = saved;
                form.NavigateTo<PageHome>();
                Directory.Delete(root, true);
            }
        }

        internal async Task ReviewOptions(string file, Action<FrameworkElement> capture)
        {
            var options = new ServerOptionsWindow(this, new ServerConfiguration(file))
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000,
                ShowInTaskbar = false, ShowActivated = false
            };
            try
            {
                options.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                options.UpdateLayout();
                capture?.Invoke((FrameworkElement)options.Content);
            }
            finally { options.Close(); }
        }
    }
}
