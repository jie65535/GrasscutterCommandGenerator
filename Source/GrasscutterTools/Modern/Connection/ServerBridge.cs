// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GrasscutterTools.Modern;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Properties
{
    internal sealed partial class Settings
    {
        [System.Configuration.UserScopedSetting, System.Configuration.DefaultSettingValue("0")]
        public int LastHttpFamily
        {
            get => (int)this[nameof(LastHttpFamily)];
            set => this[nameof(LastHttpFamily)] = value;
        }
    }
}

namespace GrasscutterTools.Pages
{
    internal partial class PageOpenCommand
    {
        private OpenCommandAPI modernSession;
        private object modernLogin;
        private ServerProfile modernProfile;
        private bool modernOwnsSession;

        // The WPF connection card is created lazily. Keep the HTTP dialect tied
        // to the original login even when the card has been disposed.
        internal ServerFamily? ConnectedFamily => modernProfile?.UsesOpenCommand == true &&
            modernSession?.CanInvoke == true && Common.OC == modernSession && modernLogin == modernSession.Login
            ? modernProfile.Family : null;

        // Classic Servers.json contains player sessions. Keep it available to
        // both layouts without rewriting it or guessing a different target.
        private IEnumerable<ServerProfile> ClassicProfiles()
        {
            foreach (var record in ServerRecords)
            {
                if (record == null || record.Uid <= 0 || string.IsNullOrWhiteSpace(record.Token)) continue;
                string address;
                try { address = ServerProfile.Normalize(record.Host, false); }
                catch (FormatException) { continue; }
                yield return new ServerProfile
                {
                    Address = address, Uid = (uint)record.Uid, Secret = record.Token
                };
            }
        }

        internal IEnumerable<ServerProfile> RecentProfiles(IEnumerable<ServerProfile> accounts)
        {
            var recent = accounts.ToList();
            foreach (var profile in ClassicProfiles())
                if (!recent.Any(existing => existing.SameAccount(profile))) recent.Add(profile);
            return recent;
        }

        // A console login may exist only in the last-session cache, outside
        // Servers.json. Keep it in history before a later switch clears that cache.
        internal void KeepClassicLogin(ServerVault storage)
        {
            var api = Common.OC;
            if (api?.CanInvoke != true || api.Token != Settings.Default.TokenCache || api.Host != Settings.Default.Host?.Trim().TrimEnd('/')) return;
            var profile = CurrentProfile();
            profile.Address = ServerProfile.Normalize(profile.Address, false);
            var last = storage.Accounts.FirstOrDefault();
            if (last == null || !last.SameAccount(profile) || last.Secret != profile.Secret)
                storage.Store(profile);
        }

        internal ServerProfile CurrentProfile()
        {
            if (ConnectedFamily.HasValue)
                return modernProfile;
            var api = Common.OC;
            bool connected = api?.CanInvoke == true;
            return new ServerProfile
            {
                Family = api?.Dialect ?? ServerFamily.Grasscutter, Address = api?.Host ?? TxtHost.Text,
                Uid = connected ? api.PlayerUid : (uint)NUDRemotePlayerId.Value,
                Console = connected && api.PlayerUid == 0, Secret = api?.Token
            };
        }

        internal void UseModernProfile(ServerProfile profile, OpenCommandAPI api)
        {
            modernOwnsSession = true;
            modernProfile = profile;
            Common.OC = modernSession = api;
            // A modern account must never be copied to the plaintext classic cache.
            Settings.Default.TokenCache = "";
            if (api != null)
            {
                api.RestorePlayerIdentity(profile.Console ? 0 : profile.Uid);
                api.SelectedFamily = profile.Family;
                TxtHost.Text = api.Host;
                if (profile.Uid <= NUDRemotePlayerId.Maximum) NUDRemotePlayerId.Value = profile.Uid;
            }
            GrpRemoteCommand.Enabled = api != null;
            modernLogin = api?.Login;
            TxtToken.Clear();
        }

        internal IEnumerable<(string Label, Action Run)> Utilities()
        {
            yield return (ButtonOpenGOODImport.Text, () => ButtonOpenGOODImport_Click(ButtonOpenGOODImport, null));
            yield return (LnkGOODHelp.Text, () => LnkGOODHelp_LinkClicked(LnkGOODHelp, null));
            yield return (LnkInventoryKamera.Text, () => LnkInventoryKamera_LinkClicked(LnkInventoryKamera, null));
            yield return (LnkLinks.Text, () => LnkLinks_LinkClicked(LnkLinks, null));
            yield return (LnkOpenCommandLabel.Text, () => LnkOpenCommandLabel_LinkClicked(LnkOpenCommandLabel, null));
            yield return (LnkRCHelp.Text, () => LnkRCHelp_LinkClicked(LnkRCHelp, null));
        }
    }
}
