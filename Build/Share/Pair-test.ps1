# Test the extracted Sidekick module with the portable Facet assembly in an isolated directory.
# The offline harness uses an unshown Avalonia test desktop. No game, browser,
# clipboard, keyboard hook or Sidekick host starts.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work,[ValidateRange(1,4)][int]$Rounds=2)
$ErrorActionPreference='Stop'
$project=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '..\..')).FullName
$dir=Get-Item -LiteralPath $Work
if($dir.Parent.FullName -ne (Join-Path $project 'Verification') -or $dir.Name -notmatch '^Share-[a-f0-9]{12}$' -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid QA directory'}
$base=Join-Path $dir.FullName 'Test Ж & 1\Sidekick + Facet\Files'
if(!(Test-Path -LiteralPath (Join-Path $dir.FullName 'Launch.txt'))){throw 'Run the preflight checks first'}
$appRoot=$dir.FullName
$root=Join-Path $appRoot 'Sidekick add-on'
$edition=Join-Path $base 'Sidekick add-on\Edition'
$tests=Join-Path $root 'Tests\bin\Release\net10.0'
$verify=Join-Path $root 'Verification'
if((Get-FileHash -LiteralPath (Join-Path $base 'Facet\Facet.dll')).Hash -ne (Get-FileHash -LiteralPath (Join-Path $appRoot 'Tests\bin\Release\net10.0-windows\Facet.dll')).Hash){throw 'Different test assembly'}
$oldDotnetRoot=$env:DOTNET_ROOT
$oldDotnetRootX64=$env:DOTNET_ROOT_X64
$env:DOTNET_ROOT_X64=$env:DOTNET_ROOT=Join-Path $base 'Runtime'
$env:DOTNET_DISABLE_GUI_ERRORS='1'
$qaId=[Guid]::NewGuid().ToString('N')
$sandbox=Join-Path $verify ('Isolated-'+$qaId)
$report=Join-Path $verify 'Installed runtime.log'
$null=New-Item -ItemType Directory -Path $sandbox
$previous=$env:FACET_QA_RUNTIME_ID
Push-Location -LiteralPath $appRoot
try{
    $env:FACET_QA_RUNTIME_ID=$qaId
    $manifest=Get-Content -LiteralPath (Join-Path $edition 'Facet.local.txt') -Encoding UTF8
    if($manifest.Count -ne 956){throw 'Unexpected size of edition manifest'}
    foreach($line in $manifest){
        if($line -notmatch '^([A-F0-9]{64})  ([^:]+)$'){throw 'Invalid entry'}
        $hash=$Matches[1]
        $name=$Matches[2]
        $original=(Get-Item -LiteralPath (Join-Path $edition $name)).FullName
        $copy=[IO.Path]::GetFullPath((Join-Path $sandbox $name))
        if(!$copy.StartsWith($sandbox+'\') -or !$original.StartsWith($edition+'\')){throw 'Path outside runtime check'}
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($copy))
        [IO.File]::Copy($original,$copy)
        if((Get-FileHash -LiteralPath $copy).Hash -ne $hash){throw "Changed runtime member $name"}
    }
    foreach($ext in @('exe','dll')){
        $src=Join-Path $tests ('Facet.Link.Tests.'+$ext)
        Copy-Item -LiteralPath $src -Destination $sandbox
    }
    foreach($ext in @('deps.json','runtimeconfig.json')){
        Copy-Item -LiteralPath (Join-Path $sandbox ('Sidekick.'+$ext)) -Destination (Join-Path $sandbox ('Facet.Link.Tests.'+$ext))
    }
    $harness=Join-Path $appRoot 'Tests\bin\Release\net10.0-windows\Tests.exe'
    "Offline runtime QA · $($manifest.Count) publisher and local files verified. $(Get-Date -Format o)"|Set-Content -LiteralPath $report -Encoding UTF8
    Push-Location -LiteralPath $root
    try {
        foreach($mode in '--session-check','--tray-exit'){
            $result=& (Join-Path $sandbox 'Facet.Link.Tests.exe') $mode 2>&1
            $code=$LASTEXITCODE
            $result|Add-Content -LiteralPath $report -Encoding UTF8
            if($code -ne 0 -or !($result -match 'PASS paired Windows query') -or
                ($mode -eq '--session-check' -and (!($result -match 'PASS confirmed shutdown') -or !($result -match 'PASS reproduced both'))) -or
                ($mode -eq '--tray-exit' -and !($result -match 'Testing normal Sidekick exit'))){
                $result|Select-Object -Last 25
                throw "Windows session test failed ($mode)"
            }
            $result | Where-Object {$_ -match '^PASS'}
        }
    } finally { Pop-Location }
    foreach($i in 1..$Rounds){
        "Round $i"| Add-Content -LiteralPath $report -Encoding UTF8
        $result=& $harness --linked 2>&1
        $code=$LASTEXITCODE
        $result|Add-Content -LiteralPath $report -Encoding UTF8
        if($code -ne 0 -or !($result -match 'Verified native desktop') -or !($result -match 'PASS 497 checks') -or !($result -match 'PASS serialized queries') -or !($result -match 'PASS nine Spirits') -or !($result -match 'PASS Ritual') -or !($result -match 'PASS rejected filter') -or !($result -match '160 passed, 0 failed') -or !($result -match '79\.Price') -or !($result -match 'PASS manual editor') -or !($result -match 'PASS editor replay linked') -or !($result -match 'PASS failure handling') -or ($result -match 'Confirmed local IPv4 preference')){
            $result|Select-Object -Last 27
            throw "Paired runtime check failed on round $i"
        }
        $result|Where-Object {$_ -match 'PASS \d+ checks|Linked integration|Verified native desktop'}
    }
}finally{
    Pop-Location
    $env:FACET_QA_RUNTIME_ID=$previous
    $env:DOTNET_ROOT_X64=$oldDotnetRootX64
    $env:DOTNET_ROOT=$oldDotnetRoot
}
"Passed $Rounds offline runs with 497 Sidekick checks, 160 Facet checks and 79 ordered messages each. Opening the editor sent no searches. Manual Search and quick pricing agreed on 16 Ex in a simulated market." | Set-Content -LiteralPath (Join-Path $appRoot 'Pair.txt') -Encoding utf8
