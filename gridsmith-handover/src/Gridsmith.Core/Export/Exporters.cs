using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Export;

public sealed class SheetOptions
{
    public int Columns { get; init; }          // 0 = every frame in one row
    public int Padding { get; init; }          // transparent gap between frames
    public int Extrude { get; init; }          // copies of the edge pixels around each frame (stops seams)
    public int Scale { get; init; } = 1;
    public string? ImageName { get; init; }
    public IReadOnlyList<int>? Frames { get; init; }   // subset and order of frames; null = all
}

public sealed class SheetResult
{
    public byte[] Png { get; init; } = [];
    public JsonObject Json { get; init; } = new();
    public int Width { get; init; }
    public int Height { get; init; }
}

/// <summary>Sprite sheet PNG plus JSON in Aseprite's "array" layout, which Phaser's Aseprite loader reads.</summary>
public static class SpriteSheet
{
    public static SheetResult Build(Project p, Document d, SheetOptions? o = null)
    {
        o ??= new SheetOptions();
        var frames = o.Frames?.ToList() ?? Enumerable.Range(0, d.FrameCount).ToList();
        foreach (var f in frames) if (f < 0 || f >= d.FrameCount) throw new CommandException($"frames: {f} must be 0 to {d.FrameCount - 1}.");
        if (o.Scale < 1 || o.Scale > 16) throw new CommandException($"scale: {o.Scale} must be 1 to 16.");
        if (o.Padding < 0 || o.Extrude < 0 || o.Extrude > o.Padding + 0 && o.Padding < o.Extrude) throw new CommandException("padding: must be at least the extrude amount, and not negative.");
        int fw = d.Width * o.Scale, fh = d.Height * o.Scale, cols = o.Columns <= 0 ? frames.Count : Math.Min(o.Columns, frames.Count), rows = (frames.Count + cols - 1) / cols;
        int pad = o.Padding, ex = o.Extrude;
        int cellW = fw + pad, cellH = fh + pad;
        int sw = cols * cellW + pad, sh = rows * cellH + pad; // outer margin = pad on all sides
        var sheet = new byte[sw * sh * 4];
        var jf = new JsonArray(); string image = o.ImageName ?? d.Id + ".png";
        for (int i = 0; i < frames.Count; i++)
        {
            var rgba = Compositor.Render(d, frames[i], p.Theme, null, p);
            if (o.Scale > 1) rgba = Upscale(rgba, d.Width, d.Height, o.Scale);
            int x0 = pad + (i % cols) * cellW, y0 = pad + (i / cols) * cellH;
            for (int y = 0; y < fh; y++) Buffer.BlockCopy(rgba, y * fw * 4, sheet, ((y0 + y) * sw + x0) * 4, fw * 4);
            for (int e = 1; e <= ex; e++) // extrude edges outward
            {
                for (int x = 0; x < fw; x++) { Copy(sheet, sw, x0 + x, y0, x0 + x, y0 - e); Copy(sheet, sw, x0 + x, y0 + fh - 1, x0 + x, y0 + fh - 1 + e); }
                for (int y = -e + 1; y < fh + e; y++) { int yy = Math.Clamp(y0 + y, 0, sh - 1); Copy(sheet, sw, x0, yy, x0 - e, yy); Copy(sheet, sw, x0 + fw - 1, yy, x0 + fw - 1 + e, yy); }
            }
            jf.Add(new JsonObject
            {
                ["filename"] = i.ToString(), // Phaser's Aseprite loader looks frames up by index
                ["frame"] = new JsonObject { ["x"] = x0, ["y"] = y0, ["w"] = fw, ["h"] = fh },
                ["rotated"] = false, ["trimmed"] = false,
                ["spriteSourceSize"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = fw, ["h"] = fh },
                ["sourceSize"] = new JsonObject { ["w"] = fw, ["h"] = fh },
                ["duration"] = d.Def.Frames[frames[i]].Ms,
            });
        }
        var tags = new JsonArray();
        foreach (var t in d.Def.Tags ?? [])
        {
            int from = frames.IndexOf(t.From), to = frames.IndexOf(t.To);
            if (from < 0 || to < 0) continue;
            tags.Add(new JsonObject { ["name"] = t.Name, ["from"] = from, ["to"] = to, ["direction"] = t.Direction ?? "forward" });
        }
        var meta = new JsonObject
        {
            ["app"] = "Gridsmith", ["version"] = "1", ["image"] = image, ["format"] = "RGBA8888",
            ["size"] = new JsonObject { ["w"] = sw, ["h"] = sh }, ["scale"] = "1", ["frameTags"] = tags,
        };
        var slices = new JsonArray();
        foreach (var s in d.Def.Slices ?? [])
            slices.Add(new JsonObject
            {
                ["name"] = s.Name, ["color"] = "#0000ffff",
                ["keys"] = new JsonArray(new JsonObject { ["frame"] = 0, ["bounds"] = new JsonObject { ["x"] = s.Rect[0] * o.Scale, ["y"] = s.Rect[1] * o.Scale, ["w"] = s.Rect[2] * o.Scale, ["h"] = s.Rect[3] * o.Scale } }),
            });
        meta["slices"] = slices;
        return new SheetResult { Png = Png.WriteRgba(sw, sh, sheet), Json = new JsonObject { ["frames"] = jf, ["meta"] = meta }, Width = sw, Height = sh };
    }

    private static void Copy(byte[] px, int w, int sx, int sy, int dx, int dy)
    {
        if (dx < 0 || dy < 0 || dx >= w || dy >= px.Length / 4 / w || sx < 0 || sy < 0) return;
        Buffer.BlockCopy(px, (sy * w + sx) * 4, px, (dy * w + dx) * 4, 4);
    }

    public static byte[] Upscale(byte[] rgba, int w, int h, int s)
    {
        var o = new byte[w * s * h * s * 4];
        for (int y = 0; y < h * s; y++) for (int x = 0; x < w * s; x++) Buffer.BlockCopy(rgba, ((y / s) * w + x / s) * 4, o, (y * w * s + x) * 4, 4);
        return o;
    }
}

/// <summary>GIF89a writer: palette up to 255 colours plus a transparent index, looping, per-frame delay in centiseconds.</summary>
public static class GifWriter
{
    public static byte[] Write(int w, int h, IReadOnlyList<byte[]> rgbaFrames, IReadOnlyList<int> durationsMs, bool loop = true)
    {
        // global palette: every distinct opaque colour (reduced with median cut if there are more than 255)
        var colors = new List<Rgb>(); var lookup = new Dictionary<Rgb, int>();
        foreach (var f in rgbaFrames)
            for (int i = 0; i < w * h; i++)
                if (f[i * 4 + 3] >= 128) { var c = new Rgb(f[i * 4], f[i * 4 + 1], f[i * 4 + 2]); if (!lookup.ContainsKey(c)) { lookup[c] = colors.Count; colors.Add(c); } }
        var palette = colors;
        Dictionary<Rgb, int> map = lookup;
        if (colors.Count > 255)
        {
            palette = Quantizer.MedianCut(colors, 255);
            var entries = palette.Select(c => new PaletteEntry("x", c)).ToList();
            map = colors.ToDictionary(c => c, c => Quantizer.Nearest(entries, c.R, c.G, c.B));
        }
        int bits = 1; while ((1 << bits) < palette.Count + 1) bits++; bits = Math.Max(2, bits);
        using var ms = new MemoryStream();
        void W16(int v) { ms.WriteByte((byte)v); ms.WriteByte((byte)(v >> 8)); }
        ms.Write("GIF89a"u8);
        W16(w); W16(h); ms.WriteByte((byte)(0x80 | ((bits - 1) << 4) | (bits - 1))); ms.WriteByte(0); ms.WriteByte(0);
        for (int i = 0; i < (1 << bits); i++)
        {
            if (i == 0 || i - 1 >= palette.Count) { ms.WriteByte(0); ms.WriteByte(0); ms.WriteByte(0); }
            else { var c = palette[i - 1]; ms.WriteByte(c.R); ms.WriteByte(c.G); ms.WriteByte(c.B); }
        }
        if (loop) { ms.Write(new byte[] { 0x21, 0xFF, 0x0B }); ms.Write("NETSCAPE2.0"u8); ms.Write(new byte[] { 3, 1, 0, 0, 0 }); }
        for (int fi = 0; fi < rgbaFrames.Count; fi++)
        {
            var f = rgbaFrames[fi];
            ms.Write(new byte[] { 0x21, 0xF9, 4, 0x09 }); // dispose to background, transparency flag
            W16(Math.Max(1, (durationsMs[fi] + 5) / 10)); ms.WriteByte(0); ms.WriteByte(0);
            ms.WriteByte(0x2C); W16(0); W16(0); W16(w); W16(h); ms.WriteByte(0);
            var idx = new byte[w * h];
            for (int i = 0; i < idx.Length; i++) idx[i] = f[i * 4 + 3] >= 128 ? (byte)(map[new Rgb(f[i * 4], f[i * 4 + 1], f[i * 4 + 2])] + 1) : (byte)0;
            ms.WriteByte((byte)bits);
            var data = Lzw(idx, bits);
            for (int o = 0; o < data.Length; o += 255) { int n = Math.Min(255, data.Length - o); ms.WriteByte((byte)n); ms.Write(data, o, n); }
            ms.WriteByte(0);
        }
        ms.WriteByte(0x3B);
        return ms.ToArray();
    }

    private static byte[] Lzw(byte[] data, int minBits)
    {
        int clear = 1 << minBits, end = clear + 1, next = end + 1, size = minBits + 1;
        var dict = new Dictionary<(int, byte), int>();
        var outp = new List<byte>(); int cur = 0, nbits = 0;
        void Emit(int code) { cur |= code << nbits; nbits += size; while (nbits >= 8) { outp.Add((byte)cur); cur >>= 8; nbits -= 8; } }
        Emit(clear);
        int prefix = data[0];
        for (int i = 1; i < data.Length; i++)
        {
            byte k = data[i];
            if (dict.TryGetValue((prefix, k), out int code)) { prefix = code; continue; }
            Emit(prefix);
            if (next < 4096) { dict[(prefix, k)] = next++; if (next - 1 == (1 << size) && size < 12) size++; }
            else { Emit(clear); dict.Clear(); next = end + 1; size = minBits + 1; }
            prefix = k;
        }
        Emit(prefix); Emit(end);
        if (nbits > 0) outp.Add((byte)cur);
        return outp.ToArray();
    }
}

/// <summary>Animated PNG: acTL, fcTL and fdAT chunks around the same RGBA data as a normal PNG.</summary>
public static class ApngWriter
{
    public static byte[] Write(int w, int h, IReadOnlyList<byte[]> rgbaFrames, IReadOnlyList<int> durationsMs, int loops = 0)
    {
        var first = Png.WriteRgba(w, h, rgbaFrames[0]);
        // split the first PNG into chunks; insert acTL after IHDR, fcTL before IDAT, then fcTL+fdAT for the rest
        var chunks = Split(first);
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        int seq = 0;
        foreach (var (type, data) in chunks)
        {
            if (type == "IDAT")
            {
                // frame 0's fcTL goes right before its IDATs; write it once
                if (seq == 0) { Write(ms, "fcTL", Fctl(seq++, w, h, durationsMs[0])); }
                Write(ms, "IDAT", data);
                continue;
            }
            if (type == "IEND")
            {
                for (int f = 1; f < rgbaFrames.Count; f++)
                {
                    Write(ms, "fcTL", Fctl(seq++, w, h, durationsMs[f]));
                    var idat = Split(Png.WriteRgba(w, h, rgbaFrames[f])).Where(c => c.Type == "IDAT").SelectMany(c => c.Data).ToArray();
                    var fd = new byte[4 + idat.Length]; BinaryPrimitives.WriteUInt32BigEndian(fd, (uint)seq++); Buffer.BlockCopy(idat, 0, fd, 4, idat.Length);
                    Write(ms, "fdAT", fd);
                }
                Write(ms, "IEND", []); continue;
            }
            Write(ms, type, data);
            if (type == "IHDR") { var a = new byte[8]; BinaryPrimitives.WriteUInt32BigEndian(a, (uint)rgbaFrames.Count); BinaryPrimitives.WriteUInt32BigEndian(a.AsSpan(4), (uint)loops); Write(ms, "acTL", a); }
        }
        return ms.ToArray();
    }

    private static byte[] Fctl(int seq, int w, int h, int ms)
    {
        var d = new byte[26];
        BinaryPrimitives.WriteUInt32BigEndian(d, (uint)seq); BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(4), (uint)w); BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(8), (uint)h);
        BinaryPrimitives.WriteUInt16BigEndian(d.AsSpan(20), (ushort)Math.Max(1, ms)); BinaryPrimitives.WriteUInt16BigEndian(d.AsSpan(22), 1000); d[24] = 1; d[25] = 0; // dispose: background, blend: source
        return d;
    }

    private static List<(string Type, byte[] Data)> Split(byte[] png)
    {
        var res = new List<(string, byte[])>(); int pos = 8;
        while (pos < png.Length) { int len = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos)); string t = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4); res.Add((t, png.AsSpan(pos + 8, len).ToArray())); pos += 12 + len; }
        return res;
    }

    private static uint[]? _t;
    private static void Write(Stream s, string type, byte[] data)
    {
        _t ??= Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; return c; }).ToArray();
        var t = System.Text.Encoding.ASCII.GetBytes(type); Span<byte> be = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(be, (uint)data.Length); s.Write(be); s.Write(t); s.Write(data);
        uint crc = 0xFFFFFFFF; foreach (var b in t.Concat(data)) crc = _t[(crc ^ b) & 0xFF] ^ (crc >> 8);
        BinaryPrimitives.WriteUInt32BigEndian(be, crc ^ 0xFFFFFFFF); s.Write(be);
    }
}

public static class Exporters
{
    public static readonly string[] Formats = ["png", "gif", "apng", "sheet", "snes", "megadrive", "web", "godot", "unity"];
    /// <summary>Formats that write several files (tiles, palette and tilemap; or a sheet and an engine's data).</summary>
    public static bool IsMultiFile(string format) => HardwareExport.Targets.Contains(format) || Presets.Names.Contains(format);

    /// <summary>The files of a multi-file format, named after the stem (hardware) or the asset (presets). Warnings (padding, tile limits) come back in the second value.</summary>
    public static (List<(string Name, byte[] Bytes)> Files, List<string> Warnings) ExportFiles(Project p, Document d, string format, string stem, int? frame = null, string? resPath = null)
    {
        if (HardwareExport.Targets.Contains(format)) { var r = HardwareExport.Build(p, d, format, frame ?? 0); return (HardwareExport.Files(r, format).Select(f => (stem + f.Ext, f.Bytes)).ToList(), r.Warnings); }
        if (Presets.Names.Contains(format)) return (Presets.Build(p, d, format, resPath), []);
        throw new CommandException($"format: '{format}' does not write several files.");
    }

    /// <summary>Renders a document to a file format. For sheet, returns the PNG and the JSON text via the extra output.</summary>
    public static (byte[] Main, byte[]? Json) Export(Project p, Document d, string format, int scale = 1, SheetOptions? sheet = null, int? frame = null)
    {
        if (scale < 1 || scale > 16) throw new CommandException($"scale: {scale} must be 1 to 16.");
        switch (format)
        {
            case "png": return (PngExport.RenderFrame(p, d, frame ?? 0, scale), null);
            case "sheet":
            {
                var r = SpriteSheet.Build(p, d, new SheetOptions { Columns = sheet?.Columns ?? 0, Padding = sheet?.Padding ?? 0, Extrude = sheet?.Extrude ?? 0, Scale = scale, ImageName = sheet?.ImageName, Frames = sheet?.Frames });
                return (r.Png, GsJson.NodeToBytes(r.Json));
            }
            case "gif" or "apng":
            {
                var frames = Enumerable.Range(0, d.FrameCount).Select(f => { var px = Compositor.Render(d, f, p.Theme, null, p); return scale > 1 ? SpriteSheet.Upscale(px, d.Width, d.Height, scale) : px; }).ToList();
                var ms = d.Def.Frames.Select(f => f.Ms).ToList();
                return (format == "gif" ? GifWriter.Write(d.Width * scale, d.Height * scale, frames, ms) : ApngWriter.Write(d.Width * scale, d.Height * scale, frames, ms), null);
            }
            default: throw new CommandException($"format: '{format}' must be one of {string.Join(", ", Formats)}.");
        }
    }
}
