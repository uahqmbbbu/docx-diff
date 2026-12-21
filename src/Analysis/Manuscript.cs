using DocRefract.Core.Model;
using System.Text.RegularExpressions;

static partial class Manuscript
{
    // Keep the spelling: signs, significant zeroes, uncertainty, exponents and units
    // are meaningful even when parsing as a floating point value would erase them.
    [GeneratedRegex(@"(?<![\p{L}\d_])(?:[+±−-]?\d+(?:,\d{3})*(?:\.\d+)?|[+±−-]?\.\d+)(?:\(\d+\))?(?:[Ee][+−-]?\d+|\s*[×x·]\s*10(?:\^?[+−-]?\d+|[⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻]+)|\^[+−-]?\d+|[⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻]+)?(?:\s*(?:%|‰|°[CF]?|(?:[kMGmunpμµf]?eV|k?cal|[kMGmunpμµf]?(?:Hz|Pa|mol|J|W|V|A|K|T|N|g|L|s|m)|cm|Å|Å|angstrom|a\.u\.|a₀|Bohr|Ha|Ry|bar|atm|ppm|rpm|rad|deg|h|min)(?:\^?[−-]?\d+|[⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻]+)?(?:[ /·⋅](?:mol|Å|[cmnuμµpfk]?m|[fpnuμµm]?s|K|g|L|atom)(?:\^?[−-]?\d+|[⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻]+)?)*(?!\p{L})))?",RegexOptions.CultureInvariant,1000)]
    private static partial Regex Values();

    private static string[] Tokens(string? text,WordInfo? info)
    {
        if(string.IsNullOrEmpty(text)) return [];
        if(info!=null)
        {
            var builder=new System.Text.StringBuilder(text);
            foreach(var f in info.Formatting.AsEnumerable().Reverse())
                if(f.Style.Contains("上标") && f.Start>0 && f.Start<text.Length && char.IsDigit(text[f.Start-1]))
                    builder.Insert(f.Start,'^');
            text=builder.ToString();
        }
        return Values().Matches(text).Select(m=>m.Value).ToArray();
    }

    public static ChangeRecord Annotate(ChangeRecord c)
    {
        if(c.Category is not (ChangeCategory.Content or ChangeCategory.Structure or ChangeCategory.Format)
            || c.BeforeBookmark!=null || c.AfterBookmark!=null) return c;
        if(c.Category==ChangeCategory.Format && c.BeforeText!=c.AfterText) return c;
        var a=Tokens(c.BeforeText,c.BeforeInfo);
        var b=Tokens(c.AfterText,c.AfterInfo);
        int start=0,x=a.Length,y=b.Length;
        while(start<x && start<y && a[start]==b[start]) start++;
        while(x>start && y>start && a[x-1]==b[y-1]) { x--; y--; }
        if(x==start && y==start) return c;
        var old=a[start..x];
        var next=b[start..y];
        if(old.Length==next.Length)
        {
            var indices=Enumerable.Range(0,old.Length).Where(i=>old[i]!=next[i]).ToArray();
            old=indices.Select(i=>old[i]).ToArray();
            next=indices.Select(i=>next[i]).ToArray();
        }
        return c with {Numbers=new(old,next)};
    }

    [GeneratedRegex(@"^(.*?/t\[\d+\](?:/r\[\d+\]/c\[\d+\]/t\[\d+\])*)/r\[(\d+)\]/c\[(\d+)\]")]
    private static partial Regex Cell();

    internal static bool TableLayout(ChangeRecord c) => c.Category==ChangeCategory.Layout &&
        c.Operation==ChangeOperation.Replace && c.BeforeInfo?.Table!=null && c.BeforeInfo.CellMerge==c.AfterInfo?.CellMerge;

    public static IEnumerable<TableView> Tables(DocumentSnapshot doc,IReadOnlyList<ChangeRecord> selected,bool old,Dictionary<string,string> matches)
    {
        var reverse=matches.ToDictionary(x=>x.Value,x=>x.Key);
        var touched=new Dictionary<string,HashSet<string>>();
        var tables=new HashSet<string>();
        foreach(var c in selected)
        {
            if(TableLayout(c)) continue;
            if(c.BeforeBookmark!=null || c.AfterBookmark!=null) continue;
            foreach(var child in c.CellChanges??[c])
            {
                var anchor=old?child.BeforeAnchor:child.AfterAnchor;
                var other=old?child.AfterAnchor:child.BeforeAnchor;
                if(other!=null && Cell().Match(other) is {Success:true} counterpart &&
                    (old?reverse:matches).TryGetValue(counterpart.Groups[1].Value,out var peer))
                    tables.Add(peer);
                if(anchor==null) continue;
                var match=Cell().Match(anchor);
                if(!match.Success) continue;
                tables.Add(match.Groups[1].Value);
                if(!touched.TryGetValue(match.Value,out var ids)) touched[match.Value]=ids=[];
                ids.Add(c.Id);
            }
        }
        if(tables.Count==0) yield break;
        var cells=new Dictionary<string,List<DocumentNode>>();
        foreach(var n in doc.Nodes)
        {
            var m=Cell().Match(n.Anchor);
            if(!m.Success || !tables.Contains(m.Groups[1].Value)) continue;
            if(!cells.TryGetValue(m.Value,out var nodes)) cells[m.Value]=nodes=[];
            nodes.Add(n);
        }
        foreach(var group in cells.GroupBy(c=>Cell().Match(c.Key).Groups[1].Value))
        {
            var rows=group.GroupBy(c=>Cell().Match(c.Key).Groups[2].Value).Select(row=>row.Select(c=>
                new TableCellView(c.Key,string.Join("\n",c.Value.Where(n=>n.Kind==NodeKind.TableCell).Select(n=>n.Text)),
                    c.Value[0].Info?.CellMerge,touched.GetValueOrDefault(c.Key)?.ToArray()??[])).ToArray()).ToArray();
            var pair=old ? group.Key : reverse.GetValueOrDefault(group.Key,"new-"+group.Key);
            yield return new(group.Key,old?"before":"after",pair,rows);
        }
    }
}
