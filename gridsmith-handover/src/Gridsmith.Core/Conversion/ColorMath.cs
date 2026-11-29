namespace Gridsmith.Core.Conversion;

/// <summary>Colour maths shared by conversion, quantising and (later) recipes. Pure functions, no hidden state.</summary>
public static class ColorMath
{
    private static readonly double[] SrgbToLin = BuildDecode();
    private static double[] BuildDecode()
    {
        var t = new double[256];
        for (int i = 0; i < 256; i++) { double c = i / 255.0; t[i] = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        return t;
    }

    public static double Decode(byte c) => SrgbToLin[c];

    /// <summary>Linear 0..1 to sRGB byte, rounding half up.</summary>
    public static byte Encode(double lin)
    {
        lin = Math.Clamp(lin, 0, 1);
        double c = lin <= 0.0031308 ? lin * 12.92 : 1.055 * Math.Pow(lin, 1 / 2.4) - 0.055;
        return (byte)Math.Clamp((int)Math.Floor(c * 255.0 + 0.5), 0, 255);
    }

    public static byte RoundHalfUp(double v) => (byte)Math.Clamp((int)Math.Floor(v + 0.5), 0, 255);

    public readonly record struct Lab(double L, double A, double B);

    public static Lab ToOklab(byte r, byte g, byte b) => LinearToOklab(Decode(r), Decode(g), Decode(b));

    public static Lab LinearToOklab(double r, double g, double b)
    {
        double l = 0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b;
        double m = 0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b;
        double s = 0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b;
        double l_ = Math.Cbrt(l), m_ = Math.Cbrt(m), s_ = Math.Cbrt(s);
        return new Lab(
            0.2104542553 * l_ + 0.7936177850 * m_ - 0.0040720468 * s_,
            1.9779984951 * l_ - 2.4285922050 * m_ + 0.4505937099 * s_,
            0.0259040371 * l_ + 0.7827717662 * m_ - 0.8086757660 * s_);
    }

    public static (byte R, byte G, byte B) FromOklab(Lab c)
    {
        double l_ = c.L + 0.3963377774 * c.A + 0.2158037573 * c.B;
        double m_ = c.L - 0.1055613458 * c.A - 0.0638541728 * c.B;
        double s_ = c.L - 0.0894841775 * c.A - 1.2914855480 * c.B;
        double l = l_ * l_ * l_, m = m_ * m_ * m_, s = s_ * s_ * s_;
        double r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
        double g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
        double b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
        return (Encode(r), Encode(g), Encode(b));
    }

    public static double Dist2(Lab a, Lab b)
    {
        double dl = a.L - b.L, da = a.A - b.A, db = a.B - b.B;
        return dl * dl + da * da + db * db;
    }
}

/// <summary>Every threshold the spec calls a starting value lives here so it can be tuned in one place.</summary>
public static class ConversionTuning
{
    public const double DefaultAlphaThreshold = 0.5;
    public const double FeatureLDelta = 0.15;          // Oklab L distance from the median that counts as a feature
    public const double FeatureMinWeight = 0.15;       // fraction of cell weight the feature pixels must hold
    public const double CenterWeightFalloff = 0.75;    // weight = 1 - falloff * d
    public const double BayerSpread = 64;              // sRGB levels of threshold swing at strength 1
    public const long MaxExactPixelsPerCell = 65536;   // larger cells use a deterministic stride for median/dominant/feature
}
