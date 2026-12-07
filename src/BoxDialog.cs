using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DeskShelf
{
    internal class BoxDialog
    {
        public ShelfBox Result;
        readonly Window dialog;
        readonly TextBox name, folder;
        readonly RadioButton mapping, sync, folderView;
        readonly TextBlock explanation, error, folderLabel;
        readonly StackPanel folderPanel;
        readonly ShelfBox original;
        readonly string boxId;
        readonly CheckBox automatic;
        bool customColor;
        string color;
        public BoxDialog(Window owner, ShelfBox box, bool preferFolderView = false)
        {
            original = box; boxId = box == null ? Guid.NewGuid().ToString("N") : box.Id; color = box == null ? "#496456" : box.Color; customColor = box != null && box.CustomColor;
            dialog = DesktopUi.Card(owner, box == null ? "新建独立收纳窗" : "收纳窗设置", 420); if (owner == null) dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var panel = new StackPanel { Margin = new Thickness(25, 22, 25, 24) };
            DesktopUi.Frame(dialog, new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }); TextOptions.SetTextFormattingMode(dialog, TextFormattingMode.Ideal);
            var title = new TextBlock { Text = dialog.Title, FontSize = 18.5, FontWeight = FontWeights.Medium, Margin = new Thickness(0, 0, 0, 23) };
            title.MouseLeftButtonDown += delegate { dialog.DragMove(); }; panel.Children.Add(title);
            panel.Children.Add(Label("名称（可留空）")); name = new TextBox { Text = box == null ? "" : box.Name, MaxLength = 40, Margin = new Thickness(0, 7, 0, 18) }; panel.Children.Add(name);
            panel.Children.Add(Label("收纳方式"));
            mapping = new RadioButton { Content = "映射收纳盒", IsChecked = !preferFolderView && (box == null || !box.UsesFolder), Margin = new Thickness(0, 12, 0, 10), Foreground = (Brush)dialog.FindResource("Text"), GroupName = "mode" };
            sync = new RadioButton { Content = "同步收纳盒", IsChecked = !preferFolderView && box != null && box.Sync, Margin = new Thickness(0, 0, 0, 10), Foreground = (Brush)dialog.FindResource("Text"), GroupName = "mode" };
            folderView = new RadioButton { Content = "文件夹收纳", IsChecked = preferFolderView || box != null && box.FolderView, Margin = new Thickness(0, 0, 0, 10), GroupName = "mode" };
            panel.Children.Add(mapping); panel.Children.Add(sync); panel.Children.Add(folderView);
            explanation = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = (Brush)dialog.FindResource("Muted"), Margin = new Thickness(0, 0, 0, 18), LineHeight = 19 }; panel.Children.Add(explanation);
            folderPanel = new StackPanel(); folderLabel = Label("实际存放位置"); folderPanel.Children.Add(folderLabel);
            automatic = new CheckBox { Content = "自动存放在程序目录", IsChecked = box == null || box.ManagedFolder || String.IsNullOrEmpty(box.Folder), Margin = new Thickness(0, 8, 0, 2) }; folderPanel.Children.Add(automatic);
            folder = new TextBox { Text = box == null ? "" : box.Folder, Margin = new Thickness(0, 7, 0, 7) }; folderPanel.Children.Add(folder);
            var browse = new Button { Content = "选择文件夹…", HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 17) };
            browse.Click += delegate { using (var pick = new Forms.FolderBrowserDialog { Description = folderView.IsChecked == true ? "选择要显示的文件夹" : "选择同步盒实际使用的文件夹", SelectedPath = Directory.Exists(folder.Text) ? folder.Text : "" }) if (pick.ShowDialog() == Forms.DialogResult.OK) { automatic.IsChecked = false; folder.Text = pick.SelectedPath; } }; folderPanel.Children.Add(browse); panel.Children.Add(folderPanel);
            panel.Children.Add(Label("窗口颜色")); var follow = new CheckBox { Content = "跟随全局主题", IsChecked = !customColor, Margin = new Thickness(0, 6, 0, 0) }; follow.Click += delegate { customColor = follow.IsChecked != true; }; panel.Children.Add(follow); var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 13) };
            foreach (string c in new[] { "#496456", "#79836A", "#55677D", "#82635D", "#796B4D", "#79708C" })
            {
                string current = c; var choice = new Button { Width = 32, Height = 28, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(4), Tag = c, ToolTip = c };
                choice.Content = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(6), Background = (Brush)new BrushConverter().ConvertFromString(c) };
                choice.BorderThickness = new Thickness(c == color ? 1 : 0);
                choice.Click += delegate { color = current; customColor = true; follow.IsChecked = false; foreach (Button button in colors.Children) button.BorderThickness = new Thickness((string)button.Tag == color ? 1 : 0); };
                colors.Children.Add(choice);
            }
            panel.Children.Add(colors); error = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(160, 75, 60)), TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 0, 0, 8) }; panel.Children.Add(error);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = "取消", IsCancel = true, Margin = new Thickness(0, 0, 7, 0) }; cancel.Click += delegate { dialog.DialogResult = false; };
            var save = new Button { Content = box == null ? "创建收纳盒" : "保存", Style = (Style)dialog.FindResource("PrimaryButton"), IsDefault = true, Padding = new Thickness(17, 9, 17, 9) }; save.Click += Save;
            actions.Children.Add(cancel); actions.Children.Add(save); panel.Children.Add(actions);
            mapping.Checked += delegate { Update(); }; sync.Checked += delegate { Update(); }; folderView.Checked += delegate { Update(); }; Update();
            name.TextChanged += delegate { UpdatePath(); }; automatic.Checked += delegate { UpdatePath(); }; automatic.Unchecked += delegate { UpdatePath(); }; UpdatePath();
            dialog.Loaded += delegate { name.Focus(); name.SelectAll(); };
        }
        TextBlock Label(string text) { return new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.Normal, Foreground = (Brush)dialog.FindResource("MutedBrush") }; }
        void Update()
        {
            bool moving = sync.IsChecked == true;
            bool viewing = folderView.IsChecked == true;
            folderLabel.Text = viewing ? "显示的文件夹" : "实际存放位置";
            if (viewing && automatic.IsChecked == true && !Directory.Exists(folder.Text)) folder.Text = "";
            explanation.Text = viewing ? "选择已有文件夹，实时显示当前层内容。拖到空白处默认复制，双击打开子文件夹。" : moving ? "把文件放入收纳目录。拖入附件时保存副本，按 Ctrl 拖入也可复制。收纳目录可随窗格改名。" : "添加文件引用，原文件保留原位。拖入附件时保存本地副本并添加引用。";
            folderPanel.Visibility = moving || viewing ? Visibility.Visible : Visibility.Collapsed; automatic.Visibility = viewing ? Visibility.Collapsed : Visibility.Visible; UpdatePath();
        }
        void UpdatePath()
        {
            bool auto = automatic.IsChecked == true && folderView.IsChecked != true;
            folder.IsReadOnly = auto;
            if (auto) folder.Text = original != null && original.ManagedFolder && name.Text.Trim() == original.Name ? original.Folder : ManagedFolders.Preview(name.Text, boxId, original != null && original.ManagedFolder ? original.ManagedRoot : Program.CollectionRoot, original != null && original.ManagedFolder ? original.Folder : null);
            folder.ToolTip = folder.Text;
        }
        void Save(object sender, RoutedEventArgs args)
        {
            try
            {
                var draft = original == null ? new ShelfBox { Id = boxId } : original.Copy(); draft.Name = name.Text; draft.Sync = sync.IsChecked == true; draft.FolderView = folderView.IsChecked == true; draft.Color = color; draft.CustomColor = customColor;
                Result = ManagedFolders.Prepare(original, draft, automatic.IsChecked == true, folder.Text, Program.CollectionRoot, Program.State); dialog.DialogResult = true;
            }
            catch (Exception e) { error.Text = e.Message; }
        }
        public bool Show() { return dialog.ShowDialog() == true; }
        internal void FillForTest(string title, bool moving, string path, string screenshot, bool viewing = false)
        {
            dialog.Loaded += delegate
            {
                dialog.Dispatcher.BeginInvoke(new Action(async delegate
                {
                    name.Text = title; if (moving) sync.IsChecked = true; if (viewing) folderView.IsChecked = true; if (!String.IsNullOrEmpty(path)) { automatic.IsChecked = false; folder.Text = path; }
                    dialog.UpdateLayout(); await System.Threading.Tasks.Task.Delay(160); UiTests.Capture(dialog, screenshot); Save(null, null);
                }));
            };
        }
    }
}
