using System.Text.Json;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

/// <summary>Adds an image to sources/ (never replacing an existing one) and a live conversion layer on top of it.</summary>
public sealed class ImportImageCommand(string docId, string layerId, string fileName, byte[] bytes, GridDef? grid = null, ConversionDef? template = null) : Command
{
    private bool _addedAsset;
    private int _index;
    public static string SourcePath(string fileName) => "sources/" + Path.GetFileName(fileName).Replace(' ', '_');
    public override string Name => $"Import image {fileName}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        Ids.Require(layerId, "layerId");
        if (d.FindLayer(layerId) != null) throw new CommandException($"layerId: '{layerId}' already exists.");
        string path = SourcePath(fileName);
        if (string.IsNullOrWhiteSpace(Path.GetFileName(fileName))) throw new CommandException("fileName: must not be empty.");
        if (p.Assets.TryGetValue(path, out var existing) && !existing.AsSpan().SequenceEqual(bytes))
            throw new CommandException($"fileName: '{path}' already exists with different content. Source images are never replaced; use another name.");
        SourceImage.Decode(bytes); // throws a clear error for unsupported files
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        string path = SourcePath(fileName);
        _addedAsset = !p.Assets.ContainsKey(path);
        if (_addedAsset) p.Assets[path] = bytes;
        var img = Sources.Get(path, p.Assets[path]);
        var def = template != null ? JsonSerializer.Deserialize<ConversionDef>(JsonSerializer.Serialize(template, GsJson.Options), GsJson.Options)! : new ConversionDef();
        def.Source = path;
        def.Grid = grid ?? GridTools.FitGrid(img.W, img.H, d.Width, d.Height);
        _index = d.Def.Layers.Count;
        d.Def.Layers.Add(new LayerDef { Id = layerId, Name = layerId, Type = "conversion", Conversion = def });
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        d.Def.Layers.RemoveAt(_index);
        if (_addedAsset) p.Assets.Remove(SourcePath(fileName));
    }
}

/// <summary>Edits one conversion layer's settings. The previous settings are kept as JSON so undo is exact.</summary>
public class EditConversionCommand(string docId, string layerId, string name, Action<ConversionDef> mutate) : Command
{
    private string? _old;
    public override string Name => name;
    public override string? DocumentId => docId;

    protected static ConversionDef Conv(Project p, string docId, string layerId)
    {
        var l = p.GetDocument(docId).GetLayer(layerId);
        if (l.Type != "conversion" || l.Conversion == null) throw new CommandException($"layer: '{layerId}' is a {l.Type} layer, not a conversion layer.");
        return l.Conversion;
    }
    private static ConversionDef Copy(ConversionDef c) => JsonSerializer.Deserialize<ConversionDef>(JsonSerializer.Serialize(c, GsJson.Options), GsJson.Options)!;

    public override void Validate(Project p)
    {
        var trial = Copy(Conv(p, docId, layerId));
        mutate(trial);
        ConversionService.Validate(trial);
        if (!p.Assets.ContainsKey(Project.NormalizePath(trial.Source))) throw new CommandException($"source: '{trial.Source}' is not in this project's sources.");
        foreach (var o in trial.Overrides ?? [])
            if (o.Color != null && !p.Theme.Has(o.Color)) throw new CommandException($"overrides ({o.X},{o.Y}): colour '{o.Color}' is not in theme '{p.Theme.Id}'.");
        if (trial.Adjust?.Crop is { } c && (c.Length != 4 || c[2] < 1 || c[3] < 1)) throw new CommandException("adjust.crop: must be [x, y, w, h] with w and h at least 1.");
    }
    public override void Apply(Project p)
    {
        var l = p.GetDocument(docId).GetLayer(layerId);
        _old = JsonSerializer.Serialize(l.Conversion, GsJson.Options);
        mutate(l.Conversion!);
    }
    public override void Undo(Project p)
    {
        p.GetDocument(docId).GetLayer(layerId).Conversion = JsonSerializer.Deserialize<ConversionDef>(_old!, GsJson.Options);
    }
}

public static class ConversionEdits
{
    public static Command SetGrid(Project p, string docId, string layerId, GridDef grid, OverrideMode mode = OverrideMode.Keep)
    {
        return new EditConversionCommand(docId, layerId, "Set grid", c =>
        {
            var old = c.Grid;
            c.Overrides = GridTools.RemapOverrides(old, grid, c.Overrides, mode);
            if (c.CellSampling != null)
            {
                c.CellSampling = c.CellSampling.Where(s => s.X >= 0 && s.Y >= 0 && s.X < grid.Cols && s.Y < grid.Rows).ToList();
                if (c.CellSampling.Count == 0) c.CellSampling = null;
            }
            c.Grid = new GridDef { OriginX = grid.OriginX, OriginY = grid.OriginY, CellW = grid.CellW, CellH = grid.CellH, Cols = grid.Cols, Rows = grid.Rows };
        });
    }

    /// <summary>Move the grid by whole source pixels or fractions (arrow-key nudge).</summary>
    public static Command Nudge(string docId, string layerId, double dx, double dy) =>
        new EditConversionCommand(docId, layerId, "Nudge grid", c => { c.Grid.OriginX += dx; c.Grid.OriginY += dy; });

    public static Command SetSampling(string docId, string layerId, string? method = null, bool? linearLight = null, double? alphaThreshold = null) =>
        new EditConversionCommand(docId, layerId, "Set sampling", c =>
        {
            if (method != null) c.Sampling = method;
            if (linearLight != null) c.LinearLight = linearLight;
            if (alphaThreshold != null) c.AlphaThreshold = alphaThreshold;
        });

    /// <summary>Choose a different sampling method for chosen cells. method null returns those cells to the layer default.</summary>
    public static Command SetCellSampling(string docId, string layerId, IEnumerable<(int X, int Y)> cells, string? method)
    {
        var list = cells.ToList();
        return new EditConversionCommand(docId, layerId, "Set cell sampling", c =>
        {
            var m = (c.CellSampling ?? []).Where(s => !list.Contains((s.X, s.Y))).ToList();
            if (method != null) foreach (var (x, y) in list) m.Add(new CellSamplingDef { X = x, Y = y, Method = method });
            c.CellSampling = m.Count == 0 ? null : m.OrderBy(s => s.Y).ThenBy(s => s.X).ToList();
        });
    }

    public static Command SetAdjustments(string docId, string layerId, AdjustDef? adjust) =>
        new EditConversionCommand(docId, layerId, "Set image adjustments", c => c.Adjust = adjust);

    public static Command SetCleanup(string docId, string layerId, CleanupDef? cleanup) =>
        new EditConversionCommand(docId, layerId, "Set cleanup", c => c.Cleanup = cleanup);

    public static Command SetQuantize(string docId, string layerId, QuantizeDef? q) =>
        new EditConversionCommand(docId, layerId, "Set colour reduction", c => c.Quantize = q);

    /// <summary>Hand fixes. A null colour makes the cell transparent. Use ClearOverrides to give cells back to the conversion.</summary>
    public static Command OverrideCells(string docId, string layerId, IEnumerable<(int X, int Y, string? Color)> cells)
    {
        var list = cells.ToList();
        return new EditConversionCommand(docId, layerId, "Override cells", c =>
        {
            var d = (c.Overrides ?? []).ToDictionary(o => (o.X, o.Y));
            foreach (var (x, y, col) in list)
            {
                if (x < 0 || y < 0 || x >= c.Grid.Cols || y >= c.Grid.Rows) throw new CommandException($"cell ({x},{y}): outside the {c.Grid.Cols}x{c.Grid.Rows} grid (x 0 to {c.Grid.Cols - 1}, y 0 to {c.Grid.Rows - 1}).");
                d[(x, y)] = new OverrideDef { X = x, Y = y, Color = col };
            }
            c.Overrides = d.Values.OrderBy(o => o.Y).ThenBy(o => o.X).ToList();
        });
    }

    public static Command ClearOverrides(string docId, string layerId, IEnumerable<(int X, int Y)>? cells = null)
    {
        var list = cells?.ToList();
        return new EditConversionCommand(docId, layerId, "Clear overrides", c =>
        {
            if (list == null) c.Overrides = null;
            else
            {
                var keep = (c.Overrides ?? []).Where(o => !list.Contains((o.X, o.Y))).ToList();
                c.Overrides = keep.Count == 0 ? null : keep;
            }
        });
    }
}

/// <summary>Stores a removal mask beside the source and points the layer at it.</summary>
public sealed class SetRemovalMaskCommand(string docId, string layerId, RemovalMask? mask) : Command
{
    private string? _oldPath; private byte[]? _oldBytes; private string? _newPath; private bool _hadOld;
    public override string Name => "Set background removal";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var l = p.GetDocument(docId).GetLayer(layerId);
        if (l.Type != "conversion" || l.Conversion == null) throw new CommandException($"layer: '{layerId}' is not a conversion layer.");
        if (mask != null)
        {
            var adjusted = Sources.Get(l.Conversion.Source, p.Assets[Project.NormalizePath(l.Conversion.Source)]).Adjusted(l.Conversion.Adjust);
            if (mask.W != adjusted.W || mask.H != adjusted.H) throw new CommandException($"mask: is {mask.W}x{mask.H} but the adjusted image is {adjusted.W}x{adjusted.H}.");
        }
    }
    public override void Apply(Project p)
    {
        var conv = p.GetDocument(docId).GetLayer(layerId).Conversion!;
        _oldPath = conv.RemovalMask; _hadOld = _oldPath != null && p.Assets.TryGetValue(_oldPath, out _oldBytes);
        if (mask == null) { conv.RemovalMask = null; _newPath = null; if (_oldPath != null) p.Assets.Remove(_oldPath); return; }
        _newPath = $"masks/{docId}_{layerId}.mask.png";
        p.Assets[_newPath] = mask.ToPng();
        conv.RemovalMask = _newPath;
    }
    public override void Undo(Project p)
    {
        var conv = p.GetDocument(docId).GetLayer(layerId).Conversion!;
        if (_newPath != null) p.Assets.Remove(_newPath);
        conv.RemovalMask = _oldPath;
        if (_hadOld) p.Assets[_oldPath!] = _oldBytes!;
    }
}

/// <summary>Bakes a conversion layer into an ordinary pixel layer (on every frame) and drops the live link.</summary>
public sealed class FlattenConversionCommand(string docId, string layerId) : Command
{
    private LayerDef? _old; private int _index; private int _paletteBefore; private List<(string, int)> _celKeys = [];
    private List<string> _paletteSnapshot = [];
    public override string Name => $"Flatten {layerId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); var l = d.GetLayer(layerId);
        if (l.Type != "conversion") throw new CommandException($"layer: '{layerId}' is not a conversion layer.");
        var o = p.GetConversion(d, l);
        var ids = o.Colors.Where(c => c != null).Distinct().Union(d.Def.Palette).ToList();
        if (ids.Count > 255) throw new CommandException($"palette: flattening would need {ids.Count} colours; the limit is 255.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        _index = d.Def.Layers.FindIndex(l => l.Id == layerId); _old = d.Def.Layers[_index];
        _paletteBefore = d.Def.Palette.Count; _paletteSnapshot = [.. d.Def.Palette];
        var o = p.GetConversion(d, _old);
        var pal = d.Def.Palette;
        var px = new byte[d.Width * d.Height];
        for (int y = 0; y < Math.Min(o.H, d.Height); y++)
            for (int x = 0; x < Math.Min(o.W, d.Width); x++)
            {
                var c = o.Colors[y * o.W + x]; if (c == null) continue;
                int i = pal.IndexOf(c); if (i < 0) { pal.Add(c); i = pal.Count - 1; }
                px[y * d.Width + x] = (byte)(i + 1);
            }
        d.Def.Layers[_index] = new LayerDef { Id = _old.Id, Name = _old.Name, Type = "pixel", Parent = _old.Parent, Visible = _old.Visible, Locked = _old.Locked, Opacity = _old.Opacity, Blend = _old.Blend };
        _celKeys = [];
        for (int f = 0; f < d.FrameCount; f++) { d.Cels[(layerId, f)] = new Cel((byte[])px.Clone()); _celKeys.Add((layerId, f)); }
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        foreach (var k in _celKeys) d.Cels.Remove(k);
        d.Def.Layers[_index] = _old!;
        d.Def.Palette.Clear(); d.Def.Palette.AddRange(_paletteSnapshot);
        _ = _paletteBefore;
    }
}

/// <summary>Several boxes on one sheet of poses: each becomes a frame, sharing the theme palette and the layer's settings.</summary>
public static class MultiBox
{
    public readonly record struct Box(int X, int Y, int W, int H);

    public static Command Build(Project p, string docId, string layerId, string sourceFileName, byte[] bytes, IReadOnlyList<Box> boxes, ConversionDef? template = null)
    {
        if (boxes.Count == 0) throw new CommandException("boxes: at least one box is needed.");
        var d = p.GetDocument(docId);
        string path = ImportImageCommand.SourcePath(sourceFileName);
        var img = SourceImage.Decode(bytes);
        var cmds = new List<Command>();
        if (!p.Assets.ContainsKey(path)) cmds.Add(new AddAssetCommand(path, bytes));
        cmds.Add(new AddLayerCommand(docId, layerId, layerId));
        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            if (b.W < 1 || b.H < 1 || b.X < 0 || b.Y < 0 || b.X + b.W > img.W || b.Y + b.H > img.H)
                throw new CommandException($"boxes[{i}]: ({b.X},{b.Y},{b.W},{b.H}) must lie inside the {img.W}x{img.H} image with width and height at least 1.");
            var def = template != null ? JsonSerializer.Deserialize<ConversionDef>(JsonSerializer.Serialize(template, GsJson.Options), GsJson.Options)! : new ConversionDef();
            def.Source = path;
            var g = GridTools.FitGrid(b.W, b.H, d.Width, d.Height);
            g.OriginX += b.X; g.OriginY += b.Y;
            def.Grid = g;
            def.Overrides = null;
            cmds.Add(new BakeBoxCommand(docId, layerId, i, def));
        }
        return new BatchCommand($"Convert {boxes.Count} boxes", cmds);
    }
}

public sealed class AddAssetCommand(string path, byte[] bytes) : Command
{
    private bool _added;
    public override string Name => $"Add {path}";
    public override void Validate(Project p) { }
    public override void Apply(Project p) { _added = !p.Assets.ContainsKey(path); if (_added) p.Assets[path] = bytes; }
    public override void Undo(Project p) { if (_added) p.Assets.Remove(path); }
}

/// <summary>Renders one conversion into frame N of a pixel layer, adding the frame if needed.</summary>
public sealed class BakeBoxCommand(string docId, string layerId, int frame, ConversionDef def) : Command
{
    private AddFrameCommand? _addFrame; private PaintCommand[] _paints = [];
    public override string Name => $"Convert box {frame + 1}";
    public override string? DocumentId => docId;
    public override void Validate(Project p) { p.GetDocument(docId); ConversionService.Validate(def); }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        _addFrame = null;
        if (frame >= d.FrameCount) { _addFrame = new AddFrameCommand(docId, frame, d.Def.Frames[^1].Ms); _addFrame.Validate(p); _addFrame.Apply(p); }
        var o = p.RenderConversion(def);
        var byColor = new SortedDictionary<string, List<Pt>>(StringComparer.Ordinal);
        for (int y = 0; y < Math.Min(o.H, d.Height); y++)
            for (int x = 0; x < Math.Min(o.W, d.Width); x++)
            {
                var c = o.Colors[y * o.W + x]; if (c == null) continue;
                if (!byColor.TryGetValue(c, out var l)) byColor[c] = l = [];
                l.Add(new Pt(x, y));
            }
        _paints = byColor.Select(kv => new PaintCommand(docId, layerId, frame, kv.Value, kv.Key)).ToArray();
        int done = 0;
        try { foreach (var pc in _paints) { pc.Validate(p); pc.Apply(p); done++; } }
        catch { for (int i = done - 1; i >= 0; i--) _paints[i].Undo(p); _addFrame?.Undo(p); throw; }
    }
    public override void Undo(Project p)
    {
        for (int i = _paints.Length - 1; i >= 0; i--) _paints[i].Undo(p);
        _addFrame?.Undo(p);
    }
}

/// <summary>A reusable set of conversion settings, so a batch of images can be made to match.</summary>
public sealed class GridPreset
{
    public double CellScale { get; set; } = 1.0;       // 1.0 = the cell size that just fits the whole image
    public double OffsetXCells { get; set; }           // shift, in output cells
    public double OffsetYCells { get; set; }
    public string Sampling { get; set; } = "average";
    public bool LinearLight { get; set; } = true;
    public double AlphaThreshold { get; set; } = ConversionTuning.DefaultAlphaThreshold;
    public QuantizeDef? Quantize { get; set; }
    public AdjustDef? Adjust { get; set; }

    public ConversionDef Apply(int imgW, int imgH, int cols, int rows)
    {
        var g = GridTools.FitGrid(imgW, imgH, cols, rows);
        double cell = g.CellW * CellScale;
        g.OriginX += (g.CellW * cols - cell * cols) / 2 + OffsetXCells * cell; g.OriginY += (g.CellH * rows - cell * rows) / 2 + OffsetYCells * cell;
        g.CellW = g.CellH = cell;
        return new ConversionDef { Grid = g, Sampling = Sampling, LinearLight = LinearLight, AlphaThreshold = AlphaThreshold, Quantize = Quantize, Adjust = Adjust };
    }
}

public static class ConvertBatch
{
    /// <summary>One new document per image, all converted with the same preset.</summary>
    public static Command Build(Project p, IReadOnlyList<(string Id, string FileName, byte[] Bytes)> images, GridPreset preset, string kind, int w, int h)
    {
        var cmds = new List<Command>();
        foreach (var (id, file, bytes) in images)
        {
            var img = SourceImage.Decode(bytes);
            var adjusted = img.Adjusted(preset.Adjust);
            var def = preset.Apply(adjusted.W, adjusted.H, w, h);
            cmds.Add(new CreateDocumentCommand(id, kind, w, h));
            cmds.Add(new ImportImageCommand(id, "photo", file, bytes, def.Grid, def));
        }
        return new BatchCommand($"Convert {images.Count} images", cmds);
    }
}
