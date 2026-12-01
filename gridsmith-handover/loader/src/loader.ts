// Gridsmith pack loader for Phaser 4. MIT No Attribution (MIT-0): use it in any game, no credit needed.
//
// Set `render: { pixelArt: true }` in the Phaser config. Everything here is nearest-neighbour: no smoothing, no flipping,
// no relighting. Facings are baked into the sheets.
import Phaser from 'phaser';
import { queueWorld } from './world';
import { queueSounds } from './audio';
import type { Palettes } from './characters';

export interface PackFile { path: string; hash: string }
export interface PackEvent { tag: string; frame: number; name: string }
export interface PackAsset {
  id: string;
  type: string;
  files: PackFile[];
  slot?: string;
  frame?: [number, number];
  origin?: [number, number];
  events?: PackEvent[];
  [k: string]: unknown;
}
export interface Pack {
  format: string;
  project: string;
  version: number;
  tileSize: number;
  screen: { base: [number, number]; max: [number, number] };
  palettes: string;
  assets: PackAsset[];
  /** world.json: the maps and the links between them. Read it with loadWorld. */
  world?: PackFile;
  characters: { drawOrder: Record<string, string[]>; rules: Record<string, unknown> };
}

export { loadMap, loadBackground, loadWorld } from './world';
export type { LoadedMap, LoadedBackground, MapMarker, MapRect, World, WorldLink, Arrival } from './world';
export { composeCharacter, characterSprite, randomCharacter, Pcg32 } from './characters';
export type { CharacterSpec, ComposedCharacter, Palettes } from './characters';
export { portraitFor, setExpression } from './portraits';
export { playSound, loopSound, stopSound, soundInfo } from './audio';
export type { PlayOptions, SoundInfo, SoundVariant } from './audio';
export type { Portrait } from './portraits';

export interface LoadedPack { pack: Pack; baseUrl: string; byId: Map<string, PackAsset>; palettes: Palettes }

const versioned = (baseUrl: string, f: PackFile) => `${baseUrl}${f.path}?v=${f.hash.replace('sha256:', '').slice(0, 12)}`;
const pairOf = (a: PackAsset) => {
  const png = a.files.find((f) => f.path.endsWith('.png'));
  const json = a.files.find((f) => f.path.endsWith('.json'));
  return png && json ? { png, json } : null;
};

/**
 * Reads pack.json and queues every sheet (PNG + Aseprite JSON) with a `?v=<hash>` suffix so a browser never serves stale art.
 * Resolves when the loader has finished. Sheets are registered under their asset id; spriteFor() creates the animations.
 */
export async function loadPack(scene: Phaser.Scene, baseUrl: string): Promise<LoadedPack> {
  if (!baseUrl.endsWith('/')) baseUrl += '/';
  const res = await fetch(`${baseUrl}pack.json`, { cache: 'no-cache' });
  if (!res.ok) throw new Error(`Could not load ${baseUrl}pack.json (${res.status})`);
  const pack = (await res.json()) as Pack;
  if (!pack.format.startsWith('pack/1')) throw new Error(`Unsupported pack format ${pack.format}`);
  const byId = new Map<string, PackAsset>();
  const palRes = await fetch(`${baseUrl}${pack.palettes}`, { cache: 'no-cache' });
  const palettes = (palRes.ok ? await palRes.json() : { format: 'palettes/1', keys: {}, swatches: {} }) as Palettes;
  for (const a of pack.assets) {
    byId.set(a.id, a);
    if (a.type === 'portrait') {
      // portrait sheets: <id> under 'portrait|<id>' (and |back for the layer behind the shoulders)
      const sh = (a as any).sheet as { image: string; data: string; back?: { image: string; data: string } } | undefined;
      const v = (p: string) => `${baseUrl}${p}?v=${(a.files.find((f) => f.path === p)?.hash ?? '').replace('sha256:', '').slice(0, 12)}`;
      if (sh) { scene.load.aseprite(`portrait|${a.id}`, v(sh.image), v(sh.data)); if (sh.back) scene.load.aseprite(`portrait|${a.id}|back`, v(sh.back.image), v(sh.back.data)); }
      continue;
    }
    if (a.type === 'layer') {
      // layer sheets: one per body and set, registered as <id>|<body>|<set> (and |back for a back sheet); composeCharacter draws them together
      const sheets = (a as any).sheets as Record<string, Record<string, { image: string; data: string; back?: { image: string; data: string } }>> | undefined;
      for (const [body, sets] of Object.entries(sheets ?? {})) for (const [set, sh] of Object.entries(sets)) {
        const hash = (p: string) => a.files.find((f) => f.path === p)?.hash ?? '';
        const v = (p: string) => `${baseUrl}${p}?v=${hash(p).replace('sha256:', '').slice(0, 12)}`;
        scene.load.aseprite(`${a.id}|${body}|${set}`, v(sh.image), v(sh.data));
        if (sh.back) scene.load.aseprite(`${a.id}|${body}|${set}|back`, v(sh.back.image), v(sh.back.data));
      }
      continue;
    }
    const pair = pairOf(a);
    if (pair && (a.type === 'character' || a.type === 'mob' || a.type === 'image')) {
      scene.load.aseprite(a.id, versioned(baseUrl, pair.png), versioned(baseUrl, pair.json));
    }
  }
  queueWorld(scene, baseUrl, pack);
  queueSounds(scene, baseUrl, pack);
  await new Promise<void>((resolve, reject) => {
    if (scene.load.list.size === 0 && scene.load.inflight.size === 0) return resolve();
    scene.load.once('complete', () => resolve());
    scene.load.once('loaderror', (f: Phaser.Loader.File) => reject(new Error(`Failed to load ${f.url}`)));
    scene.load.start();
  });
  return { pack, baseUrl, byId, palettes };
}

/**
 * Phaser keeps animations in one global table and ignores a second animation with the same key, so two assets that both have
 * a tag called field_walk_s would end up sharing the first one's frames. Gridsmith therefore creates animations on each sprite
 * (Phaser's `target` argument), never globally.
 */
export function createAnimations(scene: Phaser.Scene, assetId: string, target: Phaser.GameObjects.Sprite): string[] {
  if (!scene.textures.exists(assetId)) throw new Error(`Asset '${assetId}' is not loaded`);
  const created = scene.anims.createFromAseprite(assetId, undefined, target) as Phaser.Animations.Animation[];
  return created.map((a) => a.key);
}

/** A sprite for a published asset: origin from the manifest (feet for characters), animations from the sheet's tags. */
export function spriteFor(scene: Phaser.Scene, loaded: LoadedPack, assetId: string, x: number, y: number): Phaser.GameObjects.Sprite {
  const a = loaded.byId.get(assetId);
  if (!a) throw new Error(`Unknown asset '${assetId}'`);
  const s = scene.add.sprite(x, y, assetId, '0');
  const o = a.origin ?? [0.5, 0.5];
  s.setOrigin(o[0], o[1]);
  createAnimations(scene, assetId, s);
  return s;
}

/** Plays a tag (such as field_walk_s) from the asset's sheet. Loops by default; pass loop=false for one-shot animations such as attacks. */
export function playTag(sprite: Phaser.GameObjects.Sprite, tag: string, loop = true): void {
  if (!sprite.anims.exists(tag)) throw new Error(`No tag '${tag}' on this sprite. Known: ${[...Object.keys((sprite.anims as any).anims?.entries ?? {})].join(', ')}`);
  sprite.play({ key: tag, repeat: loop ? -1 : 0 });
}
