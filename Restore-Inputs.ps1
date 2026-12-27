#Requires -Version 7.0
# Extract only the pinned project inputs. Keep the two upstream distributions outside Git.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Destination,
    [string]$Cache
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or ![Environment]::Is64BitProcess) { throw 'Use 64-bit PowerShell 7 on Windows.' }
$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination).TrimEnd('\')
if ((Test-Path -LiteralPath $root) -or $root.StartsWith($PSScriptRoot+'\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new input directory outside the checkout.'
}
$archivePath = (Get-Item -LiteralPath $Archive).FullName
if ((Get-FileHash -LiteralPath $archivePath).Hash -ne 'aeaff656024d9df3fc7411b49ea50d2665cc59f63dc01008406b7c78bafb343a') {
    throw 'Wrong build kit. Download Source-Facet-0.9.1-build-inputs.zip from release v0.9.1.'
}
$pins = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'build-inputs.json') -Raw | ConvertFrom-Json -AsHashtable
$sdk = 'Sidekick add-on/Vendor/dotnet-sdk-10.0.405-win-x64.zip'
$archives = [ordered]@{
    'Packages/Sidekick-windows-x64-Portable.zip' = 'https://github.com/Sidekick-Poe/Sidekick/releases/download/v2026.12.8/Sidekick-windows-x64-Portable.zip'
    $sdk = 'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip'
}
function Get-InputPath([string]$Name) {
    if (!$pins.Contains($Name) -or ($Name -match '(^/|\\|:|//|(?:^|/)\.\.?(?:/|$)|[. ](?:/|$))')) { throw "Unexpected build input $Name" }
    $target = [IO.Path]::GetFullPath([IO.Path]::Combine($root,$Name))
    if (!$target.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $target)) {
        throw "Unexpected destination for $Name"
    }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    return $target
}
function Test-InputDigest([string]$Path, [string]$Name) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $pins[$Name]) { throw "SHA-256 mismatch for $Name" }
    if ($Name -eq $sdk -and (Get-FileHash -LiteralPath $Path -Algorithm SHA512).Hash -ne '0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282') {
        throw 'Microsoft SDK SHA-512 mismatch.'
    }
}
if ($Cache) {
    $cached = (Get-Item -LiteralPath $Cache).FullName
    foreach ($n in $archives.Keys) { Test-InputDigest (Join-Path $cached $n) $n }
} else {
    $client = Join-Path $env:SystemRoot 'System32\curl.exe'
    $signature = Get-AuthenticodeSignature -LiteralPath $client
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike '*Microsoft*') { throw 'Verify Windows curl or provide a local cache.' }
}
$kit = [IO.Compression.ZipFile]::OpenRead($archivePath)
try {
    if ($kit.Entries.Count -ne ($pins.Count - $archives.Count)) { throw 'Unexpected kit layout.' }
    foreach ($entry in $kit.Entries) {
        $n = $entry.FullName
        if ($archives.Contains($n)) { throw 'A publisher archive must come from its publisher or the local cache.' }
        $dest = Get-InputPath $n
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$dest,$false)
        Test-InputDigest $dest $n
    }
} finally { $kit.Dispose() }
foreach ($n in $archives.Keys) {
    $dest = Get-InputPath $n
    if ($Cache) {
        [IO.File]::Copy((Join-Path $cached $n), $dest, $false)
    } else {
        Write-Host "Downloading $($archives[$n])"
        & $client -q --proto '=https' --proto-redir '=https' --fail --silent --show-error --location --retry 2 --connect-timeout 20 --max-time 1200 --output $dest $archives[$n]
        if ($LASTEXITCODE) { throw "Download failed for $n" }
    }
    Test-InputDigest $dest $n
    Write-Host "Verified $n"
}
Write-Host "Ready. Verified $($pins.Count) inputs in $root"
