using System;
using System.IO;
using System.Windows.Media.Imaging;
namespace DeskShelf
{
    internal static class ShellIconTests
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            var large = ShellIcons.Get(root, true, 128) as BitmapSource; var small = ShellIcons.Get(root, true, 32) as BitmapSource;
            check(large != null && large.PixelWidth >= 128 && large.PixelHeight >= 128, "folder icons load native high-resolution Shell artwork rather than a stretched 32-pixel bitmap");
            check(small != null && small.PixelWidth == 32 && !Object.ReferenceEquals(small, large) && Object.ReferenceEquals(large, ShellIcons.Get(root, true, 128)), "icon caching separates display resolutions and reuses only matching sizes");
            var scaled = ShellIcons.Get(root, true, 56) as BitmapSource; check(scaled != null && scaled.PixelWidth == 56 && scaled.PixelHeight == 56, "175-percent scaling receives an exact 56-pixel icon without a second resize");
            var text = ShellIcons.Get(Path.Combine(root, "示例.txt"), false, 96) as BitmapSource;
            check(text != null && text.PixelWidth >= 64 && text.IsFrozen, "document icons retain enough physical pixels for scaled desktops and are safe across refresh threads");
            string app = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName, explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            var own = ShellIcons.Get(app, false, 96); var other = ShellIcons.Get(explorer, false, 96);
            check(own != null && other != null && !Object.ReferenceEquals(own, other), "executables use their own icons instead of sharing one generic exe icon");
            foreach(int pixels in new[]{16,28,36})
            {
                using(var icon=DesktopUi.TrayIcon(pixels))using(var bitmap=icon.ToBitmap())
                {
                    int left=pixels,right=-1;
                    for(int y=0;y<bitmap.Height;y++)for(int x=0;x<bitmap.Width;x++)if(bitmap.GetPixel(x,y).A>=96){left=Math.Min(left,x);right=Math.Max(right,x);}
                    check(icon.Width==pixels && icon.Height==pixels && right-left+1>=pixels*.86,"tray icon selects a native "+pixels+"px frame whose visible object fills the available width");
                    check(bitmap.GetPixel(0,0).A<2 && bitmap.GetPixel(pixels-1,0).A<2 && bitmap.GetPixel(0,pixels-1).A<2 && bitmap.GetPixel(pixels-1,pixels-1).A<2,
                        "the "+pixels+"px rounded icon has transparent corners without a square background");
                    check(bitmap.GetPixel((int)(pixels*.85),(int)(pixels*.18)).A<128,
                        "the "+pixels+"px gray organizer has transparent space around its silhouette");
                    bitmap.Save(Path.Combine(root,"app-icon-tray-"+pixels+".png"),System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
    }
}
