window.connectGuide = bridge => {
  const el = id => document.getElementById(id);
  const docs = el('docs');
  let worker, deadline, edited=false, activeDemo, catalog, loaded=false;
  const params=()=>[...el('size').value.split('×').map(Number),Number(el('value').value),el('theme').selectedIndex];
  function paint(data,width) {
    const fragment = document.createDocumentFragment();
    for (let i = 0; i < data.length; ) {
      const [,fg,bg] = data[i];
      let text = '';
      do { text += data[i++][0]; } while (i % width && data[i][1] === fg && data[i][2] === bg);
      const run = document.createElement('span');
      run.style.color = fg; run.style.backgroundColor = bg; run.textContent = text;
      fragment.append(run);
      if (!(i % width)) fragment.append('\n');
    }
    el('preview').replaceChildren(fragment);
  }
  function source() {
    const body=el('code').value.split('\n').join('\n    ');
    el('source').textContent = `using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Masrah;
using Masrah.Charts;

var value = ${el('value').value};
return await Stage.Create().WithTheme(Themes.${el('theme').value}).Draw(f => {
    var c = f.Canvas;
    var theme = f.Theme;
    c.Clear(theme.Background);
    c.Box(c.Bounds, theme.Primary);
    var body = c.Bounds.Inset(2, 1);
    ${body}
}).RunAsync();`;
    el('copy').textContent = 'Copy C#';
  }
  const stop=()=>{clearTimeout(deadline);worker?.terminate();worker=null;el('runCode').disabled=false;};
  function render() {
    if(!docs.open) return;
    if (!loaded && document.body.dataset.site) { loaded=true; load(); }
    const demo=el('demo').value, args=params();
    if(activeDemo!==demo){
      stop();edited=false;activeDemo=demo;
      el('code').value=bridge.invokeMethod('Example',demo);
      el('feedback').textContent='Roslyn loads on first run. Code runs in your browser.';
    }
    source();
    if(!edited) paint(JSON.parse(bridge.invokeMethod('Preview',demo,...args)),args[0]);
    else el('feedback').textContent='Run C# to preview your changes.';
  }
  el('code').oninput=()=>{stop();edited=true;render();};
  el('resetCode').onclick=()=>{activeDemo=null;render();};
  el('runCode').onclick=()=>{
    stop();
    const args=params(), feedback=el('feedback');
    const instance=worker=new Worker(new URL('lab/worker.js',document.baseURI),{type:'module'});
    el('runCode').disabled=true;feedback.textContent='Compiling in this browser…';
    instance.onerror=e=>{if(worker===instance){stop();feedback.textContent=e.message||'Could not load the compiler.';}};
    instance.onmessage=({data})=>{
      if(worker!==instance) return;
      stop();
      if(data.cells) paint(data.cells,args[0]);
      feedback.textContent=data.error||'Rendered.';
    };
    deadline=setTimeout(()=>{stop();feedback.textContent='Run ended after 45 seconds.';},45000);
    instance.postMessage([el('code').value,...args]);
  };
  el('copy').onclick = async () => {
    try { await navigator.clipboard.writeText(el('source').textContent); el('copy').textContent = 'Copied'; }
    catch { el('copy').textContent = 'Select the code to copy'; }
  };
  for (const id of ['demo','theme','size','value']) el(id).oninput = ()=>{stop();render();};
  docs.ontoggle = render;
  render();
  const search = el('search');
  search.oninput = () => {
    const words=search.value.toLowerCase().trim().split(/\s+/);
    const matches = catalog ? catalog.entries.filter(row=>words.every(w=>row.join(' ').toLowerCase().includes(w))).slice(0,120) :
      bridge.invokeMethod('Search', search.value).split('\n').filter(Boolean).map(text=>['Masrah','',text]);
    el('results').replaceChildren(...matches.map(([pkg,ns,text]) => {
      const item = document.createElement('code'), label=document.createElement('small');
      label.textContent=pkg;label.title=ns;item.append(label,text);return item;
    }));
  };
  search.oninput();
  function benchmark(data) {
    const target = el('benchmarks');
    target.replaceChildren(`${data.architecture} · .NET ${data.runtime} · render + encode (µs)`);
    const scale = Math.max(1,...data.rows.map(row => row.p99Us));
    for (const row of data.rows) {
      const label = document.createElement('label');
      const meter = document.createElement('meter');
      meter.max = scale; meter.value = row.p50Us;
      label.append(`${row.name} ${row.width}×${row.height}`,meter,`P50 ${row.p50Us.toFixed(1)} · P95 ${row.p95Us.toFixed(1)} · P99 ${row.p99Us.toFixed(1)}`);
      target.append(label);
    }
  }
  el('report').onchange = async event => {
    const file = event.target.files[0];
    if (!file) return;
    try { benchmark(JSON.parse(await file.text())); }
    catch { el('benchmarks').textContent = 'Expected a FrameProbe JSON report.'; }
  };
  async function load() {
    el('editor').hidden=false;
    fetch('performance.json').then(r=>r.json()).then(benchmark).catch(()=>{});
    catalog=await fetch('catalog.json').then(r=>r.json());
    search.oninput();
    const select=el('package');
    select.replaceChildren(...catalog.packages.map(pkg=>new Option(pkg,pkg)));
    select.value='Masrah.Charts';
    select.onchange=()=>{
      const id=select.value, version=document.body.dataset.site;
      el('install').textContent=id==='Masrah.Templates'?`dotnet new install ${id}@${version}`:
        ['Masrah.Pulse','Masrah.DevTools','Masrah.Playground'].includes(id)?`dnx ${id}@${version}`:`dotnet add package ${id} --version ${version}`;
    };
    select.onchange();
  }
};
