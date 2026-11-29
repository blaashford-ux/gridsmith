using System.Text;
using System.Text.Json.Nodes;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Export;

public sealed record HardwareResult(byte[] Tiles, byte[] Palette, byte[] Tilemap, int Columns, int Rows, int TileCount, int UniqueTiles, List<string> Warnings);

/// <summary>SNES and Mega Drive tile, palette and tilemap binaries: 4 bits per pixel, 8x8 tiles, 15 colours plus transparent.</summary>
public static class HardwareExport
{
    public static readonly string[] Targets = ["snes", "megadrive"];

    /// <summary>One document frame as hardware data. Colour 0 is transparent; the other colours must number 15 or fewer and be colours of the document's palette (flatten or quantize first).</summary>
    public static HardwareResult Build(Project p, Document d, string target, int frame = 0, bool dedupe = true)
    {
        if (!Targets.Contains(target)) throw new CommandException($"format: '{target}' must be snes or megadrive.");
        if (frame < 0 || frame >= d.FrameCount) throw new CommandException($"frame: {frame} must be 0 to {d.FrameCount - 1}.");
        var rgba = Compositor.Render(d, frame, p.Theme, null, p);
        var palette = d.Def.Palette.Select(c => p.Theme.Resolve(c)).ToList();
        var warnings = new List<string>();
        // palette index of every pixel: the document's colour, in the document's order, renumbered 1..n over the colours actually used
        var raw = new int[d.Width * d.Height];
        for (int i = 0; i < raw.Length; i++)
        {
            if (rgba[i * 4 + 3] == 0) continue;
            if (rgba[i * 4 + 3] != 255) throw new CommandException($"profile violation: pixel ({i % d.Width},{i / d.Width}) is partly transparent. Hardware tiles are opaque or transparent only; set layer opacity to 100%.");
            var c = new Rgb(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2]); int k = palette.IndexOf(c);
            if (k < 0) throw new CommandException($"profile violation: pixel ({i % d.Width},{i / d.Width}) is {c.ToHex()}, which is not in the document's palette (blended layers or a live layer). Flatten the layers or quantize first.");
            raw[i] = k + 1;
        }
        var used = raw.Where(v => v != 0).Distinct().OrderBy(v => v).ToList();
        if (used.Count > 15) throw new CommandException($"profile violation: the picture uses {used.Count} colours but a {(target == "snes" ? "SNES" : "Mega Drive")} 4bpp tile palette holds 15 plus transparent. Use quantize with a count of 15.");
        var remap = new Dictionary<int, int>(); for (int i = 0; i < used.Count; i++) remap[used[i]] = i + 1;
        int cols = (d.Width + 7) / 8, rows = (d.Height + 7) / 8; if (d.Width % 8 != 0 || d.Height % 8 != 0) warnings.Add($"the {d.Width}x{d.Height} picture was padded with transparent pixels to {cols * 8}x{rows * 8}, whole 8x8 tiles.");
        var px = new byte[cols * 8 * rows * 8];
        for (int y = 0; y < d.Height; y++) for (int x = 0; x < d.Width; x++) { int v = raw[y * d.Width + x]; if (v != 0) px[y * cols * 8 + x] = (byte)remap[v]; }
        byte[] Tile(int tx, int ty, bool hf, bool vf)
        {
            var t = new byte[64];
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) t[y * 8 + x] = px[(ty * 8 + (vf ? 7 - y : y)) * cols * 8 + tx * 8 + (hf ? 7 - x : x)];
            return t;
        }
        var unique = new List<byte[]>(); var lookup = new Dictionary<string, int>(); var entries = new List<(int Index, bool H, bool V)>();
        string K(byte[] t) => Convert.ToBase64String(t);
        for (int ty = 0; ty < rows; ty++) for (int tx = 0; tx < cols; tx++)
        {
            var t = Tile(tx, ty, false, false);
            if (!dedupe) { unique.Add(t); entries.Add((unique.Count - 1, false, false)); continue; }
            if (lookup.TryGetValue(K(t), out int idx)) { entries.Add((idx, false, false)); continue; }
            bool found = false;
            foreach (var (h, v) in new[] { (true, false), (false, true), (true, true) })
                if (lookup.TryGetValue(K(Tile(tx, ty, h, v)), out idx)) { entries.Add((idx, h, v)); found = true; break; }
            if (found) continue;
            lookup[K(t)] = unique.Count; unique.Add(t); entries.Add((unique.Count - 1, false, false));
        }
        int limit = target == "snes" ? 1024 : 2048; if (unique.Count > limit) warnings.Add($"{unique.Count} unique tiles is more than a {(target == "snes" ? "SNES" : "Mega Drive")} tilemap can address ({limit}).");
        var tiles = new List<byte>();
        foreach (var t in unique) tiles.AddRange(target == "snes" ? Snes4bpp(t) : MegaDrive4bpp(t));
        // palette: 16 colours, entry 0 is the transparent colour (black)
        var pal = new List<byte>(); var rgbs = new List<Rgb> { new(0, 0, 0) }; rgbs.AddRange(used.Select(u => palette[u - 1]));
        while (rgbs.Count < 16) rgbs.Add(new Rgb(0, 0, 0));
        foreach (var c in rgbs)
        {
            if (target == "snes") { int w = (c.R >> 3) | ((c.G >> 3) << 5) | ((c.B >> 3) << 10); pal.Add((byte)(w & 0xFF)); pal.Add((byte)(w >> 8)); }
            else { int w = ((c.B >> 5) << 9) | ((c.G >> 5) << 5) | ((c.R >> 5) << 1); pal.Add((byte)(w >> 8)); pal.Add((byte)(w & 0xFF)); }
        }
        var map = new List<byte>();
        foreach (var (index, h, v) in entries)
        {
            if (target == "snes") { int w = (index & 0x3FF) | (h ? 0x4000 : 0) | (v ? 0x8000 : 0); map.Add((byte)(w & 0xFF)); map.Add((byte)(w >> 8)); }
            else { int w = (index & 0x7FF) | (h ? 0x0800 : 0) | (v ? 0x1000 : 0); map.Add((byte)(w >> 8)); map.Add((byte)(w & 0xFF)); }
        }
        return new HardwareResult(tiles.ToArray(), pal.ToArray(), map.ToArray(), cols, rows, entries.Count, unique.Count, warnings);
    }

    /// <summary>SNES 4bpp planar: for each row two bytes (planes 0 and 1) in the first 16 bytes, then two bytes (planes 2 and 3) in the last 16. Bit 7 is the leftmost pixel.</summary>
    public static byte[] Snes4bpp(byte[] t)
    {
        var o = new byte[32];
        for (int y = 0; y < 8; y++)
        {
            int b0 = 0, b1 = 0, b2 = 0, b3 = 0;
            for (int x = 0; x < 8; x++) { int c = t[y * 8 + x], bit = 7 - x; b0 |= (c & 1) << bit; b1 |= ((c >> 1) & 1) << bit; b2 |= ((c >> 2) & 1) << bit; b3 |= ((c >> 3) & 1) << bit; }
            o[y * 2] = (byte)b0; o[y * 2 + 1] = (byte)b1; o[16 + y * 2] = (byte)b2; o[16 + y * 2 + 1] = (byte)b3;
        }
        return o;
    }

    /// <summary>Mega Drive 4bpp packed: four bytes a row, two pixels a byte, the left pixel in the high nibble.</summary>
    public static byte[] MegaDrive4bpp(byte[] t)
    {
        var o = new byte[32];
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x += 2) o[y * 4 + x / 2] = (byte)((t[y * 8 + x] << 4) | t[y * 8 + x + 1]);
        return o;
    }

    /// <summary>Which of the files an export makes: tiles (.chr for SNES, .bin for Mega Drive), palette (.pal) and tilemap (.map).</summary>
    public static List<(string Ext, byte[] Bytes)> Files(HardwareResult r, string target) =>
        [(target == "snes" ? ".chr" : ".tiles.bin", r.Tiles), (".pal", r.Palette), (".map", r.Tilemap)];
}
