using DocRefract.Core.Diff;
using DocRefract.Core.Model;
using System.Text;

static partial class Review
{
    // Keep the full JSON event stream. Collapse only repeated, identical
    // presentation deltas in the review UI, with each target still searchable.
    // Twin is a neighbouring record that repeats the same content, so both share one card:
    // the format record of a reworded paragraph, or the size record of a replaced picture.
    static IEnumerable<(List<ChangeRecord> Group,ChangeRecord? Twin)> ReviewGroups(DiffReport report)
    {
        var twins = new Dictionary<ChangeRecord,ChangeRecord>(ReferenceEqualityComparer.Instance);
        for(int i=1;i<report.Changes.Count;i++)
        {
            var (a,b)=(report.Changes[i-1],report.Changes[i]);
            if(SameParagraph(a,b)) twins.Add(a,b);
            else if(SamePicture(a,b)) twins.Add(b,a);
        }
        var merged = new HashSet<ChangeRecord>(twins.Values,ReferenceEqualityComparer.Instance);
        var buckets = new Dictionary<(ChangeCategory,string?,string?,bool),List<ChangeRecord>>();
        var ordered = new List<List<ChangeRecord>>();
        foreach(var c in report.Changes)
        {
            if(merged.Contains(c)) continue;
            if(c.Category is not (ChangeCategory.Format or ChangeCategory.Layout)
                || c.BeforeText!=c.AfterText || c.BeforeMediaHash!=null || c.AfterMediaHash!=null
                || c.BeforeInfo?.Table!=null || c.AfterInfo?.Table!=null || Topics(c).Any(t=>t!="表格")
                || (c.Category==ChangeCategory.Format &&
                    !(c.BeforeInfo?.Formatting??[]).SequenceEqual(c.AfterInfo?.Formatting??[])))
            {
                ordered.Add([c]);
                continue;
            }
            // Run lengths differ in every paragraph, so leave them out when only the paragraph style changed.
            var (from,to)=(StyleSignature.Parts(c.BeforeStyle),StyleSignature.Parts(c.AfterStyle));
            bool paragraph=c.Category==ChangeCategory.Format && from.Runs==to.Runs && from.Paragraph!=to.Paragraph;
            var key=(c.Category,paragraph ? from.Paragraph : c.BeforeStyle,paragraph ? to.Paragraph : c.AfterStyle,
                c.BeforeAnchor?.Contains("/t[")==true);
            if(!buckets.TryGetValue(key,out var group))
            {
                group=[];
                buckets.Add(key,group);
                ordered.Add(group);
            }
            group.Add(c);
        }
        foreach(var g in ordered)
        {
            if(g.Count==2) { yield return ([g[0]],null); yield return ([g[1]],null); }
            else yield return (g,twins.GetValueOrDefault(g[0]));
        }
    }

    static bool SamePicture(ChangeRecord size,ChangeRecord picture) =>
        size.Category==ChangeCategory.Layout && picture.Category==ChangeCategory.Media
        && size.Operation==ChangeOperation.Replace && picture.Operation==ChangeOperation.Replace
        && size.BeforeAnchor==picture.BeforeAnchor && size.AfterAnchor==picture.AfterAnchor
        && size.BeforeMediaHash==picture.BeforeMediaHash && size.AfterMediaHash==picture.AfterMediaHash
        && size.BeforeText==picture.BeforeText && size.AfterText==picture.AfterText;

    static bool SameParagraph(ChangeRecord text,ChangeRecord format) =>
        text.Category==ChangeCategory.Content && format.Category==ChangeCategory.Format
        && text.Operation==ChangeOperation.Replace && format.Operation==ChangeOperation.Replace
        && text.CellChanges==null && format.CellChanges==null && text.BeforeText!=text.AfterText
        && text.BeforeAnchor==format.BeforeAnchor && text.AfterAnchor==format.AfterAnchor
        && text.BeforeText==format.BeforeText && text.AfterText==format.AfterText
        && text.BeforeStyle==format.BeforeStyle && text.AfterStyle==format.AfterStyle;

    // The engine saw another style definition, but every property it can name is equal.
    static bool HiddenStyleChange(ChangeRecord c) =>
        c.Category==ChangeCategory.Format && c.CellChanges==null
        && c.BeforeInfo?.StyleDescription==c.AfterInfo?.StyleDescription
        && (c.BeforeInfo?.Formatting??[]).Select(f=>(f.Text,f.Style)).SequenceEqual(
            (c.AfterInfo?.Formatting??[]).Select(f=>(f.Text,f.Style)))
        && StyleSignature.Parts(c.BeforeStyle)!=StyleSignature.Parts(c.AfterStyle);

    static string Targets(List<ChangeRecord> group)
    {
        if(group.Count<2) return "";
        var html=new StringBuilder($"<details class='targets'><summary>全部 {group.Count} 处位置与原文</summary><div class='list'>");
        foreach(var c in group)
        {
            var loc=Location(c.BeforeAnchor);
            if(c.BeforeAnchor!=c.AfterAnchor) loc+=" → "+Location(c.AfterAnchor);
            html.Append($"<div><small>{E(c.Id)}</small><small>{E(loc)}</small><span>{E(c.BeforeText)}</span></div>");
        }
        return html.Append("</div></details>").ToString();
    }

    static string StyleNote(ChangeRecord c,bool original)
    {
        var style=original?c.BeforeStyle:c.AfterStyle;
        if (c.Category==ChangeCategory.Layout && style?.StartsWith("keepNext=")==true)
            return StyleItems(PageRules(style),PageRules(original?c.AfterStyle:c.BeforeStyle));
        var info=original?c.BeforeInfo:c.AfterInfo;
        var other=original?c.AfterInfo:c.BeforeInfo;
        if(info?.StyleDescription==null || info.StyleDescription==other?.StyleDescription) return "";
        return StyleItems(info.StyleDescription,other?.StyleDescription);
    }

    static string PageRules(string? style) => (style??"").Replace("keepNext=","与下段同页 ")
        .Replace("keepLines=","段中不分页 ").Replace("pageBreakBefore=","段前分页 ")
        .Replace("True","是").Replace("False","否").Replace(";breaks="," ").Replace(";"," · ").Trim();

    // Emphasize the properties that the other side lacks.
    static string StyleItems(string style,string? other)
    {
        var known=other?.Split(" · ");
        return "<span class='note style'>"+string.Join(" · ",style.Split(" · ").Select(item=>
            known==null || known.Contains(item) ? E(item) : $"<em>{E(item)}</em>"))+"</span>";
    }
}
