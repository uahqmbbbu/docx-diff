using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;


namespace DocxDiff.WordReview
{
    // Compiled only into Smoke.exe. No Office reference and no visible window.
    internal sealed partial class ReviewPane
    {
        private sealed class FakeWindow : IWindow
        {
            private readonly int thread = Thread.CurrentThread.ManagedThreadId;
            public string Path;
            public string Body;
            public bool Saved = true;
            public int Selections;

            public string SavedPath()
            {
                Assert(thread == Thread.CurrentThread.ManagedThreadId, "COM callback left UI thread");
                if (!Saved) throw new InvalidOperationException("未保存");
                return Path;
            }

            public bool Select(Target target)
            {
                SavedPath();
                if (target.Locate(Body) < 0) return false;
                Selections++;
                return true;
            }
        }

        private static int checks;
        private static void Assert(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
            checks++;
        }

        private static void Reject<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { checks++; return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private void Drain()
        {
            var watch = Stopwatch.StartNew();
            while (Busy && watch.Elapsed.TotalSeconds < 40)
            {
                View.Dispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
                Thread.Sleep(10);
            }
            Assert(!Busy, "UI callback timed out");
        }

        private void Arrange(int width, int height)
        {
            var size = new Size(width, height);
            View.Measure(size);
            View.Arrange(new Rect(size));
            View.UpdateLayout();
            View.Dispatcher.Invoke(DispatcherPriority.ContextIdle, new Action(delegate { }));
            View.UpdateLayout();
        }

        private static bool Wheel(IInputElement source, int delta, int time)
        {
            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, time, delta) {
                RoutedEvent = Mouse.PreviewMouseWheelEvent };
            source.RaiseEvent(args);
            return args.Handled;
        }

        private void TestReaderNavigation()
        {
            var page = Find<ScrollViewer>("Page");
            var next = Find<Button>("Next");
            var prev = Find<Button>("Previous");
            Snapshot("word-narrow", 258, 700);
            Assert(!prev.IsEnabled && next.IsEnabled && next.ActualWidth >= 32 &&
                next.TranslatePoint(new Point(next.ActualWidth, next.ActualHeight), View).Y <=
                seen.TranslatePoint(new Point(), View).Y, "Navigation fits above actions in the Word pane");
            var inline = article.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>()
                .SelectMany(s => s.Children.OfType<TextBlock>()).SelectMany(b => b.Inlines.OfType<Run>()).First();
            Assert(Wheel(inline, 120, 5) && list.SelectedIndex == 0, "Wheel over formatted text at first item");
            Assert(Wheel(next, -60, 10) && list.SelectedIndex == 0, "Accumulate touchpad deltas");
            Assert(Wheel(next, -60, 20) && list.SelectedIndex == 1, "Wheel down over navigation");
            Assert(Wheel(next, -120, 30) && list.SelectedIndex == 2 && !next.IsEnabled, "Last item");
            Assert(Wheel(Find<Grid>("Footer"), -120, 40) && list.SelectedIndex == 2, "No wrapping");
            Assert(Wheel(prev, 120, 50) && list.SelectedIndex == 1, "Wheel up");
            Arrange(390, 1200);
            Assert(page.ScrollableHeight == 0 && Wheel(article, 120, 60) && list.SelectedIndex == 0,
                "Short text switches directly");
            var highlighted = article.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>()
                .SelectMany(s => s.Children.OfType<TextBlock>()).SelectMany(b => b.Inlines.OfType<Run>())
                .First(r => r.Text == "calculated");
            Assert(Wheel(highlighted, -120, 65) && list.SelectedIndex == 1, "Wheel on a changed word advances");
            MoveBy(-1);
            Arrange(258, 360);
            Assert(page.ScrollableHeight > 0 && !Wheel(article, -120, 70) && list.SelectedIndex == 0,
                "Long text keeps native scrolling");
            page.ScrollToBottom();
            Arrange(258, 360);
            Assert(Wheel(article, -120, 80) && list.SelectedIndex == 0, "Stop on the last lines");
            for (int t = 180; t <= 980; t += 100)
                Assert(Wheel(article, -120, t) && list.SelectedIndex == 0, "Continuous wheel stays at the bottom");
            Assert(Wheel(article, -60, 1430) && list.SelectedIndex == 0, "Discard partial motion at edge");
            Assert(Wheel(article, -60, 1440) && list.SelectedIndex == 1, "A new gesture advances after pause");
            Arrange(258, 360);
            Assert(page.VerticalOffset == 0 && page.ScrollableHeight > 0, "Next item opens at top");
            page.ScrollToBottom();
            Arrange(258, 360);
            Assert(!Wheel(article, 120, 2100), "Upward scrolling reads the current item");
            page.ScrollToTop();
            Arrange(258, 360);
            Assert(Wheel(article, 120, 2200) && list.SelectedIndex == 1, "Stop at top");
            Assert(!Wheel(article, -120, 2210) && list.SelectedIndex == 1, "Reverse to read without waiting");
            Assert(Wheel(article, 120, 2250) && list.SelectedIndex == 1, "Reversing at an edge still protects the item");
            Assert(Wheel(article, 120, 2700) && list.SelectedIndex == 0, "A new gesture can go back");
            Arrange(258, 360);
            Assert(!Wheel(article, -120, 3100), "Read again");
            page.ScrollToBottom();
            Arrange(258, 360);
            Assert(Wheel(next, -120, 3110) && list.SelectedIndex == 1, "Footer bypasses the pause");
            MoveBy(-1);
            Arrange(390, 780);
            Assert(next.TranslatePoint(new Point(next.ActualWidth, 0), View).X <=
                locate.TranslatePoint(new Point(), View).X, "Actions do not cover the arrow");
        }

        private void Snapshot(string name, int width, int height)
        {
            Arrange(width, height);
            Render(View, name, width, height);
        }

        private static void Render(FrameworkElement visual, string name, int width, int height)
        {
            visual.Measure(new Size(width, height));
            visual.Arrange(new Rect(0, 0, width, height));
            visual.UpdateLayout();
            var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            image.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var output = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "preview-" + name + ".png")))
                encoder.Save(output);
        }

        private static string Document(string template, string folder, string name, string xml)
        {
            string file = Path.Combine(folder, name + ".docx");
            File.Copy(template, file);
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Update))
            {
                zip.GetEntry("word/document.xml").Delete();
                using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open(), new UTF8Encoding(false)))
                    writer.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>" +
                        xml + "</w:body></w:document>");
            }
            return file;
        }

        private static string Para(string word, int value, bool italic)
        {
            return "<w:p><w:r>" + (italic ? "<w:rPr><w:i/></w:rPr>" : "") + "<w:t>" + word +
                "</w:t></w:r><w:r><w:t xml:space=\"preserve\"> at " + value + " K.</w:t></w:r></w:p>";
        }

        private static void TestLocation()
        {
            const string p = "body/p[0001]";
            var target = Target.Paragraph(p, "中文😀");
            Assert(target.Locate("第一段\r中文😀\r") == 4, "Unicode paragraph");
            Assert(target.Locate("中文😀\r中文😀\r") == -1, "Repeated paragraph");
            Assert(target.Locate("xx中文😀\r") == -1, "Suffix match");
            Assert(target.Locate("中文😀尾\r") == -1, "Prefix match");
            var spaced = Target.Paragraph(p, "Fig. 1 changed", 7, 7);
            Assert(spaced.Locate("Fig.\u00a01 changed\r") == 0 &&
                spaced.Matches("Fig.\u00a01 changed", "changed"), "NBSP in context preserves offsets");
            Assert(spaced.Locate("Fig.\u00a01 changed\rFig. 1 changed\r") < 0,
                "A normalized duplicate is ambiguous");
            Assert(!Target.Paragraph(p, "A B").Matches("A\u00a0B", "A\u00a0B"),
                "The actual selection must match literally");
            Assert(Target.Paragraph("header[0001]/p[0001]", "a") == null, "Header navigation");
            Assert(Target.Paragraph("body/t[0001]/r[0001]/c[0001]/p[0001]", "a") == null, "Table navigation");
            Assert(Target.Paragraph(p, "a\a") == null && Target.Paragraph(p, null) == null, "Controls/deletion");
            var part = new ReportData.Evidence { context = "…测量温度为 298 K，实验持续时间为 1 h。…", contextStart = 7, length = 3 };
            var excerpt = Target.Excerpt(p, part);
            Assert(excerpt.Matches(excerpt.Context, "298"), "Excerpt range");
            Assert(!excerpt.Matches(excerpt.Context + "x", "298") && !excerpt.Matches(excerpt.Context, "300"), "Readback");
            part.length = 0;
            Assert(Target.Excerpt(p, part) == null, "Empty span");
        }

        private static void TestInlines()
        {
            const string anchor = "body/p[0003]";
            var draft = new InlineText();
            draft.Record(anchor, "斜体", new ReportData.Segment { start = 20, length = 3, value = "开启" });
            draft.Record(anchor, "加粗", new ReportData.Segment { start = 21, length = 1, value = "开启" });
            draft.Record(anchor, "上下标", new ReportData.Segment { start = 21, length = 1, value = "下标" });
            var block = new TextBlock { FontSize = 18 };
            var edits = new[] { new ReportData.Segment { start = 1, length = 3 },
                new ReportData.Segment { start = 2, length = 1 }, new ReportData.Segment { start = 4, length = 0 } };
            draft.Draw(block, "…H2O.", anchor, 19, Brushes.Green, edits);
            var runs = block.Inlines.OfType<Run>().ToArray();
            var two = runs.Single(r => r.Text == "2");
            Assert(String.Concat(runs.Select(r => r.Text)) == "…H2O│.", "Overlapping changes must not duplicate text");
            Assert(two.FontStyle == FontStyles.Italic && two.FontWeight == FontWeights.Bold &&
                two.BaselineAlignment == BaselineAlignment.Subscript && two.Background == Brushes.Green, "Overlapping formats");
            Assert(runs.Last().FontStyle == FontStyles.Normal && runs.Last().Background == null, "End of styled range");
            block = new TextBlock();
            draft.Draw(block, "…H2O.", "body/p[0004]", 19, Brushes.Green, edits);
            Assert(block.Inlines.OfType<Run>().All(r => r.FontStyle == FontStyles.Normal), "Formatting stays with its paragraph");
        }

        private static void TestHistory(string cli, string dir, string basis, string proposal, Review full)
        {
            var archive = new History(Path.Combine(dir, "history"));
            var cancel = CancellationToken.None;
            int skipped;
            Assert(archive.List(out skipped).Count == 0 && !Directory.Exists(archive.Root), "No implicit manuscript archive");
            var item = new Round { Project = "示例论文", Label = "第一轮", Contributor = "作者" };
            archive.Capture(item, new[] { basis }, new[] { "原稿" }, null, cancel);
            var next = new Round { Project = item.Project, Label = "第二轮", Parent = item.Id, ReportKey = full.Key,
                Mode = "Pair", Seen = new[] { full.Cards[0].Id },
                Intentions = new Dictionary<string,string> { { full.Cards[1].Id, "Drop" } } };
            archive.Capture(next, new[] { basis, proposal }, Roles(Mode.Pair), full.Hashes, cancel);
            var list = archive.List(out skipped);
            Assert(list.Count == 2 && skipped == 0 && list.Any(r => r.Parent == item.Id) && next.Id != item.Id, "Independent version events");
            Assert(Directory.GetFiles(Path.Combine(archive.Root, "snapshots")).Length == 2, "Storage deduplication");
            var draft = item.Drafts.First();
            string restored = Path.Combine(dir, "恢复副本.docx");
            archive.Restore(draft, restored);
            Assert(Analysis.FileHash(restored) == full.Hashes.First(), "Restored original bytes");
            Reject<IOException>(() => archive.Restore(draft, restored));
            Reject<IOException>(() => archive.Restore(draft, proposal));
            Reject<InvalidOperationException>(() => archive.Restore(draft, Path.Combine(archive.Root, "other.docx")));
            Reject<InvalidDataException>(() => archive.Restore(draft, restored + ".docm"));
            Reject<InvalidDataException>(() => archive.Resolve(new StoredDraft { Hash = "../etc" }));
            Reject<InvalidDataException>(() => archive.Capture(new Round(), new[] { basis }, new[] { "原稿" },
                new[] { full.Hashes.Last() }, cancel));
            Reject<OperationCanceledException>(() => archive.Capture(new Round(), new[] { basis }, new[] { "原稿" },
                null, new CancellationToken(true)));
            using (var reader = new ReviewPane(cli, null, dir))
            {
                var sheet = new Timeline(reader);
                var selector = sheet.At<ListBox>("Rounds");
                Assert(selector.Items.Count == 2, "List stored versions");
                sheet.At<TextBox>("Search").Text = "作者";
                Assert(selector.Items.Count == 1, "Search by contributor");
                sheet.At<Button>("First").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                sheet.At<TextBox>("Search").Text = "第二轮";
                Assert(sheet.At<Button>("Compare").IsEnabled, "Select any two versions");
                sheet.At<TextBox>("Search").Clear();
                selector.SelectedItem = selector.Items.Cast<Round>().Single(r => r.Id == next.Id);
                Render(sheet.Body, "timeline", 890, 730);
                sheet.At<Button>("Archive").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(sheet.At<ScrollViewer>("Form").Visibility == Visibility.Visible, "Archive opt-in form");
                sheet.Host.Close();
                reader.replay = list.Single(r => r.Id == next.Id);
                reader.SetInputs(Mode.Pair, archive.Resolve(next.Drafts.First()), null, archive.Resolve(next.Drafts.Last()));
                reader.Analyze();
                reader.Drain();
                Assert(reader.report != null && reader.report.Key == full.Key && reader.marked.SetEquals(next.Seen) &&
                    reader.Choice(reader.report.Cards[1]) == Intent.Drop, "Replay original choices");
                reader.Act(false);
                Assert(!reader.Busy && reader.seen.Visibility == Visibility.Collapsed &&
                    reader.Find<Button>("Tools").Visibility == Visibility.Collapsed, "No edits on historical views");
                reader.replay.ReportKey = Analysis.Fingerprint("different report");
                reader.LoadReplay();
                Assert(reader.marked.Count == 0 && reader.intents.Count == 0, "Different report never reuses old choices");
            }
            File.WriteAllText(Path.Combine(archive.Root, "events", "bogus.json"), "{");
            Assert(archive.List(out skipped).Count == 2 && skipped == 1, "Skip corrupted event without hiding other rounds");
            File.WriteAllText(archive.Resolve(draft), "damaged");
            Reject<InvalidDataException>(() => archive.Restore(draft, Path.Combine(dir, "broken.docx")));
            Assert(!File.Exists(Path.Combine(dir, "broken.docx")) && Analysis.FileHash(basis) == full.Hashes.First() &&
                Analysis.FileHash(proposal) == full.Hashes.Last(), "Corrupt snapshot does not affect source or restore");
        }

        private static void TestProof(string template, string dir, string tracked)
        {
            var proof = NativeProof.Match(tracked, true, "Test", " B");
            Assert(proof != null && proof.Outcome(true) == "A B" && proof.Outcome(false) == "A", "Isolated text revision proof");
            Assert(NativeProof.Match(tracked, true, "Other", " B") == null, "Revision author mismatch");
            Assert(NativeProof.Match(tracked, false, "Test", " B") == null, "Revision type mismatch");
            const string insert = "<w:ins w:id='2' w:author='Test'><w:r><w:t>change</w:t></w:r></w:ins>";
            const string para = "<w:p>" + insert + "</w:p>";
            const string closed = "<w:bookmarkStart w:id='3'/><w:p><w:bookmarkEnd w:id='3'/></w:p>";
            string complete = Document(template, dir, "前文书签闭合", closed + para);
            Assert(NativeProof.Match(complete, true, "Test", "change") != null,
                "A completed bookmark may start directly under the body");
            string[] cases = { para + para, "<w:tbl><w:tr><w:tc>" + para + "</w:tc></w:tr></w:tbl>",
                "<w:p><w:hyperlink>" + insert + "</w:hyperlink></w:p>",
                "<w:p><w:bookmarkStart w:id='1'/></w:p>" + para + "<w:p><w:bookmarkEnd w:id='1'/></w:p>",
                closed + "<w:bookmarkStart w:id='4'/>" + para + "<w:bookmarkEnd w:id='4'/>",
                "<w:bookmarkStart w:id='1'/><w:p><w:bookmarkEnd w:id='2'/></w:p>" + para,
                "<w:bookmarkEnd w:id='1'/><w:bookmarkStart w:id='1'/>" + para,
                "<w:commentRangeStart w:id='1'/>" + para + "<w:commentRangeEnd w:id='1'/>",
                "<w:permStart w:id='1'/>" + para + "<w:permEnd w:id='1'/>",
                "<w:p><w:r><w:fldChar w:fldCharType='begin'/></w:r></w:p>" + para,
                "<w:p><w:del w:author='Test'><w:r><w:delText>a</w:delText></w:r></w:del>" + insert + "</w:p>",
                "<w:p>" + insert + "<w:r><w:footnoteReference w:id='2'/></w:r></w:p>" };
            for (int i = 0; i < cases.Length; i++)
            {
                var path = Document(template, dir, "受限修订" + i, cases[i]);
                Assert(NativeProof.Match(path, true, "Test", "change") == null, "Blocked protected or ambiguous text " + i);
            }
            var accepted = Document(template, dir, "已确认", "<w:p><w:r><w:t>A B</w:t></w:r></w:p>");
            Assert(proof.CheckSaved(accepted, true) && !proof.CheckSaved(accepted, false) &&
                !proof.CheckSaved(tracked, true), "Reopen and verify actual saved paragraph");
        }

        private static void TestSuggestions(ReviewPane reader, string dir)
        {
            var sheet = new Suggestions(reader);
            var sample = sheet.At<Button>("Example");
            Assert(sample.Visibility == Visibility.Visible, "Packaged suggestions");
            sample.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var watch = Stopwatch.StartNew();
            while (sheet.IsRunning && watch.Elapsed.TotalSeconds < 60)
            {
                reader.View.Dispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
                Thread.Sleep(10);
            }
            var rows = sheet.At<ListBox>("Items");
            var toggle = sheet.At<Button>("Choose");
            var save = sheet.At<Button>("Apply");
            Assert(!sheet.IsRunning && rows.Items.Count == 4 && toggle.IsEnabled && !save.IsEnabled,
                "Nothing chosen by default " + sheet.At<TextBlock>("Status").Text);
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(save.IsEnabled && sheet.At<TextBlock>("Selected").Text.Contains("1"), "Opt in to a single suggestion");
            rows.SelectedIndex = 1;
            Assert(!toggle.IsEnabled && sheet.At<TextBlock>("Notice").Text.Contains("保护"), "Blocked by author protection");
            Render(sheet.Body, "suggestions", 990, 735);
            rows.SelectedIndex = 3;
            Assert(!toggle.IsEnabled && sheet.At<TextBlock>("Notice").Text.Contains("下标"), "Subscript edit blocked");
            rows.SelectedIndex = 0;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(!save.IsEnabled, "Withdraw selection");
            sheet.At<Button>("Clear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(sheet.At<Grid>("Review").Visibility == Visibility.Collapsed && rows.Items.Count == 0,
                "Removing guard invalidates preview");
            sheet.Host.Close();
            var folder = Path.GetDirectoryName(reader.examples[0]);
            var input = Path.Combine(dir, "外部建议.json");
            var output = Path.Combine(dir, "仅选第一条.docx");
            var guard = Path.Combine(folder, "保护清单.json");
            File.Copy(Path.Combine(folder, "建议.json"), input);
            var context = Path.Combine(dir, "导出上下文.json");
            ProposalFile.Export(reader.cli, reader.examples[0], context);
            Assert(File.ReadAllText(context).Contains("calculated"), "Export editable context");
            var proposals = new ProposalFile(reader.cli, reader.examples[0], input, guard);
            var report = proposals.Preview();
            Reject<InvalidOperationException>(() => proposals.Apply(report, new[] { "temperature" }, output, null));
            Reject<InvalidOperationException>(() => proposals.Apply(report, new[] { "word", "word" }, output, null));
            var ids = new[] { "word" };
            var archive = new History(Path.Combine(dir, "suggest-history"));
            var note = proposals.Apply(report, ids, output, archive);
            Assert(note.SuggestedBy == report.author && note.Drafts.Length == 2 && note.Note.Contains("word") &&
                !note.Note.Contains("sentence") && Analysis.FileHash(output) == note.Drafts.Last().Hash, "Save selected proposal only");
            var review = new Analysis(reader.cli, Mode.Pair, reader.examples[0], output).Run(CancellationToken.None);
            Assert(review.Cards.Count == 1 && review.Cards[0].Details.Contains("evaluated") &&
                review.Cards[0].Details.Contains("298"), "Review working copy with retained numbers and italic");
            Reject<InvalidDataException>(() => proposals.Apply(report, ids, output, null));
            File.AppendAllText(input, " ");
            var conflict = Path.Combine(dir, "不应写出.docx");
            Reject<InvalidDataException>(() => proposals.Apply(report, ids, conflict, null));
            Assert(!File.Exists(conflict), "A changed proposal must be previewed again");
        }

        private static void RunSmoke(string cli, string template, string dir)
        {
            TestLocation();
            TestInlines();
            string basis = Document(template, dir, "稿件 A & B", Para("calculated", 298, true));
            string proposal = Document(template, dir, "改写", Para("evaluated", 300, false));
            string result = Document(template, dir, "结果", Para("evaluated", 298, true) + Para("Control", 4, false));
            string tracked = Document(template, dir, "修订", "<w:p><w:r><w:t>A</w:t></w:r>" +
                "<w:ins w:id=\"1\" w:author=\"Test\"><w:r><w:t xml:space=\"preserve\"> B</w:t></w:r></w:ins></w:p>");
            var cancel = CancellationToken.None;
            var pair = new Analysis(cli, Mode.Pair, basis, proposal);
            TestProof(template, dir, tracked);
            var full = pair.Run(cancel);
            TestHistory(cli, dir, basis, proposal, full);
            Assert(full.Cards.Count == 2 && full.Cards.All(c => c.Risk), "Pair risks");
            Assert(full.Cards.All(c => c.Target != null), "Body navigation");
            Assert(full.Cards.Any(c => c.Target.Matches("evaluated at 300 K.", "evaluated")), "Pair selects a changed word");
            Assert(new Analysis(cli, Mode.Pair, result, result).Run(cancel).Cards.Count == 0, "CLI zero exit");
            var revisions = new Analysis(cli, Mode.Revisions, tracked).Run(cancel);
            Assert(revisions.Cards.Count == 1 && revisions.RevisionMarks > 0 && revisions.Cards[0].Target == null, "Revision view");
            Assert(new Analysis(cli, Mode.Verify, basis, proposal, tracked).Run(cancel).Cards.Any(c => c.Pending), "Pending item");
            using (var held = File.Open(proposal, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                Assert(pair.Run(cancel).Key == full.Key, "Open file or unstable progress key");
            pair.CheckSources(full.Hashes, cancel);
            Reject<ArgumentException>(() => new Analysis(cli, Mode.Revisions, template + ".docm"));
            Reject<OperationCanceledException>(() => pair.Run(new CancellationToken(true)));
            Reject<InvalidDataException>(() => Review.Parse("{\"schemaVersion\":\"0\"}", Mode.Verify));
            var corrupt = Path.Combine(dir, "corrupt.docx");
            File.WriteAllText(corrupt, "invalid zip");
            Reject<InvalidDataException>(() => new Analysis(cli, Mode.Pair, basis, corrupt).Run(cancel));
            var left = new SeenStore(dir, full);
            var right = new SeenStore(dir, full);
            var one = full.Cards[0].Id;
            var two = full.Cards[1].Id;
            left.Set(one, true);
            right.Set(two, true);
            Assert(left.Load().SetEquals(new[] { one, two }), "Overlapping windows");
            Assert(left.Set(one, false).SetEquals(new[] { two }), "Undo marker");
            Assert(new SeenStore(dir, revisions).Load().Count == 0, "Cross-report marker");
            Reject<ArgumentException>(() => left.Set("unknown", true));
            Assert(File.ReadAllText(Path.Combine(dir, full.Key + ".txt")).Trim() == two, "Extra persisted data");
            left.SetIntent(one, Intent.Keep);
            right.SetIntent(two, Intent.Drop);
            Assert(left.LoadIntents()[one] == Intent.Keep && right.LoadIntents()[two] == Intent.Drop,
                "Independent choices in overlapping windows");
            Assert(!left.SetIntent(one, Intent.None).ContainsKey(one) && left.Load().SetEquals(new[] { two }),
                "Withdraw choice independently of seen status");
            Assert(new SeenStore(dir, revisions).LoadIntents().Count == 0, "Choices belong to one report");
            Reject<ArgumentException>(() => left.SetIntent("unknown", Intent.Keep));

            var window = new FakeWindow { Path = result, Body = "evaluated at 298 K.\rControl at 4 K.\r" };
            using (var pane = new ReviewPane(cli, window, dir))
            {

                pane.Arrange(390, 780);
                pane.SetInputs(Mode.Verify, basis, proposal, null);
                pane.Analyze();
                pane.Drain();
                Assert(pane.report != null && pane.shown.Count == 3, "Triple UI: " + pane.Find<TextBlock>("Message").Text);
                pane.TestReaderNavigation();
                Assert(pane.Selected.Title.Contains("部分采纳") && pane.Selected.Place.Contains("第 1 段") &&
                    pane.Selected.Details.Contains("298"), "Mixed decisions");
                var markedWords = pane.article.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>()
                    .SelectMany(s => s.Children.OfType<TextBlock>()).SelectMany(b => b.Inlines.OfType<Run>())
                    .Where(r => r.Text == "calculated" || r.Text == "evaluated").ToArray();
                Assert(markedWords.Select(r => r.FontStyle).SequenceEqual(new[] { FontStyles.Italic, FontStyles.Normal, FontStyles.Italic }),
                    "The text item shows known emphasis for each draft separately");
                pane.Act(true);
                pane.Drain();
                Assert(window.Selections == 1, "UI location");
                window.Body += window.Body;
                pane.Act(true);
                pane.Drain();
                Assert(window.Selections == 1, "Repeated text selected");
                pane.Act(false);
                pane.Drain();
                pane.unread.IsChecked = true;
                Assert(pane.shown.Count == 2, "Unread filter");
                pane.risks.IsChecked = true;
                Assert(pane.shown.Count == 1 && pane.Selected.Risk, "Risk filter");
                Wheel(pane.Find<Grid>("Footer"), -120, 100);
                Assert(pane.list.SelectedIndex == 0 && !pane.Find<Button>("Next").IsEnabled, "Respect filtered items");
                pane.query.Text = "missing";
                Assert(pane.shown.Count == 0 && !pane.seen.IsEnabled, "Empty results");
                pane.Analyze();
                pane.Drain();
                Assert(pane.marked.Count == 1, "Restore progress");
                Assert(pane.query.Text == "missing" && pane.shown.Count == 0, "Refresh preserves current filters");
                pane.query.Clear();
                pane.unread.IsChecked = pane.risks.IsChecked = false;
                pane.list.SelectedIndex = 0;
                Assert(pane.Selected.Target != null, "Navigation test has a target");
                var selected = pane.Selected;
                var savedCount = pane.marked.Count;
                pane.ChooseIntent(Intent.Keep);
                pane.Drain();
                Assert(pane.Choice(selected) == Intent.Keep && pane.marked.Count == savedCount, "Keep without marking read");
                pane.ChooseIntent(Intent.Drop);
                pane.Drain();
                Assert(pane.Choice(selected) == Intent.Drop, "Replace intention");
                window.Saved = false;
                pane.ObserveCurrent();
                pane.ChooseIntent(Intent.Keep);
                Assert(!pane.seen.IsEnabled && !pane.locate.IsEnabled && pane.Choice(selected) == Intent.Drop && !pane.Busy,
                    "Unsaved report is temporarily read-only");
                window.Saved = true;
                pane.ObserveCurrent();
                pane.Drain();
                Assert(pane.Choice(pane.Selected) == Intent.Drop && pane.seen.IsEnabled && pane.locate.IsEnabled, "Resume after save");
                pane.ChooseIntent(Intent.Drop);
                pane.Drain();
                Assert(pane.Choice(pane.Selected) == Intent.None, "Clear intention");
                window.Path = proposal;
                pane.ObserveCurrent();
                pane.Drain();
                Assert(pane.report != null && pane.analysis.Paths.Last() == proposal && pane.marked.Count == 0, "Refresh after Save As");
                window.Path = result;
                pane.ObserveCurrent();
                pane.Drain();
                window.Saved = false;
                pane.Act(true);
                Assert(pane.report == null && window.Selections == 1, "Unsaved item");
                window.Saved = true;
                pane.Analyze();
                window.Path = proposal;
                pane.Drain();
                Assert(pane.report == null, "Window changed during analysis");
                pane.Analyze();
                pane.Cancel();
                pane.Drain();
                Assert(pane.report == null, "Late cancellation");
            }
            using (var pane = new ReviewPane(cli, null, dir))
            {
                pane.Arrange(390, 780);
                pane.Snapshot("home", 1040, 740);
                if (pane.Find<Button>("Example").Visibility == Visibility.Visible)
                {
                    TestSuggestions(pane, dir);
                    pane.Find<Button>("Example").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    pane.Drain();
                    Assert(pane.shown.Count == 6 && pane.shown.Count(c => c.Risk) == 2, "Packaged example");
                    pane.Snapshot("desktop", 1080, 780);
                    Assert(!pane.narrow && pane.list.ActualWidth > 230 && pane.article.ActualWidth > 480, "Wide layout");
                    pane.Snapshot("320", 320, 730);
                    Assert(pane.narrow && pane.article.ActualWidth > 235 && pane.Find<Grid>("Reader").Visibility == Visibility.Visible, "Pane layout");
                    pane.SetIndex(true);
                    pane.Snapshot("index", 360, 735);
                    Assert(pane.Find<Border>("Index").Visibility == Visibility.Visible && pane.list.ActualHeight > 200, "Narrow index");
                    pane.SetIndex(false);
                    pane.risks.IsChecked = true;
                    pane.MoveBy(1);
                    pane.Snapshot("risk", 390, 740);
                    pane.Snapshot("wide-risk", 1000, 735);
                    Assert(pane.Selected.Risk && pane.shown.Count == 2, "Example risk navigation");
                    pane.SetInputs(Mode.Pair, pane.examples[0], null, pane.examples[1]);
                    pane.Analyze();
                    pane.Drain();
                    Assert(pane.shown.Count > 1 && pane.shown.Any(c => c.Risk), "Example pair");
                    pane.Snapshot("pair", 1000, 735);
                }
                pane.SetInputs(Mode.Verify, basis, proposal, result);
                pane.Analyze();
                pane.Drain();
                Assert(pane.report != null && pane.locate.Visibility == Visibility.Collapsed, "Standalone preview");
                pane.Arrange(350, 630);
                Assert(pane.narrow && pane.article.ActualWidth > 225, "Compact layout");
                File.Copy(basis, proposal, true);
                pane.Act(false);
                pane.Drain();
                Assert(pane.report == null, "Stale marker");
            }
            Reject<InvalidDataException>(() => pair.CheckSources(full.Hashes, cancel));
        }

        [STAThread]
        private static int Main(string[] args)
        {
            string dir = Path.Combine(Path.GetTempPath(), "docx-diff-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                new Application();
                RunSmoke(args[0], args[1], dir);
                Console.WriteLine("Windows offline checks passed: " + checks);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally { Directory.Delete(dir, true); }
        }
    }
}
