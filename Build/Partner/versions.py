"""Version and release content for an isolated candidate."""
import re
from shared import (PUBLIC, asset, asset_labels, filenames, patch, read, require, sha,
                    stable, store, version)
from partner import replace


def pair(root):
    text=read(root/'Source/PairControl.cs')
    app,=re.findall(r'const string App="Facet ([0-9.]+)"',text)
    sk,=re.findall(r'const string Partner="Sidekick ([0-9.]+)"',text)
    version(app)
    version(sk,True)
    return app,sk


def plan(current, sk, upstream, approved, feature):
    """A manual feature candidate can use today's SK. Never invent an upstream release."""
    require(version(upstream,True)>=version(sk,True),'Refusing a partner downgrade.')
    if feature:
        require(current==patch(approved),'The unpublished app must be one patch ahead of the approved pair.')
        return current
    require(current==approved,'Review the local and approved Facet versions before preparing another pair.')
    return patch(approved) if upstream!=sk else None


def previous_zip(rel):
    v=stable(rel,False)
    matches=[a['name'] for a in rel['assets'] if a['name'].startswith('Sidekick-Facet-'+v+'-SK')]
    require(len(matches)==1,'Missing or ambiguous last approved Windows release.')
    name=matches[0]
    m=re.fullmatch('Sidekick-Facet-'+re.escape(v)+r'-SK([0-9.]+)-Windows-x64\.zip',name)
    require(m and name==filenames(v,m[1])[1],'Unrecognized previous ZIP.')
    return asset(rel,name),m[1]


def developer_assets(previous, sk):
    # Only accept complete, unambiguous pairs. Older releases used different names.
    v=stable(previous,False)
    current=filenames(v,sk)[2:]
    legacy=(f'Facet-{v}-build-inputs.zip','SHA256SUMS.txt')
    found={a['name'] for a in previous['assets']} & set(current+legacy)
    require(found==set(current) or found==set(legacy),'Ambiguous or missing developer files.')
    kit,checks=current if found==set(current) else legacy
    return asset(previous,kit),asset(previous,checks)


def advance(root, previous, target, sk):
    """Only one older ZIP is ever used. Version substitutions are confined to release labels."""
    last=stable(previous,False)
    zip_asset,oldsk=previous_zip(previous)
    _,checks=developer_assets(previous,oldsk)
    current,pinned=pair(root)
    require(pinned==sk and target==patch(last) and current in (last,target),'Wrong candidate version.')
    if current!=target:
        for file in ('Build-Local.ps1','Build/Setup/Install.cs','Build/Share/Audit.py',
                     'Build/Share/Build.ps1','Build/Share/Extract.ps1','Build/Share/Launch-test.ps1',
                     'Build/Share/Start here.html','Build/Share/package.py','Build/Test-Installed.ps1',
                     'Build/Uninstall/Remove.cs','README.md','Restore-Inputs.ps1',
                     'Sidekick add-on/Build/Module.csproj.template','Source/Desk.cs','Source/Facet.csproj',
                     'Source/Options.cs','Source/PairControl.cs','docs/Catalogue.md'):
            replace(root/file,{current:target})
    qa=root/'Build/Setup/Test-Setup.ps1'
    s=read(qa)
    for var,value in [('version',last),('expectedPrevious',zip_asset['digest'][7:])]:
        s,n=re.subn(r"(?m)^\$"+var+r"='[0-9a-f.]+'$",lambda _: "$"+var+"='"+value+"'",s)
        require(n==1,'Review the one-upgrade fixture.')
    store(qa,s.encode())
    build=root/'docs/BUILD.md'
    s=read(build)
    # The prior ZIP and candidate can have different partner versions.
    if current!=target:
        s=s.replace(current,target)
    s,n=re.subn(r'For [0-9.]+ use the \[[0-9.]+ Windows ZIP\]\([^)]+\)',
                f"For {target} use the [{last} Windows ZIP]({zip_asset['browser_download_url']})",s)
    require(n==1,'Previous ZIP link missing.')
    s,n=re.subn(r'\[public [0-9.]+ checksums\]\([^)]+\)',
                f"[public {last} checksums]({checks['browser_download_url']})", s)
    require(n==1,'Prior checksum link missing.')
    s,n=re.subn(r"(?<=Checks\\)Sidekick-Facet-[0-9.]+-SK[0-9.]+-Windows-x64\.zip",zip_asset['name'],s)
    require(n==1,'Upgrade example missing.')
    store(build,s.encode())
    require(pair(root)==(target,sk) and
            filenames(target,sk)[1] in read(root/'Build/Share/package.py') and
            zip_asset['name']==filenames(last,oldsk)[1], 'Release labels disagree.')


def feature_title(v,feature):
    # A subsequent feature or automatic Sidekick build must not inherit these notes.
    if not feature:
        return None
    return {'0.9.5':'Waystones and Expedition Tablets',
            '0.9.6':'Recent map and tablet asks'}.get(v)


def notes(v,sk,oldsk,feature):
    setup,portable,kit,checks=filenames(v,sk)
    labels=asset_labels(v,sk)
    link=f'{PUBLIC}/releases/download/v{v}/'
    feature=feature_title(v,feature) is not None
    change=('**Tier 15 and 16 Waystones.** See the Expedition grade, reward mix, interacting hazards and '
            'remaining revives on either shortcut. Exceptional rarity and pack size can flag specialist maps. '
            'Expand Roll details in the editor to see what each modifier contributes.'
            if feature else
            'This release refreshes the paired Sidekick integration and rechecks exact unique names and bases.')
    details=('**Tablets.** Roll quality and remaining uses are separate. Expedition highlights an extra '
             'Verisium Remnant paired with an extra Runic modifier or a random map modifier. '
             'Use the result to sort items. Both checks are local and make no automatic trade request.'
             if feature else 'The paired catalogue has been checked against the native Sidekick parser and trade requests.')
    if feature and v=='0.9.6':
        change=('**Recent asks for T15 and T16 Waystones and rolled tablets.** Search once in Ctrl+D. '
                'Recheck similar drops with either shortcut to see comparable asking prices beside the farming grade. '
                'The shortcuts make no automatic trade request for these items.')
        details=('**One vote per seller.** Facet estimates an ask only when at least five independent sellers '
                 'agree in the same currency. Sparse or conflicting offers stay labelled as asks. '
                 'History stays in memory for up to two hours and clears when Sidekick closes or you switch leagues. '
                 'See [how matches work]('+PUBLIC+'/blob/v'+v+'/docs/Map-rolls.md#recent-asking-prices).')
    if sk=='2026.12.9':
        details+=('\n\nThe official Sidekick Windows ZIP matched the publisher’s SHA-256. '
                  'The upstream source commit was unsigned. This pair uses the specifically reviewed revision '
                  f'documented in the [build guide]({PUBLIC}/blob/v{v}/docs/BUILD.md).')
    return f"""## Facet {v} for Windows x64

Choose one download. Both include Sidekick {sk}.

- **[{labels[setup]}]({link}{setup})** (recommended) — Install or update both apps.
- **[{labels[portable]}]({link}{portable})** — Extract the ZIP and run `Sidekick + Facet.exe`.

If the pair is running, exit it first or use its update prompt. Your separate Sidekick installation stays in place. Run one copy at a time.

### What changed

{change}

{details}

### Shortcuts

- **Ctrl+D** opens the editable search. Choose your filters and press Search.
- **Ctrl+Alt+D** opens the quick check.

The Windows package is unsigned. [SHA-256 checksums]({link}{checks}) · [Build inputs]({link}{kit}) · [Build instructions]({PUBLIC}/blob/v{v}/docs/BUILD.md) · [Sidekick release](https://github.com/Sidekick-Poe/Sidekick/releases/tag/v{sk})
"""


def describe(directory, v, sk, oldsk, feature):
    names=filenames(v,sk)
    checksum=''.join(sha(directory/name)+'  '+name+'\n' for name in names[:3])
    store(directory/names[-1],checksum.encode('ascii'))
    labels=asset_labels(v,sk)
    assets={name:{'sha256':sha(directory/name),'size':(directory/name).stat().st_size,
                  'label':labels[name]} for name in names}
    heading=feature_title(v,feature) or f'Sidekick {sk}'
    return dict(title=f'Facet {v} · {heading}',
                body=notes(v,sk,oldsk,feature),assets=assets)
