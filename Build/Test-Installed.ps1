# Run the two no-UI entrypoints against byte-for-byte copies of the installed
# kit. Never write temporary self-test results to a player's working profile.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '..')).FullName
$app=Join-Path $root 'App 0.4'
$verify=Join-Path $root 'Verification'
$src=Join-Path $root 'Sidekick add-on\Edition'
$sha=(Get-FileHash -LiteralPath (Join-Path $root 'Catalogues\Data\manifest.json')).Hash
$token='Preflight-'+[Guid]::NewGuid().ToString('N')
$lab=Join-Path $verify $token
$kit=Join-Path $lab 'App'
$ed=Join-Path $lab 'Sidekick add-on\Edition'
$null=New-Item -ItemType Directory -Path $lab
try {
    $null=New-Item -ItemType Directory -Path (Join-Path $kit 'Data'),$ed
    $needed=@('Data\catalogue.json','Data\Facet.ico','Data\Guide.html','Data\Notices.txt','Data\samples.json','Facet.exe','Facet.dll','Facet.deps.json','Facet.runtimeconfig.json')
    $names=@()
    foreach($line in Get-Content -LiteralPath (Join-Path $verify 'App SHA256.txt') -Encoding utf8){
        if($line -notmatch '^([0-9A-Fa-f]{64})  (.+)$'){throw 'Invalid desktop digest'}
        $name=$Matches[2]
        $hash=$Matches[1]
        if($name -notin $needed -or $name -in $names){throw "Unexpected file $name"}
        $names+=$name
        $to=Join-Path $kit $name
        Copy-Item -LiteralPath (Join-Path $app $name) -Destination $to
        if((Get-FileHash -LiteralPath $to).Hash -ne $hash){throw "Changed file $name"}
    }
    if($names.Count -ne $needed.Count){throw 'Missing file'}
    foreach($item in 'Sidekick.exe','Sidekick.dll','Sidekick.Modules.Items.dll','Facet.local.txt'){Copy-Item -LiteralPath (Join-Path $src $item) -Destination $ed}
    $reports=foreach($pair in @($false,$true)){
        $mode=if($pair){'--link-self-test'}else{'--self-test'}
        $p=Start-Process -FilePath (Join-Path $kit 'Facet.exe') -WorkingDirectory $kit -ArgumentList $mode -WindowStyle Hidden -PassThru -Wait
        if($p.ExitCode -ne 0){throw "Offline preflight failed for $mode ($($p.ExitCode))"}
        $json=Join-Path $lab 'Local\self-test.json'
        $check=Get-Content -LiteralPath $json -Raw -Encoding utf8|ConvertFrom-Json
        if($check.app -ne '0.5.1.0' -or $check.game -ne '1.0.0.5.2' -or $check.pairedPreflight -ne $pair -or
           $check.samples.Count -ne 11 -or $check.checkedVariants.Count -ne 27 -or $check.referenceDigest -ne $sha){throw "Offline verification differs for $mode"}
        if($pair -and (Compare-Object $first.checkedVariants $check.checkedVariants -SyncWindow 0)){throw 'Different paired results'}
        $file=if($pair){'Paired examples.json'}else{'Packaged examples.json'}
        Copy-Item -LiteralPath $json -Destination (Join-Path $verify $file)
        $first=$check
        [pscustomobject]@{Preflight=$mode;Samples=$check.samples.Count;Embedded=$check.checkedVariants.Count;Exit=$p.ExitCode;Time=$check.at;Files=$names.Count}
    }
    $reports
} finally {
    $absolute=(Resolve-Path -LiteralPath $lab).ProviderPath
    if($absolute -eq $lab -and [IO.Path]::GetDirectoryName($absolute) -eq $verify -and [IO.Path]::GetFileName($absolute) -eq $token -and
       !((Get-Item -LiteralPath $absolute).Attributes -band [IO.FileAttributes]::ReparsePoint) -and
       !(Get-ChildItem -LiteralPath $absolute -Recurse -Force -Attributes ReparsePoint)){
        Remove-Item -LiteralPath $absolute -Recurse -Force
    }
}
