using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DeskShelf
{
    internal static class FileTransfers
    {
        internal static void CheckDropFolder(string path)
        {
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException("目标文件夹不可用。");
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("请打开目录链接，再把文件拖到实际文件夹。");
        }
        internal static void RebaseMove(ShelfState state,UndoEntry entry,bool reverse=false)
        {
            string before=reverse ? entry.Destination : entry.Source,after=reverse ? entry.Source : entry.Destination;
            foreach(var box in state.Boxes)if(box.ManagedFolder && !String.IsNullOrEmpty(box.Folder) && FileActions.Same(box.Folder,before))box.ManagedRoot=Path.GetDirectoryName(after);
            ManagedFolders.RebaseState(state,before,after,entry);
            if (!entry.RemovedMappingIndex.HasValue) return;
            var mapping = state.Boxes.FirstOrDefault(box => box.Id == entry.BoxId);
            if (mapping == null) return;
            if (reverse)
            {
                RestoreMappingPosition(mapping.Links, after, entry.RemovedMappingIndex.Value);
                if (entry.RemovedMappingOrderIndex.HasValue) RestoreMappingPosition(mapping.ManualOrder, after, entry.RemovedMappingOrderIndex.Value);
            }
            else
            {
                mapping.Links.RemoveAll(path => FileActions.Same(path, after));
                mapping.ManualOrder.RemoveAll(path => FileActions.Same(path, after));
            }
        }
        internal static void RememberMovedMapping(ShelfBox mapping, UndoEntry entry)
        {
            int index = mapping.Links.FindIndex(path => FileActions.Same(path, entry.Source));
            if (index < 0) return;
            entry.RemovedMappingIndex = index;
            int order = mapping.ManualOrder.FindIndex(path => FileActions.Same(path, entry.Source));
            if (order >= 0) entry.RemovedMappingOrderIndex = order;
        }
        static void RestoreMappingPosition(List<string> paths, string path, int index)
        {
            if (!paths.Any(existing => FileActions.Same(existing, path))) paths.Insert(Math.Max(0, Math.Min(paths.Count, index)), path);
        }
        internal static UndoEntry Copy(ShelfBox target,string source)
        {
            source=Path.GetFullPath(source);if(!FileActions.Exists(source))throw new FileNotFoundException("原文件不存在。",source);
            if(!target.UsesFolder || !Directory.Exists(target.Folder))throw new DirectoryNotFoundException("目标文件夹不可用。");
            bool directory=Directory.Exists(source);if(directory && (FileActions.Same(source,target.Folder) || FileActions.Inside(target.Folder,source)))throw new IOException("不能把文件夹复制到它自己或其子文件夹中。");
            if((File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)throw new IOException("链接项目请在资源管理器中复制。");
            string name=Path.GetFileName(source.TrimEnd('\\'));FileItemOperations.ValidateName(name);
            string temporary=Path.Combine(target.Folder,".DeskShelf-copy-"+Guid.NewGuid().ToString("N")),destination=FileActions.Unique(target.Folder,name);bool owned=false;
            try
            {
                if(directory)
                {
                    if(!FileItemOperations.CreateDirectory(temporary,IntPtr.Zero))throw new Win32Exception(Marshal.GetLastWin32Error());owned=true;
                    File.SetAttributes(temporary,FileAttributes.Hidden|FileAttributes.Directory);CopyDirectoryContents(source,temporary);
                }
                else
                {
                    using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
                    using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){owned=true;File.SetAttributes(temporary,FileAttributes.Hidden);input.CopyTo(output);output.Flush(true);}
                }
                if(directory)Directory.SetLastWriteTimeUtc(temporary,Directory.GetLastWriteTimeUtc(source));else File.SetLastWriteTimeUtc(temporary,File.GetLastWriteTimeUtc(source));
                File.SetAttributes(temporary,File.GetAttributes(source)&~FileAttributes.ReparsePoint);
                FileActions.Move(temporary,destination);owned=false;
                return new UndoEntry{BoxId=target.Id,Source=source,Destination=destination,Copy=true};
            }
            finally{if(owned)RemoveTemporary(temporary,target.Folder);}
        }
        static void CopyDirectoryContents(string source,string destination)
        {
            foreach(string child in Directory.EnumerateFileSystemEntries(source))
            {
                var attributes=File.GetAttributes(child);if((attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("文件夹含链接项目，请在资源管理器中复制。");
                string target=Path.Combine(destination,Path.GetFileName(child));
                if((attributes&FileAttributes.Directory)!=0){Directory.CreateDirectory(target);CopyDirectoryContents(child,target);Directory.SetLastWriteTimeUtc(target,Directory.GetLastWriteTimeUtc(child));}
                else File.Copy(child,target,false);
            }
        }
        static void RemoveTemporary(string path,string folder)
        {
            if(!FileActions.Same(Path.GetDirectoryName(path),folder) || !Path.GetFileName(path).StartsWith(".DeskShelf-copy-",StringComparison.Ordinal))throw new IOException("临时复制目录无效。");
            try{if(Directory.Exists(path)){foreach(string file in Directory.GetFiles(path,"*",SearchOption.AllDirectories))File.SetAttributes(file,FileAttributes.Normal);Directory.Delete(path,true);}else if(File.Exists(path)){File.SetAttributes(path,FileAttributes.Normal);File.Delete(path);}}catch{/* Retain failed temporary data rather than risking an original file. */}
        }
    }
}
