using DocRefract.Core.Model;
using System.Text;
using W=DocumentFormat.OpenXml.Wordprocessing;
using M=DocumentFormat.OpenXml.Math;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    // Pandoc can put start/end markers between blocks. Resolve them against
    // a single stream of text, without assuming both markers share a parent.
    private static List<Bookmark> ReadBookmarks(W.Body body,ImageExtractionState state)
    {
        var active=new Dictionary<string,(string Name,int Start,int Paragraph)>();
        var ranges=new List<(string Name,int Start,int End,int Paragraph)>();
        var text=new StringBuilder();
        var paragraphs=new List<(int Start,string Anchor)>();
        foreach(var e in EnumerateDescendantsBounded(body))
        {
            if(e is W.Paragraph p && state.Paragraphs.TryGetValue(p,out var anchor))
            {
                text.Append('\n');
                paragraphs.Add((text.Length,anchor));
            }
            if(e is W.Text or M.Text && !HasDeletedRunAncestor(e)) text.Append(e.InnerText);
            if(e is W.BookmarkStart)
            {
                var index=e.Ancestors<W.Paragraph>().Any()?paragraphs.Count-1:paragraphs.Count;
                active[Attr(e,"id")]=(Attr(e,"name"),text.Length,index);
            }
            if(e is W.BookmarkEnd && active.Remove(Attr(e,"id"),out var a))
                ranges.Add((a.Name,a.Start,text.Length,a.Paragraph));
        }
        if(active.Count>0) state.Warnings.Add("存在未闭合的书签，目标可能不完整");
        var result=new List<Bookmark>();
        if(paragraphs.Count==0) return result;
        var stream=text.ToString();
        long budget=32_000_000;
        foreach(var r in ranges)
        {
            if(r.Name is "" or "_GoBack") continue;
            int i=Math.Clamp(r.Paragraph,0,paragraphs.Count-1);
            var (start,anchor)=paragraphs[i];
            int offset=Math.Max(0,r.Start-start);
            int from=r.Start,to=r.End;
            bool point=from==to;
            if(point)
            {
                from=start;
                to=i+1<paragraphs.Count ? paragraphs[i+1].Start-1 : stream.Length;
            }
            budget-=to-from;
            if(budget<0 || result.Count>=25000)
            {
                state.Warnings.Add("书签范围总量超过上限，未完整比较");
                break;
            }
            string target=stream[from..to].Trim('\n');
            string preview=target.Length<=160?target:target[..(char.IsLowSurrogate(target[160])?159:160)]+"…";
            result.Add(new(r.Name,anchor,offset,preview,HashText((point?$"@{offset}:":"range:")+target)));
        }
        return result;
    }
}
