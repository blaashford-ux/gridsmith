// Gridsmith maps, objects and battle backgrounds for Phaser 4. MIT No Attribution (MIT-0): use it in any game, no credit needed.
//
// A published map is Tiled JSON with one embedded tileset image. Terrain display layers keep their half-tile offset, objects are
// placed by their anchor and sorted by depth, and markers and collision data are handed back for your game logic.
import Phaser from 'phaser';

interface PackFileLike { path: string; hash: string }
interface PackAssetLike { id: string; type: string; files: PackFileLike[]; frame?: number[]; [k: string]: unknown }
interface PackLike { assets: PackAssetLike[]; world?: PackFileLike }
interface LoadedPackLike { pack: PackLike; baseUrl: string; byId: Map<string, PackAssetLike> }

const WORLD_KEY = 'gridsmith:world';
const versioned = (baseUrl: string, f: PackFileLike) => `${baseUrl}${f.path}?v=${f.hash.replace('sha256:', '').slice(0, 12)}`;

export interface MapMarker { name: string; type: string; x: number; y: number; width: number; height: number; point: boolean; properties: Record<string, string> }
export interface MapRect { x: number; y: number; w: number; h: number; object: string }
export interface LoadedMap {
  map: Phaser.Tilemaps.Tilemap;
  layers: Record<string, Phaser.Tilemaps.TilemapLayer>;
  objects: Phaser.GameObjects.Sprite[];
  markers: MapMarker[];
  /** movement-blocking rectangles from objects, in world pixels */
  collision: MapRect[];
  /** true where the terrain blocks movement, by cell */
  blockedAt(cellX: number, cellY: number): boolean;
  stop(): void;
}

/** Queue tileset images, object atlases, Tiled maps, background pictures and world.json. Called by loadPack. */
export function queueWorld(scene: Phaser.Scene, baseUrl: string, pack: PackLike): void {
  const seenAtlas = new Set<string>();
  if (pack.world) scene.load.json(WORLD_KEY, versioned(baseUrl, pack.world));
  for (const a of pack.assets) {
    if (a.type === 'tileset') scene.load.image(`tileset:${a.id}`, versioned(baseUrl, a.files[0]));
    else if (a.type === 'map') scene.load.tilemapTiledJSON(`map:${a.id}`, versioned(baseUrl, a.files[0]));
    else if (a.type === 'object') {
      const png = a.files.find((f) => f.path.endsWith('.png'))!;
      const json = a.files.find((f) => f.path.endsWith('.json'))!;
      if (!seenAtlas.has(png.path)) { seenAtlas.add(png.path); scene.load.atlas(`atlas:${png.path}`, versioned(baseUrl, png), versioned(baseUrl, json)); }
    } else if (a.type === 'background') {
      for (const f of a.files) scene.load.image(`bg:${a.id}:${f.path}`, versioned(baseUrl, f));
    }
  }
}

export interface MapOptions { animate?: boolean; objects?: boolean; depthBase?: number }

export function loadMap(scene: Phaser.Scene, loaded: LoadedPackLike, id: string, options: MapOptions = {}): LoadedMap {
  const asset = loaded.byId.get(id);
  if (!asset || asset.type !== 'map') throw new Error(`Unknown map '${id}'`);
  const map = scene.make.tilemap({ key: `map:${id}` });
  const ts = map.tilesets[0];
  const tileset = map.addTilesetImage(ts.name, `tileset:${ts.name}`, map.tileWidth, map.tileHeight, ts.tileMargin ?? 1, ts.tileSpacing ?? 2)!;
  const layers: Record<string, Phaser.Tilemaps.TilemapLayer> = {};
  const base = options.depthBase ?? 0;
  map.layers.map((l) => l.name).forEach((name, i) => {
    const layer = map.createLayer(name, tileset);
    if (!layer) return;
    layers[name] = layer;
    layer.setDepth(base + i);
    if (name === 'collision') layer.setVisible(false);
  });
  for (const [name, layer] of Object.entries(layers)) if (/^overhead/.test(name)) layer.setDepth(base + 100000);

  const props0 = (map.properties ?? []) as { name: string; value: unknown }[];
  const collisionGid = Number(props0.find((p) => p.name === 'collisionGid')?.value ?? 0);
  const col = layers['collision'];
  const blockedAt = (cx: number, cy: number) => collisionGid > 0 && !!col && (col.getTileAt(cx, cy)?.index ?? 0) === collisionGid;

  // Phaser does not play Tiled animations by itself, so update animated tiles on a timer.
  let timer: Phaser.Time.TimerEvent | undefined;
  if (options.animate !== false) {
    const anim = new Map<number, { frames: number[]; durations: number[]; total: number }>();
    const data = ts.tileData as Record<number, { animation?: { tileid: number; duration: number }[] }> | undefined;
    for (const [tid, d] of Object.entries(data ?? {})) {
      if (!d?.animation?.length) continue;
      const durations = d.animation.map((f) => f.duration);
      anim.set(Number(tid) + ts.firstgid, { frames: d.animation.map((f) => f.tileid + ts.firstgid), durations, total: durations.reduce((a, b) => a + b, 0) });
    }
    if (anim.size > 0) {
      const tiles: { tile: Phaser.Tilemaps.Tile; a: { frames: number[]; durations: number[]; total: number } }[] = [];
      for (const layer of Object.values(layers)) layer.forEachTile((t) => { const a = anim.get(t.index); if (a) tiles.push({ tile: t, a }); });
      timer = scene.time.addEvent({
        delay: 40, loop: true,
        callback: () => {
          const now = scene.time.now;
          for (const { tile, a } of tiles) {
            let t = now % a.total, k = 0;
            while (t >= a.durations[k]) { t -= a.durations[k]; k++; }
            tile.index = a.frames[k];
          }
        },
      });
    }
  }

  const sprites: Phaser.GameObjects.Sprite[] = [];
  const collision: MapRect[] = [];
  const objLayer = map.getObjectLayer('objects');
  if (options.objects !== false && objLayer) {
    for (const o of objLayer.objects) {
      const a = loaded.byId.get(o.name ?? '');
      if (!a || a.type !== 'object') continue;
      const png = a.files.find((f) => f.path.endsWith('.png'))!;
      const props: Record<string, unknown> = {};
      for (const p of (o.properties ?? []) as { name: string; value: unknown }[]) props[p.name] = p.value;
      const ax = Number(props.anchorX), ay = Number(props.anchorY);
      const s = scene.add.sprite(o.x!, o.y!, `atlas:${png.path}`, a.id);
      s.setOrigin(ax / (o.width ?? 1), ay / (o.height ?? 1));
      s.setDepth(base + 50 + Number(props.sortY ?? o.y!) / 100000);
      if (props.shadow) {
        // a soft ground shadow under trees, rocks and bushes, drawn below every object
        const rx = (o.width ?? 16) > 16 ? (o.width ?? 16) * 0.42 : 8, ry = Math.max(3, rx * 0.34);
        scene.add.ellipse(o.x! + 2, o.y! - 3, rx * 2, ry * 2, 0x000000, 0.28).setDepth(base + 49);
      }
      if (props.flipX) s.setFlipX(true);
      s.setData('asset', a.id);
      sprites.push(s);
      if (props.collision) for (const c of JSON.parse(String(props.collision)) as number[][]) collision.push({ x: o.x! - ax + c[0], y: o.y! - ay + c[1], w: c[2], h: c[3], object: String(o.id) });
    }
  }
  const markers: MapMarker[] = [];
  for (const o of map.getObjectLayer('markers')?.objects ?? []) {
    const properties: Record<string, string> = {};
    for (const p of (o.properties ?? []) as { name: string; value: unknown }[]) properties[p.name] = String(p.value);
    markers.push({ name: o.name!, type: o.type!, x: o.x!, y: o.y!, width: o.width ?? 0, height: o.height ?? 0, point: !!(o as unknown as { point?: boolean }).point, properties });
  }
  return { map, layers, objects: sprites, markers, collision, blockedAt, stop: () => timer?.remove() };
}

export interface LoadedBackground { container: Phaser.GameObjects.Container; layers: Phaser.GameObjects.Image[]; positions: { groundY: number; party: number[][]; enemies: number[][] }; safe: number[] }

/** A battle background: one image per layer in order, with scroll rates kept on each image (getData('scroll')) for parallax. */
export function loadBackground(scene: Phaser.Scene, loaded: LoadedPackLike, id: string): LoadedBackground {
  const a = loaded.byId.get(id);
  if (!a || a.type !== 'background') throw new Error(`Unknown background '${id}'`);
  const bg = a.background as { positions: LoadedBackground['positions']; layers: { id: string; image: string; scroll: number[] }[] };
  const imgs: Phaser.GameObjects.Image[] = [];
  const container = scene.add.container(0, 0);
  for (const l of bg.layers) {
    const im = scene.add.image(0, 0, `bg:${id}:${l.image}`).setOrigin(0, 0);
    im.setData('scroll', l.scroll); container.add(im); imgs.push(im);
  }
  const f = (a.frame ?? [640, 360]) as number[];
  return { container, layers: imgs, positions: bg.positions, safe: [(f[0] - 480) / 2, f[1] - 270, 480, 270] };
}

/** One link between maps: an exit or door on `from` that leads to marker `target` on map `to`. Gridsmith only stores it: what happens when the player takes it is up to your game. */
export interface WorldLink {
  from: string; marker: string; kind: 'exit' | 'door'; to: string; target: string;
  /** deliberately one way: no link leads back */
  oneWay?: boolean;
  /** the way the player faces on arriving at `target` */
  facing?: 'up' | 'down' | 'left' | 'right';
}
export interface Arrival { map: string; marker: string; facing?: 'up' | 'down' | 'left' | 'right' }
export interface World {
  /** every map id */
  maps: string[];
  /** maps the player can start in */
  entries: string[];
  links: WorldLink[];
  /** the links that leave a map */
  exitsOf(mapId: string): WorldLink[];
  /** where taking the exit or door `markerId` on `mapId` puts the player, or null if that marker leads nowhere */
  resolve(mapId: string, markerId: string): Arrival | null;
}

/** The network of maps from world.json (written by every publish; it is derived from the exit and door markers, never edited by hand). */
export function loadWorld(scene: Phaser.Scene, _loaded?: LoadedPackLike): World {
  const raw = scene.cache.json.get(WORLD_KEY) as { format: string; maps: string[]; entries: string[]; links: WorldLink[] } | undefined;
  if (!raw) throw new Error('This pack has no world.json: publish again from Gridsmith 0.13 or later.');
  if (!raw.format.startsWith('world/1')) throw new Error(`Unsupported world format ${raw.format}`);
  const links = raw.links;
  return {
    maps: raw.maps, entries: raw.entries, links,
    exitsOf: (mapId) => links.filter((l) => l.from === mapId),
    resolve: (mapId, markerId) => {
      const l = links.find((x) => x.from === mapId && x.marker === markerId);
      return l ? { map: l.to, marker: l.target, facing: l.facing } : null;
    },
  };
}
