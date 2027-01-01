"""Run the released Windows checks in a fresh folder, never against an active installation."""
from __future__ import annotations
import os
import shutil
import subprocess as sp
from shared import (FACET, OWNER, PUBLIC, SDK, STOCK, filenames, git, load,
                    plain, read, require, sha, store)


def invoke(work, cwd, log, args, timeout=1800):
    env = {k:v for k,v in os.environ.items()
           if k.upper() in ('SYSTEMROOT','WINDIR','USERPROFILE','HOMEPATH','HOMEDRIVE','APPDATA','LOCALAPPDATA',
                            'PUBLIC','PROGRAMDATA','PROGRAMFILES','PROGRAMFILES(X86)','PROGRAMW6432','PATH','PATHEXT',
                            'COMMONPROGRAMFILES','COMMONPROGRAMFILES(X86)','COMSPEC','SYSTEMDRIVE','TEMP','TMP',
                            'COMPUTERNAME','USERNAME','USERDOMAIN','PROCESSOR_ARCHITECTURE','NUMBER_OF_PROCESSORS',
                            'OS','PSMODULEPATH','ALLUSERSPROFILE','DOTNET_ROOT','CHOCOLATEYINSTALL')}
    env.update(PYTHONUTF8='1', PYTHONDONTWRITEBYTECODE='1', DOTNET_NOLOGO='1',
               DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1')
    with (work/log).open('xb') as stream:
        p=sp.run(list(map(str,args)),stdin=sp.DEVNULL, stdout=stream,stderr=sp.STDOUT,
                 cwd=cwd,env=env,timeout=timeout,creationflags=sp.CREATE_NO_WINDOW|sp.BELOW_NORMAL_PRIORITY_CLASS)
    require(p.returncode==0, f'{log} stopped (exit {p.returncode}). See the local log for details.')


def assert_log(path,*messages):
    s=read(path)
    for message in messages:
        require(message in s, 'Check '+path.name+' for missing evidence: '+message)


def replay(v,sk,folder,outputs):
    # Project the post-publication response locally. Never run the downloaded Setup.
    setup, payload, _, _=filenames(v,sk)
    assets=[dict(name=n,size=(outputs/n).stat().st_size,state='uploaded',uploader=dict(id=OWNER),
                 digest='sha256:'+sha(outputs/n),browser_download_url=f'{PUBLIC}/releases/download/v{v}/{n}')
            for n in (setup,payload)]
    folder.mkdir()
    store(folder/'publisher.json',dict(id=1501269192,full_name=FACET,owner=dict(id=OWNER)))
    store(folder/'release.json',dict(tag_name='v'+v,author=dict(id=OWNER),draft=False,prerelease=False,assets=assets))
    shutil.copyfile(outputs/setup,folder/setup)


def restore(work, source, stock, sdk, v, sk, notice, tools):
    setup,payload,kit,_=filenames(v,sk)
    assets=work/'Assets'
    inputs=work/'Input'
    cache=work/'Cache'
    for key,file in ((STOCK,stock),(SDK,sdk)):
        path=cache/key
        path.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(file,path)
    pwsh=[tools['shell'],'-NoLogo','-NonInteractive','-NoProfile','-File']
    notice('Restoring all verified inputs')
    invoke(work,source,'Restore.log',pwsh+[source/'Restore-Inputs.ps1','-Archive',assets/kit,
        '-Destination',inputs,'-Cache',cache])


def native_scan(work,source,tools):
    invoke(work,source,'Native.log',[tools['shell'],'-NoLogo','-NonInteractive','-NoProfile','-File',
        source/'Build-Local.ps1','-Kit',work/'Input','-Output',work/'Native','-CatalogueProbe',work/'UniqueCases.json'])
    assert_log(work/'Native.log','Native unique scan:')


def stage_test_dependencies(stock,destination):
    # The clean package build already staged two signed-range inputs. Verify
    # every pre-existing entry before completing this private test directory.
    stock,destination=plain(stock),plain(destination)
    expected={'_data/poe2/en/'+name for name in ('stats.json','trade-stats.json')}
    if destination.exists():
        entries=[plain(p) for p in destination.rglob('*')]
        require({p.relative_to(destination).as_posix() for p in entries if p.is_file()}==expected,
                'Unexpected staged test dependencies.')
        for name in expected:
            require(sha(plain(stock/name))==sha(destination/name),'Staged trade dictionary differs from stock.')
    def copy(src,dst):
        if not os.path.exists(dst):
            return shutil.copy2(src,dst)
        require(sha(plain(src))==sha(plain(dst)),'Test dependency changed during staging.')
        return dst
    shutil.copytree(stock,destination,dirs_exist_ok=True,copy_function=copy)


def build(work,source,old_zip,v,sk,notice,tools,total):
    out=work/'Output'
    setup,payload,kit,_=filenames(v,sk)
    assets=work/'Assets'
    inputs=work/'Input'
    pwsh=[tools['shell'],'-NoLogo','-NonInteractive','-NoProfile','-File']
    notice('Building and testing the paired Windows package')
    invoke(work,source,'Build.log',pwsh+[source/'Build-Local.ps1','-Kit',inputs,'-Output',out,'-Portable'],3600)
    assert_log(work/'Build.log','Verified installer','Verified portable package','Verified the local build')
    assert_log(work/'Build.log','Map history checks passed: 57.', 'Facet comparison checks passed:', 'Paired comparison checks passed:',
               'Paired filter coverage: 27 labels, 26 candidate sets.',
               'Reduced modifier requests:', 'Reduction audit:', 'Saved session checks passed.',
               'Ritual cache checks passed.')
    share,=list((out/'Verification').glob('Share-*'))
    evidence=share/'Verification'
    assert_log(evidence/'File checks.txt','954 release files identical','Nine regression reports reproduced')
    assert_log(share/'Pair.txt','497 Sidekick checks','169 Facet checks')
    assert_log(share/'Launch.txt','standalone passed','paired passed')
    for name in ('Basics','Visual','BookUI','Catalogues'):
        assert_log(evidence/(name+'.log'),'passed, 0 failed')
    manifest=load(share/'manifest.json')
    require(manifest['release']==payload and manifest['count']==1451 and
            sha(out/payload).upper()==manifest['sha256'],'Portable package mismatch.')
    for name in (setup,payload):
        shutil.copyfile(plain(out/name),assets/name)
        require(sha(assets/name)==sha(out/name),'A copied asset changed.')
    notice('Checking a clean install and one upgrade, including recovery')
    invoke(work,out,'Upgrade.log',pwsh+[out/'Build/Setup/Test-Setup.ps1','-Work',share,
           '-Scratch',work/'QA','-Previous',old_zip],1800)
    assert_log(work/'Upgrade.log','Fresh install verified','Mid-update failure restored',
               'Resumed a partially applied upgrade','Already completed pair refused','Upgrade from ','Removal kept personal files',
               'Sidekick profile, session fixtures and local overrides unchanged')
    notice('Replaying the update through the client without installing it')
    fixture=work/'Replay'
    replay(v,sk,fixture,assets)
    invoke(work,out,'Replay.log',[out/'Tests/bin/Release/net8.0-windows/Tests.exe','--check-pair',fixture],180)
    assert_log(work/'Replay.log','rejected wrong ZIP hash, replayed download')
    coin=out/'Sidekick add-on'
    invoke(work,coin,'Coin.log',[coin/'Vendor/sdk/dotnet.exe','Tests/bin/Release/net10.0/Facet.Link.Tests.dll','--coin'],180)
    notice('Checking the final unique trade requests offline')
    # package.py checks that both the test and packaged Items DLL are identical.
    # Give this separate test host its own copy of the verified stock dependencies.
    packaged=share/'Sidekick add-on'
    stage_test_dependencies(coin/'Vendor/Stock/current',packaged/'Vendor/Stock/current')
    invoke(work,packaged,'Catalogue.log',[coin/'Vendor/sdk/dotnet.exe','Tests/bin/Release/net10.0/Facet.Link.Tests.dll',
        '--verify-uniques',work/'UniqueCases.json'],420)
    assert_log(work/'Catalogue.log',f'Verified {total} exact unique trade requests offline')
    reports=load(source/'Build/Share/Regression.json')
    require(len(reports)==9 and all(sha(evidence/n)==h for n,h in reports.items()),'Regression report mismatch.')
    require(not git(source,'status','--porcelain','--untracked-files=all'),'Build wrote to the candidate checkout.')
    return {f:sha(work/f) for f in ['Restore.log','Build.log','Upgrade.log','Replay.log','Coin.log','Native.log','Catalogue.log','UniqueCases.json','UniqueCases.json.scan']}
