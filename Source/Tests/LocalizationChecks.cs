// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using GrasscutterTools.Localization;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunLocalizationChecks()
        {
            static void Check(bool valid, string name)
            {
                if (!valid) throw new InvalidOperationException("Localization " + name);
            }

            foreach (var (system, expected) in new[] { ("en-GB", "en-US"), ("ru-BY", "ru-RU"),
                ("zh-HK", "zh-TW"), ("zh-SG", "zh-CN"), ("ja-JP", "en-US") })
                Check(LocalizationService.Resolve("", CultureInfo.GetCultureInfo(system)).Name == expected, system);
            Check(LocalizationService.Resolve("zh-TW", CultureInfo.GetCultureInfo("en-US")).Name == "zh-TW", "explicit choice");

            var save = new[] { "保存", "儲存", "Save", "Сохранить" };
            var format = CultureInfo.CurrentCulture;
            form.NavigateTo<PageOpenCommand>();
            const string address = "http://127.0.0.1:55501";
            connections.Address.Text = address;
            connections.PlayerId.Text = "45678";
            form.NavigateTo<PageSettings>();
            var oldCommand = form.CommandText;
            var queue = form.CommandQueue.ToArray();
            form.CommandText = "/tp 1.25 10 -2.5";
            var bounds = form.Bounds;
            using var library = new CommandLibrary((PageCustomCommands)form.Pages[nameof(PageCustomCommands)], form);
            var button = (Button)library.FindName("Save");
            var combo = (System.Windows.Forms.ComboBox)form.Home.Controls.Find("CmbLanguage", true).Single();
            Check(combo.SelectedIndex == LocalizationService.SelectedIndex, "initial selector");

            foreach (int index in new[] { 2, 3, 1, 0 })
            {
                var previousShell = (Workbench)form.Controls.OfType<System.Windows.Forms.Integration.ElementHost>().Single().Child;
                var previousHome = previousShell.links[form.Home];
                form.ChangeLanguage(index);
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                string language = MultiLanguage.Languages[index];
                Check(CultureInfo.CurrentUICulture.Name == language && Settings.Default.DefaultLanguage == language, "selection " + language);
                Check(CultureInfo.CurrentCulture.Equals(format), "number format unchanged");
                Check(combo.SelectedIndex == index, "classic selector " + language);
                Check(UiText.Common.Save == save[index], "resource " + language);
                Check(Equals(button.Content, save[index]), "live XAML binding " + language);
                var ambient = CultureInfo.CurrentUICulture;
                try
                {
                    // A binding callback queued before the switch sees a stale thread culture.
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(index == 0 ? "en-US" : "zh-CN");
                    Check(UiText.Common.Save == save[index], "deferred value " + language);
                    Check(form.Pages[nameof(PageLandmarks)].Text == UiText.Travel.Landmarks, "landmark title " + language);
                }
                finally { CultureInfo.CurrentUICulture = ambient; }
                form.NavigateTo<PageCustomCommands>();
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                var active = (Workbench)form.Controls.OfType<System.Windows.Forms.Integration.ElementHost>().Single().Child;
                Check(previousShell.links[form.Home] == previousHome && active.links[form.Home] != previousHome,
                    "rebuild only the new navigation " + language);
                var landmarks = form.Pages[nameof(PageLandmarks)];
                Check(active.links[landmarks].ToolTip as string == UiText.Travel.Landmarks,
                    "translated WPF navigation " + language);
                var commands = (CommandLibrary)active.EditorSlot.Content;
                Check(((Button)commands.FindName("Create")).Content.ToString().Contains(UiText.Commands.NewCommand),
                    "command editor binding " + language);
                form.NavigateTo<PageSettings>();
                Check(form.Bounds == bounds, $"window {language}: expected {bounds}, got {form.Bounds}");
                Check(form.CommandQueue.SequenceEqual(queue), "queue " + language);
                Check(form.CommandText == "/tp 1.25 10 -2.5", "draft " + language);
                var shell = (Workbench)form.Controls.OfType<System.Windows.Forms.Integration.ElementHost>().Single().Child;
                Check(shell.connections.Address.Text == address && shell.connections.PlayerId.Text == "45678",
                    "connection draft " + language);
                Check(shell.current is PageSettings && shell.Language.IetfLanguageTag.Equals(language, StringComparison.OrdinalIgnoreCase),
                    "active page and WPF culture " + language);
            }
            // Simulate a stopped batch without a server. The WPF control itself
            // must not keep the receipt, replay warning, or HTTP dialect alive.
            var remote = (PageOpenCommand)form.Pages[nameof(PageOpenCommand)];
            var previous = Common.OC;
            var oldProfile = previous?.CanInvoke == true ? remote.CurrentProfile() : null;
            var oldToken = Settings.Default.TokenCache;
            var oldInclude = Settings.Default.IsIncludeUID;
            var oldUid = Settings.Default.Uid;
            var api = new OpenCommand.OpenCommandAPI(address, "fixture");
            try
            {
                remote.UseModernProfile(new ServerProfile { Address = address, Family = ServerFamily.LunaGC,
                    Console = true, Secret = "fixture" }, api);
                const string input = "/first | /second | /third";
                form.CommandText = input;
                form.BindPreview(input, CommandOrigin.Bind(api));
                var active = (Workbench)form.Controls.OfType<System.Windows.Forms.Integration.ElementHost>().Single().Child;
                active.DockBar.BeginReceipts(new[] { "/first", "/second", "/third" }, api, input);
                active.DockBar.ReportAction(1, 3, "/first", "fixture");
                active.DockBar.BatchStopped(1, 3, false);
                form.ChangeLayout(false);
                form.SelectPage(form.Home);
                form.ChangeLanguage(2);
                Check(combo.SelectedIndex == 2 && UiText.Common.Save == "Save", "classic language");
                Check(form.CommandText == input && form.Receipts.RepeatWarning(input) != null &&
                    form.Receipts.Unsent?.Commands.SequenceEqual(new[] { "/second", "/third" }) == true,
                    "classic layout retains replay protection and the exact unsent requests");
                form.ChangeLanguage(0);
                form.ChangeLayout(true);
                Check(combo.SelectedIndex == 0 && UiText.Common.Save == "保存", "back to WPF");
                var restored = (Workbench)form.Controls.OfType<System.Windows.Forms.Integration.ElementHost>().Single().Child;
                Check(restored.Family == ServerFamily.LunaGC && restored.CurrentSession == api,
                    "return to an existing LunaGC session before opening the connection page");
                restored.DockBar.ShowLog();
                Check(restored.DockBar.RepeatsInterruptedBatch && restored.DockBar.Results.Items.Count == 3 &&
                    restored.DockBar.PrepareUnsent.IsEnabled, "restored receipt and recovery");
                restored.DockBar.PrepareUnsent.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
                Check(form.CommandText == "/second | /third" && form.Receipts.PreparedCommands(form.CommandText)?.Length == 2,
                    "restored preview excludes the sent request");
                api.Token = "replacement";
                api.RestorePlayerSession();
                Check(restored.Family == ServerFamily.Grasscutter && form.Receipts.StaleRecovery(form.CommandText, api),
                    "different login cannot inherit the previous dialect or replay a prepared remainder");

                Settings.Default.IsIncludeUID = true;
                Settings.Default.Uid = 67890;
                remote.UseModernProfile(new ServerProfile { Address = address, Uid = 12345, Secret = "fixture" }, api);
                form.ChangeLayout(false);
                form.Home.SetCommand("/give", "201 x1");
                Check(form.CommandText == "/give 201 x1" && form.PreviewOrigin?.Matches(api) == true,
                    "classic commands follow the signed-in player, not a saved console UID");
                remote.UseModernProfile(null, null);
                form.Home.SetCommandBatch(new[] { "/give 201 x1", "/give 202 x1 @12345" });
                Check(form.CommandText == "/give 201 x1 @67890 | /give 202 x1 @12345",
                    "classic offline generation appends the saved UID only when absent");
                form.ChangeLayout(true);
                Check(form.PreviewOrigin?.Matches(api) == false, "offline target survives the switch to WPF");
            }
            finally
            {
                Settings.Default.IsIncludeUID = oldInclude;
                Settings.Default.Uid = oldUid;
                remote.UseModernProfile(oldProfile, oldProfile != null ? previous : null);
                Common.OC = previous;
                Settings.Default.TokenCache = oldToken;
                form.CommandText = oldCommand;
            }
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        }
    }
}
