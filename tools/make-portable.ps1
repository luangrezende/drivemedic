<#
.SYNOPSIS
Builds the portable (USB) folder: Overtune + otune published self-contained, the marker file, a bundled Ollama and the
S.M.A.R.T. reader (smartctl), so nothing has to be installed on the customer's PC.

.PARAMETER OllamaVersion
Release tag to download from github.com/ollama/ollama (for example v0.40.19), or "latest". Each zip is checked against
the sha256sum.txt of that release; a mismatch or a missing entry stops the build.

.PARAMETER AmdGpu
Also bundle the ROCm runners (ollama-windows-amd64-rocm.zip, a few hundred MB) so the AI uses AMD graphics cards.
Without it AMD PCs run the AI on the processor. Only with -OllamaVersion.

.PARAMETER OllamaFrom
Folder of a local Ollama install (with ollama.exe and lib\) to copy instead of downloading. For offline builds and tests.

.PARAMETER Model
Optional model to pull with the bundled Ollama into ollama\models (can be several GB).

.PARAMETER SmartctlFrom
smartctl.exe, or the folder that has it (smartmontools' bin). Default: the smartmontools installed on this PC
(Program Files\smartmontools\bin), if any. Without it, disk health on the stick shows only what Windows reports.

.PARAMETER Output
Target folder. Default: artifacts\portable\Overtune. Only a folder this script made (it has portable.txt) or an empty
one is replaced.
#>
[CmdletBinding()]
param(
    [string]$OllamaVersion,
    [switch]$AmdGpu,
    [string]$OllamaFrom,
    [string]$SmartctlFrom,
    [string]$Model,
    [string]$Output
)

$ErrorActionPreference = 'Stop'

# Started from PowerShell 7 (a pwsh terminal, GitHub Actions), Windows PowerShell inherits its module path and then
# cannot load its own built-in cmdlets (Get-FileHash, Write-Host...). Use the Windows PowerShell module path.
if ($PSVersionTable.PSEdition -ne 'Core') {
    $env:PSModulePath = @(
        (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\Modules'),
        [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    ) -join ';'
}

$MarkerName = 'portable.txt'
$MarkerText = @'
Overtune portable mode.
While this file is next to Overtune.exe, everything Overtune saves stays in the "data" folder here, the local AI
(Ollama) runs from the "ollama" folder here, the disk health reader from the "smartctl" folder, and nothing is
installed on the PC. Delete this file to use it as a normal copy.
'@

function Assert-FileHash {
    # Fails closed: no entry for the file, or a different hash, throws.
    param([string]$Path, [string]$ChecksumText, [string]$FileName)
    $expected = $null
    foreach ($line in ($ChecksumText -split "`r?`n")) {
        # The Ollama list writes "./name"; plain "name" and "*name" (binary mode) are accepted too.
        if ($line -match '^\s*([0-9a-fA-F]{64})\s+\*?(?:\./)?(\S+)\s*$' -and $Matches[2] -eq $FileName) {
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

function Get-OllamaAssets([bool]$Amd) {
    $assets = @('ollama-windows-amd64.zip')
    if ($Amd) { $assets += 'ollama-windows-amd64-rocm.zip' }
    return $assets
}

function Resolve-OllamaVersion([string]$Version) {
    if ($Version -eq 'latest') {
        $Version = (Invoke-RestMethod -Uri 'https://api.github.com/repos/ollama/ollama/releases/latest' -UseBasicParsing).tag_name
        Write-Host "Latest Ollama release: $Version"
    }
    if ($Version -notmatch '^v\d+\.\d+\.\d+([-.][0-9A-Za-z.]+)?$') { throw "OllamaVersion must look like v0.40.19 or be 'latest' (got '$Version')." }
    return $Version
}

function Get-OllamaRelease([string]$Version, [string]$Work, [string[]]$Assets) {
    $base = "https://github.com/ollama/ollama/releases/download/$Version"
    $sums = (Invoke-WebRequest -Uri "$base/sha256sum.txt" -UseBasicParsing).Content
    if ($sums -is [byte[]]) { $sums = [System.Text.Encoding]::UTF8.GetString($sums) }
    $extracted = Join-Path $Work 'extracted'
    foreach ($asset in $Assets) {
        $zip = Join-Path $Work $asset
        Write-Host "Downloading $asset ($Version, this is large)..."
        # The progress bar of Windows PowerShell slows big downloads down many times over.
        $progress = $ProgressPreference
        $ProgressPreference = 'SilentlyContinue'
        try { Invoke-WebRequest -Uri "$base/$asset" -OutFile $zip -UseBasicParsing }
        finally { $ProgressPreference = $progress }
        Assert-FileHash -Path $zip -ChecksumText $sums -FileName $asset
        Write-Host 'SHA256 verified.'
        # The ROCm zip only adds runners under lib\ollama, on top of the main one.
        Expand-Archive -LiteralPath $zip -DestinationPath $extracted -Force
        Remove-Item -LiteralPath $zip
    }
    return $extracted
}

function Find-Smartctl([string]$From) {
    if (-not $From) {
        $installed = Join-Path $env:ProgramFiles 'smartmontools\bin\smartctl.exe'
        if (Test-Path -LiteralPath $installed) { return $installed }
        return $null
    }
    if ((Test-Path -LiteralPath $From -PathType Leaf) -and (Split-Path -Leaf $From) -eq 'smartctl.exe') { return (Resolve-Path -LiteralPath $From).Path }
    $inFolder = Join-Path $From 'smartctl.exe'
    if (Test-Path -LiteralPath $inFolder) { return $inFolder }
    $inBin = Join-Path $From 'bin\smartctl.exe'
    if (Test-Path -LiteralPath $inBin) { return $inBin }
    throw "-SmartctlFrom: no smartctl.exe in $From."
}

function Copy-Smartctl([string]$Exe, [string]$To) {
    New-Item -ItemType Directory -Path $To -Force | Out-Null
    Copy-Item -LiteralPath $Exe -Destination $To
    # Newer drive database than the one built in, when smartmontools ships it next to the exe.
    $db = Join-Path (Split-Path -Parent $Exe) 'drivedb.h'
    if (Test-Path -LiteralPath $db) { Copy-Item -LiteralPath $db -Destination $To }
}

function Get-ProfileVariables([string]$OllamaDir) {
    # Same as BundledOllama.ProfileVariables: nothing the server writes lands in the real profile.
    $stickHome = Join-Path $OllamaDir 'home'
    $temp = Join-Path $stickHome 'temp'
    return [ordered]@{
        USERPROFILE     = $stickHome
        HOME            = $stickHome
        LOCALAPPDATA    = Join-Path $stickHome 'AppData\Local'
        APPDATA         = Join-Path $stickHome 'AppData\Roaming'
        TEMP            = $temp
        TMP             = $temp
        CUDA_CACHE_PATH = Join-Path $stickHome 'cuda-cache'
    }
}

function Assert-PathsFit([string]$From, [string]$To) {
    # The ROCm runners have very long file names; Windows PowerShell cannot copy past 260 characters.
    $longest = Get-ChildItem -LiteralPath $From -Recurse -File -Force |
        ForEach-Object { $_.FullName.Length - $From.TrimEnd('\').Length } | Measure-Object -Maximum
    if ($longest.Count -gt 0 -and ($To.TrimEnd('\').Length + $longest.Maximum) -ge 260) {
        throw "Output path too long for the Ollama files (the longest would be $($To.TrimEnd('\').Length + $longest.Maximum) characters, the limit is 259). Use a shorter -Output, such as C:\stick\Overtune."
    }
}

function Copy-Ollama([string]$From, [string]$To) {
    $exe = Get-ChildItem -LiteralPath $From -Recurse -Filter ollama.exe | Select-Object -First 1
    if (-not $exe) { throw "No ollama.exe found under $From." }
    Assert-PathsFit $exe.DirectoryName $To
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
    $vars = Get-ProfileVariables $OllamaDir
    $vars['OLLAMA_MODELS'] = Join-Path $OllamaDir 'models'
    $old = @{}
    foreach ($n in $vars.Keys) {
        $old[$n] = [Environment]::GetEnvironmentVariable($n, 'Process')
        New-Item -ItemType Directory -Path $vars[$n] -Force | Out-Null
        [Environment]::SetEnvironmentVariable($n, $vars[$n], 'Process')
    }
    $old['OLLAMA_HOST'] = $env:OLLAMA_HOST
    $env:OLLAMA_HOST = "127.0.0.1:$port"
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
        if ($server -and -not $server.HasExited) {
            & taskkill.exe /PID $server.Id /T /F | Out-Null
            $server.WaitForExit(15000) | Out-Null
        }
        foreach ($n in $old.Keys) { [Environment]::SetEnvironmentVariable($n, $old[$n], 'Process') }
        # The server made its private identity key there; every stick copied from this folder would share it.
        # Each stick makes its own on first start.
        Clear-StickHome $OllamaDir
    }
}

function Clear-StickHome([string]$OllamaDir) {
    $stickHome = Join-Path $OllamaDir 'home'
    if (Test-Path -LiteralPath $stickHome) { Remove-Item -LiteralPath $stickHome -Recurse -Force }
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
if ($AmdGpu -and -not $OllamaVersion) { throw '-AmdGpu needs -OllamaVersion (with -OllamaFrom, copy a folder that already has the ROCm runners).' }
$smartctl = Find-Smartctl $SmartctlFrom
if (-not $smartctl) {
    Write-Warning 'No smartctl.exe (install smartmontools here or pass -SmartctlFrom): disk health on the stick will show only what Windows reports.'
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

# Single file, but the native libraries stay beside the exe: bundling them too (as the release zip does) would unpack
# them to %TEMP% on the customer's PC.
foreach ($project in 'Overtune.Desktop', 'Overtune.Cli') {
    Write-Host "Publishing $project..."
    & dotnet publish (Join-Path $repo "src\$project") -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none -nologo -v quiet -o $Output
    if ($LASTEXITCODE -ne 0) { throw "Publishing $project failed." }
}
# Debug symbols of the native graphics libraries (about 100 MB) that the NuGet packages ship; nothing on a stick reads them.
Get-ChildItem -LiteralPath $Output -Filter '*.pdb' -File | Remove-Item
Set-Content -LiteralPath (Join-Path $Output $MarkerName) -Value $MarkerText -Encoding UTF8
if ($smartctl) { Copy-Smartctl $smartctl (Join-Path $Output 'smartctl') }

if ($OllamaVersion -or $OllamaFrom) {
    $work = $null
    try {
        if ($OllamaVersion) {
            $work = Join-Path ([System.IO.Path]::GetTempPath()) ('overtune-ollama-' + [guid]::NewGuid().ToString('N'))
            New-Item -ItemType Directory -Path $work | Out-Null
            $source = Get-OllamaRelease (Resolve-OllamaVersion $OllamaVersion) $work (Get-OllamaAssets $AmdGpu.IsPresent)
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
foreach ($entry in 'data', 'smartctl', 'ollama\models', 'ollama') {
    $path = Join-Path $Output $entry
    if (Test-Path -LiteralPath $path) { Write-Host ('  {0,-14} {1}' -f $entry, (Format-Size (Get-FolderSize $path))) }
}
$total = Get-FolderSize $Output
Write-Host ('  {0,-14} {1}' -f 'TOTAL', (Format-Size $total))
if ($format) { Write-Host "  Drive format: $format" }
