using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DeskShelf
{
    internal static class NoticeLayoutTests
    {
        static void Layout(FrameworkElement content,Size size){content.InvalidateMeasure();content.Measure(size);content.Arrange(new Rect(new Point(),size));content.UpdateLayout();}
        internal static void Run(Window window,FrameworkElement content,ListBox files,ShelfBox box,string root,Action<bool,string> check)
        {
            var area=(FrameworkElement)window.FindName("FileArea");var notice=(FrameworkElement)window.FindName("NoticeBar");var text=(TextBlock)window.FindName("Notice");var undo=(Button)window.FindName("UndoButton");
            var scroll=SelectionInput.Child<ScrollViewer>(files);var icon=files.Items.Cast<ShelfItem>().First().Icon;
            var savedItems=files.Items.Cast<ShelfItem>().ToList();bool savedFit=box.FitIconsToPage;double savedOffset=scroll.VerticalOffset;string savedText=text.Text;var savedUndo=undo.Visibility;
            foreach(var size in new[]{new Size(360,420),new Size(620,660),new Size(340,240)})
            foreach(bool fit in new[]{false,true})foreach(int count in new[]{4,10,25})
            {
                box.FitIconsToPage=fit;TileLayout.Apply(content.Resources,box);files.ItemsSource=Enumerable.Range(0,count).Select(i=>new ShelfItem{Path="C:\\notice-fixtures\\"+i+".xlsx",Name="表格文件-"+i+".xlsx",Icon=icon}).ToList();
                notice.Visibility=Visibility.Collapsed;Layout(content,size);scroll.ScrollToVerticalOffset(fit ? 0 : 20);Layout(content,size);
                var viewport=new Size(area.ActualWidth,area.ActualHeight);double offset=scroll.VerticalOffset;var original=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToArray();
                foreach(bool longMessage in new[]{false,true})
                {
                    text.Text=longMessage ? String.Concat(Enumerable.Repeat("文件正在使用，无法完成操作。",20)) : "已移动 1 项。";undo.Visibility=longMessage ? Visibility.Collapsed : Visibility.Visible;notice.Visibility=Visibility.Visible;Layout(content,size);
                    var shown=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToArray();
                    check(viewport==new Size(area.ActualWidth,area.ActualHeight) && original.SequenceEqual(shown) && Math.Abs(offset-scroll.VerticalOffset)<.01 && notice.ActualHeight<=28.1,"a "+(longMessage ? "long error" : "short undo")+" notice preserves all "+count+" icon bounds, scale and scroll offset in "+(fit ? "adaptive" : "normal")+" mode at "+size.Width+" × "+size.Height);
                    notice.Visibility=Visibility.Collapsed;Layout(content,size);var hidden=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToArray();check(original.SequenceEqual(hidden),"dismissing that notice cannot reflow or resize the file grid");
                }
            }
            notice.Visibility=Visibility.Collapsed;text.Text=savedText;undo.Visibility=savedUndo;box.FitIconsToPage=savedFit;TileLayout.Apply(content.Resources,box);files.ItemsSource=savedItems;Layout(content,new Size(360,420));scroll.ScrollToVerticalOffset(savedOffset);Layout(content,new Size(360,420));
        }
    }
}
