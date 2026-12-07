using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskShelf
{
    // Shared by pane-title and file-name editors. No global input hooks or polling.
    internal sealed class InlineEditCommit : IDisposable
    {
        readonly UIElement root;
        readonly TextBox editor;
        readonly Func<bool> editing,commit,nativeFocused,menuOpen;
        readonly MouseButtonEventHandler mouseHandler;
        readonly KeyboardFocusChangedEventHandler focusHandler;
        readonly EventHandler deactivatedHandler;
        readonly RoutedEventHandler menuClosedHandler;
        readonly ContextMenu textMenu;
        long session;
        bool disposed;
        internal InlineEditCommit(UIElement root,TextBox editor,Func<bool> editing,Func<bool> commit,Func<bool> nativeFocused,Func<bool> menuOpen=null)
        {
            this.root=root;this.editor=editor;this.editing=editing;this.commit=commit;this.nativeFocused=nativeFocused;
            textMenu=new ContextMenu();
            foreach(var command in new[]{ApplicationCommands.Cut,ApplicationCommands.Copy,ApplicationCommands.Paste,ApplicationCommands.SelectAll})
            {string caption=command==ApplicationCommands.Cut ? "剪切" : command==ApplicationCommands.Copy ? "复制" : command==ApplicationCommands.Paste ? "粘贴" : "全选";textMenu.Items.Add(new MenuItem{Header=caption,Command=command,CommandTarget=editor});}
            editor.ContextMenu=textMenu;this.menuOpen=menuOpen ?? (()=>textMenu.IsOpen);
            mouseHandler=delegate(object sender,MouseButtonEventArgs e){if(disposed || !editing() || Contains(editor,e.OriginalSource as DependencyObject))return;if(!commit())e.Handled=true;};
            focusHandler=delegate{Queue(false);};deactivatedHandler=delegate{Queue(true);};menuClosedHandler=delegate{Queue(false);};
            root.AddHandler(Mouse.PreviewMouseDownEvent,mouseHandler,true);editor.LostKeyboardFocus+=focusHandler;textMenu.Closed+=menuClosedHandler;
            var window=root as Window;if(window!=null)window.Deactivated+=deactivatedHandler;
        }
        internal void BeginSession(){session++;}
        internal void EndSession(){session++;}
        internal static bool Contains(DependencyObject ancestor,DependencyObject source)
        {
            for(var at=source;at!=null;at=at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))if(at==ancestor)return true;return false;
        }
        internal void NativeFocusLost(){Queue(true);}
        internal void Queue(bool native)
        {
            if(disposed || !editing())return;long token=session;
            editor.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate
            {
                if(disposed || token!=session || !editing() || menuOpen())return;
                if(native ? nativeFocused!=null && nativeFocused() : editor.IsKeyboardFocusWithin)return;
                commit();
            }));
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;session++;
            root.RemoveHandler(Mouse.PreviewMouseDownEvent,mouseHandler);editor.LostKeyboardFocus-=focusHandler;textMenu.Closed-=menuClosedHandler;
            var window=root as Window;if(window!=null)window.Deactivated-=deactivatedHandler;
        }
    }
}
