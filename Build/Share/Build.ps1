# Windows x64, PowerShell 7, Python 3.11+. No live processes or installed files are modified.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '..\..')).FullName
$work=Join-Path $root ('Verification\Share-'+[Guid]::NewGuid().ToString('N').Substring(0,12))
"Staging $work"
$vendor=Join-Path $root 'Sidekick add-on\Vendor'
$sdk=Join-Path $vendor 'sdk\dotnet.exe'
$env:DOTNET_ROOT=Split-Path -LiteralPath $sdk
$env:DOTNET_ROOT_X64=$env:DOTNET_ROOT
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:MSBUILDDISABLENODEREUSE='1'
$env:PYTHONDONTWRITEBYTECODE='1'
$env:DOTNET_CLI_HOME=Join-Path $work 'sdk-user'
$env:NUGET_PACKAGES=Join-Path $work 'nuget-cache'
$buildParams=@('-c','Release','--nologo','-v:q','-nodeReuse:false','-p:UseSharedCompilation=false','-p:DebugType=none','-p:DebugSymbols=false')
function Confirm-ShareStep([string]$Label) { if($LASTEXITCODE -ne 0){throw "Failed at $Label ($LASTEXITCODE)"} }
function Confirm-SharePublisher([string]$Path,[string]$Publisher){
    $sig=Get-AuthenticodeSignature -LiteralPath $Path
    if($sig.Status -ne 'Valid' -or !$sig.SignerCertificate.Subject.Contains($Publisher)){throw "Verify publisher of $Path"}
}
Push-Location -LiteralPath $root
try{
    & python -B -X utf8 'Sidekick add-on/Build/vendor.py' --check
    Confirm-ShareStep 'offline build inputs'
    # Build-Local validated the generated mappings before staging this directory.
    if (!(Test-Path -LiteralPath 'Source/ReferenceBindings.cs')){throw 'Missing pinned reference table.'}
    Confirm-SharePublisher $sdk 'Microsoft Corporation'
    $node=(Get-Command node.exe).Source
    Confirm-SharePublisher $node 'OpenJS Foundation'
    & $node 'Catalogues/Build/tests.mjs'
    Confirm-ShareStep 'catalogue'
    & python -B -X utf8 'Build/Share/prepare.py' $work
    Confirm-ShareStep 'staging'
    Set-Location -LiteralPath $work
    if((& $sdk --version) -ne '10.0.405'){throw 'Unexpected SDK'}
    & $sdk build 'Sidekick add-on\Tests\Facet.Link.Tests.csproj' @buildParams
    Confirm-ShareStep 'paired module'
    & $sdk build Tests/Tests.csproj @buildParams
    Confirm-ShareStep 'desktop app'
    & $sdk publish Source/Facet.csproj --no-restore @buildParams -o publish
    Confirm-ShareStep 'portable host'
    $tests=Join-Path $work 'Tests\bin\Release\net10.0-windows\Tests.exe'
    & $tests *> 'Verification/Basics.log'
    Confirm-ShareStep 'regression'
    & $tests --visual *> 'Verification/Visual.log'
    Confirm-ShareStep 'interface'
    & $tests --catalogues *> 'Verification/Catalogues.log'
    Confirm-ShareStep 'embedded catalogue'
    & $tests --catalogue-ui *> 'Verification/BookUI.log'
    Confirm-ShareStep 'embedded catalogue controls'
    Set-Location -LiteralPath $root
    & python -B -X utf8 'Build/Share/package.py' $work
    Confirm-ShareStep 'packaging'
    & python -B -X utf8 'Build/Share/Audit.py' $work
    Confirm-ShareStep 'archive and privacy checks'
    & "$PSScriptRoot\Extract.ps1" -Work $work
    & "$PSScriptRoot\Launch-test.ps1" -Work $work
    & "$PSScriptRoot\Pair-test.ps1" -Work $work
    Confirm-SharePublisher 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe' 'Microsoft Corporation'
    & python -B -X utf8 'Build/Share/pages.py' $work
    Confirm-ShareStep 'local links and documents'
    & $node (Join-Path $work 'page-tests.mjs')
    Confirm-ShareStep 'isolated catalogue and guide'
    & (Join-Path $root 'Build/Setup/Build-Setup.ps1') -Work $work
    $product=Get-Item -LiteralPath (Join-Path $work 'Sidekick-Facet-0.8.0-SK2026.12.8-Windows-x64.zip')
    Copy-Item -LiteralPath $product.FullName -Destination (Join-Path $root $product.Name) -ErrorAction Stop
    Write-Host ('Verified portable package at '+(Join-Path $root $product.Name))
}finally{Pop-Location}
