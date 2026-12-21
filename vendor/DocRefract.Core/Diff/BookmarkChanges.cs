using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;
internal sealed partial class DiffEngine
{
    private static void CompareBookmarks(List<ChangeRecord> changes,DocumentSnapshot before,DocumentSnapshot after)
    {
        var left=before.Bookmarks.ToLookup(x=>x.Name,StringComparer.OrdinalIgnoreCase);
        var right=after.Bookmarks.ToLookup(x=>x.Name,StringComparer.OrdinalIgnoreCase);
        var sameParagraphs=before.Nodes.Where(x=>x.Kind==NodeKind.Paragraph).Select(x=>x.Text)
            .SequenceEqual(after.Nodes.Where(x=>x.Kind==NodeKind.Paragraph).Select(x=>x.Text));
        foreach(var name in left.Concat(right).Select(g=>g.Key).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var a=left[name].ToArray();
            var b=right[name].ToArray();
            for(int i=0;i<Math.Max(a.Length,b.Length);i++)
            {
                var x=a.ElementAtOrDefault(i);
                var y=b.ElementAtOrDefault(i);
                bool moved=x!=null && y!=null && x.Digest==y.Digest && x.Name==y.Name;
                if(moved && (!sameParagraphs || (x!.Anchor==y!.Anchor && x.Offset==y.Offset))) continue;
                changes.Add(new() {
                    Id="",Category=ChangeCategory.Structure,
                    Operation=x==null?ChangeOperation.Insert:y==null?ChangeOperation.Delete:moved?ChangeOperation.Move:ChangeOperation.Replace,
                    BeforeAnchor=x?.Anchor,AfterAnchor=y?.Anchor,BeforeBookmark=x,AfterBookmark=y
                });
            }
        }
    }
}
