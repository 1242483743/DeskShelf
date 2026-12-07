using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace DeskShelf
{
    public sealed partial class Store
    {
        bool trackingRevision;
        string knownRevision, lastHistoryStructure;
        public string BackupWarning;
        public static string CanonicalRoot(string root)
        { string full=Path.GetFullPath(root); return full.Length>Path.GetPathRoot(full).Length ? full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar) : full; }
        static byte[] SharedRead(string path)
        { using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) using(var buffer=new MemoryStream()){file.CopyTo(buffer);return buffer.ToArray();} }
        static string Digest(byte[] bytes)
        { using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",""); }
        static byte[] Serialize(ShelfState state)
        { using(var buffer=new MemoryStream()){new DataContractJsonSerializer(typeof(ShelfState)).WriteObject(buffer,state);return buffer.ToArray();} }
        string Revision()
        { try{return Digest(SharedRead(FileName));}catch(FileNotFoundException){return null;}catch(DirectoryNotFoundException){return null;} }
        ShelfState LoadRecoverable()
        {
            byte[] main=null; Exception failure=null; bool missing=false; ShelfState loaded=null;
            try{main=SharedRead(FileName);loaded=ReadBytes(main);}
            catch(FileNotFoundException error){missing=true;failure=error;}
            catch(DirectoryNotFoundException error){missing=true;failure=error;}
            catch(Exception error){failure=error;}
            trackingRevision=true;knownRevision=main==null ? null : Digest(main);
            if(loaded==null)
            {
                if(!missing) { if(main==null)throw new InvalidDataException("配置暂时无法访问，未创建默认窗格。请检查："+Root,failure); File.WriteAllBytes(FileName+".damaged-"+DateTime.Now.ToString("yyyyMMddHHmmssfff"),main); }
                bool backupFound=false;
                foreach(string candidate in RecoveryCandidates())
                {
                    try{var bytes=SharedRead(candidate);backupFound=true;loaded=ReadBytes(bytes);break;}
                    catch(FileNotFoundException){}catch(DirectoryNotFoundException){}catch{backupFound=true;}
                }
                if(loaded==null)
                {
                    if(!missing || backupFound)throw new InvalidDataException("配置无法读取，已保留原件。请检查："+Root,failure);
                    loaded=ShelfState.Create(Root,Program.Store==this ? Program.CollectionRoot : null);Save(loaded);return loaded;
                }
                RecoveryMessage="收纳窗配置已从备份恢复。原配置和恢复记录保留在数据目录。";
            }
            FileItemOperations.Recover(this,loaded);ManagedFolders.Recover(this,loaded);return loaded;
        }
        IEnumerable<string> RecoveryCandidates()
        {
            yield return FileName+".last-good";yield return FileName+".bak";
            string history=Path.Combine(Root,"history");
            if(Directory.Exists(history))foreach(string file in Directory.GetFiles(history,"state-*.json").OrderByDescending(Path.GetFileName))yield return file;
        }
        void SaveVerified(ShelfState state)
        {
            byte[] bytes=Serialize(state); BackupWarning=null;
            try
            {
                if(trackingRevision && Revision()!=knownRevision)throw new IOException("磁盘配置已被其他实例更改，未覆盖它。当前窗格另存为恢复快照。");
                AtomicWrite(FileName,bytes,FileName+".bak");
                if(!SharedRead(FileName).SequenceEqual(bytes))throw new IOException("配置写入核验失败，当前窗格已保留为恢复快照。");
                trackingRevision=true;knownRevision=Digest(bytes);
            }
            catch(Exception error)
            {
                string snapshot=null;try{snapshot=UncommittedSnapshot(bytes);}catch{}
                throw new IOException(error.Message+(snapshot==null ? "" : "\n恢复快照："+snapshot),error);
            }
            try
            {
                AtomicWrite(FileName+".last-good",bytes,null);
                var structural=new ShelfState { Boxes=state.Boxes.Select(box=>{var copy=box.Copy();copy.X=copy.Y=copy.Width=copy.Height=0;copy.HasPlacement=copy.Collapsed=false;copy.Opacity=1;copy.LastMonitorDevice=copy.PreferredMonitorDevice=null;copy.Placements.Clear();return copy;}).ToList() };
                string structure=Digest(Serialize(structural));
                if(structure!=lastHistoryStructure)
                {
                    string history=Path.Combine(Root,"history");Directory.CreateDirectory(history);
                    string path=Path.Combine(history,"state-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json");
                    AtomicWrite(path,bytes,null);lastHistoryStructure=structure;
                    foreach(string old in Directory.GetFiles(history,"state-*.json").Where(file=>Regex.IsMatch(Path.GetFileName(file),@"^state-\d{8}-\d{9}-[a-f0-9]{8}\.json$")).OrderByDescending(Path.GetFileName).Skip(30))File.Delete(old);
                }
            }
            catch(Exception error){BackupWarning="设置已保存，但恢复备份未能更新："+error.Message;}
        }
        string UncommittedSnapshot(byte[] bytes)
        {
            string path=Path.Combine(Root,"settings-unsaved-"+Digest(bytes).Substring(0,16)+".json");
            if(!File.Exists(path))AtomicWrite(path,bytes,null);
            foreach(string old in Directory.GetFiles(Root,"settings-unsaved-*.json").Where(file=>Regex.IsMatch(Path.GetFileName(file),@"^settings-unsaved-[A-F0-9]{16}\.json$")).OrderByDescending(File.GetLastWriteTimeUtc).Skip(10))File.Delete(old);
            return path;
        }
        static void AtomicWrite(string path,byte[] bytes,string backup)
        {
            string temp=path+".tmp-"+Guid.NewGuid().ToString("N");
            try{using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(bytes,0,bytes.Length);file.Flush(true);}if(File.Exists(path))File.Replace(temp,path,backup);else File.Move(temp,path);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
