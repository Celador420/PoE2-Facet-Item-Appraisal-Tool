from pathlib import Path
import hashlib,zipfile,json,os,sys
app = Path(__file__).resolve().parents[2]
r=Path(sys.argv[1]).resolve()
v=r/'Verification'
def check(result, what):
    if not result: raise ValueError(what)
check(r.parent==app/'Verification' and r.name.startswith('Share-'), 'Unknown location')
m=json.loads((r/'manifest.json').read_text('utf-8-sig'))
def digest(d):return hashlib.sha256(d).hexdigest().upper()
check(m['release']=='Sidekick-Facet-0.6.0-SK2026.12.7-Windows-x64.zip','archive name')
arc=r/m['release']
check(arc.parent==r and digest(arc.read_bytes())==m['sha256'],'archive hash')
pub=app/'Packages/Sidekick-windows-x64-Portable.zip'
check(digest(pub.read_bytes())=='50A1A3C417F83C88C62E9E4781281F6B081D7D3904793BAF1B4499B6F39EE995','publisher digest')
with zipfile.ZipFile(arc) as z, zipfile.ZipFile(pub) as official:
    prefix='Sidekick + Facet/'
    ed='Files/Sidekick add-on/Edition/'
    check(len(z.infolist())==len(m['entries'])==len(set(z.namelist()))==1451,'file count')
    hashes=dict((l[66:],l[:64]) for l in z.read(prefix+'Files/Checksums.sha256').decode().splitlines())
    check(len(hashes)==1450,'package manifest')
    edition=dict((l[66:],l[:64]) for l in z.read(prefix+ed+'Facet.local.txt').decode().splitlines())
    check(len(edition)==956,'edition manifest')
    same=0
    for n,wanted in m['entries'].items():
        parts=set(n.lower().split('/'))
        check(not parts.intersection({'local','cookies','profile','history','userdata','user data','cache','preferences','settings.json','logs','research','verification','packages','client.txt','webview2'}),n)
        check(not n.lower().endswith(('.runtimeconfig.dev.json','.log','.pdb','.db','.sqlite','.bak')) and '.exe.webview2/' not in n.lower(),n)
        data=z.read(prefix+n); real=digest(data);check(real==wanted,n)
        if n!='Files/Checksums.sha256':check(hashes[n]==real,n)
        if n.startswith(ed) and n!=ed+'Facet.local.txt':
            short=n[len(ed):];check(edition[short]==real,short)
            if short not in ('Sidekick.Modules.Items.dll','Sidekick.LICENSE.txt'):
                check(data==official.read('current/'+short),short)
                same+=1
        if n in ('Files/Facet/Facet.dll',ed+'Sidekick.Modules.Items.dll','Sidekick + Facet.exe','Files/Facet/Facet.exe','Uninstall Facet.exe'):
            for s in [str(app),str(Path.home()),str(r)]:
                check(all(s.lower().encode(encoding) not in data.lower() for encoding in ['utf-8','utf-16le']),n)
        if n in ('Start here.html','Files/Facet/Data/Guide.html','Files/Facet/Data/Notices.txt'):
            check(b'2026.12.7' in data and b'2026.12.4' not in data,n)
            check(b'0.6.0' in data and b'1.0.0.5.2' in data and b'1.0.0.4.3' not in data, 'wrong version '+n)
            if n.endswith('.html'):
                check(b'from your desktop' not in data and b'once from the desktop' not in data and b'Sidekick + Facet.exe' in data, 'portable instructions '+n)
            if n.endswith('Notices.txt'):
                check(data.endswith((app/'Data/Notices.txt').read_bytes().decode('utf-8-sig').encode('utf-8')), 'missing original notices')
    check(same==954,'unexpected number of upstream files')
    dll=z.read(prefix+'Files/Facet/Facet.dll')
    for name in ['manifest','crafting','patterns','variants','options','examples']:
        check((app/'Catalogues/Data'/(name+'.json')).read_bytes() in dll,name)
    check(z.read(prefix+ed+'Sidekick.Modules.Items.dll')==(r/'Sidekick add-on/Tests/bin/Release/net10.0/Sidekick.Modules.Items.dll').read_bytes(),'module')
    reports=json.loads((app/'Build/Share/Regression.json').read_text('utf-8'))
    check(len(reports)==9,'Missing regression pins')
    for s,pin in reports.items():check(digest((v/s).read_bytes()).lower()==pin,s)
print(m['release'],m['sha256'],'all files matched')
(v/'File checks.txt').write_text('1451 ZIP members and CRCs verified, including 1450 internal checksums and all 956 edition manifest entries.\n954 release files identical to the official package. Modified module identical to the portable test binary.\nAll six catalogue files verified within the portable DLL. Nine regression reports reproduced.\nVersion labels checked on all three documents. No local IPv4 file, local cache, user profile or logs. Custom binaries contain no local workspace or user path.\n')
(v/'Archive.sha256').write_text(m['sha256']+'  '+m['release']+'\n')
