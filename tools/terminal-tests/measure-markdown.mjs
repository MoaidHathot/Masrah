// Measure actual interactive terminal streams with a fixed, local, text-only workload.
// Run with READMD_DLL and optionally READMD_BASELINE_DLL pointing at the two Release builds.
import { pty, dotnet, env, root } from './pty.mjs';
import path from 'node:path';
import { mkdir, mkdtemp, writeFile, rm } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import { createRequire } from 'node:module';
import assert from 'node:assert/strict';

const { Terminal } = createRequire(import.meta.url)('@xterm/headless');
const out = path.join(root, 'artifacts/markdown');
const varied = process.argv.includes('--varied');
const { READMD_DLL: app, READMD_BASELINE_DLL: baseline } = process.env;
assert(app, 'Set READMD_DLL');
await mkdir(out, {recursive: true});
const dir = await mkdtemp(path.join(out, 'measure-'));
const file = path.join(dir, 'read.md');
const trials = [];

async function measure(name, assembly, extra) {
  const terminal = new Terminal({ cols: 120, rows: 40, scrollback: 0, allowProposedApi: true });
  const start = performance.now();
  const proc = pty.spawn(dotnet, [assembly, file, '--offline', '--no-watch', '--width', '96', '--theme', 'dark',
    '--background', 'solid', '--graphics', 'none', ...extra], { cwd: dir, name: 'xterm-256color', cols: 120, rows: 40, env,
    ...(process.platform === 'win32' ? { useConptyDll: true } : {}) });
  const exit = new Promise(resolve => proc.onExit(resolve));
  let total = 0, notify = () => {};
  const row = i => terminal.buffer.active.getLine(i)?.translateToString(true)?.trim() ?? '';
  terminal.onData(data => proc.write(data));
  proc.onData(data => { total += Buffer.byteLength(data); terminal.write(data, () => notify()); });
  function until(condition) {
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => reject(Error(`${name}: timeout ${row(0)} / ${row(39)}`)), 8000);
      notify = () => {
        if (condition()) { clearTimeout(timer); notify = () => {}; resolve(performance.now()); }
      };
      notify();
    });
  }
  const press = async (input, condition) => {
    const before = total, then = performance.now();
    const ready = until(condition);
    proc.write(input);
    const done = await ready;
    await delay(12); // account for the tail of a PTY batch before measuring bytes
    return { ms: +(done - then).toFixed(2), bytes: total - before };
  };
  try {
    const load = (await until(() => row(0).startsWith('Item 0000'))) - start;
    await delay(120);
    const idle = total;
    await delay(130);
    const idleBytes = total - idle;
    const searches = [], scrolls = [];
    for (let i = 0; i < 12; i++) {
      searches.push(await press('/terminal', () => row(39).startsWith('/terminal') && row(39).includes('1/')));
      await press('\x1b', () => !row(39).startsWith('/terminal'));
    }
    for (let i = 1; i <= 24; i++)
      scrolls.push(await press('j', () => row(0).startsWith('Item ' + String(i).padStart(4,'0'))));
    trials.push({ name, load, idleBytes, searches, scrolls });
    proc.write('q');
    const result = await Promise.race([exit, delay(5000, null, {ref:false})]);
    assert.equal(result?.exitCode, 0);
  } finally { proc.kill(); terminal.dispose(); }
}

try {
  await writeFile(path.join(dir, '.readmd.json'), JSON.stringify({ rememberPosition: false, network: false }));
  const lines = [
    'A paragraph about interactive terminal applications and **Markdown**.',
    'In the terminal, `Esc` closes a dialog and restores focus.',
    'Try **Ctrl+P** from a terminal to browse a *local* wiki.',
    'Clear the terminal by sending fewer commands on every selection change.',
    'Follow the [documentation](https://example.org) in the terminal.',
    'A **larger viewport** gives this application more terminal cells.'
  ];
  await writeFile(file, Array.from({length: 500}, (_, i) => `Item ${String(i).padStart(4, '0')}   ${lines[varied ? i % lines.length : 0]}`).join('  \n'));
  const builds = [...(baseline ? [['baseline', baseline, []]] : []), ['classic', app, []], ['masrah', app, ['--masrah']]];
  for (const args of [...builds, ...builds.slice().reverse()]) await measure(...args);
  for (const [name] of builds) {
    const runs = trials.filter(r => r.name === name);
    const quantile = (xs,p) => xs.sort((a,b) => a-b)[Math.ceil(xs.length*p)-1];
    const result = {name, loadMs:runs.map(r=>Math.round(r.load)), idleBytes:runs.map(r=>r.idleBytes)};
    for (const k of ['searches','scrolls']) {
      const data = runs.flatMap(r => r[k].slice(2));
      result[k] = { p50ms:quantile(data.map(i=>i.ms),.5), p95ms:quantile(data.map(i=>i.ms),.95), medianBytes:quantile(data.map(i=>i.bytes),.5) };
    }
    console.log(JSON.stringify(result));
  }
  await writeFile(path.join(out,varied ? 'pty-varied.json' : 'pty.json'), JSON.stringify(trials,null,2));
} finally { await rm(dir,{recursive:true,force:true}); }
// The Windows PTY binding can outlive a confirmed child exit. All writes above are awaited.
process.exit(0);
