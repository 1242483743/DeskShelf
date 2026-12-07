using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace DeskShelf
{
    [DataContract] internal sealed class FileRenameIntent
    {
        [DataMember] internal string OldPath, NewPath, TemporaryPath;
        [DataMember] internal bool Directory;
    }
    internal static class FileItemOperations
    {
        internal static string ValidateName(string name)
        {
            if(String.IsNullOrWhiteSpace(name) || name=="." || name=="..")throw new IOException("请输入文件或文件夹名称。");
            if(name.Length>255 || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.EndsWith(".") || name.EndsWith(" "))throw new IOException("名称不能包含 \\ / : * ? \" < > |，也不能以空格或句点结尾。");
            string stem=name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if(new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9","COM¹","COM²","COM³","LPT¹","LPT²","LPT³"}.Contains(stem))throw new IOException("此名称是 Windows 保留名称，请换一个。");
            return name;
        }
        internal static string ValidateSource(ShelfBox box,string path)
        {
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar),parent=Path.GetDirectoryName(full);
            if(parent==null || (box.UsesFolder ? String.IsNullOrEmpty(box.Folder) || !FileActions.Same(parent,box.Folder) : !box.Links.Any(p=>FileActions.Same(p,full))))throw new IOException("只能重命名当前收纳窗中的项目。");
            if(!FileActions.Exists(full))throw new FileNotFoundException("原文件或文件夹不存在。",full);
            if((File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new IOException("链接项目请在资源管理器中重命名。");
            // Stored mappings may use different casing; journal the actual on-disk spelling.
            return Directory.EnumerateFileSystemEntries(parent,Path.GetFileName(full)).FirstOrDefault(p=>String.Equals(Path.GetFileName(p),Path.GetFileName(full),StringComparison.OrdinalIgnoreCase)) ?? full;
        }
        internal static string Journal(Store store){return Path.Combine(store.Root,"file-rename.pending.json");}
        internal static void WriteIntent(Store store,FileRenameIntent intent)
        {
            string path=Journal(store);if(File.Exists(path))throw new IOException("上次文件改名尚未恢复，请重启软件后再试。");
            using(var stream=new FileStream(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None)){new DataContractJsonSerializer(typeof(FileRenameIntent)).WriteObject(stream,intent);stream.Flush(true);}
            File.Move(path+".tmp",path);
        }
        static void ApplyPaths(ShelfState state,string before,string after)
        {
            // Keep automatically named collection roots consistent with their pane title.
            foreach(var box in state.Boxes)if(box.ManagedFolder && !box.FolderView && !String.IsNullOrEmpty(box.Folder) && FileActions.Same(box.Folder,before))box.Name=Path.GetFileName(after);
            ManagedFolders.RebaseState(state,before,after);
        }
        static void Cleanup(Store store){try{File.Delete(Journal(store));}catch{/* A committed intent is safe to replay on the next start. */}}
        internal static string Rename(Store store,ShelfState state,ShelfBox box,string path,string name)
        {
            ValidateName(name);string before=ValidateSource(box,path),after=Path.Combine(Path.GetDirectoryName(before),name);
            if(String.Equals(before,after,StringComparison.Ordinal))return before;
            bool caseOnly=FileActions.Same(before,after);
            if(!caseOnly && FileActions.Exists(after))throw new IOException("已有同名文件或文件夹，未覆盖："+name);
            var intent=new FileRenameIntent{OldPath=before,NewPath=after,Directory=Directory.Exists(before),TemporaryPath=Path.Combine(Path.GetDirectoryName(before),".DeskShelf-rename-"+Guid.NewGuid().ToString("N"))};
            var snapshots=state.Boxes.ToDictionary(b=>b,b=>b.Copy());
            var undo=state.Undo.Select(e=>e.Snapshot()).ToList();
            WriteIntent(store,intent);string onDisk=before;
            try
            {
                if(caseOnly){FileActions.Move(before,intent.TemporaryPath);onDisk=intent.TemporaryPath;}
                FileActions.Move(onDisk,after);onDisk=after;
                ApplyPaths(state,before,after);store.Save(state);
            }
            catch(Exception error)
            {
                if(!String.Equals(onDisk,before,StringComparison.Ordinal))
                {
                    try
                    {
                        if(caseOnly && String.Equals(onDisk,after,StringComparison.Ordinal)){FileActions.Move(after,intent.TemporaryPath);onDisk=intent.TemporaryPath;}
                        FileActions.Move(onDisk,before);
                    }
                    catch{throw new IOException("文件已改名，恢复记录已保留。请重启软件完成恢复。",error);}
                }
                foreach(var entry in snapshots){var target=entry.Key;var old=entry.Value;target.Name=old.Name;target.Folder=old.Folder;target.ManagedRoot=old.ManagedRoot;target.Links=old.Links;target.ManualOrder=old.ManualOrder;}
                state.Undo=undo;
                // Also retain the rolled-back state if persistence is temporarily blocked.
                try{store.Save(state);}catch{}
                Cleanup(store);throw;
            }
            Cleanup(store);return after;
        }
        static bool ExactExists(string path)
        {
            string parent=Path.GetDirectoryName(path);
            return Directory.Exists(parent) && Directory.EnumerateFileSystemEntries(parent).Any(p=>String.Equals(Path.GetFileName(p),Path.GetFileName(path),StringComparison.Ordinal));
        }
        internal static void Recover(Store store,ShelfState state)
        {
            string journal=Journal(store);if(!File.Exists(journal))return;FileRenameIntent intent;
            using(var stream=File.OpenRead(journal))intent=(FileRenameIntent)new DataContractJsonSerializer(typeof(FileRenameIntent)).ReadObject(stream);
            if(intent==null || String.IsNullOrWhiteSpace(intent.OldPath) || String.IsNullOrWhiteSpace(intent.NewPath) || String.IsNullOrWhiteSpace(intent.TemporaryPath))throw new IOException("文件改名恢复记录无效，请保留数据目录检查。");
            string parent=Path.GetDirectoryName(intent.OldPath);
            if(parent==null || !FileActions.Same(parent,Path.GetDirectoryName(intent.NewPath)) || !FileActions.Same(parent,Path.GetDirectoryName(intent.TemporaryPath)) || !Path.GetFileName(intent.TemporaryPath).StartsWith(".DeskShelf-rename-",StringComparison.Ordinal))throw new IOException("文件改名恢复路径无效，请保留数据目录检查。");
            ValidateName(Path.GetFileName(intent.NewPath));
            bool before=ExactExists(intent.OldPath),after=ExactExists(intent.NewPath),temporary=FileActions.Exists(intent.TemporaryPath);
            if(before && !after && !temporary){Cleanup(store);return;}
            if(!before && !after && temporary){FileActions.Move(intent.TemporaryPath,intent.NewPath);after=true;temporary=false;}
            if(!before && after && !temporary)
            {
                if(Directory.Exists(intent.NewPath)!=intent.Directory)throw new IOException("改名后的项目类型不符，请保留恢复记录检查。");
                ApplyPaths(state,intent.OldPath,intent.NewPath);store.Save(state);Cleanup(store);store.RecoveryMessage="已恢复中断的文件重命名。";return;
            }
            throw new IOException("文件改名暂未能自动恢复，请保留 "+journal+" 并检查原文件与新文件。");
        }
        [DllImport("kernel32.dll",EntryPoint="CreateDirectoryW",CharSet=CharSet.Unicode,SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool CreateDirectory(string path,IntPtr security);
        internal static string CreateFolder(ShelfBox box)
        {
            if(String.IsNullOrWhiteSpace(box.Folder) || !Directory.Exists(box.Folder))throw new DirectoryNotFoundException("收纳目录不可用，请先重新选择存放位置。");
            for(int i=1;i<=10000;i++)
            {
                string path=Path.Combine(box.Folder,i==1 ? "新建文件夹" : "新建文件夹 ("+i+")");
                if(CreateDirectory(path,IntPtr.Zero)){if(!box.UsesFolder)box.Links.Add(path);return path;}
                int error=Marshal.GetLastWin32Error();if(error!=80 && error!=183)throw new Win32Exception(error);
            }
            throw new IOException("同名文件夹太多，请清理后再创建。");
        }
    }
}
