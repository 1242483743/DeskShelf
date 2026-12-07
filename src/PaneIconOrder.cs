using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DeskShelf
{
    internal sealed class IconDragPayload
    {
        internal static IconDragPayload Current;
        internal readonly string Token = Guid.NewGuid().ToString("N");
        internal CollectionWindow Source;
        internal string[] Paths;
        internal bool Reordered;
    }

    internal sealed partial class CollectionWindow
    {
        const string IconDragFormat = "DeskShelf.IconOrder.v1";
        bool iconDragActive, iconRefreshPending;
        Point iconDragStart, iconDropPoint;
        ShelfItem deferredIconClick;
        ScrollViewer iconOrderScroll;
        readonly DispatcherTimer iconOrderScrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };

        void InitializeIconOrder()
        {
            Files.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                deferredIconClick = null; iconDragStart = e.GetPosition(Files);
                var row = ItemsControl.ContainerFromElement(Files, e.OriginalSource as DependencyObject) as ListBoxItem;
                dragArmed = row != null && !app.Busy && e.ClickCount == 1;
                // Preserve an existing multi-selection until it is clear whether this is
                // a click or a drag. Ctrl/Shift keep the ListBox's normal behavior.
                if (dragArmed && row.IsSelected && Files.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None)
                { deferredIconClick = row.DataContext as ShelfItem; Files.Focus(); e.Handled = true; }
            };
            Files.PreviewMouseLeftButtonUp += delegate
            {
                if (dragArmed && deferredIconClick != null) { Files.SelectedItems.Clear(); Files.SelectedItem = deferredIconClick; }
                dragArmed = false; deferredIconClick = null;
            };
            Files.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (!dragArmed || app.Busy || e.LeftButton != MouseButtonState.Pressed || Files.SelectedItems.Count == 0) return;
                Point point = e.GetPosition(Files);
                if (Math.Abs(point.X - iconDragStart.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y - iconDragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                dragArmed = false; deferredIconClick = null; FinishSelection(false);
                var selected = new HashSet<string>(Files.SelectedItems.Cast<ShelfItem>().Select(x => x.Path), StringComparer.OrdinalIgnoreCase);
                var payload = new IconDragPayload { Source = this, Paths = Items.Where(x => selected.Contains(x.Path)).Select(x => x.Path).ToArray() };
                if (payload.Paths.Length == 0) return;
                var filePaths = Items.Where(x => selected.Contains(x.Path) && !x.Missing).Select(x => x.Path).ToArray();
                iconDragActive = true; iconRefreshPending = false; IconDragPayload.Current = payload;
                try
                {
                    var data = ShellDragFiles.Export(filePaths);
                    data.SetData(IconDragFormat, payload.Token, false);
                    DragDrop.DoDragDrop(Files, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                }
                catch (Exception error) { Notify("无法拖动：" + error.Message); }
                finally
                {
                    iconDragActive = false; if (Object.ReferenceEquals(IconDragPayload.Current, payload)) IconDragPayload.Current = null; ClearIconInsertion();
                    if (!destroyed) { if (!payload.Reordered) app.RefreshAll(); else if (iconRefreshPending) Refresh(); }
                    iconRefreshPending = false;
                }
                e.Handled = true;
            };
            iconOrderScrollTimer.Tick += delegate
            {
                if (!iconDragActive || iconOrderScroll == null) { ClearIconInsertion(); return; }
                double step = IconScrollStep(); if (step == 0) { iconOrderScrollTimer.Stop(); return; }
                double before = iconOrderScroll.VerticalOffset; iconOrderScroll.ScrollToVerticalOffset(before + step); Files.UpdateLayout();
                if (Math.Abs(iconOrderScroll.VerticalOffset - before) < .1) iconOrderScrollTimer.Stop();
                ShowIconInsertion(iconDropPoint);
            };
        }
        void PreviewIconReorder(Point point)
        {
            iconDropPoint = point;
            ShowIconInsertion(point);
            if (iconOrderScroll == null) iconOrderScroll = SelectionChild<ScrollViewer>(Files);
            if (IconScrollStep() != 0) iconOrderScrollTimer.Start(); else iconOrderScrollTimer.Stop();
        }
        void CommitIconReorder(IconDragPayload payload, Point point)
        {
            var placement = IconInsertionAt(point); if (placement == null) return;
            var scroll = SelectionChild<ScrollViewer>(Files); double offset = scroll == null ? 0 : scroll.VerticalOffset;
            if (!IconOrdering.Move(Box, Items.Select(x => x.Path), Files.Items.Cast<ShelfItem>().Select(x => x.Path).ToList(), payload.Paths, placement.Index)) return;
            payload.Reordered = true; generation++; Items = IconOrdering.Sort(Box, Items); Filter();
            Files.UnselectAll(); var chosen = new HashSet<string>(payload.Paths, StringComparer.OrdinalIgnoreCase);
            foreach (ShelfItem item in Files.Items) if (chosen.Contains(item.Path)) Files.SelectedItems.Add(item);
            Files.UpdateLayout(); if (scroll != null) scroll.ScrollToVerticalOffset(offset);
            app.Save();
        }
        static IconDragPayload ShelfDrag(IDataObject data)
        {
            var value = IconDragPayload.Current;
            if (value == null) return null;
            try { var token = data.GetDataPresent(IconDragFormat, false) ? data.GetData(IconDragFormat, false) as string : null; return value.Token == token ? value : null; }
            catch { return null; }
        }
        bool InsideIconList(Point point)
        {
            if (Box.Collapsed || !Files.IsVisible) return false;
            var scroll = SelectionChild<ScrollViewer>(Files);
            return point.X >= 0 && point.Y >= 0 && point.X < (scroll == null ? Files.ActualWidth : scroll.ViewportWidth) && point.Y < Files.ActualHeight;
        }
        IconInsertion IconInsertionAt(Point point)
        {
            var tiles = new List<Rect>();
            for (int i = 0; i < Files.Items.Count; i++)
            {
                var row = Files.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
                tiles.Add(row == null ? Rect.Empty : FileTilePanel.Bounds(row,Files));
            }
            return IconInsertion.Find(tiles, point);
        }
        void ShowIconInsertion(Point point)
        {
            var placement = IconInsertionAt(point); var marker = Find<FrameworkElement>("IconOrderMarker");
            if (placement == null) { marker.Visibility = Visibility.Collapsed; return; }
            Rect rect = placement.Marker; Canvas.SetLeft(marker, Math.Min(Math.Max(0, Files.ActualWidth - rect.Width), rect.Left)); Canvas.SetTop(marker, rect.Top);
            marker.Width = rect.Width; marker.Height = rect.Height; marker.Visibility = Visibility.Visible;
        }
        double IconScrollStep()
        { return Box.FitIconsToPage || iconOrderScroll == null || !InsideIconList(iconDropPoint) ? 0 : iconDropPoint.Y < 18 ? -12 : iconDropPoint.Y > Files.ActualHeight - 18 ? 12 : 0; }
        void ClearIconInsertion()
        { iconOrderScrollTimer.Stop(); iconOrderScroll = null; Find<FrameworkElement>("IconOrderMarker").Visibility = Visibility.Collapsed; }
    }
}
