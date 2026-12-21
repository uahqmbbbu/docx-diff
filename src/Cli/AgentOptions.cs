using DocRefract.Core;
using DocRefract.Core.Model;

internal sealed class AgentOptions
{
    public string? Output { get; private set; }
    public string Mode { get; private set; } = "";
    public bool Stat { get; private set; }
    public bool Check { get; private set; }
    public bool Numbers {get;private set;}
    public bool Bookmarks {get;private set;}
    public bool References {get;private set;}
    public string? Supplement {get;private set;}
    public bool Stdout => Mode!="" || Stat || Check || References;
    private readonly HashSet<ChangeCategory> only = [];
    private readonly HashSet<ChangeCategory> ignored = [];
    private int context;
    private string? section;

    public AgentOptions(string[] args)
    {
        for(int i=2;i<args.Length;i++)
        {
            string option=args[i];
            string Value() => i+1<args.Length && !args[i+1].StartsWith("--") && !string.IsNullOrWhiteSpace(args[i+1])
                ? args[++i] : throw new ArgumentException(option+" 缺少参数");
            switch(option)
            {
                case "--out": Output=Value(); break;
                case "--json" or "--unified" or "--markdown":
                    if (Mode!="" && Mode!=option) throw new ArgumentException("请选择一种标准输出格式");
                    Mode=option;
                    break;
                case "--stat": Stat=true; break;
                case "--check": Check=true; break;
                case "--si": Supplement=Value(); break;
                case "--references": References=true; break;
                case "--numbers": Numbers=true; break;
                case "--bookmarks": Bookmarks=true; break;
                case "--ignore-format": ignored.Add(ChangeCategory.Format); break;
                case "--ignore-layout": ignored.Add(ChangeCategory.Layout); break;
                case "--only":
                    foreach(var name in Value().Split(',',StringSplitOptions.TrimEntries))
                    {
                        if(!Enum.GetNames<ChangeCategory>().Contains(name,StringComparer.OrdinalIgnoreCase))
                            throw new ArgumentException("未知类别 "+name);
                        only.Add(Enum.Parse<ChangeCategory>(name,true));
                    }
                    break;
                case "--context":
                    if(!int.TryParse(Value(),out context) || context is <0 or >100)
                        throw new ArgumentException("--context 需要 0 到 100 的整数");
                    break;
                case "--section": section=Value(); break;
                default: throw new ArgumentException("未知选项 "+option);
            }
        }
    }

    public DiffReport Select(ComparisonResult result)
    {
        var report=result.Report;
        var origins=Numbers || Bookmarks || References || ignored.Contains(ChangeCategory.Format) ||
            (only.Count>0 && !only.Contains(ChangeCategory.Format)) ? null : report.StyleOrigins;
        var changes=report.Changes.Where(c=>(only.Count==0 || only.Contains(c.Category)) && !ignored.Contains(c.Category));
        if (context>0 || section!=null)
        {
            var oldIndex=new ParagraphIndex(result.Before);
            var newIndex=new ParagraphIndex(result.After);
            bool Match(string[] headings) => section==null || headings.Any(h=>h.Contains(section,StringComparison.OrdinalIgnoreCase));
            if(!oldIndex.Headings.Any(Match) && !newIndex.Headings.Any(Match) && section!=null)
                throw new ArgumentException("找不到大纲标题 "+section);
            if(section!=null && origins!=null)
            {
                origins=origins.Where(o=>Match(oldIndex.Get(o.BeforeAnchor,null,0)?.Headings??[]) ||
                    Match(newIndex.Get(o.AfterAnchor,null,0)?.Headings??[])).ToArray();
            }
            changes=changes.Select(c=>c with {
                BeforeContext=oldIndex.Get(c.BeforeAnchor,c.BeforeParts,context),
                AfterContext=newIndex.Get(c.AfterAnchor,c.AfterParts,context)
            }).Where(c=>Match(c.BeforeContext?.Headings??[]) || Match(c.AfterContext?.Headings??[]));
        }
        changes=changes.Select(Manuscript.Annotate);
        if (Numbers || Bookmarks)
            changes=changes.Where(c=>Numbers && c.Numbers!=null || Bookmarks && (c.BeforeBookmark??c.AfterBookmark)!=null);
        var selected=changes.ToList();
        var filters=new List<string>();
        if(only.Count>0) filters.Add("仅 "+string.Join(", ",only));
        if(ignored.Count>0) filters.Add("忽略 "+string.Join(", ",ignored));
        if(section!=null) filters.Add("章节 "+section);
        if(Numbers) filters.Add("数值");
        if(Bookmarks) filters.Add("书签");
        var supplement=Supplement==null?null:new ComparisonService().Inspect(Supplement);
        var issues=Manuscript.CheckReferences(result.After,supplement,out var coverage);
        return report with { StyleOrigins=origins is {Count:>0} ? origins : null, Changes=selected, Summary=DiffSummary.From(selected),
            ReferenceIssues=issues,
            Coverage=coverage,
            Warnings=supplement==null ? report.Warnings : report.Warnings
                .Concat(supplement.Warnings.Select(w=>"SI · "+w)).ToArray(),
            SupplementName=Path.GetFileName(Supplement),
            Tables=Manuscript.Tables(result.Before,selected,true,report.MatchedTables)
                .Concat(Manuscript.Tables(result.After,selected,false,report.MatchedTables)).ToArray(),
            Filter=filters.Count==0 ? null : string.Join(" · ",filters) };
    }

    private sealed class ParagraphIndex
    {
        private readonly Dictionary<string,(int Start,int End,string[] Titles)> positions=new();
        private readonly Dictionary<string,List<string>> texts=new();
        public IEnumerable<string[]> Headings => positions.Values.Select(v=>v.Titles);
        private static string Scope(string anchor)=>anchor.Split('/')[0];

        public ParagraphIndex(DocumentSnapshot doc)
        {
            var stack=new List<(int Level,string Text)>();
            string[] titles=[];
            foreach(var node in doc.Nodes)
            {
                var scope=Scope(node.Anchor);
                if(!texts.TryGetValue(scope,out var lines)) texts[scope]=lines=[];
                if(scope=="body" && node.Kind==NodeKind.Paragraph && node.HeadingLevel is int level)
                {
                    stack.RemoveAll(x=>x.Level>=level);
                    stack.Add((level,node.Text));
                    titles=stack.Select(x=>x.Text).ToArray();
                }
                int start=lines.Count;
                if(node.Kind is not (NodeKind.Section or NodeKind.Image)) lines.Add(node.Text);
                positions[node.Anchor]=(start,lines.Count,scope=="body"?titles:[]);
            }
        }

        public ParagraphContext? Get(string? anchor,DocumentNode[]? parts,int n)
        {
            var first=parts?.FirstOrDefault()?.Anchor??anchor;
            if(first==null || !positions.TryGetValue(first,out var pos)) return null;
            int end=pos.End;
            if(parts?.LastOrDefault() is {} last && positions.TryGetValue(last.Anchor,out var tail)) end=tail.End;
            var lines=texts[Scope(first)];
            return new(pos.Titles,lines[Math.Max(0,pos.Start-n)..pos.Start].ToArray(),
                lines[end..Math.Min(lines.Count,end+n)].ToArray());
        }
    }
}
