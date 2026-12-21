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

    public static bool HasFormatChange(DocumentNode before, DocumentNode after)
    {
        var a = before.Info?.Formatting ?? [];
        var b = after.Info?.Formatting ?? [];
        bool sameText = before.Text == after.Text;
        // Run lengths omit isolated whitespace runs. The normalized paragraph offsets
        // are reliable even when Word or Pandoc resegments an otherwise identical run.
        if (sameText && !a.SequenceEqual(b)) return true;
        if (before.Style == after.Style) return false;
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
        if (a.Count != b.Count || !Fragments(a).SequenceEqual(Fragments(b))) return true;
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
        return !Stable(a,before.Text.Length).SequenceEqual(Stable(b,after.Text.Length));
    }

    [GeneratedRegex(@"(?:^|,)(?:\d+|\*):(?=style=)")]
    private static partial Regex RunStart();
}
