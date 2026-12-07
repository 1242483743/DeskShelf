using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DeskShelf
{
    internal sealed partial class MainCenter
    {
        internal bool SettingsOpen;
        internal string SettingsCategory;
        string selectedId;
        SettingsMotion pageMotion, categoryMotion;
        bool advancedExpanded;
        internal readonly Dictionary<string, FrameworkElement> SettingsControls = new Dictionary<string, FrameworkElement>();
        internal T Find<T>(string name) where T : class { return Window.FindName(name) as T; }
        CollectionWindow[] Targets { get { return app.Windows.Where(w => selectedId == null || w.Box.Id == selectedId).ToArray(); } }
        void InitializeSettings()
        {
            Find<Button>("CategoryClose").Content = UiGlyphs.Icon(UiGlyphs.CloseMark);
            Find<Button>("SettingsBack").Click += delegate { CloseSettings(); };
            Find<Button>("CategoryClose").Click += delegate { CloseCategory(); };
            var layer = Find<Grid>("CategoryLayer"); layer.MouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (e.OriginalSource == layer) CloseCategory(); };
            pageMotion = new SettingsMotion(Find<Border>("SettingsBackdrop"), Find<Grid>("SettingsPanel"), 1, 10);
            categoryMotion = new SettingsMotion(layer, Find<Border>("CategorySurface"), .96, 8);
            layer.SizeChanged += delegate { layer.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, layer.ActualWidth), Math.Max(0, layer.ActualHeight)), 18, 18); SizeCategory(); };
            var titles = new[] { "基础功能", "外观", "收纳内容", "数据与管理" };
            var glyphs = new[] { UiGlyphs.Sliders, UiGlyphs.AppearanceMark, UiGlyphs.TrayMark, UiGlyphs.ArchiveMark };
            for (int index = 0; index < titles.Length; index++)
            {
                string name = titles[index]; var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(UiGlyphs.RowIcon(glyphs[index]));
                row.Children.Add(new TextBlock { Text = name, Margin = new Thickness(26, 0, 4, 0), FontSize = 14, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center }); var arrow = UiGlyphs.Chevron(true); Grid.SetColumn(arrow, 1); row.Children.Add(arrow);
                var button = new Button { Content = row, Height = 58, Padding = new Thickness(15, 7, 12, 7), Margin = new Thickness(0, 0, 0, 10), Style = (Style)Window.FindResource("SettingsCategoryButton") }; System.Windows.Automation.AutomationProperties.SetName(button, name); button.Click += delegate { OpenCategory(name); }; Find<StackPanel>("SettingsEntries").Children.Add(button);
            }
        }
        internal void OpenSettings(string boxId = null)
        {
            if (app.Busy) return; selectedId = boxId; CloseCategory(); SettingsOpen = true;
            Find<TextBlock>("SettingsTitle").Text = boxId == null ? "全局设置" : "窗格设置";
            Find<TextBlock>("SettingsSubtitle").Text = boxId == null ? "统一调整收纳窗的外观与行为" : (Targets.FirstOrDefault() == null ? "窗格已移除" : Targets[0].Box.DisplayName);
            bool opening = Find<Border>("SettingsBackdrop").Visibility != Visibility.Visible || !Find<Border>("SettingsBackdrop").IsHitTestVisible;
            overview.Visibility = Visibility.Collapsed;
            Show();
            pageMotion.SetVisible(true, opening && MotionPreference.GetEnabled(Window), 240);
            Find<Button>("SettingsBack").Focus();
        }
        internal void CloseSettings()
        {
            CloseCategory(false);
            SettingsOpen = false;
            pageMotion.SetVisible(false, Window.IsVisible && MotionPreference.GetEnabled(Window), 160, delegate { overview.Visibility = Visibility.Visible; });
        }
        internal void CloseCategory() { CloseCategory(true); }
        void CloseCategory(bool animate)
        {
            SettingsCategory = null;
            categoryMotion.SetVisible(false, animate && Window.IsVisible && MotionPreference.GetEnabled(Window), 150);
            if (SettingsOpen && animate) Find<Button>("SettingsBack").Focus();
        }
        void SizeCategory() { var surface = Find<Border>("CategorySurface"); surface.Width = Math.Min(520, Math.Max(220, Window.ActualWidth - 48)); surface.MaxHeight = Math.Max(170, Window.ActualHeight - 48); }
        void ShowCategory(bool animate)
        {
            SizeCategory();
            Find<ScrollViewer>("CategoryScroll").ScrollToTop();
            categoryMotion.SetVisible(true, animate && Window.IsVisible && MotionPreference.GetEnabled(Window), 180);
            if (animate) Find<Button>("CategoryClose").Focus();
        }
        internal void OpenCategory(string name)
        {
            bool opening = SettingsCategory != name;
            SettingsCategory = name; SettingsControls.Clear(); var panel = Find<StackPanel>("CategoryContent"); panel.Children.Clear(); Find<TextBlock>("CategoryTitle").Text = name; var targets = Targets;
            if (name == "基础功能")
            {
                Toggle(panel, "DesktopToggle", selectedId == null ? "全部嵌入桌面" : "嵌入桌面", "随桌面显示，不挡住其他软件", targets.Length > 0 && targets.All(w => w.Box.Desktop), value => { foreach (var w in Targets) { if (value) w.Embed(); else w.ShowForeground(); } app.Save(); });
                Toggle(panel, "LockToggle", selectedId == null ? "锁定全部窗格" : "锁定位置和大小", null, targets.Length > 0 && targets.All(w => w.Box.Locked), value => { foreach (var w in Targets) w.Box.Locked = value; app.Save(); });
                Toggle(panel, "StartupToggle", "开机自启", null, app.StartupEnabled(), value => { try { app.SetStartup(value); } catch (Exception e) { Label(panel, "自启设置未完成：" + e.Message); ((CheckBox)SettingsControls["StartupToggle"]).IsChecked = app.StartupEnabled(); } });
                Toggle(panel, "SecondaryStartupToggle", "仅连接副屏时自启", "自动在副屏恢复各窗格上次位置；手动启动不受限", app.State.StartOnSecondaryOnly, value =>
                {
                    try { if (value) app.SetStartup(true); foreach (var w in app.Windows) w.Remember(); app.State.StartOnSecondaryOnly = value; app.Save(); OpenCategory("基础功能"); }
                    catch (Exception e) { Label(panel, "副屏自启设置未完成：" + e.Message); ((CheckBox)SettingsControls["SecondaryStartupToggle"]).IsChecked = app.State.StartOnSecondaryOnly; }
                });
                if (app.State.StartOnSecondaryOnly)
                {
                    Label(panel, "目标副屏"); var display = new ComboBox { Height = 38, Margin = new Thickness(10, 0, 10, 8) }; var any = new ComboBoxItem { Content = "任意副屏", Tag = "" }; display.Items.Add(any); display.SelectedItem = any;
                    var screens = Native.PhysicalMonitors().Where(m => !m.IsPrimary).ToArray();
                    foreach (var screen in screens) { var item = new ComboBoxItem { Content = screen.DeviceName.Replace("\\\\.\\", "") + " · " + screen.Work.Width + " × " + screen.Work.Height, Tag = screen.DeviceName }; display.Items.Add(item); if (String.Equals(screen.DeviceName, app.State.SecondaryDeviceName, StringComparison.OrdinalIgnoreCase)) display.SelectedItem = item; }
                    if (!String.IsNullOrEmpty(app.State.SecondaryDeviceName) && display.SelectedItem == any) { var offline = new ComboBoxItem { Content = "上次选择的副屏（未连接）", Tag = app.State.SecondaryDeviceName }; display.Items.Add(offline); display.SelectedItem = offline; }
                    display.SelectionChanged += delegate { app.State.SecondaryDeviceName = (string)((ComboBoxItem)display.SelectedItem).Tag; app.Save(); }; panel.Children.Add(display); SettingsControls["SecondaryDisplaySelect"] = display;
                    Label(panel, app.StartupEnabled() ? "开机时等待副屏连接，随后恢复窗格位置。" : "副屏条件已开启，请同时打开“开机自启”。");
                }
                Toggle(panel, "ConfirmMovesToggle", "移动文件前确认", "同步收纳会改变文件的真实位置", app.State.ConfirmMoves, value => { app.State.ConfirmMoves = value; app.Save(); });
                var advanced = new StackPanel();
                Toggle(advanced, "ResizeSnapToggle", "尺寸吸附停顿", "接近其他窗格宽高时短暂停住；按住 Alt 可临时关闭", app.State.SizeSnapEnabled != false, value => { app.State.SizeSnapEnabled = value; app.Save(); });
                Toggle(advanced, "MoveSnapToggle", "移动对齐停顿", "靠近其他窗格边缘时对齐；按住 Alt 可临时关闭", app.State.MoveSnapEnabled != false, value => { app.State.MoveSnapEnabled = value; app.Save(); });
                Toggle(advanced, "DeskTodoSnapToggle", "与 DeskTodo 对齐", "拖动或缩放时参考正在显示的 DeskTodo 窗口；按住 Alt 可临时跳过", app.State.DeskTodoSnapEnabled != false, value => { app.State.DeskTodoSnapEnabled = value; app.Save(); });
                AddAdvanced(panel, advanced);
            }
            else if (name == "外观")
            {
                var grid = new UniformGrid { Columns = 3, Margin = new Thickness(10, 0, 3, 2) };
                foreach (var palette in ThemeCatalog.All)
                {
                    string id = palette.Id; var choice = new RadioButton { Content = palette.Name, Tag = (Brush)new BrushConverter().ConvertFromString(palette.Swatch), GroupName = "Palette", IsChecked = app.State.ThemeId == id, Style = (Style)Window.FindResource("ThemeChoice") };
                    choice.Checked += delegate { app.State.ThemeId = id; app.ThemeChanged(); };
                    if (id == "graphite") { choice.Margin = new Thickness(10, 0, 10, 8); panel.Children.Add(choice); } else grid.Children.Add(choice);
                }
                panel.Children.Add(grid); Toggle(panel, "DarkToggle", "深色外观", "主题与深色外观适用于全部窗格", app.State.Dark, value => { app.State.Dark = value; app.ThemeChanged(); });
                Toggle(panel, "FrostedGlassToggle", "毛玻璃", "嵌入桌面时虚化壁纸，窗格随配色染色", app.State.FrostedGlass, value => { app.State.FrostedGlass = value; app.ThemeChanged(); });
                Label(panel, selectedId == null ? "全部窗格透明度" : "当前窗格透明度"); var row = new Grid { Margin = new Thickness(10, 0, 10, 12) }; row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
                var slider = new Slider { Minimum = 30, Maximum = 100, Value = targets.Length == 0 ? 100 : targets[0].Box.Opacity * 100, TickFrequency = 5, IsSnapToTickEnabled = true, Style = (Style)Window.FindResource("SettingSlider") };
                var percent = new TextBlock { Text = ((int)slider.Value) + "%", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right }; percent.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); Grid.SetColumn(percent, 1);
                slider.ValueChanged += delegate { foreach (var w in Targets) { w.Box.Opacity = slider.Value / 100; w.ApplyTheme(); } percent.Text = ((int)slider.Value) + "%"; app.SaveSoon(); }; row.Children.Add(slider); row.Children.Add(percent); panel.Children.Add(row); SettingsControls["OpacitySlider"] = slider;
                Divider(panel); Toggle(panel, "ReduceMotionToggle", "减少动画", null, app.State.ReduceMotion, value => { app.State.ReduceMotion = value; app.ThemeChanged(); });
            }
            else if (name == "收纳内容")
            {
                if (targets.Length == 0) Label(panel, "请先新建窗格。");
                else
                {
                    if (selectedId != null) { Label(panel, targets[0].Box.ModeText); if (targets[0].Box.FolderView) Action(panel, "打开原文件夹", delegate { Program.Open(Targets[0].Box.Folder); }); else { Action(panel, "添加文件…", targets[0].PickFiles); Action(panel, "添加文件夹…", targets[0].PickFolder); } Action(panel, "修改名称、收纳方式和颜色…", delegate { var w = Targets.FirstOrDefault(); if (w != null) app.Edit(w); }); }
                    Label(panel, "排序方式"); var sort = new ComboBox { Height = 38, Margin = new Thickness(10, 0, 10, 12) }; foreach (var text in new[] { "名称", "最近修改", "文件类型", "手动排序" }) sort.Items.Add(text);
                    sort.SelectedIndex = targets[0].Box.Sort == "modified" ? 1 : targets[0].Box.Sort == "type" ? 2 : targets[0].Box.Sort == "manual" ? 3 : 0; sort.SelectionChanged += delegate { foreach (var w in Targets) w.SetSort(sort.SelectedIndex == 1 ? "modified" : sort.SelectedIndex == 2 ? "type" : sort.SelectedIndex == 3 ? "manual" : "name"); }; panel.Children.Add(sort); SettingsControls["SortSelect"] = sort;
                    Label(panel, "图标大小"); var size = new ComboBox { Height = 38, Margin = new Thickness(10, 0, 10, 12) }; foreach (var text in new[] { "小图标", "中图标", "大图标" }) size.Items.Add(text); size.SelectedIndex = targets[0].Box.IconSize == 24 ? 0 : targets[0].Box.IconSize == 40 ? 2 : 1;
                    size.SelectionChanged += delegate { foreach (var w in Targets) w.SetIconSize(size.SelectedIndex == 0 ? 24 : size.SelectedIndex == 2 ? 40 : 32); }; panel.Children.Add(size); SettingsControls["IconSizeSelect"] = size;
                    Toggle(panel,"FitIconsToggle","自适应单页","根据窗格大小调整图标和间距，在一页内显示当前项目",targets.All(w=>w.Box.FitIconsToPage),value=>{foreach(var w in Targets)w.SetFitIcons(value);});
                    AddGapControl(panel,"横向间隙",true,TileLayout.Horizontal(targets[0].Box));
                    AddGapControl(panel,"纵向间隙",false,TileLayout.Vertical(targets[0].Box));
                    Action(panel, "统一本屏窗格大小", delegate { var w = selectedId == null ? app.OnDisplay(app.CurrentDisplay()).FirstOrDefault() : Targets.FirstOrDefault(); if (w != null) app.UnifySizes(w); });
                }
            }
            else
            {
                Action(panel, "新建独立收纳窗…", delegate { app.Edit(null); }); Action(panel, "排列此屏幕的窗格", app.ArrangeAll); Action(panel, "打开数据目录", async delegate { string error = null; try { Program.Open(Program.Store.Root); } catch (Exception e) { error = e.Message; } if (error != null) await DesktopUi.Confirm(Window, "无法打开数据目录", error, "知道了"); });
                Action(panel, "撤销上次收纳", async delegate { var w = Targets.FirstOrDefault(); if (w != null) await app.Undo(w); });
                Action(panel,"备份与恢复…",delegate{OpenBackups();});
                if (selectedId != null) Action(panel, "移除此收纳窗…", delegate { var w = Targets.FirstOrDefault(); if (w != null) app.Remove(w); }); Divider(panel); Action(panel, "退出程序", app.Exit);
            }
            ShowCategory(opening);
        }
        void AddAdvanced(Panel panel, StackPanel content)
        {
            var reveal = new AdvancedReveal { Child = content };
            var toggle = new Button { Style = (Style)Window.FindResource("ActionButton") };
            bool scrollOnReveal = false;
            reveal.SizeChanged += delegate
            {
                if (!scrollOnReveal || !reveal.Expanded || reveal.ActualHeight < 52) return;
                scrollOnReveal = false;
                reveal.BringIntoView(new Rect(0, 0, reveal.ActualWidth, 52));
            };
            Action updateLabel = delegate
            {
                toggle.Content = UiGlyphs.Caption("高级设置", advancedExpanded ? UiGlyphs.ChevronDown : UiGlyphs.ChevronRight);
                System.Windows.Automation.AutomationProperties.SetName(toggle, advancedExpanded ? "收起高级设置" : "展开高级设置");
            };
            toggle.Click += delegate
            {
                advancedExpanded = !advancedExpanded;
                scrollOnReveal = advancedExpanded;
                updateLabel();
                reveal.SetExpanded(advancedExpanded, MotionPreference.GetEnabled(Window));
                if (advancedExpanded) toggle.BringIntoView();
            };
            updateLabel();
            panel.Children.Add(toggle);
            panel.Children.Add(reveal);
            reveal.SetExpanded(advancedExpanded, false);
        }
        void Toggle(Panel panel, string id, string text, string description, bool value, Action<bool> change)
        {
            var content = new StackPanel(); content.Children.Add(new TextBlock { Text = text }); if (description != null) { var subtitle = new TextBlock { Text = description, FontSize = 10, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap }; subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); content.Children.Add(subtitle); }
            var toggle = new CheckBox { Content = content, IsChecked = value, Style = (Style)Window.FindResource("SettingToggle") }; System.Windows.Automation.AutomationProperties.SetName(toggle, text); toggle.Click += delegate { change(toggle.IsChecked == true); }; panel.Children.Add(toggle); SettingsControls[id] = toggle;
        }
        void AddGapControl(Panel panel,string label,bool horizontal,int value)
        {
            Label(panel,label);var row=new Grid{Margin=new Thickness(10,0,10,12)};row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(36)});
            var slider=new Slider{Minimum=0,Maximum=24,Value=value,TickFrequency=1,IsSnapToTickEnabled=true,SmallChange=1,LargeChange=4,Style=(Style)Window.FindResource("SettingSlider")};var text=new TextBlock{Text=value.ToString(),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};text.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");Grid.SetColumn(text,1);
            slider.ValueChanged+=delegate{int gap=(int)Math.Round(slider.Value);foreach(var target in Targets)target.SetGaps(horizontal ? gap : TileLayout.Horizontal(target.Box),horizontal ? TileLayout.Vertical(target.Box) : gap);text.Text=gap.ToString();};row.Children.Add(slider);row.Children.Add(text);panel.Children.Add(row);SettingsControls[horizontal ? "HorizontalGapSlider" : "VerticalGapSlider"]=slider;
        }
        void Action(Panel panel, string text, Action action) { var button = new Button { Content = text, Style = (Style)Window.FindResource("ActionButton") }; button.Click += delegate { action(); }; panel.Children.Add(button); }
        void Label(Panel panel, string text) { var label = new TextBlock { Text = text, FontSize = 11, Margin = new Thickness(10, 12, 10, 8), TextWrapping = TextWrapping.Wrap }; label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); panel.Children.Add(label); }
        void Divider(Panel panel) { var line = new Border { Height = 1, Margin = new Thickness(10, 14, 10, 18) }; line.SetResourceReference(Border.BackgroundProperty, "LineBrush"); panel.Children.Add(line); }
    }
}
