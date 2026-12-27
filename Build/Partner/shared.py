"""Shared utilities for the optional Windows release workstation. Python 3.11+."""
from __future__ import annotations
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess as sp
import uuid
from datetime import datetime, timezone

FACET = 'Celador420/PoE2-Facet-Item-Appraisal-Tool'
PARTNER = 'Sidekick-Poe/Sidekick'
OWNER = 143838062
BOT = 41898282
PUBLIC = 'https://github.com/' + FACET
UPSTREAM = 'https://github.com/' + PARTNER
API = 'https://api.github.com/repos/'
ASSET = 'Sidekick-windows-x64-Portable.zip'
STOCK = 'Packages/' + ASSET
SDK = 'Sidekick add-on/Vendor/dotnet-sdk-10.0.405-win-x64.zip'
SDK_URL = 'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip'
SDK_HASH = '0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282'
CURL = Path(os.environ.get('SystemRoot', r'C:\Windows')) / 'System32/curl.exe'


# Only the publisher's preflight can use these exact, unauthenticated data feeds.
UNIQUE_INDEX='https://poe2db.tw/us/Unique_item'
UNIQUE_FEEDS={name:'https://poe.ninja/poe2/api/economy/stash/current/item/overview?league=Conquerors%20of%20Wraeclast&type=Unique'+name
              for name in ('Weapons','Armours','Accessories','Flasks','Jewels','Charms')}
UNIQUE_URLS=frozenset([UNIQUE_INDEX,*UNIQUE_FEEDS.values()])


class Stop(Exception):
    """A release cannot progress without attention."""


def require(ok, why):
    if not ok:
        raise Stop(why)


def sha(path, algo='sha256'):
    with Path(path).open('rb') as f:
        return hashlib.file_digest(f, algo).hexdigest()


def digest(data):
    return hashlib.sha256(data).hexdigest()


def read(path):
    return Path(path).read_text('utf-8-sig')


def load(path):
    return json.loads(read(path))


def encode(obj):
    return (json.dumps(obj, indent=2, ensure_ascii=False) + '\n').encode('utf-8')


def store(path, data):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    plain(path.parent)
    tmp = path.with_name('.' + uuid.uuid4().hex + '.tmp')
    with tmp.open('xb') as f:
        f.write(data if isinstance(data, bytes) else encode(data))
        f.flush()
        os.fsync(f.fileno())
    tmp.replace(path)


def utc():
    return datetime.now(timezone.utc).isoformat(timespec='seconds')


def plain(path):
    path = Path(path).absolute()
    require(path == path.resolve() and not str(path).startswith('\\\\'), 'Use a local directory without links.')
    for d in (path, *path.parents):
        require(not d.is_symlink() and (not d.exists() or not getattr(d.lstat(), 'st_file_attributes', 0) & 1024),
                'Unexpected reparse point in ' + str(d))
    return path


def version(s, partner=False):
    require(isinstance(s, str) and re.fullmatch(r'[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}', s), 'Unrecognized version.')
    v = tuple(map(int, s.split('.')))
    require('.'.join(map(str, v)) == s, 'Noncanonical version.')
    if partner:
        require(2020 <= v[0] < 2100 and 1 <= v[1] <= 12, 'Unexpected Sidekick release format.')
    return v


def patch(v):
    a, b, c = version(v)
    value = f'{a}.{b}.{c+1}'
    version(value)
    return value


def filenames(v, sk):
    version(v)
    version(sk, True)
    # GitHub orders assets by filename, even when a shorter label is displayed.
    # Existing clients verify the two player URLs verbatim.
    return (f'Facet-Setup-{v}.exe', f'Sidekick-Facet-{v}-SK{sk}-Windows-x64.zip',
            f'Source-Facet-{v}-build-inputs.zip', 'Verification-SHA256SUMS.txt')


def asset_labels(v, sk):
    setup, portable, kit, sums = filenames(v, sk)
    return {setup: f'Facet {v} Setup', portable: f'Sidekick Facet {v} Portable',
            kit: 'Build inputs for developers (ZIP)', sums: 'SHA-256 checksums'}


def git(repo, *args, signed_in=False):
    env = dict(os.environ, GIT_TERMINAL_PROMPT='0', GCM_INTERACTIVE='never')
    cmd = ['git', '-c', 'credential.interactive=false']
    if not signed_in:
        cmd += ['-c', 'credential.helper=']
    p = sp.run([*cmd, *map(str, args)], cwd=repo, capture_output=True, timeout=180,
               env=env, creationflags=sp.CREATE_NO_WINDOW)
    require(p.returncode == 0, 'Git could not complete ' + args[0] + '. ' +
            p.stderr.decode('utf-8','replace')[:300])
    return p.stdout.decode('utf-8').strip()


def assert_repo(info, partner):
    slug, repo_id, owner = (PARTNER, 401546387, 89821696) if partner else (FACET, 1501269192, OWNER)
    require(info.get('id') == repo_id and info['full_name'] == slug and info['owner']['id'] == owner
            and info['default_branch'] == 'main' and not info['private'] and not info['archived'],
            'Unexpected GitHub project or publisher.')


def stable(rel, partner):
    tag = rel['tag_name']
    slug, owner = (PARTNER, BOT) if partner else (FACET, OWNER)
    require(tag.startswith('v') and rel['html_url'] == f'https://github.com/{slug}/releases/tag/{tag}'
            and rel['url'] == API+slug+'/releases/'+str(int(rel['id'])) and rel['published_at']
            and rel['author']['id'] == owner and rel['draft'] is False and rel['prerelease'] is False,
            'Expected the official stable release of ' + slug)
    version(tag[1:], partner)
    return tag[1:]


def asset(rel, name, partner=False):
    v = stable(rel, partner)
    matches = [a for a in rel['assets'] if a['name'] == name]
    require(len(matches) == 1, 'Need exactly one publisher asset for ' + name)
    value = matches[0]
    expected = (UPSTREAM if partner else PUBLIC) + '/releases/download/v'+v+'/'+name
    require(value['browser_download_url'] == expected and value['state'] == 'uploaded'
            and value['uploader']['id'] == (BOT if partner else OWNER)
            and 0 < value['size'] <= 800_000_000 and re.fullmatch('sha256:[0-9a-f]{64}', value['digest'] or ''),
            'Unexpected source, size or digest for ' + name)
    return value


def public(url, *, dest=None, limit=8_000_000):
    """Public downloads only. No credentials on requests or redirects."""
    require((url in UNIQUE_URLS and dest is None) or url in (API+FACET, API+PARTNER) or url.startswith((API + PARTNER + '/', API + FACET + '/', UPSTREAM+'/releases/download/',
                            PUBLIC+'/releases/download/', 'https://raw.githubusercontent.com/'+PARTNER+'/', SDK_URL)),
            'Unrecognized public source.')
    cmd = [str(CURL),'-q','-4','--proto','=https','--proto-redir','=https','--max-redirs','4',
           '--silent','--show-error','--fail','--retry','2','--connect-timeout','20',
           '--max-time','1000' if dest else '55','--max-filesize',str(limit),
           '--user-agent','Facet-Publisher/1']
    if url in UNIQUE_URLS:
        cmd.append('--compressed')
    if dest:
        require(not dest.exists(), 'Download path occupied.')
        cmd.extend(['--location','--output',str(dest)])
    r = sp.run([*cmd, url], capture_output=True, timeout=3200 if dest else 190,
               creationflags=sp.CREATE_NO_WINDOW)
    require(r.returncode == 0 and (dest is not None or len(r.stdout) <= limit),
            f'Cannot download {url} (curl {r.returncode}). Check the connection and source availability.')
    return r.stdout


def api(slug, path):
    raw = public(API+slug+('/'+path if path else ''))
    return json.loads(raw.decode('utf-8-sig'))


def cached(cache, url, fingerprint, name, *, size=None, algo='sha256', seed=None):
    require(Path(name).name == name and ':' not in name and re.fullmatch('[0-9a-f]{64}|[0-9a-f]{128}',fingerprint),
            'Unrecognized cache entry.')
    dest = plain(cache / fingerprint[:24] / name)
    dest.parent.mkdir(parents=True, exist_ok=True)
    def verify(p):
        require(plain(p).is_file() and (size is None or p.stat().st_size == size) and sha(p,algo) == fingerprint,
                'Publisher checksum or size mismatch for ' + name + '. Stopped before use.')
    if not dest.exists():
        import shutil
        tmp = dest.with_name(uuid.uuid4().hex+'.part')
        if seed is not None:
            verify(seed)
            shutil.copyfile(seed,tmp)
        else:
            public(url,dest=tmp,limit=size or 600_000_000)
        verify(tmp)
        tmp.rename(dest)
    verify(dest)
    return dest


def download(cache, rel, name, partner=False, seed=None):
    a = asset(rel,name,partner)
    return cached(cache,a['browser_download_url'],a['digest'][7:],name,size=a['size'],seed=seed)
