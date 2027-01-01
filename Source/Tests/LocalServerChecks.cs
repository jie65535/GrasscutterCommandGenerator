// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Pages;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunLocalServerChecks()
        {
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "GcTools-local-" + Guid.NewGuid())).FullName;
            var previous = Properties.Settings.Default.ServerFolder;
            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            try
            {
                var port = ((IPEndPoint)server.LocalEndpoint).Port;
                PluginGuide.CheckLocalFiles(root, port);
                form.NavigateTo<PageOpenCommand>();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var center = (ConnectionCenter)EditorSlot.Content;
                center.ServerType.SelectedIndex = 0;
                if (center.ChooseLocal.IsVisible) center.OpenGuide();
                var guide = center.Local;
                if (guide == null || !guide.SelectRoot.IsVisible || !guide.Intro.Text.Contains("Grasscutter") ||
                    !guide.Intro.Text.Contains("Open-Shen") || center.Address.IsVisible || !center.ChooseManual.IsVisible)
                    throw new Exception("Local first run and folder examples");
                center.ChooseManual.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                center.Address.Text = "https://example.invalid";
                string pack = Directory.CreateDirectory(Path.Combine(root, "Pack")).FullName;
                foreach (string name in new[] { "Open-Shen", "Second" })
                {
                    string path = Directory.CreateDirectory(Path.Combine(pack, name)).FullName;
                    File.WriteAllText(Path.Combine(path, "open-shen.toml"), "[server]\n");
                }
                await center.SelectFolder(pack);
                if (!center.LocalSlot.IsVisible || center.Address.IsVisible || guide.Choices.Children.Count != 2 ||
                    center.Address.Text != "https://example.invalid" || server.Pending())
                    throw new Exception("Dropping a bundle preserves the manual draft and asks which server to use");
                ((Button)guide.Choices.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 100 && !guide.Body.IsEnabled; i++) await Task.Delay(20);
                if (!guide.ConfigureLocal.IsVisible || guide.LocalLogin.IsVisible || guide.Choices.Children.Count != 0 ||
                    File.ReadAllText(Path.Combine(pack, "Open-Shen", "open-shen.toml")) != "[server]\n")
                    throw new Exception("Open-Shen requires explicit confirmation before setup");
                var toml = Path.Combine(pack, "Open-Shen", "open-shen.toml");
                File.AppendAllText(toml, $"[admin]\nlisten = \"127.0.0.1:{port}\"\n[[admin.tokens]]\ntoken = \"fixture-only\"\n");
                await center.SelectFolder(toml);
                for (int i = 0; i < 100 && !server.Pending(); i++) await Task.Delay(20);
                if (!server.Pending() || !guide.Target.IsVisible || !guide.LocalLogin.IsVisible || center.KeyBox.IsVisible ||
                    center.Address.IsVisible || guide.ConfigureLocal.IsVisible || guide.Options.IsExpanded)
                    throw new Exception("Local Open-Shen only asks for the UID");
                using (var portCheck = await server.AcceptTcpClientAsync())
                {
                    var received = portCheck.GetStream().ReadAsync(new byte[1], 0, 1);
                    if (await Task.WhenAny(received, Task.Delay(2000)) != received || await received != 0)
                        throw new Exception("Open-Shen probe sent data or kept the connection open");
                }
                guide.LocalLogin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!guide.InstallStatus.Text.Contains("UID") || center.Connecting || server.Pending())
                    throw new Exception("No login without a target UID");
                guide.Target.Text = "100000001";
                string secret = (string)JObject.Parse(File.ReadAllText(Path.Combine(root, "plugins", "opencommand-plugin", "config.json")))["consoleToken"];
                var first = ReplyOnce(server, 200, "ping", "", "1.8.0", "AstaPS");
                await center.SelectFolder(Path.Combine(root, "config.json"));
                await first;
                for (int i = 0; i < 80 && !guide.Reachable.Text.Contains("AstaPS"); i++) await Task.Delay(20);
                if (!guide.Reachable.Text.Contains("AstaPS") || !guide.LocalLogin.IsVisible ||
                    guide.Instruction.Text.Contains(secret) || guide.Target.Text != "" || server.Pending())
                    throw new Exception("Local detection should use only anonymous ping");
                var probe = ReplyOnce(server, 200, "ping", "", "1.8.0", "AstaPS");
                var verify = ReplyOnce(server, 200, "verify", secret);
                guide.LocalLogin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await probe;
                await verify;
                for (int i = 0; i < 80 && !center.Connected; i++) await Task.Delay(20);
                if (!center.Connected || !center.Active.Console || center.Active.Family != ServerFamily.AstaPS ||
                    new ServerVault().Accounts.First().LocalRoot != root || server.Pending())
                    throw new Exception("Local console login");
                string shop = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "data")).FullName, "Shop.json");
                File.WriteAllText(shop, "[]");
                if (LocalReload(root, shop).command != "/reload shop" || OtherLocalServer(root) != null ||
                    OtherLocalServer(Path.Combine(root, "other")) != root || LocalReload(Path.Combine(root, "other"), shop).api != null)
                    throw new Exception("Local reload eligibility");
                var reload = LocalReload(root, shop);
                var sent = ReplyOnce(server, 200, "command", secret, "Reloaded: shop");
                if (await StudioWindow.SendReload(reload.api, reload.command) != "Reloaded: shop" ||
                    await sent != "reload shop" || server.Pending()) throw new Exception("Single server-wide shop reload");
                center.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (LocalReload(root, shop).api != null) throw new Exception("Detached local reload");
                center.Address.Text = "https://example.invalid";
                if (center.KeyBox.Password.Length != 0) throw new Exception("Changed host must detach local secret");
                if (!center.LastCard.IsVisible || !center.Reconnect.IsVisible || center.Address.IsVisible || server.Pending())
                    throw new Exception("Remembered server with explicit reconnect");
                var check = ReplyOnce(server, 200, "ping", "", "1.8.0", "AstaPS");
                center.ChooseLocal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var reopened = center.Local;
                await check;
                for (int i = 0; i < 150 && !reopened.Body.IsEnabled; i++) await Task.Delay(20);
                if (!reopened.Body.IsEnabled || reopened.Folder.Text != root || !reopened.LocalLogin.IsVisible || server.Pending())
                    throw new Exception("Inspect the remembered directory without reconnecting");
                var homePing = ReplyOnce(server, 200, "ping", "", "1.8.0", "AstaPS");
                form.NavigateTo<PageHome>();
                await homePing;
                for (int i = 0; i < 100 && !homeReady; i++) await Task.Delay(20);
                if (!homeReady || !LocalState.Text.Contains("AstaPS") || server.Pending())
                    throw new Exception("Anonymous local home probe");
                var loginPing = ReplyOnce(server, 200, "ping", "", "1.8.0", "AstaPS");
                var loginVerify = ReplyOnce(server, 200, "verify", secret);
                LocalAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await loginPing;
                await loginVerify;
                for (int i = 0; i < 100 && !center.Connected; i++) await Task.Delay(20);
                if (!center.Connected || LocalCard.IsVisible || server.Pending()) throw new Exception("Home console login");
                center.Disconnect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Properties.Settings.Default.ServerFolder = previous;
                form.NavigateTo<PageHome>();
            }
            finally
            {
                Properties.Settings.Default.ServerFolder = previous;
                server.Stop();
                Directory.Delete(root, true);
            }
        }
    }

    internal partial class PluginGuide
    {
        internal static void CheckLocalFiles(string root, int port)
        {
            static void Check(bool ok, string step)
            {
                if (!ok) throw new InvalidOperationException("Local setup · " + step);
            }

            const string family = "Grasscutter";
            const string baseToml = "# 本地配置\r\n[server]\r\nregion = \"dev\"\r\n# [admin]\r\n# [[admin.tokens]]\r\n";
            string toml = Path.Combine(root, "open-shen.toml");
            File.WriteAllText(toml, baseToml);
            Inspection Read() => Inspect(family, root);
            var plan = Read();
            Check(plan.CanEnable && plan.IsShen && plan.Host == null, "inactive Open-Shen");
            File.AppendAllText(toml, "# changed");
            try { ApplySetup(family, plan); throw new Exception("stale TOML"); }
            catch (IOException) { }
            var original = File.ReadAllBytes(toml);
            var backup = ApplySetup(family, Read());
            Check(original.SequenceEqual(File.ReadAllBytes(backup)), "unchanged TOML backup");
            plan = Read();
            Check(plan.CanLogin && !plan.CanPrepare && plan.Host == "http://127.0.0.1:22400", "local admin endpoint");
            Check(File.ReadLines(toml).Single(line => line.StartsWith("permissions", StringComparison.Ordinal)) ==
                "permissions = \"*\"", "full permissions for new local admin token");
            var profile = LocalProfile(family, plan, 12345);
            Check(profile.Uid == 12345 && profile.Family == ServerFamily.OpenShen && profile.Secret.Length >= 32 &&
                !plan.PluginNote.Contains(profile.Secret) && File.ReadAllText(toml).StartsWith(baseToml), "Shen profile");
            var restricted = File.ReadAllText(toml).Replace("permissions = \"*\"", "permissions = \"admin.server.list\"");
            File.WriteAllText(toml, restricted);
            plan = Read();
            Check(plan.CanLogin && !plan.CanPrepare && LocalProfile(family, plan, 12345).Secret == profile.Secret &&
                File.ReadAllText(toml) == restricted, "preserve existing restricted token");
            File.AppendAllText(toml, "\n[[admin.tokens]]\nname = \"other\"\n");
            Check(!Read().CanLogin && !Read().CanPrepare, "multiple admin identities");
            File.WriteAllText(toml, baseToml + "[admin]\nlisten = \"0.0.0.0:22400\"\n");
            Check(!Read().CanLogin && !Read().CanPrepare && Read().Host == null, "external admin listener");
            File.WriteAllText(toml, baseToml + "[admin]\n[[admin.tokens]]\ntoken_env = \"PATH\"\n");
            Check(!Read().CanLogin && !Read().CanPrepare, "no arbitrary environment variable import");
            File.WriteAllText(toml, baseToml + "[\"admin\"]\n");
            Check(!Read().CanPrepare, "unknown TOML");
            File.Delete(toml);

            string config = Path.Combine(root, "config.json");
            string text = "{\"server\":{\"http\":{\"bindPort\":" + port + ",\"encryption\":{\"useEncryption\":false}}}}";
            File.WriteAllText(config, text);
            Check(Read().CanInstall, "missing plugin folder");
            ApplySetup(family, Read());
            plan = Read();
            var jar = plan.Installed;
            string tokenFile = ConsoleFile(plan);
            var settings = JObject.Parse(File.ReadAllText(tokenFile));
            Check(plan.CanLogin && plan.Version == BundledVersion && !plan.CanUpgrade && !plan.CanPrepare, "bundled plugin");
            Check((int)settings["codeExpirationTime_S"] == 60 && (int)settings["socketPort"] == 5746 &&
                ((string)settings["consoleToken"]).Length >= 32, "OC defaults ready before launch");
            var console = LocalProfile(family, plan, 0);
            Check(console.Console && console.Secret == (string)settings["consoleToken"], "import console token");
            File.WriteAllText(config, text.Replace("\"bindPort\"", "\"bindAddress\":\"203.0.113.1\",\"bindPort\""));
            try { LocalProfile(family, plan, 0); throw new Exception("stale endpoint"); }
            catch (IOException) { }
            Check(!Read().CanLogin && !Read().CanPrepare, "remote host");
            File.WriteAllText(config, text);
            File.Delete(jar);
            plan = Read();
            Check(plan.CanInstall && !plan.MissingConfig, "existing config without JAR");
            ApplySetup(family, plan);
            Check(LocalProfile(family, Read(), 0).Secret == console.Secret, "preserve pre-existing console token");
            File.Delete(jar);
            FixtureJar(jar, false);
            var oldJar = File.ReadAllBytes(jar);
            byte[] unchanged = File.ReadAllBytes(tokenFile);
            Check(Read().CanUpgrade, "upgrade offer");
            backup = ApplySetup(family, Read());
            Check(File.ReadAllBytes(backup).SequenceEqual(oldJar) && File.ReadAllBytes(tokenFile).SequenceEqual(unchanged)
                && Read().Version == BundledVersion, "backup and preserve old token");
            File.Delete(tokenFile);
            Check(Read().MissingConfig && !Read().CanLogin, "configuration only");
            plan = Read();
            File.WriteAllBytes(tokenFile, unchanged);
            try { ApplySetup(family, plan); throw new Exception("stale configuration"); }
            catch (IOException) { }
            Check(File.ReadAllBytes(tokenFile).SequenceEqual(unchanged), "new configuration never overwritten");
            File.Delete(tokenFile);
            ApplySetup(family, Read());
            Check(LocalProfile(family, Read(), 0).Secret != console.Secret && File.ReadAllText(config) == text, "new token only");
        }
    }
}
