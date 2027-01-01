"""Verify the publisher build and repin an isolated source copy. Never touch the player folder."""
import hashlib
from partner_trust import trusted
import json
from pathlib import Path
import re
import shutil
from urllib.parse import quote
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo
from shared import (API, ASSET, PARTNER, SDK, STOCK, api, asset, digest, encode,
                    load, plain, public, read, require, sha, stable, store, version)

PREFIX = 'Sidekick add-on/Vendor/Source/'
ITEMS = 'src/Sidekick.Modules.Items/'
GEN = 'src/Sidekick.Localization.Generators/'
VERIFY = 'Sidekick add-on/Verification/'
TREE = 'Research/side-tree.json'
# These patches replace complete method bodies. Never silently discard a new implementation.
SECTIONS = {
    ITEMS+'Trade/Filters/FiltersComponent.razor': ('        Filters.Clear();','        await base.OnParametersSetAsync();'),
    ITEMS+'Trade/TradeService.cs': ('    public async Task SearchItems(', '    public async Task LoadMoreItems(')
}


def proof(tag):
    version(tag[1:], True)
    commit = api(PARTNER,'commits/'+tag)
    revision = commit['sha']
    require(re.fullmatch('[a-f0-9]{40}',revision),'Invalid Sidekick revision.')
    return commit, api(PARTNER,'git/trees/'+revision+'?recursive=1')


def subset(tree):
    selected = {}
    names = set()
    for f in tree['tree']:
        path = f['path']
        if not (path.startswith((ITEMS,GEN)) or path=='LICENSE') or f['type']=='tree':
            continue
        require(f['type']=='blob' and f['mode']=='100644' and 0 < f['size'] < 4_000_000
                and re.fullmatch('[a-f0-9]{40}',f['sha'])
                and re.fullmatch('[A-Za-z0-9._/-]+',path) and path.lower() not in names
                and all(x not in ('','.','..') and not x.endswith('.') for x in path.split('/'))
                and (path=='LICENSE' or Path(path).suffix in ('.cs','.csproj','.razor','.resx')),
                'Review upstream source layout for '+path)
        selected[path] = f
        names.add(path.lower())
    require('LICENSE' in selected and len(selected)>100,'Incomplete Sidekick source tree.')
    return selected


def source_id(files):
    return digest('\n'.join(sorted(k+':'+f['sha'] for k,f in files.items() if k!='LICENSE')).encode())


def verify_bytes(body, f):
    value = hashlib.sha1(f'blob {len(body)}\0'.encode()+body).hexdigest()
    require(len(body)==f['size'] and value==f['sha'], 'Git blob mismatch for '+f['path'])
    return body


def fetch_source(revision, f):
    url = 'https://raw.githubusercontent.com/'+PARTNER+'/'+revision+'/'+quote(f['path'])
    return verify_bytes(public(url,limit=4_000_000), f)


def section(data, edges):
    s = data.decode('utf-8-sig').replace('\r\n','\n')
    left,right = edges
    require(s.count(left)==1 and right in s[s.index(left):], 'An integration boundary moved.')
    return s[s.index(left):s.index(right,s.index(left))]


def checked_sources(old_tree, tree, old, revision, fetch=fetch_source):
    before, after = subset(old_tree), subset(tree)
    require(set(before)==set(after), 'The Items or generator file list changed. Review additions and removals.')
    changed = []
    for name, f in after.items():
        prev = before[name]
        body = verify_bytes(old[PREFIX+name], prev)
        if prev['sha']==f['sha']:
            continue
        require(name.startswith(ITEMS), 'Review the changed upstream generator or licence before compiling.')
        updated = verify_bytes(fetch(revision,f),f)
        if name in SECTIONS:
            require(section(body, SECTIONS[name])==section(updated, SECTIONS[name]),
                    'Sidekick changed a method that Facet replaces in '+name+'. Review this integration first.')
        if name.endswith('.csproj'):
            # The upstream MSBuild file is never executed. Facet supplies its own project and references.
            require(b'<TargetFramework>net10.0</TargetFramework>' in updated,
                    'Review the Sidekick target framework.')
        old[PREFIX+name] = updated
        changed.append(name)
    return sorted(changed)


def verify_publisher(rel, commit, tree, archive, pub, prev, baseline):
    sk = stable(rel,True)
    pinned = pub['release'].split('/v')[-1]
    require(version(sk,True)>=version(pinned,True), 'Sidekick version went backwards.')
    file = asset(rel,ASSET,True)
    revision = commit['sha']
    signature = commit['commit']['verification']
    require(re.fullmatch('[0-9a-f]{40}',revision) and commit['url']==API+PARTNER+'/commits/'+revision
            and re.fullmatch('[0-9a-f]{40}',commit['commit']['tree']['sha'])
            and not tree['truncated'] and tree['sha']==revision
            and tree['url']==API+PARTNER+'/git/trees/'+revision,
            'An official tag commit and its complete recursive tree are required.')
    require(archive.stat().st_size==file['size'] and 'sha256:'+sha(archive)==file['digest'],
            'Official Sidekick Windows SHA-256 or size mismatch.')
    require('sha256:'+sha(baseline)==pub['digest'], 'Wrong local Sidekick baseline.')
    with ZipFile(archive) as z, ZipFile(baseline) as original:
        require(len(z.infolist())==959 and len(set(z.namelist()))==959
                and set(z.namelist())==set(original.namelist())
                and sum(i.file_size for i in z.infolist())<1_500_000_000
                and all(not i.flag_bits & 1 and not i.is_dir() for i in z.infolist()), 'Review new upstream packaging.')
        deps=json.loads(z.read('current/Sidekick.deps.json').decode('utf-8-sig'))
        web='Sidekick.Web/'+sk
        require(web in deps['libraries'] and
                deps['targets'][deps['runtimeTarget']['name']][web]['dependencies']['Sidekick.Modules.Items']=='1.0.0',
                'Review Sidekick Web and Items compatibility.')
        for name,ver in (('Sidekick.dll',sk),('Sidekick.Web.dll',sk),('Sidekick.Modules.Items.dll','1.0.0')):
            require((ver+'+'+revision).encode('utf-16le') in z.read('current/'+name),
                    'Publisher commit mismatch for '+name)
        module=digest(z.read('current/Sidekick.Modules.Items.dll'))
    info=dict(source=commit['url'],sha=revision,verification=signature['verified'],reason=signature['reason'],tree=commit['commit']['tree']['sha'],
              module=module,inputs=source_id(subset(tree)))
    data=dict(release=rel['html_url'],url=file['browser_download_url'],name=ASSET,digest=file['digest'],
              bytes=file['size'],matched=True)
    require(trusted(info,data), 'Unsigned or unverified Sidekick revision. Review this exact source and Windows release first.')
    if sk==pinned:
        require(pub==data and prev==info, 'A released Sidekick version changed in place.')
    else:
        require(prev['sha']!=revision and pub['digest']!=data['digest'], 'A new tag reused the old build.')
    return data,info


def replace(path, changes):
    body=plain(path).read_bytes()
    for before,after in changes.items():
        require(before.encode() in body,'Expected version pin missing in '+path.name)
        body=body.replace(before.encode(),after.encode())
    store(path,body)


def kit_data(source,kit):
    pins=load(source/'build-inputs.json')
    require(sha(kit) in read(source/'Restore-Inputs.ps1'), 'Build kit differs from source pin.')
    with ZipFile(kit) as z:
        require(set(z.namelist())==set(pins)-{STOCK,SDK} and len(z.infolist())==len(pins)-2
                and sum(i.file_size for i in z.infolist())<180_000_000,'Unexpected kit structure.')
        data={n:z.read(n) for n in z.namelist()}
        for n,b in data.items():
            require(digest(b)==pins[n], 'Wrong pinned kit member '+n)
    return data


def repin(source, kit, output, old_archive, new_archive, rel, commit, tree):
    """Only writes to a disposable clone. Publication is a separate, interactive step."""
    prev=load(source/VERIFY/'Upstream.json')
    orig=load(source/VERIFY/'Publisher.json')
    pub, proof=verify_publisher(rel,commit,tree,new_archive,orig,prev,old_archive)
    data=kit_data(source,kit)
    prior=json.loads(data[TREE].decode('utf-8-sig'))
    require(prior['sha']==prev['sha'] and source_id(subset(prior))==prev['inputs'], 'Baseline source mismatch.')
    changed=checked_sources(prior,tree,data,proof['sha'])
    if orig==pub:
        shutil.copyfile(kit,output)
        return changed
    data[TREE]=encode(tree)
    with ZipFile(output,'x',ZIP_DEFLATED) as z:
        for name,body in sorted(data.items()):
            z.writestr(ZipInfo(name,(2020,1,1,0,0,0)),body,compress_type=ZIP_DEFLATED,compresslevel=9)
    oldsk=orig['release'].split('/v')[-1]
    newsk=stable(rel,True)
    oldhash,newhash=orig['digest'][7:],pub['digest'][7:]
    pins=load(source/'build-inputs.json')
    require(pins[STOCK].lower()==oldhash,'Old Windows archive pin mismatch.')
    for n,b in data.items():
        pins[n]=digest(b)
    pins[STOCK]=newhash
    store(source/'build-inputs.json',pins)
    store(source/VERIFY/'Publisher.json',pub)
    store(source/VERIFY/'Upstream.json',proof)
    for name in ('Source/PairControl.cs','Build/Share/Audit.py','Build/Share/Build.ps1','Build/Share/Extract.ps1',
                 'Build/Share/Start here.html','Build/Share/package.py','Sidekick add-on/Build/Module.csproj.template',
                 'Sidekick add-on/Build/package.py','README.md'):
        replace(source/name,{oldsk:newsk})
    replace(source/'Restore-Inputs.ps1',{oldsk:newsk,sha(kit):sha(output)})
    replace(source/'Build/Share/Audit.py',{oldhash.upper():newhash.upper()})
    replace(source/'Build/Share/package.py',{prev['module'].upper():proof['module'].upper()})
    replace(source/'Sidekick add-on/Build/vendor.py',{oldhash:newhash})
    replace(source/'Sidekick add-on/Build/package.py',{oldhash:newhash,prev['sha']:proof['sha']})
    replace(source/'Sidekick add-on/Build/stage.py',{prev['sha']:proof['sha']})
    replace(source/'docs/BUILD.md',{'[Sidekick '+oldsk+']('+orig['release']+')':'[Sidekick '+newsk+']('+pub['release']+')',
                                   prev['sha']:proof['sha']})
    kit_data(source,output)
    return changed
