#Requires -Version 7.0
# Developer use only. The player installer never runs this file.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Pair,
    [Parameter(Mandatory)][string]$Workspace,
    [string]$Destination=(Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Facet\Publisher'),
    [Parameter(Mandatory)][string]$Drafts,
    [string]$Shortcut
)
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use Windows x64 and PowerShell 7.'}
function Get-PlainFolder([string]$Path){
    $name=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path).TrimEnd('\')
    if($name.Length -lt 5 -or $name.StartsWith('\\')){throw 'Use a local subfolder.'}
    for($dir=[IO.DirectoryInfo]::new($name);$dir;$dir=$dir.Parent){
        if($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Linked folder $name"}
    }
    return $name
}
function Confirm-Program([string]$Program,[string]$Issuer){
    $signature=Get-AuthenticodeSignature -LiteralPath $Program
    if($signature.Status -ne 'Valid' -or !$signature.SignerCertificate.Subject.Contains($Issuer)){
        throw "Verify the publisher of $Program before continuing."
    }
    Write-Host ("Verified {0} | {1}" -f $Program,$signature.SignerCertificate.Subject)
}
function Write-Record([string]$Path,[byte[]]$Data){
    $next=$Path+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
    [IO.File]::WriteAllBytes($next,$Data)
    [IO.File]::Move($next,$Path,$true)
}
function Get-RecordBytes($Value){return [Text.Encoding]::UTF8.GetBytes(($Value | ConvertTo-Json -Depth 5))}
$repo=Get-PlainFolder (Join-Path $PSScriptRoot '../..')
$homePath=Get-PlainFolder (Join-Path $Pair 'Files\Facet')
$work=Get-PlainFolder $Workspace
$target=Get-PlainFolder $Destination
$draftRoot=Get-PlainFolder $Drafts
if(!(Test-Path -LiteralPath "$homePath\Facet.dll") -or !(Test-Path -LiteralPath "$Pair\Sidekick + Facet.exe") -or
   !(Test-Path -LiteralPath "$repo\.git") -or $work.Length -gt 49){throw 'Choose the paired installation, a Git checkout and a short, separate build path.'}
foreach($p in $work,$target,$draftRoot){
    foreach($disallowed in $repo,(Get-PlainFolder $Pair)){
        if(($p+'\').StartsWith($disallowed+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Keep developer tools outside the install and checkout.'}
    }
    [void][IO.Directory]::CreateDirectory($p)
}
$tools=[ordered]@{
    python=(Get-Command python.exe -CommandType Application|Select-Object -First 1).Source
    shell=(Join-Path $PSHOME 'pwsh.exe')
    dotnet=(Get-Command dotnet.exe -CommandType Application|Select-Object -First 1).Source
    node=(Get-Command node.exe -CommandType Application|Select-Object -First 1).Source
    git=(Get-Command git.exe -CommandType Application|Select-Object -First 1).Source
    curl=(Join-Path $env:SystemRoot 'System32\curl.exe')
}
$pyw=Join-Path (Split-Path $tools.python) 'pythonw.exe'
Confirm-Program $pyw 'Python Software Foundation'
$hashes=[ordered]@{}
foreach($k in $tools.Keys){
    $signer=switch($k){'python'{'Python Software Foundation'} 'node'{'OpenJS Foundation'} 'git'{'Johannes Schindelin'} default{'Microsoft'}}
    Confirm-Program $tools[$k] $signer
    $hashes[$k]=(Get-FileHash -LiteralPath $tools[$k]).Hash
}
# The Codex host may supply the only PowerShell 7 on this machine. Its
# versioned WindowsApps folder disappears on upgrades. Keep that signed
# runtime private to the publisher workstation and verify each member.
if($tools.shell -like '*\WindowsApps\*'){
    $portable=Join-Path $target ('Tools\pwsh-'+$hashes.shell.Substring(0,16))
    $null=Get-PlainFolder $portable
    foreach($f in Get-ChildItem -LiteralPath $PSHOME -Recurse -File -Force){
        if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected runtime link.'}
        $to=Join-Path $portable ([IO.Path]::GetRelativePath($PSHOME,$f.FullName))
        $null=Get-PlainFolder ([IO.Path]::GetDirectoryName($to))
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        if(![IO.File]::Exists($to)){[IO.File]::Copy($f.FullName,$to,$false)}
        if(([IO.File]::GetAttributes($to) -band [IO.FileAttributes]::ReparsePoint) -or
           (Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash){
            throw 'Publisher runtime copy verification failed.'
        }
    }
    $tools.shell=Join-Path $portable 'pwsh.exe'
    Confirm-Program $tools.shell 'Microsoft Corporation'
}
$bundle=Join-Path $target 'Publisher.pyz'
$staged=$bundle+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
$source=@'
from pathlib import Path
import sys,zipfile,tkinter
if sys.version_info<(3,11):raise RuntimeError('Python 3.11 or newer is required')
with zipfile.ZipFile(sys.argv[2],'x') as z:
    for name in ('__main__','shared','partner','partner_trust','versions','checks','supplement','pipeline','release','review'):
        p=Path(sys.argv[1])/(name+'.py')
        data=p.read_bytes()
        compile(data,p.name,'exec')
        z.writestr(zipfile.ZipInfo(p.name,(2020,1,1,0,0,0)),data,compress_type=zipfile.ZIP_DEFLATED)
'@
& $tools.python -I -B -X utf8 -c $source $PSScriptRoot $staged
if($LASTEXITCODE){throw 'Cannot create the release tool package.'}
$machine=Join-Path $target 'machine.json'
$settings=[ordered]@{repo=$repo;work=$work;drafts=$draftRoot;tools=$tools;hashes=$hashes}
Write-Record $machine (Get-RecordBytes $settings)
[IO.File]::Move($staged,$bundle,$true)
$record=[ordered]@{Home=$homePath;Python=$pyw;PythonHash=(Get-FileHash -LiteralPath $pyw).Hash;PackageHash=(Get-FileHash -LiteralPath $bundle).Hash;ConfigHash=(Get-FileHash -LiteralPath $machine).Hash}
$sealed=[Security.Cryptography.ProtectedData]::Protect((Get-RecordBytes $record),[Text.Encoding]::UTF8.GetBytes('Facet.Publisher.1'),[Security.Cryptography.DataProtectionScope]::CurrentUser)
Write-Record (Join-Path $target 'enrolled.bin') $sealed
if($Shortcut){
    $linkPath=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Shortcut)
    if(!($linkPath.EndsWith('.lnk'))){throw 'Use a Windows shortcut name.'}
    $shell=New-Object -ComObject WScript.Shell
    $link=$shell.CreateShortcut($linkPath)
    $link.TargetPath=$pyw
    $link.Arguments='-I -B -X utf8 "'+$bundle+'" review'
    $link.WorkingDirectory=$target
    $link.IconLocation=(Join-Path $repo 'Data\Facet.ico')+',0'
    $link.Description='Review a tested Facet and Sidekick release before publishing it'
    $link.Save()
}
Write-Host "Registered release checks for $homePath only. Nothing was uploaded."
