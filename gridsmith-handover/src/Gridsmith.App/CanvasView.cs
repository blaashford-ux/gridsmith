using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using System.Runtime.InteropServices;

namespace Gridsmith.App;

public enum Tool { Pencil, Eraser, Fill, Eyedropper }

/// <summary>
/// Shows one document frame and turns mouse strokes into commands. It never edits pixels itself:
/// everything goes through the command bus.
/// </summary>
public sealed class CanvasView : Control
{
    private WriteableBitmap? _bmp;
    private int _zoom = 12;
    private Point _pan = new(20, 20);
    private List<Pt>? _stroke;
    private Point _panStart; private Point _panOrigin; private bool _panning;

    public ProjectSession? Session { get; set; }
    public string? DocumentId { get; set; }
    public string? LayerId { get; set; }
    public int Frame { get; set; }
    public Tool Tool { get; set; } = Tool.Pencil;
    public string? ColorId { get; set; }
    public bool PixelPerfect { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    /// <summary>While set in the future, a coloured frame marks what Claude just changed.</summary>
    public DateTime FlashUntil { get; set; }
    /// <summary>A picture drawn faintly under the document (the ghost body a piece is drawn on): RGBA, its size and where its top-left sits in document pixels.</summary>
    public Func<(byte[] Rgba, int W, int H, int Ox, int Oy)?>? Underlay { get; set; }
    /// <summary>Points drawn on top as small crosses (document pixel, colour): anchors, grips.</summary>
    public Func<IEnumerable<(int X, int Y, Color Color)>>? Marks { get; set; }
    /// <summary>While set, a click calls PointPicked with the pixel instead of painting. Used to place anchors by clicking.</summary>
    public bool PickPointMode { get; set; }
    public event Action<int, int>? PointPicked;
    public event Action<string?>? ColorPicked;
    public event Action<int, int>? Hover;
    public event Action<string>? Error;

    public int Zoom
    {
        get => _zoom;
        set { _zoom = Math.Clamp(value, 1, 64); InvalidateVisual(); }
    }

    public CanvasView() { ClipToBounds = true; Focusable = true; RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None); }

    public void Refresh() => InvalidateVisual();

    private Document? Doc => Session != null && DocumentId != null && Session.Project.Documents.TryGetValue(DocumentId, out var d) ? d : null;

    private Pt? ToPixel(Point p)
    {
        var d = Doc; if (d == null) return null;
        int x = (int)Math.Floor((p.X - _pan.X) / _zoom), y = (int)Math.Floor((p.Y - _pan.Y) / _zoom);
        return new Pt(x, y);
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(new SolidColorBrush(Color.FromRgb(30, 30, 34)), new Rect(Bounds.Size));
        var d = Doc; if (d == null || Session == null) return;
        int w = d.Width, h = d.Height;
        var rect = new Rect(_pan.X, _pan.Y, w * _zoom, h * _zoom);

        // light and dark checkerboard, one square per pixel group
        var light = new SolidColorBrush(Color.FromRgb(70, 70, 76)); var dark = new SolidColorBrush(Color.FromRgb(56, 56, 62));
        ctx.FillRectangle(dark, rect);
        int cs = Math.Max(1, 8 / Math.Max(1, _zoom / 2));
        for (int y = 0; y < h; y += cs) for (int x = ((y / cs) % 2 == 0 ? 0 : cs); x < w; x += cs * 2)
            ctx.FillRectangle(light, new Rect(_pan.X + x * _zoom, _pan.Y + y * _zoom, Math.Min(cs, w - x) * _zoom, Math.Min(cs, h - y) * _zoom));

        if (Underlay?.Invoke() is { } ul)
        {
            var ghost = new WriteableBitmap(new PixelSize(ul.W, ul.H), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using (var gb = ghost.Lock()) for (int y = 0; y < ul.H; y++) Marshal.Copy(ul.Rgba, y * ul.W * 4, gb.Address + y * gb.RowBytes, ul.W * 4);
            using (ctx.PushOpacity(0.4)) ctx.DrawImage(ghost, new Rect(0, 0, ul.W, ul.H), new Rect(_pan.X + ul.Ox * _zoom, _pan.Y + ul.Oy * _zoom, ul.W * _zoom, ul.H * _zoom));
        }
        var rgba = Compositor.Render(d, Math.Clamp(Frame, 0, d.FrameCount - 1), Session.Project.Theme, null, Session.Project);
        if (_bmp == null || _bmp.PixelSize.Width != w || _bmp.PixelSize.Height != h)
            _bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using (var fb = _bmp.Lock())
            for (int y = 0; y < h; y++) Marshal.Copy(rgba, y * w * 4, fb.Address + y * fb.RowBytes, w * 4);
        ctx.DrawImage(_bmp, new Rect(0, 0, w, h), rect);

        // stroke preview
        if (_stroke != null && ColorId != null)
        {
            var pts = Tool == Tool.Pencil && PixelPerfect ? Raster.PixelPerfect(_stroke) : _stroke;
            var c = Tool == Tool.Eraser ? Color.FromRgb(255, 255, 255) : ThemeColor(ColorId);
            var br = new SolidColorBrush(c, Tool == Tool.Eraser ? 0.35 : 1);
            foreach (var p in pts) ctx.FillRectangle(br, new Rect(_pan.X + p.X * _zoom, _pan.Y + p.Y * _zoom, _zoom, _zoom));
        }

        if (ShowGrid && _zoom >= 6)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
            for (int x = 0; x <= w; x++) ctx.DrawLine(pen, new Point(_pan.X + x * _zoom, _pan.Y), new Point(_pan.X + x * _zoom, _pan.Y + h * _zoom));
            for (int y = 0; y <= h; y++) ctx.DrawLine(pen, new Point(_pan.X, _pan.Y + y * _zoom), new Point(_pan.X + w * _zoom, _pan.Y + y * _zoom));
        }
        if (Marks != null)
            foreach (var (mx, my, mc) in Marks())
            {
                double cx = _pan.X + (mx + 0.5) * _zoom, cy = _pan.Y + (my + 0.5) * _zoom, r = Math.Max(4, _zoom * 0.7); var pen = new Pen(new SolidColorBrush(mc), 2);
                ctx.DrawLine(pen, new Point(cx - r, cy), new Point(cx + r, cy)); ctx.DrawLine(pen, new Point(cx, cy - r), new Point(cx, cy + r));
            }
        ctx.DrawRectangle(null, new Pen(DateTime.UtcNow < FlashUntil ? Brushes.Orange : Brushes.Gray, DateTime.UtcNow < FlashUntil ? 3 : 1), rect);
    }

    private Color ThemeColor(string id)
    {
        var c = Session!.Project.Theme.Resolve(id);
        return Color.FromRgb(c.R, c.G, c.B);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var props = e.GetCurrentPoint(this).Properties;
        var pos = e.GetPosition(this);
        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed) { _panning = true; _panStart = pos; _panOrigin = _pan; e.Pointer.Capture(this); return; }
        if (PickPointMode && props.IsLeftButtonPressed && Doc != null) { var pp = ToPixel(pos)!.Value; PointPicked?.Invoke(pp.X, pp.Y); return; }
        if (!props.IsLeftButtonPressed || Doc == null || LayerId == null) return;
        var px = ToPixel(pos)!.Value;
        var d = Doc;
        bool inside = px.X >= 0 && px.Y >= 0 && px.X < d.Width && px.Y < d.Height;
        if (!inside) return;
        switch (Tool)
        {
            case Tool.Pencil:
            case Tool.Eraser:
                _stroke = [px]; e.Pointer.Capture(this); InvalidateVisual(); break;
            case Tool.Fill:
                Run(new FillCommand(d.Id, LayerId, Frame, px.X, px.Y, ColorId)); break;
            case Tool.Eyedropper:
                var cel = d.GetCel(LayerId, Frame);
                int v = cel?.Pixels[px.Y * d.Width + px.X] ?? 0;
                ColorPicked?.Invoke(v == 0 ? null : d.Def.Palette[v - 1]); break;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        if (_panning) { _pan = new Point(_panOrigin.X + pos.X - _panStart.X, _panOrigin.Y + pos.Y - _panStart.Y); InvalidateVisual(); return; }
        var px = ToPixel(pos);
        var d = Doc;
        if (px != null && d != null) Hover?.Invoke(px.Value.X, px.Value.Y);
        if (_stroke != null && px != null && d != null)
        {
            var p = new Pt(Math.Clamp(px.Value.X, 0, d.Width - 1), Math.Clamp(px.Value.Y, 0, d.Height - 1));
            var last = _stroke[^1];
            if (p != last) { _stroke.AddRange(Raster.Line(last.X, last.Y, p.X, p.Y).Skip(1)); InvalidateVisual(); }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        if (_panning) { _panning = false; return; }
        if (_stroke == null || Doc == null || LayerId == null) { _stroke = null; return; }
        var pts = Tool == Tool.Pencil && PixelPerfect ? Raster.PixelPerfect(_stroke) : _stroke;
        _stroke = null;
        Run(new PaintCommand(Doc.Id, LayerId, Frame, pts, Tool == Tool.Eraser ? null : ColorId, Tool == Tool.Eraser ? "Erase" : "Pencil"));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var pos = e.GetPosition(this);
        int old = _zoom;
        int nz = Math.Clamp(old + (e.Delta.Y > 0 ? Math.Max(1, old / 6) : -Math.Max(1, old / 6)), 1, 64);
        if (nz == old) return;
        // keep the pixel under the cursor fixed
        double px = (pos.X - _pan.X) / old, py = (pos.Y - _pan.Y) / old;
        _zoom = nz; _pan = new Point(pos.X - px * nz, pos.Y - py * nz);
        InvalidateVisual();
    }

    private void Run(Command c)
    {
        try { Session!.Execute(c); }
        catch (CommandException ex) { Error?.Invoke(ex.Message); }
        InvalidateVisual();
    }

    public void FitToView()
    {
        var d = Doc; if (d == null || Bounds.Width < 10) return;
        _zoom = Math.Clamp((int)Math.Min((Bounds.Width - 40) / d.Width, (Bounds.Height - 40) / d.Height), 1, 64);
        _pan = new Point((Bounds.Width - d.Width * _zoom) / 2, (Bounds.Height - d.Height * _zoom) / 2);
        InvalidateVisual();
    }
}
