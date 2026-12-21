using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocRefract.Core.Model;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace DocRefract.Core.Extraction;

internal sealed partial class DocxDocumentExtractor
{
    private sealed partial class ObjectIndex
    {
        private sealed record Level(string Format, string Pattern, int Start, int Restart,
            bool Legal, bool Override, string Description);
        private sealed class ListState
        {
            public readonly long?[] Values = new long?[9];
            public readonly int[] Restart = new int[9];
        }

        // Paragraphs in tables participate in the surrounding story's counters.
        // Word continues the abstract list across numIds. A startOverride resets it once per instance.
        private readonly Dictionary<(OpenXmlPart,string),ListState> lists = new();
        private readonly HashSet<(OpenXmlPart,string,int)> appliedStarts = new();
        private readonly Dictionary<(string,int),Level?> levels = new();

        private static OpenXmlElement? Child(OpenXmlElement? element,string name) =>
            element?.ChildElements.FirstOrDefault(x=>x.LocalName==name);

        private OpenXmlElement? Definition(string id) =>
            definitions.GetValueOrDefault(Attr(Child(instances.GetValueOrDefault(id),"abstractNumId"),"val"));

        private Level? GetLevel(string id,int index)
        {
            if (levels.TryGetValue((id,index),out var cached)) return cached;
            var key=index.ToString(CultureInfo.InvariantCulture);
            var replace=instances.GetValueOrDefault(id)?.ChildElements
                .FirstOrDefault(e=>e.LocalName=="lvlOverride" && Attr(e,"ilvl")==key);
            var rule=Child(replace,"lvl") ?? Definition(id)?.ChildElements
                .FirstOrDefault(e=>e.LocalName=="lvl" && Attr(e,"ilvl")==key);
            if (rule==null) return levels[(id,index)]=null;

            string Value(string name)=>Attr(Child(rule,name),"val");
            var format=Value("numFmt");
            if (format=="") format="decimal";
            var pattern=Value("lvlText");
            var start=Attr(Child(replace,"startOverride") ?? Child(rule,"start"),"val");
            var restart=Value("lvlRestart");
            // lvlRestart is one-based, zero means never. Omission selects the previous level.
            if (!int.TryParse(restart,out var trigger) || trigger<0 || trigger>index) trigger=index;
            bool legal=Child(rule,"isLgl")!=null && Value("isLgl") is not ("0" or "false" or "off");
            var description=$"级别 {index} · {format} {pattern} · 起始 {(start==""?"默认":start)}"
                +(restart=="" ? "" : " · 重启 "+restart)+(legal?" · 法律编号":"");
            if (start!="" && !int.TryParse(start,out _)) return levels[(id,index)]=null;
            return levels[(id,index)]=new(format,pattern,int.TryParse(start,out var n)?n:0,trigger-1,legal,Child(replace,"startOverride")!=null,description);
        }

        public (string? Rule,string? Label) Numbering(OpenXmlPart owner,W.Paragraph p,ISet<string> warnings)
        {
            var props=p.ParagraphProperties;
            var direct=props?.GetFirstChild<W.NumberingProperties>();
            string id=Attr(direct?.GetFirstChild<W.NumberingId>(),"val");
            string level=Attr(direct?.GetFirstChild<W.NumberingLevelReference>(),"val");
            string style=Attr(props?.ParagraphStyleId,"val");
            // Use the effective paragraph ilvl, including inherited paragraph style settings.
            for(int i=0;i<MaxStyleInheritanceDepth && (id=="" || level=="") && styles.TryGetValue(style,out var s);i++)
            {
                var num=s.GetFirstChild<W.StyleParagraphProperties>()?.GetFirstChild<W.NumberingProperties>();
                if (level=="") level=Attr(num?.GetFirstChild<W.NumberingLevelReference>(),"val");
                if (id=="") id=Attr(num?.GetFirstChild<W.NumberingId>(),"val");
                style=Attr(s.GetFirstChild<W.BasedOn>(),"val");
            }
            if (id is "" or "0") return default;
            if (level=="") level="0";
            if (!int.TryParse(level,out int current) || current is <0 or >8 || GetLevel(id,current) is not {} rule)
            {
                warnings.Add("编号定义不完整，部分列表无法推算序号");
                return ($"级别 {level} · 定义未解析",null);
            }
            var abstractId=Attr(Child(instances[id],"abstractNumId"),"val");
            if (!lists.TryGetValue((owner,abstractId),out var list)) lists[(owner,abstractId)]=list=new();
            var values=list.Values;
            for (int i=current+1;i<9;i++)
                if(list.Restart[i]==current) values[i]=null;
            list.Restart[current]=rule.Restart;
            bool reset=rule.Override && appliedStarts.Add((owner,id,current));
            values[current]=!reset && values[current] is long previous ? previous+1 : rule.Start;
            if (rule.Format=="none") return (rule.Description,"");
            var result=new StringBuilder();
            for(int i=0;i<rule.Pattern.Length;i++)
            {
                char c=rule.Pattern[i];
                if(c!='%' || i+1==rule.Pattern.Length || rule.Pattern[i+1] is <'1' or >'9')
                {
                    result.Append(c);
                    continue;
                }
                int index=rule.Pattern[++i]-'1';
                if(index>current) continue;
                var source=GetLevel(id,index);
                if(source==null || Format(values[index]??source.Start,rule.Legal?"decimal":source.Format) is not {} label)
                {
                    warnings.Add("部分列表使用未支持的编号格式或缺少上级定义，未推算序号");
                    return (rule.Description,null);
                }
                result.Append(label);
            }
            return (rule.Description,result.ToString());
        }

        private static string? Format(long n,string format)
        {
            switch(format)
            {
                case "none": return "";
                case "decimal": return n.ToString(CultureInfo.InvariantCulture);
                case "decimalZero": return n.ToString("D2",CultureInfo.InvariantCulture);
                case "upperLetter" or "lowerLetter" when n is >=1 and <=780:
                    // Word uses A..Z, AA..ZZ, AAA..ZZZ.
                    return new string((char)((format=="upperLetter"?'A':'a')+(n-1)%26),(int)((n-1)/26+1));
                case "upperRoman" or "lowerRoman" when n is >=1 and <=3999:
                    var roman=new StringBuilder();
                    foreach(var (value,symbol) in new (int,string)[]{(1000,"M"),(900,"CM"),(500,"D"),(400,"CD"),
                        (100,"C"),(90,"XC"),(50,"L"),(40,"XL"),(10,"X"),(9,"IX"),(5,"V"),(4,"IV"),(1,"I")})
                        while(n>=value) { roman.Append(symbol); n-=value; }
                    return format=="upperRoman"?roman.ToString():roman.ToString().ToLowerInvariant();
                case "chineseCounting" or "chineseCountingThousand" when n is >=1 and <=99:
                    const string digits="零一二三四五六七八九";
                    int a=(int)n/10,b=(int)n%10;
                    return (a>1?digits[a].ToString():"")+(a>0?"十":"")+(b>0?digits[b].ToString():"");
                default: return null;
            }
        }
    }
}
