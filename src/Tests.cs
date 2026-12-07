using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DeskShelf
{
    internal static class Tests
    {
        static readonly List<string> lines = new List<string>();
        static void Assert(bool value, string name) { if (!value) throw new Exception("FAIL: " + name); lines.Add("PASS: " + name); }
        public static int Run(string output)
        {
            output = Path.GetFullPath(output); Directory.CreateDirectory(output);
            string root = Path.Combine(output, "test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            try
            {
                ResizeSnapTests.Run(Assert);
                MoveSnapTests.Run(Assert);
                ManagedFoldersTests.Run(root, Assert); DisplayPlacementTests.Run(root, Assert);
                ShellIconTests.Run(root, Assert);
                FolderViewTests.Run(root, Assert);
                StoreRecoveryTests.Run(root, Assert);
                BatchFeatureTests.Run(root,Assert);
                IconOrderingTests.Run(root, Assert);
                ResizeLayoutTests.Run(root, Assert);
                RecycleFilesTests.Run(root, Assert);
                FileItemOperationsTests.Run(root, Assert);
                ConvenienceFeaturesTests.Run(root,Assert);
                DragTransferTests.Run(root, Assert);
                string source = Path.Combine(root, "source"), dest = Path.Combine(root, "dest"); Directory.CreateDirectory(source); Directory.CreateDirectory(dest);
                string file = Path.Combine(source, "你好.txt"); File.WriteAllText(file, "content");
                var state = new ShelfState(); var map = new ShelfBox { Name = "map" }; var sync = new ShelfBox { Name = "sync", Sync = true, Folder = dest }; state.Boxes.Add(map); state.Boxes.Add(sync);
                var entry = FileActions.Add(map, file, delegate { });
                Assert(File.Exists(file) && map.Links.Count == 1 && entry.Mapping, "mapping preserves original file");
                Assert(FileActions.Add(map, file, delegate { }) == null && map.Links.Count == 1, "duplicate mapping is skipped");
                FileActions.Undo(state, entry); Assert(File.Exists(file) && map.Links.Count == 0, "undo mapping never deletes original");
                bool journal = false;
                entry = FileActions.Add(sync, file, e => { journal = !File.Exists(e.Destination) && File.Exists(e.Source); });
                Assert(journal, "move intent recorded before disk mutation");
                Assert(!File.Exists(file) && File.ReadAllText(entry.Destination) == "content", "sync physically moves file with content intact");
                FileActions.Undo(state, entry); Assert(File.Exists(file) && !File.Exists(entry.Destination), "undo restores original location");
                File.WriteAllText(Path.Combine(dest, "你好.txt"), "existing");
                entry = FileActions.Add(sync, file, delegate { });
                Assert(Path.GetFileName(entry.Destination) == "你好 (2).txt" && File.ReadAllText(Path.Combine(dest, "你好.txt")) == "existing", "collision auto-renames without overwrite");
                File.WriteAllText(file, "new file at original"); bool rejected = false;
                try { FileActions.Undo(state, entry); } catch (IOException) { rejected = true; }
                Assert(rejected && File.ReadAllText(file) == "new file at original" && File.Exists(entry.Destination), "undo conflict preserves both files");
                Assert(FileActions.Add(sync, Path.Combine(dest, "你好.txt"), delegate { }) == null, "already in sync folder is skipped");
                string directory = Path.Combine(source, "文件夹"); Directory.CreateDirectory(Path.Combine(directory, "子目录")); File.WriteAllText(Path.Combine(directory, "子目录", "file.txt"), "nested");
                entry = FileActions.Add(sync, directory, delegate { });
                Assert(!Directory.Exists(directory) && File.ReadAllText(Path.Combine(entry.Destination, "子目录", "file.txt")) == "nested", "directory move preserves subtree");
                FileActions.Undo(state, entry); Assert(Directory.Exists(directory), "directory undo restores subtree");
                var nested = new ShelfBox { Sync = true, Folder = Path.Combine(directory, "子目录") }; rejected = false;
                try { FileActions.Add(nested, directory, delegate { }); } catch (IOException) { rejected = true; }
                Assert(rejected && Directory.Exists(directory), "reject move into own subtree");
                rejected = false; try { FileActions.Add(sync, dest, delegate { }); } catch (IOException) { rejected = true; }
                Assert(rejected, "reject moving sync root into itself");
                rejected = false; try { FileActions.Add(map, Path.Combine(source, "absent.txt"), delegate { }); } catch (FileNotFoundException) { rejected = true; }
                Assert(rejected, "missing input produces explicit error");
                rejected = false; var missing = new ShelfBox { Sync = true, Folder = Path.Combine(root, "absent") };
                try { FileActions.Add(missing, file, delegate { }); } catch (DirectoryNotFoundException) { rejected = true; }
                Assert(rejected && File.Exists(file), "missing destination leaves source untouched");
                FileActions.Add(map, file, delegate { }); Assert(FileActions.List(map).Count == 1, "mapping enumeration");
                Assert(FileActions.List(sync).Count >= 2, "sync enumerates actual folder");
                Assert(FileActions.Same(file, file.ToUpperInvariant()), "path comparison is case insensitive");
                Assert(!FileActions.Inside(source + "-other", source), "path containment checks directory boundary");
                var store = new Store(Path.Combine(root, "data")); var saved = store.Load(); saved.Boxes[0].Name = "自定义名称"; saved.Undo.Add(entry); saved.Locked = true; store.Save(saved);
                var loaded = store.Load(); Assert(loaded.Boxes[0].Name == "自定义名称" && loaded.Locked && loaded.Undo.Count == 1, "configuration and undo survive restart");
                loaded.Boxes.RemoveAt(1); store.Save(loaded); Assert(Directory.Exists(Path.Combine(store.Root, "收纳文件", "收件箱")), "removing box preserves physical folder");
                Assert(File.Exists(store.FileName + ".bak"), "atomic save retains backup");
                File.WriteAllText(store.FileName, "{bad json"); var recovered = store.Load(); Assert(recovered.Boxes.Count > 0 && store.RecoveryMessage != null && Directory.GetFiles(store.Root, "*.damaged-*").Length == 1, "damaged config retained and recovered from backup");
                var badStore = new Store(Path.Combine(root, "bad-data")); File.WriteAllText(badStore.FileName, "invalid"); rejected = false;
                try { badStore.Load(); } catch (InvalidDataException) { rejected = true; }
                Assert(rejected && File.ReadAllText(badStore.FileName) == "invalid", "unrecoverable config is never silently overwritten");
                string otherDrive = Path.Combine(Path.GetTempPath(), "DeskShelf-QA-" + Guid.NewGuid().ToString("N"));
                if (!String.Equals(Path.GetPathRoot(otherDrive), Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(otherDrive); string crossFile = Path.Combine(otherDrive, "跨盘文件.txt"); File.WriteAllText(crossFile, "cross-volume");
                    entry = FileActions.Add(sync, crossFile, delegate { });
                    Assert(!File.Exists(crossFile) && File.ReadAllText(entry.Destination) == "cross-volume", "cross-volume file move preserves content");
                    FileActions.Undo(state, entry); Assert(File.Exists(crossFile) && !File.Exists(entry.Destination), "cross-volume file undo restores original");
                    string crossDirectory = Path.Combine(otherDrive, "跨盘目录"); Directory.CreateDirectory(Path.Combine(crossDirectory, "子目录")); File.WriteAllText(Path.Combine(crossDirectory, "子目录", "内容.txt"), "cross-directory");
                    entry = FileActions.Add(sync, crossDirectory, delegate { }); Assert(!Directory.Exists(crossDirectory) && File.ReadAllText(Path.Combine(entry.Destination, "子目录", "内容.txt")) == "cross-directory", "cross-volume directory move preserves subtree");
                    FileActions.Undo(state, entry); Assert(Directory.Exists(crossDirectory) && !Directory.Exists(entry.Destination), "cross-volume directory undo restores original");
                    lines.Add("Cross-volume fixtures retained: " + otherDrive);
                }
                else lines.Add("SKIP: cross-volume tests require another volume");
                var legacyStore = new Store(Path.Combine(root, "legacy-data"));
                File.WriteAllText(legacyStore.FileName, "{\"Version\":1,\"Boxes\":[{\"Id\":\"old-id\",\"Name\":\"原有收纳盒\",\"Sync\":false,\"Links\":[]}]}");
                var migrated = legacyStore.Load();
                Assert(migrated.Boxes[0].Name == "原有收纳盒" && migrated.Boxes[0].Width == 360 && migrated.Boxes[0].Height == 420 && migrated.Boxes[0].Opacity == 1 && !migrated.Boxes[0].HasPlacement, "legacy boxes migrate to independent-window defaults without losing data");
                migrated.Boxes[0].X = 123; migrated.Boxes[0].Y = 234; migrated.Boxes[0].HasPlacement = true; migrated.Boxes[0].Collapsed = true; legacyStore.Save(migrated);
                var persistedLayout = legacyStore.Load().Boxes[0]; Assert(persistedLayout.X == 123 && persistedLayout.Y == 234 && persistedLayout.Collapsed && persistedLayout.HasPlacement, "independent window positions and fold state persist");
                HeadlessLayoutTests.Run(root,Assert);
                lines.Add("SUCCESS: " + lines.Count(s => s.StartsWith("PASS:")) + " checks. Test files retained: " + root);
                File.WriteAllLines(Path.Combine(output, "test-report.txt"), lines, Encoding.UTF8); return 0;
            }
            catch (Exception e) { lines.Add(e.ToString()); File.WriteAllLines(Path.Combine(output, "test-report.txt"), lines, Encoding.UTF8); return 1; }
        }
    }
}
