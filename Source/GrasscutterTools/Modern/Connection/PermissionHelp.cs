// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using GrasscutterTools.OpenCommand;

namespace GrasscutterTools.Modern
{
    internal partial class CommandDock
    {
        internal static string PermissionDenied => UiText.Connection.PermissionDenied;
        private static string ExplainPermission => UiText.Connection.HowToGrantAccess;
        private WeakReference<OpenCommandAPI> permissionSession;
        private uint permissionUid;
        private bool SamePermissionSession => permissionSession != null && permissionSession.TryGetTarget(out var api)
            && api == form.CurrentSession && api.CanInvoke && permissionUid == api.PlayerUid && Receipts.Session?.Matches(api) == true;

        private void ClearPermissionHelp()
        {
            if (permissionSession == null) return;
            permissionSession = null;
            permissionUid = 0;
            GrantText.Text = "";
            ReopenPermission.Visibility = Visibility.Collapsed;
            if (active == Panel.Permission) Show(Panel.None);
        }

        private static string PermissionReceipt(int index, int total) =>
            total == 1 ? PermissionDenied : PermissionDenied + "  ·  " +
                UiText.Connection.RequestDeclinedUnsent(index, total - index);

        internal void PermissionStopped(int index, int total, string command, OpenCommandAPI api)
        {
            EndWait();
            canStop = false;
            if (total > 1) Receipts.Interrupted(form.MergedQueueText, false);
            receipt = PermissionReceipt(index, total);
            if (api != form.CurrentSession || !api.CanInvoke || Receipts.Session?.Matches(api) != true)
            {
                ShowLog();
                Notify(ChangedConnection);
                return;
            }
            ConfigurePermissionHelp(total, command, api);
            Show(Panel.Permission);
        }

        private void ConfigurePermissionHelp(int total, string command, OpenCommandAPI api)
        {
            permissionSession = new WeakReference<OpenCommandAPI>(api);
            permissionUid = api.PlayerUid;
            var node = permissionUid > 0 ? PermissionReply.ForSelf(command) : null;
            bool known = node != null;
            PermissionTitle.Text = node switch
            {
                "player.give" => UiText.Connection.GivingItemsOrCharactersRequiresPermission,
                "player.teleport" => UiText.Connection.TeleportingRequiresPermission,
                _ => UiText.Connection.YourAccountLacksPermissionForThisAction
            };
            var account = permissionUid == 0 ? "" : $"UID {permissionUid}   ·   ";
            PermissionHint.Text = account + (total > 1 ? receipt :
                UiText.Connection.ConnectedNoNeedToSignInAgain);
            PermissionLog.Content = UiText.Connection.ViewReply;
            ReopenPermission.Content = known ? ExplainPermission : PermissionDenied;
            TogglePermission.Visibility = VisibleIf(known);
            TogglePermission.Content = ExplainPermission;
            GrantText.Text = known ? $"permission add @{permissionUid} {node}" : "";
            ConsoleSample.Visibility = VisibleIf(known);
            CopyGrant.Content = UiText.Connection.CopyCommand;
            PermissionFind.Text = known
                ? UiText.Connection.FindConsole
                : UiText.Connection.TheMissingPermissionIsUnclearCheckThe;
            PermissionFinish.Visibility = VisibleIf(known);
            PermissionFinish.Text = UiText.Connection.RunPermissionCommand;
            PermissionOwner.Text = UiText.Connection.OnSomeoneElseSServerTellThe;
            PermissionSteps.Visibility = VisibleIf(!known);
            PermissionSteps.ScrollToTop();
        }

        private void ExpandPermission(object sender, RoutedEventArgs e)
        {
            bool expand = PermissionSteps.Visibility != Visibility.Visible;
            TogglePermission.Content = expand ? UiText.Common.Collapse : ExplainPermission;
            PermissionSteps.Visibility = VisibleIf(expand);
            if (expand)
            {
                PermissionSteps.ScrollToTop();
                Motion.Enter(PermissionSteps, 4);
            }
        }

        private void ReopenPermissionHelp(object sender, RoutedEventArgs e)
        {
            if (!SamePermissionSession) { ClearPermissionHelp(); return; }
            Show(Panel.Permission);
            if (PermissionSteps.Visibility != Visibility.Visible) ExpandPermission(sender, e);
        }

        private void OpenPermissionLog(object sender, RoutedEventArgs e) => ShowLog();
        private void DismissPermission(object sender, RoutedEventArgs e) => Show(Panel.None);

        private void CopyPermission(object sender, RoutedEventArgs e)
        {
            if (!SamePermissionSession || string.IsNullOrEmpty(GrantText.Text)) { ClearPermissionHelp(); return; }
            try
            {
                Clipboard.SetText(GrantText.Text);
                CopyGrant.Content = labels.Copied;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Notify(UiText.Connection.ClipboardBusyTryAgain);
            }
        }
    }
}
