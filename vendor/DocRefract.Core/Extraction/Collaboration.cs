using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;
using DocRefract.Core.Model;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    private static void ExtractComments(MainDocumentPart main,W.Body body,
        IReadOnlyDictionary<string,string> styles, BoundedNodeCollector nodes, ImageExtractionState images)
    {
        if (main.WordprocessingCommentsPart is not { Comments: {} comments } part) return;
        var positions=new Dictionary<string,(int Start,int End)>();
        var text=new StringBuilder();
        foreach(var e in EnumerateDescendantsBounded(body))
        {
            if (e is W.CommentRangeStart) positions[Attr(e,"id")]=(text.Length,text.Length);
            if (e is W.CommentRangeEnd && positions.TryGetValue(Attr(e,"id"),out var span))
                positions[Attr(e,"id")]=(span.Start,text.Length);
            if(e is W.Text t && !HasDeletedRunAncestor(e)) text.Append(t.Text);
            if(e is W.Paragraph) text.Append('\n');
        }
        var ids=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var c in comments.Elements<W.Comment>())
        {
            var pid=Attr(c.Elements<W.Paragraph>().LastOrDefault(),"paraId");
            if(pid!="") ids[pid]=Attr(c,"id");
        }
        var parents=new Dictionary<string,string>();
        if(main.WordprocessingCommentsExPart?.CommentsEx is {} extended)
            foreach(var e in extended.ChildElements)
                if(ids.TryGetValue(Attr(e,"paraId"),out var id) &&
                    ids.TryGetValue(Attr(e,"paraIdParent"),out var parent)) parents[id]=parent;

        int number=0;
        foreach(var c in comments.Elements<W.Comment>())
        {
            var id=Attr(c,"id");
            var quote="";
            if (positions.TryGetValue(id,out var range) ||
                (parents.TryGetValue(id,out var rootId) && positions.TryGetValue(rootId,out range)))
            {
                int size=range.End-range.Start;
                quote=text.ToString(range.Start,Math.Min(size,512))+(size>512?"…":"");
            }
            var meta=new CommentInfo(id,Attr(c,"author"),Attr(c,"date"),quote,parents.GetValueOrDefault(id));
            var start=nodes.Items.Count;
            ExtractBlockChildren(part,c,$"comment[{++number:D4}]",NodeKind.Comment,styles,nodes,images,0);
            for(int i=start;i<nodes.Items.Count;i++)
                if(nodes.Items[i].Kind==NodeKind.Comment)
                    nodes.Items[i].Info!.Comment=meta;
        }
    }

    private static void AddRevision(WordInfo info,OpenXmlElement e)
    {
        string kind=e.LocalName;
        if(kind is not ("ins" or "del" or "moveFrom" or "moveTo" or "rPrChange" or "pPrChange")) return;
        var text=string.Concat(EnumerateDescendantsBounded(e)
            .Where(n=>n is W.Text or W.DeletedText).Select(n=>n.InnerText));
        info.Revisions.Add(new(kind,Attr(e,"author"),Attr(e,"date"),text));
    }
}
