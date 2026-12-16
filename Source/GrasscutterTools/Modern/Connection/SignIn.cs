// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private string previousTitle;

        // Keep the current editor, scroll position and filters alive while signing in.
        // The user's next click must explicitly execute the operation.
        internal void RequestSignIn()
        {
            if (OnConnectionPage) return;
            var remote = (PageOpenCommand)form.Pages[nameof(PageOpenCommand)];
            connections ??= new ConnectionCenter(remote, RefreshConnection, SceneBrush(Scene));
            if (connections.InTool) connections.CloseTool();
            if (EditorSlot.Content == connections)
            {
                EditorSlot.Content = null;
                suspendedPage = null;
                suspendedFocus = null;
            }
            previousTitle = Title.Text;
            Title.Text = ConnectionCenter.Caption;
            Back.Visibility = Visibility.Visible;
            Pin.Visibility = DockBar.Visibility = Visibility.Collapsed;
            PageArea.Visibility = Visibility.Hidden;
            SignInHost.Content = connections;
            SignIn.Visibility = Visibility.Visible;
            ServerHint.Visibility = Visibility.Collapsed;
            RefreshConnection();
            Motion.Enter(SignIn);
            connections.Address.Focus();
        }

        private void RefreshHeldAction()
        {
            bool ready = CurrentSession != null;
            string label = ready
                ? UiText.Connection.ConnectedNothingSent
                : UiText.Connection.ActionKeptReviewAfterSignIn;
            string details = DockBar.ActionText.Text;
            HeldAction.ToolTip = HeldAction.Text = string.IsNullOrWhiteSpace(details) ? label : label + "  ·  " + details;
            ReviewAfterConnect.Content = ready
                ? UiText.Connection.Review
                : UiText.Connection.Back;
        }

        private bool DismissSignIn()
        {
            if (SignIn.Visibility != Visibility.Visible) return false;
            SignIn.Visibility = Visibility.Collapsed;
            SignInHost.Content = null;
            Title.Text = previousTitle;
            PageArea.Visibility = Visibility.Visible;
            UpdateServerHint();
            DockBar.Visibility = Connection.Visibility = Visibility.Visible;
            Back.Visibility = VisibleIf(current == null || visits.Count > 1);
            Pin.Visibility = VisibleIf(current != null && current != form.Home && visiblePages.Contains(current));
            Motion.Enter(PageArea, -5);
            if (CurrentSession != null) Motion.Glint(DockBar.Run);
            return true;
        }
    }
}
