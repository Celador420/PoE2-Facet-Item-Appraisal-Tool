/* Pure, offline reference engine. Inputs are strings, never markup or scripts. */
function createReference(pack) {
'use strict';
const {bases,mods,pools}=pack.crafting;
const own=(o,k)=>Object.prototype.hasOwnProperty.call(o,k);
const norm=s=>s.replace(/[’‘]/g,"'").replace(/[ \n\t\r\u00a0]+/g,' ').toLowerCase().trim();
const getNames=x=>new Map(Object.keys(x).map(n=>[norm(n),n]));
const baseNames=getNames(bases),uniqueNames=getNames(pack.variants);
const optionNames=Object.fromEntries(['skills','radius','notables'].map(k=>[k,getNames(pack.options[k].entries)]));
const keys=new Map(pack.options.keystones.map(n=>[norm(n),n]));
const reRange=/\((\d+(?:\.\d+)?)\s*[-–—]\s*(\d+(?:\.\d+)?)\)/g;
const terms=s=>s.replace(reRange,'#').replace(/\d+(?:\.\d+)?/g,'#').replace(/\s+/g,' ').toLowerCase();
const escape=s=>s.replace(/[.*+?^\$\{\}()\[\]\\|]/g,'\\$&');
const cache=new Map();
function pattern(text){
  if(cache.has(text))return cache.get(text);
  let src='^',ranges=[],at=0;
  let orig=norm(text);
  for(const z of orig.matchAll(reRange)){
    src+=escape(orig.slice(at,z.index))+'(\\d{1,7}(?:\\.\\d{1,4})?)';
    ranges.push([Number(z[1]),Number(z[2])]);at=z.index+z[0].length;
  }
  src+=escape(orig.slice(at))+'$';
  const p={rx:new RegExp(src),ranges,shape:terms(orig)};
  cache.set(text,p);return p;
}
function fit(modText,line){
  const p=pattern(modText);
  let shown=[];let sample=norm(line).replace(reRange,(_,a,b)=>{shown.push([+a,+b].sort((a,b)=>a-b));return ''});
  sample=sample.replace(/\s+%/g,'%');
  const match=sample.match(p.rx);
  if(!match)return null;
  let rolls=[];
  for(const [j,[lo,hi]] of p.ranges.entries()){
    let value=Number(match[j+1]);
    if(value<lo||value>hi)return null;
    if(Number.isInteger(lo)&&Number.isInteger(hi)&&!Number.isInteger(value))return null;
    if(shown.length&&(shown[j]?.[0]!==lo||shown[j]?.[1]!==hi))return null;
    rolls.push({value,lo,hi});
  }
  return shown.length&&shown.length!==rolls.length?null:rolls;
}
const indexCache=new Map();
function poolFor(b){
  if(indexCache.has(b.pool))return indexCache.get(b.pool);
  const families=new Map(),index=new Map(),mixed=new Set();
  for(const id of pools[b.pool]){
    const v=mods[id];
    let key=v.side+' '+v.family;
    if(!families.has(key))families.set(key,[]);
    const row={...v,id};
    families.get(key).push(row);
    let shape=pattern(row.text).shape;
    if(!index.has(shape))index.set(shape,[]);
    index.get(shape).push(row);
    if(row.text.includes('\n')) for(const line of row.text.split('\n'))mixed.add(terms(line));
  }
  for(const rows of families.values()){
    rows.sort((a,b)=>b.level-a.level);
    rows.forEach((v,j)=>{v.tier=rows.length===1?null:j+1;v.count=rows.length});
  }
  const lookup={families,index,mixed};
  indexCache.set(b.pool,lookup);return lookup;
}
const focus=[
 'SanctumRelicQuantity','SanctumMovementSpeed','SanctumMerchantExtraOptions','SanctumMerchantReducedCosts',
 'SanctumRevealExtraRoomEachFloor','SanctumHonourResistance','SanctumMaximumHonourResistance','SanctumTrapDamage',
 'SanctumMonstersReducedDamage','SanctumAdditionalKeyChance','SanctumMaximumHonour',
 'MovementVelocity','LocalPhysicalDamagePercent','AdditionalArrowChanceCanExceed100%','GlobalIncreaseProjectileSkillGemLevelWeapon',
 'GlobalIncreaseChaosSpellSkillGemLevelWeapon','GlobalIncreaseLightningSpellSkillGemLevelWeapon','GlobalIncreaseSpellSkillGemLevelWeapon',
 'GlobalIncreaseFireSpellSkillGemLevelWeapon','GlobalIncreaseColdSpellSkillGemLevelWeapon','GlobalIncreaseMinionSpellSkillGemLevelWeapon',
 'LocalIncreasedSpiritPercent','WandMoreSpellDamage','GlobalIncreaseProjectileSkillGemLevel','GlobalIncreaseSpellSkillGemLevel',
 'GlobalIncreaseMinionSpellSkillGemLevel','GlobalIncreaseMeleeSkillGemLevel','BaseSpirit','IncreasedLife','LocalPhysicalDamage',
 'LocalIncreasedAttackSpeed','IncreasedAttackSpeed','AttackDamage','IncreasedCastSpeed','DamageWithBowSkills',
 'ProjectileDamage','QuiverModifierEffect','PhysicalDamage','ColdDamage','IncreasedChaosDamage','MinionDamage','MinionAttackSpeedAndCastSpeed',
 'LocalPhysicalDamageReductionRatingPercent','LocalPhysicalDamageReductionRating','LocalEvasionRating','LocalEnergyShield','FocusMoreSpellDamage','ChaosResistance'
];
function thresholds(name,level,pin=[]){
  if(!own(bases,name)||!Number.isInteger(level)||level<1||level>100)return [];
  const b=bases[name],set=poolFor(b),rows=[];
  for(const list of set.families.values()){
    const top=list[0],fam=top.family;
    const here=list.find(v=>v.level<=level);
    const next=list.filter(v=>v.level>level).at(-1);
    const rank=focus.indexOf(fam);
    const priority=pin.includes(fam)?-1:rank>=0?rank:999;
    rows.push({top,here,next,list,priority});
  }
  rows.sort((a,b)=>a.priority-b.priority||(a.next?.level??999)-(b.next?.level??999)||b.top.level-a.top.level||a.top.text.localeCompare(b.top.text));
  return rows;
}
function lookupBase(name,magic=false){
  const v=norm(name);
  if(baseNames.has(v))return baseNames.get(v);
  if(!magic||/runeforged|runemastered/.test(v)||v.length>300)return;
  let names=[];
  for(const [l,b] of baseNames){
    if((' '+v+' ').includes(' '+l+' '))names.push(b);
  }
  if(names.length===0)return;
  names.sort((a,b)=>b.length-a.length);
  if(names.some(k=>!names[0].includes(k)))return;
  return names[0];
}
function sameClass(cls,slot){
  if(!cls)return true;
  let s=norm(cls).replace(/[- ]/g,'');
  if(['shield','focus','staff','quarterstaff','flask','relic','tablet','waystone'].includes(norm(slot)))return ({
    shield:['shield','shields','towershields','crestshields','bucklers','targes'],
    focus:['focus','foci','focuses'],staff:['staff','staves','staffs'],quarterstaff:['quarterstaff','quarterstaves','quarterstaffs'],
    flask:['flasks','lifeflasks','manaflasks','flask'],relic:['relics','relic','sanctumrelics','trialrelics'],
    tablet:['tablet','tablets','precursortablets'],waystone:['waystones','waystone','maps']
  })[norm(slot)].includes(s);
  s=s.replace(/handed/,'hand');
  let expect=norm(slot).replace(/[- ]/g,'');
  return s===expect||s===expect+'s'||s===expect+'es';
}
function fail(message){return {ok:false,message}}
function inspect(data){
  if(typeof data!=='string'||data.length>16000)return fail('Paste one item of at most 16,000 characters.');
  const raw=data.replace(/\r/g,'').replace(/^\uFEFF/,'').trim();
  if(!raw||raw.includes('\0'))return fail('Paste a full English item copy including its rarity. You can also choose an example.');
  const lines=raw.split('\n').map(l=>l.trim()).filter(Boolean);
  if(lines.length>180||lines.some(l=>l.length>1200))return fail('This copy is too long. Use one English item.');
  const rarityLines=lines.filter(x=>/^Rarity:/i.test(x)),cls=lines.find(x=>/^Item Class:/i.test(x))?.slice(11).trim();
  if(rarityLines.length!==1||lines.filter(x=>/^Item Class:/i.test(x)).length>1)return fail('Use a single item from the English client. Include the Rarity line.');
  let at=lines.indexOf(rarityLines[0]);
  if(at>1||(at===1&&!/^Item Class:/i.test(lines[0])))return fail('Copy the item starting with Item Class or Rarity.');
  const rarity=norm(rarityLines[0].slice(7));
  if(!['rare','normal','magic','unique'].includes(rarity))return fail('This reference covers equipment, relics, selected unique jewels and map bases.');
  const end=lines.findIndex(x=>/^-{5,}$/.test(x)),head=lines.slice(at+1,end);
  if(end<0||head.length<1||head.length>2)return fail('The item name or base is missing. Copy the full item again.');
  const unknown=lines.some(l=>/^Unidentified\b/i.test(l));
  const title=head[0],baseLine=head.at(-1),unique=rarity==='unique';
  const lvl=lines.filter(l=>/^Item Level:/i.test(l));
  const level=Number((lvl[0]||'').match(/^Item Level:\s*(\d{1,3})$/i)?.[1])||null;
  if(lvl.length>1||lvl.length&&(!level||level>100)||!unique&&!level)return fail('Item Level is missing or invalid. Required character level cannot replace it.');
  const flags=lines.filter(l=>/^(?:Mirrored|Corrupted|Fractured Item|Split|Unidentified(?: \(Tier \d+\))?|Sanctified|Unmodifiable|Desecrated)$/i.test(l));
  if(unique){
    const name=uniqueNames.get(norm(title)),v=pack.variants[name];
    if(!name||!v||unknown)return fail('Use an identified jewel from the Special jewels examples. Other uniques have no variant rules here.');
    if(norm(baseLine)!==norm(v.base)||!sameClass(cls,'Jewel'))return fail('The base and unique name do not agree. Check the original copy.');
    return uniqueResult({ok:true,name,base:v.base,slot:'Jewel',level,rarity,flags,raw,variant:v,kind:'unique'},lines.slice(end+1));
  }
  if(rarity!=='rare'&&head.length!==1)return fail('The rarity and item header disagree.');
  const base=lookupBase(baseLine,rarity==='magic');
  if(!base)return fail('No exact match for this base in the ordinary pools. Transformed and unique-only bases are excluded.');
  const b=bases[base];
  if(!sameClass(cls,b.slot))return fail('The item class does not match the detected base. Check the original copy.');
  const item={ok:true,name:head.length>1?title:base,base,slot:b.slot,rarity,flags,raw,kind:'equipment',level,
      warnings:[],hits:[],unmatched:[],combos:[],risk:false,advanced:false};
  if(rarity==='magic'&&norm(baseLine)!==norm(base)){
    const titleParts=(' '+norm(baseLine)+' ').split(' '+norm(base)+' ');
    if(titleParts.length===2)item.names={prefix:titleParts[0].trim(),suffix:titleParts[1].trim()};
  }
  if(['Waystone','Tablet'].includes(b.slot)){
    item.kind='lookup';item.warnings.push('Map items have a base lookup only. Modifiers affecting your map or its rewards are not graded.');return item;
  }
  if(unknown){item.warnings.push('Unidentified. Only the base and its level can be checked.');return item;}
  if(rarity==='normal'){
    item.kind='base';
    if(flags.length)item.warnings.push('Special item state. The ordinary pool is a reference only.');
    return item;
  }
  if(base.startsWith('Time-Lost ')){
    item.kind='lookup';item.warnings.push('Time-Lost bonuses depend on nearby passives. No ordinary jewel combinations are applied.');return item;
  }
  if(b.slot==='Relic'&&rarity!=='magic'){
    item.kind='lookup';item.warnings.push('This check is for ordinary magic relics. Use the base reference only.');return item;
  }
  return evaluate(item,lines.slice(lines.indexOf(lvl[0])+1));
}
function evaluate(item,lines){
  const b=bases[item.base], pool=poolFor(b);
  let current=null,blocks=[];
  const ignored=/\((implicit|rune|enchant|crafted|corrupted|fractured|desecrated|augmented|mutated|scourge|suffix implicit|enchantment|bonded)\)$/i;
  for(let l of lines){
    if(/^-{5,}$/.test(l)){current=null;continue}
    if(item.flags.includes(l))continue;
    if(/^\{.*\}$/.test(l)){
      item.advanced=true;
      const name=l.match(/["“]([^"”]+)["”]/)?.[1];
      const side=norm(l.match(/\b(Prefix|Suffix)\b/i)?.[1]||'');
      const skip=/\b(implicit|rune|enchant(?:ment)?|crafted|corrupted|fractured|desecrated|mutated|essence|bonded)\b/i.test(l.split(/["“]/)[0]);
      current={name,side,tier:Number(l.match(/\(Tier:\s*(\d+)\)/i)?.[1])||null,skip,lines:[],header:true};
      if(!skip)blocks.push(current);
      else if(!/implicit|rune|enchant/i.test(l))item.warnings.push('A special modifier was left out of the ordinary comparison.');
      continue;
    }
    if(current?.skip||ignored.test(l)||/^(\(.*\)|Note:.*|Place into .*|Right click .*|Limited to:.*|Radius:.*|Sockets:.*|Quality:.*|Waystone Drop Chance:.*)$/i.test(l))continue;
    if(l==='The Merchant has 1 additional Choice'||l==='The Merchant has 1 additional Choices')l='The Merchant has an additional Choice';
    if(current)current.lines.push(l);
    else blocks.push({lines:[l]});
  }
  for(const bl of blocks){
    let text=bl.lines.join('\n');
    if(!text){item.unmatched.push('Missing text after a modifier header');continue}
    const shape=terms(norm(text).replace(reRange,'').replace(/\s+%/g,'%'));
    const matches=[];
    for(const row of pool.index.get(shape)||[]){
      if(row.level>item.level||bl.side&&bl.side!==row.side||bl.name&&norm(bl.name)!==norm(row.name))continue;
      if(item.names?.[row.side]&&row.name&&item.names[row.side]!==norm(row.name))continue;
      const rolls=fit(row.text,text);
      if(rolls)matches.push({row,rolls});
    }
    if(!matches.length){item.unmatched.push(text);continue}
    if(matches.length>1||!(bl.name||bl.side&&bl.tier||item.names?.[matches[0].row.side])&&pool.mixed.has(shape)){
      // A basic copy can merge the flat and hybrid lines. Retain the presence of a stat, not an invented tier.
      const families=[...new Set(matches.map(m=>m.row.family))];
      item.unmatched.push(text+' · '+(families.length>1?'multiple possible modifiers':'tier unclear, copy with Ctrl+Alt+C'));
      continue;
    }
    let h=matches[0];
    if(bl.tier&&bl.tier!==(h.row.tier||1)){item.unmatched.push(text+' · conflicting tier');continue}
    item.hits.push({...h,text:text.replace(reRange,''),printed:!!bl.tier,fromName:!!item.names?.[h.row.side]});
  }
  const sides={prefix:0,suffix:0},used=new Set();
  const cap=item.rarity==='magic'?1:item.slot==='Jewel'?2:3;
  for(const h of item.hits){
    if(++sides[h.row.side]>cap||h.row.excludes.some(k=>used.has(k)))item.risk=true;
    for(const key of h.row.excludes)used.add(key);
  }
  if(item.risk)item.warnings.push('Conflicting affixes or too many of one type. Combination advice is withheld.');
  if(!item.hits.length&&!item.unmatched.length)item.warnings.push('No ordinary modifiers were present. Only the base can be checked.');
  if(item.unmatched.length)item.warnings.push('Some lines could not be separated or verified. Check them before using a comparison.');
  if(!item.risk){
    for(const r of pack.patterns.rules){
      if(!r.slots.includes(b.slot)||!r.pools.includes(b.pool))continue;
      const chosen=r.need.map(list=>list.map(f=>item.hits.find(v=>v.row.family===f)).find(Boolean));
      if(chosen.every(Boolean)){
        item.combos.push({rule:r,chosen,rest:item.hits.filter(v=>!chosen.includes(v)),fit:pairFit(chosen)});
      }
    }
  }
  item.combos.sort((a,b)=>b.fit.priority-a.fit.priority);
  return item;
}
function pairFit(chosen){
  // Only for the explicitly checked pair rules. This is a conservative roll description, never demand.
  const rows=chosen.map(h=>h.row),rolls=chosen.flatMap(h=>h.rolls);
  if(rows.some(r=>r.tier>=3))return {priority:0,title:'Lower tiers',detail:'At least one line is T3 or lower. Match the actual values before comparing with high-tier items.'};
  if(rolls.some(r=>r.value===r.lo&&r.lo!==r.hi))return {priority:1,title:'Includes a minimum roll',detail:'One of these values is at the bottom of its range. Do not compare it as a perfect pair.'};
  if(rows.every(r=>!r.tier||r.tier===1)&&rolls.length&&rolls.every(r=>4*(r.value-r.lo)>=3*(r.hi-r.lo)))return {
    priority:3,title:'Strong rolls',detail:'Both lines are in their top or only tier. Each variable roll is at least three quarters of the way from minimum to maximum.'};
  return {priority:2,title:'Useful pairing',detail:'The two lines can benefit the same build. Check the actual rolls before narrowing a comparison.'};
}
function uniqueResult(it,lines){
  let v=it.variant,out=[],warnings=[],unknown=[],seen=new Set(),check=false;
  const raw=lines.filter(l=>!/^(?:\{|[-]{5,}|Item Level:|Limited to:|Radius:|Note:|Corrupted$|Mirrored$|Quality:|Requirements:|Level:|Place into |Right click |Passives in radius are Conquered|Historic$|Unidentified|Only one |Desecration makes this item unstable)/i.test(l));
  let test=raw.join('\n')
      .replace(/can be Allocated\nwithout being connected/gi,'can be Allocated without being connected')
      .replace(/Socket Passive Skills\ncontaining/gi,'Socket Passive Skills containing')
      .replace(/also grant\n/gi,'also grant ').split('\n').filter(Boolean);
  function put(label,text,comment='',rolls=[],uid=''){
    const k=norm(label+' '+text);
    if(seen.has(k)){warnings.push('The same effect appears more than once. Verify the copy.');check=true;return}
    seen.add(k);out.push({label,text,comment,rolls,uid});
  }
  function indexed(key,n,label,display){
    const original=optionNames[key].get(norm(n)),items=pack.options[key].entries[original];
    if(!original||!items||items.length!==1){
      put(label,display||n,'Keep this exact text. '+(items?.length?'More than one trade option uses it.':'No verified name match in this index.'));
      check=true;return;
    }
    const a=items[0];
    const hint=key==='notables'?a.effects.join(' · '):key==='skills'?
       (a.releasedGem?'Matches a skill gem and a trade option.':'Trade label only. Confirm this skill in game.'):
       'Matches a passive tree keystone and a trade option.';
    put(label,display||original,hint,[],pack.options[key].stat+' · '+a.option);
  }
  for(const copy of test){
    let l=copy.replace(reRange,'').trim(),z;
    switch(v.kind){
    case 'prism':
      if((z=l.match(/^\+(\d+) to Level of all (.+) Skills$/i))){
        if(+z[1]<1||+z[1]>3){warnings.push('That level bonus is outside the two reference families. Verify the copy.');check=true;continue}
        indexed('skills',z[2],'Skill and level','+'+z[1]+' '+z[2]);continue;
      } break;
    case 'notables':
      if((z=l.match(/^Allocates (.+)$/i))){indexed('notables',z[1],'Notable');continue}break;
    case 'radius':
      if((z=l.match(/^Passives in Radius of (.+?) can be Allocated without being connected to your tree$/i))){
        indexed('radius',z[1],'Keystone centre');continue;
      } break;
    case 'flesh':{
      let token=l.replace(/^(?:Allocates |Grants |Keystone: )/i,'');
      if(keys.has(norm(token))){put('Keystone',keys.get(norm(token)),'Check the effect on your build, including any drawback.');continue}
      break;}
    case 'affinity':
      if((z=l.match(/^Grants (Lesser|Moderate|Greater) (.{1,66}?) Affinity$/i))){
        put(z[1]+' affinity',z[2],'Copied label. Equip conditions must be checked separately.');continue;
      }break;
    case 'timeless':
      z= v.source.endsWith('Kalguur')?l.match(/^Remembrancing (\d+) songworthy deeds by the line of (.+)$/i):
        l.match(/^Glorifying the defilement of (\d+) souls in tribute to (.+)$/i);
      if(z){
        const seed=Number(z[1]),person=v.names.find(q=>norm(q)===norm(z[2]));
        if(!person||seed<v.seed[0]||seed>v.seed[1]){
          warnings.push('This seed or name is outside the checked range. Verify the copy.');check=true;continue;
        }
        put('Namesake and seed',person+' · '+seed,'Match the passive tree socket as well.',[],v.source);continue;
      }break;
    case 'ring':
      if(v.rings.some(r=>norm(r)===norm(l))){put('Affected ring',l.replace(/^Only affects Passives in /i,''));continue}
      if((z=l.match(/^-(\d+)% to all Elemental Resistances$/i))){
        put('Penalty',l,'A smaller loss is better on an otherwise matching copy.');continue;
      }break;
    }
    const found=(v.rows||[]).map(r=>[r,fit(r.text,copy)]).filter(x=>x[1]);
    if(found.length===1){
      const [row,rolls]=found[0];
      let hint=row.part==='Penalty'?'Compare the loss directly. Smaller is better.':row.part==='Sockets'?'Compare the exact count.':'';
      put(row.part,l,hint,rolls,row.id);continue;
    }
    // A flavour line can look like a sentence. Unknown text is retained for review, never converted into trade filters.
    unknown.push(copy);
  }
  function count(key){return out.filter(o=>o.label===key).length}
  if(!out.length){check=true;warnings.push('No checked variant line was found. Name-only pricing is unreliable.')}
  else if((v.kind==='flesh'&&(count('Keystone')!==1||count('Penalty')<1))||
     (v.kind==='notables'&&(out.length<2||out.length>3))||
     (['timeless','prism','radius','voices','adorn'].includes(v.kind)&&out.length!==1)||
     (v.kind==='dark'&&out.length!==2)||
     (v.kind==='ring'&&count('Affected ring')!==1)){
    check=true;warnings.push('Some comparison details are missing or conflict. Recheck the item text.');
  }
  if(v.kind==='affinity')check=true;
  return {...it,keys:out,warnings:[...new Set(warnings)],unmatched:unknown,review:check||unknown.length>0};
}
return {inspect,thresholds,poolFor,fit,lookupBase,terms,pattern,norm,bases,mods,pools};
}
