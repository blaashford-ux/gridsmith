using System.Reflection;
using System.Text.Json.Nodes;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>A thing drawn among the map's objects, sorted by the anchor height of its feet (the walk-test character).</summary>
public sealed record Actor(byte[] Rgba, int W, int H, int AnchorX, int AnchorY, int X, int Y);

/// <summary>The draft base bodies, drawn from five facings (S, SE, E, NE, N) with the other three mirrored. Used until the animation studio exists.</summary>
public static class BaseBodies
{
    private static JsonNode? _doc;
    private static JsonNode Doc()
    {
        if (_doc != null) return _doc;
        using var s = typeof(BaseBodies).Assembly.GetManifestResourceStream("bodies/base_bodies.json") ?? throw new InvalidOperationException("missing base_bodies.json");
        return _doc = JsonNode.Parse(s)!;
    }

    public static readonly string[] Facings = ["s", "se", "e", "ne", "n", "nw", "w", "sw"];

    /// <summary>The standing pose as RGBA, 16x32, anchor at the bottom centre. Facings nw, w and sw mirror ne, e and se.</summary>
    public static byte[] StandingRgba(string body, string facing)
    {
        var d = Doc(); var b = d["bodies"]![body] ?? throw new CommandException($"body: '{body}' must be male or female.");
        bool mirror = facing is "nw" or "w" or "sw"; string key = facing switch { "nw" => "NE", "w" => "E", "sw" => "SE", _ => facing.ToUpperInvariant() };
        var rows = b[key]?["pixels"]?.AsArray() ?? throw new CommandException($"facing: '{facing}' must be one of {string.Join(", ", Facings)}.");
        var pal = d["palette"]!.AsObject(); var rgba = new byte[16 * 32 * 4];
        for (int y = 0; y < 32; y++) { string row = rows[y]!.GetValue<string>(); for (int x = 0; x < 16; x++) { char c = row[mirror ? 15 - x : x]; if (c == '.') continue; var rgb = Rgb.FromHex(pal[c.ToString()]!.GetValue<string>()); int o = (y * 16 + x) * 4; rgba[o] = rgb.R; rgba[o + 1] = rgb.G; rgba[o + 2] = rgb.B; rgba[o + 3] = 255; } }
        return rgba;
    }
}

/// <summary>Collision for the walk test: a small box at the character's feet against blocked cells and object rectangles.</summary>
public sealed class MapWalk
{
    private readonly bool[] _blocked; private readonly int _w, _h, _t;
    private readonly List<(int X, int Y, int W, int H, string Object)> _rects;

    public MapWalk(Project p, MapFile m) { (_blocked, _rects) = MapRenderer.Collision(p, m); _w = m.Size[0]; _h = m.Size[1]; _t = m.TileSize; }

    /// <summary>True when a 8x4 box centred on (x, y) at the feet fits: inside the map and clear of blocked cells and object rectangles.</summary>
    public bool CanStand(int x, int y)
    {
        int x0 = x - 4, y0 = y - 4, x1 = x + 4, y1 = y;
        if (x0 < 0 || y0 < 0 || x1 > _w * _t || y1 > _h * _t) return false;
        for (int cy = y0 / _t; cy <= (y1 - 1) / _t; cy++) for (int cx = x0 / _t; cx <= (x1 - 1) / _t; cx++) if (_blocked[cy * _w + cx]) return false;
        foreach (var r in _rects) if (x0 < r.X + r.W && r.X < x1 && y0 < r.Y + r.H && r.Y < y1) return false;
        return true;
    }

    /// <summary>Tries to move by (dx, dy), sliding along walls: x and y are tried separately.</summary>
    public (int X, int Y) Move(int x, int y, int dx, int dy)
    {
        if (CanStand(x + dx, y + dy)) return (x + dx, y + dy);
        if (dx != 0 && CanStand(x + dx, y)) return (x + dx, y);
        if (dy != 0 && CanStand(x, y + dy)) return (x, y + dy);
        return (x, y);
    }
}
