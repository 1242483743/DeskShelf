using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace DeskShelf
{
    internal static class StoreRecoveryTests
    {
        static ShelfState Read(string path)
        { using(var file=File.OpenRead(path))return (ShelfState)new DataContractJsonSerializer(typeof(ShelfState)).ReadObject(file); }
        internal static void Run(string root,Action<bool,string> check)
        {
            var store=new Store(Path.Combine(root,"recovery-data"));var state=store.Load();state.Boxes[0].Name="DQ112-NO104";state.Boxes[1].Name="临时文件";state.Boxes.Add(new ShelfBox{Name=""});state.Boxes.Add(new ShelfBox{Name="项目"});store.Save(state);
            check(File.ReadAllBytes(store.FileName).SequenceEqual(File.ReadAllBytes(store.FileName+".last-good")),"verified writes keep a complete latest-good checkpoint");
            string history=Path.Combine(store.Root,"history");int historyCount=Directory.GetFiles(history,"state-*.json").Length;
            for(int i=0;i<8;i++){state.Boxes[0].X=i;state.Boxes[0].Width=360+i;store.Save(state);}
            check(Directory.GetFiles(history,"state-*.json").Length==historyCount,"position-only saves do not flood structural recovery history");
            File.Delete(store.FileName);var recovering=new Store(store.Root);var recovered=recovering.Load();
            check(recovered.Boxes.Count==4 && recovered.Boxes[0].X==7 && recovering.RecoveryMessage!=null,"missing primary configuration recovers the latest four-pane checkpoint instead of creating defaults");recovering.Save(recovered);
            foreach(string path in new[]{store.FileName,store.FileName+".last-good",store.FileName+".bak"})File.WriteAllText(path,"invalid");
            var fromHistory=new Store(store.Root).Load();check(fromHistory.Boxes.Count==4 && fromHistory.Boxes[0].Name=="DQ112-NO104","structural history recovers pane names and identities if primary and rotating backups are damaged");
            var guarded=new Store(Path.Combine(root,"guarded-data"));var guardedState=guarded.Load();byte[] before=File.ReadAllBytes(guarded.FileName);guardedState.Boxes[0].Name="尚未提交的名称";bool rejected=false;
            using(var held=new FileStream(guarded.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){try{guarded.Save(guardedState);}catch(IOException){rejected=true;}}
            string pending=Directory.GetFiles(guarded.Root,"settings-unsaved-*.json").Single();
            check(rejected && File.ReadAllBytes(guarded.FileName).SequenceEqual(before) && Read(pending).Boxes[0].Name=="尚未提交的名称","a locked configuration leaves the previous file intact and preserves current panes in an independent recovery snapshot");
            guarded.Save(guardedState);check(new Store(guarded.Root).Load().Boxes[0].Name=="尚未提交的名称","saving retries successfully after the file lock is released");
            var first=new Store(guarded.Root);var firstState=first.Load();var second=new Store(guarded.Root);var secondState=second.Load();firstState.Boxes[0].Name="先保存的实例";first.Save(firstState);secondState.Boxes[0].Name="另一实例的未保存状态";rejected=false;try{second.Save(secondState);}catch(IOException){rejected=true;}
            check(rejected && new Store(guarded.Root).Load().Boxes[0].Name=="先保存的实例" && Directory.GetFiles(guarded.Root,"settings-unsaved-*.json").Any(path=>Read(path).Boxes[0].Name=="另一实例的未保存状态"),"a stale instance cannot overwrite another instance's newer configuration and retains its own snapshot");
            check(Store.CanonicalRoot(guarded.Root+Path.DirectorySeparatorChar)==Store.CanonicalRoot(guarded.Root),"data-directory trailing separators resolve to one canonical single-instance identity");
            var retained=new Store(Path.Combine(root,"retention-data"));var retainedState=retained.Load();for(int i=0;i<34;i++){retainedState.Boxes[0].Name="历史-"+i;retained.Save(retainedState);}
            check(Directory.GetFiles(Path.Combine(retained.Root,"history"),"state-*.json").Length==30,"recovery history retains the latest thirty structural changes");
            string locked=Path.Combine(root,"正在使用的文件.txt");File.WriteAllText(locked,"locked metadata fixture");using(var held=new FileStream(locked,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){check(!ShelfItem.FromPath(locked).Missing,"an existing locked file is not mislabeled as a missing mapping");}
            check(ShelfItem.FromPath(Path.Combine(root,"原件不存在.txt")).Missing,"a genuinely missing original still receives the missing-mapping status");
        }
    }
}
