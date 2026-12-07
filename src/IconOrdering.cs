using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace DeskShelf
{
    // Display metadata only: changing the order never invokes a filesystem move.
    internal static class IconOrdering
    {
        internal static List<string> Clean(IEnumerable<string> paths)
        { return (paths ?? Enumerable.Empty<string>()).Where(p => !String.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }

        internal static List<ShelfItem> Sort(ShelfBox box, IEnumerable<ShelfItem> items)
        {
            var grouped = items.OrderByDescending(x => x.Directory);
            if (box.Sort == "modified") return grouped.ThenByDescending(x => x.Modified).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (box.Sort == "type") return grouped.ThenBy(x => Path.GetExtension(x.Path)).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var named = grouped.ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (box.Sort != "manual") return named;
            var ranks = Clean(box.ManualOrder).Select((path, index) => new { path, index }).ToDictionary(x => x.path, x => x.index, StringComparer.OrdinalIgnoreCase);
            return named.OrderBy(x => ranks.ContainsKey(x.Path) ? ranks[x.Path] : Int32.MaxValue).ToList();
        }

        internal static void Remember(ShelfBox box, IEnumerable<string> current)
        { box.ManualOrder = Clean(current.Concat(box.ManualOrder ?? new List<string>())); }

        internal static bool Move(ShelfBox box, IEnumerable<string> current, IList<string> visible, IEnumerable<string> moving, int insertion)
        {
            var before = Clean(current); var selected = new HashSet<string>(Clean(moving), StringComparer.OrdinalIgnoreCase);
            var block = before.Where(selected.Contains).ToList(); if (block.Count == 0 || visible.Count == 0) return false;
            insertion = Math.Max(0, Math.Min(visible.Count, insertion));
            string anchor = insertion < visible.Count ? visible[insertion] : visible[visible.Count - 1];
            int boundary = before.FindIndex(p => String.Equals(p, anchor, StringComparison.OrdinalIgnoreCase));
            if (boundary < 0) return false; if (insertion == visible.Count) boundary++;
            int at = before.Take(boundary).Count(p => !selected.Contains(p));
            var after = before.Where(p => !selected.Contains(p)).ToList(); after.InsertRange(at, block);
            if (before.SequenceEqual(after, StringComparer.OrdinalIgnoreCase)) return false;
            Remember(box, after); box.Sort = "manual"; return true;
        }

        internal static bool Rename(ShelfBox box, string oldPath, string newPath)
        {
            if (box.ManualOrder == null || !box.ManualOrder.Any(p => String.Equals(p, oldPath, StringComparison.OrdinalIgnoreCase))) return false;
            box.ManualOrder = Clean(box.ManualOrder.Select(p => String.Equals(p, oldPath, StringComparison.OrdinalIgnoreCase) ? newPath : p)); return true;
        }
    }

    internal sealed class IconInsertion
    {
        internal int Index;
        internal Rect Marker;
        // Coordinates are local to the file list, so mixed DPI and desktop embedding
        // do not introduce a second screen-to-client conversion.
        internal static IconInsertion Find(IList<Rect> tiles, Point point)
        {
            if (tiles.Count == 0) return null;
            int closest = -1; double bestY = Double.MaxValue, bestX = Double.MaxValue;
            for (int i = 0; i < tiles.Count; i++)
            {
                Rect tile = tiles[i]; if (tile.IsEmpty || tile.Width <= 0 || tile.Height <= 0) continue;
                double dy = point.Y < tile.Top ? tile.Top - point.Y : point.Y > tile.Bottom ? point.Y - tile.Bottom : 0;
                double dx = point.X < tile.Left ? tile.Left - point.X : point.X > tile.Right ? point.X - tile.Right : 0;
                if (dy < bestY || (dy == bestY && dx < bestX)) { closest = i; bestY = dy; bestX = dx; }
            }
            if (closest < 0) return null;
            Rect target = tiles[closest]; bool after = point.X >= target.Left + target.Width / 2;
            int first = 0, last = tiles.Count - 1;
            while (first < tiles.Count && tiles[first].IsEmpty) first++;
            while (last >= 0 && tiles[last].IsEmpty) last--;
            if (point.Y < tiles[first].Top) { closest = first; target = tiles[first]; after = false; }
            if (point.Y > tiles.Where(t => !t.IsEmpty).Max(t => t.Bottom)) { closest = last; target = tiles[last]; after = true; }
            return new IconInsertion { Index = closest + (after ? 1 : 0), Marker = new Rect(Math.Max(0, after ? target.Right + 1 : target.Left - 3), target.Top + 4, 2, Math.Max(1, target.Height - 8)) };
        }
    }
}
