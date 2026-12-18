import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { mkdir, readFile } from 'node:fs/promises';
import path from 'node:path';
import { chromium } from 'playwright';
import { root } from './pty.mjs';

// Exercise the actual published static bundle with no dev-server process.
const www = process.env.MASRAH_WEB_ROOT || path.join(root, 'artifacts/webstage/wwwroot');
const server = createServer(async (req, res) => {
  try {
    const url = new URL(req.url, 'http://localhost');
    const file = path.resolve(www, url.pathname === '/' ? 'index.html' : '.' + url.pathname);
    if (!file.startsWith(www + path.sep)) throw new Error('Bad path');
    const bytes = await readFile(file);
    const types = {'.html': 'text/html', '.js': 'application/javascript', '.css':'text/css', '.wasm': 'application/wasm', '.json': 'application/json'};
    res.writeHead(200, {'Content-Type': types[path.extname(file)] ?? 'application/octet-stream'});
    res.end(bytes);
  } catch { res.writeHead(404); res.end(); }
});
const browser = await chromium.launch({ channel: process.env.MASRAH_BROWSER || undefined });
try {
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const page = await browser.newPage({viewport:{width:1280, height:970}, deviceScaleFactor:1.5});
  if (process.argv.includes('--measure')) await page.addInitScript(() => {
    const marks = window.paintTimes = [];
    let paint;
    Object.defineProperty(window, 'paintStage', {
      get: () => paint,
      set: fn => { paint = (...args) => { marks.push(performance.now()); return fn(...args); }; }
    });
  });
  const errors=[];
  page.on('pageerror', e => errors.push(e.message));
  page.on('console', c => { if (c.type() === 'error') console.error(c.text().slice(0, 500)); });
  await page.goto(`http://127.0.0.1:${server.address().port}`);
  const status = page.getByRole('status');
  await status.filter({ hasText: 'Soundings' }).waitFor({ timeout: 15000 });
  await page.locator('#art').waitFor({state:'visible'});
  await page.getByRole('button', {name:'2 Waterline'}).click();
  assert.ok(await page.locator('#art').evaluate(c => c.width > 1500 && c.height === Math.round(c.width * 9 / 16)));
  if (process.argv.includes('--measure')) {
    const report = await page.evaluate(async () => {
      const from = performance.now();
      await new Promise(resolve => {
        function collect() { if (performance.now() - from < 6200) requestAnimationFrame(collect); else resolve(); }
        requestAnimationFrame(collect);
      });
      const m = window.paintTimes.filter(t => t >= from + 1000);
      const dt = m.slice(1).map((t, i) => t - m[i]).sort((a,b)=>a-b);
      return { samples:m.length, fps: 1000 * dt.length / (m.at(-1) - m[0]), p95ms:dt[Math.floor(dt.length * .95)] };
    });
    console.log(report);
    await mkdir(path.join(root,'artifacts/preview'),{recursive:true});
    await page.screenshot({path:path.join(root,'artifacts/preview/webstage.png')});
  }
  await page.getByRole('button', {name:'Pause'}).click();
  await page.getByRole('button', {name:'Resume'}).waitFor();
  await page.selectOption('#quality','cells');
  await page.locator('#art').waitFor({state:'hidden'});
  await page.selectOption('#quality','eco');
  await page.locator('#art').waitFor({state:'visible'});
  const width=await page.locator('#art').evaluate(c=>c.width);
  await page.selectOption('#quality','fine');
  await page.waitForFunction(w=>document.getElementById('art').width>w,width);
  await page.setViewportSize({width:870,height:610});
  await page.waitForFunction(()=>{const c=document.getElementById('terminal');return Math.abs(c.width-c.clientWidth*devicePixelRatio)<2;});
  await page.getByRole('button', {name:'Resume'}).click();
  await page.selectOption('#rate','30');
  await page.locator('#game').click();
  await status.filter({ hasText: 'First light' }).waitFor();
  await page.keyboard.press('Space');
  await status.filter({ hasText: 'Circuit online' }).waitFor();
  await page.keyboard.press('Enter');
  await status.filter({ hasText: 'Switchback' }).waitFor();
  assert.ok(await page.locator('#terminal').evaluate(c => Math.abs(c.width-c.clientWidth*devicePixelRatio)<2));
  assert.deepEqual(errors, []);
  console.log('PASS WebAssembly high DPI, resize, hold, quality, switching, keyboard solve and next room');
} finally {
  await browser.close();
  server.close();
}
