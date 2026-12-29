# Run from PowerShell after a successful Windows x64 Player Only build.
# This script never replaces an existing archive.
[CmdletBinding()]
param([switch]$VerifyOnly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project=Split-Path -Parent $PSScriptRoot
$output=Join-Path $project 'Build_TacOps'
$exe=Join-Path $output 'IronKillhouse.exe'
$info=(Get-Item -LiteralPath $exe).VersionInfo
if ($info.ProductName -ne 'Iron Killhouse Encore' -or $info.ProductVersion -notmatch '^\d+\.\d+\.\d+'){throw "Unexpected player at $exe"}
$label='IronKillhouse_Encore_'+$info.ProductVersion+'_Win64'
$archive=Join-Path $project ($label+'.zip')
$guideName=([string][char]0x65B0)+[char]0x7248+[char]0x8BF4+[char]0x660E+'.txt'
$guide=Join-Path $output $guideName
$source=Join-Path $project 'docs\Encore.zh-CN.txt'
$required=@('UnityPlayer.dll','MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll','IronKillhouse_Data\boot.config','IronKillhouse_Data\Managed\TacOps.Runtime.dll','IronKillhouse_Data\resources.assets','IronKillhouse_Data\level0','IronKillhouse_Data\level1','IronKillhouse_Data\level2','IronKillhouse_Data\level3','IronKillhouse_Data\level4','LICENSE.txt','LICENSE-CODE.txt','LICENSE-ASSETS.txt','THIRD_PARTY_ASSETS.md','README.txt')
$required+='EncoreUpdate.exe'
foreach($item in $required){
    if(!(Test-Path -LiteralPath (Join-Path $output $item) -PathType Leaf)){throw "Missing file $item"}
}
$license=[IO.File]::ReadAllText((Join-Path $project 'LICENSE')).Replace("`r`n","`n").TrimEnd()
foreach ($name in 'LICENSE.txt','LICENSE-CODE.txt','LICENSE-ASSETS.txt') {
    if([IO.File]::ReadAllText((Join-Path $output $name)).Replace("`r`n","`n").TrimEnd() -cne $license){throw "Stale license in $name"}
}
if(!$VerifyOnly){
    if(Test-Path -LiteralPath $archive){throw "Archive already exists at $archive"}
    & (Join-Path $PSScriptRoot 'Protect-EncorePaths.ps1')
    $body=[IO.File]::ReadAllText($source).Replace("`r`n","`n").Replace("`n","`r`n")
    [IO.File]::WriteAllText($guide,$body,[Text.UTF8Encoding]::new($true))
}
& (Join-Path $PSScriptRoot 'Protect-EncorePaths.ps1') -VerifyOnly
if(!(Test-Path -LiteralPath $guide -PathType Leaf)){throw 'Missing Chinese guide.'}
$files=@(Get-ChildItem -LiteralPath $output -Recurse -File -Force)
$index=@{}
[long]$total=0
foreach ($file in $files) {
    if($file.FullName.StartsWith((Join-Path $output '.encore-update\'),[StringComparison]::OrdinalIgnoreCase)){throw 'Finish the pending update before packaging.'}
    if ($file.FullName -match '(?i)(?:DoNotShip|_BurstDebugInformation|\.pdb$|\.log$)'){throw "Unexpected development file $($file.Name)"}
    $relative=$file.FullName.Substring($output.Length+1).Replace('\','/')
    $index[$relative]=$file
    $total+=$file.Length
}
if(!$VerifyOnly){
    $bundle=[IO.Compression.ZipFile]::Open($archive,[IO.Compression.ZipArchiveMode]::Create,[Text.Encoding]::UTF8)
    try {
        # Keep workstation file dates and filesystem attributes out of public downloads.
        $releaseStamp=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
        foreach ($relative in ($index.Keys | Sort-Object)){
            # Set metadata before opening the entry. Create mode locks it on first write.
            $item=$bundle.CreateEntry(($label+'/'+$relative),[IO.Compression.CompressionLevel]::Optimal)
            $item.LastWriteTime=$releaseStamp
            $item.ExternalAttributes=0
            $sourceStream=$index[$relative].OpenRead()
            try {
                $targetStream=$item.Open()
                try { $sourceStream.CopyTo($targetStream) }
                finally { $targetStream.Dispose() }
            } finally { $sourceStream.Dispose() }
        }
    } finally { $bundle.Dispose() }
}
$read=[IO.Compression.ZipFile]::OpenRead($archive)
try {
    if($read.Entries.Count -ne $files.Count){throw 'File count mismatch'}
    foreach($entry in $read.Entries){
        if(!$entry.FullName.StartsWith("$label/")){throw 'Unexpected archive root'}
        $relative=$entry.FullName.Substring($label.Length+1)
        $expected=$index[$relative]
        if(!$expected -or $expected.Length -ne $entry.Length){throw "Wrong entry $relative"}
        $stream=$entry.Open()
        try { $hash=Get-FileHash -InputStream $stream -Algorithm SHA256 }
        finally { $stream.Dispose() }
        if($hash.Hash -ne (Get-FileHash -LiteralPath $expected.FullName -Algorithm SHA256).Hash){throw "Checksum mismatch for $relative"}
        $index.Remove($relative)
    }
    if($index.Count -gt 0){throw 'Some files were not archived'}
} finally { $read.Dispose() }
[PSCustomObject]@{
    Title=$info.ProductName; Version=$info.ProductVersion; VerifiedFiles=$files.Count
    GameBytes=$total; ExeHash=(Get-FileHash -LiteralPath $exe).Hash
    Zip=$archive; ZipBytes=(Get-Item -LiteralPath $archive).Length; ZipHash=(Get-FileHash -LiteralPath $archive).Hash
}
