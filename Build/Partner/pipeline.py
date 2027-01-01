"""One foreground check, an optional isolated build, and a sealed local release draft.

There is deliberately no authenticated GitHub operation in this module.
"""
from pathlib import Path
import msvcrt
import os
import shutil
import uuid
from contextlib import contextmanager

from shared import (ASSET,FACET,PARTNER,PUBLIC,SDK,SDK_HASH,SDK_URL,Stop,api,assert_repo,
                    asset,cached,download,filenames,git,load,plain,require,
                    sha,stable,store,utc)
import checks
import partner
import supplement
import versions


class Busy(Stop):
    pass


def head(repo):
    require(git(repo,'remote','get-url','origin')==PUBLIC+'.git' and
            git(repo,'branch','--show-current')=='main','Select the official Facet main checkout.')
    require(not git(repo,'status','--porcelain','--untracked-files=all'),
            'The release checkout has unfinished changes. They are untouched.')
    return git(repo,'rev-parse','HEAD')


def repository(source):
    return git(source,'rev-parse','HEAD'),git(source,'rev-parse','HEAD^{tree}')


class Desk:
    def __init__(self, home):
        self.home=plain(home)
        self.config=load(self.home/'machine.json')
        self.repo=plain(self.config['repo'])
        self.workspace=plain(self.config['work'])
        self.workspace.mkdir(parents=True,exist_ok=True)
        self.drafts=plain(self.config['drafts'])
        self.drafts.mkdir(parents=True,exist_ok=True)
        self.cache=self.workspace/'Cache'
        self.ready=self.home/'ready.json'
        self.status=self.home/'status.json'
        require(self.repo.is_dir() and (self.repo/'.git').is_dir() and self.workspace.is_dir()
                and all(a==b or not a.is_relative_to(b) for a in (self.workspace,self.drafts,self.repo,self.home)
                        for b in (self.workspace,self.drafts,self.repo,self.home))
                and len({self.workspace,self.drafts,self.repo,self.home})==4
                and len(str(self.workspace))<=49,'Use a short, separate release workspace.')
        self.tools=self.config['tools']
        os.environ['PATH']=os.pathsep.join(dict.fromkeys([str(Path(s).parent) for s in self.tools.values()]))+os.pathsep+os.environ['PATH']
        for key in tuple(os.environ):
            if key.startswith(('PYTHON','GIT_CONFIG_','GIT_DIR','GIT_WORK_TREE','GIT_INDEX_FILE','GIT_OBJECT_DIRECTORY')):
                del os.environ[key]

    def tools_ok(self):
        for name, path in self.tools.items():
            require(Path(path).is_file() and sha(path)==self.config['hashes'][name].lower(),
                    'The verified '+name+' tool changed. Recheck the publisher and re-enrol this PC.')

    @contextmanager
    def lock(self):
        with (self.home/'active.lock').open('a+b') as f:
            f.seek(0)
            try:
                msvcrt.locking(f.fileno(),msvcrt.LK_NBLCK,1)
            except OSError as exc:
                raise Busy('A release check is already running.') from exc
            try:
                yield
            finally:
                f.seek(0)
                msvcrt.locking(f.fileno(),msvcrt.LK_UNLCK,1)

    def say(self,state,text,**context):
        store(self.status,dict(state=state,message=text,time=utc(),**context))

    def receipt(self):
        if not self.ready.exists():
            return None
        ref=load(plain(self.ready))
        require(len(ref['id'])==12 and all(c in '0123456789abcdef' for c in ref['id']),'Invalid release ID.')
        job=plain(self.drafts/ref['id'])
        file=plain(job/'Draft.json')
        require(sha(file)==ref['sha256'],'The release draft changed after testing.')
        return job,load(file)

    def check(self, mode, on_progress=None):
        require(mode in ('feature','manual','startup'),'Unexpected check mode.')
        with self.lock():
            if self.ready.exists():
                job,plan=self.receipt()
                self.say('ready','Facet '+plan['version']+' is ready for review.',job=job.name)
                return
            context={}
            def say(message):
                self.say('building',message,**context)
                if on_progress:
                    on_progress(message)
            old=load(self.status) if self.status.exists() else {}
            try:
                say('Checking the official stable Sidekick release')
                self.tools_ok()
                rel=api(PARTNER,'releases/latest')
                sk=stable(rel,True)
                released=asset(rel,ASSET,True)
                context['sidekick']=sk
                current,pinned=versions.pair(self.repo)
                pub=load(self.repo/partner.VERIFY/'Publisher.json')
                if sk==pinned:
                    require(released['digest']==pub['digest'] and released['size']==pub['bytes'],
                            'The published Windows package changed under its existing tag.')
                    if mode!='feature':
                        self.say('current','Sidekick '+sk+' is already paired. No build required.',**context)
                        return
                if mode=='startup' and old.get('state')=='blocked' and old.get('sidekick')==sk and old.get('job'):
                    store(self.status,old)
                    return
                say('Comparing the pinned app and last approved release')
                base=head(self.repo)
                assert_repo(self.repo_info(PARTNER), True)
                assert_repo(self.repo_info(FACET),False)
                previous=api(FACET,'releases/latest')
                last=stable(previous,False)
                archive,oldsk=versions.previous_zip(previous)
                transition=oldsk!=pinned and mode=='feature' and sk==pinned and versions.version(sk,True)>versions.version(oldsk,True)
                require(oldsk==pinned or transition,'The approved partner and local checkout differ.')
                target=versions.plan(current,pinned,sk,last,mode=='feature')
                require(target is not None,'Already current.')
                main=api(FACET,'git/ref/heads/main')['object']['sha']
                require(main==(git(self.repo,'rev-parse','HEAD^') if mode=='feature' else base),
                        'GitHub main changed. Reconcile the source before preparing a pair.')
                require(git(self.repo,'rev-parse','v'+last+'^{commit}')==previous['target_commitish'],
                        'The locally tagged previous version differs from the release.')
                require(shutil.disk_usage(self.workspace).free>14*1024**3,'Allow 14 GiB free for isolated tests.')
                job=plain(self.workspace/uuid.uuid4().hex[:12])
                job.mkdir()
                context.update(job=job.name,version=target)
                assets=job/'Assets'
                assets.mkdir()
                source=job/'Source'
                say('Preparing a clean copy of the release source')
                git(self.repo,'clone','--local','--no-hardlinks','--no-tags','--quiet','--no-checkout',self.repo,source)
                git(source,'checkout','--quiet','--detach',base)
                require(repository(source)[0]==base,'Incorrect source checkout.')
                say('Verifying the release, source commit and Windows files')
                kit_asset,_=versions.developer_assets(previous,oldsk)
                kit=download(self.cache,previous,kit_asset['name'])
                old_zip=download(self.cache,previous,archive['name'])
                sdk=cached(self.cache,SDK_URL,SDK_HASH,Path(SDK).name,algo='sha512')
                prior=rel if oldsk==sk else api(PARTNER,'releases/tags/v'+oldsk)
                require(stable(prior,True)==oldsk,'Previous partner tag changed.')
                old_archive=download(self.cache,prior,ASSET,True)
                stock=old_archive if oldsk==sk else download(self.cache,rel,ASSET,True)
                commit,tree=partner.proof('v'+sk)
                say('Checking changed Sidekick files and refreshing the source kit')
                inputs=assets/filenames(target,sk)[2]
                # A feature may include a reviewed upstream update. Reconstruct the
                # transition independently from public main and compare every pin.
                origin=source
                if transition:
                    origin=job/'Baseline'
                    git(self.repo,'clone','--local','--no-hardlinks','--no-tags','--quiet','--no-checkout',self.repo,origin)
                    git(origin,'checkout','--quiet','--detach',main)
                    require(repository(origin)[0]==main and versions.pair(origin)==(last,oldsk),'Incorrect previous release.')
                files=partner.repin(origin,kit,inputs,old_archive,stock,rel,commit,tree)
                if transition:
                    for relpath in ('build-inputs.json',partner.VERIFY+'Publisher.json',partner.VERIFY+'Upstream.json'):
                        require(sha(origin/relpath)==sha(source/relpath),'Reviewed upstream pins differ: '+relpath)
                    partner.kit_data(source,inputs)
                versions.advance(source,previous,target,sk)
                checks.restore(job,source,stock,sdk,target,sk,say,self.tools)
                say('Cross-checking unique names and bases against two public catalogues')
                report=supplement.prepare(source,job/'Input',stock,job)
                say('Testing the original Sidekick parser and trade queries offline')
                checks.native_scan(job,source,self.tools)
                supplement.apply(source,job,report)
                git(source,'diff','--check')
                if git(source,'status','--porcelain'):
                    require(mode!='feature','The feature checkout is not pinned to this release.')
                    git(source,'add','--update')
                    git(source,'-c','user.name=Celador420','-c','user.email=143838062+Celador420@users.noreply.github.com',
                        'commit','-m',f'Pair Facet {target} with Sidekick {sk}')
                candidate,tree_id=repository(source)
                require(git(source,'rev-parse','HEAD^')==main,'The candidate must be based on approved main.')
                store(job/'Provenance.json',dict(partner=rel['html_url'],windows=asset(rel,ASSET,True)['digest'],
                       commit=commit['sha'],sourceVerified=True,commitSignature=commit['commit']['verification']['reason'],changed=files,sdk=SDK_URL,sdkSHA512=SDK_HASH,
                       previous=previous['html_url'],previousZip=archive['digest'],kitSHA256=sha(kit),catalogue=report))
                logs=checks.build(job,source,old_zip,target,sk,say,self.tools,report['scanned'])
                require(logs['UniqueCases.json']==report['identities'],'The unique replay cases changed.')
                logs['Provenance.json']=sha(job/'Provenance.json')
                say('Checking the final files and release metadata')
                require(head(self.repo)==base and repository(source)==(candidate,tree_id),'Source changed during testing.')
                require(api(FACET,'git/ref/heads/main')['object']['sha']==main and
                        api(FACET,'releases/latest')['id']==previous['id'] and
                        asset(api(PARTNER,'releases/latest'),ASSET,True)['digest']==released['digest'],
                        'A newer release appeared during preparation. Check again.')
                content=versions.describe(assets,target,sk,oldsk,mode=='feature')
                plan=dict(version=target,sidekick=sk,previous=last,previousId=previous['id'],
                          main=main,base=base,commit=candidate,tree=tree_id,upstream=commit['sha'],
                          upstreamHash=released['digest'],changed=files,logs=logs,prepared=utc(),**content)
                draft=plain(self.drafts/job.name)
                draft.mkdir()
                git(source,'clone','--quiet','--local','--no-hardlinks','--no-tags','--no-checkout',source,draft/'Source')
                git(draft/'Source','checkout','--quiet','--detach',candidate)
                require(repository(draft/'Source')==(candidate,tree_id),'Staged source differs.')
                (draft/'Assets').mkdir()
                for name,meta in plan['assets'].items():
                    shutil.copyfile(job/'Assets'/name,draft/'Assets'/name)
                    require(sha(draft/'Assets'/name)==meta['sha256'],'Staged file differs.')
                for name,expected in logs.items():
                    shutil.copyfile(job/name,draft/name)
                    require(sha(draft/name)==expected,'Staged proof differs.')
                store(draft/'Draft.json',plan)
                store(draft/'Release.md',content['body'].encode('utf-8'))
                store(self.ready,dict(id=job.name,sha256=sha(draft/'Draft.json')))
                self.say('ready',f'Facet {target} is ready for your approval.',**context)
                # The draft is durable on a separate path. Discard only the fresh
                # disposable folders owned by this successful job, leaving its logs.
                try:
                    self.trim(job,draft)
                except (OSError,Stop) as exc:
                    store(job/'Cleanup.txt',str(exc).encode('utf-8'))
            except Exception as exc:
                self.say('blocked',str(exc)[:480] or type(exc).__name__,**context)
                raise

    def trim(self,job,draft):
        require(plain(job).parent==plain(self.workspace) and len(job.name)==12 and
                all(c in '0123456789abcdef' for c in job.name) and self.receipt()[0]==draft and
                plain(draft).parent==plain(self.drafts),'Refused an unexpected scratch path.')
        for name in ('QA','Input','Cache','Replay','Native','Output','Source','Assets','Cleanup','Baseline'):
            folder=plain(job/name)
            require(folder.parent==job and folder.name==name,'Invalid staging directory.')
            if folder.is_dir():
                for root,dirs,files in os.walk(folder,followlinks=False):
                    for n in dirs:
                        require(not (Path(root)/n).lstat().st_file_attributes & 1024,'Skipped linked directory.')
                shutil.rmtree(folder)

    @staticmethod
    def repo_info(slug):
        return api(slug,'')
