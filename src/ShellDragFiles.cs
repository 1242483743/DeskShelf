using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using DragData = System.Windows.IDataObject;

namespace DeskShelf
{
    internal static class ShellDragFiles
    {
        internal const string UnicodeDescriptors = "FileGroupDescriptorW";
        internal const string AnsiDescriptors = "FileGroupDescriptor";
        internal const string Contents = "FileContents";
        internal const string ShellItems = "Shell IDList Array";
        internal const string PreferredEffect = "Preferred DropEffect";

        internal static FORMATETC Format(string name, TYMED medium, int index = -1)
        {
            return new FORMATETC { cfFormat = unchecked((short)DataFormats.GetDataFormat(name).Id), dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = index, tymed = medium };
        }

        internal static bool Offers(DragData data, string name)
        {
            try { return data.GetDataPresent(name, name == DataFormats.FileDrop); }
            catch { return false; }
        }

        internal static string[] Paths(DragData data)
        {
            var paths = data.GetData(DataFormats.FileDrop, true) as string[];
            return (paths ?? new string[0]).Where(IsAbsolute).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        static bool IsAbsolute(string path)
        {
            return !String.IsNullOrWhiteSpace(path) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 &&
                (path.StartsWith("\\\\", StringComparison.Ordinal) || (path.Length >= 3 && path[1] == ':' && (path[2] == '\\' || path[2] == '/')));
        }

        internal static bool PrefersCopy(DragData data)
        {
            try
            {
                var stream = data.GetData(PreferredEffect, false) as MemoryStream;
                var bytes = stream == null ? null : stream.ToArray();
                return bytes != null && bytes.Length >= 4 && (BitConverter.ToInt32(bytes, 0) & 3) == 1;
            }
            catch { return false; }
        }

        internal static DataObject Export(string[] paths)
        {
            var data = new DataObject();
            paths = paths.Where(FileActions.Exists).ToArray();
            if (paths.Length == 0) return data;
            data.SetData(DataFormats.FileDrop, paths, true);
            data.SetData(PreferredEffect, new MemoryStream(BitConverter.GetBytes(1), false), false);
            // CF_HDROP serves path-based targets. Explorer-style targets can
            // also request the native item IDs relative to the Shell desktop.
            try
            {
                var items = paths.Select(ItemId).ToArray();
                var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                {
                    int offset = 4 * (items.Length + 2);
                    writer.Write(items.Length);
                    writer.Write(offset);
                    offset += 2;
                    foreach (byte[] item in items) { writer.Write(offset); offset += item.Length; }
                    writer.Write((ushort)0);
                    foreach (byte[] item in items) writer.Write(item);
                }
                stream.Position = 0;
                data.SetData(ShellItems, stream, false);
            }
            catch (COMException) { }
            return data;
        }

        static byte[] ItemId(string path)
        {
            IntPtr item;
            uint attributes;
            int result = SHParseDisplayName(path, IntPtr.Zero, out item, 0, out attributes);
            try
            {
                if (result < 0) Marshal.ThrowExceptionForHR(result);
                if (item == IntPtr.Zero) throw new COMException("无法读取文件的 Shell 标识。");
                var bytes = new byte[ILGetSize(item)];
                Marshal.Copy(item, bytes, 0, bytes.Length);
                return bytes;
            }
            finally { if (item != IntPtr.Zero) Marshal.FreeCoTaskMem(item); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string path, IntPtr bindContext, out IntPtr item, uint attributesIn, out uint attributesOut);
        [DllImport("shell32.dll")]
        static extern int ILGetSize(IntPtr item);
    }
}
