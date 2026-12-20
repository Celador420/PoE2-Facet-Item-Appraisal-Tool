"""Reproduce the only extra catalogue pair accepted by Market.Compatible.
Provide the two publisher ZIP files in order. Never install or extract data.
"""
import argparse
import hashlib
import json
from pathlib import Path
import zipfile

archives = {
    '1.0.0.5.2': '3b6991ba87f0fe2a7bbbf75bf1253a0531c9a92a899c81ea2dc9a5416b9290c7',
    '1.0.0.5.3': '295fc60f3d5c0705ab431707a8e2840c2b6ebb38d38d909cfebe8e5c17ca5a02',
}

def checked(condition, message):
    if not condition:
        raise ValueError(message)

def inspect(path, version):
    with path.open('rb') as src:
        sha = hashlib.file_digest(src, 'sha256').hexdigest()
    checked(sha == archives[version], f'Unexpected SHA-256 for {version}')
    print(version, sha)
    prefix = f'poe2-{version}/'
    hashes = {}
    bases = None
    with zipfile.ZipFile(path) as data:
        for entry in data.infolist():
            name = entry.filename.removeprefix(prefix)
            checked(entry.filename.startswith(prefix) and name not in hashes, 'Invalid archive layout')
            if name == 'normalized/base_items.min.json':
                checked(bases is None, 'Duplicate normalized bases')
                bases = json.loads(data.read(entry))
                for base in bases:
                    checked(base['version'].pop('gameVersion') == version, 'Unexpected game version')
                    for source in base['source']:
                        checked(source.pop('version') == version, 'Unexpected extraction version')
                        checked(source.pop('retrievedAt'), 'Missing timestamp')
            else:
                with data.open(entry) as stream:
                    hashes[name] = hashlib.file_digest(stream, 'sha256').hexdigest()
    checked(len(hashes) == 987 and bases and len(bases) == 5500, 'Recheck inventory')
    return hashes, bases

if __name__ == '__main__':
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument('paths', type=Path, nargs=2)
    a, b = [inspect(p, v) for p, v in zip(args.parse_args().paths, archives)]
    checked(a[0] == b[0], 'Raw data changed')
    checked(a[1] == b[1], 'A normalized base changed')
    print('987 identical files and 5,500 identical base records after removing version and retrieval timestamps.')
