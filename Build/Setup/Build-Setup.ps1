# Converts the already-audited portable release into a single offline installer.
# No user directories, external downloads or runtime package managers involved.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work,[switch]$QA)
$ErrorActionPreference='Stop'
$root=(Get-Item (Join-Path $PSScriptRoot '../..')).FullName
$workdir=Get-Item -LiteralPath $Work
if($workdir.Parent.FullName -ne (Join-Path $root 'Verification') -or $workdir.Name -notmatch '^Share-[a-f0-9]{12}$' -or ($workdir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid QA directory'}
$manifest=Get-Content -LiteralPath (Join-Path $workdir.FullName 'manifest.json') -Raw|ConvertFrom-Json
if($manifest.release -notmatch '^Sidekick-Facet-(\d+\.\d+\.\d+)-SK\d+\.\d+\.\d+-Windows-x64\.zip$'){throw 'Missing Windows release'}
$version=$Matches[1]
$zip=Get-Item -LiteralPath (Join-Path $workdir.FullName $manifest.release)
$hash=(Get-FileHash -LiteralPath $zip.FullName).Hash
if($hash -ne $manifest.sha256 -or $manifest.count -ne 1451){throw 'Portable payload mismatch'}
$compiler=Join-Path $env:SystemRoot 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$signature=Get-AuthenticodeSignature -LiteralPath $compiler
if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Windows|Microsoft Corporation'){throw 'Check .NET Framework publisher'}
$folder=if($QA){Join-Path $workdir.FullName ('SetupQA-'+[guid]::NewGuid().ToString('N').Substring(0,8))}else{$root}
[void][IO.Directory]::CreateDirectory($folder)
$digest=Join-Path $workdir.FullName 'Setup.sha256'
[IO.File]::WriteAllText($digest,$hash)
$target=Join-Path $folder "Facet-Setup-$version.exe"
if(Test-Path -LiteralPath $target){throw 'Use a fresh output folder'}
$options=@('/nologo','/target:winexe','/optimize+','/platform:x64','/debug-','/warnaserror+','/utf8output','/codepage:65001',
    '/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.IO.Compression.dll',
    "/win32icon:$root\Data\Facet.ico","/out:$target","/resource:$digest,digest","/resource:$($zip.FullName),pair")
if($QA){$options+='/define:QA'}
& $compiler @options (Join-Path $PSScriptRoot 'Install.cs')
if($LASTEXITCODE){throw 'Could not compile installer'}
if([Diagnostics.FileVersionInfo]::GetVersionInfo($target).FileVersion -ne "$version.0"){throw 'Installer version mismatch'}
$verify=Start-Process -FilePath $target -ArgumentList '--verify' -WindowStyle Hidden -Wait -PassThru
if($verify.ExitCode){throw 'Embedded package digest check failed'}
Write-Host "Verified installer $target ($((Get-FileHash $target).Hash)) and payload $hash"
if($QA){return $target}
