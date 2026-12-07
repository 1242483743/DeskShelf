using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DeskShelf
{
    // Align the inside and outside edges to physical pixels, including the
    // element's fractional offset within its window at non-integer DPI scales.
    public sealed class InputOutline : Border
    {
        internal Rect InkBounds { get; private set; }
        Matrix placement = Matrix.Identity;
        public InputOutline() { LayoutUpdated += delegate { var next = DevicePlacement(); if (next != placement) { placement = next; InvalidateVisual(); } }; }
        Matrix DevicePlacement()
        {
            var source = PresentationSource.FromVisual(this); if (source == null || source.CompositionTarget == null) return Matrix.Identity;
            var root = source.RootVisual as Visual; if (root == null) return Matrix.Identity;
            var transform = TransformToAncestor(root); var dpi = source.CompositionTarget.TransformToDevice;
            Point origin = dpi.Transform(transform.Transform(new Point())), x = dpi.Transform(transform.Transform(new Point(1, 0))), y = dpi.Transform(transform.Transform(new Point(0, 1)));
            return new Matrix(Math.Max(.01, Math.Abs(x.X - origin.X)), 0, 0, Math.Max(.01, Math.Abs(y.Y - origin.Y)), origin.X, origin.Y);
        }
        protected override void OnRender(DrawingContext dc)
        {
            placement = DevicePlacement(); double sx = placement.M11, sy = placement.M22;
            double stroke = Math.Max(1, Math.Round(BorderThickness.Left * Math.Min(sx, sy), MidpointRounding.AwayFromZero)) / Math.Min(sx, sy);
            // Keep a physical pixel clear of the layout clip. A fixed-height
            // ComboBox can clip the last pixel even when its child rounds up.
            double left = (Math.Ceiling(placement.OffsetX - .000001) + 1 - placement.OffsetX) / sx + stroke / 2;
            double top = (Math.Ceiling(placement.OffsetY - .000001) + 1 - placement.OffsetY) / sy + stroke / 2;
            double right = (Math.Floor(placement.OffsetX + ActualWidth * sx + .000001) - 1 - placement.OffsetX) / sx - stroke / 2;
            double bottom = (Math.Floor(placement.OffsetY + ActualHeight * sy + .000001) - 1 - placement.OffsetY) / sy - stroke / 2;
            InkBounds = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
            if (InkBounds.Width <= 0 || InkBounds.Height <= 0 || BorderBrush == null) return;
            double radius = Math.Max(0, CornerRadius.TopLeft - stroke / 2);
            dc.DrawRoundedRectangle(null, new Pen(BorderBrush, stroke), InkBounds, radius, radius);
        }
    }

}
