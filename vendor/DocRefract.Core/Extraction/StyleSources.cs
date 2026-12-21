using DocumentFormat.OpenXml;
using DocRefract.Core.Model;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    // Keep the authored values alongside the digest. Share each definition across paragraphs.
    private sealed partial class ObjectIndex
    {
        private readonly Dictionary<string,Dictionary<string,string>> properties=new();

        public bool HasDefaults => properties.ContainsKey("");

        public void AttachStyles(WordInfo info,string? id)
        {
            if(properties.TryGetValue("",out var defaults)) info.Sources["文档默认样式"]=defaults;
            for(int i=0;i<MaxStyleInheritanceDepth && !string.IsNullOrEmpty(id) && styles.TryGetValue(id,out var style);i++)
            {
                if(!properties.TryGetValue(id,out var values)) properties[id]=values=ReadProperties(style);
                if(!info.Sources.TryAdd("样式 "+id,values)) break;
                id=Attr(style.GetFirstChild<W.BasedOn>(),"val");
            }
        }

        // Read the paragraph chain before character styles are attached. Resolve
        // individual attributes, so e.g. a direct "after" keeps the inherited line.
        public Dictionary<string,string>? ResolveParagraph(W.Paragraph p,WordInfo info)
        {
            var props=p.ParagraphProperties;
            var id=Attr(props?.ParagraphStyleId,"val");
            if(id=="" || p.Ancestors<W.Table>().Any() || props?.NumberingProperties!=null) return null;
            var values=new Dictionary<string,string>();
            void Apply(Dictionary<string,string> fields,string prefix)
            {
                var spacing=prefix+"spacing@";
                foreach(var (path,value) in fields)
                    if(path.StartsWith(spacing,StringComparison.Ordinal))
                        values[path[spacing.Length..]]=value;
                    else if(path==prefix+"jc@val") values["align"]=value;
            }
            if(info.Sources.TryGetValue("文档默认样式",out var defaults))
                Apply(defaults,"/pPrDefault/pPr/");
            var chain=new Stack<Dictionary<string,string>>();
            while(id!="")
            {
                if(!info.Sources.TryGetValue("样式 "+id,out var fields) || chain.Count>=MaxStyleInheritanceDepth ||
                    fields.GetValueOrDefault("@type")!="paragraph" ||
                    fields.Keys.Any(k=>k.StartsWith("/pPr/numPr",StringComparison.Ordinal))) return null;
                chain.Push(fields);
                id=fields.GetValueOrDefault("/basedOn@val")??"";
            }
            foreach(var fields in chain) Apply(fields,"/pPr/");
            if(props?.SpacingBetweenLines is {} spacing)
                foreach(var a in spacing.GetAttributes()) values[a.LocalName]=a.Value??"";
            if(props?.Justification!=null) values["align"]=Attr(props.Justification,"val");
            return values;
        }

        private static Dictionary<string,string> ReadProperties(OpenXmlElement root)
        {
            var result=new Dictionary<string,string>();
            void Visit(OpenXmlElement e,string path,int depth)
            {
                EnsureTraversalDepth(depth);
                if(IgnoredStyleElements.Contains(e.LocalName)) return;
                foreach(var a in e.GetAttributes())
                    if(!a.LocalName.StartsWith("rsid",StringComparison.OrdinalIgnoreCase))
                        result[path+"@"+a.LocalName]=a.Value??"";
                if(!e.HasChildren && !e.HasAttributes)
                {
                    if(e.LocalName is "b" or "i") path+="@val";
                    result[path]=e.InnerText=="" ? "开启" : e.InnerText;
                }
                var counts=new Dictionary<string,int>();
                foreach(var child in e.ChildElements)
                {
                    var name=child.LocalName;
                    int n=counts[name]=counts.GetValueOrDefault(name)+1;
                    Visit(child,path+"/"+name+(n==1?"":$"[{n}]"),depth+1);
                }
            }
            Visit(root,"",0);
            return result;
        }
    }
}
