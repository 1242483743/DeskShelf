using System;
using System.IO;
using System.Linq;
namespace DeskShelf
{
    internal static class FolderViewTests
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            string original = Path.Combine(root, "已有目录"); Directory.CreateDirectory(Path.Combine(original, "子目录")); string first = Path.Combine(original, "当前层.txt"), nested = Path.Combine(original, "子目录", "下层.txt"); File.WriteAllText(first, "first"); File.WriteAllText(nested, "nested");
            var state = new ShelfState(); var store = new Store(Path.Combine(root, "folder-view-data")); var box = ManagedFolders.Prepare(null, new ShelfBox { Name = "", FolderView = true }, true, original, Path.Combine(root, "automatic"), state); ManagedFolders.Commit(store, state, null, box);
            check(box.FolderView && !box.Sync && !box.ManagedFolder && box.DisplayName == "已有目录" && FileActions.Same(box.Folder, original), "folder-view mode binds the selected existing directory without moving or creating storage");
            var entries = FileActions.List(box); check(entries.Count == 2 && entries.Any(e => e.Path == first) && entries.Any(e => e.Directory), "folder-view mode shows direct files and subdirectories");
            check(!entries.Any(e => e.Path == nested) && entries.Any(e => e.Path == Path.GetDirectoryName(nested) && e.Directory), "folder view retains subfolders as openable folders and does not flatten their files");
            string extra = Path.Combine(root, "外部文件.txt"); File.WriteAllText(extra, "external"); bool refused = false; try { FileActions.Add(box, extra, delegate { }); } catch (IOException) { refused = true; }
            check(refused && File.Exists(extra) && !File.Exists(Path.Combine(original, "外部文件.txt")), "view-only collection never relocates files dropped from elsewhere");
            var renamed = box.Copy(); renamed.Name = "新标题"; ManagedFolders.Prepare(box, renamed, false, original, Path.Combine(root, "automatic"), state); ManagedFolders.Commit(store, state, box, renamed);
            check(Directory.Exists(original) && File.ReadAllText(nested) == "nested" && box.Name == "新标题", "folder-view naming changes only the title and preserves the existing directory");
            store.Save(state); var loaded = store.Load().Boxes[0]; check(loaded.FolderView && !loaded.Sync && loaded.Folder == original, "folder binding and view mode survive restart");
        }
    }
}
