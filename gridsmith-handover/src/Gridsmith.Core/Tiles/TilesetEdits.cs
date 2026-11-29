using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Tiles;

/// <summary>Helpers shared by the editor and the MCP tools for collecting existing documents into a tileset.</summary>
public static class TilesetOps
{
    /// <summary>Flattens one or more frames of a document into theme colour ids, ready to be written as a tile.</summary>
    public static TileImage FromDocument(Document d, string name, int from = 0, int count = 1)
    {
        var frames = new List<string?[]>();
        for (int f = from; f < from + count; f++)
        {
            if (f < 0 || f >= d.FrameCount) throw new CommandException($"frame: {f} must be 0 to {d.FrameCount - 1}.");
            var px = new string?[d.Width * d.Height];
            foreach (var kv in d.Cels.Where(kv => kv.Key.Frame == f).OrderBy(kv => d.Def.Layers.FindIndex(l => l.Id == kv.Key.Layer)))
                for (int k = 0; k < px.Length; k++) if (kv.Value.Pixels[k] != 0) px[k] = d.Def.Palette[kv.Value.Pixels[k] - 1];
            frames.Add(px);
        }
        return new TileImage(name, frames, d.Def.Frames[from].Ms, d.Id);
    }

    /// <summary>A placeable object whose art is this document: footprint from its size, anchor at the bottom centre.</summary>
    public static ObjectDef ObjectFromDocument(Document d, string objectId, int tileSize) => new()
    {
        Id = objectId, Document = d.Id, Blocks = true, Footprint = [(d.Width + tileSize - 1) / tileSize, (d.Height + tileSize - 1) / tileSize], Anchor = [d.Width / 2, d.Height - 1], SortY = d.Height - 2,
    };
}

/// <summary>Removes a tileset (its metadata and the document that holds its tile art). Refused while a map uses it.</summary>
public sealed class DeleteTilesetCommand(string id) : Command
{
    private TilesetFile? _meta; private Document? _doc;
    public override string Name => $"Delete tileset {id}";
    public override string? DocumentId => id;
    public override void Validate(Project p)
    {
        if (!p.Tilesets.ContainsKey(id)) throw new CommandException($"tilesetId: tileset '{id}' does not exist.");
        var users = p.Maps.Values.Where(m => m.Tilesets.Contains(id)).Select(m => m.Id).ToList();
        if (users.Count > 0) throw new CommandException($"tilesetId: maps still use '{id}': {string.Join(", ", users)}. Delete or change those maps first.");
    }
    public override void Apply(Project p)
    {
        _meta = p.Tilesets[id]; p.Tilesets.Remove(id);
        p.Documents.TryGetValue(id, out _doc); p.Documents.Remove(id);
    }
    public override void Undo(Project p) { p.Tilesets[id] = _meta!; if (_doc != null) p.Documents[id] = _doc; }
}
