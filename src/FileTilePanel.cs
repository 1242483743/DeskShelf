using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DeskShelf
{
    internal sealed class PageGrid
    {
        internal int Columns, Rows;
        internal double Scale, StepX, StepY, Width, Height;
        internal static PageGrid Fit(int count, double width, double height, double cellWidth, double cellHeight)
        {
            if (count <= 0 || width <= 0 || height <= 0 || cellWidth <= 0 || cellHeight <= 0) return null;
            // A small inset absorbs fractional-DPI rounding at the viewport edge.
            double w = Math.Max(.01, width - 4), h = Math.Max(.01, height - 4);
            var best = new PageGrid(); double aspectError = Double.MaxValue;
            for (int columns = 1; columns <= count; columns++)
            {
                int rows = (count + columns - 1) / columns;
                double scale = Math.Min(1.25, Math.Min(w / (columns * cellWidth), h / (rows * cellHeight)));
                double error = Math.Abs(Math.Log((columns * cellWidth / (rows * cellHeight)) / (w / h)));
                if (scale > best.Scale + .000001 || (Math.Abs(scale - best.Scale) <= .000001 && error < aspectError))
                { best.Columns = columns; best.Rows = rows; best.Scale = scale; aspectError = error; }
            }
            double gapX = best.Columns <= 1 ? 0 : Math.Min(16, Math.Max(0, (w - best.Columns * cellWidth * best.Scale) / (best.Columns - 1)));
            double gapY = best.Rows <= 1 ? 0 : Math.Min(16, Math.Max(0, (h - best.Rows * cellHeight * best.Scale) / (best.Rows - 1)));
            best.StepX = cellWidth * best.Scale + gapX; best.StepY = cellHeight * best.Scale + gapY;
            best.Width = best.Columns * cellWidth * best.Scale + (best.Columns - 1) * gapX;
            best.Height = best.Rows * cellHeight * best.Scale + (best.Rows - 1) * gapY;
            return best;
        }
    }

    // Center the grid horizontally while keeping its first row at the top.
    // Normal grids retain WrapPanel row heights and overflow scrolling.
    public sealed class FileTilePanel : WrapPanel
    {
        public static readonly DependencyProperty FitToPageProperty = DependencyProperty.Register("FitToPage", typeof(bool), typeof(FileTilePanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty ViewportHeightProperty = DependencyProperty.Register("ViewportHeight", typeof(double), typeof(FileTilePanel), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public bool FitToPage { get { return (bool)GetValue(FitToPageProperty); } set { SetValue(FitToPageProperty, value); } }
        public double ViewportHeight { get { return (double)GetValue(ViewportHeightProperty); } set { SetValue(ViewportHeightProperty, value); } }
        double naturalHeight, cellWidth, cellHeight;
        Transform tileScale = Transform.Identity;
        double lastScale = 1;
        protected override Size MeasureOverride(Size constraint)
        {
            Size natural = base.MeasureOverride(constraint); naturalHeight = natural.Height;
            cellWidth = InternalChildren.Cast<FrameworkElement>().Select(c => c.DesiredSize.Width-c.Margin.Left-c.Margin.Right+4).DefaultIfEmpty(0).Max();
            cellHeight = InternalChildren.Cast<FrameworkElement>().Select(c => c.DesiredSize.Height-c.Margin.Top-c.Margin.Bottom+4).DefaultIfEmpty(0).Max();
            double width = Double.IsInfinity(constraint.Width) ? natural.Width : constraint.Width;
            bool fit = FitToPage && InternalChildren.Count > 0 && ViewportHeight > 0;
            return new Size(width, fit ? ViewportHeight : Math.Max(natural.Height, ViewportHeight));
        }
        protected override Size ArrangeOverride(Size finalSize)
        {
            var grid = FitToPage ? PageGrid.Fit(InternalChildren.Count, finalSize.Width, finalSize.Height, cellWidth, cellHeight) : null;
            SetScale(grid == null ? 1 : grid.Scale);
            if (grid == null)
            {
                base.ArrangeOverride(new Size(finalSize.Width, naturalHeight));
                double usedWidth=InternalChildren.Cast<FrameworkElement>().Select(child=>LayoutInformation.GetLayoutSlot(child).Right).DefaultIfEmpty(0).Max();
                double offset = Math.Max(0, (finalSize.Width - usedWidth) / 2);
                if (offset > .001) foreach (UIElement child in InternalChildren)
                { Rect slot = LayoutInformation.GetLayoutSlot((FrameworkElement)child); slot.X += offset; child.Arrange(slot); }
            }
            else
            {
                double x = Math.Max(0, (finalSize.Width - grid.Width) / 2) + 2 * grid.Scale;
                for (int i = 0; i < InternalChildren.Count; i++)
                {
                    var child=(FrameworkElement)InternalChildren[i];
                    child.Arrange(new Rect(x+(i%grid.Columns)*grid.StepX-child.Margin.Left,(i/grid.Columns)*grid.StepY+2-child.Margin.Top,child.DesiredSize.Width,child.DesiredSize.Height));
                }
            }
            return finalSize;
        }
        void SetScale(double scale)
        {
            if (Math.Abs(scale - lastScale) > .0000001)
            { lastScale = scale; var transform = new ScaleTransform(scale, scale); transform.Freeze(); tileScale = transform; }
            foreach (UIElement child in InternalChildren) if (!Object.ReferenceEquals(child.RenderTransform, tileScale)) child.RenderTransform = tileScale;
        }
        internal static Rect Bounds(FrameworkElement tile, Visual target)
        { return tile.TransformToAncestor(target).TransformBounds(new Rect(0, 0, tile.ActualWidth, tile.ActualHeight)); }
    }
}
