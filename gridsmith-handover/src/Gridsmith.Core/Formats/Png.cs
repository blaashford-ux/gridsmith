using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Formats;

/// <summary>Minimal PNG writer/reader for the two shapes Gridsmith stores: 8-bit indexed and 8-bit RGBA.</summary>
public static class Png
{
    private static readonly uint[] CrcTable = BuildTable();
    private static uint[] BuildTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }
    private static uint Crc(byte[] type, byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (byte b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFF;
    }
    private static void Chunk(Stream s, string type, byte[] data)
    {
        var t = Encoding.ASCII.GetBytes(type);
        Span<byte> be = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(be, (uint)data.Length); s.Write(be);
        s.Write(t); s.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(be, Crc(t, data)); s.Write(be);
    }
    private static byte[] Deflate(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw);
        return ms.ToArray();
    }
    private static byte[] Header(int w, int h, byte colorType)
    {
        var d = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(0), (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(4), (uint)h);
        d[8] = 8; d[9] = colorType; return d;
    }
    private static readonly byte[] Sig = [137, 80, 78, 71, 13, 10, 26, 10];

    /// <summary>Index 0 is written fully transparent. palette[N-1] colours index N. Filter type 0 throughout.</summary>
    public static byte[] WriteIndexed(int w, int h, byte[] indices, IReadOnlyList<Rgb> palette)
    {
        if (indices.Length != w * h) throw new ArgumentException("pixel buffer size does not match w*h");
        using var ms = new MemoryStream();
        ms.Write(Sig);
        Chunk(ms, "IHDR", Header(w, h, 3));
        var plte = new byte[(palette.Count + 1) * 3];
        for (int i = 0; i < palette.Count; i++) { plte[(i + 1) * 3] = palette[i].R; plte[(i + 1) * 3 + 1] = palette[i].G; plte[(i + 1) * 3 + 2] = palette[i].B; }
        Chunk(ms, "PLTE", plte);
        Chunk(ms, "tRNS", [0]);
        var raw = new byte[(w + 1) * h];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(indices, y * w, raw, y * (w + 1) + 1, w);
        Chunk(ms, "IDAT", Deflate(raw));
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    public static byte[] WriteRgba(int w, int h, byte[] rgba)
    {
        if (rgba.Length != w * h * 4) throw new ArgumentException("pixel buffer size does not match w*h*4");
        using var ms = new MemoryStream();
        ms.Write(Sig);
        Chunk(ms, "IHDR", Header(w, h, 6));
        var raw = new byte[(w * 4 + 1) * h];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * w * 4, raw, y * (w * 4 + 1) + 1, w * 4);
        Chunk(ms, "IDAT", Deflate(raw));
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    /// <summary>Reads an 8-bit indexed PNG written by WriteIndexed (or any 8-bit indexed PNG).</summary>
    public static (int W, int H, byte[] Indices) ReadIndexed(byte[] png)
    {
        var (w, h, ct, idat) = Parse(png);
        if (ct != 3) throw new FormatException2("cel image is not an 8-bit indexed PNG");
        return (w, h, Unfilter(Inflate(idat), w, h, 1));
    }

    /// <summary>Reads an 8-bit RGBA or RGB PNG into RGBA.</summary>
    public static (int W, int H, byte[] Rgba) ReadRgba(byte[] png)
    {
        var (w, h, ct, idat) = Parse(png);
        if (ct == 6) return (w, h, Unfilter(Inflate(idat), w, h, 4));
        if (ct == 2)
        {
            var rgb = Unfilter(Inflate(idat), w, h, 3);
            var o = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { o[i * 4] = rgb[i * 3]; o[i * 4 + 1] = rgb[i * 3 + 1]; o[i * 4 + 2] = rgb[i * 3 + 2]; o[i * 4 + 3] = 255; }
            return (w, h, o);
        }
        throw new FormatException2("PNG is not 8-bit RGB or RGBA");
    }

    private static (int w, int h, int colorType, byte[] idat) Parse(byte[] png)
    {
        if (png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Sig)) throw new FormatException2("not a PNG file");
        int pos = 8, w = 0, h = 0, ct = 0; using var idat = new MemoryStream();
        while (pos + 8 <= png.Length)
        {
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos));
            string type = Encoding.ASCII.GetString(png, pos + 4, 4);
            var data = png.AsSpan(pos + 8, len);
            if (type == "IHDR")
            {
                w = (int)BinaryPrimitives.ReadUInt32BigEndian(data);
                h = (int)BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
                if (data[8] != 8 || data[12] != 0) throw new FormatException2("only 8-bit non-interlaced PNGs are supported here");
                ct = data[9];
            }
            else if (type == "IDAT") idat.Write(data);
            else if (type == "IEND") break;
            pos += 12 + len;
        }
        return (w, h, ct, idat.ToArray());
    }
    private static byte[] Inflate(byte[] z)
    {
        using var input = new MemoryStream(z);
        using var zs = new ZLibStream(input, CompressionMode.Decompress);
        using var o = new MemoryStream(); zs.CopyTo(o); return o.ToArray();
    }
    private static byte[] Unfilter(byte[] raw, int w, int h, int bpp)
    {
        int stride = w * bpp; var outp = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            int f = raw[y * (stride + 1)]; int src = y * (stride + 1) + 1; int dst = y * stride;
            for (int x = 0; x < stride; x++)
            {
                int a = x >= bpp ? outp[dst + x - bpp] : 0;
                int b = y > 0 ? outp[dst - stride + x] : 0;
                int c = (x >= bpp && y > 0) ? outp[dst - stride + x - bpp] : 0;
                int v = raw[src + x];
                v += f switch
                {
                    0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new FormatException2("bad PNG filter"),
                };
                outp[dst + x] = (byte)v;
            }
        }
        return outp;
    }
    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c);
    }
}
