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
  await page.locator('#docs summary').click();
  await page.locator('#demo').selectOption('SeriesChart');
  await page.locator('#size').selectOption('72×16');
  await page.locator('#theme').selectOption('Noir');
  assert.match(await page.locator('#preview').textContent(), /Tide/);
  assert.match(await page.locator('#source').textContent(), /Themes.Noir/);
  await page.locator('#search').fill('Canvas.Text');
  assert.match(await page.locator('#results').textContent(), /Canvas.Text/);
  if (process.argv.includes('--site')) {
    const packages = (await readFile(path.join(root, 'tools/package-ids.txt'), 'utf8')).trim().split(/\r?\n/);
    await page.locator('#package option').nth(packages.length - 1).waitFor({state:'attached'});
    assert.deepEqual(await page.locator('#package option').allTextContents(), packages);
    await page.selectOption('#package', 'Masrah.State');
    assert.match(await page.locator('#install').textContent(), /dotnet add package Masrah\.State --version /);
    await page.locator('#search').fill('DataGrid');
    assert.match(await page.locator('#results').textContent(), /Masrah.Workspaces/);
    const demos=await page.locator('#demo option').allTextContents();
    for (const demo of demos) {
      await page.selectOption('#demo',demo);
      assert.ok((await page.locator('#code').inputValue()).length>20,demo);
      assert.ok((await page.locator('#preview').textContent()).trim(),demo);
    }
    const run = async code => {
      await page.locator('#code').fill(code);
      await page.locator('#runCode').click();
      await page.waitForFunction(()=>!document.getElementById('runCode').disabled,undefined,{timeout:50000});
      return page.locator('#feedback').textContent();
    };
    assert.equal(await run('f.Text(body, $"Lab {value + 7}", theme.Primary);'),'Rendered.');
    assert.match(await page.locator('#preview').textContent(), /Lab 71/);
    assert.match(await run('bad syntax !'), /CS\d+/);
    await page.locator('#resetCode').click();
  }
  await page.locator('#docs summary').click();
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
  await page.selectOption('#quality','auto');
  await page.locator('#acre').click();
  await status.filter({ hasText:'Lanterns of Acre' }).waitFor();
  async function artwork(name, puzzle=false) {
    assert.ok(await page.locator('#quality').isEnabled());
    const art=page.locator('#art');
    await art.waitFor({state:'visible'});
    await page.waitForFunction(()=>{
      const c=document.getElementById('art');
      return document.getElementById('meter').textContent.startsWith(`${c.width} × ${c.height} `) &&
        c.getContext('2d').getImageData(c.width/2,c.height/2,1,1).data[2]>0;
    });
    const detail=await art.evaluate(c=>{
      const s=c.getContext('2d').getImageData(0,0,c.width,c.height).data;
      const colors=new Set();
      for(let j=0;j<s.length;j+=68) colors.add(s[j]*65536+s[j+1]*256+s[j+2]);
      return {width:c.width,height:c.height,colors:colors.size};
    });
    assert.equal(detail.height,Math.round(detail.width*(puzzle?2/3:9/16)));
    assert.ok(detail.colors>80,`${name}: missing detail (${detail.colors} colors)`);
    assert.equal(await terminal.evaluate(c=>c.getContext('2d').getImageData(c.width*.4,c.height*.5,1,1).data[3]),0);
    if (process.argv.includes('--shots')) {
      await mkdir(path.join(root,'artifacts/preview'),{recursive:true});
      await page.locator('#screen').screenshot({path:path.join(root,`artifacts/preview/web-${name}.png`), scale:'css'});
    }
    return detail.width;
  }
  async function quality(name,puzzle) {
    await page.selectOption('#quality','eco');
    await page.waitForFunction(()=>document.getElementById('meter').textContent.includes('Paused'));
    const small=await artwork(name+'-eco',puzzle);
    await page.selectOption('#quality','native');
    await page.waitForFunction(w=>document.getElementById('art').width>w,small);
    const native=await artwork(name+'-native',puzzle);
    await page.selectOption('#quality','cells');
    await page.locator('#art').waitFor({state:'hidden'});
    await page.selectOption('#quality','fine');
    await page.locator('#art').waitFor({state:'visible'});
    assert.ok(await artwork(name,puzzle)>native);
  }
  await page.setViewportSize({width:1300,height:920});
  await page.getByRole('button', {name:'1 Port'}).click();
  await page.getByRole('button',{name:'Pause'}).click();
  await page.getByRole('button',{name:'Resume'}).waitFor();
  await quality('acre-port',false);
  await terminal.press('g');
  await checkPrint('Old Port');
  await terminal.press('g');
  await page.getByRole('button', {name:'2 Khan'}).click();
  await terminal.press('n');
  await terminal.press('g');
  await checkPrint('Khan al-Umdan');
  await terminal.press('g');
  await guide.waitFor({state:'hidden'});
  await artwork('acre-khan');
  await page.getByRole('button',{name:'3 Tunnel'}).click();
  await terminal.press('g');
  await checkPrint("Templars' Tunnel");
  await terminal.press('g');
  await guide.waitFor({state:'hidden'});
  await artwork('acre-tunnel');
  await page.selectOption('#quality','cells');
  await page.locator('#gpu').click();
  if (await page.locator('#gpu').isChecked()) {
    await page.locator('#tiles').waitFor({state:'visible'});
    await page.locator('#gpu').click();
  } else assert.ok(await page.locator('#gpu').isDisabled());
  await page.locator('#game').click();
  await status.filter({ hasText: 'First light' }).waitFor();
  await guide.waitFor({state:'hidden'});
  await page.getByRole('button',{name:'Pause'}).click();
  await page.getByRole('button',{name:'Resume'}).waitFor();
  await quality('relay',true);
  await page.setViewportSize({width:870,height:610});
  await page.waitForFunction(()=>document.getElementById('art').width<1800);
  const bounds=await terminal.boundingBox();
  await terminal.click({position:{x:bounds.width*63.5/120,y:bounds.height*28.5/40}});
  await status.filter({ hasText: 'Circuit online' }).waitFor();
  await terminal.press('u');
  await status.filter({hasText:/^First light$/}).waitFor();
  await terminal.press('Space');
  await status.filter({hasText:'Circuit online'}).waitFor();
  await page.keyboard.press('Enter');
  await status.filter({ hasText: 'Switchback' }).waitFor();
  await page.locator('#bay').click();
  await status.filter({hasText:'Soundings'}).waitFor();
  assert.ok(await page.locator('#terminal').evaluate(c => Math.abs(c.width-c.clientWidth*devicePixelRatio)<2));
  assert.deepEqual(errors, []);
  console.log('PASS WebAssembly high DPI, guides, Acre views and postcards, paused quality, resize, pointer and keyboard relay solves');
} finally {
  await browser.close();
  server.close();
}
