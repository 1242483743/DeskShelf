using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DeskShelf
{
    internal static class SettingsMotionTests
    {
        internal static void Run(Action<bool, string> check)
        {
            var window = Program.LoadWindow("SettingsSurface.xaml");
            DesktopUi.Apply(window, new ShelfState { FrostedGlass = true });
            var backdrop = (Border)window.FindName("SettingsBackdrop");
            var panel = (Grid)window.FindName("SettingsPanel");
            check(backdrop.Background is SolidColorBrush && ((SolidColorBrush)backdrop.Background).Color.A == 255 &&
                window.FontFamily.Source.StartsWith("Microsoft YaHei UI", StringComparison.Ordinal),
                "settings use an opaque themed backdrop and the shared system font even when the main card uses frosted glass");

            var motion = new SettingsMotion(backdrop, panel, .96, 8);
            motion.SetVisible(true, false, 180);
            check(backdrop.Visibility == Visibility.Visible && backdrop.IsHitTestVisible && backdrop.Opacity == 1,
                "reduced motion opens settings directly with the correct input state");
            motion.SetVisible(false, true, 150);
            motion.SetVisible(true, false, 180);
            check(backdrop.Visibility == Visibility.Visible && backdrop.IsHitTestVisible && !backdrop.HasAnimatedProperties && panel.RenderTransform.Value.IsIdentity,
                "reversing an in-flight exit removes its old clocks and restores a usable panel");

            var reveal = new AdvancedReveal { Child = new Border { Height = 120, Width = 160 } };
            reveal.SetExpanded(true, false);
            reveal.Measure(new Size(200, 200));
            bool opened = reveal.DesiredSize.Height == 120 && reveal.IsEnabled;
            reveal.SetExpanded(false, true);
            reveal.SetExpanded(true, false);
            reveal.SetExpanded(false, false);
            check(opened && reveal.Visibility == Visibility.Collapsed && !reveal.IsHitTestVisible && !reveal.IsEnabled && !reveal.HasAnimatedProperties,
                "advanced options keep their natural layout and remove hidden controls from input after a reversal");
            window.Close();
        }
    }
}
