using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;

internal sealed partial class DiffEngine
{
    // A column is only inferred when every retained physical row has an
    // inserted/deleted cell at that index. Merged grids keep their cell records.
    private static void LabelColumns(List<ChangeRecord> changes,DocumentSnapshot snapshot,bool added)
    {
        var rows = snapshot.Nodes.Where(n=>n.Info?.Table=="row").Select(n=>n.Anchor).ToHashSet();
        string Anchor(ChangeRecord c) => (added ? c.AfterAnchor : c.BeforeAnchor)!;
        WordInfo? Info(ChangeRecord c) => added ? c.AfterInfo : c.BeforeInfo;
        static string Parent(string s) => s[..s.LastIndexOf('/')];
        var edits = changes.Where(c=>c.Operation==(added?ChangeOperation.Insert:ChangeOperation.Delete)).ToList();
        rows.ExceptWith(edits.Where(c=>Info(c)?.Table=="row").Select(Anchor));
        var counts=rows.CountBy(Parent).ToDictionary();
        var cells=edits.Where(c=>Info(c)?.Table=="cell" && rows.Contains(Parent(Anchor(c))));
        foreach(var g in cells.GroupBy(c=>(Table:Parent(Parent(Anchor(c))),Column:Anchor(c).Split('/')[^1])))
        {
            if(g.Count()!=counts[g.Key.Table]) continue;
            foreach(var cell in g) Info(cell)!.Table="column";
        }
    }

    private static List<ChangeRecord> GroupTableEdits(List<ChangeRecord> changes)
    {
        var groups = new Dictionary<(ChangeOperation,string),List<ChangeRecord>>();
        var cells = new Dictionary<(ChangeOperation,string),string>();
        foreach (var c in changes.Where(c=>c.Operation is ChangeOperation.Insert or ChangeOperation.Delete))
        {
            var anchor = (c.BeforeAnchor??c.AfterAnchor)!;
            var role = (c.BeforeInfo??c.AfterInfo)?.Table;
            if (role=="row") cells[(c.Operation,anchor)] = anchor;
            if (role=="column")
            {
                var row = anchor[..anchor.LastIndexOf('/')];
                cells[(c.Operation,anchor)] = row[..row.LastIndexOf('/')]+anchor[anchor.LastIndexOf('/')..];
            }
        }
        var result=new List<ChangeRecord>();
        foreach (var c in changes)
        {
            var path=c.BeforeAnchor??c.AfterAnchor??"";
            string? key=null;
            if (c.Operation is ChangeOperation.Insert or ChangeOperation.Delete)
            {
                while (path.Contains('/'))
                {
                    if(cells.TryGetValue((c.Operation,path),out key)) break;
                    path=path[..path.LastIndexOf('/')];
                }
            }
            if(key==null) { result.Add(c); continue; }
            if(!groups.TryGetValue((c.Operation,key),out var group))
            {
                group=[];
                groups[(c.Operation,key)]=group;
                result.Add(c with { CellChanges=group });
            }
            group.Add(c);
        }
        for(int i=0;i<result.Count;i++)
        {
            var root=result[i];
            if(root.Operation==ChangeOperation.Move || root.CellChanges is not {} group) continue;
            var add=root.Operation==ChangeOperation.Insert;
            var text=string.Join("\n",group.Where(c=>c.Category==ChangeCategory.Content)
                .Select(c=>add?c.AfterText:c.BeforeText));
            result[i]=root with { BeforeText=add?null:text,AfterText=add?text:null };
        }
        return result;
    }
}
