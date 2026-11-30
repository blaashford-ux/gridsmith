using System.Text.Json.Nodes;
using Gridsmith.Core.Util;
using Args = Gridsmith.Core.Audio.SoundEngine.Args;
using Ctx = Gridsmith.Core.Audio.SoundEngine.Ctx;
namespace Gridsmith.Core.Audio;

public sealed class SoundOpInfo
{
    internal SoundOpInfo(string name, string group, string doc, string example, string[] keys, Action<Ctx, Args> run) { Name = name; Group = group; Doc = doc; Example = example; Keys = keys; Run = run; }
    public string Name { get; }
    public string Group { get; }
    public string Doc { get; }
    public string Example { get; }
    public string[] Keys { get; }
    internal Action<Ctx, Args> Run { get; }
}

/// <summary>The sound operations. Each is ordinary code; a recipe only names them and gives numbers.</summary>
public static class SoundOps
{
    public static readonly string[] CommonKeys = ["into", "at", "gain", "db", "env", "filter", "vibrato", "dur", "on"];
    public static readonly OrderedDictionary<string, SoundOpInfo> Table = Build();
    private static readonly string[] Waves = ["sine", "triangle", "saw", "square", "pulse"];
    private static readonly string[] Densities = ["even", "random", "falling", "rising", "clustered"];

    /// <summary>Resonant modes per material: (frequency ratio, amplitude, decay time constant in seconds). These give struck things their character.</summary>
    public static readonly OrderedDictionary<string, (double Ratio, double Amp, double Tau)[]> Materials = new()
    {
        ["stone"] = [(1, 1, 0.050), (1.59, 0.7, 0.040), (2.31, 0.5, 0.030), (3.17, 0.35, 0.022), (4.40, 0.2, 0.015)],
        ["wood"] = [(1, 1, 0.060), (2.0, 0.5, 0.040), (2.76, 0.4, 0.030), (5.40, 0.2, 0.018)],
        ["metal"] = [(1, 1, 0.45), (2.76, 0.8, 0.35), (5.40, 0.6, 0.28), (8.93, 0.4, 0.2), (13.3, 0.25, 0.14)],
        ["glass"] = [(1, 1, 0.55), (2.32, 0.7, 0.42), (4.25, 0.5, 0.3), (6.63, 0.35, 0.22)],
        ["bone"] = [(1, 1, 0.080), (2.4, 0.6, 0.055), (3.9, 0.4, 0.04)],
        ["ceramic"] = [(1, 1, 0.22), (2.1, 0.6, 0.16), (3.6, 0.4, 0.12), (5.9, 0.25, 0.08)],
        ["dirt"] = [(1, 1, 0.030), (1.7, 0.5, 0.020)],
        ["flesh"] = [(1, 1, 0.025), (1.8, 0.4, 0.018)],
        ["cloth"] = [(1, 0.5, 0.018)],
    };

    /// <summary>Modes for the impact op: (frequency ratio, amplitude, decay seconds). Rock, wood, dirt and cloth die in a few milliseconds, so they read as a knock, not a note; only metal, glass and ceramic ring.</summary>
    public static readonly OrderedDictionary<string, (double Ratio, double Amp, double Tau)[]> Impacts = new()
    {
        ["stone"] = [(1, 1, 0.010), (1.47, 0.9, 0.008), (2.13, 1.0, 0.006), (3.31, 0.8, 0.0045), (4.90, 0.6, 0.003), (7.30, 0.4, 0.002)],
        ["wood"] = [(1, 1, 0.022), (1.58, 0.7, 0.016), (2.31, 0.6, 0.011), (3.74, 0.4, 0.007), (5.60, 0.25, 0.004)],
        ["metal"] = [(1, 1, 0.22), (2.41, 0.8, 0.17), (3.93, 0.7, 0.12), (5.62, 0.5, 0.08), (7.71, 0.4, 0.05)],
        ["glass"] = [(1, 1, 0.30), (2.32, 0.7, 0.22), (4.25, 0.5, 0.14), (6.63, 0.35, 0.09)],
        ["bone"] = [(1, 1, 0.028), (2.11, 0.7, 0.019), (3.34, 0.5, 0.012), (5.20, 0.3, 0.007)],
        ["ceramic"] = [(1, 1, 0.09), (1.93, 0.7, 0.065), (3.21, 0.55, 0.045), (5.10, 0.35, 0.028)],
        ["dirt"] = [(1, 1, 0.012), (1.41, 0.6, 0.008), (2.2, 0.4, 0.005)],
        ["flesh"] = [(1, 1, 0.014), (1.7, 0.5, 0.009)],
        ["cloth"] = [(1, 0.7, 0.010), (1.6, 0.4, 0.006)],
    };

    private static OrderedDictionary<string, SoundOpInfo> Build()
    {
        var t = new OrderedDictionary<string, SoundOpInfo>();
        void Reg(string name, string group, string doc, string example, string[] keys, Action<Ctx, Args> run) => t[name] = new SoundOpInfo(name, group, doc, example, keys, run);

        // ---------------- sources ----------------
        Reg("osc", "Sources", "A tone: wave sine, triangle, saw, square or pulse (pw = pulse width). freq may sweep: {\"from\":220,\"to\":80,\"curve\":\"exp\"}. env shapes loudness, filter shapes tone, vibrato {rate,depth in semitones} wobbles pitch.",
            "{\"op\":\"osc\",\"wave\":\"triangle\",\"freq\":{\"from\":220,\"to\":80,\"curve\":\"exp\"},\"dur\":0.09,\"env\":{\"attack\":0.001,\"decay\":0.08},\"gain\":0.6}",
            ["wave", "freq", "pw", "detune"], (c, a) =>
            {
                double dur = a.Num("dur", 0.5, 0.001, 60); string wave = a.Str("wave", "sine", Waves); var fq = a.Curve("freq", 440, true);
                double det = Dsp.Pow2(a.Num("detune", 0, -1200, 1200) / 1200.0), pw = a.Num("pw", 0.5, 0.05, 0.95);
                var vib = Vibrato(a); double phase = 0, nyq = c.Rate * 0.45;
                var s = Voice(a, c.Rate, dur, (i, tm) =>
                {
                    double f = Math.Min(nyq, Math.Max(0, fq.At(tm, dur) * det * vib(tm))), dt = f / c.Rate;
                    phase += dt; phase -= Math.Floor(phase); return WaveSample(wave, phase, dt, pw);
                });
                Place(c, a, s);
            });

        Reg("noise", "Sources", "Noise: color white, pink (softer, natural) or brown (rumble). Shape it with env and filter; short bursts make impacts, long quiet ones make wind and rain beds.",
            "{\"op\":\"noise\",\"color\":\"white\",\"dur\":0.004,\"env\":{\"attack\":0,\"decay\":0.004},\"filter\":{\"type\":\"bandpass\",\"freq\":3200,\"q\":1.2},\"gain\":0.8}",
            ["color"], (c, a) =>
            {
                double dur = a.Num("dur", 0.5, 0.001, 120); var g = new Dsp.NoiseGen(a.Str("color", "white", ["white", "pink", "brown"]), a.Rng);
                Place(c, a, Voice(a, c.Rate, dur, (i, tm) => g.Next()));
            });

        Reg("fm", "Sources", "Two-operator FM: a carrier at freq whose phase is modulated by a tone at freq x ratio; index is the modulation depth (it may fall over the note: {\"from\":6,\"to\":0}). Bells, chirps, buzzes, electric tones.",
            "{\"op\":\"fm\",\"freq\":{\"from\":3200,\"to\":4400},\"ratio\":2,\"index\":{\"from\":3,\"to\":0.5},\"dur\":0.12,\"env\":{\"attack\":0.005,\"decay\":0.1}}",
            ["freq", "ratio", "index"], (c, a) =>
            {
                double dur = a.Num("dur", 0.5, 0.001, 60); var fq = a.Curve("freq", 440, true); var ratio = a.Curve("ratio", 2); var idx = a.Curve("index", 2);
                var vib = Vibrato(a); double pc = 0, pm = 0, nyq = c.Rate * 0.45;
                Place(c, a, Voice(a, c.Rate, dur, (i, tm) =>
                {
                    double f = Math.Min(nyq, fq.At(tm, dur) * vib(tm)); pc += f / c.Rate; pm += f * ratio.At(tm, dur) / c.Rate; pc -= Math.Floor(pc); pm -= Math.Floor(pm);
                    return Dsp.Sin(pc + idx.At(tm, dur) / Dsp.Tau * Dsp.Sin(pm));
                }));
            });

        Reg("additive", "Sources", "A sum of sine partials: partials [[ratio,amplitude],...] or harmonics N with rolloff (amplitude 1/k^rolloff). Organ, vowel-like and flute-like tones.",
            "{\"op\":\"additive\",\"freq\":330,\"harmonics\":6,\"rolloff\":1.5,\"dur\":0.4,\"env\":{\"attack\":0.03,\"decay\":0.35}}",
            ["freq", "partials", "harmonics", "rolloff"], (c, a) =>
            {
                double dur = a.Num("dur", 0.5, 0.001, 60); var fq = a.Curve("freq", 440, true); var vib = Vibrato(a);
                var ratios = new List<double>(); var amps = new List<double>();
                if (a.Node("partials") is JsonArray pa) foreach (var p in pa) { var pp = (JsonArray)p!; ratios.Add(a.Value(pp[0]!, "partials")); amps.Add(a.Value(pp[1]!, "partials")); }
                else
                {
                    int n = a.Int("harmonics", 6, 1, 32); double roll = a.Num("rolloff", 1, 0, 6);
                    for (int k = 1; k <= n; k++) { ratios.Add(k); amps.Add(Dsp.Pow2(-roll * Dsp.Log2Ratio(k))); }
                }
                double sum = amps.Sum(Math.Abs); var ph = new double[ratios.Count]; double nyq = c.Rate * 0.45;
                Place(c, a, Voice(a, c.Rate, dur, (i, tm) =>
                {
                    double f = fq.At(tm, dur) * vib(tm), v = 0;
                    for (int k = 0; k < ph.Length; k++) { double fk = f * ratios[k]; if (fk > nyq) continue; ph[k] += fk / c.Rate; ph[k] -= Math.Floor(ph[k]); v += amps[k] * Dsp.Sin(ph[k]); }
                    return v / Math.Max(sum, 1e-9);
                }));
            });

        Reg("pluck", "Sources", "A plucked string (Karplus-Strong): a noise burst circulating in a loop of length 1/freq. decay is how many seconds it rings; damping 0 to 1 darkens it.",
            "{\"op\":\"pluck\",\"freq\":196,\"decay\":0.5,\"damping\":0.3,\"dur\":0.8}",
            ["freq", "decay", "damping"], (c, a) =>
            {
                double dur = a.Num("dur", 0.8, 0.01, 60), f = a.Curve("freq", 220).At(0, dur), decay = a.Num("decay", 0.6, 0.02, 20), damp = a.Num("damping", 0.3, 0, 1);
                int n = Math.Max(2, (int)Math.Round(c.Rate / Math.Max(20, f))); var line = new double[n];
                for (int i = 0; i < n; i++) line[i] = Dsp.White(a.Rng);
                double loss = Dsp.Exp(-1.0 / (decay * f)), blend = 0.5 + damp * 0.45; int pos = 0; double prev = 0;
                Place(c, a, Voice(a, c.Rate, dur, (i, tm) =>
                {
                    double cur = line[pos], nxt = line[(pos + 1) % n];
                    line[pos] = (cur * (1 - blend) + nxt * blend) * loss; prev = cur; pos = (pos + 1) % n; return cur;
                }));
            });

        Reg("modal", "Sources", "For bells, chimes, glass and metal that should RING as a pitched note. Not for knocks, steps, rock, wood or chops: held sine modes sound like a pipe or a glass there; use impact. A struck object: a bank of decaying sine modes for a material (stone, wood, metal, glass, bone, ceramic, dirt, flesh, cloth) at pitch freq. decay stretches the ringing (2 = twice as long); detune spreads each mode by a few cents so repeats differ. Or give modes [[ratio,amplitude,decaySeconds],...].",
            "{\"op\":\"modal\",\"material\":\"stone\",\"freq\":{\"rand\":[150,210]},\"decay\":1,\"gain\":0.6}",
            ["material", "modes", "freq", "decay", "detune"], (c, a) =>
            {
                var modes = new List<(double Ratio, double Amp, double Tau)>();
                if (a.Node("modes") is JsonArray ma) foreach (var m in ma) { var mm = (JsonArray)m!; modes.Add((a.Value(mm[0]!, "modes"), a.Value(mm[1]!, "modes"), a.Value(mm[2]!, "modes"))); }
                else { string mat = a.Str("material", "stone", Materials.Keys.ToArray()); modes.AddRange(Materials[mat]); }
                double decay = a.Num("decay", 1, 0.05, 20), detune = a.Num("detune", 6, 0, 100), f0 = a.Curve("freq", 220).At(0, 1);
                double maxTau = modes.Max(m => m.Tau) * decay, dur = a.Num("dur", Math.Min(4.0, 6 * maxTau), 0.005, 30);
                int k = modes.Count; var ph = new double[k]; var amp = new double[k]; var mul = new double[k]; var inc = new double[k];
                for (int i = 0; i < k; i++)
                {
                    amp[i] = modes[i].Amp; mul[i] = Dsp.Exp(-1.0 / (modes[i].Tau * decay * c.Rate));
                    inc[i] = f0 * modes[i].Ratio * Dsp.Pow2((a.Rng.NextDouble() * 2 - 1) * detune / 1200.0) / c.Rate; if (inc[i] > 0.45) inc[i] = 0;
                }
                double norm = amp.Sum();
                Place(c, a, Voice(a, c.Rate, dur, (i, tm) =>
                {
                    double v = 0; for (int j = 0; j < k; j++) { ph[j] += inc[j]; ph[j] -= Math.Floor(ph[j]); v += amp[j] * Dsp.Sin(ph[j]); amp[j] *= mul[j]; }
                    return v / norm;
                }, new Dsp.Envelope { Attack = 0.0002, Decay = 0, Sustain = 1, Release = 0.01 }));
            });

        Reg("impact", "Sources", "A realistic hit: a short burst of noise (the contact) rings a bank of damped resonances for a material. Unlike modal it is noise-excited, so every hit differs a little and rock, wood, dirt and cloth knock instead of sing; only metal, glass and ceramic ring on. freq is the lowest resonance (rock 900-2000, wood 300-700, dirt 150-400, metal 400-1500). hardness 0 to 1 is how sharp the strike is (soft = dull thud, hard = bright crack). decay stretches the ringing. click adds the raw contact noise, body adds a short low thump (use sparingly: it is what makes a hit sound like a drum).",
            "{\"op\":\"impact\",\"material\":\"stone\",\"freq\":{\"rand\":[1100,1700]},\"hardness\":0.8,\"decay\":1,\"click\":0.5,\"gain\":0.8}",
            ["material", "freq", "hardness", "decay", "click", "body", "spread"], (c, a) =>
            {
                string mat = a.Str("material", "stone", Impacts.Keys.ToArray()); var modes = Impacts[mat];
                double f0 = a.Curve("freq", 1000).At(0, 1), hard = a.Num("hardness", 0.7, 0, 1), decay = a.Num("decay", 1, 0.05, 20), click = a.Num("click", 0.4, 0, 2), body = a.Num("body", 0, 0, 2), spread = a.Num("spread", 0.05, 0, 0.3);
                double maxTau = modes.Max(m => m.Tau) * decay, dur = a.Num("dur", Math.Min(3.0, 8 * maxTau + 0.03), 0.01, 20);
                int k = modes.Length; var bq = new Dsp.Biquad[k]; var gain = new double[k];
                for (int i = 0; i < k; i++)
                {
                    double fr = f0 * modes[i].Ratio * (1 + spread * (a.Rng.NextDouble() * 2 - 1)); bq[i] = new Dsp.Biquad("bandpass", c.Rate);
                    double q = Math.Max(0.6, Math.PI * fr * modes[i].Tau * decay); bq[i].Set(fr, q, 0); gain[i] = modes[i].Amp * Math.Sqrt(q) * 0.35;
                }
                double tc = 0.0035 - 0.0030 * hard, lp = 0, lpCoef = 1 - Dsp.Exp(-Dsp.Tau * (600 + 11000 * hard * hard) / c.Rate), bodyPh = 0, bodyF = Math.Max(40, f0 * 0.25);
                Place(c, a, Voice(a, c.Rate, dur, (i, tm) =>
                {
                    double ex = Dsp.White(a.Rng) * Dsp.Exp(-tm / tc); lp += (ex - lp) * lpCoef;
                    double v = 0; for (int j = 0; j < k; j++) v += gain[j] * bq[j].Process(lp);
                    v += click * lp;
                    if (body > 0) { bodyPh += bodyF * (1 - 0.5 * Math.Min(1, tm / 0.04)) / c.Rate; bodyPh -= Math.Floor(bodyPh); v += body * 0.5 * Dsp.Sin(bodyPh) * Dsp.Exp(-tm / 0.02); }
                    return v;
                }, new Dsp.Envelope { Attack = 0, Decay = 0, Sustain = 1, Release = Math.Min(0.05, dur * 0.3) }));
            });

        Reg("creak", "Sources", "Friction: wood on wood, a hinge, a rope under strain, a lid lifting. A train of tiny stick-slip clicks whose rate (freq, 20 to 200 per second, may sweep) and strength wander irregularly, rung through a resonance (tone, in Hz). Not a pitch sweep: a sweep sounds like a synthesizer, irregular pulses sound like wood. roughness 0 to 1 is how uneven it is, rate rising with pressure gives the 'rrr-eek'. grit adds scraping noise.",
            "{\"op\":\"creak\",\"freq\":{\"from\":28,\"to\":70},\"tone\":{\"from\":600,\"to\":1100},\"roughness\":0.6,\"grit\":0.25,\"dur\":0.8,\"env\":{\"attack\":0.05,\"decay\":0.1,\"sustain\":0.8,\"release\":0.2},\"gain\":0.7}",
            ["freq", "tone", "q", "roughness", "grit"], (c, a) =>
            {
                double dur = a.Num("dur", 0.6, 0.01, 30); var fq = a.Curve("freq", 40, true); var tone = a.Curve("tone", 800, true); double q = a.Num("q", 6, 0.8, 30), rough = a.Num("roughness", 0.5, 0, 1), grit = a.Num("grit", 0.2, 0, 2);
                var b1 = new Dsp.Biquad("bandpass", c.Rate); var b2 = new Dsp.Biquad("bandpass", c.Rate); var b3 = new Dsp.Biquad("bandpass", c.Rate); var gl = new Dsp.Biquad("bandpass", c.Rate);
                double phase = 0, mult = 1, amp = 1, wander = 0, slowAmp = 1;
                Place(c, a, Voice(a, c.Rate, dur, (i, tm) =>
                {
                    if ((i & 31) == 0) { double t = tone.At(tm, dur); b1.Set(t, q, 0); b2.Set(t * 1.93, q * 0.8, 0); b3.Set(t * 0.55, q * 0.6, 0); gl.Set(t * 2.6, 1.5, 0); }
                    phase += fq.At(tm, dur) * mult / c.Rate; double pulse = 0;
                    if (phase >= 1)
                    {
                        phase -= Math.Floor(phase); wander += (a.Rng.NextDouble() - 0.5) * rough * 0.9; wander *= 0.85;
                        mult = Dsp.Exp(wander * 0.8); amp = 0.35 + 0.65 * Dsp.Pow2((1 + rough) * Dsp.Log2Ratio(a.Rng.NextDouble() * 0.999 + 0.001));
                        pulse = amp * (a.Rng.NextDouble() > 0.15 * rough ? 1 : 0.2);
                    }
                    slowAmp += (a.Rng.NextDouble() - slowAmp) * 0.0004 * rough; double nz = Dsp.White(a.Rng);
                    double v = b1.Process(pulse * 6) + 0.6 * b2.Process(pulse * 6) + 0.5 * b3.Process(pulse * 6) + grit * 1.2 * gl.Process(nz * (0.3 + 0.7 * slowAmp));
                    return v;
                }));
            });

        // ---------------- events and structure ----------------
        Reg("scatter", "Structure", "Plays another sound many times at random moments: count events between from and to seconds, each with its own random seed, pitch (semitones, number or [min,max]), loudness (levels in dB [min,max]) and params {name: value or [min,max]}. density spreads the moments: even, random, falling (early), rising (late), clustered. In loops events wrap round the end.",
            "{\"op\":\"scatter\",\"sound\":\"bird_chirp\",\"count\":{\"rand\":[6,12]},\"from\":0,\"to\":11,\"pitch\":[-3,3],\"levels\":[-12,-4],\"params\":{\"syllables\":[2,5]},\"density\":\"clustered\"}",
            ["sound", "count", "from", "to", "pitch", "levels", "params", "density", "jitter"], (c, a) =>
            {
                string id = a.Str("sound", ""); if (id == "") throw a.Bad("sound", "required: the id of the sound to repeat (library or project).");
                int count = a.Int("count", 4, 0, 400); double from = a.Num("from", 0, 0), to = a.Num("to", c.Sec(c.Length), 0), jit = a.Num("jitter", 0.5, 0, 1);
                if (to < from) throw a.Bad("to", "must not be before from.");
                string density = a.Str("density", "random", Densities); var (pLo, pHi) = Range(a, "pitch", 0); var (lLo, lHi) = Range(a, "levels", 0);
                var bus = c.Bus(a.Str("into", "main"), a.Index, "into"); double g = a.Gain();
                for (int k = 0; k < count; k++)
                {
                    double u = density switch
                    {
                        "even" => (k + 0.5) / count + jit * (a.Rng.NextDouble() - 0.5) / count,
                        "falling" => a.Rng.NextDouble() * a.Rng.NextDouble(),
                        "rising" => 1 - a.Rng.NextDouble() * a.Rng.NextDouble(),
                        "clustered" => Cluster(a.Rng, k, count),
                        _ => a.Rng.NextDouble(),
                    };
                    double tm = from + Math.Clamp(u, 0, 1) * (to - from), semis = pLo + (pHi - pLo) * a.Rng.NextDouble(), lvl = lLo + (lHi - lLo) * a.Rng.NextDouble();
                    var clip = SoundEngine.RenderSub(c, id, Seed(a.Rng), SubParams(c, a, id), a.Index);
                    SoundEngine.AddInto(c, bus, Dsp.Resample(clip, Dsp.Semis(semis)), tm, g * Dsp.FromDb(lvl));
                }
            });

        Reg("call", "Structure", "Plays another sound once, or at several moments: at may be a number or a list of seconds ([0,0.18,0.36] for footsteps). pitch shifts it in semitones, params sets its parameters.",
            "{\"op\":\"call\",\"sound\":\"pickaxe_hit\",\"at\":[0,0.4,0.8],\"pitch\":[-1,1],\"params\":{\"material\":\"stone\"}}",
            ["sound", "params", "pitch"], (c, a) =>
            {
                string id = a.Str("sound", ""); if (id == "") throw a.Bad("sound", "required: the id of the sound to play (library or project).");
                var bus = c.Bus(a.Str("into", "main"), a.Index, "into"); var (pLo, pHi) = Range(a, "pitch", 0); double g = a.Gain();
                foreach (double tm in Times(a))
                {
                    double semis = pLo + (pHi - pLo) * a.Rng.NextDouble();
                    var clip = SoundEngine.RenderSub(c, id, Seed(a.Rng), SubParams(c, a, id), a.Index);
                    SoundEngine.AddInto(c, bus, Dsp.Resample(clip, Dsp.Semis(semis)), tm, g);
                }
            });

        Reg("mix", "Structure", "Adds one bus into another with a gain. Build a layer on its own bus (into: \"bed\"), process it, then mix it into main. Example: {\"op\":\"mix\",\"from\":\"bed\",\"into\":\"main\",\"db\":-6}",
            "{\"op\":\"mix\",\"from\":\"bed\",\"into\":\"main\",\"db\":-6}",
            ["from"], (c, a) =>
            {
                string from = a.Str("from", ""); if (!c.Buses.TryGetValue(from, out var src)) throw a.Bad("from", $"bus '{from}' has nothing in it yet. Buses so far: {string.Join(", ", c.Buses.Keys)}.");
                SoundEngine.AddInto(c, c.Bus(a.Str("into", "main"), a.Index, "into"), src, a.Num("at", 0), a.Gain());
            });

        // ---------------- filters ----------------
        foreach (var type in Dsp.FilterTypes)
            Reg(type, "Filters", $"{type} filter on a bus (on, default main). freq may sweep over the sound: {{\"from\":6000,\"to\":500,\"curve\":\"exp\"}}. q is resonance; gainDb is for peak and shelves.",
                $"{{\"op\":\"{type}\",\"freq\":1200,\"q\":0.9}}", ["freq", "q", "gainDb"], (c, a) =>
                {
                    var bus = c.Existing(a.Str("on", "main"), a.Index); var fc = a.Curve("freq", 1000, true); double q = a.Num("q", 0.707, 0.05, 40), gdb = a.Num("gainDb", 0, -36, 36);
                    SoundEngine.Process(c, bus, (buf, len) =>
                    {
                        var f = new Dsp.Biquad(type, c.Rate); var o = new float[buf.Length]; double dur = (double)len / c.Rate;
                        for (int i = 0; i < buf.Length; i++) { if (i == 0 || !fc.IsConstant && (i & 15) == 0) f.Set(fc.At((double)(i % len) / c.Rate, dur), q, gdb); o[i] = (float)f.Process(buf[i]); }
                        return o;
                    });
                });

        // ---------------- effects ----------------
        Reg("delay", "Effects", "Echo: time seconds, feedback 0 to 0.95, mix 0 to 1, tone (low-pass Hz in the feedback, darker repeats).",
            "{\"op\":\"delay\",\"time\":0.18,\"feedback\":0.35,\"mix\":0.3,\"tone\":3000}", ["time", "feedback", "mix", "tone"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); int n = Math.Max(1, (int)Math.Round(a.Num("time", 0.2, 0.002, 4) * c.Rate));
                double fb = a.Num("feedback", 0.3, 0, 0.95), mix = a.Num("mix", 0.3, 0, 1), tone = a.Num("tone", 0, 0, 20000);
                SoundEngine.Process(c, bus, (buf, len) =>
                {
                    var line = new double[n]; var o = new float[buf.Length]; int pos = 0; var lp = tone > 0 ? new Dsp.Biquad("lowpass", c.Rate) : null; lp?.Set(tone, 0.707, 0);
                    for (int i = 0; i < buf.Length; i++)
                    {
                        double d = line[pos], x = buf[i]; o[i] = (float)(x + mix * d);
                        line[pos] = x + fb * (lp != null ? lp.Process(d) : d); pos = (pos + 1) % n;
                    }
                    return o;
                });
            });

        Reg("reverb", "Effects", "Room reverb (Schroeder combs and all-passes): room 0 to 1 sets the size, damp 0 to 1 darkens the tail, mix 0 to 1 is how much you hear, predelay in seconds. The project's room setting scales mix.",
            "{\"op\":\"reverb\",\"room\":0.4,\"damp\":0.5,\"mix\":0.25}", ["room", "damp", "mix", "predelay"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); double room = a.Num("room", 0.4, 0, 1), damp = a.Num("damp", 0.5, 0, 1), pre = a.Num("predelay", 0, 0, 0.5);
                double mix = Math.Min(1, a.Num("mix", 0.25, 0, 1) * Math.Clamp((c.Style.Room ?? 0.5) / 0.5, 0, 2));
                SoundEngine.Process(c, bus, (buf, len) => Reverb(buf, c.Rate, room, damp, mix, pre));
            });

        Reg("distort", "Effects", "Soft-clip distortion: drive 1 to 50 (higher = more crunch), mix 0 to 1.",
            "{\"op\":\"distort\",\"drive\":4,\"mix\":0.6}", ["drive", "mix"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); double drive = a.Num("drive", 3, 1, 50), mix = a.Num("mix", 1, 0, 1), norm = 1 / Dsp.Tanh(drive);
                SoundEngine.Process(c, bus, (buf, len) => { var o = new float[buf.Length]; for (int i = 0; i < buf.Length; i++) o[i] = (float)(mix * Dsp.Tanh(buf[i] * drive) * norm + (1 - mix) * buf[i]); return o; });
            });

        Reg("bitcrush", "Effects", "Retro grit: bits 2 to 16 quantises the level; rateDiv 1 to 64 holds each sample for that many steps (aliasing).",
            "{\"op\":\"bitcrush\",\"bits\":8,\"rateDiv\":2}", ["bits", "rateDiv"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); int bits = a.Int("bits", 8, 2, 16), div = a.Int("rateDiv", 1, 1, 64); double steps = Dsp.Pow2(bits - 1);
                SoundEngine.Process(c, bus, (buf, len) => { var o = new float[buf.Length]; float held = 0; for (int i = 0; i < buf.Length; i++) { if (i % div == 0) held = (float)(Math.Round(buf[i] * steps) / steps); o[i] = held; } return o; });
            });

        Reg("tremolo", "Effects", "Level wobble: rate in Hz, depth 0 to 1.",
            "{\"op\":\"tremolo\",\"rate\":5,\"depth\":0.4}", ["rate", "depth"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); double rate = a.Num("rate", 5, 0.05, 40), depth = a.Num("depth", 0.4, 0, 1);
                SoundEngine.Process(c, bus, (buf, len) => { var o = new float[buf.Length]; for (int i = 0; i < buf.Length; i++) o[i] = (float)(buf[i] * (1 - depth * 0.5 * (1 + Dsp.Sin(rate * ((double)(i % len) / c.Rate))))); return o; });
            });

        Reg("compress", "Effects", "Evens out loudness: threshold dB, ratio, attack and release seconds, makeup dB.",
            "{\"op\":\"compress\",\"threshold\":-18,\"ratio\":4,\"attack\":0.004,\"release\":0.1,\"makeup\":3}", ["threshold", "ratio", "attack", "release", "makeup"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); double th = Dsp.FromDb(a.Num("threshold", -18, -60, 0)), ratio = a.Num("ratio", 4, 1, 40), mk = Dsp.FromDb(a.Num("makeup", 0, -24, 24));
                double atk = Dsp.Exp(-1.0 / (a.Num("attack", 0.005, 0.0001, 1) * c.Rate)), rel = Dsp.Exp(-1.0 / (a.Num("release", 0.1, 0.005, 5) * c.Rate));
                SoundEngine.Process(c, bus, (buf, len) =>
                {
                    var o = new float[buf.Length]; double env = 0;
                    for (int i = 0; i < buf.Length; i++)
                    {
                        double x = Math.Abs(buf[i]); env = x > env ? atk * env + (1 - atk) * x : rel * env + (1 - rel) * x;
                        double gain = env > th ? Dsp.Pow2((1.0 / ratio - 1) * Dsp.Log2Ratio(env / th)) : 1;
                        o[i] = (float)(buf[i] * gain * mk);
                    }
                    return o;
                });
            });

        Reg("limit", "Effects", "Keeps peaks under a ceiling (dB, default -1) by smoothly rounding them off.",
            "{\"op\":\"limit\",\"ceiling\":-1}", ["ceiling"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); double ceil = Dsp.FromDb(a.Num("ceiling", -1, -24, 0)), knee = ceil * 0.8;
                SoundEngine.Process(c, bus, (buf, len) =>
                {
                    var o = new float[buf.Length];
                    for (int i = 0; i < buf.Length; i++) { double x = Math.Abs(buf[i]), y = x <= knee ? x : knee + (ceil - knee) * Dsp.Tanh((x - knee) / (ceil - knee)); o[i] = (float)(buf[i] < 0 ? -y : y); }
                    return o;
                });
            });

        // ---------------- finishing ----------------
        Reg("gain", "Finishing", "Scales a bus: gain (linear) or db.", "{\"op\":\"gain\",\"db\":-6}", [], (c, a) =>
        {
            var bus = c.Existing(a.Str("on", "main"), a.Index); double g = a.Gain(); for (int i = 0; i < bus.Length; i++) bus[i] = (float)(bus[i] * g);
        });
        Reg("swell", "Finishing", "Shapes loudness over the whole bus: gain is a breakpoint list [[seconds,level],...] or {\"from\":0,\"to\":1}. Slow wind gusts, fade-ups.",
            "{\"op\":\"swell\",\"level\":[[0,0.4],[4,1],[8,0.5],[12,0.4]]}", ["level"], (c, a) =>
            {
                var bus = c.Existing(a.Str("on", "main"), a.Index); var lv = a.Curve("level", 1); double dur = c.Sec(bus.Length);
                for (int i = 0; i < bus.Length; i++) bus[i] = (float)(bus[i] * lv.At(c.Sec(i), dur));
            });
        Reg("fade", "Finishing", "Fades the start (in) and end (out), seconds. Not for seamless loops, which have no ends.", "{\"op\":\"fade\",\"in\":0.01,\"out\":0.05}", ["in", "out"], (c, a) =>
        {
            var bus = c.Existing(a.Str("on", "main"), a.Index); int fi = (int)(a.Num("in", 0, 0, 30) * c.Rate), fo = (int)(a.Num("out", 0, 0, 30) * c.Rate);
            for (int i = 0; i < fi && i < bus.Length; i++) bus[i] *= (float)i / fi;
            for (int i = 0; i < fo && i < bus.Length; i++) bus[bus.Length - 1 - i] *= (float)i / fo;
        });
        Reg("normalize", "Finishing", "Scales a bus so its loudest sample sits at peak dB (default -3).", "{\"op\":\"normalize\",\"peak\":-3}", ["peak"], (c, a) =>
        {
            var bus = c.Existing(a.Str("on", "main"), a.Index); double pk = 0; foreach (var v in bus) pk = Math.Max(pk, Math.Abs(v)); if (pk < 1e-9) return;
            double g = Dsp.FromDb(a.Num("peak", -3, -48, 0)) / pk; for (int i = 0; i < bus.Length; i++) bus[i] = (float)(bus[i] * g);
        });
        Reg("dc_remove", "Finishing", "Removes any constant offset from a bus.", "{\"op\":\"dc_remove\"}", [], (c, a) =>
        {
            var bus = c.Existing(a.Str("on", "main"), a.Index); double m = 0; foreach (var v in bus) m += v; m /= Math.Max(1, bus.Length); for (int i = 0; i < bus.Length; i++) bus[i] = (float)(bus[i] - m);
        });
        Reg("reverse", "Finishing", "Plays a bus backwards (suck-in, reverse cymbal).", "{\"op\":\"reverse\"}", [], (c, a) => Array.Reverse(c.Existing(a.Str("on", "main"), a.Index)));
        return t;
    }

    // ---------------- helpers ----------------

    private static IEnumerable<double> Times(Args a)
    {
        if (a.Node("at") is JsonArray arr) return arr.Select(x => a.Value(x!, "at")).ToList();
        return [a.Num("at", 0)];
    }

    private static (double Lo, double Hi) Range(Args a, string key, double def)
    {
        var n = a.Node(key); if (n == null) return (def, def);
        if (n is JsonArray r && r.Count == 2) { double x = a.Value(r[0]!, key), y = a.Value(r[1]!, key); return (Math.Min(x, y), Math.Max(x, y)); }
        double v = a.Value(n, key); return (v, v);
    }

    private static ulong Seed(Pcg32 r) => ((ulong)r.NextUInt() << 32) | r.NextUInt();

    private static double Cluster(Pcg32 r, int k, int count)
    {
        double centre = (1 + (k % 3) * 2) / 6.0;                       // three clumps at 1/6, 3/6, 5/6 of the window
        return centre + (r.NextDouble() + r.NextDouble() + r.NextDouble() - 1.5) * 0.18;
    }

    private static Dictionary<string, JsonNode?>? SubParams(Ctx c, Args a, string soundId)
    {
        if (a.Obj("params") is not { } po) return null;
        var sub = c.Find(soundId); var d = new Dictionary<string, JsonNode?>();
        foreach (var (k, v) in po)
        {
            JsonNode? val = v is JsonArray ra && ra.Count == 2 && ra.All(x => x is JsonValue jv && jv.GetValueKind() == System.Text.Json.JsonValueKind.Number)
                ? JsonValue.Create(ra[0]!.GetValue<double>() + (ra[1]!.GetValue<double>() - ra[0]!.GetValue<double>()) * a.Rng.NextDouble())
                : v is JsonObject ro && ro["rand"] != null ? JsonValue.Create(a.Value(v, "params." + k)) : v?.DeepClone();
            if (val is JsonValue nv && nv.GetValueKind() == System.Text.Json.JsonValueKind.Number && sub?.Params != null && sub.Params.TryGetValue(k, out var def) && def.Type == "int")
                val = JsonValue.Create(Math.Round(nv.GetValue<double>()));
            d[k] = val;
        }
        return d;
    }

    /// <summary>Vibrato as a frequency multiplier over time.</summary>
    private static Func<double, double> Vibrato(Args a)
    {
        if (a.Obj("vibrato") is not { } v) return _ => 1;
        double rate = a.Value(v["rate"] ?? JsonValue.Create(5.0)!, "vibrato.rate"), depth = a.Value(v["depth"] ?? JsonValue.Create(0.3)!, "vibrato.depth");
        return t => Dsp.Semis(depth * Dsp.Sin(rate * t));
    }

    private static double WaveSample(string wave, double ph, double dt, double pw)
    {
        switch (wave)
        {
            case "triangle": return ph < 0.5 ? 4 * ph - 1 : 3 - 4 * ph;
            case "saw": return 2 * ph - 1 - PolyBlep(ph, dt);
            case "square": return (ph < 0.5 ? 1.0 : -1.0) + PolyBlep(ph, dt) - PolyBlep((ph + 0.5) - Math.Floor(ph + 0.5), dt);
            case "pulse": return (ph < pw ? 1.0 : -1.0) + PolyBlep(ph, dt) - PolyBlep((ph + 1 - pw) - Math.Floor(ph + 1 - pw), dt) - (2 * pw - 1);   // minus its mean, so no DC offset
            default: return Dsp.Sin(ph);
        }
    }

    private static double PolyBlep(double t, double dt)
    {
        if (dt <= 0) return 0;
        if (t < dt) { t /= dt; return t + t - t * t - 1; }
        if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
        return 0;
    }

    /// <summary>Generates a note: gen gives the raw sample, then the envelope and the optional inline filter are applied.</summary>
    private static float[] Voice(Args a, int rate, double dur, Func<int, double, double> gen, Dsp.Envelope? defEnv = null)
    {
        int n = Math.Max(1, (int)Math.Round(dur * rate)); var o = new float[n]; var env = a.Env("env", defEnv ?? SoundEngine.FlatEnv);
        Dsp.Biquad? bq = null; Dsp.Curve? fc = null; double q = 0.707, gdb = 0;
        if (a.Obj("filter") is { } fo)
        {
            var fa = new Args(fo, a.Index, a.Op + ".filter", a.Rng);
            bq = new Dsp.Biquad(fa.Str("type", "lowpass", Dsp.FilterTypes), rate); fc = fa.Curve("freq", 1000, true); q = fa.Num("q", 0.707, 0.05, 40); gdb = fa.Num("gainDb", 0, -36, 36);
            bq.Set(fc.At(0, dur), q, gdb);
        }
        for (int i = 0; i < n; i++)
        {
            double tm = (double)i / rate, v = gen(i, tm) * env.At(tm, dur);
            if (bq != null) { if (!fc!.IsConstant && (i & 15) == 0) bq.Set(fc.At(tm, dur), q, gdb); v = bq.Process(v); }
            o[i] = (float)v;
        }
        return o;
    }

    private static void Place(Ctx c, Args a, float[] samples)
    {
        var bus = c.Bus(a.Str("into", "main"), a.Index, "into"); double g = a.Gain();
        foreach (double tm in Times(a)) SoundEngine.AddInto(c, bus, samples, tm, g);
    }

    private static float[] Reverb(float[] x, int rate, double room, double damp, double mix, double predelay)
    {
        int[] combs = [1557, 1617, 1491, 1422, 1277, 1356], aps = [556, 441, 341, 225];
        double scale = rate / 44100.0, g = 0.70 + 0.27 * room, d = damp * 0.7;
        var cl = combs.Select(n => new double[Math.Max(2, (int)(n * scale * (0.6 + 0.8 * room)))]).ToArray(); var cp = new int[cl.Length]; var cf = new double[cl.Length];
        var al = aps.Select(n => new double[Math.Max(2, (int)(n * scale))]).ToArray(); var ap = new int[al.Length];
        int pd = (int)(predelay * rate); var pl = new double[Math.Max(1, pd)]; int pp = 0;
        var o = new float[x.Length];
        for (int i = 0; i < x.Length; i++)
        {
            double inp = x[i]; if (pd > 0) { double tmp = pl[pp]; pl[pp] = inp; pp = (pp + 1) % pd; inp = tmp; }
            double sum = 0;
            for (int k = 0; k < cl.Length; k++)
            {
                double y = cl[k][cp[k]]; cf[k] = y * (1 - d) + cf[k] * d; cl[k][cp[k]] = inp * 0.25 + cf[k] * g; cp[k] = (cp[k] + 1) % cl[k].Length; sum += y;
            }
            double w = sum * 0.5;
            for (int k = 0; k < al.Length; k++)
            {
                double buf = al[k][ap[k]], y = -w + buf; al[k][ap[k]] = w + buf * 0.5; ap[k] = (ap[k] + 1) % al[k].Length; w = y;
            }
            o[i] = (float)(x[i] + w * mix);
        }
        return o;
    }
}
