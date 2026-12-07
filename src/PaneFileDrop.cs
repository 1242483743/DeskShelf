using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskShelf
{
    internal enum PaneDropAction { Reject, Reorder, Link, Copy, Move }

    internal static class PaneDropPolicy
    {
        internal static bool FolderCenter(Rect tile, Point point)
        {
            if (tile.IsEmpty) return false;
            tile.Inflate(-tile.Width * .20, 0);
            return tile.Contains(point);
        }

        internal static PaneDropAction Choose(ShelfBox box, bool folderTarget, bool own, bool inside, bool hasPaths,
            bool virtualFiles, bool moveByDefault, DragDropEffects allowed, DragDropKeyStates keys)
        {
            if (own && !folderTarget)
                return inside && (allowed & DragDropEffects.Move) != 0 ? PaneDropAction.Reorder : PaneDropAction.Reject;
            if (!hasPaths && !virtualFiles) return PaneDropAction.Reject;
            bool canCopy = (allowed & DragDropEffects.Copy) != 0;
            if (!folderTarget && !box.UsesFolder && hasPaths && !virtualFiles)
                return (allowed & (DragDropEffects.Link | DragDropEffects.Copy)) != 0 ? PaneDropAction.Link : PaneDropAction.Reject;
            if (!canCopy) return PaneDropAction.Reject;
            bool forceCopy = (keys & DragDropKeyStates.ControlKey) != 0;
            bool forceMove = (keys & DragDropKeyStates.ShiftKey) != 0;
            return !virtualFiles && !forceCopy && (allowed & DragDropEffects.Move) != 0 && (forceMove || moveByDefault)
                ? PaneDropAction.Move : PaneDropAction.Copy;
        }

        internal static DragDropEffects CompletedEffect(PaneDropAction action, DragDropEffects allowed)
        {
            if (action == PaneDropAction.Reorder) return DragDropEffects.Move;
            if (action == PaneDropAction.Link && (allowed & DragDropEffects.Link) != 0) return DragDropEffects.Link;
            // DeskShelf owns the physical move. A Copy acknowledgment prevents an OLE source from deleting the input.
            return action == PaneDropAction.Reject ? DragDropEffects.None : DragDropEffects.Copy;
        }
    }

    internal sealed class DropMoveUndo
    {
        bool moving, requested;

        internal void Begin() { moving = true; }

        internal bool Defer()
        {
            if (!moving) return false;
            requested = true;
            return true;
        }

        internal bool Finish()
        {
            bool undo = requested;
            moving = requested = false;
            return undo;
        }
    }

    internal sealed partial class CollectionWindow
    {
        ListBoxItem folderDropRow;
        readonly DropMoveUndo dropUndo = new DropMoveUndo();

        void InitializeFileDrop(Border surface)
        {
            surface.PreviewDragEnter += PreviewFileDrop;
            surface.PreviewDragOver += PreviewFileDrop;
            surface.PreviewDrop += DropFiles;
            surface.DragLeave += delegate { ClearDropPreview(); };
            Window.Closed += delegate { ClearDropPreview(); };
        }

        ListBoxItem FolderAt(Point point, IconDragPayload payload, bool own)
        {
            if (!InsideIconList(point)) return null;
            var row = ItemsControl.ContainerFromElement(Files, Files.InputHitTest(point) as DependencyObject) as ListBoxItem;
            var item = row == null ? null : row.DataContext as ShelfItem;
            if (item == null || item.Missing || !item.Directory) return null;
            if (payload != null && payload.Paths.Contains(item.Path, StringComparer.OrdinalIgnoreCase)) return null;
            return !own || PaneDropPolicy.FolderCenter(FileTilePanel.Bounds(row, Files), point) ? row : null;
        }

        PaneDropAction PlanDrop(DragEventArgs e, Point point, IconDragPayload payload, ListBoxItem folder, bool paths, bool virtualFiles)
        {
            if (destroyed || app.Busy || app.Exiting || app.ModalDepth > 0 || NameEditing || FileNameEditing) return PaneDropAction.Reject;
            bool own = payload != null && payload.Source == this;
            bool moveByDefault = (folder != null || Box.Sync) && (payload != null ||
                (ShellDragFiles.Offers(e.Data, ShellDragFiles.ShellItems) && !ShellDragFiles.PrefersCopy(e.Data)));
            return PaneDropPolicy.Choose(Box, folder != null, own, InsideIconList(point), paths, virtualFiles, moveByDefault, e.AllowedEffects, e.KeyStates);
        }

        void PreviewFileDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            var payload = ShelfDrag(e.Data);
            Point point = e.GetPosition(Files);
            var folder = FolderAt(point, payload, payload != null && payload.Source == this);
            bool paths = ShellDragFiles.Offers(e.Data, DataFormats.FileDrop);
            var action = PlanDrop(e, point, payload, folder, paths, !paths && VirtualDragFiles.Offers(e.Data));
            e.Effects = action == PaneDropAction.Move ? DragDropEffects.Move : PaneDropPolicy.CompletedEffect(action, e.AllowedEffects);
            if (action == PaneDropAction.Reorder) PreviewIconReorder(point); else ClearIconInsertion();
            SetFolderHighlight(action == PaneDropAction.Copy || action == PaneDropAction.Move ? folder : null);
            var surface = Find<Border>("Surface");
            if (action != PaneDropAction.Reject && action != PaneDropAction.Reorder && folder == null) surface.BorderBrush = Brush("Accent");
            else surface.SetResourceReference(Border.BorderBrushProperty, "SurfaceLineBrush");
        }

        async void DropFiles(object sender, DragEventArgs e)
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            ClearDropPreview();
            var payload = ShelfDrag(e.Data);
            Point point = e.GetPosition(Files);
            var folder = FolderAt(point, payload, payload != null && payload.Source == this);
            bool pathsOffered = ShellDragFiles.Offers(e.Data, DataFormats.FileDrop), virtualOffered = VirtualDragFiles.Offers(e.Data);
            var action = PlanDrop(e, point, payload, folder, pathsOffered, !pathsOffered && virtualOffered);
            if (action == PaneDropAction.Reject) return;
            if (action == PaneDropAction.Reorder)
            {
                CommitIconReorder(payload, point);
                e.Effects = DragDropEffects.Move;
                return;
            }

            try
            {
                string[] paths = new string[0];
                if (pathsOffered)
                {
                    try { paths = ShellDragFiles.Paths(e.Data); }
                    catch { if (!virtualOffered) throw; }
                }
                bool virtualFiles = virtualOffered && !paths.Any(FileActions.Exists);
                var item = folder == null ? null : (ShelfItem)folder.DataContext;
                string targetFolder = item == null ? null : item.Path;
                if (targetFolder != null) FileTransfers.CheckDropFolder(targetFolder);
                if (virtualFiles)
                {
                    if ((e.AllowedEffects & DragDropEffects.Copy) == 0) return;
                    // Extract during the OLE Drop callback, while the source still owns the content streams.
                    if (app.SaveDroppedAttachments(this, targetFolder, e.Data) > 0) e.Effects = DragDropEffects.Copy;
                    return;
                }
                if (paths.Length == 0) { Notify("来源没有提供可收纳的文件。"); return; }
                bool stableCopy = payload == null && !ShellDragFiles.Offers(e.Data, ShellDragFiles.ShellItems) &&
                    (ShellDragFiles.PrefersCopy(e.Data) || (e.AllowedEffects & DragDropEffects.Move) == 0 ||
                     paths.Any(path => FileActions.Inside(path, Path.GetTempPath())));
                action = PlanDrop(e, point, payload, folder, true, stableCopy);
                if (action == PaneDropAction.Reject) return;
                bool linkCopy = stableCopy && folder == null && !Box.UsesFolder;
                var target = item != null ? new ShelfBox { Id = Box.Id, Name = item.Name, Sync = true, Folder = item.Path } : Box;
                bool removeMovedMapping = item != null && payload != null && payload.Source == this && !Box.UsesFolder;
                e.Effects = PaneDropPolicy.CompletedEffect(action, e.AllowedEffects);
                await app.Import(this, target, paths, action == PaneDropAction.Copy, linkCopy, removeMovedMapping, fromDrop: true);
            }
            catch (Exception error) { Notify("拖入未完成：" + error.Message); }
        }

        internal void BeginDropMove()
        {
            dropUndo.Begin();
            IntPtr foreground = Native.GetForegroundWindow();
            // Wait for OLE to release the drag. The card itself stays focusable during the transfer.
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (destroyed || ScreenUnavailable || !Window.IsVisible || Native.GetForegroundWindow() != foreground) return;
                if (!Desktop.IsAttached) Window.Activate();
                Native.SetFocus(Desktop.Handle);
                Find<Border>("Surface").Focus();
            }));
        }

        internal bool FinishDropMove() { return dropUndo.Finish(); }

        void SetFolderHighlight(ListBoxItem row)
        {
            if (row == folderDropRow) return;
            if (folderDropRow != null) folderDropRow.ClearValue(FrameworkElement.TagProperty);
            folderDropRow = row;
            if (row != null) row.Tag = "FolderDropTarget";
        }

        void ClearDropPreview()
        {
            ClearIconInsertion();
            SetFolderHighlight(null);
            Find<Border>("Surface").SetResourceReference(Border.BorderBrushProperty, "SurfaceLineBrush");
        }
    }
}
