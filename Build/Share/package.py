"""Assemble the paired release exclusively from verified upstream archives and named build inputs."""
from prepare import *
from vendor import verify_archives,stock_archive,sdk_archive
import zipfile,json,os
rootname='Sidekick + Facet'
filename='Sidekick-Facet-0.9.0-SK2026.12.8-Windows-x64.zip'
ed='Files/Sidekick add-on/Edition/'
def sha(b):return hashlib.sha256(b).hexdigest().upper()
def make(w):
    require(w.parent==app/'Verification' and re.fullmatch('Share-[0-9a-f]{12}',w.name),'Unrecognized checkout')
    verify_archives()
    log=w/'Verification'
    require('1008 passed, 0 failed' in (log/'Basics.log').read_text('utf-8-sig') and '95 passed, 0 failed' in (log/'Visual.log').read_text('utf-8-sig'),'Test the release first')
    require('2764 passed, 0 failed' in (log/'Catalogues.log').read_text('utf-8-sig') and '277 passed, 0 failed' in (log/'BookUI.log').read_text('utf-8-sig'),'Verify built-in reference in the portable runtime')
    ref_manifest=digest(w/'Catalogues/Data/manifest.json')
    deployed=json.loads((app/'Verification/Paired examples.json').read_text('utf-8-sig'))
    require(ref_manifest==deployed['referenceDigest'].lower() and len(deployed['checkedVariants'])==27,'Reference data changed')
    reports=json.loads((here/'Regression.json').read_text('utf-8'))
    require(len(reports)==9,'Incomplete reference reports')
    for s,pin in reports.items():
        require(pin==digest(log/s),'Regression difference '+s)
    pub=w/'publish'
    require(digest(pub/'Facet.dll')==digest(w/'Tests/bin/Release/net10.0-windows/Facet.dll'),'Facet engine differs from QA')
    mod='Sidekick.Modules.Items.dll'
    custom=(w/'Sidekick add-on/Build/Module/bin/Release/net10.0'/mod).read_bytes()
    require(custom==(w/'Sidekick add-on/Tests/bin/Release/net10.0'/mod).read_bytes(),'Module differs from QA')
    template=plain(link/'Edition/Facet.local.txt')
    # The verified development build creates this manifest. Each original is checked against the publisher ZIP below.
    require(template.is_file(),'Build and verify the edition first')
    original={s[66:]:s[:64] for s in template.read_text('ascii').splitlines()}
    require(len(original)==956,'Incomplete original manifest')
    card=plain(app/'Catalogues/Catalogue preview.html')
    require(digest(card)=='ec37b1f2b8650b3df5c3f3eb08a2ff39e0751ee790e1b2f4a9f280d4c3136bc0','Review updated offline catalogue')
    checked=json.loads((app/'Catalogues/Verification/Engine.json').read_text())
    require(checked['previewSHA256']==digest(card) and checked['examples']==27,'Catalogue verification is outdated')
    entries={}; canonical=set();maxpath=0; raw=0
    with zipfile.ZipFile(w/filename,'x',compression=zipfile.ZIP_DEFLATED,compresslevel=5) as z:
        def add(name,data,official=False):
            nonlocal raw,maxpath
            n=name.casefold()
            require(n not in canonical and not re.search(r'(^/|\\|:|//|(?:^|/)\.\.?(?:/|$)|[. ](?:/|$))',n),'Unexpected member '+name)
            require(not re.search(r'\.(pdb|lnk|cmd|ps1|py|sqlite3?|db|bak|dmp|log|config\.user|pfx|pem|key)$|(^|/)(local|cache|user data|history|cookies|webview2|research|verification|vendor|sdk|obj|bin)/|\.exe\.webview2',n),'Unexpected personal or build file '+name)
            if not official:
                require(not n.endswith('.runtimeconfig.dev.json'),'Exclude private runtime settings')
                low=data.lower()
                for word in (str(app).lower(),str(Path.home()).lower(),'file:///',str(w).lower(),'poe'+'sessid=',os.environ.get('SystemDrive','C:').lower()+'\\users\\',w.name.lower()):
                    require(word.encode() not in low and word.encode('utf-16le') not in low,'Local string in '+name)
                if n.endswith(('.dll','.exe')):
                    require(b'MPDB' not in data and data[:2]==b'MZ','Unexpected symbols or bad executable')
            canonical.add(n)
            entries[name]=sha(data)
            raw+=len(data);maxpath=max(maxpath,len(rootname)+1+len(name))
            info=zipfile.ZipInfo(rootname+'/'+name,(2026,12,17,19,50,0))
            info.create_system=0
            info.external_attr=0x20
            z.writestr(info,data,compress_type=zipfile.ZIP_DEFLATED,compresslevel=5)
        add('Sidekick + Facet.exe',(pub/'Sidekick + Facet.exe').read_bytes())
        add('Start here.html',(here/'Start here.html').read_bytes())
        add('Files/Reference/Catalogue lookup.html',card.read_bytes())
        for s in ['Facet.exe','Facet.dll','Facet.deps.json','Facet.runtimeconfig.json','Data/Facet.ico','Data/Guide.html','Data/Notices.txt','Data/catalogue.json','Data/samples.json']:
            data=(pub/s).read_bytes()
            if s.startswith('Data/'):require(data==(app/'App 0.4'/s).read_bytes(),'Mismatched installed data '+s)
            if s=='Data/Notices.txt':
                header='Sidekick + Facet 0.9.0 for Windows x64\nSidekick 2026.12.8 with a modified item module. Game data 1.0.1.2.2.\nThe included .NET runtime has separate notices in Files/Runtime.\n\n'
                data=(header+data.decode('utf-8-sig')).encode('utf-8')
            if s=='Data/Guide.html':
                html=data.decode('utf-8-sig')
                for a,b in [
                  ('Open <b>Sidekick + Facet</b> once from the desktop', 'Open <b>Sidekick + Facet.exe</b> in the extracted folder'),
                  ('For offline practice see <a href="#own">Facet alone</a>.','For offline practice see <a href="#own">Facet alone</a>. The catalogue is built in. There is also an <a href="../../Reference/Catalogue%20lookup.html">optional lookup</a> for planning.'),
                  ('The original Sidekick configuration stays separate.', 'This does not overwrite your original Sidekick shortcuts. Both copies use your existing Sidekick profile. Run one copy at a time.'),
                  ('use the combined shortcut.', 'open <b>Sidekick + Facet.exe</b> from the extracted folder.'),
                  ('<b>Facet - PoE 2 Appraisal</b> from your desktop','<b>Files → Facet → Facet.exe</b> from the extracted folder')]:
                    require(html.count(a)==1,'Guide text changed')
                    html=html.replace(a,b)
                data=html.encode('utf-8')
            add('Files/Facet/'+s,data)
        add('Files/Sidekick add-on/Sidekick + Facet.ico',(w/'Combined.ico').read_bytes())
        count=0
        with zipfile.ZipFile(stock_archive) as z0:
            for n in sorted(z0.namelist()):
                if not n.startswith('current/') or n=='current/sq.version':continue
                s=n[8:]; data=z0.read(n)
                if s==mod:
                    require(sha(data)=='83080A1D2FA17DB16A9CEC2D7C1A3E6144A25D1863BC39FD6D1E6FEF626C10D1','Module version mismatch')
                    add(ed+s,custom)
                else:
                    require(sha(data)==original[s],'Unreviewed member '+s)
                    add(ed+s,data,True);count+=1
        require(count==954,'Wrong Sidekick build')
        licence=(link/'Vendor/Source/LICENSE').read_bytes()
        require(sha(licence)==original['Sidekick.LICENSE.txt'],'Changed licence')
        add(ed+'Sidekick.LICENSE.txt',licence)
        edfiles={s[len(ed):]:d for s,d in entries.items() if s.startswith(ed)}
        require(edfiles.keys()==original.keys(),'Release manifest differs')
        add(ed+'Facet.local.txt',''.join(edfiles[n]+'  '+n+'\n' for n in sorted(edfiles)).encode('ascii'))
        print('954 publisher files verified plus rebuilt module, licence and manifest',flush=True)
        runtime=0
        with zipfile.ZipFile(sdk_archive) as kit:
            for n in sorted(kit.namelist()):
                if n.startswith(('host/fxr/10.0.16/','shared/Microsoft.NETCore.App/10.0.16/','shared/Microsoft.WindowsDesktop.App/10.0.16/')) or n in ('LICENSE.txt','ThirdPartyNotices.txt'):
                    add('Files/Runtime/'+n,kit.read(n),True)
                    runtime+=1
        require(runtime==479,'Desktop runtime version mismatch')
        sys.path.insert(0,str(app/'Build'))
        import uninstaller
        add(uninstaller.NAME,uninstaller.build(entries,portable=True))
        add('Files/Checksums.sha256',''.join(d+'  '+s+'\r\n' for s,d in sorted(entries.items())).encode('utf-8'))
    require(len(entries)==1451,'Review release count '+str(len(entries)))
    summary={'release':filename,'sha256':digest(w/filename).upper(),'compressed':(w/filename).stat().st_size,'unpacked':raw,'longestPath':maxpath,'count':len(entries),'embeddedCatalogue':ref_manifest,'optionalLookup':digest(card),'entries':entries}
    (w/'manifest.json').write_text(json.dumps(summary,indent=2),encoding='utf-8')
    print({k:v for k,v in summary.items() if k!='entries'})
if __name__=='__main__':make(Path(sys.argv[1]).resolve())
