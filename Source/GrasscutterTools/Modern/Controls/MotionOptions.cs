// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void AddMotionOptions(Panel body)
        {
            var row = new DockPanel { Margin = new Thickness(3,5,3,7) };
            var label = UiText.Settings.Motion;
            var heading = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5,0,12,0), FontWeight = FontWeights.SemiBold };
            row.Children.Add(heading);
            row.SizeChanged += (_, _) =>
            {
                bool narrow = row.ActualWidth < 296;
                DockPanel.SetDock(heading, narrow ? Dock.Top : Dock.Left);
                heading.Margin = narrow ? new Thickness(4, 0, 4, 5) : new Thickness(5, 0, 12, 0);
            };
            var choices = new UniformGrid { Rows = 1 };
            row.Children.Add(choices);
            body.Children.Add(row);
            void Refresh()
            {
                foreach (Button option in choices.Children)
                {
                    bool selected = (string)option.Tag == Motion.Mode;
                    option.SetResourceReference(BackgroundProperty, selected ? "Selection" : "Paper");
                    option.SetResourceReference(ForegroundProperty, selected ? "Accent" : "Ink");
                    option.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                    AutomationProperties.SetItemStatus(option, selected ? "✓" : "");
                }
            }
            foreach (var (key, text) in new[] {
                ("System", UiText.Settings.System),
                ("On", UiText.Common.On),
                ("Off", UiText.Common.Off) })
            {
                var button = new Button
                {
                    Tag = key, Content = text, Margin = new Thickness(2,0,0,0),
                    Padding = new Thickness(2,6,2,6), FontSize = 13
                };
                AutomationProperties.SetName(button, label + " · " + text);
                AutomationProperties.SetAutomationId(button, "Motion" + key);
                button.Click += (_, _) =>
                {
                    Motion.Select(key);
                    PreferencesChanged?.Invoke();
                    Motion.Glint(button);
                };
                choices.Children.Add(button);
            }
            ObservePreference(row, Refresh);
        }
    }
}
