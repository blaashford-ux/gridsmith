using Gridsmith.Core.Formats;
using Gridsmith.Core.Util;
using SkiaSharp;
namespace Gridsmith.Core.Conversion;

/// <summary>RGBA pixels of a source image plus cached linear-light values for fast averaging. Never written back to disk.</summary>
public sealed class SourceImage
{
    public int W { get; }
    public int H { get; }
    public byte[] Rgba { get; }
    private ushort[]? _lin; // 3 per pixel, 0..65535
    private int _opaque = -1;
    /// <summary>True when every pixel has alpha 255, which lets averaging skip the alpha weights.</summary>
    public bool AllOpaque
    {
        get
        {
            if (_opaque < 0) { bool ok = true; for (int i = 3; i < Rgba.Length; i += 4) if (Rgba[i] != 255) { ok = false; break; } _opaque = ok ? 1 : 0; }
            return _opaque == 1;
        }
    }

    public SourceImage(int w, int h, byte[] rgba)
    {
        if (rgba.Length != w * h * 4) throw new ArgumentException("pixel buffer size does not match w*h*4");
        W = w; H = h; Rgba = rgba;
    }

    /// <summary>Decodes PNG, JPEG, WebP, BMP or GIF. Colour is straight (non-premultiplied) RGBA.</summary>
    public static SourceImage Decode(byte[] bytes)
    {
        SKBitmap? bmp;
        try { bmp = SKBitmap.Decode(bytes); } catch (ArgumentException) { bmp = null; }
        if (bmp == null) throw new CommandException("image: could not be decoded. Supported formats: PNG, JPEG, WebP, BMP, GIF.");
        using var _ = bmp;
        using var conv = new SKBitmap(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        if (!bmp.CopyTo(conv, SKColorType.Rgba8888)) throw new CommandException("image: could not be converted to RGBA.");
        var raw = conv.Bytes;
        return new SourceImage(bmp.Width, bmp.Height, raw);
    }

    public ushort[] Linear
    {
        get
        {
            if (_lin != null) return _lin;
            var lut = new ushort[256];
            for (int i = 0; i < 256; i++) lut[i] = (ushort)Math.Floor(ColorMath.Decode((byte)i) * 65535.0 + 0.5);
            var l = new ushort[W * H * 3];
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int p = y * W + x;
                    l[p * 3] = lut[Rgba[p * 4]]; l[p * 3 + 1] = lut[Rgba[p * 4 + 1]]; l[p * 3 + 2] = lut[Rgba[p * 4 + 2]];
                }
            });
            return _lin = l;
        }
    }

    // ---------- adjustments (applied to a copy) ----------

    public SourceImage Adjusted(AdjustDef? a)
    {
        if (a == null) return this;
        var img = this;
        if (a.Crop is { Length: 4 }) img = img.Crop(a.Crop[0], a.Crop[1], a.Crop[2], a.Crop[3]);
        if (a.Rotate is { } deg && Math.Abs(deg) > 1e-9) img = img.Rotate(deg);
        if (a.FlipX == true) img = img.Flip(true);
        if (a.FlipY == true) img = img.Flip(false);
        if (a.Brightness is { } || a.Contrast is { } || a.Saturation is { }) img = img.Tone(a.Brightness ?? 0, a.Contrast ?? 0, a.Saturation ?? 0);
        if (a.Sharpen is { } s && s > 0) img = img.Sharpen(s);
        return img;
    }

    /// <summary>Crop to [x, y, w, h]; parts outside the image become transparent.</summary>
    public SourceImage Crop(int x, int y, int w, int h)
    {
        if (w < 1 || h < 1) throw new CommandException($"adjust.crop: width and height must be at least 1 (got {w}x{h}).");
        var o = new byte[w * h * 4];
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                int sx = x + i, sy = y + j;
                if (sx < 0 || sy < 0 || sx >= W || sy >= H) continue;
                Buffer.BlockCopy(Rgba, (sy * W + sx) * 4, o, (j * w + i) * 4, 4);
            }
        return new SourceImage(w, h, o);
    }

    public SourceImage Flip(bool horizontal)
    {
        var o = new byte[Rgba.Length];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int sx = horizontal ? W - 1 - x : x, sy = horizontal ? y : H - 1 - y;
                Buffer.BlockCopy(Rgba, (sy * W + sx) * 4, o, (y * W + x) * 4, 4);
            }
        return new SourceImage(W, H, o);
    }

    /// <summary>Rotate clockwise by degrees about the centre. The canvas grows to hold the result; new area is transparent. Bilinear, premultiplied.</summary>
    public SourceImage Rotate(double degrees)
    {
        double rad = degrees * Math.PI / 180.0, cos = Math.Cos(rad), sin = Math.Sin(rad);
        int nw = (int)Math.Ceiling(Math.Abs(W * cos) + Math.Abs(H * sin)), nh = (int)Math.Ceiling(Math.Abs(W * sin) + Math.Abs(H * cos));
        double cx = W / 2.0, cy = H / 2.0, ncx = nw / 2.0, ncy = nh / 2.0;
        var o = new byte[nw * nh * 4];
        for (int y = 0; y < nh; y++)
            for (int x = 0; x < nw; x++)
            {
                double dx = x + 0.5 - ncx, dy = y + 0.5 - ncy;
                double sx = cos * dx + sin * dy + cx - 0.5, sy = -sin * dx + cos * dy + cy - 0.5;
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy); double fx = sx - x0, fy = sy - y0;
                double a = 0, r = 0, g = 0, b = 0;
                for (int j = 0; j < 2; j++)
                    for (int i = 0; i < 2; i++)
                    {
                        int px = x0 + i, py = y0 + j;
                        if (px < 0 || py < 0 || px >= W || py >= H) continue;
                        double wgt = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy);
                        int p = (py * W + px) * 4; double pa = Rgba[p + 3] / 255.0 * wgt;
                        a += pa; r += Rgba[p] * pa; g += Rgba[p + 1] * pa; b += Rgba[p + 2] * pa;
                    }
                int q = (y * nw + x) * 4;
                if (a > 1e-9) { o[q] = ColorMath.RoundHalfUp(r / a); o[q + 1] = ColorMath.RoundHalfUp(g / a); o[q + 2] = ColorMath.RoundHalfUp(b / a); o[q + 3] = ColorMath.RoundHalfUp(a * 255.0); }
            }
        return new SourceImage(nw, nh, o);
    }

    /// <summary>brightness -1..1 (added), contrast -1..1 (scale about mid-grey), saturation -1..1 (blend with grey).</summary>
    public SourceImage Tone(double brightness, double contrast, double saturation)
    {
        var o = (byte[])Rgba.Clone();
        double cf = 1 + contrast;
        for (int i = 0; i < W * H; i++)
        {
            double r = o[i * 4] / 255.0, g = o[i * 4 + 1] / 255.0, b = o[i * 4 + 2] / 255.0;
            double grey = 0.299 * r + 0.587 * g + 0.114 * b;
            r = grey + (r - grey) * (1 + saturation); g = grey + (g - grey) * (1 + saturation); b = grey + (b - grey) * (1 + saturation);
            r = (r - 0.5) * cf + 0.5 + brightness; g = (g - 0.5) * cf + 0.5 + brightness; b = (b - 0.5) * cf + 0.5 + brightness;
            o[i * 4] = ColorMath.RoundHalfUp(r * 255); o[i * 4 + 1] = ColorMath.RoundHalfUp(g * 255); o[i * 4 + 2] = ColorMath.RoundHalfUp(b * 255);
        }
        return new SourceImage(W, H, o);
    }

    /// <summary>Unsharp mask with a 3x3 box blur. Amount 0..2.</summary>
    public SourceImage Sharpen(double amount)
    {
        var o = (byte[])Rgba.Clone();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                for (int c = 0; c < 3; c++)
                {
                    double sum = 0; int n = 0;
                    for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                    { int px = x + i, py = y + j; if (px < 0 || py < 0 || px >= W || py >= H) continue; sum += Rgba[(py * W + px) * 4 + c]; n++; }
                    double v = Rgba[(y * W + x) * 4 + c], blur = sum / n;
                    o[(y * W + x) * 4 + c] = ColorMath.RoundHalfUp(v + amount * (v - blur));
                }
        return new SourceImage(W, H, o);
    }

    /// <summary>Returns a copy with alpha 0 wherever the mask (same size) is removed (mask alpha 0).</summary>
    public SourceImage WithRemovalMask(byte[] maskRgba, int mw, int mh)
    {
        if (mw != W || mh != H) throw new CommandException($"removalMask: mask is {mw}x{mh} but the adjusted image is {W}x{H}.");
        var o = (byte[])Rgba.Clone();
        for (int i = 0; i < W * H; i++) if (maskRgba[i * 4 + 3] == 0) o[i * 4 + 3] = 0;
        return new SourceImage(W, H, o);
    }
}
