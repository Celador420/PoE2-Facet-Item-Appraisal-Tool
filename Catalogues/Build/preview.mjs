// Test the standalone Facet catalogue offline in a disposable, headless web engine profile.
// No existing browser, desktop, clipboard, external page or game input.
import {spawn} from "node:child_process";
import {resolve,dirname,join} from "node:path";
import {fileURLToPath,pathToFileURL} from "node:url";
import {mkdtempSync,readdirSync,mkdirSync,readFileSync,writeFileSync,existsSync,rmSync} from "node:fs";
import {tmpdir} from "node:os";
import {setTimeout as delay} from "node:timers/promises";
import assert from "node:assert/strict";
const work=dirname(fileURLToPath(import.meta.url));
const shots=resolve(work,"../Verification/Preview");
mkdirSync(shots,{recursive:true});
const profile=mkdtempSync(join(tmpdir(),'FacetWebQA-'));
const edge=String.raw`C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe`;
const child=spawn(edge,['--headless=new','--no-default-browser-check','--no-first-run','--disable-extensions','--disable-backgrounding-occluded-windows','--disable-renderer-backgrounding','--disable-gpu','--disable-background-networking','--disable-sync','--remote-debugging-address=127.0.0.1','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],{windowsHide:true,stdio:['ignore','ignore','pipe']});
let stderr='',ws,seq=0,waiting=new Map,session,errors=[],external=[],doneChecks=0;
child.stderr.on('data',d=>{stderr=(stderr+d).slice(-1800)});
const waitFile=join(profile,'DevToolsActivePort');
function call(method,params={},sessionId=session){
  const id=++seq;
  return new Promise((ok,bad)=>{
    const timer=setTimeout(()=>bad(new Error(method+' timeout')),20000);
    waiting.set(id,m=>{clearTimeout(timer); if(m.error)bad(new Error(method+': '+JSON.stringify(m.error)));else ok(m.result)});
    ws.send(JSON.stringify({id,method,params,sessionId}));
  });
}
async function script(expression){
  const r=await call('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true});
  if(r.exceptionDetails)throw new Error(JSON.stringify(r.exceptionDetails));
  return r.result.value;
}
async function click(q){await script("document.querySelector("+JSON.stringify(q)+").click()");await delay(40)}
async function snap(key){
  const info=await call("Page.captureScreenshot",{format:"png",fromSurface:true});
  writeFileSync(join(shots,key+'.png'),Buffer.from(info.data,'base64'));
}
async function size(width,height){
  await call("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:1,mobile:false});
}
try{
  for(let i=0;i<160&&!existsSync(waitFile)&&child.exitCode===null;i++)await delay(90);
  assert.ok(existsSync(waitFile),'Headless engine did not start '+stderr);
  const [port,path]=readFileSync(waitFile,"utf8").trim().split(/\r?\n/);
  assert.match(path,/^\/devtools\/browser\/[\da-f-]+$/);
  ws=new WebSocket('ws://127.0.0.1:'+Number(port)+path);
  await new Promise((r,j)=>{ws.onopen=r;ws.onerror=j});
  ws.onmessage=e=>{
    const d=JSON.parse(e.data);
    if(waiting.has(d.id)){waiting.get(d.id)(d);waiting.delete(d.id)}
    if(d.method==='Runtime.exceptionThrown')errors.push(d.params.exceptionDetails.text);
    if(d.method==='Network.requestWillBeSent'&&/^https?:/.test(d.params.request.url))external.push(d.params.request.url);
  };
  const id=(await call("Target.createTarget",{url:"about:blank",background:false})).targetId;
  session=(await call("Target.attachToTarget",{targetId:id,flatten:true})).sessionId;
  await Promise.all(['Page.enable','Runtime.enable','Network.enable'].map(m=>call(m)));
  await call("Network.setBlockedURLs",{urls:["http://*","https://*"]});

 const file=resolve(work,"../Catalogue preview.html");
 const quick=process.argv.includes('--fast');
 await size(1366,920);
 await call("Page.navigate",{url:pathToFileURL(file).href});
 for(let i=0;i<80;i++){if(await script("document.querySelector('#output h1')?.textContent==='Fulgent Vessel'"))break;await delay(60)}
 const first=await script("document.querySelector('#output')?.innerText");
 assert.ok(first&&first.includes("Fulgent Vessel")&&first.includes("Attack jewel"),String(first)+JSON.stringify(errors));
 const article=async()=>script("document.querySelector('#output').innerText");
 const baseText=async()=>script("document.querySelector('#baseSummary').innerText");
 async function preset(n){await script("(()=>{const s=document.querySelector('#selectDemo');s.value='"+n+"';s.onchange({target:s});})()")}
 const dimensions=quick?[1366,390]:[1560,1366,1280,1140,1010,981,960,900,821,768,761,754,620,526,515,430,390,360,320];
 const problems=[];
 let layouts=0;
 const overflow=String.raw`(()=>{
 const page=document.documentElement;
 const eles=[...document.querySelectorAll('h1,h2,h3,p,aside,button,.box,article,.line,.slate,.fact,.fact div,small,.overhead,footer,summary,.family,.tier,.label,.tag,.status,.controls,.navrow,.detail,.copy')];
 return [page.scrollWidth,page.clientWidth,eles.filter(e=>e.clientWidth>0&&e.scrollWidth>e.clientWidth+2).map(e=>[e.tagName,e.className,e.innerText?.slice(0,40),e.clientWidth,e.scrollWidth]).slice(0,8)];
 })()`;
 async function checkLayout(width,what){
   const info=await script(overflow);
   if(info[0]>width||info[2].length)problems.push([width,what,info]);
   layouts++;
 }
 for(const width of dimensions){
  await size(width,width>800?926:900);
  await script("document.querySelector('#modeItem').click()");
  for(let n of quick?[0,1,2,3,16]:[0,1,2,3,4,5,7,9,10,12,14,15,16,17,18,19,20,21,23,25]){
    await preset(n);
    await checkLayout(width,'item '+n);
    if(width===1366&&[0,1,2,3,14,18,20].includes(n))await snap('item-'+n);
    if(width===390&&n===0)await snap('mobile');
  }
  await script("document.querySelector('#modeBase').click()");
  for(let n of quick?[0,5]:[0,1,2,3,4,5,6]){
   await script("document.querySelectorAll('#jump button')["+n+"].click();document.querySelector('.family').open=true;void 0");
   await checkLayout(width,'base '+n);
   if(width===1366&&[0,4].includes(n))await snap('base-'+n);
  }
  await script("document.querySelector('#how').click();void 0");
  await checkLayout(width,'about');
  await script("document.querySelector('#how').click();void 0");
 }
 await size(1240,880);
 await click('#modeItem');
 for(let i=0;i<27;i++){await preset(i);const t=await article();assert.ok(!/Check the item copy|No checked variant line|No ordinary modifiers|could not be separated|unverified line/.test(t),[i,t]);doneChecks++}
 await preset(0);assert.equal(await script("document.querySelectorAll('.chip').length"),2);
 await click('.baseJump');assert.ok((await baseText()).includes('Emerald'));
 await click('#jump button');assert.match(await baseText(),/82/);
 assert.equal(await script("document.querySelectorAll('.family')[0].innerText.includes('155–169')"),true);
 await click('button[data-lv="82"]');assert.match(await baseText(),/No higher ordinary/);
 assert.equal(await script("document.querySelectorAll('.family')[0].innerText.includes('170–179')"),true);
 await script("document.querySelector('#stat').value='speed';document.querySelector('#stat').oninput();void 0");
 assert.ok(await script("document.querySelectorAll('.family').length>0 && [...document.querySelectorAll('.family')].every(x=>x.innerText.toLowerCase().includes('speed'))"));
 await script("document.querySelector('#find').value='urn reli';document.querySelector('#find').oninput();void 0");
 await click("#hint0");assert.match(await baseText(),/Urn Relic/);
 await script("document.querySelector('#lv').value='0';document.querySelector('#lv').oninput();void 0");
 assert.match(await baseText(),/1 to 100/);
 await click('#modeItem');
 await click('#clear');await click('#go');assert.match(await article(),/Check the item copy/);
 await preset(0);await script("const ed=document.querySelector('#item');ed.value=ed.value.replace('Shades','<img src=bad onerror=alert()>Shades');ed.oninput();void 0");
 assert.equal(await script("document.querySelectorAll('.chip').length"),0);
 await click('#go');assert.equal(await script("document.querySelectorAll('#output img').length"),0);
 await click('#output details summary');assert.match(await article(),/img src=/);
 doneChecks+=14;
 writeFileSync(join(shots,"Checks.json"),JSON.stringify({dimensions,layouts,doneChecks,external,errors,problems},null,2));
 console.log({layouts,doneChecks,network:external.length,errors:errors.length,overflow:problems.length},JSON.stringify(problems.slice(0,2)));
 assert.deepEqual(errors,[]);assert.deepEqual(external,[]);assert.ok(problems.length===0);
}finally{
  if(ws&&ws.readyState===1){
    ws.send(JSON.stringify({id:++seq,method:"Browser.close"}));
    await delay(450);ws.close();
  }
  for(let i=0;i<20&&child.exitCode===null;i++)await delay(100);
  if(child.exitCode===null)child.kill();
  if(dirname(profile)===resolve(tmpdir())&&/^FacetWebQA-[a-zA-Z0-9]+$/.test(profile.slice(dirname(profile).length+1)))try{rmSync(profile,{recursive:true,force:true,maxRetries:4,retryDelay:300})}catch{}
}
