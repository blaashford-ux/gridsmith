// Loads a published pack in real Chrome with Phaser 4.
//   sheet:      node test/run-phaser.mjs --pack <folder with pack.json> --asset hero --tag field_walk_s --frames 4
//   map:        node test/run-phaser.mjs --mode map --pack <folder> --asset <mapId> --w 480 --h 272 --shot out.png [--objects 0] [--still 1]
//   world:      node test/run-phaser.mjs --mode world --pack <folder> --asset <mapId> --marker <exit marker> --expect <map/marker> [--facing right]
//   background: node test/run-phaser.mjs --mode background --pack <folder> --asset <bgId> --w 640 --h 360 --shot out.png
import { build } from 'esbuild';
import { chromium } from 'playwright-core';
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const arg = (n, d) => { const i = process.argv.indexOf('--' + n); return i >= 0 ? process.argv[i + 1] : d; };
const packDir = path.resolve(arg('pack'));
const mode = arg('mode', 'sheet'), asset = arg('asset', 'hero'), tag = arg('tag', 'field_walk_s'), want = Number(arg('frames', '4'));
const kind = arg('kind', 'townsfolk'), seed = arg('seed', '1');
const w = arg('w', '480'), h = arg('h', '270'), shot = arg('shot', ''), objects = arg('objects', '1'), still = arg('still', mode === 'sheet' ? '0' : '1');

const out = fs.mkdtempSync(path.join(os.tmpdir(), 'gs-phaser-')); // one folder per run, so runs in parallel do not overwrite each other's bundle
process.on('exit', () => { try { fs.rmSync(out, { recursive: true, force: true }); } catch { /* ignore */ } });
await build({ entryPoints: [path.join(here, 'page', 'main.ts')], bundle: true, outfile: path.join(out, 'bundle.js'), format: 'iife', platform: 'browser', target: 'es2022', logLevel: 'error' });

const mime = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.wav': 'audio/wav', '.ogg': 'audio/ogg' };
const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://x');
  let file;
  if (url.pathname === '/') file = path.join(here, 'page', 'index.html');
  else if (url.pathname === '/bundle.js') file = path.join(out, 'bundle.js');
  else if (url.pathname.startsWith('/pack/')) file = path.join(packDir, decodeURIComponent(url.pathname.slice(6)));
  if (!file || !file.startsWith(url.pathname.startsWith('/pack/') ? packDir : url.pathname === '/bundle.js' ? out : here) || !fs.existsSync(file)) { res.writeHead(404); res.end('not found'); return; }
  res.writeHead(200, { 'content-type': mime[path.extname(file)] ?? 'application/octet-stream' });
  fs.createReadStream(file).pipe(res);
});
await new Promise((r) => server.listen(0, '127.0.0.1', r));
const port = server.address().port;

const candidates = [process.env.CHROME_PATH, 'C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', 'C:/Program Files/Microsoft/Edge/Application/msedge.exe'].filter(Boolean);
const exe = candidates.find((p) => fs.existsSync(p));
if (!exe) { console.error('No Chrome or Edge found. Set CHROME_PATH.'); process.exit(2); }

const browser = await chromium.launch({ executablePath: exe, headless: true, args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required'] });
let result;
try {
  const page = await browser.newPage({ viewport: { width: 1920, height: 950 }, deviceScaleFactor: 1 });
  const logs = [];
  page.on('console', (m) => logs.push(m.type() + ': ' + m.text()));
  page.on('pageerror', (e) => logs.push('pageerror: ' + e.message));
  await page.goto(`http://127.0.0.1:${port}/?mode=${mode}&asset=${asset}&tag=${tag}&w=${w}&h=${h}&objects=${objects}&still=${still}&kind=${kind}&seed=${seed}&marker=${arg('marker', '')}`);
  await page.waitForFunction(() => window.__gs && (window.__gs.ready || window.__gs.errors.length), null, { timeout: 30000 });
  await page.waitForTimeout(mode === 'sheet' || mode === 'character' ? 2200 : 800); // a tag must be seen to loop, even on a busy machine
  const gs = await page.evaluate(() => JSON.parse(JSON.stringify(window.__gs)));
  if (shot) await page.locator('canvas').first().screenshot({ path: shot });
  result = { gs, logs };
} finally { await browser.close(); server.close(); }

if (mode === 'world') {
  const wd = result.gs.world; const expect = arg('expect', '');
  const got = wd?.resolved ? `${wd.resolved.map}/${wd.resolved.marker}` : '';
  const ok = result.gs.ready && !result.gs.errors.length && wd && wd.none === null && wd.maps.length > 0 && got === expect && (!arg('facing') || wd.resolved.facing === arg('facing'));
  console.log(JSON.stringify({ ok, world: wd, expected: expect, got, errors: result.gs.errors }));
  process.exit(ok ? 0 : 1);
}
if (mode === 'sound') {
  const sd = result.gs.sound; const dec = sd?.decoded ?? [];
  const lengthOk = sd && dec.length === sd.info.variants.length && dec.every((d, i) => d && Math.abs(d.seconds * 1000 - (sd.info.variants[i].durationMs ?? sd.info.durationMs)) < 60);
  const ok = result.gs.ready && !result.gs.errors.length && sd && lengthOk && sd.playing && (!sd.loops || sd.loopFlag);
  console.log(JSON.stringify({ ok, sound: sd, errors: result.gs.errors }));
  process.exit(ok ? 0 : 1);
}
if (mode === 'portrait') {
  const pt = result.gs.portrait; const ok = result.gs.ready && !result.gs.errors.length && pt && pt.keyLeft === 0 && pt.faceDiff > 0 && pt.expressions.length === 6;
  console.log(JSON.stringify({ ok, portrait: pt, errors: result.gs.errors }));
  process.exit(ok ? 0 : 1);
}
if (mode === 'sheet' || mode === 'character') {
  const distinct = new Set(result.gs.frames);
  const ch = result.gs.character; const charOk = mode !== 'character' || (ch && ch.same && ch.keyLeft === 0);
  const ok = result.gs.ready && !result.gs.errors.length && result.gs.playing && result.gs.currentKey === tag && distinct.size >= want && charOk;
  console.log(JSON.stringify({ ok, character: ch, ready: result.gs.ready, errors: result.gs.errors, playing: result.gs.playing, currentKey: result.gs.currentKey, framesSeen: result.gs.frames.slice(0, 40), distinct: distinct.size, assets: result.gs.assets }));
  process.exit(ok ? 0 : 1);
}
const ok = result.gs.ready && !result.gs.errors.length;
console.log(JSON.stringify({ ok, errors: result.gs.errors, map: result.gs.map, background: result.gs.background, assets: result.gs.assets, logs: result.logs.filter((l) => !l.startsWith('log')).slice(0, 8) }));
process.exit(ok ? 0 : 1);
