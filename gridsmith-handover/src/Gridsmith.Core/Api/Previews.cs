using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using SkiaSharp;
namespace Gridsmith.Core.Api;

/// <summary>Upscaled PNG previews for Claude: nearest-neighbour, capped in size, with optional coordinate labels.</summary>
public static class Previews
{
    public const int MaxSide = 1024;

    public static byte[] Rgba(Project p, Document d, int frame, IReadOnlyCollection<string>? layers = null) =>
        Compositor.Render(d, frame, p.Theme, layers, p);

    /// <summary>Picks the integer scale: the requested one capped so the longest side stays within MaxSide, or the largest that fits.</summary>
    public static int ChooseScale(int w, int h, int? requested)
    {
        int cap = Math.Max(1, MaxSide / Math.Max(w, h));
        int s = requested ?? Math.Max(1, Math.Min(cap, 16));
        return Math.Clamp(s, 1, cap);
    }

    public static byte[] Render(byte[] rgba, int w, int h, (int X, int Y, int W, int H)? crop, int scale, bool labels)
    {
        var (cx, cy, cw, ch) = crop ?? (0, 0, w, h);
        int margin = labels ? 28 : 0;
        int pw = cw * scale, ph = ch * scale;
        using var surface = SKSurface.Create(new SKImageInfo(pw + margin, ph + margin, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(40, 40, 46));
        // checkerboard behind transparency
        using (var light = new SKPaint { Color = new SKColor(78, 78, 86) })
        using (var dark = new SKPaint { Color = new SKColor(60, 60, 68) })
        {
            int cs = Math.Max(1, scale >= 8 ? scale : 8);
            for (int y = 0; y < ph; y += cs) for (int x = 0; x < pw; x += cs)
                canvas.DrawRect(margin + x, margin + y, Math.Min(cs, pw - x), Math.Min(cs, ph - y), ((x / cs + y / cs) % 2 == 0) ? dark : light);
        }
        var scaled = new byte[pw * ph * 4];
        for (int y = 0; y < ph; y++)
            for (int x = 0; x < pw; x++)
            {
                int sx = cx + x / scale, sy = cy + y / scale; int o = (y * pw + x) * 4;
                if (sx < 0 || sy < 0 || sx >= w || sy >= h) continue;
                Buffer.BlockCopy(rgba, (sy * w + sx) * 4, scaled, o, 4);
            }
        using (var bmp = new SKBitmap(new SKImageInfo(pw, ph, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
        {
            System.Runtime.InteropServices.Marshal.Copy(scaled, 0, bmp.GetPixels(), scaled.Length);
            using var img = SKImage.FromBitmap(bmp);
            canvas.DrawImage(img, margin, margin);
        }
        if (labels)
        {
            using var font = new SKFont(SKTypeface.Default, 11);
            using var text = new SKPaint { Color = new SKColor(230, 230, 235), IsAntialias = true };
            using var tick = new SKPaint { Color = new SKColor(255, 255, 255, 70), StrokeWidth = 1 };
            int step = 1; while (step * scale < 26) step = step < 5 ? (step == 1 ? 2 : 5) : step * 2 == 10 ? 10 : step * 2;
            for (int x = 0; x < cw; x += step)
            {
                float px = margin + x * scale + scale / 2f;
                canvas.DrawText((cx + x).ToString(), px - 5, margin - 8, SKTextAlign.Left, font, text);
                canvas.DrawLine(margin + x * scale, margin - 4, margin + x * scale, margin + ph, tick);
            }
            for (int y = 0; y < ch; y += step)
            {
                float py = margin + y * scale + scale / 2f + 4;
                canvas.DrawText((cy + y).ToString(), 2, py, SKTextAlign.Left, font, text);
                canvas.DrawLine(margin - 4, margin + y * scale, margin + pw, margin + y * scale, tick);
            }
        }
        using var snap = surface.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Several documents on one sheet, each at the same scale, captioned.</summary>
    public static byte[] ContactSheet(Project p, IReadOnlyList<Document> docs, int columns)
    {
        int cell = 160, cap = 16, pad = 8;
        columns = Math.Clamp(columns, 1, Math.Max(1, docs.Count));
        int rows = (docs.Count + columns - 1) / columns;
        using var surface = SKSurface.Create(new SKImageInfo(columns * (cell + pad) + pad, rows * (cell + cap + pad) + pad));
        var c = surface.Canvas; c.Clear(new SKColor(40, 40, 46));
        using var font = new SKFont(SKTypeface.Default, 11); using var tp = new SKPaint { Color = new SKColor(230, 230, 235), IsAntialias = true };
        using var bg = new SKPaint { Color = new SKColor(64, 64, 72) };
        for (int i = 0; i < docs.Count; i++)
        {
            var d = docs[i]; int gx = pad + (i % columns) * (cell + pad), gy = pad + (i / columns) * (cell + cap + pad);
            c.DrawRect(gx, gy + cap, cell, cell, bg);
            c.DrawText($"{d.Id} {d.Width}x{d.Height}", gx, gy + 12, SKTextAlign.Left, font, tp);
            int s = Math.Max(1, Math.Min(cell / d.Width, cell / d.Height));
            var rgba = Rgba(p, d, 0); var png = Render(rgba, d.Width, d.Height, null, s, false);
            using var img = SKImage.FromEncodedData(png);
            c.DrawImage(img, gx + (cell - d.Width * s) / 2, gy + cap + (cell - d.Height * s) / 2);
        }
        using var snap = surface.Snapshot(); using var data = snap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Joins PNGs left to right with a gap.</summary>
    public static byte[] SideBySide(params byte[][] pngs)
    {
        var imgs = pngs.Select(b => SKImage.FromEncodedData(b)).ToList();
        int w = imgs.Sum(i => i.Width) + 8 * (imgs.Count - 1), h = imgs.Max(i => i.Height);
        using var surface = SKSurface.Create(new SKImageInfo(w, h)); surface.Canvas.Clear(new SKColor(40, 40, 46));
        int x = 0; foreach (var i in imgs) { surface.Canvas.DrawImage(i, x, 0); x += i.Width + 8; i.Dispose(); }
        using var snap = surface.Snapshot(); using var data = snap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
