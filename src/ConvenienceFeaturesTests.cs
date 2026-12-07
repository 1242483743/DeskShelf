using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeskShelf
{
    internal static class ConvenienceFeaturesTests
    {
        internal static void Run(string root,Action<bool,string> check)
        {
            Transfers(root,check);Relocate(root,check);Backups(root,check);
        }
        static void Transfers(string root,Action<bool,string> check)
        {
            string folder=Path.Combine(root,"clipboard-transfer");Directory.CreateDirectory(folder);string source=Path.Combine(folder,"source"),destination=Path.Combine(folder,"target");Directory.CreateDirectory(source);Directory.CreateDirectory(destination);
            string file=Path.Combine(source,"sample.txt");File.WriteAllText(file,"copied content");File.SetLastWriteTimeUtc(file,new DateTime(2020,1,2,3,4,5,DateTimeKind.Utc));
            var box=new ShelfBox{Sync=true,Folder=destination};var copy=FileTransfers.Copy(box,file);
            check(File.ReadAllText(file)=="copied content" && File.ReadAllText(copy.Destination)=="copied content" && copy.Copy && !copy.Mapping && File.GetLastWriteTimeUtc(copy.Destination)==File.GetLastWriteTimeUtc(file),"clipboard copy preserves the source, file contents and modification time and records a distinct copy undo entry");
            var again=FileTransfers.Copy(box,file);check(again.Destination!=copy.Destination && Path.GetFileName(again.Destination)=="sample (2).txt","repeated clipboard copies use collision suffixes without overwriting previous files");
            var same=FileTransfers.Copy(new ShelfBox{FolderView=true,Folder=source},file);check(Path.GetFileName(same.Destination)=="sample (2).txt" && File.Exists(file),"copy-paste inside the same folder creates a duplicate rather than moving its source");
            string directory=Path.Combine(source,"directory");Directory.CreateDirectory(Path.Combine(directory,"nested"));File.WriteAllText(Path.Combine(directory,"nested","child.txt"),"child contents");
            var directoryCopy=FileTransfers.Copy(box,directory);check(File.ReadAllText(Path.Combine(directoryCopy.Destination,"nested","child.txt"))=="child contents" && Directory.Exists(directory),"directory copy retains nested content and the original directory");
            check((File.GetAttributes(directoryCopy.Destination)&FileAttributes.Hidden)==0 && !Directory.GetFileSystemEntries(destination).Any(p=>Path.GetFileName(p).StartsWith(".DeskShelf-copy-")),"successful copies remove the private staging name and restore normal visibility");
            bool rejected=false;try{FileTransfers.Copy(new ShelfBox{Sync=true,Folder=Path.Combine(directory,"nested")},directory);}catch(IOException){rejected=true;}
            check(rejected && File.Exists(Path.Combine(directory,"nested","child.txt")),"directory paste refuses a destination inside the source subtree");
            string blocked=Path.Combine(directory,"nested","locked.txt");File.WriteAllText(blocked,"locked source");rejected=false;
            using(var held=new FileStream(blocked,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){try{FileTransfers.Copy(box,directory);}catch(IOException){rejected=true;}}
            check(rejected && File.ReadAllText(blocked)=="locked source" && !Directory.GetFileSystemEntries(destination).Any(p=>Path.GetFileName(p).StartsWith(".DeskShelf-copy-")) && !Directory.Exists(Path.Combine(destination,"directory (2)")),"a failed directory copy cleans only its private partial copy and leaves originals and prior copies intact");
            string bin=Path.Combine(folder,"simulated-recycle");Directory.CreateDirectory(bin);FileActions.Undo(new ShelfState(),copy,p=>FileActions.Move(p,Path.Combine(bin,Path.GetFileName(p))));
            check(!File.Exists(copy.Destination) && File.ReadAllText(file)=="copied content" && File.ReadAllText(Path.Combine(bin,"sample.txt"))=="copied content","undo-copy passes only the new destination to the recycling backend and preserves the source");
            var state=new ShelfState();var map=new ShelfBox{Links=new List<string>{file},ManualOrder=new List<string>{file}};state.Boxes.AddRange(new[]{box,map});
            var move=FileActions.Add(box,file,e=>state.Undo.Add(e));FileTransfers.RebaseMove(state,move);
            check(!File.Exists(file) && map.Links.Single()==move.Destination && move.Source==file && move.Destination!=file,"cut-paste repairs mapped references while keeping the original source in its own undo record");
            FileActions.Undo(state,move);FileTransfers.RebaseMove(state,move,true);check(File.Exists(file) && map.Links.Single()==file && map.ManualOrder.Single()==file,"undo cut-paste restores both the file location and mapped manual order");
            var managed=new ShelfBox{Sync=true,ManagedFolder=true,Folder=directory,ManagedRoot=source,Name="directory"};state.Boxes.Add(managed);move=FileActions.Add(box,directory,e=>state.Undo.Add(e));FileTransfers.RebaseMove(state,move);
            check(managed.Folder==move.Destination && managed.ManagedRoot==destination,"moving a collection root updates its automatic parent directory");FileActions.Undo(state,move);FileTransfers.RebaseMove(state,move,true);check(managed.Folder==directory && managed.ManagedRoot==source,"undoing a collection-root move restores its automatic parent directory");
        }
        static void Relocate(string root,Action<bool,string> check)
        {
            string folder=Path.Combine(root,"relocate-fixtures");Directory.CreateDirectory(folder);var store=new Store(Path.Combine(folder,"state"));
            string missing=Path.Combine(folder,"missing.txt"),replacement=Path.Combine(folder,"replacement.txt"),other=Path.Combine(folder,"other.txt");File.WriteAllText(replacement,"replacement original");File.WriteAllText(other,"other");
            var box=new ShelfBox{Sort="manual",Links=new List<string>{other,missing},ManualOrder=new List<string>{missing,other}};var state=new ShelfState{Boxes=new List<ShelfBox>{box},Undo=new List<UndoEntry>{new UndoEntry{Mapping=true,BoxId=box.Id,Source=missing,Destination=missing}}};store.Save(state);
            MappingReferences.Relocate(store,state,box,missing,replacement);
            check(box.Links.SequenceEqual(new[]{other,replacement}) && box.ManualOrder.SequenceEqual(new[]{replacement,other}) && box.Sort=="manual" && state.Undo[0].Source==replacement,"relocating a missing mapping retains link position, manual order and its mapping undo record");
            check(File.ReadAllText(replacement)=="replacement original" && !File.Exists(missing) && store.Load().Boxes.Single().ManualOrder[0]==replacement,"mapping relocation persists only references and never moves or renames the replacement original");
            bool rejected=false;try{MappingReferences.Relocate(store,state,box,replacement,other);}catch(IOException){rejected=true;}check(rejected && box.Links.Contains(replacement),"a still-accessible original cannot be silently redirected as a missing mapping");
            string missing2=Path.Combine(folder,"missing2");box.Links.Add(missing2);box.ManualOrder.Add(missing2);store.Save(state);rejected=false;
            using(var held=new FileStream(store.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){try{MappingReferences.Relocate(store,state,box,missing2,other);}catch(IOException){rejected=true;}}
            check(rejected && box.Links.Contains(missing2) && box.ManualOrder.Contains(missing2) && File.ReadAllText(other)=="other","a failed mapping-relocation save rolls back references and order without modifying any original file");
        }
        static void Backups(string root,Action<bool,string> check)
        {
            var store=new Store(Path.Combine(root,"manual-backup-state"));string original=Path.Combine(root,"backup-original.txt");File.WriteAllText(original,"keep original bytes");
            var box=new ShelfBox{Name="原窗格",Links=new List<string>{original},ManualOrder=new List<string>{original},HasPlacement=true,X=210,Y=120,Width=420,Height=480,Locked=true};
            var state=new ShelfState{Boxes=new List<ShelfBox>{box}};store.Save(state);string backup=ConfigurationBackups.Create(store,state);byte[] archived=File.ReadAllBytes(backup);string second=ConfigurationBackups.Create(store,state);
            check(backup!=second && File.ReadAllBytes(backup).SequenceEqual(archived) && ConfigurationBackups.List(store).Count>=3,"manual backups use unique names and coexist with readable automatic recovery points without overwriting earlier backups");
            box.Name="现在的名字";box.X=30;box.Width=300;box.Locked=false;state.Undo.Add(new UndoEntry{Mapping=true,BoxId=box.Id,Source=original,Destination=original});state.Boxes.Add(new ShelfBox{Name="新增窗格"});store.Save(state);
            string safety;var layout=ConfigurationBackups.Restore(store,state,backup,true,out safety);
            check(layout.Boxes.Count==2 && layout.Boxes[0].Name=="现在的名字" && layout.Boxes[0].Links.Single()==original && layout.Boxes[0].X==210 && layout.Boxes[0].Width==420 && layout.Boxes[0].Locked && layout.Undo.Count==1,"layout-only restore matches pane identities and restores geometry and lock state while preserving current names, references and undo");
            check(File.Exists(safety) && ConfigurationBackups.Read(store,safety).Boxes.Count==2 && ConfigurationBackups.Read(store,safety).Boxes[0].X==30,"restoring layout creates a full safety backup of the exact previous configuration first");
            var full=ConfigurationBackups.Restore(store,layout,backup,false,out safety);
            check(full.Boxes.Count==1 && full.Boxes[0].Name=="原窗格" && full.Undo.Count==0 && File.ReadAllText(original)=="keep original bytes","full configuration restore replaces pane metadata, clears stale undo and leaves all real files untouched");
            string invalid=Path.Combine(store.Root,"invalid.json");File.WriteAllText(invalid,"not json");byte[] current=File.ReadAllBytes(store.FileName);bool rejected=false;try{ConfigurationBackups.Restore(store,full,invalid,false,out safety);}catch{rejected=true;}
            check(rejected && File.ReadAllBytes(store.FileName).SequenceEqual(current),"invalid imported configuration cannot overwrite the current state");
            var unrelated=new ShelfState{Boxes=new List<ShelfBox>{new ShelfBox{Name="无关窗格"}}};string unrelatedBackup=ConfigurationBackups.Create(store,unrelated);rejected=false;try{ConfigurationBackups.Restore(store,full,unrelatedBackup,true,out safety);}catch(IOException){rejected=true;}
            check(rejected && File.ReadAllBytes(store.FileName).SequenceEqual(current),"layout restore rejects a backup with no matching pane identities");
            full.Boxes[0].Name="当前未保存状态";rejected=false;int before=Directory.GetFiles(Path.Combine(store.Root,"backups")).Length;
            using(var held=new FileStream(store.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){try{ConfigurationBackups.Restore(store,full,backup,false,out safety);}catch(IOException){rejected=true;}}
            check(rejected && full.Boxes[0].Name=="当前未保存状态" && File.ReadAllBytes(store.FileName).SequenceEqual(current) && Directory.GetFiles(Path.Combine(store.Root,"backups")).Length==before+1,"a blocked restore keeps the live state and previous configuration intact and retains the safety backup");
            var selected=ConfigurationBackups.Read(store,store.FileName+".last-good");File.WriteAllBytes(store.FileName+".last-good",ConfigurationBackups.Bytes(unrelated));
            var frozen=ConfigurationBackups.Restore(store,full,selected,false,out safety);check(frozen.Boxes.Single().Id==box.Id && frozen.Boxes.Single().Name=="原窗格","restore uses the selected preview snapshot even if an automatic backup path changes while confirmation is open");
        }
    }
}
