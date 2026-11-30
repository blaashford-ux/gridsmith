using Gridsmith.Core.Util;
namespace Gridsmith.Core.Audio;

/// <summary>
/// Maths and building blocks for sound. Nothing on the sample path calls Math.Sin, Math.Exp or Math.Pow:
/// every oscillator, filter coefficient, decay and pitch ratio goes through the functions here, which use
/// only + - * / and Sqrt in a fixed order, so the same recipe and seed give the same samples on any CPU.
/// </summary>
public static class Dsp
{
    public const double Tau = 6.283185307179586476925286766559;
    private const double Ln2 = 0.69314718055994530941723212145818;
    private const double Ln10 = 2.3025850929940456840179914546844;

    // ---------- sin / cos ----------

    private const int TableSize = 2048;
    private static readonly double[] SinTable = BuildSinTable();

    private static double TaylorSin(double x)
    {
        // x in [-pi/2, pi/2]; 11 terms is far below 1e-15 there.
        double x2 = x * x, term = x, sum = x;
        for (int n = 1; n <= 11; n++)
        {
            term = -term * x2 / ((2 * n) * (2 * n + 1));
            sum += term;
        }
        return sum;
    }

    private static double[] BuildSinTable()
    {
        var t = new double[TableSize + 2];
        for (int i = 0; i <= TableSize + 1; i++)
        {
            double cycles = (double)i / TableSize;      // 0 .. 1
            double a = cycles * Tau;                    // 0 .. 2pi
            // fold into [-pi/2, pi/2]
            double x;
            if (a <= 1.5707963267948966) x = a;                              // first quarter
            else if (a <= 4.71238898038469) x = 3.141592653589793 - a;       // (pi/2, 3pi/2]: reflect
            else x = a - Tau;                                                // last quarter
            t[i] = TaylorSin(x);
        }
        return t;
    }

    /// <summary>Sine of a phase measured in cycles (1.0 = one full turn). Linear interpolation of a 2048-point table.</summary>
    public static double Sin(double cycles)
    {
        cycles -= Math.Floor(cycles);
        double pos = cycles * TableSize;
        int i = (int)pos;
        double f = pos - i;
        return SinTable[i] + (SinTable[i + 1] - SinTable[i]) * f;
    }

    public static double Cos(double cycles) => Sin(cycles + 0.25);

    // ---------- exp / pow ----------

    /// <summary>e^x by range reduction and a Taylor series.</summary>
    public static double Exp(double x)
    {
        if (x < -700) return 0;
        if (x > 700) x = 700;
        double kf = Math.Floor(x / Ln2 + 0.5);
        int k = (int)kf;
        double r = x - kf * Ln2;                        // |r| <= ln2 / 2
        double term = 1, sum = 1;
        for (int n = 1; n <= 16; n++) { term = term * r / n; sum += term; }
        // multiply by 2^k exactly
        double scale = BitConverter.Int64BitsToDouble((long)(k + 1023) << 52);
        return sum * scale;
    }

    public static double Pow2(double x) => Exp(x * Ln2);
    /// <summary>Gain for a level in decibels.</summary>
    public static double FromDb(double db) => Exp(db * (Ln10 / 20.0));
    /// <summary>Frequency ratio for a number of semitones.</summary>
    public static double Semis(double s) => Pow2(s / 12.0);

    /// <summary>tanh from Exp; used by soft clipping.</summary>
    public static double Tanh(double x)
    {
        if (x > 20) return 1; if (x < -20) return -1;
        double e = Exp(2 * x);
        return (e - 1) / (e + 1);
    }

    // ---------- noise ----------

    /// <summary>White noise in [-1, 1).</summary>
    public static double White(Pcg32 rng) => rng.NextDouble() * 2.0 - 1.0;

    /// <summary>A stateful noise colour: white, pink (Paul Kellet's filter) or brown (leaky integrator).</summary>
    public sealed class NoiseGen(string color, Pcg32 rng)
    {
        private double _b0, _b1, _b2, _b3, _b4, _b5, _b6, _brown;
        public double Next()
        {
            double w = White(rng);
            switch (color)
            {
                case "pink":
                    _b0 = 0.99886 * _b0 + w * 0.0555179; _b1 = 0.99332 * _b1 + w * 0.0750759; _b2 = 0.96900 * _b2 + w * 0.1538520;
                    _b3 = 0.86650 * _b3 + w * 0.3104856; _b4 = 0.55000 * _b4 + w * 0.5329522; _b5 = -0.7616 * _b5 - w * 0.0168980;
                    double pink = _b0 + _b1 + _b2 + _b3 + _b4 + _b5 + _b6 + w * 0.5362; _b6 = w * 0.115926;
                    return pink * 0.11;
                case "brown":
                    _brown = (_brown + 0.02 * w) / 1.02;
                    return _brown * 3.5;
                default: return w;
            }
        }
    }

    // ---------- filters ----------

    /// <summary>RBJ biquad. Types: lowpass, highpass, bandpass, notch, peak, lowshelf, highshelf.</summary>
    public sealed class Biquad
    {
        private double _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;
        private readonly string _type; private readonly double _rate;
        public Biquad(string type, double rate) { _type = type; _rate = rate; Set(1000, 0.707, 0); }
        public void Set(double freq, double q, double gainDb)
        {
            double nyq = _rate * 0.499;
            if (freq > nyq) freq = nyq; if (freq < 10) freq = 10;
            if (q < 0.05) q = 0.05;
            double w = freq / _rate;                    // cycles per sample
            double sn = Sin(w), cs = Cos(w);
            double alpha = sn / (2 * q);
            double A = Exp(gainDb * (Ln10 / 40.0));
            double b0, b1, b2, a0, a1, a2;
            switch (_type)
            {
                case "highpass": b0 = (1 + cs) / 2; b1 = -(1 + cs); b2 = (1 + cs) / 2; a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha; break;
                case "bandpass": b0 = alpha; b1 = 0; b2 = -alpha; a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha; break;
                case "notch": b0 = 1; b1 = -2 * cs; b2 = 1; a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha; break;
                case "peak": b0 = 1 + alpha * A; b1 = -2 * cs; b2 = 1 - alpha * A; a0 = 1 + alpha / A; a1 = -2 * cs; a2 = 1 - alpha / A; break;
                case "lowshelf":
                {
                    double sa = 2 * Math.Sqrt(A) * alpha;
                    b0 = A * ((A + 1) - (A - 1) * cs + sa); b1 = 2 * A * ((A - 1) - (A + 1) * cs); b2 = A * ((A + 1) - (A - 1) * cs - sa);
                    a0 = (A + 1) + (A - 1) * cs + sa; a1 = -2 * ((A - 1) + (A + 1) * cs); a2 = (A + 1) + (A - 1) * cs - sa; break;
                }
                case "highshelf":
                {
                    double sa = 2 * Math.Sqrt(A) * alpha;
                    b0 = A * ((A + 1) + (A - 1) * cs + sa); b1 = -2 * A * ((A - 1) + (A + 1) * cs); b2 = A * ((A + 1) + (A - 1) * cs - sa);
                    a0 = (A + 1) - (A - 1) * cs + sa; a1 = 2 * ((A - 1) - (A + 1) * cs); a2 = (A + 1) - (A - 1) * cs - sa; break;
                }
                default: b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = (1 - cs) / 2; a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha; break; // lowpass
            }
            _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0;
        }
        public double Process(double x)
        {
            double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            if (Math.Abs(y) < 1e-30) { _y1 = 0; _y2 = 0; y = 0; }
            return y;
        }
    }

    public static readonly string[] FilterTypes = ["lowpass", "highpass", "bandpass", "notch", "peak", "lowshelf", "highshelf"];

    // ---------- envelopes and curves ----------

    /// <summary>A value over time: constant, a start-to-end ramp over the note, or breakpoints in seconds.</summary>
    public sealed class Curve
    {
        private readonly double[] _t; private readonly double[] _v; private readonly bool _exp; private readonly bool _ramp; private readonly double _from, _to;
        public static Curve Const(double v) => new(v);
        private Curve(double v) { _t = []; _v = [v]; _from = v; _to = v; }
        public Curve(double from, double to, bool exp) { _t = []; _v = []; _ramp = true; _from = from; _to = to; _exp = exp && from > 0 && to > 0; }
        public Curve(double[] t, double[] v, bool exp) { _t = t; _v = v; _exp = exp; _from = v[0]; _to = v[^1]; }
        public bool IsConstant => !_ramp && _t.Length == 0;
        /// <param name="t">seconds from the start of the note</param>
        /// <param name="dur">note length in seconds (used by ramps)</param>
        public double At(double t, double dur)
        {
            if (_ramp)
            {
                double u = dur <= 0 ? 0 : Math.Clamp(t / dur, 0, 1);
                return _exp ? _from * Pow2(Log2Ratio(_to / _from) * u) : _from + (_to - _from) * u;
            }
            if (_t.Length == 0) return _v[0];
            if (t <= _t[0]) return _v[0];
            for (int i = 1; i < _t.Length; i++)
                if (t <= _t[i])
                {
                    double u = (t - _t[i - 1]) / Math.Max(1e-12, _t[i] - _t[i - 1]);
                    if (_exp && _v[i - 1] > 0 && _v[i] > 0) return _v[i - 1] * Pow2(Log2Ratio(_v[i] / _v[i - 1]) * u);
                    return _v[i - 1] + (_v[i] - _v[i - 1]) * u;
                }
            return _v[^1];
        }
    }

    /// <summary>log2 of a positive ratio by repeated squaring; only used to set up ramps, so precision to ~1e-12 is plenty.</summary>
    public static double Log2Ratio(double r)
    {
        if (r <= 0) return 0;
        double result = 0;
        // bring r into [1,2) by powers of two
        while (r >= 2) { r /= 2; result += 1; }
        while (r < 1) { r *= 2; result -= 1; }
        // fractional bits
        double frac = 0, bit = 0.5;
        for (int i = 0; i < 48; i++)
        {
            r *= r;
            if (r >= 2) { r /= 2; frac += bit; }
            bit /= 2;
        }
        return result + frac;
    }

    /// <summary>ADSR-like amplitude envelope over a note of a given length.</summary>
    public sealed class Envelope
    {
        public double Attack, Decay = 0.2, Sustain, Release; public bool Linear; public Curve? Points;
        public double At(double t, double dur)
        {
            if (Points != null) return Points.At(t, dur);
            double a = Math.Max(0, Attack);
            if (t < a) return a <= 0 ? 1 : t / a;
            double rel = Math.Min(Math.Max(0, Release), dur);
            double level;
            double td = t - a;
            if (Decay <= 0) level = Sustain > 0 ? Sustain : 1;
            else if (Linear) level = Math.Max(Sustain, 1 - (1 - Sustain) * Math.Min(1, td / Decay));
            else level = Sustain + (1 - Sustain) * Exp(-6.0 * td / Decay);
            if (rel > 0 && t > dur - rel) level *= Math.Max(0, (dur - t) / rel);
            return level;
        }
    }

    // ---------- helpers ----------

    public static float[] Concat(float[] a, float[] b)
    {
        var r = new float[a.Length + b.Length]; Array.Copy(a, r, a.Length); Array.Copy(b, 0, r, a.Length, b.Length); return r;
    }

    /// <summary>Resamples by a ratio (>1 plays faster and higher) with linear interpolation.</summary>
    public static float[] Resample(float[] src, double ratio)
    {
        if (Math.Abs(ratio - 1) < 1e-9) return (float[])src.Clone();
        int n = Math.Max(1, (int)(src.Length / ratio));
        var o = new float[n];
        for (int i = 0; i < n; i++)
        {
            double p = i * ratio; int k = (int)p; double f = p - k;
            float a = k < src.Length ? src[k] : 0, b = k + 1 < src.Length ? src[k + 1] : 0;
            o[i] = (float)(a + (b - a) * f);
        }
        return o;
    }

    /// <summary>Converts a rate (sample rate change) by linear interpolation; used for retro profiles.</summary>
    public static float[] ResampleRate(float[] src, int from, int to) => from == to ? src : Resample(src, (double)from / to);
}
