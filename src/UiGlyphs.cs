using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Globalization;
using System.ComponentModel;

namespace DeskShelf
{
    // Centre scalar button captions by painted ink, not the font's line box.
    // Explicit panel content keeps its own typography and layout.
    public sealed class InkContentPresenter : ContentPresenter
    {
        protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
        {
            base.OnVisualChildrenChanged(visualAdded, visualRemoved);
            TextBlock label = visualAdded as TextBlock;
            if (label != null)
            {
                label.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
                UiGlyphs.CenterLabelInk(label);
            }
        }
    }
    internal static class UiGlyphs
    {
        internal static int TextInkMeasurements;
        private static readonly DependencyProperty InkAlignedProperty = DependencyProperty.RegisterAttached(
            "InkAligned", typeof(bool), typeof(UiGlyphs), new PropertyMetadata(false));
        private static readonly DependencyPropertyDescriptor TextDescriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        internal const double Stroke = 1.3;
        internal const string OpenShackle = "M 5,7 L 5,4.5 C 5,0.5 11,0.5 11,4.5";
        internal const string ClosedShackle = "M 5,7 L 5,4.5 C 5,0.5 11,0.5 11,4.5 L 11,7";
        internal static readonly Geometry OpenShackleGeometry = FrozenGeometry(OpenShackle);
        internal static readonly Geometry ClosedShackleGeometry = FrozenGeometry(ClosedShackle);
        private static Geometry FrozenGeometry(string data)
        { Geometry geometry = Geometry.Parse(data); geometry.Freeze(); return geometry; }
        internal static FrameworkElement Plus()
        { return Icon("M 8,2 L 8,14 M 2,8 L 14,8"); }
        internal const string TrashData = "M 4,5.25 L 12,5.25 M 6.25,3.5 L 9.75,3.5 M 5.15,6.75 L 5.55,12.2 Q 5.6,12.8 6.25,12.8 L 9.75,12.8 Q 10.4,12.8 10.45,12.2 L 10.85,6.75";
        internal static FrameworkElement Trash()
        { return Icon(TrashData); }
        internal static FrameworkElement Close()
        { return Icon("M 3,3 L 13,13 M 13,3 L 3,13"); }
        // The stroke bounds, not the font's line box, are centred at (8, 8).
        internal const string ChevronRight = "M 5.5,3 L 10.5,8 L 5.5,13";
        internal const string ChevronDown = "M 3,5.5 L 8,10.5 L 13,5.5";
        internal static FrameworkElement Chevron(bool collapsed)
        { return Icon(collapsed ? ChevronRight : ChevronDown); }
        internal const string Sliders = "M 2,4 L 5,4 M 8,4 L 14,4 M 2,8 L 9,8 M 12,8 L 14,8 M 2,12 L 5,12 M 8,12 L 14,12 M 6.5,2.5 L 6.5,5.5 M 10.5,6.5 L 10.5,9.5 M 6.5,10.5 L 6.5,13.5";
        internal const string Arrangement = "M 2,3 H 7 V 7 H 2 Z M 9,3 H 14 V 7 H 9 Z M 2,9 H 7 V 13 H 2 Z M 9,9 H 14 V 13 H 9 Z";
        internal const string AddMark = "M 8,3.5 V 12.5 M 3.5,8 H 12.5";
        internal const string CloseMark = "M 4,4 L 12,12 M 12,4 L 4,12";
        internal const string FolderMark = "M 2,12.5 V 4 Q 2,3 3,3 H 6 L 7.5,5 H 13 Q 14,5 14,6 V 12 Q 14,13 13,13 H 3 Q 2,13 2,12.5 Z";
        internal const string TrayMark = "M 2,9 L 4,4 H 12 L 14,9 V 12 Q 14,13 13,13 H 3 Q 2,13 2,12 Z M 2,9 H 5 L 6.5,10 H 9.5 L 11,9 H 14";
        internal const string LinkMark = "M 6,10 L 4.8,11.2 Q 3.5,12.5 2.2,11.2 Q 1,10 2.2,8.7 L 5,6 Q 6.3,4.7 7.5,6 M 10,6 L 11.2,4.8 Q 12.5,3.5 13.8,4.8 Q 15,6 13.8,7.3 L 11,10 Q 9.7,11.3 8.5,10 M 6,10 L 10,6";
        internal const string DisplayMark = "M 2,3 H 14 V 11 H 2 Z M 8,11 V 13.5 M 5,13.5 H 11";
        internal const string AppearanceMark = "M 8,2 A 6,6 0 1 1 8,14 A 6,6 0 1 1 8,2 Z M 8,2 V 14 M 8,5 L 12,9 M 8,8 L 11.5,11.5";
        internal const string ArchiveMark = "M 2,3 H 14 V 6 H 2 Z M 3,6 V 13 H 13 V 6 M 6.5,8.5 H 9.5";

        internal static FrameworkElement RowIcon(string data)
        {
            var glyph = Icon(data, "MutedBrush");
            glyph.HorizontalAlignment = HorizontalAlignment.Left;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            return glyph;
        }

        internal static FrameworkElement Caption(string title, string data)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
            var glyph = Icon(data); glyph.Margin = new Thickness(0, 0, 6, 0);
            var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center };
            label.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
            CenterLabelInk(label);
            row.Children.Add(glyph);
            row.Children.Add(label);
            return row;
        }
        internal static Rect TextInk(TextBlock label)
        {
            TextInkMeasurements++;
            FormattedText formatted = new FormattedText(label.Text ?? "", CultureInfo.CurrentUICulture, label.FlowDirection,
                new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch), label.FontSize,
                label.Foreground, VisualTreeHelper.GetDpi(label).PixelsPerDip);
            formatted.MaxTextWidth = System.Math.Max(1, label.ActualWidth);
            formatted.MaxLineCount = 1;
            formatted.Trimming = label.TextTrimming;
            return formatted.BuildGeometry(new Point()).Bounds;
        }
        internal static void CenterLabelInk(TextBlock label)
        {
            if ((bool)label.GetValue(InkAlignedProperty)) return;
            label.SetValue(InkAlignedProperty, true);
            string lastSignature = null;
            // CJK fonts have asymmetric ascent/descent space. Align the actual
            // painted letters with the geometry icons, not the font line box.
            System.Action update = delegate
            {
                if (label.ActualHeight <= 0 || label.ActualWidth <= 0 || label.Text.Length == 0) return;
                string signature = label.Text + ":" + label.ActualWidth + ":" + label.ActualHeight + ":" + label.FontFamily + ":" + label.FontSize + ":" + label.FontStyle + ":" + label.FontWeight + ":" + label.FontStretch + ":" + label.TextTrimming + ":" + label.FlowDirection + ":" + VisualTreeHelper.GetDpi(label).PixelsPerDip;
                if (signature == lastSignature) return;
                Rect ink = TextInk(label); if (ink.IsEmpty) return;
                double delta = label.ActualHeight / 2 - (ink.Top + ink.Height / 2);
                TranslateTransform offset = label.RenderTransform as TranslateTransform;
                if (offset == null || System.Math.Abs(offset.Y - delta) > .01) label.RenderTransform = new TranslateTransform(0, delta);
                lastSignature = signature;
            };
            bool observing = false;
            System.EventHandler changed = delegate { update(); };
            label.Loaded += delegate {
                if (!observing) { TextDescriptor.AddValueChanged(label, changed); observing = true; }
                update();
            };
            label.Unloaded += delegate {
                if (observing) { TextDescriptor.RemoveValueChanged(label, changed); observing = false; }
            };
            label.SizeChanged += delegate { update(); };
            if (label.IsLoaded) { TextDescriptor.AddValueChanged(label, changed); observing = true; update(); }
        }
        internal static FrameworkElement Icon(string data, string brushResource = null)
        {
            Grid glyph = new Grid { Width = 16, Height = 16, IsHitTestVisible = false, UseLayoutRounding = false, SnapsToDevicePixels = false };
            Path path = new Path { Data = Geometry.Parse(data), Width = 16, Height = 16, Stretch = Stretch.None,
                StrokeThickness = Stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            if (brushResource == null) path.SetBinding(Path.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
            else path.SetResourceReference(Path.StrokeProperty, brushResource);
            glyph.Children.Add(path); return glyph;
        }
    }
}
