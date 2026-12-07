using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace DeskShelf
{
    internal static class DisplayPlacement
    {
        internal static string Preferred(ShelfBox box)
        {
            return String.IsNullOrEmpty(box.PreferredMonitorDevice) ? box.LastMonitorDevice : box.PreferredMonitorDevice;
        }

        internal static bool SameDisplay(string first, string second)
        {
            return !String.IsNullOrEmpty(first) && String.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }

        internal static Native.MonitorArea Assigned(ShelfBox box, IEnumerable<Native.MonitorArea> monitors, Native.MonitorArea initial)
        {
            string preferred = Preferred(box);
            if (!String.IsNullOrEmpty(preferred)) return monitors.FirstOrDefault(monitor => SameDisplay(preferred, monitor.DeviceName));
            if (box.HasPlacement)
            {
                var previous = monitors.FirstOrDefault(monitor => monitor.Bounds.Contains((int)box.X, (int)box.Y));
                if (previous != null) return previous;
            }
            return initial ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary);
        }

        internal static bool CanRemember(ShelfBox box, Native.MonitorArea monitor, bool userMoved)
        {
            string preferred = Preferred(box);
            return userMoved || String.IsNullOrEmpty(preferred) || SameDisplay(preferred, monitor.DeviceName);
        }

        internal static MonitorPlacement SavedFor(ShelfBox box, Native.MonitorArea monitor)
        {
            return (box.Placements ?? new List<MonitorPlacement>()).FirstOrDefault(p => SameDisplay(p.DeviceName, monitor.DeviceName));
        }

        internal static MonitorPlacement ResolveMoveSize(ShelfBox box, Native.MonitorArea target, bool crossing,
            double currentWidth, double currentHeight, out double width, out double height)
        {
            var saved = crossing ? SavedFor(box, target) : null;
            if (saved != null && !WindowGeometry.ValidSize(saved.Width, saved.Height)) saved = null;
            width = crossing ? (saved == null ? ShelfBox.DefaultWidth : saved.Width) : currentWidth;
            height = crossing ? (saved == null ? ShelfBox.DefaultHeight : saved.Height) : currentHeight;
            return saved;
        }

        internal static Native.Rect MovePreview(Native.Rect origin, Native.Point start, Native.Point cursor,
            Native.MonitorArea target, double width, double height)
        {
            var fitted = WindowGeometry.Fit(target.Work.Left, target.Work.Top, width, height, target.Scale, target.Work);
            int w = fitted.Right - fitted.Left, h = fitted.Bottom - fitted.Top;
            int x = cursor.X - (int)Math.Round((start.X - origin.Left) * (double)w / Math.Max(1, origin.Right - origin.Left));
            int y = cursor.Y - (int)Math.Round((start.Y - origin.Top) * (double)h / Math.Max(1, origin.Bottom - origin.Top));
            return new Native.Rect { Left = x, Top = y, Right = x + w, Bottom = y + h };
        }

        internal static Native.Rect Arrange(ShelfBox box, Native.MonitorArea monitor, int index, int cellWidth, int cellHeight)
        {
            var work = monitor.Work;
            int columns = Math.Max(1, (work.Width + 18 - 20) / (cellWidth + 18));
            int rows = Math.Max(1, (work.Height + 18 - 42) / (cellHeight + 18));
            int slot = index % (rows * columns), fringe = (index / (rows * columns)) * 22;
            return WindowGeometry.Fit(work.Left + 20 + (slot % columns) * (cellWidth + 18) + fringe,
                work.Top + 42 + (slot / columns) * (cellHeight + 18) + fringe,
                box.Width, box.Collapsed ? CollectionWindow.FoldHeight : box.Height, monitor.Scale, work);
        }

        internal static Native.MonitorArea SelectSecondary(IEnumerable<Native.MonitorArea> monitors, string device)
        {
            var secondary = monitors.Where(m => !m.IsPrimary).ToArray();
            if (secondary.Length == 0) return null;
            if (String.IsNullOrWhiteSpace(device)) return secondary[0];
            return secondary.FirstOrDefault(m => String.Equals(m.DeviceName, device, StringComparison.OrdinalIgnoreCase)) ?? (secondary.Length == 1 ? secondary[0] : null);
        }
        internal static int WaitForSecondary(string device, EventWaitHandle wake, string root)
        {
            while (true)
            {
                string exit = System.IO.Path.Combine(root, "exit.request"); if (System.IO.File.Exists(exit)) { System.IO.File.Delete(exit); return -1; }
                try { if (SelectSecondary(Native.PhysicalMonitors(), device) != null) return 1; } catch { }
                if (wake.WaitOne(2000)) return 0;
            }
        }
        internal static bool WaitUntilAvailable(Func<bool> available, EventWaitHandle wake, int pollMilliseconds)
        {
            while (true)
            {
                try { if (available()) return true; } catch { }
                if (wake.WaitOne(pollMilliseconds)) return false;
            }
        }
        internal static void Capture(ShelfBox box, Native.MonitorArea monitor, Native.Rect rect,bool userMoved=false)
        {
            if (box.Placements == null) box.Placements = new List<MonitorPlacement>();
            var placement = box.Placements.FirstOrDefault(p => String.Equals(p.DeviceName, monitor.DeviceName, StringComparison.OrdinalIgnoreCase));
            if (placement == null) { placement = new MonitorPlacement { DeviceName = monitor.DeviceName }; box.Placements.Add(placement); }
            placement.OffsetX = rect.Left - monitor.Work.Left; placement.OffsetY = rect.Top - monitor.Work.Top;placement.Width=box.Width;placement.Height=box.Height;box.LastMonitorDevice = monitor.DeviceName;
            if(userMoved || String.IsNullOrEmpty(box.PreferredMonitorDevice))box.PreferredMonitorDevice=monitor.DeviceName;
        }
        internal static bool Restore(ShelfBox box, IEnumerable<Native.MonitorArea> monitors, Native.MonitorArea secondary, int index)
        {
            var all = monitors.ToArray();string preferred=Preferred(box);
            var monitor = secondary ?? all.FirstOrDefault(m => String.Equals(m.DeviceName, preferred, StringComparison.OrdinalIgnoreCase));
            if(monitor==null && String.IsNullOrEmpty(preferred) && box.HasPlacement)monitor=WindowGeometry.At(all,new Native.Point{X=(int)box.X+1,Y=(int)box.Y+1});
            monitor=monitor ?? all.FirstOrDefault(m=>m.IsPrimary);
            if (monitor == null) return false;
            if(String.IsNullOrEmpty(box.PreferredMonitorDevice) && !String.IsNullOrEmpty(preferred))box.PreferredMonitorDevice=preferred;
            var saved = SavedFor(box, monitor);
            if(saved!=null && WindowGeometry.ValidSize(saved.Width,saved.Height)){box.Width=saved.Width;box.Height=saved.Height;}
            double scale = monitor.Scale;
            int width = Math.Max(1,(int)Math.Round(box.Width * scale));
            int columns = Math.Max(1, (monitor.Work.Width - 40) / (width + 18));
            int x=saved==null && box.HasPlacement && monitor.Bounds.Contains((int)box.X,(int)box.Y) ? (int)box.X : monitor.Work.Left+(saved==null ? 20+(index%columns)*(width+18) : saved.OffsetX);
            int height=Math.Max(1,(int)Math.Round((box.Collapsed ? CollectionWindow.FoldHeight : box.Height)*scale));
            int y=saved==null && box.HasPlacement && monitor.Bounds.Contains((int)box.X,(int)box.Y) ? (int)box.Y : monitor.Work.Top+(saved==null ? 42+(index/columns)*(height+18) : saved.OffsetY);
            var fitted=WindowGeometry.Fit(x,y,box.Width,box.Collapsed ? CollectionWindow.FoldHeight : box.Height,scale,monitor.Work);
            box.X=fitted.Left;box.Y=fitted.Top;box.HasPlacement=true;return true;
        }
    }
}
