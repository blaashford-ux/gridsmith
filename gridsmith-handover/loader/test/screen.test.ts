import { test } from 'node:test';
import assert from 'node:assert/strict';
import { computeScreen } from '../src/screen.ts';

// Window sizes are CSS pixels; devicePixelRatio is the Windows display scaling.
test('1920x1080 at 100% runs at exactly 4x and shows the base 480x270', () => {
  const l = computeScreen(1920, 1080, 1);
  assert.deepEqual([l.scale, l.viewW, l.viewH], [4, 480, 270]);
  assert.deepEqual([l.cssW, l.cssH], [1920, 1080]);
});

test('a 1920x950 browser window (tabs take height) runs at 3x and shows more width, capped at 640', () => {
  const l = computeScreen(1920, 950, 1);
  assert.equal(l.scale, 3);
  assert.equal(l.viewW, 640);
  assert.equal(l.viewH, Math.floor(950 / 3)); // 316: the space left shows more of the scene
  assert.ok(l.viewH <= 360);
});

test('2560x1440 runs at 5x', () => {
  const l = computeScreen(2560, 1440, 1);
  assert.equal(l.scale, 5);
  assert.deepEqual([l.viewW, l.viewH], [512, 288]);
});

test('3840x2160 runs at 8x', () => {
  const l = computeScreen(3840, 2160, 1);
  assert.deepEqual([l.scale, l.viewW, l.viewH], [8, 480, 270]);
});

test('125% display scaling is measured in physical pixels: a 1536x864 CSS window is 1920x1080 physical, so 4x', () => {
  const l = computeScreen(1536, 864, 1.25);
  assert.deepEqual([l.scale, l.viewW, l.viewH], [4, 480, 270]);
  assert.ok(Math.abs(l.cssW - 1536) < 1e-9 && Math.abs(l.cssH - 864) < 1e-9, 'CSS size maps back to whole physical pixels');
});

test('150% display scaling: a 1280x720 CSS window is 1920x1080 physical, so 4x', () => {
  const l = computeScreen(1280, 720, 1.5);
  assert.deepEqual([l.scale, l.viewW, l.viewH], [4, 480, 270]);
});

test('150% scaling on a 2560x1440 monitor with a 1707x950 CSS window: physical 2560x1425 gives 5x', () => {
  const l = computeScreen(1707, 950, 1.5);
  assert.equal(l.scale, 5); // min(floor(2560/480)=5, floor(1425/270)=5)
});

test('the canvas CSS size is always a whole number of physical pixels', () => {
  for (const [w, h, d] of [[1920, 950, 1], [1536, 864, 1.25], [1280, 720, 1.5], [1707, 950, 1.5], [1000, 600, 2]] as const) {
    const l = computeScreen(w, h, d);
    assert.equal(Number.isInteger(Math.round(l.cssW * d * 1e6) / 1e6), true);
    assert.equal(l.viewW * l.scale, Math.round(l.cssW * d));
  }
});

test('a tiny window never goes below 1x', () => {
  assert.equal(computeScreen(300, 200, 1).scale, 1);
});

test('views never exceed 640x360', () => {
  const l = computeScreen(7680, 4320, 1);
  assert.ok(l.viewW <= 640 && l.viewH <= 360);
});
