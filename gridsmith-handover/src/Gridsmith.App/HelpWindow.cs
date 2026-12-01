using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Gridsmith.Core.Settings;

namespace Gridsmith.App;

/// <summary>
/// The help: every page in docs/help, searchable, with links between pages. It opens in its own window and is reused: asking for a page while it is open shows that page in the same window.
/// Pages are markdown. A link [text](topic-id) goes to another page, [text](https://...) opens the browser.
/// </summary>
public sealed class HelpWindow : Window
{
    private static HelpWindow? _open;

    /// <summary>Shows the help at a page (or the first page), searching for a word if given. Reuses the window if one is open.</summary>
    public static void Open(Window? owner, string? topicId = null, string? search = null)
    {
        if (_open != null) { _open.Go(topicId, search); _open.Activate(); return; }
        var w = new HelpWindow(); _open = w; w.Closed += (_, _) => { if (_open == w) _open = null; };
        if (owner != null) w.Show(owner); else w.Show();
        w.Go(topicId, search);
    }

    private readonly TextBox _search = new() { Watermark = "Search the help (Ctrl+F)", MinWidth = 260, Margin = new Thickness(4, 0) };
    private readonly ListBox _list = new() { Width = 290 };
    private readonly ScrollViewer _view = new();
    private readonly Button _back = new() { Content = "◀ Back", IsEnabled = false }, _forward = new() { Content = "Forward ▶", IsEnabled = false }, _home = new() { Content = "Contents" };
    private readonly TextBlock _where = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0), Opacity = 0.7 };
    private readonly List<(string Id, string Query)> _history = [];
    private int _pos = -1;
    private string _current = "";
    private bool _quiet;
    private List<(Border Block, string Text)> _blocks = [];

    public HelpWindow()
    {
        Title = "Gridsmith help"; Width = 1080; Height = 760; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _back.Click += (_, _) => Step(-1); _forward.Click += (_, _) => Step(1);
        _home.Click += (_, _) => { _search.Text = ""; Go(HelpTopics.All[0].Id, null); };
        _search.TextChanged += (_, _) => { if (!_quiet) FillList(); };
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _search.Text = ""; e.Handled = true; }
            else if (e.Key == Key.Enter && _list.ItemCount > 0) { _list.SelectedIndex = Math.Max(0, _list.SelectedIndex); e.Handled = true; }
            else if (e.Key == Key.Down && _list.ItemCount > 0) { _list.Focus(); if (_list.SelectedIndex < 0) _list.SelectedIndex = 0; e.Handled = true; }
        };
        _list.SelectionChanged += (_, _) =>
        {
            if (_quiet || _list.SelectedItem is not Control { Tag: string id }) return;
            Go(id, Words(_search.Text));
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control) { _search.Focus(); _search.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Alt) { Step(-1); e.Handled = true; }
            else if (e.Key == Key.Right && e.KeyModifiers == KeyModifiers.Alt) { Step(1); e.Handled = true; }
            else if (e.Key == Key.F1) e.Handled = true;
        };

        var bar = new DockPanel { Margin = new Thickness(8, 6), LastChildFill = true };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _back, _forward, _home } };
        DockPanel.SetDock(left, Dock.Left); bar.Children.Add(left);
        bar.Children.Add(new DockPanel { Children = { _where.WithDock(Dock.Right), _search } });
        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top); dock.Children.Add(bar);
        DockPanel.SetDock(_list, Dock.Left); dock.Children.Add(_list);
        dock.Children.Add(_view);
        Content = dock;
        FillList();
    }

    private static List<string> Words(string? q) => (q ?? "").Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()).ToList();

    /// <summary>Shows a page. A word to search for fills the result list and marks the places it appears.</summary>
    public void Go(string? topicId, string? search) => Go(topicId, Words(search), recordHistory: true, setSearch: search ?? "");

    private void Go(string? topicId, List<string> words, bool recordHistory = true, string? setSearch = null)
    {
        if (setSearch != null) { _quiet = true; _search.Text = setSearch; _quiet = false; FillList(); }
        var all = HelpTopics.All;
        var t = all.FirstOrDefault(x => x.Id == topicId) ?? (setSearch != null && HelpTopics.Search(setSearch).FirstOrDefault() is { } h ? h.Topic : all[0]);
        string q = string.Join(' ', words);
        if (recordHistory && !(_pos >= 0 && _history[_pos] == (t.Id, q)))
        {
            if (_pos < _history.Count - 1) _history.RemoveRange(_pos + 1, _history.Count - _pos - 1);
            _history.Add((t.Id, q)); _pos = _history.Count - 1;
        }
        ShowTopic(t, words); SyncSelection(t.Id);
        _back.IsEnabled = _pos > 0; _forward.IsEnabled = _pos < _history.Count - 1;
    }

    private void Step(int d)
    {
        int n = _pos + d; if (n < 0 || n >= _history.Count) return;
        _pos = n; var (id, q) = _history[n];
        Go(id, Words(q), recordHistory: false);
    }

    private void FillList()
    {
        string q = _search.Text ?? ""; _quiet = true;
        var items = new List<Control>();
        if (q.Trim().Length == 0)
            foreach (var t in HelpTopics.All) items.Add(new TextBlock { Text = t.Title, Tag = t.Id, Margin = new Thickness(6, 4), TextWrapping = TextWrapping.Wrap });
        else
        {
            var hits = HelpTopics.Search(q);
            if (hits.Count == 0) items.Add(new TextBlock { Text = "Nothing found for \"" + q.Trim() + "\". Try fewer or different words.", Margin = new Thickness(6, 8), TextWrapping = TextWrapping.Wrap, Opacity = 0.7 });
            foreach (var h in hits)
            {
                var s = new StackPanel { Tag = h.Topic.Id, Margin = new Thickness(6, 4), Spacing = 1 };
                s.Children.Add(new TextBlock { Text = h.Topic.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
                s.Children.Add(new TextBlock { Text = h.Snippet, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, MaxHeight = 48 });
                items.Add(s);
            }
        }
        _list.ItemsSource = items; _quiet = false; SyncSelection(_current);
    }

    private void SyncSelection(string id)
    {
        _quiet = true;
        _list.SelectedItem = (_list.ItemsSource as List<Control>)?.FirstOrDefault(c => c.Tag as string == id);
        _quiet = false;
    }

    private void ShowTopic(HelpTopic t, List<string> words)
    {
        _current = t.Id; _where.Text = t.Title;
        var (root, blocks) = HelpMarkdown.Render(t.Markdown, Navigate);
        _blocks = blocks;
        var panel = new StackPanel { Margin = new Thickness(26, 14, 26, 40), Spacing = 0, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(root);
        // pages that link here
        var from = HelpTopics.All.Where(o => o.Id != t.Id && o.Links.Contains(t.Id)).ToList();
        if (from.Count > 0)
        {
            panel.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), Margin = new Thickness(0, 24, 0, 8) });
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13 }; tb.Inlines!.Add(new Run("Pages that link here:  ") { Foreground = Brushes.Gray });
            for (int i = 0; i < from.Count; i++) { if (i > 0) tb.Inlines.Add(new Run("   ")); tb.Inlines.Add(HelpMarkdown.LinkInline(from[i].Title, from[i].Id, Navigate)); }
            panel.Children.Add(tb);
        }
        _view.Content = panel; _view.Offset = default;
        Control? first = null;
        if (words.Count > 0)
            foreach (var (b, text) in _blocks)
                if (words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) { b.Background = new SolidColorBrush(Color.FromArgb(48, 255, 200, 40)); first ??= b; }
        if (first != null) Dispatcher.UIThread.Post(() => first.BringIntoView(), DispatcherPriority.Background);
    }

    private void Navigate(string target)
    {
        if (target.Contains("://")) { try { _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(target)); } catch (Exception) { /* a link that will not open is not worth an error */ } return; }
        _search.Text = ""; // following a link leaves the search
        Go(target, [], recordHistory: true, setSearch: "");
    }
}

internal static class HelpMarkdown
{
    private static readonly Regex Inline = new(@"(\*\*[^*]+\*\*)|(`[^`]+`)|(\[[^\]]+\]\([^)\s]+\))", RegexOptions.Compiled);
    private static readonly IBrush LinkBrush = new SolidColorBrush(Color.FromRgb(108, 182, 255));
    private static readonly IBrush CodeBrush = new SolidColorBrush(Color.FromRgb(236, 190, 120));

    public static (Control Root, List<(Border Block, string Text)> Blocks) Render(string md, Action<string> go)
    {
        var root = new StackPanel { Spacing = 0 }; var blocks = new List<(Border, string)>();
        void Add(Control c, string text, Thickness margin) { var b = new Border { Child = c, Margin = margin, Padding = new Thickness(4, 2), CornerRadius = new CornerRadius(3) }; root.Children.Add(b); blocks.Add((b, text)); }
        var lines = md.Replace("\r\n", "\n").Split('\n'); int i = 0;
        while (i < lines.Length)
        {
            string line = lines[i];
            if (line.StartsWith("```"))
            {
                var code = new List<string>(); i++;
                while (i < lines.Length && !lines[i].StartsWith("```")) code.Add(lines[i++]); i++;
                var tb = new TextBlock { Text = string.Join("\n", code), FontFamily = new FontFamily("Consolas, monospace"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray };
                Add(new Border { Child = tb, Background = new SolidColorBrush(Color.FromRgb(30, 30, 36)), Padding = new Thickness(10, 8), CornerRadius = new CornerRadius(4) }, string.Join("\n", code), new Thickness(0, 4, 0, 8)); continue;
            }
            if (line.Trim().Length == 0) { i++; continue; }
            if (line.StartsWith('#'))
            {
                int level = line.TakeWhile(c => c == '#').Count(); string text = line[level..].Trim();
                var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.Bold, FontSize = level == 1 ? 26 : level == 2 ? 19 : 15 };
                Fill(tb, text, go); Add(tb, text, new Thickness(0, level == 1 ? 0 : level == 2 ? 18 : 10, 0, 6)); i++; continue;
            }
            if (line.TrimStart().StartsWith('|'))
            {
                var rows = new List<string[]>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('|')) { rows.Add(Cells(lines[i])); i++; }
                Add(Table(rows, go), string.Join("\n", rows.Select(r => string.Join(" ", r))), new Thickness(0, 4, 0, 10)); continue;
            }
            if (Regex.IsMatch(line, @"^\s*([-*]|\d+\.)\s"))
            {
                var panel = new StackPanel { Spacing = 3 }; var all = new List<string>();
                while (i < lines.Length && Regex.IsMatch(lines[i], @"^\s*([-*]|\d+\.)\s"))
                {
                    var m = Regex.Match(lines[i], @"^(\s*)([-*]|\d+\.)\s+(.*)$"); int indent = m.Groups[1].Length / 2; string mark = char.IsDigit(m.Groups[2].Value[0]) ? m.Groups[2].Value : "•";
                    string text = m.Groups[3].Value; i++;
                    while (i < lines.Length && lines[i].StartsWith("   ") && !Regex.IsMatch(lines[i], @"^\s*([-*]|\d+\.)\s") && lines[i].Trim().Length > 0) text += " " + lines[i++].Trim(); // wrapped item
                    var tb = new TextBlock { TextWrapping = TextWrapping.Wrap }; Fill(tb, text, go); all.Add(text);
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("26,*"), Margin = new Thickness(indent * 22, 0, 0, 0) };
                    var mk = new TextBlock { Text = mark, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0), Opacity = 0.8 }; row.Children.Add(mk); Grid.SetColumn(tb, 1); row.Children.Add(tb); panel.Children.Add(row);
                }
                Add(panel, string.Join("\n", all), new Thickness(0, 2, 0, 8)); continue;
            }
            if (line.StartsWith('>'))
            {
                var text = new List<string>(); while (i < lines.Length && lines[i].StartsWith('>')) text.Add(lines[i++].TrimStart('>').Trim());
                var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontStyle = FontStyle.Italic }; string joined = string.Join(" ", text); Fill(tb, joined, go);
                Add(new Border { Child = tb, BorderBrush = new SolidColorBrush(Color.FromRgb(90, 140, 200)), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 4), Background = new SolidColorBrush(Color.FromArgb(25, 90, 140, 200)) }, joined, new Thickness(0, 4, 0, 10)); continue;
            }
            var para = new List<string>();
            while (i < lines.Length && lines[i].Trim().Length > 0 && !lines[i].StartsWith('#') && !lines[i].StartsWith("```") && !lines[i].TrimStart().StartsWith('|') && !Regex.IsMatch(lines[i], @"^\s*([-*]|\d+\.)\s") && !lines[i].StartsWith('>')) para.Add(lines[i++].Trim());
            string p = string.Join(" ", para); var ptb = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21 }; Fill(ptb, p, go); Add(ptb, p, new Thickness(0, 2, 0, 8));
        }
        return (root, blocks);
    }

    private static string[] Cells(string row)
    {
        string t = row.Trim().Replace("\\|", "\u0001"); if (t.StartsWith('|')) t = t[1..]; if (t.EndsWith('|')) t = t[..^1];
        return t.Split('|').Select(c => c.Trim().Replace("\u0001", "|")).ToArray();
    }

    private static Control Table(List<string[]> rows, Action<string> go)
    {
        bool header = rows.Count > 1 && rows[1].All(c => Regex.IsMatch(c, @"^:?-{2,}:?$"));
        var body = rows.Where((r, k) => !(header && k == 1)).ToList(); int cols = body.Max(r => r.Length);
        var grid = new Grid(); var widths = new double[cols];
        foreach (var r in body) for (int c = 0; c < r.Length; c++) widths[c] = Math.Max(widths[c], Math.Min(Plain(r[c]).Length, 60));
        for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Max(widths[c], 8), GridUnitType.Star)));
        for (int r = 0; r < body.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int c = 0; c < cols; c++)
            {
                var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = header && r == 0 ? FontWeight.Bold : FontWeight.Normal };
                Fill(tb, c < body[r].Length ? body[r][c] : "", go);
                var cell = new Border { Child = tb, Padding = new Thickness(8, 5), BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), BorderThickness = new Thickness(0, 0, 0, 1), Background = header && r == 0 ? new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)) : null };
                Grid.SetRow(cell, r); Grid.SetColumn(cell, c); grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private static string Plain(string s) => Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1").Replace("**", "").Replace("`", "");

    /// <summary>Puts markdown inline text (bold, code, links) into a text block.</summary>
    public static void Fill(TextBlock tb, string text, Action<string> go)
    {
        int at = 0;
        foreach (Match m in Inline.Matches(text))
        {
            if (m.Index > at) tb.Inlines!.Add(new Run(text[at..m.Index]));
            string v = m.Value;
            if (v.StartsWith("**")) tb.Inlines!.Add(new Run(v[2..^2]) { FontWeight = FontWeight.Bold });
            else if (v.StartsWith('`')) tb.Inlines!.Add(new Run(v[1..^1]) { FontFamily = new FontFamily("Consolas, monospace"), Foreground = CodeBrush });
            else { int close = v.IndexOf("]("); tb.Inlines!.Add(LinkInline(v[1..close], v[(close + 2)..^1], go)); }
            at = m.Index + m.Length;
        }
        if (at < text.Length) tb.Inlines!.Add(new Run(text[at..]));
    }

    public static Inline LinkInline(string text, string target, Action<string> go)
    {
        var link = new TextBlock { Text = text, Foreground = LinkBrush, TextDecorations = TextDecorations.Underline, Cursor = new Cursor(StandardCursorType.Hand) };
        link.PointerPressed += (_, e) => { if (e.GetCurrentPoint(link).Properties.IsLeftButtonPressed) { go(target); e.Handled = true; } };
        ToolTip.SetTip(link, target.Contains("://") ? target : "Go to this page");
        return new InlineUIContainer(link) { BaselineAlignment = BaselineAlignment.Center };
    }
}
