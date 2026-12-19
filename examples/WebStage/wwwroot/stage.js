'use strict';
const get = name => document.getElementById(name);
const canvas=get('terminal'), art=get('art'), screenBox=get('screen');
const ctx=canvas.getContext('2d');
const statusNode=document.querySelector('[role=status]');
const blocks=' ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█';
let puzzle=false, rows=36, frameCount=0, measuredAt=0, dirty=true, held=false;
function updateMeter(fps) {
  const display=art.hidden?canvas:art;
  const state=held?'Paused':fps===undefined?'Rendering':fps?`${fps} FPS`:'Idle';
  get('meter').textContent=`${display.width} × ${display.height}   /   ${state}`;
}
const cssColors=new Map();
function paintColor(data,i) {
  const value=(data[i]<<16)|(data[i+1]<<8)|data[i+2];
  if (!cssColors.has(value)) {
    if (cssColors.size>16384) cssColors.clear();
    cssColors.set(value,'#'+value.toString(16).padStart(6,'0'));
  }
  return cssColors.get(value);
}
window.paintStage=(data,title,solved,vectors,clear,paused)=>{
  const sx=canvas.width/120, sy=canvas.height/rows;
  if(clear) ctx.clearRect(0,0,canvas.width,canvas.height);
  if(art.hidden===!!vectors) art.hidden=!vectors;
  if(vectors) ocean(vectors);
  for(let i=0;i<data.length;i+=10) {
    const x=Math.round(data[i]*sx), y=Math.round(data[i+1]*sy);
    const w=Math.round((data[i]+1)*sx)-x, h=Math.round((data[i+1]+1)*sy)-y;
    const code=data[i+8]|data[i+9]<<8;
    if(code===0){ctx.clearRect(x,y,w,h);continue;}
    ctx.fillStyle=paintColor(data,i+2);ctx.fillRect(x,y,w,h);
    if(code===32) continue;
    ctx.fillStyle=paintColor(data,i+5);
    const glyph=String.fromCharCode(code), mask=blocks.indexOf(glyph);
    if(mask<0) ctx.fillText(glyph,x+Math.floor(w/2),y+Math.round(.78*h),w);
    else {
      const left=Math.ceil(w/2),top=Math.ceil(h/2);
      if(mask&1) ctx.fillRect(x,y,left,top);
      if(mask&2) ctx.fillRect(x+left,y,w-left,top);
      if(mask&4) ctx.fillRect(x,y+top,left,h-top);
      if(mask&8) ctx.fillRect(x+left,y+top,w-left,h-top);
    }
  }
  const label=title+(solved?' — Circuit online':'');
  if(statusNode.textContent!==label) statusNode.textContent=label;
  const action=paused?'Resume':'Pause';
  if(get('pause').textContent!==action) get('pause').textContent=action;
  if(clear || held!==paused){
    held=paused;
    frameCount=0;
    measuredAt=performance.now();
    updateMeter();
  }
  frameCount++;
};

window.connectStage=bridge=>{
  const reduced=matchMedia('(prefers-reduced-motion:reduce)');
  const rate=get('rate'), quality=get('quality');
  let next=0, lastDpr=0;
  const wake=()=>{dirty=true;next=0;};
  const refresh=()=>{
    const rect=screenBox.getBoundingClientRect();
    lastDpr=window.devicePixelRatio||1;
    const ratio=Math.min(lastDpr,2.5);
    const detail=quality.value==='fine'?Math.max(2,ratio):quality.value==='eco'?Math.min(1,ratio):ratio;
    canvas.width=Math.max(240,Math.round(rect.width*ratio));
    canvas.height=Math.max(rows*4,Math.round(rect.height*ratio));
    ctx.font=`${Math.round(canvas.height/rows*.83)}px ui-monospace,Consolas,monospace`;
    ctx.textAlign='center';
    art.width=Math.min(3840,Math.max(320,Math.round(rect.width*detail)));
    art.height=Math.round(art.width*9/16);
    bridge.invokeMethod('Refresh',quality.value,art.width,art.height);
    wake();
  };
  function key(code, text='',shift=false){bridge.invokeMethod('Key',code,text,shift);wake();}
  function choose(game){
    puzzle=game; rows=puzzle?40:36;
    screenBox.classList.toggle('puzzle',puzzle);
    get('bay').setAttribute('aria-pressed',String(!puzzle));
    get('game').setAttribute('aria-pressed',String(puzzle));
    quality.disabled=puzzle;
    bridge.invokeMethod('Switch',puzzle,reduced.matches);
    refresh();canvas.focus({preventScroll:true});
    get('keys').textContent=puzzle?'Click a mirror, or use arrows and Space. H hint · U undo · Enter next room.':'1–3 camera · T tour · N night · R rain · S pulse · G guide · Space hold. Click an animal or landmark.';
    const actions=puzzle?['H Hint','U Undo','R Reset','I Rules','Enter Next room']:['1 Flight','2 Waterline','3 Dive','T Tour','N Night','R Rain','S Pulse','G Guide'];
    get('actions').replaceChildren(...actions.map(action=>{
      const button=document.createElement('button');button.textContent=action;
      const name=action.split(' ')[0];
      button.onclick=()=>{key(name==='Enter'?name:(!isNaN(+name)?'Digit':'Key')+name,name.toLowerCase());canvas.focus({preventScroll:true});};
      return button;
    }));
  }
  get('bay').onclick=()=>choose(false);get('game').onclick=()=>choose(true);
  get('pause').onclick=()=>{key(puzzle?'KeyP':'Space',puzzle?'p':' ');canvas.focus({preventScroll:true});};
  get('full').onclick=async()=>{if(document.fullscreenElement) await document.exitFullscreen();else await get('player').requestFullscreen();};
  document.addEventListener('fullscreenchange',()=>get('full').textContent=document.fullscreenElement?'Exit fullscreen':'Fullscreen');
  quality.onchange=refresh; rate.onchange=wake;
  canvas.onkeydown=e=>{
    if(e.ctrlKey||e.altKey||e.metaKey||e.key==='Tab') return;
    e.preventDefault();key(e.code,e.key,e.shiftKey);
  };
  canvas.onclick=e=>{
    const r=canvas.getBoundingClientRect();
    canvas.focus({preventScroll:true});
    bridge.invokeMethod('Press',Math.floor(120*(e.clientX-r.left)/r.width),Math.floor(rows*(e.clientY-r.top)/r.height));wake();
  };
  choose(false);
  new ResizeObserver(refresh).observe(screenBox);
  function advance(now){
    if(lastDpr!==window.devicePixelRatio) refresh();
    if(dirty||now>=next-1){
      const interval=1000/Number(rate.value);
      next=(next && now-next<interval?next:now)+interval;
      dirty=false;
      bridge.invokeMethod('Tick',now);
    }
    if(now-measuredAt>=1000){
      updateMeter(Math.round(1000*frameCount/(now-measuredAt)));
      measuredAt=now;frameCount=0;
    }
    requestAnimationFrame(advance);
  }
  requestAnimationFrame(advance);
};
