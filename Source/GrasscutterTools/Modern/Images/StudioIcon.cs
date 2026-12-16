// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    // The shared loader is inherited by visible rows and their templates.
    internal sealed class StudioIcon : Image
    {
        private static readonly DependencyProperty LoaderProperty = DependencyProperty.RegisterAttached(
            "Loader", typeof(Workbench.CatalogImages), typeof(StudioIcon),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits, Refresh));

        public static readonly DependencyProperty IconKeyProperty = DependencyProperty.Register(
            nameof(IconKey), typeof(string), typeof(StudioIcon), new PropertyMetadata(null, Refresh));

        public static readonly DependencyProperty FallbackProperty = DependencyProperty.Register(
            nameof(Fallback), typeof(ImageSource), typeof(StudioIcon), new PropertyMetadata(null, Refresh));

        public string IconKey { get => (string)GetValue(IconKeyProperty); set => SetValue(IconKeyProperty, value); }
        public ImageSource Fallback { get => (ImageSource)GetValue(FallbackProperty); set => SetValue(FallbackProperty, value); }

        internal static void Attach(DependencyObject element, Workbench.CatalogImages images = null) =>
            element.SetValue(LoaderProperty, images ?? Workbench.CatalogImages.Shared);

        internal static void Detach(DependencyObject element) => element.ClearValue(LoaderProperty);

        private CancellationTokenSource request;
        private DispatcherTimer delay;

        public StudioIcon()
        {
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            IsVisibleChanged += (_, _) => UpdateIcon();
            Loaded += (_, _) => UpdateIcon();
            Unloaded += (_, _) => Reset();
        }

        private static void Refresh(DependencyObject element, DependencyPropertyChangedEventArgs e)
        {
            if (element is not StudioIcon icon) return;
            if (e.Property != FallbackProperty) icon.UpdateIcon();
            else if (ReferenceEquals(icon.Source, e.OldValue)) icon.Source = icon.Fallback;
        }

        private void Reset()
        {
            delay?.Stop();
            request?.Cancel();
            request = null;
            Source = Fallback;
        }

        private void UpdateIcon()
        {
            Reset();
            // Recycled containers often show several different entries during one scroll gesture.
            if (!IsLoaded || !IsVisible || string.IsNullOrWhiteSpace(IconKey) ||
                GetValue(LoaderProperty) is not Workbench.CatalogImages loader) return;
            if (loader.TryGet(IconKey, out var cached)) Source = cached;
            else if (OnlineIcons.IsBundled(IconKey)) LoadIcon(this, EventArgs.Empty);
            else if (OnlineIcons.AssetName(IconKey) != null)
            {
                if (delay == null)
                {
                    delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                    delay.Tick += LoadIcon;
                }
                delay.Start();
            }
        }

        private async void LoadIcon(object sender, EventArgs args)
        {
            delay?.Stop();
            var key = IconKey;
            if (!IsLoaded || !IsVisible || GetValue(LoaderProperty) is not Workbench.CatalogImages loader) return;
            using var current = request = new CancellationTokenSource();
            try
            {
                var result = await loader.Get(key, current.Token);
                if (request == current && result != null) Source = result;
            }
            catch (Exception ex)
            {
                Logger.W(nameof(StudioIcon), "Cannot load " + key, ex);
            }
            finally
            {
                if (request == current) request = null;
            }
        }
    }
}
