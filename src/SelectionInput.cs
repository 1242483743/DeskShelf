using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DeskShelf
{
    internal static class SelectionInput
    {
        internal static bool IsBackground(DependencyObject source,ListBox files,FrameworkElement surface,FrameworkElement header)
        {
            if(source==null || ItemsControl.ContainerFromElement(files,source)!=null)return false;
            bool inside=false;
            for(var at=source;at!=null;at=Parent(at))
            {
                if(at==header || at is ScrollBar || at is Thumb || at is ButtonBase || at is TextBoxBase || at is MenuItem || at is ContextMenu)return false;
                var element=at as FrameworkElement;
                if(element!=null && (element.Name=="SearchBar" || element.Name=="NoticeBar"))return false;
                if(at==surface)inside=true;
            }
            return inside;
        }
        static DependencyObject Parent(DependencyObject value)
        {return value is Visual ? VisualTreeHelper.GetParent(value) : LogicalTreeHelper.GetParent(value);}
        internal static T Child<T>(DependencyObject parent) where T:DependencyObject
        {
            if(parent is T)return (T)parent;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var child=Child<T>(VisualTreeHelper.GetChild(parent,i));if(child!=null)return child;}return null;
        }
    }
    // Operates on detached controls too, so padding, transforms and real selection
    // behavior can be checked without creating an HWND or using the mouse.
    internal sealed class MarqueeSelection
    {
        readonly ListBox files;
        readonly FrameworkElement band;
        Point start;
        double startOffset;
        ModifierKeys modifiers;
        HashSet<string> before;
        ScrollViewer scroll;
        internal bool Armed,Active;
        internal MarqueeSelection(ListBox files,FrameworkElement band){this.files=files;this.band=band;}
        internal void Begin(Point point,ModifierKeys keys)
        {
            Finish(false);scroll=SelectionInput.Child<ScrollViewer>(files);start=point;startOffset=scroll==null ? 0 : scroll.VerticalOffset;modifiers=keys;
            before=new HashSet<string>(files.SelectedItems.Cast<ShelfItem>().Select(x=>x.Path),StringComparer.OrdinalIgnoreCase);Armed=true;Active=false;
            if((keys&(ModifierKeys.Control|ModifierKeys.Shift))==0)files.UnselectAll();
        }
        internal void Update(Point point)
        {
            if(!Armed)return;
            if(!Active && Math.Abs(point.X-start.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            Active=true;
            double width=scroll==null ? files.ActualWidth : scroll.ViewportWidth,height=scroll==null ? files.ActualHeight : scroll.ViewportHeight,offset=scroll==null ? 0 : scroll.VerticalOffset;
            var origin=new Point(start.X,start.Y+startOffset);
            var end=new Point(Math.Max(0,Math.Min(width,point.X)),Math.Max(0,Math.Min(height,point.Y))+offset);
            var bounds=new Rect(origin,end);var visible=Rect.Intersect(bounds,new Rect(0,offset,Math.Max(0,width),Math.Max(0,height)));
            band.Visibility=visible.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            if(!visible.IsEmpty){Canvas.SetLeft(band,visible.Left);Canvas.SetTop(band,visible.Top-offset);band.Width=visible.Width;band.Height=visible.Height;}
            for(int i=0;i<files.Items.Count;i++)
            {
                var row=files.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;var item=files.Items[i] as ShelfItem;if(row==null || item==null)continue;
                var tile=FileTilePanel.Bounds(row,files);tile.Y+=offset;
                bool hit=bounds.Width>0 && bounds.Height>0 && bounds.IntersectsWith(tile),previous=before.Contains(item.Path);
                bool selected=(modifiers&ModifierKeys.Control)!=0 ? previous!=hit : (modifiers&ModifierKeys.Shift)!=0 ? previous||hit : hit;
                if(row.IsSelected!=selected)row.IsSelected=selected;
            }
        }
        internal void Scroll(Point point)
        {
            if(!Active || scroll==null)return;
            double step=point.Y<18 ? -12 : point.Y>scroll.ViewportHeight-18 ? 12 : 0;
            if(step!=0){scroll.ScrollToVerticalOffset(scroll.VerticalOffset+step);files.UpdateLayout();Update(point);}
        }
        internal void Finish(bool cancel)
        {
            if(!Armed)return;Armed=Active=false;band.Visibility=Visibility.Collapsed;
            if(cancel){files.UnselectAll();foreach(ShelfItem item in files.Items)if(before.Contains(item.Path))files.SelectedItems.Add(item);}
            before=null;scroll=null;
        }
    }
}
