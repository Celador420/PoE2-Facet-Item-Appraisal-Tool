/* Document layer. Static markup is local, all dynamic text goes through textContent. */
(()=>{
'use strict';
const pack=JSON.parse(document.getElementById('data').textContent);
const api=createReference(pack),$=id=>document.getElementById(id);
function el(tag,cl='',s){
 const n=document.createElement(tag);if(cl)n.className=cl;if(s!==undefined)n.textContent=String(s);return n;
}
function make(tag,cl,...kids){let a=el(tag,cl);a.append(...kids.filter(k=>k!==undefined&&k!==null));return a}
function button(s,fn,cl=''){const b=el('button',cl,s);b.type='button';b.addEventListener('click',fn);return b}
function link(text,url){
 const a=el('a','softlink',text+' ↗');a.href=url;a.rel='noopener noreferrer';a.target='_blank';return a;
}
const p=(s,cl='')=>el('p',cl,s),sm=s=>el('small','',s),badge=(s,cl='')=>el('span','badge '+cl,s),title=s=>el('h2','',s);
const cap=s=>s[0].toUpperCase()+s.slice(1);
const box=(...x)=>make('div','box',...x);
const view=$('output'),item=$('item'),finder=$('find');
let selected=-1,active=null,families=[],kw=[],spot=-1;
function mode(check){
 $('inspect').hidden=!check;$('browse').hidden=check;
 $('modeItem').setAttribute('aria-pressed',String(check));$('modeBase').setAttribute('aria-pressed',String(!check));
 if(!check&&!active)browse('Gemini Bow',81);
}
$('modeItem').onclick=()=>mode(true);
$('modeBase').onclick=()=>mode(false);
$('how').onclick=()=>{$('about').hidden=!$('about').hidden;$('how').setAttribute('aria-expanded',String(!$('about').hidden))};
function labelName(x,example){
 const b=api.bases[x.base],label=[x.base!==x.name?x.base:x.slot,cap(x.rarity),x.level?'iLvl '+x.level:'',b?.size||'',...x.flags].filter(Boolean).join('  ·  ');
 return make('div','overhead',make('div','',el('h1','',x.name),el('div','sub',label)),
  make('div','meta',badge(example?'Example':'Your copy'),badge('No price','unknown')));
}
function hiddenRows(x){
 const list=[];
 if(x.warnings.length)list.push(make('section','notice',...x.warnings.map(t=>p(t))));
 if(x.unmatched.length)list.push(make('details','box',el('summary','',x.unmatched.length+' unverified '+(x.unmatched.length===1?'line':'lines')),p('No number or tier is assigned to these lines. They may include flavour text or special effects.'),el('pre','',x.unmatched.join('\n'))));
 return list;
}
function statrow(tag,sub,text,detail,rolls,helper='',penalty=false){
 let label=make('div','label',el('span','tag',tag),sub?sm(sub):null);
 let mid=make('div','',el('strong','',text),detail?p(detail):null);
 let right=el('div','rank');
 for(const r of rolls||[]){
   const maxed=r.value===(penalty?r.lo:r.hi);
   right.append(el('div','',r.value+' of '+r.lo+'–'+r.hi),sm(maxed?(penalty?'Lowest loss':'Max roll'):(penalty?'Lower is better':'Within range')));
   if(r.hi>r.lo){
     const bar=el('i');bar.style.width=(100*(penalty?r.hi-r.value:r.value-r.lo)/(r.hi-r.lo))+'%';
     right.append(make('div','scale',bar));
   }
 }
 if(!rolls?.length&&helper)right.append(sm(helper));
 return make('div','fact',label,mid,right);
}
function reportUnique(x){
 const v=x.variant;
 let memo=make('section','slate',title(v.goal),p(v.why),p(v.trap,'quiet'));
 view.append(memo);
 if(x.keys.length){
  const keylist=make('div','factrows',...x.keys.map(k=>statrow(k.label,'',k.text,k.comment,k.rolls,'',k.label==='Penalty')));
  const tab=box(make('div','titlebar',title('Comparison details'),sm(x.review?'Review manually':'Matched text')),keylist);
  if(v.seed)tab.append(p('Seed range in this data set · '+v.seed[0].toLocaleString('en-US')+' to '+v.seed[1].toLocaleString('en-US'),'legend'));
  view.append(tab);
 }
 view.append(...hiddenRows(x));
 const foot=box(title('Why the name alone is misleading'));
 if(v.observedCount)foot.append(p('The 15 Dec snapshot grouped '+v.observedCount.toLocaleString('en-US')+' listings in one '+(v.observedCorrupted?'corrupted':'uncorrupted')+' row for this name and base. That count can be capped. It says nothing about what this exact copy sold for.'));
 foot.append(make('div','detail',sm('Match the same base, variant and corruption state. The live client may have newer rolls.'),link('Item reference',v.url)));
 view.append(foot);
}
function openBase(x){
 const b=button('Check base at iLvl '+x.level,()=>{browse(x.base,x.level,x.hits?.map(h=>h.row.family)||[]);mode(false);window.scrollTo(0,0)},'baseJump');
 return b;
}
function rankText(v){return v?.tier?'T'+v.tier:'Roll only'}
function reportItem(x){
 const b=api.bases[x.base],rank=api.thresholds(x.base,x.level);
 if(['base','lookup'].includes(x.kind)||!x.hits.length){
   const later=rank.filter(v=>v.next).sort((a,b)=>a.next.level-b.next.level||a.priority-b.priority);
   let h=later.length?'Next unlock at item level '+later[0].next.level:'Highest ordinary bands available';
   if(x.flags.length)h='Check the base separately';
   const blurb=x.kind==='base'?'This checks what can roll. The base alone does not establish trade value.':'Only the ordinary rolling pool can be checked here.';
   const z=make('section','slate',title(h),p(blurb));
   if(b.implicit)z.append(p('Base implicit · '+b.implicit,'quiet'));
   view.append(z,...hiddenRows(x));
   const show=box(make('div','titlebar',title('Item level '+x.level),openBase(x)));
   const seen=new Set(),quick=el('div','factrows');
   for(const a of [...later,...rank]){
    if(seen.has(a.top.id))continue;
    seen.add(a.top.id);
    quick.append(statrow(rankText(a.here||a.next),cap(a.top.side),a.here?.text||'Not unlocked',a.next?'At '+a.next.level+' · '+a.next.text:'Highest available band',[]));
    if(seen.size===4)break;
   }
   show.append(quick);view.append(show);return;
 }
 const next=x.combos[0];
 if(next){
  const chips=make('div','banner',...next.chosen.map(h=>el('span','chip',h.text)));
  view.append(make('section','slate',title(next.rule.title+' · '+next.fit.title),chips,p(next.rule.why),p(next.rule.watch,'quiet')));
 }else if(!x.risk){
  view.append(make('section','slate',title('Check the rolls separately'),p('No tested pairing matches these lines. An unusual craft or niche build may still use the item.')));
 }
 view.append(...hiddenRows(x));
 const details=el('div','factrows');
 for(const h of x.hits){
   const chosen=next?.chosen.includes(h);
   let desc=[h.row.name,chosen?'First comparison':next?'Check separately':'',h.row.tier?'Unlocks at '+h.row.level:''].filter(Boolean).join(' · ');
   const row=statrow(rankText(h.row),cap(h.row.side),h.text,desc,h.rolls,'Fixed value');
   if(chosen)row.querySelector('p')?.classList.add('compare');
   details.append(row);
 }
 const fin=make('div','detail',sm('“Roll only” means this modifier has one range. The bar shows where the value falls inside it. A higher number is not always better.'),openBase(x));
 const why=x.advanced?'Advanced copy':x.hits.some(h=>h.fromName)?'Matched by affix name and roll':'Inferred from plain text';
 view.append(box(make('div','titlebar',title('Modifier check'),sm(why)),details,fin));
 if(x.combos.length>1){
   const more=make('details','box',el('summary','',x.combos.length===2?'One more comparison':'Other useful comparisons'));
   for(const c of x.combos.slice(1))more.append(make('div','ruleset',el('h3','',c.rule.title),p(c.chosen.map(h=>h.text).join('  +  '),'tone'),p(c.rule.watch,'ruleText')));
   view.append(more);
 }
 if(next){
  const r=next.rule,src=pack.patterns.sources[r.ref];
  const tip=box(title('What to compare'));
  const detail='Start with the same '+x.base+' base and the two highlighted lines. '+(next.rest.length?'Leave the remaining lines unselected for the first pass. Add them back only when they help the same use.':'Keep the same item state. Check other useful rolls on competing listings.');
  tip.append(p(next.fit.detail),p(detail),make('div','detail',sm('A plausible use is not proof of demand. Compare actual rolls and listing age.'),src?link(src[0],src[1]):null));
  view.append(tip);
 }
}
function check(){
 const x=api.inspect(item.value);
 view.replaceChildren();
 if(!x.ok){view.append(make('section','notice',title('Check the item copy'),p(x.message)));return}
 view.append(labelName(x,selected>=0));
 if(x.kind==='unique')reportUnique(x);else reportItem(x);
}
function mark(i){
 selected=i;$('selectDemo').value=String(i);
 [...$('presets').children].forEach((b,k)=>{b.classList.toggle('on',i===k);b.setAttribute('aria-pressed',String(i===k))});
}
function demo(i){
 if(!pack.examples[i])return;
 mark(i);item.value=pack.examples[i].text;check();
}
['Your Emerald','Gemini Bow','Trial relic','Prism'].forEach((t,i)=>$('presets').append(button(t,()=>demo(i))));
const groups=new Map();
$('selectDemo').add(new Option('All '+pack.examples.length+' examples','-1'));
$('selectDemo').options[0].disabled=true;
pack.examples.forEach((v,i)=>{
 if(!groups.has(v.group)){let g=el('optgroup');g.label=v.group;groups.set(v.group,g);$('selectDemo').append(g)}
 groups.get(v.group).append(new Option(v.label,String(i)));
});
$('selectDemo').onchange=e=>demo(+e.target.value);
$('go').onclick=check;
item.oninput=()=>{mark(-1);view.replaceChildren(make('section','slate',title('Ready for a new check'),p('Use Check item or Ctrl + Enter to read the current text.')))};
item.onkeydown=e=>{if(e.ctrlKey&&e.key==='Enter'){e.preventDefault();check()}};
$('clear').onclick=()=>{item.value='';item.oninput();item.focus()};
function familyTitle(row){
 const text=row.text.split('\n')[0];
 const labels={
    LocalPhysicalDamagePercent:'Physical damage %',LocalPhysicalDamage:'Flat physical damage',LocalIncreasedAttackSpeed:'Attack speed',
    AdditionalArrowChanceCanExceed100:'Additional projectile','AdditionalArrowChanceCanExceed100%':'Additional projectile',
    GlobalIncreaseProjectileSkillGemLevelWeapon:'Projectile skill levels',
    GlobalIncreaseProjectileSkillGemLevel:'Projectile skill levels',SanctumRelicQuantity:'Relic quantity',
    SanctumMerchantExtraOptions:'Merchant choices',SanctumMerchantReducedCosts:'Merchant discount',
    SanctumMovementSpeed:'Movement speed',SanctumMaximumHonourResistance:'Maximum Honour Resistance',
    SanctumHonourResistance:'Honour Resistance',SanctumRevealExtraRoomEachFloor:'Rooms revealed',
    LocalIncreasedPhysicalDamagePercentAndAccuracyRating:'Physical damage % + accuracy',
    MovementVelocity:'Movement speed',IncreasedLife:'Maximum life',IncreasedMana:'Maximum mana'
 };
 if(ownLabel(labels,row.family))return labels[row.family];
 const s=text.replace(/^(?:[+-]?(?:\([0-9.–]+\)|[0-9.]+)%?(?: metres)?\s+)(?:increased |to |more )?/i,'').replace(/^Adds (?:\([0-9.–]+\)|[0-9.]+) to (?:\([0-9.–]+\)|[0-9.]+) /i,'Flat ');
 return cap(s||text)+(row.text.includes('\n')?' +':'');
}
function ownLabel(obj,key){return Object.prototype.hasOwnProperty.call(obj,key)}
function cell(row,up){
 if(!row)return el('div','already',up?'Highest available':'Not unlocked');
 let first=row.text.split('\n')[0];
 return make('div',up?'upgrade':'',sm((up?'At iLvl ':'From iLvl ')+row.level+' · '+rankText(row)),el('span','',first));
}
function familyBlock(row,level){
 const list=make('details','family',make('summary','',make('div','',el('b','',familyTitle(row.top)),sm(cap(row.top.side)+' · '+row.list.length+(row.list.length===1?' band':' bands'))),cell(row.here,false),cell(row.next,true)));
 const ladder=el('div','levels');
 for(const z of row.list){
   const state=z===row.here?'current':z.level<=level?'':'locked';
   ladder.append(make('div','tier '+state,el('strong','',rankText(z)+' · iLvl '+z.level),el('span','',z.name||cap(z.side)),el('span','',z.text)));
 }
 list.append(ladder);return list;
}
function filter(){
 const rows=$('rows');
 if(!active)return;
 const q=api.norm($('stat').value),side=$('side').value;
 const subset=families.filter(a=>{
  if(side==='next'&&!a.next||side==='final'&&a.next||['prefix','suffix'].includes(side)&&a.top.side!==side)return false;
  return !q||a.list.some(z=>api.norm(z.name+' '+z.text+' '+familyTitle(z)+' '+z.family).includes(q));
 });
 rows.replaceChildren(...subset.map(a=>familyBlock(a,active.level)));
 if(!subset.length)rows.append(p('No ordinary family here matches. Try a shorter stat name or change the filter.','empty'));
 $('families').textContent=subset.length+' of '+families.length+' families';
}
function resetHints(){
 $('hints').hidden=true;$('hints').replaceChildren();kw=[];spot=-1;finder.removeAttribute('aria-activedescendant');finder.setAttribute('aria-expanded','false');
}
function browse(name,level,pin=[]){
 resetHints();
 const n=api.lookupBase(name);
 if(!n||!Number.isInteger(level)||level<1||level>100){
  $('baseSummary').replaceChildren(make('div','notice',p(!n?'Pick an exact English base name. Only released bases with an ordinary pool are included.':'Use an item level from 1 to 100.')));$('results').hidden=true;
  return;
 }
 if(!active||active.name!==n){$('stat').value='';$('side').value=''}
 finder.value=n;$('lv').value=String(level);$('results').hidden=false;
 const b=api.bases[n];
 active={name:n,level,pin};
 families=api.thresholds(n,level,pin);
 $('current').textContent='Available at iLvl '+level;
 document.querySelectorAll('[data-lv]').forEach(x=>{x.classList.toggle('on',+x.dataset.lv===level);x.setAttribute('aria-pressed',String(+x.dataset.lv===level))});
 const later=families.filter(r=>r.next),next=Math.min(...later.map(a=>a.next.level));
 const atNext=later.filter(a=>a.next.level===next);
 const h=make('div','overhead',make('div','',el('h1','',n),el('div','sub',[b.slot,b.size,'Item level '+level].filter(Boolean).join(' · '))),
    badge((families.length-later.length)+' / '+families.length+' families fully unlocked','ok'));
 const text=atNext.length?'At item level '+next+' · '+atNext.slice(0,2).map(a=>familyTitle(a.next)).join(' and ')+(atNext.length>2?' + '+(atNext.length-2)+' more':''):'No higher ordinary band remains';
 const expl=make('div','slate',title(text),
  p('Choose a row to see its complete ladder. This is a level check only. Drop conditions, crafting methods, occupied slots and market value are separate.','quiet'));
 if(b.implicit)expl.append(p('Base implicit · '+b.implicit,'quiet'));
 if(['Relic','Tablet','Waystone'].includes(b.slot))expl.append(p(b.slot==='Relic'?'Match the same footprint and relic type. One magic prefix and one suffix can fit. Some tiers overlap or repeat. Check the affix name.':'Only the modifier families for this base are shown. Map rewards are not evaluated.','quiet'));
 $('baseSummary').replaceChildren(h,expl);
 filter();
}
function repaint(keep=false){
 const name=finder.value.trim();
 browse(name,Number($('lv').value),keep&&api.lookupBase(name)===active?.name?active.pin:[]);
}
function hints(){
 resetHints();
 const q=api.norm(finder.value);
 const list=[...Object.keys(api.bases)].map(n=>{
   const term=api.norm(n);return [n,term===q?0:term.startsWith(q)?1:term.includes(q)?2:api.norm(api.bases[n].slot).includes(q)?3:9];
 }).filter(([,v])=>v!==9).sort((a,b)=>a[1]-b[1]).slice(0,15);
 const h=$('hints');h.hidden=false;finder.setAttribute('aria-expanded','true');
 for(const [name] of list){
   let b=button(name,()=>browse(name,Number($('lv').value)));
   b.id='hint'+kw.length;b.setAttribute('role','option');b.append(sm(api.bases[name].slot));h.append(b);kw.push({b,name});
   b.onmousedown=e=>e.preventDefault();
 }
 if(!kw.length)h.append(p('No matching base','help'));
}
finder.oninput=()=>{hints();$('results').hidden=true;$('baseSummary').replaceChildren()};
finder.onfocus=()=>{finder.select()};
finder.onkeydown=e=>{
 if(e.key==='Escape'){resetHints();return}
 if(e.key==='Enter'){e.preventDefault();if(spot>=0)kw[spot].b.click();else if(!api.lookupBase(finder.value)&&kw.length===1)kw[0].b.click();else repaint();return}
 if(!['ArrowDown','ArrowUp'].includes(e.key))return;
 e.preventDefault();if(!kw.length)hints();if(!kw.length)return;
 spot=spot<0?(e.key==='ArrowDown'?0:kw.length-1):(spot+(e.key==='ArrowDown'?1:-1)+kw.length)%kw.length;
 kw.forEach(({b},i)=>{b.classList.toggle('active',i===spot);b.setAttribute('aria-selected',String(i===spot))});
 finder.setAttribute('aria-activedescendant',kw[spot].b.id);kw[spot].b.scrollIntoView({block:'nearest'});
};
document.addEventListener('click',e=>{if(!e.target.closest('.find'))resetHints()});
document.addEventListener('focusin',e=>{if(!e.target.closest('.find'))resetHints()});
$('see').onclick=()=>repaint(true);
$('lv').oninput=()=>repaint(true);
$('lv').onkeydown=e=>{if(e.key==='Enter')repaint(true)};
$('stat').oninput=filter;$('side').onchange=filter;
document.querySelectorAll('[data-lv]').forEach(b=>b.onclick=()=>{$('lv').value=b.dataset.lv;repaint(true)});
for(const [n,lv] of [['Gemini Bow',81],['Drakeskin Boots',81],['Withered Wand',74],['Emerald',22],['Urn Relic',79],['Amphora Relic',73],['Coffer Relic',77]]){
 $('jump').append(button(n,()=>browse(n,lv)));
}
demo(0);
})();
