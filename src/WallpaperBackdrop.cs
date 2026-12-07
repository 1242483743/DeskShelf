using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DeskShelf
{
    // Each application instance decodes and blurs the wallpaper once per
    // desktop revision. The panes share frozen images but sample separately.
    internal sealed class WallpaperCache : IDisposable
    {
        readonly Dispatcher dispatcher;
        bool subscribed, loading, disposed;
        int revision;
        internal WallpaperTile[] Tiles { get; private set; }
        internal event Action Changed;

        internal WallpaperCache(Dispatcher dispatcher) { this.dispatcher = dispatcher; }

        internal void EnsureLoaded()
        {
            if (disposed || loading || Tiles != null) return;
            if (!subscribed)
            {
                SystemEvents.DisplaySettingsChanged += Invalidate;
                SystemEvents.UserPreferenceChanged += PreferencesChanged;
                subscribed = true;
            }
            loading = true;
            int requestRevision = revision;
            var worker = new Thread(delegate()
            {
                WallpaperTile[] result;
                try { result = WallpaperTiles.Load(); }
                catch (Exception error)
                {
                    System.Diagnostics.Trace.WriteLine("Wallpaper unavailable: " + error.Message);
                    result = new WallpaperTile[0];
                }
                if (dispatcher.HasShutdownStarted) return;
                dispatcher.BeginInvoke(new Action(delegate
                {
                    if (disposed) return;
                    loading = false;
                    if (requestRevision == revision) Tiles = result;
                    NotifyChanged();
                }));
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        void PreferencesChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.General ||
                e.Category == UserPreferenceCategory.Accessibility) Invalidate(sender, e);
        }

        void Invalidate(object sender, EventArgs e)
        {
            if (dispatcher.HasShutdownStarted) return;
            dispatcher.BeginInvoke(new Action(delegate
            {
                if (disposed) return;
                revision++;
                Tiles = null;
                NotifyChanged();
            }));
        }

        void NotifyChanged() { if (Changed != null) Changed(); }

        public void Dispose()
        {
            disposed = true;
            if (subscribed)
            {
                SystemEvents.DisplaySettingsChanged -= Invalidate;
                SystemEvents.UserPreferenceChanged -= PreferencesChanged;
                subscribed = false;
            }
            Changed = null;
            Tiles = null;
        }
    }

    internal sealed class WallpaperBackdrop
    {
        readonly WallpaperCache cache;
        readonly Window window;
        readonly Border card;
        readonly Func<bool> embedded, previewingMove;
        HwndSource source;
        WallpaperTile[] sampledTiles;
        Brush tint, composite;
        Rect sampledRect;
        double opacity = 1;
        bool dark, glass, queued, closed;

        internal WallpaperBackdrop(WallpaperCache cache, Window window, Border card, Func<bool> embedded, Func<bool> previewingMove)
        {
            this.cache = cache;
            this.window = window;
            this.card = card;
            this.embedded = embedded;
            this.previewingMove = previewingMove;
            cache.Changed += Request;
            window.SourceInitialized += delegate
            {
                source = PresentationSource.FromVisual(window) as HwndSource;
                if (source != null) source.AddHook(WindowMessage);
            };
            window.IsVisibleChanged += delegate { Request(); };
            card.SizeChanged += delegate { Request(); };
            window.Closed += delegate { Close(); };
        }

        internal void SetMaterial(bool glass, bool dark, double opacity)
        {
            this.glass = glass;
            this.dark = dark;
            this.opacity = opacity;
            tint = (Brush)window.Resources["SurfaceBrush"];
            UseTint();
            Refresh();
        }

        IntPtr WindowMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0047 || message == 0x007D || message == 0x02E0 || message == 0x001A) Request();
            return IntPtr.Zero;
        }

        internal void Request()
        {
            if (closed || queued || window.Dispatcher.HasShutdownStarted || (!glass && composite == null)) return;
            queued = true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                queued = false;
                Refresh();
            }));
        }

        void Refresh()
        {
            if (closed || previewingMove()) return;
            if (!glass || SystemParameters.HighContrast || !window.IsVisible || !embedded() || tint == null)
            {
                if (composite != null) UseTint();
                return;
            }
            cache.EnsureLoaded();
            var tiles = cache.Tiles;
            if (tiles == null || tiles.Length == 0 || card.ActualWidth <= 0 || card.ActualHeight <= 0 ||
                PresentationSource.FromVisual(card) == null)
            {
                if (composite != null) UseTint();
                return;
            }

            Rect physical;
            try
            {
                using (new Native.PhysicalDpiScope())
                    physical = new Rect(card.PointToScreen(new Point()), card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight)));
            }
            catch (InvalidOperationException) { if (composite != null) UseTint(); return; }

            if (composite != null && sampledTiles == tiles && sampledRect == physical) return;
            var next = Compose(tint, tiles, physical, (dark ? .23 : .32) + (1 - opacity) * .20);
            if (next == null) { if (composite != null) UseTint(); return; }
            sampledTiles = tiles;
            sampledRect = physical;
            composite = next;
            card.Background = next;
            card.Opacity = 1;
        }

        void UseTint()
        {
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            card.Opacity = opacity;
            composite = null;
            sampledTiles = null;
        }

        internal IDisposable TintDuringCapture()
        {
            if (composite == null || card.Background != composite) return null;
            return new PreviewTint(card, tint);
        }

        sealed class PreviewTint : IDisposable
        {
            readonly Border card;
            readonly Brush oldBackground;
            internal PreviewTint(Border card, Brush tint)
            {
                this.card = card;
                oldBackground = card.Background;
                card.Background = tint;
            }
            public void Dispose() { card.Background = oldBackground; }
        }

        internal static Brush Compose(Brush tint, WallpaperTile[] tiles, Rect screen, double blend)
        {
            if (screen.Width <= 0 || screen.Height <= 0) return null;
            var group = new DrawingGroup();
            bool hasImage = false;
            using (DrawingContext drawing = group.Open())
            {
                drawing.DrawRectangle(tint, null, new Rect(0, 0, screen.Width, screen.Height));
                drawing.PushOpacity(blend);
                foreach (WallpaperTile tile in tiles)
                {
                    var plane = new Rect(tile.Bounds.X, tile.Bounds.Y, tile.Bounds.Width, tile.Bounds.Height);
                    Rect visible = Rect.Intersect(plane, screen);
                    if (visible.IsEmpty || visible.Width <= 0 || visible.Height <= 0) continue;
                    visible.Offset(-screen.X, -screen.Y);
                    plane.Offset(-screen.X, -screen.Y);
                    drawing.PushClip(new RectangleGeometry(visible));
                    drawing.DrawImage(tile.Image, plane);
                    drawing.Pop();
                    hasImage = true;
                }
                drawing.Pop();
            }
            if (!hasImage) return null;
            var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        void Close()
        {
            closed = true;
            cache.Changed -= Request;
            if (source != null && !source.IsDisposed) source.RemoveHook(WindowMessage);
        }
    }
}
