using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace DeskShelf
{
    internal static class DragTransferTests
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            string folder = Path.Combine(root, "drag-transfer");
            Directory.CreateDirectory(folder);
            Attachments(folder, check);
            Outbound(folder, check);
            FolderDrop(folder, check);
            UndoDuringMove(folder, check);
        }

        static void UndoDuringMove(string folder, Action<bool, string> check)
        {
            string destination = Path.Combine(folder, "undo-destination");
            Directory.CreateDirectory(destination);
            var box = new ShelfBox { Sync = true, Folder = destination };
            var state = new ShelfState { Boxes = new List<ShelfBox> { box } };
            string[] sources = { Path.Combine(folder, "第一项.txt"), Path.Combine(folder, "第二项.txt") };
            foreach (string source in sources) File.WriteAllText(source, Path.GetFileName(source));
            var undo = new DropMoveUndo();
            undo.Begin();
            FileActions.Add(box, sources[0], state.Undo.Add);
            check(undo.Defer() && undo.Defer() && !File.Exists(sources[0]) && File.Exists(sources[1]),
                "Ctrl+Z during a dropped move queues one undo instead of trying to reverse a half-moved batch");
            var second = FileActions.Add(box, sources[1], state.Undo.Add);
            check(!File.Exists(sources[1]) && File.Exists(second.Destination) && undo.Finish() && !undo.Finish() && !undo.Defer(),
                "the deferred keyboard request is delivered once after the last move and does not intercept idle undo");
            foreach (UndoEntry entry in state.Undo.AsEnumerable().Reverse()) FileActions.Undo(state, entry);
            check(sources.All(path => File.ReadAllText(path) == Path.GetFileName(path)) && !Directory.EnumerateFileSystemEntries(destination).Any(),
                "the deferred batch undo puts the moved files back at their original names and paths");
        }

        static void Attachments(string folder, Action<bool, string> check)
        {
            var provider = new AttachmentProvider(new[] { "附件.stp", "附件.stp", "零字节.txt", "不完整.txt" },
                new[] { new byte[] { 1, 2, 3 }, new byte[] { 9, 8, 7, 6 }, new byte[0], new byte[] { 11 } }, new[] { 3, 4, 0, 4 });
            var data = new DataObject((object)provider);
            check(VirtualDragFiles.Offers(data) && !ShellDragFiles.Offers(data, DataFormats.FileDrop), "a Windows OLE attachment source needs no CF_HDROP filesystem paths");
            var batch = VirtualDragFiles.Read(data);
            string first = batch.Save(batch.Files[0], folder), second = batch.Save(batch.Files[1], folder), empty = batch.Save(batch.Files[2], folder);
            check(File.ReadAllBytes(first).SequenceEqual(provider.Payload[0]) && File.ReadAllBytes(second).SequenceEqual(provider.Payload[1]) &&
                Path.GetFileName(second) == "附件 (2).stp" && new FileInfo(empty).Length == 0 && provider.Requested.SequenceEqual(new[] { 0, 1, 2 }),
                "attached files use their exact native index and bytes, including COM streams, global memory, Unicode, duplicate names and empty files");
            bool rejected = false;
            try { batch.Save(batch.Files[3], folder); } catch (IOException) { rejected = true; }
            check(rejected && !File.Exists(Path.Combine(folder, "不完整.txt")) && !Directory.EnumerateFiles(folder, ".DeskShelf-attachment-*").Any(),
                "a truncated attachment cannot publish an incomplete file or leave a temporary file after a handled failure");
            var invalid = Descriptors(new[] { "..\\escape.txt" }, new[] { 4 }, true);
            rejected = false;
            try { VirtualDragFiles.Parse(invalid, true); } catch (IOException) { rejected = true; }
            check(rejected && !File.Exists(Path.Combine(Path.GetDirectoryName(folder), "escape.txt")), "virtual attachment names cannot escape the destination folder");
            var legacy = VirtualDragFiles.Parse(Descriptors(new[] { "legacy.prt" }, new[] { 3 }, false), false);
            check(legacy.Count == 1 && legacy[0].Name == "legacy.prt" && legacy[0].Size == 3, "ANSI descriptors remain compatible with older Windows drag sources");

            string original = Path.Combine(folder, "temporary-original.txt");
            File.WriteAllText(original, "source stays put");
            var map = new ShelfBox { Links = new List<string> { original, first } };
            var state = new ShelfState { Boxes = new List<ShelfBox> { map } };
            var undo = new UndoEntry { Mapping = true, Copy = true, BoxId = map.Id, Source = original, Destination = first };
            string isolatedBin = Path.Combine(folder, "simulated-bin.stp");
            FileActions.Undo(state, undo, path => File.Move(path, isolatedBin));
            check(map.Links.SequenceEqual(new[] { original }) && File.Exists(original) && File.Exists(isolatedBin), "undoing a saved attachment removes its generated copy and mapping while keeping the original");
        }

        static void Outbound(string folder, Action<bool, string> check)
        {
            string first = Path.Combine(folder, "模型.prt.1"), second = Path.Combine(folder, "part.step");
            File.WriteAllText(first, "model fixture"); File.WriteAllText(second, "second fixture");
            var data = ShellDragFiles.Export(new[] { first, second, Path.Combine(folder, "missing.txt") });
            check(ShellDragFiles.Paths(data).SequenceEqual(new[] { first, second }) && ShellDragFiles.PrefersCopy(data),
                "outbound data offers both verified real paths, excludes missing mappings, and asks external programs to copy by default");

            var native = (ComData)data;
            var format = ShellDragFiles.Format(DataFormats.FileDrop, TYMED.TYMED_HGLOBAL);
            STGMEDIUM medium;
            native.GetData(ref format, out medium);
            try
            {
                var path = new StringBuilder(1024);
                uint count = DragQueryFile(medium.unionmember, UInt32.MaxValue, null, 0);
                DragQueryFile(medium.unionmember, 0, path, (uint)path.Capacity);
                check(count == 2 && path.ToString() == first, "the exported COM data object exposes native CF_HDROP that Windows can read, including a Unicode Creo model path");
            }
            finally { ReleaseStgMedium(ref medium); }

            format = ShellDragFiles.Format(ShellDragFiles.ShellItems, TYMED.TYMED_HGLOBAL);
            native.GetData(ref format, out medium);
            IntPtr buffer = GlobalLock(medium.unionmember);
            try
            {
                int desktop = Marshal.ReadInt32(buffer, 4), firstId = Marshal.ReadInt32(buffer, 8);
                var resolved = new StringBuilder(1024);
                bool parsed = SHGetPathFromIDList(IntPtr.Add(buffer, firstId), resolved);
                check(Marshal.ReadInt32(buffer) == 2 && Marshal.ReadInt16(buffer, desktop) == 0 && parsed && FileActions.Same(first, resolved.ToString()),
                    "the exported Shell item IDs resolve back to the selected files without opening a destination program");
            }
            finally { GlobalUnlock(medium.unionmember); ReleaseStgMedium(ref medium); }
        }

        static void FolderDrop(string folder, Action<bool, string> check)
        {
            var tile = new Rect(20, 30, 100, 105);
            check(PaneDropPolicy.FolderCenter(tile, new Point(70, 55)) && !PaneDropPolicy.FolderCenter(tile, new Point(22, 55)) && !PaneDropPolicy.FolderCenter(tile, new Point(118, 55)),
                "the center of a folder tile is a file destination and both edges remain available for insertion and sorting");
            var box = new ShelfBox { Sync = true, Folder = folder };
            var all = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
            Func<ShelfBox, bool, bool, bool, bool, DragDropEffects, DragDropKeyStates, PaneDropAction> choose = (target, child, own, virtualFiles, move, allowed, keys) =>
                PaneDropPolicy.Choose(target, child, own, true, !virtualFiles, virtualFiles, move, allowed, keys);
            check(choose(box, false, true, false, true, all, 0) == PaneDropAction.Reorder && choose(box, true, true, false, true, all, 0) == PaneDropAction.Move &&
                choose(box, true, true, false, true, all, DragDropKeyStates.ControlKey) == PaneDropAction.Copy,
                "same-pane file drops preserve manual sort, move into a folder, or copy with Ctrl according to the drop position");
            check(choose(box, false, false, true, true, all, DragDropKeyStates.ShiftKey) == PaneDropAction.Copy &&
                choose(box, false, false, false, true, DragDropEffects.Copy, 0) == PaneDropAction.Copy &&
                choose(new ShelfBox(), false, false, false, false, DragDropEffects.Copy, 0) == PaneDropAction.Link,
                "virtual data and copy-only chat sources preserve originals while normal paths retain mapping support");
            check(PaneDropPolicy.CompletedEffect(PaneDropAction.Move, all) == DragDropEffects.Copy &&
                choose(box, true, false, false, true, DragDropEffects.Move, 0) == PaneDropAction.Reject,
                "the receiving pane never reports external OLE move completion and refuses move-only sources it cannot acknowledge safely");

            string childFolder = Path.Combine(folder, "destination"); Directory.CreateDirectory(childFolder);
            string source = Path.Combine(folder, "sample.stp"); File.WriteAllText(source, "source model");
            File.WriteAllText(Path.Combine(childFolder, "sample.stp"), "existing model");
            var targetBox = new ShelfBox { Id = box.Id, Sync = true, Folder = childFolder };
            var reference = new ShelfBox { Links = new List<string> { source } };
            var state = new ShelfState { Boxes = new List<ShelfBox> { box, reference } };
            var moved = FileActions.Add(targetBox, source, pending => state.Undo.Add(pending)); FileTransfers.RebaseMove(state, moved);
            check(!File.Exists(source) && File.ReadAllText(moved.Destination) == "source model" && Path.GetFileName(moved.Destination) == "sample (2).stp" && reference.Links.Single() == moved.Destination,
                "same-pane folder transfer moves real content, numbers collisions, and updates other panes' mapped references");
            FileActions.Undo(state, moved); FileTransfers.RebaseMove(state, moved, true);
            var copied = FileTransfers.Copy(targetBox, source);
            check(File.ReadAllText(source) == "source model" && File.ReadAllText(copied.Destination) == "source model" && reference.Links.Single() == source,
                "undo restores the real file and its reference while Ctrl-style folder copy leaves both locations readable");
            reference.Links.Add(childFolder); reference.ManualOrder.AddRange(reference.Links);
            targetBox.Id = reference.Id;
            var filed = FileActions.Add(targetBox, source, pending => FileTransfers.RememberMovedMapping(reference, pending));
            FileTransfers.RebaseMove(state, filed);
            check(reference.Links.SequenceEqual(new[] { childFolder }) && File.Exists(filed.Destination), "moving a mapped icon into its own displayed folder removes the separate top-level mapping");
            string dataRoot = Path.Combine(folder, "undo-state");
            var store = new Store(dataRoot);
            state.Undo.Clear(); state.Undo.Add(filed); store.Save(state);
            var restored = store.Load();
            FileActions.Undo(restored, restored.Undo.Single()); FileTransfers.RebaseMove(restored, restored.Undo.Single(), true);
            var restoredMapping = restored.Boxes.Single(b => b.Id == reference.Id);
            check(restoredMapping.Links.SequenceEqual(new[] { source, childFolder }) && restoredMapping.ManualOrder.SequenceEqual(restoredMapping.Links) && File.Exists(source),
                "after restart undo restores the original file, top-level mapping and manual ordering position");
        }

        static byte[] Descriptors(string[] names, int[] sizes, bool wide)
        {
            int stride = wide ? 592 : 332;
            var bytes = new byte[4 + names.Length * stride];
            BitConverter.GetBytes(names.Length).CopyTo(bytes, 0);
            for (int i = 0; i < names.Length; i++)
            {
                int start = 4 + i * stride;
                BitConverter.GetBytes(0x40).CopyTo(bytes, start);
                BitConverter.GetBytes(sizes[i]).CopyTo(bytes, start + 68);
                (wide ? Encoding.Unicode : Encoding.Default).GetBytes(names[i]).CopyTo(bytes, start + 72);
            }
            return bytes;
        }

        sealed class AttachmentProvider : ComData
        {
            readonly byte[] descriptors;
            readonly short metadataId = ShellDragFiles.Format(ShellDragFiles.UnicodeDescriptors, TYMED.TYMED_HGLOBAL).cfFormat;
            readonly short contentId = ShellDragFiles.Format(ShellDragFiles.Contents, TYMED.TYMED_ISTREAM).cfFormat;
            internal readonly List<int> Requested = new List<int>();
            internal readonly byte[][] Payload;

            internal AttachmentProvider(string[] names, byte[][] payload, int[] sizes) { descriptors = Descriptors(names, sizes, true); Payload = payload; }
            public int QueryGetData(ref FORMATETC format) { return format.cfFormat == metadataId || format.cfFormat == contentId ? 0 : unchecked((int)0x80040064); }
            public void GetData(ref FORMATETC format, out STGMEDIUM medium)
            {
                if (format.cfFormat == metadataId)
                {
                    medium = new STGMEDIUM { tymed = TYMED.TYMED_HGLOBAL, unionmember = Allocate(descriptors) };
                    return;
                }
                if (format.cfFormat != contentId || format.lindex < 0 || format.lindex >= Payload.Length) throw new COMException("Invalid fixture file index.");
                Requested.Add(format.lindex);
                byte[] payload = Payload[format.lindex];
                if (format.lindex % 2 == 0)
                {
                    IStream stream;
                    Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, true, out stream));
                    try
                    {
                        if (payload.Length > 0) stream.Write(payload, payload.Length, IntPtr.Zero);
                        medium = new STGMEDIUM { tymed = TYMED.TYMED_ISTREAM, unionmember = Marshal.GetComInterfaceForObject(stream, typeof(IStream)) };
                    }
                    finally { Marshal.ReleaseComObject(stream); }
                }
                else medium = new STGMEDIUM { tymed = TYMED.TYMED_HGLOBAL, unionmember = Allocate(payload) };
            }
            public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) { throw new NotSupportedException(); }
            public int GetCanonicalFormatEtc(ref FORMATETC input, out FORMATETC output) { output = input; return 1; }
            public void SetData(ref FORMATETC format, ref STGMEDIUM medium, bool release) { throw new NotSupportedException(); }
            public IEnumFORMATETC EnumFormatEtc(DATADIR direction) { throw new NotSupportedException(); }
            public int DAdvise(ref FORMATETC format, ADVF flags, IAdviseSink sink, out int connection) { connection = 0; return unchecked((int)0x80040003); }
            public void DUnadvise(int connection) { }
            public int EnumDAdvise(out IEnumSTATDATA connections) { connections = null; return unchecked((int)0x80040003); }
        }

        static IntPtr Allocate(byte[] bytes)
        {
            var memory = GlobalAlloc(2, new UIntPtr((uint)bytes.Length));
            var pointer = GlobalLock(memory);
            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            GlobalUnlock(memory);
            return memory;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder file, uint length);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool SHGetPathFromIDList(IntPtr pidl, StringBuilder path);
        [DllImport("ole32.dll")] static extern int CreateStreamOnHGlobal(IntPtr memory, [MarshalAs(UnmanagedType.Bool)] bool release, out IStream stream);
        [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref STGMEDIUM medium);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
    }
}
