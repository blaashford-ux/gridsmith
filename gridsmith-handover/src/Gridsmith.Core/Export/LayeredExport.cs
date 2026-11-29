using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Export;

public sealed record LayerAsset(string Id, string Type, List<(string Path, byte[] Bytes)> Files, JsonObject Entry);

/// <summary>Layered character export: one sheet set per item (body, hair, outfit, accessory) with the same frame order, tags and durations, swappable roles in reserved key colours (export-pack.md).</summary>
public static class LayeredExport
{
    public static readonly string[] Sets = ["field", "tool", "battle"];
    public static string SetOf(string anim) => Animations.Get(anim).Group switch { "battle" => "battle", "tool" => "tool", _ => "field" };
    private static string Sha(byte[] b) => "sha256:" + Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    public static string GameSlot(PieceFile pc) => RandomCharacters.GameSlot(pc.Slot);

    private sealed record FrameRef(string Tag, string Anim, string Facing, int Index, int Ms, List<string> Events);

    private static List<FrameRef> Plan(Project p, CharacterFile reference, string set)
    {
        var res = new List<FrameRef>();
        foreach (var anim in Animations.For(reference.Kind).Where(a => SetOf(a) == set))
        {
            var m = Animator.MotionFor(p, reference, anim);
            foreach (var f in Animations.FacingsFor(anim, reference.Kind))
            {
                var frames = Animator.FramesOf(m, f);
                for (int i = 0; i < frames.Count; i++) res.Add(new FrameRef(Animations.TagFor(anim, f), anim, f, i, frames[i].Ms, frames[i].Events ?? []));
            }
        }
        return res;
    }

    /// <summary>Several frames as one PNG sheet (16 to a row) and Aseprite "array" JSON.</summary>
    public static (byte[] Png, JsonObject Json) Sheet(IReadOnlyList<byte[]> rgba, int fw, int fh, IReadOnlyList<int> ms, IReadOnlyList<(string Tag, int From, int To)> tags, string image)
    {
        int cols = Math.Min(16, Math.Max(1, rgba.Count)), rows = (rgba.Count + cols - 1) / cols; int sw = cols * fw, sh = rows * fh; var sheet = new byte[sw * sh * 4]; var jf = new JsonArray();
        for (int i = 0; i < rgba.Count; i++)
        {
            int x0 = i % cols * fw, y0 = i / cols * fh;
            for (int y = 0; y < fh; y++) Buffer.BlockCopy(rgba[i], y * fw * 4, sheet, ((y0 + y) * sw + x0) * 4, fw * 4);
            jf.Add(new JsonObject { ["filename"] = i.ToString(), ["frame"] = new JsonObject { ["x"] = x0, ["y"] = y0, ["w"] = fw, ["h"] = fh }, ["rotated"] = false, ["trimmed"] = false,
                ["spriteSourceSize"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = fw, ["h"] = fh }, ["sourceSize"] = new JsonObject { ["w"] = fw, ["h"] = fh }, ["duration"] = ms[i] });
        }
        var meta = new JsonObject { ["app"] = "Gridsmith", ["version"] = "1", ["image"] = image, ["format"] = "RGBA8888", ["size"] = new JsonObject { ["w"] = sw, ["h"] = sh }, ["scale"] = "1",
            ["frameTags"] = new JsonArray(tags.Select(t => (JsonNode?)new JsonObject { ["name"] = t.Tag, ["from"] = t.From, ["to"] = t.To, ["direction"] = "forward" }).ToArray()) };
        return (Png.WriteRgba(sw, sh, sheet), new JsonObject { ["frames"] = jf, ["meta"] = meta });
    }

    private static List<(string, int, int)> TagsOf(IReadOnlyList<FrameRef> plan)
    {
        var tags = new List<(string, int, int)>();
        for (int i = 0; i < plan.Count; i++) { if (tags.Count > 0 && tags[^1].Item1 == plan[i].Tag) tags[^1] = (plan[i].Tag, tags[^1].Item2, i); else tags.Add((plan[i].Tag, i, i)); }
        return tags;
    }

    public static void CheckKeys(Project p)
    {
        foreach (var role in SwapRoles.All) foreach (var k in SwapRoles.Keys(role))
            if (p.Theme.File.Colors.Any(c => c.Hex.Equals(k, StringComparison.OrdinalIgnoreCase))) throw new CommandException($"theme: the reserved key colour {k} (for the {role} swap) is also a colour of this theme, so swapped sheets would be ambiguous. Change that theme colour.");
    }

    /// <summary>Everything to publish for these characters: layer assets (bodies and pieces) for the layered ones, one baked sheet per mob.</summary>
    public static List<LayerAsset> Build(Project p, IReadOnlyList<CharacterFile> characters)
    {
        var res = new List<LayerAsset>(); var (fw, fh) = CharacterRenderer.FrameSize(p);
        var layered = characters.Where(c => c.Source == null).ToList();
        if (layered.Count > 0) CheckKeys(p);
        var pieceEntries = new Dictionary<string, (PieceFile Piece, List<(string Path, byte[] Bytes)> Files, JsonObject Sheets, List<string> Bodies, JsonObject Order, HashSet<string> Roles)>();
        foreach (var grp in layered.GroupBy(c => c.Body))
        {
            string bodyId = grp.Key; var reference = grp.OrderByDescending(c => Animations.For(c.Kind).Count).First();
            var sets = Sets.Where(s => Animations.For(reference.Kind).Any(a => SetOf(a) == s)).ToList();
            var items = grp.SelectMany(c => c.Pieces).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            var bodyFiles = new List<(string, byte[])>(); var bodySheets = new JsonObject(); var events = new JsonArray(); var bodyRoles = new HashSet<string>();
            var itemFiles = items.ToDictionary(i => i, _ => new List<(string, byte[])>()); var itemSheets = items.ToDictionary(i => i, _ => new JsonObject()); var itemOrder = items.ToDictionary(i => i, _ => new JsonObject()); var itemRoles = items.ToDictionary(i => i, _ => new HashSet<string>());
            foreach (var set in sets)
            {
                var plan = Plan(p, reference, set); var tags = TagsOf(plan);
                var ms = plan.Select(f => f.Ms).ToList();
                // body
                var bodyChar = new CharacterFile { Id = reference.Id, Kind = reference.Kind, Body = bodyId };
                var bodyFrames = new List<byte[]>(); var composedCache = new Dictionary<(string, string, int), Composed>();
                foreach (var f in plan) { var comp = Animator.FrameComposed(p, bodyChar, f.Facing, Animator.MotionFor(p, reference, f.Anim), f.Index); bodyFrames.Add(LayeredColors.ToRgba(p, comp.Layers[0].Image, r => { bodyRoles.Add(r); return SwapRoles.Keys(r); }, null)); }
                var (png, json) = Sheet(bodyFrames, fw, fh, ms, tags, $"body_{bodyId}_{set}.png");
                string baseName = $"layers/body/body_{bodyId}_{set}"; bodyFiles.Add(($"{baseName}.png", png)); bodyFiles.Add(($"{baseName}.json", GsJson.NodeToBytes(json)));
                bodySheets[set] = new JsonObject { ["image"] = $"{baseName}.png", ["data"] = $"{baseName}.json" };
                foreach (var (f, i) in plan.Select((f, i) => (f, i))) foreach (var ev in f.Events) events.Add(new JsonObject { ["tag"] = f.Tag, ["frame"] = f.Index, ["name"] = ev });
                // pieces
                foreach (var pid in items)
                {
                    var piece = p.Pieces[pid]; var ch = new CharacterFile { Id = reference.Id, Kind = reference.Kind, Body = bodyId, Pieces = [pid], HasWeapon = piece.IsOneSided };
                    var front = new List<byte[]>(); var back = new List<byte[]>(); bool hasBack = false;
                    foreach (var f in plan)
                    {
                        var comp = Animator.FrameComposed(p, ch, f.Facing, Animator.MotionFor(p, reference, f.Anim), f.Index);
                        var lf = comp.Layers.FirstOrDefault(l => l.Name == pid); var lb = comp.Layers.FirstOrDefault(l => l.Name == pid + ".back");
                        front.Add(lf == null ? new byte[fw * fh * 4] : LayeredColors.ToRgba(p, lf.Image, r => { itemRoles[pid].Add(r); return SwapRoles.Keys(r); }, piece));
                        byte[] bk = lb == null ? new byte[fw * fh * 4] : LayeredColors.ToRgba(p, lb.Image, r => { itemRoles[pid].Add(r); return SwapRoles.Keys(r); }, piece); hasBack |= lb != null; back.Add(bk);
                        if (set == "field" && lf != null && f.Index == 0 && !((JsonObject)itemOrder[pid]!).ContainsKey(f.Facing)) ((JsonObject)itemOrder[pid]!)[f.Facing] = lf.Order;
                    }
                    string dir = $"layers/{GameSlot(piece)}"; string nm = $"{dir}/{pid}_{bodyId}_{set}";
                    var (pp, pj) = Sheet(front, fw, fh, ms, tags, $"{pid}_{bodyId}_{set}.png");
                    itemFiles[pid].Add(($"{nm}.png", pp)); itemFiles[pid].Add(($"{nm}.json", GsJson.NodeToBytes(pj)));
                    var sheetObj = new JsonObject { ["image"] = $"{nm}.png", ["data"] = $"{nm}.json" };
                    if (hasBack) { var (bp, bj) = Sheet(back, fw, fh, ms, tags, $"{pid}_{bodyId}_{set}_back.png"); itemFiles[pid].Add(($"{nm}_back.png", bp)); itemFiles[pid].Add(($"{nm}_back.json", GsJson.NodeToBytes(bj))); sheetObj["back"] = new JsonObject { ["image"] = $"{nm}_back.png", ["data"] = $"{nm}_back.json" }; }
                    itemSheets[pid][set] = sheetObj;
                }
            }
            var anchor = p.Info.Character.Anchor;
            JsonObject Common(string id, string slot, IEnumerable<string> bodies, List<(string, byte[])> files, JsonObject sheets, IEnumerable<string> roles) => new()
            {
                ["id"] = id, ["type"] = "layer", ["slot"] = slot, ["bodies"] = new JsonArray(bodies.Select(b => (JsonNode?)b).ToArray()), ["frame"] = new JsonArray(fw, fh),
                ["origin"] = new JsonArray(anchor[0] / (double)fw, anchor[1] / (double)fh),
                ["files"] = new JsonArray(files.Select(f => (JsonNode?)new JsonObject { ["path"] = f.Item1, ["hash"] = Sha(f.Item2) }).ToArray()),
                ["sheets"] = new JsonObject { [bodyId] = sheets }, ["swapRoles"] = new JsonArray(roles.OrderBy(r => r, StringComparer.Ordinal).Select(r => (JsonNode?)r).ToArray()),
            };
            var be = Common($"body_{bodyId}", "body", [bodyId], bodyFiles, bodySheets, bodyRoles); if (events.Count > 0) be["events"] = events;
            res.Add(new LayerAsset($"body_{bodyId}", "layer", bodyFiles.Select(f => (f.Item1, f.Item2)).ToList(), be));
            foreach (var pid in items)
            {
                var piece = p.Pieces[pid];
                if (pieceEntries.TryGetValue(pid, out var ex)) { ex.Files.AddRange(itemFiles[pid]); ex.Sheets[bodyId] = itemSheets[pid]; ex.Bodies.Add(bodyId); foreach (var r in itemRoles[pid]) ex.Roles.Add(r); foreach (var kv in itemOrder[pid]) if (!ex.Order.ContainsKey(kv.Key)) ex.Order[kv.Key] = kv.Value!.GetValue<int>(); }
                else { var sheets = new JsonObject { [bodyId] = itemSheets[pid] }; var ord = new JsonObject(); foreach (var kv in itemOrder[pid]) ord[kv.Key] = kv.Value!.GetValue<int>(); pieceEntries[pid] = (piece, itemFiles[pid].Select(f => (f.Item1, f.Item2)).ToList(), sheets, [bodyId], ord, [.. itemRoles[pid]]); }
            }
        }
        foreach (var (pid, e) in pieceEntries.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var anchor = p.Info.Character.Anchor;
            var entry = new JsonObject
            {
                ["id"] = pid, ["type"] = "layer", ["slot"] = GameSlot(e.Piece), ["bodies"] = new JsonArray(e.Bodies.OrderBy(b => b, StringComparer.Ordinal).Select(b => (JsonNode?)b).ToArray()), ["frame"] = new JsonArray(fw, fh),
                ["origin"] = new JsonArray(anchor[0] / (double)fw, anchor[1] / (double)fh),
                ["files"] = new JsonArray(e.Files.Select(f => (JsonNode?)new JsonObject { ["path"] = f.Path, ["hash"] = Sha(f.Bytes) }).ToArray()),
                ["sheets"] = e.Sheets, ["order"] = e.Order, ["swapRoles"] = new JsonArray(e.Roles.OrderBy(r => r, StringComparer.Ordinal).Select(r => (JsonNode?)r).ToArray()),
            };
            if (e.Piece.Hides is { Count: > 0 }) entry["hides"] = new JsonArray(e.Piece.Hides.Select(h => (JsonNode?)h).ToArray());
            res.Add(new LayerAsset(pid, "layer", e.Files, entry));
        }
        // mobs and fixed characters: one baked sheet each
        foreach (var c in characters.Where(c => c.Source != null))
        {
            var (mw, mh) = CharacterRenderer.FrameSizeFor(p, c); var frames = new List<byte[]>(); var ms = new List<int>(); var tags = new List<(string, int, int)>(); var events = new JsonArray();
            foreach (var anim in Animations.For(c.Kind))
            {
                var m = Animator.MotionFor(p, c, anim);
                foreach (var f in Animations.FacingsFor(anim, c.Kind))
                {
                    var imgs = Animator.Frames(p, c, f, m); var d = Animator.Durations(m, f); var mfs = Animator.FramesOf(m, f); string tag = Animations.TagFor(anim, f);
                    tags.Add((tag, frames.Count, frames.Count + imgs.Count - 1));
                    for (int i = 0; i < imgs.Count; i++) { frames.Add(LayeredColors.ToRgba(p, imgs[i], _ => null, null)); ms.Add(d[i]); foreach (var ev in mfs[i].Events ?? []) events.Add(new JsonObject { ["tag"] = tag, ["frame"] = i, ["name"] = ev }); }
                }
            }
            var (png, json) = Sheet(frames, mw, mh, ms, tags, $"{c.Id}.png"); var files = new List<(string, byte[])> { ($"mobs/{c.Id}.png", png), ($"mobs/{c.Id}.json", GsJson.NodeToBytes(json)) };
            var entry = new JsonObject { ["id"] = c.Id, ["type"] = "mob", ["files"] = new JsonArray(files.Select(f => (JsonNode?)new JsonObject { ["path"] = f.Item1, ["hash"] = Sha(f.Item2) }).ToArray()), ["frame"] = new JsonArray(mw, mh), ["origin"] = new JsonArray(0.5, 1.0) };
            if (events.Count > 0) entry["events"] = events;
            res.Add(new LayerAsset(c.Id, "mob", files.Select(f => (f.Item1, f.Item2)).ToList(), entry));
        }
        return res;
    }
}
