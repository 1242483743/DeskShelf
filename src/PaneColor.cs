using System;
using System.Windows.Media;
namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        static Color Mix(Color a, Color b, double amount) { return Color.FromRgb((byte)Math.Round(a.R * (1 - amount) + b.R * amount), (byte)Math.Round(a.G * (1 - amount) + b.G * amount), (byte)Math.Round(a.B * (1 - amount) + b.B * amount)); }
        void PaneBrush(string alias, string name, Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); Window.Resources[alias] = Window.Resources[name] = brush; }
        void ApplyPaneColor()
        {
            if (!Box.CustomColor) return;
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(Box.Color); bool dark = app.State.Dark;
                PaneBrush("Card", "CardBrush", Mix(dark ? Color.FromRgb(25, 25, 25) : Colors.White, color, dark ? .18 : .09));
                PaneBrush("Input", "InputBrush", Mix(dark ? Color.FromRgb(35, 35, 35) : Colors.White, color, dark ? .22 : .035));
                PaneBrush("Hover", "HoverBrush", Mix(dark ? Color.FromRgb(40, 40, 40) : Colors.White, color, dark ? .35 : .16));
                PaneBrush("Accent", "AccentBrush", dark ? Mix(color, Colors.White, .45) : color);
            }
            catch { }
        }
        internal void SetPaneColor(string color, bool follow)
        {
            Box.CustomColor = !follow; if (!follow) Box.Color = color; ApplyTheme(); UpdateHeader(); app.Save();
        }
    }
}
