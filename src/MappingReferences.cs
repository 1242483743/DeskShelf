using System;
using System.IO;
using System.Linq;

namespace DeskShelf
{
    internal static class MappingReferences
    {
        internal static void Relocate(Store store,ShelfState state,ShelfBox box,string before,string after)
        {
            if(box.UsesFolder || !box.Links.Any(p=>FileActions.Same(p,before)))throw new IOException("只有映射收纳中的引用可以重新定位。");
            if(FileActions.Exists(before))throw new IOException("原项目目前可以访问，请先刷新窗格。");
            after=Path.GetFullPath(after);if(!FileActions.Exists(after))throw new FileNotFoundException("重新选择的文件或文件夹不存在。",after);
            var links=box.Links;var order=box.ManualOrder;
            var undo=state.Undo.Where(e=>e.Mapping && e.BoxId==box.Id && (FileActions.Same(e.Source,before) || FileActions.Same(e.Destination,before))).ToDictionary(e=>e,e=>new[]{e.Source,e.Destination});
            box.Links=IconOrdering.Clean(links.Select(p=>FileActions.Same(p,before) ? after : p).ToList());
            box.ManualOrder=IconOrdering.Clean(order.Select(p=>FileActions.Same(p,before) ? after : p).ToList());
            foreach(var entry in undo.Keys){if(FileActions.Same(entry.Source,before))entry.Source=after;if(FileActions.Same(entry.Destination,before))entry.Destination=after;}
            try{store.Save(state);}
            catch{box.Links=links;box.ManualOrder=order;foreach(var entry in undo){entry.Key.Source=entry.Value[0];entry.Key.Destination=entry.Value[1];}try{store.Save(state);}catch{}throw;}
        }
    }
}
