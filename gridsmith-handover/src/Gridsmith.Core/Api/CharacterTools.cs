using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using SkiaSharp;
namespace Gridsmith.Core.Api;

// Phase 7: rig, directions, bodies, pieces and characters.
public sealed partial class ToolHost
{
    /// <summary>Pictures in a row (or rows), each captioned, upscaled with nearest-neighbour.</summary>
    internal static byte[] ImgSheet(Projects.Project p, IReadOnlyList<(string Label, Img Image)> items, int scale, int columns)
    {
        int w = items.Max(i => i.Image.W), h = items.Max(i => i.Image.H); int cap = 14, pad = 6; columns = Math.Clamp(columns, 1, Math.Max(1, items.Count)); int rows = (items.Count + columns - 1) / columns;
        int cw = w * scale, ch = h * scale;
        using var surface = SKSurface.Create(new SKImageInfo(columns * (cw + pad) + pad, rows * (ch + cap + pad) + pad)); var c = surface.Canvas; c.Clear(new SKColor(40, 40, 46));
        using var font = new SKFont(SKTypeface.Default, 11); using var tp = new SKPaint { Color = new SKColor(230, 230, 235), IsAntialias = true }; using var bg = new SKPaint { Color = new SKColor(104, 132, 108) };
        for (int i = 0; i < items.Count; i++)
        {
            int gx = pad + (i % columns) * (cw + pad), gy = pad + (i / columns) * (ch + cap + pad);
            c.DrawRect(gx, gy + cap, cw, ch, bg); c.DrawText(items[i].Label, gx, gy + 11, SKTextAlign.Left, font, tp);
            var png = Previews.Render(items[i].Image.ToRgba(p.Theme), items[i].Image.W, items[i].Image.H, null, scale, false);
            using var img = SKImage.FromEncodedData(png); c.DrawImage(img, gx, gy + cap);
        }
        using var snap = surface.Snapshot(); using var data = snap.Encode(SKEncodedImageFormat.Png, 100); return data.ToArray();
    }

    private ToolImage SheetOf(Projects.Project p, string label, IReadOnlyList<(string, Img)> items, int scale = 3, int columns = 8)
        => new() { Label = label, Png = ImgSheet(p, items, scale, columns) };

    private static readonly string[] PartPalette = ["#ff4040", "#40e060", "#4060ff", "#ffe040", "#ff40ff", "#40e0e0", "#ff9030", "#a070ff", "#c0c0c0", "#70a050"];

    private ToolImage PartPreview(Document d, RigFile rig, string facing = "s")
    {
        var map = Rigging.MapOf(d, rig, facing); var rgba = new byte[map.W * map.H * 4];
        for (int i = 0; i < map.C.Length; i++)
        {
            if (map.C[i] == null) continue; char k = map.P[i]; int idx = rig.Parts.FindIndex(p => p.Key[0] == k);
            var rgb = idx < 0 ? new Rgb(90, 90, 90) : Rgb.FromHex(PartPalette[idx % PartPalette.Length]); rgba[i * 4] = rgb.R; rgba[i * 4 + 1] = rgb.G; rgba[i * 4 + 2] = rgb.B; rgba[i * 4 + 3] = 255;
        }
        int sc = Previews.ChooseScale(map.W, map.H, null);
        return new ToolImage { Label = "parts: " + string.Join(", ", rig.Parts.Select((p, i) => $"{p.Name}={p.Key}")), Png = Previews.Render(rgba, map.W, map.H, null, sc, false) };
    }

    private RigFile RigOf(Document d)
    {
        var s = Need(); string? id = d.Def.Sprite?.Rig;
        if (id == null || !s.Project.Rigs.TryGetValue(id, out var rig)) throw new ToolError("not_ready", $"documentId: '{d.Id}' has no rig yet. Call suggest_rig first.", "documentId");
        return rig;
    }

    private static JsonObject RigJson(RigFile rig) => new()
    {
        ["rigId"] = rig.Id, ["bodyType"] = rig.BodyType,
        ["parts"] = new JsonArray(rig.Parts.Select(p => (JsonNode?)new JsonObject { ["name"] = p.Name, ["key"] = p.Key, ["parent"] = p.Parent }).ToArray()),
    };

    private ToolResponse SuggestRigTool(Args a)
    {
        var s = Need(); var d = Doc(a); string type = a.Opt("bodyType") ?? "humanoid";
        if (!Rigging.BodyTypes.Contains(type)) throw new ToolError("invalid_argument", $"suggest_rig: 'bodyType' is '{type}' but must be one of {string.Join(", ", Rigging.BodyTypes)}.", "bodyType", Rigging.BodyTypes);
        var (rig, _) = Rigging.Suggest(d, type, d.Id);
        s.Execute(new BatchCommand($"Suggest rig for {d.Id}", [new SaveRigCommand(rig), new SetSpriteInfoCommand(d.Id, x => x.Rig = rig.Id, "Set rig")]));
        var r = new ToolResponse { Data = Ok(RigJson(rig), [d.Id, rig.Id], Rigging.Problems(d, rig)) }; r.Images.Add(PartPreview(d, rig)); return r;
    }

    private ToolResponse SetPartsTool(Args a)
    {
        var s = Need(); var d = Doc(a); var rig = TileJson.Clone(RigOf(d)); string facing = a.Opt("facing") ?? "s"; Facing.Require(facing, "facing");
        var map = Rigging.MapOf(d, rig, facing); int w = d.Width, h = d.Height;
        foreach (var node in a.ArrReq("parts"))
        {
            var o = node as JsonObject ?? throw new ToolError("invalid_argument", "set_parts: each part must be an object {name, pixels or rect, pivot?, order?}.", "parts");
            string name = o["name"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", "set_parts: each part needs a name.", "parts.name");
            var part = rig.Parts.Find(p => p.Name == name) ?? throw new ToolError("not_found", $"set_parts: part '{name}' is not in rig '{rig.Id}'. Parts: {string.Join(", ", rig.Parts.Select(p => p.Name))}.", "parts.name", rig.Parts.Select(p => p.Name));
            void Mark(int x, int y)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) throw new ToolError("out_of_range", $"set_parts: point ({x},{y}) is outside the {w}x{h} document.", "parts.pixels");
                if (map.C[y * w + x] != null) map.P[y * w + x] = part.Key[0];
            }
            if (o["pixels"] is JsonArray px) foreach (var pt in px) { var pa = pt!.AsArray(); Mark(pa[0]!.GetValue<int>(), pa[1]!.GetValue<int>()); }
            if (o["rect"] is JsonArray rc) { int rx = rc[0]!.GetValue<int>(), ry = rc[1]!.GetValue<int>(), rw = rc[2]!.GetValue<int>(), rh = rc[3]!.GetValue<int>(); for (int y = ry; y < ry + rh; y++) for (int x = rx; x < rx + rw; x++) Mark(x, y); }
            if (o["pivot"] is JsonArray pv) (part.Pivot ??= new())[facing] = [pv[0]!.GetValue<int>(), pv[1]!.GetValue<int>()];
            if (o["order"] != null) (part.Order ??= new())[facing] = o["order"]!.GetValue<int>();
        }
        (rig.Maps ??= new())[facing] = Rigging.MapRows(map);
        s.Execute(new SaveRigCommand(rig));
        var r = new ToolResponse { Data = Ok(RigJson(rig), [d.Id, rig.Id], Rigging.Problems(d, rig)) }; r.Images.Add(PartPreview(d, rig, facing)); return r;
    }

    private ToolResponse SetSurfaceRulesTool(Args a)
    {
        var s = Need(); var d = Doc(a); var rig = TileJson.Clone(RigOf(d)); rig.Surface ??= new();
        foreach (var node in a.ArrReq("regions"))
        {
            var o = node as JsonObject ?? throw new ToolError("invalid_argument", "set_surface_rules: each region must be {color, rule}.", "regions");
            string color = o["color"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", "set_surface_rules: each region needs a color.", "regions.color");
            string rule = o["rule"]?.GetValue<string>() ?? "";
            if (!s.Project.Theme.Has(color)) throw new ToolError("not_found", $"set_surface_rules: colour '{color}' is not in the theme.", "regions.color");
            if (rule is not ("wrap" or "front_only" or "back_detail")) throw new ToolError("invalid_argument", $"set_surface_rules: rule '{rule}' must be wrap, front_only or back_detail.", "regions.rule", ["wrap", "front_only", "back_detail"]);
            rig.Surface[color] = rule;
        }
        s.Execute(new SaveRigCommand(rig));
        return new ToolResponse { Data = Ok(new JsonObject { ["rigId"] = rig.Id, ["surface"] = JsonSerializer.SerializeToNode(rig.Surface) }, [rig.Id]) };
    }

    private ToolResponse SetHasWeaponTool(Args a)
    {
        var s = Need(); string id = a.Str("documentId"); bool value = a.OptBool("value") ?? throw new ToolError("invalid_argument", "set_has_weapon: 'value' is required (true or false).", "value");
        if (s.Project.Characters.TryGetValue(id, out var ch))
        {
            var n = TileJson.Clone(ch); n.HasWeapon = value; s.Execute(new SaveCharacterCommand(n));
        }
        else
        {
            var d = Doc(a); s.Execute(new SetSpriteInfoCommand(d.Id, x => x.HasWeapon = value, "Set Has weapon"));
        }
        return new ToolResponse { Data = Ok(new JsonObject { ["documentId"] = id, ["hasWeapon"] = value, ["note"] = value ? "All eight facings are built; the weapon stays in the same hand." : "SW, W and NW are the mirrored, re-shaded SE, E and NE." }, [id]) };
    }

    private ToolResponse BuildDirectionsTool(Args a)
    {
        var s = Need(); string id = a.Str("documentId"); var facings = a.Arr("facings")?.Select(x => x!.GetValue<string>()).ToList();
        foreach (var f in facings ?? []) if (!Facing.All.Contains(f)) throw new ToolError("invalid_argument", $"build_directions: facing '{f}' must be one of {string.Join(", ", Facing.All)}.", "facings", Facing.All);
        var cmds = new List<Command>(); var warnings = new List<string>(); string charId = id;
        if (!s.Project.Characters.ContainsKey(id))
        {
            var d = Doc(a); var rig = RigOf(d); string baseId = a.Opt("bodyId") ?? d.Def.Sprite?.Body ?? "male"; var baseBody = BodyLibrary.Get(s.Project, baseId, "bodyId");
            string newBody = id + "_body"; var file = BodyTransfer.Transfer(s.Project, d, rig, baseBody, newBody);
            warnings.AddRange(Rigging.Problems(d, rig));
            cmds.Add(new SaveBodyCommand(newBody, file, replace: s.Project.Bodies.ContainsKey(newBody)));
            var old = s.Project.Characters.GetValueOrDefault(id);
            cmds.Add(new SaveCharacterCommand(new CharacterFile { Id = id, Body = newBody, HasWeapon = d.Def.Sprite?.HasWeapon ?? false, Pieces = old?.Pieces ?? [], Swatches = old?.Swatches }));
        }
        string target = (a.Opt("into") ?? charId + "_facings");
        cmds.Add(new BuildDirectionsCommand(charId, target, facings));
        s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand($"Build directions for {id}", cmds));
        var c = s.Project.Characters[charId]; var list = facings ?? Facing.All.ToList();
        warnings.AddRange(CharacterRenderer.Compose(s.Project, c, "s").Warnings);
        foreach (var f in list.Skip(1)) warnings.AddRange(CharacterRenderer.Compose(s.Project, c, f).Warnings);
        var r = new ToolResponse { Data = Ok(new JsonObject { ["characterId"] = charId, ["documentId"] = target, ["facings"] = new JsonArray(list.Select(f => (JsonNode?)f).ToArray()), ["hasWeapon"] = c.HasWeapon, ["body"] = c.Body, ["review"] = "Look at every facing before animating." }, [charId, target], warnings.Distinct()) };
        r.Images.Add(SheetOf(s.Project, $"{charId}: {string.Join(" ", list)}", list.Select(f => (f, CharacterRenderer.Render(s.Project, c, f))).ToList()));
        return r;
    }

    private ToolResponse SpinSpriteTool(Args a)
    {
        var s = Need(); var d = Doc(a); int angles = a.Int("angles"); string id = a.Opt("id") ?? d.Id + "_spin";
        if (angles is not (8 or 16 or 32)) throw new ToolError("out_of_range", $"spin_sprite: 'angles' is {angles} but must be 8, 16 or 32.", "angles");
        s.Execute(new SpinSpriteCommand(d.Id, id, angles)); var nd = s.Project.GetDocument(id);
        var r = new ToolResponse { Data = Ok(new JsonObject { ["documentId"] = id, ["frames"] = angles }, [id]) };
        var imgs = Enumerable.Range(0, angles).Select(f => ($"{360 * f / angles}°", DocImg.Of(nd, f))).ToList(); r.Images.Add(SheetOf(s.Project, $"{id}: {angles} angles", imgs, Math.Max(1, 192 / Math.Max(nd.Width, nd.Height)), Math.Min(8, angles))); return r;
    }

    // ---------- bodies ----------

    private ToolResponse ListBodiesTool()
    {
        var s = Need(); var arr = new JsonArray();
        foreach (var id in BodyLibrary.All(s.Project))
        {
            var b = BodyLibrary.Get(s.Project, id); var (chars, pieces) = BodyUsage.Of(s.Project, id);
            arr.Add(new JsonObject { ["id"] = id, ["readOnly"] = b.ReadOnly, ["size"] = new JsonArray(b.W, b.H), ["facings"] = new JsonArray(b.DrawnFacings.Select(f => (JsonNode?)f).ToArray()), ["problems"] = new JsonArray(b.Problems().Select(x => (JsonNode?)x).ToArray()), ["usedByCharacters"] = new JsonArray(chars.Select(x => (JsonNode?)x).ToArray()), ["usedByPieces"] = new JsonArray(pieces.Select(x => (JsonNode?)x).ToArray()) });
        }
        var r = new ToolResponse { Data = new JsonObject { ["bodies"] = arr } };
        r.Images.Add(SheetOf(s.Project, "bodies: S SE E NE N", BodyLibrary.All(s.Project).SelectMany(id => { var b = BodyLibrary.Get(s.Project, id); return b.DrawnFacings.Select(f => ($"{id} {f}", b.Render(s.Project.Theme, f))); }).ToList(), 3, 5)); return r;
    }

    private ToolResponse CreateBodyTool(Args a)
    {
        var s = Need(); string id = a.Str("id"), from = a.Opt("from") ?? "male"; var src = BodyLibrary.Get(s.Project, from, "from");
        s.Execute(new SaveBodyCommand(id, BodyLibrary.Copy(src, id)));
        return new ToolResponse { Data = Ok(new JsonObject { ["bodyId"] = id, ["from"] = from, ["note"] = "A copy you can change. Paint it with draw on the body's own documents, or replace it with import_body." }, [id]) };
    }

    private ToolResponse ImportBodyTool(Args a)
    {
        var s = Need(); string id = a.Str("id"); bool replace = a.OptBool("replace") ?? false; BodyFile file;
        if (a.Has("jsonPath"))
        {
            string jp = CheckPath(a.Str("jsonPath"), "jsonPath"); if (!File.Exists(jp)) throw new ToolError("not_found", $"jsonPath: '{jp}' does not exist.", "jsonPath");
            file = GsJson.Read<BodyFile>(File.ReadAllBytes(jp), "base-body", 1, jp);
            if (!file.Bodies.ContainsKey(id)) { if (file.Bodies.Count != 1) throw new ToolError("invalid_argument", $"import_body: the file holds {string.Join(", ", file.Bodies.Keys)}; give one of those as 'id'.", "id", file.Bodies.Keys); var only = file.Bodies.First(); file.Bodies.Clear(); file.Bodies[id] = only.Value; }
            else { var one = file.Bodies[id]; file.Bodies = new() { [id] = one }; }
            BodyLibrary.AddDefaultAnchors(file.Bodies[id]);
        }
        else
        {
            string ap = CheckPath(a.Str("artPath"), "artPath"), pp = CheckPath(a.Str("partsPath"), "partsPath");
            foreach (var (path, field) in new[] { (ap, "artPath"), (pp, "partsPath") }) if (!File.Exists(path)) throw new ToolError("not_found", $"{field}: '{path}' does not exist.", field);
            file = BodyLibrary.Import(id, File.ReadAllBytes(ap), File.ReadAllBytes(pp), s.Project.Theme);
        }
        var exists = s.Project.Bodies.ContainsKey(id); var (chars, pieces) = BodyUsage.Of(s.Project, id);
        var before = chars.ToDictionary(c => c, c => CharacterRenderer.Render(s.Project, s.Project.Characters[c], "s"));
        if (exists && !replace) throw new ToolError("needs_overwrite", $"import_body: body '{id}' already exists and is used by {(chars.Count + pieces.Count == 0 ? "nothing" : string.Join(", ", chars.Concat(pieces)))}. Pass replace: true to replace it and rebuild them on the new body, or use a new id to add one alongside.", "replace");
        s.Execute(new SaveBodyCommand(id, file, exists));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["bodyId"] = id, ["replaced"] = exists, ["rebuilt"] = new JsonArray(chars.Select(c => (JsonNode?)c).ToArray()), ["refitPieces"] = new JsonArray(pieces.Select(c => (JsonNode?)c).ToArray()) }, [id], pieces.Count > 0 && exists ? [$"pieces made for this body may need refitting if the head moved: {string.Join(", ", pieces)}"] : []) };
        var items = new List<(string, Img)>(); foreach (var c in chars.Take(3)) { items.Add(("before " + c, before[c])); items.Add(("after " + c, CharacterRenderer.Render(s.Project, s.Project.Characters[c], "s"))); }
        var b = BodyLibrary.Get(s.Project, id); foreach (var f in b.DrawnFacings) items.Add((f, b.Render(s.Project.Theme, f)));
        r.Images.Add(SheetOf(s.Project, $"body {id}", items, 3, 5)); return r;
    }

    // ---------- pieces and characters ----------

    private ToolResponse ListPiecesTool(Args a)
    {
        var s = Need(); string? slot = a.Opt("slot"); if (slot != null && !Slots.All.Contains(slot)) throw new ToolError("invalid_argument", $"list_pieces: 'slot' is '{slot}' but must be one of {string.Join(", ", Slots.All)}.", "slot", Slots.All);
        var arr = new JsonArray();
        foreach (var pc in s.Project.Pieces.Values.Where(x => slot == null || x.Slot == slot))
            arr.Add(new JsonObject { ["id"] = pc.Id, ["slot"] = pc.Slot, ["kind"] = pc.Kind, ["oneSided"] = pc.IsOneSided, ["facings"] = new JsonArray(pc.Facings.Keys.Select(f => (JsonNode?)f).ToArray()), ["bodies"] = new JsonArray((pc.Bodies ?? []).Select(f => (JsonNode?)f).ToArray()), ["wornBy"] = new JsonArray(s.Project.Characters.Values.Where(c => c.Pieces.Contains(pc.Id)).Select(c => (JsonNode?)c.Id).ToArray()) });
        return new ToolResponse { Data = new JsonObject { ["pieces"] = arr, ["starter"] = new JsonArray(StarterPieces.Ids.Select(x => (JsonNode?)x).ToArray()), ["note"] = "Add a starter piece with create_piece {id, from:\"starter:<name>\"}." } };
    }

    private ToolResponse CreatePieceTool(Args a)
    {
        var s = Need(); string id = a.Str("id"); string? from = a.Opt("from");
        if (from != null)
        {
            string sid = from.StartsWith("starter:") ? from["starter:".Length..] : from;
            s.Execute(StarterPieces.Create(s.Project, sid, id));
        }
        else
        {
            string slot = a.OneOf("slot", Slots.All); string kind = a.Opt("kind") ?? (slot is "torso" or "legs" or "feet" ? "fitted" : "rigid");
            if (kind == "flowing") throw new ToolError("not_ready", "create_piece: flowing pieces are not built yet; use fitted or rigid.", "kind", ["fitted", "rigid"]);
            if (!Slots.Kinds.Contains(kind)) throw new ToolError("invalid_argument", $"create_piece: 'kind' is '{kind}' but must be one of fitted, rigid.", "kind", ["fitted", "rigid"]);
            var (fw, fh) = CharacterRenderer.FrameSize(s.Project); var size = a.IntArr("size", 2) ?? (kind == "fitted" ? [fw, fh] : [24, 24]);
            var facings = a.Arr("facings")?.Select(x => x!.GetValue<string>()).ToList() ?? ["s"]; if (facings.Count == 1 && facings[0] == "all") facings = Facing.All.ToList();
            var pc = new PieceFile { Id = id, Name = a.Opt("name"), Slot = slot, Kind = kind, Bodies = a.Arr("bodies")?.Select(x => x!.GetValue<string>()).ToList() ?? ["male", "female"], OneSided = a.OptBool("oneSided") ?? (slot is "hand_near" or "hand_far") };
            foreach (var f in facings) { Facing.Require(f, "facings"); pc.Facings[f] = new PieceFacing { Image = "", Anchor = kind == "rigid" ? BodyLibrary.Get(s.Project, "male").AnchorOf(Slots.AnchorName(slot), Facing.Source(f)) : null }; }
            Dictionary<string, Img>? portrait = null;
            if (a.OptBool("portrait") ?? false) { var f0 = BustLibrary.File; portrait = new() { ["portrait"] = new Img(f0.Size[0], f0.Size[1]) }; if (slot == "hair") portrait["portrait.back"] = new Img(f0.Size[0], f0.Size[1]); }
            s.Execute(new CreatePieceCommand(pc, size, null, portrait));
        }
        var piece = s.Project.Pieces[id]; var body = BodyLibrary.Get(s.Project, piece.Bodies?.FirstOrDefault() ?? "male");
        var r = new ToolResponse { Data = Ok(new JsonObject { ["pieceId"] = id, ["slot"] = piece.Slot, ["kind"] = piece.Kind, ["facings"] = new JsonArray(piece.Facings.Keys.Select(f => (JsonNode?)f).ToArray()), ["paintWith"] = $"draw documentId \"piece:{id}:<facing>\", layer \"art\", frame 0" + (piece.Portrait != null ? $"; the portrait art is piece:{id}:portrait" + (piece.Portrait.BackImage != null ? $" and piece:{id}:portrait.back (behind the shoulders)" : "") : "") }, [id]) };
        r.Images.Add(PiecePreview(s.Project, piece, body.Id, null)); return r;
    }

    private ToolImage PiecePreview(Projects.Project p, PieceFile piece, string bodyId, IReadOnlyList<string>? facings)
    {
        var ch = new CharacterFile { Id = "preview", Body = bodyId, HasWeapon = true, Pieces = [piece.Id] }; var items = new List<(string, Img)>();
        foreach (var f in facings is { Count: > 0 } ? facings : Facing.All) { var comp = CharacterRenderer.Compose(p, ch, f); items.Add((f, comp.Flatten(CharacterRenderer.FrameSize(p).W, CharacterRenderer.FrameSize(p).H))); }
        return SheetOf(p, $"{piece.Id} on {bodyId}", items);
    }

    private ToolResponse SetPieceAnchorTool(Args a)
    {
        var s = Need(); string pid = a.Str("pieceId"), facing = a.Str("facing"); var point = a.IntArr("point", 2);
        s.Execute(new SetPieceFacingCommand(pid, facing, point, a.OptInt("order"), a.Opt("copyFrom")));
        var pf = s.Project.Pieces[pid].Facings[facing];
        return new ToolResponse { Data = Ok(new JsonObject { ["pieceId"] = pid, ["facing"] = facing, ["anchor"] = pf.Anchor == null ? null : new JsonArray(pf.Anchor[0], pf.Anchor[1]), ["order"] = pf.Order }, [pid]) };
    }

    private ToolResponse FitPieceTool(Args a)
    {
        var s = Need(); string pid = a.Str("pieceId"), bid = a.Str("bodyId"); s.Execute(new FitPieceCommand(pid, bid));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["pieceId"] = pid, ["bodyId"] = bid, ["note"] = "Refitted row by row; touch up any facing with draw on the document named in 'fits'.", ["fits"] = JsonSerializer.SerializeToNode(s.Project.Pieces[pid].Fits![bid]) }, [pid]) };
        r.Images.Add(PiecePreview(s.Project, s.Project.Pieces[pid], bid, Facing.Built)); return r;
    }

    private ToolResponse PreviewPieceTool(Args a)
    {
        var s = Need(); string pid = a.Str("pieceId"), bid = a.Str("bodyId"); var piece = s.Project.Pieces.GetValueOrDefault(pid) ?? throw new ToolError("not_found", $"pieceId: piece '{pid}' does not exist. Pieces: {string.Join(", ", s.Project.Pieces.Keys)}.", "pieceId", s.Project.Pieces.Keys);
        BodyLibrary.Get(s.Project, bid, "bodyId"); var facings = a.Arr("facings")?.Select(x => x!.GetValue<string>()).ToList();
        foreach (var f in facings ?? []) if (!Facing.All.Contains(f)) throw new ToolError("invalid_argument", $"preview_piece: facing '{f}' must be one of {string.Join(", ", Facing.All)}.", "facings", Facing.All);
        var ch = new CharacterFile { Id = "preview", Body = bid, HasWeapon = true, Pieces = [pid] }; var warnings = new List<string>();
        foreach (var f in facings ?? Facing.All.ToList()) warnings.AddRange(CharacterRenderer.Compose(s.Project, ch, f).Warnings);
        var r = new ToolResponse { Data = Ok(new JsonObject { ["pieceId"] = pid, ["bodyId"] = bid }, null, warnings.Distinct()) }; r.Images.Add(PiecePreview(s.Project, piece, bid, facings)); return r;
    }

    private ToolResponse CreateCharacterTool(Args a)
    {
        var s = Need(); var c = new CharacterFile
        {
            Id = a.Str("id"), Kind = a.Opt("kind") ?? "player", Body = a.Opt("body") ?? "male", HasWeapon = a.OptBool("hasWeapon") ?? false,
            Pieces = a.Arr("pieces")?.Select(x => x!.GetValue<string>()).ToList() ?? [],
            Swatches = a.Obj("swatches")?.ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<string>()),
        };
        bool exists = s.Project.Characters.ContainsKey(c.Id); if (exists && !(a.OptBool("replace") ?? false)) throw new ToolError("needs_overwrite", $"create_character: character '{c.Id}' already exists. Pass replace: true to change it.", "replace");
        s.Execute(new SaveCharacterCommand(c)); var warnings = new List<string>();
        foreach (var f in Facing.All) warnings.AddRange(CharacterRenderer.Compose(s.Project, c, f).Warnings);
        var r = new ToolResponse { Data = Ok(new JsonObject { ["characterId"] = c.Id, ["body"] = c.Body, ["hasWeapon"] = c.HasWeapon, ["pieces"] = new JsonArray(c.Pieces.Select(x => (JsonNode?)x).ToArray()) }, [c.Id], warnings.Distinct()) };
        r.Images.Add(SheetOf(s.Project, $"{c.Id}: {string.Join(" ", Facing.All)}", Facing.All.Select(f => (f, CharacterRenderer.Render(s.Project, c, f))).ToList())); return r;
    }

    private ToolResponse CheckCharacterTool(Args a)
    {
        var s = Need(); string id = a.Str("characterId"); var c = s.Project.Characters.GetValueOrDefault(id) ?? throw new ToolError("not_found", $"characterId: character '{id}' does not exist. Characters: {string.Join(", ", s.Project.Characters.Keys)}.", "characterId", s.Project.Characters.Keys);
        var probs = CharacterChecks.Check(s.Project, c);
        return new ToolResponse { Data = new JsonObject { ["characterId"] = id, ["ok"] = probs.Count == 0, ["problems"] = new JsonArray(probs.Select(p => (JsonNode?)new JsonObject { ["check"] = p.Check, ["facing"] = p.Facing, ["detail"] = p.Detail }).ToArray()) } };
    }
}
