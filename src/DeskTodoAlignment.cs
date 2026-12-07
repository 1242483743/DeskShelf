using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using DeskTools;

namespace DeskShelf
{
    internal sealed class AlignmentWindow
    { internal string Name;internal CardPeer Card; }
    internal static class DeskTodoAlignment
    {
        internal static List<CardPeer> Read()
        {
            return CrossAppCards.Discover("DeskTodo",1,delegate(IntPtr handle){Native.Rect rect;return Native.PhysicalWindowRect(handle,out rect) ? Native.MonitorFor(rect).Scale : 1;});
        }
        internal static CardPeer Own(Window window,Border surface,double scale,Native.Rect rect)
        {
            return CrossAppCards.ReadOwn(window,surface,scale) ?? new CardPeer{Left=rect.Left,Top=rect.Top,Width=rect.Right-rect.Left,Height=rect.Bottom-rect.Top,InsetLeft=8*scale,InsetTop=8*scale,InsetRight=8*scale,InsetBottom=8*scale};
        }
        internal static Native.MonitorArea DisplayOf(CardPeer card, IEnumerable<Native.MonitorArea> monitors)
        {
            return WindowGeometry.At(monitors, new Native.Point { X = (int)((card.VisibleLeft + card.VisibleRight) / 2), Y = (int)((card.VisibleTop + card.VisibleBottom) / 2) });
        }
        internal static MovePeer Project(CardPeer peer,string name,CardPeer own,double sourceScale,double targetScale)
        {
            double factor=targetScale/sourceScale;
            var projected=peer.Project(own.InsetLeft*factor,own.InsetTop*factor,own.InsetRight*factor,own.InsetBottom*factor,targetScale);
            return new MovePeer{Name=name,X=projected.X,Y=projected.Y,Width=projected.Width,Height=projected.Height,GapX=projected.GapX,GapY=projected.GapY};
        }
        internal static IEnumerable<SnapPeer> ResizePeers(CardPeer peer,CardPeer own,double scale,ResizeEdges edges=ResizeEdges.BottomRight)
        {
            var projected=peer.Project(own.InsetLeft,own.InsetTop,own.InsetRight,own.InsetBottom,scale);
            yield return new SnapPeer{Name="DeskTodo",Width=projected.Width,Height=projected.Height};
            bool left=(edges&ResizeEdges.Left)!=0,top=(edges&ResizeEdges.Top)!=0;
            yield return new SnapPeer{Name="DeskTodo",Width=left ? (own.Left+own.Width+own.InsetLeft-peer.VisibleLeft)/scale : (peer.VisibleRight+own.InsetRight-own.Left)/scale,Height=top ? (own.Top+own.Height+own.InsetTop-peer.VisibleTop)/scale : (peer.VisibleBottom+own.InsetBottom-own.Top)/scale,WidthHint=left ? "对齐左边缘" : "对齐右边缘",HeightHint=top ? "对齐上边缘" : "对齐下边缘"};
            yield return new SnapPeer{Name="DeskTodo",Width=left ? (own.Left+own.Width+own.InsetLeft-peer.VisibleRight)/scale : (peer.VisibleLeft+own.InsetRight-own.Left)/scale,Height=top ? (own.Top+own.Height+own.InsetTop-peer.VisibleBottom)/scale : (peer.VisibleTop+own.InsetBottom-own.Top)/scale,WidthHint=left ? "对齐右边缘" : "对齐左边缘",HeightHint=top ? "对齐下边缘" : "对齐上边缘"};
        }
    }
}
