using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DeskShelf
{
    internal sealed partial class ShelfApp
    {
        internal readonly List<CollectionWindow> Windows = new List<CollectionWindow>();
        internal readonly WallpaperCache Wallpaper;
        internal ShelfState State { get { return Program.State; } }
        internal bool Busy, Exiting;
        internal int ModalDepth;
        readonly Forms.NotifyIcon tray;
        readonly DispatcherTimer pulse, saveTimer;
        Window launcher;
        internal MainCenter Center;
        bool qaStartup;
        bool displayRestorePending;
        internal CollectionWindow RecreateForeground(CollectionWindow old)
        {
            int index = Windows.IndexOf(old); if (index < 0 || Exiting) return null;
            var next = new CollectionWindow(this, old.Box); next.ForegroundPreview = old.Box.Desktop; Windows[index] = next; old.Destroy(); next.Window.Show(); next.EnsureVisible(); next.ApplyFold(); next.Refresh();
            if (Center != null) Center.Refresh(); return next;
        }
        internal CollectionWindow RecreateDesktop(CollectionWindow old)
        {
            int index = Windows.IndexOf(old); if (index < 0 || Exiting) return null;
            old.Box.Desktop = true; var next = new CollectionWindow(this, old.Box, true); Windows[index] = next; old.Destroy(); next.Window.Show(); next.EnsureVisible(); next.ApplyFold(); next.Refresh();
            if (Center != null) Center.Refresh(); SaveSoon(); return next;
        }
        internal void OpenMain() { if (Exiting) return; if (Center == null) Center = new MainCenter(this); Center.Show(); }
        internal void OpenGlobalSettings() { if (Exiting || Busy) return; if (Center == null) Center = new MainCenter(this); Center.OpenSettings(); }
        internal void OpenContentSettings(CollectionWindow pane)
        {if(Exiting || Busy || !Windows.Contains(pane))return;if(Center==null)Center=new MainCenter(this);Center.OpenSettings(pane.Box.Id);Center.OpenCategory("收纳内容");}
        public ShelfApp()
        {
            Wallpaper = new WallpaperCache(Dispatcher.CurrentDispatcher);
            tray = new Forms.NotifyIcon { Text = "DeskShelf · 桌面收纳", Icon = DesktopUi.TrayIcon(), Visible = true };
            tray.MouseUp += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Right) Dispatch(delegate { TrayPopup.Show(this); }); };
            tray.DoubleClick += delegate { Dispatch(OpenMain); };
            pulse = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            pulse.Tick += delegate
            {
                if (Exiting) return;
                string exitRequest = Path.Combine(Program.Store.Root, "exit.request");
                if (File.Exists(exitRequest) && !Busy && ModalDepth == 0) { File.Delete(exitRequest); Exit(); return; }
                if (Program.Wake.WaitOne(0)) { ShowAll(); OpenMain(); }
                if (Busy || ModalDepth > 0) return;
                if (displayRestorePending && !Windows.Any(window=>window.GestureActive || window.NameEditing || window.FileNameEditing)) ApplyDisplayChange();
                foreach (var w in Windows.ToArray()) if (w.Box.Desktop && !w.ForegroundPreview && !w.NameEditing && !w.FileNameEditing && w.Window.IsVisible && !w.GestureActive && !w.Desktop.IsAttached) w.Embed();
            };
            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; saveTimer.Tick += delegate { saveTimer.Stop(); Save(); };
        }
        void Dispatch(Action action) { Application.Current.Dispatcher.BeginInvoke(action); }
        public void Start()
        {
            if(!Program.Qa)
            {
                int upgraded=ManagedFolders.UpgradeLegacyOwnedFolders(State,Program.Store.Root,Program.CollectionRoot);
                string warning=ManagedFolders.RepairOwnedFolderNames(Program.Store,State);
                if(upgraded>0)Save();if(warning!=null)Program.Store.RecoveryMessage=warning;
            }
            RestoreMonitorLayouts(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
            if (!State.DesktopDefaultsApplied) { foreach (var box in State.Boxes) box.Desktop = true; State.DesktopDefaultsApplied = true; }
            foreach (var box in State.Boxes) AddWindow(box);
            if (Windows.Count == 0) ShowLauncher();
            if (Program.Background && !Program.Qa)
            { foreach (var w in Windows.ToArray().Where(pane => !pane.ScreenUnavailable)) { if (w.Box.Desktop) w.Embed(); else w.Window.Hide(); } }
            else if (Program.Qa) { foreach (var w in Windows.Where(pane => !pane.ScreenUnavailable)) w.ShowForeground(); } else ShowAll();
            pulse.Start();
            if (!Program.Background && !Program.Qa) OpenMain();
            if (Program.Store.RecoveryMessage != null && Windows.Count > 0) Windows[0].Notify(Program.Store.RecoveryMessage);
        }
        internal CollectionWindow AddWindow(ShelfBox box, Native.MonitorArea initial = null)
        {
            var monitor = DisplayPlacement.Assigned(box, Native.PhysicalMonitors(), initial);
            if (monitor != null && !box.HasPlacement)
            {
                int index = Windows.Count(pane => DisplayPlacement.SameDisplay(DisplayPlacement.Preferred(pane.Box), monitor.DeviceName));
                DisplayPlacement.Restore(box, new[] { monitor }, monitor, index);
            }
            var window = new CollectionWindow(this, box, box.Desktop && !Program.Qa); Windows.Add(window);
            window.ApplyFold();
            if (monitor == null)
            {
                window.ScreenUnavailable = true;
                window.ResumeOnScreen = !Program.Background || box.Desktop;
                return window;
            }
            window.Window.Show();
            window.ApplyScreenPlacement(monitor);
            if (String.IsNullOrEmpty(DisplayPlacement.Preferred(box))) window.Remember();
            window.Refresh(); return window;
        }

        internal Native.MonitorArea CurrentDisplay(CollectionWindow pane = null)
        {
            if (pane != null) return DisplayPlacement.Assigned(pane.Box, Native.PhysicalMonitors(), null);
            Native.Rect rect;
            if (Center != null && Center.Window.IsVisible && Native.PhysicalWindowRect(new WindowInteropHelper(Center.Window).Handle, out rect)) return Native.MonitorFor(rect);
            return CursorDisplay();
        }
        static Native.MonitorArea CursorDisplay() { Native.Point cursor; Native.GetPhysicalCursorPos(out cursor); return Native.MonitorAt(cursor); }

        internal CollectionWindow[] OnDisplay(Native.MonitorArea monitor)
        {
            return monitor == null ? new CollectionWindow[0] : Windows.Where(pane => !pane.ScreenUnavailable &&
                DisplayPlacement.SameDisplay(DisplayPlacement.Preferred(pane.Box), monitor.DeviceName)).ToArray();
        }

        internal void ShowAll()
        {
            if (Exiting) return;
            foreach (var window in Windows.ToArray())
            {
                if (window.ScreenUnavailable) window.ResumeOnScreen = true;
                else window.Reveal();
            }
            if (Windows.Count == 0) ShowLauncher(); Save();
        }
        internal void ArrangeAll() { ArrangeDisplay(CurrentDisplay()); }
        internal void ArrangeAtCursor() { ArrangeDisplay(CursorDisplay()); }
        internal void MoveOfflinePaneHere(CollectionWindow pane)
        {
            if (Busy || Exiting || !pane.ScreenUnavailable || !Windows.Contains(pane)) return;
            var monitor = CurrentDisplay();
            if (monitor == null) return;
            DisplayPlacement.Restore(pane.Box, new[] { monitor }, monitor, OnDisplay(monitor).Length);
            var rect = WindowGeometry.Fit((int)pane.Box.X, (int)pane.Box.Y, pane.Box.Width,
                pane.Box.Collapsed ? CollectionWindow.FoldHeight : pane.Box.Height, monitor.Scale, monitor.Work);
            DisplayPlacement.Capture(pane.Box, monitor, rect, true);
            pane.ScreenUnavailable = false;
            pane.ResumeOnScreen = false;
            pane.ApplyScreenPlacement(monitor);
            pane.Reveal();
            if (Center != null) Center.Refresh();
            Save();
        }
        internal void ArrangeDisplay(Native.MonitorArea monitor)
        {
            if (Busy || Exiting || monitor == null) return;
            var panes = OnDisplay(monitor).Where(pane => !pane.Box.Locked).ToArray();
            if (panes.Length == 0) return;
            int width = panes.Max(pane => (int)Math.Round(pane.Box.Width * monitor.Scale));
            int height = panes.Max(pane => (int)Math.Round((pane.Box.Collapsed ? CollectionWindow.FoldHeight : pane.Box.Height) * monitor.Scale));
            for (int i = 0; i < panes.Length; i++)
            {
                var pane = panes[i];
                var rect = DisplayPlacement.Arrange(pane.Box, monitor, i, width, height);
                pane.Box.X = rect.Left; pane.Box.Y = rect.Top;
                DisplayPlacement.Capture(pane.Box, monitor, rect);
                pane.ApplyScreenPlacement(monitor);
            }
            Save();
        }
        void ShowLauncher()
        {
            if (launcher == null)
            {
                launcher = Program.LoadWindow("BoxWindow.xaml"); launcher.Title = "DeskShelf · 新建收纳窗"; launcher.Width = 310; launcher.Height = 160; launcher.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                DesktopUi.Apply(launcher, State);
                var body = new StackPanel { Margin = new Thickness(22) }; body.Children.Add(new TextBlock { Text = "桌面收纳", FontSize = 18, Margin = new Thickness(0, 0, 0, 17) });
                var add = new Button { Content = "＋ 新建独立收纳窗" }; add.Click += delegate { Edit(null); }; body.Children.Add(add);
                DesktopUi.Frame(launcher, body);
                launcher.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { if (!Exiting) { e.Cancel = true; launcher.Hide(); } };
            }
            launcher.Show(); launcher.Activate();
        }
        internal void Save()
        { TrySave(); }
        internal bool TrySave()
        {
            try { Program.Store.Save(State); if(Program.Store.BackupWarning!=null && Windows.Count>0)Windows[0].Notify(Program.Store.BackupWarning);LastSaveError=null;return true; }
            catch (Exception e) { LastSaveError=e.Message;if (Windows.Count > 0) Windows[0].Notify("设置保存失败：" + e.Message);return false; }
        }
        internal string LastSaveError;
        async void ShowSaveFailure()
        { if(Program.Qa)return;ModalDepth++;try{OpenMain();await DesktopUi.Confirm(Center.Window,"配置尚未保存","软件将继续运行，请处理后再退出。\n\n"+LastSaveError,"知道了");}finally{ModalDepth--;} }
        internal void SaveSoon() { saveTimer.Stop(); saveTimer.Start(); }
        internal void UnifySizes(CollectionWindow reference)
        {
            if (Busy || Exiting || !Windows.Contains(reference)) return;
            double width = reference.Box.Width, height = reference.Box.Height;
            foreach (var w in OnDisplay(CurrentDisplay(reference))) if (!w.Box.Locked) w.ApplyDimensions(width, height);
            Save();
        }
        internal bool RenameBox(ShelfBox box, string value)
        {
            if (Busy || Exiting || !State.Boxes.Contains(box)) return false;
            try { var draft = box.Copy(); draft.Name = value; ManagedFolders.Prepare(box, draft, box.ManagedFolder || String.IsNullOrEmpty(box.Folder), box.Folder, Program.CollectionRoot, State); ApplyBoxChanges(box, draft); LastBoxError = null; return true; }
            catch (Exception e) { LastBoxError = e.Message; return false; }
        }
        internal string LastBoxError;
        internal ShelfBox ApplyBoxChanges(ShelfBox original, ShelfBox draft)
        {
            var result = ManagedFolders.Commit(Program.Store, State, original, draft); foreach (var w in Windows) w.Rebind(w.Box); if (Center != null) Center.Refresh(); return result;
        }
        internal void ChangeMode(CollectionWindow owner, bool sync)
        {
            if (Busy || Exiting || ModalDepth > 0 || owner.Box.Sync == sync && !owner.Box.FolderView) return;
            try { var box = owner.Box; var draft = box.Copy(); draft.Sync = sync; draft.FolderView = false; ManagedFolders.Prepare(box, draft, box.ManagedFolder || String.IsNullOrEmpty(box.Folder), box.Folder, Program.CollectionRoot, State); ApplyBoxChanges(box, draft); owner.Notify(sync ? "已切换同步收纳。已有映射保留原位，切回映射可查看。" : "已切换映射收纳，文件保留原位。"); }
            catch (Exception e) { owner.Notify("切换未完成：" + e.Message); }
        }
        internal void RenamePane(CollectionWindow target) { target.BeginNameEdit(); }
        internal void Edit(CollectionWindow owner, bool preferFolderView = false, CollectionWindow createFrom = null)
        {
            if (Busy || ModalDepth > 0) return; ModalDepth++;
            var initial = owner == null ? CurrentDisplay(createFrom) : null;
            try
            {
                Window parent = Center != null && Center.Window.IsVisible ? Center.Window : null;
                var dialog = new BoxDialog(parent, owner == null ? null : owner.Box, preferFolderView);
                if (!dialog.Show()) return;
                try
                {
                    var result = ApplyBoxChanges(owner == null ? null : owner.Box, dialog.Result);
                    if (owner == null) { var w = AddWindow(result, initial); w.Reveal(); if (launcher != null) launcher.Hide(); }
                }
                catch (Exception e) { if (owner != null) owner.Notify("保存未完成：" + e.Message); else if (Windows.Count > 0) Windows[0].Notify("创建未完成：" + e.Message); return; }
                if (Center != null) Center.Refresh();
                Save();
            }
            finally { ModalDepth--; }
        }
        internal async void Remove(CollectionWindow window)
        {
            if (Busy || Exiting || ModalDepth > 0 || !Windows.Contains(window)) return; ModalDepth++;
            try
            {
                var parent = Center != null && Center.Window.IsVisible ? Center.Window : window.Desktop.IsAttached ? null : window.Window;
                if (!await DesktopUi.Confirm(parent, "移除收纳窗", "移除“" + window.Box.DisplayName + "”收纳窗？\n所有真实文件和文件夹会保留。", "移除") || Exiting || !Windows.Contains(window)) return;
                State.Boxes.Remove(window.Box); Windows.Remove(window); window.Destroy(); Save(); if (Center != null) Center.Refresh(); if (Windows.Count == 0) OpenMain();
            }
            finally { ModalDepth--; }
        }
        internal void RefreshAll() { if (!Busy) foreach (var w in Windows) w.Refresh(); }
        internal void ThemeChanged() { foreach (var w in Windows) w.ApplyTheme(); if (Center != null) { DesktopUi.Apply(Center.Window, State); Center.ApplyHeaderIcon(); } Save(); }
        internal void SetBusy(bool value)
        {
            Busy = value; foreach (var w in Windows) { w.SetEnabled(!value); w.Window.Cursor = value ? System.Windows.Input.Cursors.Wait : null; }
        }
        internal async Task Import(CollectionWindow owner, ShelfBox box, string[] paths, bool copy = false, bool linkCopy = false, bool removeMovedMapping = false, bool fromDrop = false)
        {
            if (Busy || Exiting || paths == null || paths.Length == 0) return;
            bool move = box.UsesFolder && !copy;
            if (move && State.ConfirmMoves)
            {
                ModalDepth++;
                try { if (!await DesktopUi.Confirm(owner.Window, "移动到“" + box.Name + "”", "将 " + paths.Length + " 个项目移动到：\n" + box.Folder + "\n\n文件真实位置会改变，同名自动改名。", "移动")) return; }
                finally { ModalDepth--; }
            }
            if (Busy || Exiting || !Windows.Contains(owner)) return;
            SetBusy(true); int done = 0, skipped = 0; var errors = new List<string>(); bool journal = false;
            bool movedFolder = false;
            bool dropMove = fromDrop && move, undoAfterDrop = false;
            try
            {
                if (dropMove) owner.BeginDropMove();
                if (linkCopy) EnsureCollectionFolder(box);
                var target = box;
                if (linkCopy || box.FolderView)
                {
                    target = box.Copy(); target.Sync = true; target.FolderView = false;
                }
                if (copy || move) FileTransfers.CheckDropFolder(target.Folder);
                foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    UndoEntry pending = null;
                    List<UndoEntry> previous = null;
                    try
                    {
                        UndoEntry entry;
                        if (copy)
                        {
                            entry = await Task.Run(() => FileTransfers.Copy(target, path));
                            RecordImportedCopy(box, entry, linkCopy, ref journal);
                        }
                        else if (move)
                        {
                            entry = await Task.Run(() => FileActions.Add(target, path, intent => owner.Window.Dispatcher.Invoke(new Action(delegate
                            {
                                pending = intent;
                                if (removeMovedMapping) FileTransfers.RememberMovedMapping(owner.Box, intent);
                                if (!journal) { previous = State.Undo.ToList(); State.Undo.Clear(); }
                                State.Undo.Add(intent);
                                Program.Store.Save(State);
                            }))));
                            if (entry != null)
                            {
                                journal = true;
                                movedFolder |= Directory.Exists(entry.Destination);
                                FileTransfers.RebaseMove(State, entry);
                            }
                        }
                        else
                        {
                            entry = FileActions.Add(box, path, delegate { });
                            if (entry != null) { if (!journal) { State.Undo.Clear(); journal = true; } State.Undo.Add(entry); Program.Store.Save(State); }
                        }
                        if (entry == null) skipped++; else done++;
                    }
                    catch (Exception e)
                    {
                        if (pending != null && FileActions.Exists(pending.Source) && !FileActions.Exists(pending.Destination))
                        {
                            State.Undo.Remove(pending);
                            if (previous != null) State.Undo.AddRange(previous);
                        }
                        else if (pending != null) journal = true;
                        errors.Add(Path.GetFileName(path) + "：" + e.Message);
                    }
                }
                Program.Store.Save(State);
            }
            catch (Exception e) { errors.Add(e.Message); }
            finally
            {
                if (dropMove) undoAfterDrop = owner.FinishDropMove();
                SetBusy(false);
                if (movedFolder) foreach (var pane in Windows) pane.Rebind(pane.Box);
                else RefreshAll();
            }
            owner.Notify("已" + (copy ? "复制 " : move ? "移动 " : "映射 ") + done + " 项" + (skipped > 0 ? "，跳过 " + skipped + " 项" : "") + (errors.Count > 0 ? "。" + String.Join("；", errors.Take(3)) : "。"));
            if (undoAfterDrop && journal) await Undo(owner);
        }
        internal async Task Undo(CollectionWindow owner)
        {
            if (Busy || State.Undo.Count == 0) return; SetBusy(true); int done = 0; var errors = new List<string>();
            bool restoredFolder = false;
            try
            {
                foreach (var entry in State.Undo.ToArray().Reverse())
                {
                    try
                    {
                        if (entry.Copy)
                        {
                            if (FileActions.Exists(entry.Destination)) await Task.Run(() => RecycleFiles.SendOne(entry.Destination));
                            FileActions.Undo(State, entry, delegate { });
                        }
                        else if (entry.Mapping) FileActions.Undo(State, entry);
                        else
                        {
                            await Task.Run(() => FileActions.Undo(State, entry));
                            FileTransfers.RebaseMove(State, entry, true);
                            restoredFolder |= Directory.Exists(entry.Source);
                        }
                        State.Undo.Remove(entry); done++; Program.Store.Save(State);
                    }
                    catch (Exception e) { errors.Add(e.Message); }
                }
            }
            finally
            {
                SetBusy(false);
                if (restoredFolder) foreach (var pane in Windows) pane.Rebind(pane.Box);
                else RefreshAll();
            }
            owner.Notify("已撤销 " + done + " 项。" + String.Join("；", errors.Take(2)));
        }
        internal async Task Recycle(CollectionWindow owner,string[] paths)
        {
            if(Busy || Exiting || ModalDepth>0 || paths==null || paths.Length==0 || !owner.Box.UsesFolder)return;
            SetBusy(true);
            try
            {
                var result=await RecycleFiles.Start(owner.Box.Copy(),paths,owner.Desktop.Handle);
                if(result.Completed.Count>0){State.Undo.Clear();if(!TrySave())result.Errors.Add("设置保存失败："+LastSaveError);}
                owner.Notify("已移入回收站 "+result.Completed.Count+" 项"+(result.Skipped>0 ? "，跳过 "+result.Skipped+" 项" : "")+(result.Cancelled ? "，操作已取消" : "")+"。"+(result.Completed.Count>0 ? "可在回收站还原。" : "")+String.Join("；",result.Errors.Take(2)));
            }
            catch(Exception error){owner.Notify("无法移入回收站："+error.Message);}
            finally{SetBusy(false);RefreshAll();}
        }
        internal bool StartupEnabled() { if (Program.Qa) return qaStartup; using (var key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")) return key != null && key.GetValue("DeskShelf") != null; }
        internal void SetStartup(bool enabled)
        {
            if (Program.Qa) { qaStartup = enabled; return; }
            using (var key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run")) { if (enabled) key.SetValue("DeskShelf", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\" --background"); else key.DeleteValue("DeskShelf", false); }
        }
        internal void ToggleStartup(CollectionWindow owner)
        {
            try { SetStartup(!StartupEnabled()); }
            catch (Exception e) { owner.Notify(e.Message); }
        }
        internal void Exit()
        {
            if (Exiting) return;
            if (Busy) { if (Windows.Count > 0) Windows[0].Notify("文件正在处理，请完成后再退出。"); return; }
            foreach (var w in Windows) if (!w.EndNameEdit(true)) return;
            foreach (var w in Windows) w.Remember(); if(!TrySave()){ShowSaveFailure();return;} Exiting = true;
            pulse.Stop(); saveTimer.Stop();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            TrayPopup.CloseCurrent();
            Wallpaper.Dispose();
            foreach (var w in Windows.ToArray()) w.Destroy(); if (Center != null) Center.Window.Close(); if (launcher != null) launcher.Close(); tray.Dispose(); pulse.Stop(); saveTimer.Stop(); Application.Current.Shutdown();
        }
        void RestoreMonitorLayouts() { RestoreMonitorLayouts(Native.PhysicalMonitors()); }
        void RestoreMonitorLayouts(IList<Native.MonitorArea> monitors)
        {
            var target = State.StartOnSecondaryOnly ? DisplayPlacement.SelectSecondary(monitors, State.SecondaryDeviceName) : null;
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var box in State.Boxes)
            {
                var monitor = DisplayPlacement.Assigned(box, monitors, target);
                if (monitor == null) continue;
                int index;
                counts.TryGetValue(monitor.DeviceName, out index);
                DisplayPlacement.Restore(box, monitors, monitor, index);
                counts[monitor.DeviceName] = index + 1;
            }
        }
        void DisplayChanged(object sender, EventArgs e)
        {
            Dispatch(delegate { if (Exiting) return; displayRestorePending = true; if (!Busy && ModalDepth == 0 && !Windows.Any(window=>window.GestureActive || window.NameEditing || window.FileNameEditing)) ApplyDisplayChange(); });
        }
        void ApplyDisplayChange()
        {
            displayRestorePending = false;
            var monitors = Native.PhysicalMonitors();
            RestoreMonitorLayouts(monitors);
            foreach (var pane in Windows.ToArray())
            {
                var monitor = DisplayPlacement.Assigned(pane.Box, monitors, null);
                if (monitor == null)
                {
                    if (!pane.ScreenUnavailable) pane.ResumeOnScreen = pane.Window.IsVisible;
                    pane.ScreenUnavailable = true;
                    if (pane.Window.IsVisible) pane.Window.Hide();
                    continue;
                }
                bool resume = pane.ScreenUnavailable && pane.ResumeOnScreen;
                pane.ScreenUnavailable = false; pane.ResumeOnScreen = false;
                pane.ApplyScreenPlacement(monitor);
                if (resume) pane.Reveal();
            }
            if (Center != null) Center.Refresh();
            Save();
        }
        internal void EndSession()
        {
            if (Exiting) return; foreach (var w in Windows) w.Remember(); Save(); Exiting = true; pulse.Stop(); saveTimer.Stop(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            Wallpaper.Dispose();
        }
    }
}
