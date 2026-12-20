// Counterbalanced consumer comparison. Use the same Release configuration and
// a quiet machine. The headless terminal receives every byte, including DCSs.
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {mkdir,writeFile} from 'node:fs/promises';
import {setTimeout as delay} from 'node:timers/promises';
import path from 'node:path';
import headless from '@xterm/headless';
import {root,env,dotnet,pty} from './pty.mjs';

const files={baseline:process.env.SHOFLI_BASELINE_DLL,candidate:process.env.SHOFLI_DLL};
assert.ok(files.baseline && files.candidate,'Set SHOFLI_BASELINE_DLL and SHOFLI_DLL');
const output=path.join(root,'artifacts','shofli-comparison');
const probe=path.join(root,'tools/FrameProbe/bin/Release/net10.0/FrameProbe.dll');
const report=[];
await mkdir(output,{recursive:true});
function p95(samples) {
  const sorted=[...samples].sort((a,b)=>a-b);
  return +sorted[Math.ceil(sorted.length*.95)-1].toFixed(2);
}

async function measure(build,width,rows,fps,watch=false) {
  const term=new headless.Terminal({cols:width+1,rows,scrollback:0,allowProposedApi:true});
  const settings = watch ? ['--no-motion','--image','sixel','--cell-size','9x21'] : ['--image','blocks'];
  const proc=pty.spawn(dotnet,[files[build],'--demo','--no-history','--fps',String(fps),...settings],{
    cols:width+1,rows,cwd:root,name:'xterm-256color',env:{...env,WT_SESSION:'benchmark'},
    ...(process.platform==='win32'?{useConptyDll:true}:{})
  });
  const exit=new Promise(resolve=>proc.onExit(resolve));
  const frames=[],latencies=[];
  const screen=()=>Array.from({length:rows},(_,i)=>term.buffer.active.getLine(i)?.translateToString(true)??'').join('\n');
  let written=0,bytes=0,packets=0,left='',condition=null,done=false;
  term.onData(reply=>proc.write(reply));
  proc.onData(data=>{
    const stream=left+data;
    for(const _ of stream.matchAll(/\x1b\[\?2026l/g)) frames.push(performance.now());
    packets+=(stream.match(/\x1bP[0-9;]*q/g)??[]).length;
    left=stream.match(/\x1b(?:\[\??\d*|P[0-9;]*)?$/)?.[0]??'';
    bytes+=Buffer.byteLength(data);
    term.write(data,()=>{written+=Buffer.byteLength(data);condition?.();});
  });
  function until(predicate,label,ms=10000) {
    return new Promise((resolve,reject)=>{
      const timeout=setTimeout(()=>{condition=null;reject(Error(`${build} ${width}x${rows} timed out on ${label} (${frames.length} frames)`));},ms);
      condition=()=>{if(predicate()){clearTimeout(timeout);condition=null;resolve(performance.now());}};
      condition();
    });
  }
  const visible=(label,ms)=>until(()=>screen().includes(label),label,ms);
  function idle() {
    const run=spawnSync(dotnet,[probe,'--idle',String(proc.pid)],{encoding:'utf8',timeout:8000,env});
    assert.equal(run.status,0,run.stderr);
    return JSON.parse(run.stdout);
  }
  const result={build,width,rows,fps};
  try {
    await visible('GO WATCH IT');
    if(!watch){
      await until(()=>frames.length>=fps,'warm up');
      const first=frames.length;
      await until(()=>frames.length>=first+3*fps,'synchronized frame boundaries');
      const times=frames.slice(first);
      result.gaps=times.slice(1).map((t,i)=>t-times[i]);
      result.frameGapP95=p95(result.gaps);
      result.measuredFps=+(1000*(times.length-1)/(times.at(-1)-times[0])).toFixed(2);
      proc.write('\t\x15\x1b[200~probe-\x1b[201~');
      let expected='probe-';
      await visible(expected);
      for (const ch of 'abcdefghijklmnopqrstuvwx') {
        expected+=ch;
        const start=performance.now();
        proc.write(ch);
        latencies.push(await visible(expected)-start);
        await delay(30);
      }
      result.latencies=latencies;
      result.inputP95=p95(latencies);
      proc.write('\x1b');
    } else {
      result.watches=[];
      for(let i=0;i<3;i++) {
        const before=packets;
        proc.write(i===0?'\r':'r');
        // The previous verdict contains the same video title. Require a new
        // watching screen before allowing the next verdict to satisfy the wait.
        await until(()=>screen().includes('stop watching')&&!screen().includes('KEY MOMENTS'),'new watch');
        await visible('The Physics of Popcorn');
        await until(()=>{const text=screen();return text.includes('KEY MOMENTS')&&text.includes('THE ANSWER');},'verdict',40000);
        await delay(500);
        const start=bytes, old=packets, resources=idle();
        await delay(120);
        result.watches.push({...resources,idleBytes:bytes-start,resent:packets-old,packets});
        assert.ok(packets>before,'Expected new native Sixel frames');
        assert.equal(packets,old,'No repeated Sixel send after reaching a stable verdict');
        assert.equal(bytes,start,'No idle writes after reaching a stable verdict');
      }
      proc.write('q');
    }
    const e=await Promise.race([exit,delay(8500,null,{ref:false})]);
    assert.equal(e?.exitCode,0);
    done=true;
    await until(()=>written===bytes,'terminal drain');
    assert.equal(term.buffer.active.type,'normal');
    report.push(result);
    const {latencies:_,gaps:__,...summary}=result;
    console.log(JSON.stringify(summary));
    await writeFile(path.join(output,'performance.json'), JSON.stringify(report,null,2)+'\n');
  } finally {
    if(!done)proc.kill();
    term.dispose();
  }
}
let reverse=false;
for (const [w,h] of [[132,42],[266,69]]) for (const fps of [30,60]) {
  for (const name of reverse?['candidate','baseline']:['baseline','candidate']) await measure(name,w,h,fps);
  reverse=!reverse;
}
if (process.argv.includes('--watches')) {
  for(const name of ['baseline','candidate']) await measure(name,132,42,30,true);
}
process.exit(0);
