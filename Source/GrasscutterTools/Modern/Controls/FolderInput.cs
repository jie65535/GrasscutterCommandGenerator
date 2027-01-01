// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal static class FolderInput
    {
        // Explorer's Copy as path adds quotes, including around paths containing spaces.
        internal static string PathText(string value) =>
            Environment.ExpandEnvironmentVariables(value.Trim().Trim('"').Trim());

        internal static void Attach(TextBox input, Button browse, Button apply, string title, Action<string> submit,
            Button alternateBrowse = null)
        {
            AutomationProperties.SetName(input, title);
            TextField.SetHint(input, UiText.Editors.PasteAFolderPathAndPressEnter);
            TextField.SetClearable(input, true);
            browse.Content = UiText.Editors.Browse;
            browse.ToolTip = title;
            void Apply()
            {
                string path = PathText(input.Text);
                if (path.Length > 0) submit(path);
                else input.Focus();
            }
            if (apply != null) apply.Click += (_, _) => Apply();
            input.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (!e.IsRepeat) Apply();
            };
            void ChooseFolder(object sender, RoutedEventArgs args)
            {
                string path;
                try
                {
                    var owner = PresentationSource.FromVisual(input) as HwndSource;
                    path = FolderPicker.Pick(owner?.Handle ?? IntPtr.Zero, title, PathText(input.Text));
                }
                catch (System.Runtime.InteropServices.COMException)
                {
                    WorkbenchDialog.Ask(UiText.Editors.CouldnTOpenTheFolderPickerPaste, title);
                    input.BringIntoView();
                    input.Focus();
                    return;
                }
                if (path != null) submit(path);
            }
            browse.Click += ChooseFolder;
            if (alternateBrowse != null) alternateBrowse.Click += ChooseFolder;
        }
    }
}
