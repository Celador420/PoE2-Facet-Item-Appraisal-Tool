[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '..\..')).FullName
$dir=Get-Item -LiteralPath $Work
if($dir.Parent.FullName -ne (Join-Path $root 'Verification') -or $dir.Name -notmatch '^Share-[a-f0-9]{12}$' -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid QA directory'}
$manifest=Get-Content -LiteralPath (Join-Path $dir.FullName 'manifest.json') -Raw -Encoding utf8 |ConvertFrom-Json -AsHashtable
if($manifest.release -ne 'Sidekick-Facet-0.8.0-SK2026.12.8-Windows-x64.zip' -or $manifest.count -ne 1451){throw 'Unexpected file set'}
$zip=Join-Path $dir.FullName $manifest.release
if((Get-FileHash -LiteralPath $zip).Hash -ne $manifest.sha256){throw 'Archive digest mismatch'}
$qa=Join-Path $dir.FullName 'Test Ж & 1'
if(Test-Path -LiteralPath $qa){throw 'Use a fresh extraction directory'}
[IO.Compression.ZipFile]::ExtractToDirectory($zip,$qa)
$base=Join-Path $qa 'Sidekick + Facet'
$items=[IO.Directory]::GetFiles($qa,'*',[IO.SearchOption]::AllDirectories)
if($items.Count -ne $manifest.count){throw 'Extraction count'}
[long]$bytes=0
foreach($file in $items){
    if(!$file.StartsWith($base+'\')){throw 'Wrong root'}
    $relative=$file.Substring($base.Length+1).Replace('\','/')
    $f=[IO.File]::OpenRead($file)
    try{
        $bytes+=$f.Length
        if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($f)) -cne $manifest.entries[$relative]){throw "Digest mismatch for $relative"}
    }finally{$f.Dispose()}
}
if($manifest.unpacked -ne $bytes){throw 'Unexpected bytes'}
if(Test-Path -LiteralPath (Join-Path $base 'Files\Local')){throw 'User state in share archive'}
"Windows ZIP extraction under a new path with spaces, Cyrillic and ampersand. Verified all $($items.Count) members and $bytes bytes. No existing Local directory."|Tee-Object -FilePath (Join-Path $dir.FullName 'Extraction.txt')
