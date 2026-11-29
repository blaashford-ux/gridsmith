using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>Pencil, eraser, fill and pick, with the theme's colours, for a CanvasView. The painting itself goes through the canvas, so it is the same commands as the main pixel editor.</summary>
internal sealed class PaintPanel : UserControl
{
    private readonly TextBlock _label = new() { Margin = new Thickness(0, 4) };
    public PaintPanel(ProjectSession s, CanvasView canvas)
    {
        var sp = new StackPanel { Spacing = 4, Width = 230 };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (t, label) in new[] { (Tool.Pencil, "Pencil"), (Tool.Eraser, "Eraser"), (Tool.Fill, "Fill"), (Tool.Eyedropper, "Pick") })
        {
            var rb = new RadioButton { Content = label, GroupName = "paint" + GetHashCode(), IsChecked = t == Tool.Pencil, Margin = new Thickness(0, 0, 6, 0) };
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) { canvas.PickPointMode = false; canvas.Tool = t; } };
            row.Children.Add(rb);
        }
        var pp = new CheckBox { Content = "Pixel perfect", IsChecked = canvas.PixelPerfect }; pp.IsCheckedChanged += (_, _) => canvas.PixelPerfect = pp.IsChecked == true;
        var sw = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in s.Project.Theme.File.Colors)
        {
            var rgb = Rgb.FromHex(c.Hex);
            var b = new Button { Width = 20, Height = 20, Margin = new Thickness(1), Padding = new Thickness(0), Background = new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B)) };
            ToolTip.SetTip(b, $"{c.Id} {c.Hex}"); string id = c.Id;
            b.Click += (_, _) => { canvas.ColorId = id; Update(s, canvas); };
            sw.Children.Add(b);
        }
        canvas.ColorPicked += id => { if (id != null) { canvas.ColorId = id; Update(s, canvas); } };
        canvas.ColorId ??= s.Project.Theme.File.Colors.Count > 1 ? s.Project.Theme.File.Colors[1].Id : s.Project.Theme.File.Colors[0].Id;
        sp.Children.Add(new TextBlock { Text = "Paint", FontWeight = FontWeight.Bold }); sp.Children.Add(row); sp.Children.Add(pp); sp.Children.Add(_label);
        sp.Children.Add(new ScrollViewer { Content = sw, MaxHeight = 150 });
        Content = sp; Update(s, canvas);
    }
    private void Update(ProjectSession s, CanvasView c) => _label.Text = c.ColorId == null ? "(no colour)" : $"{c.ColorId}  {s.Project.Theme.Resolve(c.ColorId).ToHex()}";
}

/// <summary>A small grid of cells (a body, a rig's part map, a portrait) with hard pixel edges. It reports where the mouse goes down, drags and is released; the caller decides what that means.</summary>
internal sealed class PixelBoard : Control
{
    private int _zoom = 12; private Point _pan = new(10, 10); private bool _down; private int _button; private bool _panning; private Point _panStart, _panOrigin;
    public int W { get; set; } public int H { get; set; }
    /// <summary>The colour of each cell, or null for empty.</summary>
    public Func<int, int, Color?>? Cell { get; set; }
    /// <summary>A tint over a cell (part maps), or null.</summary>
    public Func<int, int, Color?>? Overlay { get; set; }
    public Func<IEnumerable<(int X, int Y, Color Color, string? Label)>>? Marks { get; set; }
    public bool Grid { get; set; } = true;
    public event Action<int, int, int>? Down;     // x, y, button (0 left, 1 right)
    public event Action<int, int>? Drag;
    public event Action? Up;
    public event Action<int, int>? Hover;
    public PixelBoard() { ClipToBounds = true; Focusable = true; }

    public void Fit() { if (Bounds.Width < 20 || W == 0) return; _zoom = Math.Clamp((int)Math.Min((Bounds.Width - 20) / W, (Bounds.Height - 20) / H), 2, 48); _pan = new Point((Bounds.Width - W * _zoom) / 2, Math.Max(6, (Bounds.Height - H * _zoom) / 2)); InvalidateVisual(); }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Fit(); }

    private (int X, int Y) At(Point p) => ((int)Math.Floor((p.X - _pan.X) / _zoom), (int)Math.Floor((p.Y - _pan.Y) / _zoom));

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(30, 30, 34)), new Rect(Bounds.Size));
        if (W == 0 || Cell == null) return;
        var back = new SolidColorBrush(Color.FromRgb(104, 132, 108)); ctx.FillRectangle(back, new Rect(_pan.X, _pan.Y, W * _zoom, H * _zoom));
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            var r = new Rect(_pan.X + x * _zoom, _pan.Y + y * _zoom, _zoom, _zoom);
            if (Cell(x, y) is { } c) ctx.FillRectangle(new SolidColorBrush(c), r);
            if (Overlay?.Invoke(x, y) is { } o) ctx.FillRectangle(new SolidColorBrush(o), r);
        }
        if (Grid && _zoom >= 6)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)), 1);
            for (int x = 0; x <= W; x++) ctx.DrawLine(pen, new Point(_pan.X + x * _zoom, _pan.Y), new Point(_pan.X + x * _zoom, _pan.Y + H * _zoom));
            for (int y = 0; y <= H; y++) ctx.DrawLine(pen, new Point(_pan.X, _pan.Y + y * _zoom), new Point(_pan.X + W * _zoom, _pan.Y + y * _zoom));
        }
        if (Marks != null)
            foreach (var (mx, my, mc, label) in Marks())
            {
                double cx = _pan.X + (mx + 0.5) * _zoom, cy = _pan.Y + (my + 0.5) * _zoom, rr = Math.Max(5, _zoom * 0.75); var pen = new Pen(new SolidColorBrush(mc), 2);
                ctx.DrawLine(pen, new Point(cx - rr, cy), new Point(cx + rr, cy)); ctx.DrawLine(pen, new Point(cx, cy - rr), new Point(cx, cy + rr));
                if (label != null) ctx.DrawText(new FormattedText(label, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, new SolidColorBrush(mc)), new Point(cx + rr, cy - rr));
            }
        ctx.DrawRectangle(null, new Pen(Brushes.Gray, 1), new Rect(_pan.X, _pan.Y, W * _zoom, H * _zoom));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); var pr = e.GetCurrentPoint(this).Properties; var pos = e.GetPosition(this);
        if (pr.IsMiddleButtonPressed) { _panning = true; _panStart = pos; _panOrigin = _pan; e.Pointer.Capture(this); return; }
        var (x, y) = At(pos); if (x < 0 || y < 0 || x >= W || y >= H) return;
        _down = true; _button = pr.IsRightButtonPressed ? 1 : 0; e.Pointer.Capture(this); Down?.Invoke(x, y, _button);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); var pos = e.GetPosition(this);
        if (_panning) { _pan = new Point(_panOrigin.X + pos.X - _panStart.X, _panOrigin.Y + pos.Y - _panStart.Y); InvalidateVisual(); return; }
        var (x, y) = At(pos); if (x >= 0 && y >= 0 && x < W && y < H) { Hover?.Invoke(x, y); if (_down) Drag?.Invoke(x, y); }
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); e.Pointer.Capture(null);
        if (_panning) { _panning = false; return; }
        if (_down) { _down = false; Up?.Invoke(); }
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); var pos = e.GetPosition(this); int old = _zoom; int nz = Math.Clamp(old + (e.Delta.Y > 0 ? 1 : -1), 2, 48); if (nz == old) return;
        double px = (pos.X - _pan.X) / old, py = (pos.Y - _pan.Y) / old; _zoom = nz; _pan = new Point(pos.X - px * nz, pos.Y - py * nz); InvalidateVisual();
    }
}

/// <summary>A picture of colour ids shown enlarged, for previews inside editors.</summary>
internal static class ImgView
{
    public static Image Of(Project p, IReadOnlyList<(string Label, Img Image)> items, int scale, int columns)
    {
        var img = new Image { Source = new Bitmap(new MemoryStream(AssetPreviews.SheetPng(p, items, scale, columns))), Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
        RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.None); return img;
    }
    /// <summary>The same picture, shrunk (never enlarged) to fit the space it has, with hard pixel edges.</summary>
    public static Control Fit(Project p, IReadOnlyList<(string Label, Img Image)> items, int scale, int columns)
    {
        var img = Of(p, items, scale, columns); return new Viewbox { Child = img, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
    }
    public static Color Of(Project p, string? colorId) { var c = p.Theme.Resolve(colorId ?? p.Theme.File.Colors[0].Id); return Color.FromRgb(c.R, c.G, c.B); }
}

/// <summary>Base for the character-family windows: bus subscription with coalescing, the project, a message line, and a way to run a command and show its error.</summary>
internal abstract class StudioView : UserControl
{
    protected readonly ProjectSession S; protected Project P => S.Project;
    protected readonly TextBlock Msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly DispatcherTimer _later = new() { Interval = TimeSpan.FromMilliseconds(120) };
    /// <summary>Open a document in the main pixel editor (for touching up animation frames).</summary>
    public Action<AssetRef>? OpenAsset { get; set; }
    protected bool Building;

    protected StudioView(ProjectSession s)
    {
        S = s;
        _later.Tick += (_, _) => { _later.Stop(); try { Refresh(); } catch (CommandException e) { Msg.Text = e.Message; } };
        void OnChanged(CommandEvent _) => Dispatcher.UIThread.Post(() => { _later.Stop(); _later.Start(); });
        S.Bus.Changed += OnChanged;
        DetachedFromVisualTree += (_, _) => { S.Bus.Changed -= OnChanged; _later.Stop(); OnClosed(); };
    }

    /// <summary>Called when the project changed (a command ran, from here or from Claude): redraw from the project.</summary>
    protected abstract void Refresh();
    protected virtual void OnClosed() { }

    protected bool Run(Command c, string? ok = null)
    {
        try { S.Execute(c); Msg.Text = ok ?? ""; return true; }
        catch (CommandException e) { Msg.Text = e.Message; return false; }
        catch (Core.Formats.FormatException2 e) { Msg.Text = e.Message; return false; }
    }

    protected static TextBlock H(string t) => EditorKit.Heading(t);
    /// <summary>Button text from an id: a TextBlock, because a plain string treats an underscore as a keyboard mnemonic and drops it.</summary>
    protected static TextBlock Lbl(string t) => new() { Text = t };
    protected static Button Btn(string text, Action a, string? tip = null) { var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6) }; b.Click += (_, _) => a(); if (tip != null) ToolTip.SetTip(b, tip); return b; }
    protected static ScrollViewer Side(Control c, int width = 320) => new() { Content = c, Width = width + 20 };
    protected static StackPanel Panel(int width = 320) => new() { Margin = new Thickness(12), Spacing = 6, Width = width };
    protected Window? Owner => TopLevel.GetTopLevel(this) as Window;
}
