[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '..\..')).FullName
$dir=Get-Item -LiteralPath $Work
if($dir.Parent.FullName -ne (Join-Path $root 'Verification') -or $dir.Name -notmatch '^Share-[a-f0-9]{12}$' -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid QA directory'}
$base=Join-Path $dir.FullName 'Test Ж & 1\Sidekick + Facet'
$manifest=Get-Content -LiteralPath (Join-Path $dir.FullName 'manifest.json') -Raw -Encoding utf8 |ConvertFrom-Json -AsHashtable
if(!(Test-Path -LiteralPath (Join-Path $dir.FullName 'Extraction.txt'))){throw 'Verify extraction first'}
$expected=Get-Content -LiteralPath (Join-Path $root 'Verification\Paired examples.json') -Raw -Encoding utf8 |ConvertFrom-Json
$remove=Join-Path $base 'Uninstall Facet.exe'
if((Get-FileHash -LiteralPath $remove).Hash -ne $manifest.entries['Uninstall Facet.exe']){throw 'Wrong uninstaller'}
$verify=Start-Process -FilePath $remove -ArgumentList '--verify' -WorkingDirectory $base -WindowStyle Hidden -Wait -PassThru
if($verify.ExitCode -ne 0){throw 'Portable uninstall inventory failed'}
# Only the previously verified, freshly extracted QA copy is used. Prove that
# neither entry point can read the optional lookup during the appraisals.
$lookup=Join-Path $base 'Files\Reference\Catalogue lookup.html'
if((Get-FileHash -LiteralPath $lookup).Hash -ne $manifest.entries['Files/Reference/Catalogue lookup.html']){throw 'Wrong optional page'}
$held=Join-Path $dir.FullName 'Reference held during preflight.bin'
if((Test-Path -LiteralPath $held) -or (Get-Item -LiteralPath $lookup).FullName -ne $lookup -or ((Get-Item -LiteralPath $lookup).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid QA lookup'}
Move-Item -LiteralPath $lookup -Destination $held
try {
if(Test-Path -LiteralPath $lookup){throw 'Remove the optional lookup from the QA copy during preflight'}
$results=foreach($mode in 'standalone','paired'){
    $isPair=$mode -eq 'paired'
    $file=if($isPair){'Sidekick + Facet.exe'}else{'Files/Facet/Facet.exe'}
    $trace=Join-Path $dir.FullName "$mode.trace"
    $exe=Join-Path $base $file
    if((Get-FileHash -LiteralPath $exe).Hash -ne $manifest.entries[$file]){throw 'Wrong executable'}
    $info=[Diagnostics.ProcessStartInfo]::new($exe,'--self-test')
    $info.WorkingDirectory=$dir.FullName
    $info.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.Environment['DOTNET_ROOT_X64']=$info.Environment['DOTNET_ROOT']=Join-Path $dir.FullName 'unavailable'
    $info.Environment['DOTNET_HOST_TRACE']='1'
    $info.Environment['DOTNET_HOST_TRACEFILE']=$trace
    $info.Environment['DOTNET_DISABLE_GUI_ERRORS']='1'
    $info.Environment['DOTNET_MULTILEVEL_LOOKUP']='0'
    $info.Environment['DOTNET_CLI_TELEMETRY_OPTOUT']='1'
    $p=[Diagnostics.Process]::Start($info)
    if(!$p.WaitForExit(30000)){throw "Timeout in $mode isolated test"}
    if($p.ExitCode -ne 0){
        if(Test-Path -LiteralPath $trace){Get-Content -LiteralPath $trace -Tail 10|ForEach-Object {Write-Warning $_.Substring(0,[Math]::Min(230,$_.Length))}}
        throw "$mode failed with code $($p.ExitCode)"
    }
    $reportPath=Join-Path $base 'Files\Local\self-test.json'
    $r=Get-Content -LiteralPath $reportPath -Raw -Encoding utf8|ConvertFrom-Json
    if($r.pairedPreflight -ne $isPair -or $r.samples.Count -ne 11 -or (Compare-Object $expected.samples $r.samples)){throw 'Self-test differs'}
    if($r.app -ne '0.6.0.0' -or $r.checkedVariants.Count -ne 27 -or (Compare-Object $expected.checkedVariants $r.checkedVariants -SyncWindow 0)){throw 'Different built-in catalogue results'}
    foreach($prop in 'app','league','game','bases','mods','uniques','socketables','referenceDigest','referenceBases','referenceModifiers','pairRules','specialJewels'){if($r.$prop -ne $expected.$prop){throw "Wrong $prop"}}
    $txt=[IO.File]::ReadAllText($trace)
    foreach($piece in 'host\fxr\10.0.16\hostfxr.dll','shared\Microsoft.NETCore.App\10.0.16\coreclr.dll','shared\Microsoft.WindowsDesktop.App\10.0.16\PresentationFramework.dll'){
        if(!$txt.Contains('Runtime\'+$piece,[StringComparison]::OrdinalIgnoreCase)){throw "Check where $piece loaded"}
    }
    Copy-Item -LiteralPath $reportPath -Destination (Join-Path $dir.FullName "$mode.json")
    "$mode passed, $($r.samples.Count) original examples and $($r.checkedVariants.Count) built-in checks without lookup page. Paired preflight = $($r.pairedPreflight). Verified private .NET 10.0.16 host, core and desktop runtime with host tracing. No game or interactive windows."
}
} finally {
    Move-Item -LiteralPath $held -Destination $lookup
}
if((Get-FileHash -LiteralPath $lookup).Hash -ne $manifest.entries['Files/Reference/Catalogue lookup.html']){throw 'QA page restore failed'}
$results|Tee-Object -FilePath (Join-Path $dir.FullName 'Launch.txt')
