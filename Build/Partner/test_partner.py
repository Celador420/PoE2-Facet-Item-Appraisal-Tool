"""Offline tests. Fixture responses cannot publish, install or run another Sidekick."""
import copy
import hashlib
from pathlib import Path
import shutil
import tempfile
import unittest
from urllib.parse import parse_qs, urlsplit

from shared import (API, ASSET, BOT, FACET, OWNER, PARTNER, PUBLIC, UPSTREAM,
                    Stop, asset, filenames, read, sha, store)
import checks
import partner
import partner_trust
import release
import supplement
import versions


def published(v, sk, upstream=False):
    owner,slug,repo=(BOT,PARTNER,UPSTREAM) if upstream else (OWNER,FACET,PUBLIC)
    tag='v'+(sk if upstream else v)
    def entry(name):
        return dict(name=name,size=123,digest='sha256:'+'a'*64,state='uploaded',
                    browser_download_url=repo+'/releases/download/'+tag+'/'+name,uploader=dict(id=owner))
    return dict(id=50,tag_name=tag,draft=False,prerelease=False,url=API+slug+'/releases/50',
                published_at='2026',author=dict(id=owner),html_url=repo+'/releases/tag/'+tag,
                assets=[entry(n) for n in ([ASSET] if upstream else filenames(v,sk))])


def fixture(t):
    base=published('1.0.0','2026.11.1')
    plan=dict(main='c'*40,commit='d'*40,tree='e'*40,previous='1.0.0',previousId=base['id'],
              version='1.0.1',sidekick='2026.11.2')
    folder=t/'Assets'
    folder.mkdir()
    for n in filenames(plan['version'],plan['sidekick'])[:3]:
        store(folder/n,n.encode())
    plan.update(versions.describe(folder,'1.0.1','2026.11.2','2026.11.1',False))
    return plan


class Service:
    def __init__(self,plan):
        self.latest=published(plan['previous'],'2026.11.1')
        self.plan=plan
        self.main=plan['main']
        self.tag=None
        self.entry=None
        self.calls=[]
        self.bad_digest=False
        self.fail=0
        self.user=OWNER

    def push(self,job,plan):
        self.calls.append('git')
        self.main=plan['commit']
        self.tag=dict(object=dict(sha=self.main))

    def rest(self,path,*,method='GET',body=None,upload=None,missing=False):
        if path=='':
            return dict(id=1501269192,full_name=FACET,owner=dict(id=OWNER),default_branch='main',private=False,archived=False)
        if path=='/user':
            return dict(id=self.user)
        if path=='/releases/latest':
            return self.latest
        if path=='/git/ref/heads/main':
            return dict(object=dict(sha=self.main))
        if path.startswith('/git/ref/tags/'):
            return self.tag
        if path.startswith('/git/commits/'):
            return dict(tree=dict(sha=self.plan['tree']))
        if path=='/releases?per_page=100':
            return [self.entry] if self.entry else []
        if path=='/releases' and method=='POST':
            self.calls.append('draft')
            assert body['draft'] and not body['prerelease']
            self.entry=dict(id=51,url=API+FACET+'/releases/51',author=dict(id=self.user),
                            assets=[],html_url=PUBLIC+'/releases/tag/'+body['tag_name'],**body)
            return self.entry
        if path.startswith('/releases/51/assets?name='):
            if self.fail and len(self.entry['assets'])==self.fail:
                self.fail=0
                raise Stop('Test interrupted upload')
            fields=parse_qs(urlsplit(path).query,strict_parsing=True)
            assert fields['name']==[upload.name] and set(fields)=={'name','label'} and len(fields['label'])==1
            self.calls.append(upload.name)
            row=dict(name=upload.name,label=fields['label'][0],size=upload.stat().st_size,state='uploaded',uploader=dict(id=OWNER),
                     digest='sha256:'+('0'*64 if self.bad_digest else sha(upload)),
                     browser_download_url=PUBLIC+'/releases/download/untagged-'+'3'*16+'/'+upload.name)
            self.entry['assets'].append(row)
            return row
        if path=='/releases/51' and method=='GET':
            return self.entry
        if path=='/releases/51' and method=='PATCH':
            assert body['draft'] is False and len(self.entry['assets'])==4
            self.calls.append('published')
            self.entry.update(body,published_at='2026')
            for f in self.entry['assets']:
                f['browser_download_url']=PUBLIC+'/releases/download/'+self.entry['tag_name']+'/'+f['name']
            self.latest=self.entry
            return self.entry
        raise AssertionError((method,path))


class Rules(unittest.TestCase):
    def test_scoped_review(self):
        proof=dict(partner_trust.REVIEWED,verification=False,reason='unsigned',source=partner_trust.SOURCE)
        origin=dict(release=partner_trust.TAG,digest=partner_trust.ZIP,bytes=106013627,matched=True,
                    name=partner_trust.FILE,url=partner_trust.URL)
        self.assertTrue(partner_trust.trusted(proof,origin))
        for key in ('sha','tree','module','inputs','reason','verification','source'):
            self.assertFalse(partner_trust.trusted(dict(proof,**{key:'changed'}),origin),key)
        for key in ('release','digest','bytes','matched','name','url'):
            self.assertFalse(partner_trust.trusted(proof,dict(origin,**{key:'changed'})),key)
        future=dict(origin,release=UPSTREAM+'/releases/tag/v2027.1.1')
        other=dict(proof,sha='b'*40)
        self.assertFalse(partner_trust.trusted(other,future))
        self.assertTrue(partner_trust.trusted(dict(other,verification=True,reason='valid'),future))

    def test_staged_trade_inputs(self):
        with tempfile.TemporaryDirectory() as directory:
            stock=Path(directory).resolve()/'stock'
            packaged=stock.parent/'packaged'
            for root in (stock,packaged):
                data=root/'_data/poe2/en'
                data.mkdir(parents=True)
                for name in ('stats.json','trade-stats.json'):
                    (data/name).write_bytes(name.encode())
            (stock/'test.dll').write_bytes(b'test-only')
            first=packaged/'_data/poe2/en/stats.json'
            first.write_bytes(b'changed')
            with self.assertRaises(Stop):
                checks.stage_test_dependencies(stock,packaged)
            self.assertEqual(first.read_bytes(),b'changed')
            self.assertFalse((packaged/'test.dll').exists())
            first.write_bytes(b'stats.json')
            checks.stage_test_dependencies(stock,packaged)
            self.assertEqual((packaged/'test.dll').read_bytes(),b'test-only')
            with self.assertRaises(Stop):
                checks.stage_test_dependencies(stock,packaged)

    def test_selection(self):
        self.assertIsNone(versions.plan('1.0.0','2026.12.8','2026.12.8','1.0.0',False))
        for sk in ['2026.12.10','2027.1.1']:
            self.assertEqual('1.0.1',versions.plan('1.0.0','2026.12.8',sk,'1.0.0',False))
        self.assertEqual('1.0.1',versions.plan('1.0.1','2026.12.8','2026.12.8','1.0.0',True))
        for sk in ['2026.12.7','2026.12.9-beta','2027.13.1','2027.01.1']:
            with self.assertRaises(Stop):
                versions.plan('1.0.0','2026.12.8',sk,'1.0.0',False)

    def test_untrusted(self):
        response=published('1.0.0','2026.12.8',True)
        self.assertEqual(asset(response,ASSET,True)['name'],ASSET)
        for change in [dict(draft=True),dict(prerelease=True),dict(author=dict(id=0)),
                       dict(html_url=PUBLIC),dict(assets=response['assets']*2)]:
            with self.assertRaises(Stop):
                asset(dict(response,**change),ASSET,True)
        for change in [dict(uploader=dict(id=0)),dict(digest=None),dict(size=0),
                       dict(browser_download_url='https://example.org/'),dict(name='Sidekick-linux-x64.zip')]:
            r=copy.deepcopy(response)
            r['assets'][0].update(change)
            with self.assertRaises(Stop):
                asset(r,ASSET,True)

    def test_previous_developer_files(self):
        v,sk='0.9.1','2026.12.8'
        current=published(v,sk)
        previous=copy.deepcopy(current)
        legacy=['Facet-0.9.1-build-inputs.zip','SHA256SUMS.txt']
        for row,name in zip(previous['assets'][2:],legacy):
            row.update(name=name,browser_download_url=f'{PUBLIC}/releases/download/v{v}/{name}')
        for rel,expected in [(current,list(filenames(v,sk)[2:])),(previous,legacy)]:
            self.assertEqual([a['name'] for a in versions.developer_assets(rel,sk)],expected)
        for rows in [[],current['assets'][:3],current['assets'][:3]+previous['assets'][3:],
                     current['assets']+previous['assets'][2:],current['assets']+current['assets'][2:3]]:
            with self.assertRaises(Stop):
                versions.developer_assets(dict(current,assets=rows),sk)
        current['assets'][2]['browser_download_url']='https://example.com/untrusted.zip'
        with self.assertRaises(Stop):
            versions.developer_assets(current,sk)

    def test_sources(self):
        def item(n,b):
            return dict(path=n,sha=hashlib.sha1(f'blob {len(b)}\0'.encode()+b).hexdigest(),
                        type='blob',size=len(b),mode='100644')
        names=[partner.ITEMS+f'Test{i}.cs' for i in range(100)]+['LICENSE']
        critical=next(iter(partner.SECTIONS))
        old={partner.PREFIX+n:b'first' for n in names}
        edges=partner.SECTIONS[critical]
        section='\n'.join(edges).encode()
        old[partner.PREFIX+critical]=section
        source=dict(tree=[item(n,b'first') for n in names]+[item(critical,section)])
        new=copy.deepcopy(source)
        new['tree'][0]=item(names[0],b'second')
        get=lambda rev,f:b'second'
        self.assertEqual(partner.checked_sources(source,new,old.copy(),'unused',get),[names[0]])
        with self.assertRaises(Stop):
            partner.checked_sources(source,new,old.copy(),'unused',lambda *_:b'wrong bytes')
        new=copy.deepcopy(source)
        new['tree'][-1]=item(critical,section.replace(b'\n',b'\nchanged\n'))
        with self.assertRaises(Stop):
            partner.checked_sources(source,new,old.copy(),'unused',lambda *_:section.replace(b'\n',b'\nchanged\n'))
        new['tree'].pop()
        with self.assertRaises(Stop):
            partner.checked_sources(source,new,old.copy(),'unused',get)
        for n in ['../bad.cs','/bad.cs','evil.targets','file.exe','x:y.cs']:
            with self.assertRaises(Stop):
                partner.subset(dict(tree=source['tree']+[item(partner.ITEMS+n,b'bad')]))

    def test_version_rewrite(self):
        root=Path(__file__).resolve().parents[2]
        v,sk=versions.pair(root)
        with tempfile.TemporaryDirectory() as directory:
            dest=Path(directory)
            for part in ('Build','Source','docs','Sidekick add-on/Build'):
                shutil.copytree(root/part,dest/part,ignore=shutil.ignore_patterns('bin','obj','__pycache__','Module','Work'))
            for f in ('README.md','Build-Local.ps1','Restore-Inputs.ps1'):
                shutil.copyfile(root/f,dest/f)
            versions.advance(dest,published(v,sk),versions.patch(v),sk)
            doc=read(dest/'docs/BUILD.md')
            self.assertIn(filenames(v,sk)[1],doc)
            self.assertIn(f'/v{v}/Verification-SHA256SUMS.txt',doc)
            self.assertIn(f'/v{versions.patch(v)}/Verification-SHA256SUMS.txt',doc)
            self.assertIn(filenames(versions.patch(v),sk)[2],doc)
            self.assertIn(filenames(versions.patch(v),sk)[2],read(dest/'Restore-Inputs.ps1'))
            self.assertIn("$version='"+v+"'",read(dest/'Build/Setup/Test-Setup.ps1'))
            self.assertIn("$expectedPrevious='"+'a'*64+"'",read(dest/'Build/Setup/Test-Setup.ps1'))
            self.assertEqual(versions.pair(dest),(versions.patch(v),sk))


class Catalogue(unittest.TestCase):
    def test_exact(self):
        # A transformed base needs its own market record. The item index
        # can confirm the name and ordinary base but cannot invent a variant.
        data={'bases':{'Sturdy Crossbow':{'type':'Crossbow'}},'uniques':{}}
        classes={'Crossbow':'Crossbows'}
        market={('Gatecrasher','Runeforged Sturdy Crossbow'):('Weapons','gatecrasher-runeforged-sturdy-crossbow'),
                ('Gatecrashers','Sturdy Crossbow'):('Weapons',None),
                ('Gatecrasher','Sturdy Crossbow'):('Armours',None)}
        rows,skipped=supplement.candidates(market,{('Gatecrasher','Sturdy Crossbow')},data,classes,[])
        native=supplement.stock_classes([{'name':'Sturdy Crossbow','itemClassId':'Crossbow'}])
        self.assertEqual((rows,skipped),supplement.candidates(market,{('Gatecrasher','Sturdy Crossbow')},
                         {'bases':{},'uniques':{}},classes,[],native))
        self.assertEqual(2,len(skipped))
        self.assertEqual('Runeforged Sturdy Crossbow',rows[0]['Base'])
        self.assertEqual(rows,supplement.candidates({},set(),data,classes,rows)[0])
        with self.assertRaises(Stop):
            supplement.validated([rows[0],rows[0]])
        with self.assertRaises(Stop):
            supplement.validated([dict(rows[0],DetailsId='unrelated')])
        with self.assertRaises(Stop):
            supplement.validated([dict(rows[0],Name='irrelevant | regular expression')])
        with self.assertRaises(Stop):
            supplement.validated([dict(rows[0],Price=1.2)])
        with self.assertRaises(Stop):
            supplement.read_sources(lambda url:b'[]')

    def test_retire_and_add(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder)
            table=root/supplement.TABLE
            rows=[dict(Name='Unique '+str(i),Base='Sturdy Crossbow',Class='Crossbows',Category='weapon') for i in range(12)]
            store(table,rows[:2])
            cases=root/'UniqueCases.json'
            scan=root/'UniqueCases.json.scan'
            store(cases,rows)
            info={'identities':sha(cases),'previous':sha(table)}
            for offsets in [[-1],[12],[1,1],list(range(6))]:
                store(scan,dict(missing=offsets,unreadable=len(offsets),incorrect=0))
                with self.assertRaises(Stop):
                    supplement.apply(root,root,info)
                self.assertEqual(info['previous'],sha(table))
            store(scan,dict(missing=[1,2],unreadable=1,incorrect=1))
            result=supplement.apply(root,root,info)
            self.assertEqual(result['retired'],[supplement.key(rows[0])])
            self.assertEqual(result['added'],[supplement.key(rows[2])])
            self.assertEqual(supplement.load(table),rows[1:3])
            with self.assertRaises(Stop):
                supplement.apply(root,root,info)


class Approval(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.job=Path(self.tmp.name)
        self.plan=fixture(self.job)
        self.client=Service(self.plan)

    def perform(self):
        return release.transfer(self.client,self.job,self.plan,lambda _:None)

    def test_full(self):
        result=self.perform()
        self.assertFalse(result['draft'])
        self.assertEqual(self.client.calls,['git','draft',*self.plan['assets'],'published'])
        self.perform()
        self.assertEqual(self.client.calls.count('published'),1)

    def test_public_download_order(self):
        result=self.perform()
        names=['Facet-Setup-1.0.1.exe','Sidekick-Facet-1.0.1-SK2026.11.2-Windows-x64.zip',
               'Source-Facet-1.0.1-build-inputs.zip','Verification-SHA256SUMS.txt']
        rows=sorted(result['assets'],key=lambda row:row['name'].lower())
        self.assertEqual(names,[row['name'] for row in rows])
        self.assertEqual(['Facet 1.0.1 Setup','Sidekick Facet 1.0.1 Portable',
                          'Build inputs for developers (ZIP)','SHA-256 checksums'],[row['label'] for row in rows])
        for feature in (True,False):
            body=versions.notes('1.0.1','2026.11.2','2026.11.1',feature)
            for row in rows:
                self.assertIn(row['browser_download_url'],body)
            self.assertLess(body.index(names[0]),body.index(names[1]))
            self.assertLess(body.index(names[1]),body.index('### What changed'))
        sums=read(self.job/'Assets'/names[-1])
        self.assertEqual(sums,''.join(sha(self.job/'Assets'/n)+'  '+n+'\n' for n in names[:3]))

    def test_feature_heading_and_notes_stay_together(self):
        for v,feature in [('0.9.5',True),('0.9.5',False),('0.9.6',True),('0.9.6',False),('0.9.7',True)]:
            folder=self.job/'Assets'
            for name in filenames(v,'2026.12.9')[:3]:
                store(folder/name,name.encode())
            data=versions.describe(folder,v,'2026.12.9','2026.12.8',feature)
            announced=feature and v=='0.9.5'
            recent=feature and v=='0.9.6'
            title='Waystones and Expedition Tablets' if announced else 'Recent map and tablet asks' if recent else 'Sidekick 2026.12.9'
            self.assertEqual('two hours' in data['body'],recent)
            self.assertEqual('five independent sellers' in data['body'],recent)
            self.assertEqual(data['title'],f'Facet {v} · {title}')
            self.assertEqual('Tier 15 and 16 Waystones' in data['body'],announced)
            self.assertEqual('Verisium Remnant' in data['body'],announced)

    def test_wrong_asset_label(self):
        self.client.fail=2
        with self.assertRaises(Stop):
            self.perform()
        self.client.entry['assets'][1]['label']='Setup'
        with self.assertRaises(Stop):
            self.perform()
        self.assertNotIn('published',self.client.calls)

    def test_resume(self):
        self.client.fail=2
        with self.assertRaises(Stop):
            self.perform()
        self.assertTrue(self.client.entry['draft'])
        self.perform()
        self.assertEqual(self.client.calls,['git','draft',*self.plan['assets'],'published'])

    def test_bad_asset(self):
        self.client.bad_digest=True
        with self.assertRaises(Stop):
            self.perform()
        self.assertNotIn('published',self.client.calls)

    def test_account(self):
        self.client.user=0
        with self.assertRaises(Stop):
            self.perform()
        self.assertEqual(self.client.calls,[])

    def test_wrong_main(self):
        self.client.main='1'*40
        with self.assertRaises(Stop):
            self.perform()
        self.assertEqual(self.client.calls,[])

    def test_replaced_release(self):
        self.client.latest['id']+=1
        with self.assertRaises(Stop):
            self.perform()
        self.assertEqual(self.client.calls,[])


if __name__=='__main__':
    unittest.main(verbosity=2)
