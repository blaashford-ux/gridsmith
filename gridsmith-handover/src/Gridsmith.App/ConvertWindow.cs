using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using System.Runtime.InteropServices;

namespace Gridsmith.App;

public enum ConvTool { Grid, Crop, Lasso, Flood, ColorKey, Erase, Restore }

/// <summary>
/// The Convert workspace. Left: the source image, zoom and pan freely, with the grid and the removed background drawn over it.
/// Middle: the live pixel result; click a pixel to fix it by hand. Right: tools and settings.
/// Every change is one undoable command; dragging previews first.
/// </summary>
public sealed class ConvertWindow : Window
{
    private readonly ProjectSession _s;
    private readonly string _docId, _layerId;
    private readonly SourceView _src = new();
    private readonly ResultView _res = new();
    private readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _colorLabel = new();
    private ConversionDef _live = new();
    private RemovalMask _mask = new(1, 1);
    private SourceImage _image = new(1, 1, new byte[4]);
    private string _imageKey = "";
    private (double X, double Y, double W, double H)? _crop;
    private string? _fixColor;           // null = transparent
    private bool _busy;
    private PickerButton _sampling = null!, _dither = null!, _fit = null!, _outline = null!;
    private CheckBox _linear = null!, _stray = null!, _smooth = null!;
    private Slider _tol = null!, _brush = null!, _strength = null!, _contrast = null!, _saturation = null!, _sharpen = null!, _brightness = null!;

    public ConvertWindow(ProjectSession session, string docId, string layerId)
    {
        _s = session; _docId = docId; _layerId = layerId;
        Title = "Convert - " + docId; Width = 1360; Height = 800;
        Content = Build();
        Reload(fit: true);
        KeyDown += OnKey;
        Opened += (_, _) => _src.Focus();
    }

    // ---------- layout ----------

    private Control Build()
    {
        _src.GridChanging += g => { _live.Grid = g; RenderResult(); };
        _src.GridCommitted += g => Commit(ConversionEdits.SetGrid(_s.Project, _docId, _layerId, g, OverrideMode.Keep));
        _src.CropDone += r => { _crop = r; ApplyFit(); };
        _src.LassoDone += pts => EditMask(m => m.Lasso(pts));
        _src.PointClicked += OnSourceClick;
        _src.BrushDone += (pts, remove) => EditMask(m => { foreach (var p in pts) m.Brush(p.X, p.Y, _brush.Value, remove); });
        _res.CellClicked += OnCellClick;

        var tools = new StackPanel { Spacing = 2 };
        var helpBtn = new Button { Content = "? Help for this window", Margin = new Thickness(0, 0, 0, 6) };
        helpBtn.Click += (_, _) => HelpWindow.Open(this, "convert");
        tools.Children.Add(helpBtn);
        foreach (var (t, label, tip) in new[]
        {
            (ConvTool.Grid, "Move grid", "Drag the grid. Mouse wheel zooms the view; Ctrl+wheel scales the grid."),
            (ConvTool.Crop, "Crop box", "Drag a box around the part you want. The grid fits to it, whatever its shape."),
            (ConvTool.Lasso, "Lasso: remove background", "Click points around what to remove. Enter or double-click finishes, Esc cancels."),
            (ConvTool.Flood, "Flood remove", "Click a colour region to remove it (tolerance slider)."),
            (ConvTool.ColorKey, "Colour key remove", "Click a colour to remove everywhere (tolerance slider)."),
            (ConvTool.Erase, "Erase brush", "Paint over what to remove."),
            (ConvTool.Restore, "Restore brush", "Paint to bring removed areas back."),
        })
        {
            var rb = new RadioButton { Content = label, GroupName = "convtool", IsChecked = t == ConvTool.Grid };
            ToolTip.SetTip(rb, tip);
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) { _src.Tool = t; _info.Text = tip; _src.CancelLasso(); } };
            tools.Children.Add(rb);
        }
        _tol = new Slider { Minimum = 0, Maximum = 0.5, Value = 0.08, Width = 200 };
        _brush = new Slider { Minimum = 1, Maximum = 120, Value = 12, Width = 200 };
        _brush.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) _src.BrushRadius = _brush.Value; };
        _src.BrushRadius = 12;

        _fit = new PickerButton { Heading = "Fit", Items = AssetPreviews.Choices(("fit", "The whole box stays inside the grid."), ("fill", "The grid is completely covered; the edges of the box are cut."), ("stretch", "The box fills the grid exactly; pixels may become non-square.")), SelectedIndex = 0, MinWidth = 120 };
        ToolTip.SetTip(_fit, "fit: whole box inside the grid. fill: grid completely covered (edges cut). stretch: box fills the grid exactly, pixels may become non-square.");
        _fit.SelectionChanged += (_, _) => { if (!_busy) ApplyFit(); };
        var fitAll = new Button { Content = "Fit whole image" }; fitAll.Click += (_, _) => { _crop = null; ApplyFit(); };
        var resetView = new Button { Content = "Reset view" }; resetView.Click += (_, _) => _src.ResetView();

        _sampling = new PickerButton { Heading = "How each pixel is sampled", Items = AssetPreviews.Choices(("average", "Mean colour of the source cell. Smooth, can look muddy."), ("median", "Middle colour of the cell. Ignores stray specks."), ("dominant", "The most common colour in the cell. Keeps flat areas clean."), ("center_weighted", "Average that trusts the middle of the cell more than its edge."), ("darkest_feature", "Picks the darkest colour: keeps outlines and fine dark detail."), ("lightest_feature", "Picks the lightest colour: keeps highlights and sparkles.")), MinWidth = 180 };
        _sampling.SelectionChanged += (_, _) => { if (!_busy && _sampling.SelectedItem is string m && m != _live.Sampling) Commit(ConversionEdits.SetSampling(_docId, _layerId, m)); };
        _linear = new CheckBox { Content = "Linear-light average" };
        _linear.IsCheckedChanged += (_, _) => { if (!_busy) Commit(ConversionEdits.SetSampling(_docId, _layerId, linearLight: _linear.IsChecked == true)); };
        _dither = new PickerButton { Heading = "Dither", Items = AssetPreviews.Choices(("none", "Each pixel takes its nearest theme colour. Flat and clean."), ("bayer2", "Coarse ordered pattern (2x2)."), ("bayer4", "Ordered pattern (4x4): the classic console look."), ("bayer8", "Fine ordered pattern (8x8): smooth gradients."), ("floyd_steinberg", "Error spreading: natural, noisy gradients."), ("atkinson", "Lighter error spreading: crisp with a hand-made feel.")), MinWidth = 180 };
        _dither.SelectionChanged += (_, _) => { if (!_busy) CommitQuantize(); };
        _strength = new Slider { Minimum = 0, Maximum = 1, Value = 1, Width = 200 };
        _strength.PointerReleased += (_, _) => { if (!_busy) CommitQuantize(); };

        _stray = new CheckBox { Content = "Remove stray pixels" };
        _smooth = new CheckBox { Content = "Smooth jagged edges" };
        _outline = new PickerButton { Heading = "Outline", Items = AssetPreviews.Choices(("no outline", "Leave the edges as they are."), ("outer outline", "Draw a dark line just outside the shape."), ("inner outline", "Darken the outermost ring of the shape.")), SelectedIndex = 0, MinWidth = 180 };
        _stray.IsCheckedChanged += (_, _) => { if (!_busy) CommitCleanup(); };
        _smooth.IsCheckedChanged += (_, _) => { if (!_busy) CommitCleanup(); };
        _outline.SelectionChanged += (_, _) => { if (!_busy) CommitCleanup(); };

        var clearMask = new Button { Content = "Bring back whole background" }; clearMask.Click += (_, _) => Commit(new SetRemovalMaskCommand(_docId, _layerId, null));
        var grow = new Button { Content = "Tighten edge (remove 1px more)" };
        ToolTip.SetTip(grow, "Removes a 1-pixel halo left around a lasso line, so background colour stops leaking into the edge cells.");
        grow.Click += (_, _) => EditMask(m => m.GrowRemoval(1));
        var shrinkBtn = new Button { Content = "Loosen edge (give back 1px)" };
        shrinkBtn.Click += (_, _) => EditMask(m => m.ShrinkRemoval(1));
        var fitKept = new Button { Content = "Fit grid to what is left" };
        ToolTip.SetTip(fitKept, "Puts the grid exactly around the subject after background removal, so the figure fills the sprite.");
        fitKept.Click += (_, _) =>
        {
            var b = _mask.KeptBounds(_image);
            if (b == null) { _info.Text = "Nothing is left after background removal."; return; }
            _crop = (b.Value.X, b.Value.Y, b.Value.W, b.Value.H); ApplyFit();
        };
        Slider Adj(double min, double max) { var sl = new Slider { Minimum = min, Maximum = max, Value = 0, Width = 200 }; sl.PointerReleased += (_, _) => { if (!_busy) CommitAdjust(); }; return sl; }
        _brightness = Adj(-0.5, 0.5); _contrast = Adj(-0.5, 1); _saturation = Adj(-1, 1); _sharpen = Adj(0, 2);
        var detect = new Button { Content = "Detect blocky grid (pixel art)" };
        detect.Click += (_, _) =>
        {
            var g = GridTools.DetectBlocks(_image);
            if (g == null) { _info.Text = "No block structure found. That is normal for photos."; return; }
            Commit(ConversionEdits.SetGrid(_s.Project, _docId, _layerId, g, OverrideMode.Keep));
        };
        var flatten = new Button { Content = "Flatten to pixels" }; flatten.Click += (_, _) => { if (Commit(new FlattenConversionCommand(_docId, _layerId))) Close(); };
        var undo = new Button { Content = "Undo" }; undo.Click += (_, _) => { _s.Undo(); Reload(false); };
        var redo = new Button { Content = "Redo" }; redo.Click += (_, _) => { _s.Redo(); Reload(false); };

        var swatches = new WrapPanel { Orientation = Orientation.Horizontal, Width = 260 };
        void AddSwatch(string? id, IBrush brush, string tip)
        {
            var b = new Button { Width = 22, Height = 22, Margin = new Thickness(1), Padding = new Thickness(0), Background = brush };
            ToolTip.SetTip(b, tip); b.Click += (_, _) => { _fixColor = id; _colorLabel.Text = "Pixel fix colour: " + (id ?? "transparent"); };
            swatches.Children.Add(b);
        }
        AddSwatch(null, new SolidColorBrush(Color.FromRgb(90, 90, 98)), "transparent");
        foreach (var c in _s.Project.Theme.File.Colors) { var r = Rgb.FromHex(c.Hex); AddSwatch(c.Id, new SolidColorBrush(Color.FromRgb(r.R, r.G, r.B)), c.Id); }
        _colorLabel.Text = "Pixel fix colour: transparent";

        var side = new StackPanel { Margin = new Thickness(10), Spacing = 6, Width = 280 };
        void H(string t) => side.Children.Add(new TextBlock { Text = t, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 6, 0, 0) });
        H("Tool"); side.Children.Add(tools);
        side.Children.Add(new TextBlock { Text = "Tolerance (remove tools)" }); side.Children.Add(_tol);
        side.Children.Add(new TextBlock { Text = "Brush size (source pixels)" }); side.Children.Add(_brush);
        side.Children.Add(clearMask);
        side.Children.Add(grow); side.Children.Add(shrinkBtn);
        H("Position and shape"); side.Children.Add(fitKept); side.Children.Add(_fit);
        side.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { fitAll, resetView } });
        side.Children.Add(detect);
        H("Picture adjustments (before sampling)");
        foreach (var (label, sl) in new[] { ("Brightness", _brightness), ("Contrast (try +0.3)", _contrast), ("Saturation (try +0.3)", _saturation), ("Sharpen (try 0.5)", _sharpen) })
        { side.Children.Add(new TextBlock { Text = label }); side.Children.Add(sl); }
        H("Sampling"); side.Children.Add(_sampling); side.Children.Add(_linear);
        H("Dither"); side.Children.Add(_dither); side.Children.Add(_strength);
        H("Cleanup"); side.Children.Add(_stray); side.Children.Add(_smooth); side.Children.Add(_outline);
        H("Fix pixels by hand"); side.Children.Add(_colorLabel); side.Children.Add(swatches);
        side.Children.Add(new TextBlock { Text = "Left-click a result pixel to set it. Right-click to give it back to the conversion.", TextWrapping = TextWrapping.Wrap });
        side.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { undo, redo, flatten } });
        var tips = new Expander { Header = "Tips for good results", Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Width = 250, Text =
            "A 16x32 sprite is only 512 pixels, so conversion gives a colour-and-shape start, not a finished sprite.\n\n" +
            "1. Remove the background first (lasso, then Tighten edge).\n2. Fit grid to what is left so the figure fills the sprite.\n" +
            "3. Lift contrast and saturation a little, and sharpen, so features survive averaging.\n4. Use darkest feature on a few cells for eyes and outlines.\n" +
            "5. Add an outer outline and remove stray pixels.\n6. Fix the rest by hand (click result pixels).\n\n" +
            "Best source images: one subject, plain or flat background, even light, full figure filling the frame, bold shapes, few tiny details. " +
            "For faces use a 96x96 portrait document, which keeps far more detail." } };
        side.Children.Add(tips);
        side.Children.Add(_info);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*,Auto") };
        grid.Children.Add(_src);
        Grid.SetColumn(_res, 1); grid.Children.Add(_res);
        Grid.SetColumn(side, 2); grid.Children.Add(new ScrollViewer { Content = side, Width = 300 }.With(c => Grid.SetColumn(c, 2)));
        return grid;
    }

    // ---------- state ----------

    private static ConversionDef Clone(ConversionDef d) =>
        System.Text.Json.JsonSerializer.Deserialize<ConversionDef>(System.Text.Json.JsonSerializer.Serialize(d, GsJson.Options), GsJson.Options)!;

    /// <summary>Pulls the layer's current settings into the window and redraws everything.</summary>
    private void Reload(bool fit)
    {
        var layer = _s.Project.GetDocument(_docId).GetLayer(_layerId);
        _live = Clone(layer.Conversion!);
        // the unmasked adjusted image is what is shown; the mask is drawn over it
        string key = _live.Source + "|" + (_live.Adjust == null ? "" : System.Text.Json.JsonSerializer.Serialize(_live.Adjust, GsJson.Options));
        if (key != _imageKey) { _image = _s.Project.PrepareSource(new ConversionDef { Source = _live.Source, Adjust = _live.Adjust, Grid = _live.Grid }); _imageKey = key; }
        _mask = _live.RemovalMask != null && _s.Project.Assets.TryGetValue(_live.RemovalMask, out var mb) ? RemovalMask.FromPng(mb) : new RemovalMask(_image.W, _image.H);
        if (_mask.W != _image.W || _mask.H != _image.H) _mask = new RemovalMask(_image.W, _image.H);
        _src.SetImage(_image, _mask, _live, fit);
        _busy = true;
        _sampling.SelectedItem = _live.Sampling; _linear.IsChecked = _live.LinearLight ?? true;
        _dither.SelectedItem = _live.Quantize?.Dither ?? "none"; _strength.Value = _live.Quantize?.Strength ?? 1;
        _stray.IsChecked = _live.Cleanup?.StrayPixels == true; _smooth.IsChecked = _live.Cleanup?.Smooth == true;
        _outline.SelectedIndex = _live.Cleanup?.Outline switch { "outer" => 1, "inner" => 2, _ => 0 };
        _brightness.Value = _live.Adjust?.Brightness ?? 0; _contrast.Value = _live.Adjust?.Contrast ?? 0; _saturation.Value = _live.Adjust?.Saturation ?? 0; _sharpen.Value = _live.Adjust?.Sharpen ?? 0;
        _busy = false;
        RenderResult();
    }

    private void RenderResult()
    {
        try { _res.SetOutput(_s.Project.RenderConversion(_live), _s.Project.Theme, _live.Overrides); }
        catch (CommandException e) { _info.Text = e.Message; }
    }

    private bool Commit(Command c)
    {
        try { _s.Execute(c); _info.Text = ""; Reload(false); return true; }
        catch (CommandException e) { _info.Text = e.Message; Reload(false); return false; }
    }

    private void ApplyFit()
    {
        string mode = (string?)_fit.SelectedItem ?? "fit";
        var r = _crop ?? (0, 0, _image.W, _image.H);
        try { Commit(ConversionEdits.SetGrid(_s.Project, _docId, _layerId, GridTools.FitToRect(r.Item1, r.Item2, r.Item3, r.Item4, _live.Grid.Cols, _live.Grid.Rows, mode), OverrideMode.Keep)); }
        catch (CommandException e) { _info.Text = e.Message; }
    }

    private void CommitQuantize() =>
        Commit(ConversionEdits.SetQuantize(_docId, _layerId, new QuantizeDef { Mode = _live.Quantize?.Mode ?? "theme", Count = _live.Quantize?.Count, Dither = (string?)_dither.SelectedItem ?? "none", Strength = _strength.Value }));

    private void CommitAdjust()
    {
        // brightness, contrast, saturation and sharpen keep the image size, so the removal mask stays valid
        var a = _live.Adjust == null ? new AdjustDef() : Clone(new ConversionDef { Adjust = _live.Adjust }).Adjust!;
        a.Brightness = _brightness.Value == 0 ? null : Math.Round(_brightness.Value, 3); a.Contrast = _contrast.Value == 0 ? null : Math.Round(_contrast.Value, 3);
        a.Saturation = _saturation.Value == 0 ? null : Math.Round(_saturation.Value, 3); a.Sharpen = _sharpen.Value == 0 ? null : Math.Round(_sharpen.Value, 3);
        bool empty = a.Brightness == null && a.Contrast == null && a.Saturation == null && a.Sharpen == null && a.Crop == null && a.Rotate == null && a.FlipX == null && a.FlipY == null;
        Commit(ConversionEdits.SetAdjustments(_docId, _layerId, empty ? null : a));
    }

    private void CommitCleanup()
    {
        var c = new CleanupDef { StrayPixels = _stray.IsChecked == true ? true : null, Smooth = _smooth.IsChecked == true ? true : null, Outline = _outline.SelectedIndex switch { 1 => "outer", 2 => "inner", _ => null } };
        Commit(ConversionEdits.SetCleanup(_docId, _layerId, c.StrayPixels == null && c.Smooth == null && c.Outline == null ? null : c));
    }

    private void EditMask(Action<RemovalMask> edit)
    {
        var m = _mask.Clone();
        try { edit(m); } catch (CommandException e) { _info.Text = e.Message; return; }
        Commit(new SetRemovalMaskCommand(_docId, _layerId, m));
    }

    private void OnSourceClick(int x, int y)
    {
        try
        {
            if (_src.Tool == ConvTool.Flood) EditMask(m => m.FloodSelect(_image, x, y, _tol.Value));
            else if (_src.Tool == ConvTool.ColorKey) { int o = (y * _image.W + x) * 4; EditMask(m => m.ColorKey(_image, new Rgb(_image.Rgba[o], _image.Rgba[o + 1], _image.Rgba[o + 2]), _tol.Value)); }
        }
        catch (CommandException e) { _info.Text = e.Message; }
    }

    private void OnCellClick(int x, int y, bool right)
    {
        if (right) Commit(ConversionEdits.ClearOverrides(_docId, _layerId, [(x, y)]));
        else Commit(ConversionEdits.OverrideCells(_docId, _layerId, [(x, y, _fixColor)]));
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { _src.FinishLasso(); e.Handled = true; return; }
        if (e.Key == Key.Escape) { _src.CancelLasso(); e.Handled = true; return; }
        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Control)) { _s.Undo(); Reload(false); e.Handled = true; return; }
        double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.1 : 1;
        (double dx, double dy)? d = e.Key switch { Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), Key.Down => (0, step), _ => null };
        if (d != null) { Commit(ConversionEdits.Nudge(_docId, _layerId, d.Value.dx, d.Value.dy)); e.Handled = true; }
    }
}

internal static class CtlExt { public static T With<T>(this T c, Action<T> a) { a(c); return c; } }

// =====================================================================================================================

/// <summary>The source image with free zoom and pan, the grid, the removed-background tint, and the tool interactions.</summary>
public sealed class SourceView : Control
{
    private WriteableBitmap? _bmp, _tint;
    private SourceImage? _img; private RemovalMask? _mask; private ConversionDef _def = new();
    private double _zoom = 1; private Point _pan;      // pan: screen position of the image's top-left
    private Point _dragStart; private GridDef? _dragOrigin; private bool _dragging, _panning; private Point _panStart, _panOrigin;
    private Point? _cropA, _cropB; private readonly List<Point> _lasso = []; private List<Point>? _stroke; private Point _hover;

    public ConvTool Tool { get; set; } = ConvTool.Grid;
    public double BrushRadius { get; set; } = 12;
    public event Action<GridDef>? GridChanging, GridCommitted;
    public event Action<(double, double, double, double)>? CropDone;
    public event Action<List<(double, double)>>? LassoDone;
    public event Action<int, int>? PointClicked;
    public event Action<List<Point>, bool>? BrushDone;

    public SourceView() { Focusable = true; ClipToBounds = true; }

    public void SetImage(SourceImage img, RemovalMask mask, ConversionDef def, bool fit)
    {
        bool newImage = !ReferenceEquals(_img, img), first = _img == null;
        _img = img; _mask = mask; _def = def;
        if (newImage || _bmp == null)
        {
            _bmp = new WriteableBitmap(new PixelSize(img.W, img.H), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using var fb = _bmp.Lock(); for (int y = 0; y < img.H; y++) Marshal.Copy(img.Rgba, y * img.W * 4, fb.Address + y * fb.RowBytes, img.W * 4);
        }
        var t = new byte[img.W * img.H * 4];
        bool any = false;
        for (int i = 0; i < mask.Removed.Length; i++) if (mask.Removed[i]) { t[i * 4] = 255; t[i * 4 + 1] = 30; t[i * 4 + 2] = 60; t[i * 4 + 3] = 130; any = true; }
        _tint = null;
        if (any)
        {
            _tint = new WriteableBitmap(new PixelSize(img.W, img.H), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using var fb = _tint.Lock(); for (int y = 0; y < img.H; y++) Marshal.Copy(t, y * img.W * 4, fb.Address + y * fb.RowBytes, img.W * 4);
        }
        if (fit || (newImage && first)) ResetView();
        InvalidateVisual();
    }

    private double BaseScale => _img == null ? 1 : Math.Max(0.0001, Math.Min(Bounds.Width / _img.W, Bounds.Height / _img.H));
    private double Scale => BaseScale * _zoom;
    public void ResetView()
    {
        if (_img == null) return; _zoom = 1;
        _pan = new Point((Bounds.Width - _img.W * Scale) / 2, (Bounds.Height - _img.H * Scale) / 2); InvalidateVisual();
    }
    private Point ToImage(Point p) => new((p.X - _pan.X) / Scale, (p.Y - _pan.Y) / Scale);
    private Point ToScreen(double x, double y) => new(_pan.X + x * Scale, _pan.Y + y * Scale);

    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); if (_zoom == 1) ResetView(); }

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(28, 28, 32)), new Rect(Bounds.Size));
        if (_img == null || _bmp == null) return;
        double s = Scale; var dest = new Rect(_pan.X, _pan.Y, _img.W * s, _img.H * s);
        // Changing RenderOptions on the control during Render invalidates it mid-draw (an exception); push them on the context instead.
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = s >= 3 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality }))
        {
            ctx.DrawImage(_bmp, new Rect(0, 0, _img.W, _img.H), dest);
            if (_tint != null) ctx.DrawImage(_tint, new Rect(0, 0, _img.W, _img.H), dest);
        }
        var g = _def.Grid; var pen = new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 220, 60)), 1);
        if ((g.Cols + g.Rows) * 2 < 2000)
        {
            for (int i = 0; i <= g.Cols; i++) { double x = _pan.X + (g.OriginX + i * g.CellW) * s; ctx.DrawLine(pen, new Point(x, _pan.Y + g.OriginY * s), new Point(x, _pan.Y + (g.OriginY + g.Rows * g.CellH) * s)); }
            for (int j = 0; j <= g.Rows; j++) { double y = _pan.Y + (g.OriginY + j * g.CellH) * s; ctx.DrawLine(pen, new Point(_pan.X + g.OriginX * s, y), new Point(_pan.X + (g.OriginX + g.Cols * g.CellW) * s, y)); }
        }
        if (_cropA != null && _cropB != null)
        {
            var r = new Rect(ToScreen(Math.Min(_cropA.Value.X, _cropB.Value.X), Math.Min(_cropA.Value.Y, _cropB.Value.Y)), ToScreen(Math.Max(_cropA.Value.X, _cropB.Value.X), Math.Max(_cropA.Value.Y, _cropB.Value.Y)));
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, 80, 200, 255)), new Pen(Brushes.DeepSkyBlue, 2, new DashStyle([4, 3], 0)), r);
        }
        if (_lasso.Count > 0)
        {
            var lp = new Pen(Brushes.OrangeRed, 2);
            for (int i = 0; i < _lasso.Count - 1; i++) ctx.DrawLine(lp, ToScreen(_lasso[i].X, _lasso[i].Y), ToScreen(_lasso[i + 1].X, _lasso[i + 1].Y));
            ctx.DrawLine(new Pen(Brushes.OrangeRed, 1, new DashStyle([3, 3], 0)), ToScreen(_lasso[^1].X, _lasso[^1].Y), ToScreen(_hover.X, _hover.Y));
        }
        if (_stroke != null) foreach (var p in _stroke) ctx.DrawEllipse(new SolidColorBrush(Tool == ConvTool.Erase ? Color.FromArgb(90, 255, 30, 60) : Color.FromArgb(90, 60, 255, 120)), null, ToScreen(p.X, p.Y), BrushRadius * s, BrushRadius * s);
        if (Tool is ConvTool.Erase or ConvTool.Restore) ctx.DrawEllipse(null, new Pen(Brushes.White, 1), ToScreen(_hover.X, _hover.Y), BrushRadius * s, BrushRadius * s);
    }

    // ---------- lasso ----------
    public void FinishLasso()
    {
        if (_lasso.Count >= 3) { var pts = _lasso.Select(p => (p.X, p.Y)).ToList(); _lasso.Clear(); LassoDone?.Invoke(pts); }
        InvalidateVisual();
    }
    public void CancelLasso() { _lasso.Clear(); _cropA = _cropB = null; InvalidateVisual(); }

    // ---------- pointer ----------
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); Focus();
        var props = e.GetCurrentPoint(this).Properties; var pos = e.GetPosition(this);
        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed) { _panning = true; _panStart = pos; _panOrigin = _pan; e.Pointer.Capture(this); return; }
        if (!props.IsLeftButtonPressed || _img == null) return;
        var ip = ToImage(pos);
        switch (Tool)
        {
            case ConvTool.Grid: _dragging = true; _dragStart = pos; _dragOrigin = Copy(_def.Grid); e.Pointer.Capture(this); break;
            case ConvTool.Crop: _cropA = new Point(Math.Clamp(ip.X, 0, _img.W), Math.Clamp(ip.Y, 0, _img.H)); _cropB = _cropA; e.Pointer.Capture(this); break;
            case ConvTool.Lasso:
                if (e.ClickCount >= 2) { FinishLasso(); break; }
                _lasso.Add(ip); InvalidateVisual(); break;
            case ConvTool.Flood or ConvTool.ColorKey:
                int x = (int)Math.Floor(ip.X), y = (int)Math.Floor(ip.Y);
                if (x >= 0 && y >= 0 && x < _img.W && y < _img.H) PointClicked?.Invoke(x, y);
                break;
            case ConvTool.Erase or ConvTool.Restore: _stroke = [ip]; e.Pointer.Capture(this); InvalidateVisual(); break;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); var pos = e.GetPosition(this); _hover = ToImage(pos);
        if (_panning) { _pan = new Point(_panOrigin.X + pos.X - _panStart.X, _panOrigin.Y + pos.Y - _panStart.Y); InvalidateVisual(); return; }
        if (_dragging && _dragOrigin != null)
        {
            var g = Copy(_dragOrigin); g.OriginX += (pos.X - _dragStart.X) / Scale; g.OriginY += (pos.Y - _dragStart.Y) / Scale;
            _def.Grid = g; InvalidateVisual(); GridChanging?.Invoke(g); return;
        }
        if (_cropA != null && _img != null) { _cropB = new Point(Math.Clamp(_hover.X, 0, _img.W), Math.Clamp(_hover.Y, 0, _img.H)); InvalidateVisual(); return; }
        if (_stroke != null) { if (Math.Abs(_hover.X - _stroke[^1].X) + Math.Abs(_hover.Y - _stroke[^1].Y) >= Math.Max(1, BrushRadius / 3)) _stroke.Add(_hover); InvalidateVisual(); return; }
        if (Tool is ConvTool.Erase or ConvTool.Restore or ConvTool.Lasso) InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); e.Pointer.Capture(null);
        if (_panning) { _panning = false; return; }
        if (_dragging) { _dragging = false; GridCommitted?.Invoke(Copy(_def.Grid)); return; }
        if (_cropA != null && _cropB != null)
        {
            double x0 = Math.Min(_cropA.Value.X, _cropB.Value.X), y0 = Math.Min(_cropA.Value.Y, _cropB.Value.Y), x1 = Math.Max(_cropA.Value.X, _cropB.Value.X), y1 = Math.Max(_cropA.Value.Y, _cropB.Value.Y);
            _cropA = _cropB = null; InvalidateVisual();
            if (x1 - x0 >= 2 && y1 - y0 >= 2) CropDone?.Invoke((x0, y0, x1 - x0, y1 - y0));
            return;
        }
        if (_stroke != null) { var pts = _stroke; _stroke = null; InvalidateVisual(); BrushDone?.Invoke(pts, Tool == ConvTool.Erase); }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); if (_img == null) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            var g = Copy(_def.Grid); double f = e.Delta.Y > 0 ? 1.02 : 1 / 1.02;
            double cx = g.OriginX + g.CellW * g.Cols / 2, cy = g.OriginY + g.CellH * g.Rows / 2;
            g.CellW *= f; g.CellH *= f; g.OriginX = cx - g.CellW * g.Cols / 2; g.OriginY = cy - g.CellH * g.Rows / 2;
            _def.Grid = g; InvalidateVisual(); GridChanging?.Invoke(g); GridCommitted?.Invoke(g); return;
        }
        // zoom the view about the cursor
        var pos = e.GetPosition(this); var before = ToImage(pos);
        _zoom = Math.Clamp(_zoom * (e.Delta.Y > 0 ? 1.18 : 1 / 1.18), 0.2, 60);
        _pan = new Point(pos.X - before.X * Scale, pos.Y - before.Y * Scale); InvalidateVisual();
    }

    private static GridDef Copy(GridDef g) => new() { OriginX = g.OriginX, OriginY = g.OriginY, CellW = g.CellW, CellH = g.CellH, Cols = g.Cols, Rows = g.Rows };
}

// =====================================================================================================================

/// <summary>The converted pixels, scaled to fit with whole-number zoom; click a pixel to fix it, right-click to undo a fix.</summary>
public sealed class ResultView : Control
{
    private WriteableBitmap? _bmp; private int _w, _h; private HashSet<(int, int)> _fixed = [];
    private Point _hover; public event Action<int, int, bool>? CellClicked;

    public ResultView() { ClipToBounds = true; }

    public void SetOutput(ConversionOutput o, Core.Themes.Theme theme, List<OverrideDef>? overrides)
    {
        _w = o.W; _h = o.H; var rgba = new byte[_w * _h * 4];
        for (int i = 0; i < _w * _h; i++) if (o.Colors[i] is { } id) { var c = theme.Resolve(id); rgba[i * 4] = c.R; rgba[i * 4 + 1] = c.G; rgba[i * 4 + 2] = c.B; rgba[i * 4 + 3] = 255; }
        _bmp = new WriteableBitmap(new PixelSize(_w, _h), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using (var fb = _bmp.Lock()) for (int y = 0; y < _h; y++) Marshal.Copy(rgba, y * _w * 4, fb.Address + y * fb.RowBytes, _w * 4);
        _fixed = (overrides ?? []).Select(x => (x.X, x.Y)).ToHashSet();
        InvalidateVisual();
    }

    private int Zoom => Math.Max(1, (int)Math.Min(Bounds.Width / Math.Max(1, _w), Bounds.Height / Math.Max(1, _h)));
    private Point Origin => new((Bounds.Width - _w * Zoom) / 2, (Bounds.Height - _h * Zoom) / 2);

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(20, 20, 24)), new Rect(Bounds.Size));
        if (_bmp == null) return;
        int z = Zoom; var o = Origin; var dest = new Rect(o.X, o.Y, _w * z, _h * z);
        var dark = new SolidColorBrush(Color.FromRgb(60, 60, 68)); var light = new SolidColorBrush(Color.FromRgb(78, 78, 86));
        ctx.FillRectangle(dark, dest);
        int cs = Math.Max(1, 8 / Math.Max(1, z / 2) + 0);
        for (int y = 0; y < _h; y += cs) for (int x = ((y / cs) % 2 == 0 ? 0 : cs); x < _w; x += cs * 2) ctx.FillRectangle(light, new Rect(o.X + x * z, o.Y + y * z, Math.Min(cs, _w - x) * z, Math.Min(cs, _h - y) * z));
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            ctx.DrawImage(_bmp, new Rect(0, 0, _w, _h), dest);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(150, 60, 220, 255)), 1);
        foreach (var (x, y) in _fixed) ctx.DrawRectangle(null, pen, new Rect(o.X + x * z + 0.5, o.Y + y * z + 0.5, z - 1, z - 1));
        int hx = (int)Math.Floor((_hover.X - o.X) / z), hy = (int)Math.Floor((_hover.Y - o.Y) / z);
        if (hx >= 0 && hy >= 0 && hx < _w && hy < _h) ctx.DrawRectangle(null, new Pen(Brushes.White, 2), new Rect(o.X + hx * z, o.Y + hy * z, z, z));
    }

    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); _hover = e.GetPosition(this); InvalidateVisual(); }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); var o = Origin; int z = Zoom; var p = e.GetPosition(this);
        int x = (int)Math.Floor((p.X - o.X) / z), y = (int)Math.Floor((p.Y - o.Y) / z);
        if (x < 0 || y < 0 || x >= _w || y >= _h) return;
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsLeftButtonPressed) CellClicked?.Invoke(x, y, false); else if (props.IsRightButtonPressed) CellClicked?.Invoke(x, y, true);
    }
}
