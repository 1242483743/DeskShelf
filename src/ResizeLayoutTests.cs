using System;
using System.IO;
using System.Linq;
using System.Drawing;

namespace DeskShelf
{
    internal static class ResizeLayoutTests
    {
        static readonly ResizeEdges[] directions = { ResizeEdges.Left, ResizeEdges.Right, ResizeEdges.Top, ResizeEdges.Bottom, ResizeEdges.TopLeft, ResizeEdges.TopRight, ResizeEdges.BottomLeft, ResizeEdges.BottomRight };
        static bool Anchored(Native.Rect a, Native.Rect b, ResizeEdges edges)
        {
            return ((edges & ResizeEdges.Left) != 0 ? a.Right == b.Right : (edges & ResizeEdges.Right) != 0 ? a.Left == b.Left : a.Left == b.Left && a.Right == b.Right)
                && ((edges & ResizeEdges.Top) != 0 ? a.Bottom == b.Bottom : (edges & ResizeEdges.Bottom) != 0 ? a.Top == b.Top : a.Top == b.Top && a.Bottom == b.Bottom);
        }
        internal static void Run(string root, Action<bool, string> check)
        {
            foreach (double scale in new[] { 1.0, 1.25, 1.75, 2.25 })
            {
                var work = new Rectangle(-3000, -1200, 6000, 4000); var anchor = new Native.Rect { Left = -1800, Top = -600, Right = -1800 + (int)Math.Round(360 * scale), Bottom = -600 + (int)Math.Round(420 * scale) };
                foreach (var edges in directions)
                {
                    var start = new Native.Point { X = 100, Y = 100 };
                    var cursor = new Native.Point { X = 100 + (int)Math.Round(((edges & ResizeEdges.Left) != 0 ? -40 : 40) * scale), Y = 100 + (int)Math.Round(((edges & ResizeEdges.Top) != 0 ? -60 : 60) * scale) };
                    double width, height; ResizeGeometry.RawSize(anchor, start, cursor, scale, edges, out width, out height);
                    var next = ResizeGeometry.FromSize(anchor, work, scale, edges, width, height);
                    check(Anchored(anchor, next, edges) && next.Right-next.Left == (int)Math.Round((ResizeGeometry.Horizontal(edges) ? 400 : 360)*scale) && next.Bottom-next.Top == (int)Math.Round((ResizeGeometry.Vertical(edges) ? 480 : 420)*scale), "directional resize " + edges + " preserves every opposite edge at DPI " + scale);
                }
                foreach (var edges in directions)
                {
                    var tiny = ResizeGeometry.FromSize(anchor, work, scale, edges, -1000, -1000);
                    var huge = ResizeGeometry.FromSize(anchor, work, scale, edges, 100000, 100000);
                    check(Anchored(anchor, tiny, edges) && Anchored(anchor, huge, edges) && (!ResizeGeometry.Horizontal(edges) || tiny.Right-tiny.Left == (int)Math.Round(240*scale)) && (!ResizeGeometry.Vertical(edges) || tiny.Bottom-tiny.Top == (int)Math.Round(180*scale)) && huge.Left>=work.Left && huge.Right<=work.Right && huge.Top>=work.Top && huge.Bottom<=work.Bottom, "directional size and screen limits never move the anchored side for " + edges + " at DPI " + scale);
                }
            }
            var smallWork=new Rectangle(-500,-300,400,300);var smallAnchor=new Native.Rect{Left=-480,Top=-290,Right=-120,Bottom=-20};
            foreach(var edges in directions){var fitted=ResizeGeometry.FromSize(smallAnchor,smallWork,2.25,edges,10000,10000);check(Anchored(smallAnchor,fitted,edges)&&fitted.Left>=smallWork.Left&&fitted.Right<=smallWork.Right&&fitted.Top>=smallWork.Top&&fitted.Bottom<=smallWork.Bottom,"a work area smaller than logical minimum sizes still contains the "+edges+" resize");}
            double w,h;var snap=new ResizeSnap(new[]{new SnapPeer{Name="参考",Width=360,Height=420}},300,417);snap.Apply(357,417,0,false,out w,out h,1400,1600,true,false);
            check(w==360 && h==417 && snap.WidthSnapped && !snap.HeightSnapped,"left and right edges can snap width without changing or snapping height");
            snap=new ResizeSnap(new[]{new SnapPeer{Name="参考",Width=360,Height=420}},357,300);snap.Apply(357,417,0,false,out w,out h,1400,1600,false,true);
            check(w==357 && h==420 && !snap.WidthSnapped && snap.HeightSnapped,"top and bottom edges can snap height without changing or snapping width");
            var own=new DeskTools.CardPeer{Left=500,Top=400,Width=600,Height=700,InsetLeft=10,InsetTop=12,InsetRight=14,InsetBottom=16};var peer=new DeskTools.CardPeer{Left=300,Top=180,Width=700,Height=800,InsetLeft=14,InsetTop=20,InsetRight=18,InsetBottom=16};
            var choices=DeskTodoAlignment.ResizePeers(peer,own,1.75,ResizeEdges.TopLeft).ToArray();var edge=choices[1];snap=new ResizeSnap(choices,edge.Width-30,edge.Height-30);snap.Apply(edge.Width-2,edge.Height-2,0,false,out w,out h);
            var fixedRect=new Native.Rect{Left=500,Top=400,Right=1100,Bottom=1100};var aligned=ResizeGeometry.FromSize(fixedRect,new Rectangle(0,0,2000,2000),1.75,ResizeEdges.TopLeft,w,h);
            check(aligned.Right==1100 && aligned.Bottom==1100 && Math.Abs(aligned.Left+own.InsetLeft-peer.VisibleLeft)<.51 && Math.Abs(aligned.Top+own.InsetTop-peer.VisibleTop)<.51 && snap.WidthHint=="对齐左边缘" && snap.HeightHint=="对齐上边缘","top-left resizing aligns visible DeskTodo edges while keeping the opposite corner fixed");
            snap.Apply(edge.Width-1,edge.Height-1,10,true,out w,out h);check(!snap.WidthSnapped&&!snap.HeightSnapped&&w==edge.Width-1&&h==edge.Height-1,"Alt releases directional resize detents immediately");
            foreach(int count in new[]{1,2,3,6,9,25,100,2000})foreach(var area in new[]{new Size(164,70),new Size(330,360),new Size(600,210),new Size(260,700)})
            {var grid=PageGrid.Fit(count,area.Width,area.Height,88,116);check(grid.Columns*grid.Rows>=count&&grid.Width<=area.Width+.001&&grid.Height<=area.Height+.001&&grid.Scale>0&&grid.Scale<=1.25,"single-page layout fits "+count+" items in "+area.Width+" × "+area.Height+" without hiding items");}
            check(PageGrid.Fit(0,300,300,88,100)==null&&PageGrid.Fit(6,0,300,88,100)==null,"empty or unmeasured grids do not create invalid scaling transforms");
            var store=new Store(Path.Combine(root,"fit-icons-data"));var state=new ShelfState();var box=new ShelfBox{FitIconsToPage=true,Sort="manual",ManualOrder=new System.Collections.Generic.List<string>{"C:\\example\\B.txt","C:\\example\\A.txt"},HorizontalGap=14,VerticalGap=8,IconSize=40,TileWidth=104};state.Boxes.Add(box);store.Save(state);var loaded=store.Load().Boxes[0];
            check(loaded.FitIconsToPage&&loaded.Sort=="manual"&&loaded.ManualOrder.SequenceEqual(box.ManualOrder)&&loaded.IconSize==40&&loaded.HorizontalGap==14&&loaded.VerticalGap==8,"single-page preference persists independently of manual order and normal icon or spacing preferences");
        }
    }
}
