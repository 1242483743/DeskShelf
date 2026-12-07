using System;
namespace DeskShelf
{
    internal static class MoveSnapTests
    {
        internal static void Run(Action<bool, string> check)
        {
            var peers = new[] { new MovePeer { Name = "参考", X = 500, Y = 300, Width = 360, Height = 420 } }; double x, y;
            var snap = new MoveSnap(peers, 100, 100, 300, 350); snap.Apply(497, 303, 0, false, out x, out y);
            check(x == 500 && y == 300 && snap.Horizontal.Hint == "左侧对齐" && snap.Vertical.Hint == "顶部对齐", "moving matches left and top edges independently");
            snap = new MoveSnap(peers, 100, 100, 300, 350); snap.Apply(557, 373, 0, false, out x, out y);
            check(x == 560 && y == 370 && snap.Horizontal.Edge == 1 && snap.Vertical.Edge == 1, "moving matches right and bottom edges of different-sized panes");
            snap = new MoveSnap(peers, 100, 100, 300, 350); snap.Apply(873, 303, 0, false, out x, out y);
            check(x == 876 && y == 300, "adjacent panes retain a consistent gap while aligning their tops");
            snap.Apply(905, 330, 100, false, out x, out y); check(x == 876 && y == 300, "moving alignment pauses briefly before releasing");
            snap.Apply(905, 330, 200, false, out x, out y); check(x == 905 && y == 330, "continued movement releases the position detent after its pause");
            snap = new MoveSnap(peers, 100, 100, 300, 350); snap.Apply(503, 737, 0, false, out x, out y);
            check(x == 500 && y == 736, "stacked panes align their left edges with the same gap");
            snap.Apply(503, 737, 10, true, out x, out y); check(x == 503 && y == 737 && snap.Horizontal == null && snap.Vertical == null, "Alt immediately bypasses both moving alignment axes");
            snap = new MoveSnap(peers, 100, 100, 300, 350); snap.Apply(503, 1500, 0, false, out x, out y);
            check(x == 503 && y == 1500 && snap.Horizontal == null, "distant panes do not pull a window onto unrelated alignment lines");
            snap = new MoveSnap(new[] { new MovePeer { Name = "副屏", X = -1000, Y = -700, Width = 360, Height = 94 } }, -1300, -900, 300, 350); snap.Apply(-997, -587, 0, false, out x, out y);
            check(x == -1000 && y == -590, "moving supports negative monitor coordinates and actual folded heights");
            snap = new MoveSnap(peers, 480, 100, 300, 350); snap.Apply(508, 150, 0, false, out x, out y); check(x == 500 && y == 150, "crossing a nearby alignment line still captures it");
            snap = new MoveSnap(peers, 480, 100, 300, 350); snap.Apply(1100, 1000, 0, false, out x, out y); check(x == 1100 && y == 1000, "fast movement far beyond a line is not pulled back");
            snap = new MoveSnap(new MovePeer[0], 0, 0, 300, 350); snap.Apply(503, 303, 0, false, out x, out y); check(x == 503 && y == 303, "a lone pane moves freely");
        }
    }
}
