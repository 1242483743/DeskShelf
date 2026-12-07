using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        internal const double FoldHeight = 94;
        internal readonly Window Window;
        internal readonly DesktopAttachment Desktop = new DesktopAttachment();
        internal ShelfBox Box;
        internal bool ScreenUnavailable;
        internal bool ResumeOnScreen;
        internal readonly ListBox Files;
        internal List<ShelfItem> Items = new List<ShelfItem>();
        internal bool ForegroundPreview;
        internal bool WasEmbedded;
        readonly bool createdForDesktop;
        readonly ShelfApp app;
        readonly TextBox search;
        readonly WallpaperBackdrop wallpaper;
        readonly DispatcherTimer refreshTimer;
        FileSystemWatcher watcher;
        bool destroyed, closing, moving, moveStarted, resizing, dragArmed;
        int generation;
        int renderedIconPixels;
        string readError;
        double displayCompensation=Double.NaN;
        Native.Point startCursor;
        Native.Rect startRect;
        public CollectionWindow(ShelfApp owner, ShelfBox box, bool desktopAtCreation = false)
        {
            app = owner; Box = box; createdForDesktop = desktopAtCreation; Window = Program.LoadWindow("BoxWindow.xaml"); Window.ShowInTaskbar = !desktopAtCreation;
            Window.Width = box.Width; Window.Height = box.Collapsed ? FoldHeight : box.Height; Window.MinWidth = 240; Window.ShowActivated = !Program.Background;
            Files = Find<ListBox>("Files"); search = Find<TextBox>("Search");
            wallpaper = new WallpaperBackdrop(app.Wallpaper, Window, Find<Border>("Surface"),
                () => Box.Desktop && Desktop.IsAttached && !ForegroundPreview, () => movePreview != null);
            DeskTools.CrossAppCards.Attach(Window, Find<Border>("Surface"), 2);
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; refreshTimer.Tick += delegate { refreshTimer.Stop(); Refresh(); };
            ApplyTheme(); UpdateHeader(); InitializePaneChrome(); InitializeInlineName(); InitializeFileName(); InitializePaneInteraction(); InitializePaneSelection();

            Find<Button>("FoldButton").Click += delegate { ToggleFold(); };
            Find<Button>("CloseSearch").Click += delegate { CloseSearch(); };
            Find<Button>("DismissNotice").Click += delegate { DismissNotice(); };
            Find<Button>("UndoButton").Click += async delegate { await app.Undo(this); };
            search.TextChanged += delegate { Filter(); };
            Window.SourceInitialized += delegate { InitializeSurface(); };
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { if (!closing && !app.Exiting) { e.Cancel = true; Window.Hide(); } };
            Window.Closed += delegate { destroyed = true; generation++;moveFrames.Cancel();resizeFrames.Cancel();DisposeMoveSurface(false);if (watcher != null) watcher.Dispose(); refreshTimer.Stop(); };
            Window.SizeChanged += delegate { Find<FrameworkElement>("TitleSlot").MaxWidth = Math.Max(44, Window.Width - 138); };
            var header = Find<Border>("Header");
            Window.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if(Desktop.IsAttached && (e.ChangedButton==MouseButton.Left || e.ChangedButton==MouseButton.Right))Native.SetFocus(Desktop.Handle);
                if (NameEditing || e.ChangedButton != MouseButton.Left || e.ClickCount != 2) return;
                var title = Find<TextBlock>("BoxName"); Point point = e.GetPosition(title);
                if (point.X < 0 || point.Y < 0 || point.X > title.ActualWidth || point.Y > title.ActualHeight) return;
                moving = false; header.ReleaseMouseCapture(); FinishMoveSession(false,false); e.Handled = true; app.RenamePane(this);
            };
            header.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (Box.Locked || app.Busy || IsControl(e.OriginalSource as DependencyObject)) return;
                startCursor = Native.MessageCursor(); Native.PhysicalWindowRect(Desktop.Handle, out startRect); moveStarted = false; moving = true; header.CaptureMouse(); e.Handled = true;
            };
            header.MouseMove += delegate
            {
                if (!moving) return; Native.Point point; Native.GetPhysicalCursorPos(out point);
                if (!moveStarted)
                {
                    double scale = Native.MonitorScale(Native.MonitorFor(startRect).Handle);
                    if (Math.Abs(point.X - startCursor.X) < SystemParameters.MinimumHorizontalDragDistance * scale && Math.Abs(point.Y - startCursor.Y) < SystemParameters.MinimumVerticalDragDistance * scale) return;
                    BeginMoveSession(); moveStarted = true;Native.GetPhysicalCursorPos(out point);
                }
                QueueMove(point,(Keyboard.Modifiers & ModifierKeys.Alt) != 0);
            };
            header.MouseLeftButtonUp += delegate {
                if (!moving) return;
                if (moveStarted) { Native.Point point; Native.GetPhysicalCursorPos(out point); ApplyMoveSample(startRect.Left + point.X - startCursor.X, startRect.Top + point.Y - startCursor.Y, (Keyboard.Modifiers & ModifierKeys.Alt) != 0); }
                moving = false; header.ReleaseMouseCapture(); FinishMoveSession();
            };
            header.LostMouseCapture += delegate { if (moving) { moving = false; FinishMoveSession(); } };
            header.MouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) { OpenMenu(); e.Handled = true; };
            InitializeResizeHandles();
            Window.PreviewKeyDown += async delegate(object sender, KeyEventArgs e)
            {
                if(moving && e.Key==Key.Escape){CancelMove();e.Handled=true;return;}
                if(resizing && e.Key==Key.Escape){if(activeResizeGrip!=null)activeResizeGrip.CancelDrag();e.Handled=true;return;}
                if (SelectionInProgress && e.Key == Key.Escape) { FinishSelection(true); e.Handled = true; return; }
                if (FileNameEditing) { if (e.Key == Key.Escape || e.Key == Key.Enter || e.Key == Key.Tab) { EndFileNameEdit(e.Key != Key.Escape); e.Handled = true; } return; }
                if (NameEditing) { if (e.Key == Key.Escape || e.Key == Key.Enter) { EndNameEdit(e.Key == Key.Enter); e.Handled = true; } return; }
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { OpenSearch(); e.Handled = true; }
                if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { app.Edit(null, createFrom: this); e.Handled = true; }
                if (e.Key == Key.N && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { app.CreateFolder(this); e.Handled = true; }
                if(e.Key==Key.V && Keyboard.Modifiers==ModifierKeys.Control && !IsTextInput(e.OriginalSource as DependencyObject)){e.Handled=true;await app.Paste(this);}
                if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && !IsTextInput(e.OriginalSource as DependencyObject))
                {
                    e.Handled = true;
                    if (!e.IsRepeat && !dropUndo.Defer()) await app.Undo(this);
                    return;
                }
                if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; } if (e.Key == Key.Escape) { CloseSearch(); e.Handled = true; }
                if (e.Key == Key.F5) { Watch(); Refresh(); e.Handled = true; }
            };
            var surface = Find<Border>("Surface"); surface.AllowDrop = true;
            surface.ContextMenu = new ContextMenu(); surface.ContextMenuOpening += delegate(object sender, ContextMenuEventArgs e) { if(IsTextInput(e.OriginalSource as DependencyObject))return;e.Handled = true; OpenMenu(); };
            InitializeIconOrder();
            InitializeFileDrop(surface);
            Files.MouseDoubleClick += delegate(object sender, MouseButtonEventArgs e) { if (ItemsControl.ContainerFromElement(Files, e.OriginalSource as DependencyObject) != null) { var item = Files.SelectedItem as ShelfItem; if (item != null) SafeOpen(item.Path); } };
            Files.PreviewMouseRightButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                var row = ItemsControl.ContainerFromElement(Files, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (row == null) Files.SelectedItems.Clear(); else if (!row.IsSelected) { Files.SelectedItems.Clear(); row.IsSelected = true; }
            };
            Files.ContextMenu = new ContextMenu(); Files.ContextMenuOpening += delegate(object sender, ContextMenuEventArgs e) { e.Handled = true; if (Files.SelectedItems.Count == 0) OpenMenu(); else FileMenu(e.CursorLeft < 0); };
            Files.KeyDown += async delegate(object sender, KeyEventArgs e)
            {
                var item = Files.SelectedItem as ShelfItem;
                if (e.Key == Key.Enter && item != null) { SafeOpen(item.Path); e.Handled = true; }
                if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { CopyFiles(); e.Handled = true; }
                if (e.Key == Key.X && Keyboard.Modifiers == ModifierKeys.Control) { CopyFiles(true); e.Handled = true; }
                if (e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None) { BeginSelectedFileRename(); e.Handled = true; }
                if (e.Key == Key.Delete && Keyboard.Modifiers==ModifierKeys.None) { e.Handled = true; await DeleteSelected(); }
            };
            Watch();
        }
        internal T Find<T>(string name) where T : class { return Window.FindName(name) as T; }
        Brush Brush(string name) { return (Brush)Window.FindResource(name); }
        internal double Scale { get { var source = PresentationSource.FromVisual(Window); return source == null || source.CompositionTarget == null ? 1 : source.CompositionTarget.TransformToDevice.M11; } }
        static bool IsControl(DependencyObject item) { while (item != null) { if (item is ButtonBase || item is TextBox) return true; item = VisualTreeHelper.GetParent(item); } return false; }
        internal void ApplyTheme()
        {
            DesktopUi.Apply(Window, app.State, false);
            ApplyPaneColor();
            ThemeAppearance.ApplySurface(Window, app.State, Box.CustomColor ? ((SolidColorBrush)Brush("Accent")).Color : (Color?)null);
            Find<Image>("BoxIcon").Source = ThemeAppearance.HeaderIcon(Brush("Accent"), Brush("Hover"));
            ApplyIconResources(); Window.Opacity = 1;
            wallpaper.SetMaterial(app.State.FrostedGlass, app.State.Dark, Box.Opacity);
        }
        internal void UpdateHeader()
        {
            Window.Title = Box.DisplayName + " · DeskShelf"; Find<TextBlock>("BoxName").Text = Box.DisplayName; Find<TextBlock>("ModeLabel").Text = Box.ModeText;
            Find<FrameworkElement>("TitleSlot").MaxWidth = Math.Max(44, Window.Width - 138);
            Find<TextBlock>("BoxName").ToolTip = (Box.FolderView ? "文件夹收纳 · 拖入时默认复制\n" + Box.Folder : Box.Sync ? "同步收纳窗 · 可拖入文件或附件\n" + Box.Folder : "映射收纳窗 · 添加引用或保存拖入的附件") + "\n双击命名";
            var mark = Find<Border>("ColorMark"); try { mark.BorderBrush = (Brush)new BrushConverter().ConvertFromString(Box.Color); } catch { mark.BorderBrush = Brush("Accent"); }
            mark.ToolTip = Box.ModeText;
        }
        internal void Rebind(ShelfBox box) { Box = box; UpdateHeader(); ApplyTheme(); Watch(); Refresh(); }
        internal void SetEnabled(bool enabled) { Find<Grid>("CardLayers").IsEnabled = enabled; }
        internal void SetSize(double width, double height)
        {
            Native.Rect rect;if(!Native.PhysicalWindowRect(Desktop.Handle,out rect))return;var monitor=Native.MonitorFor(rect);
            var fitted=WindowGeometry.Fit(rect.Left,rect.Top,width,height,monitor.Scale,monitor.Work);
            Window.Width=width;Window.Height=height;Desktop.Move(fitted.Left,fitted.Top,fitted.Right-fitted.Left,fitted.Bottom-fitted.Top);UpdateDisplayCompensation();
        }
        internal void Remember(bool preserveWorkFit=true,bool userMoved=false)
        {
            Native.Rect rect; if (ScreenUnavailable || Desktop.Handle == IntPtr.Zero || !Native.PhysicalWindowRect(Desktop.Handle, out rect)) return;
            var monitor = Native.MonitorFor(rect);
            if (!DisplayPlacement.CanRemember(Box, monitor, userMoved)) return;
            Box.X=rect.Left;Box.Y=rect.Top;
            if(!preserveWorkFit || !WindowGeometry.IsWorkFit(Box,rect,monitor)){Box.Width=Math.Max(240,Math.Min(1400,(rect.Right-rect.Left)/monitor.Scale));if(!Box.Collapsed)Box.Height=Math.Max(180,Math.Min(1600,(rect.Bottom-rect.Top)/monitor.Scale));}
            Box.HasPlacement=true;DisplayPlacement.Capture(Box,monitor,rect,userMoved);app.SaveSoon();
        }
        internal void EnsureVisible()
        {
            Native.Rect rect; if (ScreenUnavailable || !Native.PhysicalWindowRect(Desktop.Handle, out rect)) return;
            var monitor=Native.MonitorFor(rect);var fitted=WindowGeometry.Fit(rect.Left,rect.Top,Box.Width,Box.Collapsed ? FoldHeight : Box.Height,monitor.Scale,monitor.Work);
            Desktop.Move(fitted.Left,fitted.Top,fitted.Right-fitted.Left,fitted.Bottom-fitted.Top);UpdateDisplayCompensation();
        }
        internal void ShowForeground()
        {
            if (ScreenUnavailable) { Box.Desktop = false; ResumeOnScreen = true; return; }
            if (WasEmbedded) { Box.Desktop = false; var replacement = app.RecreateForeground(this); if (replacement != null) replacement.ShowForeground(); return; }
            ForegroundPreview = false;
            
            Box.Desktop = false;
            if (Desktop.IsAttached || (Desktop.Handle != IntPtr.Zero && Native.GetParent(Desktop.Handle) != IntPtr.Zero)) Desktop.Detach();
            Window.WindowState = WindowState.Normal; Window.Show(); EnsureVisible(); Remember();
            Native.ShowWindow(Desktop.Handle, 9); Native.SetWindowPos(Desktop.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2 | Native.SWP_SHOWWINDOW); Window.Activate(); Native.SetForegroundWindow(Desktop.Handle); wallpaper.Request(); Refresh();
        }
        internal void Reveal() { if (app.Exiting || destroyed || closing || ScreenUnavailable) return; if (ForegroundPreview) { OpenCollectionForeground(); return; } if (Box.Desktop) { Window.Show(); Embed(); EnsureVisible(); Refresh(); } else ShowForeground(); }
        internal bool Embed()
        {
            if (app.Busy) return false;
            if (ScreenUnavailable) { Box.Desktop = true; ResumeOnScreen = true; return false; }
            if (!Desktop.IsAttached)
            {
                Box.Desktop = true; var replacement = app.RecreateDesktop(this); return replacement != null && replacement.Desktop.IsAttached;
            }
            ForegroundPreview = false; 
            Window.Show(); WasEmbedded = true; Box.Desktop = true; wallpaper.Request(); app.SaveSoon(); return true;
        }
        void InitializeSurface()
        {
            Desktop.Initialize(Window, false);
            var source=HwndSource.FromHwnd(Desktop.Handle);if(source!=null){source.AddHook(DisplayDpiChanged);source.AddHook(InlineEditingNativeFocus);}
            if (createdForDesktop) { Desktop.Attach(); WasEmbedded = Desktop.IsAttached; }
            var monitors = Native.PhysicalMonitors();
            var monitor = Box.HasPlacement ? Native.MonitorAt(new Native.Point { X = (int)Box.X + 1, Y = (int)Box.Y + 1 }) : monitors.First(m => m.IsPrimary);
            var fitted=WindowGeometry.Fit(Box.HasPlacement ? (int)Box.X : monitor.Work.Left+20,Box.HasPlacement ? (int)Box.Y : monitor.Work.Top+42,Box.Width,Box.Collapsed ? FoldHeight : Box.Height,monitor.Scale,monitor.Work);
            Desktop.Move(fitted.Left,fitted.Top,fitted.Right-fitted.Left,fitted.Bottom-fitted.Top);
            UpdateDisplayCompensation();
        }
        void UpdateDisplayCompensation()
        {
            if (Desktop.Handle == IntPtr.Zero) return;
            Native.Rect rect; if (!Native.PhysicalWindowRect(Desktop.Handle, out rect)) return;
            double ratio = Desktop.IsAttached ? Native.MonitorFor(rect).Scale / Scale : 1;
            var root=Find<FrameworkElement>("DpiSurface");
            if(root!=null && (Double.IsNaN(displayCompensation) || Math.Abs(displayCompensation-ratio)>.0001)){displayCompensation=ratio;root.LayoutTransform=new ScaleTransform(ratio,ratio);}
        }
        internal void ApplyScreenPlacement(Native.MonitorArea monitor)
        {
            if (Desktop.Handle == IntPtr.Zero) return;
            var fit = WindowGeometry.Fit((int)Box.X, (int)Box.Y, Box.Width, Box.Collapsed ? FoldHeight : Box.Height, monitor.Scale, monitor.Work);
            Native.Rect actual;
            bool sameRect = Native.PhysicalWindowRect(Desktop.Handle, out actual) && actual.Left == fit.Left && actual.Top == fit.Top && actual.Right == fit.Right && actual.Bottom == fit.Bottom;
            if (!sameRect) Desktop.Move(fit.Left, fit.Top, fit.Right - fit.Left, fit.Bottom - fit.Top);
            UpdateDisplayCompensation();
            RefreshIconScale();
        }
        IntPtr DisplayDpiChanged(IntPtr handle,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            if(message==0x02E0)Window.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(delegate{if(!destroyed && !GestureActive){EnsureVisible();RefreshIconScale();}}));return IntPtr.Zero;
        }
        internal void ToggleFold()
        {
            if (app.Busy) return; if (!Box.Collapsed) Remember(); Box.Collapsed = !Box.Collapsed; ApplyFold(); Remember(); app.Save();
        }
        internal void ApplyFold()
        {
            Find<Grid>("Body").Visibility = Box.Collapsed ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("FoldButton").Content = DesktopUi.Glyph(Box.Collapsed ? UiGlyphs.ChevronDown : "M 3,10.5 L 8,5.5 L 13,10.5");
            foreach(string name in ResizeHandleNames) Find<Thumb>(name).Visibility = Box.Collapsed ? Visibility.Collapsed : Visibility.Visible;
            Window.MinHeight = Box.Collapsed ? FoldHeight : 180;
            if (Desktop.Handle != IntPtr.Zero) SetSize(Box.Width, Box.Collapsed ? FoldHeight : Box.Height);
        }
        internal void OpenSearch()
        {
            if (Box.Collapsed) ToggleFold(); Find<Grid>("SearchBar").Visibility = Visibility.Visible; search.Focus(); search.SelectAll();
        }
        void CloseSearch() { search.Clear(); Find<Grid>("SearchBar").Visibility = Visibility.Collapsed; Keyboard.ClearFocus(); }
        internal void Notify(string message)
        {
            Find<TextBlock>("Notice").Text = message; Find<FrameworkElement>("NoticeBar").Visibility = Visibility.Visible;
            Find<Button>("UndoButton").Visibility = app.State.Undo.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            noticeTimer.Stop(); noticeTimer.Start();
        }
        internal void Destroy() { closing = true; Window.Close(); }
        internal void SafeOpen(string path) { try { Program.Open(path); } catch (Exception e) { Notify("无法打开：" + e.Message); } }
        void Watch()
        {
            if (watcher != null) { watcher.Dispose(); watcher = null; }
            if (!Box.UsesFolder || !Directory.Exists(Box.Folder)) return;
            try
            {
                watcher = new FileSystemWatcher(Box.Folder) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 16384 };
                FileSystemEventHandler handler = delegate { QueueRefresh(); }; watcher.Created += handler; watcher.Deleted += handler; watcher.Changed += handler;
                var watchedBox = Box;
                watcher.Renamed += delegate(object sender, RenamedEventArgs e) { if (!destroyed) Window.Dispatcher.BeginInvoke(new Action(delegate { if (destroyed || !Object.ReferenceEquals(Box, watchedBox)) return; if (IconOrdering.Rename(Box, e.OldFullPath, e.FullPath)) app.SaveSoon(); QueueRefresh(); })); };
                watcher.Error += delegate { QueueRefresh(); }; watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) { Notify("可用 F5 手动刷新：" + e.Message); }
        }
        void QueueRefresh() { if (!destroyed) Window.Dispatcher.BeginInvoke(new Action(delegate { if (destroyed) return; refreshTimer.Stop(); refreshTimer.Start(); })); }
        internal async void Refresh()
        {
            if (destroyed || app.Busy) return; if (FileNameEditing || fileNameSaving) { fileRefreshPending = true; return; } if (iconDragActive) { iconRefreshPending = true; return; } int token = ++generation; var snapshot = Box.Copy();
            int iconPixels = RequiredIconPixels(); renderedIconPixels = iconPixels;
            try { var items = await Task.Run(() => FileActions.List(snapshot, iconPixels)); if (destroyed || token != generation) return; if (FileNameEditing || fileNameSaving) { fileRefreshPending = true; return; } if (iconDragActive) { iconRefreshPending = true; return; } Items = items; readError = null; Filter(); }
            catch (Exception e) { if (destroyed || token != generation) return; if (FileNameEditing || fileNameSaving) { fileRefreshPending = true; return; } if (iconDragActive) { iconRefreshPending = true; return; } readError = e.Message; Items.Clear(); Filter(); }
        }
        int RequiredIconPixels() { Native.Rect rect; double scale = Native.PhysicalWindowRect(Desktop.Handle, out rect) ? Native.MonitorScale(Native.MonitorFor(rect).Handle) : 1; return ShellIcons.PixelSize((int)Math.Ceiling(Box.IconSize * scale * (Box.FitIconsToPage ? 1.25 : 1))); }
        void RefreshIconScale() { if (RequiredIconPixels() != renderedIconPixels) Refresh(); }
        internal void Filter()
        {
            if(FileNameEditing || fileNameSaving){fileRefreshPending=true;return;}
            FinishSelection(false);
            string query = search.Text.Trim(); var matches = Items.Where(x => query.Length == 0 || x.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0).Take(2000).ToList();
            var selected = Files.SelectedItems.Cast<ShelfItem>().Select(x => x.Path).ToHashSetCompat();
            Files.ItemsSource = matches; foreach (var item in matches) if (selected.Contains(item.Path)) Files.SelectedItems.Add(item);
            Find<TextBlock>("Count").Text = Items.Count == 0 ? "" : query.Length > 0 ? matches.Count + "/" + Items.Count : Items.Count > 2000 ? "2000+" : Items.Count.ToString();
            Find<StackPanel>("Empty").Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("EmptyTitle").Text = readError != null ? "文件夹暂时不可用" : query.Length > 0 ? "没有匹配的文件" : "拖入文件或文件夹";
            Find<TextBlock>("EmptyDetail").Text = readError ?? (query.Length > 0 ? "换个关键词试试" : Box.FolderView ? "文件夹收纳 · 拖入时默认复制" : Box.Sync ? "同步收纳 · 按 Ctrl 拖入可复制" : "映射收纳 · 可保存拖入的附件");
            ApplyPendingFileSelection();
        }
        MenuItem Item(string name, Action action, bool enabled = true) { var item = new MenuItem { Header = name, IsEnabled = enabled }; item.Click += delegate { action(); }; return item; }
        MenuItem Check(string name, bool selected, Action action) { var item = Item(name, action); item.IsCheckable = true; item.IsChecked = selected; return item; }
        
        internal ContextMenu FileMenu(bool keyboard = false)
        {
            if(app.Busy || FileNameEditing)return null;
            var item = Files.SelectedItem as ShelfItem; if (item == null) return null;
            var menu=FileMenuFactory.Create(Box,Files.SelectedItems.Cast<ShelfItem>().ToList(),ExecuteFileCommand);
            menu.PreviewKeyDown+=delegate(object sender,KeyEventArgs e)
            {
                if(Keyboard.Modifiers!=ModifierKeys.None || (e.Key!=Key.Delete && e.Key!=Key.F2))return;
                e.Handled=true;menu.IsOpen=false;ExecuteFileCommand(e.Key==Key.Delete ? FileCommand.Delete : FileCommand.Rename);
            };
            Present(menu, keyboard ? Files.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement ?? Files : Files, keyboard); return menu;
        }
        async void ExecuteFileCommand(FileCommand command)
        {
            var item=Files.SelectedItem as ShelfItem;if(item==null || app.Busy)return;
            switch(command)
            {
                case FileCommand.Open:SafeOpen(item.Path);break;
                case FileCommand.Locate:try{Process.Start("explorer.exe","/select,\""+item.Path+"\"");}catch(Exception error){Notify(error.Message);}break;
                case FileCommand.Copy:CopyFiles();break;
                case FileCommand.Cut:CopyFiles(true);break;
                case FileCommand.CopyPath:try{Clipboard.SetText(String.Join(Environment.NewLine,Files.SelectedItems.Cast<ShelfItem>().Select(x=>x.Path)));}catch(Exception error){Notify(error.Message);}break;
                case FileCommand.Rename:QueueSelectedFileRename();break;
                case FileCommand.MoveOut:MoveOut();break;
                case FileCommand.Delete:await DeleteSelected();break;
                case FileCommand.RelocateFile:app.RelocateMapping(this,false);break;
                case FileCommand.RelocateFolder:app.RelocateMapping(this,true);break;
            }
        }
        void QueueSelectedFileRename(){Window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(BeginSelectedFileRename));}
        async Task DeleteSelected()
        {
            if(app.Busy || NameEditing || FileNameEditing || search.IsKeyboardFocusWithin || Files.SelectedItems.Count==0)return;
            FinishSelection(false);
            if(Box.UsesFolder){var paths=Files.SelectedItems.Cast<ShelfItem>().Select(x=>x.Path).ToArray();await app.Recycle(this,paths);}
            else if(!Box.UsesFolder)RemoveLinks();
        }
        void CopyFiles(){CopyFiles(false);}
        void CopyFiles(bool cut) { try { var paths=Files.SelectedItems.Cast<ShelfItem>().Where(x=>!x.Missing).Select(x=>x.Path).ToArray();if(paths.Length>0){Clipboard.SetDataObject(ClipboardFiles.Create(paths,cut),true);if(cut)Notify("已剪切 "+paths.Length+" 项，粘贴到目标文件夹后移动。");} } catch (Exception e) { Notify(e.Message); } }
        void RemoveLinks()
        {
            if (app.Busy) return; var paths = Files.SelectedItems.Cast<ShelfItem>().Select(x => x.Path).ToArray(); Box.Links.RemoveAll(p => paths.Contains(p, StringComparer.OrdinalIgnoreCase)); app.Save(); Refresh(); Notify("已移除 " + paths.Length + " 个映射，原文件保留原位。");
        }
        async internal void PickFiles()
        {
            if (app.Busy) return; app.ModalDepth++;
            try { var picker = new OpenFileDialog { Multiselect = true, CheckFileExists = true, Title = Box.Sync ? "选择要移动的文件" : "选择要映射的文件" }; if (picker.ShowDialog(Window) == true) await app.Import(this, Box, picker.FileNames); } finally { app.ModalDepth--; }
        }
        async internal void PickFolder()
        {
            if (app.Busy) return; app.ModalDepth++;
            try { using (var picker = new Forms.FolderBrowserDialog { Description = Box.Sync ? "选择要移动的文件夹" : "选择要映射的文件夹" }) if (picker.ShowDialog() == Forms.DialogResult.OK) await app.Import(this, Box, new[] { picker.SelectedPath }); } finally { app.ModalDepth--; }
        }
        async void MoveOut()
        {
            if (app.Busy) return; string[] paths = Files.SelectedItems.Cast<ShelfItem>().Select(x => x.Path).ToArray(); app.ModalDepth++;
            try { using (var picker = new Forms.FolderBrowserDialog { Description = "选择要移出的目标文件夹" }) if (picker.ShowDialog() == Forms.DialogResult.OK) await app.Import(this, new ShelfBox { Sync = true, Name = "目标文件夹", Folder = picker.SelectedPath }, paths); } finally { app.ModalDepth--; }
        }
    }
    internal static class EnumerableCompat
    {
        public static HashSet<string> ToHashSetCompat(this IEnumerable<string> values) { return new HashSet<string>(values, StringComparer.OrdinalIgnoreCase); }
    }
}
