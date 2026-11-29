using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// The animation studio for one character: pick an action, press Animate, and watch every facing play. Adjust the motion (amplitude, bob, swing, stride),
/// the timing of each frame and single poses, with an onion skin to compare neighbouring frames. Touch-ups on single frames are kept when the animation is rebuilt.
/// </summary>
internal sealed class AnimationStudioView : StudioView
{
    private readonly string _id; private string _anim = ""; private string _facing = "s"; private int _frame;
    private readonly ListBox _list = new() { Width = 250 };
    private readonly Image _big = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _timeline = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly WrapPanel _all = new();
    private readonly PickerButton _facingPick = new() { Heading = "Which facing?", MinWidth = 120 };
    private readonly CheckBox _onion = new() { Content = "Onion skin", IsChecked = true }; private readonly CheckBox _allFacings = new() { Content = "Show all facings" };
    private readonly Button _playBtn = new() { Content = "Pause", Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap }; private readonly StackPanel _checks = new() { Spacing = 2 }; private readonly StackPanel _settings = new() { Spacing = 6 };
    private readonly DispatcherTimer _timer = new(); private bool _playing = true; private bool _fill;
    private List<Img> _frames = []; private List<int> _ms = []; private MotionFile? _motion; private CharacterFile? _c;
    private readonly Dictionary<string, List<Img>> _allFrames = new();

    public AnimationStudioView(ProjectSession s, string id) : base(s)
    {
        _id = id;
        _list.SelectionChanged += (_, _) => { if (_fill || _list.SelectedIndex < 0 || _c == null) return; _anim = Animations.For(_c.Kind)[_list.SelectedIndex]; _frame = 0; Recompute(); BuildSettings(); };
        _facingPick.SelectionChanged += (_, _) => { if (_fill || _facingPick.SelectedItem is not string f) return; _facing = f; _frame = 0; Recompute(); };
        _onion.IsCheckedChanged += (_, _) => ShowFrame(); _allFacings.IsCheckedChanged += (_, _) => Recompute();
        _playBtn.Click += (_, _) => { _playing = !_playing; _playBtn.Content = _playing ? "Pause" : "Play"; if (_playing) Tick(); };
        _timer.Tick += (_, _) => Tick();
        RenderOptions.SetBitmapInterpolationMode(_big, BitmapInterpolationMode.None);

        var leftBar = new StackPanel { Spacing = 6, Margin = new Thickness(8), Width = 250 };
        leftBar.Children.Add(H("Animations")); leftBar.Children.Add(_list);
        var acts = new WrapPanel(); acts.Children.Add(Btn("Animate", () => AnimateCurrent(false), "Builds this animation for every facing it needs into the document <character>.<animation>."));
        acts.Children.Add(Btn("Animate all", () => AnimateCurrent(true), "Builds every animation this kind of character has."));
        acts.Children.Add(Btn("Touch up frames...", TouchUp, "Opens the built frames in the pixel editor. Paint on the 'overrides' layer: a rebuild keeps it."));
        acts.Children.Add(Btn("Reset the motion", ResetMotion, "Goes back to the shipped template, dropping your motion settings and pose changes."));
        leftBar.Children.Add(acts); leftBar.Children.Add(_status);

        ToolTip.SetTip(_onion, "The previous frame shows through in red and the next in blue.");
        var top = new WrapPanel { Margin = new Thickness(8, 6), Children = { _playBtn, new TextBlock { Text = "Facing", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, _facingPick, _onion, _allFacings } };
        var stage = new Border { Background = new SolidColorBrush(Color.FromRgb(104, 132, 108)), Padding = new Thickness(10), Child = _big, HorizontalAlignment = HorizontalAlignment.Stretch };
        var centre = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); centre.Children.Add(top);
        var tl = new ScrollViewer { Content = _timeline, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Margin = new Thickness(8), MinHeight = 150 }; DockPanel.SetDock(tl, Dock.Bottom); centre.Children.Add(tl);
        var allScroll = new ScrollViewer { Content = _all, MaxHeight = 190 }; DockPanel.SetDock(allScroll, Dock.Bottom); centre.Children.Add(allScroll);
        centre.Children.Add(new ScrollViewer { Content = stage, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });

        var right = Panel(320); right.Children.Add(H("Motion")); right.Children.Add(_settings); right.Children.Add(H("Checks")); right.Children.Add(_checks); right.Children.Add(Msg);
        var dock = new DockPanel(); dock.Children.Add(Side(right, 320).WithDock(Dock.Right)); dock.Children.Add(new ScrollViewer { Content = leftBar, Width = 270 }.WithDock(Dock.Left)); dock.Children.Add(centre); Content = dock;
        Refresh(); _timer.Start();
    }

    protected override void OnClosed() => _timer.Stop();

    private IReadOnlyList<string> Facings => _anim.Length == 0 || _c == null ? [] : Animations.FacingsFor(_anim, _c.Kind);
    private string DocId => $"{_id}.{_anim}";

    protected override void Refresh()
    {
        _c = P.Characters.GetValueOrDefault(_id); if (_c == null) return; _fill = true;
        var names = Animations.For(_c.Kind);
        _list.ItemsSource = names.Select(n => { var a = Animations.Get(n); var d = P.Documents.GetValueOrDefault($"{_id}.{n}"); return $"{a.Label}  ·  {(d != null ? d.FrameCount + " frames built" : "not built")}{(P.Motions.ContainsKey($"{_id}.{n}") ? " · adjusted" : "")}"; }).ToList();
        if (_anim.Length == 0 || !names.Contains(_anim)) _anim = names[0];
        _list.SelectedIndex = names.ToList().IndexOf(_anim);
        _facingPick.Items = Facings.Select(f => new PickItem(f, f.ToUpperInvariant(), Animations.Get(_anim).Group == "battle" ? "Battle animations are a pure side view." : null, null, () => FacingPreview(f))).ToList();
        if (!Facings.Contains(_facing)) _facing = Facings[0]; _facingPick.SelectedItem = _facing; _fill = false;
        Recompute(); BuildSettings();
    }

    private Control? FacingPreview(string f)
    {
        try { var m = Animator.MotionFor(P, _c!, _anim); var fr = Animator.Frames(P, _c!, f, m); return PickPreview.Png(AssetPreviews.SheetPng(P, fr.Select((x, i) => ($"{i}", x)).ToList(), 3, Math.Min(6, fr.Count))); }
        catch (CommandException e) { return PickPreview.Text(e.Message); }
    }

    /// <summary>Works the frames out from the motion (built or not, so what you see is what Animate will make) and redraws.</summary>
    private void Recompute()
    {
        if (_c == null || _anim.Length == 0) return;
        try
        {
            _motion = Animator.MotionFor(P, _c, _anim); _frames = Animator.Frames(P, _c, _facing, _motion); _ms = Animator.Durations(_motion, _facing);
            _allFrames.Clear();
            if (_allFacings.IsChecked == true) foreach (var f in Facings) _allFrames[f] = Animator.Frames(P, _c, f, _motion);
            Msg.Text = "";
        }
        catch (CommandException e) { Msg.Text = e.Message; _frames = []; _ms = []; }
        if (_frame >= _frames.Count) _frame = 0;
        var d = P.Documents.GetValueOrDefault(DocId);
        _status.Text = $"{Animations.Get(_anim).Label}: {_frames.Count} frames per facing, " + (d != null ? $"built into '{DocId}' ({d.FrameCount} frames)." : "not built yet. Press Animate to make the document.");
        BuildTimeline(); ShowFrame(); BuildChecks(d != null); RestartTimer();
    }

    private void BuildTimeline()
    {
        _timeline.Children.Clear();
        for (int i = 0; i < _frames.Count; i++)
        {
            int ii = i; var img = ImgView.Of(P, [("", _frames[i])], 2, 1);
            var b = new Button { Padding = new Thickness(3), BorderBrush = i == _frame ? Brushes.White : Brushes.Transparent, BorderThickness = new Thickness(2), Content = new StackPanel { Children = { img, new TextBlock { Text = $"{i}  ·  {(i < _ms.Count ? _ms[i] : 0)} ms", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center } } } };
            b.Click += (_, _) => { _playing = false; _playBtn.Content = "Play"; _frame = ii; ShowFrame(); BuildTimeline(); BuildSettings(); }; _timeline.Children.Add(b);
        }
    }

    private void ShowFrame()
    {
        if (_frames.Count == 0) { _big.Source = null; return; }
        var (w, h) = (_frames[0].W, _frames[0].H); var rgba = new byte[w * h * 4]; for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = 104; rgba[i + 1] = 132; rgba[i + 2] = 108; rgba[i + 3] = 255; } int cur = Math.Clamp(_frame, 0, _frames.Count - 1);
        void Layer(Img im, byte tr, byte tg, byte tb, bool tint) { var px = im.ToRgba(P.Theme); for (int i = 0; i < w * h; i++) if (px[i * 4 + 3] != 0) { rgba[i * 4] = tint ? (byte)((px[i * 4] + tr) / 2) : px[i * 4]; rgba[i * 4 + 1] = tint ? (byte)((px[i * 4 + 1] + tg) / 2) : px[i * 4 + 1]; rgba[i * 4 + 2] = tint ? (byte)((px[i * 4 + 2] + tb) / 2) : px[i * 4 + 2]; rgba[i * 4 + 3] = 255; } }
        if (_onion.IsChecked == true && _frames.Count > 1) { Layer(_frames[(cur - 1 + _frames.Count) % _frames.Count], 255, 60, 60, true); Layer(_frames[(cur + 1) % _frames.Count], 60, 60, 255, true); }
        Layer(_frames[cur], 0, 0, 0, false);
        int sc = Math.Max(1, Math.Min(360 / h, 560 / w)); var png = Core.Api.Previews.Render(rgba, w, h, null, 1, false);
        _big.Source = new Bitmap(new MemoryStream(png)); _big.Width = w * sc; _big.Height = h * sc;
        _all.Children.Clear();
        if (_allFacings.IsChecked == true)
            foreach (var (f, fr) in _allFrames)
            {
                var img = ImgView.Of(P, [("", fr[Math.Clamp(cur, 0, fr.Count - 1)])], 2, 1);
                _all.Children.Add(new StackPanel { Margin = new Thickness(4), Children = { img, new TextBlock { Text = f.ToUpperInvariant(), HorizontalAlignment = HorizontalAlignment.Center } } });
            }
    }

    private void RestartTimer() { _timer.Stop(); if (_frames.Count > 0) { _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(30, _ms.Count > _frame ? _ms[_frame] : 100)); _timer.Start(); } }

    private void Tick()
    {
        if (_frames.Count == 0) return;
        if (_playing) { _frame = (_frame + 1) % _frames.Count; ShowFrame(); BuildTimeline(); }
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(30, _ms.Count > _frame ? _ms[_frame] : 100));
    }

    private void BuildChecks(bool built)
    {
        _checks.Children.Clear();
        if (!built || _c == null) { _checks.Children.Add(new TextBlock { Text = "Build the animation to check it for loop jumps, sliding feet, holes and stray pixels.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap }); return; }
        try
        {
            var probs = AnimationChecks.Check(P, _c, _anim);
            _checks.Children.Add(new TextBlock { Text = probs.Count == 0 ? "No problems found." : $"{probs.Count} thing(s) to look at:", Foreground = probs.Count == 0 ? Brushes.LightGreen : Brushes.Orange });
            foreach (var g in probs.GroupBy(p => (p.Check, p.Facing)).Take(8)) _checks.Children.Add(new TextBlock { Text = $"{g.Key.Check} ({g.Key.Facing.ToUpperInvariant()}, frames {string.Join(",", g.Select(x => x.Frame).Distinct().Take(6))}): {g.First().Detail}", TextWrapping = TextWrapping.Wrap, Opacity = 0.85 });
        }
        catch (CommandException e) { _checks.Children.Add(new TextBlock { Text = e.Message, Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap }); }
    }

    // ----- settings -----

    private void BuildSettings()
    {
        _settings.Children.Clear(); if (_motion == null || _c == null) return; bool was = _fill; _fill = true;
        foreach (var (key, tip) in new[] { ("amplitude", "How far everything moves (1 is the template)."), ("bob", "How much the body bobs up and down."), ("swing", "How far the arms and legs swing."), ("stride", "How long each step is.") })
        {
            string k = key; var nud = new NumericUpDown { Minimum = 0, Maximum = 4, Increment = 0.1M, FormatString = "0.0", Width = 150, Value = (decimal)(_motion.Params != null && _motion.Params.TryGetValue(k, out var v) ? v : 1.0) }; ToolTip.SetTip(nud, tip);
            nud.ValueChanged += (_, _) => { if (!_fill) EditMotion(m => (m.Params ??= new())[k] = (double)(nud.Value ?? 1)); };
            _settings.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = key, Width = 80, VerticalAlignment = VerticalAlignment.Center }, nud } });
        }
        _settings.Children.Add(H("This frame"));
        string src = Facing.Source(_facing); var fl = _motion.Facings.TryGetValue(src, out var f1) ? f1 : _motion.Facings.GetValueOrDefault("default") ?? _motion.Facings.Values.First(); int fi = Math.Clamp(_frame, 0, fl.Count - 1); var frame = fl[fi];
        var ms = new NumericUpDown { Minimum = 10, Maximum = 2000, Increment = 10, FormatString = "0", Width = 150, Value = frame.Ms };
        ms.ValueChanged += (_, _) => { if (!_fill) EditMotion(m => { foreach (var l in m.Facings.Values) if (fi < l.Count) l[fi].Ms = (int)(ms.Value ?? 100); }); };
        _settings.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = $"Frame {fi} lasts (ms)", Width = 130, VerticalAlignment = VerticalAlignment.Center }, ms, Btn("All frames", () => EditMotion(m => { foreach (var l in m.Facings.Values) foreach (var x in l) x.Ms = (int)(ms.Value ?? 100); }), "Give every frame this length.") } });
        _settings.Children.Add(new TextBlock { Text = frame.Events is { Count: > 0 } ? "Events on this frame: " + string.Join(", ", frame.Events) : "No game events on this frame.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        // pose
        var parts = (_c.Source != null ? Rigging.Template(_c.BodyType, "t") : Rigging.Template("humanoid", "t")).Parts.Select(x => x.Name).Append("body").ToList();
        var part = new PickerButton { Heading = "Which part to move?", MinWidth = 160, Items = parts.Select(n => new PickItem(n, n, null, null, () => PickPreview.Text($"Move {n} on this frame: sideways (dx), up/down (dy) and turn (rotate, degrees)."))).ToList(), SelectedIndex = 0 };
        var dx = new NumericUpDown { Minimum = -16, Maximum = 16, Increment = 1, FormatString = "0.#", Width = 130 }; var dy = new NumericUpDown { Minimum = -16, Maximum = 16, Increment = 1, FormatString = "0.#", Width = 130 }; var rot = new NumericUpDown { Minimum = -180, Maximum = 180, Increment = 5, FormatString = "0", Width = 130 };
        void Load() { var mp = part.SelectedItem is string pn && frame.Parts.TryGetValue(pn, out var x) ? x : null; _fill = true; dx.Value = (decimal)(mp?.Dx ?? 0); dy.Value = (decimal)(mp?.Dy ?? 0); rot.Value = (decimal)(mp?.Rotate ?? 0); _fill = false; }
        part.SelectionChanged += (_, _) => Load(); Load();
        void Apply() { if (_fill || part.SelectedItem is not string pn) return; EditMotion(m => { var key2 = m.Facings.ContainsKey(src) ? src : (m.Facings.ContainsKey("default") ? "default" : m.Facings.Keys.First()); if (key2 != src) m.Facings[src] = TileJson.Clone(new MotionFile { Facings = new() { ["x"] = m.Facings[key2] } }).Facings["x"]; var f = m.Facings[src][fi]; var mp = f.Parts.TryGetValue(pn, out var ex) ? ex : new MotionPart(); mp.Dx = (double)(dx.Value ?? 0); mp.Dy = (double)(dy.Value ?? 0); mp.Rotate = (double)(rot.Value ?? 0); f.Parts[pn] = mp; }); }
        dx.ValueChanged += (_, _) => Apply(); dy.ValueChanged += (_, _) => Apply(); rot.ValueChanged += (_, _) => Apply();
        _settings.Children.Add(new TextBlock { Text = $"Pose: move a part on frame {fi} of {_facing.ToUpperInvariant()}", FontWeight = FontWeight.SemiBold });
        _settings.Children.Add(part);
        _settings.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "dx", VerticalAlignment = VerticalAlignment.Center }, dx, new TextBlock { Text = "dy", VerticalAlignment = VerticalAlignment.Center }, dy } });
        _settings.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "rotate", VerticalAlignment = VerticalAlignment.Center }, rot } });
        _fill = was;
    }

    /// <summary>Saves a changed motion and, when the animation is already built, rebuilds it so the document matches.</summary>
    private void EditMotion(Action<MotionFile> change)
    {
        if (_c == null) return;
        var m = TileJson.Clone(Animator.MotionFor(P, _c, _anim)); change(m);
        var cmds = new List<Command> { new SaveMotionCommand(m) };
        var built = P.Documents.GetValueOrDefault(DocId)?.Def.Sprite?.Facings; if (built != null) cmds.Add(new AnimateCommand(_id, [_anim], built));
        Run(new BatchCommand("Adjust " + _anim, cmds));
    }

    private void AnimateCurrent(bool all)
    {
        if (_c == null) return;
        var list = all ? Animations.For(_c.Kind).ToList() : [_anim];
        if (Run(new AnimateCommand(_id, list), null)) Msg.Text = all ? $"Built {list.Count} animations." : $"Built {_anim}. Watch every facing before accepting it.";
    }

    private void ResetMotion()
    {
        if (!P.Motions.ContainsKey(DocId)) { Msg.Text = "This animation already uses the shipped template."; return; }
        var cmds = new List<Command> { new DeleteMotionCommand(DocId) }; var built = P.Documents.GetValueOrDefault(DocId)?.Def.Sprite?.Facings; if (built != null) cmds.Add(new AnimateCommand(_id, [_anim], built));
        Run(new BatchCommand("Reset " + _anim, cmds), "Back to the shipped template.");
    }

    private void TouchUp()
    {
        var d = P.Documents.GetValueOrDefault(DocId); if (d == null) { Msg.Text = "Build the animation first (Animate)."; return; }
        if (d.FindLayer("overrides") == null && !Run(new AddLayerCommand(d.Id, "overrides", "Overrides"))) return;
        Msg.Text = "Opened in the pixel editor: paint on the 'overrides' layer. Frames are in order, one block per facing.";
        OpenAsset?.Invoke(new(AssetKind.Sprite, DocId));
    }
}
