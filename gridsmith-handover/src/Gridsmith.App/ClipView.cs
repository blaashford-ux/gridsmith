using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;

namespace Gridsmith.App;

/// <summary>
/// Plays the animations (frame tags) of any picture: a hand-drawn or Claude-drawn mob, character or object whose frames are grouped into clips.
/// Pick a clip to watch it large with its frame strip, or tick "Show all clips" to see every animation playing side by side.
/// This only views: change the frames or tags in the pixel editor (button on the right).
/// </summary>
internal sealed class ClipViewerView : StudioView
{
    private sealed record Clip(string Name, int From, int To, string Direction, List<int> Seq, int TotalMs);

    private readonly string _id;
    private readonly ListBox _list = new() { Width = 250 };
    private readonly Image _big = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _stage = new() { Padding = new Thickness(10) };
    private readonly WrapPanel _gallery = new(); private readonly ScrollViewer _galleryScroll;
    private readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly Button _playBtn = new() { Content = "Pause", Margin = new Thickness(0, 0, 6, 0), MinWidth = 70 };
    private readonly ComboBox _speed = new() { ItemsSource = new[] { "0.25x", "0.5x", "1x", "2x" }, SelectedIndex = 2, Margin = new Thickness(0, 0, 10, 0) };
    private readonly CheckBox _all = new() { Content = "Show all clips" }; private readonly CheckBox _light = new() { Content = "Light backdrop" };
    private readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap }; private readonly TextBlock _now = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Dictionary<(int Frame, int Scale), Bitmap> _bmp = new();
    private readonly List<(Clip Clip, Image Img, Border Cell, int Shown)> _cells = [];
    private readonly List<Button> _stripButtons = [];

    private List<Clip> _clips = []; private string _clip = ""; private double _clock; private bool _playing = true; private bool _fill; private int _stripPos = -1; private int _shownBig = -1;

    public ClipViewerView(ProjectSession s, string id) : base(s)
    {
        _id = id;
        _galleryScroll = new ScrollViewer { Content = _gallery, IsVisible = false };
        _list.SelectionChanged += (_, _) => { if (_fill || _list.SelectedIndex < 0 || _list.SelectedIndex >= _clips.Count) return; Select(_clips[_list.SelectedIndex].Name); };
        _playBtn.Click += (_, _) => { _playing = !_playing; _playBtn.Content = _playing ? "Pause" : "Play"; };
        _all.IsCheckedChanged += (_, _) => { _stage.IsVisible = _all.IsChecked != true; _galleryScroll.IsVisible = _all.IsChecked == true; _shownBig = -1; };
        _light.IsCheckedChanged += (_, _) => Backdrop();
        _timer.Tick += (_, _) => Tick();
        RenderOptions.SetBitmapInterpolationMode(_big, BitmapInterpolationMode.None);
        _stage.Child = _big; Backdrop();

        var leftBar = new StackPanel { Spacing = 6, Margin = new Thickness(8), Width = 250 };
        leftBar.Children.Add(H("Animations")); leftBar.Children.Add(_list);

        var top = new WrapPanel { Margin = new Thickness(8, 6) };
        top.Children.Add(_playBtn); top.Children.Add(new TextBlock { Text = "Speed", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }); top.Children.Add(_speed);
        top.Children.Add(_all); top.Children.Add(_light); top.Children.Add(_now);
        var centre = new DockPanel(); DockPanel.SetDock(top, Dock.Top); centre.Children.Add(top);
        var strip = new ScrollViewer { Content = _strip, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Margin = new Thickness(8), MinHeight = 130 };
        DockPanel.SetDock(strip, Dock.Bottom); centre.Children.Add(strip);
        centre.Children.Add(_galleryScroll); centre.Children.Add(new ScrollViewer { Content = _stage, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });

        var right = Panel(300); right.Children.Add(H("About this picture")); right.Children.Add(_info);
        right.Children.Add(Btn("Open in the pixel editor", () => { var d = P.Documents.GetValueOrDefault(_id); OpenAsset?.Invoke(new(d == null ? AssetKind.Sprite : AssetModel.KindOfDocument(P, d) ?? AssetKind.Sprite, _id)); }, "Edit the frames or the animation tags."));
        right.Children.Add(Msg);
        var dock = new DockPanel(); dock.Children.Add(Side(right, 300).WithDock(Dock.Right)); dock.Children.Add(new ScrollViewer { Content = leftBar, Width = 270 }.WithDock(Dock.Left)); dock.Children.Add(centre); Content = dock;
        Refresh(); _timer.Start();
    }

    protected override void OnClosed() => _timer.Stop();

    private void Backdrop() => _stage.Background = new SolidColorBrush(_light.IsChecked == true ? Color.FromRgb(214, 214, 220) : Color.FromRgb(36, 36, 42));

    /// <summary>The order the frames of a tag play in, so reverse and ping-pong tags look the way the game will play them.</summary>
    private static List<int> Sequence(int from, int to, string dir)
    {
        var fwd = Enumerable.Range(from, to - from + 1).ToList(); var rev = Enumerable.Reverse(fwd).ToList();
        List<int> Ping(List<int> a, List<int> b) => a.Concat(b.Skip(1).Take(Math.Max(0, b.Count - 2))).ToList();
        return dir switch { "reverse" => rev, "pingpong" => Ping(fwd, rev), "pingpong_reverse" => Ping(rev, fwd), _ => fwd };
    }

    protected override void Refresh()
    {
        var d = P.Documents.GetValueOrDefault(_id); _bmp.Clear();
        if (d == null) { Msg.Text = $"'{_id}' no longer exists."; _clips = []; return; }
        int Ms(int i) => i >= 0 && i < d.Def.Frames.Count ? Math.Max(10, d.Def.Frames[i].Ms) : 100;
        _clips = [new Clip("All frames", 0, d.FrameCount - 1, "forward", Sequence(0, d.FrameCount - 1, "forward"), 0)];
        foreach (var t in d.Def.Tags ?? [])
        {
            int from = Math.Clamp(Math.Min(t.From, t.To), 0, d.FrameCount - 1), to = Math.Clamp(Math.Max(t.From, t.To), 0, d.FrameCount - 1);
            _clips.Add(new Clip(t.Name, from, to, t.Direction ?? "forward", Sequence(from, to, t.Direction ?? "forward"), 0));
        }
        _clips = _clips.Select(c => c with { TotalMs = Math.Max(1, c.Seq.Sum(Ms)) }).ToList();
        _fill = true;
        _list.ItemsSource = _clips.Select(c => c.Name == "All frames" ? $"All frames  ·  {d.FrameCount}f  ·  {c.TotalMs} ms" : $"{c.Name}  ·  {c.Seq.Count}f  ·  {c.TotalMs} ms{(c.Direction is "forward" ? "" : " · " + c.Direction)}").ToList();
        if (_clips.All(c => c.Name != _clip)) _clip = _clips.Count > 1 ? _clips[1].Name : _clips[0].Name;
        _list.SelectedIndex = _clips.FindIndex(c => c.Name == _clip); _fill = false;

        int tags = d.Def.Tags?.Count ?? 0;
        _info.Text = $"{d.Id}\n{d.Width}x{d.Height} pixels, {d.FrameCount} frame(s), {tags} animation tag(s).\n\n"
            + (tags == 0 ? (d.FrameCount > 1 ? "This picture has frames but no animation tags, so only 'All frames' can play. Tags name a range of frames (for example walk_e = frames 0 to 3); add them in the pixel editor or ask Claude to." : "This picture has a single frame, so there is nothing to play.")
               : "Each tag is one animation. In the game it is played by name, e.g. play('" + d.Def.Tags![0].Name + "').");
        BuildGallery(); BuildStrip(); Msg.Text = ""; _shownBig = -1; Tick(true);
    }

    private Clip? Current => _clips.FirstOrDefault(c => c.Name == _clip);

    private void Select(string name) { _clip = name; _clock = 0; _fill = true; _list.SelectedIndex = _clips.FindIndex(c => c.Name == name); _fill = false; BuildStrip(); _shownBig = -1; Tick(true); }

    private Bitmap Frame(int frame, int scale)
    {
        if (_bmp.TryGetValue((frame, scale), out var b)) return b;
        var d = P.Documents[_id]; b = new Bitmap(new MemoryStream(PngExport.RenderFrame(P, d, frame, scale))); _bmp[(frame, scale)] = b; return b;
    }

    private int ThumbScale(int box) { var d = P.Documents[_id]; return Math.Max(1, box / Math.Max(d.Width, d.Height)); }

    private void BuildGallery()
    {
        _gallery.Children.Clear(); _cells.Clear();
        var d = P.Documents.GetValueOrDefault(_id); if (d == null) return; int sc = ThumbScale(112);
        foreach (var c in _clips.Where(c => c.Name != "All frames" || _clips.Count == 1))
        {
            var img = new Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center }; RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.None);
            var cell = new Border { Margin = new Thickness(4), Padding = new Thickness(6), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(36, 36, 42)), Child = new StackPanel { Children = { new Border { Child = img, MinWidth = d.Width * sc, MinHeight = d.Height * sc }, new TextBlock { Text = c.Name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) } } } };
            string name = c.Name; cell.PointerPressed += (_, _) => { _all.IsChecked = false; Select(name); };
            ToolTip.SetTip(cell, "Click to watch this one large.");
            _gallery.Children.Add(cell); _cells.Add((c, img, cell, -1));
        }
    }

    private void BuildStrip()
    {
        _strip.Children.Clear(); _stripButtons.Clear(); _stripPos = -1;
        var c = Current; var d = P.Documents.GetValueOrDefault(_id); if (c == null || d == null) return; int sc = ThumbScale(96);
        for (int i = 0; i < c.Seq.Count; i++)
        {
            int pos = i, f = c.Seq[i]; int ms = f < d.Def.Frames.Count ? d.Def.Frames[f].Ms : 100;
            var img = new Image { Source = Frame(f, sc), Stretch = Stretch.None }; RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.None);
            var b = new Button { Padding = new Thickness(3), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Content = new StackPanel { Children = { img, new TextBlock { Text = $"{f}  ·  {ms} ms", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center } } } };
            b.Click += (_, _) => { _playing = false; _playBtn.Content = "Play"; _clock = c.Seq.Take(pos).Sum(x => x < d.Def.Frames.Count ? Math.Max(10, d.Def.Frames[x].Ms) : 100); Tick(true); };
            _strip.Children.Add(b); _stripButtons.Add(b);
        }
    }

    /// <summary>Which position in the clip's sequence the clock is on.</summary>
    private int PositionAt(Clip c, double clock)
    {
        var d = P.Documents[_id]; double t = clock % c.TotalMs;
        for (int i = 0; i < c.Seq.Count; i++) { int f = c.Seq[i]; t -= f < d.Def.Frames.Count ? Math.Max(10, d.Def.Frames[f].Ms) : 100; if (t < 0) return i; }
        return c.Seq.Count - 1;
    }

    private void Tick(bool force = false)
    {
        if (!P.Documents.ContainsKey(_id) || _clips.Count == 0) return;
        if (_playing && !force) _clock += _timer.Interval.TotalMilliseconds * double.Parse(((string)_speed.SelectedItem!).TrimEnd('x'), System.Globalization.CultureInfo.InvariantCulture);
        var d = P.Documents[_id];
        if (_all.IsChecked == true)
            for (int i = 0; i < _cells.Count; i++)
            {
                var (c, img, cell, shown) = _cells[i]; if (c.Seq.Count == 0) continue;
                int f = c.Seq[PositionAt(c, _clock)]; cell.BorderBrush = c.Name == _clip ? Brushes.White : Brushes.Transparent;
                if (f != shown) { img.Source = Frame(f, ThumbScale(112)); _cells[i] = (c, img, cell, f); }
            }
        else if (Current is { } cur && cur.Seq.Count > 0)
        {
            int pos = PositionAt(cur, _clock), f = cur.Seq[pos];
            if (f != _shownBig) { int sc = Math.Max(1, Math.Min(360 / d.Height, 560 / d.Width)); _big.Source = Frame(f, sc); _big.Width = d.Width * sc; _big.Height = d.Height * sc; _shownBig = f; }
            _now.Text = $"{cur.Name}: frame {f} ({pos + 1}/{cur.Seq.Count})";
            if (pos != _stripPos) { for (int i = 0; i < _stripButtons.Count; i++) _stripButtons[i].BorderBrush = i == pos ? Brushes.White : Brushes.Transparent; _stripPos = pos; }
        }
        if (_all.IsChecked == true) _now.Text = $"{_cells.Count} clip(s) playing";
    }
}
