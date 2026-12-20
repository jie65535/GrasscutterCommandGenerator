// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using System.Windows.Media;

namespace GrasscutterTools.Modern
{
    internal partial class StudioWindow : Window
    {
        private readonly Core.Storage.ServerDirectory location = Core.Storage.ServerDirectory.Current;
        internal string ServerRoot => location.Root;

        internal StudioWindow(Workbench owner, string title, ImageSource image, UserControl editor)
        {
            Language = owner.Language;
            InitializeComponent();
            Resources.MergedDictionaries.Add(owner.Resources);
            Title = title + "   ·   Grasscutter Tools";
            Icon = Badge.Source = image;
            Heading.Text = title;
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            if (editor is ShenBanners)
            {
                Body.MinWidth = 738;
                Body.MinHeight = 364;
            }
            Body.Content = editor;
            InitializeServer(owner, editor);
            Loaded += (_, _) => Motion.Enter(Body);
            void RefreshPin()
            {
                PinWindow.Content = Topmost ? UiText.Settings.Unpin
                    : UiText.Settings.AlwaysOnTop;
                PinWindow.SetResourceReference(BackgroundProperty, Topmost ? "Selection" : "Card");
            }
            RefreshPin();
            PinWindow.Click += (_, _) => { Topmost = !Topmost; RefreshPin(); };
            Closed += (_, _) =>
            {
                (editor as IDisposable)?.Dispose();
                Body.Content = null;
                Resources.MergedDictionaries.Remove(owner.Resources);
            };
        }
    }

    internal partial class Workbench
    {
        private readonly Dictionary<string, StudioWindow> windows = new();

        private void OpenTool(string title, string art)
        {
            var session = art == "Wish" ? ActiveShen : null;
            string key = session == null ? art : "ShenBanners";
            if (windows.TryGetValue(key, out var previous) &&
                (!string.Equals(previous.ServerRoot, Core.Storage.ServerDirectory.Current.Root, StringComparison.OrdinalIgnoreCase) ||
                 previous.Body.Content is ShenBanners panel && !panel.IsCurrent))
                previous.Close(); // Existing dirty checks can still cancel the switch.
            if (windows.TryGetValue(key, out var existing))
            {
                if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
                existing.Activate();
                return;
            }
            try
            {
                UserControl editor = art switch
                {
                    "Wish" when session != null => new ShenBanners(session, connections.Active.LocalRoot ??
                        (session.Endpoint.IsLoopback && Core.Storage.ServerDirectory.Current is { IsShen: true } server
                            ? server.Root : null), () => ActiveShen),
                    "Wish" => new GachaStudio(),
                    "Market" => new ShopStudio(),
                    "Loot" => new DropStudio(),
                    "Calendar" => new ActivityStudio(),
                    "Lens" => new TextStudio(),
                    _ => throw new ArgumentOutOfRangeException(nameof(art))
                };
                var window = new StudioWindow(this, title, OnlineIcons.BundledThumbnail(HomeIcon(null, art)), editor);
                window.Reopen = () => OpenTool(title, art);
                new WindowInteropHelper(window) { Owner = form.Handle };
                ElementHost.EnableModelessKeyboardInterop(window);
                window.Closed += (_, _) => windows.Remove(key);
                window.Show();
                windows.Add(key, window);
            }
            catch (Exception ex)
            {
                WorkbenchDialog.Ask(ex.GetBaseException().Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal bool CloseTools()
        {
            foreach (var pair in windows.ToArray())
            {
                pair.Value.Close();
                if (windows.ContainsKey(pair.Key)) return false;
            }
            return true;
        }
    }
}
