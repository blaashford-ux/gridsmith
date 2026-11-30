// Gridsmith sound playback for Phaser 4. MIT No Attribution (MIT-0): use it in any game, no credit needed.
//
// Every sound in pack.json has a WAV and an OGG per variant. Loops load the WAV first (exactly the right length, so a loop has no
// gap); one-shots load the OGG first (smaller). Browsers only start audio after a click or key press: start music and ambience
// from an input handler.
import Phaser from 'phaser';
import type { LoadedPack, Pack } from './loader';

export interface SoundVariant { wav: string; ogg: string; durationMs?: number }
export interface SoundInfo {
  variants: SoundVariant[];
  loop?: { mode: string; startMs: number; endMs: number } | null;
  category: 'sfx' | 'ambience' | 'ui' | 'stinger';
  volume?: number;
  pitchJitter?: number;
  /** The longest variant, in milliseconds (each variant also carries its own). */
  durationMs: number;
  sampleRate: number;
}
export interface PlayOptions {
  /** 0 to 1, multiplied by the sound's own volume. */
  volume?: number;
  /** Which variant, 0-based. Default: random. */
  variant?: number;
  /** Playback rate; 1 is normal. Pitch jitter is added on top. */
  rate?: number;
  /** Source of randomness (0 up to 1). Default Math.random; pass a seeded one for repeatable play. */
  random?: () => number;
}

const soundKey = (id: string, n: number) => `sound|${id}|${n}`;
const hashOf = (a: { files: { path: string; hash: string }[] }, p: string) => (a.files.find((f) => f.path === p)?.hash ?? '').replace('sha256:', '').slice(0, 12);

/** Queues every sound's audio files with a `?v=<hash>` suffix. Called by loadPack. */
export function queueSounds(scene: Phaser.Scene, baseUrl: string, pack: Pack): void {
  for (const a of pack.assets) {
    if (a.type !== 'sound') continue;
    const info = (a as any).sound as SoundInfo | undefined;
    if (!info) continue;
    info.variants.forEach((v, i) => {
      const url = (p: string) => `${baseUrl}${p}?v=${hashOf(a, p)}`;
      const loops = !!info.loop;
      scene.load.audio(soundKey(a.id, i), loops ? [url(v.wav), url(v.ogg)] : [url(v.ogg), url(v.wav)]);
    });
  }
}

export function soundInfo(loaded: LoadedPack, id: string): SoundInfo {
  const a = loaded.byId.get(id);
  const info = a && a.type === 'sound' ? ((a as any).sound as SoundInfo) : undefined;
  if (!info) throw new Error(`No sound '${id}' in pack.json. Sounds: ${[...loaded.byId.values()].filter((x) => x.type === 'sound').map((x) => x.id).join(', ') || '(none)'}`);
  return info;
}

function make(scene: Phaser.Scene, loaded: LoadedPack, id: string, o: PlayOptions, loop: boolean): Phaser.Sound.BaseSound {
  const info = soundInfo(loaded, id);
  const rnd = o.random ?? Math.random;
  const n = o.variant ?? Math.floor(rnd() * info.variants.length);
  if (n < 0 || n >= info.variants.length) throw new Error(`Sound '${id}' has ${info.variants.length} variant(s); variant ${n} does not exist.`);
  const jitter = info.pitchJitter ?? 0;
  const detune = jitter > 0 && !loop ? (rnd() * 2 - 1) * jitter * 100 : 0; // cents
  return scene.sound.add(soundKey(id, n), { volume: (info.volume ?? 1) * (o.volume ?? 1), rate: o.rate ?? 1, detune, loop });
}

/** Plays a one-shot: a random variant, with the sound's own volume and pitch jitter. Returns the sound; it removes itself when it ends. */
export function playSound(scene: Phaser.Scene, loaded: LoadedPack, id: string, options: PlayOptions = {}): Phaser.Sound.BaseSound {
  const s = make(scene, loaded, id, options, false);
  s.once('complete', () => s.destroy());
  s.play();
  return s;
}

/** Starts a seamless loop (a sound made as a loop or ambience). Call stopSound on the result to end it. */
export function loopSound(scene: Phaser.Scene, loaded: LoadedPack, id: string, options: PlayOptions = {}): Phaser.Sound.BaseSound {
  const info = soundInfo(loaded, id);
  if (!info.loop) throw new Error(`Sound '${id}' is not a loop. Make it with output kind loop or ambience, or use playSound.`);
  const s = make(scene, loaded, id, options, true);
  s.play();
  return s;
}

export function stopSound(sound: Phaser.Sound.BaseSound): void {
  sound.stop();
  sound.destroy();
}
