// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GrasscutterTools.OpenCommand;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunVerificationWaitChecks()
        {
            using var center = NewVerificationFixture();
            using (AddTestOverlay(center))
            {
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
                await center.CheckVerificationWait();
            }
            Console.WriteLine("Verification wait checks passed");
        }
    }

    internal partial class ConnectionCenter
    {
        internal async Task CheckVerificationWait()
        {
            static void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException("Verification wait " + detail);
            }
            // Simulate a successful send. No ping, code request or verification is needed.
            var profile = new ServerProfile { Family = ServerFamily.Grasscutter, Address = "https://example.invalid", Uid = 12345 };
            var key = profile.Address + "/" + profile.Uid;
            LoadProfile(profile);
            var probe = Test.Content;
            PlayerId.Text = "0012345";
            pending = new OpenCommandAPI(profile.Address);
            ConfigureForm();
            var resend = Test.Content;
            var verify = Connect.Content;
            Code.Text = "0123";
            sent[key] = DateTime.UtcNow.AddMinutes(1);
            RefreshResend();
            Check(!Test.IsEnabled && resendTimer.IsEnabled && !Equals(Test.Content, resend) &&
                Test.ToolTip != null, "resend countdown");
            Check(Inputs.IsEnabled && Address.IsEnabled && PlayerId.IsEnabled && Code.IsEnabled &&
                Connect.IsEnabled && Equals(Connect.Content, verify), "verification stays available");
            Setup.Visibility = Visibility.Collapsed;
            Check(!resendTimer.IsEnabled, "pause when hidden");
            sent[key] = DateTime.UtcNow.AddMilliseconds(450);
            Setup.Visibility = Visibility.Visible;
            Check(!Test.IsEnabled && ((string)Test.Content).Contains("1"), "resume from absolute deadline");
            for (int i = 0; i < 50 && !Test.IsEnabled; i++) await Task.Delay(40);
            Check(Test.IsEnabled && Equals(Test.Content, resend) && !resendTimer.IsEnabled && Test.ToolTip == null &&
                Code.Text == "0123" && Equals(Connect.Content, verify), "expiry keeps code");

            sent[key] = DateTime.UtcNow.AddMinutes(1);
            RefreshResend();
            PlayerId.Text = "54321";
            Check(Test.IsEnabled && Equals(Test.Content, probe) && Code.Text.Length == 0 &&
                !CodeFields.IsVisible && !resendTimer.IsEnabled, "UID change");
            pending = new OpenCommandAPI(profile.Address);
            ConfigureForm();
            Check(Test.IsEnabled && Equals(Test.Content, resend), "new UID has its own deadline");
            Address.Text = "https://other.invalid";
            Check(Test.IsEnabled && Equals(Test.Content, probe) && pending == null, "address change");
            LoadProfile(profile);
            pending = new OpenCommandAPI(profile.Address);
            ConfigureForm();
            SetMode(true);
            Check(Test.IsEnabled && Equals(Test.Content, probe) && !resendTimer.IsEnabled, "console mode");
            LoadProfile(profile);
            pending = new OpenCommandAPI(profile.Address);
            ConfigureForm();
            Check(resendTimer.IsEnabled, "pending before close");
            Dispose();
            Check(!resendTimer.IsEnabled, "close");
        }
    }
}
