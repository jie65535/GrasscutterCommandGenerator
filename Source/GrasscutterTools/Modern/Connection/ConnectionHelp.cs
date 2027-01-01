// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GrasscutterTools.OpenCommand;
using Newtonsoft.Json;

namespace GrasscutterTools.Modern
{
    internal partial class ConnectionCenter
    {
        internal static string Caption => UiText.Connection.ConnectToAServer;
        private static string ConnectedLabel => UiText.Connection.Connected;
        internal static string StorageError => UiText.Connection.CouldNotSaveOnThisPCYou;

        private void Localize()
        {
            ServerType.ItemsSource = new[] { "Grasscutter", "LunaGC / LunaGC-Renewed", "Open-Shen", "AstaPS" };
            Heading.Text = UiText.Connection.ServerType;
            ModeLabel.Text = UiText.Connection.SignInWith;
            ByKey.Content = UiText.Connection.ConsoleToken;
            ByKey.ToolTip = UiText.Connection.UseThisIfYourHostGaveYou;
            CodeLabel.Text = UiText.Connection.CodeFromTheGame;
            TextField.SetHint(Code, UiText.Connection.FourDigits);
            Extra.Header = UiText.Connection.RegionAndCertificate;
            PemLabel.Text = UiText.Connection.TrustedCAFile;
            RegionLabel.Text = UiText.Connection.Region;
            RecentTitle.Text = UiText.Connection.SavedServers;
            SessionHeading.Text = ConnectedLabel;
            Disconnect.Content = UiText.Connection.Disconnect;
            Disconnect.ToolTip = UiText.Connection.KeepThisFormAndYourSavedServers;
            SecretHint.Text = UiText.Connection.HostingByDefaultConsoleTokenIsInPlugins;
            Return.Content = UiText.Connection.ConnectionTitle;
            LocalCaption.Text = UiText.Help.LocalServer;
            LocalHint.Text = UiText.Help.LocalDrop;
            AutomationProperties.SetName(ChooseLocal, LocalCaption.Text);
            ManualCaption.Text = UiText.Connection.ManualConnection;
            ManualHint.Text = UiText.Connection.ManualHint;
            AutomationProperties.SetName(ChooseManual, ManualCaption.Text);
            LastTitle.Text = UiText.Connection.LastConnection;
            Reconnect.Content = UiText.Connection.Reconnect;
            CancelRequest.Content = UiText.Common.Cancel;
            Utilities.Content = UiText.Connection.ImportInventoryGOOD;
            Warning.Text = UiText.Connection.HTTPIsUnencryptedAskTheHostFor;
            AutomationProperties.SetName(ServerType, Heading.Text);
            AutomationProperties.SetName(Code, CodeLabel.Text);
            AutomationProperties.SetName(Browse, PemLabel.Text);
            AutomationProperties.SetName(Region, RegionLabel.Text);
            AutomationProperties.SetName(Pem, PemLabel.Text);
        }

        private (ServerFamily Family, bool Console)? renderedHelp;

        private void Configure()
        {
            Modes.Visibility = Show(!Grpc);
            Extra.Visibility = Show(Grpc);
            RefreshEntry();
            PlayerFields.Visibility = Show(!console || Grpc);
            TokenFields.Visibility = Show(console);
            SecretHint.Visibility = Show(!Grpc);
            CodeFields.Visibility = Show(pending != null);
            ByPlayer.SetResourceReference(BackgroundProperty, !console ? "Selection" : "Paper");
            ByKey.SetResourceReference(BackgroundProperty, console ? "Selection" : "Paper");
            AddressLabel.Text = Grpc ? UiText.Connection.AdminEndpoint
                : UiText.Connection.ServerAddress;
            SecretLabel.Text = Grpc ? UiText.Connection.AdminToken
                : UiText.Connection.ConsoleToken;
            PlayerLabel.Text = console ? UiText.Connection.TargetUID
                : UiText.Connection.MyInGameUID;
            TextField.SetHint(PlayerId, Grpc ? "" : UiText.Connection.BottomRightOfTheGameScreen);
            Test.Content = Grpc ? UiText.Connection.Test
                : UiText.Connection.TestAddress;
            bool current = IsActiveDraft;
            ByPlayer.Content = SavedPlayer && !current
                ? UiText.Connection.UseANewCode
                : UiText.Connection.InGameCode;
            ByPlayer.FontWeight = console ? FontWeights.Normal : FontWeights.SemiBold;
            ByKey.FontWeight = console ? FontWeights.SemiBold : FontWeights.Normal;
            PlayerHint.Visibility = Show(!console);
            PlayerHint.Text = console ? "" : current
                ? UiText.Connection.ActionsDefaultToYourAccountNoTarget
                : pending != null
                    ? UiText.Connection.EnterTheFourDigitsFromYourIn
                    : SavedPlayer
                        ? UiText.Connection.ReconnectDirectlyOrChooseUseANew
                        : UiText.Connection.EnterTheGameWorldThenChooseSend;
            AutomationProperties.SetHelpText(PlayerId, PlayerHint.Text);
            Connect.IsEnabled = !current;
            Connect.Content = current ? ConnectedLabel
                : pending != null ? UiText.Connection.VerifyAndConnect
                : SavedPlayer || console && !string.IsNullOrEmpty(selected?.Secret)
                    ? UiText.Connection.Reconnect
                : !console ? UiText.Connection.SendCode
                : UiText.Common.Connect;
            if (pending != null)
                Test.Content = UiText.Connection.Resend;
            AutomationProperties.SetName(Address, AddressLabel.Text);
            AutomationProperties.SetName(KeyBox, SecretLabel.Text);
            AutomationProperties.SetHelpText(KeyBox, Grpc ? "" : SecretHint.Text);
            AutomationProperties.SetName(PlayerId, PlayerLabel.Text);
            if (renderedHelp == (Family, console)) return;
            renderedHelp = (Family, console);
            Protocol.Text = Grpc ? "OPEN-SHEN   /   gRPC" : "OPENCOMMAND";
            HelpTitle.Text = Grpc ? UiText.Connection.AdminConnection
                : console ? UiText.Connection.UsingAConsoleToken
                : UiText.Connection.ConnectWithYourGameAccount;
            Steps.Children.Clear();
            void Step(int index, string note)
            {
                var row = new DockPanel { Margin = new Thickness(0,8,0,2) };
                var number = new Border
                {
                    CornerRadius = new CornerRadius(11), Width = 22, Height = 22,
                    Margin = new Thickness(0,0,9,0), VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock { Text = index.ToString(), HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, FontSize = 12 }
                };
                number.SetResourceReference(Border.BackgroundProperty, "Selection");
                row.Children.Add(number);
                row.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 21 });
                Steps.Children.Add(row);
            }
            if (Grpc)
            {
                Step(1, UiText.Connection.AskTheAdminForTheGRPCEndpoint);
                Step(2, UiText.Connection.UseHTTPSRemotelyAddTheCAFor);
                Step(3, UiText.Connection.EnterTheTargetPlayerSUIDAnd + " " + UiText.Help.ShenNewAccount);
            }
            else
            {
                Step(1, UiText.Connection.TheServerNeedsTheOpenCommandPluginTry);
                Step(2, console ? UiText.Connection.UseConsoleTokenFromThePluginConfigKeep
                    : UiText.Connection.EnterTheUIDAtTheBottomRight);
                Step(3, console ? UiText.Connection.CheckTheTargetPlayerBeforeRunningActions
                    : UiText.Connection.VerifyAndConnectHelp);
            }
        }

        private static string AccountLabel(ServerProfile profile)
        {
            string identity = profile.Family == ServerFamily.OpenShen
                ? UiText.Connection.TargetUidShort + " " + profile.Uid +
                  (string.IsNullOrWhiteSpace(profile.Region) ? "" : "  ·  " + profile.Region)
                : profile.Console ? UiText.Connection.Console
                : UiText.Common.PlayerUID + " " + profile.Uid;
            return identity + "  ·  " + profile.Label + "  ·  " + profile.Address;
        }

        private void RefreshSaved()
        {
            Saved.Children.Clear();
            foreach (var profile in page.RecentProfiles(vault.Accounts))
            {
                var caption = AccountLabel(profile);
                var load = new Button { Content = new TextBlock { Text = caption, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis },
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = caption, Padding = new Thickness(8,6,8,6) };
                load.SetResourceReference(BackgroundProperty, "Paper");
                load.Click += (_, _) => ShowManual(profile);
                Saved.Children.Add(load);
            }
            if (vault.Accounts.Count > 0)
                LastIdentity.ToolTip = LastIdentity.Text = AccountLabel(vault.Accounts[0]);
            RefreshEntry();
        }

        private string Explain(Exception ex) => ex switch
        {
            InputError => ex.Message,
            FormatException => UiText.Connection.CheckTheAddressForExampleHttp127,
            TimeoutException => UiText.Connection.TimedOutCheckTheServerAddressAnd,
            System.Security.Authentication.AuthenticationException => UiText.Connection.SecureConnectionFailedCheckTheCertificateHost,
            WebException { Status: WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure } =>
                UiText.Connection.CertificateCheckFailedAskTheHostFor,
            OpenCommandAPI.InvokeException { Code: 400 or 401 or 403 } when console =>
                UiText.Connection.ConsoleSignInFailedCheckTheToken,
            OpenCommandAPI.InvokeException { Code: 400 } when pending != null =>
                UiText.Connection.CheckTheFourDigitCodeInGame,
            OpenCommandAPI.InvokeException { Code: 401 or 403 } =>
                UiText.Connection.PlayerVerificationFailedRequestANewCode,
            JsonException or InvalidDataException or OpenCommandAPI.InvokeException { Code: 404 or 405 or >= 300 and < 400 } =>
                UiText.Connection.NoOpenCommandResponseCheckThePluginAddress,
            OpenCommandAPI.InvokeException e => UiText.Connection.CheckPlayerStatusAndCodeCooldown + $" ({e.Code})",
            WebException => UiText.Connection.CheckTheServerAddressPortAndHTTP,
            _ => ex.GetBaseException().Message
        };
    }
}
