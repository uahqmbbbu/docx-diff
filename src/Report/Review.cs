using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using DocRefract.Core.Model;

static partial class Review
{
    static string E(string? s) => WebUtility.HtmlEncode(s) ?? "";

    // "body/t[0002]/r[0001]/c[0003]" reads as 表格 2 第 1 行 第 3 列. The body itself goes unnamed.
    static string Location(string? anchor)
    {
        if (anchor == null) return "—";
        var parts = Regex.Matches(anchor, @"([a-z]+)(?:\[(\d+)\])?").Select(match =>
        {
            var number = match.Groups[2].Success ? int.Parse(match.Groups[2].Value).ToString() : "";
            return match.Groups[1].Value switch
            {
                "p" => $"第 {number} 段", "r" => $"第 {number} 行", "c" => $"第 {number} 列",
                "body" => "", "t" => $"表格 {number}", "image" => $"图片 {number}", "comment" => $"批注 {number}",
                "footnote" => $"脚注 {number}", "endnote" => $"尾注 {number}",
                "header" => $"页眉 {number}", "footer" => $"页脚 {number}",
                var other => $"{other} {number}"
            };
        }).Where(part => part != "").Select(part => part.Trim()).ToArray();
        return parts.Length == 0 ? "正文" : string.Join(" ", parts);
    }

    static string Warning(string text) => text switch
    {
        "External relationships were detected and were not fetched." => "文档含外部链接，未访问其内容",
        "External image relationships were detected and were not fetched." => "文档含外部链接的图片，未下载",
        "Tracked changes were detected; extracted text reflects the package's current markup." =>
            "文档含修订标记，文字按当前标记状态提取",
        _ => text
    };

    public static string Render(DiffReport report, string template, Preview original, Preview modified)
    {
        var categories = new Dictionary<ChangeCategory,string> {
            [ChangeCategory.Content]="文字", [ChangeCategory.Format]="格式",
            [ChangeCategory.Structure]="结构", [ChangeCategory.Layout]="布局",
            [ChangeCategory.Media]="媒体", [ChangeCategory.Visual]="视觉"
        };
        static string Locations(DocumentNode[]? parts, string? anchor) =>
            parts == null ? Location(anchor) : string.Join("、",parts.Select(n=>Location(n.Anchor)));
        static string Styles(DocumentNode[]? parts, string? style) =>
            parts == null ? E(style) : string.Join("<br>",parts.Select(n=>E(n.Style)));
        var cards = new StringBuilder();
        var kinds = new Dictionary<ChangeCategory,int>();
        var topics = new Dictionary<string,int>();
        var visible = ReviewGroups(report).ToList();
        var counts=report.Changes.SelectMany(c=>c.StyleChanges??[]).GroupBy(d=>d)
            .Where(g=>g.Count()>1).ToDictionary(g=>g.Key,g=>g.Count());
        var common=counts.Count==0 ? "" : "<details class='shared'><summary>重复格式变化 · "+counts.Count+" 项</summary>"+
            string.Concat(counts.Select(pair=>$"<div class='finding'>{StyleSummary(pair.Key)} · {pair.Value} 处</div>"))+"</details>";
        foreach (var (group,twin) in visible)
        {
            var change=group[0];
            var (oldText, newText) = HighlightRuns(
                new(change.BeforeText,change.BeforeInfo,change.BeforeParts),
                new(change.AfterText,change.AfterInfo,change.AfterParts));
            if (change.Category == ChangeCategory.Format && change.BeforeText == change.AfterText)
                (oldText,newText) = FormatComparison(change);
            // Presentation-only cards repeat the paragraph as context, so the page may shorten it.
            bool context = change.Category is ChangeCategory.Format or ChangeCategory.Layout
                && change.CellChanges == null && oldText == newText && oldText != "";
            var lead = context ? $"<p class=\"lead\">{oldText}</p>" : "";
            if (context) oldText = newText = "";
            var tags = Topics(change).Distinct().ToArray();
            foreach(var tag in tags) topics[tag]=topics.GetValueOrDefault(tag)+1;
            List<ChangeCategory> shown = [change.Category];
            if (twin != null) shown.Add(twin.Category);
            foreach(var kind in shown) kinds[kind]=kinds.GetValueOrDefault(kind)+1;
            bool mixed = change.BeforeText!=change.AfterText;
            oldText += Notes(change.BeforeInfo,change.AfterInfo,true,mixed);
            newText += Notes(change.AfterInfo,change.BeforeInfo,false,mixed);
            if (change.CellChanges is {} cells)
            {
                oldText=CellList(cells,true,original);
                newText=CellList(cells,false,modified);
            }
            oldText+=StyleNote(change,true);
            newText+=StyleNote(change,false);
            if (mixed && twin?.Category==ChangeCategory.Format)
            {
                var ranges=DocRefract.Core.Diff.StyleSignature.MovedRanges(
                    change.BeforeText??"",change.AfterText??"",
                    DocRefract.Core.Diff.StyleSignature.Comparable(change.BeforeInfo),DocRefract.Core.Diff.StyleSignature.Comparable(change.AfterInfo));
                foreach(var (from,to) in ranges)
                {
                    oldText+=Position(change.BeforeText!,from);
                    newText+=Position(change.AfterText!,to);
                }
            }
            oldText+=ResearchNotes(change,true);
            newText+=ResearchNotes(change,false);
            oldText += original.Image(change.BeforeImage,change.BeforeMediaHash);
            newText += modified.Image(change.AfterImage,change.AfterMediaHash);
            // A whole column is anchored at its first cell, so its heading skips the row.
            string? Place(string? anchor) => anchor != null && (change.BeforeInfo ?? change.AfterInfo)?.Table == "column"
                ? Regex.Replace(anchor, @"/r\[\d+\](?=/c\[\d+\]$)", "") : anchor;
            var left = E(Locations(change.BeforeParts,Place(change.BeforeAnchor)));
            var right = E(Locations(change.AfterParts,Place(change.AfterAnchor)));
            var operation = change.Operation switch {
                ChangeOperation.Split => $"拆段 · 1 → {change.AfterParts!.Length}",
                ChangeOperation.Merge => $"合段 · {change.BeforeParts!.Length} → 1",
                ChangeOperation.Move => change.BeforeText == change.AfterText ? "移动" : "移动并改写",
                ChangeOperation.Insert => "新增", ChangeOperation.Delete => "删除", _ => "修改"
            };
            operation += (change.BeforeInfo ?? change.AfterInfo)?.Table switch
            {
                "row" => "行", "column" => "列", "cell" => "单元格", _ => ""
            };
            if(group.Count>1) operation+=$" · 同类 {group.Count} 处";
            var remark = change.CitationChange switch {
                "display"=>"仅显示值变化","reference"=>"文献或定位信息变化",
                "unknown"=>"标识未解析",_=>""};
            if (change.Confidence < 1) remark += (remark=="" ? "" : "，") +
                $"推测，文字相似度 {(change.Confidence*100).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)}%";
            if (remark != "") remark = $"<small class=\"remark\">{remark}</small>";
            if (change.BeforeParts != null)
            {
                oldText = oldText.Replace("\u001e","<span class='break'>¶</span>\n");
                newText = newText.Replace("\u001e","<span class='break'>¶</span>\n");
            }
            // A picture and its size are separate records. Only the size record holds the raw geometry.
            var raw = change.Category == ChangeCategory.Media && twin != null ? twin : change;
            static string OriginalStyles(WordInfo? info) => E(string.Join("\n",
                new[]{info?.StyleDescription}.Concat((info?.Formatting??[]).Select(f=>f.Style).Distinct())
                    .Where(s=>!string.IsNullOrEmpty(s))));
            var detail = raw.BeforeStyle == raw.AfterStyle && raw.BeforeParts == null
                && raw.BeforeInfo?.StyleDescription==raw.AfterInfo?.StyleDescription
                && (raw.BeforeInfo?.Formatting??[]).SequenceEqual(raw.AfterInfo?.Formatting??[]) ? "" :
                $"<details class='raw'><summary>原始样式数据</summary><div><code>{OriginalStyles(raw.BeforeInfo)}<br>{Styles(raw.BeforeParts,raw.BeforeStyle)}</code><code>{OriginalStyles(raw.AfterInfo)}<br>{Styles(raw.AfterParts,raw.AfterStyle)}</code></div></details>";
            var format=twin?.Category==ChangeCategory.Format ? twin : change;
            detail=StyleDetails(format,counts)+detail;
            if(change.BeforeMediaHash!=null && change.AfterMediaHash!=null && oldText.Contains("<img ") && newText.Contains("<img ")) detail+=ImageTools;
            if (change.BeforeContext!=null || change.AfterContext!=null)
            {
                static string Nearby(ParagraphContext? context,string? text) => context==null ? "" :
                    E(string.Join("\n",context.Previous))+"\n<strong>"+E(text)+"</strong>\n"+E(string.Join("\n",context.Next));
                detail+=$"<details class='raw'><summary>段落上下文</summary><div><code class='note'>{Nearby(change.BeforeContext,change.BeforeText)}</code><code class='note'>{Nearby(change.AfterContext,change.AfterText)}</code></div></details>";
            }
            bool moved = change.BeforeAnchor != null && change.AfterAnchor != null && left != right;
            var location = change.BeforeAnchor == null ? right : moved ? $"{left} → {right}" : left;
            var badges = string.Concat(shown.Select(k=>$"<span class=\"kind\" data-c=\"{k}\">{categories[k]}</span>"));
            var labels = string.Concat(tags.Select(t=>$"<span class=\"topic\">{t}</span>"));
            var ids = $"<a href=\"#{E(change.Id)}\" title=\"本条链接，编号对应 diff.json\">{E(change.Id)}</a>";
            if (twin != null) ids += $"<a id=\"{E(twin.Id)}\" href=\"#{E(twin.Id)}\" title=\"同一处的另一条记录，已合并显示\">{E(twin.Id)}</a>";
            var style = (moved ? " moved" : "") + (context ? " context" : "");
            cards.Append($"""
                <article id="{E(change.Id)}" class="{style.Trim()}" data-kind="{string.Join(" ",shown.Select(k=>k.ToString()).Concat(tags))}" data-op="{change.Operation}">
                  <header><h2>{location}</h2><div class="what">{badges}<span class="op">{operation}</span>{labels}{remark}</div>
                    <span class="ids">{ids}</span><label class="seen"><input type="checkbox">已看</label></header>
                  <div class="body">{lead}<div class="pair"><section class="old"><small>{left}</small><b aria-label="原稿">-</b><p>{oldText}</p></section>
                  <section class="new"><small>{right}</small><b aria-label="改稿">+</b><p>{newText}</p></section></div>
                  <div class="more">{Targets(group)}{detail}</div></div>
                </article>
                """);
        }
        static string Chip(string key, string label, int count) =>
            $"<button type=\"button\" data-filter=\"{key}\" aria-pressed=\"false\">{label}<span>{count}</span></button>";
        var filters = string.Concat(kinds.OrderBy(k=>k.Key).Select(k=>Chip(k.Key.ToString(),categories[k.Key],k.Value)));
        if (topics.Count > 0) filters += "<i></i>" + string.Concat(topics.Select(t=>Chip(t.Key,t.Key,t.Value)));
        var warning = string.Concat(report.Warnings.Select(w => $"<li>{E(Warning(w))}</li>"));
        bool sameName=string.Equals(report.Before.Name,report.After.Name,StringComparison.OrdinalIgnoreCase);
        string FileLabel(SourceDescriptor file,string side) => sameName
            ? $"{side} · {E(file.Name)} · {E(file.Sha256[..8])}" : E(file.Name);
        // Substitute template tokens once, even when document text contains a token.
        return Regex.Replace(template, @"@@\w+@@", m => m.Value switch {
            "@@BEFORE@@" => FileLabel(report.Before,"原稿"), "@@AFTER@@" => FileLabel(report.After,"改稿"),
            "@@COUNT@@" => visible.Count.ToString(),
            "@@TITLE@@" => visible.Count == 0 && report.Changes.Any(Manuscript.TableLayout) ? "仅表格布局变化" : visible.Count == 0 ? (report.StyleOrigins==null ? "未发现差异" : "仅样式来源变化") : $"{visible.Count} 处改动",
            "@@NOTE@@" => report.Filter!=null ? "已筛选 · "+E(report.Filter) :
                visible.Count == 0 && report.Changes.Any(Manuscript.TableLayout) ? "展开表格布局查看位置。" : visible.Count == 0 ? "在可比较的文字、格式、结构和图片范围内一致。" :
                visible.Count == report.Changes.Count ? "" : $"由 {report.Changes.Count} 条记录合并而来。",
            "@@OPTIONS@@" => filters, "@@CARDS@@" => cards.ToString(),
            "@@AUDIT@@" => ResearchPanel(report)+common,
            "@@WARN@@" => warning, _ => m.Value
        });
    }

    // Word's named highlights use a fixed palette, unlike CSS named colors.
    static string? HighlightColor(string name) => name switch
    {
        "black"=>"000000", "blue"=>"0000FF", "cyan"=>"00FFFF", "green"=>"00FF00",
        "magenta"=>"FF00FF", "red"=>"FF0000", "yellow"=>"FFFF00", "white"=>"FFFFFF",
        "darkBlue"=>"000080", "darkCyan"=>"008080", "darkGreen"=>"008000", "darkMagenta"=>"800080",
        "darkRed"=>"800000", "darkYellow"=>"808000", "darkGray"=>"808080", "lightGray"=>"C0C0C0",
        _=>null
    };

    static double Luminance(string rgb)
    {
        double Channel(int offset)
        {
            double c=Convert.ToInt32(rgb.Substring(offset,2),16)/255.0;
            return c<=0.04045 ? c/12.92 : Math.Pow((c+0.055)/1.055,2.4);
        }
        return 0.2126*Channel(0)+0.7152*Channel(2)+0.0722*Channel(4);
    }

    static string Styled(string encoded,string style)
    {
        static string? Rgb(string value) => value.Length==6 && value.All(char.IsAsciiHexDigit) ? value : null;
        string? foreground=null,highlight=null,fill=null;
        foreach(var label in style.Split(" · "))
        {
            var tag=label switch { "加粗"=>"strong", "斜体"=>"em", "上标"=>"sup", "下标"=>"sub", _=>null };
            if(tag!=null) encoded=$"<{tag}>{encoded}</{tag}>";
            else if(label.StartsWith("颜色 ",StringComparison.Ordinal)) foreground=Rgb(label[3..]);
            else if(label.StartsWith("底色 ",StringComparison.Ordinal)) highlight=HighlightColor(label[3..]);
            else if(label.StartsWith("底纹 ",StringComparison.Ordinal)) fill=Rgb(label[3..]);
        }
        if((highlight??fill) is {} background)
        {
            foreground??=Luminance(background)<0.179 ? "FFFFFF" : "000000";
            return $"<span class='ink' style='color:#{foreground};background-color:#{background}'>{encoded}</span>";
        }
        if(foreground!=null)
        {
            // Leave midtones on the report background in both color schemes.
            var contrast=Luminance(foreground) switch { <0.16=>" dark-ink", >0.28=>" light-ink", _=>"" };
            return $"<span class='ink{contrast}' style='color:#{foreground}'>{encoded}</span>";
        }
        return encoded;
    }

    // Consume normalized text in order. Diff boundaries can fall inside a Word run.
    sealed class InlineText
    {
        public readonly string Text;
        readonly List<FormatRange> ranges;
        int pos,index;

        public InlineText(string? text,WordInfo? info,DocumentNode[]? parts=null)
        {
            if(parts==null)
            {
                Text=text??"";
                ranges=info?.Formatting??[];
                return;
            }
            // XML 1.0 disallows U+001E, so it cannot collide with a Word line break.
            Text=string.Join("\u001e",parts.Select(p=>p.Text));
            ranges=[];
            int offset=0;
            foreach(var part in parts)
            {
                foreach(var r in part.Info?.Formatting??[]) ranges.Add(r with { Start=r.Start+offset });
                offset+=part.Text.Length+1;
            }
        }

        public string Take(int length)
        {
            int end=pos+length;
            var html=new StringBuilder();
            while(pos<end)
            {
                while(index<ranges.Count && ranges[index].Start+ranges[index].Length<=pos) index++;
                var r=index<ranges.Count ? ranges[index] : null;
                var styled=r!=null && r.Start<=pos;
                int stop=Math.Min(end,styled ? r!.Start+r.Length : r?.Start??end);
                var encoded=E(Text[pos..stop]);
                html.Append(styled ? Styled(encoded,r!.Style) : encoded);
                pos=stop;
            }
            return html.ToString();
        }
        public string Rest() => Take(Text.Length-pos);
    }

    static (string,string) Highlight(string a,string b) => HighlightRuns(new(a,null),new(b,null));

    // Align Latin words and individual CJK characters. Bound memory for long paragraphs.
    static (string,string) HighlightRuns(InlineText original, InlineText modified)
    {
        var a=original.Text;
        var b=modified.Text;
        if (a == b) return (original.Rest(), modified.Rest());
        static string[] Split(string s) => Regex.Matches(s, @"[a-zA-Z0-9_]+|\s+|[\uD800-\uDBFF][\uDC00-\uDFFF]|.")
            .Select(m => m.Value).ToArray();
        var x = Split(a);
        var y = Split(b);
        int start = 0, endX = x.Length, endY = y.Length;
        while (start < Math.Min(endX,endY) && x[start] == y[start]) start++;
        while (endX > start && endY > start && x[endX-1] == y[endY-1]) { endX--; endY--; }
        int prefix=x.Take(start).Sum(t=>t.Length);
        var left = new Marks("del",original,prefix);
        var right = new Marks("ins",modified,prefix);
        int n = endX-start, m = endY-start;
        if ((long)(n+1)*(m+1) > 500000 || n*m == 0)
        {
            for(int i=start;i<endX;i++) left.Add(x[i],true);
            for(int i=start;i<endY;i++) right.Add(y[i],true);
            return (left.Finish(),right.Finish());
        }
        var lengths = new int[n+1,m+1];
        for (int i=n-1; i>=0; --i)
            for (int j=m-1; j>=0; --j)
                lengths[i,j] = x[start+i] == y[start+j] ? 1+lengths[i+1,j+1]
                    : Math.Max(lengths[i+1,j], lengths[i,j+1]);
        int u=0, v=0;
        while (u<n || v<m)
        {
            if (u<n && v<m && x[start+u] == y[start+v])
            {
                left.Add(x[start+u++],false);
                right.Add(y[start+v++],false);
            }
            else if (v==m || (u<n && lengths[u+1,v]>=lengths[u,v+1])) left.Add(x[start+u++],true);
            else right.Add(y[start+v++],true);
        }
        return (left.Finish(),right.Finish());
    }

    // One mark per run of changed tokens. White space between two changed words joins the run,
    // so a rewritten phrase reads as one block.
    sealed class Marks(string tag,InlineText text,int prefix)
    {
        readonly StringBuilder html=new();
        int plain=prefix,run,gap;
        public void Add(string token, bool changed)
        {
            if (changed)
            {
                if(plain>0) html.Append(text.Take(plain));
                plain=0;
                run+=gap+token.Length;
                gap=0;
            }
            else if (run>0 && string.IsNullOrWhiteSpace(token)) gap+=token.Length;
            else
            {
                Close();
                plain+=token.Length;
            }
        }
        void Close()
        {
            if (run>0) html.Append($"<{tag}>{text.Take(run)}</{tag}>");
            plain+=gap;
            run=gap=0;
        }
        public string Finish() { Close(); return html.Append(text.Rest()).ToString(); }
    }
}
