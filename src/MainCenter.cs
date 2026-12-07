using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeskShelf
{
    internal sealed partial class MainCenter
    {
        internal readonly Window Window;
        readonly ShelfApp app;
        readonly StackPanel collections;
        readonly Grid overview;
        readonly Image headerIcon;
        internal readonly System.Collections.Generic.Dictionary<string, Button> OpenButtons = new System.Collections.Generic.Dictionary<string, Button>();
        internal readonly System.Collections.Generic.Dictionary<string, Button> RemoveButtons = new System.Collections.Generic.Dictionary<string, Button>();
        internal MainCenter(ShelfApp owner)
        {
            app = owner; Window = Program.LoadWindow("SettingsSurface.xaml"); Window.Title = "DeskShelf · 主界面"; Window.Width = 420; Window.Height = 600; Window.MaxHeight = SystemParameters.WorkArea.Height - 32; Window.SizeToContent = SizeToContent.Manual; Window.ShowInTaskbar = true; Window.WindowStartupLocation = WindowStartupLocation.CenterScreen; DesktopUi.Apply(Window, app.State);
            var root = new Grid { Margin = new Thickness(22, 20, 22, 16) }; root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            overview = root;
            var heading = new Grid { Margin = new Thickness(0, 0, 0, 20) }; heading.ColumnDefinitions.Add(new ColumnDefinition()); heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); heading.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            headerIcon = new Image { Width = 30, Height = 30, Margin = new Thickness(0, 0, 8, 0) };
            brand.Children.Add(headerIcon);
            ApplyHeaderIcon();
            brand.Children.Add(new TextBlock { Text = "桌面收纳", FontSize = 21, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center });
            heading.Children.Add(brand);
            var subtitle = new TextBlock { Text = "管理你的独立收纳窗", FontSize = 11.5, Margin = new Thickness(0, 5, 0, 0) }; subtitle.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); Grid.SetRow(subtitle, 1); Grid.SetColumnSpan(subtitle, 2); heading.Children.Add(subtitle);
            brand.MouseLeftButtonDown += delegate { Window.DragMove(); }; subtitle.MouseLeftButtonDown += delegate { Window.DragMove(); };
            var headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(headerActions, 1); heading.Children.Add(headerActions);
            var settingsEntry = new Button { Name = "MainSettingsButton", Content = UiGlyphs.Caption("设置", UiGlyphs.Sliders), Style = (Style)Window.FindResource("PageBackButton"), Width = 68, Height = 34, VerticalAlignment = VerticalAlignment.Center, ToolTip = "全局设置" }; settingsEntry.Click += delegate { OpenSettings(); }; headerActions.Children.Add(settingsEntry);
            var close = new Button { Name = "MainCloseButton", Style = (Style)Window.FindResource("IconButton"), Height = 34, VerticalAlignment = VerticalAlignment.Center, Content = UiGlyphs.Icon(UiGlyphs.CloseMark), ToolTip = "隐藏主界面，收纳窗继续运行" }; headerActions.Children.Add(close); close.Click += delegate { Window.Hide(); }; root.Children.Add(heading);
            var add = new Button { Content = UiGlyphs.Caption("新建收纳窗", UiGlyphs.AddMark), Style = (Style)Window.FindResource("PrimaryButton"), Margin = new Thickness(0, 0, 0, 18) }; add.Click += delegate { app.Edit(null); Refresh(); }; Grid.SetRow(add, 1); root.Children.Add(add);
            System.Windows.Automation.AutomationProperties.SetName(settingsEntry, "设置");
            System.Windows.Automation.AutomationProperties.SetName(close, "隐藏主界面");
            System.Windows.Automation.AutomationProperties.SetName(add, "新建收纳窗");
            collections = new StackPanel(); var scroll = new ScrollViewer { Content = collections, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 4, 0) }; Grid.SetRow(scroll, 2); root.Children.Add(scroll);
            var actions = new StackPanel { Margin = new Thickness(0, 14, 0, 0) }; var arrange = new Button { Content = UiGlyphs.Caption("排列此屏幕的窗格", UiGlyphs.Arrangement), Style = (Style)Window.FindResource("ActionButton") }; arrange.Click += delegate { app.ArrangeAll(); }; actions.Children.Add(arrange);
            System.Windows.Automation.AutomationProperties.SetName(arrange, "排列此屏幕的窗格");
            var foot = new TextBlock { Text = "收纳窗独立运行 · 数据仅保存在本机", FontSize = 10, Margin = new Thickness(0, 7, 0, 0) }; foot.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); actions.Children.Add(foot); Grid.SetRow(actions, 3); root.Children.Add(actions);
            var layers = (Grid)Window.Content; Window.Content = null; layers.Children.Insert(0, root); DesktopUi.Frame(Window, layers); InitializeSettings();
            Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { if (!app.Exiting) { e.Cancel = true; Window.Hide(); } };
            Window.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) { if (SettingsCategory != null) CloseCategory(); else if (SettingsOpen) CloseSettings(); else Window.Hide(); e.Handled = true; } };
        }
        internal void Refresh()
        {
            DesktopUi.Apply(Window, app.State); ApplyHeaderIcon(); collections.Children.Clear(); OpenButtons.Clear(); RemoveButtons.Clear();
            foreach (var collection in app.Windows)
            {
                var target = collection; var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var glyph = UiGlyphs.RowIcon(target.ScreenUnavailable ? UiGlyphs.DisplayMark : target.Box.FolderView ? UiGlyphs.FolderMark : target.Box.Sync ? UiGlyphs.TrayMark : UiGlyphs.LinkMark);
                row.Children.Add(glyph);
                var labels = new StackPanel { Margin = new Thickness(26, 0, 4, 0) };
                labels.Children.Add(new TextBlock { Text = target.Box.DisplayName, FontSize = 13.5, FontWeight = FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis });
                var detail = new TextBlock { Text = target.Box.ModeText + (target.ScreenUnavailable ? " · 等待所属显示器连接" : " · 点击打开小窗"), FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0) }; detail.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); labels.Children.Add(detail); row.Children.Add(labels); var arrow = UiGlyphs.Chevron(true); Grid.SetColumn(arrow, 1); row.Children.Add(arrow);
                var entry = new Button { Content = row, Height = 68, Padding = new Thickness(15, 7, 12, 7), Margin = new Thickness(0, 0, 0, 10), Style = (Style)Window.FindResource("SettingsCategoryButton") };
                entry.IsEnabled = !target.ScreenUnavailable;
                System.Windows.Automation.AutomationProperties.SetName(entry, "打开“" + target.Box.DisplayName + "”小窗"); entry.Click += delegate { if (app.Windows.Contains(target)) target.OpenCollectionForeground(); }; OpenButtons[target.Box.Id] = entry;
                var line = new Grid(); line.ColumnDefinitions.Add(new ColumnDefinition()); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); line.Children.Add(entry);
                var responses = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(responses, 1); line.Children.Add(responses);
                if (target.ScreenUnavailable)
                {
                    var moveHere = new Button { Content = "移到本屏", Style = (Style)Window.FindResource("IconButton"), Width = 64, Height = 34, ToolTip = "将这个窗格分配到主界面所在的显示器" };
                    moveHere.Click += delegate { app.MoveOfflinePaneHere(target); }; responses.Children.Add(moveHere);
                }
                var remove = new Button { Content = "移除", Style = (Style)Window.FindResource("IconButton"), Width = 44, Height = 34, Margin = new Thickness(4, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center, ToolTip = "移除此收纳窗，保留所有真实文件" }; responses.Children.Add(remove);
                System.Windows.Automation.AutomationProperties.SetName(remove, "移除“" + target.Box.DisplayName + "”"); remove.Click += delegate { if (app.Windows.Contains(target)) app.Remove(target); }; RemoveButtons[target.Box.Id] = remove; collections.Children.Add(line);
            }
            if (app.Windows.Count == 0) collections.Children.Add(new TextBlock { Text = "还没有收纳窗，点击上方按钮创建。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 15, 10, 15) });
        }
        internal void Show()
        {
            Refresh(); Window.WindowState = WindowState.Normal; Window.Show(); var handle = new WindowInteropHelper(Window).Handle; Native.ShowWindow(handle, 9); Window.Activate(); Native.SetForegroundWindow(handle);
        }
        internal void ApplyHeaderIcon()
        {
            headerIcon.Source = ThemeAppearance.HeaderIcon((Brush)Window.Resources["AccentBrush"], (Brush)Window.Resources["HoverBrush"]);
        }
    }
}
