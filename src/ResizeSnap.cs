using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskShelf
{
    internal sealed class SnapPeer
    {
        internal string Name;
        internal double Width, Height;
        internal bool Collapsed;
        internal string WidthHint="同宽",HeightHint="同高";
    }
    internal sealed class ResizeSnap
    {
        readonly SnapPeer[] peers;
        readonly SnapAxis width, height;
        internal bool WidthSnapped { get { return width.Target != null; } }
        internal bool HeightSnapped { get { return height.Target != null; } }
        internal string WidthPeer { get { return width.Target == null ? null : width.Target.Name; } }
        internal string HeightPeer { get { return height.Target == null ? null : height.Target.Name; } }
        internal string WidthHint {get{return width.Target==null ? null : width.Target.Hint;}}
        internal string HeightHint {get{return height.Target==null ? null : height.Target.Hint;}}
        internal ResizeSnap(IEnumerable<SnapPeer> peers, double startWidth, double startHeight)
        { this.peers = peers.ToArray(); width = new SnapAxis(startWidth); height = new SnapAxis(startHeight); }
        internal void Apply(double rawWidth, double rawHeight, long now, bool bypass, out double resultWidth, out double resultHeight,double maximumWidth=1400,double maximumHeight=1600,bool horizontal=true,bool vertical=true)
        {
            resultWidth = width.Resolve(rawWidth, now, bypass || !horizontal, peers.Where(p => p.Width >= 240 && p.Width <= Math.Min(1400,maximumWidth)).Select(p => new SnapTarget { Name = p.Name, Value = p.Width,Hint=p.WidthHint }));
            resultHeight = height.Resolve(rawHeight, now, bypass || !vertical, peers.Where(p => !p.Collapsed && p.Height >= 180 && p.Height <= Math.Min(1600,maximumHeight)).Select(p => new SnapTarget { Name = p.Name, Value = p.Height,Hint=p.HeightHint }));
        }
    }
}
