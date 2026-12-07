using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace DeskShelf
{
    internal sealed partial class ShelfApp
    {
        internal bool CanPaste(){try{var batch=ClipboardFiles.Read(Clipboard.GetDataObject());return batch!=null && batch.Paths.Length>0;}catch{return false;}}
        internal async Task Paste(CollectionWindow owner)
        {
            if(Busy || Exiting || ModalDepth>0 || !Windows.Contains(owner))return;
            ClipboardBatch batch;try{batch=ClipboardFiles.Read(Clipboard.GetDataObject());}catch(Exception error){owner.Notify("无法读取剪贴板："+error.Message);return;}
            if(batch==null || batch.Paths.Length==0){owner.Notify("剪贴板中没有可粘贴的文件。");return;}
            if(!owner.Box.UsesFolder){await Import(owner,owner.Box,batch.Paths);return;}
            if(batch.Move && State.ConfirmMoves)
            {ModalDepth++;try{if(!await DesktopUi.Confirm(owner.Window,"移动文件","将 "+batch.Paths.Length+" 个项目移动到：\n"+owner.Box.Folder+"\n同名项目自动加序号。","移动"))return;}finally{ModalDepth--;}}
            SetBusy(true);int done=0,skipped=0;bool journal=false;var completed=new List<string>();var errors=new List<string>();
            try
            {
                foreach(string path in batch.Paths)
                {
                    try
                    {
                        UndoEntry entry;
                        if(batch.Move)
                        {
                            var target=owner.Box.Copy();target.Sync=true;target.FolderView=false;
                            entry=await Task.Run(()=>FileActions.Add(target,path,pending=>owner.Window.Dispatcher.Invoke(new Action(delegate{if(!journal){State.Undo.Clear();journal=true;}State.Undo.Add(pending);Program.Store.Save(State);})))) ;
                            if(entry!=null)FileTransfers.RebaseMove(State,entry);
                        }
                        else
                        {
                            var target=owner.Box.Copy();entry=await Task.Run(()=>FileTransfers.Copy(target,path));
                            if(!journal){State.Undo.Clear();journal=true;}State.Undo.Add(entry);
                        }
                        if(entry==null)skipped++;else done++;completed.Add(path);Program.Store.Save(State);
                    }
                    catch(Exception error){errors.Add(Path.GetFileName(path)+"："+error.Message);}
                }
            }
            finally{SetBusy(false);foreach(var pane in Windows)pane.Rebind(pane.Box);}
            if(batch.Move && completed.Count>0)
            {
                try{if(ClipboardFiles.Same(batch,ClipboardFiles.Read(Clipboard.GetDataObject()))){var remaining=batch.Paths.Where(p=>!completed.Contains(p,StringComparer.OrdinalIgnoreCase)).ToArray();if(remaining.Length==0)Clipboard.Clear();else Clipboard.SetDataObject(ClipboardFiles.Create(remaining,true),true);}}catch{}
            }
            owner.Notify("已"+(batch.Move ? "移动 " : "复制 ")+done+" 项"+(skipped>0 ? "，跳过 "+skipped+" 项" : "")+"。"+String.Join("；",errors.Take(2)));
        }
        internal void RelocateMapping(CollectionWindow owner,bool folder)
        {
            if(Busy || Exiting || ModalDepth>0 || owner.Box.UsesFolder || owner.Files.SelectedItems.Count!=1)return;
            var item=owner.Files.SelectedItem as ShelfItem;if(item==null || !item.Missing)return;string chosen=null;ModalDepth++;
            try
            {
                if(folder){using(var picker=new Forms.FolderBrowserDialog{Description="重新定位“"+item.Name+"”到文件夹"})if(picker.ShowDialog()==Forms.DialogResult.OK)chosen=picker.SelectedPath;}
                else{var picker=new OpenFileDialog{CheckFileExists=true,Title="重新定位“"+item.Name+"”"};if(picker.ShowDialog(owner.Window)==true)chosen=picker.FileName;}
                if(chosen==null)return;SetBusy(true);MappingReferences.Relocate(Program.Store,State,owner.Box,item.Path,chosen);owner.Notify("映射已重新定位，手动顺序已保留。");
            }
            catch(Exception error){owner.Notify("重新定位未完成："+error.Message);}
            finally{if(Busy)SetBusy(false);ModalDepth--;RefreshAll();}
            if(chosen!=null)owner.SelectFileAfterRefresh(chosen,false);
        }
        internal bool RenameFile(CollectionWindow owner,string source,string name,out string result)
        {
            result=null;if(Busy || Exiting || ModalDepth>0 || !Windows.Contains(owner))return false;
            SetBusy(true);
            try{result=FileItemOperations.Rename(Program.Store,State,owner.Box,source,name);return true;}
            catch(Exception error){owner.Notify("重命名未完成："+error.Message);return false;}
            finally{SetBusy(false);foreach(var pane in Windows)pane.Rebind(pane.Box);if(Center!=null)Center.Refresh();}
        }
        internal void CreateFolder(CollectionWindow owner)
        {
            if(Busy || Exiting || ModalDepth>0 || !Windows.Contains(owner))return;
            if(owner.FileNameEditing && !owner.EndFileNameEdit(true))return;
            SetBusy(true);string created=null;
            try
            {
                var box=owner.Box;
                EnsureCollectionFolder(box);
                created=FileItemOperations.CreateFolder(box);TrySave();
            }
            catch(Exception error){owner.Notify("创建文件夹未完成："+error.Message);}
            finally{SetBusy(false);RefreshAll();}
            if(created!=null)owner.SelectFileAfterRefresh(created,true);
        }

        void EnsureCollectionFolder(ShelfBox box)
        {
            if (Directory.Exists(box.Folder) || box.FolderView || (!box.ManagedFolder && !String.IsNullOrEmpty(box.Folder))) return;
            var draft = ManagedFolders.Prepare(box, box.Copy(), true, box.Folder, Program.CollectionRoot, State);
            ApplyBoxChanges(box, draft);
        }

        void RecordImportedCopy(ShelfBox box, UndoEntry entry, bool addMapping, ref bool journal)
        {
            if (addMapping && !box.Links.Any(path => FileActions.Same(path, entry.Destination)))
            {
                box.Links.Add(entry.Destination);
                entry.Mapping = true;
            }
            if (!journal) { State.Undo.Clear(); journal = true; }
            State.Undo.Add(entry);
        }

        internal int SaveDroppedAttachments(CollectionWindow owner, string targetFolder, IDataObject data)
        {
            if (Busy || Exiting || ModalDepth > 0) return 0;
            var box = owner.Box;
            bool addMapping = targetFolder == null && !box.UsesFolder;
            var errors = new List<string>();
            bool journal = false;
            int saved = 0;
            SetBusy(true);
            try
            {
                var attachments = VirtualDragFiles.Read(data);
                if (targetFolder == null) { EnsureCollectionFolder(box); targetFolder = box.Folder; }
                FileTransfers.CheckDropFolder(targetFolder);
                foreach (var file in attachments.Files)
                {
                    try
                    {
                        string path = attachments.Save(file, targetFolder);
                        RecordImportedCopy(box, new UndoEntry { BoxId = box.Id, Source = path, Destination = path, Copy = true }, addMapping, ref journal);
                        saved++;
                    }
                    catch (Exception error) { errors.Add(file.Name + "：" + error.Message); }
                }
                if (saved > 0) Program.Store.Save(State);
            }
            catch (Exception error) { errors.Add(error.Message); }
            finally { SetBusy(false); RefreshAll(); }
            owner.Notify("已保存 " + saved + " 个附件。" + String.Join("；", errors.Take(2)));
            return saved;
        }
    }
}
