using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Audio;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

/// <summary>Phase 12: procedural sound. Claude cannot listen, so every tool returns something it can read: measures, problems, a waveform and a spectrogram.</summary>
public sealed partial class ToolHost
{
    /// <summary>Raised by play_sound with (id, variant, loop, stop). A running app plays it; headless there is no listener.</summary>
    public event Action<string, int, bool, bool>? SoundRequested;

    private static JsonNode? NumNode(double v) => JsonValue.Create(v);

    // ---------- finding sounds ----------

    private SoundFile FindSoundOrThrow(string id, string field = "id")
    {
        var f = Session?.Project.FindSound(id) ?? (Session == null ? SoundLibrary.Get(id) : null);
        return f ?? throw new ToolError("not_found", $"{field}: sound '{id}' does not exist. Call list_sound_recipes. Library: {string.Join(", ", SoundLibrary.Ids())}.", field, SoundLibrary.Ids());
    }

    /// <summary>An inline recipe, or the sound named by id (project first, then the library).</summary>
    private SoundFile SoundArg(Args a, string idKey = "id")
    {
        if (a.Obj("recipe") is { } inline)
        {
            try { return SoundJson.Read(System.Text.Encoding.UTF8.GetBytes(inline.ToJsonString()), "recipe"); }
            catch (FormatException2 e) { throw new ToolError("invalid_argument", e.Message, "recipe"); }
        }
        return FindSoundOrThrow(a.Str(idKey), idKey);
    }

    private static Dictionary<string, JsonNode?>? ParamOverrides(Args a) => a.Obj("params")?.ToDictionary(kv => kv.Key, kv => kv.Value);

    private static void BakeParams(SoundFile s, IReadOnlyDictionary<string, JsonNode?> values)
    {
        foreach (var (k, v) in values)
        {
            if (s.Params == null || !s.Params.TryGetValue(k, out var def)) throw new ToolError("invalid_argument", $"params.{k}: this sound has no parameter '{k}'. Known: {string.Join(", ", (s.Params ?? []).Keys)}.", "params");
            def.Default = v?.DeepClone();
        }
    }

    private SoundStyle StyleNow => Session?.Project.SoundStyle ?? new SoundStyle();
    private Func<string, SoundFile?> Finder => Session != null ? Session.Project.FindSound : SoundLibrary.Get;

    private SoundRender RenderFor(SoundFile f, long? seed, IReadOnlyDictionary<string, JsonNode?>? ov, int variant)
    {
        try { return SoundEngine.Render(f, StyleNow, seed, ov, variant, Finder); }
        catch (CommandException e) { throw new ToolError("invalid_argument", e.Message); }
    }

    private JsonObject Report(SoundFile f, SoundRender r, int variant)
    {
        var m = SoundAnalysis.Analyze(r.Samples, r.Rate, r.Looped);
        var o = m.ToJson(); o["variant"] = variant;
        o["problems"] = new JsonArray(SoundChecks.Check(f, m).Select(p => (JsonNode?)new JsonObject { ["check"] = p.Check, ["detail"] = p.Detail }).ToArray());
        if (r.Warnings.Count > 0) o["renderWarnings"] = new JsonArray(r.Warnings.Distinct().Select(w => (JsonNode?)w).ToArray());
        return o;
    }

    // ---------- listing ----------

    private ToolResponse ListSoundOps(Args a)
    {
        string? group = a.Opt("group"); var groups = SoundOps.Table.Values.Select(o => o.Group).Distinct().ToList();
        if (group != null && !groups.Contains(group)) throw new ToolError("invalid_argument", $"group: '{group}' must be one of {string.Join(", ", groups)}.", "group", groups);
        var arr = new JsonArray(SoundOps.Table.Values.Where(o => group == null || o.Group == group).Select(o => (JsonNode?)new JsonObject
        {
            ["op"] = o.Name, ["group"] = o.Group, ["description"] = o.Doc, ["arguments"] = new JsonArray(o.Keys.Concat(SoundOps.CommonKeys).Distinct().Select(k => (JsonNode?)k).ToArray()), ["example"] = JsonNode.Parse(o.Example),
        }).ToArray());
        return new ToolResponse { Data = new JsonObject
        {
            ["ops"] = arr, ["groups"] = new JsonArray(groups.Select(g => (JsonNode?)g).ToArray()),
            ["materials"] = new JsonArray(SoundOps.Materials.Keys.Select(g => (JsonNode?)g).ToArray()),
            ["notes"] = "A sound is a list of steps on buses (default 'main'). Sources add audio at 'at' seconds for 'dur' seconds into a bus ('into'); filters and effects process a bus ('on'). Numbers may be {\"rand\":[min,max]} (drawn per step, seeded) and \"$name\" takes a parameter. Frequencies in Hz, times in seconds, levels in dB with 'db' or linear with 'gain'. Loops (kind loop or ambience) wrap events and effects round the end so the seam is continuous. Claude cannot hear: render_sound returns measures, problems and a spectrogram, and the user judges by ear (play_sound plays it in the app).",
            ["warnings"] = new JsonArray(),
        } };
    }

    private ToolResponse ListSoundRecipes(Args a)
    {
        string? q = a.Opt("query"); var arr = new JsonArray();
        JsonObject Row(SoundFile s, string source) => new()
        {
            ["id"] = s.Id, ["name"] = s.Name, ["source"] = source, ["kind"] = s.Output.Kind, ["category"] = s.Category, ["seconds"] = s.Output.Duration, ["variants"] = SoundEngine.VariantCount(s), ["seed"] = s.Seed,
            ["params"] = new JsonArray((s.Params ?? []).Select(kv => (JsonNode?)new JsonObject { ["name"] = kv.Key, ["type"] = kv.Value.Type, ["default"] = kv.Value.Default?.DeepClone(), ["min"] = kv.Value.Min, ["max"] = kv.Value.Max, ["values"] = kv.Value.Values == null ? null : new JsonArray(kv.Value.Values.Select(v => (JsonNode?)v).ToArray()), ["label"] = kv.Value.Label }).ToArray()),
        };
        bool Match(string id, string? name) => q == null || id.Contains(q, StringComparison.OrdinalIgnoreCase) || (name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
        foreach (var id in SoundLibrary.Ids()) { var s = SoundLibrary.Get(id)!; if (Match(id, s.Name)) arr.Add(Row(s, "library")); }
        if (Session != null) foreach (var s in Session.Project.Sounds.Values) if (Match(s.Id, s.Name)) arr.Add(Row(s, "project"));
        return new ToolResponse { Data = new JsonObject { ["sounds"] = arr, ["style"] = JsonSerializer.SerializeToNode(StyleNow, GsJson.Options), ["warnings"] = new JsonArray() } };
    }

    // ---------- save, render, look ----------

    private ToolResponse SaveSound(Args a)
    {
        var s = Need(); SoundFile sf;
        if (a.Obj("recipe") is { } inline)
        {
            try { sf = SoundJson.Read(System.Text.Encoding.UTF8.GetBytes(inline.ToJsonString()), "recipe"); }
            catch (FormatException2 e) { throw new ToolError("invalid_argument", e.Message, "recipe"); }
        }
        else sf = SoundJson.Clone(FindSoundOrThrow(a.Str("from"), "from"));      // a copy, never the shared library object
        if (a.Opt("id") is { } nid) sf.Id = nid;
        if (a.OptNum("seed") is { } sd) sf.Seed = (long)sd;
        if (a.Opt("category") is { } cat) sf.Category = cat;
        if (ParamOverrides(a) is { } ov) BakeParams(sf, ov);
        s.Execute(new SaveSoundCommand(sf, a.OptBool("overwrite") ?? false));
        var r = RenderFor(sf, null, null, 0);
        var resp = new ToolResponse { Data = Ok(new JsonObject { ["soundId"] = sf.Id, ["report"] = Report(sf, r, 0) }, [$"sound:{sf.Id}"]) };
        resp.Images.Add(new ToolImage { Label = $"{sf.Id} (variant 1)", Png = SoundImages.Sheet(r.Samples, r.Rate) });
        return resp;
    }

    private ToolResponse RenderSoundTool(Args a)
    {
        var f = SoundArg(a); long? seed = a.OptNum("seed") is { } sd ? (long)sd : null; var ov = ParamOverrides(a);
        int count = a.OptInt("count") ?? SoundEngine.VariantCount(f);
        if (count is < 1 or > 16) throw new ToolError("out_of_range", "count: must be 1 to 16.", "count");
        string view = a.OneOfOr("view", "both", "both", "waveform", "spectrogram");
        var reports = new JsonArray(); var resp = new ToolResponse();
        for (int v = 0; v < count; v++)
        {
            var r = RenderFor(f, seed, ov, v); reports.Add(Report(f, r, v));
            if (v < 4) resp.Images.Add(new ToolImage { Label = $"{f.Id} variant {v + 1} of {count}", Png = SoundImages.Sheet(r.Samples, r.Rate, view) });
        }
        resp.Data["soundId"] = f.Id; resp.Data["kind"] = f.Output.Kind; resp.Data["variants"] = reports;
        resp.Data["note"] = "Nothing was saved. Call save_sound to keep this, and play_sound so the user can listen. Judge by the problems list and the spectrogram, and ask the user to confirm by ear.";
        resp.Data["warnings"] = new JsonArray(); return resp;
    }

    private ToolResponse PreviewSoundTool(Args a)
    {
        var f = SoundArg(a); int variant = a.OptInt("variant") ?? 0; var r = RenderFor(f, a.OptNum("seed") is { } sd ? (long)sd : null, ParamOverrides(a), variant);
        string view = a.OneOfOr("view", "both", "both", "waveform", "spectrogram"); double? from = a.OptNum("from"), to = a.OptNum("to");
        if (from is < 0 || to is < 0 || from != null && to != null && to <= from) throw new ToolError("out_of_range", "from and to: seconds, 0 or more, with to after from.", "to");
        var resp = new ToolResponse { Data = new JsonObject { ["soundId"] = f.Id, ["variant"] = variant, ["seconds"] = Math.Round(r.Seconds, 3), ["warnings"] = new JsonArray() } };
        resp.Images.Add(new ToolImage { Label = $"{f.Id} variant {variant + 1}", Png = SoundImages.Sheet(r.Samples, r.Rate, view, from, to) });
        return resp;
    }

    private ToolResponse AnalyzeSoundTool(Args a)
    {
        var f = SoundArg(a); int variant = a.OptInt("variant") ?? 0; var r = RenderFor(f, a.OptNum("seed") is { } sd ? (long)sd : null, ParamOverrides(a), variant);
        var o = Report(f, r, variant); o["soundId"] = f.Id; o["warnings"] = new JsonArray(); return new ToolResponse { Data = o };
    }

    private ToolResponse CheckSoundTool(Args a)
    {
        var s = Need(); var ids = a.Arr("ids")?.Select(x => x!.GetValue<string>()).ToList() ?? s.Project.Sounds.Keys.ToList();
        var problems = new JsonArray(); int ok = 0;
        foreach (var id in ids)
        {
            var f = FindSoundOrThrow(id, "ids"); bool clean = true;
            for (int v = 0; v < SoundEngine.VariantCount(f); v++)
            {
                var r = RenderFor(f, null, null, v); var m = SoundAnalysis.Analyze(r.Samples, r.Rate, r.Looped);
                foreach (var p in SoundChecks.Check(f, m)) { clean = false; problems.Add(new JsonObject { ["id"] = id, ["variant"] = v, ["check"] = p.Check, ["detail"] = p.Detail }); }
            }
            if (clean) ok++;
        }
        return new ToolResponse { Data = new JsonObject { ["checked"] = ids.Count, ["clean"] = ok, ["problems"] = problems, ["warnings"] = new JsonArray() } };
    }

    private ToolResponse CompareSounds(Args a)
    {
        (SoundFile F, int V, SoundRender R) Pick(string key)
        {
            var n = a.Raw[key] ?? throw new ToolError("invalid_argument", $"compare_sounds: '{key}' is required (a sound id or {{id, variant?}}).", key);
            string id = n is JsonObject o ? o["id"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", $"{key}.id: required.", key) : n.GetValue<string>();
            int v = n is JsonObject o2 && o2["variant"] != null ? (int)o2["variant"]!.AsNum() : 0;
            var f = FindSoundOrThrow(id, key); return (f, v, RenderFor(f, null, null, v));
        }
        var A = Pick("a"); var B = Pick("b"); var ma = SoundAnalysis.Analyze(A.R.Samples, A.R.Rate, A.R.Looped); var mb = SoundAnalysis.Analyze(B.R.Samples, B.R.Rate, B.R.Looped);
        var resp = new ToolResponse { Data = new JsonObject
        {
            ["a"] = ma.ToJson(), ["b"] = mb.ToJson(),
            ["difference_b_minus_a"] = new JsonObject
            {
                ["seconds"] = Math.Round(mb.Seconds - ma.Seconds, 3), ["peakDb"] = Math.Round(mb.PeakDb - ma.PeakDb, 1), ["rmsDb"] = Math.Round(mb.RmsDb - ma.RmsDb, 1),
                ["centroidHz"] = (int)(mb.CentroidHz - ma.CentroidHz), ["onsets"] = mb.Onsets.Count - ma.Onsets.Count,
                ["brighter"] = mb.CentroidHz > ma.CentroidHz * 1.1 ? "b" : ma.CentroidHz > mb.CentroidHz * 1.1 ? "a" : "similar",
            },
            ["warnings"] = new JsonArray(),
        } };
        resp.Images.Add(new ToolImage { Label = $"a: {A.F.Id} variant {A.V + 1}", Png = SoundImages.Sheet(A.R.Samples, A.R.Rate, "both") });
        resp.Images.Add(new ToolImage { Label = $"b: {B.F.Id} variant {B.V + 1}", Png = SoundImages.Sheet(B.R.Samples, B.R.Rate, "both") });
        return resp;
    }

    private ToolResponse PlaySound(Args a)
    {
        bool stop = a.OptBool("stop") ?? false; string id = stop ? a.Opt("id") ?? "" : a.Str("id"); int variant = a.OptInt("variant") ?? 0; bool loop = a.OptBool("loop") ?? false;
        if (!stop) { var f = FindSoundOrThrow(id); if (variant < 0 || variant >= SoundEngine.VariantCount(f)) throw new ToolError("out_of_range", $"variant: must be 0 to {SoundEngine.VariantCount(f) - 1}.", "variant"); }
        bool heard = SoundRequested != null; SoundRequested?.Invoke(id, variant, loop, stop);
        return new ToolResponse { Data = new JsonObject
        {
            ["requested"] = heard, ["warnings"] = new JsonArray(heard ? [] : [(JsonNode?)"The Gridsmith app is not open, so nothing played. Ask the user to open the app and press Play in the Sound window, or publish the pack and listen in the game."]),
        } };
    }

    // ---------- editing a saved sound ----------

    private ToolResponse SetSoundParameters(Args a)
    {
        var s = Need(); string id = a.Str("id"); if (!s.Project.Sounds.ContainsKey(id)) throw new ToolError("not_found", $"id: sound '{id}' is not saved in this project. Call save_sound first (use from: to copy a library sound).", "id");
        var ov = ParamOverrides(a); double? seed = a.OptNum("seed"), vol = a.OptNum("volume"), pj = a.OptNum("pitchJitter"), gain = a.OptNum("gainDb"), ts = a.OptNum("trimStartMs"), te = a.OptNum("trimEndMs"); string? cat = a.Opt("category");
        if (ov == null && seed == null && vol == null && pj == null && gain == null && ts == null && te == null && cat == null) throw new ToolError("invalid_argument", "set_sound_parameters: give at least one of params, seed, category, volume, pitchJitter, gainDb, trimStartMs, trimEndMs.", "params");
        s.Execute(new EditSoundCommand(id, f =>
        {
            if (ov != null) { try { BakeParams(f, ov); } catch (ToolError e) { throw new CommandException(e.Message); } }
            if (seed != null) f.Seed = (long)seed; if (cat != null) f.Category = cat; if (vol != null) f.Volume = vol; if (pj != null) f.PitchJitter = pj;
            if (gain != null || ts != null || te != null) { f.Overrides ??= new SoundOverrides(); if (gain != null) f.Overrides.GainDb = gain; if (ts != null) f.Overrides.TrimStartMs = ts; if (te != null) f.Overrides.TrimEndMs = te; }
        }, "Set sound parameters of"));
        return SoundResult(s.Project.Sounds[id], [$"sound:{id}"]);
    }

    private ToolResponse SoundResult(SoundFile f, IEnumerable<string> changed)
    {
        var r = RenderFor(f, null, null, 0);
        var resp = new ToolResponse { Data = Ok(new JsonObject { ["soundId"] = f.Id, ["report"] = Report(f, r, 0) }, changed) };
        resp.Images.Add(new ToolImage { Label = f.Id, Png = SoundImages.Sheet(r.Samples, r.Rate) });
        return resp;
    }

    private ToolResponse SetSoundLoop(Args a)
    {
        var s = Need(); string id = a.Str("id"); string mode = a.OneOf("mode", SoundEngine.LoopModes); int? xf = a.OptInt("crossfadeMs");
        if (!s.Project.Sounds.ContainsKey(id)) throw new ToolError("not_found", $"id: sound '{id}' is not saved in this project. Call save_sound first.", "id");
        s.Execute(new EditSoundCommand(id, f => f.Loop = new SoundLoop { Mode = mode, CrossfadeMs = xf }, "Set loop of"));
        return SoundResult(s.Project.Sounds[id], [$"sound:{id}"]);
    }

    private ToolResponse SetSoundStyle(Args a)
    {
        var s = Need(); string? profile = a.Opt("profile"); double? br = a.OptNum("brightness"), grit = a.OptNum("grit"), room = a.OptNum("room");
        if (profile != null && !SoundStyle.Profiles.Contains(profile)) throw new ToolError("invalid_argument", $"profile: '{profile}' must be one of {string.Join(", ", SoundStyle.Profiles)}.", "profile", SoundStyle.Profiles);
        if (br is < -1 or > 1) throw new ToolError("out_of_range", "brightness: must be -1 to 1.", "brightness"); if (grit is < 0 or > 1) throw new ToolError("out_of_range", "grit: must be 0 to 1.", "grit"); if (room is < 0 or > 1) throw new ToolError("out_of_range", "room: must be 0 to 1.", "room");
        if (profile == null && br == null && grit == null && room == null) throw new ToolError("invalid_argument", "set_sound_style: give at least one of profile, brightness, grit, room.", "profile");
        s.Execute(new SetProjectInfoCommand(i => { i.Sound ??= new SoundStyle(); if (profile != null) i.Sound.Profile = profile; if (br != null) i.Sound.Brightness = br; if (grit != null) i.Sound.Grit = grit; if (room != null) i.Sound.Room = room; }, "Set sound style"));
        var data = Ok(new JsonObject { ["style"] = JsonSerializer.SerializeToNode(s.Project.SoundStyle, GsJson.Options), ["sampleRate"] = s.Project.SoundStyle.Rate }, ["project"]);
        if (a.Opt("previewId") is { } pid) { var f = FindSoundOrThrow(pid, "previewId"); data["preview"] = Report(f, RenderFor(f, null, null, 0), 0); }
        return new ToolResponse { Data = data };
    }
}
