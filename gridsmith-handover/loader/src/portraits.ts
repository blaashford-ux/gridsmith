// Layered portraits for Phaser 4: the same character spec as the sprite, drawn as a 96x96 bust with a swappable face.
// MIT No Attribution (MIT-0): use it in any game, no credit needed.
import Phaser from 'phaser';
import type { LoadedPack } from './loader';
import { recolor, type CharacterSpec } from './characters';

interface PortraitAsset { id: string; slot: string; frame: [number, number]; origin?: [number, number]; order?: number; item?: string; expressions?: string[]; sheet?: { image: string; data: string; back?: { image: string; data: string } } }

export interface Portrait {
  /** The portrait picture. Change its frame with {@link setExpression}. */
  image: Phaser.GameObjects.Image;
  expressions: string[];
  canvas: HTMLCanvasElement;
  textureKey: string;
}

let count = 0;

/**
 * Draws a portrait for a character spec: hair behind the shoulders, the body bust, outfit, the face, hair, accessories, with the spec's swatches.
 * Every expression is composed once into one texture; swap the face with {@link setExpression} (it only changes the frame).
 * Items are matched to the sprite by id, so a random character looks the same in both.
 */
export function portraitFor(scene: Phaser.Scene, loaded: LoadedPack, spec: CharacterSpec, expression = 'neutral', x = 0, y = 0): Portrait {
  const bustId = loaded.byId.has(`portrait_body_${spec.body}`) ? spec.body : 'male';
  const body = loaded.byId.get(`portrait_body_${bustId}`) as unknown as PortraitAsset | undefined;
  const face = loaded.byId.get(`portrait_expression_${bustId}`) as unknown as PortraitAsset | undefined;
  if (!body || !face) throw new Error(`No portrait for body '${spec.body}'. Portraits exist for: ${loaded.pack.assets.filter((a) => a.id.startsWith('portrait_body_')).map((a) => a.id.slice(14)).join(', ')}`);
  const [w, h] = body.frame; const expressions = face.expressions ?? [];
  const pal = loaded.palettes;
  const sourceOf = (key: string) => scene.textures.get(key).getSourceImage() as HTMLImageElement;
  const pic = (key: string) => recolor(sourceOf(key), w, h, pal, spec);
  const bodyC = pic(`portrait|${body.id}`);
  const faceData = scene.cache.json.get(`portrait|${face.id}`) as { frames: { frame: { x: number; y: number; w: number; h: number } }[] };
  const faceSrc = recolor(sourceOf(`portrait|${face.id}`), sourceOf(`portrait|${face.id}`).width, h, pal, spec);
  type Item = { canvas: HTMLCanvasElement; order: number };
  const items: Item[] = [];
  for (const id of Object.values(spec.items)) {
    if (!id) continue;
    const a = loaded.byId.get(`portrait_${id}`) as unknown as PortraitAsset | undefined;
    if (!a) continue; // an item with no portrait art is simply not in the portrait
    if (a.sheet?.image) items.push({ canvas: pic(`portrait|${a.id}`), order: a.order ?? 20 });
    if (a.sheet?.back) items.push({ canvas: pic(`portrait|${a.id}|back`), order: -20 });
  }
  const canvas = document.createElement('canvas'); canvas.width = w * expressions.length; canvas.height = h;
  const ctx = canvas.getContext('2d', { willReadFrequently: true })!; ctx.imageSmoothingEnabled = false;
  expressions.forEach((_, i) => {
    const ox = i * w; const fr = faceData.frames[i].frame;
    const layers: { draw: () => void; order: number }[] = [
      { order: 0, draw: () => ctx.drawImage(bodyC, 0, 0, w, h, ox, 0, w, h) },
      { order: 10, draw: () => ctx.drawImage(faceSrc, fr.x, fr.y, fr.w, fr.h, ox, 0, w, h) },
      ...items.map((it) => ({ order: it.order, draw: () => ctx.drawImage(it.canvas, 0, 0, w, h, ox, 0, w, h) })),
    ];
    for (const l of layers.sort((a, b) => a.order - b.order)) l.draw();
  });
  const key = `gsportrait${++count}`;
  const tex = scene.textures.addCanvas(key, canvas)!;
  expressions.forEach((e, i) => tex.add(e, 0, i * w, 0, w, h));
  const image = scene.add.image(x, y, key, expressions.includes(expression) ? expression : expressions[0]);
  image.setOrigin(body.origin?.[0] ?? 0.5, body.origin?.[1] ?? 1);
  return { image, expressions, canvas, textureKey: key };
}

/** Swaps the face: only the frame changes, nothing is redrawn. */
export function setExpression(portrait: Portrait, expression: string): void {
  if (!portrait.expressions.includes(expression)) throw new Error(`No expression '${expression}'. Known: ${portrait.expressions.join(', ')}`);
  portrait.image.setFrame(expression);
}
