"""Verify the two pinned build archives. Materialize missing, byte-checked build inputs offline."""
import hashlib, sys, zipfile, stat
from pathlib import Path, PurePosixPath
vendor=Path(__file__).resolve().parents[1]/'Vendor'
sdk_archive=vendor/'dotnet-sdk-10.0.405-win-x64.zip'
stock_archive=vendor.parents[1]/'Packages/Sidekick-windows-x64-Portable.zip'
pins={
    'sdk':(sdk_archive,'sha512','0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282',5578),
    'Stock':(stock_archive,'sha256','50a1a3c417f83c88c62e9e4781281f6b081d7d3904793baf1b4499b6f39ee995',959),
}
def require(ok,detail):
    if not ok: raise RuntimeError(detail)
def digest(path,method='sha256'):
    with path.open('rb') as f: return hashlib.file_digest(f,method).hexdigest()
def plain(p):
    require(p.resolve()==p and not p.is_symlink() and (not p.exists() or not (getattr(p.lstat(),'st_file_attributes',0)&stat.FILE_ATTRIBUTE_REPARSE_POINT)),'Unexpected path '+str(p))
    return p
def verify_archives():
    plain(vendor)
    for name,(arc,algo,expected,count) in pins.items():
        require(plain(arc).is_file() and digest(arc,algo)==expected,'Publisher digest mismatch '+str(arc))
        print(f'{name} archive verified with publisher {algo.upper()}',flush=True)
def restore(name,create=True):
    arc,algo,expected,count=pins[name]
    dest=plain(vendor/name)
    members=set()
    with zipfile.ZipFile(arc) as z:
        for i in z.infolist():
            if i.is_dir():continue
            n=i.filename
            require(not (n.startswith('/') or ':' in n or '\\' in n or '..' in PurePosixPath(n).parts) and n not in members,'Unexpected archive path '+n)
            members.add(n)
        require(len(members)==count,'Vendor layout changed')
        if dest.exists():
            existing=set()
            for item in dest.rglob('*'):
                require(not getattr(item.lstat(),'st_file_attributes',0)&stat.FILE_ATTRIBUTE_REPARSE_POINT,'Reparse point in '+name)
                if item.is_file(): existing.add(item.relative_to(dest).as_posix())
            require(existing<=members,'Local files among build inputs '+repr(sorted(existing-members)[:3]))
        for n in sorted(members):
            out=dest/n
            data=z.read(n)
            if create and not out.exists():
                out.parent.mkdir(parents=True,exist_ok=True)
                plain(out)
                with out.open('xb') as f:f.write(data)
            require(out.is_file() and out.read_bytes()==data, 'Vendor copy differs '+n)
    print(f'{name} verified {len(members)} files against the archive',flush=True)
if __name__=='__main__':
    require(sys.argv[1:] in ([],['--check'],['--archives']),'Use --check, --archives or no arguments to restore')
    verify_archives()
    if '--archives' not in sys.argv:
        for name in pins:restore(name,'--check' not in sys.argv)
