using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskShelf
{
    internal static class SelectionHeadlessTests
    {
        static void Layout(FrameworkElement root){root.InvalidateMeasure();root.Measure(new Size(360,420));root.Arrange(new Rect(0,0,360,420));root.UpdateLayout();}
        static Rect Bounds(ListBox files,int index){return FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromIndex(index),files);}
        internal static void Run(Window window,FrameworkElement content,ListBox files,ShelfBox box,string root,Action<bool,string> check)
        {
            var surface=(FrameworkElement)window.FindName("Surface");var header=(FrameworkElement)window.FindName("Header");var band=(FrameworkElement)window.FindName("SelectionBand");
            var sample=files.Items.Cast<ShelfItem>().ToList();var marquee=new MarqueeSelection(files,band);
            Func<Point,DependencyObject> hit=point=>{var result=VisualTreeHelper.HitTest(content,point);return result==null ? null : result.VisualHit;};
            foreach(var point in new[]{new Point(16,96),new Point(344,96),new Point(180,400),files.TranslatePoint(new Point(1,files.ActualHeight-8),content)})
                check(SelectionInput.IsBackground(hit(point),files,surface,header),"marquee input accepts content whitespace at "+point+" including outer pane padding");
            foreach(var point in new[]{new Point(180,50),new Point(8,200),new Point(180,8)})
                check(!SelectionInput.IsBackground(hit(point),files,surface,header),"marquee input leaves header movement and resize edges available at "+point);
            Rect first=Bounds(files,0);var iconPoint=files.TranslatePoint(new Point(first.Left+first.Width/2,first.Top+first.Height/2),content);
            check(!SelectionInput.IsBackground(hit(iconPoint),files,surface,header),"starting on an icon retains ordinary selection and file dragging rather than arming a marquee");
            check(!SelectionInput.IsBackground((DependencyObject)window.FindName("TitleEditor"),files,surface,header) && !SelectionInput.IsBackground((DependencyObject)window.FindName("Search"),files,surface,header) && !SelectionInput.IsBackground((DependencyObject)window.FindName("UndoButton"),files,surface,header),"text editing, search and notice actions never start a marquee");
            var starts=new[]{new Point(16,96),new Point(344,96),new Point(344,400)};
            var ends=new[]{new Point(344,400),new Point(16,400),new Point(16,96)};
            for(int i=0;i<starts.Length;i++)
            {
                files.UnselectAll();marquee.Begin(content.TranslatePoint(starts[i],files),ModifierKeys.None);marquee.Update(content.TranslatePoint(ends[i],files));
                check(files.SelectedItems.Count==6 && band.Visibility==Visibility.Visible,"dragging from "+starts[i]+" across the pane selects all six visible items");
                if(i==0){Layout(content);check(band.ActualWidth>files.ActualWidth-10 && band.ActualHeight>100,"the marquee band is actually laid out across the viewport when a drag begins in pane padding");Save(content,Path.Combine(root,"selection-from-pane-padding-1.75.png"));}marquee.Finish(false);
            }
            Rect fourth=Bounds(files,3);Point rowStart=new Point(-14,fourth.Top+2),rowEnd=new Point(files.ActualWidth+14,fourth.Bottom-2);
            files.UnselectAll();files.SelectedItems.Add(files.Items[0]);marquee.Begin(rowStart,ModifierKeys.Control);marquee.Update(rowEnd);
            check(files.SelectedItems.Count==4 && files.SelectedItems.Contains(files.Items[0]),"Ctrl dragging from outer padding preserves the previous selection and appends the lower row");marquee.Finish(false);
            marquee.Begin(rowStart,ModifierKeys.Control);marquee.Update(rowEnd);check(files.SelectedItems.Count==1 && files.SelectedItems.Contains(files.Items[0]),"Ctrl dragging toggles an already selected row without clearing unrelated items");marquee.Finish(false);
            marquee.Begin(rowStart,ModifierKeys.Shift);marquee.Update(rowEnd);check(files.SelectedItems.Count==4,"Shift dragging from outer padding appends to existing selection");marquee.Finish(false);
            var prior=files.SelectedItems.Cast<ShelfItem>().Select(x=>x.Path).OrderBy(x=>x).ToArray();marquee.Begin(new Point(-12,-4),ModifierKeys.None);marquee.Update(new Point(files.ActualWidth+10,files.ActualHeight+8));marquee.Finish(true);
            check(files.SelectedItems.Cast<ShelfItem>().Select(x=>x.Path).OrderBy(x=>x).SequenceEqual(prior) && band.Visibility==Visibility.Collapsed,"canceling a marquee begun outside the list restores the exact selection and removes its band");
            marquee.Begin(new Point(-12,120),ModifierKeys.None);marquee.Update(new Point(-6,160));check(files.SelectedItems.Count==0,"a drag confined to empty left padding does not select the nearest file by accident");marquee.Finish(false);
            var expanded=Enumerable.Range(0,30).Select(i=>new ShelfItem{Path="C:\\selection-fixtures\\"+i+".txt",Name="框选项目-"+i,Icon=sample[0].Icon}).ToList();files.ItemsSource=expanded;Layout(content);
            var scroll=SelectionInput.Child<ScrollViewer>(files);scroll.ScrollToTop();Layout(content);var scrollbar=SelectionInput.Child<System.Windows.Controls.Primitives.ScrollBar>(scroll);
            check(scrollbar!=null && !SelectionInput.IsBackground(scrollbar,files,surface,header),"scrollbar interaction never arms a selection rectangle");
            marquee.Begin(new Point(-10,0),ModifierKeys.None);marquee.Update(new Point(files.ActualWidth+10,scroll.ViewportHeight-1));int initial=files.SelectedItems.Count;
            scroll.ScrollToVerticalOffset(200);files.UpdateLayout();marquee.Update(new Point(files.ActualWidth+10,scroll.ViewportHeight-1));
            check(scroll.VerticalOffset>0 && files.SelectedItems.Count>initial,"a marquee started in padding retains content coordinates while the list scrolls");marquee.Finish(false);
            box.FitIconsToPage=true;TileLayout.Apply(content.Resources,box);files.ItemsSource=sample;Layout(content);scroll.ScrollToTop();Layout(content);
            marquee.Begin(new Point(-12,-6),ModifierKeys.None);marquee.Update(new Point(files.ActualWidth+12,files.ActualHeight+6));check(files.SelectedItems.Count==6,"the same outside-padding marquee covers all items in adaptive single-page layout");marquee.Finish(false);
            box.FitIconsToPage=false;TileLayout.Apply(content.Resources,box);Layout(content);files.UnselectAll();
        }
        static void Save(FrameworkElement root,string path)
        {var bitmap=new RenderTargetBitmap(630,735,168,168,PixelFormats.Pbgra32);bitmap.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(path))encoder.Save(file);}
    }
}
