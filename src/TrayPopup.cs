using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;

namespace DeskShelf
{
    internal sealed class TrayPopup
    {
        internal readonly Window Window;
        internal readonly List<Button> Buttons = new List<Button>();
        internal bool IsClosed { get { return closed; } }
        internal int ActionExecutions { get; private set; }
        internal static TrayPopup Current { get; private set; }
        readonly ShelfApp app;
        bool closing, closed, selected;
        Action selectedAction;
        TrayPopup(ShelfApp owner)
        {
            app = owner; Window = DesktopUi.Card(null, "DeskShelf 托盘菜单", 216); Window.Topmost = true;
            var items = new StackPanel();
            var style = (Style)XamlReader.Parse("<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Setter Property='Foreground' Value='{DynamicResource TextBrush}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border Name='Surface' Background='Transparent' CornerRadius='6' Padding='14,9'><ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Surface' Property='Background' Value='{DynamicResource HoverBrush}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
            Action<string, Action> add = (text, action) =>
            {
                var button = new Button { Content = text, Style = style };
                button.Click += delegate
                {
                    if (closing || closed || selected || app.Exiting) return;
                    selected = true; selectedAction = action; Close();
                };
                Buttons.Add(button); items.Children.Add(button);
            };
            add("打开主界面", app.OpenMain); add("显示全部收纳窗", app.ShowAll); add("新建收纳窗", delegate { app.Edit(null); }); add("排列此屏幕的窗格", app.ArrangeAtCursor);
            add("全部嵌入桌面", delegate { foreach (var w in app.Windows.ToArray()) w.Embed(); app.Save(); });
            add("恢复为独立窗口", delegate { foreach (var w in app.Windows.ToArray()) w.ShowForeground(); app.Save(); });
            add("设置", app.OpenMain); add("退出", app.Exit);
            var surface = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(5), Child = items };
            surface.SetResourceReference(Border.BackgroundProperty, "CardBrush"); surface.SetResourceReference(Border.BorderBrushProperty, "LineBrush"); Window.Content = surface;
            Window.Closing += delegate { closing = true; };
            Window.Closed += delegate
            {
                closed = true; if (Current == this) Current = null;
                Action action = selectedAction; selectedAction = null;
                // Closing deactivates the HWND. Execute only after both notifications unwind.
                if (action != null && !Window.Dispatcher.HasShutdownStarted)
                    Window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate { if (app.Exiting) return; ActionExecutions++; action(); }));
            };
            Window.Deactivated += delegate { Dismiss(); };
            Window.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) { Close(); e.Handled = true; } };
        }
        internal void Dismiss()
        {
            if (closing || closed || Window.Dispatcher.HasShutdownStarted) return;
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Close));
        }
        internal void Close()
        {
            if (closing || closed) return;
            closing = true; Window.Close();
        }
        internal static void CloseCurrent() { var popup = Current; if (popup != null) popup.Close(); }
        internal static TrayPopup Show(ShelfApp app)
        {
            if (app.Exiting) return null;
            CloseCurrent(); var popup = new TrayPopup(app); Current = popup; popup.ShowAtCursor(); return popup;
        }
        void ShowAtCursor()
        {
            if (closing || closed || app.Exiting) return;
            Native.Point cursor; Native.GetPhysicalCursorPos(out cursor); Window.Show();
            if (closing || closed) return;
            Window.UpdateLayout();
            if (closing || closed) return;
            var handle = new WindowInteropHelper(Window).Handle; Native.Rect rect; Native.PhysicalWindowRect(handle, out rect); var work = Native.MonitorAt(cursor).Work;
            Native.SetWindowPos(handle, new IntPtr(-1), Math.Max(work.Left, Math.Min(work.Right - (rect.Right - rect.Left), cursor.X - (rect.Right - rect.Left) + 16)), Math.Max(work.Top, Math.Min(work.Bottom - (rect.Bottom - rect.Top), cursor.Y - (rect.Bottom - rect.Top) - 8)), 0, 0, 1);
            if (!closing && !closed) Window.Activate();
        }
    }
}
