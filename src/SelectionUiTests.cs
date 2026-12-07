using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DeskShelf
{
    internal static class SelectionUiTests
    {
        internal static async Task Run(CollectionWindow pane, string fixtures, string output, Action<bool,string> check)
        {
            pane.Window.UpdateLayout(); var first = (ListBoxItem)pane.Files.ItemContainerGenerator.ContainerFromIndex(0); var second = (ListBoxItem)pane.Files.ItemContainerGenerator.ContainerFromIndex(1); var third = (ListBoxItem)pane.Files.ItemContainerGenerator.ContainerFromIndex(2);
            Point a = first.TranslatePoint(new Point(), pane.Files), b = second.TranslatePoint(new Point(), pane.Files), c = third.TranslatePoint(new Point(), pane.Files);
            check(Math.Abs(b.X-a.X-first.ActualWidth-TileLayout.Horizontal(pane.Box))<.1,"file cards retain their configured gap when adjacent cards are selected");
            var name = (TextBlock)Part(first,"FileName"); var status = (TextBlock)Part(first,"FileStatus");
            check(name.Height == 40 && name.LineHeight == 20 && status.Visibility == Visibility.Collapsed, "existing files reserve two complete text lines and show no missing-file label");
            pane.BeginSelection(new Point(0,0), ModifierKeys.None); pane.UpdateSelection(new Point(b.X + second.ActualWidth,b.Y + second.ActualHeight));
            check(pane.Files.SelectedItems.Count == 2 && pane.Find<FrameworkElement>("SelectionBand").Visibility == Visibility.Visible, "background rectangle selects every intersecting file card"); UiTests.Capture(pane.Window,Path.Combine(output,"文件框选与间距.png")); pane.FinishSelection(false);
            pane.BeginSelection(new Point(c.X-1,c.Y-1),ModifierKeys.Control); pane.UpdateSelection(new Point(c.X+third.ActualWidth,c.Y+third.ActualHeight)); pane.FinishSelection(false);
            check(pane.Files.SelectedItems.Count==3,"Ctrl rectangle appends files without clearing existing selection");
            pane.BeginSelection(new Point(0,0),ModifierKeys.Control); pane.UpdateSelection(new Point(a.X+first.ActualWidth,a.Y+first.ActualHeight)); pane.FinishSelection(false);
            check(pane.Files.SelectedItems.Count==2 && !first.IsSelected,"Ctrl rectangle removes previously selected files");
            var before=pane.Files.SelectedItems.Cast<ShelfItem>().Select(item=>item.Path).ToArray(); pane.BeginSelection(new Point(0,0),ModifierKeys.None); pane.UpdateSelection(new Point(a.X+first.ActualWidth,a.Y+first.ActualHeight)); pane.FinishSelection(true);
            check(pane.Files.SelectedItems.Cast<ShelfItem>().Select(item=>item.Path).OrderBy(path=>path).SequenceEqual(before.OrderBy(path=>path)) && pane.Find<FrameworkElement>("SelectionBand").Visibility==Visibility.Collapsed,"canceling a rectangle restores previous selection and removes the overlay"); pane.Files.UnselectAll();
            string missing=Path.Combine(fixtures,"已经移走的文件-名称需要完整两行显示.xlsx"); pane.Box.Links.Add(missing); pane.Refresh(); await Until(()=>pane.Items.Any(item=>item.Path==missing));
            var missingItem=pane.Files.Items.Cast<ShelfItem>().Single(item=>item.Path==missing); pane.Files.ScrollIntoView(missingItem); pane.Window.UpdateLayout();
            var row=(ListBoxItem)pane.Files.ItemContainerGenerator.ContainerFromItem(missingItem); var missingStatus=(TextBlock)Part(row,"FileStatus"); Point origin=missingStatus.TranslatePoint(new Point(),row);
            check(missingStatus.Visibility==Visibility.Visible && origin.Y+missingStatus.ActualHeight<=row.ActualHeight,"missing status fits completely below the filename without clipping half a line"); UiTests.Capture(pane.Window,Path.Combine(output,"文件名与失效状态-完整显示.png"));
            pane.Box.Links.Remove(missing); pane.Refresh(); await Until(()=>pane.Files.Items.Count==6); var scroll=Child<ScrollViewer>(pane.Files); scroll.ScrollToTop(); pane.Files.UpdateLayout();
            var extras=Enumerable.Range(0,18).Select(index=>Path.Combine(fixtures,"滚动框选-"+index+".txt")).ToArray(); foreach(var path in extras) File.WriteAllText(path,"selection scroll fixture"); pane.Box.Links.AddRange(extras); pane.Refresh(); await Until(()=>pane.Files.Items.Count==24); pane.Window.UpdateLayout();
            pane.BeginSelection(new Point(0,0),ModifierKeys.None); pane.UpdateSelection(new Point(90,scroll.ViewportHeight-1)); scroll.ScrollToVerticalOffset(250); pane.Files.UpdateLayout(); pane.UpdateSelection(new Point(90,scroll.ViewportHeight-1));
            check(scroll.VerticalOffset>0 && pane.Files.SelectedItems.Count>=4,"selection rectangle retains content coordinates when the file grid scrolls"); pane.FinishSelection(false); pane.Files.UnselectAll(); pane.Box.Links.RemoveAll(path=>extras.Contains(path)); pane.Refresh(); await Until(()=>pane.Files.Items.Count==6); scroll.ScrollToTop(); pane.Files.UpdateLayout();
        }
        static async Task Until(Func<bool> condition) { var deadline=DateTime.UtcNow.AddSeconds(5); while(!condition() && DateTime.UtcNow<deadline) await Task.Delay(100); if(!condition()) throw new Exception("Selection fixture did not refresh."); }
        static FrameworkElement Part(DependencyObject parent,string name)
        { var element=parent as FrameworkElement; if(element!=null && element.Name==name)return element; for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var found=Part(VisualTreeHelper.GetChild(parent,i),name);if(found!=null)return found;}return null; }
        static T Child<T>(DependencyObject parent) where T:DependencyObject
        { if(parent is T)return (T)parent;for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var found=Child<T>(VisualTreeHelper.GetChild(parent,i));if(found!=null)return found;}return null; }
    }
}
