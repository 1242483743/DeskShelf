using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace DeskShelf
{
    internal enum FileCommand { Open, Locate, Cut, Copy, CopyPath, Rename, MoveOut, Delete, Relocate, RelocateFile, RelocateFolder }
    internal static class FileMenuFactory
    {
        internal static ContextMenu Create(ShelfBox box,IList<ShelfItem> selected,Action<FileCommand> execute)
        {
            var menu=new ContextMenu();bool one=selected.Count==1,exists=selected.Any(x=>!x.Missing);
            Add(menu,"打开",FileCommand.Open,one && exists,"Enter",execute);
            Add(menu,"在资源管理器中定位",FileCommand.Locate,one && exists,null,execute);
            menu.Items.Add(new Separator());
            Add(menu,box.UsesFolder ? "剪切" : "剪切原文件",FileCommand.Cut,exists,"Ctrl+X",execute);
            Add(menu,"复制",FileCommand.Copy,exists,"Ctrl+C",execute);
            Add(menu,"复制路径",FileCommand.CopyPath,selected.Count>0,null,execute);
            Add(menu,"重命名…",FileCommand.Rename,one && exists,"F2",execute);
            if(!box.UsesFolder && one && !exists)
            {
                var relocate=new MenuItem{Header="重新定位…",Tag=FileCommand.Relocate};
                var submenu=new ContextMenu();Add(submenu,"选择文件…",FileCommand.RelocateFile,true,null,execute);Add(submenu,"选择文件夹…",FileCommand.RelocateFolder,true,null,execute);
                foreach(var option in submenu.Items.OfType<MenuItem>().ToArray()){submenu.Items.Remove(option);relocate.Items.Add(option);}menu.Items.Add(relocate);
            }
            if(box.UsesFolder)Add(menu,"移出到其他文件夹…",FileCommand.MoveOut,exists,null,execute);
            menu.Items.Add(new Separator());
            Add(menu,box.UsesFolder ? "删除（移到回收站）" : "移除映射",FileCommand.Delete,box.UsesFolder ? exists : selected.Count>0,"Delete",execute);
            return menu;
        }
        static void Add(ContextMenu menu,string caption,FileCommand command,bool enabled,string shortcut,Action<FileCommand> execute)
        {var item=new MenuItem{Header=caption,Tag=command,IsEnabled=enabled,InputGestureText=shortcut??""};item.Click+=delegate{execute(command);};menu.Items.Add(item);}
    }
}
