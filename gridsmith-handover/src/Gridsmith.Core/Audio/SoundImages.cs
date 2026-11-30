using SkiaSharp;
namespace Gridsmith.Core.Audio;

/// <summary>Pictures of a sound: a waveform and a log-frequency spectrogram, for Claude to read and for the app to show.</summary>
public static class SoundImages
{
    public static byte[] Sheet(float[] x, int rate, string view = "both", double? from = null, double? to = null, string? title = null)
    {
        int a = (int)Math.Clamp((from ?? 0) * rate, 0, Math.Max(0, x.Length - 1)), b = (int)Math.Clamp((to ?? x.Length / (double)rate) * rate, a + 1, x.Length);
        var seg = new float[Math.Max(1, b - a)]; if (x.Length > 0) Array.Copy(x, a, seg, 0, Math.Min(seg.Length, x.Length - a));
        double t0 = (double)a / rate;
        const int W = 1024, WaveH = 150, SpecH = 300, Left = 44, Top = 18;
        bool wave = view != "spectrogram", spec = view != "waveform";
        int H = Top + (wave ? WaveH + 24 : 0) + (spec ? SpecH + 24 : 0);
        using var bmp = new SKBitmap(W + Left + 8, H); using var cv = new SKCanvas(bmp); cv.Clear(new SKColor(24, 24, 30));
        using var font = new SKFont(SKTypeface.Default, 11); using var txt = new SKPaint { Color = new SKColor(220, 220, 228), IsAntialias = true };
        cv.DrawText(title ?? $"{(double)seg.Length / rate:0.000} s at {rate} Hz, from {t0:0.000} s", Left, 12, SKTextAlign.Left, font, txt);
        int y = Top;
        double dur = (double)seg.Length / rate;
        if (wave) { DrawWave(cv, seg, Left, y, W, WaveH, font, txt); DrawTimeAxis(cv, Left, y + WaveH, W, t0, dur, font, txt); y += WaveH + 24; }
        if (spec) { DrawSpec(cv, seg, rate, Left, y, W, SpecH, font, txt); DrawTimeAxis(cv, Left, y + SpecH, W, t0, dur, font, txt); }
        using var img = SKImage.FromBitmap(bmp); using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void DrawWave(SKCanvas cv, float[] x, int ox, int oy, int w, int h, SKFont font, SKPaint txt)
    {
        using var bg = new SKPaint { Color = new SKColor(16, 16, 20) }; cv.DrawRect(ox, oy, w, h, bg);
        using var mid = new SKPaint { Color = new SKColor(70, 70, 82), StrokeWidth = 1 }; cv.DrawLine(ox, oy + h / 2, ox + w, oy + h / 2, mid);
        using var line = new SKPaint { Color = new SKColor(110, 200, 255), StrokeWidth = 1 };
        for (int px = 0; px < w; px++)
        {
            int s0 = (int)((long)px * x.Length / w), s1 = Math.Max(s0 + 1, (int)((long)(px + 1) * x.Length / w)); float mn = 0, mx = 0;
            for (int i = s0; i < s1 && i < x.Length; i++) { mn = Math.Min(mn, x[i]); mx = Math.Max(mx, x[i]); }
            cv.DrawLine(ox + px, oy + h / 2 - mx * h / 2, ox + px, oy + h / 2 - mn * h / 2 + 1, line);
        }
        foreach (var (db, label) in new[] { (0.0, "0 dB"), (-6.0, "-6"), (-20.0, "-20") })
        {
            float yy = (float)(oy + h / 2 - Dsp.FromDb(db) * h / 2); if (yy < oy) continue;
            cv.DrawText(label, ox - 4, yy + 4, SKTextAlign.Right, font, txt);
            using var tick = new SKPaint { Color = new SKColor(255, 255, 255, 40) }; cv.DrawLine(ox, yy, ox + w, yy, tick);
        }
    }

    private static void DrawTimeAxis(SKCanvas cv, int ox, int y, int w, double t0, double dur, SKFont font, SKPaint txt)
    {
        double step = dur > 20 ? 5 : dur > 8 ? 2 : dur > 3 ? 1 : dur > 1 ? 0.5 : dur > 0.4 ? 0.1 : dur > 0.1 ? 0.05 : 0.01;
        for (double t = Math.Ceiling(t0 / step) * step; t <= t0 + dur + 1e-9; t += step)
        {
            float px = (float)(ox + (t - t0) / dur * w); cv.DrawText($"{t:0.##}s", px, y + 14, SKTextAlign.Center, font, txt);
            using var tick = new SKPaint { Color = new SKColor(255, 255, 255, 60) }; cv.DrawLine(px, y, px, y + 4, tick);
        }
    }

    private static void DrawSpec(SKCanvas cv, float[] x, int rate, int ox, int oy, int w, int h, SKFont font, SKPaint txt)
    {
        const int N = 1024; double fMin = 40, fMax = rate / 2.0 * 0.98;
        int hop = Math.Max(32, Math.Max(1, x.Length - N) / w); var win = new double[N]; for (int i = 0; i < N; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1));
        var re = new double[N]; var im = new double[N]; var cols = new double[w][];
        double maxP = 1e-12;
        for (int px = 0; px < w; px++)
        {
            int start = (int)((long)px * Math.Max(0, x.Length - N) / Math.Max(1, w - 1));
            for (int i = 0; i < N; i++) { int k = start + i; re[i] = k < x.Length ? x[k] * win[i] : 0; im[i] = 0; }
            SoundAnalysis.Fft(re, im); var col = new double[h];
            for (int py = 0; py < h; py++)
            {
                double f = fMin * Math.Pow(fMax / fMin, 1.0 - (double)py / (h - 1)), kf = f / rate * N; int k = Math.Clamp((int)kf, 1, N / 2 - 1);
                double p = re[k] * re[k] + im[k] * im[k]; col[py] = p; if (p > maxP) maxP = p;
            }
            cols[px] = col;
        }
        for (int px = 0; px < w; px++)
            for (int py = 0; py < h; py++)
            {
                double db = 10 * Math.Log10(cols[px][py] / maxP + 1e-12); double u = Math.Clamp((db + 80) / 80, 0, 1);
                cv.DrawPoint(ox + px, oy + py, Heat(u));
            }
        foreach (double f in new[] { 100, 200, 500, 1000, 2000, 5000, 10000, 20000 })
        {
            if (f < fMin || f > fMax) continue;
            float yy = (float)(oy + (1.0 - Math.Log(f / fMin) / Math.Log(fMax / fMin)) * (h - 1));
            cv.DrawText(f >= 1000 ? $"{f / 1000:0.#}k" : $"{f:0}", ox - 4, yy + 4, SKTextAlign.Right, font, txt);
            using var tick = new SKPaint { Color = new SKColor(255, 255, 255, 50) }; cv.DrawLine(ox, yy, ox + 5, yy, tick);
        }
    }

    private static SKColor Heat(double u)
    {
        // black, purple, orange, pale yellow
        double r = Math.Clamp(u * 2.2 - 0.2, 0, 1), g = Math.Clamp(u * 2.4 - 1.0, 0, 1), b = Math.Clamp(u < 0.5 ? u * 1.6 : 1.2 - u * 1.6, 0, 1);
        return new SKColor((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }
}
