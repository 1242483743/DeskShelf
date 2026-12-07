using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace DeskShelf
{
    [DataContract] internal sealed class FolderRenameIntent
    {
        [DataMember] internal string OldPath, NewPath, Root;
        [DataMember] internal ShelfBox Desired;
    }
    internal static class ManagedFolders
    {
        internal static string FolderName(string name, string id)
        {
            string value = (name ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            value = value.TrimEnd(' ', '.');
            if (value.Length == 0) return "收纳窗-" + id.Substring(0, Math.Min(8, id.Length));
            string stem = value.Split('.')[0].ToUpperInvariant();
            if (new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(stem)) value = "_" + value;
            return value;
        }
        static void Child(string path, string root)
        {
            if (String.IsNullOrWhiteSpace(root) || !FileActions.Same(Path.GetDirectoryName(Path.GetFullPath(path)), root)) throw new IOException("自动收纳目录无效，未移动任何文件。");
        }
        internal static string Preview(string name, string id, string root, string ownPath)
        {
            string stem = FolderName(name, id), path = Path.Combine(Path.GetFullPath(root), stem);
            for (int i = 2; FileActions.Exists(path) && (String.IsNullOrEmpty(ownPath) || !FileActions.Same(path, ownPath)); i++) path = Path.Combine(root, stem + " (" + i + ")");
            Child(path, root); return Path.GetFullPath(path);
        }
        internal static ShelfBox Prepare(ShelfBox original, ShelfBox draft, bool automatic, string customPath, string root, ShelfState state,bool repairName=false)
        {
            draft.Name = (draft.Name ?? "").Trim(); if (draft.Name.Length > 40) throw new IOException("名称最多 40 个字符。");
            if (draft.FolderView) { automatic = false; draft.Sync = false; }
            if (automatic)
            {
                draft.UserSelectedFolder=false;
                draft.ManagedRoot = Path.GetFullPath(original != null && original.ManagedFolder && !String.IsNullOrEmpty(original.ManagedRoot) ? original.ManagedRoot : root);
                string own = original != null && original.ManagedFolder ? original.Folder : null;
                draft.Folder = original != null && original.ManagedFolder && draft.Name == original.Name && !repairName ? original.Folder : Preview(draft.Name, draft.Id, draft.ManagedRoot, own); draft.ManagedFolder = true;
            }
            else
            {
                if (String.IsNullOrWhiteSpace(customPath)) throw new IOException(draft.FolderView ? "请选择要显示的文件夹。" : "请选择实际存放文件的文件夹，或使用自动存放。");
                draft.Folder = Path.GetFullPath(customPath.Trim()); draft.ManagedFolder = false; draft.ManagedRoot = "";draft.UserSelectedFolder=true;
                if (!Directory.Exists(draft.Folder) || (!draft.FolderView && FileActions.Same(draft.Folder, Path.GetPathRoot(draft.Folder)))) throw new IOException("请选择已有的具体文件夹。");
            }
            if (draft.Sync && state.Boxes.Any(b => b.Id != draft.Id && b.Sync && !String.IsNullOrEmpty(b.Folder) && FileActions.Same(b.Folder, draft.Folder))) throw new IOException("这个文件夹已经在另一个同步收纳窗中。");
            if (original != null && original.UsesFolder && !draft.UsesFolder && Directory.Exists(original.Folder))
                foreach (string path in FileActions.FolderPaths(original)) if (!draft.Links.Any(p => FileActions.Same(p, path))) draft.Links.Add(path);
            return draft;
        }
        static string Rebase(string path, string oldPath, string newPath)
        {
            if (String.IsNullOrEmpty(path)) return path;
            if (FileActions.Same(path, oldPath)) return newPath;
            return FileActions.Inside(path, oldPath) ? newPath + Path.GetFullPath(path).Substring(FileActions.Normalize(oldPath).Length) : path;
        }
        internal static int UpgradeLegacyOwnedFolders(ShelfState state,string dataRoot,string automaticRoot)
        {
            int changed=0;string[] roots={Path.Combine(Path.GetFullPath(dataRoot),"收纳文件"),Path.GetFullPath(automaticRoot)};
            foreach(var box in state.Boxes)
            {
                if(box.ManagedFolder || box.UserSelectedFolder || box.FolderView || !box.Sync || String.IsNullOrEmpty(box.Folder))continue;
                string path=Path.GetFullPath(box.Folder),parent=Path.GetDirectoryName(path),name=Path.GetFileName(path);
                bool known=name=="收件箱" || name=="常用" || name=="收纳窗-"+box.Id.Substring(0,Math.Min(8,box.Id.Length));
                if(!known || parent==null || !roots.Any(root=>FileActions.Same(root,parent)))continue;
                if(Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                box.ManagedFolder=true;box.ManagedRoot=parent;changed++;
            }
            return changed;
        }
        internal static string RepairOwnedFolderNames(Store store,ShelfState state)
        {
            var errors=new List<string>();
            foreach(var box in state.Boxes.ToArray())
            {
                if(!box.ManagedFolder || box.FolderView || String.IsNullOrWhiteSpace(box.Name) || !Directory.Exists(box.Folder))continue;
                string expected=FolderName(box.Name,box.Id),actual=Path.GetFileName(box.Folder);
                if(String.Equals(actual,expected,StringComparison.OrdinalIgnoreCase) || System.Text.RegularExpressions.Regex.IsMatch(actual,"^"+System.Text.RegularExpressions.Regex.Escape(expected)+@" \((?:[2-9]|[1-9][0-9]+)\)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
                if(state.Boxes.Any(other=>other.Id!=box.Id && other.ManagedFolder && !other.FolderView && FileActions.Same(other.Folder,box.Folder))){errors.Add("“"+box.DisplayName+"”与其他窗格共用目录，已保留原位置。");continue;}
                try{var draft=Prepare(box,box.Copy(),true,box.Folder,box.ManagedRoot,state,true);Commit(store,state,box,draft);}
                catch(Exception error){errors.Add("“"+box.DisplayName+"”的收纳目录暂未改名，已保留原位置："+error.Message);}
            }
            return errors.Count==0 ? null : String.Join("\n",errors);
        }
        internal static void RebaseState(ShelfState state, string oldPath, string newPath,UndoEntry excluded=null)
        {
            foreach (var box in state.Boxes) { box.Folder = Rebase(box.Folder, oldPath, newPath); box.ManagedRoot = Rebase(box.ManagedRoot, oldPath, newPath); box.Links = box.Links.Select(p => Rebase(p, oldPath, newPath)).ToList(); box.ManualOrder = (box.ManualOrder ?? new List<string>()).Select(p => Rebase(p, oldPath, newPath)).ToList(); }
            foreach (var entry in state.Undo) { if(entry==excluded)continue;entry.Source = Rebase(entry.Source, oldPath, newPath); entry.Destination = Rebase(entry.Destination, oldPath, newPath); }
        }
        static void Metadata(ShelfBox target, ShelfBox source)
        {
            target.Name = source.Name; target.Sync = source.Sync; target.FolderView = source.FolderView; target.Folder = source.Folder; target.Color = source.Color; target.CustomColor = source.CustomColor; target.ManagedFolder = source.ManagedFolder;target.UserSelectedFolder=source.UserSelectedFolder;target.ManagedRoot = source.ManagedRoot; target.Links = new List<string>(source.Links); target.ManualOrder = new List<string>(source.ManualOrder ?? new List<string>());
        }
        static string Journal(Store store) { return Path.Combine(store.Root, "folder-rename.pending.json"); }
        static void WriteIntent(Store store, FolderRenameIntent intent)
        {
            string path = Journal(store); if (File.Exists(path)) throw new IOException("上次目录改名尚未恢复，请重启软件后再试。");
            using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None)) { new DataContractJsonSerializer(typeof(FolderRenameIntent)).WriteObject(stream, intent); stream.Flush(true); }
            File.Move(path + ".tmp", path);
        }
        internal static ShelfBox Commit(Store store, ShelfState state, ShelfBox original, ShelfBox draft)
        {
            if (draft.ManagedFolder) { Child(draft.Folder, draft.ManagedRoot); Directory.CreateDirectory(draft.ManagedRoot); }
            bool rename = original != null && original.ManagedFolder && draft.ManagedFolder && FileActions.Same(original.ManagedRoot, draft.ManagedRoot) && !FileActions.Same(original.Folder, draft.Folder) && Directory.Exists(original.Folder);
            if (draft.ManagedFolder && !rename && FileActions.Exists(draft.Folder) && (original == null || !original.ManagedFolder || !FileActions.Same(original.Folder, draft.Folder))) throw new IOException("目标文件夹已存在，请重新确认名称后再试。");
            var snapshots = state.Boxes.ToDictionary(b => b, b => b.Copy()); var undo = state.Undo.Select(e => e.Snapshot()).ToList();
            string oldPath = rename ? original.Folder : null; bool moved = false; var target = original ?? draft;
            try
            {
                if (rename)
                {
                    Child(oldPath, original.ManagedRoot); if ((File.GetAttributes(oldPath) & FileAttributes.ReparsePoint) != 0) throw new IOException("自动收纳目录变成了链接，未更改目录名称。");
                    WriteIntent(store, new FolderRenameIntent { OldPath = oldPath, NewPath = draft.Folder, Root = draft.ManagedRoot, Desired = draft.Copy() }); Directory.Move(oldPath, draft.Folder); moved = true;
                }
                else if (draft.ManagedFolder) Directory.CreateDirectory(draft.Folder);
                if (original == null) state.Boxes.Add(draft); else Metadata(original, draft);
                if (rename) RebaseState(state, oldPath, draft.Folder);
                store.Save(state); if (rename) File.Delete(Journal(store)); return target;
            }
            catch
            {
                if (moved)
                {
                    try { Directory.Move(draft.Folder, oldPath); }
                    catch { throw new IOException("目录已改名，配置将在下次启动时恢复。请保留软件数据目录后重启。"); }
                }
                if (original == null) state.Boxes.Remove(draft); foreach (var snapshot in snapshots) Metadata(snapshot.Key, snapshot.Value); state.Undo = undo;
                if (File.Exists(Journal(store))) { try { store.Save(state); File.Delete(Journal(store)); } catch { } }
                throw;
            }
        }
        internal static void Recover(Store store, ShelfState state)
        {
            string path = Journal(store); if (!File.Exists(path)) return; FolderRenameIntent intent;
            using (var stream = File.OpenRead(path)) intent = (FolderRenameIntent)new DataContractJsonSerializer(typeof(FolderRenameIntent)).ReadObject(stream);
            if (intent.Desired == null || !intent.Desired.ManagedFolder || !FileActions.Same(intent.Desired.Folder, intent.NewPath) || !FileActions.Same(intent.Desired.ManagedRoot, intent.Root)) throw new IOException("目录改名恢复记录无效，请保留数据目录检查。");
            Child(intent.OldPath, intent.Root); Child(intent.NewPath, intent.Root);
            bool before = Directory.Exists(intent.OldPath), after = Directory.Exists(intent.NewPath);
            if (before && !after) { File.Delete(path); return; }
            if (!before && after)
            {
                var box = state.Boxes.FirstOrDefault(b => b.Id == intent.Desired.Id); if (box == null) throw new IOException("目录改名记录对应的收纳窗不存在，请保留数据目录检查。");
                Metadata(box, intent.Desired); RebaseState(state, intent.OldPath, intent.NewPath); store.Save(state); File.Delete(path); store.RecoveryMessage = "已恢复中断的收纳文件夹改名。"; return;
            }
            throw new IOException("收纳目录改名未能自动恢复，请保留 " + path + " 并检查原目录与新目录。");
        }
    }
}
