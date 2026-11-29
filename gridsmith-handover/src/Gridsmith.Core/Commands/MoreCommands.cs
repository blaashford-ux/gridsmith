using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

public sealed class DuplicateFrameCommand(string docId, int index) : Command
{
    private AddFrameCommand? _add;
    public override string Name => $"Duplicate frame {index}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (index < 0 || index >= d.FrameCount) throw new CommandException($"frame: {index} must be 0 to {d.FrameCount - 1}.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        _add = new AddFrameCommand(docId, index + 1, d.Def.Frames[index].Ms, copyPrevious: true);
        _add.Validate(p); _add.Apply(p);
    }
    public override void Undo(Project p) => _add!.Undo(p);
}

public sealed class MoveFrameCommand(string docId, int from, int to) : Command
{
    public override string Name => $"Move frame {from} to {to}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        foreach (var (n, v) in new[] { ("frame", from), ("to", to) })
            if (v < 0 || v >= d.FrameCount) throw new CommandException($"{n}: {v} must be 0 to {d.FrameCount - 1}.");
    }
    private static void Move(Document d, int a, int b)
    {
        int n = d.FrameCount; var order = Enumerable.Range(0, n).ToList();
        int x = order[a]; order.RemoveAt(a); order.Insert(b, x); // order[newIndex] = oldIndex
        var cels = d.Cels.ToList(); d.Cels.Clear();
        foreach (var kv in cels) d.Cels[(kv.Key.Layer, order.IndexOf(kv.Key.Frame))] = kv.Value;
        var frames = order.Select(o => d.Def.Frames[o]).ToList(); d.Def.Frames.Clear(); d.Def.Frames.AddRange(frames);
    }
    public override void Apply(Project p) => Move(p.GetDocument(docId), from, to);
    public override void Undo(Project p) => Move(p.GetDocument(docId), to, from);
}

/// <summary>Merges a pixel layer into the pixel layer directly below it (upper pixels win). Opacity and blend are not applied.</summary>
public sealed class MergeDownCommand(string docId, string layerId) : Command
{
    private RemoveLayerCommand? _remove; private List<((string, int), byte[]?)> _lowerBefore = []; private string _lowerId = "";
    public override string Name => $"Merge {layerId} down";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); var l = d.GetLayer(layerId);
        int i = d.Def.Layers.IndexOf(l);
        if (i == 0) throw new CommandException($"layer: '{layerId}' is the bottom layer; there is nothing below it to merge into.");
        var below = d.Def.Layers[i - 1];
        if (l.Type != "pixel" || below.Type != "pixel") throw new CommandException($"layer: merging needs two pixel layers ('{layerId}' is {l.Type}, '{below.Id}' is {below.Type}).");
        if (l.IsLocked || below.IsLocked) throw new CommandException("layer: both layers must be unlocked to merge.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId); int i = d.Def.Layers.FindIndex(l => l.Id == layerId);
        _lowerId = d.Def.Layers[i - 1].Id; _lowerBefore = [];
        for (int f = 0; f < d.FrameCount; f++)
        {
            var up = d.GetCel(layerId, f); if (up == null) continue;
            var lo = d.GetCel(_lowerId, f);
            _lowerBefore.Add(((_lowerId, f), lo == null ? null : (byte[])lo.Pixels.Clone()));
            var target = d.GetOrCreateCel(_lowerId, f);
            for (int k = 0; k < up.Pixels.Length; k++) if (up.Pixels[k] != 0) target.Pixels[k] = up.Pixels[k];
        }
        _remove = new RemoveLayerCommand(docId, layerId); _remove.Validate(p); _remove.Apply(p);
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        _remove!.Undo(p);
        foreach (var ((layer, f), before) in _lowerBefore)
        {
            if (before == null) d.Cels.Remove((layer, f));
            else Array.Copy(before, d.GetOrCreateCel(layer, f).Pixels, before.Length);
        }
    }
}

public enum TransformAction { Move, Copy, FlipH, FlipV, Rotate, Scale, Delete }

/// <summary>Selection transforms on one cel. The selection is a rect or every pixel of one colour.</summary>
public sealed class TransformCommand(string docId, string layerId, int frame, int[]? rect, string? color, TransformAction action, double[]? amount) : Command
{
    private WritePixelsCommand? _inner;
    public override string Name => $"Selection {action}";
    public override string? DocumentId => docId;

    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); var l = d.GetLayer(layerId);
        if (l.Type != "pixel") throw new CommandException($"layer: '{layerId}' is not a pixel layer.");
        if (frame < 0 || frame >= d.FrameCount) throw new CommandException($"frame: {frame} must be 0 to {d.FrameCount - 1}.");
        if (rect == null && color == null) throw new CommandException("rect or color: one of them selects the pixels to transform.");
        if (rect != null && (rect.Length != 4 || rect[2] < 1 || rect[3] < 1)) throw new CommandException("rect: must be [x, y, w, h] with w and h at least 1.");
        if (color != null && !d.Def.Palette.Contains(color)) throw new CommandException($"color: '{color}' is not used in document '{docId}'. Palette: {string.Join(", ", d.Def.Palette)}.");
        if (action is TransformAction.Move or TransformAction.Copy && (amount is not { Length: 2 })) throw new CommandException("amount: [dx, dy] is required for move and copy.");
        if (action == TransformAction.Rotate && (amount is not { Length: 1 } || !new[] { 90.0, 180, 270 }.Contains(amount[0]))) throw new CommandException("amount: [90], [180] or [270] is required for rotate.");
        if (action == TransformAction.Scale && (amount is not { Length: 1 } || amount[0] <= 0 || amount[0] > 16)) throw new CommandException("amount: [factor] between above 0 and 16 is required for scale.");
    }

    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId); var cel = d.GetCel(layerId, frame);
        var sel = new List<(int X, int Y, byte V)>();
        if (cel != null)
            for (int y = 0; y < d.Height; y++) for (int x = 0; x < d.Width; x++)
            {
                byte v = cel.Pixels[y * d.Width + x]; if (v == 0) continue;
                bool inSel = rect != null ? x >= rect[0] && y >= rect[1] && x < rect[0] + rect[2] && y < rect[1] + rect[3] : d.Def.Palette[v - 1] == color;
                if (inSel) sel.Add((x, y, v));
            }
        var writes = new List<(Pt, string?)>();
        string C(byte v) => d.Def.Palette[v - 1];
        if (sel.Count > 0 || rect != null)
        {
            int bx0 = rect?[0] ?? sel.Min(s => s.X), by0 = rect?[1] ?? sel.Min(s => s.Y);
            int bw = rect?[2] ?? sel.Max(s => s.X) - bx0 + 1, bh = rect?[3] ?? sel.Max(s => s.Y) - by0 + 1;
            if (action != TransformAction.Copy) foreach (var s in sel) writes.Add((new Pt(s.X, s.Y), null));
            if (rect != null && action != TransformAction.Delete && action != TransformAction.Copy)
                for (int y = rect[1]; y < rect[1] + rect[3]; y++) for (int x = rect[0]; x < rect[0] + rect[2]; x++)
                    if (x >= 0 && y >= 0 && x < d.Width && y < d.Height) writes.Add((new Pt(x, y), null));
            void Put(int x, int y, byte v) { if (x >= 0 && y >= 0 && x < d.Width && y < d.Height) writes.Add((new Pt(x, y), C(v))); }
            foreach (var (x, y, v) in sel)
            {
                int rx = x - bx0, ry = y - by0;
                switch (action)
                {
                    case TransformAction.Move or TransformAction.Copy: Put(x + (int)amount![0], y + (int)amount[1], v); break;
                    case TransformAction.FlipH: Put(bx0 + (bw - 1 - rx), y, v); break;
                    case TransformAction.FlipV: Put(x, by0 + (bh - 1 - ry), v); break;
                    case TransformAction.Rotate:
                        switch ((int)amount![0])
                        {
                            case 180: Put(bx0 + bw - 1 - rx, by0 + bh - 1 - ry, v); break;
                            case 90: Put(bx0 + (bh - 1 - ry), by0 + rx, v); break;
                            case 270: Put(bx0 + ry, by0 + (bw - 1 - rx), v); break;
                        }
                        break;
                    case TransformAction.Scale:
                    {
                        double f = amount![0];
                        int x0 = (int)Math.Floor(rx * f), x1 = Math.Max(x0 + 1, (int)Math.Floor((rx + 1) * f)), y0 = (int)Math.Floor(ry * f), y1 = Math.Max(y0 + 1, (int)Math.Floor((ry + 1) * f));
                        for (int yy = y0; yy < y1; yy++) for (int xx = x0; xx < x1; xx++) Put(bx0 + xx, by0 + yy, v);
                        break;
                    }
                }
            }
        }
        _inner = new WritePixelsCommand(docId, layerId, frame, writes, Name);
        _inner.Validate(p); _inner.Apply(p);
    }
    public override void Undo(Project p) => _inner!.Undo(p);
}

/// <summary>Moves the project to another theme. Colours map by material and ramp level; anything else maps to the nearest colour.</summary>
public sealed class SetThemeCommand(ThemeFile newTheme) : Command
{
    private Theme? _oldTheme; private string? _oldThemePath;
    private Dictionary<string, (List<string> Palette, Dictionary<(string, int), byte[]> Cels, string?[] Overrides)> _snap = [];
    public override string Name => $"Change theme to {newTheme.Id}";

    public static Dictionary<string, string> Plan(Theme oldT, Theme newT)
    {
        var map = new Dictionary<string, string>(); var newPal = Quantizer.ThemePalette(newT);
        foreach (var c in oldT.File.Colors)
        {
            string? target = null;
            foreach (var mat in oldT.Materials)
            {
                var ramp = oldT.Ramp(mat); int lvl = ramp.ToList().IndexOf(c.Id);
                if (lvl < 0 || !newT.File.Ramps.ContainsKey(mat)) continue;
                var nr = newT.Ramp(mat);
                target = nr[ramp.Count == 1 ? 0 : (int)Math.Round(lvl * (nr.Count - 1.0) / (ramp.Count - 1.0), MidpointRounding.AwayFromZero)];
                break;
            }
            if (target == null)
            {
                var rgb = Rgb.FromHex(c.Hex); target = newPal[Quantizer.Nearest(newPal, rgb.R, rgb.G, rgb.B)].Id;
            }
            map[c.Id] = target;
        }
        return map;
    }

    public override void Validate(Project p)
    {
        var errs = Theme.Validate(newTheme);
        if (errs.Count > 0) throw new CommandException($"theme: {string.Join("; ", errs)}");
    }

    public override void Apply(Project p)
    {
        _oldTheme = p.Theme; _oldThemePath = p.Info.Theme; _snap = [];
        var nt = new Theme(newTheme); var map = Plan(p.Theme, nt);
        foreach (var d in p.Documents.Values)
        {
            _snap[d.Id] = ([.. d.Def.Palette], d.Cels.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Pixels.Clone()),
                d.Def.Layers.Select(l => l.Conversion?.Overrides == null ? null : System.Text.Json.JsonSerializer.Serialize(l.Conversion.Overrides, GsJson.Options)).ToArray());
            var newPalette = new List<string>(); var remap = new byte[256];
            for (int i = 0; i < d.Def.Palette.Count; i++)
            {
                string t = map.TryGetValue(d.Def.Palette[i], out var m) ? m : d.Def.Palette[i];
                int j = newPalette.IndexOf(t); if (j < 0) { newPalette.Add(t); j = newPalette.Count - 1; }
                remap[i + 1] = (byte)(j + 1);
            }
            foreach (var cel in d.Cels.Values) for (int k = 0; k < cel.Pixels.Length; k++) cel.Pixels[k] = remap[cel.Pixels[k]];
            d.Def.Palette.Clear(); d.Def.Palette.AddRange(newPalette);
            foreach (var l in d.Def.Layers.Where(l => l.Conversion?.Overrides != null))
                foreach (var o in l.Conversion!.Overrides!) if (o.Color != null && map.TryGetValue(o.Color, out var mm)) o.Color = mm;
        }
        p.Theme = nt;
    }

    public override void Undo(Project p)
    {
        p.Theme = _oldTheme!; p.Info.Theme = _oldThemePath!;
        foreach (var (id, (palette, cels, overrides)) in _snap)
        {
            var d = p.GetDocument(id);
            d.Def.Palette.Clear(); d.Def.Palette.AddRange(palette);
            foreach (var kv in d.Cels) Array.Copy(cels[kv.Key], kv.Value.Pixels, cels[kv.Key].Length);
            for (int i = 0; i < d.Def.Layers.Count; i++)
                if (d.Def.Layers[i].Conversion != null)
                    d.Def.Layers[i].Conversion!.Overrides = overrides[i] == null ? null : System.Text.Json.JsonSerializer.Deserialize<List<OverrideDef>>(overrides[i]!, GsJson.Options);
        }
    }
}
