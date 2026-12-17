// Run against either checkout's built Playground. Time delivery of complete
// synchronized ANSI updates to a PTY, not browser callbacks or display refresh.
import { pty, root, dll, dotnet, env } from './pty.mjs';

const program = process.env.MASRAH_PLAYGROUND_DLL || dll;
const [scene = 'plasma', fps = '60'] = process.argv.slice(2);
const proc = pty.spawn(dotnet, [program, scene, '--fps', fps, '--duration', '6', '--image', 'blocks'], {
  cwd: root, cols: 121, rows: 40, env: { ...env, TERM_PROGRAM: 'WezTerm' }, name: env.TERM,
  ...(process.platform === 'win32' ? { useConptyDll: true } : {})
});
const deadline = setTimeout(() => proc.kill(), 20000);
const ends = [];
let tail = '', open = false, started = 0, bytes = 0;
proc.onData(chunk => {
  const now = performance.now();
  bytes += Buffer.byteLength(chunk);
  const data = tail + chunk;
  for (const hit of data.matchAll(/\x1b\[\?2026([hl])/g)) {
    if (hit[1] === 'h') { open = true; started++; }
    else if (open) { ends.push(now); open = false; }
  }
  tail = data.slice(-7); // markers are eight bytes and can straddle PTY reads
});
proc.onExit(({ exitCode }) => {
  clearTimeout(deadline);
  const steady = ends.filter(t => t >= ends[0] + 1000);
  if (exitCode || started !== ends.length || steady.length < 2)
    throw Error(`Incomplete stream: exit ${exitCode}, ${started} starts, ${ends.length} complete updates`);
  const gaps = steady.slice(1).map((t, i) => t - steady[i]).sort((a, b) => a - b);
  const pct = p => +gaps[Math.ceil(gaps.length * p) - 1].toFixed(2);
  const result = { scene, target: +fps, updates: ends.length, bytes, intervals: gaps.length,
    fps: +(gaps.length * 1000 / (steady.at(-1) - steady[0])).toFixed(1),
    p50ms: pct(.5), p95ms: pct(.95), p99ms: pct(.99), gapsOver1_5Frames: gaps.filter(t => t > 1500 / fps).length };
  process.stdout.write(JSON.stringify(result) + '\n', () => process.exit(0));
});
