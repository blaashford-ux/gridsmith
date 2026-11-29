// Gridsmith edge-joining rules, for games that change terrain while running. MIT No Attribution (MIT-0).
//
// 16 corner tiles (terrains): the picture is drawn on a display layer offset by half a tile, (w+1) x (h+1) tiles.
// Display tile (i, j) looks at the four cells around its top-left corner: TL (i-1,j-1), TR (i,j-1), BL (i-1,j), BR (i,j).
// Cells outside the map copy the nearest cell. index = TL*8 + TR*4 + BL*2 + BR, where 1 means "this terrain or one drawn over it".

export function cornerIndex(tl: boolean, tr: boolean, bl: boolean, br: boolean): number {
  return (tl ? 8 : 0) | (tr ? 4 : 0) | (bl ? 2 : 0) | (br ? 1 : 0);
}

/** Corner index for display tile (i, j). priority(x, y) is the terrain priority of a cell; thisPriority is the terrain being drawn. */
export function cornerIndexAt(i: number, j: number, w: number, h: number, priority: (x: number, y: number) => number, thisPriority: number): number {
  const cl = (v: number, n: number) => Math.min(Math.max(v, 0), n - 1);
  const b = (x: number, y: number) => priority(cl(x, w), cl(y, h)) >= thisPriority;
  return cornerIndex(b(i - 1, j - 1), b(i, j - 1), b(i - 1, j), b(i, j));
}

// 47 blob tiles (walls and cliffs), on the cell grid with no offset.
export const N = 1, NE = 2, E = 4, SE = 8, S = 16, SW = 32, W = 64, NW = 128;

/** A corner only matters when both of its sides are present. */
export function reduce(m: number): number {
  if (!(m & N) || !(m & E)) m &= ~NE;
  if (!(m & S) || !(m & E)) m &= ~SE;
  if (!(m & S) || !(m & W)) m &= ~SW;
  if (!(m & N) || !(m & W)) m &= ~NW;
  return m;
}

const canonical: number[] = [...new Set(Array.from({ length: 256 }, (_, m) => reduce(m)))].sort((a, b) => a - b);
const indexOf = new Map(canonical.map((m, i) => [m, i]));

/** Index 0..46 of the blob tile for an 8-neighbour mask. */
export function blob47Index(mask8: number): number {
  return indexOf.get(reduce(mask8))!;
}

export function neighbourMask(x: number, y: number, same: (x: number, y: number) => boolean): number {
  let m = 0;
  if (same(x, y - 1)) m |= N; if (same(x + 1, y - 1)) m |= NE; if (same(x + 1, y)) m |= E; if (same(x + 1, y + 1)) m |= SE;
  if (same(x, y + 1)) m |= S; if (same(x - 1, y + 1)) m |= SW; if (same(x - 1, y)) m |= W; if (same(x - 1, y - 1)) m |= NW;
  return m;
}
