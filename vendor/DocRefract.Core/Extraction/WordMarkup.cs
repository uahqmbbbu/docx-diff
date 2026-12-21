using System.Text;
using DocumentFormat.OpenXml;
using DocRefract.Core.Model;
using W = DocumentFormat.OpenXml.Wordprocessing;
using M = DocumentFormat.OpenXml.Math;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    private static string Attr(OpenXmlElement? e, string name) =>
        e?.GetAttributes().FirstOrDefault(a=>a.LocalName==name).Value ?? "";

    private static string DirectStyle(W.Run run,bool normalize=false)
    {
        if (run.RunProperties is not {} props) return "";
        var labels = new List<string>();
        string Font(OpenXmlElement e,string name)
        {
            var value=Attr(e,name);
            return normalize ? FontNames.Key(value)! : value;
        }
        foreach (var e in props.ChildElements)
        {
            var value = Attr(e,"val");
            var label = e.LocalName switch
            {
                "b" => "加粗", "i" => "斜体", "strike" => "删除线",
                "u" when value != "none" => "下划线 " + value,
                "vertAlign" when value == "superscript" => "上标",
                "vertAlign" when value == "subscript" => "下标",
                "color" => "颜色 " + value, "highlight" => "底色 " + value,
                "shd" when value!="nil" && Attr(e,"fill") is not ("" or "auto") => "底纹 " + Attr(e,"fill"),
                "sz" when int.TryParse(value,out var size) => FormattableString.Invariant($"{size/2.0} pt"),
                "rFonts" => string.Join(" · ",new[]{("eastAsia","中文字体"),("ascii","西文字体"),("hAnsi","高位西文字体"),("cs","复杂文字字体")}
                    .Where(f=>Attr(e,f.Item1)!="").Select(f=>f.Item2+" "+Font(e,f.Item1))),
                "rStyle" => "字符样式 " + value,
                _ => ""
            };
            if (label != "" && !(e.LocalName is "b" or "i" or "strike" && value is "false" or "0" or "off"))
                labels.Add(label);
        }
        labels.Sort(StringComparer.Ordinal);
        return string.Join(" · ",labels);
    }

    private static WordInfo? ReadMarkup(W.Paragraph paragraph,IReadOnlyDictionary<string,string> styleMap,string? description)
    {
        var info = new WordInfo { StyleDescription=description };
        if (paragraph.Descendants<W.FieldChar>().Any() || paragraph.Descendants<W.SimpleField>().Any()) ReadFields(paragraph,info,styleMap);
        var visible = new StringBuilder();
        var ranges = new List<(int Start,int End,string Style,string Key)>();
        foreach (var e in EnumerateDescendantsBounded(paragraph))
        {
            AddRevision(info,e);
            if (e is W.Run run && !HasDeletedRunAncestor(run))
            {
                var start = visible.Length;
                visible.Append(ElementText(run));
                var style = DirectStyle(run);
                if (style == "" || start == visible.Length) continue;
                var key = run.RunProperties?.RunFonts==null ? style : DirectStyle(run,true);
                if (ranges.Count>0 && ranges[^1].End == start && ranges[^1].Style == style)
                    ranges[^1] = (ranges[^1].Start,visible.Length,style,key);
                else ranges.Add((start,visible.Length,style,key));
            }
            else if (e is M.Text math && !HasDeletedRunAncestor(e)) visible.Append(math.Text);
            else if (e is M.OfficeMath && !HasDeletedRunAncestor(e)) info.Equations.Add(Equation(e));
        }
        if (ranges.Count != 0)
        {
            // Map raw UTF-16 offsets to the normalized paragraph in a single pass.
            var raw = visible.ToString();
            var text = ExtractionUtilities.NormalizeText(raw,true);
            int pos = 0, consumed = 0;
            foreach (var (start,end,style,key) in ranges)
            {
                // Consume unstyled text too: repeated words may have different formatting.
                var gap = ExtractionUtilities.NormalizeText(raw[consumed..start],true);
                consumed=end;
                if(gap.Length>0)
                {
                    int offset=text.IndexOf(gap,pos,StringComparison.Ordinal);
                    if(offset<0) break;
                    pos=offset+gap.Length;
                }
                var fragment = ExtractionUtilities.NormalizeText(raw[start..end],true);
                if (fragment.Length == 0) continue;
                var at = text.IndexOf(fragment,pos,StringComparison.Ordinal);
                if (at < 0) break;
                info.Formatting.Add(new(at,fragment.Length,fragment,style) { ComparisonStyle=key });
                pos = at+fragment.Length;
            }
        }
        return description==null && info.Formatting.Count==0 && info.SameMarkup(null) ? null : info;
    }
}
