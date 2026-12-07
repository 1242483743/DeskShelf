using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShapePath = System.Windows.Shapes.Path;

namespace DeskShelf
{
    internal static class DesktopUi
    {
        static ImageSource appIcon;
        internal static void Install(Application application)
        {
            FocusVisuals.Install();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskShelf.DeskTodoStyles.xaml"))
                application.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
        }
        internal static void Apply(Window window, ShelfState state, bool applySurface = true)
        {
            if (window.Icon == null) window.Icon = Icon();
            ThemePalette palette = ThemeCatalog.Get(state.ThemeId); string[] colors = state.Dark ? palette.Dark : palette.Light;
            string[] aliases = { "Card", "Text", "Muted", "Line", "Input", "Accent", "Hover" };
            for (int i = 0; i < colors.Length; i++)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i])); brush.Freeze();
                window.Resources[ThemeCatalog.ResourceNames[i]] = brush; window.Resources[aliases[i]] = brush;
            }
            window.Resources["AccentTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ThemeCatalog.AccentText(state.ThemeId, state.Dark)));
            window.Resources["InputLineBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(state.Dark ? "#505050" : "#DADAD8"));
            window.Resources["CheckLineBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(state.Dark ? "#777770" : "#8F8F89"));
            string settingsColor = SystemParameters.HighContrast ? colors[0] : state.Dark ? palette.SettingsDark : palette.SettingsLight;
            var settingsBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(settingsColor));
            settingsBrush.Freeze();
            window.Resources["SettingsPageBrush"] = settingsBrush;
            if (applySurface) ThemeAppearance.ApplySurface(window, state);
            MotionPreference.SetEnabled(window, !state.ReduceMotion);
        }
        internal static FrameworkElement Glyph(string data)
        {
            var grid = new Grid { Width = 16, Height = 16, IsHitTestVisible = false, UseLayoutRounding = false, SnapsToDevicePixels = false };
            var path = new ShapePath { Data = Geometry.Parse(data), StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            path.SetBinding(ShapePath.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) }); grid.Children.Add(path); return grid;
        }
        internal static FrameworkElement Dots()
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            for (int i = 0; i < 3; i++)
            {
                var dot = new System.Windows.Shapes.Ellipse { Width = 2.5, Height = 2.5, Margin = new Thickness(1.5, 0, 1.5, 0) };
                dot.SetBinding(System.Windows.Shapes.Shape.FillProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) }); panel.Children.Add(dot);
            }
            return panel;
        }
        internal static ImageSource Icon()
        {
            if (appIcon != null) return appIcon;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskShelf.Icon.png"))
            { var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze(); appIcon = image; return image; }
        }
        internal static System.Drawing.Icon TrayIcon(int pixels=0)
        {
            if(pixels<=0)
            {
                Native.Rect rect;var taskbar=Native.FindWindow("Shell_TrayWnd",null);
                pixels=taskbar!=IntPtr.Zero && Native.PhysicalWindowRect(taskbar,out rect) ? (int)Math.Round(16*Native.MonitorFor(rect).Scale) : System.Windows.Forms.SystemInformation.SmallIconSize.Width;
            }
            pixels=Math.Max(16,pixels);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskShelf.Icon.ico"))
                return new System.Drawing.Icon(stream,pixels,pixels);
        }
        internal static Window Card(Window owner, string title, double width)
        {
            var window = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height - 32, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI, Global User Interface"), FontSize = 12.5, UseLayoutRounding = true, ShowInTaskbar = owner == null, WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, Owner = owner };
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal); Apply(window, Program.State); return window;
        }
        internal static void Frame(Window window, UIElement content)
        {
            var grid = new Grid(); grid.Children.Add(new SoftCardShadow { Margin = new Thickness(8), IsHitTestVisible = false });
            var border = new Border { Margin = new Thickness(8), CornerRadius = new CornerRadius(18), Child = content };
            border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush"); grid.Children.Add(border); window.Content = grid;
            var outline = new InputOutline { Margin = new Thickness(8), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(.7), IsHitTestVisible = false, UseLayoutRounding = false }; outline.SetResourceReference(Border.BorderBrushProperty, "SurfaceLineBrush"); grid.Children.Add(outline);
        }
        internal static async Task<bool> Confirm(Window owner, string title, string message, string accept)
        {
            var result = new TaskCompletionSource<bool>(); var dialog = Card(owner, title, 350);
            if (owner == null) dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var panel = new StackPanel { Margin = new Thickness(22, 20, 22, 20) };
            var heading = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 13), TextWrapping = TextWrapping.Wrap };
            heading.MouseLeftButtonDown += delegate { dialog.DragMove(); }; panel.Children.Add(heading);
            var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 0, 0, 22) }; text.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); panel.Children.Add(text);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = "取消", MinWidth = 70, Margin = new Thickness(0, 0, 8, 0), IsCancel = true }; cancel.Click += delegate { dialog.Close(); };
            var yes = new Button { Content = accept, IsDefault = true, Style = (Style)dialog.FindResource("PrimaryButton") }; yes.Click += delegate { result.TrySetResult(true); dialog.Close(); };
            actions.Children.Add(cancel); actions.Children.Add(yes); panel.Children.Add(actions); Frame(dialog, panel);
            dialog.Closed += delegate { if (owner != null) owner.IsEnabled = true; result.TrySetResult(false); }; if (owner != null) owner.IsEnabled = false;
            dialog.Show(); yes.Focus(); return await result.Task;
        }
    }
}
