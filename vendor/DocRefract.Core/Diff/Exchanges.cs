using System.Text.RegularExpressions;
using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;

internal sealed partial class DiffEngine
{
    // Monotonic alignment can pair swapped sections as a series of replacements.
    // Only reassign a closed permutation of unique matches, never an open chain.
    private static Dictionary<int,ChangeRecord?> Exchanges(IReadOnlyList<Alignment> rows)
    {
        static string? Key(DocumentNode? node)
        {
            if(node?.Kind==NodeKind.Image) return node.MediaHash;
            if(node?.Kind!=NodeKind.Paragraph || node.Text.Length<8 ||
                !node.Anchor.StartsWith("body/p[",StringComparison.Ordinal)) return null;
            // Allow incidental renumbering in prose, but never match on numbers alone.
            return "p:"+(node.Text.Count(char.IsLetter)>=50 ?
                Regex.Replace(node.Text,"[0-9]","#") : node.Text);
        }
        var oldKeys=rows.Select(r=>Key(r.Before)).ToArray();
        var newKeys=rows.Select(r=>Key(r.After)).ToArray();
        var uniqueOld=oldKeys.OfType<string>().CountBy(k=>k).ToDictionary();
        var uniqueNew=newKeys.OfType<string>().CountBy(k=>k).ToDictionary();
        var positions=new Dictionary<string,int>();
        for (int i=0;i<rows.Count;i++)
            if(newKeys[i] is {} k && oldKeys[i]!=null && uniqueNew[k]==1) positions[k]=i;
        var seen=new HashSet<int>();
        var found=new Dictionary<int,ChangeRecord?>();
        for (int i=0;i<rows.Count;i++)
        {
            if(seen.Contains(i)) continue;
            var path=new List<int>();
            int cursor=i;
            while(seen.Add(cursor) && oldKeys[cursor] is {} key && uniqueOld[key]==1 &&
                  positions.TryGetValue(key,out int next) && cursor!=next)
            {
                path.Add(cursor);
                cursor=next;
            }
            if(cursor!=i || path.Count<2) continue;
            var cycle=new List<ChangeRecord>();
            foreach(int index in path)
            {
                var a=rows[index].Before!;
                var b=rows[positions[oldKeys[index]!]].After!;
                long budget=1_000_000;
                var score=Similarity(a.Text,b.Text,ref budget);
                if(score<.92 || a.Anchor==b.Anchor) break;
                cycle.Add(CreateChange(ChangeCategory.Structure,ChangeOperation.Move,a,b)
                    with { Confidence=(decimal)Math.Round(score,4) });
            }
            if(cycle.Count==path.Count)
                for(int j=0;j<path.Count;j++) found[path[j]]=cycle[j];
        }
        return found;
    }
}
