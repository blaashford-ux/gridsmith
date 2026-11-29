namespace Gridsmith.Core.Tiles;

/// <summary>What stops a character at an object: one place that decides, used by the map, walk test, checks and both exports.</summary>
public static class ObjectOps
{
    /// <summary>Whether the object stands on a ground shadow. Unset follows the name: trees, rocks, bushes, logs and stumps do, flat things do not.</summary>
    public static bool CastsShadow(ObjectDef def) => def.Shadow ?? TilesetBuilder.CastsShadow(def.Id);

    /// <summary>Whether the object stops characters, after any per-placement override.</summary>
    public static bool Blocks(ObjectDef def, MapObject? placement = null) => placement?.Blocks ?? def.Blocks ?? def.Collision is { Count: > 0 };

    /// <summary>
    /// The blocked rectangles in art pixels ([x, y, w, h] from the art's top left), or null if it does not block.
    /// A blocking object with no rectangles of its own blocks the bottom row of its footprint, centred on its anchor.
    /// </summary>
    public static List<int[]>? Collision(ObjectDef def, int artW, int artH, int tileSize, MapObject? placement = null)
    {
        if (placement?.Collision is { Count: > 0 } own && placement.Blocks != false) return own;
        if (!Blocks(def, placement)) return null;
        if (def.Collision is { Count: > 0 }) return def.Collision;
        int w = Math.Clamp(def.Footprint[0] * tileSize, 1, artW), h = Math.Clamp(tileSize, 1, artH);
        int x = Math.Clamp(def.Anchor[0] - w / 2, 0, artW - w);
        return [[x, artH - h, w, h]];
    }
}
