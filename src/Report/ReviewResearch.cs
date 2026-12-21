using DocRefract.Core.Model;
using System.Text;

static partial class Review
{

    static string ResearchPanel(DiffReport report)
    {
        var html=new StringBuilder("<div class='audit'>");
        if(report.StyleOrigins is {Count:>0} origins)
        {
            html.Append($"<details><summary>样式来源变化 · {origins.Count} 项</summary><p>以下属性的生效值相同，不计入格式变化。</p>");
            foreach(var group in origins.GroupBy(o=>(o.Property,o.Effective,Details:System.Text.Json.JsonSerializer.Serialize(o.Changes))))
            {
                html.Append($"<div class='finding'><strong>{E(group.Key.Property)}　{E(group.Key.Effective)} → {E(group.Key.Effective)} · {group.Count()} 处</strong>");
                foreach(var d in group.First().Changes) html.Append($"<div>{StyleSummary(d)}</div>");
                html.Append("<details><summary>查看位置</summary><p>");
                html.AppendJoin("、",group.Select(o=>E(o.BeforeAnchor==o.AfterAnchor ? Location(o.BeforeAnchor)
                    : Location(o.BeforeAnchor)+" → "+Location(o.AfterAnchor))));
                html.Append("</p></details></div>");
            }
            html.Append("</details>");
        }
        var issues=report.ReferenceIssues;
        html.Append($"<details><summary>引用核查 · {issues.Count} 处疑点</summary><p>核对改稿书签、内部链接和可识别的图表与公式编号。题注按文字推断，请人工确认。")
            .Append(report.SupplementName==null ? "未联查其他文件。" : $"联查 SI · {E(report.SupplementName)}")
            .Append("</p>");
        if(report.Coverage is {} audit)
            html.Append($"<p>书签 {audit.Bookmarks} · 内链 {audit.InternalLinks} · 题注 {audit.Labels} · 文字引用 {audit.Mentions} · 未联查 SI 引用 {audit.UncheckedSI}</p>");
        foreach(var issue in issues)
            html.Append($"<div class='finding'><b>{E(issue.Target)}</b> · {E(issue.Message)}　{(issue.Document=="si"?"SI":"改稿")} {E(Location(issue.Anchor))}</div>");
        html.Append("</details>");
        var layout=report.Changes.Where(Manuscript.TableLayout).ToArray();
        if(layout.Length>0)
        {
            html.Append($"<details><summary>表格布局 · {layout.Length} 处</summary>");
            foreach(var c in layout)
                html.Append($"<div class='finding' id='{E(c.Id)}'>{E(c.Id)} · {E(Location(c.BeforeAnchor))} → {E(Location(c.AfterAnchor))} {StyleDetails(c,new())}<small>{E(c.BeforeStyle)} → {E(c.AfterStyle)}</small></div>");
            html.Append("</details>");
        }
        if(report.Tables.Count>0)
        {
            html.Append("<details class='grids'><summary>整表对照 · 改动单元格已着色</summary>");
            foreach(var group in report.Tables.GroupBy(t=>t.Pair))
            {
                var title=string.Join(" → ",group.Select(t=>Location(t.Anchor)).Distinct());
                var aligned=group.Count()==2 && report.Grids.ContainsKey(group.Key);
                var style=aligned?$" style='--grid-width:{report.Grids[group.Key].Columns.Length*6+3}em'":"";
                html.Append($"<details><summary>{E(title)}</summary><div class='gridpair'{style}>");
                foreach(var table in group)
                {
                    bool old=table.Side=="before";
                    html.Append($"<div class='sheet {(old?"from":"to")}'><table><caption><span>{(old?"原稿":"改稿")} · {table.Rows.Length} 行</span></caption><tbody>");
                    var peer=group.FirstOrDefault(t=>t.Side!=table.Side);
                    var grid=peer==null?null:report.Grids.GetValueOrDefault(group.Key);
                    int Here(AxisMatch m) => old?m.Old:m.New;
                    int There(AxisMatch m) => old?m.New:m.Old;
                    static AxisMatch[] Identity(int count) => Enumerable.Range(0,count).Select(i=>new AxisMatch(i,i)).ToArray();
                    foreach(var row in grid?.Rows??Identity(table.Rows.Length))
                    {
                        int r=Here(row);
                        html.Append($"<tr><th scope='row'>{(r<0?"":(r+1).ToString())}</th>");
                        foreach(var col in grid?.Columns??Identity(table.Rows[r].Length))
                        {
                            int c=Here(col);
                            if(r<0 || c<0) { html.Append("<td class='gap'></td>"); continue; }
                            var cell=table.Rows[r][c];
                            var label=E(Location(cell.Anchor));
                            var value=E(cell.Text);
                            var partial=false;
                            if(grid!=null && There(row)>=0 && There(col)>=0 && cell.Changes.Length>0)
                            {
                                var other=peer!.Rows[There(row)][There(col)].Text;
                                if(other!=cell.Text && !row.Moved && !col.Moved)
                                {
                                    value=old?Highlight(cell.Text,other).Item1:Highlight(other,cell.Text).Item2;
                                    partial=true;
                                }
                            }
                            if(cell.Merge!=null) value+="<small> "+E(cell.Merge)+"</small>";
                            if(cell.Changes.Length>0)
                                value=$"<a href='#{E(cell.Changes[0])}' title='{label} · {E(string.Join(", ",cell.Changes))}'>{(value==""?"∅":value)}</a>";
                            html.Append($"<td class='{(partial?"partial":"")}' title='{label}'>{value}</td>");
                        }
                        html.Append("</tr>");
                    }
                    html.Append("</tbody></table></div>");
                }
                html.Append("</div></details>");
            }
            html.Append("</details>");
        }
        return html.Append("</div>").ToString();
    }

    static string ResearchNotes(ChangeRecord change,bool old)
    {
        var notes=new StringBuilder();
        if ((old?change.BeforeBookmark:change.AfterBookmark) is {} bookmark)
        {
            notes.Append($"<strong>{E(bookmark.Name)}</strong> <span class='note'>段内偏移 {bookmark.Offset} · {E(bookmark.Digest[..10])}</span>")
                .Append(E(bookmark.Preview));
        }
        if(change.Numbers is {} delta)
        {
            var numbers=old?delta.Before:delta.After;
            if(numbers.Length>0)
                notes.Append($"<span class='note numeric'>数值　{E(string.Join("　·　",numbers))}</span>");
        }
        return notes.ToString();
    }

    const string ImageTools="""
        <details class="pixels"><summary>图片叠加与像素差异</summary>
        <div class="pixeltools"><label>原稿 <input type="range" min="0" max="100" value="50" aria-label="改稿不透明度"> 改稿</label>
        <label><input type="checkbox"> 高亮变化</label><output>读取图片中…</output></div>
        <canvas aria-label="图像差异"></canvas></details>
        """;
}
