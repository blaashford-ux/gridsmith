using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using Gridsmith.Core.Tiles;

namespace Gridsmith.App;

/// <summary>One map in the world picture.</summary>
internal sealed record WorldNode(string Id, int W, int H, bool Entry, int Problems, double X, double Y, WriteableBitmap? Thumb);
/// <summary>The links between two maps drawn as one line. AToB and BToA are the exits and doors that lead each way.</summary>
internal sealed record WorldEdge(string A, string B, int AToB, int BToA, string Worst);

/// <summary>Draws the maps as boxes and the exits and doors between them as lines. Drag a map to move it, double-click to open it, click a line to see what it joins.</summary>
internal sealed class WorldCanvas : Control
{
    public const double NodeW = 200, NodeH = 124;
    private List<WorldNode> _nodes = []; private List<WorldEdge> _edges = []; private List<(string Map, string Text)> _stubs = [];
    private double _zoom = 0.8; private Point _pan = new(30, 30); private bool _panning; private Point _panStart, _panOrigin;
    private string? _drag; private Point _dragOffset; private readonly Dictionary<string, (double X, double Y)> _live = [];
    public string? SelectedNode { get; set; }
    public (string A, string B)? SelectedEdge { get; set; }
    public event Action<string>? NodeClicked, NodeOpened;
    public event Action<string, string>? EdgeClicked;
    public event Action? EmptyClicked;
    public event Action<Dictionary<string, int[]>>? Moved;

    public WorldCanvas() { ClipToBounds = true; Focusable = true; }

    public void Set(List<WorldNode> nodes, List<WorldEdge> edges, List<(string Map, string Text)> stubs) { _nodes = nodes; _edges = edges; _stubs = stubs; InvalidateVisual(); }

    public void Fit()
    {
        if (_nodes.Count == 0 || Bounds.Width < 50) return;
        double x0 = _nodes.Min(n => n.X), y0 = _nodes.Min(n => n.Y), x1 = _nodes.Max(n => n.X) + NodeW, y1 = _nodes.Max(n => n.Y) + NodeH;
        _zoom = Math.Clamp(Math.Min((Bounds.Width - 60) / (x1 - x0), (Bounds.Height - 60) / (y1 - y0)), 0.2, 1.5);
        _pan = new Point((Bounds.Width - (x1 - x0) * _zoom) / 2 - x0 * _zoom, (Bounds.Height - (y1 - y0) * _zoom) / 2 - y0 * _zoom); InvalidateVisual();
    }

    private (double X, double Y) Pos(WorldNode n) => _live.TryGetValue(n.Id, out var p) ? p : (n.X, n.Y);
    private Point Screen(double x, double y) => new(_pan.X + x * _zoom, _pan.Y + y * _zoom);
    private Point Centre(WorldNode n) { var p = Pos(n); return new Point(p.X + NodeW / 2, p.Y + NodeH / 2); }

    /// <summary>Where a line from the centre of a box towards a point leaves the box.</summary>
    private Point Edge(WorldNode n, Point toward)
    {
        var c = Centre(n); double dx = toward.X - c.X, dy = toward.Y - c.Y; if (dx == 0 && dy == 0) return c;
        double sx = dx == 0 ? double.MaxValue : (NodeW / 2) / Math.Abs(dx), sy = dy == 0 ? double.MaxValue : (NodeH / 2) / Math.Abs(dy), s = Math.Min(sx, sy);
        return new Point(c.X + dx * s, c.Y + dy * s);
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(24, 24, 28)), new Rect(Bounds.Size));
        var byId = _nodes.ToDictionary(n => n.Id);
        foreach (var e in _edges)
        {
            if (!byId.TryGetValue(e.A, out var a) || !byId.TryGetValue(e.B, out var b)) continue;
            var pa = Edge(a, Centre(b)); var pb = Edge(b, Centre(a)); var sa = Screen(pa.X, pa.Y); var sb = Screen(pb.X, pb.Y);
            bool sel = SelectedEdge is { } s && ((s.A == e.A && s.B == e.B) || (s.A == e.B && s.B == e.A));
            var col = e.Worst == "broken" ? Color.FromRgb(230, 80, 80) : e.Worst == "warn" ? Color.FromRgb(240, 170, 60) : Color.FromRgb(130, 200, 150);
            var pen = new Pen(new SolidColorBrush(sel ? Colors.DeepSkyBlue : col), sel ? 4 : 2.5, e.Worst == "broken" ? new DashStyle([4, 3], 0) : null);
            ctx.DrawLine(pen, sa, sb);
            if (e.AToB > 0) Arrow(ctx, sa, sb, pen); if (e.BToA > 0) Arrow(ctx, sb, sa, pen);
            if (e.AToB + e.BToA > 2 || e.AToB > 1 || e.BToA > 1) Label(ctx, new Point((sa.X + sb.X) / 2, (sa.Y + sb.Y) / 2), (e.AToB + e.BToA) + " links", 11, Brushes.White);
        }
        foreach (var n in _nodes)
        {
            var (x, y) = Pos(n); var tl = Screen(x, y); var r = new Rect(tl.X, tl.Y, NodeW * _zoom, NodeH * _zoom);
            bool sel = SelectedNode == n.Id;
            ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(38, 42, 54)), new Pen(sel ? Brushes.DeepSkyBlue : n.Problems > 0 ? Brushes.Orange : new SolidColorBrush(Color.FromRgb(96, 106, 128)), sel ? 3 : 2), r, 6, 6);
            double pad = 8 * _zoom, th = (NodeH - 30) * _zoom, tw = (NodeW - 16) * _zoom;
            if (n.Thumb is { } bmp)
            {
                double sc = Math.Min(tw / bmp.PixelSize.Width, th / bmp.PixelSize.Height); double w = bmp.PixelSize.Width * sc, h = bmp.PixelSize.Height * sc;
                var dest = new Rect(r.X + (r.Width - w) / 2, r.Y + pad, w, h);
                using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None })) ctx.DrawImage(bmp, new Rect(0, 0, bmp.PixelSize.Width, bmp.PixelSize.Height), dest);
            }
            Label(ctx, new Point(r.X + 8 * _zoom, r.Bottom - 22 * _zoom), $"{n.Id}  {n.W}x{n.H}" + (n.Entry ? "  (start)" : "") + (n.Problems > 0 ? $"  {n.Problems} problem(s)" : ""), Math.Max(9, 12 * _zoom), Brushes.White, left: true);
        }
        foreach (var (map, text) in _stubs)
        {
            if (!byId.TryGetValue(map, out var n)) continue; var (x, y) = Pos(n); var p = Screen(x + NodeW, y + NodeH / 2);
            ctx.DrawLine(new Pen(Brushes.IndianRed, 2, new DashStyle([3, 3], 0)), p, new Point(p.X + 40 * _zoom, p.Y));
            Label(ctx, new Point(p.X + 44 * _zoom, p.Y - 7), text, 11, Brushes.IndianRed, left: true);
        }
    }

    private static void Arrow(DrawingContext ctx, Point from, Point to, Pen pen)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y, len = Math.Sqrt(dx * dx + dy * dy); if (len < 1) return; dx /= len; dy /= len;
        var tip = to; var l = new Point(tip.X - dx * 12 + dy * 6, tip.Y - dy * 12 - dx * 6); var r = new Point(tip.X - dx * 12 - dy * 6, tip.Y - dy * 12 + dx * 6);
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(tip, true); c.LineTo(l); c.LineTo(r); c.EndFigure(true); }
        ctx.DrawGeometry(pen.Brush, null, g);
    }

    private static void Label(DrawingContext ctx, Point at, string text, double size, IBrush brush, bool left = false)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush);
        ctx.DrawText(ft, left ? at : new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2));
    }

    private WorldNode? NodeAt(Point p) => _nodes.LastOrDefault(n => { var (x, y) = Pos(n); var s = Screen(x, y); return p.X >= s.X && p.X <= s.X + NodeW * _zoom && p.Y >= s.Y && p.Y <= s.Y + NodeH * _zoom; });

    private WorldEdge? EdgeAt(Point p)
    {
        var byId = _nodes.ToDictionary(n => n.Id); WorldEdge? best = null; double bestD = 8;
        foreach (var e in _edges)
        {
            if (!byId.TryGetValue(e.A, out var a) || !byId.TryGetValue(e.B, out var b)) continue;
            var pa = Edge(a, Centre(b)); var pb = Edge(b, Centre(a)); var sa = Screen(pa.X, pa.Y); var sb = Screen(pb.X, pb.Y);
            double dx = sb.X - sa.X, dy = sb.Y - sa.Y, l2 = dx * dx + dy * dy; double t = l2 == 0 ? 0 : Math.Clamp(((p.X - sa.X) * dx + (p.Y - sa.Y) * dy) / l2, 0, 1);
            double d = Math.Sqrt(Math.Pow(p.X - (sa.X + t * dx), 2) + Math.Pow(p.Y - (sa.Y + t * dy), 2));
            if (d < bestD) { bestD = d; best = e; }
        }
        return best;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); Focus(); var pos = e.GetPosition(this); var props = e.GetCurrentPoint(this).Properties;
        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed) { _panning = true; _panStart = pos; _panOrigin = _pan; e.Pointer.Capture(this); return; }
        var n = NodeAt(pos);
        if (n != null)
        {
            if (e.ClickCount >= 2) { NodeOpened?.Invoke(n.Id); return; }
            _drag = n.Id; var (x, y) = Pos(n); var s = Screen(x, y); _dragOffset = new Point(pos.X - s.X, pos.Y - s.Y); e.Pointer.Capture(this); NodeClicked?.Invoke(n.Id); return;
        }
        if (EdgeAt(pos) is { } ed) { EdgeClicked?.Invoke(ed.A, ed.B); return; }
        EmptyClicked?.Invoke();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); var pos = e.GetPosition(this);
        if (_panning) { _pan = new Point(_panOrigin.X + pos.X - _panStart.X, _panOrigin.Y + pos.Y - _panStart.Y); InvalidateVisual(); return; }
        if (_drag != null) { _live[_drag] = ((pos.X - _dragOffset.X - _pan.X) / _zoom, (pos.Y - _dragOffset.Y - _pan.Y) / _zoom); InvalidateVisual(); }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); e.Pointer.Capture(null);
        if (_panning) { _panning = false; return; }
        if (_drag == null) return;
        var moved = _live.ToDictionary(kv => kv.Key, kv => new[] { (int)Math.Round(kv.Value.X / 10) * 10, (int)Math.Round(kv.Value.Y / 10) * 10 }); _drag = null; _live.Clear();
        if (moved.Count > 0) Moved?.Invoke(moved);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); var pos = e.GetPosition(this); double old = _zoom, nz = Math.Clamp(old * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15), 0.2, 2.5);
        double wx = (pos.X - _pan.X) / old, wy = (pos.Y - _pan.Y) / old; _zoom = nz; _pan = new Point(pos.X - wx * nz, pos.Y - wy * nz); InvalidateVisual();
    }
}

/// <summary>
/// The world: every map in the project as a box, every exit and door as a line, problems in orange and red. Click a line to see the links and their problems and to fix them;
/// double-click a map to open it. Everything here is a command (the same ones as the link_maps and set_world_layout tools), so it can be undone.
/// </summary>
internal sealed class WorldView : UserControl
{
    private readonly ProjectSession _s;
    private readonly Action<string> _open;
    private readonly WorldCanvas _canvas = new();
    private readonly StackPanel _details = new() { Spacing = 6 };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly DispatcherTimer _later = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly Dictionary<string, (long Version, WriteableBitmap? Bmp)> _thumbs = [];
    private string? _node; private (string A, string B)? _edge;
    private bool _fitted;

    public WorldView(ProjectSession s, Action<string> openMap)
    {
        _s = s; _open = openMap;
        _later.Tick += (_, _) => { _later.Stop(); Refresh(); };
        void OnChanged(CommandEvent _) => Dispatcher.UIThread.Post(() => { _later.Stop(); _later.Start(); });
        _s.Bus.Changed += OnChanged; DetachedFromVisualTree += (_, _) => { _s.Bus.Changed -= OnChanged; _later.Stop(); };

        _canvas.NodeClicked += id => { _node = id; _edge = null; _canvas.SelectedNode = id; _canvas.SelectedEdge = null; _msg.Text = ""; Details(); _canvas.InvalidateVisual(); };
        _canvas.NodeOpened += id => _open(id);
        _canvas.EdgeClicked += (a, b) => { _edge = (a, b); _node = null; _canvas.SelectedEdge = _edge; _canvas.SelectedNode = null; _msg.Text = ""; Details(); _canvas.InvalidateVisual(); };
        _canvas.EmptyClicked += () => { _node = null; _edge = null; _canvas.SelectedNode = null; _canvas.SelectedEdge = null; Details(); _canvas.InvalidateVisual(); };
        _canvas.Moved += moved => Run(new SetWorldLayoutCommand(moved));

        var link = Btn("Link two maps...", Link, "Join two maps with an exit or door at each end."); var tidy = Btn("Tidy layout", () => Run(new SetWorldLayoutCommand(WorldLayout.Auto(_s.Project))), "Place the maps where their exits point. Only changes this picture.");
        var fit = Btn("Fit to window", () => _canvas.Fit(), null);
        var bar = new WrapPanel { Margin = new Thickness(8, 6), Children = { link, tidy, fit } };
        var side = new StackPanel { Margin = new Thickness(10), Spacing = 6, Width = 330 };
        side.Children.Add(new TextBlock { Text = "The world", FontWeight = FontWeight.Bold, FontSize = 16 });
        side.Children.Add(new TextBlock { Text = "Maps are boxes; each line is one or more exits and doors. Drag a map to move it, double-click to open it, click a line to see and fix its links. Wheel zooms, middle-drag pans.", TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
        side.Children.Add(_msg); side.Children.Add(_details);
        var right = new ScrollViewer { Content = side, Width = 350 };
        var dock = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); dock.Children.Add(bar); DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); dock.Children.Add(_canvas);
        Content = dock;
        _canvas.SizeChanged += (_, _) => { if (!_fitted && _canvas.Bounds.Width > 60) { _fitted = true; _canvas.Fit(); } };
        AttachedToVisualTree += (_, _) => Refresh();
    }

    private static Button Btn(string text, Action a, string? tip) { var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6) }; b.Click += (_, _) => a(); if (tip != null) ToolTip.SetTip(b, tip); return b; }

    private Project P => _s.Project;

    private bool Run(Command c, string? ok = null)
    {
        try { _s.Execute(c); _msg.Text = ok ?? ""; return true; } catch (CommandException e) { _msg.Text = e.Message; return false; }
    }

    private async void Link()
    {
        if (TopLevel.GetTopLevel(this) is not Window w) return;
        if (P.Maps.Count < 2) { _msg.Text = "Make at least two maps first (New > Map)."; return; }
        var plan = await new LinkMapsDialog(P, _node ?? _edge?.A, _edge?.B).ShowDialog<LinkPlan?>(w); if (plan == null) return;
        if (Run(plan.Command)) _msg.Text = "Linked. Created: " + (plan.Created.Count == 0 ? "nothing" : string.Join(", ", plan.Created)) + (plan.Updated.Count > 0 ? ". Updated: " + string.Join(", ", plan.Updated) : "") + (plan.Replaced.Count > 0 ? ". Replaced: " + string.Join("; ", plan.Replaced) : "") + ".";
    }

    private WriteableBitmap? Thumb(MapFile m)
    {
        if (_thumbs.TryGetValue(m.Id, out var t) && t.Version == P.Version) return t.Bmp;
        WriteableBitmap? bmp = null;
        try
        {
            var r = MapRenderer.Render(P, m, 0, true, null, null);
            bmp = new WriteableBitmap(new PixelSize(r.W, r.H), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using var fb = bmp.Lock(); for (int y = 0; y < r.H; y++) Marshal.Copy(r.Rgba, y * r.W * 4, fb.Address + y * fb.RowBytes, r.W * 4);
        }
        catch (Exception e) when (e is CommandException or InvalidOperationException) { bmp = null; }
        _thumbs[m.Id] = (P.Version, bmp); return bmp;
    }

    public void Refresh()
    {
        var probs = WorldChecks.Check(P); var links = WorldGraph.Links(P);
        var auto = P.Info.World?.Layout.Count == P.Maps.Count ? null : WorldLayout.Auto(P);
        var nodes = new List<WorldNode>();
        foreach (var (id, m) in P.Maps.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            int[] at = P.Info.World?.Layout.GetValueOrDefault(id) ?? auto?.GetValueOrDefault(id) ?? [0, 0];
            nodes.Add(new WorldNode(id, m.Size[0], m.Size[1], m.Entry == true, probs.Count(x => x.MapId == id), at[0], at[1], Thumb(m)));
        }
        var groups = links.Where(l => l.FromMap != l.ToMap && P.Maps.ContainsKey(l.ToMap)).GroupBy(l => string.CompareOrdinal(l.FromMap, l.ToMap) <= 0 ? (l.FromMap, l.ToMap) : (l.ToMap, l.FromMap));
        var edges = new List<WorldEdge>();
        foreach (var g in groups)
        {
            var (a, b) = g.Key; int ab = g.Count(l => l.FromMap == a), ba = g.Count(l => l.FromMap == b);
            string worst = "ok";
            foreach (var l in g)
            {
                bool broken = l.ToMarker == null || !P.Maps[l.ToMap].Markers.Any(x => x.Id == l.ToMarker);
                var mine = probs.Where(x => x.MapId == l.FromMap && x.Marker == l.FromMarker).ToList();
                if (broken || mine.Any(x => x.Check is "broken_exit" or "no_target_marker" or "bad_target")) { worst = "broken"; break; }
                if (mine.Count > 0 || probs.Any(x => x.MapId == l.ToMap && x.Marker == l.ToMarker)) worst = "warn";
            }
            edges.Add(new WorldEdge(a, b, ab, ba, worst));
        }
        var stubs = links.Where(l => !P.Maps.ContainsKey(l.ToMap)).Select(l => (l.FromMap, $"{l.FromMarker}: map '{l.ToMap}' is missing")).ToList();
        _canvas.Set(nodes, edges, stubs);
        if (_node != null && !P.Maps.ContainsKey(_node)) _node = null; _canvas.SelectedNode = _node;
        Details();
    }

    private static TextBlock T(string text, bool bold = false, double opacity = 1) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, Opacity = opacity };

    private void Details()
    {
        _details.Children.Clear();
        var probs = WorldChecks.Check(P); var links = WorldGraph.Links(P);
        if (_edge is { } e) EdgeDetails(e, links, probs);
        else if (_node != null && P.Maps.TryGetValue(_node, out var m)) NodeDetails(_node, m, links, probs);
        else
        {
            _details.Children.Add(T(P.Maps.Count == 0 ? "There are no maps yet. Make one with New > Map." : $"{P.Maps.Count} map(s), {links.Count} link(s).", true));
            if (P.Maps.Count > 0) _details.Children.Add(T(probs.Count == 0 ? "No problems found: every link resolves, leads back, lines up, and lands on open ground." : $"{probs.Count} problem(s):", opacity: 1));
            foreach (var pr in probs.Take(30)) _details.Children.Add(ProblemRow(pr));
        }
    }

    private Control ProblemRow(WorldProblem pr)
    {
        var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 4, 0, 0) };
        row.Children.Add(new TextBlock { Text = $"{pr.MapId}{(pr.Marker != null ? "/" + pr.Marker : "")}: {pr.Check}", FontWeight = FontWeight.SemiBold, Foreground = Brushes.Orange });
        row.Children.Add(T(pr.Detail, opacity: 0.9));
        var fix = new WrapPanel();
        var link = WorldGraph.Links(P).FirstOrDefault(l => l.FromMap == pr.MapId && l.FromMarker == pr.Marker);
        if (link != null && P.Maps.TryGetValue(link.ToMap, out var tm) && link.ToMarker != null && tm.Markers.Any(x => x.Id == link.ToMarker))
        {
            if (pr.Check == "one_way") fix.Children.Add(Btn("Add the way back", () => Run(WorldOps.LinkMaps(P, new LinkEnd(link.FromMap, link.FromMarker), new LinkEnd(link.ToMap, link.ToMarker), true).Command, "The other end now leads back."), "Make the other end lead back to this one."));
            if (pr.Check is "seam_alignment" or "seam_edge" && WorldGraph.Strip(P.Maps[link.FromMap], P.Maps[link.FromMap].Markers.First(x => x.Id == link.FromMarker)) is { } a)
                fix.Children.Add(Btn($"Line '{link.ToMarker}' up with it", () => Run(WorldOps.LinkMaps(P, new LinkEnd(link.FromMap, link.FromMarker), new LinkEnd(link.ToMap, link.ToMarker, Edge: WorldGraph.Opposite(a.Side), Offset: a.Start, Length: a.Length), true).Command, "The other end now meets this one."), "Move the other end to the opposite edge, in line with this one."));
        }
        if (pr.Check == "orphan") fix.Children.Add(Btn("The player can start here", () => Run(new EditMapCommand(pr.MapId, "Entry map", (mm, _) => mm.Entry = true), $"{pr.MapId} is now a place the player can start."), "Mark this map as an entry map so it is not reported as unreachable."));
        fix.Children.Add(Btn("Open " + pr.MapId, () => _open(pr.MapId), null));
        row.Children.Add(fix); return row;
    }

    private void EdgeDetails((string A, string B) e, List<WorldLink> links, List<WorldProblem> probs)
    {
        _details.Children.Add(T($"{e.A}  ↔  {e.B}", true));
        var pair = links.Where(l => (l.FromMap == e.A && l.ToMap == e.B) || (l.FromMap == e.B && l.ToMap == e.A)).ToList();
        foreach (var l in pair) _details.Children.Add(T($"{l.FromMap}/{l.FromMarker}  →  {l.ToMap}/{l.ToMarker ?? "?"}   ({l.Kind}{(l.OneWay ? ", one way" : "")}{(l.Facing != null ? ", faces " + l.Facing : "")})", opacity: 0.9));
        var keys = pair.SelectMany(l => new[] { (l.FromMap, (string?)l.FromMarker), (l.ToMap, l.ToMarker) }).ToHashSet();
        var mine = probs.Where(p => keys.Contains((p.MapId, p.Marker))).ToList();
        _details.Children.Add(T(mine.Count == 0 ? "No problems on these links." : $"{mine.Count} problem(s):", mine.Count > 0));
        foreach (var p in mine) _details.Children.Add(ProblemRow(p));
        _details.Children.Add(new WrapPanel { Children = { Btn("Open " + e.A, () => _open(e.A), null), Btn("Open " + e.B, () => _open(e.B), null), Btn("Link these two again...", Link, null) } });
    }

    private void NodeDetails(string id, MapFile m, List<WorldLink> links, List<WorldProblem> probs)
    {
        _details.Children.Add(T($"{id}  ({m.Size[0]}x{m.Size[1]} cells)", true));
        var entry = new CheckBox { Content = "The player can start here (an entry map)", IsChecked = m.Entry == true };
        entry.IsCheckedChanged += (_, _) => { bool v = entry.IsChecked == true; if (v != (m.Entry == true)) Run(new EditMapCommand(id, "Entry map", (mm, _) => mm.Entry = v ? true : null)); };
        _details.Children.Add(entry);
        var leaving = links.Where(l => l.FromMap == id).ToList(); var arriving = links.Where(l => l.ToMap == id && l.FromMap != id).ToList();
        _details.Children.Add(T(leaving.Count == 0 ? "No exits or doors leave this map." : "Leaving: " + string.Join(", ", leaving.Select(l => $"{l.FromMarker} → {l.ToMap}")), opacity: 0.9));
        _details.Children.Add(T(arriving.Count == 0 ? "Nothing leads here." : "Arriving from: " + string.Join(", ", arriving.Select(l => $"{l.FromMap}/{l.FromMarker}")), opacity: 0.9));
        var mine = probs.Where(p => p.MapId == id).ToList();
        _details.Children.Add(T(mine.Count == 0 ? "No problems on this map's links." : $"{mine.Count} problem(s):", mine.Count > 0));
        foreach (var p in mine) _details.Children.Add(ProblemRow(p));
        _details.Children.Add(new WrapPanel { Children = { Btn("Open this map", () => _open(id), null), Btn("Link to another map...", Link, null) } });
    }
}
