using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace DeskShelf
{
    internal static class IconOrderingTests
    {
        static List<string> Paths(ShelfBox box) { return FileActions.List(box).Select(x => x.Path).ToList(); }
        static bool Same(IEnumerable<string> a, params string[] b) { return a.SequenceEqual(b, StringComparer.OrdinalIgnoreCase); }
        internal static void Run(string root, Action<bool, string> check)
        {
            string folder = Path.Combine(root, "手动排序测试"); Directory.CreateDirectory(folder);
            string a = Path.Combine(folder, "A.txt"), b = Path.Combine(folder, "B.txt"), c = Path.Combine(folder, "C.txt"), d = Path.Combine(folder, "D.txt"), e = Path.Combine(folder, "E.txt");
            foreach (var path in new[] { a, b, c, d }) File.WriteAllText(path, Path.GetFileName(path));
            string sub = Path.Combine(folder, "子文件夹"); Directory.CreateDirectory(sub);
            var map = new ShelfBox { Links = new List<string> { c, a, sub, b, d } }; var before = Paths(map);
            check(Same(before, sub, a, b, c, d), "automatic sorting still groups folders first before a manual drag");
            check(IconOrdering.Move(map, before, before, new[] { d }, 0) && map.Sort == "manual" && Same(Paths(map), d, sub, a, b, c), "dragging an icon to the beginning enables manual order and can place a file before a folder");
            var ordered = Paths(map); IconOrdering.Move(map, ordered, ordered, new[] { c, b }, 0);
            check(Same(Paths(map), b, c, d, sub, a), "dragging multiple icons preserves their displayed order regardless of selection order");
            map.Sort = "name"; check(Same(Paths(map), sub, a, b, c, d), "choosing name sorting temporarily restores automatic ordering");
            map.Sort = "manual"; check(Same(Paths(map), b, c, d, sub, a), "returning to manual sorting restores the saved arrangement");
            File.WriteAllText(e, "new content"); map.Links.Add(e);
            check(Same(Paths(map), b, c, d, sub, a, e), "newly added files append after existing manual positions");
            var current = new List<string> { a, b, c, d, e }; var filtered = new List<string> { b, d };
            var searchBox = new ShelfBox(); IconOrdering.Move(searchBox, current, filtered, new[] { d }, 0);
            check(Same(searchBox.ManualOrder, a, d, b, c, e), "reordering search results keeps hidden items in their existing relative order");
            searchBox = new ShelfBox(); IconOrdering.Move(searchBox, current, filtered, new[] { b }, 2);
            check(Same(searchBox.ManualOrder, a, c, d, b, e), "dropping after the last search result inserts beside that result instead of after unrelated hidden items");
            searchBox = new ShelfBox();
            check(!IconOrdering.Move(searchBox, current, current, new[] { b, c }, 3) && searchBox.Sort == "name" && searchBox.ManualOrder.Count == 0, "dropping a group in its existing slot leaves sorting and metadata unchanged");
            IconOrdering.Move(searchBox, current, current, new[] { d, b }, current.Count);
            check(Same(searchBox.ManualOrder, a, c, e, b, d), "dropping a disjoint multi-selection at the end keeps the selected block in display order");
            var copy = map.Copy(); copy.ManualOrder.Clear(); check(map.ManualOrder.Count > 0, "background refresh snapshots cannot mutate the original manual order");
            var store = new Store(Path.Combine(root, "icon-order-data")); var state = new ShelfState();
            var sync = new ShelfBox { Name = "同步", Sync = true, Folder = folder }; var view = new ShelfBox { Name = "文件夹", FolderView = true, Folder = folder };
            state.Boxes.Add(map); state.Boxes.Add(sync); state.Boxes.Add(view);
            foreach (var box in new[] { sync, view }) { var paths = Paths(box); IconOrdering.Move(box, paths, paths, new[] { e }, 0); }
            store.Save(state); var loaded = store.Load();
            check(Same(Paths(loaded.Boxes[0]), b, c, d, sub, a, e) && Paths(loaded.Boxes[1])[0] == e && Paths(loaded.Boxes[2])[0] == e, "mapping, sync and folder-view panes retain independent manual arrangements after a configuration reload");
            check(Directory.GetFileSystemEntries(folder).Length == 6 && File.ReadAllText(a) == "A.txt" && File.ReadAllText(e) == "new content" && state.Undo.Count == 0, "manual arrangement never renames or moves real files and never adds a file-operation undo entry");
            File.Delete(c); check(Paths(view).Count == 5 && Paths(view)[0] == e, "removing a file outside the pane does not disturb the remaining saved positions");
            File.WriteAllText(c, "restored"); view.ManualOrder = new List<string> { e.ToUpperInvariant(), e, null, "", b, c, d, sub, a };
            check(Same(Paths(view), e, b, c, d, sub, a), "duplicate and differently cased stored paths cannot create duplicate icons or break manual ordering");
            string renamed = Path.Combine(folder, "改名.txt"); File.Move(e, renamed); IconOrdering.Rename(view, e, renamed);
            check(Paths(view)[0] == renamed, "an externally renamed file keeps its manual position when the folder watcher reports the rename");
            var legacyStore = new Store(Path.Combine(root, "icon-order-legacy")); File.WriteAllText(legacyStore.FileName, "{\"Version\":1,\"Boxes\":[{\"Id\":\"old\",\"Links\":[],\"Sort\":\"name\"}]}");
            var legacy = legacyStore.Load().Boxes[0]; check(legacy.ManualOrder != null && legacy.ManualOrder.Count == 0 && legacy.Sort == "name", "upgrading an older configuration preserves automatic sorting without requiring manual-order metadata");
            var managedStore = new Store(Path.Combine(root, "icon-order-managed-data")); var managedState = new ShelfState();
            string managedRoot = Path.Combine(root, "icon-order-managed-folders");
            var managed = ManagedFolders.Prepare(null, new ShelfBox { Name = "旧名字", Sync = true }, true, "", managedRoot, managedState); ManagedFolders.Commit(managedStore, managedState, null, managed);
            string m1 = Path.Combine(managed.Folder, "A.txt"), m2 = Path.Combine(managed.Folder, "B.txt"); File.WriteAllText(m1, "1"); File.WriteAllText(m2, "2"); var mp = Paths(managed); IconOrdering.Move(managed, mp, mp, new[] { m2 }, 0);
            var reference = new ShelfBox { Sort = "manual", Links = new List<string> { m1, m2 }, ManualOrder = new List<string> { m2, m1 } }; managedState.Boxes.Add(reference);
            var draft = managed.Copy(); draft.Name = "新名字"; ManagedFolders.Prepare(managed, draft, true, "", managedRoot, managedState); ManagedFolders.Commit(managedStore, managedState, managed, draft);
            check(Path.GetFileName(Paths(managed)[0]) == "B.txt" && Path.GetFileName(Paths(reference)[0]) == "B.txt" && managed.ManualOrder.All(File.Exists) && reference.ManualOrder.All(File.Exists), "renaming an automatic storage folder rebases manual positions in the pane and other mapping panes");
            var savedOrder = managed.ManualOrder.ToArray(); var savedReferenceOrder = reference.ManualOrder.ToArray(); string retainedFolder = managed.Folder;
            draft = managed.Copy(); draft.Name = "保存被占用"; ManagedFolders.Prepare(managed, draft, true, "", managedRoot, managedState); string rejectedFolder = draft.Folder; bool rejected = false;
            using (var locked = new FileStream(managedStore.FileName, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { try { ManagedFolders.Commit(managedStore, managedState, managed, draft); } catch (IOException) { rejected = true; } }
            check(rejected && managed.Folder == retainedFolder && Directory.Exists(retainedFolder) && !Directory.Exists(rejectedFolder) && Same(managed.ManualOrder, savedOrder) && Same(reference.ManualOrder, savedReferenceOrder), "a blocked rename save rolls back both the real directory and manual positions in every affected pane");
            var tiles = new List<Rect> { new Rect(0, 0, 84, 96), new Rect(88, 0, 84, 96), new Rect(176, 0, 84, 96), new Rect(0, 100, 84, 96) };
            check(IconInsertion.Find(tiles, new Point(100, 40)).Index == 1 && IconInsertion.Find(tiles, new Point(160, 40)).Index == 2 && IconInsertion.Find(tiles, new Point(86, 40)).Index == 1, "insertion hit-testing distinguishes the left half, right half and gap between icons");
            check(IconInsertion.Find(tiles, new Point(250, 150)).Index == 4 && IconInsertion.Find(tiles, new Point(30, 120)).Index == 3 && IconInsertion.Find(tiles, new Point(80, 250)).Index == 4, "wrapped rows and blank space after the last item produce the expected insertion position");
            var scrolled = tiles.Select(t => new Rect(t.X, t.Y - 85, t.Width, t.Height)).ToList();
            check(IconInsertion.Find(scrolled, new Point(30, 35)).Index == 3 && IconInsertion.Find(tiles, new Point(250, -2)).Index == 0, "insertion positions remain correct after scrolling and above the first row");
            check(IconInsertion.Find(new List<Rect>(), new Point()) == null && IconInsertion.Find(new List<Rect> { Rect.Empty }, new Point()) == null, "an empty or ungenerated icon grid cannot produce a spurious drop target");
        }
    }
}
