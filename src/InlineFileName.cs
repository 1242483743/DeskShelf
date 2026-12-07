using System;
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
    internal static class FileRenameLayout
    {
        internal static Rect Place(Rect label,Size viewport)
        {
            double width=Math.Min(Math.Max(72,label.Width+8),Math.Max(1,viewport.Width));
            double height=Math.Min(44,Math.Max(1,viewport.Height));
            return new Rect(Math.Max(0,Math.Min(viewport.Width-width,label.Left+(label.Width-width)/2)),Math.Max(0,Math.Min(viewport.Height-height,label.Top-4)),width,height);
        }
        internal static int SelectionLength(string name,bool directory)
        {int dot=name.LastIndexOf('.');return !directory && dot>0 ? dot : name.Length;}
    }
    internal sealed partial class CollectionWindow
    {
        internal bool FileNameEditing;
        bool fileNameSaving,fileRefreshPending,pendingFileEdit;
        ShelfItem editingFile;
        TextBlock editingLabel;
        InlineEditCommit fileEditCommit;
        string pendingFilePath;
        static bool IsTextInput(DependencyObject source)
        {
            for(var at=source;at!=null;at=at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))if(at is TextBoxBase)return true;
            return false;
        }
        void InitializeFileName()
        {
            var editor=Find<TextBox>("FileNameEditor");System.Windows.Automation.AutomationProperties.SetName(editor,"文件名称");
            fileEditCommit=new InlineEditCommit(Window,editor,()=>FileNameEditing && !fileNameSaving && !destroyed && !closing && !app.Exiting,()=>EndFileNameEdit(true,false),HasNativeEditingFocus);
            Window.Closed+=delegate{fileEditCommit.Dispose();};
            Window.SizeChanged+=delegate{if(FileNameEditing)PositionFileNameEditor();};
            var area=Find<FrameworkElement>("FileArea");area.SizeChanged+=delegate{if(FileNameEditing)PositionFileNameEditor();};
            Files.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate{if(FileNameEditing)PositionFileNameEditor();}));
        }
        void BeginSelectedFileRename()
        {
            if(Files.SelectedItems.Count!=1)return;BeginFileNameEdit(Files.SelectedItem as ShelfItem);
        }
        internal void BeginFileNameEdit(ShelfItem item)
        {
            if(item==null || item.Missing || app.Busy || app.Exiting || app.ModalDepth>0 || destroyed || closing || FileNameEditing)return;
            if(NameEditing && !EndNameEdit(true))return;
            FinishSelection(false);dragArmed=false;generation++;
            Files.ScrollIntoView(item);Files.UpdateLayout();
            var row=Files.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;if(row==null)return;
            editingLabel=FindFileLabel(row);if(editingLabel==null)return;
            editingFile=item;var editor=Find<TextBox>("FileNameEditor");editor.Text=item.Name;
            FileNameEditing=true;fileEditCommit.BeginSession();editingLabel.Visibility=Visibility.Hidden;Find<FrameworkElement>("FileRenameLayer").Visibility=Visibility.Visible;PositionFileNameEditor();
            Window.Activate();Native.SetFocus(Desktop.Handle);editor.Focus();editor.Select(0,FileRenameLayout.SelectionLength(item.Name,item.Directory));
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{if(FileNameEditing && !destroyed && Object.ReferenceEquals(editingFile,item)){Native.SetFocus(Desktop.Handle);editor.Focus();editor.Select(0,FileRenameLayout.SelectionLength(item.Name,item.Directory));}}));
        }
        static TextBlock FindFileLabel(DependencyObject root)
        {
            var text=root as TextBlock;if(text!=null && text.Name=="FileName")return text;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var match=FindFileLabel(VisualTreeHelper.GetChild(root,i));if(match!=null)return match;}return null;
        }
        void PositionFileNameEditor()
        {
            if(editingLabel==null)return;var area=Find<FrameworkElement>("FileArea");
            var bounds=FileTilePanel.Bounds(editingLabel,area);var position=FileRenameLayout.Place(bounds,new Size(area.ActualWidth,area.ActualHeight));
            var editor=Find<TextBox>("FileNameEditor");Canvas.SetLeft(editor,position.Left);Canvas.SetTop(editor,position.Top);editor.Width=position.Width;editor.Height=position.Height;
        }
        internal bool EndFileNameEdit(bool save,bool returnFocus=true)
        {
            if(!FileNameEditing || fileNameSaving)return true;
            var editor=Find<TextBox>("FileNameEditor");string destination=null;bool changed=save && !String.Equals(editor.Text,editingFile.Name,StringComparison.Ordinal);
            fileNameSaving=true;FileNameEditing=false;
            try
            {
                if(changed && !app.RenameFile(this,editingFile.Path,editor.Text,out destination)){FileNameEditing=true;return false;}
                fileEditCommit.EndSession();Find<FrameworkElement>("FileRenameLayer").Visibility=Visibility.Collapsed;if(editingLabel!=null)editingLabel.Visibility=Visibility.Visible;editingLabel=null;editingFile=null;
            }
            finally{fileNameSaving=false;}
            if(destination!=null && returnFocus){SelectFileAfterRefresh(destination,false);}
            else if(destination!=null){fileRefreshPending=false;Refresh();}
            else if(fileRefreshPending){fileRefreshPending=false;Refresh();}
            if(returnFocus)Files.Focus();return true;
        }
        bool HasNativeEditingFocus(){var focus=Native.GetFocus();return Desktop.Handle!=IntPtr.Zero && (focus==Desktop.Handle || Native.IsChild(Desktop.Handle,focus));}
        IntPtr InlineEditingNativeFocus(IntPtr handle,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {if(message==0x0008){if(fileEditCommit!=null)fileEditCommit.NativeFocusLost();if(titleEditCommit!=null)titleEditCommit.NativeFocusLost();}return IntPtr.Zero;}
        internal void SelectFileAfterRefresh(string path,bool edit)
        {
            pendingFilePath=path;pendingFileEdit=edit;fileRefreshPending=false;
            if(search.Text.Length>0)search.Clear();Refresh();
        }
        void ApplyPendingFileSelection()
        {
            if(pendingFilePath==null)return;
            var found=Files.Items.Cast<ShelfItem>().FirstOrDefault(x=>FileActions.Same(x.Path,pendingFilePath));if(found==null){if(!FileActions.Exists(pendingFilePath)){pendingFilePath=null;pendingFileEdit=false;}return;}
            string expected=pendingFilePath;bool edit=pendingFileEdit;pendingFilePath=null;pendingFileEdit=false;Files.SelectedItems.Clear();Files.SelectedItem=found;Files.ScrollIntoView(found);
            if(edit)Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{if(!destroyed && !app.Exiting && Files.SelectedItems.Count==1 && Files.SelectedItem==found && FileActions.Exists(expected))BeginFileNameEdit(found);}));
        }
    }
}
