// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class ProxyPanel : UserControl
    {
        private bool? running;

        internal ProxyPanel()
        {
            InitializeComponent();
            AddressTitle.Text = UiText.Player.GameServerAddress;
            SystemHint.Text = UiText.Player.ThisChangesTheWindowsSystemProxyOn;
            More.Header = UiText.Player.CertificateAndProxyDetails;
            CertificateHint.Text = UiText.Player.TheProxyUsesEavesdropToForwardGame;
        }

        internal void Display(bool active)
        {
            if (running == active) return;
            var changed = running.HasValue;
            running = active;
            Dot.Fill = active ? Brushes.Aquamarine : Brushes.LightSteelBlue;
            Trail.StrokeDashArray = active ? null : new DoubleCollection { 3, 4 };
            State.Text = active
                ? UiText.Player.GameProxyIsOn
                : UiText.Player.GameProxyIsOff;
            StateHint.Text = active
                ? UiText.Player.StopTheProxyToChangeTheAddress
                : UiText.Player.IfYouCanAlreadyEnterTheGame;
            if (changed) Motion.Enter(State, 3);
        }
    }

    internal sealed partial class PageEditor
    {
        internal ProxyPanel Proxy { get; private set; }

        internal void NetworkProxy(F.TextBox host, F.CheckBox auto, F.Button start, F.Button remove,
            F.LinkLabel project, F.LinkLabel about)
        {
            var panel = Proxy = new ProxyPanel();
            columns[0].Children.Add(panel);
            var address = (TextBox)Input(host);
            AutomationProperties.SetAutomationId(address, host.Name);
            AutomationProperties.SetName(address, panel.AddressTitle.Text);
            TextField.SetHint(address, "https://127.0.0.1:443");
            TextField.SetClearable(address, true);
            panel.HostBox.Content = address;
            var check = Switch(auto);
            AutomationProperties.SetAutomationId(check, auto.Name);
            check.Tag = auto;
            panel.AutoBox.Content = check;
            void Bind(Button button, F.Control source)
            {
                button.Tag = source;
                button.Click += (_, _) => Change(((F.IButtonControl)source).PerformClick);
                bindings.Add(() =>
                {
                    button.IsEnabled = source.Enabled;
                    if (button == panel.Toggle) panel.ActionText.Text = source.Text;
                    else button.Content = source.Text;
                    AutomationProperties.SetName(button, source.Text);
                });
            }
            Bind(panel.Toggle, start);
            Bind(panel.Remove, remove);
            Bind(panel.Project, project);
            Bind(panel.About, about);
            bindings.Add(() =>
            {
                address.IsEnabled = host.Enabled;
                check.IsEnabled = auto.Enabled;
                panel.Display(Utils.ProxyHelper.IsRunning);
            });
            host.TextChanged += Schedule;
            host.EnabledChanged += Schedule;
            start.TextChanged += Schedule;
            detach.Add(() =>
            {
                host.TextChanged -= Schedule;
                host.EnabledChanged -= Schedule;
                start.TextChanged -= Schedule;
            });
        }
    }
}
