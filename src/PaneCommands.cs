using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        void InitializePaneChrome()
        {
            Find<Button>("CloseSearch").Content = UiGlyphs.Close(); Find<Button>("DismissNotice").Content = UiGlyphs.Close();
        }
        internal void OpenCollectionForeground()
        {
            if (app.Busy || app.Exiting || destroyed || closing || ScreenUnavailable) return;
            if (WasEmbedded) { var next = app.RecreateForeground(this); if (next != null) next.OpenCollectionForeground(); return; }
            bool desktopMode = Box.Desktop;
            if (Desktop.IsAttached || Native.GetParent(Desktop.Handle) != IntPtr.Zero) Desktop.Detach();
            ForegroundPreview = desktopMode; Box.Desktop = desktopMode;
            if (Box.Collapsed) { Box.Collapsed = false; ApplyFold(); }
            Find<TextBlock>("BoxName").MaxWidth = Math.Max(40, Window.Width - 112);
            Window.WindowState = WindowState.Normal; Window.Show(); EnsureVisible();
            Native.ShowWindow(Desktop.Handle, 9); Native.SetWindowPos(Desktop.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2 | Native.SWP_SHOWWINDOW); Window.Activate(); Native.SetForegroundWindow(Desktop.Handle); Refresh(); app.SaveSoon();
        }
        internal void SetSort(string value) { if (value != "name" && value != "modified" && value != "type" && value != "manual") return; if (value == "manual" && (Box.ManualOrder == null || Box.ManualOrder.Count == 0)) IconOrdering.Remember(Box, Items.Select(x => x.Path)); Box.Sort = value; generation++; Items = IconOrdering.Sort(Box, Items); Filter(); Refresh(); app.SaveSoon(); }
        internal void SetIconSize(int size)
        {
            if (size != 24 && size != 32 && size != 40) return; Box.IconSize = size; Box.TileWidth = size == 24 ? 68 : size == 40 ? 104 : 84; ApplyIconResources(); Refresh(); app.SaveSoon();
        }
        void ApplyIconResources()
        {
            TileLayout.Apply(Window.Resources,Box);
        }
        internal void SetGaps(int horizontal,int vertical)
        { FinishSelection(false);Box.HorizontalGap=TileLayout.ClampGap(horizontal);Box.VerticalGap=TileLayout.ClampGap(vertical);ApplyIconResources();app.SaveSoon(); }
        internal void SetFitIcons(bool enabled)
        { FinishSelection(false);Box.FitIconsToPage=enabled;ApplyIconResources();Refresh();app.SaveSoon(); }
        internal void ApplyDimensions(double width, double height)
        {
            Box.Width = Math.Max(240, Math.Min(1400, width)); Box.Height = Math.Max(180, Math.Min(1600, height));
            SetSize(Box.Width, Box.Collapsed ? FoldHeight : Box.Height); Remember();
        }
        MenuItem Submenu(string caption) { return new MenuItem { Header = caption, Style = (Style)Window.FindResource("TaskSubmenuItem") }; }
        MenuItem Choice(string caption, bool selected, Action action) { return Item((selected ? "✓  " : "    ") + caption, action); }
        void AppendPaneOperations(ContextMenu menu)
        {
            menu.Items.Add(Item("命名…", delegate { app.RenamePane(this); }));
            menu.Items.Add(Item("新建收纳窗…", delegate { app.Edit(null, createFrom: this); }));
            var folder=Item("创建文件夹",delegate{app.CreateFolder(this);});folder.InputGestureText="Ctrl+Shift+N";menu.Items.Add(folder);
            var paste=Item(Box.UsesFolder ? "粘贴" : "粘贴为映射",async delegate{await app.Paste(this);},app.CanPaste());paste.InputGestureText="Ctrl+V";menu.Items.Add(paste);
            menu.Items.Add(Check("锁定位置和大小",Box.Locked,delegate{Box.Locked=!Box.Locked;app.Save();Notify(Box.Locked ? "已锁定位置和大小。" : "已解除锁定。");}));
            menu.Items.Add(new Separator());
            var mode = Submenu("更改收纳方式"); mode.Items.Add(Choice("映射收纳", !Box.UsesFolder, delegate { app.ChangeMode(this, false); })); mode.Items.Add(Choice("同步收纳", Box.Sync, delegate { app.ChangeMode(this, true); })); mode.Items.Add(Choice("文件夹收纳", Box.FolderView, delegate { app.Edit(this, true); })); menu.Items.Add(mode);
            var colors = Submenu("更改窗口颜色"); colors.Items.Add(Choice("跟随全局主题", !Box.CustomColor, delegate { SetPaneColor(Box.Color, true); }));
            string[] values = { "#496456", "#79836A", "#55677D", "#82635D", "#796B4D", "#79708C" }, labels = { "森屿", "灰绿", "雾蓝", "珊瑚", "晴黄", "雾紫" };
            for (int i = 0; i < values.Length; i++)
            {
                string value = values[i]; bool selected = Box.CustomColor && Box.Color == value; var option = Item("", delegate { SetPaneColor(value, false); }); var label = new StackPanel { Orientation = Orientation.Horizontal };
                label.Children.Add(new Border { Width = 12, Height = 12, Margin = new Thickness(0, 0, 9, 0), CornerRadius = new CornerRadius(4), Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(value) }); label.Children.Add(new TextBlock { Text = labels[i] + (selected ? "  ✓" : "") }); option.Header = label; System.Windows.Automation.AutomationProperties.SetName(option, labels[i]); colors.Items.Add(option);
            }
            menu.Items.Add(colors);
            var layout = Submenu("图标布局");
            var sort = Submenu("排序方式"); string[] ids = { "name", "modified", "type", "manual" }, names = { "名称", "最近修改", "文件类型", "手动排序" };
            for (int i = 0; i < ids.Length; i++) { string value = ids[i]; sort.Items.Add(Choice(names[i], Box.Sort == value, delegate { SetSort(value); })); } layout.Items.Add(sort);
            var icons = Submenu("图标大小"); foreach (int size in new[] { 24, 32, 40 }) { int current = size; icons.Items.Add(Choice(size == 24 ? "小图标" : size == 40 ? "大图标" : "中图标", Box.IconSize == size, delegate { SetIconSize(current); })); } layout.Items.Add(icons);
            var spacing=Submenu("图标间距");int gx=TileLayout.Horizontal(Box),gy=TileLayout.Vertical(Box);
            foreach(int gap in new[]{4,8,16}){int value=gap;spacing.Items.Add(Choice(gap==4 ? "紧凑" : gap==8 ? "适中" : "宽松",gx==gap && gy==gap,delegate{SetGaps(value,value);}));}
            spacing.Items.Add(new Separator());spacing.Items.Add(Item("精细调整…",delegate{app.OpenContentSettings(this);}));layout.Items.Add(spacing);
            layout.Items.Add(new Separator());layout.Items.Add(Check("自适应单页",Box.FitIconsToPage,delegate{SetFitIcons(!Box.FitIconsToPage);}));menu.Items.Add(layout);
            var peers = app.OnDisplay(app.CurrentDisplay(this));
            var same = Submenu("统一本屏窗格大小");
            same.Items.Add(Item("本屏窗格与此同宽高", delegate { app.UnifySizes(this); }, peers.Any(w => w != this && !w.Box.Locked)));
            foreach (var other in peers.Where(w => w != this))
            {
                var target = other.Box; same.Items.Add(Item("与“" + target.DisplayName + "”一致  " + Math.Round(target.Width) + " × " + Math.Round(target.Height), delegate { ApplyDimensions(target.Width, target.Height); app.Save(); }, !Box.Locked));
            }
            menu.Items.Add(same);
        }
        internal ContextMenu CreatePaneMenu()
        {
            var menu = new ContextMenu(); AppendPaneOperations(menu); menu.Items.Add(new Separator());
            menu.Items.Add(Item("排列此屏幕的窗格", delegate { app.ArrangeDisplay(app.CurrentDisplay(this)); }));
            menu.Items.Add(Item("全局设置…", app.OpenGlobalSettings));
            if (Box.FolderView) { menu.Items.Add(Item("打开原文件夹", delegate { SafeOpen(Box.Folder); })); menu.Items.Add(Item("更换显示的文件夹…", delegate { app.Edit(this, true); })); }
            else { menu.Items.Add(Item(Box.Sync ? "移入文件…" : "添加文件映射…", PickFiles)); menu.Items.Add(Item(Box.Sync ? "移入文件夹…" : "添加文件夹映射…", PickFolder)); }
            if (ForegroundPreview && Box.Desktop) menu.Items.Add(Item("放回桌面", delegate { Embed(); app.Save(); }));
            menu.Items.Add(new Separator()); menu.Items.Add(Item("删除此收纳窗…", delegate { app.Remove(this); })); return menu;
        }
        internal void OpenMenu() { if (app.Busy) return; Present(CreatePaneMenu(), Find<Border>("Surface")); }
    }
}
