"""Assemble an isolated source tree. No active app, profile or cache is copied."""
from pathlib import Path
import json,sys,hashlib,shutil,re,subprocess
here=Path(__file__).resolve().parent
app=here.parents[1]
link=app/'Sidekick add-on'
sys.path.insert(0,str(link/'Build'))
from vendor import require,digest,plain
def copy(orig,new,expected=''):
    plain(orig)
    if expected: require(digest(orig)==expected,'Changed source '+str(orig))
    new.parent.mkdir(exist_ok=True,parents=True)
    require(not new.exists(),'Refusing to overwrite '+str(new))
    shutil.copyfile(orig,new)
def setup(w):
    require(w.parent==app/'Verification' and re.fullmatch('Share-[0-9a-f]{12}',w.name) and not w.exists(),'Use a new share work folder')
    w.mkdir()
    def stage(s,expected=''):copy(app/s,w/s,expected)
    def write(p,s):
        p.parent.mkdir(exist_ok=True,parents=True)
        with p.open('x',encoding='utf-8',newline='\n') as f:f.write(s)
    for path in ('Verification/Screens','Sidekick add-on/Verification','Sidekick add-on/Build/Module','Sidekick add-on/Build/Generator','Sidekick add-on/Tests'):
        (w/path).mkdir(exist_ok=True,parents=True)
    # Restrict inputs to the deployed nine-file kit.
    manifest=app/'Verification/App SHA256.txt'
    # The desktop preflight just generated and checked this build's manifest.
    require(manifest.is_file(),'Run Build-Local.ps1 with -Portable in a clean output folder')
    names=set()
    for line in manifest.read_text('utf-8-sig').splitlines():
        h,s=line.split('  ',1)
        require(s in ('Facet.exe','Facet.dll','Facet.deps.json','Facet.runtimeconfig.json','Data\\Facet.ico','Data\\Notices.txt','Data\\samples.json','Data\\catalogue.json','Data\\Guide.html') and s not in names,'Unexpected preflight path')
        orig=app/'App 0.4'/s
        require(digest(plain(orig))==h.lower(),'Installed app differs '+s)
        names.add(s)
        if s.startswith('Data\\'): copy(orig,w/s,h.lower())
    require(len(names)==9,'Incomplete Facet release')
    copy(link/'Sidekick + Facet.ico',w/'Combined.ico','25249eb2d949c2f1c7c6d1bf584c3d5269d6c43d69ccc8f16a63a01199ec0b24')
    for p in (app/'Source').glob('*.cs'):
        if p.name!='ReductionTable.g.cs':stage(p.relative_to(app))
    # Rebuild the signed stat table in this clean tree from the same
    # publisher-verified dictionaries. No build tooling ships to players.
    for p in ('Build/Partner/partner_trust.py','Sidekick add-on/Verification/Publisher.json',
              'Sidekick add-on/Vendor/Stock/current/_data/poe2/en/stats.json',
              'Sidekick add-on/Vendor/Stock/current/_data/poe2/en/trade-stats.json'):
        stage(p)
    for data in ('manifest.json','crafting.json','patterns.json','variants.json','options.json','examples.json'):
        stage('Catalogues/Data/'+data)
    stage('Source/app.manifest')
    copy(here/'Entry.cs',w/'Source/Entry.cs')
    for p in (app/'Tests').iterdir():
        if p.suffix in ('.cs','.json'):stage(p.relative_to(app))
    for p in ('Research/scout-pairs.json','Research/scout-pairs-epoch.txt','Research/Scout-sixhours.json','Research/observed-ranges.json','Verification/Version-at-publish.json','Research/side-tree.json'):
        stage(p)
    for file in ('Build/Generator/Generator.csproj','Build/Module.csproj.template','Plugin/UniqueSupplement.json','Build/stage.py','Verification/Upstream.json','Tests/Facet.Link.Tests.csproj','NuGet.Config'):
        stage('Sidekick add-on/'+file)
    copy(link/'NuGet.Config',w/'NuGet.Config')
    for d,glob in [('Tests','*.cs'),('Plugin','*.cs'),('Plugin','*.razor')]:
        for p in (link/d).glob(glob):stage(p.relative_to(app))
    for item in json.loads((w/'Research/side-tree.json').read_text('utf-8-sig'))['tree']:
        if item['type']=='blob' and item['path'].startswith(('src/Sidekick.Modules.Items/','src/Sidekick.Localization.Generators/')):
            stage('Sidekick add-on/Vendor/Source/'+item['path'])
    sub=w/'Sidekick add-on'
    subprocess.run([sys.executable,'-B','-X','utf8','Build/stage.py'],cwd=sub,check=True)
    require(digest(w/'Source/ReductionTable.g.cs')==digest(app/'Source/ReductionTable.g.cs'),
            'Portable and development trade dictionaries differ')
    for p in [sub/'Build/Module/Sidekick.Modules.Items.csproj',sub/'Tests/Facet.Link.Tests.csproj']:
        s=p.read_text('utf-8-sig')
        s,n=re.subn('<Stock>[^<]+</Stock>',lambda m:'<Stock>'+str(link/'Vendor/Stock/current')+'</Stock>',s)
        require(n==1,'Stock references')
        p.write_text(s,encoding='utf-8')
    # Only the portable build uses the app-local Windows Desktop runtime.
    project=(app/'Source/Facet.csproj').read_text('utf-8-sig').replace('net8.0-windows','net10.0-windows')
    project=project.replace('<DebugType>embedded</DebugType>',r'''<DebugType>none</DebugType>
    <StartupObject>Facet.PortableEntry</StartupObject>
    <ApplicationIcon>..\Combined.ico</ApplicationIcon>
    <AppHostDotNetSearch>AppRelative</AppHostDotNetSearch>
    <AppHostRelativeDotNet>..\Runtime</AppHostRelativeDotNet>''')
    project=project.replace('</Project>',r'''  <Target Name="PairedHost" AfterTargets="Publish" DependsOnTargets="_GetAppHostPaths;_GetAppHostCreationConfiguration">
    <CreateAppHost AppHostSourcePath="$(AppHostSourcePath)"
      AppHostDestinationPath="$(PublishDir)Sidekick + Facet.exe"
      AppBinaryName="Files\Facet\Facet.dll"
      IntermediateAssembly="@(IntermediateAssembly->'%(FullPath)')"
      WindowsGraphicalUserInterface="true"
      DotNetSearchLocations="AppRelative"
      AppRelativeDotNet="..\Runtime" />
  </Target>
</Project>''')
    write(w/'Source/Facet.csproj',project)
    write(w/'Tests/Tests.csproj',(app/'Tests/Tests.csproj').read_text('utf-8-sig').replace('net8.0-windows','net10.0-windows'))
    write(w/'Directory.Build.props','''<Project><PropertyGroup>
      <DebugType>none</DebugType><DebugSymbols>false</DebugSymbols>
      <NuGetAudit>false</NuGetAudit><Deterministic>true</Deterministic>
      <UseSharedCompilation>false</UseSharedCompilation>
      <PathMap>$(MSBuildThisFileDirectory)=/_/</PathMap>
    </PropertyGroup></Project>''')
    print('Isolated source and tests ready in '+w.name)
if __name__=='__main__':setup(Path(sys.argv[1]).resolve())
