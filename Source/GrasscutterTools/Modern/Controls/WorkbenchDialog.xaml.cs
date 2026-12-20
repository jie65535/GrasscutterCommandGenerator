// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using GrasscutterTools.Forms;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class WorkbenchDialog : Window
    {
        internal MessageBoxResult Result { get; private set; }

        internal WorkbenchDialog(Workbench host, string text, string caption, MessageBoxButton buttons,
            MessageBoxImage icon, MessageBoxResult preferred = MessageBoxResult.None)
        {
            InitializeComponent();
            ApplyFrame(this, host, icon, "Card");
            Title = string.IsNullOrWhiteSpace(caption) ? "Grasscutter Tools" : caption;
            Width = Math.Min(472, SystemParameters.WorkArea.Width);
            Message.MaxHeight = Math.Min(340, SystemParameters.WorkArea.Height * .55);
            Message.Text = text;

            // Escape, the close button and Alt+F4 must never confirm or discard a draft.
            Result = buttons switch
            {
                MessageBoxButton.OK => MessageBoxResult.OK,
                MessageBoxButton.YesNo => MessageBoxResult.No,
                MessageBoxButton.YesNoCancel => MessageBoxResult.Cancel,
                _ => throw new ArgumentOutOfRangeException(nameof(buttons))
            };
            if (preferred == MessageBoxResult.None) preferred = Result;
            void Add(string label, MessageBoxResult answer)
            {
                var button = new Button
                {
                    Content = label, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0),
                    IsDefault = answer == preferred, IsCancel = answer == Result
                };
                if (button.IsDefault)
                {
                    button.SetResourceReference(StyleProperty, "PrimaryAction");
                    ContentRendered += (_, _) => button.Focus();
                }
                button.Click += (_, _) => { Result = answer; Close(); };
                Actions.Children.Add(button);
            }
            if (buttons == MessageBoxButton.OK) Add(UiText.Common.Ok, MessageBoxResult.OK);
            else
            {
                Add(UiText.Common.Yes, MessageBoxResult.Yes);
                Add(UiText.Common.No, MessageBoxResult.No);
                if (buttons == MessageBoxButton.YesNoCancel) Add(UiText.Common.Cancel, MessageBoxResult.Cancel);
            }
        }

        internal static void ApplyFrame(Window window, Workbench host, MessageBoxImage icon, string surface = "Paper")
        {
            window.Resources.MergedDictionaries.Add(host.Resources);
            window.Closed += (_, _) => window.Resources.MergedDictionaries.Remove(host.Resources);
            window.Language = host.Language;
            window.FontFamily = host.FontFamily;
            window.Resources["CloseLabel"] = UiText.Common.Close;
            window.Resources["IconBrush"] = host.FindResource(icon is MessageBoxImage.Warning or MessageBoxImage.Error
                ? "WarningText" : "Accent");
            window.Resources["DialogIcon"] = icon switch
            {
                MessageBoxImage.Error => "\uE783",
                MessageBoxImage.Warning => "\uE7BA",
                MessageBoxImage.Question => "\uE897",
                _ => "\uE946"
            };
            bool fixedSize = window.ResizeMode == ResizeMode.NoResize;
            if (fixedSize)
            {
                window.WindowStyle = WindowStyle.None;
                window.AllowsTransparency = true;
            }
            window.SetResourceReference(BackgroundProperty, surface);
            window.SetResourceReference(ForegroundProperty, "Ink");
            window.SetResourceReference(TemplateProperty, "DialogFrame");
            window.CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => window.Close()));
            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = fixedSize ? 56 : 39, UseAeroCaptionButtons = false,
                GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(12),
                ResizeBorderThickness = new Thickness(fixedSize ? 0 : 6)
            });
        }

        internal static MessageBoxResult Ask(string text, string caption, MessageBoxButton buttons = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult preferred = MessageBoxResult.None) =>
            Ask(null, text, caption, buttons, icon, preferred);

        internal static MessageBoxResult Ask(Window owner, string text, string caption,
            MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None,
            MessageBoxResult preferred = MessageBoxResult.None)
        {
            var main = FormMain.Instance;
            if (main?.ActiveWorkbench is not Workbench host)
                return MessageBox.Show(owner, text, caption, buttons, icon, preferred);
            if (!host.Dispatcher.CheckAccess())
                return host.Dispatcher.Invoke(() => Ask(owner, text, caption, buttons, icon, preferred));
            var dialog = new WorkbenchDialog(host, text, caption, buttons, icon, preferred);
            if (owner?.IsVisible == true) dialog.Owner = owner;
            else new WindowInteropHelper(dialog) { Owner = main.Handle };
            dialog.ShowDialog();
            return dialog.Result;
        }

        // The same page callbacks also run in the classic WinForms layout.
        internal static F.DialogResult ShowForm(string text, string caption = "", F.MessageBoxButtons buttons = F.MessageBoxButtons.OK,
            F.MessageBoxIcon icon = F.MessageBoxIcon.None, F.MessageBoxDefaultButton preferred = F.MessageBoxDefaultButton.Button1) =>
            ShowForm(null, text, caption, buttons, icon, preferred);

        internal static F.DialogResult ShowForm(FormMain owner, string text, string caption,
            F.MessageBoxButtons buttons = F.MessageBoxButtons.OK, F.MessageBoxIcon icon = F.MessageBoxIcon.None,
            F.MessageBoxDefaultButton preferred = F.MessageBoxDefaultButton.Button1)
        {
            if (FormMain.Instance?.ActiveWorkbench == null)
                return F.MessageBox.Show(owner, text, caption, buttons, icon, preferred);
            // Both frameworks use the Win32 button, icon and result values.
            return (F.DialogResult)Ask(text, caption, (MessageBoxButton)buttons, (MessageBoxImage)icon);
        }
    }
}
