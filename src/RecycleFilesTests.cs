using System;
using System.IO;
using System.Linq;

namespace DeskShelf
{
    internal static class RecycleFilesTests
    {
        internal static void Run(string root,Action<bool,string> check)
        {
            string folder=Path.Combine(root,"recycle-source"),bin=Path.Combine(root,"recycle-test-bin");Directory.CreateDirectory(folder);Directory.CreateDirectory(bin);
            string a=Path.Combine(folder,"A.txt"),b=Path.Combine(folder,"B.txt"),c=Path.Combine(folder,"C.txt"),outside=Path.Combine(root,"outside-recycle.txt");
            foreach(string path in new[]{a,b,c,outside})File.WriteAllText(path,Path.GetFileName(path));
            string directory=Path.Combine(folder,"文件夹"),nested=Path.Combine(directory,"内部.txt");Directory.CreateDirectory(directory);File.WriteAllText(nested,"nested content");
            var box=new ShelfBox{Sync=true,Folder=folder};int calls=0;bool rejected=false;
            try{RecycleFiles.Run(new ShelfBox{Folder=folder},new[]{a},p=>calls++);}catch(InvalidOperationException){rejected=true;}
            check(rejected && calls==0 && File.Exists(a),"the recycling command cannot delete originals from mapping mode");
            var viewResult=RecycleFiles.Run(new ShelfBox{FolderView=true,Folder=folder},new[]{a},p=>calls++);
            check(viewResult.Completed.Count==1 && calls==1 && File.Exists(a),"folder-view mode shares the explicit file recycling command without changing drag-in behavior");calls=0;
            var result=RecycleFiles.Run(box,new[]{a,a.ToUpperInvariant(),b,Path.Combine(folder,"absent.txt"),outside,nested,folder},p=>{calls++;FileActions.Move(p,Path.Combine(bin,Path.GetFileName(p)));});
            check(result.Completed.Count==2 && calls==2 && result.Skipped==1 && result.Errors.Count==3,"a sync recycling batch deduplicates selection, skips missing entries and refuses root, nested or outside paths");
            check(File.Exists(outside) && File.Exists(nested) && Directory.Exists(folder) && File.ReadAllText(Path.Combine(bin,"A.txt"))=="A.txt" && File.ReadAllText(Path.Combine(bin,"B.txt"))=="B.txt","recycle policy tests retain contents and never touch files outside the explicitly selected sync entries");
            result=RecycleFiles.Run(box,new[]{directory},p=>FileActions.Move(p,Path.Combine(bin,Path.GetFileName(p))));
            check(result.Completed.Count==1 && !Directory.Exists(directory) && File.ReadAllText(Path.Combine(bin,"文件夹","内部.txt"))=="nested content","selecting a direct child directory processes the directory as one intact item");
            string busy=Path.Combine(folder,"busy.txt"),later=Path.Combine(folder,"later.txt");File.WriteAllText(busy,"keep busy");File.WriteAllText(later,"later");
            result=RecycleFiles.Run(box,new[]{busy,later},p=>{if(FileActions.Same(p,busy))throw new IOException("file is in use");FileActions.Move(p,Path.Combine(bin,Path.GetFileName(p)));});
            check(result.Completed.Count==1 && result.Errors.Count==1 && File.ReadAllText(busy)=="keep busy" && File.Exists(Path.Combine(bin,"later.txt")),"a failed file remains untouched while successful items are counted separately");
            calls=0;result=RecycleFiles.Run(box,new[]{busy,c},p=>{calls++;throw new OperationCanceledException();});
            check(result.Cancelled && result.Completed.Count==0 && calls==1 && File.Exists(busy) && File.Exists(c),"cancelling recycling stops the remaining selected items without deleting them");
            result=RecycleFiles.Run(box,new[]{folder+"\\bad\0name.txt",c},p=>FileActions.Move(p,Path.Combine(bin,Path.GetFileName(p))));
            check(result.Errors.Count==1 && result.Completed.Count==1 && File.Exists(Path.Combine(bin,"C.txt")),"a malformed selected path is reported without stopping subsequent valid entries");
            result=RecycleFiles.Run(box,new string[0],p=>{throw new Exception("must not run");});check(result.Completed.Count==0 && result.Errors.Count==0,"an empty selection cannot invoke a recycling backend");
            var sink=new RecycleProgressSink();check(sink.PreDeleteItem(0,null)<0 && sink.PermanentBlocked,"the Shell progress guard refuses operations that are not marked for recycling");
            sink=new RecycleProgressSink();check(sink.PreDeleteItem(0x80,null)==0 && !sink.PermanentBlocked && sink.Visited,"the Shell progress guard allows an explicitly recycled item");
            string probe=Path.Combine(folder,"queue-only.txt");File.WriteAllText(probe,"queue only, no shell deletion");
            check(NativeRecycle.ProbeQueue(probe) && File.ReadAllText(probe)=="queue only, no shell deletion","Windows recycle interop configures, advises and queues a QA item without performing any operation or opening UI");
        }
    }
}
