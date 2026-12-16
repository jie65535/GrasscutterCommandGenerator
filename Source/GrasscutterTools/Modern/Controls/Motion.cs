// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    // Transient effects only. The base values always describe the finished UI, so
    // disabling motion never delays a click or leaves a pane hidden or displaced.
    internal static class Motion
    {
        // An interrupted animation can lose its visual before Completed is raised.
        private static readonly List<WeakReference<AnimationClock>> playing = new();
        internal static string Mode => Settings.Default.MotionMode switch
        {
            "On" => "On", "Off" => "Off", _ => "System"
        };
        internal static bool Enabled => Mode == "On" || (Mode == "System" && SystemParameters.ClientAreaAnimation);

        static Motion()
        {
            SystemParameters.StaticPropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation) && !Enabled) Stop();
            };
            ChoiceMotion.Install();
            ScrollMotion.Install();
        }

        internal static FrameworkElement Part(Control control, string name) =>
            VisualTreeHelper.GetChildrenCount(control) == 0 ? null : control.Template?.FindName(name, control) as FrameworkElement;

        internal static void Select(string mode)
        {
            Settings.Default.MotionMode = mode;
            if (!Enabled) Stop();
        }

        private static void Stop()
        {
            ScrollMotion.Stop();
            foreach (var entry in playing)
                if (entry.TryGetTarget(out var clock)) clock.Controller?.Remove();
            playing.Clear();
        }

        // Delay is part of the clock: a fast second navigation replaces the whole
        // sequence, including any items that have not started moving yet.
        internal static void Play(IAnimatable target, DependencyProperty property, double from, double to,
            int ms, int delay = 0, bool quick = false)
        {
            if (!Enabled) return;
            IEasingFunction ease = quick
                ? new PowerEase { Power = 5, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimationBase effect;
            if (delay > 0)
            {
                var frames = new DoubleAnimationUsingKeyFrames();
                frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.Zero));
                frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(delay)));
                frames.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(ms + delay), ease));
                effect = frames;
            }
            else
            {
                effect = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
            }
            effect.FillBehavior = FillBehavior.Stop;
            var clock = (AnimationClock)effect.CreateClock(true);
            clock.Completed += Finished;
            if (playing.Count >= 64) playing.RemoveAll(entry => !entry.TryGetTarget(out _));
            playing.Add(new WeakReference<AnimationClock>(clock));
            target.ApplyAnimationClock(property, clock, HandoffBehavior.SnapshotAndReplace);
        }

        private static void Finished(object sender, EventArgs e)
        {
            var clock = (AnimationClock)sender;
            playing.RemoveAll(entry => !entry.TryGetTarget(out var target) || target == clock);
            clock.Controller?.Remove();
        }

        internal static void Enter(FrameworkElement element, double distance = 7, int delay = 0)
        {
            if (element == null || !Enabled) return;
            if (element.RenderTransform == Transform.Identity)
                element.RenderTransform = new TranslateTransform();
            if (element.RenderTransform is TranslateTransform { IsFrozen: false } slide && slide.Y == 0)
                Play(slide, TranslateTransform.YProperty, distance, 0, 195, delay);
            if (element.Opacity == 1) Play(element, UIElement.OpacityProperty, .6, 1, 135, delay);
        }

        internal static void Turn(FrameworkElement arrow, double angle)
        {
            if (arrow.RenderTransform == Transform.Identity)
            {
                arrow.RenderTransformOrigin = new Point(.5, .5);
                arrow.RenderTransform = new RotateTransform();
            }
            if (arrow.RenderTransform is RotateTransform { IsFrozen: false } turn &&
                (double)turn.GetAnimationBaseValue(RotateTransform.AngleProperty) != angle)
                Move(arrow, turn, RotateTransform.AngleProperty, angle, 145);
        }

        internal static void ShowClear(Button button, bool visible)
        {
            var next = visible ? Visibility.Visible : Visibility.Collapsed;
            if (button.Visibility == next) return;
            button.Visibility = next;
            if (visible && button.IsLoaded && button.IsVisible && button.IsEnabled && Enabled)
                Play(button, UIElement.OpacityProperty, 0, 1, 90);
        }

        private static void Move(FrameworkElement part, Animatable transform, DependencyProperty property,
            double to, int ms, bool quick = false)
        {
            // The user may reverse direction before the first frame. Always replace
            // the old clock, even if the new endpoint happens to match this frame.
            double from = (double)transform.GetValue(property);
            transform.SetValue(property, to);
            if (part.IsLoaded && part.IsVisible && Enabled && Math.Abs(to - from) > .001)
                Play(transform, property, from, to, ms, quick: quick);
            else if (transform.HasAnimatedProperties)
                transform.BeginAnimation(property, null);
        }

        // The control retains its full hit area. Its template moves only the face.
        // Native IsPressed covers mouse capture, Space and drag-out cancellation.
        public static readonly DependencyProperty PressedProperty = DependencyProperty.RegisterAttached(
            "Pressed", typeof(bool), typeof(Motion), new PropertyMetadata(false, PressedChanged));
        public static bool GetPressed(DependencyObject obj) => (bool)obj.GetValue(PressedProperty);
        public static void SetPressed(DependencyObject obj, bool value) => obj.SetValue(PressedProperty, value);

        private static void PressedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var face = (FrameworkElement)sender;
            if (face.RenderTransform == Transform.Identity)
                face.RenderTransform = new ScaleTransform();
            if (face.RenderTransform is not ScaleTransform { IsFrozen: false } scale) return;
            bool down = (bool)e.NewValue;
            double extent = Math.Max(face.ActualWidth, face.ActualHeight);
            double amount = extent < 26 ? .10 : Math.Min(.05, 3.6 / extent);
            double size = down ? 1 - amount : 1;
            Move(face, scale, ScaleTransform.ScaleXProperty, size, down ? 84 : 155, down);
            Move(face, scale, ScaleTransform.ScaleYProperty, size, down ? 84 : 155, down);
        }

        // Only decorative template layers opt in. Selection and keyboard focus
        // always have an immediate, independent indication.
        public static readonly DependencyProperty HotProperty = DependencyProperty.RegisterAttached(
            "Hot", typeof(bool), typeof(Motion), new PropertyMetadata(false, HotChanged));
        public static bool GetHot(DependencyObject obj) => (bool)obj.GetValue(HotProperty);
        public static void SetHot(DependencyObject obj, bool value) => obj.SetValue(HotProperty, value);

        private static void HotChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var overlay = (FrameworkElement)sender;
            double from = overlay.Opacity;
            bool over = (bool)e.NewValue;
            double to = over ? 1 : 0;
            overlay.Opacity = to;
            if (overlay.IsVisible && overlay.IsLoaded && Enabled && from != to)
                Play(overlay, UIElement.OpacityProperty, from, to, over ? 95 : 165);
            else if (overlay.HasAnimatedProperties)
                overlay.BeginAnimation(UIElement.OpacityProperty, null);
        }

        public static readonly DependencyProperty MarkedProperty = DependencyProperty.RegisterAttached(
            "Marked", typeof(bool), typeof(Motion), new PropertyMetadata(false, MarkedChanged));
        public static bool GetMarked(DependencyObject obj) => (bool)obj.GetValue(MarkedProperty);
        public static void SetMarked(DependencyObject obj, bool value) => obj.SetValue(MarkedProperty, value);

        private static void MarkedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var mark = (FrameworkElement)sender;
            bool selected = (bool)e.NewValue;
            mark.Opacity = selected ? 1 : 0;
            if (!selected || !mark.IsVisible || !mark.IsLoaded || !Enabled) return;
            if (mark.RenderTransform == Transform.Identity)
                mark.RenderTransform = new ScaleTransform();
            if (mark.RenderTransform is ScaleTransform { IsFrozen: false } scale)
                Play(scale, mark.HorizontalAlignment == HorizontalAlignment.Stretch
                    ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty, .18, 1, 160);
        }

        internal static void Pop(FrameworkElement element, double from)
        {
            if (element.RenderTransform == Transform.Identity)
            {
                element.RenderTransformOrigin = new Point(.5, .5);
                element.RenderTransform = new ScaleTransform();
            }
            if (element.RenderTransform is not ScaleTransform { IsFrozen: false } scale) return;
            Play(scale, ScaleTransform.ScaleXProperty, from, 1, 155);
            Play(scale, ScaleTransform.ScaleYProperty, from, 1, 155);
        }

        // One quiet pass of light over the active navigation item.
        internal static void Glint(Button button)
        {
            if (!Enabled || Part(button, "Sweep") is not Border band) return;
            var move = new TranslateTransform(1.4, 0);
            var brush = new LinearGradientBrush { StartPoint = new Point(0,0), EndPoint = new Point(1,.28), RelativeTransform = move };
            brush.GradientStops.Add(new GradientStop(Colors.Transparent, .22));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(130, 255, 252, 220), .47));
            brush.GradientStops.Add(new GradientStop(Colors.Transparent, .72));
            band.Background = brush;
            Play(move, TranslateTransform.XProperty, -.9, 1.4, 450);
        }
    }
}
