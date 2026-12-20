'use strict';
// Cache the C# day and night plates at the current backing resolution. The two
// moving layers use the same coordinates as the terminal's 320 × 180 artwork.
const lanterns = (() => {
  const art = document.getElementById('art'), c = art.getContext('2d');
  const {paths, gradient, glow} = window.plate;
  const tau = 2 * Math.PI, period = 2.25;
  const plates = [];
  const floats = packet => new Float32Array(packet.buffer, packet.byteOffset, packet.byteLength / 4);
  window.acrePlate = (id, packet) => { plates[id] = { commands: floats(packet).slice() }; };
  function background(id) {
    const entry = plates[id], dark = id & 1, port = id < 2;
    const layer = entry.canvas ??= document.createElement('canvas');
    if (layer.width === art.width && layer.height === art.height) return layer;
    layer.width = art.width; layer.height = art.height;
    const b = layer.getContext('2d',{alpha:false});
    b.scale(layer.width / 320, layer.height / 180);
    b.fillStyle = dark ? gradient(b,0,port?116:70,'#080e36','#254982','#9381ac')
      : gradient(b,0,port?116:70,'#41558a','#f17467','#ffd173');
    b.fillRect(0,0,320,180);
    paths(b, entry.commands, 0);
    if (port) {
      b.fillStyle = gradient(b,115,180,dark?'#174984':'#0da9b0','#10456c','#051936');
      b.fillRect(0,115,320,65);
      // Sample the real skyline into broken, reflected strips. A fixed seed keeps
      // the sea stable across quality changes and leaves only the crests moving.
      const k = layer.width/320;
      let seed = 417;
      const random = () => (seed = Math.imul(seed,1664525)+1013904223 >>> 0)/4294967296;
      for (let y=115; y<180; y+=.58) {
        const depth = (y-115)/65;
        b.globalAlpha = .5-.34*depth;
        b.drawImage(layer,0,(112-(y-115)*.9-random()*2)*k,layer.width,.8*k,(random()-.5)*11, y,320,.75);
        b.fillStyle = dark?'#c0fafd':'#ffbc57';
        for(let n=0;n<7;n++) {
          b.globalAlpha=.25+random()*.65;
          b.fillRect(84+(random()-.5)*(32+depth*35),y,2+random()*6,.2+random()*.56);
        }
      }
      b.globalAlpha=1;
    }
    return layer;
  }

  // A perspective projection of masonry courses, using the same vanishing
  // point, lamp spacing, water level and travel as AcreArt.Vault.
  function vault(phase, dusk, lamps, px, py) {
    const travel = phase / tau * 6 * period;
    c.save(); c.translate(160,96);
    c.fillStyle = gradient(c,-96,84,'#120e20','#155278','#09556a');
    c.fillRect(-160,-96,320,180);
    c.fillStyle = gradient(c,0,84,'#62dfda','#116475','#093645');
    c.fillRect(-160,0,320,84);
    const step = period/4, start = Math.floor(travel/step);
    const stone = ['#251e32','#312139','#482b35','#563236','#613938','#774437','#955236','#a6603c','#b57245','#cb824b','#e59859'];
    for(let i=0;i<18;i++) {
      const near = Math.max(.36,(start+i)*step-travel), far = (start+i+1)*step-travel;
      if (far <= near) continue;
      const r = 90/near, q = 90/far;
      const ring = (start+i)%4===0;
      const power = lamps ? 1/(1+3*(((i+start+.5)*step)%period-.8)**2) : 0;
      const opacity = Math.max(.03,1-(far-1.4)/8);
      c.globalAlpha = Math.min(1,opacity);
      for (const side of [-1,1]) {
        c.save(); c.scale(side,1);
        const layers=10;
        for(let j=0;j<layers;j++) {
          const jitter = Math.sin((start+i)*73+j*29+side);
          const tint = Math.round(1+power*(2+5*j/layers)+jitter+Number(ring));
          c.fillStyle = stone[tint];
          c.beginPath();
          c.arc(0,0,r,(-1+j/layers)*Math.PI/2,(-1+(j+1)/layers)*Math.PI/2);
          c.arc(0,0,q,(-1+(j+1)/layers)*Math.PI/2,(-1+j/layers)*Math.PI/2,true);
          c.closePath(); c.fill();
          c.strokeStyle='#171327'; c.lineWidth=Math.max(.16,q*.006); c.stroke();
        }
        for(let j=0;j<4;j++) {
          c.fillStyle=stone[1+Math.round(6*power)+(j+start+i)%2];
          c.beginPath(); c.moveTo(q,q*j*.16); c.lineTo(r,r*j*.16);
          c.lineTo(r,r*(j+1)*.16); c.lineTo(q,q*(j+1)*.16); c.closePath(); c.fill(); c.stroke();
        }
        if(ring) {
          c.beginPath(); c.arc(0,0,q,-Math.PI/2,0); c.lineTo(q,q*.64);
          c.strokeStyle='#24192b'; c.lineWidth=q*.072; c.stroke();
          c.strokeStyle=lamps?'#a85b3a':'#463343'; c.lineWidth=q*.017; c.stroke();
        }
        c.restore();
      }
    }
    c.globalAlpha=1;
    for(let i=0;i<75;i++) {
      const y=(i*23)%83, x=(i%2?1:-1)*y*(1.08+.31*Math.sin(i*19+phase*4));
      c.fillStyle=lamps?'#ffbb5377':'#53bbcc55';
      c.fillRect(x,y,Math.max(.4,y*.12),.3+y*.005);
    }
    for(let i=0;i<42;i++) {
      const z=(Math.floor(travel*10/period)+i)*period/10-travel;
      if(z<.44) continue;
      const a=90/z,b=90/(z+period/10);
      c.fillStyle=lamps ? ['#522c30','#874535','#603334','#683632'][i%4]:'#2c2135';
      c.beginPath(); c.moveTo(-a*.515,a*.64); c.lineTo(a*.515,a*.64);
      c.lineTo(b*.515,b*.64); c.lineTo(-b*.515,b*.64); c.closePath(); c.fill();
      c.lineWidth=a*.006; c.strokeStyle='#24172a'; c.stroke();
    }
    const fog=c.createRadialGradient(0,0,2,0,0,50);
    fog.addColorStop(0,dusk>.5?'#6bacd9':'#f9eaba'); fog.addColorStop(.25,'#5de2df'); fog.addColorStop(1,'#12437200');
    c.fillStyle=fog; c.fillRect(-50,-50,100,100);
    if(lamps && px>=0) glow(c,px*320-160,py*180-96,24,'#ffc66c',.55);
    c.restore();
  }
  function draw(id,a,index) {
    const phase=a[3], dark=a[4], lights=a[5];
    if(id===2) vault(phase,dark,lights,a[6],a[7]);
    else {
      if(dark<1) c.drawImage(background(2*id),0,0,320,180);
      if(dark>0){ c.globalAlpha=dark; c.drawImage(background(2*id+1),0,0,320,180); c.globalAlpha=1; }
      if(id===0 && lights) {
        c.save(); c.translate(33,53); c.rotate(.07+.16*Math.sin(phase*3));
        const beam=c.createLinearGradient(0,0,82,0);
        beam.addColorStop(0,`rgba(255,222,122,${.35+.45*dark})`); beam.addColorStop(1,'#ffc14600');
        c.fillStyle=beam; c.beginPath(); c.moveTo(0,-1); c.lineTo(82,-9); c.lineTo(82,9); c.lineTo(0,1); c.fill(); c.restore();
        for(let i=0;i<7;i++) {
          c.fillStyle='#ffae61';
          for(let j=0;j<15;j++){
            const wave=Math.sin(phase*5+i*3+j*2.65);
            c.globalAlpha=(.72-.04*j)*(.8+.2*wave); c.fillRect(115+22*i+(1.4+j*.23)*wave,117+j*1.3,3+2*wave,.62);
          }
        }
        c.globalAlpha=1;
      }
    }
    return paths(c,a,index);
  }
  return bytes=>{
    const a=floats(bytes);
    c.setTransform(art.width/320,0,0,art.height/180,0,0);
    const next=draw(a[0],a,8);
    if(a[0]===a[1]) return;
    const radius=Math.max(0,a[2]*235-7);
    c.save(); c.beginPath();
    c.moveTo(160-radius,190); c.lineTo(160-radius,123);
    c.bezierCurveTo(160-radius,123-radius*.64,160-radius*.38,123-radius*.89,160,123-radius);
    c.bezierCurveTo(160+radius*.38,123-radius*.89,160+radius,123-radius*.64,160+radius,123);
    c.lineTo(160+radius,190); c.strokeStyle='#133550'; c.lineWidth=10; c.stroke();
    c.strokeStyle='#ffd181'; c.lineWidth=4; c.stroke(); c.clip();
    draw(a[1],a,next+1); c.restore();
  };
})();
