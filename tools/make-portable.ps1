<#
.SYNOPSIS
Builds the portable (USB) folder: Overtune + otune published self-contained, the marker file and a bundled Ollama.

.PARAMETER OllamaVersion
Release tag to download from github.com/ollama/ollama (for example v0.13.0). The zip is checked against the
sha256sum.txt of that release; a mismatch or a missing entry stops the build.

.PARAMETER OllamaFrom
Folder of a local Ollama install (with ollama.exe and lib\) to copy instead of downloading. For offline builds and tests.

.PARAMETER Model
Optional model to pull with the bundled Ollama into ollama\models (can be several GB).

.PARAMETER Output
Target folder. Default: artifacts\portable\Overtune. Only a folder this script made (it has portable.txt) or an empty
one is replaced.
#>
[CmdletBinding()]
param(
    [string]$OllamaVersion,
    [string]$OllamaFrom,
    [string]$Model,
    [string]$Output
)

$ErrorActionPreference = 'Stop'
$MarkerName = 'portable.txt'
$MarkerText = @'
Overtune portable mode.
While this file is next to Overtune.exe, everything Overtune saves stays in the "data" folder here, the local AI
(Ollama) runs from the "ollama" folder here, and nothing is installed on the PC. Delete this file to use it as a normal copy.
'@

function Assert-FileHash {
    # Fails closed: no entry for the file, or a different hash, throws.
    param([string]$Path, [string]$ChecksumText, [string]$FileName)
    $expected = $null
    foreach ($line in ($ChecksumText -split "`r?`n")) {
        if ($line -match '^\s*([0-9a-fA-F]{64})\s+\*?(\S+)\s*$' -and $Matches[2] -eq $FileName) {
            $expected = $Matches[1].ToLowerInvariant()
        }
    }
    if (-not $expected) { throw "No SHA256 entry for $FileName in the checksum list. Not using the download." }
    $actual = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $expected) { throw "SHA256 mismatch for ${FileName}: expected $expected, got $actual. Not using the download." }
}

function Format-Size([long]$Bytes) {
    if ($Bytes -ge 1GB) { return '{0:N2} GB' -f ($Bytes / 1GB) }
    return '{0:N0} MB' -f ($Bytes / 1MB)
}

function Get-FolderSize([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return 0 }
    $sum = (Get-ChildItem -LiteralPath $Path -Recurse -File -Force | Measure-Object -Property Length -Sum).Sum
    if ($null -eq $sum) { return 0 }
    return [long]$sum
}

function Get-DriveFormat([string]$Path) {
    try {
        $root = [System.IO.Path]::GetPathRoot([System.IO.Path]::GetFullPath($Path))
        if ($root -and $root -notlike '\\*') { return ([System.IO.DriveInfo]::new($root)).DriveFormat }
    } catch { }
    return $null
}

function Get-OllamaRelease([string]$Version, [string]$Work) {
    if ($Version -notmatch '^v\d+\.\d+\.\d+([-.][0-9A-Za-z.]+)?$') { throw "OllamaVersion must look like v0.13.0 (got '$Version')." }
    $base = "https://github.com/ollama/ollama/releases/download/$Version"
    $zip = Join-Path $Work 'ollama-windows-amd64.zip'
    Write-Host "Downloading Ollama $Version (this is large)..."
    Invoke-WebRequest -Uri "$base/ollama-windows-amd64.zip" -OutFile $zip -UseBasicParsing
    $sums = (Invoke-WebRequest -Uri "$base/sha256sum.txt" -UseBasicParsing).Content
    if ($sums -is [byte[]]) { $sums = [System.Text.Encoding]::UTF8.GetString($sums) }
    Assert-FileHash -Path $zip -ChecksumText $sums -FileName 'ollama-windows-amd64.zip'
    Write-Host 'SHA256 verified.'
    $extracted = Join-Path $Work 'extracted'
    Expand-Archive -LiteralPath $zip -DestinationPath $extracted
    return $extracted
}

function Copy-Ollama([string]$From, [string]$To) {
    $exe = Get-ChildItem -LiteralPath $From -Recurse -Filter ollama.exe | Select-Object -First 1
    if (-not $exe) { throw "No ollama.exe found under $From." }
    New-Item -ItemType Directory -Path $To -Force | Out-Null
    Copy-Item -LiteralPath $exe.FullName -Destination $To
    $lib = Join-Path $exe.DirectoryName 'lib'
    if (Test-Path -LiteralPath $lib) { Copy-Item -LiteralPath $lib -Destination $To -Recurse }
    else { Write-Warning 'No lib folder next to ollama.exe: the GPU/CPU runners may be missing.' }
}

function Install-Model([string]$OllamaDir, [string]$Name) {
    $exe = Join-Path $OllamaDir 'ollama.exe'
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()
    $profileDir = Join-Path $OllamaDir 'home'
    New-Item -ItemType Directory -Path $profileDir, (Join-Path $OllamaDir 'models') -Force | Out-Null
    $old = @{}
    foreach ($n in 'OLLAMA_MODELS', 'OLLAMA_HOST', 'USERPROFILE', 'HOME') { $old[$n] = [Environment]::GetEnvironmentVariable($n, 'Process') }
    $env:OLLAMA_MODELS = Join-Path $OllamaDir 'models'
    $env:OLLAMA_HOST = "127.0.0.1:$port"
    $env:USERPROFILE = $profileDir
    $env:HOME = $profileDir
    $server = $null
    try {
        $server = Start-Process -FilePath $exe -ArgumentList 'serve' -WindowStyle Hidden -PassThru
        $up = $false
        for ($i = 0; $i -lt 60 -and -not $up; $i++) {
            try { Invoke-RestMethod "http://127.0.0.1:$port/api/version" | Out-Null; $up = $true } catch { Start-Sleep -Seconds 1 }
        }
        if (-not $up) { throw 'The bundled Ollama did not start.' }
        & $exe pull $Name
        if ($LASTEXITCODE -ne 0) { throw "ollama pull $Name failed." }
    } finally {
        if ($server -and -not $server.HasExited) { & taskkill.exe /PID $server.Id /T /F | Out-Null }
        foreach ($n in $old.Keys) { [Environment]::SetEnvironmentVariable($n, $old[$n], 'Process') }
    }
}

# Dot-sourced (tests): only the functions above are wanted.
if ($MyInvocation.InvocationName -eq '.') { return }

$repo = Split-Path -Parent $PSScriptRoot
if (-not $Output) { $Output = Join-Path $repo 'artifacts\portable\Overtune' }
$Output = [System.IO.Path]::GetFullPath($Output)

if ($OllamaVersion -and $OllamaFrom) { throw 'Use either -OllamaVersion or -OllamaFrom, not both.' }
if ($OllamaFrom -and -not (Test-Path -LiteralPath (Join-Path $OllamaFrom 'ollama.exe')) -and
    -not (Get-ChildItem -LiteralPath $OllamaFrom -Recurse -Filter ollama.exe -ErrorAction SilentlyContinue)) {
    throw "-OllamaFrom: no ollama.exe in $OllamaFrom."
}
if ($Model -and -not ($OllamaVersion -or $OllamaFrom)) { throw '-Model needs a bundled Ollama (-OllamaVersion or -OllamaFrom).' }
if (-not ($OllamaVersion -or $OllamaFrom)) { Write-Warning 'No -OllamaVersion or -OllamaFrom: the folder will have no local AI.' }

# Only replace a folder this script made, or an empty one.
if (Test-Path -LiteralPath $Output) {
    $items = @(Get-ChildItem -LiteralPath $Output -Force)
    if ($items.Count -gt 0 -and -not (Test-Path -LiteralPath (Join-Path $Output $MarkerName))) {
        throw "$Output is not empty and is not a portable Overtune folder; refusing to replace it."
    }
    Remove-Item -LiteralPath $Output -Recurse -Force
}
New-Item -ItemType Directory -Path $Output -Force | Out-Null

$format = Get-DriveFormat $Output
if ($format -eq 'FAT32') {
    Write-Warning 'The target drive is FAT32: files above 4 GB do not fit, and AI model files often are bigger. Format the stick exFAT or NTFS.'
}

# Not a single file: a single-file app unpacks its native libraries to %TEMP% on the customer's PC.
foreach ($project in 'Overtune.Desktop', 'Overtune.Cli') {
    Write-Host "Publishing $project..."
    & dotnet publish (Join-Path $repo "src\$project") -c Release -r win-x64 --self-contained -p:DebugType=none -nologo -v quiet -o $Output
    if ($LASTEXITCODE -ne 0) { throw "Publishing $project failed." }
}
Set-Content -LiteralPath (Join-Path $Output $MarkerName) -Value $MarkerText -Encoding UTF8

if ($OllamaVersion -or $OllamaFrom) {
    $work = $null
    try {
        if ($OllamaVersion) {
            $work = Join-Path ([System.IO.Path]::GetTempPath()) ('overtune-ollama-' + [guid]::NewGuid().ToString('N'))
            New-Item -ItemType Directory -Path $work | Out-Null
            $source = Get-OllamaRelease $OllamaVersion $work
        } else {
            $source = $OllamaFrom
        }
        Copy-Ollama $source (Join-Path $Output 'ollama')
    } finally {
        if ($work -and (Test-Path -LiteralPath $work)) { Remove-Item -LiteralPath $work -Recurse -Force }
    }
    if ($Model) { Install-Model (Join-Path $Output 'ollama') $Model }
}

Write-Host ''
Write-Host "Portable folder: $Output"
$total = 0
foreach ($entry in 'data', 'ollama\models', 'ollama') {
    $path = Join-Path $Output $entry
    if (Test-Path -LiteralPath $path) { Write-Host ('  {0,-14} {1}' -f $entry, (Format-Size (Get-FolderSize $path))) }
}
$total = Get-FolderSize $Output
Write-Host ('  {0,-14} {1}' -f 'TOTAL', (Format-Size $total))
if ($format) { Write-Host "  Drive format: $format" }
