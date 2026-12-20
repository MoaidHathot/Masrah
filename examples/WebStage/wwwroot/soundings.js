'use strict';
// The C# illustration is in 320 x 180 world units. Rasterize paths at the
// display's pixel density, preserving fractional positions through the last step.
const ocean = (() => {
  const art = document.getElementById('art');
  const ctx = art.getContext('2d', {alpha: false});
  const colors = new Map();
  function ink(code) {
    let value = colors.get(code);
    if (!value) { value = '#' + code.toString(16).padStart(6, '0'); colors.set(code, value); }
    return value;
  }
  const layers = [document.createElement('canvas'), document.createElement('canvas')];
  let cache, cachedWidth = 0, cachedHeight = 0;
  function gradient(c, y1, y2, ...colors) {
    const g = c.createLinearGradient(0,y1,0,y2);
    colors.forEach((color,i) => g.addColorStop(i/(colors.length-1),color));
    return g;
  }
  function glow(c, x, y, r, color, power) {
    const g = c.createRadialGradient(x,y,0,x,y,2*r);
    g.addColorStop(0,color); g.addColorStop(.5,color+'55'); g.addColorStop(1,color+'00');
    c.globalCompositeOperation='lighter'; c.globalAlpha=Math.min(power,1);
    c.fillStyle=g; c.fillRect(x-2*r,y-2*r,4*r,4*r);
    c.globalAlpha=1; c.globalCompositeOperation='source-over';
  }
  // Opcodes 0 and 1 are rectangles and lights. A positive count >= 3
  // describes a polygon. Negative values separate compositing layers.
  function paths(c, a, i) {
    while (i < a.length && a[i] >= 0) {
      const n=a[i++], color=ink(a[i++]);
      if (n === 0) {
        c.fillStyle=color; c.globalAlpha=a[i+4];
        c.fillRect(a[i],a[i+1],a[i+2],a[i+3]); c.globalAlpha=1; i+=5;
      } else if (n === 1) {
        const x=a[i++], y=a[i++], r=a[i++], alpha=a[i++];
        if (alpha >= 0) glow(c,x,y,r,color,alpha);
        else { c.fillStyle=color; c.beginPath(); c.arc(x,y,r,0,Math.PI*2); c.fill(); }
      } else {
        const edge = a[i++];
        if (edge < 180) { c.save(); c.beginPath(); c.rect(0,-180,320,edge+180); c.clip(); }
        c.fillStyle=color; c.beginPath(); c.moveTo(a[i++],a[i++]);
        for (let j=1;j<n;j++) c.lineTo(a[i++],a[i++]);
        c.fill('evenodd');
        if (edge < 180) c.restore();
      }
    }
    return i;
  }
  window.plate = {paths, gradient, glow};
  // Same path protocol as the live stage. Only invoked on a new subject,
  // placement or resolution, including when the animation clock is paused.
  window.paintGuide = (packet, title, width, height, x, y, w, h, cols, rows, subject) => {
    const card = document.getElementById('guide');
    card.hidden = !packet;
    if (!packet) return;
    card.setAttribute('aria-label', title);
    Object.assign(card.style, {
      left: `${100*x/cols}%`, top: `${100*y/rows}%`,
      width: `${100*w/cols}%`, height: `${100*h/rows}%`
    });
    card.width = width;
    card.height = height;
    const paint = card.getContext('2d', {alpha:false});
    paint.fillStyle = '#0b1021';
    paint.fillRect(0, 0, width, height);
    paint.beginPath();
    paint.roundRect(0, 0, width, height, .8 * width / w);
    paint.clip();
    paint.fillStyle = subject >= 10 ? (subject >= 13 ? gradient(paint,0,height,'#141038','#4067a5')
      : gradient(paint,0,height,'#394281','#f78c68','#ffce7e')) : gradient(paint, 0, height, '#a2ebd9', '#1886a2');
    paint.fillRect(0, 0, width, height);
    const scale = Math.min(width/320, height/180);
    paint.translate((width-320*scale)/2, (height-180*scale)/2);
    paint.scale(scale, scale);
    paths(paint, new Float32Array(packet.buffer, packet.byteOffset, packet.byteLength/4), 0);
  };
  function bake() {
    let i=0;
    for (const layer of layers) {
      layer.width=art.width; layer.height=art.height;
      const c=layer.getContext('2d');
      c.scale(layer.width/320,layer.height/180);
      i=paths(c,cache,i)+1;
    }
    cachedWidth=art.width; cachedHeight=art.height;
  }
  function water(phase,night,shore,cut) {
    if (shore < 0 || shore >= cut) return;
    ctx.fillStyle=gradient(ctx,shore,180,night?'#345287':'#44b8be',night?'#090e32':'#023347');
    ctx.fillRect(0,shore,320,180-shore);
    // Use thin, staggered strips of the just-painted skyline as reflections.
    const scale=art.height/180;
    ctx.globalAlpha=night?.62:.48;
    for(let i=0;i<Math.min(cut-shore+3,180-shore);i+=.8) {
      const drift=(Math.sin(i*3.9+phase*4)+Math.cos(i*19-phase*3))*(.75+i*.04);
      const sy = Math.max(0,Math.min(shore-1,shore-i*.95-1));
      ctx.drawImage(art,0,sy*scale,art.width,scale,-4+drift,shore+i,328,.94);
    }
    ctx.globalAlpha=1;
    ctx.fillStyle=night?'#80fff8':'#ffca75';
    for(let i=0;i<115;i++) {
      const d=(i*37.3)%79;
      ctx.globalAlpha=.25+.24*Math.sin(phase*4+i);
      ctx.fillRect(184+Math.cos(i*17)*(6+d*.25)+Math.sin(phase*3+i)*3,shore+d,1+i%9,.45);
    }
    ctx.globalAlpha=1;
  }
  function underwater(cut,phase,night) {
    ctx.save();ctx.beginPath();ctx.moveTo(0,180);
    for(let x=0;x<=320;x+=2) {
      const y=cut+1.7*Math.sin(x*.069+phase*4)+.83*Math.sin(x*.18-phase*8)+.43*Math.cos(x*.34+phase*7);
      ctx.lineTo(x,y);
    }
    ctx.lineTo(320,180);ctx.closePath();ctx.clip();
    ctx.fillStyle=gradient(ctx,cut,185,...(night?['#238eb2','#184a83','#0a183c']:['#4fcbbc','#087587','#041d3a']));
    ctx.fillRect(0,0,320,180);
    ctx.strokeStyle=night?'#a8f7ff':'#ffe8b6';ctx.lineWidth=1.7;ctx.stroke();
    const fade=gradient(ctx,cut,185,night?'#76deff54':'#c3ffe764','#81eaff00');
    ctx.fillStyle=fade;
    for(let i=0;i<28;i++) {
      const x=i*12.3-7+5*Math.cos(i+phase*2), s=(x-160)*.15-20;
      ctx.globalAlpha=.3+.22*Math.sin(i*4+phase);
      ctx.beginPath();ctx.moveTo(x,cut-4);ctx.lineTo(x+2+i%8,cut-4);ctx.lineTo(x+s+8+i%9,180);ctx.lineTo(x+s,180);ctx.fill();
    }
    ctx.globalAlpha=.26;ctx.strokeStyle='#c1fff3';ctx.lineWidth=.26;
    for(let j=0;j<5;j++) {
      ctx.beginPath();
      for(let x=0;x<=320;x+=2) ctx.lineTo(x,cut+1+j*2+1.2*Math.sin(x*.17+phase*4+j)+.9*Math.cos(x*.26-phase*3));
      ctx.stroke();
    }
    ctx.restore();
  }
  return bytes => {
    const a = new Float32Array(bytes.buffer,bytes.byteOffset,bytes.byteLength/4);
    const [shift,cut,phase,t,night,rain,px,py,age]=a;
    let i=9;
    if (a[i]===-1) {
      // Coordinates can be negative. Walk the packet layout, never scan payloads for a sentinel.
      let next=i+1;
      while(next<a.length && a[next]!==-3) {
        const n=a[next];next+=n===-2?1:n===0?7:n===1?6:3+n*2;
      }
      cache=a.slice(i+1,next); i=next+1; cachedWidth=0;
    }
    if (cachedWidth!==art.width || cachedHeight!==art.height) bake();
    ctx.setTransform(art.width/320,0,0,art.height/180,0,0);
    if (a[i]===-4) {
      ctx.fillStyle=gradient(ctx,-shift,105-shift,...(night?['#101436','#325189','#b27fa8']:['#4686a5','#ffad82','#ffdc8a']));
      ctx.fillRect(0,0,320,180);
      if (night) {
        ctx.fillStyle=gradient(ctx,0,62,'#45ffd700','#45ffd754','#98baff00');
        for (let x=0;x<320;x+=2) ctx.fillRect(x,4+8*Math.sin(phase+x*.07)+8*Math.cos(x*.04-phase)-shift,2,35);
      }
      glow(ctx,184,61-shift,31,night?'#b2ffff':'#ffdb9a',.2);
      ctx.drawImage(layers[0],0,-shift,320,180);
      i=paths(ctx,a,i+1);
      ctx.drawImage(layers[1],0,-shift,320,180);
      ctx.save();
      ctx.translate(0,Math.floor(shift+.5)-shift);
      i=paths(ctx,a,i+1);
      ctx.restore();
      const y=83-shift, slope=Math.sin(phase*3)*17;
      const beam=ctx.createLinearGradient(259,0,170,0);
      beam.addColorStop(0,'#fff8cba3');beam.addColorStop(1,'#fff2a400');
      ctx.fillStyle=beam;ctx.beginPath();ctx.moveTo(259,y);ctx.lineTo(159,y+slope-13);ctx.lineTo(159,y+slope+10);ctx.fill();
      water(phase,night,101-shift,cut);
      i=paths(ctx,a,i+1);
      if (rain) {
        ctx.beginPath(); ctx.strokeStyle='#bcdbff88'; ctx.lineWidth=.23;
        for(let j=0;j<520;j++) {
          const x=(j*71.32+t*37)%325, ry=(j*39.91+t*145)%180;
          ctx.moveTo(x,ry);ctx.lineTo(x-1.3,ry-4);
        }
        ctx.stroke();
      }
    }
    if(a[i]===-7) { underwater(cut,phase,night); paths(ctx,a,i+1); }
    if(age>=0 && age<2.5) for(let j=0;j<3;j++) {
      const p=(age-j*.23)/2;
      if(p<=0 || p>=1) continue;
      ctx.globalAlpha=1-p;ctx.strokeStyle='#9ffff3';ctx.lineWidth=.5;
      ctx.beginPath();ctx.arc(px,py,130*Math.sqrt(p),0,2*Math.PI);ctx.stroke();ctx.globalAlpha=1;
    }
  };
})();
