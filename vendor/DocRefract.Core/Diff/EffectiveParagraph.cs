using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;

public sealed record StyleOrigin(string BeforeAnchor,string AfterAnchor,string Property,string Effective,StyleChange[] Changes);

public static partial class StyleSignature
{
    // Return null for an incomplete cascade or a competing spacing mechanism.
    private static string? Effective(Dictionary<string,string> values,string property)
    {
        if(property=="对齐")
        {
            var align=values.GetValueOrDefault("align");
            return align is "left" or "right" or "center" or "both" or "start" or "end" or "distribute"
                ? Display(property,align) : null;
        }
        if(property=="行距")
        {
            var rule=values.GetValueOrDefault("lineRule")??"auto";
            var line=values.GetValueOrDefault("line");
            if(rule is not ("auto" or "exact" or "atLeast") || !int.TryParse(line,out int amount) || amount<=0)
                return null;
            var prefix=rule switch { "exact"=>"固定值 ", "atLeast"=>"最小值 ", _=>"" };
            return prefix+Display(property,line,rule);
        }
        var key=property=="段前" ? "before" : "after";
        var raw=values.GetValueOrDefault(key);
        if(values.ContainsKey(key+"Lines") || values.ContainsKey(key+"Autospacing") ||
            !int.TryParse(raw,out int n) || n<0) return null;
        return Display(property,raw);
    }

    internal static ChangeRecord? SeparateOrigins(DocumentNode before,DocumentNode after,ChangeRecord change,
        List<StyleOrigin> origins)
    {
        if(change.StyleChanges==null || before.Info?.EffectiveParagraph is not {} a ||
           after.Info?.EffectiveParagraph is not {} b) return change;
        var retained=new List<StyleChange>();
        bool removed=false;
        foreach(var group in change.StyleChanges.GroupBy(d=>d.Property=="行距规则" ? "行距" : d.Property))
        {
            var key=group.Key;
            if(key is not ("行距" or "段前" or "段后" or "对齐"))
            {
                retained.AddRange(group);
                continue;
            }
            var old=Effective(a,key);
            var next=Effective(b,key);
            if(old!=null && old==next)
            {
                origins.Add(new(before.Anchor,after.Anchor,key,old,group.ToArray()));
                removed=true;
                continue;
            }
            retained.AddRange(group);
            if(old!=null && next!=null && (group.Count()>1 || group.Any(d=>d.Source=="直接格式")))
                retained.Add(new("生效格式",key,old,next));
        }
        if(!removed && retained.Count==change.StyleChanges.Length) return change;
        if(retained.Count==0)
        {
            // Compare the runs independently; an unchanged paragraph layout must
            // never hide a real character-level change in the same edit.
            var left=before.Style.IndexOf("|runs=",StringComparison.Ordinal);
            var right=after.Style.IndexOf("|runs=",StringComparison.Ordinal);
            if(left>=0 && right>=0 && !HasFormatChange(before with {Style=before.Style[left..]},
                after with {Style=after.Style[right..]})) return null;
        }
        return change with {StyleChanges=retained.Count==0 ? null : retained.ToArray()};
    }
}
