using DocRefract.Core.Model;
using System.Text.RegularExpressions;

static partial class Manuscript
{
    [GeneratedRegex(@"(?:\b(?<type>Fig(?:ure)?s?|Tables?|Eq(?:uation)?s?)\.?|(?<type>图|表|公式|式))\s*[\(（]?\s*(?<s>S?)\s*(?<n>[0-9]{1,5})(?!\d)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)]
    private static partial Regex Label();
    [GeneratedRegex(@"\G(?:[a-z]\b)?\s*(?:[,，、–—-]|\band\b|\bto\b|和|及)\s*[\(（]?\s*(?<s>S?)(?<n>[0-9]{1,5})(?!\d)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)]
    private static partial Regex MoreLabels();
    [GeneratedRegex(@"[（(]\s*(?<s>S?)(?<n>[0-9]{1,5})\s*[)）]\s*$",RegexOptions.IgnoreCase)]
    private static partial Regex EquationNumber();
    [GeneratedRegex("""(?:^|\s)\\l\s+(?:"([^"]+)"|(\S+))""",RegexOptions.IgnoreCase)]
    private static partial Regex LocalTarget();

    public static List<ReferenceIssue> CheckReferences(DocumentSnapshot main,DocumentSnapshot? supplement,out ReferenceCoverage coverage)
    {
        var issues=new List<ReferenceIssue>();
        int bookmarks=0,links=0,uncheckedSI=0;
        var definitions=new Dictionary<(string Type,string Prefix,int N),(string Doc,string Anchor)>();
        var uses=new List<(string Doc,string Anchor,string Type,string Prefix,int N)>();
        var documents=new List<(string,DocumentSnapshot)>{("main",main)};
        if(supplement!=null) documents.Add(("si",supplement));
        foreach(var (doc,snapshot) in documents)
        {
            bookmarks+=snapshot.Bookmarks.Count;
            static bool IsCaption(DocumentNode node) => node.Info?.StyleDescription?.Split('·')[0]
                .Contains("Caption",StringComparison.OrdinalIgnoreCase)==true;
            var captions=snapshot.Nodes.Where(IsCaption).Select(n=>n.Text.Trim()).ToHashSet();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var b in snapshot.Bookmarks)
                if(!names.Add(b.Name)) issues.Add(new(doc,b.Anchor,"duplicateBookmark",b.Name,"书签名称重复"));
            foreach(var n in snapshot.Nodes)
            {
                foreach(var r in n.Info?.References??[])
                {
                    string? target=null;
                    if(r.Source is "REF" or "PAGEREF" or "NOTEREF")
                        target=r.Key.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim('"');
                    else if(r.Source=="HYPERLINK")
                    {
                        if(r.Key.StartsWith('#')) target=r.Key[1..];
                        else if(LocalTarget().Match(r.Key) is {Success:true} local)
                            target=local.Groups[1].Success?local.Groups[1].Value:local.Groups[2].Value;
                    }
                    if(target!=null) links++;
                    if(target!=null && !names.Contains(target))
                        issues.Add(new(doc,n.Anchor,"missingBookmark",target,"引用的书签不存在"));
                }
                if(!n.Anchor.StartsWith("body/") || n.Kind is not (NodeKind.Paragraph or NodeKind.TableCell)) continue;
                string text=n.Text.Trim();
                if(!IsCaption(n) && captions.Contains(text)) continue;
                void Define(string type,string prefix,int number)
                {
                    if(!definitions.TryAdd((type,prefix,number),(doc,n.Anchor)))
                        issues.Add(new(doc,n.Anchor,"duplicateLabel",$"{type} {prefix}{number}","疑似重复编号"));
                }
                if(n.Info?.Equations.Count>0 && EquationNumber().Match(text) is {Success:true} eq)
                    Define("Equation",eq.Groups["s"].Value.ToUpperInvariant(),int.Parse(eq.Groups["n"].Value));
                foreach(Match match in Label().Matches(text))
                {
                    var name=match.Groups["type"].Value.ToLowerInvariant();
                    var type=name.StartsWith("fig") || name=="图"?"Figure":name.StartsWith("tab") || name=="表"?"Table":"Equation";
                    var prefix=match.Groups["s"].Value.ToUpperInvariant();
                    int number=int.Parse(match.Groups["n"].Value);
                    int end=match.Index+match.Length;
                    bool caption=match.Index==0 && (end==text.Length || ".:：。".Contains(text[end])
                        || IsCaption(n));
                    if(caption) { Define(type,prefix,number); continue; }
                    uses.Add((doc,n.Anchor,type,prefix,number));
                    while(MoreLabels().Match(text,end) is {Success:true} extra)
                    {
                        if(extra.Groups["s"].Length>0) prefix="S";
                        uses.Add((doc,n.Anchor,type,prefix,int.Parse(extra.Groups["n"].Value)));
                        end+=extra.Length;
                    }
                }
            }
        }
        foreach(var group in definitions.Keys.GroupBy(k=>(k.Type,k.Prefix)))
        {
            int expected=1;
            foreach(var key in group.OrderBy(k=>k.N))
            {
                var where=definitions[key];
                if(key.N>expected)
                    issues.Add(new(where.Doc,where.Anchor,"gap",$"{key.Type} {key.Prefix}{expected}","编号不连续，请核对前一项"));
                expected=key.N+1;
            }
        }
        bool hasSupplement=supplement!=null || definitions.Keys.Any(k=>k.Prefix=="S");
        foreach(var use in uses.Distinct())
        {
            if(use.Prefix=="S" && !hasSupplement) { uncheckedSI++; continue; }
            if(!definitions.ContainsKey((use.Type,use.Prefix,use.N)))
                issues.Add(new(use.Doc,use.Anchor,"missingLabel",$"{use.Type} {use.Prefix}{use.N}","未识别到对应题注，请核对"));
        }
        coverage=new(bookmarks,links,definitions.Count,uses.Distinct().Count()-uncheckedSI,uncheckedSI);
        return issues;
    }
}
