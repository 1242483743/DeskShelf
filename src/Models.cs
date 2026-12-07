using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace DeskShelf
{
    [DataContract] public sealed class MonitorPlacement
    {
        [DataMember] public string DeviceName;
        [DataMember] public int OffsetX, OffsetY;
        [DataMember] public double Width, Height;
    }
    [DataContract] public class ShelfBox
    {
        internal const double DefaultWidth = 360, DefaultHeight = 420;
        [DataMember] public string Id = Guid.NewGuid().ToString("N");
        [DataMember] public string Name = "新收纳盒";
        [DataMember] public bool Sync;
        [DataMember] public bool FolderView;
        public bool UsesFolder { get { return Sync || FolderView; } }
        public string ModeText { get { return FolderView ? "文件夹收纳" : Sync ? "同步收纳" : "映射收纳"; } }
        [DataMember] public string Folder = "";
        [DataMember] public string Color = "#496456";
        [DataMember] public bool CustomColor;
        [DataMember] public bool ManagedFolder;
        [DataMember] public bool UserSelectedFolder;
        [DataMember] public string ManagedRoot = "";
        public string DisplayName { get { return String.IsNullOrWhiteSpace(Name) ? FolderView && !String.IsNullOrEmpty(Folder) ? Path.GetFileName(Folder.TrimEnd('\\')) : "未命名" : Name; } }
        [DataMember] public bool Collapsed;
        [DataMember] public string Sort = "name";
        [DataMember] public List<string> ManualOrder = new List<string>();
        [DataMember] public List<string> Links = new List<string>();
        [DataMember] public bool HasPlacement;
        [DataMember] public double X, Y, Width = DefaultWidth, Height = DefaultHeight;
        [DataMember] public bool Desktop = true, Locked;
        [DataMember] public double Opacity = 1;
        [DataMember] public int TileWidth = 84;
        [DataMember] public int IconSize = 32;
        [DataMember] public int? HorizontalGap, VerticalGap;
        [DataMember] public bool FitIconsToPage;
        [DataMember] public string LastMonitorDevice;
        [DataMember] public string PreferredMonitorDevice;
        [DataMember] public List<MonitorPlacement> Placements = new List<MonitorPlacement>();
        public ShelfBox Copy() { var b = (ShelfBox)MemberwiseClone(); b.Links = new List<string>(Links); b.ManualOrder = new List<string>(ManualOrder ?? new List<string>()); b.Placements = (Placements ?? new List<MonitorPlacement>()).Select(p => new MonitorPlacement { DeviceName = p.DeviceName, OffsetX = p.OffsetX, OffsetY = p.OffsetY, Width=p.Width, Height=p.Height }).ToList(); return b; }
    }
    [DataContract] public class UndoEntry
    {
        [DataMember] public string BoxId;
        [DataMember] public string Source;
        [DataMember] public string Destination;
        [DataMember] public bool Mapping;
        [DataMember] public bool Copy;
        [DataMember(EmitDefaultValue = false)] public int? RemovedMappingIndex;
        [DataMember(EmitDefaultValue = false)] public int? RemovedMappingOrderIndex;
        internal UndoEntry Snapshot() { return (UndoEntry)MemberwiseClone(); }
    }
    [DataContract] public class ShelfState
    {
        [DataMember] public int Version = 1;
        [DataMember] public List<ShelfBox> Boxes = new List<ShelfBox>();
        [DataMember] public List<UndoEntry> Undo = new List<UndoEntry>();
        [DataMember] public bool Desktop;
        [DataMember] public bool Locked;
        [DataMember] public bool Dark;
        [DataMember] public bool ConfirmMoves;
        [DataMember] public string ThemeId = ThemeCatalog.DefaultId;
        [DataMember(EmitDefaultValue = false)] public bool FrostedGlass;
        [DataMember] public bool ReduceMotion;
        [DataMember] public bool DesktopDefaultsApplied;
        [DataMember] public bool? SizeSnapEnabled;
        [DataMember] public bool? MoveSnapEnabled;
        [DataMember] public bool? DeskTodoSnapEnabled;
        [DataMember] public bool StartOnSecondaryOnly;
        [DataMember] public string SecondaryDeviceName;
        [DataMember] public double Opacity = 1;
        [DataMember] public double X = -99999, Y = -99999, Width = 420, Height = 650;
        public static ShelfState Create(string root, string automaticRoot = null)
        {
            var s = new ShelfState(); string storage = automaticRoot ?? Path.Combine(root, "收纳文件");
            foreach (string name in new[] { "常用", "收件箱" }) { string folder = Path.Combine(storage, name); Directory.CreateDirectory(folder); s.Boxes.Add(new ShelfBox { Name = name, Sync = name == "收件箱", Folder = folder, ManagedFolder = true, ManagedRoot = storage }); }
            return s;
        }
    }
    public sealed partial class Store
    {
        public readonly string Root;
        public readonly string FileName;
        public string RecoveryMessage;
        private readonly object gate = new object();
        public Store(string root) { Root = CanonicalRoot(root); Directory.CreateDirectory(Root); FileName = Path.Combine(Root, "settings.json"); }
        internal ShelfState ReadBytes(byte[] bytes)
        {
            using (var f = new MemoryStream(bytes, false))
            {
                var s = (ShelfState)new DataContractJsonSerializer(typeof(ShelfState)).ReadObject(f);
                if (s == null || s.Version != 1 || s.Boxes == null) throw new InvalidDataException("不支持的配置格式");
                s.Boxes = s.Boxes.Where(b => b != null).ToList();
                foreach (var b in s.Boxes) { if (b.Links == null) b.Links = new List<string>(); if (String.IsNullOrEmpty(b.Id)) b.Id = Guid.NewGuid().ToString("N"); }
                foreach (var b in s.Boxes)
                {
                    b.ManualOrder = IconOrdering.Clean(b.ManualOrder);
                    if (b.Placements == null) b.Placements = new List<MonitorPlacement>();
                    b.Width = b.Width < 240 || Double.IsNaN(b.Width) || Double.IsInfinity(b.Width) ? 360 : Math.Min(1400, b.Width);
                    b.Height = b.Height < 160 || Double.IsNaN(b.Height) || Double.IsInfinity(b.Height) ? 420 : Math.Min(1600, b.Height);
                    b.Opacity = b.Opacity < .3 || b.Opacity > 1 || Double.IsNaN(b.Opacity) ? 1 : b.Opacity;
                    if (b.TileWidth != 68 && b.TileWidth != 84 && b.TileWidth != 104) b.TileWidth = 84;
                    if (b.IconSize != 24 && b.IconSize != 32 && b.IconSize != 40) b.IconSize = b.TileWidth == 68 ? 24 : b.TileWidth == 104 ? 40 : 32;
                    if(b.HorizontalGap.HasValue)b.HorizontalGap=TileLayout.ClampGap(b.HorizontalGap.Value);
                    if(b.VerticalGap.HasValue)b.VerticalGap=TileLayout.ClampGap(b.VerticalGap.Value);
                    foreach(var placement in b.Placements){if(!WindowGeometry.ValidSize(placement.Width,placement.Height)){placement.Width=b.Width;placement.Height=b.Height;}placement.Width=Math.Max(240,Math.Min(1400,placement.Width));placement.Height=Math.Max(180,Math.Min(1600,placement.Height));}
                    if (Double.IsNaN(b.X) || Double.IsInfinity(b.X) || Double.IsNaN(b.Y) || Double.IsInfinity(b.Y)) b.HasPlacement = false;
                }
                if (s.Undo == null) s.Undo = new List<UndoEntry>();
                s.ThemeId = ThemeCatalog.Normalize(s.ThemeId);
                s.Width = Valid(s.Width, 350, 1000, 420); s.Height = Valid(s.Height, 380, 1600, 650); s.Opacity = Valid(s.Opacity, .65, 1, 1);
                if (Double.IsNaN(s.X) || Double.IsInfinity(s.X)) s.X = -99999;
                if (Double.IsNaN(s.Y) || Double.IsInfinity(s.Y)) s.Y = -99999;
                return s;
            }
        }
        private static double Valid(double v, double min, double max, double fallback) { return Double.IsNaN(v) || Double.IsInfinity(v) ? fallback : Math.Max(min, Math.Min(max, v)); }
        public ShelfState Load()
        {
            return LoadRecoverable();
        }
        public void Save(ShelfState state)
        {
            lock (gate)
            {
                SaveVerified(state);
            }
        }
    }
    public class ShelfItem
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public string Detail { get; set; }
        public string Glyph { get; set; }
        public System.Windows.Media.ImageSource Icon { get; set; }
        public bool Missing { get; set; }
        public bool Directory { get; set; }
        public DateTime Modified { get; set; }
        public static ShelfItem FromPath(string path, int iconPixels = 96)
        {
            var item = new ShelfItem { Path = path, Name = System.IO.Path.GetFileName(path.TrimEnd('\\')), Glyph = "\uE8A5" };
            if (String.IsNullOrEmpty(item.Name)) item.Name = path;
            try
            {
                item.Directory = (File.GetAttributes(path) & FileAttributes.Directory) != 0;
                if (item.Directory) { item.Detail = "文件夹"; item.Glyph = "\uE8B7"; item.Modified = System.IO.Directory.GetLastWriteTime(path); }
                else
                {
                    var f = new FileInfo(path); item.Modified = f.LastWriteTime;
                    string ext = f.Extension.TrimStart('.').ToUpperInvariant();
                    item.Detail = (ext.Length == 0 ? "文件" : ext) + "  ·  " + Size(f.Length);
                    if (new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" }.Contains(f.Extension.ToLowerInvariant())) item.Glyph = "\uEB9F";
                    else if (f.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)) item.Glyph = "\uE71D";
                }
            }
            catch (FileNotFoundException) { item.Missing = true; item.Detail = "原文件已移动或不可用"; item.Glyph = "\uE783"; }
            catch (DirectoryNotFoundException) { item.Missing = true; item.Detail = "原文件已移动或不可用"; item.Glyph = "\uE783"; }
            catch { item.Detail = "暂时无法读取文件信息"; }
            item.Icon = ShellIcons.Get(path, item.Directory, iconPixels); return item;
        }
        private static string Size(long n) { if (n < 1024) return n + " B"; if (n < 1048576) return (n / 1024d).ToString("0.#") + " KB"; if (n < 1073741824) return (n / 1048576d).ToString("0.#") + " MB"; return (n / 1073741824d).ToString("0.#") + " GB"; }
    }
}
