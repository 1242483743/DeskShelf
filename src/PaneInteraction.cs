using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        ContextMenu activeMenu;
        readonly DispatcherTimer noticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        void InitializePaneInteraction()
        {
            noticeTimer.Tick += delegate { DismissNotice(); };
            Window.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e) { if(FileNameEditing)return;if (e.ChangedButton == MouseButton.Left && IsSelectionBackground(e.OriginalSource as DependencyObject)) return; if (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Right) ClearSelectionOnBackground(e.OriginalSource as DependencyObject); };
            Window.Deactivated += delegate { ClearSelectionAfterFocusLoss(); };
            Window.LostKeyboardFocus += delegate { ClearSelectionAfterFocusLoss(); };
            Window.Closed += delegate { noticeTimer.Stop(); if (activeMenu != null) activeMenu.IsOpen = false; };
        }
        internal void ClearSelectionOnBackground(DependencyObject source)
        {
            for (var at = source; at != null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
                if (at is ScrollBar || at is Thumb) return;
            if (source == null || ItemsControl.ContainerFromElement(Files, source) == null) Files.UnselectAll();
        }
        void ClearSelectionAfterFocusLoss()
        {
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { if (!destroyed && !FileNameEditing && !iconDragActive && (activeMenu == null || !activeMenu.IsOpen) && !Window.IsKeyboardFocusWithin) Files.UnselectAll(); }));
        }
        internal void DismissNotice() { noticeTimer.Stop(); Find<FrameworkElement>("NoticeBar").Visibility = Visibility.Collapsed; }
        void Present(ContextMenu menu, FrameworkElement target, bool keyboard = false)
        {
            if (activeMenu != null) activeMenu.IsOpen = false; activeMenu = menu;
            menu.PlacementTarget = target; menu.Placement = keyboard ? PlacementMode.Bottom : PlacementMode.MousePoint; menu.HorizontalOffset = menu.VerticalOffset = 0;
            menu.Opened+=delegate{Native.Rect rect;if(!Native.PhysicalWindowRect(Desktop.Handle,out rect))return;var source=PresentationSource.FromVisual(menu);double popup=source==null || source.CompositionTarget==null ? Scale : source.CompositionTarget.TransformToDevice.M11;double factor=WindowGeometry.PopupScale(Native.MonitorFor(rect).Scale,popup);menu.LayoutTransform=new ScaleTransform(factor,factor);};
            menu.Closed += delegate { if (activeMenu == menu) activeMenu = null; ClearSelectionAfterFocusLoss(); }; menu.IsOpen = true;
        }
    }
}
