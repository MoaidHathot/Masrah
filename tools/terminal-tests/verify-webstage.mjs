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
  // The guide must use the same backing-store density as the scenery, including
  // when paused. Check the actual bitmap and the hole in the terminal overlay.
  const guide = page.locator('#guide');
  const terminal = page.locator('#terminal');
  async function checkPrint(subject) {
    await page.getByRole('img', {name:subject, exact:true}).waitFor();
    await page.waitForFunction(() => {
      const art = document.getElementById('art'), print = document.getElementById('guide');
      const box = print.getBoundingClientRect(), scene = art.getBoundingClientRect();
      return Math.abs(print.width - art.width * box.width / scene.width) < 1.5
        && Math.abs(print.height - art.height * box.height / scene.height) < 1.5;
    });
    const sample = await guide.evaluate(c => {
      const data = c.getContext('2d').getImageData(0,0,c.width,c.height).data;
      const rowColors = new Set();
      let detail = 0;
      for (let y=0; y<c.height; y++) {
        rowColors.clear();
        for (let x=0; x<c.width; x+=3) rowColors.add(data[(y*c.width+x)*4]);
        detail = Math.max(detail, rowColors.size);
      }
      return { detail, width:c.width };
    });
    assert.ok(sample.detail > 3, `Missing illustration: ${subject}`);
    return sample.width;
  }
  await terminal.press('g');
  const native = await checkPrint('Orca');
  const print = await guide.boundingBox();
  const printCovered = expected => page.waitForFunction(({expected,print}) => {
    const hud = document.getElementById('terminal'), r = hud.getBoundingClientRect();
    const x = (print.x + print.width/2 - r.left)*hud.width/r.width;
    const y = (print.y + print.height/5 - r.top)*hud.height/r.height;
    return (hud.getContext('2d').getImageData(x,y,1,1).data[3] > 0) === expected;
  }, {expected,print});
  await printCovered(false);
  await terminal.press('Enter');
  await printCovered(true);
  await terminal.press('Escape');
  await printCovered(false);
  await page.selectOption('#quality','cells');
  await page.locator('#art').waitFor({state:'hidden'});
  await guide.waitFor({state:'hidden'});
  await printCovered(true);
  await page.selectOption('#quality','eco');
  await page.locator('#art').waitFor({state:'visible'});
  assert.ok(await checkPrint('Orca') < native);
  const width=await page.locator('#art').evaluate(c=>c.width);
  await page.selectOption('#quality','fine');
  await page.waitForFunction(w=>document.getElementById('art').width>w,width);
  const ultra = await checkPrint('Orca');
  assert.ok(ultra > native);
  const size = await page.locator('#art').evaluate(c => `${c.width} × ${c.height}`);
  assert.equal(await page.locator('#meter').textContent(),`${size}   /   Paused`);
  if (process.argv.includes('--measure')) await page.screenshot({path:path.join(root,'artifacts/preview/webstage-guide.png')});
  for (const name of ['Floatplane', 'Washington State Ferry', 'Mount Rainier', 'Space Needle', 'Blue floatplane']) {
    await terminal.press('ArrowDown');
    await checkPrint(name);
  }
  await page.setViewportSize({width:870,height:610});
  await page.waitForFunction(()=>{const c=document.getElementById('terminal');return Math.abs(c.width-c.clientWidth*devicePixelRatio)<2;});
  assert.ok(await checkPrint('Blue floatplane') < ultra);
  await terminal.press('g');
  await guide.waitFor({state:'hidden'});
  await page.getByRole('button', {name:'Resume'}).click();
  await terminal.press('g');
  await checkPrint('Orca');
  await page.selectOption('#rate','30');
  await page.locator('#game').click();
  await status.filter({ hasText: 'First light' }).waitFor();
  await guide.waitFor({state:'hidden'});
  await page.keyboard.press('Space');
  await status.filter({ hasText: 'Circuit online' }).waitFor();
  await page.keyboard.press('Enter');
  await status.filter({ hasText: 'Switchback' }).waitFor();
  assert.ok(await page.locator('#terminal').evaluate(c => Math.abs(c.width-c.clientWidth*devicePixelRatio)<2));
  assert.deepEqual(errors, []);
  console.log('PASS WebAssembly high DPI, six guide illustrations, popup occlusion, resize, hold, quality, switching, keyboard solve and next room');
} finally {
  await browser.close();
  server.close();
}
