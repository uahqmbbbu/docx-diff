using System.Security.Cryptography;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocRefract.Core.Model;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    private static string? MergeDescription(W.TableCell cell)
    {
        var parts = new List<string>();
        foreach (var e in cell.TableCellProperties?.ChildElements ?? default)
        {
            var value = Attr(e,"val");
            if (e.LocalName=="gridSpan" && value!="1") parts.Add("跨列 "+value);
            if (e.LocalName is "vMerge" or "hMerge")
                parts.Add((e.LocalName=="vMerge" ? "纵向" : "横向")+(value=="restart" ? "合并起点" : "合并延续"));
        }
        return parts.Count==0 ? null : string.Join(" · ",parts);
    }

    private sealed class ObjectIndex
    {
        public readonly Dictionary<Uri,ChartInfo> Charts = new();
        public readonly Dictionary<OpenXmlPart,Dictionary<string,string>> Links = new();
        private readonly Dictionary<string,OpenXmlElement> instances = new(), definitions = new(), styles = new();
        private readonly Dictionary<(string,string),string> rules = new();

        public ObjectIndex(MainDocumentPart main)
        {
            if (main.NumberingDefinitionsPart?.Numbering is {} numbering)
                foreach (var e in numbering.ChildElements)
                {
                    if (e.LocalName=="num") instances[Attr(e,"numId")]=e;
                    if (e.LocalName=="abstractNum") definitions[Attr(e,"abstractNumId")]=e;
                }
            if (main.StyleDefinitionsPart?.Styles is {} root)
                foreach (var style in root.Elements<W.Style>()) styles[Attr(style,"styleId")]=style;
        }

        public int? Heading(W.Paragraph p)
        {
            var props=p.ParagraphProperties;
            var level=Attr(props?.GetFirstChild<W.OutlineLevel>(),"val");
            var style=Attr(props?.ParagraphStyleId,"val");
            for (int i=0;i<MaxStyleInheritanceDepth && level=="";i++)
            {
                if (!styles.TryGetValue(style,out var s)) break;
                level=Attr(s.GetFirstChild<W.StyleParagraphProperties>()?.GetFirstChild<W.OutlineLevel>(),"val");
                style=Attr(s.GetFirstChild<W.BasedOn>(),"val");
            }
            return int.TryParse(level,out var n) && n is >=0 and <9 ? n : null;
        }

        public string? Numbering(W.Paragraph p,ISet<string> warnings)
        {
            string id="", level="";
            void Read(OpenXmlElement? props)
            {
                var num=props?.GetFirstChild<W.NumberingProperties>();
                if (id=="") id=Attr(num?.GetFirstChild<W.NumberingId>(),"val");
                if (level=="") level=Attr(num?.GetFirstChild<W.NumberingLevelReference>(),"val");
            }
            Read(p.ParagraphProperties);
            var style=Attr(p.ParagraphProperties?.ParagraphStyleId,"val");
            for (int i=0;i<MaxStyleInheritanceDepth && (id=="" || level=="") && styles.TryGetValue(style,out var s);i++)
            {
                Read(s.GetFirstChild<W.StyleParagraphProperties>());
                style=Attr(s.GetFirstChild<W.BasedOn>(),"val");
            }
            if (id is "" or "0") return null;
            if (level=="") level="0";
            if (rules.TryGetValue((id,level),out var cached)) return cached;
            static OpenXmlElement? Child(OpenXmlElement? e,string name) =>
                e?.ChildElements.FirstOrDefault(x=>x.LocalName==name);
            var instance=instances.GetValueOrDefault(id);
            var definition=definitions.GetValueOrDefault(Attr(Child(instance,"abstractNumId"),"val"));
            var replace=instance?.ChildElements.FirstOrDefault(e=>e.LocalName=="lvlOverride" && Attr(e,"ilvl")==level);
            var rule=Child(replace,"lvl") ?? definition?.ChildElements.FirstOrDefault(e=>e.LocalName=="lvl" && Attr(e,"ilvl")==level);
            if (rule==null) warnings.Add("编号定义不完整，无法还原部分列表规则");
            string Value(string key)=>Attr(Child(rule,key),"val");
            var start=Attr(Child(replace,"startOverride") ?? Child(rule,"start"),"val");
            var restart=Value("lvlRestart");
            return rules[(id,level)]=$"级别 {level} · {Value("numFmt")} {Value("lvlText")} · 起始 {(start==""?"默认":start)}"
                +(restart=="" ? "" : " · 重启 "+restart);
        }
    }

    private static WordInfo? ReadObjects(OpenXmlPart owner,ImageExtractionState state,W.Paragraph p,WordInfo? info)
    {
        var index=state.Objects;
        if (index.Numbering(p,state.Warnings) is {} rule) (info??=new()).Numbering=rule;
        foreach (var e in EnumerateDescendantsBounded(p))
        {
            if ((e is W.Hyperlink || e.LocalName=="hlinkClick") && !HasDeletedRunAncestor(e))
            {
                if (!index.Links.TryGetValue(owner,out var targets))
                    index.Links[owner]=targets=owner.HyperlinkRelationships.ToDictionary(r=>r.Id,r=>r.Uri.OriginalString);
                var id=GetRelationshipAttribute(e,"id");
                var target="";
                if (!string.IsNullOrEmpty(id) && !targets.TryGetValue(id,out target))
                {
                    state.Warnings.Add("超链接目标缺失");
                    target="unresolved:"+id;
                }
                var anchor=Attr(e,"anchor");
                if (anchor!="") target+="#"+anchor;
                (info??=new()).References.Add(new("HYPERLINK",target,ElementText(e)));
            }
            else if (e.LocalName=="chart" && !HasDeletedRunAncestor(e))
            {
                var id=GetRelationshipAttribute(e,"id");
                if (owner.Parts.FirstOrDefault(pair=>pair.RelationshipId==id).OpenXmlPart is not ChartPart chart)
                {
                    state.Warnings.Add("图表关系缺失或为扩展图表，未解析其内容");
                    continue;
                }
                if (!index.Charts.TryGetValue(chart.Uri,out var data))
                    index.Charts[chart.Uri]=data=ReadChart(chart,state.Warnings);
                (info??=new()).Charts.Add(data);
            }
            else if (e.LocalName is "OLEObject" or "relIds" or "txbxContent")
                state.Warnings.Add("含嵌入对象、SmartArt 或文本框，未完整比较内部内容和布局");
        }
        if (info?.Citations.Any(c=>c.Key.StartsWith("unparsed:",StringComparison.Ordinal))==true)
            state.Warnings.Add("部分文献域未解析，仅比较域代码摘要和显示值");
        return info;
    }

    private static ChartInfo ReadChart(ChartPart part,ISet<string> warnings)
    {
        var root=part.ChartSpace ?? throw new DocumentProcessingException("图表内容为空");
        var types=new List<string>();
        var data=new System.Text.StringBuilder();
        string? workbook=null, external=null;
        foreach (var e in EnumerateDescendantsBounded(root))
        {
            if (e.LocalName.EndsWith("Chart",StringComparison.Ordinal)) types.Add(e.LocalName);
            if (e.LocalName=="ser") data.Append("系列\n");
            if (e.LocalName is "cat" or "val" or "xVal" or "yVal" or "bubbleSize" && e.Parent?.LocalName=="ser")
                data.Append(e.LocalName).Append('\n');
            if (e.LocalName is "v" or "t" or "f")
            {
                var pos=Attr(e.Parent,"idx");
                data.Append(e.LocalName=="f" ? "公式 " : pos=="" ? "" : "["+pos+"] ").Append(e.InnerText).Append('\n');
            }
            if (e.LocalName!="externalData") continue;
            var id=GetRelationshipAttribute(e,"id");
            var embedded=part.Parts.FirstOrDefault(r=>r.RelationshipId==id).OpenXmlPart;
            if (embedded is EmbeddedPackagePart)
            {
                using var stream=embedded.GetStream(FileMode.Open,FileAccess.Read);
                workbook=Convert.ToHexString(SHA256.HashData(stream));
                warnings.Add("图表嵌入工作簿仅比较文件摘要，未逐单元格比较");
            }
            else
            {
                external=part.ExternalRelationships.FirstOrDefault(r=>r.Id==id)?.Uri.OriginalString;
                warnings.Add("图表外部数据源未读取或关系缺失");
            }
        }
        // The relationship ID is package-local. Its resolved target is compared separately.
        var definition=(OpenXmlElement)root.CloneNode(true);
        foreach(var source in definition.ChildElements.Where(x=>x.LocalName=="externalData"))
            source.RemoveAttribute("id",RelationshipsNamespace);
        return new(string.Join("+",types),data.ToString(),HashText(CanonicalizeElement(definition)),workbook,external);
    }
}
