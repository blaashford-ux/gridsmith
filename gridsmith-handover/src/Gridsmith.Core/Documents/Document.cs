using Gridsmith.Core.Formats;
namespace Gridsmith.Core.Documents;

/// <summary>Pixel data for one layer in one frame: palette indices, 0 = transparent. Always full canvas size.</summary>
public sealed class Cel
{
    public byte[] Pixels { get; }
    public Cel(int w, int h) { Pixels = new byte[w * h]; }
    public Cel(byte[] pixels) { Pixels = pixels; }
    public Cel Clone() => new((byte[])Pixels.Clone());
    public bool IsEmpty => Array.TrueForAll(Pixels, b => b == 0);
}

/// <summary>A sprite, portrait, tileset, tile map, battle background or free canvas, in memory.</summary>
public sealed class Document
{
    public DocumentFile Def { get; }
    public Dictionary<(string Layer, int Frame), Cel> Cels { get; } = new();

    public Document(DocumentFile def) { Def = def; }

    public string Id => Def.Id;
    public int Width => Def.Size[0];
    public int Height => Def.Size[1];
    public int FrameCount => Def.Frames.Count;

    public LayerDef? FindLayer(string id) => Def.Layers.Find(l => l.Id == id);
    public LayerDef GetLayer(string id) => FindLayer(id)
        ?? throw new Util.CommandException($"layer: '{id}' does not exist in document '{Id}'. Layers: {string.Join(", ", Def.Layers.Select(l => l.Id))}");
    public Cel? GetCel(string layer, int frame) => Cels.GetValueOrDefault((layer, frame));

    public Cel GetOrCreateCel(string layer, int frame)
    {
        if (!Cels.TryGetValue((layer, frame), out var c)) Cels[(layer, frame)] = c = new Cel(Width, Height);
        return c;
    }
}
