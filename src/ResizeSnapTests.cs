using System;
namespace DeskShelf
{
    internal static class ResizeSnapTests
    {
        internal static void Run(Action<bool, string> check)
        {
            double w, h; var peer = new[] { new SnapPeer { Name = "参考", Width = 360, Height = 420 } };
            var snap = new ResizeSnap(peer, 300, 350); snap.Apply(356, 416, 0, false, out w, out h);
            check(w == 360 && h == 420 && snap.WidthSnapped && snap.HeightSnapped, "resize snaps both independent axes to another pane dimensions");
            snap.Apply(375, 437, 250, false, out w, out h); check(w == 360 && h == 420, "snap hysteresis prevents jitter from minor pointer movement");
            snap.Apply(390, 451, 260, false, out w, out h); check(w == 390 && h == 451 && !snap.WidthSnapped && !snap.HeightSnapped, "continued deliberate drag releases the size detent");
            snap = new ResizeSnap(peer, 300, 350); snap.Apply(360, 420, 0, false, out w, out h); snap.Apply(390, 450, 100, false, out w, out h);
            check(w == 360 && h == 420, "size matching produces a brief perceptible pause"); snap.Apply(390, 450, 200, false, out w, out h); check(w == 390 && h == 450, "pause expires without permanently locking resizing");
            snap = new ResizeSnap(peer, 300, 350); snap.Apply(357, 460, 0, false, out w, out h); check(w == 360 && h == 460 && !snap.HeightSnapped, "width matching does not force unrelated height");
            snap.Apply(359, 419, 20, true, out w, out h); check(w == 359 && h == 419 && !snap.WidthSnapped && !snap.HeightSnapped, "Alt bypass immediately clears both detents");
            snap = new ResizeSnap(peer, 350, 400); snap.Apply(369, 431, 0, false, out w, out h); check(w == 360 && h == 420, "slightly crossing a reference size still catches the target");
            snap = new ResizeSnap(peer, 350, 400); snap.Apply(600, 700, 0, false, out w, out h); check(w == 600 && h == 700, "fast far-away drag is not pulled backwards to a distant size");
            snap = new ResizeSnap(new SnapPeer[0], 300, 350); snap.Apply(359, 419, 0, false, out w, out h); check(w == 359 && h == 419, "a lone pane resizes freely");
            snap = new ResizeSnap(new[] { new SnapPeer { Name = "折叠", Width = 360, Height = 420, Collapsed = true } }, 300, 350); snap.Apply(360, 420, 0, false, out w, out h);
            check(snap.WidthSnapped && !snap.HeightSnapped, "collapsed panes contribute width but not an invisible expanded height");
            snap = new ResizeSnap(new[] { new SnapPeer { Name = "近", Width = 360, Height = 420 }, new SnapPeer { Name = "最近", Width = 370, Height = 450 } }, 330, 470); snap.Apply(369, 449, 0, false, out w, out h);
            check(w == 370 && h == 450 && snap.WidthPeer == "最近", "nearest matching reference wins between multiple panes");
        }
    }
}
