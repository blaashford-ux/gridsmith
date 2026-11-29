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
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Gridsmith.App;

/// <summary>
/// Map workspace: paint terrain (edges join by themselves), place and remove objects, show collision, check the map, and walk a draft
/// character through it to test scale, collision, what hides what and where the markers are. Every edit is an undoable command.
/// </summary>
public sealed class MapEditorView : UserControl
{
    private enum MapTool { Paint, Tile, Place, Remove, Inspect, Walk }

    private readonly ProjectSession _s;
    private readonly string _mapId;
    private readonly MapCanvas _canvas = new();
    private readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap, Width = 250 };
    private readonly PickerButton _terrain = new() { MinWidth = 200, Heading = "Terrain to paint with" };
    private readonly PickerButton _object = new() { MinWidth = 200, Heading = "Object to place" };
    private readonly WrapPanel _tilePalette = new() { Orientation = Orientation.Horizontal, MaxHeight = 200 };
    private readonly PickerButton _tileMode = new() { Heading = "Tile tool", Items = AssetPreviews.Choices(("Brush", "Paint the chosen tile on the cells you drag over."), ("Rectangle", "Drag a box and fill it with the chosen tile."), ("Erase", "Clear tiles from the cells you drag over.")), SelectedIndex = 0, MinWidth = 110 };
    private readonly PickerButton _tileLayer = new() { Heading = "Tile layer", Items = AssetPreviews.Choices(("ground_detail", "Small details drawn on top of the ground (flowers, cracks, puddles)."), ("ground", "The ground itself, under everything."), ("overhead", "Drawn over characters: treetops, roofs, arches.")), SelectedIndex = 0, MinWidth = 130 };
    private readonly StackPanel _tilePanel = new() { Spacing = 4, IsVisible = false };
    private string? _pickedTile; private string _paletteKey = "";
    private readonly PickerButton _blocksPick = new() { Heading = "Does it block walking?", Items = AssetPreviews.Choices(("Follow the object", "Use what the object itself says (trees block, flowers do not)."), ("Blocks movement", "Characters cannot walk through this one."), ("Walk through", "Characters can walk through this one.")), SelectedIndex = 0, MinWidth = 180 };
    private readonly TextBlock _selLabel = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _inspectPanel = new() { Spacing = 4, IsVisible = false };
    private string? _selObject; private bool _fillingBlocks;
    private readonly TextBlock _mapSets = new() { TextWrapping = TextWrapping.Wrap };
    private readonly PickerButton _setPick = new() { MinWidth = 140, Heading = "Tileset to add" };
    private readonly CheckBox _collision = new() { Content = "Show blocked cells" };
    private readonly CheckBox _body = new() { Content = "Female body", IsVisible = false };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private MapTool _tool = MapTool.Paint;
    private readonly HashSet<(int, int)> _stroke = [];
    private MapWalk? _walk; private int _wx, _wy, _tick; private string _facing = "s"; private readonly HashSet<Key> _keys = [];

    /// <summary>Raised if the map is deleted while it is open.</summary>
    public event Action? Gone;

    public MapEditorView(ProjectSession session, string mapId)
    {
        _s = session; _mapId = mapId;
        RefreshLists();
        var addSet = new Button { Content = "Add tileset" };
        addSet.Click += (_, _) =>
        {
            if (_setPick.SelectedItem is not string ts) { _info.Text = "There is no other tileset to add. Make one with New > Tileset."; return; }
            Run(new EditMapCommand(_mapId, "Add tileset " + ts, (m, p) => { if (!m.Tilesets.Contains(ts)) m.Tilesets.Add(ts); }));
        };

        var tools = new StackPanel { Spacing = 2 };
        foreach (var (t, label, tip) in new[] { (MapTool.Paint, "Paint terrain", "Drag to paint the chosen terrain. Edges and corners join automatically."), (MapTool.Tile, "Paint tiles", "Pick a tile in the palette, then drag to stamp it. Rectangle fills a block; Erase removes stamped tiles."), (MapTool.Place, "Place object", "Click to place the chosen object (its anchor goes at the bottom centre of the cell)."),
                                                (MapTool.Inspect, "Object settings", "Click an object to choose whether this one blocks movement, overriding the object's own setting."), (MapTool.Remove, "Remove object", "Click an object to remove it."), (MapTool.Walk, "Walk test", "Arrow keys move a draft character. Blocked cells and object collision stop it; objects hide it when it walks behind them.") })
        {
            var rb = new RadioButton { Content = label, GroupName = "maptool", IsChecked = t == _tool }; ToolTip.SetTip(rb, tip);
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) { _tool = t; _info.Text = tip; _tilePanel.IsVisible = t == MapTool.Tile; _inspectPanel.IsVisible = t == MapTool.Inspect; StartStopWalk(); } };
            tools.Children.Add(rb);
        }
        var undo = new Button { Content = "Undo" }; undo.Click += (_, _) => { _s.Undo(); Refresh(); };
        var redo = new Button { Content = "Redo" }; redo.Click += (_, _) => { _s.Redo(); Refresh(); };
        var check = new Button { Content = "Check map" };
        check.Click += (_, _) =>
        {
            var probs = MapChecks.Check(_s.Project, _s.Project.Maps[_mapId]);
            _info.Text = probs.Count == 0 ? "No problems found: every open area can be reached, exits lead somewhere, nothing overlaps." : string.Join("\n", probs.Take(12).Select(p => $"- {p.Check}: {p.Detail}"));
        };
        var fit = new Button { Content = "Fit to window" }; fit.Click += (_, _) => _canvas.Fit();
        _collision.IsCheckedChanged += (_, _) => { _canvas.ShowBlocked = _collision.IsChecked == true; _canvas.InvalidateVisual(); };
        _body.IsCheckedChanged += (_, _) => Refresh();

        var side = new StackPanel { Margin = new Thickness(10), Spacing = 6, Width = 270 };
        void H(string t) => side.Children.Add(new TextBlock { Text = t, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 6, 0, 0) });
        H("Tool"); side.Children.Add(tools);
        H("Terrain"); side.Children.Add(_terrain);
        H("Object"); side.Children.Add(_object);
        _tilePanel.Children.Add(new TextBlock { Text = "Tile palette", FontWeight = FontWeight.Bold });
        _tilePanel.Children.Add(new ScrollViewer { Content = _tilePalette, MaxHeight = 210 });
        _tilePanel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _tileMode, _tileLayer } });
        side.Children.Add(_tilePanel);
        _inspectPanel.Children.Add(new TextBlock { Text = "Selected object", FontWeight = FontWeight.Bold }); _inspectPanel.Children.Add(_selLabel); _inspectPanel.Children.Add(_blocksPick);
        _blocksPick.SelectionChanged += (_, _) =>
        {
            if (_fillingBlocks || _selObject == null) return; string id = _selObject; bool? v = _blocksPick.SelectedIndex switch { 1 => true, 2 => false, _ => null };
            Run(new EditMapCommand(_mapId, "Set blocks movement", (m, p) => { var o = m.Objects.First(x => x.Id == id); o.Blocks = v; if (v == null) o.Collision = null; }));
        };
        side.Children.Add(_inspectPanel);
        H("Tilesets used by this map"); side.Children.Add(_mapSets);
        side.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _setPick, addSet } });
        side.Children.Add(_collision); side.Children.Add(_body);
        side.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { undo, redo, check, fit } });
        side.Children.Add(new TextBlock { Text = "Wheel zooms, middle-drag pans.", Opacity = 0.7 });
        side.Children.Add(_info);

        _canvas.Cell += OnCell; _canvas.CellsDone += OnStrokeDone; _canvas.Hover += (x, y) => { };
        var dock = new DockPanel(); DockPanel.SetDock(side, Dock.Right); dock.Children.Add(side); dock.Children.Add(_canvas);
        Content = dock; Focusable = true;

        _s.Bus.Changed += OnBus; DetachedFromVisualTree += (_, _) => { _s.Bus.Changed -= OnBus; _timer.Stop(); };
        _timer.Tick += (_, _) => Tick(); KeyDown += (_, e) => { _keys.Add(e.Key); if (_tool == MapTool.Walk) e.Handled = e.Key is Key.Left or Key.Right or Key.Up or Key.Down; }; KeyUp += (_, e) => _keys.Remove(e.Key);
        AttachedToVisualTree += (_, _) => { Refresh(); _canvas.Fit(); };
    }

    /// <summary>Paints, places, removes and walks without a mouse, so build checks catch errors in every tool.</summary>
    public void Exercise()
    {
        _tool = MapTool.Paint; OnCell(1, 1); OnCell(2, 1); OnStrokeDone();
        _pickedTile = _s.Project.Tilesets.Values.Where(t => _s.Project.Maps[_mapId].Tilesets.Contains(t.Id)).SelectMany(t => t.Tiles).Select(t => t.Name).FirstOrDefault();
        if (_pickedTile != null) { _tool = MapTool.Tile; _tileMode.SelectedIndex = 1; OnCell(3, 3); OnCell(5, 4); OnStrokeDone(); _tileMode.SelectedIndex = 2; OnCell(3, 3); OnStrokeDone(); _tileMode.SelectedIndex = 0; OnCell(2, 2); OnStrokeDone(); }
        _tool = MapTool.Place; OnCell(4, 4);
        _tool = MapTool.Remove; OnCell(4, 4);
        _tool = MapTool.Walk; StartStopWalk(); _keys.Add(Key.Right); _keys.Add(Key.Down);
        for (int i = 0; i < 60; i++) Tick();
        _keys.Clear(); _tool = MapTool.Paint; StartStopWalk(); Refresh();
    }

    private void OnBus(CommandEvent _) => Dispatcher.UIThread.Post(Refresh);

    /// <summary>Terrain, object and tileset lists follow the project, so a terrain made in the tileset editor shows up here at once.</summary>
    private void RefreshLists()
    {
        if (!_s.Project.Maps.TryGetValue(_mapId, out var map)) return;
        var sets = _s.Project.Tilesets.Values.Where(t => map.Tilesets.Contains(t.Id)).ToList();
        void Fill(PickerButton cb, List<PickItem> items) { var was = cb.SelectedItem as string; cb.Items = items; cb.SelectedItem = was != null && items.Any(i => i.Id == was) ? was : items.FirstOrDefault()?.Id; }
        var proj = _s.Project;
        Fill(_terrain, sets.SelectMany(t => t.Terrains.Select(x => (Id: x.Id, Set: t.Id, Kind: "terrain")).Concat(t.Cliffs.Select(c => (Id: c.Id, Set: t.Id, Kind: "cliff")))).GroupBy(x => x.Id).Select(g => g.First())
            .Select(x => new PickItem(x.Id, x.Id, $"{x.Kind} from tileset {x.Set}", null, () => AssetPreviews.DocPreview(proj, x.Set))).ToList());
        Fill(_object, sets.SelectMany(t => t.Objects.Select(o => (o.Id, o.Document, Set: t.Id))).OrderBy(x => x.Id, StringComparer.Ordinal)
            .Select(x => new PickItem(x.Id, x.Id, $"from tileset {x.Set}", null, () => x.Document == null ? null : AssetPreviews.DocPreview(proj, x.Document))).ToList());
        Fill(_setPick, AssetPreviews.Tilesets(proj, k => !map.Tilesets.Contains(k)));
        _mapSets.Text = string.Join(", ", map.Tilesets);
        BuildPalette(map, sets);
    }

    /// <summary>One button per tile of the map's tilesets (the automatic transition tiles are left out: painting terrain places those by itself).</summary>
    private void BuildPalette(MapFile map, List<TilesetFile> sets)
    {
        string key = _s.Project.Version + "|" + string.Join(",", map.Tilesets);
        if (key == _paletteKey) return; _paletteKey = key; _tilePalette.Children.Clear();
        foreach (var ts in sets)
        {
            if (!_s.Project.Documents.TryGetValue(ts.Id, out var sheet)) continue;
            var edgeNames = ts.Terrains.SelectMany(t => (t.Edges ?? []).Concat(t.Alts ?? [])).Concat(ts.Cliffs.SelectMany(c => c.Top.Concat(c.Faces))).ToHashSet();
            foreach (var tile in ts.Tiles)
            {
                if (edgeNames.Contains(tile.Name) || tile.Frames.Count == 0 || tile.Frames[0] >= sheet.FrameCount) continue;
                string name = tile.Name; int T = ts.TileSize;
                Avalonia.Media.Imaging.Bitmap? bmp = null;
                try { bmp = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(Core.Api.Previews.Render(Core.Api.Previews.Rgba(_s.Project, sheet, tile.Frames[0]), T, T, null, Math.Max(1, 32 / T), false))); } catch (CommandException) { }
                var cell = new Border { Margin = new Thickness(2), BorderThickness = new Thickness(2), Child = new Image { Source = bmp, Stretch = Stretch.None }, Tag = name, BorderBrush = name == _pickedTile ? Brushes.DeepSkyBlue : Brushes.Transparent };
                ToolTip.SetTip(cell, name);
                cell.PointerPressed += (_, _) => { _pickedTile = name; foreach (var c in _tilePalette.Children.OfType<Border>()) c.BorderBrush = (string?)c.Tag == name ? Brushes.DeepSkyBlue : Brushes.Transparent; _info.Text = $"Tile '{name}' picked."; };
                _tilePalette.Children.Add(cell);
            }
        }
        if (_tilePalette.Children.Count == 0) _tilePalette.Children.Add(new TextBlock { Text = "No tiles yet: add some to the tileset first.", TextWrapping = TextWrapping.Wrap, Width = 230 });
    }

    private void Refresh()
    {
        if (!_s.Project.Maps.TryGetValue(_mapId, out var map)) { Gone?.Invoke(); return; }
        RefreshLists();
        try
        {
            var actors = _tool == MapTool.Walk && _walk != null ? new[] { Walker() } : null;
            var r = MapRenderer.Render(_s.Project, map, _tick / 5, true, null, actors);
            _canvas.SetImage(r.Rgba, r.W, r.H, r.Blocked, map.Size[0], map.Size[1], map.TileSize);
            if (_tool != MapTool.Walk && r.Warnings.Count > 0) _info.Text = string.Join("\n", r.Warnings.Take(4));
        }
        catch (CommandException e) { _info.Text = e.Message; }
    }

    private Actor Walker()
    {
        string body = _body.IsChecked == true ? "female" : "male"; int bob = _keys.Any(k => k is Key.Left or Key.Right or Key.Up or Key.Down) && _tick / 3 % 2 == 1 ? 1 : 0;
        var rgba = BaseBodies.StandingRgba(body, _facing);
        return new Actor(rgba, 16, 32, 8, 31 - bob, _wx, _wy);
    }

    private void StartStopWalk()
    {
        _body.IsVisible = _tool == MapTool.Walk;
        if (_tool == MapTool.Walk)
        {
            var map = _s.Project.Maps[_mapId]; _walk = new MapWalk(_s.Project, map);
            var spawn = map.Markers.FirstOrDefault(m => m.Type == "spawn" && m.At != null);
            _wx = spawn?.At![0] ?? map.Size[0] * map.TileSize / 2; _wy = spawn?.At![1] ?? map.Size[1] * map.TileSize / 2;
            for (int k = 0; k < 40 && !_walk.CanStand(_wx, _wy); k++) _wy++;
            _timer.Start(); _canvas.Focus();
        }
        else { _timer.Stop(); _walk = null; }
        Refresh();
    }

    private void Tick()
    {
        _tick++;
        if (_walk != null)
        {
            int dx = (_keys.Contains(Key.Right) ? 1 : 0) - (_keys.Contains(Key.Left) ? 1 : 0), dy = (_keys.Contains(Key.Down) ? 1 : 0) - (_keys.Contains(Key.Up) ? 1 : 0);
            if (dx != 0 || dy != 0)
            {
                (_wx, _wy) = _walk.Move(_wx, _wy, dx * 2, dy * 2);
                _facing = (dx, dy) switch { (0, 1) => "s", (1, 1) => "se", (1, 0) => "e", (1, -1) => "ne", (0, -1) => "n", (-1, -1) => "nw", (-1, 0) => "w", _ => "sw" };
            }
            var map = _s.Project.Maps[_mapId];
            var hit = map.Markers.FirstOrDefault(m => m.Area is { Length: 4 } a && _wx >= a[0] && _wx < a[0] + a[2] && _wy >= a[1] && _wy < a[1] + a[3]);
            _info.Text = hit == null ? $"Walking at ({_wx},{_wy})." : $"Standing in {hit.Type} '{hit.Id}'" + (hit.Properties != null ? ": " + string.Join(", ", hit.Properties.Select(kv => $"{kv.Key}={kv.Value}")) : "");
        }
        Refresh();
    }

    private void OnCell(int x, int y)
    {
        if (_tool is MapTool.Paint or MapTool.Tile) { _stroke.Add((x, y)); _canvas.Marked = _stroke; _canvas.InvalidateVisual(); }
        else if (_tool == MapTool.Place && _object.SelectedItem is string asset)
        {
            int T = _s.Project.Maps[_mapId].TileSize;
            Run(new EditMapCommand(_mapId, "Place object", (m, p) =>
            {
                int n = m.Objects.Count + 1; string id; do { id = $"{asset}_{n++}"; } while (m.Objects.Any(o => o.Id == id));
                m.Objects.Add(new MapObject { Id = id, Asset = asset, At = [x * T + T / 2, (y + 1) * T - 1] });
            }));
        }
        else if (_tool == MapTool.Inspect)
        {
            int T = _s.Project.Maps[_mapId].TileSize; int px = x * T + T / 2, py = y * T + T / 2; var map = _s.Project.Maps[_mapId];
            var hit = map.Objects.Where(o => { var (def, doc) = MapRenderer.ObjectLookup(_s.Project, o.Asset); if (def == null) return false; int ox = o.At[0] - def.Anchor[0], oy = o.At[1] - def.Anchor[1]; return px >= ox && px < ox + doc!.Width && py >= oy && py < oy + doc.Height; }).OrderByDescending(o => o.At[1]).FirstOrDefault();
            if (hit == null) { _selObject = null; _selLabel.Text = "Click an object on the map."; return; }
            _selObject = hit.Id; _fillingBlocks = true; _blocksPick.SelectedIndex = hit.Blocks switch { true => 1, false => 2, _ => 0 };
            var d = MapRenderer.ObjectLookup(_s.Project, hit.Asset).Def; _selLabel.Text = $"{hit.Id} ({hit.Asset}): {(d != null && ObjectOps.Blocks(d, hit) ? "blocks movement" : "walk through")}"; _fillingBlocks = false;
        }
        else if (_tool == MapTool.Remove)
        {
            int T = _s.Project.Maps[_mapId].TileSize; int px = x * T + T / 2, py = y * T + T / 2;
            var map = _s.Project.Maps[_mapId];
            var hit = map.Objects.Where(o => { var (def, doc) = MapRenderer.ObjectLookup(_s.Project, o.Asset); if (def == null) return false; int ox = o.At[0] - def.Anchor[0], oy = o.At[1] - def.Anchor[1]; return px >= ox && px < ox + doc!.Width && py >= oy && py < oy + doc.Height; }).OrderByDescending(o => o.At[1]).FirstOrDefault();
            if (hit != null) Run(new EditMapCommand(_mapId, "Remove object", (m, p) => m.Objects.RemoveAll(o => o.Id == hit.Id)));
        }
    }

    private void OnStrokeDone()
    {
        if (_tool == MapTool.Tile && _stroke.Count > 0) { StampTiles(); return; }
        if (_tool != MapTool.Paint || _stroke.Count == 0 || _terrain.SelectedItem is not string terrain) { _stroke.Clear(); return; }
        var cells = new JsonArray(_stroke.Select(c => (JsonNode?)new JsonArray(c.Item1, c.Item2)).ToArray()); _stroke.Clear(); _canvas.Marked = null;
        var op = new JsonObject { ["op"] = "terrain_cells", ["terrain"] = terrain, ["cells"] = cells };
        Run(new EditMapCommand(_mapId, "Paint terrain", (m, p) => MapOps.Apply(p, m, op, 0)));
    }

    private void StampTiles()
    {
        var cells = _stroke.ToList(); _stroke.Clear(); _canvas.Marked = null;
        string mode = _tileMode.SelectedItem as string ?? "Brush", layer = _tileLayer.SelectedItem as string ?? "ground_detail";
        if (mode != "Erase" && _pickedTile == null) { _info.Text = "Pick a tile in the palette first."; return; }
        if (mode == "Rectangle")
        {
            int x0 = cells.Min(c => c.Item1), x1 = cells.Max(c => c.Item1), y0 = cells.Min(c => c.Item2), y1 = cells.Max(c => c.Item2);
            cells = [.. Enumerable.Range(y0, y1 - y0 + 1).SelectMany(y => Enumerable.Range(x0, x1 - x0 + 1).Select(x => (x, y)))];
        }
        var arr = new JsonArray(cells.Select(c => (JsonNode?)new JsonArray(c.Item1, c.Item2)).ToArray());
        var op = new JsonObject { ["op"] = mode == "Erase" ? "erase" : "paint", ["layer"] = layer, ["cells"] = arr };
        if (mode != "Erase") op["tile"] = _pickedTile;
        Run(new EditMapCommand(_mapId, mode == "Erase" ? "Erase tiles" : "Paint tiles", (m, p) => MapOps.Apply(p, m, op, 0)));
    }

    private void Run(Command c)
    {
        try { _s.Execute(c); _info.Text = ""; } catch (CommandException e) { _info.Text = e.Message; }
        Refresh();
    }
}

/// <summary>Draws the rendered map at an integer zoom with pan, a hover cell, and click or drag reporting in map cells.</summary>
public sealed class MapCanvas : Control
{
    private WriteableBitmap? _bmp; private int _w, _h, _cw, _ch, _t; private bool[] _blocked = [];
    private int _zoom = 2; private Point _pan = new(10, 10); private bool _panning, _drawing; private Point _panStart, _panOrigin; private (int, int) _hover = (-1, -1);
    public bool ShowBlocked { get; set; }
    public IEnumerable<(int, int)>? Marked { get; set; }
    public event Action<int, int>? Cell, Hover;
    public event Action? CellsDone;

    public MapCanvas() { Focusable = true; ClipToBounds = true; }

    public void SetImage(byte[] rgba, int w, int h, bool[] blocked, int cols, int rows, int tile)
    {
        if (_bmp == null || _bmp.PixelSize.Width != w || _bmp.PixelSize.Height != h) _bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using (var fb = _bmp.Lock()) for (int y = 0; y < h; y++) Marshal.Copy(rgba, y * w * 4, fb.Address + y * fb.RowBytes, w * 4);
        _w = w; _h = h; _blocked = blocked; _cw = cols; _ch = rows; _t = tile; InvalidateVisual();
    }

    public void Fit()
    {
        if (_w == 0 || Bounds.Width < 10) return;
        _zoom = Math.Max(1, (int)Math.Min((Bounds.Width - 20) / _w, (Bounds.Height - 20) / _h));
        _pan = new Point((Bounds.Width - _w * _zoom) / 2, (Bounds.Height - _h * _zoom) / 2); InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(24, 24, 28)), new Rect(Bounds.Size));
        if (_bmp == null) return;
        var dest = new Rect(_pan.X, _pan.Y, _w * _zoom, _h * _zoom);
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None })) ctx.DrawImage(_bmp, new Rect(0, 0, _w, _h), dest);
        if (ShowBlocked) { var br = new SolidColorBrush(Color.FromArgb(90, 255, 30, 30)); for (int i = 0; i < _blocked.Length; i++) if (_blocked[i]) ctx.FillRectangle(br, new Rect(_pan.X + i % _cw * _t * _zoom, _pan.Y + i / _cw * _t * _zoom, _t * _zoom, _t * _zoom)); }
        if (Marked != null) { var mb = new SolidColorBrush(Color.FromArgb(110, 80, 200, 255)); foreach (var (x, y) in Marked) ctx.FillRectangle(mb, new Rect(_pan.X + x * _t * _zoom, _pan.Y + y * _t * _zoom, _t * _zoom, _t * _zoom)); }
        if (_hover.Item1 >= 0) ctx.DrawRectangle(null, new Pen(Brushes.White, 1), new Rect(_pan.X + _hover.Item1 * _t * _zoom, _pan.Y + _hover.Item2 * _t * _zoom, _t * _zoom, _t * _zoom));
        // the game view (480x270) and the widest view (640x360) from the top-left corner, to judge what the player sees
        ctx.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 0)), 1, new DashStyle([4, 4], 0)), new Rect(_pan.X, _pan.Y, 480 * _zoom, 270 * _zoom));
    }

    private (int, int) CellAt(Point p) => ((int)Math.Floor((p.X - _pan.X) / (_t * _zoom)), (int)Math.Floor((p.Y - _pan.Y) / (_t * _zoom)));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); Focus(); var pos = e.GetPosition(this); var props = e.GetCurrentPoint(this).Properties;
        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed) { _panning = true; _panStart = pos; _panOrigin = _pan; e.Pointer.Capture(this); return; }
        var (x, y) = CellAt(pos); if (x < 0 || y < 0 || x >= _cw || y >= _ch) return;
        _drawing = true; e.Pointer.Capture(this); Cell?.Invoke(x, y);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); var pos = e.GetPosition(this);
        if (_panning) { _pan = new Point(_panOrigin.X + pos.X - _panStart.X, _panOrigin.Y + pos.Y - _panStart.Y); InvalidateVisual(); return; }
        var (x, y) = CellAt(pos); _hover = x >= 0 && y >= 0 && x < _cw && y < _ch ? (x, y) : (-1, -1); Hover?.Invoke(x, y);
        if (_drawing && _hover.Item1 >= 0) Cell?.Invoke(x, y); InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); e.Pointer.Capture(null); if (_panning) { _panning = false; return; } if (_drawing) { _drawing = false; CellsDone?.Invoke(); } }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); var pos = e.GetPosition(this); int old = _zoom, nz = Math.Clamp(old + (e.Delta.Y > 0 ? 1 : -1), 1, 12); if (nz == old) return;
        double px = (pos.X - _pan.X) / old, py = (pos.Y - _pan.Y) / old; _zoom = nz; _pan = new Point(pos.X - px * nz, pos.Y - py * nz); InvalidateVisual();
    }
}
