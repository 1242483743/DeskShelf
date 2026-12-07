using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
namespace DeskShelf
{
    internal static class ManagedFoldersTests
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            var store = new Store(Path.Combine(root, "managed-data")); var state = new ShelfState(); string automaticRoot = Path.Combine(root, "程序目录", "收纳文件");
            var blank = ManagedFolders.Prepare(null, new ShelfBox { Name = "", Sync = true }, true, "", automaticRoot, state); ManagedFolders.Commit(store, state, null, blank);
            check(blank.Name == "" && blank.DisplayName == "未命名" && Directory.Exists(blank.Folder) && Path.GetFileName(blank.Folder).StartsWith("收纳窗-"), "blank names create a usable unnamed pane and a random automatic folder");
            string old = blank.Folder; string content = Path.Combine(old, "文档.txt"); File.WriteAllText(content, "retained");
            var map = new ShelfBox { Name = "引用", Links = new System.Collections.Generic.List<string> { content } }; state.Boxes.Add(map); state.Undo.Add(new UndoEntry { BoxId = blank.Id, Source = Path.Combine(root, "原件.txt"), Destination = content });
            var draft = blank.Copy(); draft.Name = "设计资料"; ManagedFolders.Prepare(blank, draft, true, "", automaticRoot, state); ManagedFolders.Commit(store, state, blank, draft);
            check(!Directory.Exists(old) && File.ReadAllText(Path.Combine(blank.Folder, "文档.txt")) == "retained" && Path.GetFileName(blank.Folder) == "设计资料", "renaming an automatic pane renames its real directory without altering its contents");
            check(FileActions.Same(map.Links[0], Path.Combine(blank.Folder, "文档.txt")) && FileActions.Same(state.Undo[0].Destination, map.Links[0]), "directory rename updates cross-pane references and persisted undo destinations");
            var duplicate = ManagedFolders.Prepare(null, new ShelfBox { Name = "设计资料", Sync = true }, true, "", automaticRoot, state); ManagedFolders.Commit(store, state, null, duplicate);
            check(duplicate.Folder != blank.Folder && Path.GetFileName(duplicate.Folder) == "设计资料 (2)", "duplicate pane names allocate separate directories without merging or overwriting");
            string custom = Path.Combine(root, "用户原有目录"); Directory.CreateDirectory(custom); File.WriteAllText(Path.Combine(custom, "原文件.txt"), "custom"); var customBox = ManagedFolders.Prepare(null, new ShelfBox { Name = "自选", Sync = true }, false, custom, automaticRoot, state); ManagedFolders.Commit(store, state, null, customBox);
            draft = customBox.Copy(); draft.Name = "改名"; ManagedFolders.Prepare(customBox, draft, false, custom, automaticRoot, state); ManagedFolders.Commit(store, state, customBox, draft);
            check(customBox.Folder == custom && File.Exists(Path.Combine(custom, "原文件.txt")), "renaming a pane never renames a manually selected pre-existing folder");
            draft = blank.Copy(); draft.Sync = false; ManagedFolders.Prepare(blank, draft, true, "", automaticRoot, state); ManagedFolders.Commit(store, state, blank, draft);
            check(!blank.Sync && blank.Links.Any(p => FileActions.Same(p, Path.Combine(blank.Folder, "文档.txt"))) && File.Exists(Path.Combine(blank.Folder, "文档.txt")), "sync-to-mapping conversion preserves files and captures them as references");
            string external = Path.Combine(root, "外部映射.txt"); File.WriteAllText(external, "original"); blank.Links.Add(external); draft = blank.Copy(); draft.Sync = true; ManagedFolders.Prepare(blank, draft, true, "", automaticRoot, state); ManagedFolders.Commit(store, state, blank, draft);
            check(blank.Sync && blank.Links.Contains(external) && File.ReadAllText(external) == "original", "mapping-to-sync conversion keeps previous mapped originals in place");
            check(ManagedFolders.FolderName("CON", "12345678") == "_CON" && !ManagedFolders.FolderName("a:b/c", "12345678").Contains(":"), "automatic directory names safely handle reserved names and filesystem characters");
            old = blank.Folder; draft = blank.Copy(); draft.Name = "中断后恢复"; ManagedFolders.Prepare(blank, draft, true, "", automaticRoot, state); store.Save(state);
            using (var stream = File.Create(Path.Combine(store.Root, "folder-rename.pending.json"))) new DataContractJsonSerializer(typeof(FolderRenameIntent)).WriteObject(stream, new FolderRenameIntent { OldPath = old, NewPath = draft.Folder, Root = automaticRoot, Desired = draft });
            Directory.Move(old, draft.Folder); var loaded = store.Load(); var restored = loaded.Boxes.First(b => b.Id == blank.Id);
            check(restored.Name == "中断后恢复" && File.Exists(Path.Combine(restored.Folder, "文档.txt")) && !File.Exists(Path.Combine(store.Root, "folder-rename.pending.json")), "startup recovers an interrupted directory rename and completes configuration updates");
            check(loaded.Boxes.First(b => b.Id == map.Id).Links.Any(p => FileActions.Same(p, Path.Combine(restored.Folder, "文档.txt"))), "interrupted rename recovery also repairs references from other panes");
        }
    }
}
