using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

public static class DocKinds
{
    public static readonly string[] All = ["sprite", "portrait", "tileset", "map_object", "background", "canvas", "piece_art"];
}

public sealed class CreateDocumentCommand(string id, string kind, int width, int height, int frames = 1, int frameMs = 100) : Command
{
    public override string Name => $"Create document {id}";
    public override string? DocumentId => id;
    public override void Validate(Project p)
    {
        Ids.Require(id, "id");
        if (p.Documents.ContainsKey(id)) throw new CommandException($"id: document '{id}' already exists.");
        if (!DocKinds.All.Contains(kind)) throw new CommandException($"kind: '{kind}' must be one of {string.Join(", ", DocKinds.All)}.");
        if (width < 1 || width > 4096) throw new CommandException($"width: {width} must be 1 to 4096.");
        if (height < 1 || height > 4096) throw new CommandException($"height: {height} must be 1 to 4096.");
        if (frames < 1 || frames > 1024) throw new CommandException($"frames: {frames} must be 1 to 1024.");
        if (frameMs < 1) throw new CommandException($"frameMs: {frameMs} must be at least 1.");
    }
    public override void Apply(Project p)
    {
        var def = new DocumentFile { Id = id, Kind = kind, Size = [width, height] };
        for (int i = 0; i < frames; i++) def.Frames.Add(new FrameDef { Ms = frameMs });
        def.Layers.Add(new LayerDef { Id = "layer_1", Name = "Layer 1", Type = "pixel" });
        p.Documents[id] = new Document(def);
    }
    public override void Undo(Project p) => p.Documents.Remove(id);
}

public sealed class DeleteDocumentCommand(string id) : Command
{
    private Document? _removed;
    public override string Name => $"Delete document {id}";
    public override string? DocumentId => id;
    public override void Validate(Project p)
    {
        p.GetDocument(id);
        var users = AssetUsage.DocumentUsers(p, id);
        if (users.Count > 0) throw new CommandException($"'{id}' is used as the art of {AssetUsage.Join(users)}. Remove those first.");
    }
    public override void Apply(Project p) { _removed = p.Documents[id]; p.Documents.Remove(id); }
    public override void Undo(Project p) => p.Documents[id] = _removed!;
}

/// <summary>Writes pixels on one cel. colorId null erases. The colour joins the document palette if it is not there yet.</summary>
public sealed class PaintCommand(string docId, string layerId, int frame, IReadOnlyList<Pt> points, string? colorId, string label = "Paint") : Command
{
    private List<(int Index, byte Old)> _changes = [];
    private bool _createdCel, _addedColor;
    public override string Name => label;
    public override string? DocumentId => docId;

    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        var layer = d.GetLayer(layerId);
        if (layer.Type != "pixel") throw new CommandException($"layer: '{layerId}' is a {layer.Type} layer; only pixel layers can be painted.");
        if (layer.IsLocked) throw new CommandException($"layer: '{layerId}' is locked.");
        if (frame < 0 || frame >= d.FrameCount) throw new CommandException($"frame: {frame} must be 0 to {d.FrameCount - 1}.");
        foreach (var pt in points)
            if (pt.X < 0 || pt.Y < 0 || pt.X >= d.Width || pt.Y >= d.Height)
                throw new CommandException($"point ({pt.X},{pt.Y}): outside the {d.Width}x{d.Height} canvas (x 0 to {d.Width - 1}, y 0 to {d.Height - 1}).");
        if (colorId != null)
        {
            if (!p.Theme.Has(colorId)) throw new CommandException($"color: '{colorId}' is not in theme '{p.Theme.Id}'.");
            if (!d.Def.Palette.Contains(colorId) && d.Def.Palette.Count >= 255) throw new CommandException("color: the document palette is full (255 colours).");
        }
    }

    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        _addedColor = false; _createdCel = false; _changes = [];
        int value = 0;
        if (colorId != null)
        {
            int i = d.Def.Palette.IndexOf(colorId);
            if (i < 0) { d.Def.Palette.Add(colorId); i = d.Def.Palette.Count - 1; _addedColor = true; }
            value = i + 1;
        }
        Cel? cel = d.GetCel(layerId, frame);
        if (cel == null && value != 0) { cel = d.GetOrCreateCel(layerId, frame); _createdCel = true; }
        if (cel == null) return;
        foreach (var pt in points)
        {
            int idx = pt.Y * d.Width + pt.X;
            if (cel.Pixels[idx] == value) continue;
            _changes.Add((idx, cel.Pixels[idx]));
            cel.Pixels[idx] = (byte)value;
        }
    }

    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        if (_createdCel) d.Cels.Remove((layerId, frame));
        else
        {
            var cel = d.GetCel(layerId, frame);
            if (cel != null) for (int i = _changes.Count - 1; i >= 0; i--) cel.Pixels[_changes[i].Index] = _changes[i].Old;
        }
        if (_addedColor) d.Def.Palette.RemoveAt(d.Def.Palette.Count - 1);
    }
}

/// <summary>Flood fill. The region is computed when the command applies, so redo after other undos stays correct.</summary>
public sealed class FillCommand(string docId, string layerId, int frame, int x, int y, string? colorId, bool contiguous = true) : Command
{
    private PaintCommand? _inner;
    public override string Name => "Fill";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (x < 0 || y < 0 || x >= d.Width || y >= d.Height)
            throw new CommandException($"point ({x},{y}): outside the {d.Width}x{d.Height} canvas.");
        new PaintCommand(docId, layerId, frame, [], colorId).Validate(p);
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        var cel = d.GetCel(layerId, frame);
        var pixels = cel?.Pixels ?? new byte[d.Width * d.Height];
        var region = Raster.FloodRegion(pixels, d.Width, d.Height, x, y, contiguous);
        _inner = new PaintCommand(docId, layerId, frame, region, colorId, "Fill");
        _inner.Validate(p);
        _inner.Apply(p);
    }
    public override void Undo(Project p) => _inner!.Undo(p);
}

// ---------- layers ----------

public sealed class AddLayerCommand(string docId, string layerId, string? name = null, string type = "pixel", int? index = null, string? parent = null) : Command
{
    public override string Name => $"Add layer {layerId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        Ids.Require(layerId, "layerId");
        if (d.FindLayer(layerId) != null) throw new CommandException($"layerId: '{layerId}' already exists.");
        string[] types = ["pixel", "conversion", "recipe", "tilemap", "reference", "group"];
        if (!types.Contains(type)) throw new CommandException($"type: '{type}' must be one of {string.Join(", ", types)}.");
        if (index is < 0 || index > d.Def.Layers.Count) throw new CommandException($"index: {index} must be 0 to {d.Def.Layers.Count}.");
        if (parent != null && d.GetLayer(parent).Type != "group") throw new CommandException($"parent: '{parent}' is not a group layer.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        d.Def.Layers.Insert(index ?? d.Def.Layers.Count, new LayerDef { Id = layerId, Name = name ?? layerId, Type = type, Parent = parent });
    }
    public override void Undo(Project p) { var d = p.GetDocument(docId); d.Def.Layers.RemoveAll(l => l.Id == layerId); }
}

public sealed class RemoveLayerCommand(string docId, string layerId) : Command
{
    private LayerDef? _layer; private int _index; private List<((string, int), Cel)> _cels = [];
    public override string Name => $"Remove layer {layerId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); d.GetLayer(layerId);
        if (d.Def.Layers.Any(l => l.Parent == layerId)) throw new CommandException($"layerId: '{layerId}' is a group that still has layers inside. Move or remove them first.");
        if (d.Def.Layers.Count == 1) throw new CommandException("layerId: a document needs at least one layer.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        _index = d.Def.Layers.FindIndex(l => l.Id == layerId);
        _layer = d.Def.Layers[_index]; d.Def.Layers.RemoveAt(_index);
        _cels = d.Cels.Where(kv => kv.Key.Layer == layerId).Select(kv => (kv.Key, kv.Value)).ToList();
        foreach (var (k, _) in _cels) d.Cels.Remove(k);
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        d.Def.Layers.Insert(_index, _layer!);
        foreach (var (k, c) in _cels) d.Cels[k] = c;
    }
}

public sealed class SetLayerPropertiesCommand(string docId, string layerId, string? name = null, bool? visible = null, bool? locked = null, double? opacity = null) : Command
{
    private LayerDef? _old;
    public override string Name => $"Edit layer {layerId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        p.GetDocument(docId).GetLayer(layerId);
        if (opacity is < 0 or > 1) throw new CommandException($"opacity: {opacity} must be 0 to 1.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId); var l = d.GetLayer(layerId); _old = l.Clone();
        if (name != null) l.Name = name;
        if (visible != null) l.Visible = visible == true ? null : false; // default (true) is not written
        if (locked != null) l.Locked = locked == true ? true : null;
        if (opacity != null) l.Opacity = opacity == 1.0 ? null : opacity;
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId); int i = d.Def.Layers.FindIndex(l => l.Id == layerId); d.Def.Layers[i] = _old!;
    }
}

public sealed class MoveLayerCommand(string docId, string layerId, int newIndex) : Command
{
    private int _old;
    public override string Name => $"Move layer {layerId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); d.GetLayer(layerId);
        if (newIndex < 0 || newIndex >= d.Def.Layers.Count) throw new CommandException($"newIndex: {newIndex} must be 0 to {d.Def.Layers.Count - 1}.");
    }
    public override void Apply(Project p)
    {
        var l = p.GetDocument(docId).Def.Layers; _old = l.FindIndex(x => x.Id == layerId);
        var layer = l[_old]; l.RemoveAt(_old); l.Insert(newIndex, layer);
    }
    public override void Undo(Project p)
    {
        var l = p.GetDocument(docId).Def.Layers; int i = l.FindIndex(x => x.Id == layerId);
        var layer = l[i]; l.RemoveAt(i); l.Insert(_old, layer);
    }
}

// ---------- frames ----------

public sealed class AddFrameCommand(string docId, int? index = null, int ms = 100, bool copyPrevious = false) : Command
{
    private int _at; private List<TagDef>? _tags;
    public override string Name => "Add frame";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (index is < 0 || index > d.FrameCount) throw new CommandException($"index: {index} must be 0 to {d.FrameCount}.");
        if (ms < 1) throw new CommandException($"ms: {ms} must be at least 1.");
        if (d.FrameCount >= 1024) throw new CommandException("frames: a document holds at most 1024 frames.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId); _at = index ?? d.FrameCount;
        _tags = d.Def.Tags?.Select(t => t.Clone()).ToList();
        ShiftCels(d, _at, +1);
        d.Def.Frames.Insert(_at, new FrameDef { Ms = ms });
        ShiftTags(d, _at, +1);
        if (copyPrevious && _at > 0)
            foreach (var l in d.Def.Layers) { var c = d.GetCel(l.Id, _at - 1); if (c != null) d.Cels[(l.Id, _at)] = c.Clone(); }
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        foreach (var k in d.Cels.Keys.Where(k => k.Frame == _at).ToList()) d.Cels.Remove(k);
        d.Def.Frames.RemoveAt(_at);
        ShiftCels(d, _at + 1, -1);
        d.Def.Tags = _tags;
    }
    internal static void ShiftCels(Document d, int from, int delta)
    {
        var moved = d.Cels.Where(kv => kv.Key.Frame >= from).ToList();
        foreach (var kv in moved) d.Cels.Remove(kv.Key);
        foreach (var kv in moved) d.Cels[(kv.Key.Layer, kv.Key.Frame + delta)] = kv.Value;
    }
    internal static void ShiftTags(Document d, int at, int delta)
    {
        if (d.Def.Tags == null) return;
        foreach (var t in d.Def.Tags)
        {
            if (t.From >= at) t.From += delta;
            if (t.To >= at) t.To += delta;
        }
    }
}

public sealed class RemoveFrameCommand(string docId, int index) : Command
{
    private FrameDef? _frame; private List<((string, int), Cel)> _cels = []; private List<TagDef>? _tags;
    public override string Name => $"Remove frame {index}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (index < 0 || index >= d.FrameCount) throw new CommandException($"index: {index} must be 0 to {d.FrameCount - 1}.");
        if (d.FrameCount == 1) throw new CommandException("index: a document needs at least one frame.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        _frame = d.Def.Frames[index]; d.Def.Frames.RemoveAt(index);
        _cels = d.Cels.Where(kv => kv.Key.Frame == index).Select(kv => (kv.Key, kv.Value)).ToList();
        foreach (var (k, _) in _cels) d.Cels.Remove(k);
        AddFrameCommand.ShiftCels(d, index + 1, -1);
        _tags = d.Def.Tags?.Select(t => t.Clone()).ToList();
        if (d.Def.Tags != null)
        {
            foreach (var t in d.Def.Tags)
            {
                if (t.From > index) t.From--;
                if (t.To >= index) t.To--;
                if (t.To < t.From) t.To = t.From;
            }
        }
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        AddFrameCommand.ShiftCels(d, index, +1);
        d.Def.Frames.Insert(index, _frame!);
        foreach (var (k, c) in _cels) d.Cels[k] = c;
        d.Def.Tags = _tags;
    }
}

public sealed class SetFrameDurationCommand(string docId, int frame, int ms) : Command
{
    private int _old;
    public override string Name => "Set frame duration";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (frame < 0 || frame >= d.FrameCount) throw new CommandException($"frame: {frame} must be 0 to {d.FrameCount - 1}.");
        if (ms < 1) throw new CommandException($"ms: {ms} must be at least 1.");
    }
    public override void Apply(Project p) { var f = p.GetDocument(docId).Def.Frames[frame]; _old = f.Ms; f.Ms = ms; }
    public override void Undo(Project p) => p.GetDocument(docId).Def.Frames[frame].Ms = _old;
}

// ---------- tags and slices ----------

public sealed class AddTagCommand(string docId, TagDef tag) : Command
{
    public override string Name => $"Add tag {tag.Name}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); Ids.Require(tag.Name, "name");
        if (d.Def.Tags?.Any(t => t.Name == tag.Name) == true) throw new CommandException($"name: tag '{tag.Name}' already exists.");
        if (tag.From < 0 || tag.To >= d.FrameCount || tag.From > tag.To) throw new CommandException($"from/to: {tag.From}..{tag.To} must satisfy 0 <= from <= to <= {d.FrameCount - 1}.");
        if (tag.Direction is not (null or "forward" or "reverse" or "pingpong")) throw new CommandException($"direction: '{tag.Direction}' must be forward, reverse or pingpong.");
    }
    public override void Apply(Project p) { var d = p.GetDocument(docId); (d.Def.Tags ??= []).Add(tag); }
    public override void Undo(Project p) { var d = p.GetDocument(docId); d.Def.Tags!.Remove(tag); if (d.Def.Tags.Count == 0) d.Def.Tags = null; }
}

public sealed class RemoveTagCommand(string docId, string name) : Command
{
    private TagDef? _tag; private int _idx;
    public override string Name => $"Remove tag {name}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (d.Def.Tags?.Any(t => t.Name == name) != true) throw new CommandException($"name: tag '{name}' does not exist.");
    }
    public override void Apply(Project p) { var t = p.GetDocument(docId).Def.Tags!; _idx = t.FindIndex(x => x.Name == name); _tag = t[_idx]; t.RemoveAt(_idx); if (t.Count == 0) p.GetDocument(docId).Def.Tags = null; }
    public override void Undo(Project p) { var d = p.GetDocument(docId); (d.Def.Tags ??= []).Insert(_idx, _tag!); }
}

public sealed class AddSliceCommand(string docId, SliceDef slice) : Command
{
    public override string Name => $"Add slice {slice.Name}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); Ids.Require(slice.Name, "name");
        if (d.Def.Slices?.Any(s => s.Name == slice.Name) == true) throw new CommandException($"name: slice '{slice.Name}' already exists.");
        if (slice.Rect.Length != 4 || slice.Rect[2] < 1 || slice.Rect[3] < 1) throw new CommandException("rect: must be [x, y, w, h] with w and h at least 1.");
        if (slice.Kind is not (null or "pivot" or "hitbox" or "hurtbox" or "ninepatch" or "generic")) throw new CommandException($"kind: '{slice.Kind}' must be pivot, hitbox, hurtbox, ninepatch or generic.");
    }
    public override void Apply(Project p) { var d = p.GetDocument(docId); (d.Def.Slices ??= []).Add(slice); }
    public override void Undo(Project p) { var d = p.GetDocument(docId); d.Def.Slices!.Remove(slice); if (d.Def.Slices.Count == 0) d.Def.Slices = null; }
}

public sealed class RemoveSliceCommand(string docId, string name) : Command
{
    private SliceDef? _s; private int _idx;
    public override string Name => $"Remove slice {name}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        if (p.GetDocument(docId).Def.Slices?.Any(s => s.Name == name) != true) throw new CommandException($"name: slice '{name}' does not exist.");
    }
    public override void Apply(Project p) { var d = p.GetDocument(docId); var s = d.Def.Slices!; _idx = s.FindIndex(x => x.Name == name); _s = s[_idx]; s.RemoveAt(_idx); if (s.Count == 0) d.Def.Slices = null; }
    public override void Undo(Project p) { var d = p.GetDocument(docId); (d.Def.Slices ??= []).Insert(_idx, _s!); }
}

// ---------- palette ----------

/// <summary>Points palette slot N at a different theme colour. Pixels keep their index, so they change colour.</summary>
public sealed class SetPaletteColorCommand(string docId, int index, string colorId) : Command
{
    private string _old = "";
    public override string Name => "Set palette colour";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (index < 0 || index >= d.Def.Palette.Count) throw new CommandException($"index: {index} must be 0 to {d.Def.Palette.Count - 1}.");
        if (!p.Theme.Has(colorId)) throw new CommandException($"color: '{colorId}' is not in theme '{p.Theme.Id}'.");
        if (d.Def.Palette.Contains(colorId) && d.Def.Palette[index] != colorId) throw new CommandException($"color: '{colorId}' is already in the palette at slot {d.Def.Palette.IndexOf(colorId)}.");
    }
    public override void Apply(Project p) { var pal = p.GetDocument(docId).Def.Palette; _old = pal[index]; pal[index] = colorId; }
    public override void Undo(Project p) => p.GetDocument(docId).Def.Palette[index] = _old;
}

public sealed class AddPaletteColorCommand(string docId, string colorId) : Command
{
    public override string Name => $"Add palette colour {colorId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (!p.Theme.Has(colorId)) throw new CommandException($"color: '{colorId}' is not in theme '{p.Theme.Id}'.");
        if (d.Def.Palette.Contains(colorId)) throw new CommandException($"color: '{colorId}' is already in the palette.");
        if (d.Def.Palette.Count >= 255) throw new CommandException("color: the document palette is full (255 colours).");
    }
    public override void Apply(Project p) => p.GetDocument(docId).Def.Palette.Add(colorId);
    public override void Undo(Project p) { var pal = p.GetDocument(docId).Def.Palette; pal.RemoveAt(pal.Count - 1); }
}

public sealed class SetProjectInfoCommand(Action<ProjectFile> change, string name = "Edit project settings") : Command
{
    private byte[]? _old;
    public override string Name => name;
    public override void Validate(Project p)
    {
        var copy = GsJson.Read<ProjectFile>(GsJson.ToBytes(p.Info), "project", 1, "project");
        change(copy);
        if (copy.Tile.Size < 1) throw new CommandException("tile.size: must be at least 1.");
        foreach (var (n, a) in new[] { ("character.size", copy.Character.Size), ("character.frame", copy.Character.Frame), ("character.anchor", copy.Character.Anchor), ("portrait.size", copy.Portrait.Size), ("screen.base", copy.Screen.Base), ("screen.max", copy.Screen.Max) })
            if (a.Length != 2 || a.Any(v => v < 0)) throw new CommandException($"{n}: must be two non-negative integers.");
        if (copy.Profile.Id is not ("free" or "snes" or "megadrive" or "custom")) throw new CommandException($"profile.id: '{copy.Profile.Id}' must be free, snes, megadrive or custom.");
    }
    public override void Apply(Project p) { _old = GsJson.ToBytes(p.Info); change(p.Info); }
    public override void Undo(Project p) => p.Info = GsJson.Read<ProjectFile>(_old!, "project", 1, "project");
}
