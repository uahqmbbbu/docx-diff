using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using Microsoft.Win32;

namespace DocxDiff.WordReview
{
    // One WPF surface for standalone, COM and VSTO hosts.
    internal sealed partial class ReviewPane : IDisposable
    {
        public readonly Grid View;
        private readonly string cli, progressRoot;
        private readonly History history;
        private Round replay;
        private readonly IWindow window;
        private readonly string[] paths = new string[3];
        private readonly RadioButton[] modes;
        private readonly Button[] files;
        private readonly string[] examples;
        private readonly StackPanel article;
        private readonly TextBox query;
        private readonly CheckBox risks, unread;
        private readonly ListBox list;
        private readonly Button seen, locate;
        private Analysis analysis;
        private Review report;
        private SeenStore store;
        private HashSet<string> marked = new HashSet<string>();
        private Dictionary<string, Intent> intents = new Dictionary<string, Intent>();
        private DateTime lastWrite;
        private bool stale;
        private List<Card> shown = new List<Card>();
        private CancellationTokenSource work;
        private bool disposed, narrow, showIndex, filtering, inDialog;
        private Mode Current;
        public event Action Finished;

        private T Find<T>(string name) where T : FrameworkElement { return (T)View.FindName(name); }
        private void Show(string name, bool value)
        {
            Find<FrameworkElement>(name).Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
        private void Text(string name, string value) { Find<TextBlock>(name).Text = value; }
        private void OnClick(string name, Action action) { Find<Button>(name).Click += delegate { action(); }; }

        public ReviewPane(string executable, IWindow host, string progressDirectory = null)
        {
            cli = executable;
            window = host;
            progressRoot = progressDirectory ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "docx-diff", "seen");
            history = new History(Path.Combine(progressDirectory ?? Path.GetDirectoryName(progressRoot), "history"));
            using (var resource = typeof(ReviewPane).Assembly.GetManifestResourceStream("Review.xaml"))
                View = (Grid)XamlReader.Load(resource);
            modes = new[] { Find<RadioButton>("Pair"), Find<RadioButton>("Revisions"), Find<RadioButton>("Verify") };
            files = new[] { Find<Button>("Base"), Find<Button>("Proposal"), Find<Button>("Saved") };
            article = Find<StackPanel>("Article");
            list = Find<ListBox>("Items");
            query = Find<TextBox>("Query");
            risks = Find<CheckBox>("Risks");
            unread = Find<CheckBox>("Unread");
            seen = Find<Button>("Seen");
            locate = Find<Button>("Locate");
            examples = new[] { "基准稿.docx", "建议稿.docx", "结果稿.docx" }
                .Select(n => Path.Combine(Path.GetDirectoryName(cli), "examples", n)).ToArray();
            for (int i = 0; i < modes.Length; i++)
            {
                int index = i;
                modes[i].Checked += delegate { Current = (Mode)index; ResetReport(); };
                files[i].Click += delegate { Choose(index); };
            }
            files[2].IsEnabled = host == null;
            var tools = Find<Button>("Tools");
            OnClick("Tools", delegate {
                tools.ContextMenu.PlacementTarget = tools;
                tools.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                tools.ContextMenu.IsOpen = true;
            });
            Tool(0, OpenTimeline);
            Tool(3, () => new Suggestions(this).Open());
            OnClick("Analyze", Analyze);
            OnClick("Refresh", Analyze);
            OnClick("Change", ResetReport);
            OnClick("Example", delegate {
                SetInputs(Mode.Verify, examples[0], examples[1], examples[2]);
                Analyze();
            });
            OnClick("Notice", delegate {
                if (report != null) MessageBox.Show(report.Notice, "提取与修订提示", MessageBoxButton.OK, MessageBoxImage.Information);
            });
            OnClick("Cancel", Cancel);
            OnClick("Directory", delegate { SetIndex(!showIndex); });
            OnClick("Previous", delegate { MoveBy(-1); });
            OnClick("Next", delegate { MoveBy(1); });
            OnClick("Seen", delegate { Act(false); });
            OnClick("Locate", delegate { Act(true); });
            OnClick("Keep", delegate { ChooseIntent(Intent.Keep); });
            OnClick("Drop", delegate { ChooseIntent(Intent.Drop); });
            query.TextChanged += delegate { Show("Placeholder", query.Text.Length == 0); Filter(); };
            foreach (var filter in new[] { unread, risks })
            {
                filter.Checked += delegate { Filter(); };
                filter.Unchecked += delegate { Filter(); };
            }
            list.SelectionChanged += delegate { if (!filtering) Display(); };
            list.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (narrow && ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) is ListBoxItem)
                    SetIndex(false);
            };
            // Word can report an inline Run as the event source. Route by the owning
            // controls instead of passing a text element to the visual tree API.
            Find<ScrollViewer>("Page").PreviewMouseWheel += ReaderWheel;
            Find<Border>("NavigationBar").PreviewMouseWheel += ReaderWheel;
            View.PreviewKeyDown += Keys;
            View.SizeChanged += delegate { Layout(); };
            Find<Grid>("Progress").SizeChanged += delegate { UpdateProgress(); };
            modes[0].IsChecked = true;
        }

        private Card Selected { get { return list.SelectedIndex < 0 ? null : shown[list.SelectedIndex]; } }
        public bool Busy { get { return work != null; } }
        public void Cancel() { if (work != null) work.Cancel(); }
        public void Dispose() { disposed = true; Cancel(); }

        private void Choose(int index)
        {
            var dialog = new OpenFileDialog { Filter = "Word 文档 (*.docx)|*.docx", CheckFileExists = true,
                Multiselect = false, RestoreDirectory = true, Title = "选择" + files[index].Tag };
            if (dialog.ShowDialog() != true) return;
            paths[index] = dialog.FileName;
            ResetReport();
        }

        internal void SetInputs(Mode type, string baseline, string proposal, string current)
        {
            if (Busy) throw new InvalidOperationException();
            modes[(int)type].IsChecked = true;
            paths[0] = baseline;
            paths[1] = proposal;
            paths[2] = current;
            ResetReport();
        }

        private void ResetReport()
        {
            report = null;
            analysis = null;
            store = null;
            marked.Clear();
            intents.Clear();
            stale = false;
            shown.Clear();
            list.ItemsSource = null;
            article.Children.Clear();
            showIndex = false;
            Show("Base", Current != Mode.Revisions);
            Show("Proposal", Current == Mode.Verify);
            files[2].Tag = Current == Mode.Verify ? "结果稿" : Current == Mode.Revisions ? "修订稿" : "当前稿";
            if (window != null) paths[2] = null;
            for (int i = 0; i < files.Length; i++)
            {
                files[i].Content = paths[i] != null ? Path.GetFileName(paths[i]) :
                    i == 2 && window != null ? "当前 Word 窗口" : "选择" + files[i].Tag + "…";
                files[i].ToolTip = paths[i] ?? files[i].Tag;
            }
            risks.IsChecked = unread.IsChecked = false;
            query.Clear();
            Text("Hint", Current == Mode.Verify ? "核对哪些建议被保留，以及结果稿中额外的改动。" :
                Current == Mode.Revisions ? "查看同一份文稿全部拒绝和全部接受修订后的差异。" :
                "按接受修订后的视图，对照两份已保存的 Word 文稿。");
            Status("");
            Layout();
        }

        private void SetIndex(bool open)
        {
            showIndex = open;
            Layout();
            if (open && list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        }

        private void Layout()
        {
            double width = View.ActualWidth;
            narrow = width < 770;
            bool reading = report != null;
            Show("Brand", !reading || !narrow);
            Show("StartPage", !reading && replay == null);
            Show("Workspace", reading);
            Show("Tools", replay == null);
            Show("Change", reading && replay == null);
            Show("Refresh", reading && replay == null);
            Show("Example", !reading && window == null && replay == null && examples.All(File.Exists));
            Show("Notice", reading && report.Notice.Length != 0);
            Show("Directory", reading && narrow);
            Show("Index", !narrow || showIndex);
            Show("Reader", !narrow || !showIndex);
            Show("Locate", window != null);
            Show("Seen", replay == null);
            Find<Button>("Directory").Content = showIndex ? "返回" : "目录";
            Find<Button>("Change").Content = narrow ? "换稿" : "更换稿件";
            string title = replay != null ? replay.Drafts.Last().Name : reading ? Path.GetFileName(analysis.Paths.Last()) : "";
            Text("Title", reading && !narrow ? modes[(int)Current].Content + "   /   " + title : title);
            Find<TextBlock>("Title").ToolTip = replay != null ? String.Join("\n", replay.Drafts.Select(d => d.ToString())) :
                reading ? String.Join("\n", analysis.Paths) : null;
            Find<DockPanel>("Top").Margin = narrow ? new Thickness(10, 9, 10, 9) : new Thickness(24, 12, 24, 12);
            Find<Grid>("Footer").Margin = narrow ? new Thickness(8, 10, 8, 10) : new Thickness(28, 15, 28, 15);
            bool stacked = width < 370 && window != null && replay == null;
            var steps = Find<Grid>("Steps");
            steps.HorizontalAlignment = stacked ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            var actions = Find<StackPanel>("Actions");
            Grid.SetRow(actions, stacked ? 1 : 0);
            actions.HorizontalAlignment = stacked ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            actions.Margin = new Thickness(0, stacked ? 7 : 0, 0, 0);
            var columns = Find<Grid>("Workspace").ColumnDefinitions;
            columns[0].Width = narrow ? new GridLength(showIndex ? 1 : 0, GridUnitType.Star) :
                new GridLength(Math.Max(276, Math.Min(338, width * .30)));
            columns[1].Width = new GridLength(narrow && showIndex ? 0 : 1, GridUnitType.Star);
            article.Margin = narrow ? new Thickness(20, 23, 20, 32) : new Thickness(44, 35, 44, 45);
            if (reading && !filtering) Display(false);
        }

        private const int WheelPauseMs = 450;
        private int wheelDelta, wheelTime;
        private bool scrollingText;

        private void ReaderWheel(object sender, MouseWheelEventArgs e)
        {
            if (Busy || Selected == null || e.Delta == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
            var page = sender as ScrollViewer;
            bool paused = unchecked((uint)(e.Timestamp - wheelTime)) >= WheelPauseMs;
            wheelTime = e.Timestamp;

            // An ongoing scroll belongs to the text, including inertia at either edge.
            // Leave movement within the text to WPF. The footer always navigates.
            if (page != null && page.ScrollableHeight > .5)
            {
                bool canScroll = e.Delta < 0 ? page.VerticalOffset < page.ScrollableHeight - .5
                                             : page.VerticalOffset > .5;
                if (canScroll || (scrollingText && !paused))
                {
                    scrollingText = true;
                    wheelDelta = 0;
                    e.Handled = !canScroll;
                    return;
                }
            }
            scrollingText = false;
            e.Handled = true;
            if (paused || Math.Sign(wheelDelta) != Math.Sign(e.Delta)) wheelDelta = 0;
            wheelDelta += e.Delta;
            if (Math.Abs(wheelDelta) < Mouse.MouseWheelDeltaForOneLine) return;
            int step = -Math.Sign(wheelDelta);
            wheelDelta = 0;
            MoveBy(step);
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            if (Busy || report == null) return;
            if (e.Key == Key.F8) MoveBy(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) Act(false);
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (narrow) SetIndex(true);
                query.Focus();
                query.SelectAll();
            }
            else if (narrow && showIndex && (e.Key == Key.Escape || e.Key == Key.Enter)) SetIndex(false);
            else return;
            e.Handled = true;
        }
    }
}
