using DocumentFormat.OpenXml;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    // Linear notation preserves operand boundaries even when the glyphs are identical.
    private static string Equation(OpenXmlElement e, int depth=0)
    {
        EnsureTraversalDepth(depth);
        string Child(string name) => e.ChildElements.FirstOrDefault(x=>x.LocalName==name) is {} x
            ? Equation(x,depth+1) : "";
        string Join(string separator) => string.Join(separator,e.ChildElements
            .Where(x=>!x.LocalName.EndsWith("Pr",StringComparison.Ordinal))
            .Select(x=>Equation(x,depth+1)));
        string Property(string name,string fallback)
        {
            var p=e.ChildElements.FirstOrDefault(x=>x.LocalName==e.LocalName+"Pr");
            var v=Attr(p?.ChildElements.FirstOrDefault(x=>x.LocalName==name),"val");
            return v=="" ? fallback : v;
        }
        return e.LocalName switch
        {
            "t" => e.InnerText,
            "f" => $"frac({Child("num")}, {Child("den")})",
            "sSup" => $"({Child("e")})^({Child("sup")})",
            "sSub" => $"({Child("e")})_({Child("sub")})",
            "sSubSup" => $"({Child("e")})_({Child("sub")})^({Child("sup")})",
            "rad" => $"root({Child("deg")}, {Child("e")})",
            "m" => $"matrix[{Join("; ")}]",
            "mr" => $"[{Join(", ")}]",
            "d" => Property("begChr","(")+Join(Property("sepChr","|"))+Property("endChr",")"),
            "nary" => $"{Property("chr","∫")}[{Child("sub")},{Child("sup")}]({Child("e")})",
            "acc" => $"{Property("chr","^")}({Child("e")})",
            "r" or "e" or "oMath" or "num" or "den" or "sub" or "sup" or "deg" => Join(""),
            _ => $"{e.LocalName}({Join(", ")})"
        };
    }
}
