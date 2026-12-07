using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DeskShelf
{
    internal static class UiTests
    {
        public static int ExitCode = 1;
        static readonly List<string> lines = new List<string>();
        static void Assert(bool result, string label) { if (!result) throw new Exception("FAIL: " + label); lines.Add("PASS: " + label); }
        static RenderTargetBitmap Render(Window window)
        {
            window.UpdateLayout(); var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * 2), (int)Math.Ceiling(window.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32); bitmap.Render(window); return bitmap;
        }
        static void Save(BitmapSource bitmap, string path) { var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using (var file = File.Create(path)) png.Save(file); }
        internal static void Capture(Window window, string path) { Save(Render(window), path); }
        internal static void CapturePair(Window first, Window second, string path)
        {
            var a = Render(first); var b = Render(second); double gap = 18;
            var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) { dc.DrawImage(a, new Rect(0, 0, first.ActualWidth, first.ActualHeight)); dc.DrawImage(b, new Rect(first.ActualWidth + gap, 0, second.ActualWidth, second.ActualHeight)); }
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling((first.ActualWidth + second.ActualWidth + gap) * 2), (int)Math.Ceiling(Math.Max(first.ActualHeight, second.ActualHeight) * 2), 192, 192, PixelFormats.Pbgra32); bitmap.Render(visual); Save(bitmap, path);
        }
        public static async Task Run(ShelfApp app, string output)
        {
            Directory.CreateDirectory(output);
            try
            {
                await Task.Delay(350); var state = app.State; string root = Program.Store.Root;
                Assert(app.Windows.Count == 2, "one independent window is created for each saved box");
                var a = app.Windows[0]; var b = app.Windows[1];
                Assert(a.Desktop.Handle != b.Desktop.Handle && a.Desktop.Handle != IntPtr.Zero && b.Desktop.Handle != IntPtr.Zero, "each collection has a distinct native window handle");
                Assert(Native.GetParent(a.Desktop.Handle) == IntPtr.Zero && Native.GetParent(b.Desktop.Handle) == IntPtr.Zero, "collections have no shared container window");
                Native.Rect ar, br; Native.PhysicalWindowRect(a.Desktop.Handle, out ar); Native.PhysicalWindowRect(b.Desktop.Handle, out br);
                Assert(ar.Right <= br.Left || br.Right <= ar.Left || ar.Bottom <= br.Top || br.Bottom <= ar.Top, "initial collection windows are arranged without overlap");
                var popup = TrayPopup.Show(app); popup.Close(); popup.Dismiss(); popup.Close(); await Task.Delay(50);
                Assert(popup.IsClosed && popup.ActionExecutions == 0 && TrayPopup.Current == null, "closing tray menu is idempotent during deactivation");
                popup = TrayPopup.Show(app); a.Window.Activate(); await Task.Delay(100);
                Assert(popup.IsClosed && popup.ActionExecutions == 0, "focus loss dismisses tray menu without invoking any action");
                popup = TrayPopup.Show(app); popup.Buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); popup.Dismiss(); popup.Close(); await Task.Delay(100);
                Assert(popup.IsClosed && popup.ActionExecutions == 1, "tray command runs exactly once after close and deactivation complete");
                popup = TrayPopup.Show(app); var replacement = TrayPopup.Show(app);
                Assert(popup.IsClosed && TrayPopup.Current == replacement, "reopening tray menu replaces previous popup safely"); replacement.Close();
                for (int i = 0; i < 20; i++) { var repeated = TrayPopup.Show(app); repeated.Dismiss(); repeated.Close(); await Task.Delay(5); Assert(repeated.IsClosed, "tray close cycle " + (i + 1)); }
                Assert(!File.Exists(Path.Combine(root, "error.log")), "tray lifecycle regression produces no dispatcher exception");
                string fixtures = Path.Combine(root, "示例原文件"); Directory.CreateDirectory(fixtures);
                foreach (string name in new[] { "项目方案.md", "产品清单.txt", "参考说明.txt" }) { string path = Path.Combine(fixtures, name); File.WriteAllText(path, "DeskShelf example"); a.Box.Links.Add(path); }
                foreach (string name in new[] { "设计资料", "工作项目", "模型文件" }) { string path = Path.Combine(fixtures, name); Directory.CreateDirectory(path); a.Box.Links.Add(path); }
                foreach (string name in new[] { "待归档.txt", "工作计划.md", "阅读记录.txt" }) File.WriteAllText(Path.Combine(b.Box.Folder, name), "inbox example");
                Directory.CreateDirectory(Path.Combine(b.Box.Folder, "项目文档")); Directory.CreateDirectory(Path.Combine(b.Box.Folder, "共享资料"));
                app.RefreshAll(); await Task.Delay(750);
                Assert(a.Files.Items.Count == 6 && b.Files.Items.Count == 5, "independent icon grids display each box content");
                Native.PhysicalWindowRect(a.Desktop.Handle, out ar); int expectedIconPixels = (int)Math.Ceiling(a.Box.IconSize * Native.MonitorScale(Native.MonitorFor(ar).Handle));
                lines.Add("ICON pixels=" + String.Join(",", a.Items.Where(item => item.Directory).Select(item => item.Icon is BitmapSource ? ((BitmapSource)item.Icon).PixelWidth.ToString() : "none")) + " expected=" + expectedIconPixels);
                Assert(a.Items.Where(item => item.Directory).All(item => item.Icon is BitmapSource && ((BitmapSource)item.Icon).PixelWidth >= expectedIconPixels), "folder artwork in actual panes matches the current display's physical-pixel requirements");
                Assert(FindChild<WrapPanel>(a.Files) != null, "files use a wrapping icon grid");
                await SelectionUiTests.Run(a, fixtures, output, Assert);
                CapturePair(a.Window, b.Window, Path.Combine(output, "独立收纳窗-浅色.png"));
                a.Files.SelectedIndex = 0; var context = a.FileMenu(); await Task.Delay(100);
                Assert(context.Placement == System.Windows.Controls.Primitives.PlacementMode.MousePoint && a.Files.SelectedItems.Count == 1, "file context menu opens at the pointer and preserves selection while commands are available"); context.IsOpen = false;
                a.Files.SelectedIndex = 0; var selectedRow = a.Files.ItemContainerGenerator.ContainerFromIndex(0) as DependencyObject; a.ClearSelectionOnBackground(selectedRow); Assert(a.Files.SelectedItems.Count == 1, "clicking a file retains normal selection behavior");
                a.ClearSelectionOnBackground(a.Files); a.Filter(); Assert(a.Files.SelectedItems.Count == 0, "clicking pane background clears selection and refresh does not select the file again");
                a.Notify("第一条提示"); await Task.Delay(1600); a.Notify("新提示"); await Task.Delay(1700); Assert(a.Find<FrameworkElement>("NoticeBar").Visibility == Visibility.Visible, "a newer notice restarts its three-second display time"); await Task.Delay(1550); Assert(a.Find<FrameworkElement>("NoticeBar").Visibility == Visibility.Collapsed, "notices disappear automatically after three seconds");
                app.OpenMain(); await Task.Delay(100); var mainEntry = app.Center.OpenButtons[a.Box.Id]; mainEntry.ApplyTemplate(); var cardOutline = mainEntry.Template.FindName("Surface", mainEntry) as InputOutline;
                Assert(cardOutline != null, "main pane cards use an inset pixel-aligned outline on all edges"); cardOutline.BorderBrush = (Brush)app.Center.Window.FindResource("AccentBrush"); await Task.Delay(100);
                double cardScale = PresentationSource.FromVisual(app.Center.Window).CompositionTarget.TransformToDevice.M11; var cardBitmap = new RenderTargetBitmap((int)Math.Round(app.Center.Window.ActualWidth * cardScale), (int)Math.Round(app.Center.Window.ActualHeight * cardScale), 96 * cardScale, 96 * cardScale, PixelFormats.Pbgra32); cardBitmap.Render(app.Center.Window);
                Assert(OutlineIsUniform(cardBitmap, cardOutline, app.Center.Window, cardScale), "main pane card bottom edge is present and matches the top and side edges at actual DPI"); Save(cardBitmap, Path.Combine(output, "主界面卡片-完整四边.png")); cardOutline.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
                app.OpenMain(); app.Center.OpenSettings(a.Box.Id); Assert(app.Center.SettingsOpen && app.Center.Find<StackPanel>("SettingsEntries").Children.Count == 4, "DeskTodo-style settings overview has four category cards");
                Capture(app.Center.Window, Path.Combine(output, "DeskTodo风格-设置总览.png")); app.Center.OpenCategory("外观");
                Capture(app.Center.Window, Path.Combine(output, "DeskTodo风格-外观设置.png"));
                Assert(app.Center.SettingsControls.ContainsKey("DarkToggle") && app.Center.SettingsControls.ContainsKey("OpacitySlider"), "appearance category uses shared DeskTodo switch and slider styles");
                app.Center.OpenSettings(); app.Center.OpenCategory("收纳内容"); app.Center.Window.UpdateLayout();
                var comboOutline = FindChild<InputOutline>(FindChild<ComboBox>(app.Center.Find<StackPanel>("CategoryContent"))); comboOutline.BorderBrush = (Brush)app.Center.Window.FindResource("AccentBrush");
                await Task.Delay(200);
                var styleSource = PresentationSource.FromVisual(app.Center.Window); double styleScale = styleSource.CompositionTarget.TransformToDevice.M11;
                var styleBitmap = new RenderTargetBitmap((int)Math.Round(app.Center.Window.ActualWidth * styleScale), (int)Math.Round(app.Center.Window.ActualHeight * styleScale), 96 * styleScale, 96 * styleScale, PixelFormats.Pbgra32); styleBitmap.Render(app.Center.Window); Save(styleBitmap, Path.Combine(output, "下拉框-实际DPI描边.png"));
                Assert(OutlineIsUniform(styleBitmap, comboOutline, app.Center.Window, styleScale), "dropdown border has equal visible thickness on all four edges at the actual screen DPI");
                lines.Add("OUTLINE DPI=" + styleScale + " size=" + comboOutline.ActualWidth + "," + comboOutline.ActualHeight + " ink=" + comboOutline.InkBounds + " origin=" + comboOutline.TranslatePoint(new Point(), app.Center.Window));
                app.Center.CloseSettings();
                Assert(a.Find<Button>("MenuButton") == null && a.Find<Grid>("SettingsPanel") == null, "collection contains no settings button or settings page");
                var paneMenu = a.CreatePaneMenu();
                var headers = paneMenu.Items.OfType<MenuItem>().Select(x => x.Header.ToString()).ToArray();
                var layoutMenu=paneMenu.Items.OfType<MenuItem>().Single(x=>x.Header as string=="图标布局");
                var layoutHeaders=layoutMenu.Items.OfType<MenuItem>().Select(x=>x.Header as string).ToArray();
                Assert(headers.Contains("命名…") && headers.Contains("图标布局") && headers.Contains("统一本屏窗格大小") && headers.Contains("全局设置…") && layoutHeaders.Contains("排序方式") && layoutHeaders.Contains("图标大小") && layoutHeaders.Contains("图标间距") && layoutHeaders.Contains("自适应单页"), "pane menu groups sorting, icon size, spacing and adaptive mode under icon layout and scopes sizing to its display");
                Assert(!headers.Contains("折叠窗格") && !headers.Contains("展开窗格") && !headers.Contains("隐藏窗格"),"pane right-click menu omits folding and hiding commands");
                var topItems=paneMenu.Items.OfType<MenuItem>().ToArray();var expandable=topItems.Select((item,index)=>new{item,index}).Where(x=>x.item.Items.Count>0).Select(x=>x.index).ToArray();
                Assert(expandable.Length==4 && expandable.Last()-expandable.First()==3 && layoutMenu.Items.OfType<MenuItem>().Where(x=>x.Items.Count>0).All(x=>x.Items.OfType<MenuItem>().All(y=>y.Items.Count==0)),"all expandable root options are consecutive and icon layout needs no fourth menu level");
                paneMenu.Items.OfType<MenuItem>().Single(x => x.Header as string == "全局设置…").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert(app.Center.SettingsOpen && app.Center.Window.IsVisible, "pane global-settings command opens settings in the main interface"); app.Center.CloseSettings();
                a.BeginNameEdit(); a.Find<TextBox>("TitleEditor").Text = "取消的名称"; Assert(a.NameEditing && a.Find<FrameworkElement>("TitleEditSurface").Visibility == Visibility.Visible && !Application.Current.Windows.Cast<Window>().Any(w => w.Title == "窗格命名"), "naming edits the header in place without opening a naming dialog"); a.EndNameEdit(false);
                string nameBefore = a.Box.Name; string folderBefore = a.Box.Folder; a.BeginNameEdit(); a.Find<TextBox>("TitleEditor").Text = "行内命名"; Assert(a.EndNameEdit(true) && a.Box.Name == "行内命名" && !Directory.Exists(folderBefore) && Directory.Exists(a.Box.Folder), "saving the inline title also renames its managed directory"); app.RenameBox(a.Box, nameBefore);
                a.BeginNameEdit(); a.Find<TextBox>("TitleEditor").Text = "不保存"; a.EndNameEdit(false); Assert(a.Box.Name == nameBefore, "canceling inline title editing leaves name and storage unchanged");
                Assert(headers.Contains("新建收纳窗…") && headers.Contains("创建文件夹") && headers.Contains("更改收纳方式") && headers.Contains("更改窗口颜色") && headers.Contains("删除此收纳窗…"), "pane menu includes folder creation, pane creation, removal, collection mode and window color commands");
                a.SetPaneColor("#82635D", false); Assert(a.Box.CustomColor && ((SolidColorBrush)a.Window.Resources["CardBrush"]).Color != ((SolidColorBrush)b.Window.Resources["CardBrush"]).Color && !b.Box.CustomColor, "window color changes the selected pane surface without recoloring other panes"); a.SetPaneColor(a.Box.Color, true);
                app.Center.OpenSettings(); app.Center.OpenCategory("基础功能"); var secondaryToggle = (CheckBox)app.Center.SettingsControls["SecondaryStartupToggle"]; secondaryToggle.IsChecked = true; secondaryToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(state.StartOnSecondaryOnly && app.StartupEnabled() && app.Center.SettingsControls.ContainsKey("SecondaryDisplaySelect"), "secondary-only startup enables startup and exposes a target-display selector without modifying the real registry in QA"); Capture(app.Center.Window, Path.Combine(output, "副屏自启-设置.png"));
                secondaryToggle = (CheckBox)app.Center.SettingsControls["SecondaryStartupToggle"]; secondaryToggle.IsChecked = false; secondaryToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); app.Center.CloseSettings();
                string oldName = a.Box.Name; Assert(app.RenameBox(a.Box, "  资料窗格  ") && a.Window.Title.StartsWith("资料窗格"), "pane naming updates title and main interface while preserving box identity");
                Assert(app.RenameBox(a.Box, "   ") && a.Box.Name == "" && a.Find<TextBlock>("BoxName").Text == "未命名", "blank names remain usable and expose a title that can be double-clicked"); app.RenameBox(a.Box, oldName);
                a.SetSort("modified"); Assert(a.Box.Sort == "modified" && b.Box.Sort == "name", "pane sorting affects only its own collection"); a.SetSort("name");
                a.SetIconSize(40); a.Window.UpdateLayout();
                Assert((double)a.Window.Resources["FileIconSize"] == 40 && (double)a.Window.Resources["IconTileSize"] == 56 && b.Box.IconSize == 32, "icon size changes actual image and tile dimensions for only one pane"); a.SetIconSize(32);
                a.ApplyDimensions(390, 445); b.ApplyDimensions(350, 405); b.ToggleFold();
                app.UnifySizes(a); Assert(a.Box.Width == b.Box.Width && a.Box.Height == b.Box.Height && b.Box.Collapsed && b.Window.Height <= CollectionWindow.FoldHeight + 1, "unify sizes changes expanded dimensions and preserves folded state"); b.ToggleFold();
                a.ApplyDimensions(300, 350); b.ApplyDimensions(360, 420); a.BeginResizeSession(); a.ApplyResizeSample(357, 417, false);
                Assert(Math.Abs(a.Window.Width - 360) < 1 && Math.Abs(a.Window.Height - 420) < 1 && a.Find<FrameworkElement>("SnapHint").Visibility == Visibility.Visible, "resize gesture uses matching peer sizes and displays alignment feedback");
                a.ApplyResizeSample(359, 419, true); Assert(Math.Abs(a.Window.Width - 359) < 1 && a.Find<FrameworkElement>("SnapHint").Visibility == Visibility.Collapsed, "Alt bypass releases the live window from snap feedback"); a.FinishResizeSession();
                Assert(a.Find<FrameworkElement>("WidthSnapLine").Visibility == Visibility.Collapsed && a.Find<FrameworkElement>("HeightSnapLine").Visibility == Visibility.Collapsed, "resize completion clears all alignment overlays");
                a.ApplyDimensions(360, 420); b.ApplyDimensions(360, 420); await Task.Delay(300);
                Native.PhysicalWindowRect(a.Desktop.Handle, out ar); Native.PhysicalWindowRect(b.Desktop.Handle, out br);
                double moveScale = Native.MonitorScale(Native.MonitorFor(ar).Handle);var ownCard=DeskTodoAlignment.Own(a.Window,a.Find<Border>("Surface"),moveScale,ar);var peerCard=DeskTodoAlignment.Own(b.Window,b.Find<Border>("Surface"),moveScale,br);int alignedY=(int)Math.Round(peerCard.VisibleBottom+MoveSnap.Gap*moveScale-ownCard.InsetTop),nudge=(int)Math.Round(3*moveScale);
                a.BeginMoveSession(); a.ApplyMoveSample(br.Left + nudge, alignedY + nudge, false); Native.Rect aligned=a.MovePreviewRect;
                Assert(Math.Abs(aligned.Left - br.Left) <= 1 && Math.Abs(aligned.Top - alignedY) <= 1 && a.Find<FrameworkElement>("SnapHint").Visibility == Visibility.Visible, "live move gesture aligns pane edges and spacing with visible feedback");
                a.ApplyMoveSample(br.Left + nudge, alignedY + nudge, true); aligned=a.MovePreviewRect;
                Assert(aligned.Left == br.Left + nudge && aligned.Top == alignedY + nudge && a.Find<FrameworkElement>("SnapHint").Visibility == Visibility.Collapsed, "Alt bypass releases the actual moving window from alignment");
                state.MoveSnapEnabled = false; a.ApplyMoveSample(br.Left + nudge, alignedY + nudge, false); aligned=a.MovePreviewRect;
                Assert(aligned.Left == br.Left + nudge && aligned.Top == alignedY + nudge, "global move-alignment setting disables the live detent"); state.MoveSnapEnabled = true;
                a.FinishMoveSession(true,false); Assert(a.Find<FrameworkElement>("WidthSnapLine").Visibility == Visibility.Collapsed && a.Find<FrameworkElement>("HeightSnapLine").Visibility == Visibility.Collapsed, "move completion clears alignment feedback");
                a.Desktop.Move(ar.Left, ar.Top, ar.Right - ar.Left, ar.Bottom - ar.Top); a.Remember();
                a.Desktop.Move(ar.Left + 35, ar.Top + 20, ar.Right - ar.Left, ar.Bottom - ar.Top); a.Remember();
                Native.Rect other; Native.PhysicalWindowRect(b.Desktop.Handle, out other);
                Assert(other.Left == br.Left && other.Top == br.Top && Math.Abs(a.Box.X - (ar.Left + 35)) < 2, "moving one window leaves other window unchanged");
                double oldWidth = b.Window.Width; a.SetSize(410, 460); a.Remember();
                Assert(Math.Abs(a.Box.Width - 410) < 1 && Math.Abs(b.Window.Width - oldWidth) < 1, "window dimensions are independent and persisted");
                a.ToggleFold(); Assert(a.Box.Collapsed && a.Window.Height <= CollectionWindow.FoldHeight + 1 && b.Window.Height > 180, "collapse reduces only the selected window to its title bar");
                a.ToggleFold(); Assert(!a.Box.Collapsed && Math.Abs(a.Window.Height - 460) < 1, "expansion restores that window's previous full height");
                a.OpenSearch(); a.Find<TextBox>("Search").Text = "方案";
                Assert(a.Files.Items.Count == 1 && b.Files.Items.Count == 5, "search filters only its own independent window"); a.Find<TextBox>("Search").Clear();
                File.WriteAllText(Path.Combine(b.Box.Folder, "外部新增.txt"), "watch"); await Task.Delay(1100);
                Assert(b.Files.Items.Count == 6, "folder changes refresh the corresponding independent window");
                string moving = Path.Combine(fixtures, "移动验证.txt"); File.WriteAllText(moving, "moving"); await app.Import(b, b.Box, new[] { moving });
                Assert(!File.Exists(moving) && File.Exists(Path.Combine(b.Box.Folder, "移动验证.txt")), "sync import physically moves files");
                await app.Undo(b); Assert(File.Exists(moving) && !File.Exists(Path.Combine(b.Box.Folder, "移动验证.txt")), "undo restores files moved through independent windows");
                await app.Import(a, a.Box, new[] { moving }); Assert(File.Exists(moving) && a.Box.Links.Contains(moving), "mapping import preserves source location");
                await app.Undo(a); Assert(File.Exists(moving) && !a.Box.Links.Contains(moving), "undo removes only the mapping");
                await Task.Delay(500);
                a.Find<FrameworkElement>("NoticeBar").Visibility = b.Find<FrameworkElement>("NoticeBar").Visibility = Visibility.Collapsed; a.Find<Grid>("SearchBar").Visibility = Visibility.Collapsed;
                state.Dark = true; app.ThemeChanged(); CapturePair(a.Window, b.Window, Path.Combine(output, "独立收纳窗-深色.png"));
                Assert(((SolidColorBrush)a.Window.Resources["Card"]).Color.R == 32 && ((SolidColorBrush)b.Window.Resources["Card"]).Color.R == 32, "dark theme updates all independent windows"); state.Dark = false; app.ThemeChanged();
                Native.DesktopUnavailableForTest = true;
                try { bool attached = a.Embed(); a = app.Windows.First(w => w.Box.Id == a.Box.Id); Assert(!attached && a.Box.Desktop && a.Window.IsVisible, "startup before Explorer is ready preserves desktop preference and a visible fallback pane"); }
                finally { Native.DesktopUnavailableForTest = false; }
                bool embeddedA = a.Embed(), embeddedB = b.Embed(); a = app.Windows.First(w => w.Box.Id == a.Box.Id); b = app.Windows.First(w => w.Box.Id == b.Box.Id); Assert(embeddedA && embeddedB && a.Desktop.IsAttached && b.Desktop.IsAttached, "each independent collection embeds into Explorer desktop, including recovery after desktop availability returns");
                a.BeginNameEdit(); await Task.Delay(80); Assert(a.NameEditing && a.Desktop.IsAttached && a.Find<TextBox>("TitleEditor").IsKeyboardFocused, "embedded desktop panes focus the inline name editor without detaching"); a.EndNameEdit(false);
                Assert((Native.GetWindowLongPtr(a.Desktop.Handle, Native.GWL_EXSTYLE).ToInt64() & 8) == 0 && (Native.GetWindowLongPtr(b.Desktop.Handle, Native.GWL_EXSTYLE).ToInt64() & 8) == 0, "desktop collections remain non-topmost");
                app.ShowAll(); Assert(a.Desktop.IsAttached && b.Desktop.IsAttached && a.Box.Desktop && b.Box.Desktop, "show-all never cancels desktop embedding");
                object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); int toggles = 0; bool minimized = false;
                try
                {
                    bool visible = false;
                    for (int i = 0; i < 2 && !visible; i++)
                    {
                        shell.GetType().InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); toggles++; await Task.Delay(600);
                        Native.Rect position; Native.PhysicalWindowRect(a.Desktop.Handle, out position);
                        var hit = Native.WindowFromPoint(new Native.Point { X = (position.Left + position.Right) / 2, Y = (position.Top + position.Bottom) / 2 });
                        lines.Add("DESKTOP VISUAL " + i + ": " + a.Desktop.Describe() + " hit=" + hit + " hitClass=" + Native.ClassName(hit));
                        visible = hit == a.Desktop.Handle || Native.IsChild(a.Desktop.Handle, hit);
                    }
                    if (!visible)
                    {
                        shell.GetType().InvokeMember("MinimizeAll", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); minimized = true; await Task.Delay(1200);
                        Native.Rect r; Native.PhysicalWindowRect(a.Desktop.Handle, out r); var hit = Native.WindowFromPoint(new Native.Point { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 });
                        visible = hit == a.Desktop.Handle || Native.IsChild(a.Desktop.Handle, hit); lines.Add("DESKTOP MINIMIZED hit=" + hit + " class=" + Native.ClassName(hit)); CaptureDesktopPixels(a, Path.Combine(output, "桌面最小化-实际画面.png"));
                    }
                    Assert(visible && a.Desktop.IsAttached && b.Desktop.IsAttached, "Show Desktop leaves the actual desktop collection visible at its screen position");
                    await Task.Delay(800);
                    Assert(CaptureDesktopPixels(a, Path.Combine(output, "桌面嵌入-实际画面.png")), "embedded collection actually paints its card on the desktop rather than showing wallpaper through an empty HWND");
                }
                finally { if (minimized) shell.GetType().InvokeMember("UndoMinimizeAll", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); if (toggles % 2 != 0) shell.GetType().InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
                app.OpenMain(); Assert(app.Center.Window.IsVisible && app.Center.Window.ShowInTaskbar && Native.GetParent(new System.Windows.Interop.WindowInteropHelper(app.Center.Window).Handle) == IntPtr.Zero, "main interface opens as a separate taskbar window above desktop collections");
                Assert(a.Box.Desktop && b.Box.Desktop && a.Desktop.IsAttached && b.Desktop.IsAttached, "opening main interface preserves desktop collection modes");
                double savedWidth = a.Box.Width, savedHeight = a.Box.Height;
                app.Center.OpenButtons[a.Box.Id].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(2300); a = app.Windows.First(w => w.Box.Id == a.Box.Id);
                Assert(a.Window.IsVisible && !app.Center.SettingsOpen && a.ForegroundPreview && !a.Desktop.IsAttached && a.Box.Desktop, "main open entry exposes the actual file collection without changing its desktop preference");
                Assert(a.Find<Grid>("Root").Visibility == Visibility.Visible && a.Find<Grid>("SettingsPanel") == null && b.Desktop.IsAttached, "opening a small window shows files rather than settings and leaves other collections embedded");
                Assert(a.Box.Width == savedWidth && a.Box.Height == savedHeight, "opening and repairing visibility never shrinks saved window dimensions");
                a.Embed(); a = app.Windows.First(w => w.Box.Id == a.Box.Id); Assert(a.Desktop.IsAttached && !a.ForegroundPreview, "return-to-desktop button restores the opened collection");
                object desktopShell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                try
                {
                    await ExposeDesktop(a, desktopShell);
                    Assert(CaptureDesktopPixels(a, Path.Combine(output, "放回桌面-实际画面.png")), "returning a previously opened collection to desktop recreates a visibly painted card");
                    desktopShell.GetType().InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, desktopShell, null); await Task.Delay(600);
                    desktopShell.GetType().InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, desktopShell, null); await Task.Delay(600);
                    await ExposeDesktop(a, desktopShell);
                    Assert(CaptureDesktopPixels(a, Path.Combine(output, "桌面切换往返-实际画面.png")), "embedded collection still paints after repeated Show Desktop transitions");
                }
                finally { desktopShell.GetType().InvokeMember("UndoMinimizeAll", System.Reflection.BindingFlags.InvokeMethod, null, desktopShell, null); System.Runtime.InteropServices.Marshal.FinalReleaseComObject(desktopShell); }
                app.Center.OpenSettings(a.Box.Id); await Task.Delay(2300);
                Assert(app.Center.SettingsOpen && app.Center.Window.IsVisible && a.Desktop.IsAttached && a.Box.Desktop, "all settings open in main interface without detaching a collection");
                app.Center.CloseSettings(); Assert(a.Box.Desktop && a.Desktop.IsAttached, "closing main settings leaves collection embedding unchanged");
                Capture(app.Center.Window, Path.Combine(output, "主界面-移除与标题对齐.png"));
                Assert(app.Center.RemoveButtons.Count == app.Windows.Count && app.Center.RemoveButtons.Values.All(button => (string)button.Content == "移除"), "main collection rows expose remove actions rather than settings actions");
                app.Center.RemoveButtons[a.Box.Id].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(150);
                var removeDialog = Application.Current.Windows.Cast<Window>().Single(w => w.Title == "移除收纳窗");
                Assert(removeDialog.Owner == app.Center.Window && removeDialog.IsVisible && !app.Center.Window.IsEnabled && a.Desktop.IsAttached, "removal confirmation belongs to the main interface while its collection stays embedded");
                FindButton(removeDialog, "取消").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
                Assert(app.Windows.Contains(a) && app.State.Boxes.Contains(a.Box) && app.Center.Window.IsEnabled && app.ModalDepth == 0, "canceling removal preserves the collection and restores the main interface");
                app.Center.Window.Close(); Assert(!app.Center.Window.IsVisible && a.Window.IsVisible && b.Window.IsVisible, "closing main interface only hides manager and preserves collection windows");
                a.ShowForeground(); a = app.Windows.First(w => w.Box.Id == a.Box.Id); Assert(!a.Desktop.IsAttached && b.Desktop.IsAttached, "one collection can detach while the other remains embedded");
                var dialog = new BoxDialog(a.Window, null); dialog.FillForTest("灵感资料", false, "", Path.Combine(output, "新建独立收纳窗.png"));
                Assert(dialog.Show() && dialog.Result.Name == "灵感资料", "new collection dialog accepts custom title");
                app.ApplyBoxChanges(null, dialog.Result); var c = app.AddWindow(dialog.Result);
                Assert(app.Windows.Count == 3 && c.Desktop.Handle != a.Desktop.Handle && c.Window.IsVisible, "adding a box immediately opens a third independent window");
                string bound = Path.Combine(root, "文件夹视图"); Directory.CreateDirectory(Path.Combine(bound, "子目录")); File.WriteAllText(Path.Combine(bound, "已有.txt"), "existing"); File.WriteAllText(Path.Combine(bound, "子目录", "下层.txt"), "nested");
                var viewDialog = new BoxDialog(app.Center.Window, null); viewDialog.FillForTest("", false, bound, Path.Combine(output, "文件夹收纳-创建.png"), true);
                Assert(viewDialog.Show() && viewDialog.Result.FolderView && !viewDialog.Result.ManagedFolder, "new folder-view collection selects an existing folder without creating automatic storage");
                var viewBox = app.ApplyBoxChanges(null, viewDialog.Result); var viewWindow = app.AddWindow(viewBox); Assert(await Eventually(() => viewWindow.Files.Items.Count == 2) && viewBox.Folder == bound && viewWindow.Find<TextBlock>("ModeLabel").Text == "文件夹收纳", "folder-view pane immediately displays the selected folder's existing files");
                File.WriteAllText(Path.Combine(bound, "新增.txt"), "watch"); Assert(await Eventually(() => viewWindow.Files.Items.Count == 3), "folder-view watcher refreshes when a file is added to the selected directory");
                Assert(viewWindow.Items.Any(item => item.Directory && item.Path == Path.Combine(bound, "子目录")) && !viewWindow.Items.Any(item => item.Path == Path.Combine(bound, "子目录", "下层.txt")), "folder-view pane displays subfolders as folders rather than flattening their contents");
                app.Center.Refresh(); app.Center.RemoveButtons[viewBox.Id].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100); var viewRemoveDialog = Application.Current.Windows.Cast<Window>().Single(w => w.Title == "移除收纳窗"); FindButton(viewRemoveDialog, "移除").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100); Assert(app.Windows.Count == 3 && File.Exists(Path.Combine(bound, "已有.txt")) && File.Exists(Path.Combine(bound, "新增.txt")) && File.Exists(Path.Combine(bound, "子目录", "下层.txt")), "removing folder-view collection retains the original directory and every file");
                app.OpenMain(); var emptyDialog = new BoxDialog(app.Center.Window, null); emptyDialog.FillForTest("", true, "", Path.Combine(output, "空名称-自动同步目录.png"));
                Assert(emptyDialog.Show() && emptyDialog.Result.Name == "" && emptyDialog.Result.ManagedFolder, "new sync collection dialog accepts an empty name and automatic storage without a folder picker");
                var removeBox = app.ApplyBoxChanges(null, emptyDialog.Result); var removable = app.AddWindow(removeBox); string beforeRename = removeBox.Folder; string retainedFile = Path.Combine(beforeRename, "保留.txt"); File.WriteAllText(retainedFile, "preserve");
                Assert(app.RenameBox(removeBox, "自动改名验证") && !Directory.Exists(beforeRename) && File.Exists(Path.Combine(removeBox.Folder, "保留.txt")), "live pane naming renames its generated folder and retains actual files");
                string removeFolder = removeBox.Folder; retainedFile = Path.Combine(removeFolder, "保留.txt"); var modeMenu = removable.CreatePaneMenu().Items.OfType<MenuItem>().Single(item => item.Header as string == "更改收纳方式"); ((MenuItem)modeMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert(!removeBox.Sync && removeBox.Links.Contains(retainedFile) && File.Exists(retainedFile), "right-click mode command converts existing sync files into mappings in place");
                modeMenu = removable.CreatePaneMenu().Items.OfType<MenuItem>().Single(item => item.Header as string == "更改收纳方式"); ((MenuItem)modeMenu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Assert(removeBox.Sync && File.Exists(retainedFile), "right-click mode command switches back to its actual sync directory"); app.Center.Refresh();
                app.Center.RemoveButtons[removeBox.Id].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100); removeDialog = Application.Current.Windows.Cast<Window>().Single(w => w.Title == "移除收纳窗");
                FindButton(removeDialog, "移除").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
                Assert(!state.Boxes.Contains(removeBox) && !app.Windows.Contains(removable) && app.Windows.Count == 3 && File.ReadAllText(retainedFile) == "preserve" && Directory.Exists(removeFolder), "confirmed removal closes only that collection and preserves its actual folder and files");
                a.Box.Desktop = true; a.Embed(); a = app.Windows.First(w => w.Box.Id == a.Box.Id); foreach (var w in app.Windows) w.Window.Hide(); Program.Wake.Set(); await Task.Delay(2500);
                Assert(app.Windows.All(w => w.Window.IsVisible && (w.Box.Desktop ? w.Desktop.IsAttached : !w.Desktop.IsAttached)), "second-instance wake preserves desktop embedding preferences");
                a.Desktop.Move(-30000, -30000, 450, 525); a.ShowForeground(); a = app.Windows.First(w => w.Box.Id == a.Box.Id); Native.PhysicalWindowRect(a.Desktop.Handle, out ar); var area = Native.MonitorFor(ar).Work;
                Assert(ar.Left >= area.Left && ar.Top >= area.Top && ar.Right <= area.Right && ar.Bottom <= area.Bottom, "off-screen independent window recovers into monitor working area");
                a.Remember(); b.Remember(); c.Remember(); app.Save(); var loaded = Program.Store.Load();
                Assert(loaded.Boxes.Count == 3 && loaded.Boxes.All(w => w.HasPlacement) && Math.Abs(loaded.Boxes[0].Width - a.Box.Width) < 1, "each collection's geometry and data survive restart");
                app.ArrangeAll(); await Task.Delay(300); CapturePair(a.Window, b.Window, Path.Combine(output, "独立收纳窗-预览.png"));
                using(var held=new FileStream(Program.Store.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)) { app.Exit(); Assert(!app.Exiting && app.Windows.All(window=>window.Window.IsVisible) && Directory.GetFiles(root,"settings-unsaved-*.json").Length>0,"exit is canceled when configuration cannot be saved and current panes receive a recovery snapshot"); }
                Assert(app.TrySave() && app.LastSaveError==null,"the application can save and exit normally after configuration access recovers");
                lines.Add("SUCCESS: " + lines.Count(x => x.StartsWith("PASS:")) + " independent-window checks. Isolated data: " + root); ExitCode = 0;
            }
            catch (Exception e) { lines.Add(e.ToString()); }
            finally { File.WriteAllLines(Path.Combine(output, "ui-report.txt"), lines); app.Exit(); }
        }
        static async Task<bool> Eventually(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(100);
            return condition();
        }
        static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent is T) return (T)parent;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var result = FindChild<T>(VisualTreeHelper.GetChild(parent, i)); if (result != null) return result; } return null;
        }
        static Button FindButton(DependencyObject parent, string caption)
        {
            var button = parent as Button; if (button != null && button.Content as string == caption) return button;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var found = FindButton(VisualTreeHelper.GetChild(parent, i), caption); if (found != null) return found; } return null;
        }
        static bool OutlineIsUniform(BitmapSource bitmap, InputOutline outline, Window window, double scale)
        {
            byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0); var color = ((SolidColorBrush)outline.BorderBrush).Color;
            Point origin = outline.TranslatePoint(new Point(), window); int left = (int)Math.Floor(origin.X * scale), top = (int)Math.Floor(origin.Y * scale), right = (int)Math.Ceiling((origin.X + outline.ActualWidth) * scale), bottom = (int)Math.Ceiling((origin.Y + outline.ActualHeight) * scale), cx = (left + right) / 2, cy = (top + bottom) / 2;
            Func<int, int, bool> ink = (x, y) => { int i = (y * bitmap.PixelWidth + x) * 4; return Math.Abs(pixels[i] - color.B) <= 1 && Math.Abs(pixels[i + 1] - color.G) <= 1 && Math.Abs(pixels[i + 2] - color.R) <= 1; };
            int a = Enumerable.Range(top, 8).Count(y => ink(cx, y)), b = Enumerable.Range(bottom - 8, 8).Count(y => ink(cx, y)), c = Enumerable.Range(left, 8).Count(x => ink(x, cy)), d = Enumerable.Range(right - 8, 8).Count(x => ink(x, cy));
            return a > 0 && a == b && a == c && a == d;
        }
        static async Task ExposeDesktop(CollectionWindow collection, object shell)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                shell.GetType().InvokeMember("MinimizeAll", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); await Task.Delay(700);
                Native.Rect rect; Native.PhysicalWindowRect(collection.Desktop.Handle, out rect); var hit = Native.WindowFromPoint(new Native.Point { X = (rect.Left + rect.Right) / 2, Y = (rect.Top + rect.Bottom) / 2 });
                if (hit == collection.Desktop.Handle || Native.IsChild(collection.Desktop.Handle, hit)) return;
            }
            throw new Exception("Desktop pixel capture blocked by another foreground window.");
        }
        static bool CaptureDesktopPixels(CollectionWindow window, string path)
        {
            Native.Rect rect; Native.PhysicalWindowRect(window.Desktop.Handle, out rect);
            using (new Native.PhysicalDpiScope())
            using (var bitmap = new System.Drawing.Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top))
            {
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap)) graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, bitmap.Size);
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                var expected = ((SolidColorBrush)window.Window.Resources["CardBrush"]).Color; int matches = 0;
                foreach (var point in new[] { new Point(.5,.15), new Point(.1,.5), new Point(.9,.5), new Point(.5,.85) })
                { var color = bitmap.GetPixel((int)(bitmap.Width * point.X), (int)(bitmap.Height * point.Y)); if (Math.Abs(color.R - expected.R) <= 8 && Math.Abs(color.G - expected.G) <= 8 && Math.Abs(color.B - expected.B) <= 8) matches++; }
                return matches >= 3;
            }
        }
    }
}
