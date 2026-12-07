using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeskShelf
{
    internal static class FileItemOperationsTests
    {
        internal static void Run(string root,Action<bool,string> check)
        {
            string folder=Path.Combine(root,"file-command-fixtures");Directory.CreateDirectory(folder);
            var store=new Store(Path.Combine(root,"file-command-state"));var state=new ShelfState();
            var sync=new ShelfBox{Sync=true,Folder=folder};var map=new ShelfBox();state.Boxes.Add(sync);state.Boxes.Add(map);
            string before=Path.Combine(folder,"原名.xlsx");File.WriteAllText(before,"file bytes retained");map.Links.Add(before);map.ManualOrder.Add(before);sync.ManualOrder.Add(before);
            state.Undo.Add(new UndoEntry{BoxId=sync.Id,Source=Path.Combine(root,"original-source.xlsx"),Destination=before});store.Save(state);
            string renamed=FileItemOperations.Rename(store,state,sync,before,"新名.xlsx");
            check(!File.Exists(before) && File.ReadAllText(renamed)=="file bytes retained","file rename changes the real filename while preserving its contents");
            check(map.Links.Single()==renamed && map.ManualOrder.Single()==renamed && sync.ManualOrder.Single()==renamed && state.Undo.Single().Destination==renamed,"file rename updates references, manual order and undo destinations across panes");
            var loaded=store.Load();check(loaded.Boxes.Single(b=>b.Id==map.Id).Links.Single()==renamed,"file rename and all path updates persist across restart");
            string upper=FileItemOperations.Rename(store,state,map,renamed,"新名.XLSX");
            check(Directory.EnumerateFiles(folder).Any(p=>Path.GetFileName(p)=="新名.XLSX") && map.Links.Single()==upper && File.ReadAllText(upper)=="file bytes retained","mapping rename changes its original file and supports case-only extension changes");
            string clash=Path.Combine(folder,"已存在.xlsx");File.WriteAllText(clash,"do not overwrite");bool rejected=false;
            try{FileItemOperations.Rename(store,state,sync,upper,"已存在.xlsx");}catch(IOException){rejected=true;}
            check(rejected && File.ReadAllText(clash)=="do not overwrite" && File.Exists(upper) && !File.Exists(FileItemOperations.Journal(store)),"a name collision never overwrites either file or leaves a pending transaction");
            int invalid=0;foreach(string name in new[]{""," ",".","..","bad/name.txt","bad\\name.txt","x.","x ","CON.txt","COM1","LPT9.log","COM¹.txt","x\0.txt",new string('x',256)})
            {try{FileItemOperations.Rename(store,state,sync,upper,name);}catch(IOException){invalid++;}}
            check(invalid==14 && File.Exists(upper),"invalid, reserved and oversized filenames are rejected before any disk mutation");
            string outsider=Path.Combine(root,"not-selected.txt");File.WriteAllText(outsider,"outside");rejected=false;
            try{FileItemOperations.Rename(store,state,sync,outsider,"not-authorized.txt");}catch(IOException){rejected=true;}
            check(rejected && File.ReadAllText(outsider)=="outside","a file outside the selected pane cannot be renamed by the file command");
            string dir=Path.Combine(folder,"原文件夹"),nested=Path.Combine(dir,"子目录","内容.txt");Directory.CreateDirectory(Path.GetDirectoryName(nested));File.WriteAllText(nested,"nested bytes");
            map.Links.Add(nested);map.ManualOrder.Add(nested);var view=new ShelfBox{FolderView=true,Folder=Path.GetDirectoryName(nested),Name="我的视图"};state.Boxes.Add(view);
            var managed=new ShelfBox{ManagedFolder=true,ManagedRoot=folder,Folder=dir,Sync=true,Name="原文件夹"};state.Boxes.Add(managed);store.Save(state);
            string newDir=FileItemOperations.Rename(store,state,sync,dir,"新文件夹");string newNested=Path.Combine(newDir,"子目录","内容.txt");
            check(!Directory.Exists(dir) && File.ReadAllText(newNested)=="nested bytes" && map.Links.Contains(newNested) && map.ManualOrder.Contains(newNested),"renaming a directory preserves its subtree and repairs nested mapped references");
            check(view.Folder==Path.GetDirectoryName(newNested) && view.Name=="我的视图" && managed.Folder==newDir && managed.Name=="新文件夹","directory rename repairs folder views and keeps automatically named collection roots consistent");
            string caseDir=FileItemOperations.Rename(store,state,sync,newDir,"Projects");caseDir=FileItemOperations.Rename(store,state,sync,caseDir,"PROJECTS");
            check(Directory.EnumerateDirectories(folder).Any(p=>Path.GetFileName(p)=="PROJECTS") && File.Exists(Path.Combine(caseDir,"子目录","内容.txt")),"case-only directory rename preserves all nested data");
            string mixed=Path.Combine(folder,"MixedCase.txt");File.WriteAllText(mixed,"case bytes");map.Links.Add(mixed.ToLowerInvariant());
            string actual=FileItemOperations.ValidateSource(map,mixed.ToLowerInvariant());check(Path.GetFileName(actual)=="MixedCase.txt","a mapping with stale path casing records the actual original spelling for reliable rollback and crash recovery");
            string unmapped=Path.Combine(folder,"unmapped.txt");File.WriteAllText(unmapped,"not mapped");rejected=false;try{FileItemOperations.Rename(store,state,map,unmapped,"must-not-rename.txt");}catch(IOException){rejected=true;}
            check(rejected && File.ReadAllText(unmapped)=="not mapped","mapping rename is limited to entries explicitly linked by that pane");
            var folderView=new ShelfBox{FolderView=true,Folder=folder};state.Boxes.Add(folderView);string fromView=FileItemOperations.Rename(store,state,folderView,upper,"从视图改名.xlsx");
            check(File.Exists(fromView) && map.Links.Contains(fromView),"folder-view file rename updates the real directory entry and shared references");
            string oldRef=map.Links.First(p=>FileActions.Same(p,fromView));rejected=false;
            using(var locked=new FileStream(store.FileName,FileMode.Open,FileAccess.Read,FileShare.Read))
            {try{FileItemOperations.Rename(store,state,folderView,fromView,"保存失败.xlsx");}catch(IOException){rejected=true;}}
            check(rejected && File.Exists(fromView) && !File.Exists(Path.Combine(folder,"保存失败.xlsx")) && map.Links.Contains(oldRef) && !File.Exists(FileItemOperations.Journal(store)),"a blocked configuration write rolls back the real rename and in-memory references");
            string lockedCase=Path.GetFileName(fromView).ToUpperInvariant();rejected=false;
            using(var locked=new FileStream(store.FileName,FileMode.Open,FileAccess.Read,FileShare.Read))
            {try{FileItemOperations.Rename(store,state,folderView,fromView,lockedCase);}catch(IOException){rejected=true;}}
            check(rejected && Directory.EnumerateFiles(folder).Any(p=>String.Equals(p,fromView,StringComparison.Ordinal)) && !Directory.EnumerateFileSystemEntries(folder).Any(p=>Path.GetFileName(p).StartsWith(".DeskShelf-rename-")),"case-only rename rollback restores the exact original spelling and removes its temporary entry");
            string created=FileItemOperations.CreateFolder(sync),createdAgain=FileItemOperations.CreateFolder(sync);
            File.WriteAllText(Path.Combine(folder,"新建文件夹 (3)"),"existing file");string createdAfterFile=FileItemOperations.CreateFolder(sync);
            check(Directory.Exists(created) && Path.GetFileName(createdAgain)=="新建文件夹 (2)" && Path.GetFileName(createdAfterFile)=="新建文件夹 (4)" && File.ReadAllText(Path.Combine(folder,"新建文件夹 (3)"))=="existing file","new folders receive distinct names without adopting existing directories or overwriting same-named files");
            map.Folder=folder;string mapFolder=FileItemOperations.CreateFolder(map);check(map.Links.Contains(mapFolder) && Directory.Exists(mapFolder) && File.Exists(fromView),"a folder created in mapping mode is stored locally and automatically added as a reference");
            string viewFolder=FileItemOperations.CreateFolder(folderView);check(Path.GetDirectoryName(viewFolder)==folder && Directory.Exists(viewFolder),"folder-view creation uses the selected directory directly");
            Recovery(root,check,false);Recovery(root,check,true);AmbiguousRecovery(root,check);
        }
        static void Recovery(string root,Action<bool,string> check,bool caseOnly)
        {
            string folder=Path.Combine(root,caseOnly ? "case-recovery" : "rename-recovery");Directory.CreateDirectory(folder);
            var store=new Store(Path.Combine(folder,"state"));string before=Path.Combine(folder,"before.txt"),after=Path.Combine(folder,caseOnly ? "BEFORE.TXT" : "after.txt");File.WriteAllText(before,"recover bytes");
            var box=new ShelfBox{Links=new List<string>{before},ManualOrder=new List<string>{before}};var state=new ShelfState{Boxes=new List<ShelfBox>{box}};store.Save(state);
            var intent=new FileRenameIntent{OldPath=before,NewPath=after,TemporaryPath=Path.Combine(folder,".DeskShelf-rename-qa"),Directory=false};FileItemOperations.WriteIntent(store,intent);
            FileActions.Move(before,caseOnly ? intent.TemporaryPath : after);var restored=store.Load();
            check(File.ReadAllText(after)=="recover bytes" && restored.Boxes.Single().Links.Single()==after && restored.Boxes.Single().ManualOrder.Single()==after && !File.Exists(FileItemOperations.Journal(store)),caseOnly ? "startup completes an interrupted case-only rename from its temporary entry" : "startup completes an interrupted file rename and repairs persisted references");
            FileItemOperations.WriteIntent(store,intent);restored=store.Load();check(restored.Boxes.Single().Links.Single()==after && !File.Exists(FileItemOperations.Journal(store)),"replaying a committed "+(caseOnly ? "case-only " : "")+"rename journal is idempotent");
        }
        static void AmbiguousRecovery(string root,Action<bool,string> check)
        {
            string folder=Path.Combine(root,"ambiguous-rename");Directory.CreateDirectory(folder);var store=new Store(Path.Combine(folder,"state"));var state=new ShelfState();store.Save(state);
            string before=Path.Combine(folder,"old.txt"),after=Path.Combine(folder,"new.txt");File.WriteAllText(before,"old");File.WriteAllText(after,"new");
            FileItemOperations.WriteIntent(store,new FileRenameIntent{OldPath=before,NewPath=after,TemporaryPath=Path.Combine(folder,".DeskShelf-rename-qa")});bool rejected=false;try{store.Load();}catch(IOException){rejected=true;}
            check(rejected && File.ReadAllText(before)=="old" && File.ReadAllText(after)=="new" && File.Exists(FileItemOperations.Journal(store)),"ambiguous rename recovery preserves both files and its journal for inspection");
        }
    }
}
