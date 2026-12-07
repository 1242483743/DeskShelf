using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace DeskShelf
{
    internal sealed class ClipboardBatch
    {
        internal string[] Paths;
        internal bool Move;
        internal string Token;
    }
    internal static class ClipboardFiles
    {
        const string Effect="Preferred DropEffect",TokenFormat="DeskShelf.TransferToken";
        internal static DataObject Create(string[] paths,bool move)
        {
            var data=new DataObject();data.SetData(DataFormats.FileDrop,paths);
            data.SetData(Effect,new MemoryStream(BitConverter.GetBytes(move ? 2 : 1)));
            data.SetData(TokenFormat,Guid.NewGuid().ToString("N"));return data;
        }
        internal static ClipboardBatch Read(IDataObject data)
        {
            if(data==null || !data.GetDataPresent(DataFormats.FileDrop))return null;
            var paths=data.GetData(DataFormats.FileDrop) as string[];if(paths==null || paths.Length==0)return null;
            bool move=false;var effect=data.GetData(Effect) as MemoryStream;
            if(effect!=null){byte[] bytes=effect.ToArray();move=bytes.Length>=4 && (BitConverter.ToInt32(bytes,0)&2)!=0;}
            return new ClipboardBatch{Paths=paths.Where(p=>!String.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),Move=move,Token=data.GetData(TokenFormat) as string};
        }
        internal static bool Same(ClipboardBatch a,ClipboardBatch b)
        {return a!=null && b!=null && a.Move==b.Move && a.Token==b.Token && a.Paths.SequenceEqual(b.Paths,StringComparer.OrdinalIgnoreCase);}
    }
}
