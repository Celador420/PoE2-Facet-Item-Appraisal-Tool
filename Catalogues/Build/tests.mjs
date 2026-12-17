/* Offline tests and synthetic boundary probes using the exact same JS as the self-contained page. */
import fs from 'node:fs';
import {dirname,resolve} from 'node:path';
import {fileURLToPath} from 'node:url';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';
const work=dirname(fileURLToPath(import.meta.url)),root=resolve(work,'..');
const read=f=>fs.readFileSync(resolve(root,f),'utf8'),load=n=>JSON.parse(read('Data/'+n+'.json'));
const sha=f=>createHash('sha256').update(fs.readFileSync(resolve(root,f))).digest('hex');
const packs=Object.fromEntries(['crafting','patterns','options','examples','variants'].map(k=>[k,load(k)]));
const code=read('Build/engine.js');
const api=new Function(code+'\nreturn createReference;')()(packs);
const page=read('Catalogue preview.html');
for(const [f,digest] of Object.entries(load('manifest').catalogues))assert.equal(sha('Data/'+f),digest);
assert.ok(page.includes(code)&&page.includes(read('Build/view.js'))&&page.includes(read('Build/ui.css')));
assert.deepEqual(JSON.parse(page.split('<script type="application/json" id="data">')[1].split('</script>')[0]),packs);
const results={date:load('manifest').date,version:packs.crafting.version,previewSHA256:sha('Catalogue preview.html')};
const nameOfSlot=(n)=>api.bases[n].slot;
const item=(n,lv,lines=[],rarity='Magic',head=n)=>'Rarity: '+rarity+'\n'+head+'\n--------\nItem Level: '+lv+'\n--------\n'+lines.join('\n');
function render(text,high=true,advanced=false){
 return text.replace(/\(([\d.]+)–([\d.]+)\)/g,(_,a,b)=>(high?b:a)+(advanced?'('+a+'-'+b+')':''));
}
function marked(n,id,high=true){
 const m=api.mods[id],tier=api.poolFor(api.bases[n]).families.get(m.side+' '+m.family).find(x=>x.id===id).tier||1;
 return ['{ '+m.side+' Modifier "'+m.name+'" (Tier: '+tier+') }',render(m.text,high,true)];
}
const simple=n=>packs.examples.find(x=>x.label===n).text;
const unique=(name,...lines)=>item(packs.variants[name].base,82,lines,'Unique',name+'\n'+packs.variants[name].base);
let ex=0;
for(const c of packs.examples){
 let x=api.inspect(c.text.replace(/\n/g,'\r\n'));
 assert.ok(x.ok,c.label+': '+x.message);assert.deepEqual(x.warnings,[],c.label);assert.deepEqual(x.unmatched,[],c.label);
 if(x.kind==='equipment')assert.ok(x.combos.length>0,c.label);
 if(x.kind==='unique')assert.ok(x.keys.length>0,c.label);
 ex++;
}
assert.equal(ex,27); results.examples=ex;
let first=new Map(),num=0;
for(let [n,b] of Object.entries(api.bases)){
 if(!first.has(b.pool))first.set(b.pool,n);
 for(let lv of [1,22,44,74,75,78,79,80,81,82,83,100]){
  const ans=api.thresholds(n,lv);
  const rows=ans.flatMap(g=>g.list.map(v=>v.id));
  assert.deepEqual(rows.sort(),[...api.pools[b.pool]].sort());
  for(const entry of ans){
    let active=entry.list.filter(v=>v.level<=lv);
    let future=entry.list.filter(v=>v.level>lv);
    if(active.length)assert.equal(entry.here.level,Math.max(...active.map(x=>x.level)));
    else assert.ok(!entry.here);
    if(future.length)assert.equal(entry.next.level,Math.min(...future.map(x=>x.level)));
    else assert.ok(!entry.next);
    assert.equal(new Set(entry.list.map(i=>i.level)).size,entry.list.length);
  }
  num++;
 }
}
results.bases=Object.keys(api.bases).length;
results.distinctPools=first.size;
results.distinctModifiers=Object.keys(api.mods).length;
results.baseLevelCases=num;
let raw=0,grade=0,blocked=0,usable=0;
for(const [pool,n] of first){
 const b=api.bases[n];
 const grading=!['Waystone','Tablet'].includes(b.slot)&&!n.startsWith('Time-Lost ');
 if(grading)usable++;
 for(let id of api.pools[pool]){
  const m=api.mods[id];
  for(let dst of [false,true]){
   const s=render(m.text,dst);
   assert.ok(api.fit(m.text,s),n+' '+id+' '+s);
   raw++;
   if(!grading)continue;
   const ans=api.inspect(item(n,m.level,marked(n,id,dst)));
   assert.ok(ans.ok&&ans.hits.length===1&&ans.hits[0].row.id===id,n+' '+id+' '+JSON.stringify(ans.unmatched));
   grade++;
  }
  if(grading&&m.level>1){
   const ans=api.inspect(item(n,m.level-1,marked(n,id,true)));
   assert.equal(ans.hits.length,0,n+' '+id+' below level');blocked++;
  }
 }
}
Object.assign(results,{rawPoolEndpoints:raw,gradedPools:usable,advancedEndpoints:grade,underLevelCopies:blocked});
let relics=0,plain=0;
for(const [n,b] of Object.entries(api.bases)){
 if(b.slot!=='Relic')continue;
 for(const id of api.pools[b.pool]){
  const m=api.mods[id];
  for(let top of [false,true]){
   const realname=m.side==='prefix'?m.name+' '+n:n+' '+m.name;
   const rawText=render(m.text,top);
   const ans=api.inspect(item(n,m.level,[rawText],'Magic',realname));
   assert.ok(ans.ok&&ans.hits[0]?.row.id===id,n+' '+id+' '+rawText);plain++;
  }
  relics++;
 }
}
results.relicBases=Object.values(api.bases).filter(b=>b.slot==='Relic').length;
results.distinctRelicModifiers=new Set(Object.values(api.bases).filter(b=>b.slot==='Relic').flatMap(b=>api.pools[b.pool])).size;
results.relicShapeRows=relics;
results.plainRelicEndpoints=plain;
let combos=0;const covered=[];
for(const rule of packs.patterns.rules){
 const legal=new Set();
 for(const pool of rule.pools){
  const n=first.get(pool),b=api.bases[n];
  assert.ok(rule.slots.includes(b.slot),n+' '+rule.title);
  const pick=group=>api.pools[pool].filter(id=>api.mods[id].family===group).sort((a,b)=>api.mods[b].level-api.mods[a].level)[0];
  for(const left of rule.need[0])for(const right of rule.need[1]){
    const a=pick(left),c=pick(right);
    if(!a||!c||api.mods[a].excludes.some(x=>api.mods[c].excludes.includes(x)))continue;
    const r=api.inspect(item(n,85,[...marked(n,a),...marked(n,c)],b.slot==='Relic'?'Magic':'Rare'));
    assert.ok(r.ok&&!r.risk&&r.combos.some(v=>v.rule.title===rule.title),[n,rule.title,left,right,r.unmatched].join(', '));
    combos++;legal.add(left);legal.add(right);
  }
 }
 assert.deepEqual([...legal].sort(),[...new Set(rule.need.flat())].sort());
 covered.push(rule.title);
}
results.comparisonPatterns=covered.length;results.legalPairCases=combos;
const eq=api.inspect(simple('Fulgent Vessel'));
assert.equal(eq.combos[0].fit.title,'Strong rolls');
assert.equal(api.inspect(simple('Fulgent Vessel').replace('4% increased','2% increased')).combos[0].fit.title,'Includes a minimum roll');
assert.equal(api.inspect(simple('Fulgent Vessel').replace('11%','10%')).combos[0].fit.title,'Useful pairing');
assert.deepEqual(eq.combos[0].chosen.map(h=>h.row.family),['AttackDamage','IncreasedAttackSpeed']);
assert.equal(eq.combos[0].rest[0].row.family,'ShadeLife');
assert.ok(eq.hits.every(h=>h.row.tier===null));
assert.ok(api.inspect(simple('Fulgent Vessel').replace('4% increased','5% increased')).combos.length===0);
assert.ok(!api.inspect(simple('Fulgent Vessel').replace('Emerald','Time-Lost Emerald')).combos.length);
assert.ok(!api.inspect(simple('Fulgent Vessel').replace('Attack Speed','Cast Speed')).combos.length);
assert.equal(api.inspect(simple('Fulgent Vessel').replace('11%','11(1-20)%')).hits.length,2);
assert.equal(api.inspect(simple('Fulgent Vessel').replace('11%','11.5%')).hits.length,2);
assert.equal(api.inspect(simple('Fulgent Vessel').replace('11%','11(8-12)%')).hits.length,3);
assert.equal(api.inspect(simple('Fulgent Vessel').replace('Rare','Normal')).ok,false);
assert.ok(api.inspect(item('Urn Relic',80,['20% increased quantity of Relics dropped by Monsters','+22% to Honour Resistance'])).risk);
assert.equal(api.inspect(item('Amphora Relic',80,['20% increased quantity of Relics dropped by Monsters'])).hits.length,0);
assert.ok(!api.mods.SanctumMerchantExtraOptions2);
assert.equal(api.inspect(item('Amphora Relic',59,['The Merchant has an additional Choice'])).hits.length,0);
assert.equal(api.inspect(item('Amphora Relic',60,['The Merchant has an additional Choice'])).hits.length,1);
assert.ok(!api.inspect(item('Amphora Relic',80,['The Merchant has 2 additional Choices'])).hits.length);
assert.equal(api.inspect(item('Urn Relic',78,['7% increased Movement Speed'])).hits[0].row.tier,1);
assert.equal(api.inspect(item('Urn Relic',77,['7% increased Movement Speed'])).hits.length,0);
const shrine='Restore 30 Honour on venerating a Maraketh Shrine';
assert.equal(api.inspect(item('Amphora Relic',80,[shrine])).hits.length,0);
assert.equal(api.inspect(item('Amphora Relic',80,[shrine],'Magic','Amphora Relic of Refreshment')).hits[0].row.tier,5);
assert.equal(api.inspect(item('Amphora Relic',80,[shrine],'Magic','Amphora Relic of Convalescence')).hits[0].row.tier,4);
assert.equal(api.inspect(item('Amphora Relic',80,[shrine],'Magic','Amphora Relic of Diplomacy')).hits.length,0);
assert.ok(!api.inspect(item('Gemini Bow',82,['179% increased Physical Damage'])).hits.length);
assert.equal(api.inspect(item('Gemini Bow',82,marked('Gemini Bow','LocalIncreasedPhysicalDamagePercent8'))).hits[0].row.tier,1);
assert.equal(api.inspect(item('Gemini Bow',82,marked('Gemini Bow','LocalIncreasedPhysicalDamagePercent8')).replace('Tier: 1','Tier: 2')).hits.length,0);
const probe=(base,level,key)=>api.thresholds(base,level).find(z=>z.top.family===key);
assert.equal(probe('Gemini Bow',81,'LocalPhysicalDamagePercent').next.level,82);
assert.equal(probe('Gemini Bow',81,'GlobalIncreaseProjectileSkillGemLevelWeapon').here.tier,1);
assert.equal(probe('Drakeskin Boots',81,'MovementVelocity').here.text,'30% increased Movement Speed');
assert.equal(probe('Drakeskin Boots',82,'MovementVelocity').here.text,'35% increased Movement Speed');
assert.ok(!probe('Withered Wand',82,'GlobalIncreaseLightningSpellSkillGemLevelWeapon'));
assert.ok(!probe('Galvanic Wand',82,'GlobalIncreaseChaosSpellSkillGemLevelWeapon'));
assert.ok(probe('Galvanic Wand',75,'GlobalIncreaseLightningSpellSkillGemLevelWeapon').here.tier===1);
let edges=0,indexed=0;
for(const [n,v] of Object.entries(packs.variants)){
 assert.ok(!('price' in v));
 for(const row of v.rows||[])for(const high of [false,true]){
   const x=api.inspect(unique(n,render(row.text,high)));
   assert.ok(x.keys.some(j=>j.uid===row.id),n+' '+row.text);edges++;
 }
 if(v.kind==='timeless'){
  for(const name of v.names)for(const number of [v.seed[0]-1,v.seed[0],v.seed[1],v.seed[1]+1]){
   const line=v.source.endsWith('Abyssal')?'Glorifying the defilement of '+number+' souls in tribute to '+name:'Remembrancing '+number+' songworthy deeds by the line of '+name;
   const ans=api.inspect(unique(n,line));
   assert.equal(ans.keys.length,Number(number>=v.seed[0]&&number<=v.seed[1]));edges++;
  }
 }
}
for(const [kind,name,line] of [['skills','Prism of Belief',n=>'+1 to Level of all '+n+' Skills'],['radius','From Nothing',n=>'Passives in Radius of '+n+' can be Allocated\nwithout being connected to your tree'],['notables','Megalomaniac',n=>'Allocates '+n]]){
 for(const [label,match] of Object.entries(packs.options[kind].entries)){
   const r=api.inspect(unique(name,line(label)));
   assert.ok(r.ok&&r.keys.length===1,[name,label]);
   if(match.length===1)assert.ok(r.keys[0].uid.endsWith('· '+match[0].option),label);
   else assert.ok(!r.keys[0].uid&&r.review,label);
   indexed++;
 }
}
for(const name of packs.options.keystones){
 const x=api.inspect(unique('Flesh Crucible',name,'12% less maximum Mana'));
 assert.ok(x.keys.length===2&&!x.review,name);indexed++;
}
const check=(n,...lines)=>api.inspect(unique(n,...lines));
assert.equal(check('Against the Darkness','Notable Passive Skills in Radius also grant +8 to Spirit').keys.length,1);
assert.ok(!check('Against the Darkness','Notable Passive Skills in Radius also grant +12 to Spirit').keys.length);
assert.ok(!check('Against the Darkness','Small Passive Skills in Radius also grant 1% increased maximum Life').keys.length);
assert.equal(check('Heart of the Well','Gain 14% of Damage as Extra Cold Damage').keys[0].uid,'UniqueHeartPrefixDamageGainedAsLightning');
assert.ok(!check('Heart of the Well','Gain 14% of Damage as Extra Chaos Damage').keys.length);
assert.ok(!check('Flesh Crucible','8% less Damage').keys.length);
assert.ok(check('Prism of Belief','+2 to Level of all Skeletal Sniper Skills').review);
assert.ok(!check('Prism of Belief','+4 to Level of all Ice Shot Skills').keys.length);
assert.ok(check('Prism of Belief','+2 to Level of all Unconfirmed New Skills').review);
assert.ok(check('Megalomaniac','Allocates Strike True','Allocates Ruin').review);
assert.ok(!api.inspect(simple('Prism of Belief').replace('Diamond','Ruby')).ok);
assert.ok(!api.inspect(simple('Fulgent Vessel').replace('Jewels','Rings')).ok);
for(const line of ['',null,'not an item','Rarity: Currency\nExalted Orb\n--------\nItem Level: 14',simple('Fulgent Vessel')+'\n'+simple('Prism of Belief'),simple('Fulgent Vessel').replace('Item Level: 22','Requires Level: 22'),simple('Fulgent Vessel').replace('Item Level: 22','Item Level: 101'),'a'.repeat(16001),item('Runeforged Crude Bow',85,['179% increased Physical Damage']),item('Unknown Emerald',82,[],'Rare')]){
 assert.ok(!api.inspect(line).ok,String(line).slice(0,40));
}
assert.deepEqual(api.thresholds('Gemini Bow',0),[]);
assert.deepEqual(api.thresholds('__proto__',90),[]);
assert.ok(!api.inspect(item('constructor',82,[],'Normal')).ok);
results.specialJewelTypes=Object.keys(packs.variants).length;results.specialBoundaryCases=edges;results.optionCases=indexed;
results.judgment='All assertions passed. Synthetic fixtures, no market accuracy or in-game claims.';
fs.mkdirSync(resolve(root,'Verification'),{recursive:true});
fs.writeFileSync(resolve(root,'Verification/Engine.json'),JSON.stringify(results,null,2)+'\n');
console.log(results);
