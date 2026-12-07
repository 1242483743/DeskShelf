using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DeskShelf
{
    internal sealed class SettingsMotion
    {
        readonly FrameworkElement layer;
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly TranslateTransform offset = new TranslateTransform();
        readonly double hiddenScale, hiddenOffset;
        int version;

        internal SettingsMotion(FrameworkElement layer, FrameworkElement content, double hiddenScale, double hiddenOffset)
        {
            this.layer = layer;
            this.hiddenScale = hiddenScale;
            this.hiddenOffset = hiddenOffset;
            var transform = new TransformGroup();
            transform.Children.Add(scale);
            transform.Children.Add(offset);
            content.RenderTransformOrigin = new Point(.5, .5);
            content.RenderTransform = transform;
        }

        internal void SetVisible(bool visible, bool animate, int milliseconds, Action finished = null)
        {
            int token = ++version;
            bool collapsed = layer.Visibility != Visibility.Visible;
            double fromOpacity = collapsed ? 0 : layer.Opacity;
            double fromScale = collapsed ? hiddenScale : scale.ScaleX;
            double fromOffset = collapsed ? hiddenOffset : offset.Y;
            layer.IsHitTestVisible = visible;
            if (visible) layer.Visibility = Visibility.Visible;
            if (!animate || (!visible && collapsed))
            {
                Reset(visible);
                if (finished != null) finished();
                return;
            }

            double targetScale = visible ? 1 : hiddenScale;
            double targetOffset = visible ? 0 : hiddenOffset;
            var fade = Animate(fromOpacity, visible ? 1 : 0, milliseconds);
            fade.Completed += delegate
            {
                if (token != version) return;
                Reset(visible);
                if (finished != null) finished();
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Animate(fromScale, targetScale, milliseconds));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Animate(fromScale, targetScale, milliseconds));
            offset.BeginAnimation(TranslateTransform.YProperty, Animate(fromOffset, targetOffset, milliseconds));
            layer.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        void Reset(bool visible)
        {
            layer.BeginAnimation(UIElement.OpacityProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            offset.BeginAnimation(TranslateTransform.YProperty, null);
            layer.Opacity = 1;
            scale.ScaleX = scale.ScaleY = 1;
            offset.Y = 0;
            layer.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        static DoubleAnimation Animate(double from, double to, int milliseconds)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        }
    }

    internal sealed class AdvancedReveal : Decorator
    {
        static readonly DependencyProperty FractionProperty = DependencyProperty.Register("Fraction", typeof(double), typeof(AdvancedReveal),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));
        int version;
        internal bool Expanded { get; private set; }

        internal AdvancedReveal() { Visibility = Visibility.Collapsed; ClipToBounds = true; IsHitTestVisible = false; }

        internal void SetExpanded(bool expanded, bool animate)
        {
            double start = (double)GetValue(FractionProperty), end = expanded ? 1 : 0;
            int token = ++version;
            Expanded = expanded;
            IsEnabled = IsHitTestVisible = expanded;
            if (!animate || Math.Abs(end - start) < .001) { Complete(end); return; }
            Visibility = Visibility.Visible;
            var transition = new DoubleAnimation(start, end, TimeSpan.FromMilliseconds(Math.Max(60, 180 * Math.Abs(start - end))))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } };
            transition.Completed += delegate { if (token == version) Complete(end); };
            BeginAnimation(FractionProperty, transition);
        }

        void Complete(double fraction)
        {
            BeginAnimation(FractionProperty, null);
            SetValue(FractionProperty, fraction);
            Visibility = fraction == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        protected override Size MeasureOverride(Size available)
        {
            if (Child == null) return new Size();
            Child.Measure(new Size(available.Width, Double.PositiveInfinity));
            return new Size(Child.DesiredSize.Width, Child.DesiredSize.Height * (double)GetValue(FractionProperty));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (Child != null) Child.Arrange(new Rect(0, 0, finalSize.Width, Child.DesiredSize.Height));
            return finalSize;
        }
    }
}
