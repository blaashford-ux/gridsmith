// Gridsmith screen scaling. MIT No Attribution (MIT-0): use it in any game, no credit needed.
//
// The game draws at 480x270. The scale is the largest whole number at which that still fits the window, measured in
// PHYSICAL pixels (css size x devicePixelRatio) so Windows display scaling never blurs the art. Spare space shows more of the
// scene, up to 640x360, with plain borders beyond that.

export interface ScreenSpec {
  base: [number, number];
  max: [number, number];
}

export interface ScreenLayout {
  /** whole-number scale from game pixels to physical pixels */
  scale: number;
  /** size of the game view in game pixels */
  viewW: number;
  viewH: number;
  /** CSS size to give the canvas element */
  cssW: number;
  cssH: number;
}

export const DEFAULT_SCREEN: ScreenSpec = { base: [480, 270], max: [640, 360] };

export function computeScreen(cssWidth: number, cssHeight: number, devicePixelRatio = 1, spec: ScreenSpec = DEFAULT_SCREEN): ScreenLayout {
  const physW = Math.floor(cssWidth * devicePixelRatio);
  const physH = Math.floor(cssHeight * devicePixelRatio);
  const scale = Math.max(1, Math.min(Math.floor(physW / spec.base[0]), Math.floor(physH / spec.base[1])));
  const viewW = Math.min(spec.max[0], Math.floor(physW / scale));
  const viewH = Math.min(spec.max[1], Math.floor(physH / scale));
  return { scale, viewW, viewH, cssW: (viewW * scale) / devicePixelRatio, cssH: (viewH * scale) / devicePixelRatio };
}

/**
 * Keeps a Phaser game (or any canvas) at the right size. Call once after creating the game; it recomputes on window
 * resize and when devicePixelRatio changes (browser zoom, moving between monitors). Returns a function that stops it.
 */
export function installScreen(
  game: { scale: { resize(w: number, h: number): void }; canvas: HTMLCanvasElement },
  spec: ScreenSpec = DEFAULT_SCREEN,
  host: HTMLElement = document.body,
): () => void {
  let mq: MediaQueryList | null = null;
  const apply = () => {
    const l = computeScreen(host.clientWidth || window.innerWidth, host.clientHeight || window.innerHeight, window.devicePixelRatio || 1, spec);
    game.scale.resize(l.viewW, l.viewH);
    const c = game.canvas;
    c.style.width = `${l.cssW}px`;
    c.style.height = `${l.cssH}px`;
    c.style.position = 'absolute';
    c.style.left = `${(host.clientWidth - l.cssW) / 2}px`;
    c.style.top = `${(host.clientHeight - l.cssH) / 2}px`;
    c.style.imageRendering = 'pixelated';
  };
  const watchDpr = () => {
    mq?.removeEventListener('change', onDpr);
    mq = window.matchMedia(`(resolution: ${window.devicePixelRatio}dppx)`);
    mq.addEventListener('change', onDpr);
  };
  const onDpr = () => { apply(); watchDpr(); };
  window.addEventListener('resize', apply);
  watchDpr();
  apply();
  return () => { window.removeEventListener('resize', apply); mq?.removeEventListener('change', onDpr); };
}
