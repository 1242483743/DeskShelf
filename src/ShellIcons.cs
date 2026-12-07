using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskShelf
{
    internal static class ShellIcons
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfo
        {
            public IntPtr Icon;
            public int Index;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attributes, out FileInfo info, uint size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("shell32.dll", EntryPoint = "SHGetImageList", PreserveSig = true)] static extern int SHGetImageList(int list, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IImageList imageList);
        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageList
        {
            [PreserveSig] int Add(IntPtr bitmap, IntPtr mask, out int index);
            [PreserveSig] int ReplaceIcon(int index, IntPtr icon, out int result);
            [PreserveSig] int SetOverlayImage(int index, int overlay);
            [PreserveSig] int Replace(int index, IntPtr bitmap, IntPtr mask);
            [PreserveSig] int AddMasked(IntPtr bitmap, uint mask, out int index);
            [PreserveSig] int Draw(IntPtr drawParameters);
            [PreserveSig] int Remove(int index);
            [PreserveSig] int GetIcon(int index, uint flags, out IntPtr icon);
        }
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        internal static int PixelSize(int pixels) { return Math.Max(16, Math.Min(256, pixels)); }
        public static ImageSource Get(string path, bool folder, int pixels = 96)
        {
            int size = PixelSize(pixels); string extension;
            try { extension = Path.GetExtension(path); } catch { extension = ""; }
            bool individual = !folder && (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) || extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || extension.Equals(".ico", StringComparison.OrdinalIgnoreCase)) && File.Exists(path);
            string key = size + "|" + (folder ? "folder" : individual ? Path.GetFullPath(path) + "|" + File.GetLastWriteTimeUtc(path).Ticks : extension);
            lock (cache)
            {
                ImageSource existing; if (cache.TryGetValue(key, out existing)) return existing;
                FileInfo info = new FileInfo();
                int com = CoInitializeEx(IntPtr.Zero, 0);
                try
                {
                    string query = individual ? path : folder ? "folder" : "file" + extension; uint attributes = folder ? 0x10u : 0x80u, flags = individual ? 0u : 0x10u;
                    if (SHGetFileInfo(query, attributes, out info, (uint)Marshal.SizeOf(typeof(FileInfo)), 0x4000u | flags) == IntPtr.Zero) return null;
                    BitmapSource image = FromImageList(info.Index, size > 32 ? 4 : 2);
                    if (image == null) { SHGetFileInfo(query, attributes, out info, (uint)Marshal.SizeOf(typeof(FileInfo)), 0x100u | flags); if (info.Icon == IntPtr.Zero) return null; image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
                    image = Fit(image, size);
                    if (cache.Count < 256) cache[key] = image; return image;
                }
                catch { return null; }
                finally { if (info.Icon != IntPtr.Zero) DestroyIcon(info.Icon); if (com >= 0) CoUninitialize(); }
            }
        }
        static BitmapSource FromImageList(int index, int kind)
        {
            IImageList list = null; IntPtr icon = IntPtr.Zero;
            try { Guid iid = typeof(IImageList).GUID; if (SHGetImageList(kind, ref iid, out list) != 0 || list == null || list.GetIcon(index, 1, out icon) != 0 || icon == IntPtr.Zero) return null; return Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
            catch { return null; }
            finally { if (icon != IntPtr.Zero) DestroyIcon(icon); if (list != null) Marshal.ReleaseComObject(list); }
        }
        static BitmapSource Fit(BitmapSource source, int size)
        {
            source = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0); int width = source.PixelWidth, height = source.PixelHeight; byte[] pixels = new byte[width * height * 4]; source.CopyPixels(pixels, width * 4, 0);
            int left = width, top = height, right = -1, bottom = -1;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) if (pixels[(y * width + x) * 4 + 3] > 8) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
            if (right >= left && right - left + 1 < width * .75 && bottom - top + 1 < height * .75)
            {
                int side = Math.Min(Math.Min(width, height), Math.Max(right - left + 1, bottom - top + 1) + 2); left = Math.Max(0, Math.Min(width - side, left - 1)); top = Math.Max(0, Math.Min(height - side, top - 1)); source = new CroppedBitmap(source, new Int32Rect(left, top, side, side));
            }
            int target = Math.Min(size, Math.Max(source.PixelWidth, source.PixelHeight));
            if (source.PixelWidth != target || source.PixelHeight != target) source = new TransformedBitmap(source, new ScaleTransform((double)target / source.PixelWidth, (double)target / source.PixelHeight));
            width = source.PixelWidth; height = source.PixelHeight; pixels = new byte[width * height * 4]; source.CopyPixels(pixels, width * 4, 0); var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4); result.Freeze(); return result;
        }
    }
}
