using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        ResizeSnap resizeSnap;
        readonly Stopwatch resizeClock = new Stopwatch();
        Native.Rect resizeAnchor;
        Native.MonitorArea resizeMonitor;
        ResizeEdges resizeEdges;
        Native.Point resizeStartCursor;
        Thumb activeResizeGrip;
        bool resizeMoved;
        internal static readonly string[] ResizeHandleNames = { "ResizeTop", "ResizeBottom", "ResizeLeft", "ResizeRight", "ResizeTopLeft", "ResizeTopRight", "ResizeBottomLeft", "ResizeGrip" };
        readonly GestureFrames resizeFrames=new GestureFrames();
        void InitializeResizeHandles()
        {
            foreach (string name in ResizeHandleNames)
            {
                var grip = Find<Thumb>(name);
                grip.DragStarted += delegate(object sender, DragStartedEventArgs e)
                {
                    if (Box.Locked || Box.Collapsed || app.Busy || iconDragActive) return;
                    activeResizeGrip = (Thumb)sender; resizeStartCursor = Native.MessageCursor();
                    BeginResizeSession((ResizeEdges)Enum.Parse(typeof(ResizeEdges), (string)activeResizeGrip.Tag)); resizing = true;
                };
                grip.DragDelta += delegate { if (resizing) ContinueResize(false); };
                grip.DragCompleted += delegate(object sender, DragCompletedEventArgs e)
                {
                    if (!resizing || sender != activeResizeGrip) return;
                    bool usable=!destroyed && !closing && !app.Exiting && Desktop.Handle!=IntPtr.Zero;
                    resizeFrames.Cancel(); if (usable && !e.Canceled) ContinueResize(true);
                    resizing = false; activeResizeGrip = null; FinishResizeSession(usable && !e.Canceled && resizeMoved,usable);
                };
            }
        }
        void ContinueResize(bool final)
        {
            Native.Point point; Native.GetPhysicalCursorPos(out point);
            double dx = ResizeGeometry.Horizontal(resizeEdges) ? Math.Abs(point.X - resizeStartCursor.X) : 0;
            double dy = ResizeGeometry.Vertical(resizeEdges) ? Math.Abs(point.Y - resizeStartCursor.Y) : 0;
            if (!resizeMoved && dx < SystemParameters.MinimumHorizontalDragDistance * resizeMonitor.Scale && dy < SystemParameters.MinimumVerticalDragDistance * resizeMonitor.Scale) return;
            resizeMoved = true; double width, height;
            ResizeGeometry.RawSize(resizeAnchor, resizeStartCursor, point, resizeMonitor.Scale, resizeEdges, out width, out height);
            bool bypass = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            if (final) ApplyResizeSample(width, height, bypass); else QueueResize(width, height, bypass);
        }
        internal void BeginResizeSession(ResizeEdges edges=ResizeEdges.BottomRight)
        {
            ClearSnapFeedback(); resizeEdges = edges; resizeMoved = false;
            Native.PhysicalWindowRect(Desktop.Handle,out resizeAnchor);resizeMonitor=Native.MonitorFor(resizeAnchor);
            var peers = new System.Collections.Generic.List<SnapPeer>();
            foreach (var other in app.OnDisplay(resizeMonitor))
            {
                Native.Rect rect;
                if (other != this && other.Window.IsVisible && Native.PhysicalWindowRect(other.Desktop.Handle, out rect))
                    peers.Add(new SnapPeer { Name = other.Box.DisplayName, Width = (rect.Right - rect.Left) / resizeMonitor.Scale, Height = (rect.Bottom - rect.Top) / resizeMonitor.Scale, Collapsed = other.Box.Collapsed });
            }
            if (!Program.Qa && app.State.DeskTodoSnapEnabled != false)
            {
                try
                {
                    var monitors = Native.PhysicalMonitors();
                    var own = DeskTodoAlignment.Own(Window, Find<Border>("Surface"), resizeMonitor.Scale, resizeAnchor);
                    foreach (var peer in DeskTodoAlignment.Read())
                    {
                        var display = DeskTodoAlignment.DisplayOf(peer, monitors);
                        if (display != null && DisplayPlacement.SameDisplay(display.DeviceName, resizeMonitor.DeviceName))
                            peers.AddRange(DeskTodoAlignment.ResizePeers(peer, own, resizeMonitor.Scale, edges));
                    }
                }
                catch (System.ComponentModel.Win32Exception) { }
            }
            resizeSnap = new ResizeSnap(peers,(resizeAnchor.Right-resizeAnchor.Left)/resizeMonitor.Scale,(resizeAnchor.Bottom-resizeAnchor.Top)/resizeMonitor.Scale); resizeClock.Restart();
        }
        internal void ApplyResizeSample(double rawWidth, double rawHeight, bool bypass)
        {
            if (resizeSnap == null) BeginResizeSession();
            double maxWidth,maxHeight; ResizeGeometry.Maximum(resizeAnchor,resizeMonitor.Work,resizeMonitor.Scale,resizeEdges,out maxWidth,out maxHeight);
            bool horizontalAxis=ResizeGeometry.Horizontal(resizeEdges),verticalAxis=ResizeGeometry.Vertical(resizeEdges);
            rawWidth=horizontalAxis ? Math.Max(Math.Min(240,maxWidth),Math.Min(maxWidth,rawWidth)) : (resizeAnchor.Right-resizeAnchor.Left)/resizeMonitor.Scale;
            rawHeight=verticalAxis ? Math.Max(Math.Min(180,maxHeight),Math.Min(maxHeight,rawHeight)) : (resizeAnchor.Bottom-resizeAnchor.Top)/resizeMonitor.Scale;
            double width, height; resizeSnap.Apply(rawWidth,rawHeight,resizeClock.ElapsedMilliseconds,bypass || app.State.SizeSnapEnabled==false,out width,out height,maxWidth,maxHeight,horizontalAxis,verticalAxis);
            ApplyResizeRectangle(ResizeGeometry.FromSize(resizeAnchor,resizeMonitor.Work,resizeMonitor.Scale,resizeEdges,width,height));
            bool left=(resizeEdges&ResizeEdges.Left)!=0,top=(resizeEdges&ResizeEdges.Top)!=0;
            var x=Find<FrameworkElement>("WidthSnapLine");x.HorizontalAlignment=left ? HorizontalAlignment.Left : HorizontalAlignment.Right;x.Margin=left ? new Thickness(10,22,0,22) : new Thickness(0,22,10,22);
            var y=Find<FrameworkElement>("HeightSnapLine");y.VerticalAlignment=top ? VerticalAlignment.Top : VerticalAlignment.Bottom;y.Margin=top ? new Thickness(22,10,22,0) : new Thickness(22,0,22,10);
            Find<FrameworkElement>("WidthSnapLine").Visibility = resizeSnap.WidthSnapped ? Visibility.Visible : Visibility.Collapsed;
            Find<FrameworkElement>("HeightSnapLine").Visibility = resizeSnap.HeightSnapped ? Visibility.Visible : Visibility.Collapsed;
            Find<FrameworkElement>("SnapHint").Visibility = resizeSnap.WidthSnapped || resizeSnap.HeightSnapped ? Visibility.Visible : Visibility.Collapsed;
            string horizontal = resizeSnap.WidthSnapped ? "与“" + resizeSnap.WidthPeer + "”"+resizeSnap.WidthHint+" " + Math.Round(width) : "";
            string vertical = resizeSnap.HeightSnapped ? "与“" + resizeSnap.HeightPeer + "”"+resizeSnap.HeightHint+" " + Math.Round(height) : "";
            Find<TextBlock>("SnapHintText").Text = horizontal + (horizontal.Length > 0 && vertical.Length > 0 ? "\n" : "") + vertical;
        }
        internal void FinishResizeSession(bool commit=true,bool restore=true)
        {
            resizeFrames.Cancel();resizeSnap = null; resizeClock.Stop();
            ClearSnapFeedback();if(commit)Remember(false);else if(restore && resizeMonitor!=null)ApplyResizeRectangle(resizeAnchor);
            resizeMonitor=null;
        }
        void ApplyResizeRectangle(Native.Rect rect)
        {
            Window.Width=(rect.Right-rect.Left)/resizeMonitor.Scale;Window.Height=(rect.Bottom-rect.Top)/resizeMonitor.Scale;
            Desktop.Move(rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top);UpdateDisplayCompensation();
        }
        void QueueResize(double width,double height,bool bypass){resizeFrames.Queue(delegate{if(resizing)ApplyResizeSample(width,height,bypass);});}
        void ClearSnapFeedback()
        {
            foreach (string id in new[] { "WidthSnapLine", "HeightSnapLine", "SnapHint" }) Find<FrameworkElement>(id).Visibility = Visibility.Collapsed;
            var x = Find<FrameworkElement>("WidthSnapLine"); x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new Thickness(0, 22, 10, 22);
            var y = Find<FrameworkElement>("HeightSnapLine"); y.VerticalAlignment = VerticalAlignment.Bottom; y.Margin = new Thickness(22, 0, 22, 10);
        }
    }
}
