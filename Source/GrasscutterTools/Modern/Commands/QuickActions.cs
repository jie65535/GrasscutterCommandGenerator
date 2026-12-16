// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Configuration;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Servers;

namespace GrasscutterTools.Properties
{
    internal sealed partial class Settings
    {
        [UserScopedSetting, DefaultSettingValue("False")]
        public bool QuickActions
        {
            get => (bool)this[nameof(QuickActions)];
            set => this[nameof(QuickActions)] = value;
        }
    }
}

namespace GrasscutterTools.Modern
{
    internal static class QuickInput
    {
        // Keep a press and release, or the two clicks of a double-click, on the same player.
        internal static Action Capture(Workbench owner, Action apply)
        {
            if (owner == null) return apply;
            var login = CommandOrigin.Bind(owner.CurrentSession);
            var automatic = owner.AutoExecute;
            OperationTarget Target() => owner.IsShen ? new OperationTarget(owner.Family, owner.ShenUid) :
                Forms.FormMain.OpenCommandTarget(owner.Family);
            var target = Target();
            return () =>
            {
                var current = Target();
                if (automatic == owner.AutoExecute && target.Family == current.Family && target.PlayerUid == current.PlayerUid &&
                    target.ConsoleUid == current.ConsoleUid && (login?.Matches(owner.CurrentSession) ?? owner.CurrentSession == null))
                    apply();
            };
        }

        internal static void Bind(Button button, Workbench owner, Action apply)
        {
            Action pending = null;
            button.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount > 1) e.Handled = true;
                else pending = Capture(owner, apply);
            };
            button.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Space or Key.Enter)) return;
                if (e.IsRepeat) e.Handled = true;
                else pending = Capture(owner, apply);
            };
            button.Click += (_, _) =>
            {
                var run = pending ?? apply;
                pending = null;
                if (button.IsEnabled) run();
            };
        }
    }

    internal partial class Workbench
    {
        internal bool AutoExecute => form.AutoExecute;

        // Explicit button and row gestures only. A changed selection or field
        // must never opt a page into immediate execution.
        internal void QuickAction(Action prepare) => form.QuickAction(prepare);

        internal void SetQuickActions(bool enabled)
        {
            Properties.Settings.Default.QuickActions = enabled;
            RefreshCatalogQuickHint();
            RefreshLoadoutTarget();
            DockBar.ResetStatus();
        }
    }
}
