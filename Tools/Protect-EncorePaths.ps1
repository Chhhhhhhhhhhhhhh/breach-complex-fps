#requires -Version 7.3
# Unity can leave the local compiler output directory in a managed PE even
# when the PDB itself is excluded. Only touch unsigned player copies.
[CmdletBinding()]
param([switch]$Staged, [switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$build = if ($Staged) { 'Build_EncoreStaging' } else { 'Build_TacOps' }
$managed = Join-Path $project "$build/IronKillhouse_Data/Managed"
if (!(Test-Path -LiteralPath $managed -PathType Container)) { throw 'Missing managed player assemblies' }
$roots = @($project, $env:USERPROFILE) | Where-Object { $_ } | ForEach-Object { $_.Replace('/', '\').TrimEnd('\') + '\' }
foreach ($item in Get-ChildItem -LiteralPath $managed -File -Filter '*.dll') {
    $data = [IO.File]::ReadAllBytes($item.FullName)
    $stream = [IO.MemoryStream]::new($data, $false)
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    $dirty = $false
    try {
        foreach ($entry in $pe.ReadDebugDirectory()) {
            if ($entry.Type -ne 'CodeView') { continue }
            $path = $pe.ReadCodeViewDebugDirectoryData($entry).Path.Replace('/', '\')
            if (!($roots | Where-Object { $path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) })) { continue }
            $headers = $pe.PEHeaders
            $name = [IO.Path]::GetFileName($path)
            if ($VerifyOnly -or $headers.PEHeader.CertificateTableDirectory.Size -or
                $headers.CorHeader.StrongNameSignatureDirectory.Size -or $headers.PEHeader.CheckSum -or
                $name -ne ($item.BaseName + '.pdb') -or $entry.DataSize -lt 26 -or
                [Text.Encoding]::ASCII.GetString($data, $entry.DataPointer, 4) -cne 'RSDS') {
                throw "Local PDB path in $($item.Name). Check the player build."
            }
            # Preserve the CodeView GUID, age, entry size and section offsets.
            $start = $entry.DataPointer + 24
            $short = [Text.Encoding]::UTF8.GetBytes($name)
            if ($short.Length -ge $entry.DataSize - 24) { throw 'Invalid CodeView record' }
            [Array]::Clear($data, $start, ($entry.DataSize - 24))
            $short.CopyTo($data, $start)
            $dirty = $true
        }
    } finally { $pe.Dispose(); $stream.Dispose() }
    if ($dirty) {
        # Replace the output file without writing through a compiler cache hard link.
        $temp = $item.FullName + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
        try {
            [IO.File]::WriteAllBytes($temp, $data)
            [IO.File]::Move($temp, $item.FullName, $true)
        } finally {
            if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
        }
        Write-Verbose "Removed local PDB directory from $($item.Name)"
    }
}
