"""Build a small data-only supplement. The real Sidekick parser decides what is missing."""
import html
import json
import re
import zipfile
from shared import (UNIQUE_FEEDS, UNIQUE_INDEX, digest, load, public,
                    require, sha, store, utc)


TABLE='Sidekick add-on/Plugin/UniqueSupplement.json'
FIELDS=('Name','Base','Class','Category')
GROUPS={
    'Weapons':('weapon',{'Bow','Crossbow','Two Hand Sword','Talisman','Wand','Staff','Two Hand Mace',
                         'Dagger','Spear','Sceptre','One Hand Sword','Quarterstaff','One Hand Mace','Flail','Axe',
                         'One Hand Axe','Two Hand Axe','Claw','Trap','TrapTool'}),
    'Armours':('armour',{'Quiver','Body Armour','Gloves','Boots','Shield','Helmet','Focus'}),
    'Accessories':('accessory',{'Belt','Amulet','Ring'}),
    'Flasks':('flask',{'Flask'}),
    'Charms':('flask',{'Charm'}),
    'Jewels':('jewel',{'Jewel'}),
}


def label(text):
    return (isinstance(text,str) and 0<len(text)<=112 and text==text.strip() and
            all(c.isalpha() or c.isdecimal() or c in " ,.'-" for c in text))


def key(row):
    return row['Name'],row['Base']


def verified_slug(name,basis):
    return re.sub("[^a-z0-9 -]","",(name+' '+basis).lower()).replace(' ','-')


def validated(rows):
    require(isinstance(rows,list) and len(rows)<=5000,'Invalid size of the unique catalogue.')
    result={}
    for row in rows:
        require(isinstance(row,dict) and set(FIELDS)<=set(row)<=set(FIELDS+("DetailsId",)) and all(label(row[f]) for f in FIELDS)
                and ("DetailsId" not in row or row["DetailsId"]==verified_slug(*key(row)))
                and row['Category'] in {v[0] for v in GROUPS.values()} and key(row) not in result,
                'Invalid or duplicate unique identity.')
        result[key(row)]=row
    return result


def read_sources(fetch):
    evidence={}
    def get(url):
        data=fetch(url)
        require(0<len(data)<=8_000_000,'Unexpected unique source size.')
        evidence[url]=digest(data)
        return data.decode('utf-8-sig')
    text=get(UNIQUE_INDEX)
    matches=re.findall(r'<span class="uniqueName">([^<>]+)</span>\s*<span class="uniqueTypeLine">([^<>]+)</span>',text)
    index={(html.unescape(n),html.unescape(b)) for n,b in matches}
    require(350<=len(index)<=5000,'The unique index is incomplete. Kept the last checked supplement.')
    market={}
    for group,url in UNIQUE_FEEDS.items():
        rows=json.loads(get(url))['lines']
        require(isinstance(rows,list) and 0<len(rows)<=5000,'Incomplete '+group+' unique data.')
        for item in rows:
            n,b=item.get('name'),item.get('baseType')
            if not n or not b:
                continue
            require(isinstance(n,str) and isinstance(b,str) and item.get('itemId')==n+' '+b,
                    'Unrecognized trade identity in '+group+'.')
            slug=item.get('detailsId')
            if item.get('variant') or item.get('corrupted') is not False or slug!=verified_slug(n,b):
                slug=None
            require(market.setdefault((n,b),(group,slug))==(group,slug),'Conflicting unique categories or IDs.')
    require(550<=len(market)<=5000,'Market catalogue is incomplete. Kept the last checked supplement.')
    return market,index,evidence


def stock_classes(bases):
    names={}
    for row in bases:
        names.setdefault(row.get('name'),set()).add(row.get('itemClassId'))
    return {name:next(iter(ids)) for name,ids in names.items() if name and len(ids)==1}


def candidates(market,index,data,classes,previous,native=None):
    result=validated(previous)
    skipped=[]
    for (name,basis),(group,details) in sorted(market.items()):
        short=re.sub('^Rune(forged|mastered) ','',basis)
        kind=data['bases'].get(basis,data['bases'].get(short,{})).get('type')
        cat,allowed=GROUPS[group]
        if kind=='Flask':
            kind_id='ManaFlask' if 'Mana' in basis else 'LifeFlask'
        else:
            kind_id={'Quarterstaff':'Warstaff','Charm':'UtilityFlask'}.get(kind,kind)
        # A newly introduced base can be absent from the pinned roll catalogue.
        # Sidekick can independently establish its class without inventing rolls.
        if not kind and native:
            kind_id=native.get(basis) or native.get(short)
            kind={'LifeFlask':'Flask','ManaFlask':'Flask','Warstaff':'Quarterstaff',
                  'UtilityFlask':'Charm'}.get(kind_id,kind_id)
        cls=classes.get(kind_id)
        # The full name AND base are always taken together from the trade feed.
        # Only the independent item index may omit the transformation prefix.
        if not (label(name) and label(basis) and label(cls) and kind in allowed and
                ((name,short) in index or (name,basis) in index or name+'|'+basis in data['uniques'])):
            if (name,basis) not in result:
                skipped.append([name[:112],basis[:112]])
            continue
        row=dict(Name=name,Base=basis,Class=cls,Category=cat)
        previous=result.get((name,basis))
        require(not previous or all(previous[k]==v for k,v in row.items()),'An existing unique changed class. Review it first.')
        if details:
            row['DetailsId']=details
        result[name,basis]=row
    # A thin market cannot remove a verified record. Only an exact successful
    # stock parse AND trade request for the old pair can do that.
    return [result[k] for k in sorted(result)],skipped


def prepare(source,inputs,stock,work,fetch=public):
    catalogue=inputs/'Data/catalogue.json'
    require(sha(catalogue)==load(source/'build-inputs.json')['Data/catalogue.json'],'Catalogue digest changed.')
    data=load(catalogue)
    with zipfile.ZipFile(stock) as bundle:
        classes={r['id']:r['name'] for r in json.loads(bundle.read('current/_data/poe2/en/item-classes.json'))}
        native=stock_classes(json.loads(bundle.read('current/_data/poe2/en/base-items.json')))
    market,index,evidence=read_sources(fetch)
    previous=load(source/TABLE)
    casefile=work/'UniqueCases.json'
    rows,skipped=candidates(market,index,data,classes,previous,native)
    require(len(rows)>=550 and len(rows)>=.90*len(market),'Too few independently verified unique identities.')
    validated(rows)
    store(casefile,rows)
    return dict(at=utc(),sources=evidence,identities=sha(casefile),scanned=len(rows),unconfirmed=skipped,
                references=len(index),previous=sha(source/TABLE))


def apply(source,work,info):
    file=work/'UniqueCases.json'
    require(sha(file)==info['identities'] and sha(source/TABLE)==info['previous'],'Unique inputs changed during the probe.')
    rows=load(file)
    scan=load(work/'UniqueCases.json.scan')
    offsets=scan['missing']
    require(isinstance(offsets,list) and all(type(i) is int and 0<=i<len(rows) for i in offsets)
            and sorted(set(offsets))==offsets and all(type(scan[f]) is int and scan[f]>=0 for f in ('incorrect','unreadable'))
            and len(offsets)==scan['incorrect']+scan['unreadable'],'Invalid native unique scan.')
    require(len(offsets)<=len(rows)*.25,'The publisher parser changed substantially. Review the scan before pairing.')
    current=validated(load(source/TABLE))
    requested=validated(rows)
    require(current.keys()<=requested.keys(),'A previously checked identity was omitted.')
    needed=[rows[i] for i in offsets]
    replacement=validated(needed)
    info.update(unreadable=scan['unreadable'],incorrect=scan['incorrect'],supplemented=len(needed),
                added=sorted(replacement.keys()-current.keys()),retired=sorted(current.keys()-replacement.keys()))
    store(source/TABLE,needed)
    info['table']=sha(source/TABLE)
    return info
