using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DeskShelf
{
    internal sealed partial class CollectionWindow
    {
        internal bool NameEditing;
        bool nameSaving;
        InlineEditCommit titleEditCommit;
        void InitializeInlineName()
        {
            var editor = Find<TextBox>("TitleEditor"); System.Windows.Automation.AutomationProperties.SetName(editor, "窗格名称");
            editor.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { EndNameEdit(true); e.Handled = true; }
                else if (e.Key == Key.Escape) { EndNameEdit(false); e.Handled = true; }
            };
            titleEditCommit=new InlineEditCommit(Window,editor,()=>NameEditing && !nameSaving && !closing && !destroyed && !app.Exiting,()=>EndNameEdit(true),HasNativeEditingFocus);
            Window.Closed+=delegate{titleEditCommit.Dispose();};
        }
        internal void BeginNameEdit()
        {
            if (app.Busy || app.Exiting || app.ModalDepth > 0 || destroyed || closing) return;
            if(FileNameEditing && !EndFileNameEdit(true))return;
            moving = false; Find<Border>("Header").ReleaseMouseCapture();
            var editor = Find<TextBox>("TitleEditor"); editor.Text = Box.Name; NameEditing = true;titleEditCommit.BeginSession();
            Find<FrameworkElement>("TitleEditSurface").MinWidth = Math.Max(44, Find<TextBlock>("BoxName").ActualWidth + 4);
            Find<TextBlock>("BoxName").Visibility = Visibility.Collapsed; Find<FrameworkElement>("TitleEditSurface").Visibility = Visibility.Visible;
            Find<FrameworkElement>("TitleSlot").Width = Double.NaN; Window.Activate(); Native.SetFocus(Desktop.Handle); editor.Focus(); editor.SelectAll();
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (NameEditing && !destroyed) { Native.SetFocus(Desktop.Handle); editor.Focus(); editor.SelectAll(); } }));
        }
        internal bool EndNameEdit(bool save)
        {
            if (!NameEditing || nameSaving) return true;
            var editor = Find<TextBox>("TitleEditor"); nameSaving = true;
            try
            {
                if (save && editor.Text.Trim() != (Box.Name ?? "") && !app.RenameBox(Box, editor.Text)) { Notify(app.LastBoxError ?? "暂时无法保存名称。"); return false; }
                NameEditing = false; titleEditCommit.EndSession();Find<FrameworkElement>("TitleEditSurface").Visibility = Visibility.Collapsed; Find<TextBlock>("BoxName").Visibility = Visibility.Visible; Find<FrameworkElement>("TitleSlot").Width = Double.NaN; UpdateHeader(); return true;
            }
            finally { nameSaving = false; }
        }
    }
}
