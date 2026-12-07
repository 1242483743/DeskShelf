using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskShelf
{
    internal static class BackupHeadlessTests
    {
        internal static void Run(string root,Action<bool,string> check)
        {
            var window=Program.LoadWindow("SettingsSurface.xaml");DesktopUi.Apply(window,new ShelfState{ThemeId="sky",ReduceMotion=true});
            ((FrameworkElement)window.FindName("SettingsBackdrop")).Visibility=Visibility.Visible;((TextBlock)window.FindName("SettingsTitle")).Text="全局设置";
            var category=(FrameworkElement)window.FindName("CategoryLayer");category.Visibility=Visibility.Visible;((Border)window.FindName("CategorySurface")).Width=372;((Border)window.FindName("CategorySurface")).MaxHeight=552;
            ((TextBlock)window.FindName("CategoryTitle")).Text="备份与恢复";((Button)window.FindName("CategoryClose")).Content=UiGlyphs.Close();
            var panel=(StackPanel)window.FindName("CategoryContent");var backups=new List<ConfigurationBackup>{new ConfigurationBackup{Kind="手动备份",Time=new DateTime(2026,11,8,10,20,30),State=new ShelfState{Boxes=new List<ShelfBox>{new ShelfBox{Name="表格"},new ShelfBox{Name="项目"}}}},new ConfigurationBackup{Kind="自动备份",Time=new DateTime(2026,11,7),State=new ShelfState{Boxes=new List<ShelfBox>{new ShelfBox{Name="常用"}}}}};
            panel.Children.Add(new TextBlock{Text="保存窗格、映射与布局配置。真实文件请另外备份。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,0,10,10),FontSize=11});
            foreach(string label in new[]{"立即备份","导出配置…"})panel.Children.Add(new Button{Content=label,Style=(Style)window.FindResource("ActionButton")});
            panel.Children.Add(new TextBlock{Text="选择恢复点",Margin=new Thickness(10,12,10,8),FontSize=11});var choices=BackupChoiceView.Add(panel,window,backups);
            foreach(string label in new[]{"恢复选中备份…","导入配置文件…"})panel.Children.Add(new Button{Content=label,Style=(Style)window.FindResource("ActionButton")});
            panel.Children.Add(new TextBlock{Text="恢复前会自动保存当前配置。恢复配置不会移动、覆盖或还原真实文件。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,12,10,8),FontSize=11});
            var layers=(FrameworkElement)window.Content;window.Content=null;DesktopUi.Frame(window,layers);var content=(FrameworkElement)window.Content;window.Content=null;content.Resources=window.Resources;content.SetValue(TextElement.FontFamilyProperty,window.FontFamily);content.SetValue(TextElement.FontSizeProperty,window.FontSize);
            foreach(var size in new[]{new Size(420,600),new Size(360,420)})
            {
                var surface=(Border)window.FindName("CategorySurface");surface.Width=Math.Min(520,Math.Max(220,size.Width-48));surface.MaxHeight=Math.Max(170,size.Height-48);
                content.InvalidateMeasure();content.Measure(size);content.Arrange(new Rect(new Point(),size));content.UpdateLayout();choices.LayoutOnly.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));content.UpdateLayout();var scroll=(ScrollViewer)window.FindName("CategoryScroll");var bounds=FileTilePanel.Bounds(choices.Select,scroll);
                check(bounds.Width>200 && bounds.Right<=scroll.ActualWidth+.1 && choices.LayoutOnly.IsChecked==true && choices.Summary.Text.Contains("表格、项目"),"backup recovery choices fit the themed "+size.Width+" × "+size.Height+" settings page and default to layout-only recovery");
                var card=FileTilePanel.Bounds(surface,content);var track=choices.LayoutOnly.Template.FindName("ActiveTrack",choices.LayoutOnly) as UIElement;check(card.Left>=0 && card.Top>=0 && card.Right<=size.Width+.1 && card.Bottom<=size.Height+.1 && track!=null && track.Opacity==1,"backup dialog borders remain fully visible and its default-on restore switch is painted correctly at "+size.Width+" × "+size.Height);
                double scale=1.75;var bitmap=new RenderTargetBitmap((int)(size.Width*scale),(int)(size.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(root,"backup-settings-"+size.Width+".png")))encoder.Save(file);
            }
            choices.Select.SelectedIndex=1;check(choices.Summary.Text.Contains("常用") && !choices.Summary.Text.Contains("表格"),"selecting another recovery point updates its pane summary before restoration");
            check(PresentationSource.FromVisual(content)==null && new WindowInteropHelper(window).Handle==IntPtr.Zero,"backup settings render and selection checks never create an HWND or access the user's live desktop");window.Close();
        }
    }
}
