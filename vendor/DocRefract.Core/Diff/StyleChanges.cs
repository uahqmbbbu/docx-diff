using DocRefract.Core.Extraction;
using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;

public sealed record StyleChange(string Source,string Property,string? Before,string? After);

public static partial class StyleSignature
{
    private static readonly Dictionary<string,string> ParagraphFields=new()
    {
        ["style"]="段落样式", ["align"]="对齐", ["before"]="段前", ["after"]="段后",
        ["line"]="行距", ["rule"]="行距规则", ["left"]="左缩进", ["right"]="右缩进", ["first"]="首行缩进", ["hanging"]="悬挂缩进"
    };

    private static string Label(string path) => path.Split('/').Last() switch
    {
        "rFonts@eastAsia"=>"中文字体", "rFonts@ascii"=>"西文字体", "rFonts@hAnsi"=>"高位西文字体",
        "rFonts@cs"=>"复杂文字字体", "b" or "b@val"=>"加粗", "i" or "i@val"=>"斜体",
        "color@val"=>"字体颜色", "sz@val"=>"字号", "vertAlign@val"=>"上下标",
        "spacing@before"=>"段前", "spacing@after"=>"段后", "spacing@line"=>"行距", "spacing@lineRule"=>"行距规则",
        "jc@val"=>"对齐", "basedOn@val"=>"基础样式", "shd@fill"=>"底纹", "highlight@val"=>"高亮",
        "ind@left"=>"左缩进", "ind@right"=>"右缩进", "ind@firstLine"=>"首行缩进",
        _=>path.TrimStart('/')
    };

    private static string? Display(string label,string? value,string? rule=null)
    {
        if(string.IsNullOrEmpty(value)) return null;
        if(label is "加粗" or "斜体")
            return value is "0" or "off" or "false" ? "关闭" : "开启";
        if(label=="行距规则") return value switch { "exact"=>"固定值","atLeast"=>"最小值","auto"=>"按倍数",_=>value };
        if(label=="对齐") return value switch { "left"=>"左对齐","center"=>"居中","right"=>"右对齐","both"=>"两端对齐",_=>value };
        if(int.TryParse(value,out int n))
        {
            if(label=="行距") return rule is "exact" or "atLeast"
                ? FormattableString.Invariant($"{n/20.0:0.##} pt") : FormattableString.Invariant($"{n/240.0:0.###} 倍");
            if(label=="字号") return FormattableString.Invariant($"{n/2.0:0.##} pt");
            if(label is "段前" or "段后" or "左缩进" or "右缩进" or "首行缩进" or "悬挂缩进")
                return FormattableString.Invariant($"{n/20.0:0.##} pt");
        }
        return value;
    }

    internal static StyleChange[]? Describe(DocumentNode before,DocumentNode after)
    {
        var changes=new List<StyleChange>();
        static Dictionary<string,string> Paragraph(string style)
        {
            var result=new Dictionary<string,string>();
            if(style.StartsWith("style=",StringComparison.Ordinal))
                foreach(var field in Parts(style).Paragraph.Split(';'))
                    if(field.Split('=',2) is [var key,var value]) result[key]=value;
            return result;
        }
        var a=Paragraph(before.Style);
        var b=Paragraph(after.Style);
        foreach(var (key,label) in ParagraphFields)
        {
            var old=Display(label,a.GetValueOrDefault(key),a.GetValueOrDefault("rule"));
            var next=Display(label,b.GetValueOrDefault(key),b.GetValueOrDefault("rule"));
            if(old!=next) changes.Add(new("直接格式",label,old,next));
        }
        // A switch to another style is already reported by its ID. Compare definitions
        // shared by both sides, including ancestors of paragraph and character styles.
        var from=before.Info?.Sources??[];
        var to=after.Info?.Sources??[];
        foreach(var source in from.Keys.Union(to.Keys))
        {
            var left=from.GetValueOrDefault(source);
            var right=to.GetValueOrDefault(source);
            if(source!="文档默认样式" && (left==null || right==null)) continue;
            left??=[];
            right??=[];
            foreach(var path in left.Keys.Union(right.Keys))
            {
                var old=left.GetValueOrDefault(path);
                var next=right.GetValueOrDefault(path);
                if(old==next) continue;
                if(path.Contains("/rFonts@") && FontNames.IsFamily(path.Split('@')[^1]) &&
                    FontNames.Key(old)==FontNames.Key(next)) continue;
                // Only paragraph properties participate in the effective paragraph cascade.
                var label=Label(path);
                if(label is "段前" or "段后" or "行距" or "行距规则" or "对齐")
                {
                    var prefix=source=="文档默认样式" ? "/pPrDefault/pPr/" : "/pPr/";
                    if(!path.StartsWith(prefix,StringComparison.Ordinal) || path.IndexOf('/',prefix.Length)>=0 ||
                        (source!="文档默认样式" && (left.GetValueOrDefault("@type")!="paragraph" || right.GetValueOrDefault("@type")!="paragraph")))
                        label=path.TrimStart('/');
                }
                var rule=path+"Rule";
                var x=Display(label,old,left.GetValueOrDefault(rule));
                var y=Display(label,next,right.GetValueOrDefault(rule));
                changes.Add(new("继承"+source,label,x==y ? old : x,x==y ? next : y));
            }
        }
        return changes.Count==0 ? null : changes.ToArray();
    }
}
