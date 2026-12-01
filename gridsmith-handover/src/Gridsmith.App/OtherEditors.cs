using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

internal static class EditorKit
{
    public static Bitmap ToBitmap(byte[] png) => new(new MemoryStream(png));
    public static TextBlock Heading(string t) => new() { Text = t, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 8, 0, 0) };
    public static TextBlock Wrap(string t = "") => new() { Text = t, TextWrapping = TextWrapping.Wrap };
    public static Border Stage(Image img) => new() { Background = new SolidColorBrush(Color.FromRgb(36, 36, 42)), Padding = new Thickness(12), Child = img };
}

/// <summary>
/// A battle background: layers (sky to foreground), a ground line, and where the party and enemies stand. Add, remove, reorder and tune layers; drag the party and enemy spots
/// and the ground line on the picture; regenerate the whole scene from a starting scene. Everything is a command (the edit_background and set_battle_positions tools do the same).
/// </summary>
public sealed class BackgroundEditorView : UserControl
{
    private readonly ProjectSession _s; private readonly string _id;
    private readonly Image _img = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly CheckBox _overlay = new() { Content = "Show safe frame and ground line", IsChecked = true };
    private readonly PickerButton _scene = new() { SelectedIndex = 0, MinWidth = 160, Heading = "Scene" };
    private readonly NumericUpDown _seed = new() { Value = 1, Minimum = 0, Maximum = 99999, Increment = 1, FormatString = "0" };
    private readonly TextBlock _info = EditorKit.Wrap(); private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly ListBox _layers = new() { MaxHeight = 170 };
    private readonly NumericUpDown _sx = new() { Minimum = 0, Maximum = 4, Increment = 0.05m, FormatString = "0.00", Width = 115 }, _sy = new() { Minimum = 0, Maximum = 4, Increment = 0.05m, FormatString = "0.00", Width = 115 };
    private readonly NumericUpDown _ground = new() { Minimum = 0, Maximum = 2048, FormatString = "0", Width = 120 };
    private readonly StackPanel _layerTools = new() { Spacing = 4 };
    private string? _layer; private bool _filling;
    private (string Group, int Index)? _dragSpot; private bool _dragGround; private int[]? _dragPos; private int _dragGroundY;

    public BackgroundEditorView(ProjectSession s, string id)
    {
        _s = s; _id = id; _scene.Items = AssetPreviews.Scenes(s.Project); _scene.SelectedIndex = 0;
        var regen = new Button { Content = "Regenerate this scene" }; regen.Click += (_, _) => Regenerate();
        _overlay.IsCheckedChanged += (_, _) => Draw();
        Button B(string t, Action a, string? tip = null) { var b = new Button { Content = t, Margin = new Thickness(0, 0, 6, 6) }; b.Click += (_, _) => a(); if (tip != null) ToolTip.SetTip(b, tip); return b; }

        var side = new StackPanel { Margin = new Thickness(12), Spacing = 6, Width = 300 };
        side.Children.Add(_info); side.Children.Add(_overlay);

        side.Children.Add(EditorKit.Heading("Layers (farthest first)"));
        side.Children.Add(_layers);
        _layers.SelectionChanged += (_, _) => { if (!_filling && _layers.SelectedItem is Control { Tag: string l }) { _layer = l; FillLayer(); } };
        side.Children.Add(new WrapPanel { Children = { B("Add layer...", AddLayer, "Add a layer from a recipe, one of your pictures, or an image file."), B("Remove", RemoveLayer), B("Move farther", () => MoveLayer(-1)), B("Move nearer", () => MoveLayer(1)) } });
        _layerTools.Children.Add(new TextBlock { Text = "Scroll speed of the selected layer (0 stays still, 1 moves with the ground)", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        _layerTools.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "x", VerticalAlignment = VerticalAlignment.Center }, _sx, new TextBlock { Text = "y", VerticalAlignment = VerticalAlignment.Center }, _sy } });
        side.Children.Add(_layerTools);
        _sx.ValueChanged += (_, _) => SetScroll(); _sy.ValueChanged += (_, _) => SetScroll();

        side.Children.Add(EditorKit.Heading("Where they stand"));
        side.Children.Add(new TextBlock { Text = "Drag the blue (party) and red (enemy) spots, or the white ground line, on the picture.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        side.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "Ground line y", VerticalAlignment = VerticalAlignment.Center }, _ground } });
        _ground.ValueChanged += (_, _) => { if (!_filling) SavePositions(g: (int)(_ground.Value ?? 0)); };
        side.Children.Add(new WrapPanel { Children = { B("Add party spot", () => AddSpot("party")), B("Add enemy spot", () => AddSpot("enemies")), B("Remove last party spot", () => RemoveSpot("party")), B("Remove last enemy spot", () => RemoveSpot("enemies")) } });

        side.Children.Add(EditorKit.Heading("Start over from a scene"));
        side.Children.Add(_scene); side.Children.Add(EditorKit.Heading("Seed")); side.Children.Add(_seed); side.Children.Add(regen);
        side.Children.Add(_msg);
        var dock = new DockPanel(); dock.Children.Add(new ScrollViewer { Content = side, Width = 320 }.WithDock(Dock.Right));
        dock.Children.Add(new ScrollViewer { Content = EditorKit.Stage(_img), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        Content = dock;
        _img.PointerPressed += OnDown; _img.PointerMoved += OnMove; _img.PointerReleased += OnUp;
        _refresh.Tick += (_, _) => { _refresh.Stop(); Draw(); };
        void OnChanged(CommandEvent _) => Dispatcher.UIThread.Post(() => { _refresh.Stop(); _refresh.Start(); });
        _s.Bus.Changed += OnChanged; DetachedFromVisualTree += (_, _) => { _s.Bus.Changed -= OnChanged; _refresh.Stop(); };
        Draw();
    }

    private BackgroundFile? Bg => _s.Project.Backgrounds.GetValueOrDefault(_id);

    private bool Run(Command c) { try { _s.Execute(c); _msg.Text = ""; return true; } catch (CommandException e) { _msg.Text = e.Message; Draw(); return false; } }

    private void Draw()
    {
        if (Bg is not { } b) return;
        try { _img.Source = EditorKit.ToBitmap(Previews.Render(BackgroundBuilder.Render(_s.Project, b, _overlay.IsChecked == true), b.Size[0], b.Size[1], null, 1, false)); } catch (CommandException e) { _msg.Text = e.Message; }
        _info.Text = $"{b.Size[0]}x{b.Size[1]}. Safe frame {string.Join(",", b.Safe)} (everything important goes inside it), ground line {b.Positions.GroundY}, {b.Positions.Party.Count} party spot(s), {b.Positions.Enemies.Count} enemy spot(s).";
        _filling = true;
        if (_layer == null || b.Layers.All(l => l.Id != _layer)) _layer = b.Layers.LastOrDefault()?.Id;
        _layers.ItemsSource = b.Layers.Select(l => (Control)new TextBlock { Text = $"{l.Id}   (scroll {l.Scroll?[0] ?? 0:0.##}, {l.Scroll?[1] ?? 0:0.##})", Tag = l.Id, Margin = new Thickness(4, 2) }).ToList();
        _layers.SelectedItem = ((List<Control>?)_layers.ItemsSource)?.FirstOrDefault(c => c.Tag as string == _layer);
        _ground.Value = b.Positions.GroundY; _filling = false; FillLayer();
    }

    private void FillLayer()
    {
        var l = Bg?.Layers.FirstOrDefault(x => x.Id == _layer); _layerTools.IsVisible = l != null; if (l == null) return;
        _filling = true; _sx.Value = (decimal)(l.Scroll?[0] ?? 0); _sy.Value = (decimal)(l.Scroll?[1] ?? 0); _filling = false;
    }

    private void SetScroll()
    {
        if (_filling || _layer == null || Bg == null) return; double x = (double)(_sx.Value ?? 0), y = (double)(_sy.Value ?? 0);
        var l = Bg.Layers.First(v => v.Id == _layer); if (Math.Abs((l.Scroll?[0] ?? 0) - x) < 1e-9 && Math.Abs((l.Scroll?[1] ?? 0) - y) < 1e-9) return;
        Run(BackgroundLayerOps.Set(_id, _layer, [x, y], null, null));
    }

    private async void AddLayer()
    {
        if (TopLevel.GetTopLevel(this) is not Window w || Bg is not { } b) return;
        int n = b.Layers.Count + 1; string sug = $"layer_{n}"; while (b.Layers.Any(l => l.Id == sug)) sug = $"layer_{++n}";
        var spec = await new BackgroundLayerDialog(_s.Project, sug).ShowDialog<LayerSpec?>(w); if (spec == null) return;
        try
        {
            byte[]? img = spec.ImagePath == null ? null : File.ReadAllBytes(spec.ImagePath);
            var png = BackgroundLayerOps.Render(_s.Project, spec.Recipe, spec.Document, img, b.Size[0], b.Size[1], spec.Seed);
            if (Run(BackgroundLayerOps.Add(_id, spec.Id, png, spec.Scroll, null, null, null))) _layer = spec.Id;
        }
        catch (Exception e) when (e is CommandException or IOException or UnauthorizedAccessException) { _msg.Text = e.Message; }
        Draw();
    }

    private void RemoveLayer() { if (_layer != null) Run(BackgroundLayerOps.Remove(_id, _layer)); }

    private void MoveLayer(int d)
    {
        if (_layer == null || Bg is not { } b) return; int i = b.Layers.FindIndex(l => l.Id == _layer); int n = Math.Clamp(i + d, 0, b.Layers.Count - 1); if (n != i) Run(BackgroundLayerOps.Move(_id, _layer, n));
    }

    private void SavePositions(int? g = null, List<int[]>? party = null, List<int[]>? enemies = null)
    {
        if (Bg is not { } b) return;
        Run(new SetBattlePositionsCommand(_id, g ?? b.Positions.GroundY, party ?? b.Positions.Party, enemies ?? b.Positions.Enemies));
    }

    private void AddSpot(string group)
    {
        if (Bg is not { } b) return; var list = (group == "party" ? b.Positions.Party : b.Positions.Enemies).Select(p => p.ToArray()).ToList();
        int x = group == "party" ? b.Size[0] / 2 - 110 - list.Count * 40 : b.Size[0] / 2 + 110 + list.Count * 40, y = Math.Min(b.Size[1] - 1, b.Positions.GroundY + list.Count * 12);
        list.Add([Math.Clamp(x, 0, b.Size[0] - 1), y]); if (group == "party") SavePositions(party: list); else SavePositions(enemies: list);
    }

    private void RemoveSpot(string group)
    {
        if (Bg is not { } b) return; var list = (group == "party" ? b.Positions.Party : b.Positions.Enemies).Select(p => p.ToArray()).ToList();
        if (list.Count <= 1) { _msg.Text = "Keep at least one spot for each side."; return; }
        list.RemoveAt(list.Count - 1); if (group == "party") SavePositions(party: list); else SavePositions(enemies: list);
    }

    private (string Group, int Index)? SpotAt(int x, int y)
    {
        if (Bg is not { } b) return null;
        for (int i = 0; i < b.Positions.Party.Count; i++) if (Math.Abs(b.Positions.Party[i][0] - x) <= 12 && Math.Abs(b.Positions.Party[i][1] - y) <= 16) return ("party", i);
        for (int i = 0; i < b.Positions.Enemies.Count; i++) if (Math.Abs(b.Positions.Enemies[i][0] - x) <= 12 && Math.Abs(b.Positions.Enemies[i][1] - y) <= 16) return ("enemies", i);
        return null;
    }

    private void OnDown(object? sender, PointerPressedEventArgs e)
    {
        if (Bg is not { } b) return; var p = e.GetPosition(_img); int x = (int)p.X, y = (int)p.Y;
        _dragSpot = SpotAt(x, y); _dragGround = _dragSpot == null && Math.Abs(y - b.Positions.GroundY) <= 4;
        if (_dragSpot != null || _dragGround) e.Pointer.Capture(_img);
    }

    private void OnMove(object? sender, PointerEventArgs e)
    {
        if (Bg is not { } b || (_dragSpot == null && !_dragGround)) return; var p = e.GetPosition(_img);
        int x = Math.Clamp((int)p.X, 0, b.Size[0] - 1), y = Math.Clamp((int)p.Y, 0, b.Size[1] - 1);
        if (_dragSpot != null) _dragPos = [x, y]; else _dragGroundY = y;
        _info.Text = _dragSpot != null ? $"Moving to ({x}, {y})" : $"Ground line at y {y}";
    }

    private void OnUp(object? sender, PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null); if (Bg is not { } b) { _dragSpot = null; _dragGround = false; return; }
        if (_dragSpot is { } s && _dragPos != null)
        {
            var party = b.Positions.Party.Select(v => v.ToArray()).ToList(); var enemies = b.Positions.Enemies.Select(v => v.ToArray()).ToList();
            (s.Group == "party" ? party : enemies)[s.Index] = _dragPos; SavePositions(party: party, enemies: enemies);
        }
        else if (_dragGround && _dragGroundY > 0) SavePositions(g: _dragGroundY);
        _dragSpot = null; _dragGround = false; _dragPos = null;
    }

    private void Regenerate()
    {
        try
        {
            var b = _s.Project.Backgrounds[_id];
            var (bg, pngs) = BackgroundBuilder.Build(_s.Project, _id, _scene.SelectedItem as string ?? "forest_day", (long)(_seed.Value ?? 1), b.Size[0], b.Size[1]);
            _s.Execute(new CreateBackgroundCommand(bg, pngs, overwrite: true)); _msg.Text = "";
        }
        catch (CommandException e) { _msg.Text = e.Message; }
    }
}

/// <summary>A recipe: a declarative drawing description (JSON). Edit it, preview the variants it makes with the project's theme colours, save it, or run it to make documents.</summary>
public sealed class RecipeEditorView : UserControl
{
    private readonly ProjectSession _s; private readonly string _id; private readonly bool _builtIn;
    private readonly TextBox _json = new() { AcceptsReturn = true, FontFamily = new FontFamily("Consolas, monospace"), MinHeight = 300, TextWrapping = TextWrapping.NoWrap };
    private readonly Image _img = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };

    public RecipeEditorView(ProjectSession s, string id)
    {
        _s = s; _id = id; _builtIn = !s.Project.Recipes.ContainsKey(id);
        var r = s.Project.FindRecipe(id)!;
        _json.Text = System.Text.Encoding.UTF8.GetString(RecipeJson.ToBytes(r)); _json.IsReadOnly = _builtIn;
        var preview = new Button { Content = "Preview" }; preview.Click += (_, _) => Preview();
        var save = new Button { Content = "Save recipe", IsEnabled = !_builtIn }; save.Click += (_, _) => Save();
        var copy = new Button { Content = "Copy into project", IsVisible = _builtIn }; copy.Click += (_, _) => CopyIntoProject();
        var make = new Button { Content = "Make documents from this recipe" }; make.Click += (_, _) => Make();
        var bar = new WrapPanel { Margin = new Thickness(8) };
        foreach (var b in new[] { preview, save, copy, make }) { b.Margin = new Thickness(0, 0, 6, 6); bar.Children.Add(b); }
        var left = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); left.Children.Add(bar);
        left.Children.Add(new ScrollViewer { Content = _json });
        var right = new StackPanel { Margin = new Thickness(12), Spacing = 8 };
        right.Children.Add(EditorKit.Heading(_builtIn ? "Built-in recipe (read-only; copy it into the project to change it)" : "Project recipe"));
        right.Children.Add(EditorKit.Stage(_img)); right.Children.Add(_msg);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,5,*") };
        grid.Children.Add(left); Grid.SetColumn(left, 0);
        var split = new GridSplitter { Width = 5 }; grid.Children.Add(split); Grid.SetColumn(split, 1);
        var sv = new ScrollViewer { Content = right }; grid.Children.Add(sv); Grid.SetColumn(sv, 2);
        Content = grid;
        Preview();
    }

    private RecipeFile? Parse()
    {
        try { return RecipeJson.Parse(_json.Text ?? ""); }
        catch (Exception e) when (e is CommandException or Core.Formats.FormatException2 or System.Text.Json.JsonException) { _msg.Text = e.Message; return null; }
    }

    private void Preview()
    {
        var r = Parse(); if (r == null) return;
        try
        {
            var p = _s.Project; RecipeEngine.Validate(r);
            var res = RecipeEngine.Run(r, p.Theme, p.Info.Style, null, null, r.Output.Kind == "terrain16" ? null : Math.Min(r.Output.Count ?? 1, 3), p.FindRecipe);
            var shown = res.Variants.Where(v => v.Colors.Any(c => c != null)).Take(4).ToList();
            if (shown.Count == 0) { _msg.Text = "The recipe draws nothing yet."; _img.Source = null; return; }
            int w = shown[0].W, h = shown[0].H, sw = w * shown.Count + (shown.Count - 1) * 2; var sheet = new byte[sw * h * 4];
            for (int k = 0; k < shown.Count; k++)
            {
                var v = shown[k];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    if (v.Colors[y * w + x] is { } cid) { var c = p.Theme.Resolve(cid); int o = (y * sw + k * (w + 2) + x) * 4; sheet[o] = c.R; sheet[o + 1] = c.G; sheet[o + 2] = c.B; sheet[o + 3] = 255; }
            }
            int scale = Math.Max(1, Math.Min(480 / sw, 360 / h));
            _img.Source = EditorKit.ToBitmap(Previews.Render(sheet, sw, h, null, scale, false)); _msg.Text = string.Join("\n", res.Warnings.Take(3));
        }
        catch (CommandException e) { _msg.Text = e.Message; }
    }

    private void Save()
    {
        var r = Parse(); if (r == null) return;
        if (r.Id != _id) { _msg.Text = $"Keep the id '{_id}' (it is the recipe's name). To make another recipe use New > Recipe."; return; }
        try { _s.Execute(new SaveRecipeCommand(r, overwrite: true)); _msg.Text = "Saved."; Preview(); } catch (CommandException e) { _msg.Text = e.Message; }
    }

    private void CopyIntoProject()
    {
        var r = Parse(); if (r == null) return;
        int n = 1; string id = _id + "_copy"; while (_s.Project.Recipes.ContainsKey(id)) id = $"{_id}_copy{++n}";
        r.Id = id; try { _s.Execute(new SaveRecipeCommand(r)); _msg.Text = $"Copied as '{id}': find it under Recipes in the browser."; } catch (CommandException e) { _msg.Text = e.Message; }
    }

    private void Make()
    {
        var r = Parse(); if (r == null) return;
        try
        {
            var p = _s.Project; string into = _id; int n = 1; while (p.Documents.ContainsKey(into) || p.Documents.ContainsKey(into + "_1")) into = $"{_id}_{++n}";
            _s.Execute(new RunRecipeCommand(r, into)); _msg.Text = $"Made documents named '{into}'.";
        }
        catch (CommandException e) { _msg.Text = e.Message; }
    }
}

/// <summary>An imported image kept as it came. It is never changed; turn it into a sprite, tile, portrait or canvas to work from it.</summary>
public sealed class SourceEditorView : UserControl
{
    public SourceEditorView(ProjectSession s, string path, Action<AssetKind, string> convert)
    {
        var img = new Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
        try { img.Source = Bitmap.DecodeToWidth(new MemoryStream(s.Project.Assets[path]), 640); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException) { }
        var side = new StackPanel { Margin = new Thickness(12), Spacing = 6, Width = 280 };
        side.Children.Add(EditorKit.Wrap($"{path}\n{s.Project.Assets[path].Length / 1024} KB. Imported originals are never changed."));
        side.Children.Add(EditorKit.Heading("Convert this image into"));
        foreach (var k in new[] { AssetKind.Sprite, AssetKind.Tile, AssetKind.Portrait, AssetKind.Canvas })
        {
            var b = new Button { Content = "New " + AssetModel.Label(k).ToLowerInvariant() + "...", HorizontalAlignment = HorizontalAlignment.Stretch }; AssetKind kk = k;
            b.Click += (_, _) => convert(kk, path); side.Children.Add(b);
        }
        side.Children.Add(EditorKit.Wrap("This makes a blank asset with the image attached as a conversion layer and opens the Convert window."));
        var dock = new DockPanel(); dock.Children.Add(new ScrollViewer { Content = side, Width = 300 }.WithDock(Dock.Right));
        dock.Children.Add(new ScrollViewer { Content = EditorKit.Stage(img) });
        Content = dock;
    }
}
