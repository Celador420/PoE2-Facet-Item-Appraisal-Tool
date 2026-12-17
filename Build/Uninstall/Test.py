"""Run in a fresh test directory. Never use live files as removal targets."""
from pathlib import Path
import json,subprocess,sys,uuid,os,shutil,tempfile
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import uninstaller as m
def run(work=None):
    if work:
        work=Path(work).resolve()
        assert work.parent==m.ROOT/'Verification' and work.name.startswith('Share-')
        source=work/'Test Ж & 1/Sidekick + Facet'
        entries=json.loads((work/'manifest.json').read_text('utf-8-sig'))['entries']
        entries.pop(m.NAME)
        entries.pop('Files/Checksums.sha256')
        mark="Start here.html"
    else:
        source=m.ROOT
        entries=m.installed()
        mark="App 0.4/Data/Guide.html"
    lab=Path(tempfile.mkdtemp(prefix="RemoveTest-"))
    test=lab/'PoE2 Tools'/'Test Ж & Copy'
    test.mkdir(parents=True)
    for name,digest in entries.items():
        p=test/name
        p.parent.mkdir(parents=True,exist_ok=True)
        assert m.h(source/name)==digest and not p.exists()
        shutil.copyfile(source/name,p)
    app=test/m.NAME
    app.write_bytes(m.build(entries,portable=bool(work),qa=True))
    if work:
        checks=entries.copy()
        checks[m.NAME]=m.h(app)
        (test/'Files/Checksums.sha256').write_bytes(''.join(f'{v}  {n}\r\n' for n,v in sorted(checks.items())).encode('utf-8'))
    else:
        # Only the test build looks in this temporary Desktop.
        ps=r"""$ws=New-Object -ComObject WScript.Shell
$dir=(Get-Location).Path
$base=[IO.Directory]::GetParent($dir).FullName
$desk=Join-Path $base 'Test desktop'
[void][IO.Directory]::CreateDirectory($desk)
foreach($folder in $base,$desk){
   $lnk=$ws.CreateShortcut((Join-Path $folder 'Sidekick + Facet.lnk'))
   $lnk.TargetPath=Join-Path $dir 'App 0.4\Facet.exe'
   $lnk.Arguments='--sidekick'
   $lnk.Save()
   $lnk=$ws.CreateShortcut((Join-Path $folder 'Facet - PoE 2 Appraisal.lnk'))
   $lnk.TargetPath=Join-Path $dir 'App 0.4\Facet.exe'
   $lnk.Save()
}"""
        subprocess.run(["pwsh","-NoProfile","-NonInteractive","-Command",ps],cwd=test,check=True)
    def launch(flag):
        return subprocess.run([str(app),flag],cwd=test,timeout=60,creationflags=0x08000000).returncode
    directory=test/('Files' if work else '.')
    protect=[test/'QA.sandbox',test/'Hands off.txt',directory/'Local/saved.json',directory/'Sidekick add-on/Edition/Sidekick.runtimeconfig.dev.json',directory/'Sidekick add-on/Edition/Sidekick.exe.WebView2/guard.txt',test.parent/'Sidekick.lnk']
    for p in protect:
        p.parent.mkdir(parents=True,exist_ok=True)
        p.write_text("test data")
    assert launch('--verify')==0
    (test/mark).write_text('custom')
    assert launch('--verify')!=0
    assert launch('--qa')==0,'uninstall failed in '+str(lab)
    assert not app.exists() and (test/mark).read_text()=='custom'
    assert all(p.read_text()=='test data' for p in protect)
    recovery=list((test.parent/'Cleanup' if work else lab/'Cleanup').iterdir())
    assert len(recovery)==1
    stored=recovery[0]
    assert (stored/m.NAME).is_file()
    for name,digest in entries.items():
        if name!=mark:
            assert not (test/name).exists() and m.h(stored/name)==digest,name
    if work:assert (stored/'Files/Checksums.sha256').is_file()
    else:assert len(list((stored/'Shortcuts').glob('*.lnk')))==4
    print('PASS',len(entries),'portable' if work else 'installed','entries. Recovery verified, self moved, modified guide, saved items, unrelated shortcut, runtime options and WebView preserved.')
    print('Disposable test in',lab)
if __name__=="__main__":run(*sys.argv[1:])
