using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocxDiff.WordReview
{
    internal sealed class IndexRow
    {
        public string Caption { get; private set; }
        public string Summary { get; private set; }
        public string State { get; private set; }
        public string StateColor { get; private set; }
        public string Ink { get; private set; }

        public IndexRow(Card card, bool seen, Intent intent = Intent.None)
        {
            var finding = card.Data as ReportData.Finding;
            var change = card.Data as ReportData.Change;
            Caption = (seen ? "✓  " : "") + (intent == Intent.Keep ? "拟采纳  " : intent == Intent.Drop ? "拟放弃  " : "") + card.Place + "  ·  " +
                (card.Pending ? "未决修订" : Review.Label(card.Data.category));
            State = (card.Risk ? "●  " : "") + (card.Pending ? "待处理" : Review.Label(
                finding == null ? change.operation : finding.status));
            StateColor = card.Risk ? "#A2492D" : finding != null && finding.status == "accepted" ? "#32674E" : "#706D64";
            Ink = seen ? "#79766D" : "#292923";
            if (finding != null)
            {
                var part = finding.parts.First();
                var a = part.@base == null ? "" : part.@base.value;
                var b = part.suggestion == null ? "" : part.suggestion.value;
                var d = part.result == null ? "" : part.result.value;
                var to = finding.status == "extra" ? d : b;
                Summary = finding.category == "text" ? "" : part.property + "  ";
                Summary += String.IsNullOrEmpty(a) ? to : String.IsNullOrEmpty(to) || a == to ? a : a + " → " + to;
                if (finding.category == "text" && finding.parts.Length > 1 && finding.status == "accepted" &&
                    part.result != null && !String.IsNullOrEmpty(part.result.context)) Summary = part.result.context;
            }
            else if (change != null)
            {
                var format = (change.reviewSpans ?? new ReportData.Span[0]).FirstOrDefault(s => s.Format);
                Summary = format != null ? FormatNote(format) : change.styleChanges != null && change.styleChanges.Length > 0 ?
                    change.styleChanges[0].property + "   " + change.afterText : change.afterText ?? change.beforeText;
            }
            else Summary = card.Revision.finalText ?? card.Revision.originalText;
            if (String.IsNullOrWhiteSpace(Summary)) Summary = card.Title;
            Summary = Summary.Replace('\n', ' ').Replace('\r', ' ');
        }

        internal static string FormatNote(ReportData.Span span)
        {
            return span.property + "   " + (span.before == null ? "无对应项" : span.before.value) + " → " +
                (span.after == null ? "无对应项" : span.after.value);
        }
    }

    internal sealed partial class ReviewPane
    {
        private static readonly FontFamily ReadingFont = new FontFamily("Georgia, Cambria, Microsoft YaHei UI");
        private static SolidColorBrush ColorFor(string value)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value);
            brush.Freeze();
            return brush;
        }
        private static readonly Brush Ink = ColorFor("#292923"), Muted = ColorFor("#706D64"), Rust = ColorFor("#A2492D"),
            Green = ColorFor("#32674E"), Rule = ColorFor("#E3E0D6"), Clay = ColorFor("#F7E8DC"),
            Keep = ColorFor("#DCECDD"), Original = ColorFor("#ECE9E0");

        private static TextBlock Line(string text, double font, Brush color, double top = 0, bool bold = false)
        {
            return new TextBlock { Text = text ?? "", TextWrapping = TextWrapping.Wrap, FontSize = font,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = color,
                LineHeight = Math.Ceiling(font * 1.52), Margin = new Thickness(0, top, 0, 0) };
        }

        private void Divider()
        {
            article.Children.Add(new Border { Height = 1, Background = Rule, Margin = new Thickness(0, 20, 0, 2) });
        }

        private static Brush StateBrush(string status)
        {
            return status == "accepted" ? Green : status == "rejected" ? Muted : Rust;
        }

        private void Display(bool scroll = true)
        {
            if (report == null) return;
            var card = Selected;
            Find<Button>("Previous").IsEnabled = list.SelectedIndex > 0;
            Find<Button>("Next").IsEnabled = card != null && list.SelectedIndex < shown.Count - 1;
            Text("Position", card == null ? "0 / 0" : (list.SelectedIndex + 1) + " / " + shown.Count);
            seen.IsEnabled = card != null && !stale;
            seen.Content = card != null && marked.Contains(card.Id) ? "✓  已看" : "标记已看";
            locate.IsEnabled = card != null && card.Target != null && !stale;
            Show("IntentBar", card != null);
            Find<FrameworkElement>("IntentBar").IsEnabled = !stale && replay == null;
            if (replay != null && Choice(card) == Intent.None) Show("IntentBar", false);
            var choice = Choice(card);
            Find<Button>("Keep").Content = choice == Intent.Keep ? "✓  拟采纳" : "拟采纳";
            Find<Button>("Drop").Content = choice == Intent.Drop ? "✓  拟放弃" : "拟放弃";
            article.Children.Clear();
            if (scroll)
            {
                scrollingText = false;
                wheelDelta = 0;
                Find<ScrollViewer>("Page").ScrollToTop();
            }
            if (card == null)
            {
                article.Children.Add(Line(report.Cards.Count == 0 ? "没有发现改动" : "没有匹配的审阅项", 21, Ink, 24, true));
                article.Children.Add(Line(report.Cards.Count == 0 ? "当前视图未列出差异。可查看提取提示或切换审阅方式。" :
                    "更换关键词，或在目录中取消筛选。", 14, Muted, 12));
                return;
            }
            var finding = card.Data as ReportData.Finding;
            var change = card.Data as ReportData.Change;
            var title = new DockPanel();
            var state = Line(card.Pending ? "待处理" : Review.Label(finding == null ? change.operation : finding.status),
                13, finding == null ? Rust : StateBrush(finding.status), 0, true);
            state.VerticalAlignment = VerticalAlignment.Center;
            state.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(state, Dock.Right);
            title.Children.Add(state);
            var place = Line(card.Place, narrow ? 22 : 26, Ink, 0, true);
            place.ToolTip = card.Id + "  ·  " + card.Location;
            title.Children.Add(place);
            if (!String.IsNullOrEmpty(card.Section)) article.Children.Add(Line(card.Section, 13, Muted));
            article.Children.Add(title);
            string category = card.Pending ? "未决修订" : Review.Label(card.Data.category);
            article.Children.Add(Line(category + (window != null && card.Target == null ? "    ·    请手工定位" : ""), 13, Muted, 3));
            if (card.Risk)
            {
                var messages = String.Join("\n", card.Data.risks.Select(r => r.message));
                article.Children.Add(new Border { Margin = new Thickness(0, 18, 0, 0), Background = Clay,
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(15, 11, 15, 11),
                    Child = Line("需核对    " + messages, 14, Rust) });
            }
            if (finding != null) RenderFinding(finding);
            else if (change != null) RenderPair(change);
            else
            {
                DraftText("全部拒绝后", card.Revision.originalText);
                DraftText("全部接受后", card.Revision.finalText);
            }
        }

        private void DraftText(string label, string text, Brush highlight = null,
            IEnumerable<ReportData.Segment> edits = null, InlineText draft = null, string anchor = null)
        {
            var block = Line("", narrow ? 17 : 19, Ink, 5);
            block.FontFamily = ReadingFont;
            if (!String.IsNullOrEmpty(text) && draft != null)
                draft.Draw(block, text, anchor, 0, highlight, edits);
            else block.Text = Review.Value(text);
            article.Children.Add(Line(label, 13, Muted, 20));
            article.Children.Add(block);
        }

        private void RenderPair(ReportData.Change change)
        {
            var edits = change.reviewSpans ?? new ReportData.Span[0];
            bool revisions = Current == Mode.Revisions;
            DraftText(revisions ? "全部拒绝后" : "基准稿", change.beforeText, Clay, edits.Select(s => s.before),
                report.Baseline, change.beforeAnchor);
            DraftText(revisions ? "全部接受后" : "当前稿", change.afterText, Keep, edits.Select(s => s.after),
                report.Saved, change.afterAnchor);
            var formats = edits.Where(s => s.Format).Select(IndexRow.FormatNote).Distinct().ToArray();
            if (formats.Length > 0)
            {
                Divider();
                foreach (var format in formats) article.Children.Add(Line(format, 15, Ink, 12));
            }
            foreach (var style in change.styleChanges ?? new ReportData.Style[0])
            {
                if (formats.Length > 0 && style.source == "生效字符格式") continue;
                Divider();
                article.Children.Add(Line(style.source + "  ·  " + style.property, 13, Muted, 12));
                article.Children.Add(Line((style.before ?? "未设置") + "   →   " + (style.after ?? "未设置"), 15, Ink, 5));
            }
        }

        private void Contexts(string label, IEnumerable<ReportData.Evidence> values, InlineText draft, string anchor, Brush highlight)
        {
            var groups = values.Where(e => e != null && e.context != null && e.contextStart.HasValue &&
                    e.start.HasValue && e.length.HasValue)
                .GroupBy(e => new { Text = e.context, Origin = e.start.Value - e.contextStart.Value }).ToList();
            if (groups.Count == 0) return;
            var paragraph = new StackPanel();
            paragraph.Children.Add(Line(label, 13, highlight == Keep ? Green : Muted, 0, true));
            foreach (var group in groups)
            {
                var block = Line("", narrow ? 17 : 19, Ink, 5);
                block.FontFamily = ReadingFont;
                draft.Draw(block, group.Key.Text, anchor, group.Key.Origin, highlight,
                    group.Select(e => new ReportData.Segment { start = e.contextStart.Value, length = e.length.Value }));
                paragraph.Children.Add(block);
            }
            article.Children.Add(new Border { Margin = new Thickness(0, narrow ? 17 : 23, 0, 0),
                BorderThickness = new Thickness(2, 0, 0, 0), BorderBrush = highlight == Keep ? Green : Rule,
                Padding = new Thickness(15, 0, 0, 0), Child = paragraph });
        }

        private void RenderFinding(ReportData.Finding item)
        {
            Contexts("基准稿", item.parts.Select(p => p.@base), report.Baseline, item.baseAnchor, Original);
            Contexts("建议稿", item.parts.Select(p => p.suggestion), report.Proposal, item.suggestionAnchor, Clay);
            Contexts("结果稿", item.parts.Select(p => p.result), report.Saved, item.resultAnchor, Keep);
            Divider();
            foreach (var part in item.parts)
            {
                var row = new DockPanel { Margin = new Thickness(0, 15, 0, 0) };
                var status = Line(Review.Label(part.status), 13, StateBrush(part.status), 0, true);
                status.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(status, Dock.Right);
                row.Children.Add(status);
                string before = Review.Value(part.@base), proposed = Review.Value(part.suggestion), result = Review.Value(part.result);
                bool text = item.category == "text";
                string change = part.status == "extra" ? before + "   →   " + result : before + "   →   " + proposed;
                row.Children.Add(Line((text ? "" : part.property + "    ") + change, 14, Ink));
                article.Children.Add(row);
                if (part.status != "extra" && (part.status != "accepted" || result != proposed))
                    article.Children.Add(Line("结果    " + result, 14, Muted, 3));
                if (part.reason != null) article.Children.Add(Line(part.reason, 13, Rust, 4));
            }
        }
    }
}
