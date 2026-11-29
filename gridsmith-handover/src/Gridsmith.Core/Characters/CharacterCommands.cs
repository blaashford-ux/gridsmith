using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

/// <summary>Who uses a body: characters, and pieces made for it.</summary>
public static class BodyUsage
{
    public static (List<string> Characters, List<string> Pieces) Of(Project p, string bodyId)
        => (p.Characters.Values.Where(c => c.Body == bodyId).Select(c => c.Id).ToList(), p.Pieces.Values.Where(x => x.Bodies?.Contains(bodyId) == true).Select(x => x.Id).ToList());
}

/// <summary>Adds a user body, or replaces one of the project's own. The built-in bodies are read-only: save a copy under another id.</summary>
public sealed class SaveBodyCommand(string id, BodyFile file, bool replace = false) : Command
{
    private BodyFile? _old;
    public override string Name => $"{(replace ? "Replace" : "Add")} body {id}";
    public override void Validate(Project p)
    {
        Ids.Require(id, "id");
        if (BodyLibrary.BuiltInIds.Contains(id)) throw new CommandException($"id: '{id}' is a built-in body and is read-only. Save it under another id.");
        if (p.Bodies.ContainsKey(id) && !replace) throw new CommandException($"needs overwrite: body '{id}' already exists. Pass replace: true to replace it (characters and pieces using it will be rebuilt on it).");
        if (!file.Bodies.ContainsKey(id)) throw new CommandException($"body: the file holds {string.Join(", ", file.Bodies.Keys)} but the id is '{id}'.");
        var problems = new Body(id, file, false).Problems();
        if (problems.Count > 0) throw new CommandException($"body: {problems.Count} problem(s): {string.Join(" ", problems.Take(6))}");
    }
    public override void Apply(Project p) { p.Bodies.TryGetValue(id, out _old); p.Bodies[id] = file; }
    public override void Undo(Project p) { if (_old == null) p.Bodies.Remove(id); else p.Bodies[id] = _old; }
}

public sealed class DeleteBodyCommand(string id) : Command
{
    private BodyFile? _old;
    public override string Name => $"Delete body {id}";
    public override void Validate(Project p)
    {
        if (!p.Bodies.ContainsKey(id)) throw new CommandException(BodyLibrary.BuiltInIds.Contains(id) ? $"id: '{id}' is a built-in body and cannot be deleted." : $"id: body '{id}' does not exist.");
        var (chars, pieces) = BodyUsage.Of(p, id);
        if (chars.Count > 0) throw new CommandException($"id: body '{id}' is used by {string.Join(", ", chars)}. Change them to another body first.");
    }
    public override void Apply(Project p) { _old = p.Bodies[id]; p.Bodies.Remove(id); }
    public override void Undo(Project p) => p.Bodies[id] = _old!;
}

public sealed class SaveRigCommand(RigFile rig) : Command
{
    private RigFile? _old;
    public override string Name => $"Save rig {rig.Id}";
    public override void Validate(Project p)
    {
        Ids.Require(rig.Id, "id");
        if (!Rigging.BodyTypes.Contains(rig.BodyType)) throw new CommandException($"bodyType: '{rig.BodyType}' must be one of {string.Join(", ", Rigging.BodyTypes)}.");
        var keys = new HashSet<string>();
        foreach (var part in rig.Parts)
        {
            Ids.Require(part.Name, "parts.name");
            if (part.Key.Length != 1) throw new CommandException($"parts.key: '{part.Key}' for part '{part.Name}' must be one character.");
            if (!keys.Add(part.Key)) throw new CommandException($"parts.key: '{part.Key}' is used by two parts.");
        }
    }
    public override void Apply(Project p) { p.Rigs.TryGetValue(rig.Id, out _old); p.Rigs[rig.Id] = rig; }
    public override void Undo(Project p) { if (_old == null) p.Rigs.Remove(rig.Id); else p.Rigs[rig.Id] = _old; }
}

public sealed class SaveCharacterCommand(CharacterFile c, bool replace = true) : Command
{
    private CharacterFile? _old;
    public override string Name => $"Save character {c.Id}";
    public override void Validate(Project p)
    {
        Ids.Require(c.Id, "id");
        if (p.Characters.ContainsKey(c.Id) && !replace) throw new CommandException($"id: character '{c.Id}' already exists.");
        BodyLibrary.Get(p, c.Body, "body");
        if (c.Kind is not ("player" or "woman" or "townsfolk" or "mob")) throw new CommandException($"kind: '{c.Kind}' must be player, woman, townsfolk or mob.");
        foreach (var pid in c.Pieces) if (!p.Pieces.ContainsKey(pid)) throw new CommandException($"pieces: piece '{pid}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
        foreach (var (mat, to) in c.Swatches ?? new()) { if (!p.Theme.File.Ramps.ContainsKey(mat)) throw new CommandException($"swatches: material '{mat}' is not in the theme. Known: {string.Join(", ", p.Theme.Materials)}."); if (!p.Theme.File.Ramps.ContainsKey(to)) throw new CommandException($"swatches: ramp '{to}' is not in the theme. Known: {string.Join(", ", p.Theme.Materials)}."); }
    }
    public override void Apply(Project p) { p.Characters.TryGetValue(c.Id, out _old); p.Characters[c.Id] = c; }
    public override void Undo(Project p) { if (_old == null) p.Characters.Remove(c.Id); else p.Characters[c.Id] = _old; }
}

public sealed class DeleteCharacterCommand(string id) : Command
{
    private CharacterFile? _old;
    public override string Name => $"Delete character {id}";
    public override void Validate(Project p) { if (!p.Characters.ContainsKey(id)) throw new CommandException($"id: character '{id}' does not exist. Characters: {string.Join(", ", p.Characters.Keys)}."); }
    public override void Apply(Project p) { _old = p.Characters[id]; p.Characters.Remove(id); }
    public override void Undo(Project p) => p.Characters[id] = _old!;
}

/// <summary>Writes a character's facings into a sprite document: one frame per facing, tagged facing_s … facing_nw. The "built" layer is rewritten each time; the "overrides" layer holds hand edits and is never touched.</summary>
public sealed class BuildDirectionsCommand(string characterId, string docId, IReadOnlyList<string>? facings = null) : Command
{
    private Document? _old;
    public override string Name => $"Build directions for {characterId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        if (!p.Characters.ContainsKey(characterId)) throw new CommandException($"documentId: character '{characterId}' does not exist. Characters: {string.Join(", ", p.Characters.Keys)}.");
        Ids.Require(docId, "documentId");
        foreach (var f in facings ?? []) Facing.Require(f, "facings");
        if (p.Documents.TryGetValue(docId, out var d) && d.Def.Kind != "sprite") throw new CommandException($"documentId: '{docId}' exists and is a {d.Def.Kind}, not a sprite.");
    }
    public override void Apply(Project p)
    {
        _old = p.Documents.GetValueOrDefault(docId);
        var c = p.Characters[characterId]; var (w, h) = CharacterRenderer.FrameSize(p);
        var list = facings is { Count: > 0 } ? facings.ToList() : Facing.All.ToList();
        var imgs = list.Select(f => CharacterRenderer.Render(p, c, f)).ToList();
        var def = new DocumentFile { Id = docId, Kind = "sprite", Size = [w, h], Sprite = new SpriteInfo { HasWeapon = c.HasWeapon, Body = c.Body, Facings = list } };
        for (int i = 0; i < list.Count; i++) { def.Frames.Add(new FrameDef { Ms = 100 }); (def.Tags ??= []).Add(new TagDef { Name = "facing_" + list[i], From = i, To = i }); }
        def.Layers.Add(new LayerDef { Id = "built", Name = "Built", Type = "pixel" });
        var doc = new Document(def);
        for (int f = 0; f < list.Count; f++)
        {
            var cel = doc.GetOrCreateCel("built", f);
            for (int i = 0; i < imgs[f].C.Length; i++)
            {
                var col = imgs[f].C[i]; if (col == null) continue;
                int k = def.Palette.IndexOf(col); if (k < 0) { def.Palette.Add(col); k = def.Palette.Count - 1; }
                cel.Pixels[i] = (byte)(k + 1);
            }
        }
        // hand edits survive a rebuild
        if (_old != null && _old.FindLayer("overrides") is { } ol)
        {
            def.Layers.Add(ol.Clone());
            foreach (var pf in _old.Def.Sprite?.Facings ?? [])
            {
                int oi = _old.Def.Sprite!.Facings!.IndexOf(pf), ni = list.IndexOf(pf); if (ni < 0 || _old.GetCel("overrides", oi) is not { } oc) continue;
                var nc = doc.GetOrCreateCel("overrides", ni);
                for (int i = 0; i < oc.Pixels.Length; i++) if (oc.Pixels[i] != 0) { var col = _old.Def.Palette[oc.Pixels[i] - 1]; int k = def.Palette.IndexOf(col); if (k < 0) { def.Palette.Add(col); k = def.Palette.Count - 1; } nc.Pixels[i] = (byte)(k + 1); }
            }
        }
        p.Documents[docId] = doc;
    }
    public override void Undo(Project p) { if (_old == null) p.Documents.Remove(docId); else p.Documents[docId] = _old; }
}

/// <summary>A sprite-sheet picture of a flat spin: the picture turned through 8, 16 or 32 angles, one frame each.</summary>
public sealed class SpinSpriteCommand(string sourceId, string newId, int angles) : Command
{
    public override string Name => $"Spin {sourceId}";
    public override string? DocumentId => newId;
    public override void Validate(Project p)
    {
        if (!p.Documents.ContainsKey(sourceId)) throw new CommandException($"documentId: document '{sourceId}' does not exist. Documents: {string.Join(", ", p.Documents.Keys)}.");
        if (angles is not (8 or 16 or 32)) throw new CommandException($"angles: {angles} must be 8, 16 or 32.");
        Ids.Require(newId, "id");
        if (p.Documents.ContainsKey(newId)) throw new CommandException($"id: document '{newId}' already exists.");
    }
    public override void Apply(Project p)
    {
        var src = p.GetDocument(sourceId); var img = DocImg.Of(src);
        var def = new DocumentFile { Id = newId, Kind = "sprite", Size = [src.Width, src.Height] };
        def.Layers.Add(new LayerDef { Id = "layer_1", Name = "Layer 1", Type = "pixel" });
        var doc = new Document(def);
        for (int i = 0; i < angles; i++)
        {
            def.Frames.Add(new FrameDef { Ms = 60 }); var r = Directions.Rotate(img, 360.0 * i / angles); var cel = doc.GetOrCreateCel("layer_1", i);
            for (int k = 0; k < r.C.Length; k++) { var c = r.C[k]; if (c == null) continue; int ix = def.Palette.IndexOf(c); if (ix < 0) { def.Palette.Add(c); ix = def.Palette.Count - 1; } cel.Pixels[k] = (byte)(ix + 1); }
        }
        (def.Tags ??= []).Add(new TagDef { Name = "spin", From = 0, To = angles - 1 });
        p.Documents[newId] = doc;
    }
    public override void Undo(Project p) => p.Documents.Remove(newId);
}

/// <summary>Changes the sprite info stored on a document (Has weapon, rig, body).</summary>
public sealed class SetSpriteInfoCommand(string docId, Action<SpriteInfo> change, string name) : Command
{
    private SpriteInfo? _old;
    public override string Name => name;
    public override string? DocumentId => docId;
    public override void Validate(Project p) { if (!p.Documents.ContainsKey(docId)) throw new CommandException($"documentId: document '{docId}' does not exist."); }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId); _old = d.Def.Sprite == null ? null : TileJson.Clone(d.Def.Sprite);
        d.Def.Sprite ??= new SpriteInfo(); change(d.Def.Sprite);
    }
    public override void Undo(Project p) => p.GetDocument(docId).Def.Sprite = _old;
}
