"""Owner confirmation only. No timers, no command-line publish mode, no stored credentials."""
import json
import os
import re
import subprocess as sp
from urllib.parse import quote
from shared import (ASSET, CURL, FACET, OWNER, PARTNER, PUBLIC, api, assert_repo,
                    asset, asset_labels, filenames, git, load, plain, require, sha, stable, store, utc)
from pipeline import head, repository
from versions import pair


def revalidate(desk, approved):
    job, plan = desk.receipt()
    require(approved==sha(job/'Draft.json'),'A different release is selected. Review it again.')
    v, sk = plan['version'], plan['sidekick']
    source=plain(job/'Source')
    require(head(desk.repo) in (plan['base'],plan['commit']) and
            git(desk.repo,'remote','get-url','--push','origin')==PUBLIC+'.git',
            'The local checkout changed. Review it first.')
    require(repository(source)==(plan['commit'],plan['tree']) and
            git(source,'rev-parse','HEAD^')==plan['main'] and pair(source)==(v,sk)
            and not git(source,'status','--porcelain','--untracked-files=all'),'The tested source changed.')
    names=filenames(v,sk)
    labels=asset_labels(v,sk)
    require(set(plan['assets'])==set(names)=={p.name for p in (job/'Assets').iterdir()},'Unexpected release file.')
    for n in names:
        require(plan['assets'][n].get('label')==labels[n],'Release label changed: '+n)
        file=plain(job/'Assets'/n)
        require(file.stat().st_size==plan['assets'][n]['size'] and sha(file)==plan['assets'][n]['sha256'],
                'Release file changed: '+n)
    proofs={'Restore.log','Build.log','Upgrade.log','Replay.log','Coin.log','Provenance.json',
            'Native.log','Catalogue.log','UniqueCases.json','UniqueCases.json.scan'}
    require(proofs==set(plan['logs']) and all(sha(plain(job/f))==plan['logs'][f] for f in proofs),
            'Test evidence changed. Prepare a fresh candidate.')
    summary=load(job/'Provenance.json')['catalogue']
    require(summary['table']==sha(source/'Sidekick add-on/Plugin/UniqueSupplement.json')
            and plan['logs']['UniqueCases.json']==summary['identities'],'The approved unique catalogue changed.')
    return job,plan


class GitHub:
    """Use Git Credential Manager only following an explicit approval on this PC."""
    def __init__(self,repo):
        self.repo=repo
        p=sp.run(['git','-c','credential.interactive=false','credential','fill'],
                 input=b'protocol=https\nhost=github.com\nusername=Celador420\n\n',
                 env=dict(os.environ,GIT_TERMINAL_PROMPT='0',GCM_INTERACTIVE='never'),
                 cwd=repo,capture_output=True,timeout=45,creationflags=sp.CREATE_NO_WINDOW)
        values=dict(line.split(b'=',1) for line in p.stdout.splitlines() if b'=' in line)
        key=values.get(b'password',b'')
        require(p.returncode==0 and key and b'\n' not in key and b'\r' not in key,
                'Sign in to the publisher account through Git Credential Manager, then retry.')
        self.header=b'Authorization: Bearer '+key+b'\n'

    def rest(self, path, *, method='GET', body=None, upload=None, missing=False):
        require(path=='/user' or path=='' or path.startswith(('/git/','/releases')),
                'Unexpected release request.')
        url='/user' if path=='/user' else '/repos/'+FACET+path
        cmd=[str(CURL),'-q','-4','--proto','=https','--silent','--show-error',
             '--connect-timeout','20','--max-time','1000' if upload else '60','--request',method,
             '-H','@-','-H','Accept: application/vnd.github+json','--user-agent','Facet-Publisher/1',
             '--write-out','\n%{http_code}']
        if body is not None:
            cmd+=['-H','Content-Type: application/json','--data-binary',json.dumps(body,ensure_ascii=True)]
        if upload:
            require(re.fullmatch(r'/releases/\d+/assets\?name=[A-Za-z0-9.-]+&label=(?:[A-Za-z0-9.-]|%20|%28|%29)+',path),
                    'Unexpected upload path.')
            mime={'.zip':'application/zip','.txt':'text/plain','.exe':'application/octet-stream'}[upload.suffix]
            cmd+=['-H','Content-Type: '+mime,'--upload-file',str(upload)]
        # No redirects for requests with an Authorization header. No secrets in process arguments or logs.
        cmd+=['https://'+('uploads' if upload else 'api')+'.github.com'+url]
        p=sp.run(cmd,input=self.header,capture_output=True,timeout=1050 if upload else 70,cwd=self.repo,
                 creationflags=sp.CREATE_NO_WINDOW)
        require(p.returncode==0,'GitHub connection interrupted. Check the draft before retrying.')
        data,status=p.stdout.rsplit(b'\n',1)
        if missing and status==b'404':
            return None
        require(status in (b'200',b'201'),f'GitHub returned HTTP {status.decode()} during {method} {path}.')
        return json.loads(data)

    def push(self, job, plan):
        commit=plan['commit']
        tag='v'+plan['version']
        git(self.repo,'fetch','--no-tags','--no-write-fetch-head',job/'Source',commit)
        require(git(self.repo,'rev-parse',commit+'^{tree}')==plan['tree'],'Source commit changed.')
        git(self.repo,'push','--atomic','origin',commit+':refs/heads/main',commit+':refs/tags/'+tag,signed_in=True)

    def sync(self, plan):
        tag='v'+plan['version']
        require(head(self.repo) in (plan['base'],plan['commit']),'The working tree changed during publication.')
        git(self.repo,'fetch','--no-tags','origin','refs/tags/'+tag+':refs/tags/'+tag,'refs/heads/main:refs/remotes/origin/main')
        require(git(self.repo,'rev-parse',tag)==plan['commit'],'A different version was tagged.')
        git(self.repo,'merge','--ff-only',plan['commit'])


def check_asset(asset,plan,visible):
    n=asset['name']
    expected=plan['assets'][n]
    require(asset['state']=='uploaded' and asset['uploader']['id']==OWNER
            and asset['size']==expected['size'] and asset['digest']=='sha256:'+expected['sha256'],
            'Wrong publisher, size or digest for '+n)
    require(asset.get('label')==expected['label'],'Wrong download label for '+n)
    prefix=PUBLIC+'/releases/download/'
    tag='v'+plan['version']
    url=asset['browser_download_url']
    require(url==prefix+tag+'/'+n or (not visible and
            re.fullmatch(re.escape(prefix)+r'untagged-[0-9a-f]{12,32}/'+re.escape(n),url)),
            'Unexpected asset URL for '+n)


def validate(entry,plan,complete=False):
    require(entry['tag_name']=='v'+plan['version'] and entry['name']==plan['title']
            and entry['target_commitish']==plan['commit'] and entry['author']['id']==OWNER
            and entry['prerelease'] is False
            and entry['body'].replace('\r\n','\n').strip()==plan['body'].strip(),
            'A different release already uses this version.')
    assets={a['name']:a for a in entry['assets']}
    require(len(assets)==len(entry['assets']) and set(assets)<=set(plan['assets']),'Foreign or duplicate draft assets.')
    if complete or not entry['draft']:
        require(set(assets)==set(plan['assets']),'Incomplete release on GitHub.')
    for a in assets.values():
        check_asset(a,plan,not entry['draft'])
    return assets


def upload_path(route,name,label):
    return route+'/assets?name='+quote(name,safe='')+'&label='+quote(label,safe='')


def transfer(client,job,plan,say):
    """Idempotent retry. Never replace an existing asset, tag or unrelated draft."""
    tag='v'+plan['version']
    assert_repo(client.rest(''),False)
    require(client.rest('/user')['id']==OWNER,'Incorrect GitHub publisher.')
    latest=client.rest('/releases/latest')
    if latest['tag_name']==tag:
        validate(latest,plan,True)
        require(stable(latest,False)==plan['version'],'Unexpected existing release.')
        return latest
    require(latest['id']==plan['previousId'] and stable(latest,False)==plan['previous'],'A newer release appeared.')
    main=client.rest('/git/ref/heads/main')['object']['sha']
    remote_tag=client.rest('/git/ref/tags/'+tag,missing=True)
    require(main in (plan['main'],plan['commit']) and
            (remote_tag is None or remote_tag['object']['sha']==plan['commit']),'Main or release tag changed.')
    entries=[e for e in client.rest('/releases?per_page=100') if e['tag_name']==tag]
    require(len(entries)<=1,'Multiple matching releases.')
    if entries:
        validate(entries[0],plan)
        require(entries[0]['draft'] is True,'Unexpected published release.')
    if main!=plan['commit'] or remote_tag is None:
        say('Uploading the approved source and version tag')
        client.push(job,plan)
    require(client.rest('/git/ref/heads/main')['object']['sha']==plan['commit']
            and client.rest('/git/ref/tags/'+tag)['object']['sha']==plan['commit']
            and client.rest('/git/commits/'+plan['commit'])['tree']['sha']==plan['tree'],
            'GitHub did not confirm the approved commit and tag.')
    entry=entries[0] if entries else client.rest('/releases',method='POST',body=dict(
        tag_name=tag,target_commitish=plan['commit'],name=plan['title'],body=plan['body'],draft=True,prerelease=False))
    require(entry['draft'] is True,'Expected an unpublished draft.')
    assets=validate(entry,plan)
    route='/releases/'+str(int(entry['id']))
    for name,meta in plan['assets'].items():
        if name in assets:
            continue
        say('Uploading and checking '+name)
        path=plain(job/'Assets'/name)
        require(sha(path)==meta['sha256'],'A local asset changed.')
        result=client.rest(upload_path(route,name,meta['label']),method='POST',upload=path)
        require(result['name']==name,'GitHub returned a different filename.')
        check_asset(result,plan,False)
    draft=client.rest(route)
    validate(draft,plan,True)
    require(draft['draft'] and client.rest('/releases/latest')['id']==plan['previousId'] and
            client.rest('/git/ref/heads/main')['object']['sha']==plan['commit'] and
            client.rest('/git/ref/tags/'+tag)['object']['sha']==plan['commit'],'The publication target changed.')
    say('All four GitHub checksums match. Publishing the approved pair')
    result=client.rest(route,method='PATCH',body=dict(draft=False,prerelease=False,make_latest='true'))
    validate(result,plan,True)
    require(stable(result,False)==plan['version'] and client.rest('/releases/latest')['id']==result['id'],
            'Check which release is public before retrying.')
    return result


def owner_approved(desk, approved, on_progress):
    # Only the visible approval button can call this entry point.
    with desk.lock():
        desk.tools_ok()
        job,plan=revalidate(desk,approved)
        def say(text):
            desk.say('publishing',text,job=job.name)
            on_progress(text)
        try:
            say('Rechecking the approved candidate and upstream release')
            require(asset(api(PARTNER,'releases/tags/v'+plan['sidekick']),ASSET,True)['digest']==plan['upstreamHash'],
                    'The selected publisher archive has changed. Stop and review the release.')
            client=GitHub(desk.repo)
            result=transfer(client,job,plan,say)
            client.sync(plan)
            store(job/'Published.json',dict(time=utc(),url=result['html_url'],id=result['id'],assets=plan['assets']))
            store(job/'Approved.json',load(desk.ready))
            desk.ready.unlink()
            desk.say('published','Published Facet '+plan['version']+'. Use Check for updates in Facet.',job=job.name)
            return result['html_url']
        except Exception as exc:
            desk.say('blocked','Publication needs attention. '+str(exc)[:400],job=job.name)
            raise
