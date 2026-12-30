# Windows QA runs entirely inside a new short scratch directory. Test hooks
# compile into a separate binary, never the download. Use a verified earlier ZIP.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work,[Parameter(Mandatory)][string]$Scratch,
    [Parameter(Mandatory)][string]$Previous)
$ErrorActionPreference='Stop'
$root=(Get-Item (Join-Path $PSScriptRoot '../..')).FullName
$workdir=Get-Item -LiteralPath $Work
$prior=Get-Item -LiteralPath $Previous
# Exactly one previous release. The publisher stages new values for each candidate.
$version='0.9.1'
$expectedPrevious='8fe0d67b61aef5abe9915fa65d875be5ae24ae538ce105799bdb57161ce92027'
if((Get-FileHash -LiteralPath $prior.FullName -Algorithm SHA256).Hash -ne $expectedPrevious){
    throw "Expected the verified Windows ZIP for Facet $version"
}
$base=[IO.Path]::GetFullPath($Scratch)
if((Test-Path -LiteralPath $base) -or $base.Length -gt 70 -or $base.StartsWith('\\')){throw 'Use a short, fresh local output path'}
for($dir=[IO.DirectoryInfo]::new($base);$dir;$dir=$dir.Parent){
    if($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Use a local directory without links'}
}
$installer=& "$PSScriptRoot/Build-Setup.ps1" -Work $workdir.FullName -QA
$setup=Join-Path $base 'TestSetup.exe'
[void][IO.Directory]::CreateDirectory($base)
Copy-Item -LiteralPath $installer -Destination $setup
$manifest=Get-Content -LiteralPath (Join-Path $workdir.FullName 'manifest.json') -Raw|ConvertFrom-Json -AsHashtable
if((Get-FileHash $installer).Hash -ne (Get-FileHash $setup).Hash){throw 'Setup QA image mismatch'}
function Write-SetupFixture($path,$value){
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path,$value)
}
Write-SetupFixture "$base/QA.sandbox" 'test'
Write-SetupFixture "$base/Stock/Sidekick.exe" 'original'
function Invoke-SetupTrial([string]$name,[string]$failure=''){
    $result=Start-Process -FilePath $setup -ArgumentList '--qa',$name -Wait -WindowStyle Hidden -PassThru
    if($result.ExitCode -ne 0){
        $errorText=Get-Content -LiteralPath "$base/failure.txt" -Raw
        if(!$failure -or !$errorText.Contains($failure)){throw $errorText}
    }elseif($failure){throw "Unexpected success for $failure"}
    if((Get-ChildItem -LiteralPath $base -Directory -Force -Filter '.Facet-*')){throw 'Incomplete staging cleanup'}
    if([IO.File]::ReadAllText("$base/Stock/Sidekick.exe") -ne 'original'){throw 'Stock fixture changed'}
}
function Confirm-SetupTree($path,$entries){
    foreach($entry in $entries.GetEnumerator()){
        if((Get-FileHash -LiteralPath (Join-Path $path $entry.Key)).Hash -ne $entry.Value){throw "Wrong bytes for $($entry.Key)"}
    }
}
function Read-FixtureTree($path){
    $entries=@{}
    foreach($file in Get-ChildItem -LiteralPath $path -File -Recurse -Force){
        $entries[[IO.Path]::GetRelativePath($path,$file.FullName)]=(Get-FileHash -LiteralPath $file.FullName).Hash
    }
    return $entries
}
function Confirm-PrivateFixtures($path,$expected){
    foreach($entry in $expected.GetEnumerator()){
        if([IO.File]::ReadAllText((Join-Path $path $entry.Key)) -ne $entry.Value){throw "Changed private fixture $($entry.Key)"}
    }
}
$private=@{'Files/Local/paired-keys.json'='test-only binding';'Files/Local/settings.json'='test-only setting';'Files/Local/saved/test.txt'='test-only saved item';
    'Files/Local/saved.json'='test-only saved list';
    'Files/Sidekick add-on/Edition/Sidekick.runtimeconfig.dev.json'='local override test';'Files/Sidekick add-on/Edition/Sidekick.exe.WebView2/test.txt'='web';
    'Notes/keep.txt'='other'}
$target=Join-Path $base 'Pair'
$link=Join-Path $base 'Facet (PoE 2).lnk'
$legacy=Join-Path $base 'Legacy'
Write-SetupFixture "$legacy/Share/info.txt" 'not for import'
Write-SetupFixture "$legacy/App 0.4/Facet.exe" 'dummy launcher marker'
Write-SetupFixture "$legacy/Sidekick add-on/Edition/Facet.local.txt" 'dummy manifest marker'
Write-SetupFixture "$legacy/Sidekick add-on/Edition/Sidekick.exe" 'dummy legacy marker'
Write-SetupFixture "$legacy/Local/Market/ignored.json" 'private cache'
$import=@{'Files/Local/paired-keys.json'='{}';'Files/Local/settings.json'='{"test":"settings"}';'Files/Local/saved.json'='[]';
    'Files/Sidekick add-on/Edition/Sidekick.runtimeconfig.dev.json'='{"runtimeOptions":{"configProperties":{"System.Net.DisableIPv6":false}}}'}
foreach($entry in $import.GetEnumerator()){Write-SetupFixture (Join-Path $legacy $entry.Key.Substring(6)) $entry.Value}
$zip=[IO.Compression.ZipFile]::OpenRead($prior.FullName)
try{[IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('Sidekick + Facet/Files/Facet/Facet.dll'),"$legacy/App 0.4/Facet.dll")}
finally{$zip.Dispose()}
$preserved=Read-FixtureTree $legacy
$profileFixture=Join-Path $base 'Sidekick'
foreach($file in 'sidekick.db','sidekick.db-wal','sidekick.db-shm','Browser/session.fixture'){
    Write-SetupFixture "$profileFixture/$file" ([guid]::NewGuid().ToString())
}
$sessionFiles=Read-FixtureTree $profileFixture
Invoke-SetupTrial 'Sidekick' 'outside the Sidekick profile'
Invoke-SetupTrial 'Pair'
Confirm-SetupTree $profileFixture $sessionFiles
if(!(Test-Path -LiteralPath $link)){throw 'Missing sandbox Start menu link'}
Confirm-SetupTree $target $manifest.entries
Confirm-PrivateFixtures $target $import
Confirm-SetupTree $legacy $preserved
if(Test-Path -LiteralPath "$target/Files/Local/Market/ignored.json"){throw 'Imported a private cache'}
Write-Host "Fresh install verified $($manifest.entries.Count) files, local-only import and shortcut"
foreach($entry in $private.GetEnumerator()){Write-SetupFixture (Join-Path $target $entry.Key) $entry.Value}
Invoke-SetupTrial 'Pair'
Confirm-PrivateFixtures $target $private
Confirm-SetupTree $target $manifest.entries
Write-Host 'Same-version repeat kept private data and checked every file'
$changed=Join-Path $target 'Files/Facet/Data/Guide.html'
[IO.File]::AppendAllText($changed,'Modified locally')
$before=Read-FixtureTree $target
Invoke-SetupTrial 'Pair' 'local program file differs'
Confirm-SetupTree $target $before
Write-Host 'Changed program file refused before replacing any files'
$foreign=Join-Path $base 'Stock'
Invoke-SetupTrial 'Stock' 'empty folder'
if(@(Get-ChildItem -LiteralPath $foreign).Count -ne 1){throw 'Changed stock directory'}
Write-Host 'Separate stock directory rejected'
[IO.Compression.ZipFile]::ExtractToDirectory($prior.FullName,$base)
$old=Join-Path $base 'Upgrade'
[IO.Directory]::Move((Join-Path $base 'Sidekick + Facet'),$old)
foreach($entry in $private.GetEnumerator()){Write-SetupFixture (Join-Path $old $entry.Key) $entry.Value}
Write-SetupFixture "$old/simulate-error" 'test-only'
$earlier=Read-FixtureTree $old
Invoke-SetupTrial 'Upgrade' 'Simulated interruption'
Confirm-SetupTree $old $earlier
Confirm-SetupTree $profileFixture $sessionFiles
if(@(Get-ChildItem -LiteralPath $old -File -Recurse -Force).Count -ne $earlier.Count){throw 'Rollback left extra files'}
Write-Host "Mid-update failure restored all $($earlier.Count) original files"
[IO.File]::Move("$old/simulate-error","$base/simulation-complete")
$shortcutHash=(Get-FileHash -LiteralPath $link).Hash
# Reproduce a process interruption after one atomic replacement and
# before the inventory was replaced, then exercise the in-app handoff.
$relative='Files/Facet/Facet.dll'
if((Get-FileHash -LiteralPath (Join-Path $old $relative)).Hash -eq (Get-FileHash -LiteralPath (Join-Path $target $relative)).Hash){
    throw 'The partial update must change a real program file.'
}
$step=Join-Path $base 'partial.dll'
Copy-Item -LiteralPath (Join-Path $target $relative) -Destination $step
[IO.File]::Replace($step,(Join-Path $old $relative),"$base/earlier-facet.dll")
$handoff=Join-Path $old 'Files/Local/Updates'
[void][IO.Directory]::CreateDirectory($handoff)
$auto=Join-Path $handoff 'TestSetup.exe'
Copy-Item -LiteralPath $installer -Destination $auto
$digest=(Get-FileHash -LiteralPath $auto).Hash
if($digest -ne (Get-FileHash -LiteralPath $installer).Hash){throw 'Wrong test updater'}
$ticket=[guid]::NewGuid().ToString('N')
$marker=Join-Path $handoff "apply-$ticket.txt"
[IO.File]::WriteAllText($marker,$digest)
$proc=Start-Process -FilePath $auto -ArgumentList '--qa-pair',$ticket -Wait -PassThru -WindowStyle Hidden
if($proc.ExitCode -or (Test-Path -LiteralPath $marker)){throw "Paired restart failed. $(Get-Content "$handoff/failure.txt" -Raw -ErrorAction SilentlyContinue)"}
Write-Host 'Resumed a partially applied upgrade through a verified single-use request. Progress and verification completed.'
# Check a replay and a newly authorized same-version restart separately.
foreach($repeat in @($false,$true)){
    $why=if($repeat){'Already updated.'}else{'Invalid package.'}
    if($repeat){
        $ticket=[guid]::NewGuid().ToString('N')
        $marker=Join-Path $handoff "apply-$ticket.txt"
        [IO.File]::WriteAllText($marker,$digest)
    }
    $proc=Start-Process -FilePath $auto -ArgumentList '--qa-pair',$ticket -Wait -PassThru -WindowStyle Hidden
    $errorText=[IO.File]::ReadAllText("$handoff/failure.txt")
    if(!$proc.ExitCode -or (Test-Path -LiteralPath $marker) -or !$errorText.Contains($why)){throw "Unexpected repeat response. $errorText"}
}
Write-Host 'Used ticket refused. Already completed pair refused with a new ticket.'
Confirm-SetupTree $old $manifest.entries
Confirm-PrivateFixtures $old $private
Confirm-SetupTree $profileFixture $sessionFiles
Write-Host 'Sidekick profile, session fixtures and local overrides unchanged through upgrade and rollback.'
if((Get-FileHash -LiteralPath $link).Hash -ne $shortcutHash){throw 'Unrelated shortcut replaced'}
Write-Host "Upgrade from $version verified both components. Private files and other shortcut unchanged."
$qaRemove=Join-Path $target 'Uninstall Facet.exe'
# Compile a test-only uninstaller from the same manifest. Keep the existing
# data fixtures and one locally changed program file to check retention.
[IO.File]::Move($qaRemove,"$base/original-uninstaller.exe")
$helper=@'
import hashlib,json,sys
from pathlib import Path
sys.path.insert(0,str(Path(sys.argv[1])/'Build'))
import uninstaller
spec=json.loads((Path(sys.argv[2])/'manifest.json').read_text('utf-8'))['entries']
spec.pop('Files/Checksums.sha256')
spec.pop(uninstaller.NAME)
path=Path(sys.argv[3])
exe=uninstaller.build(spec,portable=True,qa=True)
path.write_bytes(exe)
spec[uninstaller.NAME]=hashlib.sha256(exe).hexdigest().upper()
(path.parent/'Files/Checksums.sha256').write_bytes(''.join(spec[n]+'  '+n+'\r\n' for n in sorted(spec)).encode())
'@
& python -B -X utf8 -c $helper $root $workdir.FullName $qaRemove
if($LASTEXITCODE){throw 'Uninstaller test helper failed'}
Write-SetupFixture "$target/QA.sandbox" 'test-only'
$result=Start-Process -FilePath $qaRemove -ArgumentList '--qa' -WindowStyle Hidden -Wait -PassThru
if($result.ExitCode -or (Test-Path -LiteralPath $link) -or (Test-Path -LiteralPath "$target/Sidekick + Facet.exe")){throw 'Portable removal failed'}
Confirm-PrivateFixtures $target $private
if((Get-FileHash $changed).Hash -ne $before['Files\Facet\Data\Guide.html']){throw 'Changed guide lost'}
if(@(Get-ChildItem -LiteralPath $target -File -Recurse -Force).Count -ne ($private.Count+2)){throw 'Unexpected files after removal'}
Confirm-SetupTree $old $manifest.entries
if([IO.File]::ReadAllText("$base/Stock/Sidekick.exe") -ne 'original'){throw 'Changed stock fixture'}
Confirm-SetupTree $legacy $preserved
Write-Host 'Removal kept personal files, changed guide, independent installation and stock fixture. Matching shortcut removed.'
Confirm-SetupTree $profileFixture $sessionFiles
