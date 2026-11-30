using System.Text.Json.Nodes;
namespace Gridsmith.Core.Audio;

/// <summary>Numbers Claude can read in place of listening: level, tone, timing, loop seam. Analysis only: it does not feed back into rendering, so it may use ordinary Math.</summary>
public sealed class SoundMeasures
{
    public double Seconds, PeakDb, RmsDb, CrestDb, DcOffset, CentroidHz, SeamRatio, TailDb;
    public int Rate, Clipped;
    public double[] CentroidOverTime = [];
    public List<double> Onsets = [];
    public double LowPct, LowMidPct, HighMidPct, HighPct;
    /// <summary>How much of the sound's energy sits in one narrow spectral peak per moment, 0 to 100. Noise and knocks are under 20; a sustained pure tone (a pipe, a bell, a glass) is over 60.</summary>
    public double TonalityPct;
    public bool Looped;

    public JsonObject ToJson() => new()
    {
        ["seconds"] = R(Seconds, 3), ["sampleRate"] = Rate, ["peakDb"] = R(PeakDb, 1), ["rmsDb"] = R(RmsDb, 1), ["crestDb"] = R(CrestDb, 1),
        ["clippedSamples"] = Clipped, ["dcOffset"] = R(DcOffset, 4), ["centroidHz"] = (int)CentroidHz,
        ["centroidOverTime"] = new JsonArray(CentroidOverTime.Select(v => (JsonNode?)(int)v).ToArray()),
        ["onsets"] = new JsonArray(Onsets.Select(v => (JsonNode?)R(v, 3)).ToArray()),
        ["bandSharePct"] = new JsonObject { ["low_below_250"] = R(LowPct, 1), ["lowmid_250_2k"] = R(LowMidPct, 1), ["highmid_2k_6k"] = R(HighMidPct, 1), ["high_above_6k"] = R(HighPct, 1) },
        ["tonalityPct"] = R(TonalityPct, 0), ["tailDb"] = R(TailDb, 1), ["looped"] = Looped, ["loopSeamRatio"] = Looped ? R(SeamRatio, 2) : null,
    };
    private static double R(double v, int d) => Math.Round(v, d);
}

public static class SoundAnalysis
{
    public static double Db(double lin) => lin <= 1e-9 ? -180 : 20 * Math.Log10(lin);

    public static SoundMeasures Analyze(float[] x, int rate, bool looped)
    {
        var m = new SoundMeasures { Rate = rate, Seconds = (double)x.Length / rate, Looped = looped };
        if (x.Length == 0) { m.PeakDb = m.RmsDb = m.TailDb = -180; return m; }
        double peak = 0, sum = 0, dc = 0; int clipped = 0;
        foreach (var v in x) { double a = Math.Abs(v); if (a > peak) peak = a; if (a >= 0.999) clipped++; sum += (double)v * v; dc += v; }
        m.PeakDb = Db(peak); m.RmsDb = Db(Math.Sqrt(sum / x.Length)); m.CrestDb = m.PeakDb - m.RmsDb; m.Clipped = clipped; m.DcOffset = dc / x.Length;

        int tailN = Math.Max(1, Math.Min(x.Length, rate / 500)); double tail = 0; for (int i = x.Length - tailN; i < x.Length; i++) tail += (double)x[i] * x[i];
        m.TailDb = Db(Math.Sqrt(tail / tailN)) - m.PeakDb;

        if (looped && x.Length > 2)
        {
            // compare the jump across the join with how much the signal moves from sample to sample within 10 ms either side of it
            int near = Math.Min(x.Length / 2, Math.Max(8, rate / 100)); double d2 = 0; int cnt = 0;
            for (int i = 1; i < near; i++) { double d = x[i] - x[i - 1]; d2 += d * d; cnt++; }
            for (int i = x.Length - near + 1; i < x.Length; i++) { double d = x[i] - x[i - 1]; d2 += d * d; cnt++; }
            double typical = Math.Sqrt(d2 / Math.Max(1, cnt)); m.SeamRatio = Math.Abs(x[0] - x[^1]) / Math.Max(typical, 1e-5);
        }

        // spectrum
        const int N = 1024; var win = new double[N]; for (int i = 0; i < N; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1));
        int hop = N / 2, frames = Math.Max(1, (x.Length - N) / hop + 1); var re = new double[N]; var im = new double[N];
        double peakSum = 0, allSum = 0;
        double bin = (double)rate / N, tot = 0, lo = 0, lm = 0, hm = 0, hi = 0, cNum = 0, cDen = 0;
        int seg = 8; var segNum = new double[seg]; var segDen = new double[seg];
        for (int f = 0; f < frames; f++)
        {
            for (int i = 0; i < N; i++) { int k = f * hop + i; re[i] = k < x.Length ? x[k] * win[i] : 0; im[i] = 0; }
            Fft(re, im);
            double frameTot = 0, frameBest = 0;
            for (int k = 6; k < N / 2; k++) { double pk = re[k] * re[k] + im[k] * im[k]; frameTot += pk; }   // from about 250 Hz: a steep low-end rumble is not a tone
            for (int k = 8; k < N / 2 - 2; k++) { double w3 = 0; for (int d = -2; d <= 2; d++) w3 += re[k + d] * re[k + d] + im[k + d] * im[k + d]; if (w3 > frameBest) frameBest = w3; }
            peakSum += Math.Min(frameBest, frameTot); allSum += frameTot;
            for (int k = 1; k < N / 2; k++)
            {
                double p = re[k] * re[k] + im[k] * im[k], fr = k * bin; tot += p; cNum += p * fr; cDen += p;
                int sg = Math.Min(seg - 1, f * seg / frames); segNum[sg] += p * fr; segDen[sg] += p;
                if (fr < 250) lo += p; else if (fr < 2000) lm += p; else if (fr < 6000) hm += p; else hi += p;
            }
        }
        m.TonalityPct = allSum > 0 ? 100 * peakSum / allSum : 0;
        m.CentroidHz = cDen > 0 ? cNum / cDen : 0;
        m.CentroidOverTime = Enumerable.Range(0, seg).Select(i => segDen[i] > 0 ? segNum[i] / segDen[i] : 0).ToArray();
        if (tot > 0) { m.LowPct = 100 * lo / tot; m.LowMidPct = 100 * lm / tot; m.HighMidPct = 100 * hm / tot; m.HighPct = 100 * hi / tot; }

        // onsets: sudden rises in short-time level
        int w = Math.Max(1, rate / 200); int n = x.Length / w; var env = new double[n];
        for (int i = 0; i < n; i++) { double s = 0; for (int j = 0; j < w; j++) s += (double)x[i * w + j] * x[i * w + j]; env[i] = Db(Math.Sqrt(s / w)); }
        double last = -1;
        if (n > 0 && env[0] > m.PeakDb - 35) { m.Onsets.Add(0); last = 0; }
        for (int i = 1; i < n; i++)
        {
            double prev = Enumerable.Range(Math.Max(0, i - 4), Math.Min(4, i)).Min(k => env[k]);
            double t = (double)i * w / rate;
            if (env[i] - prev > 10 && env[i] > m.PeakDb - 35 && (last < 0 || t - last > 0.04)) { m.Onsets.Add(t); last = t; if (m.Onsets.Count >= 64) break; }
        }
        return m;
    }

    public static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2; double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti; re[a] += tr; im[a] += ti;
                    double nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                }
            }
        }
    }
}

public sealed record SoundProblem(string Check, string Detail);

public static class SoundChecks
{
    /// <summary>Measured problems, each with a check name and detail, the way check_animation reports them.</summary>
    public static List<SoundProblem> Check(SoundFile s, SoundMeasures m)
    {
        var p = new List<SoundProblem>();
        if (m.PeakDb < -60) { p.Add(new("silent", $"the loudest sample is {m.PeakDb:0} dB: nothing is audible. Check gains, envelopes and filter frequencies.")); return p; }
        if (m.Clipped > 0) p.Add(new("clipping", $"{m.Clipped} samples are at full scale. Lower gain or add a limit step."));
        if (Math.Abs(m.DcOffset) > 0.01) p.Add(new("dc_offset", $"the signal sits {m.DcOffset:0.000} off centre. Add a dc_remove step."));
        if (m.Seconds < 0.02) p.Add(new("too_short", $"{m.Seconds * 1000:0} ms is too short to hear; raise dur or decay."));
        bool loop = s.Output.Kind is "loop" or "ambience";
        if (s.Category == "ambience" || loop)
        {
            if (m.RmsDb > -14) p.Add(new("too_loud", $"RMS {m.RmsDb:0.0} dB is loud for a background loop (aim for -40 to -18)."));
            else if (m.RmsDb < -48) p.Add(new("too_quiet", $"RMS {m.RmsDb:0.0} dB is barely audible (aim for -40 to -18)."));
        }
        else
        {
            if (m.PeakDb > -0.5) p.Add(new("too_loud", $"peak {m.PeakDb:0.0} dB leaves no headroom (aim for -12 to -1)."));
            else if (m.PeakDb < -24) p.Add(new("too_quiet", $"peak {m.PeakDb:0.0} dB is quiet (aim for -12 to -1). Add a normalize step."));
        }
        if (loop && m.Looped)
        {
            if (m.SeamRatio > 4) p.Add(new("loop_seam", $"the loop jumps at its join (seam ratio {m.SeamRatio:0.0}; under 4 is smooth). Use loop mode wrap, or crossfade longer."));
            if (m.Seconds < 1) p.Add(new("loop_short", $"{m.Seconds:0.00} s repeats too quickly; a loop should be at least 1 s."));
        }
        else if (m.TailDb > -50 && !loop) p.Add(new("abrupt_end", $"the last 2 ms is only {-m.TailDb:0} dB below the peak, so the sound stops with a click. Add a fade or let it decay."));
        if (s.Tonal != true && s.Category == "sfx" && !loop && m.Seconds >= 0.12 && m.TonalityPct > 60)
            p.Add(new("too_tonal", $"{m.TonalityPct:0}% of the energy is one sustained pure tone, which usually sounds like a pipe, bell or glass being hit, not like the thing you meant. Real knocks, steps and scrapes are mostly noise with resonances that die in milliseconds: build them with impact (or creak for friction), not osc sweeps and long modal rings. If the sound really is a pitched note, set tonal true."));
        double longest = s.Category switch { "stinger" => 10, "ambience" => 120, _ => 5 };
        if (m.Seconds > longest) p.Add(new("too_long", $"{m.Seconds:0.0} s is long for category '{s.Category}' (limit {longest} s)."));
        return p;
    }
}
