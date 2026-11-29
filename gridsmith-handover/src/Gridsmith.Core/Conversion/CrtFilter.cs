namespace Gridsmith.Core.Conversion;

/// <summary>A CRT preview: the picture enlarged by a whole number with scanlines, a phosphor mask and a little bloom. It is only for looking at; exports never use it. Integer maths, so the result is the same everywhere.</summary>
public static class CrtFilter
{
    public static (byte[] Rgba, int W, int H) Apply(byte[] rgba, int w, int h, int scale)
    {
        if (scale < 2 || scale > 16) throw new Util.CommandException($"scale: {scale} must be 2 to 16 for a CRT preview.");
        int ow = w * scale, oh = h * scale; var o = new byte[ow * oh * 4];
        for (int y = 0; y < oh; y++)
        {
            int sy = y / scale, fy = y % scale; int d = Math.Abs(2 * fy - (scale - 1)); int scan = 100 - d * 38 / (scale - 1); // 100 in the middle of a line, 62 between lines
            for (int x = 0; x < ow; x++)
            {
                int si = (sy * w + x / scale) * 4, oi = (y * ow + x) * 4; int a = rgba[si + 3];
                int r = rgba[si] * a / 255, g = rgba[si + 1] * a / 255, b = rgba[si + 2] * a / 255; // transparent shows the black screen
                int ph = x % 3; int gr = ph == 0 ? 100 : 78, gg = ph == 1 ? 100 : 78, gb = ph == 2 ? 100 : 78;
                o[oi] = (byte)(r * scan * gr / 10000); o[oi + 1] = (byte)(g * scan * gg / 10000); o[oi + 2] = (byte)(b * scan * gb / 10000); o[oi + 3] = 255;
            }
        }
        // bloom: a box blur of the picture, added at 18%, so bright pixels glow into their neighbours
        int rad = Math.Max(1, scale / 2); var tmp = new int[ow * oh * 3]; var blur = new int[ow * oh * 3];
        for (int y = 0; y < oh; y++) for (int c = 0; c < 3; c++)
        {
            int sum = 0, n = 0; for (int x = -rad; x <= rad; x++) if (x >= 0 && x < ow) { sum += o[(y * ow + x) * 4 + c]; n++; }
            for (int x = 0; x < ow; x++)
            {
                tmp[(y * ow + x) * 3 + c] = sum / n;
                int add = x + rad + 1, rem = x - rad; if (add < ow) { sum += o[(y * ow + add) * 4 + c]; n++; } if (rem >= 0) { sum -= o[(y * ow + rem) * 4 + c]; n--; }
            }
        }
        for (int x = 0; x < ow; x++) for (int c = 0; c < 3; c++)
        {
            int sum = 0, n = 0; for (int y = -rad; y <= rad; y++) if (y >= 0 && y < oh) { sum += tmp[(y * ow + x) * 3 + c]; n++; }
            for (int y = 0; y < oh; y++)
            {
                blur[(y * ow + x) * 3 + c] = sum / n;
                int add = y + rad + 1, rem = y - rad; if (add < oh) { sum += tmp[(add * ow + x) * 3 + c]; n++; } if (rem >= 0) { sum -= tmp[(rem * ow + x) * 3 + c]; n--; }
            }
        }
        for (int i = 0; i < ow * oh; i++) for (int c = 0; c < 3; c++) o[i * 4 + c] = (byte)Math.Min(255, o[i * 4 + c] + blur[i * 3 + c] * 18 / 100);
        return (o, ow, oh);
    }
}
