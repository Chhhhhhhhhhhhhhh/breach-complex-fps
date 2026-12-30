#requires -Version 7.3
# Package a repair companion for an existing release without changing its feed or ZIP.
[CmdletBinding()]
param(
    [string]$Index='Library/Encore-Win64.json',
    [string]$PlayerDirectory='Build_TacOps',
    [string]$Destination='Library/EncoreRepair.exe',
    [switch]$TestBuild
)
$ErrorActionPreference='Stop'
$project=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$indexFile=Get-Item -LiteralPath $Index
if($indexFile.Length -gt 1048576){throw 'Index too large'}
$envelope=Get-Content -LiteralPath $indexFile.FullName -Raw | ConvertFrom-Json
$payload=[Convert]::FromBase64String($envelope.payload)
$release=[Text.Encoding]::UTF8.GetString($payload) | ConvertFrom-Json
$source=Get-Content -LiteralPath "$project/Assets/TacOps/Scripts/Core/EncoreRelease.cs" -Raw
if($source -notmatch 'const string PublicKey = "([a-zA-Z0-9+/=]+)"'){throw 'Missing public key'}
$key=[Security.Cryptography.RSAParameters]::new()
$key.Modulus=[Convert]::FromBase64String($Matches[1])
$key.Exponent=[byte[]](1,0,1)
$rsa=[Security.Cryptography.RSA]::Create()
try {
    $rsa.ImportParameters($key)
    if(!$rsa.VerifyData($payload,[Convert]::FromBase64String($envelope.signature),
        [Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){
        throw 'Invalid release signature'
    }
} finally {$rsa.Dispose()}
if($release.product -cne 'Encore.Win64.1' -or $release.version -cne (Get-Item -LiteralPath "$PlayerDirectory/IronKillhouse.exe").VersionInfo.ProductVersion){
    throw 'Release and game version mismatch'
}
$output=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if((Split-Path -Leaf $output) -ine $(if($TestBuild){'RepairChecks.exe'}else{'EncoreRepair.exe'})){
    throw 'Use a separate repair executable'
}
$resources=@("/resource:$($indexFile.FullName),Encore-Win64.json")
$temp=[IO.Directory]::CreateTempSubdirectory('EncoreRepair-').FullName
$created=@()
try {
    foreach($name in 'IronKillhouse.exe','EncoreUpdate.exe','IronKillhouse_Data/boot.config',
        'IronKillhouse_Data/globalgamemanagers','IronKillhouse_Data/globalgamemanagers.assets',
        'IronKillhouse_Data/Managed/TacOps.Runtime.dll'){
        $item=@($release.files | Where-Object name -CEQ $name)
        $file=Join-Path $PlayerDirectory $name
        if($item.Count -ne 1 -or (Get-FileHash -LiteralPath $file).Hash -ne $item[0].hash){throw "Unexpected bytes for $name"}
        $hash=$item[0].hash
        $path=Join-Path $temp $hash
        $created+=$path
        $stream=[IO.File]::OpenRead($file)
        try {
            $packed=[IO.Compression.DeflateStream]::new([IO.File]::Create($path),[IO.Compression.CompressionLevel]::Optimal)
            try {$stream.CopyTo($packed)} finally {$packed.Dispose()}
        } finally {$stream.Dispose()}
        $resources+="/resource:$path,payload.$hash"
    }
    Push-Location $project
    try {
        if($TestBuild){
            $options=Get-Content Tools/Updater/compile.rsp | Where-Object {$_ -notmatch '^/(target|win32manifest)'}
            & $compiler "/out:$output" '/target:exe' '/main:TacOps.Updates.RepairChecks' @options @resources 'Tools\Updater\RepairChecks.cs' 'Assets\TacOps\Scripts\Core\EncoreDownload.cs'
        } else {
            & $compiler "/out:$output" '@Tools\Updater\compile.rsp' @resources
        }
        if($LASTEXITCODE){throw 'Repair tool build failed'}
    } finally {Pop-Location}
} finally {
    foreach($path in $created){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
    [IO.Directory]::Delete($temp)
}
Get-FileHash -LiteralPath $output
