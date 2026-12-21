using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using System.Xml;
using DocumentFormat.OpenXml.Wordprocessing;
using DocRefract.Core.Model;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    private sealed class Field
    {
        public readonly StringBuilder Code = new();
        public readonly StringBuilder Display = new();
        public bool Result;
    }

    private static void ReadFields(Paragraph p,WordInfo info)
    {
        var stack = new Stack<Field>();
        foreach(var e in EnumerateDescendantsBounded(p))
        {
            if (HasDeletedRunAncestor(e)) continue;
            if (e is SimpleField simple) AddField(info,Attr(simple,"instr"),ElementText(simple));
            if (e is FieldChar)
            {
                switch (Attr(e,"fldCharType"))
                {
                    case "begin": stack.Push(new()); break;
                    case "separate" when stack.Count>0: stack.Peek().Result=true; break;
                    case "end" when stack.TryPop(out var done):
                        AddField(info,done.Code.ToString(),done.Display.ToString());
                        if (stack.TryPeek(out var outer) && outer.Result) outer.Display.Append(done.Display);
                        break;
                }
            }
            else if (stack.TryPeek(out var current))
            {
                if (e is FieldCode && !current.Result) current.Code.Append(e.InnerText);
                if (e is Text && current.Result) current.Display.Append(e.InnerText);
            }
        }
    }

    private static void AddField(WordInfo info,string instruction,string display)
    {
        var code=instruction.Trim();
        var fields=code.Split((char[]?)null,3,StringSplitOptions.RemoveEmptyEntries);
        if(fields.Length<2) return;
        // EN.CITE.DATA is an auxiliary field, not a second citation.
        var kind=fields[0].ToUpperInvariant();
        var addin=kind=="ADDIN" ? fields[1].ToUpperInvariant() : "";
        string source;
        string? key=null;
        if (addin=="ZOTERO_ITEM")
        {
            source="Zotero";
            int index=code.IndexOf('{');
            if(index>=0) try
            {
                using var doc=JsonDocument.Parse(code[index..]);
                if(doc.RootElement.ValueKind==JsonValueKind.Object &&
                   doc.RootElement.TryGetProperty("citationItems",out var items) && items.ValueKind==JsonValueKind.Array)
                {
                    var ids=new List<string>();
                    foreach(var item in items.EnumerateArray())
                    {
                        if (item.ValueKind!=JsonValueKind.Object) throw new JsonException();
                        string? id=null;
                        if (item.TryGetProperty("uris",out var uris) && uris.ValueKind==JsonValueKind.Array)
                            id=uris.EnumerateArray().FirstOrDefault().ToString();
                        if(string.IsNullOrEmpty(id) && item.TryGetProperty("id",out var local)) id=local.ToString();
                        if(string.IsNullOrEmpty(id)) throw new JsonException();
                        foreach (var name in new[]{"locator","label","prefix","suffix","suppress-author","author-only"})
                            if(item.TryGetProperty(name,out var v)) id+=$" {name}={v}";
                        ids.Add(id!);
                    }
                    if(ids.Count>0) key=string.Join(" | ",ids);
                }
            }
            catch(JsonException) { }
        }
        else if (addin=="EN.CITE")
        {
            source="EndNote";
            var start=code.IndexOf('<');
            if(start>=0) try
            {
                using var reader=XmlReader.Create(new StringReader(code[start..]),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null});
                var xml=XElement.Load(reader);
                var cites=xml.DescendantsAndSelf().Where(e=>e.Name.LocalName=="Cite").ToArray();
                if(cites.Length>0 && cites.All(c=>c.Elements().Any(x=>x.Name.LocalName=="RecNum" && !string.IsNullOrWhiteSpace(x.Value))))
                    key=string.Join(" | ",cites.Select(c=>
                    string.Join(" ",c.Elements().Where(x=>x.Name.LocalName is "RecNum" or "Pages" or "Prefix" or "Suffix")
                        .Select(x=>x.Name.LocalName+"="+x.Value))));
            }
            catch(XmlException) { }
        }
        else if(kind=="CITATION")
        {
            source="Word";
            key=code[9..].Trim();
        }
        else
        {
            if(kind is "REF" or "PAGEREF" or "NOTEREF" or "HYPERLINK" or "SEQ" or "STYLEREF" or "LISTNUM")
                info.References.Add(new(kind,code[fields[0].Length..].Trim(),display));
            return;
        }
        if(key==null) key="unparsed:"+HashText(code);
        info.Citations.Add(new(source,key,display));
    }
}
