using System.Reflection;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

/// <summary>Pictures of colour ids to and from documents.</summary>
public static class DocImg
{
    /// <summary>A document frame flattened to colour ids, upper layers over lower ones.</summary>
    public static Img Of(Document d, int frame = 0)
    {
        var img = new Img(d.Width, d.Height);
        foreach (var layer in d.Def.Layers)
        {
            if (layer.Type != "pixel" || !(layer.Visible ?? true)) continue;
            var cel = d.GetCel(layer.Id, frame); if (cel == null) continue;
            for (int i = 0; i < cel.Pixels.Length; i++) if (cel.Pixels[i] != 0) img.C[i] = d.Def.Palette[cel.Pixels[i] - 1];
        }
        return img;
    }

    /// <summary>A one-layer, one-frame document holding the picture.</summary>
    public static Document ToDocument(string id, string kind, Img img, int w, int h)
    {
        var def = new DocumentFile { Id = id, Kind = kind, Size = [w, h] };
        string layer = kind == "piece_art" ? "art" : "layer_1"; // piece art is painted with draw on layer "art"
        def.Frames.Add(new FrameDef { Ms = 100 });
        def.Layers.Add(new LayerDef { Id = layer, Name = layer == "art" ? "Art" : "Layer 1", Type = "pixel" });
        var d = new Document(def); var cel = d.GetOrCreateCel(layer, 0);
        for (int y = 0; y < Math.Min(h, img.H); y++) for (int x = 0; x < Math.Min(w, img.W); x++)
        {
            var c = img[x, y]; if (c == null) continue;
            int i = def.Palette.IndexOf(c);
            if (i < 0) { if (def.Palette.Count >= 255) throw new CommandException($"document '{id}': more than 255 colours."); def.Palette.Add(c); i = def.Palette.Count - 1; }
            cel.Pixels[y * w + x] = (byte)(i + 1);
        }
        return d;
    }
}

public sealed record Layer(string Name, string Slot, int Order, Img Image);

public sealed class Composed
{
    /// <summary>The base body; null for a creature, which is drawn from its own sprite.</summary>
    public Body? Body { get; init; }
    public int OffX { get; init; }
    public int OffY { get; init; }
    public string Facing { get; init; } = "s";
    public List<Layer> Layers { get; } = [];
    public List<string> Warnings { get; } = [];
    public Img Flatten(int w, int h)
    {
        var o = new Img(w, h);
        foreach (var l in Layers.Select((l, i) => (l, i)).OrderBy(t => t.l.Order).ThenBy(t => t.i)) o.Blit(l.l.Image, 0, 0);
        return o;
    }
}

/// <summary>Puts a body and its pieces together for one facing (algorithms.md, Directions).</summary>
public static class CharacterRenderer
{
    public static (int W, int H) FrameSize(Project p) => (p.Info.Character.Frame[0], p.Info.Character.Frame[1]);

    /// <summary>Where the body's top-left goes in the frame so its feet land on the frame anchor.</summary>
    public static (int X, int Y) BodyOffset(Project p, Body b) => (p.Info.Character.Anchor[0] - b.Feet[0], p.Info.Character.Anchor[1] - (b.Feet[1] + 1));

    /// <summary>Frame size of a character: the project's (48x48). A creature has its own, its picture plus a margin for movement.</summary>
    public static (int W, int H) FrameSizeFor(Project p, CharacterFile c)
    {
        if (c.Source == null) return FrameSize(p);
        var d = p.GetDocument(c.Source); return ((d.Width + 16 + 1) / 2 * 2, (d.Height + 16 + 1) / 2 * 2);
    }

    private static Composed ComposeCreature(Project p, CharacterFile c, string facing)
    {
        var doc = p.Documents.GetValueOrDefault(c.Source!) ?? throw new CommandException($"source: document '{c.Source}' does not exist.");
        var listed = doc.Def.Sprite?.Facings ?? Facing.Built.ToList(); var (fw, fh) = FrameSizeFor(p, c);
        string draw = listed.Contains(facing) ? facing : Facing.Source(facing);
        if (!listed.Contains(draw)) throw new CommandException($"source: '{c.Source}' has no art for {facing}. It has: {string.Join(", ", listed)}. A one-sided creature needs all eight.");
        int fi = listed.IndexOf(draw); if (fi >= doc.FrameCount) throw new CommandException($"source: '{c.Source}' lists facing {draw} at frame {fi} but has {doc.FrameCount} frame(s).");
        var art = Rigging.AssignParts(DocImg.Of(doc, fi), c.BodyType); int ox = (fw - doc.Width) / 2, oy = fh - doc.Height;
        var placed = new Img(fw, fh); placed.Blit(art, ox, oy);
        if (draw != facing) placed = Directions.Reshade(Directions.MirrorAbout(placed, 2 * ox + doc.Width - 1), p.Theme); // flipped about the creature centre, light kept top left
        var comp = new Composed { Body = null, OffX = ox, OffY = oy, Facing = facing };
        comp.Layers.Add(new Layer("body", "body", 0, placed));
        if (c.Swatches is { Count: > 0 }) { var n = placed.Clone(); for (int k = 0; k < n.C.Length; k++) if (n.C[k] != null) { var sh = n.ShadeAt(p.Theme, k % n.W, k / n.W); n.C[k] = Shade.Swap(p.Theme, n.C[k]!, c.Swatches, sh); } comp.Layers[0] = comp.Layers[0] with { Image = n }; }
        return comp;
    }

    public static Composed Compose(Project p, CharacterFile c, string facing)
    {
        Facing.Require(facing);
        if (c.Source != null) return ComposeCreature(p, c, facing);
        var body = BodyLibrary.Get(p, c.Body, "body"); var (fw, fh) = FrameSize(p); var (ox, oy) = BodyOffset(p, body);
        var comp = new Composed { Body = body, OffX = ox, OffY = oy, Facing = facing };
        var bodyImg = Directions.BodyFacing(body, p.Theme, facing); var frameBody = new Img(fw, fh); frameBody.Blit(bodyImg, ox, oy);
        comp.Layers.Add(new Layer("body", "body", 0, frameBody));
        var hiders = new List<(PieceFile Piece, Img Mask)>();
        foreach (var pid in c.Pieces)
        {
            var piece = p.Pieces.GetValueOrDefault(pid) ?? throw new CommandException($"pieces: piece '{pid}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
            if (piece.Bodies is { Count: > 0 } && !piece.Bodies.Contains(body.Id)) comp.Warnings.Add($"piece '{pid}' is made for {string.Join(", ", piece.Bodies)}, not '{body.Id}'. Fit it with fit_piece.");
            foreach (var l in PlacePiece(p, body, piece, facing, ox, oy, fw, fh, frameBody, comp.Warnings, hiders)) comp.Layers.Add(l);
        }
        // hide masks: what a piece hides is removed from the pieces of the named slots
        foreach (var (hp, mask) in hiders)
            for (int i = 0; i < comp.Layers.Count; i++)
            {
                var l = comp.Layers[i]; if (l.Name == hp.Id || l.Slot == "body" || hp.Hides?.Contains(l.Slot) != true) continue;
                var n = l.Image.Clone(); for (int k = 0; k < n.C.Length; k++) if (mask.C[k] != null) { n.C[k] = null; n.P[k] = '\0'; }
                comp.Layers[i] = l with { Image = n };
            }
        if (c.Swatches is { Count: > 0 })
            for (int i = 0; i < comp.Layers.Count; i++)
            {
                var n = comp.Layers[i].Image.Clone();
                for (int k = 0; k < n.C.Length; k++) if (n.C[k] != null) { var sh = n.ShadeAt(p.Theme, k % n.W, k / n.W); n.C[k] = Shade.Swap(p.Theme, n.C[k]!, c.Swatches, sh); if (sh != null && c.Swatches.TryGetValue(sh.Value.Material, out var to) && p.Theme.File.Ramps.ContainsKey(to)) n.M[k] = to; }
                comp.Layers[i] = comp.Layers[i] with { Image = n };
            }
        return comp;
    }

    public static Img Render(Project p, CharacterFile c, string facing)
    {
        var (w, h) = FrameSizeFor(p, c); return Compose(p, c, facing).Flatten(w, h);
    }

    private static Img Art(Project p, string docId) => DocImg.Of(p.GetDocument(docId));

    private static IEnumerable<Layer> PlacePiece(Project p, Body body, PieceFile piece, string facing, int ox, int oy, int fw, int fh, Img frameBody, List<string> warnings, List<(PieceFile, Img)> hiders)
    {
        string slotAnchor = Slots.AnchorName(piece.Slot); char partKey = body.PartKey(Slots.ParentPart(piece.Slot));
        Img Place(Img art, string f, int[]? pivot, string forFacing)
        {
            var o = new Img(fw, fh);
            if (piece.Kind == "rigid" || pivot != null)
            {
                var target = body.AnchorFor(slotAnchor, forFacing);
                if (target == null) { warnings.Add($"piece '{piece.Id}': body '{body.Id}' has no {slotAnchor} anchor on {forFacing}."); return o; }
                pivot ??= piece.Grip?.Point ?? [0, 0];
                o.Blit(art, target[0] + ox - pivot[0], target[1] + oy - pivot[1]);
            }
            else o.Blit(art, 0, 0);
            return o;
        }
        void Tag(Img img)
        {
            for (int y = 0; y < img.H; y++) for (int x = 0; x < img.W; x++)
            {
                if (img[x, y] == null) continue;
                char part = partKey;
                if (piece.Kind == "fitted") { part = frameBody.PartAt(x, y); if (part == '\0') foreach (var (dx, dy) in new[] { (0, 1), (1, 0), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }) if ((part = frameBody.PartAt(x + dx, y + dy)) != '\0') break; if (part == '\0') part = partKey; }
                img.P[y * img.W + x] = part;
            }
        }
        string DocFor(PieceFacing pf, string f) => piece.Fits != null && piece.Fits.TryGetValue(body.Id, out var fits) && fits.TryGetValue(f, out var d) ? d : pf.Image;

        // 1. art drawn for exactly this facing
        if (piece.Facings.TryGetValue(facing, out var own))
        {
            var img = Place(Art(p, DocFor(own, facing)), facing, own.Anchor, facing); Tag(img);
            if (own.BackImage != null) { var back = Place(Art(p, own.BackImage), facing, own.Anchor, facing); Tag(back); yield return new Layer(piece.Id + ".back", piece.Slot, -20, back); }
            if (own.HideMask != null) hiders.Add((piece, Place(Art(p, own.HideMask), facing, null, facing)));
            yield return new Layer(piece.Id, piece.Slot, own.Order ?? Slots.DefaultOrder(piece.Slot), img); yield break;
        }
        // 2. a held item drawn once and turned to each facing
        if (piece.Grip?.Angles != null)
        {
            var baseF = piece.Facings.GetValueOrDefault("s") ?? piece.Facings.Values.FirstOrDefault();
            if (baseF != null)
            {
                var art = Art(p, DocFor(baseF, piece.Facings.ContainsKey("s") ? "s" : piece.Facings.Keys.First()));
                var pivot = baseF.Anchor ?? piece.Grip.Point; double angle = piece.Grip.Angles.GetValueOrDefault(facing, 0);
                var (rot, rx, ry) = Directions.RotateAbout(art, angle, pivot[0], pivot[1]);
                var target = body.AnchorFor(slotAnchor, facing);
                var o = new Img(fw, fh);
                if (target == null) warnings.Add($"piece '{piece.Id}': body '{body.Id}' has no {slotAnchor} anchor on {facing}."); else o.Blit(rot, target[0] + ox - rx, target[1] + oy - ry);
                Tag(o); yield return new Layer(piece.Id, piece.Slot, baseF.Order ?? Slots.DefaultOrder(piece.Slot), o); yield break;
            }
        }
        // 3. a symmetrical piece on a mirrored facing: the drawn facing, flipped and re-shaded
        if (!piece.IsOneSided && Facing.IsMirrored(facing) && piece.Facings.TryGetValue(Facing.Source(facing), out var srcF))
        {
            string sf = Facing.Source(facing);
            var placed = Place(Art(p, DocFor(srcF, sf)), sf, srcF.Anchor, sf);
            var flipped = Directions.Reshade(Directions.MirrorAbout(placed, 2 * ox + body.W - 1), p.Theme); Tag(flipped);
            if (srcF.BackImage != null) { var back = Directions.Reshade(Directions.MirrorAbout(Place(Art(p, srcF.BackImage), sf, srcF.Anchor, sf), 2 * ox + body.W - 1), p.Theme); Tag(back); yield return new Layer(piece.Id + ".back", piece.Slot, -20, back); }
            if (srcF.HideMask != null) hiders.Add((piece, Directions.MirrorAbout(Place(Art(p, srcF.HideMask), sf, null, sf), 2 * ox + body.W - 1)));
            yield return new Layer(piece.Id, piece.Slot, srcF.Order ?? Slots.DefaultOrder(piece.Slot), flipped); yield break;
        }
        warnings.Add($"piece '{piece.Id}' has no art for {facing}" + (piece.IsOneSided ? ": it is one-sided, so draw it or give it angles" : "") + ".");
    }
}

// ---------- commands ----------

/// <summary>Adds a piece and the documents that hold its art. Art is given per facing as pictures of colour ids.</summary>
public sealed class CreatePieceCommand(PieceFile piece, int[] size, IReadOnlyDictionary<string, Img>? art = null, IReadOnlyDictionary<string, Img>? portraitArt = null) : Command
{
    private readonly List<string> _docs = [];
    public override string Name => $"Create piece {piece.Id}";

    /// <summary>For each swap role, the colour ids a picture uses for it (by the material each pixel was drawn as), dark to light.</summary>
    public static Dictionary<string, List<string>> PortraitSwapColors(Project p, Img img)
    {
        var res = new Dictionary<string, SortedDictionary<int, string>>();
        for (int i = 0; i < img.C.Length; i++)
        {
            if (img.C[i] == null) continue; var sh = img.ShadeAt(p.Theme, i % img.W, i / img.W); if (sh == null) continue;
            var role = SwapRoles.RoleOfMaterial(sh.Value.Material); if (role == null) continue;
            if (!res.TryGetValue(role, out var d)) res[role] = d = new(); d[sh.Value.Level] = img.C[i]!;
        }
        return res.ToDictionary(kv => kv.Key, kv => kv.Value.Values.Distinct().ToList());
    }

    public override void Validate(Project p)
    {
        Ids.Require(piece.Id, "id");
        if (p.Pieces.ContainsKey(piece.Id)) throw new CommandException($"id: piece '{piece.Id}' already exists.");
        if (!Slots.All.Contains(piece.Slot)) throw new CommandException($"slot: '{piece.Slot}' must be one of {string.Join(", ", Slots.All)}.");
        if (!Slots.Kinds.Contains(piece.Kind)) throw new CommandException($"kind: '{piece.Kind}' must be one of {string.Join(", ", Slots.Kinds)}.");
        if (piece.Kind == "flowing") throw new CommandException("kind: flowing pieces are not built yet (version 1 has fitted and rigid pieces). The kind is reserved.");
        if (size.Length != 2 || size[0] < 1 || size[1] < 1 || size[0] > 256 || size[1] > 256) throw new CommandException("size: must be two numbers from 1 to 256.");
        foreach (var f in piece.Facings.Keys) Facing.Require(f, "facings");
        foreach (var f in piece.Facings.Keys) if (p.Documents.ContainsKey($"{piece.Id}.{f}")) throw new CommandException($"id: document '{piece.Id}.{f}' already exists.");
    }
    public override void Apply(Project p)
    {
        _docs.Clear();
        foreach (var (f, pf) in piece.Facings)
        {
            string id = $"{piece.Id}.{f}"; pf.Image = id;
            var img = art != null && art.TryGetValue(f, out var a) ? a : new Img(size[0], size[1]);
            p.Documents[id] = DocImg.ToDocument(id, "piece_art", img, size[0], size[1]); _docs.Add(id);
        }
        if (portraitArt is { Count: > 0 })
        {
            piece.Portrait = new PiecePortrait();
            foreach (var (k, img) in portraitArt)
            {
                string id = $"{piece.Id}.{k}"; if (p.Documents.ContainsKey(id)) throw new CommandException($"id: document '{id}' already exists.");
                p.Documents[id] = DocImg.ToDocument(id, "piece_art", img, img.W, img.H); _docs.Add(id);
                if (k == "portrait") piece.Portrait.Image = id; else piece.Portrait.BackImage = id;
                foreach (var (role, ids) in PortraitSwapColors(p, img)) { piece.Portrait.Swap ??= new(); if (!piece.Portrait.Swap.TryGetValue(role, out var ex)) piece.Portrait.Swap[role] = ex = []; foreach (var c in ids) if (!ex.Contains(c)) ex.Add(c); }
            }
        }
        p.Pieces[piece.Id] = piece;
    }
    public override void Undo(Project p) { foreach (var d in _docs) p.Documents.Remove(d); p.Pieces.Remove(piece.Id); }
}

/// <summary>Changes one facing of a piece: its anchor and order, or adds the facing (optionally as a copy of another).</summary>
public sealed class SetPieceFacingCommand(string pieceId, string facing, int[]? anchor, int? order, string? copyFrom = null) : Command
{
    private PieceFacing? _old; private bool _created; private string? _docId;
    public override string Name => $"Set {pieceId} {facing}";
    public override void Validate(Project p)
    {
        var pc = p.Pieces.GetValueOrDefault(pieceId) ?? throw new CommandException($"pieceId: piece '{pieceId}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
        Facing.Require(facing);
        if (anchor is { Length: not 2 }) throw new CommandException("point: must be two numbers [x, y].");
        if (copyFrom != null && !pc.Facings.ContainsKey(copyFrom)) throw new CommandException($"copyFrom: piece '{pieceId}' has no art for '{copyFrom}'. It has: {string.Join(", ", pc.Facings.Keys)}.");
        if (!pc.Facings.ContainsKey(facing) && copyFrom == null && pc.Facings.Count == 0) throw new CommandException("facing: a piece without art needs create_piece with facings first.");
    }
    public override void Apply(Project p)
    {
        var pc = p.Pieces[pieceId];
        _created = !pc.Facings.ContainsKey(facing); _old = _created ? null : TileJson.Clone(pc.Facings[facing]); _docId = $"{pieceId}.{facing}";
        if (_created)
        {
            string from = copyFrom ?? pc.Facings.Keys.First(); var src = p.GetDocument(pc.Facings[from].Image);
            var d = DocImg.ToDocument(_docId, "piece_art", copyFrom != null ? DocImg.Of(src) : new Img(src.Width, src.Height), src.Width, src.Height);
            p.Documents[_docId] = d;
            pc.Facings[facing] = new PieceFacing { Image = _docId, Anchor = pc.Facings[from].Anchor, Order = pc.Facings[from].Order };
        }
        var pf = pc.Facings[facing]; if (anchor != null) pf.Anchor = anchor; if (order != null) pf.Order = order;
    }
    public override void Undo(Project p)
    {
        var pc = p.Pieces[pieceId];
        if (_created) { pc.Facings.Remove(facing); p.Documents.Remove(_docId!); } else pc.Facings[facing] = _old!;
    }
}

/// <summary>Refits a fitted piece to another body, row by row: each row of the art is stretched or squeezed so it spans the new body's silhouette the way it spanned the old one's.</summary>
public sealed class FitPieceCommand(string pieceId, string bodyId) : Command
{
    private PieceFile? _oldPiece; private readonly Dictionary<string, Document?> _oldDocs = [];
    public override string Name => $"Fit {pieceId} to {bodyId}";
    public override void Validate(Project p)
    {
        var pc = p.Pieces.GetValueOrDefault(pieceId) ?? throw new CommandException($"pieceId: piece '{pieceId}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
        BodyLibrary.Get(p, bodyId, "bodyId");
        if (pc.Kind != "fitted") throw new CommandException($"pieceId: '{pieceId}' is a {pc.Kind} piece. Only fitted pieces are refitted; rigid pieces hang from an anchor and fit any body.");
    }
    public override void Apply(Project p)
    {
        var pc = p.Pieces[pieceId]; _oldPiece = TileJson.Clone(pc); _oldDocs.Clear();
        string fromId = pc.Bodies?.FirstOrDefault() ?? "male"; var from = BodyLibrary.Get(p, fromId); var to = BodyLibrary.Get(p, bodyId);
        var (fx, fy) = CharacterRenderer.BodyOffset(p, from); var (tx, ty) = CharacterRenderer.BodyOffset(p, to);
        pc.Fits ??= new(); var fits = pc.Fits[bodyId] = new();
        foreach (var (f, pf) in pc.Facings)
        {
            var src = p.GetDocument(pf.Image); var art = DocImg.Of(src);
            var sb = Directions.BodyFacing(from, p.Theme, f); var tb = Directions.BodyFacing(to, p.Theme, f);
            var o = new Img(src.Width, src.Height);
            for (int y = 0; y < src.Height; y++)
            {
                var se = Extent(sb, y - fy, fx); var te = Extent(tb, y - ty, tx);
                for (int x = 0; x < src.Width; x++)
                {
                    int sx;
                    if (se == null || te == null) sx = x;
                    else if (x < te.Value.X0) sx = se.Value.X0 - (te.Value.X0 - x);
                    else if (x > te.Value.X1) sx = se.Value.X1 + (x - te.Value.X1);
                    else sx = te.Value.X1 == te.Value.X0 ? se.Value.X0 : se.Value.X0 + (int)Math.Round((x - te.Value.X0) * (double)(se.Value.X1 - se.Value.X0) / (te.Value.X1 - te.Value.X0), MidpointRounding.AwayFromZero);
                    var c = art[sx, y]; if (c != null) o.Set(x, y, c);
                }
            }
            string id = $"{pieceId}.{f}.{bodyId}"; _oldDocs[id] = p.Documents.GetValueOrDefault(id);
            p.Documents[id] = DocImg.ToDocument(id, "piece_art", o, src.Width, src.Height); fits[f] = id;
        }
        if (pc.Bodies != null && !pc.Bodies.Contains(bodyId)) pc.Bodies.Add(bodyId);
    }
    private static (int X0, int X1)? Extent(Img body, int y, int offX)
    {
        if (y < 0 || y >= body.H) return null; int x0 = -1, x1 = -1;
        for (int x = 0; x < body.W; x++) if (body[x, y] != null) { if (x0 < 0) x0 = x; x1 = x; }
        return x0 < 0 ? null : (x0 + offX, x1 + offX);
    }
    public override void Undo(Project p)
    {
        p.Pieces[pieceId] = _oldPiece!;
        foreach (var (id, d) in _oldDocs) { if (d == null) p.Documents.Remove(id); else p.Documents[id] = d; }
    }
}

public sealed class DeletePieceCommand(string pieceId) : Command
{
    private PieceFile? _old; private readonly Dictionary<string, Document> _docs = [];
    public override string Name => $"Delete piece {pieceId}";
    public override void Validate(Project p)
    {
        if (!p.Pieces.ContainsKey(pieceId)) throw new CommandException($"pieceId: piece '{pieceId}' does not exist.");
        var users = p.Characters.Values.Where(c => c.Pieces.Contains(pieceId)).Select(c => c.Id).ToList();
        if (users.Count > 0) throw new CommandException($"pieceId: piece '{pieceId}' is worn by {string.Join(", ", users)}. Take it off them first.");
    }
    public override void Apply(Project p)
    {
        _old = p.Pieces[pieceId]; _docs.Clear();
        foreach (var d in p.Documents.Keys.Where(k => k == pieceId || k.StartsWith(pieceId + ".")).ToList()) { _docs[d] = p.Documents[d]; p.Documents.Remove(d); }
        p.Pieces.Remove(pieceId);
    }
    public override void Undo(Project p) { p.Pieces[pieceId] = _old!; foreach (var (k, d) in _docs) p.Documents[k] = d; }
}

// ---------- the first set ----------

/// <summary>The starter pieces: short hair and four held tools drawn as character grids, plus a tunic and trousers made from the body's own part maps.</summary>
public static class StarterPieces
{
    public static readonly string[] Generated = ["tunic", "trousers"];
    private static JsonNode? _doc;
    private static JsonNode Doc()
    {
        if (_doc != null) return _doc;
        using var s = typeof(StarterPieces).Assembly.GetManifestResourceStream("characters/starter_pieces.json") ?? throw new InvalidOperationException("missing starter_pieces.json");
        return _doc = JsonNode.Parse(s)!;
    }
    public static IReadOnlyList<string> Ids => Doc()["pieces"]!.AsArray().Select(p => p!["piece"]!["id"]!.GetValue<string>()).Concat(Generated).ToList();

    /// <summary>The command that adds a starter piece to a project.</summary>
    public static Command Create(Project p, string starterId, string? newId = null)
    {
        newId ??= starterId;
        if (!Ids.Contains(starterId)) throw new CommandException($"from: starter piece '{starterId}' does not exist. Starter pieces: {string.Join(", ", Ids)}.");
        if (Generated.Contains(starterId)) return Fitted(p, starterId, newId);
        var node = Doc()["pieces"]!.AsArray().First(n => n!["piece"]!["id"]!.GetValue<string>() == starterId)!;
        var piece = System.Text.Json.JsonSerializer.Deserialize<PieceFile>(node["piece"]!.ToJsonString(), GsJson.Options)!; piece.Id = newId;
        var size = node["size"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray(); var anchor = node["anchor"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray();
        var pal = Doc()["palette"]!.AsObject().ToDictionary(kv => kv.Key[0], kv => kv.Value!.GetValue<string>());
        if (node["palette"] is JsonObject own) foreach (var kv in own) pal[kv.Key[0]] = kv.Value!.GetValue<string>();
        var art = new Dictionary<string, Img>();
        foreach (var (f, rows) in node["art"]!.AsObject())
        {
            var img = new Img(size[0], size[1]); var r = rows!.AsArray();
            for (int y = 0; y < r.Count; y++) { string row = r[y]!.GetValue<string>(); for (int x = 0; x < row.Length; x++) if (row[x] != '.') img.Set(x, y, Shade.Resolve(p.Theme, pal[row[x]])); }
            art[f] = img; piece.Facings[f] = new PieceFacing { Image = "", Anchor = anchor };
        }
        // roles that can be swapped (hair) name the colours they are painted in
        foreach (var (rname, role) in piece.Roles)
        {
            string? mat = SwapRoles.MaterialOf(role.Swatch); if (mat == null) continue;
            role.Colors = pal.Values.Where(v => v.StartsWith(mat + ".")).OrderBy(v => v, StringComparer.Ordinal).Select(v => Shade.Resolve(p.Theme, v)).Distinct().ToList();
        }
        return new CreatePieceCommand(piece, size, art, StarterPortraits.For(p, starterId));
    }

    private static Command Fitted(Project p, string starterId, string newId)
    {
        bool tunic = starterId == "tunic"; var body = BodyLibrary.Get(p, "male"); var (fw, fh) = CharacterRenderer.FrameSize(p); var (ox, oy) = CharacterRenderer.BodyOffset(p, body);
        var piece = new PieceFile { Id = newId, Name = tunic ? "Tunic" : "Trousers", Slot = tunic ? "torso" : "legs", Kind = "fitted", Bodies = ["male"], Roles = new() { ["main"] = new PieceRole { Swatch = tunic ? "red" : "wood", Levels = 3 } } };
        var art = new Dictionary<string, Img>();
        foreach (var f in Facing.Built)
        {
            var src = body.Render(p.Theme, f); var img = new Img(fw, fh);
            for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++)
            {
                var c = src[x, y]; if (c == null) continue; char part = src.PartAt(x, y);
                bool inPiece = tunic ? part is 'T' or 'P' || (part is 'A' or 'B' && y <= 18) : part is 'L' or 'R' && y <= 29;
                if (!inPiece) continue;
                var s = Shade.Of(p.Theme, c); string mat = tunic ? "red" : "wood";
                string ramp = s == null ? c : p.Theme.File.Ramps.ContainsKey(mat) ? p.Theme.File.Ramps[mat][Math.Clamp(s.Value.Level, 0, p.Theme.File.Ramps[mat].Length - 1)] : c;
                img.Set(x + ox, y + oy, ramp, part);
            }
            art[f] = img; piece.Facings[f] = new PieceFacing { Image = "" };
        }
        return new CreatePieceCommand(piece, [fw, fh], art, StarterPortraits.For(p, starterId));
    }
}

// ---------- checks ----------

public sealed record CharacterProblem(string Check, string Facing, string Detail);

public static class CharacterChecks
{
    public static List<CharacterProblem> Check(Project p, CharacterFile c)
    {
        var res = new List<CharacterProblem>(); var (fw, fh) = CharacterRenderer.FrameSizeFor(p, c);
        foreach (var f in Facing.All)
        {
            Composed comp;
            try { comp = CharacterRenderer.Compose(p, c, f); }
            catch (CommandException e) { res.Add(new("error", f, e.Message)); continue; }
            foreach (var w in comp.Warnings) res.Add(new(w.Contains("no art for") ? "missing_facing" : "piece", f, w));
            foreach (var l in comp.Layers)
            {
                // pieces leaving the frame are clipped on placement, so look at what was cut: compare with an unclipped placement
                if (l.Slot != "body" && l.Image.Count > 0 && p.Pieces.TryGetValue(l.Name.Replace(".back", ""), out var pc))
                {
                    var b = l.Image.Bounds()!.Value;
                    if (b.X0 == 0 || b.Y0 == 0 || b.X1 == fw - 1 || b.Y1 == fh - 1) res.Add(new("leaves_frame", f, $"piece '{pc.Id}' touches the edge of the {fw}x{fh} frame and may be cut off."));
                }
                int stray = 0;
                for (int y = 0; y < l.Image.H; y++) for (int x = 0; x < l.Image.W; x++)
                    if (l.Image[x, y] != null && !new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }.Any(d => l.Image[x + d.Item1, y + d.Item2] != null)) stray++;
                if (stray > 0) res.Add(new("stray_pixels", f, $"layer '{l.Name}' has {stray} single pixel(s) with no neighbour."));
            }
            // skin showing through: a skin pixel of the body that sits between covered pixels of a torso or legs piece, in the same row
            foreach (var l in comp.Layers.Where(l => l.Slot is "torso" or "legs"))
            {
                var body = comp.Layers[0].Image; int holes = 0;
                for (int y = 0; y < fh; y++)
                {
                    int first = -1, last = -1; for (int x = 0; x < fw; x++) if (l.Image[x, y] != null) { if (first < 0) first = x; last = x; }
                    if (first < 0) continue;
                    for (int x = first + 1; x < last; x++) if (l.Image[x, y] == null && body[x, y] != null && body.ShadeAt(p.Theme, x, y) is { Material: "skin" }) holes++;
                }
                if (holes > 0) res.Add(new("skin_through", f, $"{holes} skin pixel(s) show through '{l.Name}'."));
            }
        }
        return res;
    }
}
