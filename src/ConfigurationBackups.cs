using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace DeskShelf
{
    internal sealed class ConfigurationBackup
    {
        internal string Path,Kind;
        internal DateTime Time;
        internal ShelfState State;
        public override string ToString(){return Time.ToString("yy-MM-dd HH:mm")+" · "+Kind+" · "+State.Boxes.Count+"窗";}
    }
    internal static class ConfigurationBackups
    {
        internal static byte[] Bytes(ShelfState state)
        {using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(ShelfState)).WriteObject(stream,state);return stream.ToArray();}}
        internal static ShelfState Read(Store store,string path)
        {
            var info=new FileInfo(path);if(info.Length>32*1024*1024)throw new InvalidDataException("配置文件过大，无法导入。");
            var state=store.ReadBytes(File.ReadAllBytes(path));
            if(state.Boxes.GroupBy(b=>b.Id,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))throw new InvalidDataException("备份含重复窗格标识，无法恢复。");
            return state;
        }
        internal static string Create(Store store,ShelfState state,string prefix="manual")
        {
            string folder=System.IO.Path.Combine(store.Root,"backups");Directory.CreateDirectory(folder);
            string path=System.IO.Path.Combine(folder,prefix+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json");
            byte[] bytes=Bytes(state);using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){stream.Write(bytes,0,bytes.Length);stream.Flush(true);}Read(store,path);return path;
        }
        internal static List<ConfigurationBackup> List(Store store)
        {
            var candidates=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);candidates[store.FileName+".last-good"]="最新可用副本";candidates[store.FileName+".bak"]="上次保存";
            foreach(string folder in new[]{"history","backups"})
            {string path=System.IO.Path.Combine(store.Root,folder);if(Directory.Exists(path))foreach(string file in Directory.EnumerateFiles(path,"*.json"))candidates[file]=folder=="history" ? "自动备份" : System.IO.Path.GetFileName(file).StartsWith("before-restore-") ? "恢复前备份" : "手动备份";}
            foreach(string file in Directory.EnumerateFiles(store.Root,"settings-unsaved-*.json"))candidates[file]="未保存快照";
            var result=new List<ConfigurationBackup>();foreach(var entry in candidates)
            {try{result.Add(new ConfigurationBackup{Path=entry.Key,Kind=entry.Value,Time=File.GetLastWriteTime(entry.Key),State=Read(store,entry.Key)});}catch{/* Invalid backups stay on disk and are excluded from selectable recovery points. */}}
            return result.OrderByDescending(x=>x.Time).ToList();
        }
        internal static ShelfState Plan(Store store,ShelfState current,ShelfState snapshot,bool layoutOnly)
        {
            var restored=store.ReadBytes(Bytes(layoutOnly ? current : snapshot));
            if(layoutOnly)
            {
                foreach(var box in restored.Boxes)
                {
                    var source=snapshot.Boxes.FirstOrDefault(b=>b.Id==box.Id);if(source==null)continue;
                    box.X=source.X;box.Y=source.Y;box.Width=source.Width;box.Height=source.Height;box.HasPlacement=source.HasPlacement;box.Collapsed=source.Collapsed;box.Desktop=source.Desktop;box.Locked=source.Locked;
                    box.LastMonitorDevice=source.LastMonitorDevice;box.PreferredMonitorDevice=source.PreferredMonitorDevice;box.Placements=source.Copy().Placements;
                }
            }
            else restored.Undo.Clear();
            return restored;
        }
        internal static ShelfState Restore(Store store,ShelfState current,string path,bool layoutOnly,out string safetyBackup)
        {return Restore(store,current,Read(store,path),layoutOnly,out safetyBackup);}
        internal static ShelfState Restore(Store store,ShelfState current,ShelfState snapshot,bool layoutOnly,out string safetyBackup)
        {
            if(File.Exists(FileItemOperations.Journal(store)) || File.Exists(System.IO.Path.Combine(store.Root,"folder-rename.pending.json")))throw new IOException("有待恢复的文件改名记录，请先重启软件完成恢复。");
            if(layoutOnly && !current.Boxes.Any(b=>snapshot.Boxes.Any(s=>s.Id==b.Id)))throw new IOException("此备份没有与当前窗格对应的布局，请选择其他备份或恢复全部配置。");
            var restored=Plan(store,current,snapshot,layoutOnly);safetyBackup=Create(store,current,"before-restore");store.Save(restored);return restored;
        }
    }
}
