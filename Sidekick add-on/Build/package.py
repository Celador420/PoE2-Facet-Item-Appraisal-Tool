"""Deploy a separate Windows x64 edition. Never write into the publisher's installed copy."""
from pathlib import Path, PurePosixPath
import datetime, hashlib, json, zipfile, re, sys, os

root=Path(__file__).resolve().parents[1]
folder=root/'Edition'
manifest=folder/'Facet.local.txt'
verify=root/'Verification'
official=json.loads((verify/'Publisher.json').read_text('utf-8-sig'))
archive=root.parent/'Packages'/official['name']
mod='Sidekick.Modules.Items.dll'
module=root/'Build/Module/bin/Release/net10.0'/mod
publisher_digest='0baa42ed2e5f8e437f5b0f2bde9edacbb7b19221e39201d9458a95eb9eac8d37'
source='43687217a31059adf127b0364c849af61951a457'
def sha(data):
    return hashlib.sha256(data).hexdigest().upper()
def filehash(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest().upper()
def check(ok,why):
    if not ok: raise RuntimeError(why)
def logtext(path):
    b=path.read_bytes()
    return b.decode('utf-16' if b[:2] in (b'\xff\xfe',b'\xfe\xff') else 'utf-8-sig')
check(sys.version_info>=(3,11),'Python 3.11+ required')
check(archive.resolve().parent==root.parent/'Packages' and official['matched'] and official['digest']=='sha256:'+publisher_digest and filehash(archive).lower()==publisher_digest,'publisher ZIP digest mismatch')
proof=json.loads((verify/'Upstream.json').read_text(encoding='utf-8-sig'))
sys.path.insert(0,str(root.parent/'Build/Partner'))
from partner_trust import trusted
check(proof['sha']==source and trusted(proof,official),'unknown source')
bridge=logtext(verify/'Bridge.log')
check('160 passed, 0 failed' in bridge and 'PASS listing evidence' in bridge and 'PASS failure handling' in bridge and 'PASS manual editor' in bridge and 'PASS editor replay linked' in bridge and 'PASS nine Spirits' in bridge and 'PASS 485 checks' in bridge and 'PASS serialized queries' in bridge and 'PASS rejected filter' in bridge and 'PASS Ritual' in bridge and '79.Price' in bridge, 'run integration checks first')
new_module=module.read_bytes()
check(new_module==(root/'Tests/bin/Release/net10.0'/mod).read_bytes(),'different module in test harness')
check(folder.resolve()==folder and not folder.is_symlink(),'unexpected output folder')
check(not folder.exists() or manifest.is_file(),'refusing to alter an unfamiliar directory')
def deploy(p,data):
    check(p.resolve().is_relative_to(folder) and p.resolve()==p and not p.is_symlink(),'unexpected destination '+str(p))
    if p.is_file() and sha(data)==filehash(p): return
    if '--verify' in sys.argv: raise RuntimeError('missing or changed member '+str(p))
    p.parent.mkdir(parents=True,exist_ok=True)
    tmp=p.with_name(p.name+'.facet-new')
    with tmp.open('xb') as f:f.write(data)
    check(sha(data)==filehash(tmp),'write error in '+str(p))
    os.replace(tmp,p)
entries={}
unchanged=0
excluded=[]
with zipfile.ZipFile(archive) as z:
    for m in z.infolist():
        if m.is_dir(): continue
        if not m.filename.startswith('current/') or m.filename=='current/sq.version':
            excluded.append(m.filename)
            continue
        path=m.filename.removeprefix('current/')
        check(path and ':' not in path and '\\' not in path and not path.startswith('/') and '..' not in PurePosixPath(path).parts and path not in entries,'unexpected archive path')
        data=z.read(m)
        check(sha(data)==filehash(root/'Vendor/Stock/current'/path),'stock differs from publisher '+path)
        if path==mod:
            original=sha(data)
            data=new_module
            check(sha(data)!=original,'missing changes')
        else:
            unchanged+=1
        deploy(folder/path,data)
        entries[path]=sha(data)
check(set(excluded)=={'.portable','Sidekick.exe','Update.exe','current/sq.version'},'unknown installer layout')
license=(root/'Vendor/Source/LICENSE').read_bytes()
check(b'Dominique Alexandre' in license and b'MIT' in license, 'missing upstream license')
deploy(folder/'Sidekick.LICENSE.txt',license)
entries['Sidekick.LICENSE.txt']=sha(license)
for f,expected in entries.items():
    check(filehash(folder/f)==expected,'verification failed '+f)
lines='\n'.join(entries[f]+'  '+f for f in sorted(entries))+'\n'
deploy(manifest,lines.encode('ascii'))
check(not (folder/'Update.exe').exists() and not (folder/'sq.version').exists(),'installer files in custom edition')
deps=json.loads((folder/'Sidekick.deps.json').read_text('utf-8-sig'))
deployed=deps['targets'][deps['runtimeTarget']['name']]
check(deployed['Sidekick.Web/2026.12.9']['dependencies']['Sidekick.Modules.Items']=='1.0.0','incompatible item ABI')
stock=root/'Vendor/Stock/current'
check(filehash(stock/mod)==original,'verified upstream item module differs from pinned archive')
summary=[f'Sidekick + Facet local edition · {datetime.datetime.now().astimezone().isoformat()}',
    official['release'],f'Git commit {source}',f'SHA-256 of verified portable ZIP {publisher_digest}',
    f'{unchanged} release files copied without modification. Original binaries and the stock trade client match the archive.',
    'Unpacked current/ only. Omitted setup, shim and update metadata: '+', '.join(excluded),
    'The stock license is included. Only the item assembly was replaced locally.',
    f'Original module {original}', f'Local item module {entries[mod]}',
    f'Manifest {filehash(manifest)} · {len(entries)} hashes verified.',
    'The item module matched both the integration harness and the installed local edition. The original separate installation is independent of this build.',
    'No game, login, browser, requests to the trade site, or automation of user input.']
(verify/'Edition.txt').write_text('\n'.join(summary)+'\n',encoding='utf8')
print('\n'.join(summary[4:10]))
