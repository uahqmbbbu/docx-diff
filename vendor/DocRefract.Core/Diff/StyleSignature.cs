// Local addition: read the raw paragraph style written by the DOCX extractor.
using System.Text.RegularExpressions;
using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;

public static partial class StyleSignature
{
    // Raw styles look like "paragraph|runs=12:run,3:run". The lengths follow the wording,
    // so Runs keeps only the distinct run styles.
    public static (string Paragraph, string Runs) Parts(string? style)
    {
        var parts = (style ?? "").Split("|runs=", 2);
        var runs = parts.Length < 2 ? [] : RunStart().Split(parts[1]);
        return (parts[0], string.Join("\n", runs.Distinct().Order(StringComparer.Ordinal)));
    }

    public static List<FormatRange> Comparable(WordInfo? info)
    {
        var ranges=info?.Formatting??[];
        if(ranges.All(r=>r.Style==r.ComparisonStyle)) return ranges;
        return ranges.Select(r=>r with { Style=r.ComparisonStyle }).ToList();
    }

    public static bool SameCitationFormatting(WordInfo? a,WordInfo? b) =>
        a?.CitationRuns!=null && b?.CitationRuns!=null &&
        !a.Citations.SequenceEqual(b.Citations) &&
        a.Citations.All(c=>!c.Key.StartsWith("unparsed:",StringComparison.Ordinal)) &&
        a.Citations.Select(c=>(c.Source,c.Key)).SequenceEqual(b.Citations.Select(c=>(c.Source,c.Key))) &&
        a.CitationRuns.SequenceEqual(b.CitationRuns);

    public static bool HasFormatChange(DocumentNode before, DocumentNode after)
    {
        if(SameCitationFormatting(before.Info,after.Info))
            return Parts(before.Style).Paragraph!=Parts(after.Style).Paragraph;
        var a = Comparable(before.Info);
        var b = Comparable(after.Info);
        bool sameText = before.Text == after.Text;
        // Run lengths omit isolated whitespace runs. The normalized paragraph offsets
        // are reliable even when Word or Pandoc resegments an otherwise identical run.
        if (sameText && !a.SequenceEqual(b)) return true;
        if (before.Style == after.Style && (sameText || a.Count == 0 || b.Count == 0)) return false;
        if (Parts(before.Style) != Parts(after.Style)) return true;
        if (sameText)
        {
            // Keep run order as evidence for properties not represented by FormatRange.
            return !RunStart().Split(before.Style.Split("|runs=",2)[^1])
                .SequenceEqual(RunStart().Split(after.Style.Split("|runs=",2)[^1]));
        }

        static IEnumerable<(string,string)> Fragments(List<FormatRange> ranges) =>
            ranges.Select(f=>(f.Text,f.Style)).OrderBy(f=>f.Text,StringComparer.Ordinal)
                .ThenBy(f=>f.Style,StringComparer.Ordinal);
        if (a.Count != b.Count || !Fragments(a).SequenceEqual(Fragments(b)))
            return before.Style != after.Style;
        if (a.Count==0) return false;
        int prefix = 0, suffix = 0;
        int limit = Math.Min(before.Text.Length, after.Text.Length);
        while (prefix < limit && before.Text[prefix] == after.Text[prefix]) prefix++;
        while (suffix < limit-prefix && before.Text[^(suffix+1)] == after.Text[^(suffix+1)]) suffix++;
        // A repeated fragment in the unchanged prefix or suffix has a known position.
        // An edit elsewhere must not hide moving its formatting to another occurrence.
        IEnumerable<FormatRange> Stable(List<FormatRange> ranges,int length) =>
            ranges.Where(f=>f.Start+f.Length<=prefix || length-f.Start<=suffix)
                  .Select(f=>f.Start+f.Length<=prefix ? f : f with { Start=f.Start-length });
        if (!Stable(a,before.Text.Length).SequenceEqual(Stable(b,after.Text.Length))) return true;
        return MovedRanges(before.Text,after.Text,a,b).Count != 0;
    }

    // Within rewritten passages, offsets alone don't identify repeated literals.
    // Prefer matching neighbours on both sides, then occurrence order when the
    // number of occurrences is unchanged. Leave ambiguous insertions unclassified.
    public static List<(FormatRange Old,FormatRange New)> MovedRanges(
        string oldText,string newText,List<FormatRange> oldRanges,List<FormatRange> newRanges)
    {
        var moved = new List<(FormatRange,FormatRange)>();
        var targets = newRanges.ToLookup(f=>(f.Text,f.Style));
        long budget = 4_000_000;
        foreach (var group in oldRanges.GroupBy(f=>(f.Text,f.Style)))
        {
            var literal = group.Key.Text;
            var right = targets[group.Key].ToArray();
            if (literal.Length==0 || right.Length!=group.Count()) continue;
            budget -= oldText.Length + newText.Length;
            if (budget<0) break;
            var xs=Occurrences(oldText,literal);
            var ys=Occurrences(newText,literal);
            if (xs.Count<2 && ys.Count<2) continue;
            budget -= (long)right.Length*(xs.Count+ys.Count)*16;
            if (budget<0) break;
            foreach (var (x,y) in group.Zip(right))
            {
                int oldIndex=xs.BinarySearch(x.Start), newIndex=ys.BinarySearch(y.Start);
                if (oldIndex<0 || newIndex<0 || x.Length!=literal.Length || y.Length!=literal.Length)
                    continue;
                var forward=Best(oldText,x,newText,ys);
                var reverse=Best(newText,y,oldText,xs);
                if ((forward==y.Start && ys.Count>1) || (reverse==x.Start && xs.Count>1)) continue;
                if ((forward>=0 && forward!=y.Start) || (reverse>=0 && reverse!=x.Start) ||
                    (xs.Count==ys.Count && oldIndex!=newIndex))
                    moved.Add((x,y));
            }
        }
        return moved;
    }

    private static List<int> Occurrences(string text,string literal)
    {
        var positions=new List<int>();
        for (int i=0; (i=text.IndexOf(literal,i,StringComparison.Ordinal))>=0; i++)
            positions.Add(i);
        return positions;
    }

    private static int Best(string source,FormatRange range,string target,List<int> positions)
    {
        int best=0, runnerUp=0, match=-1;
        foreach (int pos in positions)
        {
            int left=0,right=0;
            while (left<16 && left<range.Start && left<pos &&
                   source[range.Start-left-1]==target[pos-left-1]) left++;
            while (right<16 && range.Start+range.Length+right<source.Length &&
                   pos+range.Length+right<target.Length &&
                   source[range.Start+range.Length+right]==target[pos+range.Length+right]) right++;
            int score=left+right;
            // A shared label (B=) is stronger evidence than punctuation (= and comma).
            for (int i=1;i<=left;i++) if (char.IsLetterOrDigit(target[pos-i])) score++;
            for (int i=0;i<right;i++) if (char.IsLetterOrDigit(target[pos+range.Length+i])) score++;
            if (score>best) { runnerUp=best; best=score; match=pos; }
            else runnerUp=Math.Max(runnerUp,score);
        }
        return best>=3 && best>runnerUp ? match : -1;
    }

    [GeneratedRegex(@"(?:^|,)(?:\d+|\*):(?=style=)")]
    private static partial Regex RunStart();
}
