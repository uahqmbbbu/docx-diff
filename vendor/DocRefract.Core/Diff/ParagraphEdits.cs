using DocRefract.Core.Model;

namespace DocRefract.Core.Diff;

internal sealed partial class DiffEngine
{
    // This runs inside the alignment matrix. Bound the work per cell.
    private static double EdgeSimilarity(string a, string b)
    {
        int length = Math.Min(a.Length, b.Length), head = 0, tail = 0;
        if (length == 0) return 0;
        while (head < Math.Min(length, 32) && a[head] == b[head]) head++;
        while (tail < Math.Min(length - head, 32) && a[^(tail+1)] == b[^(tail+1)]) tail++;
        return (head + tail) / (double)Math.Min(64, Math.Max(a.Length, b.Length));
    }

    private static bool Body(DocumentNode? n) =>
        n is { Kind: NodeKind.Paragraph, Text.Length: > 0 and <= 16000 } &&
        n.Anchor.StartsWith("body/p[", StringComparison.Ordinal);

    // Compare in order. A bounded edit budget avoids quadratic work on long documents.
    private static double Similarity(string a, string b, ref long budget)
    {
        if (a == b) return 1;
        int length = Math.Max(a.Length,b.Length);
        if (Math.Abs(a.Length-b.Length) > length * 0.24) return 0;
        int start = 0, n = a.Length, m = b.Length;
        while (start < Math.Min(n,m) && a[start] == b[start]) start++;
        while (n > start && m > start && a[n-1] == b[m-1]) { n--; m--; }
        n -= start;
        m -= start;
        if (n == 0 || m == 0) return 1 - (n+m)/(double)length;
        long cells = (long)n*m;
        if (cells > Math.Min(budget, 1_000_000)) return 0;
        budget -= cells;
        var row = Enumerable.Range(0,m+1).ToArray();
        for (int i=1; i<=n; i++)
        {
            int previous = row[0];
            row[0] = i;
            for (int j=1; j<=m; j++)
            {
                int old = row[j];
                row[j] = Math.Min(Math.Min(row[j-1], old)+1,
                    previous + (a[start+i-1] == b[start+j-1] ? 0 : 1));
                previous = old;
            }
        }
        return 1 - row[m]/(double)length;
    }

    private static Dictionary<int,ChangeRecord?> GroupParagraphs(
        IReadOnlyList<Alignment> rows, IReadOnlyDictionary<int,int> moves)
    {
        var reserved = moves.Keys.Concat(moves.Values).ToHashSet();
        var result = Exchanges(rows);
        reserved.UnionWith(result.Keys);
        long budget = 20_000_000;
        var candidates = new List<(int Start, int End, double Score)>();
        for (int i=0; i<rows.Count; i++)
        {
            var left = new List<string>();
            var right = new List<string>();
            for (int j=i; j<Math.Min(i+6,rows.Count); j++)
            {
                var (a,b) = rows[j];
                if (reserved.Contains(j) || (a != null && !Body(a)) || (b != null && !Body(b))
                    || a?.Text == b?.Text) break;
                if (a != null) left.Add(a.Text);
                if (b != null) right.Add(b.Text);
                if (left.Count > 1 && right.Count > 1) break;
                if (j == i || Math.Min(left.Count,right.Count) != 1) continue;
                var parts = left.Count == 1 ? right : left;
                if (parts.Count != j-i+1) continue;
                var whole = left.Count == 1 ? left[0] : right[0];
                var joined = string.Concat(parts);
                if (joined.Length > 20000) continue;
                var score = Similarity(whole, joined, ref budget);
                if (score < .80) continue;
                // Don't absorb a short, unrelated insertion next to a small correction.
                if (score < 1 && parts.Any(p => Similarity(whole,p,ref budget) >= score ||
                    !HasFragment(whole,p))) continue;
                candidates.Add((i,j,score));
            }
        }

        foreach (var (start,end,score) in candidates.OrderByDescending(c=>c.Score))
        {
            var indices = Enumerable.Range(start,end-start+1).ToArray();
            if (indices.Any(result.ContainsKey)) continue;
            var before = indices.Select(i=>rows[i].Before).OfType<DocumentNode>().ToArray();
            var after = indices.Select(i=>rows[i].After).OfType<DocumentNode>().ToArray();
            foreach (var i in indices) result[i] = null;
            result[start] = CreateChange(ChangeCategory.Structure,
                before.Length == 1 ? ChangeOperation.Split : ChangeOperation.Merge,
                before[0],after[0]) with
            {
                BeforeParts = before, AfterParts = after,
                BeforeText = string.Join("\n",before.Select(p=>p.Text)),
                AfterText = string.Join("\n",after.Select(p=>p.Text)),
                Confidence = (decimal)Math.Round(score,4)
            };
        }

        // Only pair isolated, unambiguous moves. Repeated boilerplate stays separate.
        var available = Enumerable.Range(0,rows.Count).Where(i=>!reserved.Contains(i) &&
            !result.ContainsKey(i) && (rows[i].Before == null || rows[i].After == null) &&
            Body(rows[i].Before ?? rows[i].After)).ToArray();
        var deleted = available.Where(i=>rows[i].Before != null).ToArray();
        var added = available.Where(i=>rows[i].After != null).ToArray();
        if ((long)deleted.Length*added.Length > 10000) return result;
        var matches = new List<(int From,int To,double Score)>();
        foreach (int i in deleted)
        foreach (int j in added)
        {
            var old = rows[i].Before!;
            var next = rows[j].After!;
            if (old.Anchor == next.Anchor || Math.Min(old.Text.Length,next.Text.Length)<10) continue;
            var score = Similarity(old.Text,next.Text,ref budget);
            if (score >= .82) matches.Add((i,j,score));
        }
        var sources = matches.CountBy(x=>x.From).ToDictionary();
        var targets = matches.CountBy(x=>x.To).ToDictionary();
        foreach (var (i,j,score) in matches)
        {
            if (sources[i]!=1 || targets[j]!=1) continue;
            result[i] = CreateChange(ChangeCategory.Structure,ChangeOperation.Move,
                rows[i].Before,rows[j].After) with { Confidence = (decimal)Math.Round(score,4) };
            result[j] = null;
        }
        return result;
    }

    private static bool HasFragment(string whole,string part)
    {
        int size = Math.Min(3,part.Length);
        foreach (int offset in new[] {0,(part.Length-size)/2,part.Length-size})
            if (whole.Contains(part.Substring(offset,size),StringComparison.Ordinal)) return true;
        return false;
    }
}
