using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// Edits a tileset: its tiles (collected from your tile documents), the terrains made from them and the objects that go with it.
/// Tiles, terrains and objects added here are what the map editor paints and places with.
/// </summary>
public sealed class TilesetEditorView : UserControl
{
    private readonly ProjectSession _s;
    private readonly string _id;
    private readonly WrapPanel _grid = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _side = new() { Margin = new Thickness(12), Spacing = 6, Width = 300 };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly HashSet<string> _sel = [];
    private readonly Dictionary<string, Action> _cells = new();
    private readonly List<string> _order = [];
    private string? _anchor;
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(200) };

    public TilesetEditorView(ProjectSession session, string id)
    {
        _s = session; _id = id;
        var dock = new DockPanel();
        DockPanel.SetDock(_side, Dock.Right); dock.Children.Add(new ScrollViewer { Content = _side, Width = 320 }.WithDock(Dock.Right));
        dock.Children.Add(new ScrollViewer { Content = _grid, Padding = new Thickness(12) });
        Content = dock;
        _refresh.Tick += (_, _) => { _refresh.Stop(); Rebuild(); };
        void OnChanged(CommandEvent _) => Dispatcher.UIThread.Post(() => { _refresh.Stop(); _refresh.Start(); });
        _s.Bus.Changed += OnChanged;
        DetachedFromVisualTree += (_, _) => { _s.Bus.Changed -= OnChanged; _refresh.Stop(); };
        Rebuild();
    }

    private Window? Owner => TopLevel.GetTopLevel(this) as Window;
    private static Bitmap ToBitmap(byte[] png) => new(new MemoryStream(png));

    private void Try(Action a) { string m = ""; try { _msg.Text = ""; a(); m = _msg.Text; _sel.Clear(); } catch (CommandException e) { m = e.Message; } Rebuild(); _msg.Text = m; }

    private void Rebuild()
    {
        _grid.Children.Clear(); _side.Children.Clear(); _cells.Clear(); _order.Clear();
        var p = _s.Project; if (!p.Tilesets.TryGetValue(_id, out var ts)) return;
        int T = ts.TileSize; _sel.RemoveWhere(n => !ts.Tiles.Any(t => t.Name == n));
        p.Documents.TryGetValue(_id, out var sheet);
        int scale = Math.Max(2, 64 / T);
        foreach (var tile in ts.Tiles)
        {
            _order.Add(tile.Name);
            if (sheet == null || tile.Frames.Count == 0 || tile.Frames[0] >= sheet.FrameCount) continue;
            Bitmap? bmp = null;
            try { bmp = ToBitmap(Previews.Render(Previews.Rgba(p, sheet, tile.Frames[0]), T, T, null, scale, false)); } catch (CommandException) { }
            string name = tile.Name;
            var cell = new Border { Margin = new Thickness(3), Padding = new Thickness(3), BorderThickness = new Thickness(2), Background = new SolidColorBrush(Color.FromRgb(46, 46, 54)), Width = T * scale + 14 };
            var sp = new StackPanel { Spacing = 2 };
            sp.Children.Add(new Image { Source = bmp, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = name, FontSize = 10, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            cell.Child = sp;
            ToolTip.SetTip(cell, name + (tile.Source != null ? $"\nfrom {tile.Source}" : "") + (tile.Frames.Count > 1 ? $"\n{tile.Frames.Count} frames" : ""));
            void Paint() => cell.BorderBrush = _sel.Contains(name) ? Brushes.DeepSkyBlue : Brushes.Transparent;
            Paint(); cell.PointerPressed += (_, e) => { Click(name, e.KeyModifiers); };
            _cells[name] = Paint;
            _grid.Children.Add(cell);
        }
        if (ts.Tiles.Count == 0) _grid.Children.Add(new TextBlock { Text = "This tileset is empty. Add tiles with the button on the right, or select a tile in the browser and press Add to Tileset.", TextWrapping = TextWrapping.Wrap, Width = 420 });

        _side.Children.Add(new TextBlock { Text = $"{T}x{T} tiles", Opacity = 0.7 });
        _side.Children.Add(new TextBlock { Text = "Click a tile to select it. Ctrl+click adds, Shift+click selects a run.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        var selRow = new WrapPanel();
        foreach (var (label, act) in new (string, Action)[] { ("All", () => SelectAll(false)), ("None", () => { _sel.Clear(); foreach (var pa in _cells.Values) pa(); UpdateSelLabel(); }), ("Invert", () => SelectAll(true)) })
        { var sb = new Button { Content = label, Margin = new Thickness(0, 0, 6, 4) }; sb.Click += (_, _) => act(); selRow.Children.Add(sb); }
        _side.Children.Add(selRow);
        _selLabel = new TextBlock(); _side.Children.Add(_selLabel); UpdateSelLabel();
        Button B(string text, string tip, Action go) { var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch }; ToolTip.SetTip(b, tip); b.Click += (_, _) => go(); _side.Children.Add(b); return b; }
        B("Add tiles...", "Copy tiles from your tile documents into this set.", AddTiles);
        B("Add object...", "Use a picture (tree, rock, house) as a placeable object.", AddObject);
        B("Make terrain from pictures...", "Pick pictures (such as an animated water canvas) and, if you drew one, a 16-frame edge sheet; makes the tiles and the terrain in one go.", MakeTerrainFromPictures);
        B("Make terrain from selected tiles", "Turns the selected tiles into a terrain you can paint with.", MakeTerrain);
        B("Rename selected tile...", "Renames the one selected tile; terrains and maps that use it follow.", RenameTile);
        B("Remove selected tiles", "Removes the selected tiles. Refused, with the users listed, if a terrain or map uses one.", RemoveTiles);

        _side.Children.Add(new TextBlock { Text = "Terrains", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 0) });
        if (ts.Terrains.Count + ts.Cliffs.Count == 0) _side.Children.Add(new TextBlock { Text = "none yet", Opacity = 0.6 });
        foreach (var t in ts.Terrains.OrderBy(x => x.Priority)) _side.Children.Add(TerrainRow(ts, t));
        foreach (var c in ts.Cliffs) _side.Children.Add(new TextBlock { Text = $"{c.Id} (cliff set)", Opacity = 0.8 });
        _side.Children.Add(new TextBlock { Text = "Objects", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 0) });
        if (ts.Objects.Count == 0) _side.Children.Add(new TextBlock { Text = "none yet", Opacity = 0.6 });
        foreach (var o in ts.Objects)
        {
            var box = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 0, 6) };
            box.Children.Add(ListRow($"{o.Id} · {o.Footprint[0]}x{o.Footprint[1]} tiles", () => RemoveObject(o.Id), () => RenameObject(o.Id)));
            var cb = new CheckBox { Content = "Blocks movement", IsChecked = ObjectOps.Blocks(o) }; string oid = o.Id;
            ToolTip.SetTip(cb, "On: characters are stopped by this object (its blocked area is the bottom of its footprint unless set). Off: they walk through it, like flowers. A single placement on a map can override this.");
            cb.IsCheckedChanged += (_, _) => Try(() => _s.Execute(new EditTilesetMetaCommand(_id, "Set blocks movement for " + oid, (t, _) => t.Objects.First(x => x.Id == oid).Blocks = cb.IsChecked == true)));
            box.Children.Add(cb);
            var sh = new CheckBox { Content = "Casts a ground shadow", IsChecked = ObjectOps.CastsShadow(o) };
            ToolTip.SetTip(sh, "Draws a soft shadow on the ground under the object, like trees and rocks have.");
            sh.IsCheckedChanged += (_, _) => Try(() => _s.Execute(new EditTilesetMetaCommand(_id, "Set shadow for " + oid, (t, _) => t.Objects.First(x => x.Id == oid).Shadow = sh.IsChecked == true)));
            box.Children.Add(sh); _side.Children.Add(box);
        }
        _side.Children.Add(_msg);
    }

    /// <summary>Click selects one tile; Ctrl+click adds or removes; Shift+click selects the run from the last clicked tile.</summary>
    private void Click(string name, Avalonia.Input.KeyModifiers mods)
    {
        if (mods.HasFlag(Avalonia.Input.KeyModifiers.Shift) && _anchor != null && _order.Contains(_anchor))
        {
            int a = _order.IndexOf(_anchor), b = _order.IndexOf(name); if (a > b) (a, b) = (b, a);
            if (!mods.HasFlag(Avalonia.Input.KeyModifiers.Control)) _sel.Clear();
            for (int i = a; i <= b; i++) _sel.Add(_order[i]);
        }
        else if (mods.HasFlag(Avalonia.Input.KeyModifiers.Control)) { if (!_sel.Remove(name)) _sel.Add(name); _anchor = name; }
        else { bool only = _sel.Count == 1 && _sel.Contains(name); _sel.Clear(); if (!only) _sel.Add(name); _anchor = name; }
        foreach (var paint in _cells.Values) paint(); UpdateSelLabel();
    }

    private void SelectAll(bool invert)
    {
        var next = invert ? _order.Where(n => !_sel.Contains(n)).ToList() : _order.ToList(); _sel.Clear(); foreach (var n in next) _sel.Add(n);
        foreach (var paint in _cells.Values) paint(); UpdateSelLabel();
    }

    private TextBlock? _selLabel;
    private void UpdateSelLabel() { if (_selLabel != null) _selLabel.Text = $"{_sel.Count} selected"; }

    private Control TerrainRow(TilesetFile ts, TerrainDef t)
    {
        var box = new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 0, 6) };
        bool lowest = !ts.Terrains.Any(x => x.Id != t.Id && x.Base.Count > 0 && x.Priority < t.Priority);
        string blend = t.Edges != null ? $"blends into {string.Join(", ", t.Over ?? [])}" : lowest ? "base ground" : "hard edges (press Edges...)";
        box.Children.Add(ListRow($"{t.Id} · {blend}", () => RemoveTerrain(t.Id), () => RenameTerrain(t.Id)));
        var strip = new WrapPanel();
        if (_s.Project.Documents.TryGetValue(ts.Id, out var sheet))
            foreach (var n in t.Base)
            {
                var tile = ts.Tiles.Find(x => x.Name == n); if (tile == null || tile.Frames.Count == 0 || tile.Frames[0] >= sheet.FrameCount) continue;
                try { strip.Children.Add(new Image { Source = ToBitmap(Previews.Render(Previews.Rgba(_s.Project, sheet, tile.Frames[0]), ts.TileSize, ts.TileSize, null, 2, false)), Margin = new Thickness(0, 0, 2, 2), Stretch = Stretch.None }); } catch (CommandException) { }
            }
        box.Children.Add(strip);
        if (!lowest) { var e = new Button { Content = "Edges..." }; ToolTip.SetTip(e, "Rebuild the automatic transition tiles, or use a 16-frame document you drew."); e.Click += (_, _) => EditEdges(t.Id); box.Children.Add(e); }
        return box;
    }

    private async void EditEdges(string terrain)
    {
        if (Owner == null) return; var p = _s.Project; var ts = p.Tilesets[_id]; var t = ts.Terrains.First(x => x.Id == terrain);
        var under = ts.Terrains.Where(x => x.Id != terrain && x.Base.Count > 0 && x.Priority < t.Priority).OrderBy(x => x.Priority).First();
        var sheets = p.Documents.Values.Where(d => !p.Tilesets.ContainsKey(d.Id) && d.FrameCount == 16 && d.Width == ts.TileSize && d.Height == ts.TileSize).Select(d => d.Id).ToList();
        var r = await new EdgesDialog(terrain, under.Id, sheets).ShowDialog<EdgesChoice?>(Owner); if (r == null) return;
        Try(() => _s.Execute(r.Document == null ? TerrainOps.RebuildEdges(p, _id, terrain) : TerrainOps.SetEdgesFromDocument(p, _id, terrain, r.Document)));
    }

    private Control ListRow(string text, Action remove, Action? rename = null)
    {
        var row = new DockPanel(); var b = new Button { Content = "Remove" }; DockPanel.SetDock(b, Dock.Right); b.Click += (_, _) => remove();
        row.Children.Add(b);
        if (rename != null) { var rn = new Button { Content = "Rename" }; DockPanel.SetDock(rn, Dock.Right); rn.Click += (_, _) => rename(); row.Children.Add(rn); } row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }); return row;
    }

    private async void AddTiles()
    {
        if (Owner == null) return; var p = _s.Project; var ts = p.Tilesets[_id];
        var docs = p.Documents.Values.Where(d => !p.Tilesets.ContainsKey(d.Id) && d.Width == ts.TileSize && d.Height == ts.TileSize)
            .Select(d => (d.Id, $"{d.Def.Kind} {d.Width}x{d.Height}" + (d.FrameCount == 16 ? " · 16 frames: edge sheet? use Edges... instead" : d.FrameCount > 1 ? $" · animated, {d.FrameCount} frames" : ""))).ToList();
        var picks = await new AddTilesDialog(_id, docs).ShowDialog<List<PickedTile>?>(Owner); if (picks == null) return;
        Try(() => _s.Execute(new UpsertTilesCommand(_id, ts.TileSize, picks.Select(x => TilesetOps.FromDocument(p.Documents[x.Doc], x.Name, 0, p.Documents[x.Doc].FrameCount)).ToList())));
    }

    private async void AddObject()
    {
        if (Owner == null) return; var p = _s.Project; var ts = p.Tilesets[_id];
        var docs = p.Documents.Values.Where(d => !p.Tilesets.ContainsKey(d.Id)).Select(d => (d.Id, $"{d.Def.Kind} {d.Width}x{d.Height}")).ToList();
        var r = await new ObjectDialog(_id, docs).ShowDialog<ObjectResult?>(Owner); if (r == null) return;
        Try(() => { var def = TilesetOps.ObjectFromDocument(p.Documents[r.Doc], r.Id, ts.TileSize); _s.Execute(new EditTilesetMetaCommand(_id, "Add object " + r.Id, (t, _) => { t.Objects.RemoveAll(o => o.Id == r.Id); t.Objects.Add(def); })); });
    }

    private async void MakeTerrainFromPictures()
    {
        if (Owner == null) return; var p = _s.Project; var ts = p.Tilesets[_id];
        bool Fits(Gridsmith.Core.Documents.Document d) => !p.Tilesets.ContainsKey(d.Id) && d.Width == ts.TileSize && d.Height == ts.TileSize;
        var pics = p.Documents.Values.Where(d => Fits(d) && d.FrameCount != 16).Select(d => (d.Id, $"{d.Def.Kind}" + (d.FrameCount > 1 ? $" · animated, {d.FrameCount} frames" : ""))).ToList();
        var sheets = p.Documents.Values.Where(d => Fits(d) && d.FrameCount == 16).Select(d => d.Id).ToList();
        var below = ts.Terrains.Where(x => x.Base.Count > 0).OrderBy(x => x.Priority).FirstOrDefault();
        var r = await new TerrainFromPicturesDialog(p.Theme.Materials, pics, sheets, below?.Id).ShowDialog<PicturesTerrain?>(Owner); if (r == null) return;
        Try(() =>
        {
            var imgs = r.Docs.Select(d => TilesetOps.FromDocument(p.Documents[d], d, 0, p.Documents[d].FrameCount)).ToList();
            _s.Execute(new UpsertTilesCommand(_id, ts.TileSize, imgs));
            _s.Execute(TerrainOps.MakeTerrain(p, _id, r.Id, r.Material, r.Solid, r.Docs, r.EdgeSheet == null));
            if (r.EdgeSheet != null) _s.Execute(TerrainOps.SetEdgesFromDocument(p, _id, r.Id, r.EdgeSheet));
            _msg.Text = $"Made terrain '{r.Id}' from {r.Docs.Count} picture(s). It is in the Paint terrain list on the map editor.";
        });
    }

    private async void MakeTerrain()
    {
        if (Owner == null) return; var ts = _s.Project.Tilesets[_id];
        if (_sel.Count == 0) { _msg.Text = "Select the tiles first (click them). Pick tiles that are variants of one ground, e.g. all your grass tiles."; return; }
        var names = ts.Tiles.Where(t => _sel.Contains(t.Name)).Select(t => t.Name).ToList();
        var warnings = TerrainOps.Check(_s.Project, ts, names);
        var below = ts.Terrains.Where(x => x.Base.Count > 0).OrderBy(x => x.Priority).FirstOrDefault();
        var r = await new TerrainDialog(_s.Project.Theme.Materials, names[0].Split('_')[0] is { Length: > 0 } stem && !ts.Terrains.Any(x => x.Id == stem) ? stem : names[0], names.Count, warnings, below?.Id).ShowDialog<TerrainResult?>(Owner); if (r == null) return;
        Try(() => { _s.Execute(TerrainOps.MakeTerrain(_s.Project, _id, r.Id, r.Material, r.Solid, names)); _msg.Text = below != null && below.Id != r.Id ? $"Made terrain '{r.Id}'. Transitions into '{below.Id}' were built automatically: paint it next to {below.Id} on a map." : $"Made terrain '{r.Id}' (the base ground)."; });
    }

    private void RemoveTiles()
    {
        if (_sel.Count == 0) { _msg.Text = "Select the tiles to remove first."; return; }
        var names = _order.Where(n => _sel.Contains(n)).ToList();
        Try(() => _s.Execute(new RemoveTilesCommand(_id, names)));
    }

    private async void RenameTile()
    {
        if (Owner == null) return; if (_sel.Count != 1) { _msg.Text = "Select exactly one tile to rename."; return; }
        string old = _sel.First();
        var name = await new PromptDialog("Rename tile " + old, "New tile name", old, "Rename").ShowDialog<string?>(Owner); if (name == null || name == old) return;
        Try(() => _s.Execute(new RenameCommand(RenameKind.Tile, old, name, _id)));
    }

    private async void RenameTerrain(string terrain)
    {
        if (Owner == null) return;
        var name = await new PromptDialog("Rename terrain " + terrain, "New terrain name", terrain, "Rename", "Maps painted with it keep their cells; its transition tiles are renamed too.").ShowDialog<string?>(Owner); if (name == null || name == terrain) return;
        Try(() => _s.Execute(new RenameCommand(RenameKind.Terrain, terrain, name, _id)));
    }

    private async void RenameObject(string obj)
    {
        if (Owner == null) return;
        var name = await new PromptDialog("Rename object " + obj, "New object name", obj, "Rename", "Maps that place it keep their placements.").ShowDialog<string?>(Owner); if (name == null || name == obj) return;
        Try(() => _s.Execute(new RenameCommand(RenameKind.Object, obj, name, _id)));
    }

    private void RemoveTerrain(string terrain) => Try(() => _s.Execute(new RemoveTerrainCommand(_id, terrain)));

    private void RemoveObject(string obj) => Try(() => _s.Execute(new RemoveObjectCommand(_id, obj)));
}
