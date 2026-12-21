using DocumentFormat.OpenXml.Wordprocessing;
namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    // Chain runs from the root style to the style itself. A later value replaces the inherited one,
    // so an edit to a parent style also shows on the styles based on it.
    private static string StyleDescription(IReadOnlyList<Style> chain)
    {
        var fields=new Dictionary<string,(int Order,string Text)>();
        foreach(var e in chain.SelectMany(style=>EnumerateDescendantsBounded(style)))
        {
            var val=Attr(e,"val");
            var area=Attr(e.Ancestors<TableStyleProperties>().FirstOrDefault(),"type");
            void Set(int order,string name,string text) => fields[area+"/"+name]=(order,text);
            if(e is RunFonts)
                foreach(var (name,label) in new[]{("eastAsia","中文字体"),("ascii","西文字体"),("hAnsi","高位西文字体"),("cs","复杂文字字体")})
                    if(Attr(e,name) is {Length:>0} family) Set(7,name,label+" "+family);
            if(e.LocalName=="spacing")
            {
                foreach(var (order,key,label) in new[]{(0,"before","段前"),(1,"after","段后"),(2,"line","行距")})
                    if(int.TryParse(Attr(e,key),out var amount))
                        Set(order,key,label+(key=="line" && Attr(e,"lineRule") is "auto" or ""
                            ? FormattableString.Invariant($"{amount/240.0:0.##} 倍")
                            : FormattableString.Invariant($"{amount/20.0:0.##} pt")));
            }
            if (e.LocalName is "keepNext" or "keepLines" or "pageBreakBefore")
            {
                var name=e.LocalName switch { "keepNext"=>"与下段同页", "keepLines"=>"段中不分页", _=>"段前分页" };
                Set(6,e.LocalName,name+(val is "0" or "false" or "off" ? " 否" : " 是"));
            }
            if(e.LocalName=="jc") Set(3,"jc",val switch {"center"=>"居中","left"=>"左对齐","right"=>"右对齐","both"=>"两端对齐",_=>"对齐 "+val});
            if(e.LocalName=="sz" && int.TryParse(val,out int size))
                Set(4,"sz",FormattableString.Invariant($"{size/2.0:0.#} pt"));
            if(e.Parent?.LocalName is "tblBorders" or "tcBorders")
            {
                var edge=e.LocalName switch{"top"=>"上边框","bottom"=>"下边框",_=>e.LocalName};
                var width=int.TryParse(Attr(e,"sz"),out var n)?FormattableString.Invariant($" {n/8.0:0.###} pt"):"";
                Set(5,"border-"+e.LocalName,(area=="firstRow"?"首行":"")+edge+" "+(val=="single"?"单线":val)+width);
            }
        }
        return string.Join(" · ",fields.Values.OrderBy(f=>f.Order).Select(f=>f.Text).Prepend(Attr(chain[^1],"styleId")));
    }
}
