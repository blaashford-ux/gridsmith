using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Recipes;

/// <summary>The per-project look every op reads: light direction, outline treatment, shade steps and detail.</summary>
public sealed class StyleSheet
{
    public string Light { get; init; } = "top_left";
    public string Outline { get; init; } = "ink";          // ink: one dark colour; selective: darker shade of the neighbour; none
    public int ShadeSteps { get; init; } = 4;              // reference ramp length for levels
    public string Detail { get; init; } = "normal";        // low | normal | high

    public static StyleSheet From(StyleInfo? s) => s == null ? new StyleSheet() : new StyleSheet { Light = s.Light ?? "top_left", Outline = s.Outline ?? "ink", ShadeSteps = s.ShadeSteps ?? 4, Detail = s.Detail ?? "normal" };

    /// <summary>Unit vector pointing toward the light, y down.</summary>
    public (double X, double Y) LightVector() => Light switch
    {
        "top_left" => (-0.6, -0.8), "top_right" => (0.6, -0.8), "left" => (-1, 0), "right" => (1, 0), "top" => (0, -1), "bottom" => (0, 1), _ => (-0.6, -0.8),
    };
}

public sealed class RecipeLayer
{
    public byte[] Mat;     // 0 = empty, 1..N material index, 255 = raw colour
    public byte[] Lvl;     // level, or raw colour index
    public RecipeLayer(int n) { Mat = new byte[n]; Lvl = new byte[n]; }
    public RecipeLayer Clone() { var l = new RecipeLayer(Mat.Length); Array.Copy(Mat, l.Mat, Mat.Length); Array.Copy(Lvl, l.Lvl, Lvl.Length); return l; }
}

public delegate RecipeFile? RecipeResolver(string id);

/// <summary>Everything an op can touch while a recipe runs on one canvas. Colours only appear at the end, so one recipe works under any theme.</summary>
public sealed class RecipeContext
{
    public int W { get; }
    public int H { get; }
    public bool Tileable { get; }
    public int Variant { get; }
    public int Frame { get; }
    public int FrameCount { get; }
    public long Seed { get; }
    public Theme Theme { get; }
    public StyleSheet Style { get; }
    public RecipeResolver? Resolver { get; init; }
    public int Depth { get; init; }
    public List<string> Warnings { get; } = [];
    public int Step { get; set; }
    public Dictionary<string, bool[]> Areas { get; } = new();
    public Dictionary<string, RecipeLayer> Layers { get; } = new() { ["main"] = null! };
    public string CurrentLayerName { get; set; } = "main";
    public bool[]? Mask { get; set; }
    public List<string> Materials { get; } = [];
    public List<string> RawColors { get; } = [];
    public (double X, double Y)? LightOverride { get; set; }

    public RecipeContext(int w, int h, bool tileable, int variant, int frame, int frameCount, long seed, Theme theme, StyleSheet style)
    {
        W = w; H = h; Tileable = tileable; Variant = variant; Frame = frame; FrameCount = frameCount; Seed = seed; Theme = theme; Style = style;
        Layers["main"] = new RecipeLayer(w * h);
    }

    public RecipeLayer Cur => Layers[CurrentLayerName];
    public (double X, double Y) LightVec => LightOverride ?? Style.LightVector();

    /// <summary>Same recipe + seed + step + variant always gives the same generator.</summary>
    public Pcg32 Rng(int salt = 0)
    {
        ulong h = (ulong)Seed * 0x9E3779B97F4A7C15UL ^ ((ulong)(Step + 1) << 32) ^ ((ulong)Variant << 16) ^ (ulong)salt * 0xBF58476D1CE4E5B9UL;
        h ^= h >> 31; h *= 0x94D049BB133111EBUL; h ^= h >> 29;
        return new Pcg32(h, (ulong)(Step * 2 + 1));
    }

    public static readonly Dictionary<string, string[]> Fallbacks = new()
    {
        ["pine"] = ["foliage", "grass"], ["foliage"] = ["grass", "pine"], ["grass"] = ["foliage"], ["bark"] = ["wood", "dirt"], ["wood"] = ["bark", "dirt"],
        ["moss"] = ["foliage", "grass"], ["dirt"] = ["wood", "stone"], ["stone"] = ["metal", "dirt"], ["water"] = ["stone"], ["cloth"] = ["wood"], ["skin"] = ["dirt"], ["hair"] = ["wood", "dirt"],
    };

    private readonly Dictionary<string, string> _resolved = new();
    /// <summary>Material name as the theme knows it. A missing one falls back by name, then by nearest colour, and is reported.</summary>
    public string ResolveMaterial(string name)
    {
        if (_resolved.TryGetValue(name, out var r)) return r;
        string result = name;
        if (!Theme.File.Ramps.ContainsKey(name))
        {
            string? alt = Fallbacks.TryGetValue(name, out var list) ? list.FirstOrDefault(Theme.File.Ramps.ContainsKey) : null;
            alt ??= Theme.Materials.FirstOrDefault(m => m != "outline") ?? throw new CommandException($"material: theme '{Theme.Id}' has no ramps at all.");
            Warnings.Add($"material '{name}' is not in theme '{Theme.Id}'; used '{alt}' instead.");
            result = alt;
        }
        _resolved[name] = result;
        return result;
    }

    public byte MatIndex(string name)
    {
        string m = ResolveMaterial(name);
        int i = Materials.IndexOf(m); if (i < 0) { Materials.Add(m); i = Materials.Count - 1; }
        if (i >= 250) throw new CommandException("recipe: more than 250 materials in one recipe.");
        return (byte)(i + 1);
    }

    public static int RefLen(string material) => material is "foliage" or "pine" or "dirt" or "water" or "stone" or "wood" ? 5 : 4;

    /// <summary>Level counts from darkest; ramps of other lengths are sampled proportionally.</summary>
    public string ColorFor(byte mat, int level)
    {
        string m = Materials[mat - 1]; var ramp = Theme.Ramp(m);
        int rl = Math.Max(2, Math.Min(RefLen(m), Style.ShadeSteps > 4 ? Style.ShadeSteps : RefLen(m)));
        level = Math.Max(0, level);
        int idx = ramp.Count == rl ? Math.Min(level, ramp.Count - 1) : (int)Math.Round(Math.Min(level, rl - 1) * (ramp.Count - 1.0) / (rl - 1.0), MidpointRounding.AwayFromZero);
        return ramp[Math.Clamp(idx, 0, ramp.Count - 1)];
    }

    public bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public int Wrap(int v, int n) => ((v % n) + n) % n;

    public bool Allowed(int x, int y) => Mask == null || Mask[y * W + x];

    /// <summary>Writes one pixel (material, level), honouring the active mask. In tileable recipes coordinates wrap.</summary>
    public void Set(int x, int y, string material, int level) => SetIdx(x, y, MatIndex(material), level);
    public void SetIdx(int x, int y, byte mat, int level)
    {
        if (Tileable) { x = Wrap(x, W); y = Wrap(y, H); } else if (!In(x, y)) return;
        if (!Allowed(x, y)) return;
        var l = Cur; int i = y * W + x; l.Mat[i] = mat; l.Lvl[i] = (byte)Math.Clamp(level, 0, 250);
    }
    public void SetRaw(int x, int y, string colorId)
    {
        if (!In(x, y) || !Allowed(x, y)) return;
        int ci = RawColors.IndexOf(colorId); if (ci < 0) { RawColors.Add(colorId); ci = RawColors.Count - 1; }
        var l = Cur; int i = y * W + x; l.Mat[i] = 255; l.Lvl[i] = (byte)ci;
    }
    public bool Filled(int x, int y) => (Tileable ? Cur.Mat[Wrap(y, H) * W + Wrap(x, W)] : In(x, y) ? Cur.Mat[y * W + x] : (byte)0) != 0;
    public (byte Mat, int Lvl) Get(int x, int y)
    {
        if (Tileable) { x = Wrap(x, W); y = Wrap(y, H); } else if (!In(x, y)) return (0, 0);
        int i = y * W + x; return (Cur.Mat[i], Cur.Lvl[i]);
    }
    public void Clear(int x, int y) { if (In(x, y) && Allowed(x, y)) { Cur.Mat[y * W + x] = 0; Cur.Lvl[y * W + x] = 0; } }

    public string?[] Flatten()
    {
        var res = new string?[W * H];
        foreach (var l in Layers.Values)
            for (int i = 0; i < res.Length; i++)
            {
                if (l.Mat[i] == 0) continue;
                res[i] = l.Mat[i] == 255 ? RawColors[l.Lvl[i]] : ColorFor(l.Mat[i], l.Lvl[i]);
            }
        return res;
    }
}

/// <summary>Typed access to one step's arguments with errors that name the step, the field and the valid range.</summary>
public static class JsonNum
{
    /// <summary>A number from any JsonNode, whether it came from parsed text or was built from a C# int.</summary>
    public static double AsNum(this JsonNode n) => n is JsonValue v && v.TryGetValue(out double d) ? d : n is JsonValue v2 && v2.TryGetValue(out int i) ? i : n is JsonValue v3 && v3.TryGetValue(out long l) ? l : double.Parse(n.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class StepArgs(JsonObject o, int index, string op)
{
    public JsonObject Raw => o;
    public int Index => index;
    private string F(string k) => $"steps[{index}] ({op}).{k}";
    public bool Has(string k) => o.ContainsKey(k) && o[k] != null;
    public string Str(string k, string? d = null)
    {
        if (!Has(k)) return d ?? throw new CommandException($"{F(k)}: required.");
        return o[k]!.GetValueKind() == JsonValueKind.String ? o[k]!.GetValue<string>() : throw new CommandException($"{F(k)}: must be a string.");
    }
    public double Num(string k, double? d = null, double? min = null, double? max = null)
    {
        double v;
        if (!Has(k)) v = d ?? throw new CommandException($"{F(k)}: required (a number).");
        else if (o[k]!.GetValueKind() != JsonValueKind.Number) throw new CommandException($"{F(k)}: must be a number (got {o[k]}).");
        else v = o[k]!.AsNum();
        if (min != null && v < min || max != null && v > max) throw new CommandException($"{F(k)}: {v} must be {(min != null ? min.ToString() : "-inf")} to {(max != null ? max.ToString() : "inf")}.");
        return v;
    }
    public int Int(string k, int? d = null, int? min = null, int? max = null) => (int)Math.Round(Num(k, d, min, max));
    public bool Bool(string k, bool d = false) => Has(k) ? (o[k]!.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? o[k]!.GetValue<bool>() : throw new CommandException($"{F(k)}: must be true or false.")) : d;
    public int[]? Ints(string k, int count)
    {
        if (!Has(k)) return null;
        if (o[k] is not JsonArray a || a.Count != count || a.Any(x => x == null || x.GetValueKind() != JsonValueKind.Number)) throw new CommandException($"{F(k)}: must be an array of {count} numbers.");
        return a.Select(x => (int)Math.Round(x!.AsNum())).ToArray();
    }
    public List<double>? Nums(string k) => o[k] is JsonArray a ? a.Select(x => x!.AsNum()).ToList() : null;
    public List<(double X, double Y)> Points(string k, int min = 2)
    {
        if (o[k] is not JsonArray a || a.Count < min) throw new CommandException($"{F(k)}: required, an array of at least {min} [x, y] points.");
        var res = new List<(double, double)>();
        for (int i = 0; i < a.Count; i++) { if (a[i] is not JsonArray p || p.Count != 2) throw new CommandException($"{F(k)}[{i}]: must be [x, y]."); res.Add((p[0]!.AsNum(), p[1]!.AsNum())); }
        return res;
    }
    public string[]? Strs(string k) => o[k] is JsonArray a ? a.Select(x => x!.GetValue<string>()).ToArray() : null;
    public CommandException Err(string k, string msg) => new($"{F(k)}: {msg}");
}

public sealed record RecipeVariant(int W, int H, string?[] Colors, int DurationMs);
public sealed class RecipeResult
{
    public RecipeFile Recipe { get; init; } = new();
    public List<RecipeVariant> Variants { get; } = [];
    public List<string> Warnings { get; } = [];
    public string Kind => Recipe.Output.Kind;
}

public static class RecipeEngine
{
    /// <summary>Resolves "$name" values using the recipe's params and the caller's overrides. Validates types and ranges.</summary>
    public static Dictionary<string, JsonNode?> ResolveParams(RecipeFile r, IReadOnlyDictionary<string, JsonNode?>? overrides)
    {
        var res = new Dictionary<string, JsonNode?>();
        foreach (var (name, def) in r.Params ?? [])
        {
            var v = overrides != null && overrides.TryGetValue(name, out var o) ? o : def.Default;
            switch (def.Type)
            {
                case "int" or "number":
                    if (v == null || v.GetValueKind() != JsonValueKind.Number) throw new CommandException($"params.{name}: must be a number (got {v?.ToJsonString() ?? "nothing"}).");
                    double d = v.AsNum();
                    if (def.Min != null && d < def.Min || def.Max != null && d > def.Max) throw new CommandException($"params.{name}: {d} must be {def.Min} to {def.Max}.");
                    if (def.Type == "int" && d != Math.Floor(d)) throw new CommandException($"params.{name}: must be a whole number.");
                    break;
                case "bool": if (v == null || v.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False)) throw new CommandException($"params.{name}: must be true or false."); break;
                case "enum": if (v == null || def.Values?.Contains(v.GetValue<string>()) != true) throw new CommandException($"params.{name}: must be one of {string.Join(", ", def.Values ?? [])}."); break;
                case "material": if (v == null || v.GetValueKind() != JsonValueKind.String) throw new CommandException($"params.{name}: must be a material name."); break;
            }
            res[name] = v?.DeepClone();
        }
        if (overrides != null) foreach (var k in overrides.Keys) if (!res.ContainsKey(k)) throw new CommandException($"params.{k}: this recipe has no parameter '{k}'. Known: {string.Join(", ", (r.Params ?? []).Keys)}.");
        return res;
    }

    private static JsonObject Substitute(JsonObject step, Dictionary<string, JsonNode?> p, int index)
    {
        JsonNode? Walk(JsonNode? n)
        {
            switch (n)
            {
                case JsonValue v when v.GetValueKind() == JsonValueKind.String && v.GetValue<string>().StartsWith('$'):
                    string name = v.GetValue<string>()[1..];
                    if (!p.TryGetValue(name, out var val)) throw new CommandException($"steps[{index}]: '${name}' is not a parameter of this recipe. Known: {string.Join(", ", p.Keys)}.");
                    return val?.DeepClone();
                case JsonObject o: { var c = new JsonObject(); foreach (var (k, x) in o) c[k] = Walk(x); return c; }
                case JsonArray a: { var c = new JsonArray(); foreach (var x in a) c.Add(Walk(x)); return c; }
                default: return n?.DeepClone();
            }
        }
        return (JsonObject)Walk(step)!;
    }

    public static void Validate(RecipeFile r)
    {
        if (!Ids.IsValid(r.Id)) throw new CommandException($"id: '{r.Id}' is not a valid id.");
        if (r.Size.Length != 2 || r.Size[0] < 1 || r.Size[1] < 1 || r.Size[0] > 1024 || r.Size[1] > 1024) throw new CommandException("size: must be [w, h], each 1 to 1024.");
        if (r.Steps.Count == 0) throw new CommandException("steps: needs at least one step.");
        if (r.Output.Kind is not ("image" or "tile_variants" or "terrain16" or "frames" or "object")) throw new CommandException($"output.kind: '{r.Output.Kind}' must be image, tile_variants, terrain16, frames or object.");
        for (int i = 0; i < r.Steps.Count; i++)
        {
            string op = r.Steps[i]["op"]?.GetValue<string>() ?? throw new CommandException($"steps[{i}].op: required.");
            if (!RecipeJson.SchemaOps.Contains(op)) throw new CommandException($"steps[{i}].op: '{op}' is not a recipe operation. Call list_recipe_ops for the list.");
            if (!RecipeOps.Table.ContainsKey(op)) throw new CommandException($"steps[{i}].op: '{op}' is part of the format but is not available in this version of Gridsmith. Available: {string.Join(", ", RecipeOps.Table.Keys)}.");
        }
    }

    public static RecipeResult Run(RecipeFile recipe, Theme theme, StyleInfo? style = null, long? seedOverride = null, IReadOnlyDictionary<string, JsonNode?>? paramOverrides = null,
        int? count = null, RecipeResolver? resolver = null, int depth = 0, CancellationToken ct = default, IProgress<double>? progress = null)
    {
        Validate(recipe);
        if (depth > 8) throw new CommandException("call: recipes call each other more than 8 levels deep.");
        var p = ResolveParams(recipe, paramOverrides);
        var steps = recipe.Steps.Select((s, i) => Substitute(s, p, i)).ToList();
        var result = new RecipeResult { Recipe = recipe };
        string kind = recipe.Output.Kind;
        int perTile = kind is "tile_variants" or "terrain16" ? Math.Max(1, recipe.Output.Frames ?? 1) : 1;
        int tiles = kind switch { "tile_variants" => count ?? recipe.Output.Count ?? 1, "frames" => count ?? recipe.Output.Count ?? 4, "terrain16" => 16, _ => count ?? 1 };
        int n = tiles * perTile;
        if (n < 1 || n > 1024) throw new CommandException($"count: {n} must be 1 to 1024 (variants times frames).");
        long seed = seedOverride ?? recipe.Seed;
        for (int v = 0; v < n; v++)
        {
            ct.ThrowIfCancellationRequested();
            bool frames = kind == "frames";
            int variant = frames ? 0 : v / perTile, frame = frames ? v : v % perTile, frameCount = frames ? n : perTile;
            var ctx = new RecipeContext(recipe.Size[0], recipe.Size[1], recipe.Tileable ?? false, variant, frame, frameCount, seed, theme, StyleSheet.From(style)) { Resolver = resolver, Depth = depth };
            RunSteps(ctx, steps);
            result.Variants.Add(new RecipeVariant(ctx.W, ctx.H, ctx.Flatten(), recipe.Output.Ms ?? 100));
            foreach (var w in ctx.Warnings.Distinct()) if (!result.Warnings.Contains(w)) result.Warnings.Add(w);
            progress?.Report((v + 1.0) / n);
        }
        return result;
    }

    public static void RunSteps(RecipeContext ctx, IReadOnlyList<JsonObject> steps)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            ctx.Step = i + ctx.Depth * 1000;
            var s = steps[i]; string op = s["op"]!.GetValue<string>();
            var def = RecipeOps.Table[op];
            var a = new StepArgs(s, i, op);
            string? into = s["into"]?.GetValue<string>(), maskName = s["mask"]?.GetValue<string>(), id = s["id"]?.GetValue<string>();
            string prevLayer = ctx.CurrentLayerName;
            if (into != null) { if (!ctx.Layers.ContainsKey(into)) ctx.Layers[into] = new RecipeLayer(ctx.W * ctx.H); ctx.CurrentLayerName = into; }
            ctx.Mask = null;
            if (maskName != null)
            {
                bool inv = maskName.StartsWith('!'); string mn = inv ? maskName[1..] : maskName;
                if (!ctx.Areas.TryGetValue(mn, out var area)) throw new CommandException($"steps[{i}] ({op}).mask: no earlier step has id '{mn}'. Known: {string.Join(", ", ctx.Areas.Keys)}.");
                ctx.Mask = inv ? area.Select(b => !b).ToArray() : area;
            }
            var before = id != null ? (byte[])ctx.Cur.Mat.Clone() : null; var beforeL = id != null ? (byte[])ctx.Cur.Lvl.Clone() : null;
            def.Run(ctx, a);
            if (id != null && def.SetsOwnArea == false)
            {
                var area = new bool[ctx.W * ctx.H];
                for (int k = 0; k < area.Length; k++) area[k] = ctx.Cur.Mat[k] != 0 && (ctx.Cur.Mat[k] != before![k] || ctx.Cur.Lvl[k] != beforeL![k]);
                ctx.Areas[id] = area;
            }
            ctx.Mask = null; ctx.CurrentLayerName = prevLayer;
        }
    }
}
