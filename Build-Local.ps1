#Requires -Version 7.0
# Compile in a new directory. No download, game input, profile access or installation step.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Kit,
    [Parameter(Mandatory)][string]$Output,
    [switch]$Portable,
    [string]$CatalogueProbe
)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath $PSScriptRoot).FullName
$kitRoot=(Get-Item -LiteralPath $Kit).FullName
$work=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output).TrimEnd('\')
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use 64-bit PowerShell 7 on Windows.'}
if((Test-Path -LiteralPath $work) -or $work.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){
    throw 'Choose a new, empty output path outside the source checkout.'
}
function Assert-BuildStep([string]$Step){
    if($LASTEXITCODE -ne 0){throw "Build failed during $Step ($LASTEXITCODE)"}
}
function Confirm-ToolPublisher([string]$Path,[string]$Name){
    $s=Get-AuthenticodeSignature -LiteralPath $Path
    if($s.Status -ne 'Valid' -or !$s.SignerCertificate.Subject.Contains($Name)){throw "Verify the publisher of $Path."}
}
function Copy-BuildMember([string]$Base,[string]$File,[string]$Expected=''){
    if([IO.Path]::IsPathRooted($File) -or $File -match '(^|[\\/])\.\.?([\\/]|$)|:'){throw 'Invalid input path.'}
    $src=Get-Item -LiteralPath (Join-Path $Base $File)
    if($src.PSIsContainer -or ($src.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Unexpected link at $File"}
    $target=[IO.Path]::GetFullPath((Join-Path $work $File))
    if(!$target.StartsWith($work+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $target)){throw "Invalid destination for $File"}
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    [IO.File]::Copy($src.FullName,$target,$false)
    if($Expected -and (Get-FileHash -LiteralPath $target).Hash -ne $Expected){throw "Incorrect input version for $File"}
}
$python=(Get-Command python.exe -CommandType Application|Select-Object -First 1).Source
$dotnet=(Get-Command dotnet.exe -CommandType Application|Select-Object -First 1).Source
Confirm-ToolPublisher $python 'Python Software Foundation'
Confirm-ToolPublisher $dotnet 'Microsoft Corporation'
$inputs=Get-Content -LiteralPath (Join-Path $root 'build-inputs.json') -Raw |ConvertFrom-Json -AsHashtable
if($inputs.Count -ne 163){throw 'Review the input inventory.'}
foreach($entry in $inputs.GetEnumerator()){Copy-BuildMember $kitRoot $entry.Key $entry.Value}
# The pinned 0.5.0 input kit supplies the original guide.
$guide=Join-Path $work 'Data/Guide.html'
$partner=Get-Content -LiteralPath (Join-Path $root 'Sidekick add-on/Verification/Publisher.json') -Raw |ConvertFrom-Json
$partnerVersion=($partner.release -split '/v')[-1]
$guideText=[IO.File]::ReadAllText($guide).Replace('Facet 0.5.0','Facet 0.9.6').Replace('Sidekick 2026.12.6',"Sidekick $partnerVersion")
$guideText=$guideText.Replace("See the listings","Choose your filters")
$guideText=$guideText.Replace("<p>Start here. Hover a drop and press the keys once. Facet chooses the useful combination, then Sidekick searches. You can inspect the filters on the left and the offers below the card.</p>","<p>Read the local assessment. Modifiers start unchecked. Choose any filters you want and click <b>Search</b> for listings. Opening the editor, changing items and resetting filters never start a trade search.</p>")
$guideText=$guideText.Replace("Practice example · Fulgent Vessel","Example after Search · Fulgent Vessel")
$guideText=$guideText.Replace("For this Emerald the search looks for","For this Emerald you could select")
$guideText=$guideText.Replace("<p><b>Prefer Sidekick’s original filters?</b> Click <b>Undo Facet stats</b>, then <b>Search</b>. If Facet cannot match the important rolls safely, you get Sidekick’s ordinary controls. Check the league, base and any price filters before selling.</p></article>","<p><b>Want suggestions?</b> The optional Facet stats button fills in a set of filters. Adjust them or use <b>Undo Facet stats</b> to restore your previous choices. Check the league, base and any price filters. Press <b>Search</b> when ready.</p></article>")
$guideText=$guideText.Replace("<details><summary>How reliable is the price?</summary>","<details><summary>How strong are the rolls?</summary><p>A higher drop tier improves the initial odds on an unidentified drop. Identify it to see the actual stats. Within an ordinary modifier family, T1 is strongest. Expand the roll details to compare the current band, the best tier allowed at this item level and the ordinary maximum on the base.</p><p>A core effect counts as strong at 60% of the ordinary maximum. Hybrid modifiers stay together. Repeated local increases to one defence count once. Check first highlights a useful combination. The price and its confidence depend on comparable listings. Uniques need matching effects and roll directions.</p></details><details><summary>How reliable is the price?</summary>")
$guideText=$guideText.Replace("Both shortcuts can make a Sidekick search when you press the keys.","The quick shortcut can check eligible items immediately. The full editor waits for Search.")
$guideText=$guideText.Replace("use Ctrl + D to inspect the results and filters.","use Ctrl + D, choose the filters and click Search.")
$guideText=$guideText.Replace("Facet pauses automatic comparisons when it flags a version mismatch.","With a version mismatch only independently verified advanced copies can receive a limited comparison.")
$guideText=$guideText.Replace("Both paired shortcuts can send search criteria through Sidekick.","The quick card can send comparison filters through Sidekick. The full editor sends your criteria when you press Search.")
$guideText=$guideText.Replace("<details><summary>How reliable is the price?</summary>","<details><summary>Compare Ritual rewards</summary><p>Press Ctrl+D and open Ritual · Compare rewards. Enter the Tribute cost and check the whole reward’s Ex total. Use Compare to keep it on the list while you check another reward. Higher Ex per 100 Tribute means more estimated value for the same cost. The list is temporary. It ignores gold, deferrals and time to sell.</p></details><details><summary>How reliable is the price?</summary>")
$guideText=$guideText.Replace("<details><summary>How strong are the rolls?</summary>","<details><summary>Comparisons and updates</summary><p>For a strong melee glove combination, try <b>Compare all gloves</b>. This clears the base, item level and defence minimums. Add damage, evasion or accuracy individually. Use Undo to restore the old query. A warning about underselling identifies a combination worth comparing. Test a higher price and lower it gradually if time allows.</p><p>For exchange items, compare historical trade volumes separately from listing counts. A conflicting price or weak Lineage reference needs a live check. Enter an Ex total manually in Ritual if needed. Legacy jewellery uses the range on the copied item.</p><p>Right-click the tray diamond and choose <b>Check for updates</b>. Startup checks are quiet. You can switch off Check GitHub on launch in Settings. Facet verifies both download checksums and asks when to restart. Both apps update together.</p></details><details><summary>How strong are the rolls?</summary>")
$guideText=$guideText.Replace('<h2>Hover an item. Pick one shortcut.</h2>','<h2>Hover an item. Pick one shortcut.</h2><details><summary>Sort Waystones and tablets</summary><p>Both shortcuts grade these items locally. Ctrl+D also shows Roll details and keeps Search manual. T15 and T16 Waystones prioritise Expedition rewards. Check hazards and revives separately. Tablet quality measures roll positions, with fixed effects and uses shown separately. Look for an extra Verisium Remnant with an extra random map modifier or an extra Runic modifier. More Verisium or markers do different things.</p></details>')
if(!$guideText.Contains("The full editor waits for Search.") -or $guideText.Contains("then Sidekick searches.")){throw "Verify manual search instructions"}
[IO.File]::WriteAllText($guide,$guideText.Replace('<h2>Hover an item. Pick one shortcut.</h2>','<h2>Hover an item. Pick one shortcut.</h2><p>In the tray shortcut editor, click a binding and press Mouse 4 or Mouse 5 over it, then Apply. Use a button with no game action. You can also map a spare mouse button to one chosen keyboard shortcut instead. Use just one method.</p>'))
foreach($dir in @('Source','Tests','Sidekick add-on\Plugin','Sidekick add-on\Tests')){
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $root $dir) -File){
        if($file.Extension -in '.cs','.csproj','.manifest','.razor' -and $file.Name -ne 'ReferenceBindings.cs'){Copy-BuildMember $root (Join-Path $dir $file.Name)}
    }
}
foreach($file in @('Data\Facet.ico','Tests\comparison-cases.json','Build\Test-Installed.ps1','Build\uninstaller.py','Build\Uninstall\Remove.cs',
    'Sidekick add-on\NuGet.Config','Sidekick add-on\Verification\Publisher.json','Sidekick add-on\Verification\Upstream.json',
    'Sidekick add-on\Build\Generator\Generator.csproj','Sidekick add-on\Build\Module.csproj.template','Sidekick add-on\Plugin\UniqueSupplement.json',
    'Build\Partner\partner_trust.py','Sidekick add-on\Build\stage.py','Sidekick add-on\Build\package.py','Sidekick add-on\Build\vendor.py')){Copy-BuildMember $root $file}
foreach($dir in @('Verification\Screens','Sidekick add-on\Verification\Preview')){[void][IO.Directory]::CreateDirectory((Join-Path $work $dir))}
if($Portable){
    foreach($part in @(
        'Build/Share/Audit.py',
        'Build/Setup/Install.cs',
        'Build/Setup/Build-Setup.ps1',
        'Build/Setup/Test-Setup.ps1',
        'Build/Share/Build.ps1',
        'Build/Share/Entry.cs',
        'Build/Share/Extract.ps1',
        'Build/Share/Launch-test.ps1',
        'Build/Share/Pair-test.ps1',
        'Build/Share/Regression.json',
        'Build/Share/Start here.html',
        'Build/Share/package.py',
        'Build/Share/pages.py',
        'Build/Share/prepare.py',
        'Catalogues/Build/engine.js',
        'Catalogues/Build/preview.mjs',
        'Catalogues/Build/tests.mjs',
        'Catalogues/Build/ui.css',
        'Catalogues/Build/view.js'
    )) { Copy-BuildMember $root $part }
}
$saved=@{}
foreach($var in @('DOTNET_ROOT','DOTNET_ROOT_X64','DOTNET_CLI_HOME','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE','DOTNET_NOLOGO','MSBUILDDISABLENODEREUSE','NUGET_PACKAGES')){
    $saved[$var]=[Environment]::GetEnvironmentVariable($var)
}
Push-Location -LiteralPath $work
try {
    $env:DOTNET_NOLOGO='1'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
    $env:MSBUILDDISABLENODEREUSE='1'
    $env:NUGET_PACKAGES=Join-Path $work 'nuget-cache'
    $env:DOTNET_CLI_HOME=Join-Path $work 'sdk-user'
    $add=Join-Path $work 'Sidekick add-on'
    & $python -B -X utf8 'Sidekick add-on/Build/vendor.py'
    Assert-BuildStep 'publisher archives'
    $sdk=Join-Path $add 'Vendor\sdk\dotnet.exe'
    Confirm-ToolPublisher $sdk 'Microsoft Corporation'
    $env:DOTNET_ROOT=Split-Path -LiteralPath $sdk
    $env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
    if((& $sdk --version) -ne '10.0.405'){throw 'The verified item module requires SDK 10.0.405.'}
    & $python -B -X utf8 'Sidekick add-on/Build/stage.py'
    Assert-BuildStep 'item module patch'
    $options=@('-c','Release','--nologo','-v:q','-nodeReuse:false','-p:UseSharedCompilation=false','-p:DebugType=none','-p:DebugSymbols=false')
    & $sdk build 'Sidekick add-on/Tests/Facet.Link.Tests.csproj' @options
    Assert-BuildStep 'Sidekick module and tests'
    Push-Location $add
    try {
        if($CatalogueProbe){
            if($Portable){throw 'Run the native catalogue scan separately from packaging.'}
            & $sdk 'Tests/bin/Release/net10.0/Facet.Link.Tests.dll' --stock-uniques $CatalogueProbe
            Assert-BuildStep 'native unique catalogue scan'
            return
        }
        & $sdk 'Tests/bin/Release/net10.0/Facet.Link.Tests.dll' --unique-checks
        Assert-BuildStep 'exact unique trade filters'
    } finally { Pop-Location }
    $env:DOTNET_ROOT=Split-Path -LiteralPath $dotnet
    $env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
    & $dotnet restore 'Tests/Tests.csproj' --configfile 'Sidekick add-on/NuGet.Config' --nologo -v:q
    Assert-BuildStep 'Windows desktop references'
    & $dotnet build 'Tests/Tests.csproj' --no-restore @options
    Assert-BuildStep 'desktop'
    $comparison=Join-Path $work 'Verification\ComparisonCases.json'
    & './Tests/bin/Release/net8.0-windows/Tests.exe' --filter-checks $comparison
    Assert-BuildStep 'comparison checks'
    Push-Location -LiteralPath $add
    try {
        $env:DOTNET_ROOT=Split-Path -LiteralPath $sdk
        $env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
        & $sdk 'Tests/bin/Release/net10.0/Facet.Link.Tests.dll' --filter-checks $comparison
        Assert-BuildStep 'paired comparison checks'
    } finally {
        Pop-Location
        $env:DOTNET_ROOT=Split-Path -LiteralPath $dotnet
        $env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
    }
    & './Tests/bin/Release/net8.0-windows/Tests.exe' --linked *> 'Sidekick add-on/Verification/Bridge.log'
    Assert-BuildStep 'offline linked checks'
    & $python -B -X utf8 'Sidekick add-on/Build/package.py'
    Assert-BuildStep 'assemble separate edition'
    & $dotnet publish 'Source/Facet.csproj' --no-restore @options -o 'App 0.4'
    Assert-BuildStep 'publish desktop'
    $app=Join-Path $work 'App 0.4'
    $manifest=foreach($f in Get-ChildItem -LiteralPath $app -File -Recurse|Sort-Object FullName){
        (Get-FileHash -LiteralPath $f.FullName).Hash+'  '+[IO.Path]::GetRelativePath($app,$f.FullName)
    }
    if($manifest.Count -ne 9){throw 'Unexpected application contents.'}
    $manifest|Set-Content -LiteralPath 'Verification/App SHA256.txt' -Encoding utf8
    & './Build/Test-Installed.ps1'
    & $python -B -X utf8 'Build/uninstaller.py'
    Assert-BuildStep 'uninstall inventory'
    if($Portable){
        & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $work 'Build/Share/Build.ps1')
        Assert-BuildStep 'portable release and isolated tests'
    }
    Write-Host "Verified the local build in $work"
    Write-Host 'To launch it later, run ".\App 0.4\Facet.exe" with --sidekick from that directory.'
} finally {
    Pop-Location
    foreach($var in $saved.Keys){[Environment]::SetEnvironmentVariable($var,$saved[$var])}
}
