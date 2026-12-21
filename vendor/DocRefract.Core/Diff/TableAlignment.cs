using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;

internal sealed partial class DiffEngine
{
    private sealed record GridRow(DocumentNode Node,List<List<DocumentNode>> Cells);

    // Keep document-level table pairing. Refine only isolated, complete table
    // blocks, so nested tables and irregular grids retain their original anchors.
    private static List<Alignment> AlignTables(List<Alignment> input,Dictionary<string,TableGridMatch> grids)
    {
        var result=new List<Alignment>();
        for(int i=0;i<input.Count;i++)
        {
            var pair=input[i];
            result.Add(pair);
            if(pair.Before?.Info?.Table!="table" || pair.After?.Info?.Table!="table") continue;
            var left=pair.Before.Anchor+"/r[";
            var right=pair.After.Anchor+"/r[";
            int end=i+1;
            while(end<input.Count && (input[end].Before?.Anchor.StartsWith(left,StringComparison.Ordinal)!=false &&
                input[end].After?.Anchor.StartsWith(right,StringComparison.Ordinal)!=false)) end++;
            if(end<input.Count && (input[end].Before?.Anchor.StartsWith(left,StringComparison.Ordinal)==true ||
                input[end].After?.Anchor.StartsWith(right,StringComparison.Ordinal)==true)) continue;
            var block=input.GetRange(i+1,end-i-1);
            var a=ReadRows(block.Select(p=>p.Before).OfType<DocumentNode>());
            var b=ReadRows(block.Select(p=>p.After).OfType<DocumentNode>());
            if(a.Count==0 || b.Count==0) continue;
            int width=a[0].Cells.Count, other=b[0].Cells.Count;
            long work=(long)a.Count*b.Count*width+(long)width*other*Math.Min(a.Count,b.Count);
            if(work>MaxMatrixCells || (long)(a.Count+b.Count)*(width+other)>MaxMatrixCells) continue;

            var rows=MatchAxis(a.Select(Values).ToArray(),b.Select(Values).ToArray());
            var retained=rows.Where(r=>r.Old>=0 && r.New>=0).ToArray();
            string[][] Columns(List<GridRow> data,bool old) => Enumerable.Range(0,data[0].Cells.Count)
                .Select(c=>retained.Select(r=>Value(data[old?r.Old:r.New].Cells[c])).ToArray()).ToArray();
            var cols=MatchAxis(Columns(a,true),Columns(b,false));
            grids[pair.Before.Anchor]=new(rows,cols);
            var columnMoves=new Dictionary<AxisMatch,List<Alignment>>();
            foreach(var row in rows)
            {
                var x=row.Old<0?null:a[row.Old];
                var y=row.New<0?null:b[row.New];
                var line=new List<Alignment>{new(x?.Node,y?.Node)};
                foreach(var col in cols)
                {
                    var u=col.Old<0?null:x?.Cells[col.Old];
                    var v=col.New<0?null:y?.Cells[col.New];
                    if(u==null && v==null) continue;
                    var edits=Align(u??[],v??[]);
                    foreach(var edit in edits) edit.InGrid=true;
                    if(col.Moved && u!=null && v!=null)
                    {
                        if(!columnMoves.TryGetValue(col,out var list)) columnMoves[col]=list=[];
                        list.AddRange(edits);
                    }
                    line.AddRange(edits);
                }
                if(row.Moved) AttachMove(line,"row");
                result.AddRange(line);
            }
            foreach(var list in columnMoves.Values)
            {
                AttachMove(list,"column");
            }
            i=end-1;
        }
        return result;

        static string Value(List<DocumentNode> cell) => string.Join("\n",cell.Skip(1).Select(n=>n.MediaHash??n.Text));
        static string[] Values(GridRow row) => row.Cells.Select(Value).ToArray();
    }

    private static void AttachMove(List<Alignment> items,string role)
    {
        var children=items.Where(p=>p.Before!=null && p.After!=null)
            .Select(p=>CreateChange(ChangeCategory.Structure,ChangeOperation.Move,p.Before,p.After)).ToList();
        var root=children[0];
        items[0].AxisMove=root with {
            BeforeInfo=root.BeforeInfo! with {Table=role}, AfterInfo=root.AfterInfo! with {Table=role},
            BeforeText=string.Join("\n",children.Where(c=>c.BeforeInfo?.Table==null).Select(c=>c.BeforeText)),
            AfterText=string.Join("\n",children.Where(c=>c.AfterInfo?.Table==null).Select(c=>c.AfterText)),
            CellChanges=children };
    }

    private static List<GridRow> ReadRows(IEnumerable<DocumentNode> nodes)
    {
        var rows=new List<GridRow>();
        foreach(var node in nodes)
        {
            if(node.Info?.Table=="row") rows.Add(new(node,[]));
            else if(rows.Count==0 || node.Info?.Table=="table") return [];
            else if(node.Info?.Table=="cell") rows[^1].Cells.Add([node]);
            else if(rows[^1].Cells.Count==0) return [];
            else rows[^1].Cells[^1].Add(node);
        }
        return rows.Any(r=>r.Cells.Count==0 || r.Cells.Count!=rows[0].Cells.Count)?[]:rows;
    }

    // Weighted sequence alignment rewards shared values even when the other
    // axis has shifted. Match remaining exact vectors out of order as moves.
    private static AxisMatch[] MatchAxis(string[][] a,string[][] b)
    {
        var counts=b.Select(v=>v.CountBy(s=>s).ToDictionary()).ToArray();
        var scores=new double[a.Length+1,b.Length+1];
        var steps=new byte[a.Length,b.Length];
        for(int i=0;i<a.Length;i++)
        {
            var values=a[i].CountBy(s=>s).ToArray();
            for(int j=0;j<b.Length;j++)
            {
                var shared=values.Sum(p=>Math.Min(p.Value,counts[j].GetValueOrDefault(p.Key)));
                // A complete vector outweighs two partial matches, even
                // when swapped columns differ only in their headings.
                var exact=a[i].SequenceEqual(b[j]);
                var weight=exact?11:0.1+4.0*shared/Math.Min(a[i].Length,b[j].Length)
                    +EdgeSimilarity(a[i][0],b[j][0]);
                if(i==j) weight+=0.01;
                var best=scores[i,j]+weight;
                if(scores[i,j+1]>best) { best=scores[i,j+1]; steps[i,j]=1; }
                if(scores[i+1,j]>best) { best=scores[i+1,j]; steps[i,j]=2; }
                scores[i+1,j+1]=best;
            }
        }
        int x=a.Length,y=b.Length;
        var pairs=new List<AxisMatch>();
        while(x>0 || y>0)
        {
            if(y==0 || x>0 && steps[x-1,y-1]==1) pairs.Add(new(--x,-1));
            else if(x==0 || steps[x-1,y-1]==2) pairs.Add(new(-1,--y));
            else pairs.Add(new(--x,--y));
        }
        pairs.Reverse();
        var removed=pairs.Where(p=>p.New<0).ToList();
        var result=new List<AxisMatch>();
        foreach(var p in pairs)
        {
            if(p.New<0) continue;
            var move=p.Old<0?removed.Find(q=>a[q.Old].SequenceEqual(b[p.New])):null;
            if(move!=null) removed.Remove(move);
            result.Add(move==null?p:new(move.Old,p.New,true));
        }
        foreach(var p in removed)
        {
            int at=result.FindIndex(q=>q.Old>p.Old && !q.Moved);
            result.Insert(at<0?result.Count:at,p);
        }
        return result.ToArray();
    }
}
