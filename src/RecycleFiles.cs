using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DeskShelf
{
    internal sealed class RecycleResult
    {
        internal readonly List<string> Completed=new List<string>();
        internal readonly List<string> Errors=new List<string>();
        internal int Skipped;
        internal bool Cancelled;
    }
    internal static class RecycleFiles
    {
        internal static string Validate(ShelfBox box,string path)
        {
            if(!box.UsesFolder)throw new InvalidOperationException("映射收纳仅移除引用，原文件保留原位。");
            if(String.IsNullOrWhiteSpace(path) || String.IsNullOrWhiteSpace(box.Folder) || path.IndexOfAny(new[]{'*','?'})>=0)throw new IOException("文件路径无效。");
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar),parent=Path.GetDirectoryName(full);
            if(parent==null || !FileActions.Same(parent,box.Folder))throw new IOException("只能删除当前收纳文件夹中的项目。");
            if(FileActions.Exists(full) && (File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new IOException("链接项目请在资源管理器中处理。");
            return full;
        }
        internal static RecycleResult Run(ShelfBox box,IEnumerable<string> paths,Action<string> recycle)
        {
            if(!box.UsesFolder)throw new InvalidOperationException("映射收纳仅移除引用，原文件保留原位。");
            var result=new RecycleResult();
            foreach(string path in (paths??Enumerable.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string full=Validate(box,path);
                    if(!FileActions.Exists(full)){result.Skipped++;continue;}
                    recycle(full);result.Completed.Add(full);
                }
                catch(OperationCanceledException){result.Cancelled=true;break;}
                catch(Exception error){result.Errors.Add(Label(path)+"："+error.Message);}
            }
            return result;
        }
        static string Label(string path){try{return String.IsNullOrWhiteSpace(path) ? "项目" : Path.GetFileName(path);}catch{return "项目";}}
        internal static void SendOne(string path)
        {
            var result=Start(new ShelfBox{FolderView=true,Folder=Path.GetDirectoryName(path)},new[]{path},IntPtr.Zero).GetAwaiter().GetResult();
            if(result.Cancelled)throw new OperationCanceledException("已取消撤销复制。");
            if(result.Errors.Count>0)throw new IOException(String.Join("；",result.Errors));
        }
        internal static Task<RecycleResult> Start(ShelfBox snapshot,string[] paths,IntPtr owner)
        {
            var completion=new TaskCompletionSource<RecycleResult>();
            var thread=new Thread(delegate()
            {
                try{completion.SetResult(Run(snapshot,paths,path=>NativeRecycle.Send(path,owner)));}
                catch(Exception error){completion.SetException(error);}
            }){IsBackground=true,Name="DeskShelf recycle"};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();return completion.Task;
        }
    }
}
