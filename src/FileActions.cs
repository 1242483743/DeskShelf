using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualBasic.FileIO;

namespace DeskShelf
{
    public static class FileActions
    {
        public static string Normalize(string path) { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar); }
        public static bool Same(string a, string b) { return String.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase); }
        public static bool Inside(string child, string parent) { return Normalize(child).StartsWith(Normalize(parent) + "\\", StringComparison.OrdinalIgnoreCase); }
        public static bool Exists(string path) { return File.Exists(path) || Directory.Exists(path); }
        public static string Unique(string folder, string name)
        {
            string candidate = Path.Combine(folder, name);
            string ext = Path.GetExtension(name), stem = Path.GetFileNameWithoutExtension(name);
            for (int i = 2; Exists(candidate); i++) candidate = Path.Combine(folder, stem + " (" + i + ")" + ext);
            return candidate;
        }
        public static UndoEntry Add(ShelfBox box, string input, Action<UndoEntry> beforeMove)
        {
            if (box.FolderView) throw new IOException("文件夹收纳直接显示原目录，请在原文件夹中添加文件。");
            string source = Path.GetFullPath(input);
            if (!Exists(source)) throw new FileNotFoundException("原文件不存在", source);
            if (!box.Sync)
            {
                if (box.Links.Any(x => Same(x, source))) return null;
                box.Links.Add(source);
                return new UndoEntry { BoxId = box.Id, Source = source, Destination = source, Mapping = true };
            }
            string folder = Path.GetFullPath(box.Folder);
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("收纳文件夹不存在，请先在收纳盒设置中重新选择。");
            if (Same(source, folder) || (Directory.Exists(source) && Inside(folder, source))) throw new IOException("不能把文件夹移动到它自己或其子文件夹内。");
            if (Same(Path.GetDirectoryName(source), folder)) return null;
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) throw new IOException("符号链接或目录链接请放入映射盒，避免移动链接目标。");
            string destination = Unique(folder, Path.GetFileName(source.TrimEnd('\\')));
            var entry = new UndoEntry { BoxId = box.Id, Source = source, Destination = destination };
            // Persist intent before invoking the OS move; it can be recovered after interruption.
            beforeMove(entry);
            Move(source, destination);
            return entry;
        }
        public static void Move(string source, string destination)
        {
            if (Exists(destination)) throw new IOException("目标已存在，未覆盖：" + destination);
            string parent = Path.GetDirectoryName(destination);
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("目标父文件夹不存在：" + parent);
            if (Directory.Exists(source))
            {
                if (String.Equals(Path.GetPathRoot(source), Path.GetPathRoot(destination), StringComparison.OrdinalIgnoreCase)) Directory.Move(source, destination);
                else { RejectNestedLinks(source); FileSystem.MoveDirectory(source, destination, UIOption.AllDialogs, UICancelOption.ThrowException); }
            }
            else
            {
                if (String.Equals(Path.GetPathRoot(source), Path.GetPathRoot(destination), StringComparison.OrdinalIgnoreCase)) File.Move(source, destination);
                else FileSystem.MoveFile(source, destination, UIOption.AllDialogs, UICancelOption.ThrowException);
            }
        }
        private static void RejectNestedLinks(string directory)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("跨盘文件夹含符号链接或目录链接，请使用映射收纳盒：" + path);
                if ((attributes & FileAttributes.Directory) != 0) RejectNestedLinks(path);
            }
        }
        public static bool Undo(ShelfState state, UndoEntry e)
        {return Undo(state,e,RecycleFiles.SendOne);}
        internal static bool Undo(ShelfState state,UndoEntry e,Action<string> recycleCopy)
        {
            if (e.Copy && Exists(e.Destination)) recycleCopy(e.Destination);
            if (e.Mapping)
            {
                var box = state.Boxes.FirstOrDefault(b => b.Id == e.BoxId);
                if (box != null) box.Links.RemoveAll(x => Same(x, e.Copy ? e.Destination : e.Source));
                return true;
            }
            if (e.Copy) return true;
            if (Exists(e.Source))
            {
                if (!Exists(e.Destination)) return true; // Move was never executed or already undone.
                throw new IOException("原位置已有同名项目，未覆盖：" + e.Source);
            }
            if (!Exists(e.Destination)) throw new FileNotFoundException("移动后的文件已不在收纳盒内：" + e.Destination);
            Move(e.Destination, e.Source); return true;
        }
        public static List<ShelfItem> List(ShelfBox box, int iconPixels = 96)
        {
            IEnumerable<string> paths;
            if (box.UsesFolder)
            {
                if (!Directory.Exists(box.Folder)) throw new DirectoryNotFoundException("文件夹不可用 · 请重新选择位置");
                paths = FolderPaths(box);
            }
            else paths = box.Links;
            var items = paths.Take(2001).Select(path => ShelfItem.FromPath(path, iconPixels)).ToList();
            return IconOrdering.Sort(box, items);
        }
        internal static IEnumerable<string> FolderPaths(ShelfBox box)
        {
            return Directory.EnumerateFileSystemEntries(box.Folder).Where(IsVisible);
        }
        internal static bool IsVisible(string path)
        {
            try { return (File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.System)) == 0; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
    }
}
