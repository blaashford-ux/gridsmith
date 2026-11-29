// Test page: loads a published pack with the real loader. Modes: sheet (play a tag), map (build a map), background.
import Phaser from 'phaser';
import { loadPack, spriteFor, playTag, loadMap, loadBackground } from '../../src/loader.ts';
import { computeScreen } from '../../src/screen.ts';

const params = new URLSearchParams(location.search);
const mode = params.get('mode') ?? 'sheet';
const assetId = params.get('asset') ?? 'hero';
const tag = params.get('tag') ?? 'field_walk_s';
const still = params.get('still') === '1';
const withObjects = params.get('objects') !== '0';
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
      } else if (mode === 'background') {
        const b = loadBackground(this, loaded, assetId);
        window.__gs.background = { layers: b.layers.length, positions: b.positions, safe: b.safe };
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
