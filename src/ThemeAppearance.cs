using System;
using System.Windows;
using System.Windows.Media;

namespace DeskShelf
{
    internal static class ThemeAppearance
    {
        static readonly Geometry TrayOutline = Freeze(Geometry.Parse(
            "M 4,16 L 8,8 Q 8.5,7 10,7 H 22 Q 23.5,7 24,8 L 28,16 V 23 Q 28,26 25,26 H 7 Q 4,26 4,23 Z" +
            " M 4,16 H 11 L 13,19 H 19 L 21,16 H 28 M 10,12 H 22"));

        internal static DrawingImage HeaderIcon(Brush accent, Brush fill)
        {
            var drawing = new DrawingGroup();
            using (var canvas = drawing.Open())
            {
                canvas.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32));
                var outline = new Pen(accent, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                canvas.DrawGeometry(fill, outline, TrayOutline);
            }
            return Freeze(new DrawingImage(drawing));
        }

        internal static void ApplySurface(Window window, ShelfState state, Color? tint = null)
        {
            var card = (SolidColorBrush)window.Resources["CardBrush"];
            var line = (SolidColorBrush)window.Resources["LineBrush"];
            if (!state.FrostedGlass || SystemParameters.HighContrast)
            {
                window.Resources["SurfaceBrush"] = card;
                window.Resources["SurfaceLineBrush"] = line;
                return;
            }

            Color swatch = tint ?? (Color)ColorConverter.ConvertFromString(ThemeCatalog.Get(state.ThemeId).Swatch);
            Color mist = Mix(state.Dark ? Color.FromRgb(38, 39, 42) : Colors.White, swatch, state.Dark ? .07 : .20);
            Color highlight = state.Dark ? Mix(card.Color, mist, .62) : Mix(Colors.White, mist, .23);
            Color depth = Mix(card.Color, mist, .72);
            var surface = new RadialGradientBrush { Center = new Point(.1, .06), GradientOrigin = new Point(.1, .06), RadiusX = 1.05, RadiusY = 1.15 };
            surface.GradientStops.Add(new GradientStop(WithAlpha(highlight, 245), 0));
            surface.GradientStops.Add(new GradientStop(WithAlpha(depth, 238), 1));
            window.Resources["SurfaceBrush"] = Freeze(surface);

            var edge = new LinearGradientBrush { StartPoint = new Point(.1, 0), EndPoint = new Point(.9, 1) };
            edge.GradientStops.Add(new GradientStop(Mix(state.Dark ? Color.FromRgb(101, 101, 107) : Colors.White, swatch, .22), 0));
            edge.GradientStops.Add(new GradientStop(Mix(line.Color, swatch, .31), 1));
            window.Resources["SurfaceLineBrush"] = Freeze(edge);
        }

        static Color WithAlpha(Color color, byte alpha) { return Color.FromArgb(alpha, color.R, color.G, color.B); }
        static Color Mix(Color from, Color to, double amount)
        {
            return Color.FromRgb((byte)Math.Round(from.R + (to.R - from.R) * amount),
                (byte)Math.Round(from.G + (to.G - from.G) * amount), (byte)Math.Round(from.B + (to.B - from.B) * amount));
        }
        static T Freeze<T>(T resource) where T : Freezable { resource.Freeze(); return resource; }
    }
}
