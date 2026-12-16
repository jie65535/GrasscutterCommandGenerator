// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunTextFieldChecks()
        {
            static void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Text field " + message);
            }
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            var input = new TextBox { Height = 36 };
            TextField.SetClearable(input, true);
            TextField.SetHint(input, "Search");
            var notes = new TextBox { Height = 84, AcceptsReturn = true, VerticalContentAlignment = VerticalAlignment.Top };
            AutomationProperties.SetHelpText(notes, "Keep existing guidance");
            TextField.SetHint(notes, "Notes");
            var panel = new StackPanel { Width = 230, Children = { input, notes } };
            using var overlay = AddTestOverlay(panel);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            var body = TextField.Of(input);
            var reset = body.ClearButton;
            var hint = body.Children.OfType<TextBlock>().Single();
            Check(hint.IsVisible && !hint.IsHitTestVisible && !reset.IsVisible, "empty prompt");
            Check(!reset.Focusable && !reset.IsTabStop && AutomationProperties.GetName(reset).Length > 0 &&
                AutomationProperties.GetAcceleratorKey(reset).Length > 0, "clear stays outside tab order");
            Check(TextField.Of(notes).Children.OfType<TextBlock>().Single().VerticalAlignment == VerticalAlignment.Top
                && AutomationProperties.GetHelpText(notes) == "Keep existing guidance", "multiline prompt and explicit help");
            input.Padding = new Thickness(32, 3, 8, 3);
            input.TextAlignment = TextAlignment.Center;
            TextField.SetHint(input, "Find a character");
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Check(hint.Text == "Find a character" && hint.Margin == input.Padding && hint.TextAlignment == TextAlignment.Center
                && AutomationProperties.GetHelpText(input) == hint.Text, "prompt follows alignment and language");

            input.Text = "旅行者";
            input.IsReadOnly = true;
            await Dispatcher.Yield(DispatcherPriority.DataBind);
            Click(reset);
            Check(!hint.IsVisible && !reset.IsVisible && input.Text == "旅行者", "read-only text cannot be erased");
            input.IsReadOnly = false;
            panel.IsEnabled = false;
            Click(reset);
            Check(!reset.IsVisible && input.Text == "旅行者", "disabled parent prevents clearing");
            panel.IsEnabled = true;
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(reset.IsVisible, "clear returns after re-enabling");
            Click(reset);
            Check(input.Text.Length == 0 && input.IsKeyboardFocused && !reset.IsVisible && hint.IsVisible, "ready to type after clearing");
            Check(input.Undo() && input.Text == "旅行者", "undo restores the full value");
            ApplicationCommands.SelectAll.Execute(null, input);
            EditingCommands.Delete.Execute(null, input);
            Check(input.Text.Length == 0 && hint.IsVisible && !reset.IsVisible, "native select all and delete");

            input.Text = "Ctrl + J";
            input.IsReadOnly = true;
            TextField.AllowReadOnlyClear(input);
            Check(reset.IsVisible && AutomationProperties.GetAcceleratorKey(reset) == "", "shortcut recorder opt-in");
            Click(reset);
            Check(input.Text == "", "deliberate shortcut reset");
            Console.WriteLine("Text field checks passed");
        }
    }
}
