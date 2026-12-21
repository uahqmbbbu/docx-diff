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
        public string? Data;
        public string? AuxiliaryData;
        public bool Result;
    }

    private static void ReadFields(Paragraph p,WordInfo info)
    {
        var stack = new Stack<Field>();
        foreach(var e in EnumerateDescendantsBounded(p))
        {
            if (HasDeletedRunAncestor(e)) continue;
            if (e is SimpleField simple) AddField(info,Attr(simple,"instr"),ElementText(simple));
            if (e is FieldChar marker)
            {
                switch (Attr(e,"fldCharType"))
                {
                    case "begin": stack.Push(new() { Data=marker.FieldData?.InnerText }); break;
                    case "separate" when stack.Count>0: stack.Peek().Result=true; break;
                    case "end" when stack.TryPop(out var done):
                        stack.TryPeek(out var outer);
                        AddField(info,done.Code.ToString(),done.Display.ToString(),done.Data,done.AuxiliaryData,outer);
                        if (outer?.Result==true) outer.Display.Append(done.Display);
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

    private static string? EndNoteKey(string xml)
    {
        try
        {
            using var reader=XmlReader.Create(new StringReader(xml),
                new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null });
            var cites=XElement.Load(reader).DescendantsAndSelf().Where(e=>e.Name.LocalName=="Cite").ToArray();
            if(cites.Length==0 || cites.Any(c=>!c.Elements().Any(x=>x.Name.LocalName=="RecNum" && !string.IsNullOrWhiteSpace(x.Value))))
                return null;
            return string.Join(" | ",cites.Select(c=>string.Join(" ",c.Elements()
                .Where(x=>x.Name.LocalName is "RecNum" or "Pages" or "Prefix" or "Suffix")
                .Select(x=>x.Name.LocalName+"="+x.Value))));
        }
        catch(XmlException) { return null; }
    }

    private static readonly UTF8Encoding FieldEncoding=new(false,true);

    private static string? EndNoteDataKey(string? data)
    {
        if(string.IsNullOrWhiteSpace(data)) return null;
        try
        {
            var xml=FieldEncoding.GetString(Convert.FromBase64String(data));
            return EndNoteKey(xml.TrimStart('\uFEFF').TrimEnd('\0'));
        }
        catch(FormatException) { return null; }
        catch(DecoderFallbackException) { return null; }
    }

    private static void AddField(WordInfo info,string instruction,string display,
        string? data=null,string? auxiliary=null,Field? outer=null)
    {
        var code=instruction.Trim();
        var fields=code.Split((char[]?)null,3,StringSplitOptions.RemoveEmptyEntries);
        if(fields.Length<2) return;
        // EN.CITE.DATA is an auxiliary field, not a second citation.
        var kind=fields[0].ToUpperInvariant();
        var addin=kind=="ADDIN" ? fields[1].ToUpperInvariant() : "";
        if(addin=="EN.CITE.DATA")
        {
            if(outer!=null && !string.IsNullOrWhiteSpace(data)) outer.AuxiliaryData=data;
            return;
        }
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
            if(start>=0) key=EndNoteKey(code[start..]);
            key??=EndNoteDataKey(data);
            if(key==null && auxiliary!=data) key=EndNoteDataKey(auxiliary);
            // Even unreadable fields with identical instructions may refer to different records.
            if(key==null && (data!=null || auxiliary!=null))
                key="unparsed:"+HashText(code+"\0"+data+"\0"+auxiliary);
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
