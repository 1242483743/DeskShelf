using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        MarqueeSelection marquee;
        readonly DispatcherTimer selectionTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(30)};
        internal bool SelectionInProgress {get{return marquee!=null && marquee.Armed;}}
        bool IsSelectionBackground(DependencyObject source)
        {return !Box.Collapsed && SelectionInput.IsBackground(source,Files,Find<Border>("Surface"),Find<Border>("Header"));}
        static T SelectionChild<T>(DependencyObject parent) where T:DependencyObject{return SelectionInput.Child<T>(parent);}
        void InitializePaneSelection()
        {
            var surface=Find<Border>("Surface");marquee=new MarqueeSelection(Files,Find<FrameworkElement>("SelectionBand"));
            Window.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e)
            {
                if(app.Busy || !IsSelectionBackground(e.OriginalSource as DependencyObject))return;
                Files.Focus();BeginSelection(e.GetPosition(Files),Keyboard.Modifiers);dragArmed=false;
                if(!surface.CaptureMouse())FinishSelection(true);e.Handled=true;
            };
            Window.PreviewMouseMove+=delegate(object sender,MouseEventArgs e)
            {
                if(!SelectionInProgress)return;
                if(e.LeftButton!=MouseButtonState.Pressed)FinishSelection(false);else UpdateSelection(e.GetPosition(Files));e.Handled=true;
            };
            Window.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e)
            {if(!SelectionInProgress)return;UpdateSelection(e.GetPosition(Files));FinishSelection(false);e.Handled=true;};
            surface.LostMouseCapture+=delegate{FinishSelection(false);};
            Window.Deactivated+=delegate{FinishSelection(false);};
            Window.Closed+=delegate{FinishSelection(false);selectionTimer.Stop();};
            selectionTimer.Tick+=delegate{if(marquee!=null)marquee.Scroll(Mouse.GetPosition(Files));};
        }
        internal void BeginSelection(Point point,ModifierKeys modifiers)
        {FinishSelection(false);marquee.Begin(point,modifiers);}
        internal void UpdateSelection(Point point)
        {marquee.Update(point);if(marquee.Active)selectionTimer.Start();}
        internal void FinishSelection(bool cancel)
        {
            if(!SelectionInProgress)return;marquee.Finish(cancel);selectionTimer.Stop();
            var surface=Find<Border>("Surface");if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();
        }
    }
}