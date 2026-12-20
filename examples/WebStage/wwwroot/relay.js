'use strict';
// Optical bench: the authoritative board and beam routes come from RelayBoard.
// Bake static glass and brass at the display's pixel density. Only packets, a
// turning rotor, the selection and sparks need to move between board changes.
const relay = (() => {
  const art=document.getElementById('art'), c=art.getContext('2d');
  const cache=document.createElement('canvas'), b=cache.getContext('2d',{alpha:false});
  const light=['','#ff395e','#35ff98','#ffdb47','#459bff','#ff65de','#40fff5','#fffde9'];
  const mark=' RGYBMCW';
  const directions=[[1,0],[0,1],[-1,0],[0,-1]];
  const header=14, stride=15;
  let last;
  function rect(p,x,y,w,h,r,fill,line,weight=1) {
    p.beginPath(); p.roundRect(x,y,w,h,r); p.fillStyle=fill; p.fill();
    if(line) {p.strokeStyle=line;p.lineWidth=weight;p.stroke();}
  }
  function disc(p,x,y,r,fill,line,weight=1){
    p.beginPath(); p.arc(x,y,r,0,Math.PI*2); p.fillStyle=fill;p.fill();
    if(line){p.strokeStyle=line;p.lineWidth=weight;p.stroke();}
  }
  function tile(p,a,i,rotation){
    const base=header+i*stride, shape=String.fromCharCode(a[base]);
    p.save(); p.translate((i%a[4]+.5)*100,(Math.floor(i/a[4])+.5)*100);
    p.fillStyle='#060c1b';p.fillRect(-50,-50,100,100);
    const material=p.createLinearGradient(-35,-50,24,50);
    material.addColorStop(0,'#192e49'); material.addColorStop(.6,'#10203a'); material.addColorStop(1,'#0d182a');
    rect(p,-47,-47,94,94,10,material,'#284260',1.2);
    for(const x of [-38,38]) for(const y of [-38,38]) disc(p,x,y,1.6,'#405879');
    disc(p,0,0,2.5,'#263e58');
    for(let d=0;d<4;d++) {
      const color=light[a[base+3+d*3]];
      if(!color) continue;
      p.save(); p.rotate(d*Math.PI/2);
      const beam=p.createLinearGradient(0,-23,0,23);
      for(const [at,alpha] of [[0,'00'],[.38,'78'],[.45,'ff'],[.55,'ff'],[.62,'78'],[1,'00']]) beam.addColorStop(at,color+alpha);
      p.fillStyle=beam;p.fillRect(0,-23,51,46);p.fillStyle='#ffffffcf';p.fillRect(0,-1.1,51,2.2);
      p.restore();
    }
    if(shape==='#') {
      rect(p,-35,-35,70,70,6,'#142137','#56708c',4);
      for(let j=-2;j<=2;j++) {
        p.beginPath();p.moveTo(-27+Math.max(0,j*11),27+Math.min(0,j*11));p.lineTo(27+Math.min(0,j*11),-27+Math.max(0,j*11));
        p.strokeStyle='#425976';p.lineWidth=4;p.stroke();
      }
    } else if('/\\SZ'.includes(shape)) {
      const split=shape==='S'||shape==='Z', rim=split?'#d892ff':'#70deff';
      disc(p,0,0,39,'#17264433',rim+'70',2);
      for(let j=0;j<8;j++) { p.rotate(Math.PI/4); rect(p,-1,35,2,5,1,rim+'aa'); }
      p.rotate((shape==='/'||shape==='S'?-Math.PI/4:Math.PI/4)+rotation);
      for(const y of split?[-9,9]:[0]) {
        const glass=p.createLinearGradient(0,y-6,0,y+7);
        glass.addColorStop(0,rim);glass.addColorStop(.4,'#ffffff');glass.addColorStop(.6,rim);glass.addColorStop(1,'#25588e');
        rect(p,-42,y-6,84,12,3,glass,'#0e1b36',1);
        for(const x of [-41,41]) rect(p,x-3.5,y-8,7,16,2,'#273854',rim,1.5);
      }
    } else if(shape==='+') {
      p.rotate(Math.PI/4);
      rect(p,-28,-28,56,56,3,'#fff');
      for(const color of ['#ff4375','#3dffae','#47afff','#646eff']) {
        p.beginPath();p.moveTo(-24,-24);p.lineTo(24,-24);p.lineTo(0,0);p.fillStyle=color;p.fill();p.rotate(Math.PI/2);
      }
      disc(p,0,0,13,'#07182c');p.fillStyle='white';p.fillRect(-9,-2,18,4);p.fillRect(-2,-9,4,18);
    } else if(a[base+1]>0||'RGB'.includes(shape)) {
      const source='RGB'.includes(shape), channel=source?a[base+4]:a[base+1];
      const powered=source||a[base+2]===channel, color=light[channel];
      if(powered) window.plate.glow(p,0,0,26,color,.7);
      if(source) {
        rect(p,-35,-35,70,70,15,'#0b1a32',color,5);rect(p,-26,-26,52,52,10,color);
        p.fillStyle='white'; p.beginPath(); p.moveTo(31,-13);p.lineTo(46,0);p.lineTo(31,13);p.fill();
      } else {
        disc(p,0,0,35,'#081326',color,5);disc(p,0,0,26,powered?color:color+'24',color+'77');
        if(powered){disc(p,21,-24,11,'#ffffff');p.font='bold 15px system-ui';p.fillStyle='#102039';p.textAlign='center';p.fillText('✓',21,-19);}
      }
      p.fillStyle=powered?'#081424':color; p.font='800 29px system-ui'; p.textAlign='center'; p.fillText(mark[channel],0,10);
    }
    p.restore();
  }
  function burst(index,t,color,cols,range){
    if(t>=1) return;
    const x=(index%cols+.5)*100,y=(Math.floor(index/cols)+.5)*100;
    for(let n=0;n<32;n++) {
      const angle=n*2.4+index,d=range*(2*t-t*t)*(.54+n*17%25*.021);
      window.plate.glow(c,x+d*Math.cos(angle),y+d*Math.sin(angle),4,color,1-t);
    }
  }
  return packet=>{
    const a=new Float32Array(packet.buffer,packet.byteOffset,packet.byteLength/4);
    const [x,y,w,h,cols,rows,time,turn,since,selected,hover,solved,rules,hint]=a;
    const sx=art.width/120, sy=art.height/40;
    c.setTransform(1,0,0,1,0,0);c.fillStyle='#0b1123';c.fillRect(0,0,art.width,art.height);
    c.save();c.scale(sx,sy);
    const title=c.createLinearGradient(x,0,x+47,0);
    title.addColorStop(0,'#7dffec');title.addColorStop(.45,'#6ddaff');title.addColorStop(1,'#d886ff');
    c.fillStyle=title;c.font='900 2.75px system-ui';c.scale(1.8,1);c.fillText('PRISM  RELAY',(x-1)/1.8,3.52);
    c.restore();
    const width=Math.round(w*sx), height=Math.round(h*sy);
    if(!last || cache.width!==width || cache.height!==height || a.subarray(header).some((v,i)=>v!==last[header+i])) {
      cache.width=width;cache.height=height;b.setTransform(width/(cols*100),0,0,height/(rows*100),0,0);
      for(let i=0;i<cols*rows;i++) tile(b,a,i,0);
      last=a.slice();
    }
    c.drawImage(cache,Math.round(x*sx),Math.round(y*sy));
    c.save(); c.translate(x*sx,y*sy);c.scale(w*sx/(100*cols),h*sy/(100*rows));
    c.beginPath();c.rect(0,0,100*cols,100*rows);c.clip();
    if(turn>=0 && since<.16) tile(c,a,turn,Math.PI/2*(1-since/.16)**2);
    for(let i=0;i<cols*rows;i++) {
      const base=header+i*stride, cx=(i%cols+.5)*100, cy=(Math.floor(i/cols)+.5)*100;
      if(!solved && (i===selected||i===hover) && '/\\SZ'.includes(String.fromCharCode(a[base]))) {
        const ink=i===selected?'#ffc951':'#56ffe5';
        rect(c,cx-46,cy-46,92,92,10,ink+'10',ink,hint&&i===selected?6:3);
      }
      if(solved && a[base+1]>0) burst(i,since/1.35,light[a[base+1]],cols,325);
      if(!solved) for(let d=0;d<4;d++) {
        const ray=a[base+4+3*d], t=(time*4+300-a[base+5+3*d])%3;
        if(!ray||t>1 || t<.2 || t>.8) continue;
        const px=cx+100*t*directions[d][0],py=cy+100*t*directions[d][1];
        window.plate.glow(c,px,py,12,light[ray],.82);disc(c,px,py,3.5,'white');
      }
    }
    if(turn>=0) burst(turn,since*3,'#ffb42a',cols,110);
    if(rules){ c.fillStyle='#050918ba'; c.fillRect(0,0,100*cols,100*rows); }
    c.restore();
  };
})();
