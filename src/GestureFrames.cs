using System;
using System.Windows.Media;

namespace DeskShelf
{
    internal sealed class GestureFrames
    {
        Action pending;
        bool listening;
        internal void Queue(Action action)
        {pending=action;if(listening)return;listening=true;CompositionTarget.Rendering+=Render;}
        void Render(object sender,EventArgs args)
        {var action=pending;Cancel();if(action!=null)action();}
        internal void Flush(){Render(null,EventArgs.Empty);}
        internal void Cancel(){pending=null;if(listening){CompositionTarget.Rendering-=Render;listening=false;}}
    }
}
