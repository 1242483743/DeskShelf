using System;
using System.IO;
using System.Threading;
namespace DeskShelf
{
    internal static class DisplayPlacementTests
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            var primary = new Native.MonitorArea { DeviceName = "主屏", IsPrimary = true, Work = new System.Drawing.Rectangle(0, 0, 1920, 1040), Bounds = new System.Drawing.Rectangle(0, 0, 1920, 1080) };
            var secondary = new Native.MonitorArea { DeviceName = "副屏", Work = new System.Drawing.Rectangle(-1600, 0, 1600, 860), Bounds = new System.Drawing.Rectangle(-1600, 0, 1600, 900) };
            check(DisplayPlacement.SelectSecondary(new[] { primary }, "副屏") == null, "secondary-only startup waits when only the primary display is connected");
            check(DisplayPlacement.SelectSecondary(new[] { primary, secondary }, "副屏") == secondary, "secondary startup selects its remembered display rather than the primary");
            var third = new Native.MonitorArea { DeviceName = "第三屏", Work = new System.Drawing.Rectangle(1920, 0, 1920, 1040), Bounds = new System.Drawing.Rectangle(1920, 0, 1920, 1080) };
            check(DisplayPlacement.SelectSecondary(new[] { primary, secondary, third }, "已断开") == null && DisplayPlacement.SelectSecondary(new[] { primary, secondary }, "旧编号") == secondary, "monitor selection uses DeskTodo's single-secondary renumbering fallback");
            var box = new ShelfBox { Width = 360, Height = 420 }; DisplayPlacement.Capture(box, secondary, new Native.Rect { Left = -1500, Top = 80, Right = -1140, Bottom = 500 });
            var relocated = new Native.MonitorArea { DeviceName = "副屏", Work = new System.Drawing.Rectangle(1920, 0, 1600, 860), Bounds = new System.Drawing.Rectangle(1920, 0, 1600, 900) };
            DisplayPlacement.Restore(box, new[] { primary, relocated }, relocated, 0); check(box.X == 2020 && box.Y == 80 && box.Width == 360 && box.Height == 420, "pane position restores relative to its display after monitor layout changes");
            DisplayPlacement.Capture(box, primary, new Native.Rect { Left = 250, Top = 100, Right = 610, Bottom = 520 }); DisplayPlacement.Restore(box, new[] { primary, relocated }, relocated, 0);
            check(box.X == 2020 && box.Y == 80 && box.Placements.Count == 2, "a temporary primary-display position does not erase the saved secondary position");
            var smaller = new Native.MonitorArea { DeviceName = "副屏", Work = new System.Drawing.Rectangle(0, 0, 640, 480), Bounds = new System.Drawing.Rectangle(0, 0, 640, 480) }; box.Placements.Find(p => p.DeviceName == "副屏").OffsetX = 1000; DisplayPlacement.Restore(box, new[] { primary, smaller }, smaller, 0);
            var fitted=WindowGeometry.Fit((int)box.X,(int)box.Y,box.Width,box.Height,smaller.Scale,smaller.Work);
            check(box.X>=0 && fitted.Right<=640 && fitted.Bottom<=480,"resolution changes fit panes into the full work area without an imposed edge gap");
            using (var wake = new EventWaitHandle(true, EventResetMode.AutoReset)) check(!DisplayPlacement.WaitUntilAvailable(delegate { return false; }, wake, 1), "manual launch wakes an automatic-start instance waiting for a secondary");
            int count = 0; using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset)) check(DisplayPlacement.WaitUntilAvailable(delegate { return ++count >= 2; }, wake, 1), "connecting the selected secondary releases the automatic-start wait");
            var store = new Store(Path.Combine(root, "monitor-data")); var state = new ShelfState { StartOnSecondaryOnly = true, SecondaryDeviceName = "副屏" }; state.Boxes.Add(box); store.Save(state); var loaded = store.Load();
            check(loaded.StartOnSecondaryOnly && loaded.SecondaryDeviceName == "副屏" && loaded.Boxes[0].Placements.Count == 2, "secondary-start preference and per-display pane positions survive restart");

            var sidePane = new ShelfBox { Width = 360, Height = 420 };
            DisplayPlacement.Capture(sidePane, secondary, new Native.Rect { Left = -1440, Top = 110, Right = -1080, Bottom = 530 });
            var mainPane = new ShelfBox { Width = 300, Height = 390 };
            DisplayPlacement.Capture(mainPane, primary, new Native.Rect { Left = 120, Top = 55, Right = 420, Bottom = 445 });
            check(DisplayPlacement.Assigned(sidePane, new[] { primary, third }, third) == null && DisplayPlacement.Assigned(mainPane, new[] { primary, third }, third) == primary,
                "a disconnected pane stays assigned to its absent display while the main pane stays on the main display, even with a startup destination");
            check(!DisplayPlacement.CanRemember(sidePane, primary, false) && DisplayPlacement.CanRemember(sidePane, primary, true),
                "a transient operating-system move cannot save over the assigned layout, but a deliberate transfer can");
            check(DisplayPlacement.Assigned(new ShelfBox(), new[] { primary, secondary }, secondary) == secondary &&
                DisplayPlacement.Assigned(new ShelfBox { HasPlacement = true, X = -1200, Y = 80 }, new[] { primary, secondary }, primary) == secondary,
                "new panes use their invoking display while older coordinate-only layouts keep their existing display");
            var scaled = new Native.MonitorArea { DeviceName = "副屏", Scale = 1.5, Bounds = new System.Drawing.Rectangle(1920, -200, 1920, 1200), Work = new System.Drawing.Rectangle(1920, -200, 1920, 1160) };
            var reassigned = DisplayPlacement.Assigned(sidePane, new[] { primary, scaled }, null);
            DisplayPlacement.Restore(sidePane, new[] { primary, scaled }, reassigned, 0);
            check(reassigned == scaled && sidePane.X == 2080 && sidePane.Y == -90 && sidePane.Width == 360 && mainPane.Placements[0].OffsetX == 120,
                "reconnecting a relocated mixed-DPI display restores its own offset and logical dimensions without changing the primary saved layout");
            var first = DisplayPlacement.Arrange(sidePane, scaled, 0, 600, 630);
            var second = DisplayPlacement.Arrange(new ShelfBox { Width = 400, Height = 410 }, scaled, 1, 600, 630);
            check(first.Left >= scaled.Work.Left && second.Left > first.Right && second.Right <= scaled.Work.Right && second.Bottom <= scaled.Work.Bottom &&
                mainPane.Placements[0].OffsetY == 55, "different-sized panes arrange into separate slots within the selected display's own work area");
            var sideCard = new DeskTools.CardPeer { Left = 1980, Top = 120, Width = 500, Height = 400 };
            var mainCard = new DeskTools.CardPeer { Left = 100, Top = 120, Width = 500, Height = 400 };
            check(DeskTodoAlignment.DisplayOf(sideCard, new[] { primary, scaled }) == scaled && DeskTodoAlignment.DisplayOf(mainCard, new[] { primary, scaled }) == primary,
                "snapping peers on the same horizontal line are classified independently by display");
            double dragWidth, dragHeight;
            var storedSize = DisplayPlacement.ResolveMoveSize(sidePane, scaled, true, 500, 300, out dragWidth, out dragHeight);
            check(storedSize != null && dragWidth == 360 && dragHeight == 420, "a cross-screen drag selects the destination's saved logical dimensions");
            var preview = DisplayPlacement.MovePreview(new Native.Rect { Right = 500, Bottom = 300 }, new Native.Point { X = 100, Y = 20 },
                new Native.Point { X = 2600, Y = 0 }, scaled, dragWidth, dragHeight);
            check(preview.Right - preview.Left == 540 && preview.Bottom - preview.Top == 630 && preview.Left == 2492 && preview.Top == -42,
                "mixed-DPI preview uses the destination pixel pitch without changing the relative pointer anchor");
            var firstVisit = DisplayPlacement.ResolveMoveSize(sidePane, third, true, 500, 300, out dragWidth, out dragHeight);
            check(firstVisit == null && dragWidth == ShelfBox.DefaultWidth && dragHeight == ShelfBox.DefaultHeight,
                "a screen with no layout starts at the default window size");
            DisplayPlacement.ResolveMoveSize(sidePane, scaled, false, 500, 300, out dragWidth, out dragHeight);
            check(dragWidth == 500 && dragHeight == 300, "dragging within a screen preserves its current window size");
        }
    }
}
