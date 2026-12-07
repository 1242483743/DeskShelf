using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;

namespace DeskShelf
{
    internal static class BatchFeatureTests
    {
        internal static void Run(string root,Action<bool,string> check)
        {
            Geometry(root,check);Rename(root,check);Spacing(root,check);
        }
        static void Geometry(string root,Action<bool,string> check)
        {
            var primary=new Native.MonitorArea{DeviceName="主屏",IsPrimary=true,Scale=1,Bounds=new Rectangle(0,0,1920,1080),Work=new Rectangle(0,0,1920,1040)};
            var side=new Native.MonitorArea{DeviceName="副屏",Scale=1.75,Bounds=new Rectangle(-2560,0,2560,1440),Work=new Rectangle(-2560,0,2560,1400)};
            var upper=new Native.MonitorArea{DeviceName="上屏",Scale=1.5,Bounds=new Rectangle(0,-1440,2560,1440),Work=new Rectangle(0,-1440,2560,1400)};
            var edge=WindowGeometry.Fit(0,0,400,480,1,primary.Work);check(edge.Left==0 && edge.Top==0,"a pane can sit at the work-area edge without an extra ten-pixel inset");
            edge=WindowGeometry.Fit(-9000,9000,400,480,1.75,side.Work);check(edge.Left==-2560 && edge.Bottom==1400 && edge.Right-edge.Left==700,"negative-screen coordinates clamp to the selected screen edges without moving toward its center");
            var fit=WindowGeometry.Fit(100,100,900,1000,1.75,new Rectangle(0,0,640,480));check(fit.Left==100 && fit.Top==0 && fit.Right<=640 && fit.Bottom==480 && Math.Abs((fit.Right-fit.Left)/(double)(fit.Bottom-fit.Top)-.9)<.003,"work-area fitting preserves the preferred aspect ratio and uses the whole work area");
            check(WindowGeometry.At(new[]{primary,side,upper},new Native.Point{X=-1,Y=20})==side && WindowGeometry.At(new[]{primary,side,upper},new Native.Point{X=0,Y=20})==primary && WindowGeometry.At(new[]{primary,side,upper},new Native.Point{X=10,Y=-20})==upper,"monitor choice follows the pointer across horizontal and vertical display boundaries");
            var legacyPosition=new ShelfBox{HasPlacement=true,X=-2000,Y=100,Width=400,Height=480};DisplayPlacement.Restore(legacyPosition,new[]{primary,side},null,0);check(legacyPosition.X==-2000 && legacyPosition.Y==100,"legacy saved coordinates without monitor metadata remain on their original secondary display");
            var anchor=new Native.Rect{Left=100,Top=120,Right=500,Bottom=600};var grab=new Native.Point{X=140,Y=150};var cursor=new Native.Point{X=-1500,Y=180};
            var moved=WindowGeometry.Move(anchor,grab,cursor,1,1.75,400,480,side.Work,false);check(moved.Right-moved.Left==700 && moved.Bottom-moved.Top==840 && moved.Left==-1570 && moved.Top==128,"cross-screen movement retains DIP size and the logical pointer grab offset at 175-percent DPI");
            bool stable=true;foreach(double scale in new[]{1.0,1.25,1.5,1.75,2.25,1.0}){var sample=WindowGeometry.Move(anchor,grab,grab,1,scale,400,480,primary.Work,false);stable&=sample.Right-sample.Left==(int)Math.Round(400*scale);}var returned=WindowGeometry.Move(anchor,grab,grab,1,1,400,480,primary.Work,false);
            check(stable && returned.Left==anchor.Left && returned.Top==anchor.Top && returned.Right==anchor.Right && returned.Bottom==anchor.Bottom,"repeated DPI transitions derive from one gesture origin and do not accumulate geometry drift");
            check(Math.Abs(WindowGeometry.PopupScale(1.5,1.75)*1.75-1.5)<.0001 && WindowGeometry.PopupScale(1.75,1.75)==1,"context menus compensate a desktop host's DPI exactly once on a different-scale monitor");
            var box=new ShelfBox{Width=400,Height=480};DisplayPlacement.Capture(box,side,new Native.Rect{Left=-2200,Top=140,Right=-1500,Bottom=980},true);
            box.Width=300;box.Height=380;DisplayPlacement.Capture(box,primary,new Native.Rect{Left=100,Top=70,Right=400,Bottom=450});DisplayPlacement.Restore(box,new[]{primary,side},null,0);
            check(box.Width==400 && box.Height==480 && box.X==-2200 && box.Y==140,"each screen restores its own saved size and relative position");
            DisplayPlacement.Restore(box,new[]{primary},null,0);check(box.PreferredMonitorDevice=="副屏" && box.Width==300 && box.Height==380 && box.X==100,"a disconnected secondary uses a primary fallback without erasing its preferred screen or saved size");
            DisplayPlacement.Restore(box,new[]{primary,side},null,0);side.Scale=1.25;DisplayPlacement.Restore(box,new[]{primary,side},null,0);var physical=WindowGeometry.Fit((int)box.X,(int)box.Y,box.Width,box.Height,side.Scale,side.Work);
            check(box.Width==400 && box.Height==480 && physical.Right-physical.Left==500 && physical.Bottom-physical.Top==600,"reconnecting a screen or changing its DPI restores logical size with exactly one physical scale conversion");
            check(DeskTools.CrossAppCards.Eligible(1,1,"HwndWrapper[DeskTodo.exe]","DeskTodo",true,false,false) && !DeskTools.CrossAppCards.Eligible(1,1,"HwndWrapper[]","DeskTodo",false,false,false) && !DeskTools.CrossAppCards.Eligible(1,1,"HwndWrapper[]","DeskTodo",true,true,false) && !DeskTools.CrossAppCards.Eligible(0,1,"HwndWrapper[]","DeskTodo 手势预览",true,false,false),"DeskTodo alignment accepts visible todo surfaces and excludes hidden, minimized and gesture windows");
            double x,y;var snap=new MoveSnap(new[]{new MovePeer{Name="DeskTodo",X=500/1.75,Y=200/1.75,Width=700/1.75,Height=910/1.75}},460/1.75,180/1.75,400,480);snap.Apply(503/1.75,202/1.75,10,false,out x,out y);
            check(Math.Round(x*1.75)==500 && Math.Round(y*1.75)==200 && snap.Horizontal.Name=="DeskTodo" && snap.Vertical.Name=="DeskTodo","DeskTodo edge alignment matches physical edges correctly on a mixed-DPI desktop");snap.Apply(503/1.75,202/1.75,20,true,out x,out y);check(Math.Abs(x*1.75-503)<.001 && Math.Abs(y*1.75-202)<.001,"Alt bypass releases DeskTodo alignment just like ordinary pane alignment");
            int frame=0;var frames=new GestureFrames();frames.Queue(delegate{frame=1;});frames.Queue(delegate{frame=2;});frames.Flush();check(frame==2,"rapid move samples coalesce to the latest position within a render frame");frames.Queue(delegate{frame=3;});frames.Cancel();frames.Flush();check(frame==2,"canceling a gesture discards queued movement rather than committing a stale frame");
            var store=new Store(Path.Combine(root,"mixed-dpi-data"));var state=new ShelfState();state.Boxes.Add(box);state.DeskTodoSnapEnabled=false;store.Save(state);var loaded=store.Load();check(loaded.Boxes[0].PreferredMonitorDevice=="副屏" && loaded.Boxes[0].Placements.Single(p=>p.DeviceName=="副屏").Width==400 && loaded.DeskTodoSnapEnabled==false,"per-screen sizes, preferred monitor and the DeskTodo alignment option survive restart");
            VisibleEdges(check);
        }
        static void VisibleEdges(Action<bool,string> check)
        {
            var peer=new DeskTools.CardPeer{Left=1000,Top=200,Width=700,Height=910,InsetLeft=14,InsetTop=14,InsetRight=14,InsetBottom=14};
            var own=new DeskTools.CardPeer{Left=50,Top=100,Width=630,Height=700,InsetLeft=6,InsetTop=7,InsetRight=12,InsetBottom=16};
            double x,y;var projected=DeskTodoAlignment.Project(peer,"DeskTodo",own,1.5,1.75);var move=new MoveSnap(new[]{projected},projected.X-30,projected.Y-20,360,400);move.Apply(projected.X+3,projected.Y+2,0,false,out x,out y);
            check(Math.Abs(x*1.75+own.InsetLeft*1.75/1.5-peer.VisibleLeft)<.001 && Math.Abs(y*1.75+own.InsetTop*1.75/1.5-peer.VisibleTop)<.001,"cross-app movement aligns visible card edges rather than unequal transparent window gutters");
            double adjacent=projected.X+projected.Width+projected.GapX;move=new MoveSnap(new[]{projected},adjacent+30,projected.Y,360,400);move.Apply(adjacent+2,projected.Y,0,false,out x,out y);
            check(Math.Abs((x*1.75+own.InsetLeft*1.75/1.5-peer.VisibleRight)/1.75-16)<.001,"cross-app adjacency leaves a consistent visible gap after accounting for both shadow gutters");
            var choices=DeskTodoAlignment.ResizePeers(peer,own,1.75).ToArray();double w,h;var resize=new ResizeSnap(choices,300,450);resize.Apply(choices[0].Width-3,choices[0].Height-2,0,false,out w,out h);
            check(Math.Abs(w*1.75-own.InsetLeft-own.InsetRight-(peer.VisibleRight-peer.VisibleLeft))<.001 && Math.Abs(h*1.75-own.InsetTop-own.InsetBottom-(peer.VisibleBottom-peer.VisibleTop))<.001,"resizing to match DeskTodo uses the same visible width and height at different gutter sizes");
            var edge=choices[1];resize=new ResizeSnap(choices,edge.Width-30,edge.Height-30);resize.Apply(edge.Width-3,edge.Height-2,0,false,out w,out h);
            check(Math.Abs(own.Left+w*1.75-own.InsetRight-peer.VisibleRight)<.001 && Math.Abs(own.Top+h*1.75-own.InsetBottom-peer.VisibleBottom)<.001 && resize.WidthHint=="对齐右边缘" && resize.HeightHint=="对齐下边缘","the bottom-right resize grip can align visible right and bottom edges with DeskTodo without moving the anchored corner");
            resize.Apply(edge.Width-2,edge.Height-1,10,true,out w,out h);check(Math.Abs(w-(edge.Width-2))<.001 && Math.Abs(h-(edge.Height-1))<.001 && !resize.WidthSnapped && !resize.HeightSnapped,"Alt immediately bypasses cross-app edge and size alignment during resizing");
            resize=new ResizeSnap(new[]{new SnapPeer{Name="DeskTodo",Width=700,Height=900}},650,850);resize.Apply(678,878,0,false,out w,out h,680,880);check(w==678 && h==878 && !resize.WidthSnapped && !resize.HeightSnapped,"resize targets outside the screen's available work area do not produce false snap feedback");
            check(DeskTools.CrossAppCards.ValidInsets(700,910,14,14,14,14) && !DeskTools.CrossAppCards.ValidInsets(100,100,80,0,80,0) && DeskTools.CrossAppCards.Eligible(1,1,"HwndWrapper[]","自定义待办标题",true,false,false) && !DeskTools.CrossAppCards.Eligible(1,1,"HwndWrapper[]","DeskTodo",true,false,true),"the shared card-geometry bridge supports published custom titles and rejects invalid gutters or cloaked windows");
        }
        static void Rename(string root,Action<bool,string> check)
        {
            string profile=Path.Combine(root,"legacy-profile"),storage=Path.Combine(profile,"收纳文件"),automatic=Path.Combine(root,"new-program","收纳文件"),inbox=Path.Combine(storage,"收件箱");Directory.CreateDirectory(inbox);string file=Path.Combine(inbox,"原文件.txt");File.WriteAllText(file,"retained");
            var box=new ShelfBox{Name="表格",Sync=true,Folder=inbox};var map=new ShelfBox{Name="引用",Links=new List<string>{file}};var view=new ShelfBox{Name="目录视图",FolderView=true,Folder=inbox};var state=new ShelfState();state.Boxes.AddRange(new[]{box,map,view});state.Undo.Add(new UndoEntry{BoxId=box.Id,Source=Path.Combine(root,"原位置.txt"),Destination=file});var store=new Store(profile);store.Save(state);
            check(ManagedFolders.UpgradeLegacyOwnedFolders(state,profile,automatic)==1 && box.ManagedFolder && box.ManagedRoot==storage && !view.ManagedFolder,"the legacy application inbox is recognized as managed storage without adopting folder views");
            string warning=ManagedFolders.RepairOwnedFolderNames(store,state);string renamed=Path.Combine(storage,"表格");
            check(warning==null && box.Folder==renamed && !Directory.Exists(inbox) && File.ReadAllText(Path.Combine(renamed,"原文件.txt"))=="retained","a legacy inbox whose pane was already renamed repairs its real folder name without moving individual files");
            check(map.Links[0]==Path.Combine(renamed,"原文件.txt") && view.Folder==renamed && state.Undo[0].Destination==map.Links[0],"legacy directory repair updates mapped references, folder views and undo paths together");
            var draft=box.Copy();draft.Name="新表格";ManagedFolders.Prepare(box,draft,true,box.Folder,automatic,state);ManagedFolders.Commit(store,state,box,draft);check(Path.GetFileName(box.Folder)=="新表格" && File.Exists(Path.Combine(box.Folder,"原文件.txt")),"subsequent title edits continue to rename the repaired managed directory");
            string chosen=Path.Combine(storage,"收件箱");Directory.CreateDirectory(chosen);var explicitChoice=ManagedFolders.Prepare(null,new ShelfBox{Name="自选目录",Sync=true},false,chosen,automatic,state);state.Boxes.Add(explicitChoice);check(ManagedFolders.UpgradeLegacyOwnedFolders(state,profile,automatic)==0 && !explicitChoice.ManagedFolder && explicitChoice.UserSelectedFolder,"explicitly selected existing directories retain their original names even inside application storage");
            var occupied=new ShelfBox{Name="自动名称",Sync=true,ManagedFolder=true,ManagedRoot=storage,Folder=Path.Combine(storage,"旧自动名称")};Directory.CreateDirectory(occupied.Folder);state.Boxes.Add(occupied);store.Save(state);string old=occupied.Folder;using(var held=new FileStream(store.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){warning=ManagedFolders.RepairOwnedFolderNames(store,state);}
            check(warning!=null && occupied.Folder==old && Directory.Exists(old),"a blocked configuration save rolls back automatic directory repair and preserves its old path");var restored=store.Load();check(restored.Boxes.Count==state.Boxes.Count && !File.Exists(Path.Combine(profile,"folder-rename.pending.json")),"a rolled-back repair journal is recovered safely on restart");
        }
        static void Spacing(string root,Action<bool,string> check)
        {
            var box=new ShelfBox();check(TileLayout.Horizontal(box)==4 && TileLayout.Vertical(box)==4,"old panes receive compact spacing defaults without stretching their icon cards");
            box.HorizontalGap=0;box.VerticalGap=18;var resources=new System.Windows.ResourceDictionary();TileLayout.Apply(resources,box);var gap=(System.Windows.Thickness)resources["TileSpacing"];
            check(gap.Left+gap.Right==0 && gap.Top+gap.Bottom==18 && (double)resources["PaneTileHeight"]==104,"horizontal and vertical spacing are independent and do not add an unused status line to healthy cards");
            var store=new Store(Path.Combine(root,"spacing-data"));var state=new ShelfState();state.Boxes.Add(box);store.Save(state);var loaded=store.Load().Boxes[0];check(loaded.HorizontalGap==0 && loaded.VerticalGap==18,"custom per-pane icon gaps survive configuration reload including zero spacing");
            loaded.HorizontalGap=-100;loaded.VerticalGap=100;store.Save(new ShelfState{Boxes=new List<ShelfBox>{loaded}});var bounded=store.Load().Boxes[0];check(bounded.HorizontalGap==0 && bounded.VerticalGap==24,"invalid saved gap values are limited to the supported range");
        }
    }
}
