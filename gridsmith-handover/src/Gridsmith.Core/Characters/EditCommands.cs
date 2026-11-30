using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

/// <summary>What can be changed on a piece after it is made. Null means leave it as it is. The art itself is painted with draw on the piece's documents.</summary>
public sealed record PieceEdit(string? Name = null, List<string>? Bodies = null, bool? OneSided = null, int[]? GripPoint = null, Dictionary<string, double>? GripAngles = null, List<string>? Hides = null, Dictionary<string, PieceRole>? Roles = null);

/// <summary>Changes a piece's settings: name, bodies it is made for, one-sided, the grip of a held item, the slots it hides and its colour roles.</summary>
public sealed class EditPieceCommand(string pieceId, PieceEdit edit) : Command
{
    private PieceFile? _old;
    public override string Name => $"Edit piece {pieceId}";
    public override void Validate(Project p)
    {
        if (!p.Pieces.ContainsKey(pieceId)) throw new CommandException($"pieceId: piece '{pieceId}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
        foreach (var b in edit.Bodies ?? []) BodyLibrary.Get(p, b, "bodies");
        if (edit.Bodies is { Count: 0 }) throw new CommandException("bodies: name at least one body the piece is made for.");
        if (edit.GripPoint is { Length: not 2 }) throw new CommandException("gripPoint: must be two numbers [x, y].");
        foreach (var h in edit.Hides ?? []) if (!Slots.All.Contains(h)) throw new CommandException($"hides: '{h}' must be one of {string.Join(", ", Slots.All)}.");
        foreach (var (a, _) in edit.GripAngles ?? new()) Facing.Require(a, "gripAngles");
        foreach (var (role, r) in edit.Roles ?? new())
        {
            if (role.Length == 0) throw new CommandException("roles: a role needs a name (main, trim, metal ...).");
            foreach (var c in r.Colors ?? []) if (!p.Theme.Has(c)) throw new CommandException($"roles.{role}: colour '{c}' is not in the theme.");
            if (r.Levels < 1 || r.Levels > 8) throw new CommandException($"roles.{role}: levels must be 1 to 8.");
        }
    }
    public override void Apply(Project p)
    {
        var pc = p.Pieces[pieceId]; _old = TileJson.Clone(pc);
        if (edit.Name != null) pc.Name = edit.Name.Length == 0 ? null : edit.Name;
        if (edit.Bodies != null) pc.Bodies = [.. edit.Bodies.Distinct()];
        if (edit.OneSided != null) pc.OneSided = edit.OneSided;
        if (edit.GripPoint != null || edit.GripAngles != null)
        {
            pc.Grip ??= new PieceGrip(); if (edit.GripPoint != null) pc.Grip.Point = edit.GripPoint;
            if (edit.GripAngles != null) pc.Grip.Angles = edit.GripAngles.Count == 0 ? null : new(edit.GripAngles);
        }
        if (edit.Hides != null) pc.Hides = edit.Hides.Count == 0 ? null : [.. edit.Hides.Distinct()];
        if (edit.Roles != null) pc.Roles = new(edit.Roles);
    }
    public override void Undo(Project p) => p.Pieces[pieceId] = _old!;
}

/// <summary>One change to a project body: pixels (a palette character, '.' to erase), part-map cells, and anchors. Each pixel is [x, y, character]; each part cell is [x, y, part character].</summary>
public sealed record BodyEdit(string Facing, List<(int X, int Y, char Pixel, char? Part)>? Pixels = null, List<(int X, int Y, char Part)>? Parts = null, Dictionary<string, int[]>? Anchors = null);

/// <summary>Paints a project's own body: pixels, which body part each pixel belongs to, and the anchors. Built-in bodies are read-only; make a copy first.</summary>
public sealed class EditBodyCommand(string bodyId, BodyEdit edit) : Command
{
    private BodyFile? _old;
    public override string Name => $"Edit body {bodyId}";
    public override void Validate(Project p)
    {
        if (!p.Bodies.ContainsKey(bodyId)) throw new CommandException(BodyLibrary.BuiltInIds.Contains(bodyId) ? $"bodyId: '{bodyId}' is a built-in body and is read-only. Copy it with create_body first, then edit the copy." : $"bodyId: body '{bodyId}' does not exist. Your bodies: {(p.Bodies.Count == 0 ? "(none)" : string.Join(", ", p.Bodies.Keys))}.");
        var body = new Body(bodyId, p.Bodies[bodyId], false);
        if (!body.Has(edit.Facing)) throw new CommandException($"facing: body '{bodyId}' has no drawn '{edit.Facing}'. Drawn: {string.Join(", ", body.DrawnFacings)}.");
        int w = body.W, h = body.H;
        foreach (var (x, y, px, part) in edit.Pixels ?? [])
        {
            if (x < 0 || y < 0 || x >= w || y >= h) throw new CommandException($"pixels: ({x},{y}) is outside the {w}x{h} body.");
            if (px != '.' && !body.File.Palette.ContainsKey(px.ToString())) throw new CommandException($"pixels: character '{px}' is not in the body's palette ({string.Join(" ", body.File.Palette.Keys)}).");
            if (part is { } pc && pc != '.' && !body.File.Parts.ContainsKey(pc.ToString())) throw new CommandException($"pixels: part '{pc}' is not a part of this body ({string.Join(" ", body.File.Parts.Select(kv => kv.Key + "=" + kv.Value))}).");
        }
        foreach (var (x, y, part) in edit.Parts ?? [])
        {
            if (x < 0 || y < 0 || x >= w || y >= h) throw new CommandException($"parts: ({x},{y}) is outside the {w}x{h} body.");
            if (part != '.' && !body.File.Parts.ContainsKey(part.ToString())) throw new CommandException($"parts: '{part}' is not a part of this body ({string.Join(" ", body.File.Parts.Select(kv => kv.Key + "=" + kv.Value))}).");
        }
        foreach (var (name, pt) in edit.Anchors ?? new())
        {
            if (pt.Length != 2) throw new CommandException($"anchors.{name}: must be [x, y].");
            if (pt[0] < 0 || pt[1] < 0 || pt[0] >= w || pt[1] >= h) throw new CommandException($"anchors.{name}: ({pt[0]},{pt[1]}) is outside the {w}x{h} body.");
        }
    }
    public override void Apply(Project p)
    {
        _old = TileJson.Clone(p.Bodies[bodyId]); var file = TileJson.Clone(_old);
        var f = file.Bodies[bodyId][edit.Facing.ToUpperInvariant()]; int w = file.Size[0];
        var px = f.Pixels.Select(r => r.ToCharArray()).ToArray(); var pt = f.Parts.Select(r => r.ToCharArray()).ToArray();
        foreach (var (x, y, c, part) in edit.Pixels ?? [])
        {
            px[y][x] = c;
            if (c == '.') pt[y][x] = '.';
            else if (part is { } pp) pt[y][x] = pp;
            else if (pt[y][x] == '.') pt[y][x] = NearestPart(pt, x, y, w, px.Length);
        }
        foreach (var (x, y, part) in edit.Parts ?? []) { pt[y][x] = part; }
        f.Pixels = px.Select(r => new string(r)).ToList(); f.Parts = pt.Select(r => new string(r)).ToList();
        if (edit.Anchors != null) { f.Anchors ??= new(); foreach (var (n, a) in edit.Anchors) f.Anchors[n] = a; }
        p.Bodies[bodyId] = file;
    }
    /// <summary>A new pixel joins the part of the closest pixel that already has one, so the body stays consistent.</summary>
    private static char NearestPart(char[][] parts, int x, int y, int w, int h)
    {
        for (int r = 1; r < Math.Max(w, h); r++)
            for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue; int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && parts[ny][nx] != '.') return parts[ny][nx];
            }
        return '.';
    }
    public override void Undo(Project p) => p.Bodies[bodyId] = _old!;
}

public sealed class DeleteRigCommand(string rigId) : Command
{
    private RigFile? _old; private readonly List<string> _docs = [];
    public override string Name => $"Delete rig {rigId}";
    public override void Validate(Project p) { if (!p.Rigs.ContainsKey(rigId)) throw new CommandException($"id: rig '{rigId}' does not exist. Rigs: {(p.Rigs.Count == 0 ? "(none)" : string.Join(", ", p.Rigs.Keys))}."); }
    public override void Apply(Project p)
    {
        _old = p.Rigs[rigId]; p.Rigs.Remove(rigId); _docs.Clear();
        foreach (var d in p.Documents.Values) if (d.Def.Sprite?.Rig == rigId) { d.Def.Sprite.Rig = null; _docs.Add(d.Id); }
    }
    public override void Undo(Project p) { p.Rigs[rigId] = _old!; foreach (var d in _docs) if (p.Documents.TryGetValue(d, out var doc) && doc.Def.Sprite != null) doc.Def.Sprite.Rig = rigId; }
}

/// <summary>Turns a rigged sprite into a character with eight facings (the same steps build_directions takes): transfers the sprite onto a base body, makes the character, then writes its facings into a document.</summary>
public static class DirectionBuilder
{
    public sealed record Plan(List<Command> Commands, List<string> Warnings, string CharacterId, string Target);

    /// <summary>For an existing character id this only rebuilds its facings. For a sprite document id it needs the sprite's rig (suggest it first).</summary>
    public static Plan Make(Project p, string id, string? bodyId, string? into, IReadOnlyList<string>? facings)
    {
        var cmds = new List<Command>(); var warnings = new List<string>();
        foreach (var f in facings ?? []) Facing.Require(f, "facings");
        if (!p.Characters.ContainsKey(id))
        {
            var d = p.Documents.GetValueOrDefault(id) ?? throw new CommandException($"documentId: '{id}' is neither a character nor a document. Documents: {string.Join(", ", p.Documents.Keys)}.");
            string? rigId = d.Def.Sprite?.Rig; if (rigId == null || !p.Rigs.TryGetValue(rigId, out var rig)) throw new CommandException($"documentId: '{d.Id}' has no rig yet. Suggest a rig first.");
            string baseId = bodyId ?? d.Def.Sprite?.Body ?? "male"; var baseBody = BodyLibrary.Get(p, baseId, "bodyId");
            string newBody = id + "_body"; var file = BodyTransfer.Transfer(p, d, rig, baseBody, newBody);
            warnings.AddRange(Rigging.Problems(d, rig));
            cmds.Add(new SaveBodyCommand(newBody, file, replace: p.Bodies.ContainsKey(newBody)));
            var old = p.Characters.GetValueOrDefault(id);
            cmds.Add(new SaveCharacterCommand(new CharacterFile { Id = id, Body = newBody, HasWeapon = d.Def.Sprite?.HasWeapon ?? false, Pieces = old?.Pieces ?? [], Swatches = old?.Swatches }));
        }
        string target = into ?? id + "_facings";
        cmds.Add(new BuildDirectionsCommand(id, target, facings));
        return new Plan(cmds, warnings, id, target);
    }
}

/// <summary>Gives a piece portrait art to draw (a blank 96x96 picture), or a second layer behind the shoulders (long hair).</summary>
public sealed class AddPiecePortraitCommand(string pieceId, bool back = false) : Command
{
    private PiecePortrait? _old; private string? _doc;
    public override string Name => $"Add portrait art to {pieceId}";
    public override void Validate(Project p)
    {
        var pc = p.Pieces.GetValueOrDefault(pieceId) ?? throw new CommandException($"pieceId: piece '{pieceId}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
        if (!back && pc.Portrait?.Image != null) throw new CommandException($"pieceId: '{pieceId}' already has portrait art (piece:{pieceId}:portrait).");
        if (back && pc.Portrait?.Image == null) throw new CommandException($"back: '{pieceId}' needs its front portrait art first.");
        if (back && pc.Portrait?.BackImage != null) throw new CommandException($"pieceId: '{pieceId}' already has a back layer (piece:{pieceId}:portrait.back).");
        if (p.Documents.ContainsKey($"{pieceId}.{(back ? "portrait.back" : "portrait")}")) throw new CommandException($"id: document '{pieceId}.{(back ? "portrait.back" : "portrait")}' already exists.");
    }
    public override void Apply(Project p)
    {
        var pc = p.Pieces[pieceId]; _old = pc.Portrait == null ? null : TileJson.Clone(pc.Portrait); var sz = BustLibrary.File.Size;
        _doc = $"{pieceId}.{(back ? "portrait.back" : "portrait")}"; p.Documents[_doc] = DocImg.ToDocument(_doc, "piece_art", new Img(sz[0], sz[1]), sz[0], sz[1]);
        pc.Portrait ??= new PiecePortrait(); if (back) pc.Portrait.BackImage = _doc; else pc.Portrait.Image = _doc;
    }
    public override void Undo(Project p) { p.Documents.Remove(_doc!); p.Pieces[pieceId].Portrait = _old; }
}

/// <summary>
/// Adds, or removes, a second drawing on one facing of a piece: a back layer (drawn behind the body, such as the hair behind the shoulders)
/// or a hide mask (every pixel painted here is cut out of the pieces in the slots this piece hides). The new drawing is blank, the size of the facing's art, named &lt;piece&gt;.&lt;facing&gt;.back or .hide.
/// </summary>
public sealed class SetPieceLayerCommand(string pieceId, string facing, string layer, bool remove = false) : Command
{
    public static readonly string[] Layers = ["back", "hide"];
    private PieceFacing? _old; private Document? _oldDoc; private string? _doc;
    public override string Name => $"{(remove ? "Remove" : "Add")} {layer} layer on {pieceId} {facing}";
    private static string DocOf(string pieceId, string facing, string layer) => $"{pieceId}.{facing}.{layer}";
    public override void Validate(Project p)
    {
        var pc = p.Pieces.GetValueOrDefault(pieceId) ?? throw new CommandException($"pieceId: piece '{pieceId}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
        if (!Layers.Contains(layer)) throw new CommandException($"layer: '{layer}' must be one of {string.Join(", ", Layers)}.");
        Facing.Require(facing);
        if (!pc.Facings.TryGetValue(facing, out var pf)) throw new CommandException($"facing: piece '{pieceId}' has no art drawn for '{facing}'. It has: {string.Join(", ", pc.Facings.Keys)}. A mirrored facing uses the layers of the facing it is mirrored from.");
        bool has = (layer == "back" ? pf.BackImage : pf.HideMask) != null;
        if (remove && !has) throw new CommandException($"layer: '{pieceId}' {facing} has no {layer} layer to remove.");
        if (!remove && has) throw new CommandException($"layer: '{pieceId}' {facing} already has a {layer} layer ({DocOf(pieceId, facing, layer)}).");
        if (!remove && p.Documents.ContainsKey(DocOf(pieceId, facing, layer))) throw new CommandException($"id: document '{DocOf(pieceId, facing, layer)}' already exists.");
    }
    public override void Apply(Project p)
    {
        var pf = p.Pieces[pieceId].Facings[facing]; _old = TileJson.Clone(pf); _doc = DocOf(pieceId, facing, layer); _oldDoc = p.Documents.GetValueOrDefault(_doc);
        if (remove) { p.Documents.Remove(_doc); if (layer == "back") pf.BackImage = null; else pf.HideMask = null; return; }
        var src = p.GetDocument(pf.Image);
        p.Documents[_doc] = DocImg.ToDocument(_doc, "piece_art", new Img(src.Width, src.Height), src.Width, src.Height);
        if (layer == "back") pf.BackImage = _doc; else pf.HideMask = _doc;
    }
    public override void Undo(Project p)
    {
        p.Pieces[pieceId].Facings[facing] = _old!;
        if (_oldDoc != null) p.Documents[_doc!] = _oldDoc; else p.Documents.Remove(_doc!);
    }
}

public enum CharacterAssetKind { Body, Piece, Character }

/// <summary>
/// Renames a body of the project, a piece or a character, and everything that refers to it, as one undo step.
/// A body is named by the characters that stand on it and the pieces made for it; a piece by the characters that wear it and by the documents holding its art (piece.facing, piece.facing.back, piece.portrait...);
/// a character by its built animations (character.animation, in documents and motions). Built-in bodies cannot be renamed.
/// </summary>
public sealed class RenameCharacterAssetCommand(CharacterAssetKind kind, string oldId, string newId) : Command
{
    public override string Name => $"Rename {kind.ToString().ToLowerInvariant()} {oldId} to {newId}";

    /// <summary>The documents that belong to the asset, mapped to their new ids (a piece's art, a character's animations).</summary>
    private Dictionary<string, string> Moves(Project p, string a, string b)
    {
        var res = new Dictionary<string, string>();
        string Map(string id) => id == a ? b : id.StartsWith(a + ".") ? b + id[a.Length..] : id;
        void Add(string? id) { if (id != null && p.Documents.ContainsKey(id) && Map(id) != id) res[id] = Map(id); }
        if (kind == CharacterAssetKind.Piece && p.Pieces.TryGetValue(a, out var pc))
        {
            foreach (var f in pc.Facings.Values) { Add(f.Image); Add(f.BackImage); Add(f.HideMask); }
            Add(pc.Portrait?.Image); Add(pc.Portrait?.BackImage);
            if (pc.Fits != null) foreach (var d in pc.Fits.Values) foreach (var id in d.Values) Add(id);
        }
        else if (kind == CharacterAssetKind.Character)
            foreach (var an in Animations.All) Add($"{a}.{an.Name}");
        return res;
    }

    public override void Validate(Project p)
    {
        Ids.Require(newId, "newId");
        if (newId == oldId) throw new CommandException("newId: that is already the name.");
        switch (kind)
        {
            case CharacterAssetKind.Body:
                if (BodyLibrary.BuiltInIds.Contains(oldId)) throw new CommandException($"id: '{oldId}' is a built-in body and cannot be renamed. Copy it to a new body instead.");
                if (!p.Bodies.ContainsKey(oldId)) throw new CommandException($"id: body '{oldId}' does not exist. Your bodies: {string.Join(", ", p.Bodies.Keys)}.");
                if (p.Bodies.ContainsKey(newId) || BodyLibrary.BuiltInIds.Contains(newId)) throw new CommandException($"newId: '{newId}' is already used by another body.");
                break;
            case CharacterAssetKind.Piece:
                if (!p.Pieces.ContainsKey(oldId)) throw new CommandException($"id: piece '{oldId}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
                if (p.Pieces.ContainsKey(newId)) throw new CommandException($"newId: '{newId}' is already used by another piece.");
                break;
            default:
                if (!p.Characters.ContainsKey(oldId)) throw new CommandException($"id: character '{oldId}' does not exist. Characters: {string.Join(", ", p.Characters.Keys)}.");
                if (p.Characters.ContainsKey(newId)) throw new CommandException($"newId: '{newId}' is already used by another character.");
                break;
        }
        foreach (var (from, to) in Moves(p, oldId, newId)) if (p.Documents.ContainsKey(to)) throw new CommandException($"newId: document '{to}' (the new name of '{from}') already exists.");
        if (kind == CharacterAssetKind.Character) foreach (var an in Animations.All) if (p.Motions.ContainsKey($"{oldId}.{an.Name}") && p.Motions.ContainsKey($"{newId}.{an.Name}")) throw new CommandException($"newId: motion '{newId}.{an.Name}' already exists.");
    }

    public override void Apply(Project p) => Do(p, oldId, newId);
    public override void Undo(Project p) => Do(p, newId, oldId);

    private static void Swap(List<string>? l, string a, string b) { if (l == null) return; for (int i = 0; i < l.Count; i++) if (l[i] == a) l[i] = b; }

    private void Do(Project p, string a, string b)
    {
        var moves = Moves(p, a, b);
        string Map(string? id) => id != null && moves.TryGetValue(id, out var to) ? to : id ?? "";
        switch (kind)
        {
            case CharacterAssetKind.Body:
            {
                var bf = p.Bodies[a]; p.Bodies.Remove(a); p.Bodies[b] = bf; if (bf.Bodies.Remove(a, out var drawn)) bf.Bodies[b] = drawn; // the file names its body too
                foreach (var c in p.Characters.Values) if (c.Body == a) c.Body = b;
                foreach (var pc in p.Pieces.Values)
                {
                    Swap(pc.Bodies, a, b);
                    if (pc.Fits != null && pc.Fits.Remove(a, out var fits)) pc.Fits[b] = fits;
                }
                break;
            }
            case CharacterAssetKind.Piece:
            {
                foreach (var (from, to) in moves) MoveDoc(p, from, to);
                var pc = p.Pieces[a]; p.Pieces.Remove(a); pc.Id = b; p.Pieces[b] = pc;
                foreach (var f in pc.Facings.Values) { f.Image = Map(f.Image); if (f.BackImage != null) f.BackImage = Map(f.BackImage); if (f.HideMask != null) f.HideMask = Map(f.HideMask); }
                if (pc.Portrait != null) { if (pc.Portrait.Image != null) pc.Portrait.Image = Map(pc.Portrait.Image); if (pc.Portrait.BackImage != null) pc.Portrait.BackImage = Map(pc.Portrait.BackImage); }
                if (pc.Fits != null) foreach (var d in pc.Fits.Values) foreach (var k in d.Keys.ToList()) d[k] = Map(d[k]);
                foreach (var c in p.Characters.Values) Swap(c.Pieces, a, b);
                break;
            }
            default:
            {
                foreach (var (from, to) in moves) MoveDoc(p, from, to);
                var ch = p.Characters[a]; p.Characters.Remove(a); ch.Id = b; p.Characters[b] = ch;
                foreach (var an in Animations.All)
                    if (p.Motions.Remove($"{a}.{an.Name}", out var mo)) { mo.Id = $"{b}.{an.Name}"; p.Motions[mo.Id] = mo; }
                break;
            }
        }
        p.Version++;
    }

    private static void MoveDoc(Project p, string from, string to)
    {
        var d = p.Documents[from]; p.Documents.Remove(from); d.Def.Id = to; p.Documents[to] = d;
        RenameCommand.RenameKey(p.Publish.Assets, from, to); RenameCommand.RenameKey(p.Publish.Published, from, to);
    }
}
