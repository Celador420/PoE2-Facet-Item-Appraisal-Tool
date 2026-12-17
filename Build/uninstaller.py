"""Build the confirmed, file-by-file Windows removal helper. No shell scripts ship."""
from pathlib import Path
import hashlib, subprocess, os, re, sys, tempfile
ROOT=Path(__file__).resolve().parents[1]
NAME='Uninstall Facet.exe'
def h(p):return hashlib.sha256(p.read_bytes()).hexdigest().upper()
def installed():
    entries={}
    for folder,m in [('App 0.4','Verification/App SHA256.txt'),('Sidekick add-on/Edition','Sidekick add-on/Edition/Facet.local.txt')]:
        for row in (ROOT/m).read_text('utf-8-sig').splitlines():
            sha,key=row.split('  ',1)
            key=folder+'/'+key.replace('\\','/')
            if h(ROOT/key)!=sha.upper():raise ValueError(key)
            entries[key]=sha.upper()
    for key in ('Sidekick add-on/Sidekick + Facet.ico','Sidekick add-on/Edition/Facet.local.txt'):
        entries[key]=h(ROOT/key)
    return entries
def build(entries,portable=False,qa=False):
    if len(entries)!=(1449 if portable else 967):raise ValueError('Wrong number of uninstaller entries '+str(len(entries)))
    for key,s in entries.items():
        if not re.fullmatch('[A-F0-9]{64}',s) or re.search(r'(^/|\r|\n|\\|:|//|(?:^|/)\.\.?(?:/|$)|[. ](?:/|$))',key):raise ValueError(key)
    system=Path(os.environ['SystemRoot'])
    csc=system/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    ps=system/'System32/WindowsPowerShell/v1.0/powershell.exe'
    subprocess.run([str(ps),'-NoProfile','-NonInteractive','-Command',"$s=Get-AuthenticodeSignature -LiteralPath '"+str(csc).replace("'","''")+"';if($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notmatch 'Microsoft Windows|Microsoft Corporation'){exit 1}"],check=True,env={k:v for k,v in os.environ.items() if k.lower()!="psmodulepath"})
    with tempfile.TemporaryDirectory(prefix="FacetRemove") as tmp:
        tmp=Path(tmp)
        spec=('portable' if portable else 'installed')+'\n'+''.join(s+'  '+n+'\n' for n,s in sorted(entries.items()))
        (tmp/'manifest.txt').write_text(spec,'utf-8')
        args=['/nologo','/target:winexe','/optimize+','/platform:x64','/debug-','/warnaserror+','/r:System.Windows.Forms.dll',
              '/win32icon:'+str(ROOT/'Data/Facet.ico'),'/out:'+NAME,'/resource:manifest.txt,items',str(ROOT/'Build/Uninstall/Remove.cs')]
        if qa:args.insert(0,'/define:QA')
        subprocess.run([str(csc),*args],cwd=tmp,check=True)
        return (tmp/NAME).read_bytes()
if __name__=='__main__':
    data=build(installed())
    target=ROOT/NAME
    if target.exists() and target.is_symlink():raise RuntimeError('Unexpected output link')
    target.write_bytes(data)
    if subprocess.run([str(target),'--verify'],cwd=ROOT).returncode:raise RuntimeError('Installer inventory failed')
    print(NAME,h(target),'verified all 967 installed members')
