using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Audio;

/// <summary>
/// Renders a sound recipe to samples. Same recipe, seed, params and style give the same samples every time:
/// randomness is PCG32 seeded from the recipe seed, the step index and the variant, and all maths goes through Dsp.
/// </summary>
public static class SoundEngine
{
    public const int EngineVersion = 1;
    public static readonly string[] Kinds = ["sfx", "sfx_variants", "loop", "ambience"];
    public static readonly string[] Categories = ["sfx", "ambience", "ui", "stinger"];
    public static readonly string[] LoopModes = ["none", "wrap", "crossfade"];
    private const int MaxDepth = 4;

    // ---------- validation ----------

    public static void Validate(SoundFile s)
    {
        if (!Ids.IsValid(s.Id)) throw new CommandException($"id: '{s.Id}' is not a valid id. Use lower_snake_case.");
        if (s.Engine != EngineVersion) throw new CommandException($"engine: this sound was written for engine {s.Engine}; this version of Gridsmith renders engine {EngineVersion}.");
        if (!Kinds.Contains(s.Output.Kind)) throw new CommandException($"output.kind: '{s.Output.Kind}' must be one of {string.Join(", ", Kinds)}.");
        if (!Categories.Contains(s.Category)) throw new CommandException($"category: '{s.Category}' must be one of {string.Join(", ", Categories)}.");
        bool loopKind = s.Output.Kind is "loop" or "ambience";
        if (loopKind && s.Output.Duration is null) throw new CommandException($"output.duration: required for kind '{s.Output.Kind}' (seconds, 0.5 to 120).");
        if (s.Output.Duration is { } d && (d < 0.05 || d > (loopKind ? 120 : 60))) throw new CommandException($"output.duration: {d} must be 0.05 to {(loopKind ? 120 : 60)} seconds.");
        if (s.Output.Kind == "sfx_variants" && s.Output.Count is { } c && (c < 1 || c > 16)) throw new CommandException("output.count: must be 1 to 16.");
        if (s.Loop is { } lp)
        {
            if (!LoopModes.Contains(lp.Mode)) throw new CommandException($"loop.mode: '{lp.Mode}' must be one of {string.Join(", ", LoopModes)}.");
            if (lp.CrossfadeMs is { } x && (x < 5 || x > 4000)) throw new CommandException("loop.crossfadeMs: must be 5 to 4000.");
            if (!loopKind && lp.Mode != "none") throw new CommandException($"loop: only kinds loop and ambience can loop (this is '{s.Output.Kind}').");
        }
        if (s.Volume is < 0 or > 1) throw new CommandException("volume: must be 0 to 1.");
        if (s.PitchJitter is < 0 or > 12) throw new CommandException("pitchJitter: must be 0 to 12 semitones.");
        if (s.Steps.Count == 0) throw new CommandException("steps: a sound needs at least one step. Call list_sound_ops.");
        for (int i = 0; i < s.Steps.Count; i++)
        {
            string op = s.Steps[i]["op"]?.GetValue<string>() ?? throw new CommandException($"steps[{i}].op: required.");
            if (!SoundOps.Table.TryGetValue(op, out var info)) throw new CommandException($"steps[{i}].op: '{op}' is not a sound operation. Call list_sound_ops for the list.");
            foreach (var k in s.Steps[i].Select(kv => kv.Key))
                if (k != "op" && !info.Keys.Contains(k) && !SoundOps.CommonKeys.Contains(k))
                    throw new CommandException($"steps[{i}].{k}: '{op}' has no argument '{k}'. Allowed: {string.Join(", ", info.Keys.Concat(SoundOps.CommonKeys).Distinct())}.");
        }
    }

    public static int VariantCount(SoundFile s) => s.Output.Kind == "sfx_variants" ? s.Output.Count ?? 4 : 1;

    // ---------- render ----------

    /// <param name="variant">0-based take number; each gets its own random stream.</param>
    public static SoundRender Render(SoundFile s, SoundStyle style, long? seed = null, IReadOnlyDictionary<string, JsonNode?>? paramOverrides = null, int variant = 0, Func<string, SoundFile?>? find = null)
    {
        Validate(s);
        var warnings = new List<string>();
        int rate = style.Rate;
        bool loopKind = s.Output.Kind is "loop" or "ambience";
        string mode = loopKind ? (s.Loop?.Mode ?? "wrap") : "none";
        double xfade = mode == "crossfade" ? (s.Loop?.CrossfadeMs ?? 300) / 1000.0 : 0;
        double dur = s.Output.Duration ?? 3.0;
        var ps = RecipeEngine.ResolveParams(new RecipeFile { Params = s.Params }, paramOverrides);
        var c = new Ctx(rate, (int)Math.Round((dur + xfade) * rate), mode == "wrap", seed ?? s.Seed, variant, style, find ?? SoundLibrary.Get, 0, warnings);
        c.Chain.Add(s.Id);
        float[] main = RunSteps(s, c, ps);

        if (mode == "crossfade")
        {
            int n = (int)Math.Round(dur * rate), xf = main.Length - n;
            var o = new float[n]; Array.Copy(main, o, n);
            for (int i = 0; i < xf && i < n; i++) { double w = (double)i / xf; o[i] = (float)(main[i] * Math.Sqrt(w) + main[n + i] * Math.Sqrt(1 - w)); }
            main = o;
        }
        else if (!loopKind) main = TrimTail(main, rate);

        // the project's sound style
        if (style.Brightness is { } br && Math.Abs(br) > 1e-6) main = TiltBrightness(main, rate, br, mode == "wrap");
        if (style.Grit is { } gr && gr > 0) main = Crush(main, Math.Max(4, 16 - (int)Math.Round(gr * 8)));
        if (style.Bits < 16) main = Crush(main, style.Bits);

        // hand adjustments sit above the recipe
        if (s.Overrides is { } ov)
        {
            if ((ov.TrimStartMs ?? 0) > 0 || (ov.TrimEndMs ?? 0) > 0)
            {
                int a = (int)((ov.TrimStartMs ?? 0) / 1000.0 * rate), b = (int)((ov.TrimEndMs ?? 0) / 1000.0 * rate);
                int len = Math.Max(rate / 100, main.Length - a - b);
                if (a + len <= main.Length) { var t = new float[len]; Array.Copy(main, a, t, 0, len); main = t; }
            }
            if (ov.GainDb is { } g && Math.Abs(g) > 1e-9) { double k = Dsp.FromDb(g); for (int i = 0; i < main.Length; i++) main[i] = (float)(main[i] * k); }
        }

        double peak = 0; foreach (var v in main) peak = Math.Max(peak, Math.Abs(v));
        if (peak > 0.999)
        {
            double k = 0.98 / peak; for (int i = 0; i < main.Length; i++) main[i] = (float)(main[i] * k);
            warnings.Add($"The mix peaked {Db(peak):0.0} dB over full scale and was scaled down. Add a normalize or limit step so it is under your control.");
        }
        return new SoundRender(main, rate, warnings, loopKind && mode != "none");
    }

    private static double Db(double lin) => lin <= 0 ? -120 : 20 * Math.Log10(lin);

    internal sealed class Ctx(int rate, int length, bool wrap, long seed, int variant, SoundStyle style, Func<string, SoundFile?> find, int depth, List<string> warnings)
    {
        public int Rate = rate; public int Length = length; public bool Wrap = wrap; public long Seed = seed; public int Variant = variant;
        public SoundStyle Style = style; public Func<string, SoundFile?> Find = find; public int Depth = depth; public List<string> Warnings = warnings;
        public Dictionary<string, float[]> Buses = new() { ["main"] = new float[length] };
        public HashSet<string> Chain = [];
        public float[] Bus(string name, int stepIndex, string field)
        {
            if (!Buses.TryGetValue(name, out var b)) { if (!Ids.IsValid(name)) throw new CommandException($"steps[{stepIndex}].{field}: '{name}' is not a valid bus name."); b = new float[Length]; Buses[name] = b; }
            return b;
        }
        /// <summary>The bus a processing step works on. It must already hold something, so a misspelt name is an error rather than a silent no-op.</summary>
        public float[] Existing(string name, int stepIndex)
            => Buses.TryGetValue(name, out var b) ? b : throw new CommandException($"steps[{stepIndex}].on: bus '{name}' has nothing in it yet. Buses so far: {string.Join(", ", Buses.Keys)}. Add a source with into: \"{name}\" before this step.");
        public Pcg32 Rng(int step) => new(unchecked((ulong)Seed * 0x9E3779B97F4A7C15UL + (ulong)Variant * 0xBF58476D1CE4E5B9UL + (ulong)(step + 1) * 0x94D049BB133111EBUL + (ulong)Depth * 0x2545F4914F6CDD1DUL), 54);
        public double Sec(int samples) => (double)samples / Rate;
    }

    private static float[] RunSteps(SoundFile s, Ctx c, Dictionary<string, JsonNode?> ps)
    {
        for (int i = 0; i < s.Steps.Count; i++)
        {
            var step = Substitute(s.Steps[i], ps, i);
            string op = step["op"]!.GetValue<string>();
            var a = new Args(step, i, op, c.Rng(i));
            try { SoundOps.Table[op].Run(c, a); }
            catch (InvalidCastException) { throw new CommandException($"steps[{i}]: an argument of '{op}' has the wrong type. See list_sound_ops for its example."); }
            catch (FormatException) { throw new CommandException($"steps[{i}]: an argument of '{op}' has the wrong type. See list_sound_ops for its example."); }
        }
        return c.Buses["main"];
    }

    private static JsonObject Substitute(JsonObject step, Dictionary<string, JsonNode?> p, int index)
    {
        JsonNode? Walk(JsonNode? n)
        {
            switch (n)
            {
                case JsonValue v when v.GetValueKind() == JsonValueKind.String && v.GetValue<string>().StartsWith('$'):
                    string name = v.GetValue<string>()[1..];
                    if (!p.TryGetValue(name, out var val)) throw new CommandException($"steps[{index}]: '${name}' is not a parameter of this sound. Known: {string.Join(", ", p.Keys)}.");
                    return val?.DeepClone();
                case JsonObject o: { var r = new JsonObject(); foreach (var (k, x) in o) r[k] = Walk(x); return r; }
                case JsonArray a: { var r = new JsonArray(); foreach (var x in a) r.Add(Walk(x)); return r; }
                default: return n?.DeepClone();
            }
        }
        return (JsonObject)Walk(step)!;
    }

    // ---------- argument reading ----------

    public sealed class Args(JsonObject o, int index, string op, Pcg32 rng)
    {
        public JsonObject Raw => o; public Pcg32 Rng => rng; public int Index => index; public string Op => op;
        public CommandException Bad(string field, string why) => new($"steps[{index}].{field}: {why}");
        public bool Has(string k) => o[k] != null;

        public double Num(string k, double def, double? min = null, double? max = null)
        {
            var n = o[k]; if (n == null) return def;
            double v = Value(n, k);
            if (min != null && v < min || max != null && v > max) throw Bad(k, $"{v:0.###} must be {(min?.ToString("0.###") ?? "up")} to {(max?.ToString("0.###") ?? "any")}.");
            return v;
        }
        /// <summary>A number, or {"rand":[min,max]} drawn from this step's random stream.</summary>
        public double Value(JsonNode n, string k)
        {
            if (n is JsonValue jv && jv.GetValueKind() == JsonValueKind.Number) return jv.GetValue<double>();
            if (n is JsonObject ro && ro["rand"] is JsonArray ra && ra.Count == 2) { double lo = ra[0]!.GetValue<double>(), hi = ra[1]!.GetValue<double>(); return lo + (hi - lo) * rng.NextDouble(); }
            throw Bad(k, "must be a number or {\"rand\":[min,max]}.");
        }
        public int Int(string k, int def, int? min = null, int? max = null) => (int)Math.Round(Num(k, def, min, max));
        public bool Bool(string k, bool def) => o[k] is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>() : def;
        public string Str(string k, string def, string[]? allowed = null)
        {
            if (o[k] == null) return def;
            string v = o[k] is JsonValue jv && jv.GetValueKind() == JsonValueKind.String ? jv.GetValue<string>() : throw Bad(k, "must be a string.");
            if (allowed != null && !allowed.Contains(v)) throw Bad(k, $"'{v}' must be one of {string.Join(", ", allowed)}.");
            return v;
        }
        public string? OptStr(string k) => o[k] == null ? null : Str(k, "");
        /// <summary>Linear gain from "gain" or "db".</summary>
        public double Gain(double def = 1)
        {
            double g = Num("gain", def, 0, 16);
            if (o["db"] != null) g *= Dsp.FromDb(Num("db", 0, -96, 24));
            return g;
        }
        public Dsp.Curve Curve(string k, double def, bool exp = false)
        {
            var n = o[k]; if (n == null) return Dsp.Curve.Const(def);
            switch (n)
            {
                case JsonValue: return Dsp.Curve.Const(Value(n, k));
                case JsonObject ob when ob["rand"] != null: return Dsp.Curve.Const(Value(n, k));
                case JsonObject ob when ob["from"] != null && ob["to"] != null:
                    return new Dsp.Curve(Value(ob["from"]!, k + ".from"), Value(ob["to"]!, k + ".to"), (ob["curve"]?.GetValue<string>() ?? (exp ? "exp" : "lin")) == "exp");
                case JsonArray arr when arr.Count > 0 && arr.All(x => x is JsonArray p && p.Count == 2):
                    var t = arr.Select(x => Value(((JsonArray)x!)[0]!, k)).ToArray(); var v = arr.Select(x => Value(((JsonArray)x!)[1]!, k)).ToArray();
                    for (int i = 1; i < t.Length; i++) if (t[i] < t[i - 1]) throw Bad(k, "breakpoint times must not go backwards.");
                    return new Dsp.Curve(t, v, exp);
                default: throw Bad(k, "must be a number, {\"from\":a,\"to\":b,\"curve\":\"exp\"|\"lin\"}, {\"rand\":[min,max]} or breakpoints [[seconds,value],...].");
            }
        }
        public Dsp.Envelope Env(string k, Dsp.Envelope def)
        {
            var n = o[k]; if (n == null) return def;
            if (n is JsonArray) return new Dsp.Envelope { Points = Curve(k, 1) };
            if (n is not JsonObject e) throw Bad(k, "must be {attack,decay,sustain,release,curve} or breakpoints [[seconds,level],...].");
            var r = new Dsp.Envelope { Attack = def.Attack, Decay = def.Decay, Sustain = def.Sustain, Release = def.Release, Linear = def.Linear };
            double F(string key, double cur) => e[key] == null ? cur : Value(e[key]!, k + "." + key);
            r.Attack = F("attack", r.Attack); r.Decay = F("decay", r.Decay); r.Sustain = Math.Clamp(F("sustain", r.Sustain), 0, 1); r.Release = F("release", r.Release);
            if (e["curve"] != null) r.Linear = e["curve"]!.GetValue<string>() == "lin";
            return r;
        }
        public JsonObject? Obj(string k) => o[k] as JsonObject;
        public JsonNode? Node(string k) => o[k];
    }

    // ---------- shared helpers used by ops ----------

    internal static readonly Dsp.Envelope FlatEnv = new() { Attack = 0.003, Decay = 0, Sustain = 1, Release = 0.005 };

    /// <summary>Adds src into bus at a start time (seconds). In a wrapping sound, anything past the end continues at the start.</summary>
    internal static void AddInto(Ctx c, float[] bus, float[] src, double at, double gain)
    {
        int off = (int)Math.Round(at * c.Rate);
        for (int j = 0; j < src.Length; j++)
        {
            int i = off + j;
            if (c.Wrap) { i %= bus.Length; if (i < 0) i += bus.Length; }
            else if (i < 0) continue; else if (i >= bus.Length) break;
            bus[i] += (float)(src[j] * gain);
        }
    }

    /// <summary>Applies an effect to a bus in place. In a wrapping sound the buffer is processed twice end to end and the second pass kept, so filter and delay state flows across the seam.</summary>
    internal static void Process(Ctx c, float[] bus, Func<float[], int, float[]> fn)
    {
        if (c.Wrap)
        {
            var r = fn(Dsp.Concat(bus, bus), bus.Length);
            Array.Copy(r, bus.Length, bus, 0, bus.Length);
        }
        else { var r = fn(bus, bus.Length); Array.Copy(r, bus, bus.Length); }
    }

    internal static float[] TrimTail(float[] x, int rate)
    {
        int last = x.Length - 1;
        while (last > 0 && Math.Abs(x[last]) < 0.0005f) last--;
        int n = Math.Min(x.Length, Math.Max(rate / 50, last + 1 + rate / 200));
        var o = new float[n]; Array.Copy(x, o, n);
        int fade = Math.Min(n, rate / 300);                    // 3 ms so the cut never clicks
        for (int i = 0; i < fade; i++) o[n - 1 - i] *= (float)i / fade;
        return o;
    }

    internal static float[] Crush(float[] x, int bits)
    {
        double steps = Dsp.Pow2(bits - 1);
        var o = new float[x.Length];
        for (int i = 0; i < x.Length; i++) o[i] = (float)(Math.Round(x[i] * steps) / steps);
        return o;
    }

    private static float[] TiltBrightness(float[] x, int rate, double brightness, bool wrap)
    {
        float[] Run(float[] buf)
        {
            var f = new Dsp.Biquad("highshelf", rate); f.Set(4000, 0.707, brightness * 9);
            var o = new float[buf.Length]; for (int i = 0; i < buf.Length; i++) o[i] = (float)f.Process(buf[i]); return o;
        }
        if (!wrap) return Run(x);
        var r = Run(Dsp.Concat(x, x)); var res = new float[x.Length]; Array.Copy(r, x.Length, res, 0, x.Length); return res;
    }

    /// <summary>Renders another sound as a short mono clip (used by scatter and call). It is never looped and never styled.</summary>
    internal static float[] RenderSub(Ctx parent, string id, ulong seed, Dictionary<string, JsonNode?>? overrides, int stepIndex)
    {
        if (parent.Depth + 1 > MaxDepth) throw new CommandException($"steps[{stepIndex}]: sounds call each other more than {MaxDepth} deep. Flatten them.");
        var sub = parent.Find(id) ?? throw new CommandException($"steps[{stepIndex}].sound: sound '{id}' does not exist. Call list_sound_recipes.");
        Validate(sub);
        if (parent.Chain.Contains(id)) throw new CommandException($"steps[{stepIndex}].sound: '{id}' would call itself ({string.Join(" > ", parent.Chain)} > {id}).");
        var ps = RecipeEngine.ResolveParams(new RecipeFile { Params = sub.Params }, overrides);
        double dur = sub.Output.Duration ?? 3.0;
        var c = new Ctx(parent.Rate, (int)Math.Round(dur * parent.Rate), false, unchecked((long)seed), 0, parent.Style, parent.Find, parent.Depth + 1, parent.Warnings);
        c.Chain.UnionWith(parent.Chain); c.Chain.Add(id);
        return TrimTail(RunSteps(sub, c, ps), parent.Rate);
    }
}
