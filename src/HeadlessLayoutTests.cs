using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskShelf
{
    // Measures detached visuals and renders bitmaps only. Never creates or shows an HWND.
    internal static class HeadlessLayoutTests
    {
        internal static void Run(string root,Action<bool,string> check)
        {
            if(Application.Current==null){var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};DesktopUi.Install(application);}
            FileMenuTests.Run(check);
            ThemeAppearanceTests.Run(root, check);
            SettingsMotionTests.Run(check);
            InteractionRegressionTests.Run(root,check);
            BackupHeadlessTests.Run(root,check);
            var window=Program.LoadWindow("BoxWindow.xaml");var box=new ShelfBox{Name="项目"};DesktopUi.Apply(window,new ShelfState{ThemeId="sky",ReduceMotion=true});TileLayout.Apply(window.Resources,box);
            var files=(ListBox)window.FindName("Files");var content=(FrameworkElement)window.Content;
            ((TextBlock)window.FindName("BoxName")).Text="项目";((TextBlock)window.FindName("ModeLabel")).Text="文件夹收纳";((TextBlock)window.FindName("Count")).Text="4";((Image)window.FindName("BoxIcon")).Source=DesktopUi.Icon();((Button)window.FindName("FoldButton")).Content=DesktopUi.Glyph("M 3,10.5 L 8,5.5 L 13,10.5");((FrameworkElement)window.FindName("Empty")).Visibility=Visibility.Collapsed;
            window.Content=null;content.Resources=window.Resources;content.SetValue(TextElement.FontFamilyProperty,window.FontFamily);content.SetValue(TextElement.FontSizeProperty,window.FontSize);
            var items=new List<ShelfItem>();foreach(string name in new[]{"DQ112-Osmo360供电底座BOM-20261007.xlsx","NO104-Nano2供电底座BOM-20261007.xlsx","产品资料.txt","说明记录.txt"}){string path=Path.Combine(root,name);File.WriteAllText(path,"offscreen layout fixture");items.Add(ShelfItem.FromPath(path));}files.ItemsSource=items;Layout(content);
            CheckTransferAppearance(window, content, files, check);
            var appMark=(Border)window.FindName("ColorMark");var appIcon=(Image)window.FindName("BoxIcon");
            check(appMark.Background is SolidColorBrush && ((SolidColorBrush)appMark.Background).Color.A==0 && appMark.BorderThickness==new Thickness(0) && appIcon.ActualWidth==28 && appIcon.ActualHeight==28,"the pane header gives the app icon a full 28px area without a second background tile or border");
            var first=(ListBoxItem)files.ItemContainerGenerator.ContainerFromIndex(0);var second=(ListBoxItem)files.ItemContainerGenerator.ContainerFromIndex(1);var fourth=(ListBoxItem)files.ItemContainerGenerator.ContainerFromIndex(3);
            var originalBounds = FileTilePanel.Bounds(first, files);
            var outline = Part(first, "FolderDropOutline");
            first.Tag = "FolderDropTarget"; Layout(content);
            check(outline.Visibility == Visibility.Visible && !outline.IsHitTestVisible && FileTilePanel.Bounds(first, files) == originalBounds,
                "a folder drop target highlights its real tile without stealing drag hit tests or shifting the grid");
            first.ClearValue(FrameworkElement.TagProperty); Layout(content);
            check(outline.Visibility == Visibility.Collapsed, "leaving a folder drop target clears the highlight");
            Point a=first.TranslatePoint(new Point(),files),b=second.TranslatePoint(new Point(),files),d=fourth.TranslatePoint(new Point(),files);
            check(Math.Abs(b.X-a.X-first.ActualWidth-4)<.1 && Math.Abs(d.Y-a.Y-first.ActualHeight-4)<.1,"offscreen layout applies compact horizontal and vertical gaps to the actual file grid");
            var title=(TextBlock)Part(first,"FileName");var status=(TextBlock)Part(first,"FileStatus");Point titleOrigin=title.TranslatePoint(new Point(),first);
            check(Math.Abs(first.ActualHeight-104)<.1 && title.Height==40 && title.LineHeight==20 && status.Visibility==Visibility.Collapsed && titleOrigin.Y+title.ActualHeight<=first.ActualHeight,"healthy icon cards use compact height while keeping two complete filename lines");
            var renameLayer=(FrameworkElement)window.FindName("FileRenameLayer");var filenameEditor=(TextBox)window.FindName("FileNameEditor");var fileArea=(FrameworkElement)window.FindName("FileArea");
            check(title.FontSize == 13.5 && title.FontWeight == FontWeights.Normal && filenameEditor.FontSize == title.FontSize && filenameEditor.FontWeight == title.FontWeight,
                "filenames and their inline editor use the same regular-weight body type");
            title.Visibility=Visibility.Hidden;renameLayer.Visibility=Visibility.Visible;filenameEditor.Text="DQ112-Osmo360供电底座.xlsx";
            var renameBounds=FileRenameLayout.Place(FileTilePanel.Bounds(title,fileArea),new Size(fileArea.ActualWidth,fileArea.ActualHeight));Canvas.SetLeft(filenameEditor,renameBounds.Left);Canvas.SetTop(filenameEditor,renameBounds.Top);filenameEditor.Width=renameBounds.Width;filenameEditor.Height=renameBounds.Height;Layout(content);
            var actualEditor=FileTilePanel.Bounds(filenameEditor,fileArea);check(actualEditor.Left>=0 && actualEditor.Top>=0 && actualEditor.Right<=fileArea.ActualWidth+.1 && actualEditor.Bottom<=fileArea.ActualHeight+.1 && filenameEditor.TextWrapping==TextWrapping.Wrap,"the actual themed inline filename editor fits the visible pane without clipping its bottom border");
            Save(content,Path.Combine(root,"inline-file-rename-1.75.png"),1.75);Save(content,Path.Combine(root,"inline-file-rename-2.25.png"),2.25);renameLayer.Visibility=Visibility.Collapsed;title.Visibility=Visibility.Visible;Layout(content);
            first.IsSelected=true;second.IsSelected=true;Layout(content);Point selectedOrigin=title.TranslatePoint(new Point(),first);check(selectedOrigin==titleOrigin && second.TranslatePoint(new Point(),files).X-first.TranslatePoint(new Point(),files).X-first.ActualWidth>=3.9,"selected adjacent cards retain their gap and do not shift filename layout");
            foreach(double scale in new[]{1.0,1.5,1.75,2.25})Save(content,Path.Combine(root,"spacing-compact-"+scale.ToString(System.Globalization.CultureInfo.InvariantCulture)+".png"),scale);
            var tileBounds=files.Items.Cast<ShelfItem>().Select(item=>{var row=(ListBoxItem)files.ItemContainerGenerator.ContainerFromItem(item);return new Rect(row.TranslatePoint(new Point(),files),new Size(row.ActualWidth,row.ActualHeight));}).ToList();
            var insertion=IconInsertion.Find(tileBounds,new Point(b.X+4,b.Y+30));var marker=(Border)window.FindName("IconOrderMarker");
            Canvas.SetLeft(marker,insertion.Marker.Left);Canvas.SetTop(marker,insertion.Marker.Top);marker.Width=insertion.Marker.Width;marker.Height=insertion.Marker.Height;marker.Visibility=Visibility.Visible;Layout(content);
            Point markerOrigin=marker.TranslatePoint(new Point(),files);
            check(insertion.Index==1 && markerOrigin.X>=a.X+first.ActualWidth && markerOrigin.X+marker.ActualWidth<=b.X && !marker.IsHitTestVisible,"the actual insertion marker fits between adjacent icon cards and does not intercept pointer events");
            Save(content,Path.Combine(root,"icon-order-insertion-1.75.png"),1.75);marker.Visibility=Visibility.Collapsed;
            box.HorizontalGap=20;box.VerticalGap=18;TileLayout.Apply(content.Resources,box);Layout(content);a=first.TranslatePoint(new Point(),files);b=second.TranslatePoint(new Point(),files);var nextRow=files.Items.Cast<ShelfItem>().Select(item=>(ListBoxItem)files.ItemContainerGenerator.ContainerFromItem(item)).First(row=>row.TranslatePoint(new Point(),files).Y>a.Y+.1);
            check(Math.Abs(b.X-a.X-first.ActualWidth-20)<.1 && Math.Abs(nextRow.TranslatePoint(new Point(),files).Y-a.Y-first.ActualHeight-18)<.1,"changing independent gap values reflows existing cards without changing icon dimensions");
            box.HorizontalGap=4;box.VerticalGap=4;TileLayout.Apply(content.Resources,box);items[0].Missing=true;files.ItemsSource=null;files.ItemsSource=items;Layout(content);first=(ListBoxItem)files.ItemContainerGenerator.ContainerFromIndex(0);status=(TextBlock)Part(first,"FileStatus");Point statusOrigin=status.TranslatePoint(new Point(),first);
            check(status.Visibility==Visibility.Visible && first.ActualHeight>=120 && statusOrigin.Y+status.ActualHeight<=first.ActualHeight,"a missing-file status expands its card instead of being clipped or reserving space in every healthy card");Save(content,Path.Combine(root,"spacing-missing-status.png"),1.75);
            ExtraLayouts(window,content,files,box,items[0].Icon,root,check);
            NoticeLayoutTests.Run(window,content,files,box,root,check);
            SelectionHeadlessTests.Run(window,content,files,box,root,check);
            check(PresentationSource.FromVisual(content)==null && new WindowInteropHelper(window).Handle==IntPtr.Zero,"all layout checks complete without opening a window or attaching to the user's desktop");window.Close();
        }
        static void CheckTransferAppearance(Window window, FrameworkElement content, ListBox files, Action<bool, string> check)
        {
            var card = (Grid)window.FindName("CardLayers");
            Point blank = files.TranslatePoint(new Point(files.ActualWidth / 2, files.ActualHeight - 8), content);
            uint idle = Sample(content, blank);
            card.IsEnabled = false;
            Layout(content);
            uint busy = Sample(content, blank);
            var surface = (Border)window.FindName("Surface");
            bool moveCanReceiveKeys = surface.IsEnabled && surface.Focusable && !files.IsEnabled;
            card.IsEnabled = true;
            Layout(content);
            check(idle == busy, String.Format("the file area's empty space keeps the same pixels while a move disables editing ({0:X8} to {1:X8})", idle, busy));
            check(moveCanReceiveKeys, "an accepted drop can focus the pane and receive shortcuts while file editing remains disabled");
        }

        static uint Sample(FrameworkElement content, Point point)
        {
            var bitmap = new RenderTargetBitmap(360, 420, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var pixel = new byte[4];
            bitmap.CopyPixels(new Int32Rect((int)point.X, (int)point.Y, 1, 1), pixel, 4, 0);
            return BitConverter.ToUInt32(pixel, 0);
        }

        static void ExtraLayouts(Window window,FrameworkElement content,ListBox files,ShelfBox box,ImageSource icon,string root,Action<bool,string> check)
        {
            var hitPoints=new[]{new Point(180,8),new Point(180,412),new Point(8,210),new Point(352,210),new Point(14,14),new Point(346,14),new Point(14,406),new Point(346,406)};
            for(int i=0;i<CollectionWindow.ResizeHandleNames.Length;i++)
            {
                var hit=VisualTreeHelper.HitTest(content,hitPoints[i]);DependencyObject at=hit==null ? null : hit.VisualHit;
                while(at!=null && !(at is Thumb))at=VisualTreeHelper.GetParent(at);
                check(at is Thumb && ((Thumb)at).Name==CollectionWindow.ResizeHandleNames[i],"the actual "+CollectionWindow.ResizeHandleNames[i]+" hit region receives edge or corner pointer input");
            }
            var samples=Enumerable.Range(0,120).Select(i=>new ShelfItem{Path="C:\\layout-fixtures\\"+i+".xlsx",Name=i<3 ? new[]{"粉色.xlsx","蓝色.xlsx","绿色.xlsx"}[i] : "项目资料-"+i+"-完整名称.xlsx",Icon=icon}).ToList();
            var scroll=Child<ScrollViewer>(files);box.FitIconsToPage=false;TileLayout.Apply(content.Resources,box);files.ItemsSource=samples.Take(6).ToList();Layout(content);scroll.ScrollToTop();Layout(content);
            var bounds=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToList();
            check(Math.Abs(bounds.Min(r=>r.Left)-(files.ActualWidth-bounds.Max(r=>r.Right)))<3 && bounds.Min(r=>r.Top)<=3.1 && scroll.ScrollableHeight<.1,"six normal icons are horizontally centered and top-aligned without a needless scrollbar");Save(content,Path.Combine(root,"icons-horizontal-six-1.75.png"),1.75);
            foreach(int count in new[]{1,2,4})
            {
                files.ItemsSource=samples.Take(count).ToList();Layout(content);
                var smallBounds=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToList();
                check(Math.Abs(smallBounds.Min(r=>r.Left)-(files.ActualWidth-smallBounds.Max(r=>r.Right)))<3 && smallBounds.Min(r=>r.Top)<=3.1 && scroll.ScrollableHeight<.1,"normal layout keeps "+count+" icons horizontally centered at the top, including partial rows");
            }
            box.FitIconsToPage=true;TileLayout.Apply(content.Resources,box);
            foreach(int count in new[]{6,25,120})
            {
                files.ItemsSource=samples.Take(count).ToList();Layout(content);scroll.ScrollToTop();Layout(content);
                bounds=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToList();
                check(bounds.Count==count && bounds.All(r=>r.Left>=-.5 && r.Top>=-.5 && r.Right<=files.ActualWidth+.5 && r.Bottom<=files.ActualHeight+.5) && scroll.ScrollableHeight<.1,"the actual single-page grid displays all "+count+" icons within the viewport");
                check(bounds.Min(r=>r.Top)<=3.1 && Math.Abs(bounds.Min(r=>r.Left)-(files.ActualWidth-bounds.Max(r=>r.Right)))<3,"single-page layout keeps "+count+" icons horizontally centered and top-aligned");
                int index=count/2;Rect target=bounds[index];var insertion=IconInsertion.Find(bounds,new Point(target.Left+target.Width*.25,target.Top+target.Height*.5));
                check(insertion.Index==index && bounds.Count(r=>r.IntersectsWith(bounds[0]))==1,"scaled grid bounds keep drag insertion and rectangle selection accurate for "+count+" icons");
                check(files.Items.Cast<ShelfItem>().All(item=>{var row=(FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item);var text=(FrameworkElement)Part(row,"FileName");var tile=FileTilePanel.Bounds(row,files);var label=FileTilePanel.Bounds(text,files);return label.Left>=tile.Left-.5&&label.Right<=tile.Right+.5&&label.Bottom<=tile.Bottom+.5;}),"filename layout remains within its own icon card after single-page scaling for "+count+" icons");
                Save(content,Path.Combine(root,"icons-fit-"+count+"-1.75.png"),1.75);
            }
            foreach(var size in new[]{new Size(260,300),new Size(620,660),new Size(340,240)})
            {
                Layout(content,size);bounds=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToList();
                check(bounds.All(r=>r.Left>=-.5&&r.Top>=-.5&&r.Right<=files.ActualWidth+.5&&r.Bottom<=files.ActualHeight+.5)&&scroll.ScrollableHeight<.1,"single-page layout reflows all existing icons after resizing to "+size.Width+" × "+size.Height);
            }
            Layout(content);box.HorizontalGap=24;box.VerticalGap=24;TileLayout.Apply(content.Resources,box);Layout(content);
            bounds=files.Items.Cast<ShelfItem>().Select(item=>FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromItem(item),files)).ToList();
            check(bounds.All(r=>r.Left>=-.5&&r.Top>=-.5&&r.Right<=files.ActualWidth+.5&&r.Bottom<=files.ActualHeight+.5)&&scroll.ScrollableHeight<.1&&box.HorizontalGap==24&&box.VerticalGap==24,"adaptive spacing fits the page without overwriting separately saved normal gaps");
            box.HorizontalGap=4;box.VerticalGap=4;
            box.FitIconsToPage=false;TileLayout.Apply(content.Resources,box);Layout(content);scroll.ScrollToTop();Layout(content);
            var firstBounds=FileTilePanel.Bounds((FrameworkElement)files.ItemContainerGenerator.ContainerFromIndex(0),files);
            Save(content,Path.Combine(root,"icons-fit-disabled-1.75.png"),1.75);
            check(scroll.ScrollableHeight>0 && firstBounds.Top<=3.1,"turning off single-page mode restores top-aligned scrolling for overflowing lists");
            files.ItemsSource=samples.Take(6).ToList();Layout(content);var first=(FrameworkElement)files.ItemContainerGenerator.ContainerFromIndex(0);
            check(Math.Abs(FileTilePanel.Bounds(first,files).Width-box.TileWidth)<.01 && box.IconSize==32 && TileLayout.Horizontal(box)==4 && TileLayout.Vertical(box)==4,"normal icon size and spacing return unchanged when adaptive layout is disabled");
        }
        static T Child<T>(DependencyObject root) where T:DependencyObject{if(root is T)return (T)root;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var found=Child<T>(VisualTreeHelper.GetChild(root,i));if(found!=null)return found;}return null;}
        static void Layout(FrameworkElement root){Layout(root,new Size(360,420));}
        static void Layout(FrameworkElement root,Size size){root.InvalidateMeasure();root.Measure(size);root.Arrange(new Rect(new Point(),size));root.UpdateLayout();}
        static FrameworkElement Part(DependencyObject root,string name){var element=root as FrameworkElement;if(element!=null && element.Name==name)return element;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var found=Part(VisualTreeHelper.GetChild(root,i),name);if(found!=null)return found;}return null;}
        static void Save(FrameworkElement root,string path,double scale){var bitmap=new RenderTargetBitmap((int)Math.Round(360*scale),(int)Math.Round(420*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(path))encoder.Save(file);}
    }
}
