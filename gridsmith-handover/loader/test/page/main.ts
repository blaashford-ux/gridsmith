// Test page: loads a published pack with the real loader. Modes: sheet (play a tag), map (build a map), background.
import Phaser from 'phaser';
import { loadPack, spriteFor, playTag, loadMap, loadBackground, loadWorld, randomCharacter, composeCharacter, characterSprite, portraitFor, setExpression, playSound, loopSound, stopSound, soundInfo } from '../../src/loader.ts';
import { computeScreen } from '../../src/screen.ts';

const params = new URLSearchParams(location.search);
const mode = params.get('mode') ?? 'sheet';
const assetId = params.get('asset') ?? 'hero';
const tag = params.get('tag') ?? 'field_walk_s';
const still = params.get('still') === '1';
const withObjects = params.get('objects') !== '0';
const kind = params.get('kind') ?? 'townsfolk', seedN = Number(params.get('seed') ?? 1);
const width = Number(params.get('w') ?? 480), height = Number(params.get('h') ?? 270);

declare global { interface Window { __gs: Record<string, unknown>; game: Phaser.Game } }
window.__gs = { ready: false, frames: [] as string[], errors: [] as string[] };
window.addEventListener('error', (e) => (window.__gs.errors as string[]).push(String(e.message)));

class Main extends Phaser.Scene {
  sprite?: Phaser.GameObjects.Sprite;
  async create() {
    try {
      const loaded = await loadPack(this, '/pack/');
      this.cameras.main.setBackgroundColor('#000000');
      window.__gs.assets = loaded.pack.assets.map((a) => a.id);
      if (mode === 'map') {
        const m = loadMap(this, loaded, assetId, { animate: !still, objects: withObjects });
        window.__gs.map = {
          layers: Object.keys(m.layers), objects: m.objects.length, markers: m.markers.map((k) => ({ name: k.name, type: k.type, x: k.x, y: k.y, props: k.properties })),
          collisionRects: m.collision.length, size: [m.map.width, m.map.height],
          blockedCells: (() => { let n = 0; for (let y = 0; y < m.map.height; y++) for (let x = 0; x < m.map.width; x++) if (m.blockedAt(x, y)) n++; return n; })(),
          depths: Object.fromEntries(Object.entries(m.layers).map(([k, l]) => [k, l.depth])),
        };
      } else if (mode === 'world') {
        const w = loadWorld(this, loaded); const marker = params.get('marker') ?? '';
        window.__gs.world = { maps: w.maps, entries: w.entries, links: w.links.length, exits: w.exitsOf(assetId).map((l) => l.marker), resolved: w.resolve(assetId, marker), none: w.resolve(assetId, '__nope__') };
      } else if (mode === 'background') {
        const b = loadBackground(this, loaded, assetId);
        window.__gs.background = { layers: b.layers.length, positions: b.positions, safe: b.safe };
      } else if (mode === 'sound') {
        // loads every variant, checks each decoded to the length pack.json says, then plays it (one-shot or loop)
        const info = soundInfo(loaded, assetId);
        const decoded = info.variants.map((_, i) => { const b = this.cache.audio.get(`sound|${assetId}|${i}`) as AudioBuffer | undefined; return b ? { seconds: b.duration, rate: b.sampleRate } : null; });
        let seeded = 1; const random = () => { seeded = (seeded * 1664525 + 1013904223) % 4294967296; return seeded / 4294967296; };
        const picks = new Set<number>(); for (let i = 0; i < 30; i++) { const s = playSound(this, loaded, assetId, { random }); picks.add(Number((s as any).key.split('|')[2])); s.stop(); }
        const s = info.loop ? loopSound(this, loaded, assetId) : playSound(this, loaded, assetId, { variant: 0 });
        const detunes = new Set<number>(); for (let i = 0; i < 20; i++) { const t = playSound(this, loaded, assetId, { random }); detunes.add(Math.round((t as any).detune ?? 0)); t.stop(); }
        window.__gs.sound = { info, decoded, loops: !!info.loop, playing: s.isPlaying, loopFlag: (s as any).loop === true, variantsPicked: [...picks].sort(), detunesSeen: detunes.size };
        if (info.loop) stopSound(s);
      } else if (mode === 'portrait') {
        const spec = randomCharacter(loaded, kind, seedN);
        const sprite = composeCharacter(this, loaded, spec);
        const portrait = portraitFor(this, loaded, spec, 'neutral', 240, 200);
        const data = (e: string) => { setExpression(portrait, e); const c = this.textures.getFrame(portrait.textureKey, e); return portrait.canvas.getContext('2d')!.getImageData(c.cutX, c.cutY, c.cutWidth, c.cutHeight).data; };
        const neutral = Array.from(data('neutral')); const happy = Array.from(data('happy'));
        let faceDiff = 0; for (let i = 0; i < neutral.length; i++) if (neutral[i] !== happy[i]) faceDiff++;
        const keys = new Set<number>(); for (const ks of Object.values(loaded.palettes.keys)) for (const k of ks) keys.add(parseInt(k.slice(1), 16));
        const colourSet = (px: ArrayLike<number>) => { const m = new Map<number, number>(); for (let i = 0; i < px.length; i += 4) { if (px[i + 3] === 0) continue; const c = (px[i] << 16) | (px[i + 1] << 8) | px[i + 2]; m.set(c, (m.get(c) ?? 0) + 1); } return m; };
        const pc = colourSet(portrait.canvas.getContext('2d')!.getImageData(0, 0, portrait.canvas.width, portrait.canvas.height).data);
        const sc = colourSet(sprite.canvases['field'].getContext('2d')!.getImageData(0, 0, sprite.canvases['field'].width, sprite.canvases['field'].height).data);
        let keyLeft = 0; for (const [c, n] of pc) if (keys.has(c)) keyLeft += n;
        const hits = (m: Map<number, number>, role: string) => { const name = spec.swatches[role]; return (loaded.palettes.swatches[role]?.[name] ?? []).reduce((n, h) => n + (m.get(parseInt(h.slice(1), 16)) ?? 0), 0); };
        window.__gs.portrait = {
          spec, expressions: portrait.expressions, faceDiff, keyLeft, size: [portrait.image.width, portrait.image.height], frame: portrait.image.frame.name,
          portraitHair: hits(pc, 'hair'), spriteHair: hits(sc, 'hair'), portraitSkin: hits(pc, 'skin'), spriteSkin: hits(sc, 'skin'), portraitMain: hits(pc, 'main'), spriteMain: hits(sc, 'main'),
        };
      } else if (mode === 'character') {
        const spec = randomCharacter(loaded, kind, seedN);
        const again = randomCharacter(loaded, kind, seedN);
        const composed = composeCharacter(this, loaded, spec);
        const canvas = composed.canvases['field'];
        const px = canvas.getContext('2d')!.getImageData(0, 0, canvas.width, canvas.height).data;
        const keys = new Set<number>(); for (const ks of Object.values(loaded.palettes.keys)) for (const k of ks) keys.add(parseInt(k.slice(1), 16));
        const seen = new Map<number, number>(); let keyLeft = 0;
        for (let i = 0; i < px.length; i += 4) { if (px[i + 3] === 0) continue; const c = (px[i] << 16) | (px[i + 1] << 8) | px[i + 2]; if (keys.has(c)) keyLeft++; seen.set(c, (seen.get(c) ?? 0) + 1); }
        const swatchHits: Record<string, number> = {};
        for (const [role, name] of Object.entries(spec.swatches)) { const cols = loaded.palettes.swatches[role]?.[name] ?? []; swatchHits[`${role}:${name}`] = cols.reduce((n, h) => n + (seen.get(parseInt(h.slice(1), 16)) ?? 0), 0); }
        window.__gs.character = { spec, same: JSON.stringify(spec) === JSON.stringify(again), keyLeft, swatchHits, sets: Object.keys(composed.textures), colours: seen.size };
        this.sprite = characterSprite(this, composed, 'field', 240, 200);
        playTag(this.sprite, tag);
      } else {
        this.sprite = spriteFor(this, loaded, assetId, 240, 200);
        playTag(this.sprite, tag);
      }
      window.__gs.ready = true;
    } catch (e) {
      (window.__gs.errors as string[]).push(String(e));
    }
  }
  update() {
    if (!this.sprite) return;
    const f = this.sprite.anims.currentFrame;
    const list = window.__gs.frames as string[];
    const name = f ? String(f.textureFrame) : '';
    if (name && list[list.length - 1] !== name) list.push(name);
    window.__gs.playing = this.sprite.anims.isPlaying;
    window.__gs.currentKey = this.sprite.anims.currentAnim?.key;
  }
}

const game = new Phaser.Game({
  type: Phaser.AUTO,
  width, height,
  backgroundColor: '#000000',
  render: { pixelArt: true },
  scene: Main,
});
window.game = game;
window.__gs.screen = computeScreen(innerWidth, innerHeight, devicePixelRatio);
