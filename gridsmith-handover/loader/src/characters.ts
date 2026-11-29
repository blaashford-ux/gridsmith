// Layered characters for Phaser 4: compose a character from its published layer sheets, with swapped colours, and pick random ones.
// MIT No Attribution (MIT-0): use it in any game, no credit needed.
import Phaser from 'phaser';
import type { LoadedPack } from './loader';

export interface CharacterSpec {
  kind: string;
  seed?: number;
  /** Body id, for example "male". */
  body: string;
  /** Piece id (or null for nothing) per game slot: hair, outfit, accessory. */
  items: Record<string, string | null>;
  /** Swatch name per swap role: skin, hair, main. */
  swatches: Record<string, string>;
}

export interface Palettes { format: string; keys: Record<string, string[]>; swatches: Record<string, Record<string, string[]>> }
interface SheetRef { image: string; data: string; back?: { image: string; data: string } }
interface LayerAsset { id: string; slot: string; bodies: string[]; order?: Record<string, number>; origin?: [number, number]; sheets?: Record<string, Record<string, SheetRef>> }

export interface ComposedCharacter {
  /** Texture key per sheet set: field, tool, battle (only the sets the body has). */
  textures: Record<string, string>;
  /** The composed canvas per set, for tests and for drawing elsewhere. */
  canvases: Record<string, HTMLCanvasElement>;
  spec: CharacterSpec;
  origin: [number, number];
}

// ---------- the same random generator as the app (PCG32, XSH-RR) ----------

const M64 = (1n << 64n) - 1n;
const MULT = 6364136223846793005n;
export class Pcg32 {
  private state = 0n;
  private readonly inc: bigint;
  constructor(seed: bigint, stream = 54n) {
    this.inc = ((stream << 1n) | 1n) & M64;
    this.nextUInt();
    this.state = (this.state + seed) & M64;
    this.nextUInt();
  }
  nextUInt(): number {
    const old = this.state;
    this.state = (old * MULT + this.inc) & M64;
    const xorshifted = Number((((old >> 18n) ^ old) >> 27n) & 0xffffffffn);
    const rot = Number(old >> 59n);
    return (((xorshifted >>> rot) | (xorshifted << ((-rot) & 31))) >>> 0);
  }
  nextBelow(bound: number): number {
    const threshold = (4294967296 - bound) % bound;
    for (;;) { const r = this.nextUInt(); if (r >= threshold) return r % bound; }
  }
  nextDouble(): number { return this.nextUInt() / 4294967296.0; }
}

function weighted(rng: Pcg32, list: { id: string | null; weight: number }[]): string | null {
  let total = 0; for (const e of list) total += e.weight;
  const r = rng.nextDouble() * total; let acc = 0;
  for (const e of list) { acc += e.weight; if (r < acc) return e.id; }
  return list[list.length - 1].id;
}

/** A random character of a kind. The same seed always gives the same character, and the same one the app's preview shows. */
export function randomCharacter(loaded: LoadedPack, kind: string, seed: number): CharacterSpec {
  const rules = (loaded.pack.characters.rules as Record<string, any>)[kind];
  if (!rules) throw new Error(`No generation rules for '${kind}'. Known: ${Object.keys(loaded.pack.characters.rules).join(', ')}`);
  const rng = new Pcg32(BigInt(seed));
  const body = weighted(rng, Object.entries(rules.bodies as Record<string, number>).map(([id, weight]) => ({ id, weight })))!;
  const items: Record<string, string | null> = {};
  for (const [slot, list] of Object.entries(rules.slots as Record<string, { id: string | null; weight: number }[]>)) items[slot] = list.length === 0 ? null : weighted(rng, list);
  const swatches: Record<string, string> = {};
  for (const [role, names] of Object.entries((rules.swatches ?? {}) as Record<string, string[]>)) if (names.length > 0) swatches[role] = names[rng.nextBelow(names.length)];
  return { kind, seed, body, items, swatches };
}

// ---------- composing ----------

const SETS = ['field', 'tool', 'battle'];
const hex = (h: string): [number, number, number] => [parseInt(h.slice(1, 3), 16), parseInt(h.slice(3, 5), 16), parseInt(h.slice(5, 7), 16)];

function facingOfTag(tag: string): string {
  const m = /_(s|se|e|ne|n|nw|w|sw)$/.exec(tag);
  return m ? m[1] : tag.startsWith('battle') ? 'e' : 's';
}

/** The layer's picture with its reserved key colours replaced by the chosen swatches. */
export function recolor(source: CanvasImageSource, w: number, h: number, pal: Palettes, spec: CharacterSpec): HTMLCanvasElement {
  const c = document.createElement('canvas'); c.width = w; c.height = h;
  const ctx = c.getContext('2d', { willReadFrequently: true })!; ctx.imageSmoothingEnabled = false; ctx.drawImage(source, 0, 0);
  const img = ctx.getImageData(0, 0, w, h); const d = img.data;
  const map = new Map<number, [number, number, number]>();
  for (const [role, keys] of Object.entries(pal.keys)) {
    const name = spec.swatches[role] ?? 'default'; const swatch = pal.swatches[role]?.[name] ?? pal.swatches[role]?.default;
    if (!swatch) continue;
    keys.forEach((k, i) => { const [r, g, b] = hex(k); map.set((r << 16) | (g << 8) | b, hex(swatch[Math.min(i, swatch.length - 1)])); });
  }
  for (let i = 0; i < d.length; i += 4) {
    if (d[i + 3] === 0) continue;
    const to = map.get((d[i] << 16) | (d[i + 1] << 8) | d[i + 2]);
    if (to) { d[i] = to[0]; d[i + 1] = to[1]; d[i + 2] = to[2]; }
  }
  ctx.putImageData(img, 0, 0);
  return c;
}

let composedCount = 0;

/**
 * Draws a character's layers into one texture per sheet set (field, tool, battle), in each facing's draw order, with the chosen swatches.
 * Compose once and cache: do not call this per frame. Animations are made on sprites with {@link characterSprite}.
 */
export function composeCharacter(scene: Phaser.Scene, loaded: LoadedPack, spec: CharacterSpec): ComposedCharacter {
  const pal = loaded.palettes;
  const bodyAsset = loaded.byId.get(`body_${spec.body}`) as unknown as LayerAsset | undefined;
  if (!bodyAsset) throw new Error(`Unknown body '${spec.body}'. Bodies: ${loaded.pack.assets.filter((a) => a.id.startsWith('body_')).map((a) => a.id.slice(5)).join(', ')}`);
  const items = Object.values(spec.items).filter((v): v is string => !!v).map((id) => {
    const a = loaded.byId.get(id) as unknown as LayerAsset | undefined;
    if (!a) throw new Error(`Unknown item '${id}'`);
    if (!a.bodies.includes(spec.body)) throw new Error(`Item '${id}' is not made for body '${spec.body}' (it fits ${a.bodies.join(', ')})`);
    return a;
  });
  const id = ++composedCount;
  const out: ComposedCharacter = { textures: {}, canvases: {}, spec, origin: bodyAsset.origin ?? [0.5, 1] };
  for (const set of SETS) {
    const bodySheet = bodyAsset.sheets?.[spec.body]?.[set]; if (!bodySheet) continue;
    const bodyKey = `${bodyAsset.id}|${spec.body}|${set}`; const bodyTex = scene.textures.get(bodyKey);
    const data = scene.cache.json.get(bodyKey) as { frames: { filename: string; frame: { x: number; y: number; w: number; h: number } }[]; meta: any };
    const src = bodyTex.getSourceImage() as HTMLImageElement; const W = src.width, H = src.height;
    type L = { canvas: HTMLCanvasElement; order: (f: string) => number };
    const layers: L[] = [{ canvas: recolor(src, W, H, pal, spec), order: () => 0 }];
    for (const a of items) {
      const sh = a.sheets?.[spec.body]?.[set]; if (!sh) continue;
      const k = `${a.id}|${spec.body}|${set}`;
      layers.push({ canvas: recolor(scene.textures.get(k).getSourceImage() as HTMLImageElement, W, H, pal, spec), order: (f) => a.order?.[f] ?? 5 });
      if (sh.back) layers.push({ canvas: recolor(scene.textures.get(k + '|back').getSourceImage() as HTMLImageElement, W, H, pal, spec), order: () => -20 });
    }
    const canvas = document.createElement('canvas'); canvas.width = W; canvas.height = H;
    const ctx = canvas.getContext('2d', { willReadFrequently: true })!; ctx.imageSmoothingEnabled = false;
    const tagOf = new Map<number, string>(); for (const t of data.meta.frameTags as { name: string; from: number; to: number }[]) for (let i = t.from; i <= t.to; i++) tagOf.set(i, t.name);
    data.frames.forEach((fr, i) => {
      const f = facingOfTag(tagOf.get(i) ?? '');
      const { x, y, w, h } = fr.frame;
      for (const l of [...layers].sort((a, b) => a.order(f) - b.order(f))) ctx.drawImage(l.canvas, x, y, w, h, x, y, w, h);
    });
    const key = `gscharacter${id}:${set}`;
    const tex = scene.textures.addCanvas(key, canvas)!;
    for (const fr of data.frames) tex.add(fr.filename, 0, fr.frame.x, fr.frame.y, fr.frame.w, fr.frame.h);
    scene.cache.json.add(key, { frames: data.frames, meta: { ...data.meta, image: key } });
    out.textures[set] = key; out.canvases[set] = canvas;
  }
  return out;
}

/** A sprite showing one sheet set of a composed character, with its animations (named by tag: field_walk_s, battle_attack ...) and its origin at the feet. */
export function characterSprite(scene: Phaser.Scene, composed: ComposedCharacter, set: string, x: number, y: number): Phaser.GameObjects.Sprite {
  const key = composed.textures[set]; if (!key) throw new Error(`This character has no '${set}' set. It has: ${Object.keys(composed.textures).join(', ')}`);
  const s = scene.add.sprite(x, y, key, '0'); s.setOrigin(composed.origin[0], composed.origin[1]);
  scene.anims.createFromAseprite(key, undefined, s);
  return s;
}
