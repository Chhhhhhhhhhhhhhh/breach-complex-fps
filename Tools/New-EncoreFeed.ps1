#requires -Version 7.3
# Create the signed, range-addressable index after Pack-Encore.ps1 has checked the ZIP.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Chinese,
    [Parameter(Mandatory)][string]$English,
    [string]$PreviousDirectory,
    [string]$Destination
)
$ErrorActionPreference='Stop'
$project=Split-Path -Parent $PSScriptRoot
$release=Join-Path $project 'Build_TacOps'
$version=(Get-Item -LiteralPath (Join-Path $release 'IronKillhouse.exe')).VersionInfo.ProductVersion
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid player version'}
$label="IronKillhouse_Encore_$($version)_Win64"
$archive=Get-Item -LiteralPath (Join-Path $project "$label.zip")
if(!$Destination){$Destination=Join-Path $project 'Library/Encore-Win64.json'}
$previous=''
$old=@{}
if($PreviousDirectory){
    $base=Get-Item -LiteralPath $PreviousDirectory
    $previous=(Get-Item -LiteralPath (Join-Path $base.FullName 'IronKillhouse.exe')).VersionInfo.ProductVersion
    if([version]$previous -ge [version]$version){throw 'Baseline must be an older clean shipping directory'}
    foreach($file in Get-ChildItem -LiteralPath $base.FullName -File -Recurse){
        $relative=$file.FullName.Substring($base.FullName.Length+1).Replace('\','/')
        $old[$relative]=(Get-FileHash -LiteralPath $file.FullName).Hash.ToLowerInvariant()
    }
}
$keyName='IronKillhouse.Encore.Release.v1'
if(![Security.Cryptography.CngKey]::Exists($keyName)){throw 'Release signing key unavailable in this Windows profile'}
$source=Get-Content -LiteralPath (Join-Path $project 'Assets/TacOps/Scripts/Core/EncoreRelease.cs') -Raw
if($source -notmatch 'const string PublicKey = "([a-zA-Z0-9+/=]+)"'){throw 'Missing public key'}
$pinned=$Matches[1]
$zip=[IO.Compression.ZipFile]::OpenRead($archive.FullName)
$reader=[IO.BinaryReader]::new($archive.OpenRead())
$estimate=0L
$seen=@{}
try {
    # Pack-Encore writes a seekable, single-disk archive, in entry order.
    # Read the actual local header length so UTF-8 names and extra fields are exact.
    $files=@(foreach($entry in $zip.Entries){
        if($reader.ReadUInt32() -ne 0x04034b50){throw 'Unsupported ZIP layout'}
        $null=$reader.ReadUInt16()
        $flags=$reader.ReadUInt16()
        $method=$reader.ReadUInt16()
        if(($flags -band 9) -or $method -notin 0,8){throw 'Unexpected ZIP encoding'}
        $reader.BaseStream.Position+=16
        $nameLength=$reader.ReadUInt16()
        $extra=$reader.ReadUInt16()
        $name=[Text.Encoding]::UTF8.GetString($reader.ReadBytes($nameLength))
        $reader.BaseStream.Position+=$extra
        $offset=$reader.BaseStream.Position
        $reader.BaseStream.Position+=$entry.CompressedLength
        if($entry.FullName -cne $name -or !$name.StartsWith($label+'/')){throw 'Invalid ZIP entry'}
        $path=$name.Substring($label.Length+1)
        if($seen[$path] -or $path -match '(^[./]|/\.\.?/|[:\\]|\.pdb$|\.log$|\.zip$|\.key$)'){throw 'Unsafe archive entry'}
        $seen[$path]=$true
        $s=$entry.Open()
        try {$hash=(Get-FileHash -InputStream $s -Algorithm SHA256).Hash.ToLowerInvariant()} finally {$s.Dispose()}
        if((Get-FileHash -LiteralPath (Join-Path $release $path)).Hash -ne $hash){throw 'Archive is stale'}
        $basis=''
        if($old[$path] -ne $hash){
            $estimate+=$entry.CompressedLength
            if($previous){$basis=if($old[$path]){$old[$path]}else{'-'}}
        }
        $old.Remove($path)
        [ordered]@{name=$path;hash=$hash;bytes=$entry.Length;offset=$offset;packed=$entry.CompressedLength;method=$method;basis=$basis}
    })
    if($reader.ReadUInt32() -ne 0x02014b50 -or !$seen['EncoreUpdate.exe'] -or !$seen['IronKillhouse.exe']){
        throw 'Archive is not a complete release'
    }
} finally {$reader.Dispose();$zip.Dispose()}
$retired=@(foreach($p in ($old.Keys | Sort-Object)){
    if($p -notmatch '^(IronKillhouse_Data|MonoBleedingEdge)/'){throw 'Check removed files in the previous release'}
    [ordered]@{name=$p;hash=$old[$p]}
})
$patchBytes=0L
$patchHash=''
if($previous){
    if(!('TacOps.Updates.BuildDelta' -as [type])){Add-Type -Path (Join-Path $PSScriptRoot 'Updater/BuildDelta.cs')}
    $patch=Join-Path (Split-Path -Parent $Destination) 'Encore-Delta.bin'
    $paths=[string[]]@($files | Where-Object {$_.basis} | ForEach-Object {$_.name})
    [TacOps.Updates.BuildDelta]::Write($release,$base.FullName,$paths,$patch)
    $patchBytes=(Get-Item -LiteralPath $patch).Length
    $patchHash=(Get-FileHash -LiteralPath $patch).Hash.ToLowerInvariant()
    $estimate=[Math]::Min([long]$estimate,$patchBytes)
}
$value=[ordered]@{
    patchBytes=$patchBytes;patchHash=$patchHash
    product='Encore.Win64.1';version=$version;previous=$previous
    bytes=$archive.Length;estimate=$estimate;hash=(Get-FileHash -LiteralPath $archive.FullName).Hash.ToLowerInvariant()
    zh=$Chinese;en=$English;files=$files;retired=$retired
}
$payload=[Text.Encoding]::UTF8.GetBytes(($value | ConvertTo-Json -Compress -Depth 6))
$key=[Security.Cryptography.CngKey]::Open($keyName)
$rsa=[Security.Cryptography.RSACng]::new($key)
try {
    if([Convert]::ToBase64String($rsa.ExportParameters($false).Modulus) -cne $pinned){throw 'Mismatched signing identity'}
    $signature=$rsa.SignData($payload,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
} finally {$rsa.Dispose();$key.Dispose()}
$envelope=[ordered]@{payload=[Convert]::ToBase64String($payload);signature=[Convert]::ToBase64String($signature)} | ConvertTo-Json -Compress
if($envelope.Length -gt 1048576){throw 'Index is too large for the updater'}
[IO.File]::WriteAllText($Destination,$envelope,[Text.UTF8Encoding]::new($false))
[pscustomobject]@{Version=$version;Previous=$previous;FileCount=$files.Count;Retired=$retired.Count;EstimatedBytes=$estimate;ZipBytes=$archive.Length;Hash=$value.hash}
