import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createInterface } from 'node:readline';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const app = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../examples/CueList/bin/Release/net10.0/CueList.dll');
for (const interactive of [false, true]) {
  const child = spawn('dotnet', [app, '--mcp', ...(interactive ? ['--allow-input'] : [])], {stdio:['pipe','pipe','inherit']});
  const closed = once(child, 'exit');
  const deadline = setTimeout(() => child.kill(), 15000);
  const lines = createInterface({input:child.stdout})[Symbol.asyncIterator]();
  let id=0;
  function send(body) { child.stdin.write(JSON.stringify({jsonrpc:'2.0',...body})+'\n'); }
  async function request(method, params) {
    send({id:++id,method,params});
    for (;;) {
      const line = await lines.next();
      assert.ok(!line.done, 'server exited before reply');
      const reply=JSON.parse(line.value);
      if(reply.id!==id) continue;
      assert.equal(reply.error,undefined,JSON.stringify(reply.error));
      return reply.result;
    }
  }
  const tool=(name,args={})=>request('tools/call',{name,arguments:args});
  try {
    const handshake = await request('initialize',{protocolVersion:'2025-11-25',capabilities:{},clientInfo:{name:'masrah-check',version:'1'}});
    assert.equal(handshake.serverInfo.name,'masrah');
    send({method:'notifications/initialized'});
    const tools = (await request('tools/list',{})).tools.map(x=>x.name);
    for(const name of ['tree','check','click','fill','wait_for','screen'])assert.ok(tools.includes(name));
    assert.match(JSON.stringify(await tool('tree')),/Cue name/);
    assert.ok((await tool('screen')).isError);
    const click=await tool('check',{target:{role:'Checkbox',label:'Arm next cue',within:'composer'}});
    if (!interactive) assert.ok(click.isError);
    else {
      assert.match(JSON.stringify(click),/Checked/);
      assert.ok(!(await tool('fill',{target:{id:'name'},value:'Overture'})).isError);
      assert.ok(!(await tool('click',{target:{id:'add'}})).isError);
      const added = await tool('wait_for',{target:{id:'cue-1'}});
      assert.match(JSON.stringify(added),/Overture/);
    }
    child.stdin.end();
    assert.equal((await closed)[0],0);
  } finally { clearTimeout(deadline);child.kill(); }
}
console.log('PASS stdio MCP negotiation, read-only policy, opt-in interaction and model dispatch');
