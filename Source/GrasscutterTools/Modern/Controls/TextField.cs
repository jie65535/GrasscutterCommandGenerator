// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GrasscutterTools.Modern
{
    // The editable area stays a WPF TextBox, including IME, focus and undo.
    // Only fields that opt in allocate a hint or a clear button.
    internal sealed class TextField : Grid
    {
        public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached(
            "Hint", typeof(string), typeof(TextField), new PropertyMetadata(null, OptionsChanged));
        public static readonly DependencyProperty ClearableProperty = DependencyProperty.RegisterAttached(
            "Clearable", typeof(bool), typeof(TextField), new PropertyMetadata(false, OptionsChanged));
        private static readonly DependencyProperty ReadOnlyClearProperty = DependencyProperty.RegisterAttached(
            "ReadOnlyClear", typeof(bool), typeof(TextField), new PropertyMetadata(false, OptionsChanged));
        private static readonly DependencyProperty ReadOnlyStateProperty = DependencyProperty.Register(
            "ReadOnlyState", typeof(bool), typeof(TextField), new PropertyMetadata(false, (d, _) =>
            {
                if (d is TextField { TemplatedParent: TextBox box } field) field.Update(box);
            }));

        public static string GetHint(TextBox box) => (string)box.GetValue(HintProperty);
        public static void SetHint(TextBox box, string value) => box.SetValue(HintProperty, value);
        public static bool GetClearable(TextBox box) => (bool)box.GetValue(ClearableProperty);
        public static void SetClearable(TextBox box, bool value) => box.SetValue(ClearableProperty, value);
        // The shortcut recorder blocks free text but deliberately accepts a reset.
        internal static void AllowReadOnlyClear(TextBox box) => box.SetValue(ReadOnlyClearProperty, true);

        private TextBlock hint;
        private Button clear;
        internal static TextField Of(TextBox box) => box.Template?.FindName("FieldBody", box) as TextField;
        internal Button ClearButton => clear;

        private static void OptionsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            if (sender is not TextBox box) return;
            box.TextChanged -= TextChanged;
            if (GetClearable(box) || !string.IsNullOrEmpty(GetHint(box))) box.TextChanged += TextChanged;
            Of(box)?.Configure(box);
        }

        private static void TextChanged(object sender, TextChangedEventArgs args)
        {
            if (sender is TextBox box) Of(box)?.Update(box);
        }

        protected override void OnInitialized(System.EventArgs e)
        {
            base.OnInitialized(e);
            if (TemplatedParent is not TextBox box) return;
            IsEnabledChanged += (_, _) => Update(box);
            Configure(box);
        }

        private void Configure(TextBox box)
        {
            if (hint == null && !string.IsNullOrEmpty(GetHint(box)))
            {
                hint = new TextBlock
                {
                    IsHitTestVisible = false,
                    TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.Normal
                };
                hint.SetBinding(MarginProperty, new Binding(nameof(box.Padding)) { Source = box });
                hint.SetBinding(VerticalAlignmentProperty, new Binding(nameof(box.VerticalContentAlignment)) { Source = box });
                hint.SetBinding(TextBlock.TextAlignmentProperty, new Binding(nameof(box.TextAlignment)) { Source = box });
                hint.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
                Children.Add(hint);
                // Respect explicit instructions, including validation feedback and bindings.
                if (DependencyPropertyHelper.GetValueSource(box, AutomationProperties.HelpTextProperty).BaseValueSource == BaseValueSource.Default)
                    box.SetBinding(AutomationProperties.HelpTextProperty, new Binding
                    {
                        Source = box, Path = new PropertyPath(HintProperty), TargetNullValue = ""
                    });
            }
            if (hint != null) hint.Text = GetHint(box);
            if (clear == null && GetClearable(box))
            {
                SetBinding(ReadOnlyStateProperty, new Binding(nameof(box.IsReadOnly)) { Source = box });
                ColumnDefinitions.Add(new ColumnDefinition());
                ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                string caption = UiText.Editors.ClearInput;
                var cross = new Path
                {
                    Data = Geometry.Parse("M1,1 L9,9 M1,9 L9,1"), StrokeThickness = 1.5,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    Width = 10, Height = 10, IsHitTestVisible = false
                };
                cross.SetResourceReference(Shape.StrokeProperty, "Subtle");
                clear = new Button
                {
                    Content = cross, Width = 26, Height = 24, Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 3, 0), Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Focusable = false, IsTabStop = false,
                    VerticalAlignment = box.AcceptsReturn ? VerticalAlignment.Top : VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };
                AutomationProperties.SetName(clear, caption);
                AutomationProperties.SetAutomationId(clear, "ClearInput");
                SetColumn(clear, 1);
                clear.Click += (_, e) =>
                {
                    e.Handled = true;
                    if (!CanClear(box)) return;
                    box.Focus();
                    if (CanClear(box)) box.Clear();
                };
                Children.Add(clear);
            }
            if (clear != null)
            {
                // Keep Escape, Delete and IME composition under each editor's control.
                string keys = (bool)box.GetValue(ReadOnlyClearProperty) ? "" : "Ctrl+A, Del";
                AutomationProperties.SetAcceleratorKey(clear, keys);
                clear.ToolTip = AutomationProperties.GetName(clear) + (keys.Length == 0 ? "" : "  ·  " + keys);
            }
            Update(box);
        }

        private static bool CanClear(TextBox box) => box.IsEnabled && GetClearable(box) && box.Text.Length != 0
            && (!box.IsReadOnly || (bool)box.GetValue(ReadOnlyClearProperty));

        private void Update(TextBox box)
        {
            if (hint != null) hint.Visibility = box.Text.Length == 0 && !string.IsNullOrEmpty(hint.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (clear != null) Motion.ShowClear(clear, CanClear(box));
        }
    }
}
