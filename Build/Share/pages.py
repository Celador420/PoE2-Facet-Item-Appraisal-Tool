"""Verify the shipped player documents with the existing isolated, offline catalogue checks."""
from prepare import *
from html.parser import HTMLParser
from urllib.parse import unquote,urlsplit
w=Path(sys.argv[1]).resolve()
require(w.parent==app/'Verification' and re.fullmatch('Share-[0-9a-f]{12}',w.name),'Unrecognized checkout')
base=w/'Test Ж & 1/Sidekick + Facet'
require((w/'Extraction.txt').is_file(),'Check the extraction first')
class Inspect(HTMLParser):
    def __init__(self):
        super().__init__();self.ids=set();self.links=[]
    def handle_starttag(self,tag,attrs):
        a=dict(attrs)
        if 'id' in a:self.ids.add(a['id'])
        for key in ('href','src'):
            if key in a and not a[key].startswith(('data:','https://')):self.links.append(a[key])
tree={}
for page in ('Start here.html','Files/Reference/Catalogue lookup.html','Files/Facet/Data/Guide.html'):
    p=base/page
    doc=Inspect()
    doc.feed(p.read_text('utf-8-sig'))
    tree[p]=doc
links=0
for page,doc in tree.items():
    for value in doc.links:
        url=urlsplit(value);target=(page.parent/unquote(url.path)).resolve() if url.path else page
        require(target.is_relative_to(base) and target.is_file() and (not url.fragment or url.fragment in tree[target].ids),'Broken link '+value)
        links+=1
require(digest(base/'Files/Reference/Catalogue lookup.html')==digest(app/'Catalogues/Catalogue preview.html'),'Catalogue changed')
print('Checked',links,'local links, images and section anchors')
source=(app/'Catalogues/Build/preview.mjs').read_text('utf-8-sig')
source=source.replace('resolve(work,"../Verification/Preview")','resolve(work,"Pages")').replace("mkdtempSync(join(tmpdir(),'FacetWebQA-'))","mkdtempSync(join(work,'FacetWebQA-'))")
source=source[:source.index('  if(dirname(profile)===resolve(tmpdir())')]+'}\n'
source=source.replace('const file=resolve(work,"../Catalogue preview.html");',r'''
 const extracted=resolve(work,'Test Ж & 1','Sidekick + Facet');
 const file=resolve(extracted,"Files/Reference/Catalogue lookup.html");
 const start=resolve(extracted,'Start here.html');
 const guide=resolve(extracted,'Files/Facet/Data/Guide.html');
 const summary=[];
 for (const [page,key] of [[start,'Start'],[guide,'Guide']]){
   console.log("Loading",key);
   await call('Page.navigate',{url:pathToFileURL(page).href});
   await delay(350);
   for(let i=0;i<80;i++){
     if(await script("document.readyState==='complete' && document.querySelector('h1')!==null"))break;
     await delay(55);
   }
   await script("for(let i of document.images)i.loading='eager'");
   for(let i=0;i<60;i++){
     if(await script("Array.from(document.images).every(i=>i.complete&&i.naturalWidth>0)"))break;
     await delay(75);
   }
   assert.equal(await script("Array.from(document.images).filter(x=>!x.naturalWidth).length"),0);
   if(key==='Start')await script("for(let d of document.querySelectorAll('details'))d.open=true");
   for(const width of [1366,1000,768,680,440,390,320]){
     await size(width,950);await delay(60);
     const stats=await script("({width:document.documentElement.clientWidth,scroll:document.documentElement.scrollWidth,images:document.images.length})");
     assert.ok(stats.scroll<=stats.width+1,JSON.stringify([key,width,stats]));
     summary.push([key,width,stats.images]);
     if(key==='Start'&&width===1366)await snap('Start');
   }
 }
 assert.equal(await script("document.querySelector('a[href*=Catalogue]').href"),pathToFileURL(file).href);
 writeFileSync(join(shots,"Documents.json"),JSON.stringify(summary,null,2));
 console.log("Guide and launch page",summary.length,"layouts");
''')
require('const extracted=' in source and 'tmpdir()' not in source,'Unexpected browser test template')
(w/'page-tests.mjs').write_text(source,encoding='utf-8')
