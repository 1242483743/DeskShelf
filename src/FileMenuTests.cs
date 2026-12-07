using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.IO;

namespace DeskShelf
{
    internal static class FileMenuTests
    {
        internal static void Run(Action<bool,string> check)
        {
            var single=new List<ShelfItem>{new ShelfItem{Path="C:\\fixture\\file.txt",Name="file.txt"}};var executed=new List<FileCommand>();
            foreach(var box in new[]{new ShelfBox{Sync=true},new ShelfBox{FolderView=true},new ShelfBox()})
            {
                var menu=FileMenuFactory.Create(box,single,executed.Add);var commands=menu.Items.OfType<MenuItem>().ToList();
                check(commands.All(x=>x.Tag is FileCommand && x.Items.Count==0) && commands.Any(x=>(FileCommand)x.Tag==FileCommand.Rename) && commands.Any(x=>(FileCommand)x.Tag==FileCommand.Delete),box.ModeText+" file menu contains only file actions, including rename and removal");
                check(!commands.Any(x=>new[]{"命名…","新建收纳窗…","图标布局","更改收纳方式","创建文件夹"}.Contains(x.Header as string)),box.ModeText+" file menu cannot expose pane operations");
                var rename=commands.Single(x=>(FileCommand)x.Tag==FileCommand.Rename);var delete=commands.Single(x=>(FileCommand)x.Tag==FileCommand.Delete);
                check(rename.IsEnabled && rename.InputGestureText=="F2" && delete.InputGestureText=="Delete" && ((string)delete.Header).Contains(box.UsesFolder ? "回收站" : "映射"),box.ModeText+" file shortcuts distinguish real-file recycling from mapping removal");
                rename.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,rename));check(executed.Last()==FileCommand.Rename && !menu.IsOpen,"a file rename command dispatches without opening a menu or a window");
            }
            var multi=new List<ShelfItem>{single[0],new ShelfItem{Path="C:\\fixture\\other.txt",Name="other.txt"}};
            var multiMenu=FileMenuFactory.Create(new ShelfBox{Sync=true},multi,executed.Add);
            check(!Entry(multiMenu,FileCommand.Rename).IsEnabled && Entry(multiMenu,FileCommand.Copy).IsEnabled && Entry(multiMenu,FileCommand.Delete).IsEnabled,"multi-selection enables batch copy and delete while preventing an ambiguous single-item rename");
            var missing=new List<ShelfItem>{new ShelfItem{Missing=true,Path="C:\\fixture\\missing.txt"}};var missingReal=FileMenuFactory.Create(new ShelfBox{Sync=true},missing,executed.Add);var missingMap=FileMenuFactory.Create(new ShelfBox(),missing,executed.Add);
            check(!Entry(missingReal,FileCommand.Rename).IsEnabled && !Entry(missingReal,FileCommand.Delete).IsEnabled && Entry(missingReal,FileCommand.CopyPath).IsEnabled && Entry(missingMap,FileCommand.Delete).IsEnabled,"missing real files cannot be renamed or recycled but stale mappings can still be removed");
            check(Entry(missingMap,FileCommand.Relocate).Items.OfType<MenuItem>().Select(x=>(FileCommand)x.Tag).SequenceEqual(new[]{FileCommand.RelocateFile,FileCommand.RelocateFolder}) && !missingReal.Items.OfType<MenuItem>().Any(x=>(FileCommand)x.Tag==FileCommand.Relocate),"only a missing mapping offers file and folder relocation commands");
            var none=FileMenuFactory.Create(new ShelfBox{Sync=true},new List<ShelfItem>(),executed.Add);check(none.Items.OfType<MenuItem>().All(x=>!x.IsEnabled),"an empty file selection enables no file command");
            check(FileRenameLayout.SelectionLength("报告.final.xlsx",false)==8 && FileRenameLayout.SelectionLength(".gitignore",false)==10 && FileRenameLayout.SelectionLength("文件夹.v2",true)==6,"inline filename editing initially selects the basename and preserves a file extension");
            string[] paths={"C:\\fixtures\\one.txt","C:\\fixtures\\two.txt"};var cutData=ClipboardFiles.Create(paths,true);var copiedData=ClipboardFiles.Create(paths,false);var cut=ClipboardFiles.Read(cutData);var copied=ClipboardFiles.Read(copiedData);
            check(cut.Move && !copied.Move && cut.Paths.SequenceEqual(paths) && BitConverter.ToInt32(((MemoryStream)cutData.GetData("Preferred DropEffect")).ToArray(),0)==2,"detached clipboard objects encode file lists and Shell-compatible copy versus move effects without touching the user's clipboard");
            check(ClipboardFiles.Same(cut,ClipboardFiles.Read(cutData)) && !ClipboardFiles.Same(cut,ClipboardFiles.Read(ClipboardFiles.Create(paths,true))),"paste completion can recognize its original clipboard batch and avoids clearing a replacement clipboard");
            var external=new DataObject();external.SetData(DataFormats.FileDrop,paths);check(!ClipboardFiles.Read(external).Move && ClipboardFiles.Read(external).Paths.Length==2 && ClipboardFiles.Read(new DataObject())==null,"external file lists without a move effect default to copy and text-only clipboards are ignored");
            foreach(var viewport in new[]{new Size(280,260),new Size(110,100),new Size(24,24)})
            foreach(var label in new[]{new Rect(0,0,84,32),new Rect(viewport.Width-84,viewport.Height-32,84,32)})
            {var at=FileRenameLayout.Place(label,viewport);check(at.Left>=0 && at.Top>=0 && at.Right<=viewport.Width+.01 && at.Bottom<=viewport.Height+.01,"inline filename editor remains within a "+viewport.Width+" × "+viewport.Height+" content area at each edge");}
        }
        static MenuItem Entry(ContextMenu menu,FileCommand command){return menu.Items.OfType<MenuItem>().Single(x=>(FileCommand)x.Tag==command);}
    }
}
