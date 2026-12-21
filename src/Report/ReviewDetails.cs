using System.Text;
using DocRefract.Core.Model;

static partial class Review
{
    static string Position(string text,FormatRange range)
    {
        int start=Math.Max(0,range.Start-10),end=range.Start+range.Length;
        int stop=Math.Min(text.Length,end+10);
        if(start>0 && char.IsLowSurrogate(text[start])) start--;
        if(stop<text.Length && char.IsLowSurrogate(text[stop])) stop++;
        var context=E(text[start..range.Start])+"<mark>"+E(range.Text)+"</mark>"+E(text[end..stop]);
        return $"<span class='note'>{E(range.Style)} · 第 {range.Start+1} 位　{context}</span>";
    }

    static (string,string) FormatComparison(ChangeRecord change)
    {
        var text = change.BeforeText ?? "";
        var a = change.BeforeInfo?.Formatting ?? [];
        var b = change.AfterInfo?.Formatting ?? [];
        var points = a.Concat(b).SelectMany(r=>new[]{r.Start,r.Start+r.Length})
            .Append(0).Append(text.Length).Where(i=>i<=text.Length).Distinct().Order().ToArray();
        var left = new StringBuilder();
        var right = new StringBuilder();
        int x=0,y=0;
        static FormatRange? Style(List<FormatRange> list,ref int i,int at)
        {
            while (i<list.Count && list[i].Start+list[i].Length<=at) i++;
            return i<list.Count && list[i].Start<=at ? list[i] : null;
        }
        for (int i=1;i<points.Length;i++)
        {
            int start=points[i-1];
            var old=Style(a,ref x,start);
            var next=Style(b,ref y,start);
            var part=E(text[start..points[i]]);
            bool same=old?.ComparisonStyle==next?.ComparisonStyle;
            string Render(string style) => same ? Styled(part,style)
                : $"<mark>{Styled(part,style)}</mark><span class='tag'>直接格式 · {E(style)}</span>";
            left.Append(Render(old?.Style??"默认"));
            right.Append(Render(next?.Style??"默认"));
        }
        return (left.ToString(),right.ToString());
    }

    static string Notes(WordInfo? info,WordInfo? other,bool original,bool mixed)
    {
        if (info==null) return "";
        var notes=new StringBuilder();
        void Note(string value) => notes.Append("<span class='note'>").Append(E(value)).Append("</span>");
        if (mixed && !DocRefract.Core.Diff.StyleSignature.SameCitationFormatting(info,other))
        {
            // List only fragments the other side lacks, one note per style.
            var rest=(other?.Formatting??[]).Select(f=>(f.Text,f.ComparisonStyle)).ToList();
            foreach(var style in info.Formatting.Where(f=>!rest.Remove((f.Text,f.ComparisonStyle))).GroupBy(f=>f.Style))
                Note("直接格式 · "+style.Key+string.Concat(style.Select(f=>$"「{f.Text}」")));
        }
        for(int i=0;i<info.Equations.Count;i++)
        {
            var eq=info.Equations[i];
            var opposite=other?.Equations.ElementAtOrDefault(i) ?? "";
            var marked=original ? Highlight(eq,opposite).Item1 : Highlight(opposite,eq).Item2;
            notes.Append($"<span class='note'>公式 {i+1}　{marked}</span>");
        }
        foreach(var c in info.Citations) Note($"{c.Source}　{c.Display}　{c.Key}");
        foreach(var c in info.References) Note($"{c.Source}　{c.Display}　{c.Key}"+(c.Computed==null?"":"　推算序号 "+c.Computed));
        if (info.NumberLabel!=null && info.NumberLabel!=other?.NumberLabel) Note("推算序号 "+info.NumberLabel);
        if (info.Numbering!=null && info.Numbering!=other?.Numbering) Note("编号 "+info.Numbering);
        if (info.CellMerge!=other?.CellMerge) Note(info.CellMerge??"未合并");
        for(int i=0;i<info.Charts.Count;i++)
        {
            var chart=info.Charts[i];
            var peer=other?.Charts.ElementAtOrDefault(i);
            if (chart==peer) continue;
            Note($"图表 {i+1} · {chart.Type}");
            if (chart.Data!=peer?.Data)
            {
                var opposite=peer?.Data ?? "";
                var marked=original ? Highlight(chart.Data,opposite).Item1 : Highlight(opposite,chart.Data).Item2;
                notes.Append($"<span class='note'>{marked}</span>");
            }
            else if (chart.DefinitionHash!=peer.DefinitionHash)
                Note("图表定义 "+chart.DefinitionHash[..12]);
            if (chart.WorkbookHash!=peer?.WorkbookHash) Note("工作簿 "+(chart.WorkbookHash?[..12]??"无"));
            if (chart.ExternalTarget!=peer?.ExternalTarget) Note("数据源 "+(chart.ExternalTarget??"无"));
        }
        foreach(var r in info.Revisions)
        {
            var action=r.Kind switch{
                "ins"=>"插入","del"=>"删除","moveFrom"=>"移出","moveTo"=>"移入",
                "rPrChange"=>"字符格式","pPrChange"=>"段落格式",_=>r.Kind};
            Note($"{action}　{r.Author}　{r.Date}　{r.Text}");
        }
        if(info.Comment is {} comment)
        {
            Note($"批注 #{comment.Id}　{comment.Author}　{comment.Date}"+
                (comment.ParentId!=null ? $"　回复 #{comment.ParentId}" : ""));
            if(comment.Quote!="") Note($"对应原文　{comment.Quote}");
        }
        var table=info.Table switch {"row"=>"表格行","column"=>"表格列","cell"=>"单元格","table"=>"表格",_=>null};
        if(table!=null) Note(table);
        return notes.ToString();
    }

    static IEnumerable<string> Topics(ChangeRecord change)
    {
        var a=change.BeforeInfo;
        if(change.Numbers!=null) yield return "数值";
        if((change.BeforeBookmark??change.AfterBookmark)!=null) yield return "书签";
        var b=change.AfterInfo;
        if (!(a?.Equations??[]).SequenceEqual(b?.Equations??[])) yield return "公式";
        if (change.CitationChange!=null) yield return "引用";
        if (!(a?.Charts??[]).SequenceEqual(b?.Charts??[])) yield return "图表";
        if (a?.Numbering!=b?.Numbering || a?.NumberLabel!=b?.NumberLabel) yield return "编号";
        if (!(a?.References??[]).SequenceEqual(b?.References??[]))
            foreach(var tag in (a?.References??[]).Concat(b?.References??[]).Select(r=>r.Source switch {
                "HYPERLINK"=>"链接", "SEQ" or "LISTNUM"=>"编号", _=>"交叉引用" }).Distinct()) yield return tag;
        if (!(a?.Revisions??[]).SequenceEqual(b?.Revisions??[])) yield return "修订";
        if (a?.Comment!=null || b?.Comment!=null) yield return "批注";
        if (a?.Table!=null || b?.Table!=null || (change.BeforeAnchor??change.AfterAnchor)?.Contains("/t[")==true)
            yield return "表格";
    }

    static string CellList(List<ChangeRecord> cells,bool original,Preview preview)
    {
        var html=new StringBuilder();
        // The heading names the table and the changed row or column, so label cells by the other index only.
        bool Shared(string axis) => cells.Select(c=>original?c.BeforeAnchor:c.AfterAnchor).OfType<string>()
            .Select(a=>System.Text.RegularExpressions.Regex.Match(a,$@"/{axis}\[\d+\]").Value)
            .Where(v=>v!="").Distinct().Count()==1;
        var common=Shared("r") ? "r" : Shared("c") ? "c" : null;
        foreach(var c in cells)
        {
            var anchor=original?c.BeforeAnchor:c.AfterAnchor;
            if(anchor==null) continue;
            var info=original?c.BeforeInfo:c.AfterInfo;
            if(info?.Table!=null) continue;
            var text=new InlineText(original?c.BeforeText:c.AfterText,info).Rest();
            var image=preview.Image(original?c.BeforeImage:c.AfterImage,original?c.BeforeMediaHash:c.AfterMediaHash);
            var row=anchor.IndexOf("/r[",StringComparison.Ordinal);
            var place=row<0 ? anchor : anchor[(row+1)..].Replace("/p[0001]","");
            if(common!=null && place.Contains('/'))
                place=string.Join("/",place.Split('/').Where((part,i)=>i>1 || !part.StartsWith(common+"[",StringComparison.Ordinal)));
            html.Append($"<span class='cell'><span>{E(Location(place))}</span>{text}{image}{Notes(info,null,original,true)}</span>");
        }
        return html.ToString();
    }
}
