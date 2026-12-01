using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// Markers on a map: where the player starts, townsfolk, doors, exits, triggers and battle encounters. Click the map to place a point, drag a box to place an area,
/// click a marker to select it, drag it to move it. Exits and doors say which map and marker they lead to. Every change is one undo step (the set_markers tool does the same).
/// </summary>
internal sealed class MarkerPanel : StackPanel
{
    public static readonly string[] Types = ["spawn", "townsfolk", "door", "exit", "trigger", "encounter"];
    private readonly ProjectSession _s; private readonly string _mapId; private readonly MapCanvas _canvas; private readonly Action<string> _say;
    private readonly PickerButton _newType = new() { Heading = "What kind of marker?", MinWidth = 140 };
    private readonly ListBox _list = new() { MaxHeight = 150 };
    private readonly StackPanel _props = new() { Spacing = 5 };
    private readonly TextBox _id = new() { Width = 170 };
    private readonly PickerButton _type = new() { Heading = "Change this marker to...", MinWidth = 140 };
    private readonly NumericUpDown _x = Num(), _y = Num(), _w = Num(), _h = Num();
    private readonly PickerButton _toMap = new() { Heading = "Which map does it lead to?", MinWidth = 170, AllowNone = true, Placeholder = "(nowhere yet)" };
    private readonly PickerButton _toMarker = new() { Heading = "Where does the player arrive?", MinWidth = 170, AllowNone = true, Placeholder = "(choose)" };
    private readonly PickerButton _facing = new() { Heading = "Which way does the player face?", MinWidth = 120, AllowNone = true, Placeholder = "(any)", Items = AssetPreviews.Choices(("up", "Facing up."), ("down", "Facing down."), ("left", "Facing left."), ("right", "Facing right.")) };
    private readonly PickerButton _background = new() { Heading = "Which battle background?", MinWidth = 170, AllowNone = true, Placeholder = "(none)" };
    private readonly CheckBox _oneWay = new() { Content = "One way: nothing leads back, on purpose" };
    private readonly CheckBox _entry = new() { Content = "The player can start in this map" };
    private readonly StackPanel _linkRows = new() { Spacing = 5 }, _areaRows = new() { Spacing = 5 }, _encounterRows = new() { Spacing = 5 };
    private string? _sel; private bool _filling;
    private (int X, int Y)? _downAt; private (int X, int Y)? _moveFrom; private bool _moving; private (int X, int Y) _last;
    public Action? OpenLinkDialog { get; set; }
    public Action? OpenWorld { get; set; }

    private static NumericUpDown Num() => new() { Minimum = 0, Maximum = 99999, FormatString = "0", Width = 90, Value = 0 };
    private Project P => _s.Project;
    private MapFile Map => P.Maps[_mapId];
    private int T => Map.TileSize;

    public MarkerPanel(ProjectSession s, string mapId, MapCanvas canvas, Action<string> say)
    {
        _s = s; _mapId = mapId; _canvas = canvas; _say = say; Spacing = 6;
        _newType.Items = AssetPreviews.Choices(("spawn", "Where the player appears when the map loads."), ("townsfolk", "Where a townsperson stands."), ("door", "A door into or out of a building: a single cell."),
            ("exit", "An exit to another map: a strip along an edge, or a doorway."), ("trigger", "Something the player steps on: a cutscene, a sign, a chest."), ("encounter", "A place where a battle can start. Choose its battle background."));
        _newType.SelectedItem = "spawn"; _type.Items = _newType.Items; _toMap.Items = [];
        Children.Add(new TextBlock { Text = "Click the map to place a point. Drag a box for an area (an exit along an edge, a trigger). Click a marker to select it; drag it to move it.", TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
        Children.Add(Row("New marker is a", _newType));
        Children.Add(new TextBlock { Text = "Markers on this map", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 6, 0, 0) });
        Children.Add(_list);
        _list.SelectionChanged += (_, _) => { if (_filling || _list.SelectedItem is not Control { Tag: string id }) return; Select(id); };

        _props.Children.Add(Row("Name", _id)); _props.Children.Add(Row("Kind", _type));
        _areaRows.Children.Add(Row("x, y (pixels)", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _x, _y } }));
        _areaRows.Children.Add(Row("width, height", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _w, _h } }));
        _props.Children.Add(_areaRows);
        _linkRows.Children.Add(Row("Leads to map", _toMap)); _linkRows.Children.Add(Row("Arrives at marker", _toMarker)); _linkRows.Children.Add(_oneWay); _props.Children.Add(_linkRows);
        _props.Children.Add(Row("Faces on arrival", _facing));
        _encounterRows.Children.Add(Row("Battle background", _background)); _props.Children.Add(_encounterRows);
        var del = new Button { Content = "Delete this marker" }; del.Click += (_, _) => Delete();
        _props.Children.Add(del);
        Children.Add(_props);
        var link = new Button { Content = "Link two maps..." }; link.Click += (_, _) => OpenLinkDialog?.Invoke(); ToolTip.SetTip(link, "Join this map to another with an exit or door at each end.");
        var world = new Button { Content = "Open the world map" }; world.Click += (_, _) => OpenWorld?.Invoke();
        Children.Add(new WrapPanel { Children = { link, world } });
        Children.Add(_entry);

        _id.LostFocus += (_, _) => Rename(); _id.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { Rename(); e.Handled = true; } };
        _type.SelectionChanged += (_, _) => { if (!_filling && _type.SelectedItem is string t) Edit("Change marker kind", mk => mk.Type = t); };
        foreach (var n in new[] { _x, _y, _w, _h }) n.ValueChanged += (_, _) => { if (!_filling) Reposition(); };
        _toMap.SelectionChanged += (_, _) => { if (_filling) return; FillTargets(); Edit("Set exit destination", mk => { Prop(mk, "to", _toMap.SelectedItem as string); if (_toMap.SelectedItem == null) Prop(mk, "marker", null); }); };
        _toMarker.SelectionChanged += (_, _) => { if (!_filling) Edit("Set arrival marker", mk => Prop(mk, "marker", _toMarker.SelectedItem as string)); };
        _facing.SelectionChanged += (_, _) => { if (!_filling) Edit("Set facing", mk => Prop(mk, "facing", _facing.SelectedItem as string)); };
        _background.SelectionChanged += (_, _) => { if (!_filling) Edit("Set battle background", mk => Prop(mk, "background", _background.SelectedItem as string)); };
        _oneWay.IsCheckedChanged += (_, _) => { if (!_filling) { bool v = _oneWay.IsChecked == true; Edit("Set one way", mk => { if (v) mk.Properties = (mk.Properties ?? []).With("oneWay", JsonSerializer.SerializeToElement(true)); else { mk.Properties?.Remove("oneWay"); if (mk.Properties is { Count: 0 }) mk.Properties = null; } }); } };
        _entry.IsCheckedChanged += (_, _) => { if (_filling) return; bool v = _entry.IsChecked == true; if (v == (Map.Entry == true)) return; Run(new EditMapCommand(_mapId, "Entry map", (m, _) => m.Entry = v ? true : null)); };

        canvas.PixelDown += Down; canvas.PixelMove += Move; canvas.PixelUp += Up;
        Refresh();
    }

    /// <summary>Places a point and an area, names, retargets, moves and deletes them, so a build check catches mistakes in every marker action.</summary>
    public void Exercise()
    {
        int before = Map.Markers.Count;
        Down(40, 40); Up(40, 40);                                            // a point
        if (Map.Markers.Count != before + 1 || _sel == null) throw new Exception("a click did not place a marker");
        _newType.SelectedItem = "exit"; Down(100, 100); Move(180, 140); Up(180, 140);   // an area
        if (Map.Markers.Count != before + 2 || Map.Markers.Last().Area == null) throw new Exception("a drag did not place an area marker");
        _id.Text = "gate_test"; Rename(); if (Map.Markers.All(x => x.Id != "gate_test")) throw new Exception("a marker was not renamed");
        _toMap.SelectedItem = P.Maps.Keys.First(); Edit("Set exit destination", mk => Prop(mk, "to", _toMap.SelectedItem as string));
        Down(110, 110); Move(150, 110); Up(150, 110);                         // moves the selected marker by whole cells
        _x.Value = 64; Reposition();
        Delete(); if (Map.Markers.Count != before + 1) throw new Exception("a marker was not deleted");
        _sel = null; Run(new EditMapCommand(_mapId, "Delete marker", (m, _) => m.Markers.RemoveAll(x => x.Type == "spawn" && x.Id.StartsWith("spawn_")))); Refresh();
    }

    private static Control Row(string label, Control c) { var d = new DockPanel(); d.Children.Add(new TextBlock { Text = label, Width = 120, VerticalAlignment = VerticalAlignment.Center }.WithDock(Dock.Left)); d.Children.Add(c); return d; }

    private static void Prop(MapMarker mk, string key, string? value)
    {
        if (string.IsNullOrEmpty(value)) { mk.Properties?.Remove(key); if (mk.Properties is { Count: 0 }) mk.Properties = null; }
        else mk.Properties = (mk.Properties ?? []).With(key, JsonSerializer.SerializeToElement(value));
    }

    private bool Run(Command c) { try { _s.Execute(c); return true; } catch (CommandException e) { _say(e.Message); Refresh(); return false; } }

    private void Edit(string name, Action<MapMarker> change)
    {
        if (_sel == null) return; string id = _sel;
        Run(new EditMapCommand(_mapId, name, (m, _) =>
        {
            var mk = m.Markers.First(x => x.Id == id); change(mk);
            if (WorldGraph.ValidateProps(mk) is { } bad) throw new CommandException($"'{id}': {bad}");
        }));
    }

    private void Select(string? id) { _sel = id; Refresh(); }

    /// <summary>Redraws the list, the editor for the selected marker, and the markers on the map.</summary>
    public void Refresh()
    {
        if (!P.Maps.ContainsKey(_mapId)) return;
        _filling = true;
        var m = Map; if (_sel != null && m.Markers.All(x => x.Id != _sel)) _sel = null;
        _list.ItemsSource = m.Markers.Select(x => (Control)new TextBlock { Text = $"{x.Id}   ({x.Type})", Tag = x.Id, Margin = new Thickness(4, 2) }).ToList();
        _list.SelectedItem = ((List<Control>?)_list.ItemsSource)?.FirstOrDefault(c => c.Tag as string == _sel);
        var mk = _sel == null ? null : m.Markers.FirstOrDefault(x => x.Id == _sel);
        _props.IsVisible = mk != null;
        _entry.IsChecked = m.Entry == true;
        if (mk != null)
        {
            _id.Text = mk.Id; _type.SelectedItem = mk.Type;
            bool area = mk.Area != null; var g = mk.Area ?? [mk.At![0], mk.At[1], 0, 0];
            _x.Value = g[0]; _y.Value = g[1]; _w.Value = g[2]; _h.Value = g[3]; _w.IsEnabled = _h.IsEnabled = area;
            bool linky = mk.Type is "exit" or "door";
            _linkRows.IsVisible = linky; _encounterRows.IsVisible = mk.Type == "encounter"; _facing.IsVisible = mk.Type is "exit" or "door" or "spawn";
            _toMap.Items = AssetPreviews.Choices(P.Maps.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => (k, $"{P.Maps[k].Size[0]}x{P.Maps[k].Size[1]} cells")).ToArray());
            _toMap.SelectedItem = WorldGraph.Str(mk, "to"); FillTargets(mk);
            _facing.SelectedItem = WorldGraph.Str(mk, "facing"); _oneWay.IsChecked = WorldGraph.Flag(mk, "oneWay");
            _background.Items = AssetPreviews.Choices(P.Backgrounds.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => (k, "battle background")).ToArray()); _background.SelectedItem = WorldGraph.Str(mk, "background");
        }
        _filling = false;
        _canvas.Markers = m.Markers.Select(x => new MarkerVis(x.Id, x.Type, x.At, x.Area, x.Id == _sel)).ToList(); _canvas.InvalidateVisual();
    }

    private void FillTargets(MapMarker? mk = null)
    {
        bool was = _filling; _filling = true;
        string? to = _toMap.SelectedItem as string;
        var items = to != null && P.Maps.TryGetValue(to, out var tm) ? tm.Markers.Where(x => x.Type is "exit" or "door" or "spawn").Select(x => (x.Id, $"{x.Type} on {to}")).ToArray() : [];
        _toMarker.Items = AssetPreviews.Choices(items); _toMarker.SelectedItem = mk != null ? WorldGraph.Str(mk, "marker") : null;
        _filling = was;
    }

    private void Rename()
    {
        if (_sel == null || _filling) return; string old = _sel, id = (_id.Text ?? "").Trim(); if (id == old) return;
        try { Ids.Require(id, "name"); } catch (CommandException e) { _say(e.Message); Refresh(); return; }
        if (Map.Markers.Any(x => x.Id == id)) { _say($"Another marker is already called '{id}'."); Refresh(); return; }
        // everything that leads to this marker follows the new name
        var cmds = new List<Command> { new EditMapCommand(_mapId, "Rename marker", (m, _) => m.Markers.First(x => x.Id == old).Id = id) };
        foreach (var (mid, other) in P.Maps)
        {
            var refs = other.Markers.Where(x => WorldGraph.Str(x, "to") == _mapId && WorldGraph.Str(x, "marker") == old).Select(x => x.Id).ToList();
            if (refs.Count > 0) cmds.Add(new EditMapCommand(mid, "Rename marker", (m, _) => { foreach (var r in refs) Prop(m.Markers.First(x => x.Id == r), "marker", id); }));
        }
        if (Run(new BatchCommand("Rename marker " + old, cmds))) _sel = id;
        Refresh();
    }

    private void Delete()
    {
        if (_sel == null) return; string id = _sel; _sel = null;
        Run(new EditMapCommand(_mapId, "Delete marker", (m, _) => m.Markers.RemoveAll(x => x.Id == id))); _say($"Deleted '{id}'. Links that led to it now report a broken exit.");
    }

    private void Reposition()
    {
        if (_sel == null) return; int x = (int)(_x.Value ?? 0), y = (int)(_y.Value ?? 0), w = (int)(_w.Value ?? 0), h = (int)(_h.Value ?? 0);
        Edit("Move marker", mk => { if (mk.Area != null) mk.Area = [x, y, Math.Max(1, w), Math.Max(1, h)]; else mk.At = [x, y]; Inside(mk); });
    }

    private void Inside(MapMarker mk)
    {
        int pw = Map.Size[0] * T, ph = Map.Size[1] * T;
        if (mk.At is { } a && (a[0] < 0 || a[1] < 0 || a[0] >= pw || a[1] >= ph)) throw new CommandException($"'{mk.Id}' would be outside the {pw}x{ph} pixel map.");
        if (mk.Area is { } r && (r[0] < 0 || r[1] < 0 || r[0] + r[2] > pw || r[1] + r[3] > ph)) throw new CommandException($"'{mk.Id}' would be outside the {pw}x{ph} pixel map.");
    }

    private MapMarker? HitTest(int px, int py)
    {
        MapMarker? best = null;
        foreach (var m in Map.Markers)
        {
            if (m.Area is { Length: 4 } a && px >= a[0] && px < a[0] + a[2] && py >= a[1] && py < a[1] + a[3]) best = m;
            else if (m.At is { Length: 2 } p && Math.Abs(px - p[0]) <= 7 && Math.Abs(py - p[1]) <= 7) best = m;
        }
        return best;
    }

    private void Down(int px, int py)
    {
       
        _downAt = (px, py); _last = (px, py); _moving = false;
        if (HitTest(px, py) is { } hit) { Select(hit.Id); _moveFrom = (px, py); } else _moveFrom = null;
    }

    private void Move(int px, int py)
    {
        if (_downAt is not { } d) return;
        if (_moveFrom != null) { _moving = _moving || Math.Abs(px - d.X) + Math.Abs(py - d.Y) >= 3; return; }
        int x0 = Math.Min(d.X, px) / T * T, y0 = Math.Min(d.Y, py) / T * T, x1 = (Math.Max(d.X, px) / T + 1) * T, y1 = (Math.Max(d.Y, py) / T + 1) * T;
        _canvas.Ghost = (x0, y0, x1 - x0, y1 - y0); _canvas.InvalidateVisual(); _last = (px, py);
    }

    private void Up(int px, int py)
    {
        if (_downAt is not { } d) return;
        _downAt = null; _canvas.Ghost = null;
        int pw = Map.Size[0] * T, ph = Map.Size[1] * T;
        if (_moveFrom != null)
        {
            if (_moving && _sel != null)
            {
                int dx = (px - d.X) / T * T, dy = (py - d.Y) / T * T;   // moves by whole cells so it stays on the grid
                if (dx != 0 || dy != 0) Edit("Move marker", mk => { if (mk.Area is { } a) mk.Area = [a[0] + dx, a[1] + dy, a[2], a[3]]; else if (mk.At is { } p) mk.At = [p[0] + dx, p[1] + dy]; Inside(mk); });
            }
            _moveFrom = null; _moving = false; return;
        }
        if (d.X < 0 || d.Y < 0 || d.X >= pw || d.Y >= ph) return;
        string type = _newType.SelectedItem as string ?? "spawn"; int n = 1; string id; do { id = $"{type}_{n++}"; } while (Map.Markers.Any(x => x.Id == id));
        bool dragged = Math.Abs(px - d.X) >= T || Math.Abs(py - d.Y) >= T;
        int cx = Math.Clamp(d.X, 0, pw - 1) / T, cy = Math.Clamp(d.Y, 0, ph - 1) / T;
        MapMarker mk;
        if (dragged)
        {
            int x0 = Math.Clamp(Math.Min(d.X, px), 0, pw - 1) / T * T, y0 = Math.Clamp(Math.Min(d.Y, py), 0, ph - 1) / T * T, x1 = (Math.Clamp(Math.Max(d.X, px), 0, pw - 1) / T + 1) * T, y1 = (Math.Clamp(Math.Max(d.Y, py), 0, ph - 1) / T + 1) * T;
            mk = new MapMarker { Id = id, Type = type, Area = [x0, y0, x1 - x0, y1 - y0] };
        }
        else mk = new MapMarker { Id = id, Type = type, At = [cx * T + T / 2, cy * T + T / 2] };
        if (Run(new EditMapCommand(_mapId, "Place " + type, (m, _) => m.Markers.Add(mk)))) { _sel = id; _say($"Placed {type} '{id}'. Give it a name and, for an exit or door, where it leads."); }
        Refresh();
    }
}

internal static class DictExt
{
    /// <summary>The dictionary with one more entry (the dictionary itself, so it reads well in a chain).</summary>
    public static Dictionary<string, JsonElement> With(this Dictionary<string, JsonElement> d, string k, JsonElement v) { d[k] = v; return d; }
}
