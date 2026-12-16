// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GrasscutterTools.Game;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        private readonly Dictionary<F.Control, Func<int, string>> icons = new();

        // Only explicitly registered controls contain resource IDs. Command histories and
        // other user-authored text must not be interpreted as item or monster names.
        internal void Icons(F.Control source, Func<int, string> resolve)
        {
            if (icons.Count == 0)
            {
                StudioIcon.Attach(View);
                detach.Add(() => StudioIcon.Detach(View));
            }
            icons.Add(source, resolve);
        }

        internal static string MailIcon(int id)
        {
            if (GameData.Weapons[id] != ItemMap.EmptyName) return "Weapon/" + id;
            if (GameData.Artifacts[id] != ItemMap.EmptyName) return "Artifact/" + id;
            return GameData.Items[id] != ItemMap.EmptyName ? "Item/" + id : null;
        }

        private sealed class RowKey : IValueConverter
        {
            private readonly Func<int, string> resolve;
            public RowKey(Func<int, string> resolve) => this.resolve = resolve;

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                // Popup entries retain their original index even when filtered.
                if (value is int index) return resolve(index);
                if (parameter is bool popup && value is string title)
                {
                    int start = popup ? 0 : title.IndexOf(':') + 1;
                    while (start < title.Length && char.IsWhiteSpace(title[start])) start++;
                    return start < title.Length ? StringInfo.GetNextTextElement(title, start) : "✦";
                }
                return value is string line && ItemMap.TryToId(line, out int id) ? resolve(id) : null;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
        }

        private static DataTemplate IconRow(Func<int, string> resolve, bool popup)
        {
            // Resolve keys at binding time on recycled containers, not when copying
            // the thousands of resource strings into the selection model.
            var row = new FrameworkElementFactory(typeof(DockPanel));
            var template = new DataTemplate { VisualTree = row };
            var converter = new RowKey(resolve);
            var frame = new FrameworkElementFactory(typeof(Grid));
            double size = popup ? 26 : 31;
            frame.SetValue(FrameworkElement.WidthProperty, size);
            frame.SetValue(FrameworkElement.HeightProperty, size);
            frame.SetValue(FrameworkElement.MarginProperty, new Thickness(0,0,9,0));
            row.AppendChild(frame);
            var icon = new FrameworkElementFactory(typeof(StudioIcon), "Artwork");
            var key = popup ? new Binding("Index") : new Binding();
            key.Converter = converter;
            icon.SetBinding(StudioIcon.IconKeyProperty, key);
            frame.AppendChild(icon);

            // Reserve the thumbnail slot before requests finish, so labels stay aligned.
            var fallback = new FrameworkElementFactory(typeof(Border), "Placeholder");
            fallback.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            fallback.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            fallback.SetResourceReference(Border.BackgroundProperty, "Paper");
            var initial = new FrameworkElementFactory(typeof(TextBlock));
            initial.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            initial.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            initial.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var first = popup ? new Binding("Title") : new Binding();
            first.Converter = converter;
            first.ConverterParameter = popup;
            initial.SetBinding(TextBlock.TextProperty, first);
            fallback.AppendChild(initial);
            frame.AppendChild(fallback);
            var empty = new Trigger { SourceName = "Artwork", Property = Image.SourceProperty, Value = null };
            empty.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "Placeholder"));
            template.Triggers.Add(empty);

            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty, popup ? new Binding("Title") : new Binding());
            label.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(label);
            return template;
        }
    }
}
