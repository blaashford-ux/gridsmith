namespace Gridsmith.Core.Tiles;

/// <summary>The two edge-joining rules (docs/algorithms.md, Terrain edges): 16 corner tiles for terrains, 47 blob tiles for walls and cliffs.</summary>
public static class Autotile
{
    // ---------- 16 corner tiles ----------

    /// <summary>index = TL*8 + TR*4 + BL*2 + BR, where each is 1 when that corner cell is this terrain or one drawn over it.</summary>
    public static int CornerIndex(bool tl, bool tr, bool bl, bool br) => (tl ? 8 : 0) | (tr ? 4 : 0) | (bl ? 2 : 0) | (br ? 1 : 0);

    /// <summary>
    /// Display tile (i,j) sits on the corner shared by cells (i-1,j-1), (i,j-1), (i-1,j) and (i,j); cells outside the map copy the nearest cell.
    /// priority(x,y) is the terrain priority of a cell; "this terrain or higher" counts as 1.
    /// </summary>
    public static int CornerIndexAt(int i, int j, int w, int h, Func<int, int, int> priority, int thisPriority)
    {
        int Cl(int v, int n) => Math.Clamp(v, 0, n - 1);
        bool B(int x, int y) => priority(Cl(x, w), Cl(y, h)) >= thisPriority;
        return CornerIndex(B(i - 1, j - 1), B(i, j - 1), B(i - 1, j), B(i, j));
    }

    // ---------- 47 blob tiles ----------

    public const int N = 1, NE = 2, E = 4, SE = 8, S = 16, SW = 32, W = 64, NW = 128;

    /// <summary>A corner only matters when both of its sides are present; this drops the bits that cannot change the picture.</summary>
    public static int Reduce(int m)
    {
        if ((m & N) == 0 || (m & E) == 0) m &= ~NE;
        if ((m & S) == 0 || (m & E) == 0) m &= ~SE;
        if ((m & S) == 0 || (m & W) == 0) m &= ~SW;
        if ((m & N) == 0 || (m & W) == 0) m &= ~NW;
        return m;
    }

    private static readonly int[] Canonical = Enumerable.Range(0, 256).Select(Reduce).Distinct().OrderBy(v => v).ToArray();
    private static readonly Dictionary<int, int> IndexOf = Canonical.Select((m, i) => (m, i)).ToDictionary(t => t.m, t => t.i);

    /// <summary>The 47 distinct reduced neighbour masks, in index order.</summary>
    public static IReadOnlyList<int> Blob47Masks => Canonical;

    public static int Blob47Index(int mask8) => IndexOf[Reduce(mask8)];

    /// <summary>The 8-neighbour mask for a cell, where same(x,y) says whether a neighbouring cell is part of the same wall or cliff.</summary>
    public static int NeighbourMask(int x, int y, Func<int, int, bool> same)
    {
        int m = 0;
        if (same(x, y - 1)) m |= N; if (same(x + 1, y - 1)) m |= NE; if (same(x + 1, y)) m |= E; if (same(x + 1, y + 1)) m |= SE;
        if (same(x, y + 1)) m |= S; if (same(x - 1, y + 1)) m |= SW; if (same(x - 1, y)) m |= W; if (same(x - 1, y - 1)) m |= NW;
        return m;
    }
}
