using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeskShelf
{
    // Screen coordinates are physical pixels; saved sizes and grab offsets use DIPs.
    internal static class WindowGeometry
    {
        internal static bool ValidSize(double width,double height)
        { return width>0 && height>0 && !Double.IsInfinity(width) && !Double.IsInfinity(height) && !Double.IsNaN(width) && !Double.IsNaN(height); }
        internal static double PopupScale(double monitorScale,double popupScale)
        {return monitorScale>0 && popupScale>0 ? monitorScale/popupScale : 1;}
        internal static Native.Rect Fit(int x,int y,double widthDip,double heightDip,double scale,Rectangle work)
        {
            int width=Math.Max(1,(int)Math.Round(widthDip*scale)),height=Math.Max(1,(int)Math.Round(heightDip*scale));
            double fit=Math.Min(1,Math.Min(work.Width/(double)width,work.Height/(double)height));
            width=Math.Max(1,(int)Math.Round(width*fit));height=Math.Max(1,(int)Math.Round(height*fit));
            x=Math.Max(work.Left,Math.Min(work.Right-width,x));y=Math.Max(work.Top,Math.Min(work.Bottom-height,y));
            return new Native.Rect{Left=x,Top=y,Right=x+width,Bottom=y+height};
        }
        internal static Native.Rect Move(Native.Rect anchor,Native.Point start,Native.Point cursor,double sourceScale,double targetScale,double widthDip,double heightDip,Rectangle work,bool constrain)
        {
            int width=Math.Max(1,(int)Math.Round(widthDip*targetScale)),height=Math.Max(1,(int)Math.Round(heightDip*targetScale));
            double fit=constrain ? Math.Min(1,Math.Min(work.Width/(double)width,work.Height/(double)height)) : 1;
            width=Math.Max(1,(int)Math.Round(width*fit));height=Math.Max(1,(int)Math.Round(height*fit));
            int x=cursor.X-(int)Math.Round((start.X-anchor.Left)*targetScale/sourceScale*fit);
            int y=cursor.Y-(int)Math.Round((start.Y-anchor.Top)*targetScale/sourceScale*fit);
            if(constrain){x=Math.Max(work.Left,Math.Min(work.Right-width,x));y=Math.Max(work.Top,Math.Min(work.Bottom-height,y));}
            return new Native.Rect{Left=x,Top=y,Right=x+width,Bottom=y+height};
        }
        internal static Native.MonitorArea At(IEnumerable<Native.MonitorArea> monitors,Native.Point point)
        {
            Native.MonitorArea closest=null;long distance=Int64.MaxValue;
            foreach(var monitor in monitors)
            {
                long dx=Math.Max(monitor.Bounds.Left-(long)point.X,Math.Max(0,(long)point.X-monitor.Bounds.Right+1));
                long dy=Math.Max(monitor.Bounds.Top-(long)point.Y,Math.Max(0,(long)point.Y-monitor.Bounds.Bottom+1));long next=dx*dx+dy*dy;
                if(next<distance){distance=next;closest=monitor;}if(next==0)break;
            }
            return closest;
        }
        internal static bool IsWorkFit(ShelfBox box,Native.Rect rect,Native.MonitorArea monitor)
        {
            var fitted=Fit(rect.Left,rect.Top,box.Width,box.Collapsed ? CollectionWindow.FoldHeight : box.Height,monitor.Scale,monitor.Work);
            return Math.Abs(fitted.Right-fitted.Left-(rect.Right-rect.Left))<=2 && Math.Abs(fitted.Bottom-fitted.Top-(rect.Bottom-rect.Top))<=2;
        }
    }
}
