using System;
using System.Windows;

namespace DeskShelf
{
    internal static class TileLayout
    {
        internal static int ClampGap(int gap) { return Math.Max(0,Math.Min(24,gap)); }
        internal static int Horizontal(ShelfBox box) { return ClampGap(box.HorizontalGap ?? 4); }
        internal static int Vertical(ShelfBox box) { return ClampGap(box.VerticalGap ?? 4); }
        internal static void Apply(ResourceDictionary resources,ShelfBox box)
        {
            resources["TileWidth"]=(double)box.TileWidth;resources["FileIconSize"]=(double)box.IconSize;
            resources["IconTileSize"]=(double)box.IconSize+16;resources["PaneTileHeight"]=(double)box.IconSize+72;
            resources["TileSpacing"]=new Thickness(Horizontal(box)/2.0,Vertical(box)/2.0,Horizontal(box)/2.0,Vertical(box)/2.0);
            resources["FitIconsToPage"]=box.FitIconsToPage;
        }
    }
}
