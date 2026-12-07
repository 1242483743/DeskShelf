using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace DeskShelf
{
    internal static class ThemeAppearanceTests
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            var profile = new Store(Path.Combine(root, "appearance-profile"));
            var state = new ShelfState();
            check(state.ThemeId == "graphite" && ThemeCatalog.Get(state.ThemeId).Name == "柔白" && !state.FrostedGlass,
                "new profiles start in Soft White with frosted glass off");
            state.ThemeId = "forest";
            state.FrostedGlass = true;
            profile.Save(state);
            state = profile.Load();
            check(state.ThemeId == "forest" && state.FrostedGlass, "stored theme choice and frosted glass preference survive reload");

            var pane = Program.LoadWindow("BoxWindow.xaml");
            var surface = (Border)pane.FindName("Surface");
            var title = (TextBlock)pane.FindName("BoxName");
            var editor = (TextBox)pane.FindName("TitleEditor");
            check(title.FontSize == 21 && title.FontWeight == FontWeights.Medium && editor.FontSize == 20 && editor.FontWeight == FontWeights.SemiBold,
                "the pane uses DeskTodo's title weight and increases the weight of the inline title editor");
            var settings = Program.LoadWindow("SettingsSurface.xaml");
            DesktopUi.Apply(settings, state);
            var back = (Button)settings.FindName("SettingsBack");
            var category = (TextBlock)settings.FindName("CategoryTitle");
            check(back.FontSize == 13 && back.FontWeight == FontWeights.Medium && category.FontSize == 18.5 && category.FontWeight == FontWeights.Medium,
                "settings back and category controls use the intended font sizes and weights");
            settings.Close();
            DesktopUi.Apply(pane, state);
            var color = (SolidColorBrush)pane.Resources["AccentBrush"];
            var icon = ThemeAppearance.HeaderIcon(color, (Brush)pane.Resources["HoverBrush"]);
            var outline = ((DrawingGroup)icon.Drawing).Children[1] as GeometryDrawing;
            check(icon.IsFrozen && outline != null && outline.Pen.Brush == color,
                "the shelf header icon is a frozen vector drawn with the active theme accent");

            if (!SystemParameters.HighContrast)
            {
                var green = (RadialGradientBrush)surface.Background;
                check(green.IsFrozen && green.GradientStops[1].Color.A == 238 && surface.BorderBrush is LinearGradientBrush && surface.Effect == null,
                    "the real pane uses a lightly translucent gradient and border without a blur effect on its contents");
                state.ThemeId = "coral";
                DesktopUi.Apply(pane, state);
                var pink = (RadialGradientBrush)surface.Background;
                check(pink.GradientStops[1].Color != green.GradientStops[1].Color, "switching themes immediately retints an existing pane");
                ThemeAppearance.ApplySurface(pane, state, Colors.SteelBlue);
                check(((RadialGradientBrush)surface.Background).GradientStops[1].Color != pink.GradientStops[1].Color,
                    "a pane's own color can tint its glass independently of the global palette");
                CheckGlass(root, check);
                state.Dark = true;
                DesktopUi.Apply(pane, state);
                check(((SolidColorBrush)pane.Resources["SettingsPageBrush"]).Color == (Color)ColorConverter.ConvertFromString("#2A2429"),
                    "dark mode uses the reference settings page swatch");
            }
            state.FrostedGlass = false;
            DesktopUi.Apply(pane, state);
            check(surface.Background == pane.Resources["CardBrush"] && surface.BorderBrush == pane.Resources["LineBrush"],
                "switching glass off immediately restores the pane's solid themed paint");
            check(new WindowInteropHelper(pane).Handle == IntPtr.Zero, "appearance checks do not create a desktop window");
            pane.Close();
        }

        static void CheckGlass(string root, Action<bool, string> check)
        {
            var left = new Drawing.Rectangle(-320, 0, 320, 400);
            var right = new Drawing.Rectangle(0, 0, 320, 400);
            var span = Drawing.Rectangle.Union(left, right);
            WallpaperTile[] tiles;
            using (var wallpaper = new Drawing.Bitmap(span.Width, span.Height))
            {
                using (var painting = Drawing.Graphics.FromImage(wallpaper))
                {
                    painting.Clear(Drawing.Color.RoyalBlue);
                    painting.FillRectangle(Drawing.Brushes.Coral, 0, 0, 160, 400);
                    painting.FillRectangle(Drawing.Brushes.Gold, 0, 240, 320, 160);
                    painting.FillRectangle(Drawing.Brushes.LightSeaGreen, 320, 240, 320, 160);
                }
                tiles = new[] { WallpaperTiles.CreateTile(wallpaper, left, span, WallpaperTiles.Placement.Span, Drawing.Color.Black),
                    WallpaperTiles.CreateTile(wallpaper, right, span, WallpaperTiles.Placement.Span, Drawing.Color.Black) };
            }
            var nearEdge = Pixel(tiles[0].Image, 40, 20);
            check(tiles[0].Image.IsFrozen && tiles[1].Image.IsFrozen && nearEdge.R > 90 && nearEdge.B > 130,
                "wallpaper detail is blurred before compositing and shared as frozen bitmaps");
            var sample = new Rect(-220, 20, 360, 340);
            var view = new DrawingVisual();
            var paint = WallpaperBackdrop.Compose(Brushes.White, tiles, sample, .32);
            using (var drawing = view.RenderOpen()) drawing.DrawRectangle(paint, null, new Rect(sample.Size));
            var rendered = new RenderTargetBitmap(360, 340, 96, 96, PixelFormats.Pbgra32);
            rendered.Render(view);
            var coral = Pixel(rendered, 18, 45);
            var blue = Pixel(rendered, 295, 45);
            check(paint.IsFrozen && coral.R > blue.R + 30 && blue.B > coral.B + 20 &&
                WallpaperBackdrop.Compose(Brushes.White, tiles, new Rect(800, 800, 80, 80), .32) == null,
                "desktop coordinates sample the correct wallpaper across a negative-origin monitor seam and fall back outside connected displays");

            var pane = Program.LoadWindow("BoxWindow.xaml");
            var state = new ShelfState { FrostedGlass = true };
            DesktopUi.Apply(pane, state);
            TileLayout.Apply(pane.Resources, new ShelfBox());
            ((TextBlock)pane.FindName("BoxName")).Text = "项目资料";
            ((TextBlock)pane.FindName("ModeLabel")).Text = "文件夹收纳";
            ((TextBlock)pane.FindName("Count")).Text = "3";
            ((Image)pane.FindName("BoxIcon")).Source = ThemeAppearance.HeaderIcon((Brush)pane.Resources["Accent"], (Brush)pane.Resources["Hover"]);
            ((Button)pane.FindName("FoldButton")).Content = DesktopUi.Glyph("M 3,10.5 L 8,5.5 L 13,10.5");
            var folderIcon = ShellIcons.Get(root, true);
            ((ListBox)pane.FindName("Files")).ItemsSource = new[] { new ShelfItem { Name = "设计资料", Icon = folderIcon },
                new ShelfItem { Name = "项目文档", Icon = folderIcon }, new ShelfItem { Name = "参考文件", Icon = folderIcon } };
            ((FrameworkElement)pane.FindName("Empty")).Visibility = Visibility.Collapsed;
            var content = (FrameworkElement)pane.Content;
            pane.Content = null;
            content.Resources = pane.Resources;
            content.SetValue(TextElement.FontFamilyProperty, pane.FontFamily);
            content.SetValue(TextElement.FontSizeProperty, pane.FontSize);
            content.SetValue(TextElement.ForegroundProperty, pane.Resources["TextBrush"]);
            var surface = (Border)pane.FindName("Surface");
            surface.Background = WallpaperBackdrop.Compose((Brush)pane.Resources["SurfaceBrush"], tiles, new Rect(-300, 20, 280, 340), .32);
            content.Measure(new Size(360, 360));
            content.Arrange(new Rect(0, 0, 360, 360));
            content.UpdateLayout();
            var preview = new RenderTargetBitmap(630, 630, 168, 168, PixelFormats.Pbgra32);
            preview.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(preview));
            using (var file = File.Create(Path.Combine(root, "wallpaper-glass-preview.png"))) encoder.Save(file);
            check(surface.Background is DrawingBrush && surface.Effect == null && surface.Opacity == 1 && new WindowInteropHelper(pane).Handle == IntPtr.Zero,
                "the glass preview draws the wallpaper in the card background with full-opacity, unblurred content and no native window");
            pane.Close();
        }

        static Color Pixel(BitmapSource image, int x, int y)
        {
            var pixel = new byte[4];
            image.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
        }
    }
}
