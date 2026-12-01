using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>Changes the layers of a background: add one (from a recipe, a picture document or an imported image), remove, reorder, or change its scroll and animation. One undo step.</summary>
public sealed class EditBackgroundLayersCommand(string bgId, string name, Action<BackgroundFile, Dictionary<string, byte[]>, List<string>> change) : Command
{
    private BackgroundFile? _old; private Dictionary<string, byte[]> _added = []; private Dictionary<string, byte[]> _removed = [];
    public override string Name => name;
    public override void Validate(Project p)
    {
        var b = p.Backgrounds.GetValueOrDefault(bgId) ?? throw new CommandException($"backgroundId: background '{bgId}' does not exist. Backgrounds: {string.Join(", ", p.Backgrounds.Keys)}.");
        var copy = TileJson.Clone(b); change(copy, [], []);
        if (copy.Layers.Count == 0) throw new CommandException("layers: a background needs at least one layer. Add another before removing the last.");
        if (copy.Layers.Select(l => l.Id).Distinct().Count() != copy.Layers.Count) throw new CommandException("layers: two layers have the same id.");
    }
    public override void Apply(Project p)
    {
        var b = p.Backgrounds[bgId]; _old = TileJson.Clone(b); _added = []; var removed = new List<string>(); _removed = [];
        change(b, _added, removed);
        foreach (var img in removed) { string key = CreateBackgroundCommand.AssetPath(bgId, img); if (p.Assets.Remove(key, out var bytes)) _removed[key] = bytes; }
        foreach (var (img, bytes) in _added) p.Assets[CreateBackgroundCommand.AssetPath(bgId, img)] = bytes;
    }
    public override void Undo(Project p)
    {
        foreach (var img in _added.Keys) p.Assets.Remove(CreateBackgroundCommand.AssetPath(bgId, img));
        foreach (var (k, v) in _removed) p.Assets[k] = v;
        p.Backgrounds[bgId] = _old!;
    }
}

public static class BackgroundLayerOps
{
    /// <summary>Draws a layer picture at the background's size from a recipe, a picture document, or the bytes of an image. Exactly one source.</summary>
    public static byte[] Render(Project p, string? recipeId, string? documentId, byte[]? imageFile, int w, int h, long seed)
    {
        byte[] rgba;
        if (recipeId != null)
        {
            var r = p.FindRecipe(recipeId) ?? throw new CommandException($"recipe: recipe '{recipeId}' does not exist.");
            if (r.Size[0] != w || r.Size[1] != h) r = TileJson.CloneRecipe(r, rr => rr.Size = [w, h]);
            var v = RecipeEngine.Run(r, p.Theme, p.Info.Style, seed, null, 1, p.FindRecipe).Variants[0];
            rgba = new byte[w * h * 4];
            for (int i = 0; i < v.Colors.Length; i++) if (v.Colors[i] is { } c) { var rgb = p.Theme.Resolve(c); rgba[i * 4] = rgb.R; rgba[i * 4 + 1] = rgb.G; rgba[i * 4 + 2] = rgb.B; rgba[i * 4 + 3] = 255; }
        }
        else if (documentId != null)
        {
            var d = p.Documents.TryGetValue(documentId, out var dd) ? dd : throw new CommandException($"documentId: document '{documentId}' does not exist.");
            var src = Api.Previews.Rgba(p, d, 0); rgba = new byte[w * h * 4];
            for (int y = 0; y < Math.Min(h, d.Height); y++) Buffer.BlockCopy(src, y * d.Width * 4, rgba, y * w * 4, Math.Min(w, d.Width) * 4);
        }
        else if (imageFile != null)
        {
            var img = Conversion.SourceImage.Decode(imageFile); rgba = new byte[w * h * 4];
            for (int y = 0; y < Math.Min(h, img.H); y++) Buffer.BlockCopy(img.Rgba, y * img.W * 4, rgba, y * w * 4, Math.Min(w, img.W) * 4);
        }
        else throw new CommandException("give one of recipe, documentId or image for the layer's picture.");
        return Png.WriteRgba(w, h, rgba);
    }

    public static EditBackgroundLayersCommand Add(string bgId, string layerId, byte[] png, double[]? scroll, int? frames, int? ms, int? index)
    {
        Ids.Require(layerId, "layer");
        return new EditBackgroundLayersCommand(bgId, $"Add layer {layerId}", (b, added, _) =>
        {
            if (b.Layers.Any(l => l.Id == layerId)) throw new CommandException($"layer: '{layerId}' already exists in '{bgId}'. Layers: {string.Join(", ", b.Layers.Select(l => l.Id))}.");
            string img = $"{bgId}/{layerId}.png"; added[img] = png;
            var layer = new BackgroundLayer { Id = layerId, Image = img, Scroll = scroll ?? [0, 0], Frames = frames, Ms = ms };
            int at = Math.Clamp(index ?? b.Layers.Count, 0, b.Layers.Count); b.Layers.Insert(at, layer);
        });
    }

    public static EditBackgroundLayersCommand Remove(string bgId, string layerId) => new(bgId, $"Remove layer {layerId}", (b, _, removed) =>
    {
        var l = Find(b, layerId); b.Layers.Remove(l); removed.Add(l.Image);
    });

    public static EditBackgroundLayersCommand Move(string bgId, string layerId, int index) => new(bgId, $"Move layer {layerId}", (b, _, _) =>
    {
        var l = Find(b, layerId); b.Layers.Remove(l); b.Layers.Insert(Math.Clamp(index, 0, b.Layers.Count), l);
    });

    public static EditBackgroundLayersCommand Set(string bgId, string layerId, double[]? scroll, int? frames, int? ms) => new(bgId, $"Change layer {layerId}", (b, _, _) =>
    {
        var l = Find(b, layerId);
        if (scroll != null) { if (scroll.Length != 2) throw new CommandException("scroll: must be [x, y]."); l.Scroll = scroll; }
        if (frames != null) l.Frames = frames <= 1 ? null : frames;
        if (ms != null) l.Ms = ms;
    });

    private static BackgroundLayer Find(BackgroundFile b, string id) => b.Layers.FirstOrDefault(l => l.Id == id) ?? throw new CommandException($"layer: '{id}' is not a layer of '{b.Id}'. Layers: {string.Join(", ", b.Layers.Select(l => l.Id))}.");
}
