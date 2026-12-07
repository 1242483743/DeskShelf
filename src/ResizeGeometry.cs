using System;
using System.Drawing;

namespace DeskShelf
{
    [Flags] internal enum ResizeEdges
    {
        None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8,
        TopLeft = Top | Left, TopRight = Top | Right,
        BottomLeft = Bottom | Left, BottomRight = Bottom | Right
    }
    // The opposite edges remain anchored in physical pixels. Only the active
    // axes use logical dimensions for size limits and alignment detents.
    internal static class ResizeGeometry
    {
        internal static bool Horizontal(ResizeEdges edges) { return (edges & (ResizeEdges.Left | ResizeEdges.Right)) != 0; }
        internal static bool Vertical(ResizeEdges edges) { return (edges & (ResizeEdges.Top | ResizeEdges.Bottom)) != 0; }
        internal static void RawSize(Native.Rect anchor, Native.Point start, Native.Point cursor, double scale, ResizeEdges edges, out double width, out double height)
        {
            width = (anchor.Right - anchor.Left + ((edges & ResizeEdges.Left) != 0 ? start.X - cursor.X : (edges & ResizeEdges.Right) != 0 ? cursor.X - start.X : 0)) / scale;
            height = (anchor.Bottom - anchor.Top + ((edges & ResizeEdges.Top) != 0 ? start.Y - cursor.Y : (edges & ResizeEdges.Bottom) != 0 ? cursor.Y - start.Y : 0)) / scale;
        }
        internal static void Maximum(Native.Rect anchor, Rectangle work, double scale, ResizeEdges edges, out double width, out double height)
        {
            width = Horizontal(edges) ? Math.Min(1400, Math.Max(1, (edges & ResizeEdges.Left) != 0 ? anchor.Right - work.Left : work.Right - anchor.Left) / scale) : (anchor.Right - anchor.Left) / scale;
            height = Vertical(edges) ? Math.Min(1600, Math.Max(1, (edges & ResizeEdges.Top) != 0 ? anchor.Bottom - work.Top : work.Bottom - anchor.Top) / scale) : (anchor.Bottom - anchor.Top) / scale;
        }
        internal static Native.Rect FromSize(Native.Rect anchor, Rectangle work, double scale, ResizeEdges edges, double width, double height)
        {
            double maximumWidth, maximumHeight; Maximum(anchor, work, scale, edges, out maximumWidth, out maximumHeight);
            var result = anchor;
            if (Horizontal(edges))
            {
                int pixels = Math.Max(1, (int)Math.Round(Math.Max(Math.Min(240, maximumWidth), Math.Min(maximumWidth, width)) * scale));
                if ((edges & ResizeEdges.Left) != 0) result.Left = anchor.Right - pixels; else result.Right = anchor.Left + pixels;
            }
            if (Vertical(edges))
            {
                int pixels = Math.Max(1, (int)Math.Round(Math.Max(Math.Min(180, maximumHeight), Math.Min(maximumHeight, height)) * scale));
                if ((edges & ResizeEdges.Top) != 0) result.Top = anchor.Bottom - pixels; else result.Bottom = anchor.Top + pixels;
            }
            return result;
        }
    }
}
