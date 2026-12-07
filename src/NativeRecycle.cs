using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DeskShelf
{
    internal static class NativeRecycle
    {
        // IFileOperation: recycle rather than permanently delete, suppress routine
        // UI, and fail early. Never use File.Delete or a permanent-delete fallback.
        internal const uint Flags=0x00080000|0x20000000|0x00100000|0x0400|0x0010|0x0004|0x2000|0x4000;
        static readonly Guid ShellItemId=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        static IRecycleOperation Create(IntPtr owner)
        {
            var operation=(IRecycleOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
            try{Check(operation.SetOperationFlags(Flags));Check(operation.SetOwnerWindow(owner));return operation;}
            catch{Release(operation);throw;}
        }
        static IRecycleShellItem Item(string path)
        {IRecycleShellItem item;Guid id=ShellItemId;Check(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out item));return item;}
        internal static void Send(string path,IntPtr owner)
        {
            string root=Path.GetPathRoot(path);
            if(path.StartsWith(@"\\",StringComparison.Ordinal) || new DriveInfo(root).DriveType!=DriveType.Fixed)throw new IOException("此位置不支持安全回收，请在资源管理器中处理。");
            IRecycleOperation operation=null;IRecycleShellItem item=null;
            var sink=new RecycleProgressSink();
            try
            {
                operation=Create(owner);item=Item(path);Check(operation.DeleteItem(item,sink));
                int result=operation.PerformOperations();bool aborted;Check(operation.GetAnyOperationsAborted(out aborted));
                if(sink.PermanentBlocked)throw new IOException("该项目无法放入回收站，已取消删除。");
                Check(sink.Failure);Check(result);if(aborted)throw new OperationCanceledException();
                if(!sink.Recycled || FileActions.Exists(path))throw new IOException("未能确认项目已移入回收站，请检查文件状态。");
            }
            finally{GC.KeepAlive(sink);Release(item);Release(operation);}
        }
        // Queue-only interoperability check. No PerformOperations call, so the
        // supplied QA fixture cannot be deleted and no Shell UI is opened.
        internal static bool ProbeQueue(string path)
        {
            IRecycleOperation operation=null;IRecycleShellItem item=null;uint cookie=0;var sink=new RecycleProgressSink();
            try{operation=Create(IntPtr.Zero);Check(operation.Advise(sink,out cookie));item=Item(path);Check(operation.DeleteItem(item,null));Check(operation.Unadvise(cookie));cookie=0;return !sink.Visited;}
            finally{if(operation!=null && cookie!=0)operation.Unadvise(cookie);Release(item);Release(operation);}
        }
        static void Check(int result){if(result==unchecked((int)0x800704C7) || result==unchecked((int)0x80004004))throw new OperationCanceledException();if(result<0)Marshal.ThrowExceptionForHR(result);}
        static void Release(object value){if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]
        static extern int SHCreateItemFromParsingName(string name,IntPtr bind,ref Guid id,[MarshalAs(UnmanagedType.Interface)]out IRecycleShellItem item);
    }

    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleShellItem
    {
        [PreserveSig]int BindToHandler(IntPtr bind,ref Guid handler,ref Guid id,out IntPtr value);
        [PreserveSig]int GetParent(out IRecycleShellItem parent);
        [PreserveSig]int GetDisplayName(uint kind,out IntPtr name);
        [PreserveSig]int GetAttributes(uint mask,out uint attributes);
        [PreserveSig]int Compare(IRecycleShellItem other,uint hint,out int order);
    }
    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleOperation
    {
        [PreserveSig]int Advise(IRecycleProgressSink sink,out uint cookie);
        [PreserveSig]int Unadvise(uint cookie);
        [PreserveSig]int SetOperationFlags(uint flags);
        [PreserveSig]int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)]string text);
        [PreserveSig]int SetProgressDialog(IntPtr dialog);
        [PreserveSig]int SetProperties(IntPtr properties);
        [PreserveSig]int SetOwnerWindow(IntPtr owner);
        [PreserveSig]int ApplyPropertiesToItem(IRecycleShellItem item);
        [PreserveSig]int ApplyPropertiesToItems(IntPtr items);
        [PreserveSig]int RenameItem(IRecycleShellItem item,[MarshalAs(UnmanagedType.LPWStr)]string name,IRecycleProgressSink sink);
        [PreserveSig]int RenameItems(IntPtr items,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [PreserveSig]int MoveItem(IRecycleShellItem item,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,IRecycleProgressSink sink);
        [PreserveSig]int MoveItems(IntPtr items,IRecycleShellItem folder);
        [PreserveSig]int CopyItem(IRecycleShellItem item,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,IRecycleProgressSink sink);
        [PreserveSig]int CopyItems(IntPtr items,IRecycleShellItem folder);
        [PreserveSig]int DeleteItem(IRecycleShellItem item,IRecycleProgressSink sink);
        [PreserveSig]int DeleteItems(IntPtr items);
        [PreserveSig]int NewItem(IRecycleShellItem folder,uint attributes,[MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string template,IRecycleProgressSink sink);
        [PreserveSig]int PerformOperations();
        [PreserveSig]int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
    }
    [ComImport,Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleProgressSink
    {
        [PreserveSig]int StartOperations();
        [PreserveSig]int FinishOperations(int result);
        [PreserveSig]int PreRenameItem(uint flags,IRecycleShellItem item,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [PreserveSig]int PostRenameItem(uint flags,IRecycleShellItem item,[MarshalAs(UnmanagedType.LPWStr)]string name,int result,IRecycleShellItem created);
        [PreserveSig]int PreMoveItem(uint flags,IRecycleShellItem item,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [PreserveSig]int PostMoveItem(uint flags,IRecycleShellItem item,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,int result,IRecycleShellItem created);
        [PreserveSig]int PreCopyItem(uint flags,IRecycleShellItem item,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [PreserveSig]int PostCopyItem(uint flags,IRecycleShellItem item,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,int result,IRecycleShellItem created);
        [PreserveSig]int PreDeleteItem(uint flags,IRecycleShellItem item);
        [PreserveSig]int PostDeleteItem(uint flags,IRecycleShellItem item,int result,IRecycleShellItem created);
        [PreserveSig]int PreNewItem(uint flags,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [PreserveSig]int PostNewItem(uint flags,IRecycleShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string template,uint attributes,int result,IRecycleShellItem created);
        [PreserveSig]int UpdateProgress(uint total,uint completed);
        [PreserveSig]int ResetTimer();
        [PreserveSig]int PauseTimer();
        [PreserveSig]int ResumeTimer();
    }
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class RecycleProgressSink:IRecycleProgressSink
    {
        internal bool PermanentBlocked,Recycled,Visited;
        internal int Failure;
        public int StartOperations(){return 0;}
        public int FinishOperations(int result){if(result<0)Failure=result;return 0;}
        public int PreDeleteItem(uint flags,IRecycleShellItem item){Visited=true;if((flags&0x80)==0){PermanentBlocked=true;return unchecked((int)0x80004004);}return 0;}
        public int PostDeleteItem(uint flags,IRecycleShellItem item,int result,IRecycleShellItem created){if(result<0)Failure=result;else if(created!=null)Recycled=true;return 0;}
        public int PreRenameItem(uint f,IRecycleShellItem i,string n){return 0;}
        public int PostRenameItem(uint f,IRecycleShellItem i,string n,int r,IRecycleShellItem c){return 0;}
        public int PreMoveItem(uint f,IRecycleShellItem i,IRecycleShellItem d,string n){return 0;}
        public int PostMoveItem(uint f,IRecycleShellItem i,IRecycleShellItem d,string n,int r,IRecycleShellItem c){return 0;}
        public int PreCopyItem(uint f,IRecycleShellItem i,IRecycleShellItem d,string n){return 0;}
        public int PostCopyItem(uint f,IRecycleShellItem i,IRecycleShellItem d,string n,int r,IRecycleShellItem c){return 0;}
        public int PreNewItem(uint f,IRecycleShellItem d,string n){return 0;}
        public int PostNewItem(uint f,IRecycleShellItem d,string n,string t,uint a,int r,IRecycleShellItem c){return 0;}
        public int UpdateProgress(uint t,uint c){return 0;}
        public int ResetTimer(){return 0;}
        public int PauseTimer(){return 0;}
        public int ResumeTimer(){return 0;}
    }
}
