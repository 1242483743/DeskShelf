using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;
using DragData = System.Windows.IDataObject;

namespace DeskShelf
{
    internal sealed class VirtualDragFile
    {
        internal string Name;
        internal int Index;
        internal long? Size;
    }

    internal sealed class VirtualDragFiles
    {
        const int MaxFiles = 2000;
        const int NameOffset = 72;
        const int UnicodeRecordSize = 592;
        const int AnsiRecordSize = 332;
        readonly ComData source;
        internal readonly List<VirtualDragFile> Files;

        VirtualDragFiles(ComData source, List<VirtualDragFile> files) { this.source = source; Files = files; }

        internal static bool Offers(DragData data)
        {
            return data is ComData && (ShellDragFiles.Offers(data, ShellDragFiles.UnicodeDescriptors) || ShellDragFiles.Offers(data, ShellDragFiles.AnsiDescriptors));
        }

        internal static VirtualDragFiles Read(DragData data)
        {
            var source = data as ComData;
            if (source == null) throw new IOException("来源没有提供可读取的附件内容。");
            bool unicode = ShellDragFiles.Offers(data, ShellDragFiles.UnicodeDescriptors);
            var format = ShellDragFiles.Format(unicode ? ShellDragFiles.UnicodeDescriptors : ShellDragFiles.AnsiDescriptors, TYMED.TYMED_HGLOBAL);
            STGMEDIUM medium;
            source.GetData(ref format, out medium);
            try
            {
                using (var content = new MemoryStream())
                {
                    CopyGlobal(medium, content, null, 4 + MaxFiles * (unicode ? UnicodeRecordSize : AnsiRecordSize));
                    return new VirtualDragFiles(source, Parse(content.ToArray(), unicode));
                }
            }
            finally { ReleaseStgMedium(ref medium); }
        }

        internal static List<VirtualDragFile> Parse(byte[] bytes, bool unicode)
        {
            if (bytes.Length < 4) throw new IOException("附件列表不完整。");
            int count = BitConverter.ToInt32(bytes, 0), recordSize = unicode ? UnicodeRecordSize : AnsiRecordSize;
            if (count < 1 || count > MaxFiles || bytes.Length < 4 + count * recordSize) throw new IOException("附件列表大小无效。");
            var files = new List<VirtualDragFile>(count);
            for (int index = 0; index < count; index++)
            {
                int record = 4 + index * recordSize;
                uint flags = BitConverter.ToUInt32(bytes, record);
                uint attributes = BitConverter.ToUInt32(bytes, record + 36);
                if ((flags & 4) != 0 && (attributes & (uint)FileAttributes.Directory) != 0)
                    throw new IOException("来源提供的是虚拟文件夹，请先保存到磁盘后再拖入。");
                string raw = (unicode ? Encoding.Unicode : Encoding.Default).GetString(bytes, record + NameOffset, recordSize - NameOffset);
                int end = raw.IndexOf('\0');
                if (end < 0) throw new IOException("附件名称不完整。");
                string name = FileItemOperations.ValidateName(raw.Substring(0, end));
                long? size = null;
                if ((flags & 0x40) != 0)
                {
                    ulong length = ((ulong)BitConverter.ToUInt32(bytes, record + 64) << 32) | BitConverter.ToUInt32(bytes, record + 68);
                    if (length > Int64.MaxValue) throw new IOException("附件大小超出可处理范围。");
                    size = (long)length;
                }
                files.Add(new VirtualDragFile { Name = name, Index = index, Size = size });
            }
            return files;
        }

        internal string Save(VirtualDragFile file, string folder)
        {
            var format = ShellDragFiles.Format(ShellDragFiles.Contents, TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL, file.Index);
            STGMEDIUM medium;
            source.GetData(ref format, out medium);
            try
            {
                return SaveComplete(folder, file, delegate(Stream output)
                {
                    if (medium.tymed == TYMED.TYMED_ISTREAM) CopyStream(medium.unionmember, output, file.Size);
                    else CopyGlobal(medium, output, file.Size, Int64.MaxValue);
                });
            }
            finally { ReleaseStgMedium(ref medium); }
        }

        internal static string SaveComplete(string folder, VirtualDragFile file, Action<Stream> write)
        {
            string name = FileItemOperations.ValidateName(file.Name);
            string temporary = Path.Combine(folder, ".DeskShelf-attachment-" + Guid.NewGuid().ToString("N"));
            bool owned = false;
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    File.SetAttributes(temporary, FileAttributes.Hidden);
                    write(output);
                    if (file.Size.HasValue && output.Length != file.Size.Value) throw new IOException("附件内容不完整。");
                    output.Flush(true);
                }
                string destination = FileActions.Unique(folder, name);
                File.SetAttributes(temporary, FileAttributes.Normal);
                File.Move(temporary, destination);
                owned = false;
                return destination;
            }
            finally { if (owned) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
        }

        static void CopyStream(IntPtr pointer, Stream output, long? expected)
        {
            if (pointer == IntPtr.Zero) throw new IOException("来源没有提供附件数据流。");
            var stream = (IStream)Marshal.GetObjectForIUnknown(pointer);
            var count = Marshal.AllocCoTaskMem(sizeof(int));
            try
            {
                // FileContents providers may return the stream cursor at EOF.
                try { stream.Seek(0, 0, IntPtr.Zero); } catch (COMException) { }
                var buffer = new byte[65536];
                while (true)
                {
                    Marshal.WriteInt32(count, 0);
                    stream.Read(buffer, buffer.Length, count);
                    int size = Marshal.ReadInt32(count);
                    if (size < 0 || size > buffer.Length || (expected.HasValue && output.Length > expected.Value - size)) throw new IOException("附件数据流长度无效。");
                    if (size == 0) break;
                    output.Write(buffer, 0, size);
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(count);
                if (Marshal.IsComObject(stream)) Marshal.ReleaseComObject(stream);
            }
        }

        static void CopyGlobal(STGMEDIUM medium, Stream output, long? expected, long maximum)
        {
            if (medium.tymed != TYMED.TYMED_HGLOBAL || medium.unionmember == IntPtr.Zero) throw new IOException("来源提供了不支持的附件内容格式。");
            ulong available = GlobalSize(medium.unionmember).ToUInt64();
            long length = expected ?? (long)Math.Min(available, (ulong)Int64.MaxValue);
            if ((ulong)length > available || length > maximum) throw new IOException("附件数据大小无效。");
            if (length == 0) return;
            IntPtr pointer = GlobalLock(medium.unionmember);
            if (pointer == IntPtr.Zero) throw new IOException("无法读取附件数据。");
            try
            {
                var buffer = new byte[(int)Math.Min(65536, length)];
                for (long offset = 0; offset < length; )
                {
                    int size = (int)Math.Min(buffer.Length, length - offset);
                    Marshal.Copy(new IntPtr(pointer.ToInt64() + offset), buffer, 0, size);
                    output.Write(buffer, 0, size);
                    offset += size;
                }
            }
            finally { GlobalUnlock(medium.unionmember); }
        }

        [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref STGMEDIUM medium);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr memory);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
    }
}
