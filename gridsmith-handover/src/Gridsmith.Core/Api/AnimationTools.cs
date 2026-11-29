using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

// Phase 8: animations. documentId is a character id throughout.
public sealed partial class ToolHost
{
    private CharacterFile CharOf(Args a, out string id)
    {
        var s = Need(); id = a.Str("documentId");
        return s.Project.Characters.GetValueOrDefault(id) ?? throw new ToolError("not_found", $"documentId: character '{id}' does not exist. Create one with create_character. Characters: {(s.Project.Characters.Count == 0 ? "(none)" : string.Join(", ", s.Project.Characters.Keys))}.", "documentId", s.Project.Characters.Keys);
    }

    private static string AnimName(Args a, string key = "animation") { string n = a.Str(key); if (!Animations.All.Any(x => x.Name == n)) throw new ToolError("invalid_argument", $"'{key}' is '{n}' but must be one of {string.Join(", ", Animations.All.Select(x => x.Name))}.", key, Animations.All.Select(x => x.Name)); return n; }

    private ToolResponse ListAnimationsTool(Args a)
    {
        var s = Need(); CharacterFile? c = a.Has("documentId") ? CharOf(a, out _) : null; var arr = new JsonArray();
        foreach (var info in Animations.All)
        {
            var o = new JsonObject { ["animation"] = info.Name, ["label"] = info.Label, ["group"] = info.Group, ["frames"] = info.Frames, ["loop"] = info.Loop, ["holdLast"] = info.HoldLast, ["facings"] = info.Group == "battle" ? "one side view (e for the party, w for mobs)" : "all eight" };
            if (c != null)
            {
                bool used = Animations.For(c.Kind).Contains(info.Name); o["usedByThisCharacter"] = used;
                var d = s.Project.Documents.GetValueOrDefault($"{c.Id}.{info.Name}"); o["built"] = d != null; if (d != null) o["frameCount"] = d.FrameCount; o["adjusted"] = s.Project.Motions.ContainsKey($"{c.Id}.{info.Name}");
            }
            arr.Add(o);
        }
        var data = new JsonObject { ["animations"] = arr, ["frameTotals"] = new JsonObject { ["player"] = Animations.TotalFrames("player"), ["woman"] = Animations.TotalFrames("woman"), ["townsfolk"] = Animations.TotalFrames("townsfolk"), ["mob"] = Animations.TotalFrames("mob") } };
        if (c != null) { data["kind"] = c.Kind; data["animationsForKind"] = new JsonArray(Animations.For(c.Kind).Select(x => (JsonNode?)x).ToArray()); }
        return new ToolResponse { Data = data };
    }

    private static MotionFile WithParams(MotionFile m, JsonObject? p)
    {
        if (p == null) return m;
        m.Params ??= new();
        foreach (var (k, v) in p)
        {
            if (k is not ("amplitude" or "bob" or "swing" or "stride")) throw new ToolError("invalid_argument", $"params: '{k}' is not a motion setting. Use amplitude, bob, swing or stride.", "params", ["amplitude", "bob", "swing", "stride"]);
            if (v == null || v.GetValueKind() != System.Text.Json.JsonValueKind.Number) throw new ToolError("invalid_argument", $"params.{k}: must be a number.", "params");
            double d = v.GetValue<double>(); if (d < 0 || d > 4) throw new ToolError("out_of_range", $"params.{k}: {d} must be 0 to 4 (1 is the template).", "params");
            m.Params[k] = d;
        }
        return m;
    }

    private IReadOnlyList<string>? BuiltFacings(Projects.Project p, CharacterFile c, string anim) => p.Documents.GetValueOrDefault($"{c.Id}.{anim}")?.Def.Sprite?.Facings;

    private ToolResponse AnimateTool(Args a)
    {
        var s = Need(); var c = CharOf(a, out var id); string which = a.Str("animation");
        var list = which == "all" ? Animations.For(c.Kind).ToList() : [AnimName(a)];
        var facings = a.Arr("facings")?.Select(x => x!.GetValue<string>()).ToList(); var prm = a.Obj("params"); var cmds = new List<Command>();
        foreach (var anim in list) if (prm != null) { var m = WithParams(Animator.MotionFor(s.Project, c, anim), prm); cmds.Add(new SaveMotionCommand(m)); }
        cmds.Add(new AnimateCommand(id, list, facings));
        s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand($"Animate {id}", cmds));
        var built = new JsonArray(); int frames = 0; var warnings = new List<string>();
        foreach (var anim in list) { var d = s.Project.GetDocument($"{id}.{anim}"); frames += d.FrameCount; built.Add(new JsonObject { ["animation"] = anim, ["documentId"] = d.Id, ["frames"] = d.FrameCount, ["tags"] = new JsonArray(d.Def.Tags!.Select(t => (JsonNode?)t.Name).ToArray()) }); foreach (var p in AnimationChecks.Check(s.Project, c, anim, facings == null ? null : facings)) if (p.Check is not ("stray_pixels" or "new_colours")) warnings.Add($"{anim} {p.Facing} frame {p.Frame}: {p.Check} - {p.Detail}"); }
        var r = new ToolResponse { Data = Ok(new JsonObject { ["characterId"] = id, ["built"] = built, ["totalFrames"] = frames, ["review"] = "Watch every facing before accepting: preview_animation shows frame strips." }, list.Select(x => $"{id}.{x}"), warnings.Distinct().Take(20)) };
        var first = list[0]; r.Images.Add(StripSheet(s.Project, c, first, facings?.Take(4).ToList() ?? Animations.FacingsFor(first, c.Kind).Take(4).ToList())); return r;
    }

    private ToolImage StripSheet(Projects.Project p, CharacterFile c, string anim, IReadOnlyList<string> facings)
    {
        var m = Animator.MotionFor(p, c, anim); var items = new List<(string, Img)>(); int cols = 0;
        foreach (var f in facings) { var fr = Animator.Frames(p, c, f, m); cols = Math.Max(cols, fr.Count); for (int i = 0; i < fr.Count; i++) items.Add(($"{f} {i}", fr[i])); }
        return SheetOf(p, $"{c.Id} {anim}", items, 2, Math.Max(1, cols));
    }

    private MotionFile EditableMotion(Projects.Project p, CharacterFile c, string anim) => TileJson.Clone(Animator.MotionFor(p, c, anim));

    private ToolResponse RebuildIfBuilt(Projects.Project p, CharacterFile c, string anim, JsonObject data, IEnumerable<string> changed)
    {
        var s = Need(); var cmds = new List<Command>(); var facings = BuiltFacings(p, c, anim);
        if (facings != null) { s.Execute(new AnimateCommand(c.Id, [anim], facings)); data["rebuilt"] = $"{c.Id}.{anim}"; } else data["rebuilt"] = false;
        var r = new ToolResponse { Data = Ok(data, changed) }; r.Images.Add(StripSheet(p, c, anim, (facings ?? Animations.FacingsFor(anim, c.Kind)).Take(3).ToList())); return r;
    }

    private ToolResponse SetMotionTool(Args a)
    {
        var s = Need(); var c = CharOf(a, out _); string anim = AnimName(a); var m = EditableMotion(s.Project, c, anim); var prm = a.Obj("params") ?? throw new ToolError("invalid_argument", "set_motion: 'params' is required: amplitude, bob, swing and/or stride (1 is the template).", "params");
        WithParams(m, prm);
        s.Execute(new SaveMotionCommand(m));
        return RebuildIfBuilt(s.Project, c, anim, new JsonObject { ["motionId"] = m.Id, ["params"] = System.Text.Json.JsonSerializer.SerializeToNode(m.Params) }, [m.Id]);
    }

    private ToolResponse AdjustPoseTool(Args a)
    {
        var s = Need(); var c = CharOf(a, out _); string anim = AnimName(a); string facing = a.Str("facing"); Facing.Require(facing, "facing"); int frame = a.Int("frame");
        var m = EditableMotion(s.Project, c, anim); string src = Facing.Source(facing);
        if (!m.Facings.ContainsKey(src)) { var from = m.Facings.ContainsKey("default") ? m.Facings["default"] : m.Facings.Values.First(); m.Facings[src] = TileJson.Clone(new MotionFile { Facings = new() { ["x"] = from } }).Facings["x"]; }
        var frames = m.Facings[src]; if (frame < 0 || frame >= frames.Count) throw new ToolError("out_of_range", $"adjust_pose: 'frame' is {frame} but {anim} has frames 0 to {frames.Count - 1}.", "frame");
        var names = (c.Source != null ? Rigging.Template(c.BodyType, "t") : Rigging.Template("humanoid", "t")).Parts.Select(x => x.Name).Append("body").ToList();
        foreach (var (name, v) in a.Obj("parts") ?? throw new ToolError("invalid_argument", "adjust_pose: 'parts' is required: {partName:{dx,dy,rotate}}.", "parts"))
        {
            if (!names.Contains(name)) throw new ToolError("not_found", $"adjust_pose: part '{name}' is not in the rig. Parts: {string.Join(", ", names)}.", "parts", names);
            var o = v as JsonObject ?? throw new ToolError("invalid_argument", $"adjust_pose: parts.{name} must be an object like {{dx, dy, rotate}}.", "parts");
            var mp = frames[frame].Parts.TryGetValue(name, out var ex) ? ex : new MotionPart();
            foreach (var (k, val) in o) { if (val == null) continue; double d = val.GetValue<double>(); switch (k) { case "dx": mp.Dx = d; break; case "dy": mp.Dy = d; break; case "rotate": mp.Rotate = d; break; default: throw new ToolError("invalid_argument", $"adjust_pose: parts.{name}.{k} is not a pose setting. Use dx, dy or rotate.", "parts", ["dx", "dy", "rotate"]); } }
            frames[frame].Parts[name] = mp;
        }
        s.Execute(new SaveMotionCommand(m));
        return RebuildIfBuilt(s.Project, c, anim, new JsonObject { ["motionId"] = m.Id, ["facing"] = facing, ["frame"] = frame }, [m.Id]);
    }

    private ToolResponse SetTimingTool(Args a)
    {
        var s = Need(); var c = CharOf(a, out _); string anim = AnimName(a); var m = EditableMotion(s.Project, c, anim); var ms = a.ArrReq("ms").Select(x => x!.GetValue<int>()).ToList();
        if (ms.Count != m.FrameCount) throw new ToolError("out_of_range", $"set_timing: 'ms' has {ms.Count} values but {anim} has {m.FrameCount} frames.", "ms");
        if (ms.Any(v => v < 10 || v > 2000)) throw new ToolError("out_of_range", "set_timing: each of 'ms' must be 10 to 2000.", "ms");
        foreach (var fl in m.Facings.Values) for (int i = 0; i < fl.Count; i++) fl[i].Ms = ms[i];
        s.Execute(new SaveMotionCommand(m));
        return RebuildIfBuilt(s.Project, c, anim, new JsonObject { ["motionId"] = m.Id, ["ms"] = new JsonArray(ms.Select(v => (JsonNode?)v).ToArray()) }, [m.Id]);
    }

    private ToolResponse PreviewAnimationTool(Args a)
    {
        var s = Need(); var c = CharOf(a, out _); string anim = AnimName(a); var facings = a.Arr("facings")?.Select(x => x!.GetValue<string>()).ToList() ?? Animations.FacingsFor(anim, c.Kind).Take(8).ToList();
        foreach (var f in facings) Facing.Require(f, "facings");
        var m = Animator.MotionFor(s.Project, c, anim); var r = new ToolResponse { Data = new JsonObject { ["animation"] = anim, ["facings"] = new JsonArray(facings.Select(x => (JsonNode?)x).ToArray()), ["ms"] = new JsonArray(Animator.Durations(m, facings[0]).Select(x => (JsonNode?)x).ToArray()), ["note"] = "One strip per facing. The last image is an onion skin of the first facing: the previous frame in red and the next in blue under the current one." } };
        r.Images.Add(StripSheet(s.Project, c, anim, facings));
        var fr = Animator.Frames(s.Project, c, facings[0], m); int cur = Math.Clamp(a.OptInt("frame") ?? Math.Min(1, fr.Count - 1), 0, fr.Count - 1);
        var (w, h) = CharacterRenderer.FrameSizeFor(s.Project, c); var rgba = new byte[w * h * 4];
        void Layer(Img im, byte tr, byte tg, byte tb, bool tint) { var px = im.ToRgba(s.Project.Theme); for (int i = 0; i < w * h; i++) if (px[i * 4 + 3] != 0) { rgba[i * 4] = tint ? (byte)((px[i * 4] + tr) / 2) : px[i * 4]; rgba[i * 4 + 1] = tint ? (byte)((px[i * 4 + 1] + tg) / 2) : px[i * 4 + 1]; rgba[i * 4 + 2] = tint ? (byte)((px[i * 4 + 2] + tb) / 2) : px[i * 4 + 2]; rgba[i * 4 + 3] = 255; } }
        Layer(fr[(cur - 1 + fr.Count) % fr.Count], 255, 60, 60, true); Layer(fr[(cur + 1) % fr.Count], 60, 60, 255, true); Layer(fr[cur], 0, 0, 0, false);
        r.Images.Add(new ToolImage { Label = $"onion skin {facings[0]} frame {cur}", Png = Previews.Render(rgba, w, h, null, Previews.ChooseScale(w, h, 6), false) });
        return r;
    }

    private ToolResponse CheckAnimationTool(Args a)
    {
        var s = Need(); var c = CharOf(a, out _); string anim = AnimName(a); var facings = a.Arr("facings")?.Select(x => x!.GetValue<string>()).ToList();
        var probs = AnimationChecks.Check(s.Project, c, anim, facings);
        return new ToolResponse { Data = new JsonObject { ["animation"] = anim, ["ok"] = probs.Count == 0, ["problems"] = new JsonArray(probs.Select(p => (JsonNode?)new JsonObject { ["check"] = p.Check, ["facing"] = p.Facing, ["frame"] = p.Frame, ["detail"] = p.Detail }).ToArray()) } };
    }
}
