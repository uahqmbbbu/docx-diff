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
        public int Start=-1;
        public bool Result => Start>=0;
    }

    private static void ReadFields(Paragraph p,WordInfo info,IReadOnlyDictionary<string,string> styleMap)
    {
        var stack = new Stack<Field>();
        var visible=new StringBuilder();
        var spans=new List<(int Start,int End)>();
        var runs=new List<(int End,string Style)>();
        Run? last=null;
        void Finish(string code,string display,int start,Field? field=null,Field? outer=null)
        {
            int count=info.Citations.Count;
            AddField(info,code,display,field?.Data,field?.AuxiliaryData,outer);
            if(info.Citations.Count>count) spans.Add((start,start+display.Length));
        }
        foreach(var e in EnumerateDescendantsBounded(p))
        {
            if (HasDeletedRunAncestor(e)) continue;
            if (e is SimpleField simple) Finish(Attr(simple,"instr"),ElementText(simple),visible.Length);
            if (e is FieldChar marker)
            {
                switch (Attr(e,"fldCharType"))
                {
                    case "begin": stack.Push(new() { Data=marker.FieldData?.InnerText }); break;
                    case "separate" when stack.Count>0: stack.Peek().Start=visible.Length; break;
                    case "end" when stack.TryPop(out var done):
                        stack.TryPeek(out var outer);
                        Finish(done.Code.ToString(),done.Display.ToString(),done.Start,done,outer);
                        if (outer?.Result==true) outer.Display.Append(done.Display);
                        break;
                }
            }
            else if (stack.TryPeek(out var current))
            {
                if (e is FieldCode && !current.Result) current.Code.Append(e.InnerText);
                if (e is Text && current.Result) current.Display.Append(e.InnerText);
            }
            var piece=VisiblePiece(e);
            if(piece.Length==0) continue;
            var run=e.Ancestors<Run>().FirstOrDefault();
            var style=run==null ? "math" : run==last ? runs[^1].Style : RunStyleSignature(run,styleMap);
            last=run;
            visible.Append(piece);
            // Merge before normalizing whitespace. Word may split plain text around a field.
            if(runs.Count>0 && runs[^1].Style==style) runs[^1]=(visible.Length,style);
            else runs.Add((visible.Length,style));
        }
        if(spans.Count==0) return;
        // Only replace complete, uniformly formatted field results. Never search for
        // the displayed number: the same digits can occur in equations or prose.
        var raw=visible.ToString();
        var masked=new List<(string Style,string Text)>();
        int pos=0,index=0;
        foreach(var (end,style) in runs)
        {
            var text=new StringBuilder();
            while(index<spans.Count && spans[index].Start<end)
            {
                var (start,stop)=spans[index];
                if(start<pos || stop>end || stop==start ||
                   !raw.AsSpan(start,stop-start).SequenceEqual(info.Citations[index].Display)) return;
                text.Append(raw,pos,start-pos).Append('\u001f');
                pos=stop;
                index++;
            }
            text.Append(raw,pos,end-pos);
            pos=end;
            var normalized=ExtractionUtilities.NormalizeText(text.ToString(),true);
            if(normalized.Length>0) masked.Add((style,normalized));
        }
        if(index!=spans.Count) return;
        // Plain wording can shift the field. Keep all positions when any other
        // styled text is present (in particular, ordinary exponents and indices).
        var plain=RunStyleSignature(new Run(),styleMap);
        if(masked.All(r=>r.Style==plain || r.Text.All(c=>c=='\u001f')))
            masked=masked.Where(r=>r.Style!=plain || r.Text.Contains('\u001f')).ToList();
        info.CitationRuns=masked;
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
