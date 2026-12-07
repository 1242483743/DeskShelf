using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        MoveSnap moveSnap;
        readonly Stopwatch moveClock=new Stopwatch();
        readonly GestureFrames moveFrames=new GestureFrames();
        Native.Rect moveRect,moveTarget;
        Native.Point movePointer;
        Native.MonitorArea[] moveMonitors;
        readonly List<AlignmentWindow> movePeers=new List<AlignmentWindow>();
        DeskTools.CardPeer moveOwnCard;
        double moveScale,moveSourceScale,moveWidth,moveHeight,snapWidth,snapHeight;
        IntPtr moveMonitor, moveOriginMonitor;
        double destinationWidth, destinationHeight, previewScale;
        MonitorPlacement destinationPlacement;
        GesturePreview movePreview;
        GestureWindowClip moveClip;
        string moveFeedback;
        internal bool GestureActive {get{return moving || resizing || iconDragActive;}}
        internal Native.Rect MovePreviewRect {get{return moveTarget;}}
        internal void BeginMoveSession()
        {
            ClearSnapFeedback();Native.PhysicalWindowRect(Desktop.Handle,out moveRect);moveTarget=moveRect;
            var origin=Native.MonitorFor(moveRect);moveSourceScale=moveScale=previewScale=origin.Scale;moveOriginMonitor=moveMonitor=origin.Handle;
            moveMonitors=Native.PhysicalMonitors().ToArray();moveWidth=Box.Width;moveHeight=Box.Height;
            if(!WindowGeometry.IsWorkFit(Box,moveRect,origin)){moveWidth=(moveRect.Right-moveRect.Left)/moveSourceScale;if(!Box.Collapsed)moveHeight=(moveRect.Bottom-moveRect.Top)/moveSourceScale;}
            destinationWidth = moveWidth;
            destinationHeight = moveHeight;
            destinationPlacement = null;
            movePointer=moving ? startCursor : new Native.Point{X=moveRect.Left,Y=moveRect.Top};movePeers.Clear();
            moveOwnCard=DeskTodoAlignment.Own(Window,Find<Border>("Surface"),moveSourceScale,moveRect);
            foreach(var other in app.Windows){Native.Rect rect;if(other!=this && other.Window.IsVisible && Native.PhysicalWindowRect(other.Desktop.Handle,out rect))movePeers.Add(new AlignmentWindow{Name=other.Box.DisplayName,Card=DeskTodoAlignment.Own(other.Window,other.Find<Border>("Surface"),Native.MonitorFor(rect).Scale,rect)});}
            if(!Program.Qa && app.State.DeskTodoSnapEnabled!=false)try{movePeers.AddRange(DeskTodoAlignment.Read().Select(card=>new AlignmentWindow{Name="DeskTodo",Card=card}));}catch(System.ComponentModel.Win32Exception){}
            moveSnap=null;moveClock.Restart();moveFeedback="";
            try
            {
                var bitmap=CaptureMoveSurface(moveRect, origin.Scale);if(bitmap!=null){movePreview=new GesturePreview(bitmap,moveRect,false);moveClip=new GestureWindowClip(Desktop.Handle);movePreview.Show();}
            }
            catch{DisposeMoveSurface(false);}
        }
        BitmapSource CaptureMoveSurface(Native.Rect rect, double scale)
        {
            var root=Window.Content as FrameworkElement;if(root==null || root.ActualWidth<=0 || root.ActualHeight<=0)return null;
            int width=rect.Right-rect.Left,height=rect.Bottom-rect.Top;if(width<=0 || height<=0)return null;
            var dpiSurface = Find<Grid>("DpiSurface");
            var originalSize = root.RenderSize;
            var originalTransform = dpiSurface.LayoutTransform;
            var title = Find<FrameworkElement>("TitleSlot");
            double originalTitleWidth = title.MaxWidth;
            var size = new Size(width / scale, height / scale);
            try
            {
                dpiSurface.LayoutTransform = Transform.Identity;
                title.MaxWidth = Math.Max(44, size.Width - 138);
                root.Measure(size);
                root.Arrange(new Rect(size));
                var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                using (wallpaper.TintDuringCapture()) bitmap.Render(root);
                bitmap.Freeze();
                return bitmap;
            }
            finally
            {
                dpiSurface.LayoutTransform = originalTransform;
                title.MaxWidth = originalTitleWidth;
                root.Measure(originalSize);
                root.Arrange(new Rect(originalSize));
            }
        }
        void QueueMove(Native.Point cursor,bool bypass)
        {moveFrames.Queue(delegate{if(moving && moveStarted)ApplyMoveCursor(cursor,bypass,false);});}
        void ApplyMoveCursor(Native.Point cursor,bool bypass,bool constrain)
        {
            if(moveMonitors==null)return;var monitor=WindowGeometry.At(moveMonitors,cursor);if(monitor==null)return;
            bool crossing = monitor.Handle != moveOriginMonitor;
            var saved = DisplayPlacement.ResolveMoveSize(Box, monitor, crossing, moveWidth, moveHeight, out destinationWidth, out destinationHeight);
            destinationPlacement = saved;
            double outerHeight = Box.Collapsed ? FoldHeight : destinationHeight;
            var raw = DisplayPlacement.MovePreview(moveRect, movePointer, cursor, monitor, destinationWidth, outerHeight);
            double width=(raw.Right-raw.Left)/monitor.Scale,height=(raw.Bottom-raw.Top)/monitor.Scale;
            if(moveSnap==null || monitor.Handle!=moveMonitor || Math.Abs(moveScale-monitor.Scale)>.001 || Math.Abs(width-snapWidth)>.01 || Math.Abs(height-snapHeight)>.01)
            {
                moveMonitor=monitor.Handle;moveScale=monitor.Scale;
                var peers = movePeers.Where(peer => DeskTodoAlignment.DisplayOf(peer.Card, moveMonitors) == monitor)
                    .Select(peer => DeskTodoAlignment.Project(peer.Card, peer.Name, moveOwnCard, moveSourceScale, moveScale));
                snapWidth=width;snapHeight=height;moveSnap=new MoveSnap(peers,raw.Left/moveScale,raw.Top/moveScale,width,height);
            }
            double x,y;moveSnap.Apply(raw.Left/moveScale,raw.Top/moveScale,moveClock.ElapsedMilliseconds,bypass || app.State.MoveSnapEnabled==false,out x,out y);
            moveTarget=new Native.Rect{Left=(int)Math.Round(x*moveScale),Top=(int)Math.Round(y*moveScale)};moveTarget.Right=moveTarget.Left+raw.Right-raw.Left;moveTarget.Bottom=moveTarget.Top+raw.Bottom-raw.Top;
            if (constrain || crossing)
            {
                int left = constrain && saved != null ? monitor.Work.Left + saved.OffsetX : moveTarget.Left;
                int top = constrain && saved != null ? monitor.Work.Top + saved.OffsetY : moveTarget.Top;
                moveTarget = WindowGeometry.Fit(left, top, destinationWidth, outerHeight, moveScale, monitor.Work);
            }
            string feedback = UpdateMoveFeedback();
            if (movePreview != null)
            {
                try
                {
                    var old = movePreview.LastRect;
                    if (feedback != moveFeedback || Math.Abs(previewScale - moveScale) > .001 ||
                        old.Right - old.Left != moveTarget.Right - moveTarget.Left || old.Bottom - old.Top != moveTarget.Bottom - moveTarget.Top)
                    {
                        var bitmap = CaptureMoveSurface(moveTarget, moveScale);
                        if (bitmap != null) movePreview.ReplaceSource(bitmap);
                        moveFeedback = feedback;
                        previewScale = moveScale;
                    }
                    movePreview.Update(moveTarget);
                }
                catch { DisposeMoveSurface(false); }
            }
            if(movePreview==null){Desktop.Move(moveTarget.Left,moveTarget.Top,moveTarget.Right-moveTarget.Left,moveTarget.Bottom-moveTarget.Top);UpdateDisplayCompensation();}
        }
        internal void ApplyMoveSample(int rawX,int rawY,bool bypass)
        {if(moveMonitors==null)BeginMoveSession();ApplyMoveCursor(new Native.Point{X=movePointer.X+rawX-moveRect.Left,Y=movePointer.Y+rawY-moveRect.Top},bypass,false);}
        string UpdateMoveFeedback()
        {
            var horizontal=moveSnap.Horizontal;var vertical=moveSnap.Vertical;var xLine=Find<FrameworkElement>("WidthSnapLine");var yLine=Find<FrameworkElement>("HeightSnapLine");
            xLine.Visibility=horizontal==null ? Visibility.Collapsed : Visibility.Visible;yLine.Visibility=vertical==null ? Visibility.Collapsed : Visibility.Visible;
            if(horizontal!=null){xLine.HorizontalAlignment=horizontal.Edge==0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;xLine.Margin=horizontal.Edge==0 ? new Thickness(10,22,0,22) : new Thickness(0,22,10,22);}
            if(vertical!=null){yLine.VerticalAlignment=vertical.Edge==0 ? VerticalAlignment.Top : VerticalAlignment.Bottom;yLine.Margin=vertical.Edge==0 ? new Thickness(22,10,22,0) : new Thickness(22,0,22,10);}
            Find<FrameworkElement>("SnapHint").Visibility=horizontal!=null || vertical!=null ? Visibility.Visible : Visibility.Collapsed;
            string text=(horizontal==null ? "" : "与“"+horizontal.Name+"”"+horizontal.Hint)+(horizontal!=null && vertical!=null ? "\n" : "")+(vertical==null ? "" : "与“"+vertical.Name+"”"+vertical.Hint);Find<TextBlock>("SnapHintText").Text=text;
            return text;
        }
        internal void FinishMoveSession(bool commit=true,bool sampleCursor=true)
        {
            moveFrames.Cancel();if(moveMonitors==null){ClearSnapFeedback();return;}
            if(commit && sampleCursor){Native.Point cursor;Native.GetPhysicalCursorPos(out cursor);ApplyMoveCursor(cursor,(System.Windows.Input.Keyboard.Modifiers&System.Windows.Input.ModifierKeys.Alt)!=0,true);}
            var intended = moveMonitors.FirstOrDefault(monitor => monitor.Handle == moveMonitor);
            if (commit && intended != null && !Native.PhysicalMonitors().Any(monitor => DisplayPlacement.SameDisplay(monitor.DeviceName, intended.DeviceName))) commit = false;
            if(commit)
            {
                var target=Native.MonitorFor(moveTarget);bool rebuild=Desktop.IsAttached && target.Handle!=Native.MonitorFor(moveRect).Handle;
                Box.Width=destinationWidth;Box.Height=destinationHeight;Box.X=moveTarget.Left;Box.Y=moveTarget.Top;Box.HasPlacement=true;
                if (destinationPlacement == null) DisplayPlacement.Capture(Box,target,moveTarget,true);
                else Box.LastMonitorDevice = Box.PreferredMonitorDevice = target.DeviceName;
                if(rebuild){DisposeMoveSurface(true);moveMonitors=null;moveSnap=null;moveClock.Stop();ClearSnapFeedback();app.RecreateDesktop(this);app.SaveSoon();return;}
                Desktop.Move(moveTarget.Left,moveTarget.Top,moveTarget.Right-moveTarget.Left,moveTarget.Bottom-moveTarget.Top);UpdateDisplayCompensation();app.SaveSoon();RefreshIconScale();
            }
            else{Desktop.Move(moveRect.Left,moveRect.Top,moveRect.Right-moveRect.Left,moveRect.Bottom-moveRect.Top);UpdateDisplayCompensation();}
            DisposeMoveSurface(true);moveMonitors=null;moveSnap=null;moveClock.Stop();ClearSnapFeedback();
        }
        void DisposeMoveSurface(bool defer)
        {
            if(moveClip!=null){moveClip.Dispose();moveClip=null;}var previous=movePreview;movePreview=null;wallpaper.Request();if(previous==null)return;
            if(!defer || Window.Dispatcher.HasShutdownStarted){previous.Dispose();return;}
            EventHandler shutdown=null;Action cleanup=delegate{Window.Dispatcher.ShutdownStarted-=shutdown;GesturePreview.FlushComposition();previous.Dispose();};
            shutdown=delegate{cleanup();};Window.Dispatcher.ShutdownStarted+=shutdown;Window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,cleanup);
        }
        void CancelMove()
        {moving=false;Find<FrameworkElement>("Header").ReleaseMouseCapture();FinishMoveSession(false,false);}
    }
}
