import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {mkdir, writeFile} from 'node:fs/promises';
import path from 'node:path';
import headless from '@xterm/headless';
import {dotnet, root, env} from './pty.mjs';

// Offline, external consumers only. Preserve the raw streams, then compare every
// decoded cell, including backgrounds and all block characters in the photos.
const before = process.env.SHOFLI_BASELINE_DLL, after = process.env.SHOFLI_DLL;
assert.ok(before && after, 'Set SHOFLI_BASELINE_DLL and SHOFLI_DLL to the Release shofli.dll paths.');
const verdict = process.argv.includes('--verdict');
const output = path.join(root, 'artifacts', verdict ? 'shofli-verdict-comparison' : 'shofli-comparison');
const scenes = ['intake','watching','results','failed','settings','ask','transcript','frames','evidence','history','revisit'];
const modes = {truecolor:[], '16':[], '256':[], none:[], ascii:['--ascii']};
const results = [];
const decoder = new TextDecoder('utf-8', {fatal:true});
const block = /^[ \u2580-\u259f]?$/u;
const ramp = /^[ .:\-=+*#%@]?$/u;

async function read(dll, name, args, cols, rows) {
  const run = spawnSync(dotnet,[dll,...args], {cwd:root, env, windowsHide:true, timeout:20000, maxBuffer:8*1024*1024});
  assert.equal(run.status,0,run.stderr.toString());
  await writeFile(path.join(output,name),run.stdout);
  const text = decoder.decode(run.stdout);
  // Leave a row for the final LF, so the first source row is not scrolled off.
  const term = new headless.Terminal({cols,rows:rows+1,scrollback:0,allowProposedApi:true,convertEol:true});
  await new Promise(resolve=>term.write(text,resolve));
  assert.equal(term.buffer.active.cursorY,rows,name);
  return {bytes:run.stdout,term};
}
function style(cell) {
  return [cell.getFgColorMode(),cell.getFgColor(),cell.getBgColorMode(),cell.getBgColor(),cell.isBold(),cell.isItalic(),
    cell.isUnderline(),cell.isDim(),cell.isInverse(),cell.isStrikethrough()].join('/');
}

// SM-12: only the 266x69 fixture has room to grow the portrait. Keep the raw
// counts below. Independently compare the shifted content with a reference
// having the same body height, and each modal with its original fixed bounds.
const panels = {ask:[108,67], transcript:[264,67], frames:[264,67], evidence:[108,36], revisit:[76,20]};
function verifyReflow(scene, mode, before, after, shorter, uncovered) {
  const art = mode === 'ascii' ? ramp : block;
  const [w,h] = panels[scene] ?? [0,0];
  const left=Math.floor((266-w)/2), top=Math.floor((69-h)/2);
  for (let y=0;y<69;y++) for (let x=0;x<266;x++) {
    const panel=x>=left && x<left+w && y>=top && y<top+h;
    const actual=after.getLine(y).getCell(x);
    let expected=before.getLine(y).getCell(x);
    let dimmed=false;
    if (!panel && scene!=='results') {
      // The dimmed screen behind the modal must contain the same new glyphs.
      expected=uncovered.getLine(y).getCell(x);
      dimmed=true;
    } else if (!panel && x>=8 && x<258 && y>=18 && y<62) {
      expected=shorter.getLine(y-4).getCell(x);
    } else if (!panel && y>=4 && y<18 && x>=8 && x<258) {
      if (x<47 || y<6 || y>=16) {
        assert.ok(art.test(actual.getChars()), `unexpected text in portrait or padding at ${x},${y}`);
        continue;
      }
      expected=before.getLine(y-2).getCell(x-10);
    }
    const l=expected.getChars(), r=actual.getChars();
    if (art.test(l) && art.test(r)) continue;
    if (mode==='ascii' && l==='×' && r==='x' && after.getLine(y).translateToString(false,x-4,x)==='Esc ') continue;
    assert.equal(r,l,`${mode} ${scene} text at ${x},${y}`);
    if (!dimmed && mode!=='none') assert.equal(style(actual),style(expected),`${mode} ${scene} style at ${x},${y}`);
  }
}

for (const [mode,extra] of Object.entries(modes)) {
  await mkdir(path.join(output,mode),{recursive:true});
  let uncovered;
  for (const [cols,rows] of [[40,16],[80,24],[132,42],[266,69]]) for (const scene of scenes) {
    const args = ['--snapshot',scene,'--width',String(cols),'--height',String(rows),'--time','9','--color',mode==='ascii'?'truecolor':mode,...extra];
    const key=`${mode}/${cols}x${rows}-${scene}`;
    const a=await read(before,key+'-before.ansi',args,cols,rows);
    const b=await read(after,key+'-after.ansi',args,cols,rows);
    const stat={key,raw:a.bytes.equals(b.bytes),text:0,styles:0,blocks:0,blockStyles:0,close:0,examples:[]};
    if(mode==='none') {
      assert.ok(!b.bytes.includes(27) && !b.bytes.includes(13));
      assert.ok(!b.bytes.subarray(0,3).equals(Buffer.from([0xef,0xbb,0xbf])));
      assert.equal(b.bytes.filter(ch=>ch===10).length,rows);
      assert.equal(b.bytes.at(-1),10);
    }
    for(let y=0;y<rows;y++) {
      const left=a.term.buffer.active.getLine(y), right=b.term.buffer.active.getLine(y);
      for(let x=0;x<cols;x++) {
        const l=left.getCell(x), r=right.getCell(x);
        const old=l.getChars(), current=r.getChars();
        const glyphs=mode==='ascii'?ramp:block;
        const pixel=glyphs.test(old)&&glyphs.test(current);
        const close=mode==='ascii' && old==='×' && current==='x' && right.translateToString(false,x-4,x)==='Esc ';
        const glyph=old!==current || l.getWidth()!==r.getWidth(), paint=style(l)!==style(r);
        if(glyph) stat[close?'close':pixel?'blocks':'text']++;
        if(paint) stat[pixel?'blockStyles':'styles']++;
        if(!pixel && (glyph||paint) && stat.examples.length<6) stat.examples.push({x,y,old,current,paint});
      }
    }
    if (verdict && cols===266 && (scene==='results' || scene in panels)) {
      if (scene==='results') {
        const reference = args.slice();
        reference[reference.indexOf('--height')+1]='65';
        const shorter=await read(before,key+'-body-reference.ansi',reference,cols,65);
        verifyReflow(scene,mode,a.term.buffer.active,b.term.buffer.active,shorter.term.buffer.active);
        shorter.term.dispose();
        uncovered=b.term;
      } else verifyReflow(scene,mode,a.term.buffer.active,b.term.buffer.active,null,uncovered.buffer.active);
      stat.verifiedReflow=true;
    }
    results.push(stat);
    a.term.dispose();
    if(b.term!==uncovered) b.term.dispose();
  }
  uncovered?.dispose();
  const group=results.filter(r=>r.key.startsWith(mode+'/'));
  const totals=Object.fromEntries(['raw','text','styles','blocks','blockStyles','close'].map(name=>[name,group.reduce((n,r)=>n+Number(r[name]),0)]));
  console.log(mode,JSON.stringify(totals));
  await writeFile(path.join(output,'diff.json'),JSON.stringify(results,null,2)+'\n');
}
// --color none deliberately strips all SGR, including bold/dim/italic. Its
// text must still match. ASCII uses a different photo ramp and close label.
assert.ok(results.every(r=>r.verifiedReflow || (!r.text && (r.key.startsWith('none/') || !r.styles))), 'Review text/style changes in diff.json');
assert.equal(results.filter(r=>r.key.startsWith('ascii/')).reduce((n,r)=>n+r.close,0),28);
