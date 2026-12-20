"""Review a Windows partner release locally, then repin only source-compatible versions.
No downloads, installations or publication. Supply the official GitHub release,
verified commit, recursive tree and Windows x64 portable archive. A new source set
needs a code review and updated build kit, not an automatic merge.
"""
import argparse, hashlib, json, re, zipfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
def require(ok,why):
    if not ok: raise ValueError(why)
def digest(b):return hashlib.sha256(b).hexdigest()
def load(p):return json.loads(Path(p).read_bytes().decode('utf-8-sig'))
def subset(tree):
    return sorted(x['path']+':'+x['sha'] for x in tree['tree'] if x['type']=='blob' and
        x['path'].startswith(('src/Sidekick.Modules.Items/','src/Sidekick.Localization.Generators/')))
def main():
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ['release','commit','tree','archive','kit']:parser.add_argument(name,type=Path)
    parser.add_argument('--apply',action='store_true')
    a=parser.parse_args()
    rel=load(a.release); com=load(a.commit); tree=load(a.tree)
    tag=rel['tag_name']; base='https://github.com/Sidekick-Poe/Sidekick/releases/'
    require(re.fullmatch(r'v20\d\d\.\d{1,2}\.\d+',tag) and rel['html_url']==base+'tag/'+tag and not rel['draft'] and not rel['prerelease'],'Use a stable official release')
    name='Sidekick-windows-x64-Portable.zip'
    asset,=[x for x in rel['assets'] if x['name']==name]
    url=base+'download/'+tag+'/'+name
    sha=digest(a.archive.read_bytes())
    require(asset['browser_download_url']==url and asset['digest']=='sha256:'+sha and a.archive.stat().st_size==asset['size'],'Publisher digest or size mismatch')
    proof=com['commit']['verification']
    require(proof['verified'] and proof['reason']=='valid' and tree['sha']==com['sha'] and not tree['truncated'],'Need the verified commit and matching complete tree')
    api='https://api.github.com/repos/Sidekick-Poe/Sidekick/'
    require(re.fullmatch('[a-f0-9]{40}',com['sha']) and com['url']==api+'commits/'+com['sha']
            and tree['url']==api+'git/trees/'+com['sha'],'Use the official commit and recursive tree from the release commit')
    pins=load(root/'build-inputs.json')
    oldtree=a.kit/'Research/side-tree.json'
    require(digest(oldtree.read_bytes())==pins['Research/side-tree.json'],'Kit inventory mismatch')
    files=subset(tree)
    require(files and files==subset(load(oldtree)),'Item sources changed. Review the upstream changes and refresh the kit.')
    with zipfile.ZipFile(a.archive) as z:
        require(len(z.infolist())==959,'New packaging layout')
        deps=json.loads(z.read('current/Sidekick.deps.json').decode('utf-8-sig'))
        require('Sidekick.Web/'+tag[1:] in deps['libraries'],'Wrong version in Windows runtime')
        for assembly,version in [('Sidekick.dll',tag[1:]),('Sidekick.Web.dll',tag[1:]),('Sidekick.Modules.Items.dll','1.0.0')]:
            content=z.read('current/'+assembly)
            require((version+'+'+com['sha']).encode('utf-16le') in content,'Release commit mismatch in '+assembly)
        mod=digest(z.read('current/Sidekick.Modules.Items.dll'))
    here=root/'Sidekick add-on/Verification'
    orig=load(here/'Publisher.json')
    prior=load(here/'Upstream.json')
    oldver=orig['release'].split('/v')[-1]
    require(tuple(map(int,tag[1:].split('.')))>=tuple(map(int,oldver.split('.'))),'Refusing a downgrade')
    oldmod=prior['module']
    if tag[1:]==oldver:
        require(orig['digest']=='sha256:'+sha and prior['sha']==com['sha'] and oldmod==mod,'Changed release under the same tag')
    print(tag,sha,len(files),'source files compatible. A complete build and test are still required.')
    if not a.apply:return
    ops={oldver:tag[1:],orig['digest'][7:]:sha,orig['digest'][7:].upper():sha.upper(),
         prior['sha']:com['sha'],oldmod.upper():mod.upper()}
    # Keep historical guide literals, tests, docs, and unrelated work intact.
    paths=['build-inputs.json','Restore-Inputs.ps1','Source/PairControl.cs',
        'Build/Share/Audit.py','Build/Share/Build.ps1','Build/Share/Extract.ps1',
        'Build/Share/Start here.html','Build/Share/package.py',
        'Sidekick add-on/Build/Module.csproj.template','Sidekick add-on/Build/package.py',
        'Sidekick add-on/Build/stage.py','Sidekick add-on/Build/vendor.py']
    updates={}
    for s in paths:
        f=root/s
        require(f.resolve()==f and f.is_file(),'Missing or redirected file '+s)
        before=after=f.read_bytes()
        require(any(old.encode() in before for old in ops),'Review changed pins in '+s)
        for old,new in ops.items():after=after.replace(old.encode(),new.encode())
        if before!=after:updates[f]=after
    publisher=dict(release=rel['html_url'],url=url,name=name,digest=asset['digest'],bytes=asset['size'],matched=True)
    source=dict(source='https://api.github.com/repos/Sidekick-Poe/Sidekick/commits/'+com['sha'],sha=com['sha'],
        verification=True,reason='valid',tree=com['commit']['tree']['sha'],module=mod,inputs=digest('\n'.join(files).encode()))
    for f,obj in [('Publisher.json',publisher),('Upstream.json',source)]:
        target=here/f
        require(target.resolve()==target,'Redirected manifest')
        data=(json.dumps(obj,indent=2)+'\n').encode()
        if data!=target.read_bytes():updates[target]=data
    for path,data in updates.items():path.write_bytes(data)
    print(len(updates),'reviewed files updated. Rebuild and test the pair before publishing.')
if __name__=='__main__':main()
