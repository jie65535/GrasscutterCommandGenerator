// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunManagementChecks()
        {
            static void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Management " + message);
            }
            static IEnumerable<DependencyObject> Walk(DependencyObject root)
            {
                yield return root;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
                    foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var drafts = new List<string>();
            using var page = new PageManagement
            {
                SetCommand = (command, _) => drafts.Add(command.Trim()),
                RunCommands = _ => throw new InvalidOperationException("No live management actions in tests")
            };
            page.CreateControl();
            page.OnLoad();
            using var projection = new PageEditor(page);
            using var overlay = AddTestOverlay(projection.View);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            T Field<T>(string id) where T : FrameworkElement => Walk(projection.View).OfType<T>()
                .Single(c => AutomationProperties.GetAutomationId(c) == id);
            var player = Field<FrameworkElement>("NUDPermUID");
            var permission = Field<FrameworkElement>("CmbPerm");
            var list = Field<Button>("BtnPermList");
            var clear = Field<Button>("BtnPermClear");
            var grant = Field<Button>("BtnPermAdd");
            var revoke = Field<Button>("BtmPermRemove");
            Check(AutomationProperties.GetLabeledBy(player) != null && AutomationProperties.GetLabeledBy(permission) != null,
                "permission fields have visible labels");
            Check(clear.TranslatePoint(new Point(), projection.View).Y < list.TranslatePoint(new Point(), projection.View).Y &&
                list.IsEnabled && clear.IsEnabled && !grant.IsEnabled && !revoke.IsEnabled,
                "clear is separated from lookup and changes require a permission");
            var creation = Field<TextBox>("TxtAccountUserName");
            var deletion = Field<TextBox>("DeleteAccountName");
            var create = Field<Button>("BtnCreateAccount");
            var remove = Field<Button>("BtnDeleteAccount");
            var specify = Field<CheckBox>("ChkAccountSetUid");
            var uid = Field<FrameworkElement>("NUDAccountUid");
            Check(!create.IsEnabled && !uid.IsVisible && !remove.IsVisible, "no example account as target");
            creation.Text = "new-player";
            specify.IsChecked = true;
            Check(uid.IsVisible && create.IsEnabled, "explicit UID for creation");
            Click(create);
            Field<RadioButton>("DeleteAccountMode").IsChecked = true;
            Check(!uid.IsVisible && !creation.IsVisible && deletion.Text == "" && !remove.IsEnabled &&
                drafts.Single() == "/account create new-player 10001", "deletion requires a separate name");
            deletion.Text = "old-player";
            Click(remove);
            Check(drafts.Last() == "/account delete old-player", "no creation UID on delete");

            var day = Field<DatePicker>("DTPBanEndTime");
            var time = Field<TextBox>("BanTime");
            var reason = Field<TextBox>("TxtBanReason");
            var ban = Field<Button>("BtnBan");
            var restore = Field<Button>("BtnUnban");
            Check(!ban.IsEnabled && !restore.IsVisible, "expired designer date never prepares a ban");
            day.SelectedDate = DateTime.Today.AddDays(2);
            reason.Text = "test reason";
            time.Text = "12:15:00";
            Check(ban.IsEnabled && AutomationProperties.GetLabeledBy(reason) != null, "valid date and labeled reason");
            Click(ban);
            Check(drafts.Last().StartsWith("/ban @10001 ") && drafts.Last().EndsWith("test-reason"), "ban draft");
            time.Text = "99:00:00";
            Check(!ban.IsEnabled, "invalid time cannot reuse prior values");
            Field<RadioButton>("UnbanMode").IsChecked = true;
            Check(!day.IsVisible && !time.IsVisible && !reason.IsVisible && restore.IsVisible && restore.IsEnabled,
                "unban requires only the player");
            Click(restore);
            Check(drafts.Count == 4 && drafts.Last() == "/unban @10001", "only explicit actions prepare drafts");
            Console.WriteLine("Management action checks passed");
        }
    }
}
