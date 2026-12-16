// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace GrasscutterTools.Modern
{
    internal static class ChoiceMotion
    {
        internal static void Install()
        {
            foreach (var change in new[] { ToggleButton.CheckedEvent, ToggleButton.UncheckedEvent, ToggleButton.IndeterminateEvent })
                EventManager.RegisterClassHandler(typeof(ToggleButton), change, new RoutedEventHandler(Changed), true);
            EventManager.RegisterClassHandler(typeof(Expander), Expander.ExpandedEvent, new RoutedEventHandler(Expanded), true);
        }

        private static void Changed(object sender, RoutedEventArgs e)
        {
            if (sender != e.OriginalSource || sender is not ToggleButton { IsVisible: true, IsLoaded: true } toggle || !Motion.Enabled)
                return;
            if (toggle.TemplatedParent is ComboBox combo && toggle.IsChecked == true &&
                Motion.Part(combo, "PART_Popup") is Popup { Child: FrameworkElement menu })
            {
                Motion.Enter(menu, -5);
                return;
            }

            // Visibility belongs to the template. Keep the ring and caption still, even when
            // a radio group changes or the user cycles through all three states quickly.
            if (toggle is not (CheckBox or RadioButton)) return;
            string part = toggle.IsChecked switch { true => "Mark", false => "Box", null => "Dash" };
            if (Motion.Part(toggle, part) is FrameworkElement glyph)
                Motion.Pop(glyph, toggle.IsChecked == false ? .89 : .45);
        }

        private static void Expanded(object sender, RoutedEventArgs e)
        {
            if (sender == e.OriginalSource && sender is Expander { IsVisible: true, IsLoaded: true } expander && Motion.Enabled)
                Motion.Enter(Motion.Part(expander, "Body"), -5);
        }

        // Bind the template parts directly to the native states. This covers mouse capture
        // cancellation and keyboard input without intercepting either input path.
        public static readonly DependencyProperty OpenProperty = DependencyProperty.RegisterAttached(
            "Open", typeof(bool?), typeof(ChoiceMotion), new PropertyMetadata(false, OpenChanged));

        public static bool? GetOpen(DependencyObject target) => (bool?)target.GetValue(OpenProperty);
        public static void SetOpen(DependencyObject target, bool? value) => target.SetValue(OpenProperty, value);

        private static void OpenChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not FrameworkElement arrow) return;
            Motion.Turn(arrow, e.NewValue is true ? 180 : 0);
        }
    }
}
