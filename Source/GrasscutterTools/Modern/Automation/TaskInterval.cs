// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GrasscutterTools.Core.Automation;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        private F.DateTimePicker taskDelay;
        private F.Button taskSave;
        private bool taskIntervalValid, loadTaskInterval = true;

        internal void TaskFields(F.DateTimePicker delay, F.Button save, F.ListView tasks)
        {
            taskDelay = delay;
            taskSave = save;
            void Selected(object sender, EventArgs e)
            {
                // Two different tasks can have the same delay. Discard the old draft on selection.
                if (tasks.SelectedIndices.Count == 0) return;
                loadTaskInterval = true;
                Schedule(sender, e);
            }
            tasks.SelectedIndexChanged += Selected;
            detach.Add(() => tasks.SelectedIndexChanged -= Selected);
        }

        private FrameworkElement TaskInterval(F.DateTimePicker picker)
        {
            var input = Field(picker);
            var hint = new TextBlock
            {
                Text = UiText.Automation.IntervalHHMmSsOrSeconds,
                FontSize = 13, Margin = new Thickness(0, 8, 0, 4), TextWrapping = TextWrapping.Wrap
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            AutomationProperties.SetLabeledBy(input, hint);
            var result = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
            void Describe(TimeSpan delay, bool valid)
            {
                taskIntervalValid = valid;
                result.Text = valid
                    ? UiText.Automation.Duration(delay.Hours, delay.Minutes, delay.Seconds)
                    : UiText.Automation.Use186399WholeSecondsEG;
                input.SetResourceReference(Control.ForegroundProperty, valid ? "Ink" : "WarningText");
                result.SetResourceReference(TextBlock.ForegroundProperty, valid ? "Subtle" : "WarningText");
                AutomationProperties.SetHelpText(input, result.Text);
            }

            var draft = new TaskIntervalDraft();
            bindings.Add(() =>
            {
                if (!loadTaskInterval && picker.Value == draft.Value) return;
                loadTaskInterval = false;
                draft.Load(picker.Value);
                input.Text = draft.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                Describe(draft.Value.TimeOfDay, TaskInput.TryInterval(input.Text, out _));
            });
            input.TextChanged += (_, _) => Change(() =>
            {
                bool valid = draft.Edit(input.Text, input.IsKeyboardFocused);
                Describe(draft.Value.TimeOfDay, valid);
                picker.Value = draft.Value;
            });
            input.LostKeyboardFocus += (_, _) =>
            {
                if (!taskIntervalValid) return;
                draft.Commit();
                input.Text = draft.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            };
            return new StackPanel { Children = { hint, input, result } };
        }
    }
}
