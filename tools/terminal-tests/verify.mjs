import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { createServer } from 'node:net';
import { gzipSync } from 'node:zlib';
import { mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import path from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { pty, root, dll, dotnet, env } from './pty.mjs';
import { chromium } from 'playwright';

const require = createRequire(import.meta.url);
const dir = path.join(root, 'artifacts/preview');
const record = process.argv.includes('--record');
await mkdir(dir, { recursive: true });
const browser = await chromium.launch({ headless: true, channel: process.env.MASRAH_BROWSER || undefined });
const page = await browser.newPage({ viewport: { width: 1800, height: 1200 } });
const xterm = require.resolve('@xterm/xterm');
const css = await readFile(path.resolve(path.dirname(xterm), '../css/xterm.css'), 'utf8');
const write = data => page.evaluate(data => new Promise(done => window.term.write(data, done)), data);
const shot = name => page.locator('.xterm-screen').screenshot({ path: path.join(dir, name + '.png') });
const text = () => page.evaluate(() => Array.from({ length: window.term.rows }, (_, i) =>
  window.term.buffer.active.getLine(window.term.buffer.active.baseY + i)?.translateToString(true) ?? '').join('\n'));
const images = () => page.evaluate(() => window.images?.storageUsage ?? 0);
let active, exit, queue, bytes, renderedBytes, packets, otherGraphics, subscription;

async function reset(cols, rows, native = false) {
  await page.evaluate(({ cols, rows, native }) => {
    window.term?.dispose();
    const term = window.term = new window.Terminal({ cols, rows, allowProposedApi: true, fontSize: 16,
      fontFamily: '"Cascadia Mono", Consolas, monospace', cursorBlink: false, scrollback: 0,
      theme: { background: '#080c18', foreground: '#edf6ff' } });
    window.images = null;
    if (native) {
      window.images = new window.ImageAddon.ImageAddon({ enableSizeReports: true, sixelSupport: true });
      term.loadAddon(window.images);
    }
    term.open(document.getElementById('terminal'));
    term.onData(data => window.reply(data));
  }, { cols, rows, native });
  await page.evaluate(() => document.fonts.ready);
}

function run(args) {
  const result = spawnSync(dotnet, [dll, ...args], { cwd: root, env, timeout: 15000, encoding: 'utf8', windowsHide: true });
  assert.equal(result.status, 0, result.stderr);
  assert.ok(!result.stdout.includes('\ufffd'), 'Invalid UTF-8 in output');
  return result.stdout;
}

async function until(predicate, description, limit = 10000) {
  const end = Date.now() + limit;
  while (Date.now() < end) {
    if (await predicate()) return;
    await delay(40);
  }
  throw Error(`Timed out: ${description} (PTY: ${bytes} bytes, xterm: ${renderedBytes} bytes)\n${await text()}`);
}
const wait = label => until(async () => (await text()).includes(label), label);

async function start(scene, native = false, external = null, extraEnv = {}) {
  await reset(120, 40, native);
  bytes = renderedBytes = packets = otherGraphics = 0;
  queue = Promise.resolve();
  const args = external ?? [dll, scene, '--duration', '35', '--fps', '20'];
  const proc = pty.spawn(dotnet, args, {
    cols: 120, rows: 40, name: 'xterm-256color', cwd: root, env: { ...env, ...extraEnv },
    ...(process.platform === 'win32' && native ? { useConptyDll: true } : {})
  });
  active = proc;
  exit = new Promise(resolve => proc.onExit(event => { active = undefined; resolve(event); }));
  // A single repaint can arrive as hundreds of small reads on macOS. Make
  // one browser trip per batch, preserving every byte and its original order.
  let pending = '', prefix = '', writing = false;
  async function drain() {
    writing = true;
    try {
      while (pending.length) {
        const batch = pending;
        pending = '';
        await write(batch);
        renderedBytes += Buffer.byteLength(batch);
      }
    } finally { writing = false; }
  }
  subscription = proc.onData(data => {
    bytes += Buffer.byteLength(data);
    const stream = prefix + data;
    packets += (stream.match(/\x1bP[0-9;]*q/g) ?? []).length;
    otherGraphics += (stream.match(/\x1b(?:_G|\]1337;)/g) ?? []).length;
    prefix = stream.match(/\x1b(?:P[0-9;]*|_|\]\d*)?$/)?.[0] ?? '';
    pending += data;
    if (!writing) queue = drain();
  });
}
async function finish(key = 'q', allowed = [0]) {
  active?.write(key);
  const event = await Promise.race([exit, delay(8500, null, { ref: false }).then(() => { throw Error('Exit timeout'); })]);
  await queue;
  assert.equal(renderedBytes, bytes, 'The entire PTY stream reached the emulator');
  assert.ok(allowed.includes(event.exitCode), `unexpected exit code ${event.exitCode}`);
  assert.equal(await page.evaluate(() => window.term.buffer.active.type), 'normal');
}

async function previews() {
  const demos = run(['--list']).trimEnd().split(/\r?\n/).map(line => line.split(/\s/)[0]);
  assert.equal(demos.length, 31);
  assert.equal(new Set(demos).size, demos.length);
  assert.equal(demos[0], 'soundings');
  for (const name of [...demos, 'source', 'sunset']) {
    const args = name === 'source' ? ['train', '--show-code'] : name === 'sunset' ? ['train', '--film'] : [name];
    const data = run([...args, '--snapshot', '--time', '0.65', '--width', '120', '--height', '40', '--color', 'truecolor']);
    await reset(120, 40);
    await write('\x1b[?25l' + data.trimEnd());
    const output = await text();
    assert.ok(output.trim().length > 30, name);
    if (name === 'source') assert.match(output, /City\.cs/);
    await shot(name);
  }
  await acrePreviews();
  console.log('PASS gallery scenes and embedded C# snapshots');
}

async function acrePreviews() {
  await reset(144, 46);
  for (const [name, t] of [['port', .65], ['gate', 5.73], ['khan', 7.1], ['lanterns', 10], ['tunnel', 13.25], ['moon', 18.7]]) {
    const data = run(['acre', '--film', '--snapshot', '--time', String(t), '--width', '144', '--height', '46', '--color', 'truecolor']);
    await write('\x1b[?25l\x1b[H' + data.trimEnd());
    assert.match(await text(), /OLD CITY \/ ISRAEL/);
    await shot('acre-' + name);
  }
}

async function prismPreviews() {
  for (const [name, t, cols, rows] of [['start', .55, 144, 46], ['compact', 6, 80, 24], ['mix', 15.25, 144, 46], ['clear', 17.84, 144, 46]]) {
    await reset(cols, rows);
    const data = run(['prism', '--film', '--snapshot', '--time', String(t), '--width', String(cols), '--height', String(rows), '--color', 'truecolor']);
    await write('\x1b[?25l\x1b[H' + data.trimEnd());
    await shot('prism-' + name);
  }
}

async function soundingsDetail() {
  await start(null, true, [dll, 'soundings', '--no-motion', '--duration', '45']);
  await wait('NATIVE HD');
  await until(async () => packets > 0 && await images() > 0 && bytes === renderedBytes, 'held native bay');
  await wait('F1 gallery');
  await shot('soundings-hd-waterline');
  const held = packets;
  await delay(300);
  assert.equal(packets, held, 'held view should reuse its bitmap');
  active.write('h');
  await wait('MANUAL CELLS');
  await shot('soundings-cells-waterline');
  for (const [key, level] of [['+', 'LOW'], ['=', 'MEDIUM'], ['+', 'HIGH'], ['-', 'MEDIUM']]) {
    const before = packets;
    active.write(key);
    await wait('MANUAL ' + level);
    await until(async () => packets > before && bytes === renderedBytes && await images() > 0, level + ' scaled artwork');
    await shot('soundings-' + level.toLowerCase() + '-waterline');
  }
  active.write('a');
  await wait('AUTO NATIVE HD');
  active.write('h');
  await wait('MANUAL CELLS');
  active.write('1nh');
  await wait('NATIVE HD');
  await until(async () => packets > held && bytes === renderedBytes, 'night flight');
  await shot('soundings-hd-night');
  active.write('g');
  await wait('FIELD GUIDE');
  active.write('g3');
  await wait('NATIVE HD');
  await until(async () => bytes === renderedBytes && await images() > 0, 'dive');
  await shot('soundings-hd-dive');
  const dive = packets;
  active.write(' ');
  await wait('LIVE');
  await until(() => packets > dive + 2, 'animated native artwork');
  active.write('-');
  await wait('MANUAL HIGH');
  active.write('a');
  await wait('AUTO ');
  active.write('----');
  await wait('MANUAL CELLS');
  await finish();
  console.log('PASS Soundings scaled images, hold, guide, live presets, auto and cell fallback');
}

async function galleryArtwork() {
  for (const [scene, label] of [['plasma', 'CHROMATIC TIDE'], ['train', 'ELLIOTT BAY'],
    ['acre', 'OLD PORT'], ['prism', 'FIRST LIGHT'], ['turntable', 'KINETIC ORRERY']]) {
    await start(null, true, [dll, scene, '--no-motion', '--detail', 'medium', '--duration', '40']);
    await wait(label);
    await until(async () => packets > 0 && await images() > 0 && bytes === renderedBytes, scene + ' native image');
    await shot('artwork-' + scene);
    if (scene === 'acre') {
      const before = packets;
      active.write('\x1bOQ'); // F2
      await wait('Acre.cs');
      await until(async () => packets > before && await images() > 0 && bytes === renderedBytes, 'native port beside source');
      await shot('artwork-acre-source');
      active.write('\x1bOQ');
      await wait(label);
    }
    const held = packets;
    active.write('\x1b[20~'); // F9
    await wait('F9 DETAIL');
    await wait('MANUAL MEDIUM');
    active.write('-');
    await wait('MANUAL LOW');
    await until(async () => packets > held && bytes === renderedBytes, scene + ' live adjustment');
    active.write('-');
    await wait('MANUAL CELLS');
    active.write('a');
    await wait('AUTO NATIVE HD');
    await until(async () => await images() > 0 && bytes === renderedBytes, scene + ' automatic hold');
    active.write('\r');
    await until(async () => !(await text()).includes('F9 DETAIL') && (await text()).includes(label), scene + ' resume controls');
    if (scene === 'prism') {
      active.write('h');
      await wait('HINT  /  Turn G5');
      active.write(' ');
      await wait('CIRCUIT ONLINE');
    }
    await finish('\x1b');
    console.log('PASS ' + scene + ' native art, visible text and F9 live controls');
  }
}

async function live() {
  await start(null, false, [dll, 'doctor', '--keyboard', '--duration', '35']);
  await wait('TERMINAL DIAGNOSTICS');
  active.write('\x1b[?0u');
  await wait('Active: True');
  active.write('\x1b[97;1:1u');
  await wait('Press: A');
  active.write('\x1b[97;1:3u');
  await wait('Release: A');
  await finish('q');
  console.log('PASS enhanced keyboard negotiation, press and release');

  await start('turntable');
  await wait('KINETIC ORRERY');
  active.write('wp');
  await wait('Orthographic');
  await wait('Wireframe');
  await finish('\x1b');
  console.log('PASS 3D viewer projection and wireframe');

  await start(null, true, [dll, '--duration', '35', '--fps', '24']);
  await wait('PUGET SOUND');
  active.write('2nr');
  await wait('RAIN');
  active.write('g');
  await wait('FIELD GUIDE');
  await until(async () => packets > 0 && await images() > 0, 'native illustration over animated water');
  await shot('field-guide');
  active.write('gc');
  await wait('Toggle Seattle rain');
  active.write('rain\r');
  await until(async () => !(await text()).includes('RAIN'), 'rain stops via command palette');
  active.write('x');
  await wait('SPOTLIGHT');
  active.write(' ');
  await until(async () => /Delta\s+0 bytes/.test(await text()), 'held Soundings emits no scene changes');
  await finish();
  console.log('PASS default Soundings, weather, field guide, commands and idle diff');
  await soundingsDetail();

  await start('acre', true);
  await wait('OLD PORT');
  active.write('2g');
  await wait('POSTCARDS FROM ACRE');
  await until(async () => packets > 0 && await images() > 0, 'native Acre postcard');
  await shot('acre-postcard');
  active.write('gc');
  await wait('Enter the Templars');
  active.write('tunnel\r');
  await wait("TEMPLARS' TUNNEL");
  active.write('pl');
  await wait('ORDERED');
  active.write('x');
  await wait('SPOTLIGHT');
  active.write(' ');
  await until(async () => /Delta\s+0 bytes/.test(await text()), 'Acre holds a static frame');
  await finish();
  console.log('PASS Acre postcards, command palette, tunnel lighting and pause');

  await start('prism');
  await wait('FIRST LIGHT');
  active.write(' ');
  await wait('CIRCUIT ONLINE');
  active.write('uh');
  await wait('HINT  /  Turn G5');
  const bench = (await text()).split('\n');
  const letters = bench.find(row => /A─+B─+C/.test(row));
  const five = bench.findIndex(row => /5│/.test(row));
  assert.ok(letters && five > 0, 'locate mirror G5 by its on-screen coordinates');
  active.write(`\x1b[<0;${letters.indexOf('G') + 1};${five + 1}M\x1b[<0;${letters.indexOf('G') + 1};${five + 1}m`);
  await wait('CIRCUIT ONLINE');
  active.write('\r');
  await wait('SWITCHBACK');
  active.write('8');
  await wait('SUPERNOVA');
  await finish();
  console.log('PASS Prism Relay rotation, undo, hint, pointer solve and progression');

  await start('workshop');
  await wait('PRISM WORKSHOP');
  active.write('th ');
  await wait('CIRCUIT ONLINE');
  active.write('tn');
  await wait('NO SOLUTION');
  active.write('u');
  await wait('PAR 1');
  await finish('\x1b');
  console.log('PASS workshop solver, edit, clear and restore');

  await start('lumina');
  await wait('ULTRAVIOLET');
  active.write('bjk');
  await wait('Burst 02 fired');
  active.write('gf');
  await wait('Both cues fired');
  await finish('\x1b');

  await start('atelier');
  await wait('FESTIVAL PASS DESIGNER');
  active.write('\x1bOS');
  await wait('STEP 2 / 3');
  active.write('\x1bOR');
  await wait('ISSUE FESTIVAL PASS');
  active.write('\t\r');
  await wait('Pass 001 issued');
  await finish('\x1b');

  await start('skyport');
  await wait('NETWORK OPS');
  active.write('\x1bOS');
  await wait('001 DISPATCHED');
  active.resize(72, 24);
  await wait('Compact desk');
  await finish('\x1b');
  console.log('PASS remapped cues, guarded ticket workflow and compact operations desk');

  await start('studio');
  await wait('MASRAH STUDIO');
  active.write('a');
  await wait('Layer added');
  active.write('k');
  await wait('Keyframe set');
  active.write('\x1b[24~');
  await wait('SPOTLIGHT / INSPECT');
  active.write('\x1b[24~');
  await until(async () => !(await text()).includes('SPOTLIGHT / INSPECT'), 'close inspector');
  await finish('\x1b');
  console.log('PASS Studio layer creation, keyframe and inspector');

  await start(null, false, [dll, 'prism', '--inline', '30', '--no-motion'], { NO_COLOR: '1' });
  await wait('FIRST LIGHT');
  assert.equal(await page.evaluate(() => window.term.buffer.active.type), 'normal');
  active.write(' ');
  await wait('CIRCUIT ONLINE');
  await finish();
  assert.match(await text(), /CIRCUIT ONLINE/);
  console.log('PASS interactive NO_COLOR and inline scrollback');

  const scratch = await mkdtemp(path.join(dir, 'capture-'));
  try {
    await start('patchwork');
    await wait('feature/preview');
    active.write('b ');
    await wait('1/18 reviewed');
    active.write('a');
    await wait('ANNOTATE');
    active.write('Check waveform timing.\r');
    await wait('NOTE   Check waveform timing.');
    active.write('ftests\r');
    await wait('AcceptsAnEmptyBuffer');
    active.write('e');
    await wait('EXPORT MARKDOWN');
    const report = path.join(scratch, 'review.md');
    active.write(`\x1b[200~${report}\x1b[201~\r`);
    await wait('Exported ');
    const notes = await readFile(report, 'utf8');
    assert.match(notes, /\[x\].*Pinned/);
    assert.match(notes, /Check waveform timing/);
    await finish();
    console.log('PASS Patchwork bookmarks, reviews, notes, file picker and Markdown export');

    await start('studio');
    await wait('MASRAH STUDIO');
    const project = path.join(scratch, 'edit.json');
    active.write('a');
    await wait('Layer added');
    active.write('\x1b[17~');
    await wait('Existing: open JSON');
    active.write(`\x1b[200~${project}\x1b[201~\r`);
    await wait('Wrote ');
    assert.equal(JSON.parse(await readFile(project, 'utf8')).Layers.length, 7);
    active.write('b');
    await wait('Layer added');
    active.write('\x1b[17~');
    await wait('Existing: open JSON');
    active.write(`\x1b[200~${project}\x1b[201~\r`);
    await wait('Project loaded.');
    assert.doesNotMatch(await text(), /Box 8/);
    await finish('\x1b');
    console.log('PASS Studio save and reload through the live file prompt');

    const trace = path.join(scratch, 'solve.masrah');
    await start(null, false, [dll, 'prism', '--record', trace, '--record-text']);
    await wait('FIRST LIGHT');
    active.write(' ');
    await wait('CIRCUIT ONLINE');
    await finish();
    assert.match(run(['prism', '--replay', trace]), /CIRCUIT ONLINE/);
    for (const extension of ['svg', 'png', 'gif', 'cast', 'html', 'ansi']) {
      const file = path.join(scratch, 'stage.' + extension);
      const sequence = ['html','gif','cast'].includes(extension) ? ['--frames', '2'] : [];
      run(['workshop', '--export', file, '--width', '80', '--height', '24', ...sequence]);
      assert.ok((await readFile(file)).length > 200, 'empty ' + extension);
    }
    console.log('PASS live recording, replay, PNG, SVG, GIF, cast, HTML and ANSI export');
  } finally { await rm(scratch, { recursive: true, force: true }); }

  await start('train');
  await wait('SEATTLE');
  await wait('NIGHT');
  active.write('x');
  await wait('SPOTLIGHT');
  await delay(900);
  await shot('xray');
  active.write(' ');
  await wait('PAUSED');
  await delay(220);
  const frozen = bytes;
  await delay(300);
  assert.equal(bytes, frozen, 'paused terminal must be idle');
  active.write('x');
  await until(async () => !(await text()).includes('SPOTLIGHT'), 'X-ray closes');
  active.write(' ');
  active.write('r');
  await wait('RAIN');
  active.write('c');
  await wait('City.cs');
  active.write('c');
  active.write(']');
  await wait('FIREFLY GARDEN');
  active.write('?');
  await wait('MASRAH / GALLERY');
  active.write('\x1b[B\r');
  await wait('CHROMATIC TIDE');
  await page.evaluate(() => window.term.resize(80, 24));
  active.resize(80, 24);
  await wait('F1 gallery');
  await finish();
  console.log('PASS live animation, X-ray, idle, browse, resize and cleanup');

  await start('widgets');
  await wait('PASSENGER NAME');
  active.write('\x1b[200~Ada\x1b[201~');
  await wait('Ada');
  const rows = (await text()).split('\n');
  const line = rows.findIndex(row => row.includes('PRINT TICKET'));
  const column = rows[line].indexOf('PRINT TICKET');
  active.write(`\x1b[<0;${column + 1};${line + 1}M\x1b[<0;${column + 1};${line + 1}m`);
  await wait('Boarding pass: Ada');
  active.write('\x1b[Z\x1b[200~ Lovelace\x1b[201~\t\r');
  await wait('Boarding pass: Ada Lovelace');
  await finish('\x1b');
  console.log('PASS bracketed paste, mouse activation, reverse keyboard focus and button');

  await start('forms');
  await wait('QUEUE SCREENING');
  active.write('\r');
  await wait('Paste a video link');
  active.write('\x10'); // Ctrl+P
  await wait('Load example');
  active.write('example\r');
  await wait('https://example.org/midnight-express');
  active.write('\t\t\r');
  await wait('After hours');
  active.write('\x1b[B\r');
  await wait('Premiere');
  active.write('\t\t \t \t\x1b[200~masktest\x1b[201~');
  await wait('Captions on');
  await wait('House lights down');
  assert.ok(!(await text()).includes('masktest'));
  active.write('\t\r');
  await wait('Queued #1  /  Premiere');
  active.write('\x12'); // Ctrl+R
  await wait('Remove all entries');
  active.write('\x1b');
  await until(async () => !(await text()).includes('Remove all entries'), 'Escape dismisses dialog');
  await finish('\x1b');
  console.log('PASS form validation, command palette, dropdown, switches, masked field and modal focus');

  const prompt = process.env.MASRAH_PROMPT_DLL || path.join(root, 'examples/Prompt/bin/Release/net10.0/Prompt.dll');
  await start(null, false, [prompt]);
  await wait('Video URL');
  active.write('\r');
  await wait('Video URL is required');
  active.write('\x1b[200~https://example.org/video\x1b[201~');
  await wait('https://example.org/video');
  await finish('\r');
  assert.match(await text(), /Queued Matinee: https:\/\/example\.org\/video/);
  await start(null, false, [prompt]);
  await wait('Video URL');
  await finish('\x1b');
  assert.match(await text(), /Cancelled/);
  console.log('PASS standalone prompt, validation, submit, cancellation and terminal restoration');

  await start('images', true);
  await wait('SIXEL');
  await until(async () => packets >= 3 && await images() > 0, 'three native images');
  await queue;
  await shot('native-images');
  const before = packets;
  active.write('t');
  await delay(800);
  assert.equal(packets, before, 'stable images must not be retransmitted');
  active.write('\x1b[C');
  await until(() => packets >= before + 3, 'image rotation');
  await finish();
  console.log('PASS native Sixel negotiation, protection and replacement');
}

async function film() {
  const train = process.argv.includes('--train');
  const acre = process.argv.includes('--acre');
  const prism = process.argv.includes('--prism');
  const folder = prism ? 'prism-film' : acre ? 'acre-film' : 'film';
  await mkdir(path.join(dir, folder), { recursive: true });
  const [cols, rows] = train ? [120, 40] : [144, 46];
  await reset(cols, rows);
  // A single continuous Stage is essential: the spotlight measures adjacent
  // frames, not a succession of first paints from separate snapshot processes.
  const frames = spawnSync(dotnet, [dll, train ? 'train' : acre ? 'acre' : prism ? 'prism' : 'soundings', '--film', '--frames', '240', '--fps', '12',
    '--width', String(cols), '--height', String(rows), '--color', 'truecolor'],
    { cwd: root, env, timeout: 60000, encoding: 'utf8', maxBuffer: 96 * 1024 * 1024 });
  assert.equal(frames.status, 0, frames.stderr);
  const stream = frames.stdout.split('\x0c');
  assert.equal(stream.length, 240);
  for (const [index, data] of stream.entries()) {
    await write('\x1b[?25l\x1b[H' + data.trimEnd());
    if (train && index === 134) assert.match(await text(), /Delta\s+0 bytes/);
    if (!train && index === 100) assert.match(await text(), acre ? /KHAN AL-UMDAN/ : prism ? /ULTRAVIOLET/ : /PUGET SOUND.*RAIN/);
    await shot(folder + '/' + String(index).padStart(3, '0'));
  }
  console.log('PASS scripted recording');
}

// Capture a real keyboard session rather than composing mock screenshots.
async function patchworkTour() {
  await mkdir(path.join(dir,'patchwork-tour'), { recursive:true });
  await start('patchwork');
  let index = 0;
  async function step(keys, visible) {
    if (keys) active.write(keys);
    await wait(visible);
    await queue;
    await shot('patchwork-tour/' + String(index++).padStart(2, '0'));
  }
  await step('', 'feature/preview');
  await step('b ', '1/18 reviewed');
  await step('a', 'ANNOTATE');
  await step('Add a silence regression test.', 'Add a silence regression test.');
  await step('\r', 'NOTE   Add a silence');
  await step('ftest', 'JUMP TO FILE');
  await step('\r', 'AcceptsAnEmptyBuffer');
  await step('1/silent', 'SEARCH HISTORY');
  await step('\r', 'src/Audio/Samples.cs');
  await step(' ', '2/18 reviewed');
  await step('\x7fp', 'PINNED');
  await step('?', 'KEYBOARD GUIDE');
  await step('\r\x7f', 'HISTORY   18');
  await finish();
  console.log('PASS Patchwork keyboard tour');
}

async function tooling() {
  const pulse = path.join(root,'examples/Pulse/bin/Release/net10.0/Pulse.dll');
  const tools = path.join(root,'tools/DevTools/bin/Release/net10.0/DevTools.dll');
  const file = path.join(root,'artifacts/pulse-test.jsonl');
  await rm(file,{force:true});
  const started = performance.now();
  await start(null,false,[pulse,'--record',file]);
  await wait('Managed memory');
  const readyMs = performance.now()-started;
  await until(async () => (await readFile(file,'utf8')).trim().split('\n').length >= 2,'second runtime sample');
  active.write('\x1bOQ');
  await wait('HOLD');
  const probe=path.join(root,'tools/FrameProbe/bin/Release/net10.0/FrameProbe.dll');
  const idleResult=spawnSync(dotnet,[probe,'--idle',String(active.pid)],{encoding:'utf8',timeout:12000,env});
  assert.equal(idleResult.status,0,idleResult.stderr);
  const idle=JSON.parse(idleResult.stdout);
  const latency = [];
  for(let i=0;i<9;i++) {
    const from=performance.now();
    const response=new Promise(resolve=>{
      const subscription=active.onData(()=>{subscription.dispose();resolve(performance.now()-from);});
    });
    active.write('\x1b[17~');
    await wait(['Time suspended','Filter samples','Managed memory'][i%3]);
    latency.push(await response);
  }
  await finish('\x1b');
  await writeFile(path.join(root,'artifacts/terminal-performance.json'),JSON.stringify({readyMs,idle,inputToFirstOutputMs:latency},null,2));
  await start(null,false,[pulse,'--replay',file]);
  await wait('recording');
  await wait('HOLD');
  await finish('\x1b');
  await start(null,false,[pulse,'--otlp',path.join(root,'examples/Pulse/sample.jsonl')]);
  await wait('GET /forecast');
  await wait('Cache warmed');
  await wait('queue.depth');
  await finish('\x1b');
  const port=await new Promise((resolve,reject)=>{
    const listener=createServer();
    listener.once('error',reject);
    listener.listen(0,'127.0.0.1',()=>{
      const port=listener.address().port;
      listener.close(()=>resolve(port));
    });
  });
  await start(null,false,[pulse,'--listen',String(port)]);
  await wait('OTLP :'+port);
  const url=`http://127.0.0.1:${port}/v1/logs`;
  assert.equal((await fetch(url,{method:'POST',body:'{}'})).status,415);
  const log=JSON.stringify({resourceLogs:[{scopeLogs:[{logRecords:[{body:{stringValue:'sent over loopback'}}]}]}]});
  assert.equal((await fetch(url,{method:'POST',headers:{'Content-Type':'application/json','Content-Encoding':'gzip'},body:gzipSync(log)})).status,200);
  await wait('sent over loopback');
  await finish('\x1b');
  const pipe='test-'+process.pid;
  await start(null,false,[dll,'station','--devtools',pipe,'--duration','45']);
  await until(()=>renderedBytes>200,'live inspection target');
  const result = spawnSync(dotnet,[tools,'--attach',pipe,'--snapshot'],{encoding:'utf8',timeout:15000,env});
  assert.equal(result.status,0,result.stderr);
  assert.match(result.stdout,/Application\s+\$app/);
  const external=spawnSync(dotnet,[pulse,'--pid',String(active.pid),'--snapshot'],{encoding:'utf8',timeout:20000,env});
  assert.equal(external.status,0,external.stderr);
  assert.ok(external.stdout.includes(`PID ${active.pid}`));
  // An idle Station can use less than one MiB. Check the measured value,
  // including fractional MiB in either decimal locale, rather than its first digit.
  const heap = external.stdout.match(/Heap MiB (\d+(?:[.,]\d+)?)(?=\s)/);
  assert.ok(heap && Number(heap[1].replace(',', '.')) > 0, external.stdout);
  await finish('\x1b');
  await start(null,false,[tools,'forms']);
  await wait('DEVTOOLS');
  active.write('\x1b[C');
  await wait('2/600');
  active.write('s');
  await wait('ASCII');
  await finish('\x1b');
  console.log('PASS Pulse runtime, EventPipe, recording, OTLP file and HTTP, DevTools live attachment, scrub and ASCII comparison');
}

// Capture the raw stream across the alternate-buffer boundary. Checking the
// fullscreen canvas alone misses color regressions in the final console report.
async function shofliScrollback(assembly) {
  const library = await mkdtemp(path.join(dir, 'summary-'));
  try {
    await writeFile(path.join(library, 'fixture.json'), JSON.stringify({
      Verdict: 'An offline verdict', Rating: 8, TlDr: 'The short version', Summary: 'The details',
      Source: {Original: 'https://example.org/video', Kind: 1}, Video: {Title: 'The fixture'},
      Moments: [{Seconds: 90, Title: 'Gauge', Caption: 'Read the dial'}]
    }));
    for (const mode of ['16', '256', 'truecolor', 'none']) {
      await start(null, true, [assembly, 'resume', 'fixture', '--demo', '--no-motion', '--image', 'blocks',
        '--color', mode === 'none' ? '16' : mode], {SHOFLI_LIBRARY: library});
      const chunks = [];
      const capture = active.onData(data => chunks.push(data));
      try {
        await wait('KEY MOMENTS');
        if (mode === 'none') {
          active.write('\x1b[15~\t\t\t');
          await wait('ASCII art');
          active.write('\x1b[B'.repeat(4) + '\x1b[C');
          await wait('none');
          active.write('\x1b[15~');
          await wait('KEY MOMENTS');
        }
        await finish();
      } finally { capture.dispose(); }
      const raw = chunks.join(''), marker = '\x1b[?1049l', boundary = raw.lastIndexOf(marker);
      assert.ok(boundary >= 0, 'alternate buffer was not restored');
      const summary = raw.slice(boundary + marker.length);
      assert.ok(summary.includes('SHOFLI') && summary.includes('Gauge'), 'missing scrollback report');
      const rgb = /\x1b\[(?:\d+;)*(?:38|48);2;/;
      const indexed = /\x1b\[(?:\d+;)*(?:38|48);5;/;
      if (mode !== 'truecolor') assert.doesNotMatch(raw, rgb);
      if (mode === '16' || mode === 'none') assert.doesNotMatch(raw, indexed);
      if (mode === 'truecolor') assert.match(summary, rgb);
      if (mode === '256') assert.match(summary, indexed);
      if (mode === '16') assert.match(summary, /\x1b\[(?:3[0-7]|9[0-7])m/);
      if (mode === 'none') assert.ok(summary.includes('[SHOFLI]'));
      console.log(`PASS Shofli scrollback ${mode}: ${summary.match(/\x1b\[(?:\d+;)*(?:38|48);2;/g)?.length ?? 0} truecolor sequences`);
    }
  } finally { await rm(library, {recursive: true, force: true}); }
}

async function shofli() {
  const assembly = process.env.SHOFLI_DLL;
  assert.ok(assembly, 'Set SHOFLI_DLL to the Masrah-based shofli.dll');
  const paste = value => active.write(`\x1b[200~${value}\x1b[201~`);
  const f5 = '\x1b[15~', down = '\x1b[B', right = '\x1b[C';
  async function settings() {
    active.write(f5);
    await wait('Source');
    active.write('\t\t\t');
    await wait('ASCII art');
  }
  async function closeSettings() {
    active.write(f5);
    await until(async () => !(await text()).includes('ASCII art'), 'close settings');
  }
  async function resize(cols, rows) {
    await page.evaluate(([cols,rows]) => window.term.resize(cols,rows),[cols,rows]);
    active.resize(cols,rows);
  }
  async function restored() {
    assert.equal(otherGraphics,0,'Shofli may only send Sixel');
    assert.equal(await page.evaluate(() => window.term.modes.mouseTrackingMode),'none');
    assert.equal(await page.evaluate(() => window.term.modes.bracketedPasteMode),false);
  }
  // No graphics reply. Even a Kitty or iTerm environment must not promote
  // Shofli's automatic mode to an unrequested transport.
  await start(null,false,[assembly,'--demo','--ascii','--no-motion','--color','truecolor'],{TERM_PROGRAM:'iTerm.app'});
  await wait('GO WATCH IT');
  active.write('\t\x15');
  paste('مرحبا 12:34 café 180°C 界 e\u0301');
  await wait('12:34');
  for (const part of ['café','180°C','界','é']) assert.ok((await text()).normalize('NFC').includes(part),part);
  assert.match((await text()).normalize('NFKC'),/[\u0600-\u06ff]/);
  active.write('\x15');
  paste('abcdef');
  await wait('abcdef');
  active.write('\x1b[1;2D'.repeat(3)+'X');
  await wait('abcXdef');
  active.write('\x01\x0b');
  paste('ב'+'ג'.repeat(120)+'ד');
  await wait('ד');
  active.write('\x01');
  await until(async()=>{const s=await text();return s.includes('ב')&&!s.includes('ד');},'logical Home');
  active.write('\x05');
  await until(async()=>{const s=await text();return !s.includes('ב')&&s.includes('ד');},'logical End');
  active.write('\x14');
  await wait('POPCORN');
  const primary=await page.evaluate(()=>{
    const t=window.term;
    for(let y=0;y<t.rows;y++){
      const line=t.buffer.active.getLine(y), at=line.translateToString().indexOf('POPCORN');
      if(at>=0) return line.getCell(at).getFgColor();
    }
  });
  assert.equal(primary,0xffd36e,'paused palette must be final on first paint');
  active.write('\x1b[17~');
  await wait('next watch');
  await until(async()=>!(await text()).includes('next watch'),'notice must expire without input',6500);
  const quiet=bytes;
  await delay(350);
  assert.equal(bytes,quiet,'idle redraw loop');
  await settings();
  await wait('Esc x');
  active.write(down.repeat(2)+right);
  await wait('Esc ×');
  await wait('rows  ·  blocks');
  for (const [cols,rows] of [[513,72],[601,72],[91,200],[32,15],[133,42]]) {
    await resize(cols,rows);
    await wait(cols===32?'Resize to 32 x 16':`${cols-1} columns x ${rows} rows`);
  }
  active.write(down.repeat(2)+'\x1b[D'.repeat(2));
  await wait('none');
  active.write(right.repeat(2));
  await wait('truecolor');
  await closeSettings();
  active.write('\r');
  await wait('stop watching');
  active.write('\x1b');
  await wait('Stopped watching');
  active.write('\r');
  await wait('stop watching');
  assert.equal(packets,0);
  await finish('\x03',[0,130]);
  await restored();
  console.log('PASS Shofli ASCII content, editing, RTL window, paused deadlines, image policy, resize and interruption');
  await start(null, true, [assembly, '--demo', '--fps', '18']);
  await wait('GO WATCH IT');
  await resize(133,42);
  await until(async () => (await text()).includes('GO WATCH IT') && bytes === renderedBytes, 'settled intake');
  await shot('shofli-intake');
  active.write('\x1b[15~');
  await wait('Source');
  active.write('\t\t\t');
  await wait('ASCII art');
  active.write('\x1b[B'.repeat(6) + '\x1b[C');
  await until(() => page.evaluate(() => window.term.modes.mouseTrackingMode === 'none'), 'disable mouse live', 5000);
  assert.ok(await page.evaluate(() => window.term.modes.bracketedPasteMode));
  active.write('\x1b[D');
  await until(() => page.evaluate(() => window.term.modes.mouseTrackingMode !== 'none'), 'restore mouse live', 5000);
  active.write('\x1b');
  await until(async () => !(await text()).includes('ASCII art'), 'close settings', 5000);
  await wait('GO WATCH IT');
  active.write('\r');
  await wait('The Physics of Popcorn');
  await until(async () => (await text()).includes('so far') && packets > 2, 'watch filmstrip', 25000);
  await shot('shofli-watching');
  await until(async () => (await text()).includes('KEY MOMENTS') && (await text()).includes('THE ANSWER'), 'verdict', 35000);
  await delay(1000);
  await shot('shofli-verdict');
  const beforeIndex=packets;
  await resize(270,70);
  await wait('JUMP TO');
  await until(async () => packets > beforeIndex + 1 && bytes === renderedBytes && await images() > 0,'native moment index');
  // Let the curtain and confetti clear before capturing the wide verdict.
  await delay(3500);
  await shot('shofli-moment-index');
  await resize(133,42);
  await until(async () => !(await text()).includes('JUMP TO') && (await text()).includes('KEY MOMENTS'), 'restored verdict');
  active.write('\x1b[C');
  await wait('Inside the hull');
  active.write('v');
  await wait('THE TRANSCRIPT');
  paste('steam');
  await wait('steam');
  active.write('\x06');
  await wait('FRAME BY FRAME');
  await until(async () => bytes === renderedBytes && await images() > 0, 'native frame viewer');
  await shot('shofli-frames');
  active.write('v');
  await wait('THE TRANSCRIPT');
  active.write('\x1b');
  await wait('KEY MOMENTS');
  active.write('d');
  await wait('Receipts.');
  active.write('\x1b');
  await wait('KEY MOMENTS');
  await settings();
  active.write(down.repeat(2)+right);
  await wait('Esc x');
  await closeSettings();
  await wait('KEY MOMENTS');
  const asciiPackets=packets;
  active.write('a');
  await wait('ASK SHOFLI');
  paste('café 180°C 界');
  await wait('café 180°C 界');
  active.write('\r');
  await wait('Demo answer');
  await shot('shofli-ask-ascii');
  assert.equal(packets,asciiPackets);
  active.write('\x1b');
  await wait('KEY MOMENTS');
  active.write('s');
  await wait('TAKE IT TO GO');
  active.write('\t');
  await wait('shofli.md');
  active.write('\x1b');
  await wait('KEY MOMENTS');
  await finish();
  await restored();
  console.log('PASS Shofli mouse reconfiguration, filmstrip, verdict, moment index, transcript, frames, evidence, Ask, export and exit');
  await shofliScrollback(assembly);
}

try {
  await page.setContent(`<style>${css} body{margin:0;background:#080c18}#terminal{display:inline-block}.xterm-viewport{overflow:hidden!important}</style><div id="terminal"></div>`);
  await page.addScriptTag({ path: xterm });
  await page.addScriptTag({ path: require.resolve('@xterm/addon-image') });
  await page.exposeFunction('reply', data => active?.write(data));
  if (process.argv.includes('--shofli')) await shofli();
  else if (process.argv.includes('--soundings')) await soundingsDetail();
  else if (process.argv.includes('--artwork')) await galleryArtwork();
  else if (process.argv.includes('--tools')) await tooling();
  else if (process.argv.includes('--patchwork-tour')) await patchworkTour();
  else if (process.argv.includes('--acre-preview')) await acrePreviews();
  else if (process.argv.includes('--prism-preview')) await prismPreviews();
  else if (record) await film();
  else if (process.argv.includes('--preview')) await previews();
  else await live();
} finally {
  subscription?.dispose();
  active?.kill();
  await queue?.catch(() => {});
  await browser.close();
}
process.exit(0);
