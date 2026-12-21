using DocRefract.Core.Model;

// A review-oriented diff. Anchors are DOCX locations, not patch line numbers.
internal static class AgentText
{
    public static void Print(DiffReport report,AgentOptions options)
    {
        bool markdown=options.Mode=="--markdown";
        void Line(string line) => Console.WriteLine(markdown ? "    "+line : line);
        if(markdown) Console.WriteLine("# Word 差异\n");
        var s=report.Summary;
        if(report.Filter!=null) Line("# "+Clean(report.Filter));
        if (options.Stat || markdown)
            Line($"total {s.Total}  content {s.Content}  format {s.Format}  structure {s.Structure}  layout {s.Layout}  media {s.Media}  visual {s.Visual}");
        foreach(var warning in report.Warnings) Line("! "+warning);
        if(options.References || options.Check || options.Supplement!=null)
        {
            Line($"引用核查 · {report.ReferenceIssues.Count} 处疑点");
            if(report.Coverage is {} audit)
                Line($"书签 {audit.Bookmarks} · 内链 {audit.InternalLinks} · 题注 {audit.Labels} · 文字引用 {audit.Mentions} · 未联查 SI 引用 {audit.UncheckedSI}");
            foreach(var issue in report.ReferenceIssues)
                Line(Clean($"! {issue.Document} {issue.Anchor} {issue.Target} · {issue.Message}"));
        }
        if(options.References) return;
        if(options.Check && report.Warnings.Count==0) Line("未触发已知提取警告，不能保证所有 Word 对象均已覆盖。");
        if(options.Check || options.Stat) return;
        Line("--- "+Clean(report.Before.Name));
        Line("+++ "+Clean(report.After.Name));
        foreach(var c in report.Changes)
        {
            if(markdown) Console.WriteLine($"\n## {c.Id} · {c.Category} · {c.Operation}\n");
            Line($"@@ {c.Id} {c.Category} {c.Operation} {c.BeforeAnchor??"—"} → {c.AfterAnchor??"—"} @@");
            if(c.Confidence<1) Line(FormattableString.Invariant($"? similarity {c.Confidence:0.###}"));
            var context=c.AfterContext??c.BeforeContext;
            if(context?.Headings.Length>0) Line("  § "+Clean(string.Join(" / ",context.Headings)));
            foreach(var text in context?.Previous??[]) Line("  "+Clean(text));
            foreach(bool old in new[]{true,false})
            {
                if ((old?c.BeforeAnchor:c.AfterAnchor)==null && (old?c.BeforeParts:c.AfterParts)==null) continue;
                foreach(var text in Side(c,old))
                    foreach(var row in text.ReplaceLineEndings("\n").Split('\n'))
                        Line((old?"- ":"+ ")+Clean(row));
            }
            foreach(var text in context?.Next??[]) Line("  "+Clean(text));
        }
    }

    private static string Clean(string value) =>
        string.Concat(value.Select(c=>char.IsControl(c) && c!='\t' ? ' ' : c));

    private static IEnumerable<string> Side(ChangeRecord c,bool old)
    {
        if((old?c.BeforeBookmark:c.AfterBookmark) is {} bookmark)
            yield return $"书签 {bookmark.Name} @{bookmark.Offset} {bookmark.Preview}";
        if(c.Numbers is {} nums)
        {
            var values=old?nums.Before:nums.After;
            if(values.Length>0) yield return "数值 "+string.Join(" · ",values);
        }
        var info=old?c.BeforeInfo:c.AfterInfo;
        var other=old?c.AfterInfo:c.BeforeInfo;
        var parts=old?c.BeforeParts:c.AfterParts;
        if(parts!=null)
        {
            foreach(var part in parts) yield return "¶ "+part.Text;
        }
        else if((old?c.BeforeText:c.AfterText) is {Length:>0} text) yield return text;
        if((old?c.BeforeMediaHash:c.AfterMediaHash) is {} media) yield return "media "+media;
        if(c.Category is ChangeCategory.Format or ChangeCategory.Layout)
        {
            foreach(var d in c.StyleChanges??[])
                yield return $"{d.Source} · {d.Property} {(old?d.Before:d.After)??"未设置"}";
            if(c.StyleChanges==null && info?.StyleDescription!=null) yield return info.StyleDescription;
            if(info?.CellMerge!=other?.CellMerge) yield return info?.CellMerge??"未合并";
            else if (c.StyleChanges==null && (info?.Formatting??[]).SequenceEqual(other?.Formatting??[]) && info?.StyleDescription==other?.StyleDescription)
                yield return (old?c.BeforeStyle:c.AfterStyle)??"";
        }
        foreach(var note in Notes(info,other,c.Category==ChangeCategory.Format)) yield return note;
        foreach(var cell in c.CellChanges??[])
            foreach(var note in Notes(old?cell.BeforeInfo:cell.AfterInfo,null,false))
                yield return (old?cell.BeforeAnchor:cell.AfterAnchor)+" "+note;
    }

    private static IEnumerable<string> Notes(WordInfo? info,WordInfo? other,bool format)
    {
        if(info==null) yield break;
        if(format) foreach(var f in info.Formatting) yield return $"直接格式 @{f.Start} {f.Style} {f.Text}";
        if(info.NumberLabel!=other?.NumberLabel && info.NumberLabel!=null) yield return "推算序号 "+info.NumberLabel;
        if(info.Numbering!=other?.Numbering && info.Numbering!=null) yield return "编号 "+info.Numbering;
        if(!info.References.SequenceEqual(other?.References??[]) || !info.Citations.SequenceEqual(other?.Citations??[]))
            foreach(var r in info.References.Concat(info.Citations)) yield return $"{r.Source} {r.Display} → {r.Key}"+(r.Computed==null?"":" 推算序号 "+r.Computed);
        if(!info.Equations.SequenceEqual(other?.Equations??[]))
            foreach(var e in info.Equations) yield return "公式 "+e;
        if(!info.Revisions.SequenceEqual(other?.Revisions??[]))
            foreach(var r in info.Revisions) yield return $"{r.Kind} {r.Author} {r.Date} {r.Text}";
        if(info.Comment!=null && info.Comment!=other?.Comment) yield return info.Comment.ToString();
        for(int i=0;i<info.Charts.Count;i++)
        {
            var chart=info.Charts[i];
            var peer=other?.Charts.ElementAtOrDefault(i);
            if(chart==peer) continue;
            yield return $"图表 {i+1} {chart.Type}";
            if(chart.Data!=peer?.Data) yield return chart.Data.TrimEnd();
            else if(chart.DefinitionHash!=peer.DefinitionHash) yield return "definition "+chart.DefinitionHash;
            if(chart.WorkbookHash!=peer?.WorkbookHash) yield return "workbook "+chart.WorkbookHash;
            if(chart.ExternalTarget!=peer?.ExternalTarget) yield return "source "+chart.ExternalTarget;
        }
    }
}
