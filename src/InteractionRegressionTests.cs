using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskShelf
{
    internal static class InteractionRegressionTests
    {
        internal static void Run(string root,Action<bool,string> check)
        {
            FocusVisuals.Install();FocusVisuals.Install();
            foreach(var control in new Control[]{new Button(),new ToggleButton(),new CheckBox(),new RadioButton(),new MenuItem(),new ContextMenu(),new ListBox(),new ListBoxItem(),new ComboBox(),new ComboBoxItem(),new TextBox(),new Slider(),new ScrollViewer(),new TreeView(),new TreeViewItem(),new TabControl(),new TabItem(),new Thumb(),new RepeatButton()})
            {
                bool focusable=control.Focusable,tabStop=control.IsTabStop;
                var explicitStyle=new Style(typeof(Control));explicitStyle.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(Control))));control.FocusVisualStyle=explicitStyle;
                control.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent,control){Handled=true});
                check(control.FocusVisualStyle==null && control.ReadLocalValue(FrameworkElement.FocusVisualStyleProperty)==null && control.Focusable==focusable && control.IsTabStop==tabStop,"global focus policy removes even an explicit focus adorner from "+control.GetType().Name+" without disabling keyboard focus or Tab navigation");
            }
            Rename(root,check);
        }
        static MouseButtonEventArgs Click(UIElement target,bool handled=false)
        {var args=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseDownEvent,Handled=handled};target.RaiseEvent(args);return args;}
        static void Pump(){Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));}
        static void Rename(string root,Action<bool,string> check)
        {
            string folder=Path.Combine(root,"click-away-rename");Directory.CreateDirectory(folder);string original=Path.Combine(folder,"before.txt");File.WriteAllText(original,"rename original bytes");
            var store=new Store(Path.Combine(folder,"state"));var box=new ShelfBox{Sync=true,Folder=folder};var state=new ShelfState{Boxes=new List<ShelfBox>{box}};store.Save(state);
            var visual=new Grid();var editor=new TextBox{Text="after.txt"};var other=new TextBox();var blank=new Border{Background=Brushes.Transparent};visual.Children.Add(editor);visual.Children.Add(other);visual.Children.Add(blank);
            bool active=true,nativeFocused=true,popup=false;int commits=0;string current=original;
            using(var behavior=new InlineEditCommit(visual,editor,()=>active,delegate{try{current=FileItemOperations.Rename(store,state,box,current,editor.Text);active=false;commits++;return true;}catch(IOException){return false;}},()=>nativeFocused,()=>popup))
            {
                behavior.BeginSession();Click(editor);check(active && commits==0 && File.Exists(original),"clicking inside the active filename editor preserves the editing session");
                var click=Click(other);check(!active && !click.Handled && File.ReadAllText(current)=="rename original bytes" && !File.Exists(original),"clicking a different textbox commits the actual filename change and leaves the destination click available");
                active=true;editor.Text="blank-click.txt";behavior.BeginSession();Click(blank,true);check(!active && Path.GetFileName(current)=="blank-click.txt","click-away saving also handles preview mouse events already consumed by other controls");
                active=true;editor.Text="lost-keyboard-focus.txt";behavior.BeginSession();editor.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice,Environment.TickCount,editor,other){RoutedEvent=Keyboard.LostKeyboardFocusEvent});Pump();check(!active && Path.GetFileName(current)=="lost-keyboard-focus.txt","moving keyboard focus away saves the filename without Enter");
                active=true;editor.Text="desktop-click.txt";behavior.BeginSession();nativeFocused=false;behavior.NativeFocusLost();Pump();check(!active && Path.GetFileName(current)=="desktop-click.txt","embedded-window native focus loss commits a rename independently of Window.Deactivated");
                active=true;editor.Text="focus-returned.txt";behavior.BeginSession();nativeFocused=false;behavior.NativeFocusLost();nativeFocused=true;Pump();check(active && Path.GetFileName(current)=="desktop-click.txt","a queued native focus-loss callback does not commit when focus has already returned");
                popup=true;nativeFocused=false;behavior.NativeFocusLost();Pump();check(active,"the filename editor remains active while its text editing menu is open");popup=false;behavior.NativeFocusLost();Pump();check(!active && Path.GetFileName(current)=="focus-returned.txt","closing a text menu while focus remains outside completes the pending edit");
                active=true;editor.Text="cancelled.txt";behavior.BeginSession();behavior.NativeFocusLost();active=false;behavior.EndSession();active=true;editor.Text="new-session.txt";behavior.BeginSession();Pump();check(active && Path.GetFileName(current)=="focus-returned.txt","a canceled edit's queued callbacks cannot save a newer rename session");
                nativeFocused=true;editor.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));Pump();check(!active && Path.GetFileName(current)=="new-session.txt","closing a text menu also commits if keyboard focus moved elsewhere inside the same native window");active=true;behavior.BeginSession();
                string collision=Path.Combine(folder,"collision.txt");File.WriteAllText(collision,"keep collision");editor.Text="collision.txt";var failed=Click(blank);check(active && failed.Handled && File.ReadAllText(current)=="rename original bytes" && File.ReadAllText(collision)=="keep collision","a failed click-away rename keeps the editor active, blocks the outside action and preserves both files");
                behavior.Dispose();editor.Text="disposed.txt";Click(blank);Pump();check(active && Path.GetFileName(current)=="new-session.txt","closing an inline editor removes input handlers and cancels all deferred commits");
            }
            check(PresentationSource.FromVisual(visual)==null,"all click-away rename regressions use detached controls and isolated files, with no desktop input");
        }
    }
}
