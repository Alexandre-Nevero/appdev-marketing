<#
.SYNOPSIS
    One-time, idempotent setup for Cutlist (Windows, PowerShell 5.1).

.DESCRIPTION
    Checks and installs the prerequisites Cutlist needs on this machine, downloads
    whisper.cpp and the ggml-base.bin model into a local tools folder, records the
    two paths in `dotnet user-secrets` for src/RoughCut.Web, and optionally creates
    the owner account. Every step is reported as Done, Skipped, or Failed in a
    summary table at the end; steps that are already satisfied are skipped, so the
    script can be re-run safely.

    Secret keys written (LocalToolsOptions.Section + property names):
      LocalTools:WhisperCliPath     -> whisper-cli.exe
      LocalTools:WhisperModelPath   -> ggml-base.bin
    The model checksum is not written as a secret: appsettings.json already
    records LocalTools:WhisperModelSha256, which SetupCheck verifies against.

.PARAMETER ToolsDir
    Folder for whisper.cpp and the model. Default: %LOCALAPPDATA%\Cutlist\tools\whisper

.PARAMETER OwnerEmail
    Owner username/email passed to `create-owner`. The app prompts for a password
    itself. If omitted, the script prompts interactively (unless -SkipOwner).

.PARAMETER SkipOwner
    Do not create (or prompt for) the owner account.

.PARAMETER CheckOnly
    Dry run: report what is present/missing and what would be done, change nothing.

.PARAMETER Force
    Re-download whisper.cpp/model and overwrite existing user-secrets values that
    already point at an existing file.

.EXAMPLE
    .\setup.ps1 -CheckOnly
.EXAMPLE
    .\setup.ps1 -OwnerEmail owner@example.com
.EXAMPLE
    .\setup.ps1 -WhatIf -Force
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$ToolsDir,
    [string]$OwnerEmail,
    [switch]$SkipOwner,
    [switch]$CheckOnly,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
# Invoke-RestMethod/Invoke-WebRequest in Windows PowerShell 5.1 default to old TLS.
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$script:DryRun = [bool]($CheckOnly -or $WhatIfPreference)
$script:Results = New-Object System.Collections.ArrayList
$script:DotNetReady = $false
$script:SqlReady = $false
$script:SecretLines = $null

if ([string]::IsNullOrWhiteSpace($ToolsDir)) {
    $ToolsDir = Join-Path $env:LOCALAPPDATA 'Cutlist\tools\whisper'
}
$script:WhisperExe = Join-Path $ToolsDir 'whisper-cli.exe'
$script:ModelPath = Join-Path $ToolsDir 'ggml-base.bin'

$RepoRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = (Get-Location).Path }
$ProjectPath = Join-Path $RepoRoot 'src\RoughCut.Web'

# Pinned by LocalTools:WhisperModelSha256 in appsettings.json (FRD §5.1).
$ExpectedModelSha256 = '60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe'
$ModelUrl = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin'
# whisper.cpp no longer attaches a Windows binary zip to its newest releases
# (v1.9.5/v1.9.6 have no assets); v1.8.3 is the last with whisper-bin-x64.zip.
# The script prefers a whisper-bin-x64.zip asset from the latest release if one
# reappears, and falls back to this pinned download.
$PinnedWhisperUrl = 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.3/whisper-bin-x64.zip'

function Add-Result {
    param([string]$Step, [string]$Status, [string]$Detail)
    [void]$script:Results.Add([PSCustomObject][ordered]@{
        Step   = $Step
        Status = $Status
        Detail = $Detail
    })
}

function Update-SessionPath {
    # winget installs refresh PATH for new shells, not this one; pick it up in place.
    $machine = [Environment]::GetEnvironmentVariable('PATH', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('PATH', 'User')
    $env:PATH = $machine + ';' + $user
}

function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Install-WingetPackage {
    param([string]$Id)
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
        Write-Host "winget not found. Install 'App Installer' from the Microsoft Store, then re-run.`n"
        return $false
    }
    Write-Host "Installing $Id via winget..."
    & winget install --id $Id --exact --accept-package-agreements --accept-source-agreements --silent
    return ($LASTEXITCODE -eq 0)
}

function Get-SecretLines {
    if ($null -ne $script:SecretLines) { return $script:SecretLines }
    $script:SecretLines = @()
    if (Get-Command dotnet -ErrorAction SilentlyContinue) {
        try { $script:SecretLines = @(& dotnet user-secrets list --project $ProjectPath 2>$null) }
        catch { $script:SecretLines = @() }
    }
    return $script:SecretLines
}

function Get-SecretValue {
    param([string]$Key)
    foreach ($line in (Get-SecretLines)) {
        if ($line -match '^\s*([^=]+?)\s*=\s*(.*)$' -and $Matches[1].Trim() -eq $Key) {
            return $Matches[2].Trim()
        }
    }
    return $null
}

function Resolve-WhisperUrl {
    try {
        $release = Invoke-RestMethod -Uri 'https://api.github.com/repos/ggml-org/whisper.cpp/releases/latest' `
            -Headers @{ 'User-Agent' = 'Cutlist-setup' } -TimeoutSec 30
        $asset = $release.assets | Where-Object { $_.name -eq 'whisper-bin-x64.zip' } | Select-Object -First 1
        if ($asset) { return $asset.browser_download_url }
    }
    catch {
        Write-Host "Latest-release lookup failed ($($_.Exception.Message)); using pinned v1.8.3 binary."
    }
    return $PinnedWhisperUrl
}

function Step-DotNetSdk {
    $sdk = $null
    if (Get-Command dotnet -ErrorAction SilentlyContinue) {
        $sdk = @(& dotnet --list-sdks 2>$null | Where-Object { $_ -match '^10\.' } | Select-Object -First 1)
        if ($sdk.Count -gt 0) { $sdk = $sdk[0] } else { $sdk = $null }
    }
    if ($sdk) {
        $script:DotNetReady = $true
        Add-Result '.NET 10 SDK' 'Skipped' "already installed ($sdk)"
        return
    }
    if ($script:DryRun) {
        Add-Result '.NET 10 SDK' 'Skipped' 'not found; would install Microsoft.DotNet.SDK.10 via winget'
        return
    }
    if (-not (Install-WingetPackage 'Microsoft.DotNet.SDK.10')) {
        Add-Result '.NET 10 SDK' 'Failed' 'winget install of Microsoft.DotNet.SDK.10 failed or winget is missing'
        return
    }
    Update-SessionPath
    $sdk = @(& dotnet --list-sdks 2>$null | Where-Object { $_ -match '^10\.' } | Select-Object -First 1)
    if ($sdk.Count -gt 0) {
        $script:DotNetReady = $true
        Add-Result '.NET 10 SDK' 'Done' "installed ($($sdk[0]))"
    }
    else {
        Add-Result '.NET 10 SDK' 'Failed' 'installed, but no 10.x SDK found; open a new terminal and re-run'
    }
}

function Step-SqlServer {
    $service = Get-Service -Name 'MSSQL$SQLEXPRESS' -ErrorAction SilentlyContinue
    if (-not $service) {
        $service = Get-Service -ErrorAction SilentlyContinue |
            Where-Object { $_.DisplayName -match 'SQLEXPRESS' } | Select-Object -First 1
    }
    if ($service) {
        $script:SqlReady = $true
        Add-Result 'SQL Server (.\SQLEXPRESS)' 'Skipped' "service $($service.Name) already exists ($($service.Status))"
        return
    }
    if ($script:DryRun) {
        Add-Result 'SQL Server (.\SQLEXPRESS)' 'Skipped' 'not found; would install Microsoft.SQLServer.2022.Express via winget (may need an elevated terminal)'
        return
    }
    if (-not (Test-IsAdmin)) {
        Add-Result 'SQL Server (.\SQLEXPRESS)' 'Failed' '.\SQLEXPRESS not found and this terminal is not elevated; re-run as Administrator'
        return
    }
    if (-not (Install-WingetPackage 'Microsoft.SQLServer.2022.Express')) {
        Add-Result 'SQL Server (.\SQLEXPRESS)' 'Failed' 'winget install of Microsoft.SQLServer.2022.Express failed or winget is missing'
        return
    }
    $service = Get-Service -Name 'MSSQL$SQLEXPRESS' -ErrorAction SilentlyContinue
    if (-not $service) {
        $service = Get-Service -ErrorAction SilentlyContinue |
            Where-Object { $_.DisplayName -match 'SQLEXPRESS' } | Select-Object -First 1
    }
    if ($service) {
        $script:SqlReady = $true
        Add-Result 'SQL Server (.\SQLEXPRESS)' 'Done' "installed; service $($service.Name) found"
    }
    else {
        Add-Result 'SQL Server (.\SQLEXPRESS)' 'Failed' 'installed, but no SQLEXPRESS service found; check SQL Server Configuration Manager for the instance name Cutlist should use (ConnectionStrings:RoughCut)'
    }
}

function Step-Ffmpeg {
    # Cutlist finds ffmpeg/ffprobe on PATH itself (LocalToolsOptions.FillFromPath);
    # only install when they are missing there.
    $ffmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
    $ffprobe = Get-Command ffprobe -ErrorAction SilentlyContinue
    if ($ffmpeg -and $ffprobe) {
        Add-Result 'FFmpeg + ffprobe' 'Skipped' "found on PATH ($($ffmpeg.Source))"
        return
    }
    if ($script:DryRun) {
        Add-Result 'FFmpeg + ffprobe' 'Skipped' 'missing from PATH; would install Gyan.FFmpeg via winget'
        return
    }
    if (-not (Install-WingetPackage 'Gyan.FFmpeg')) {
        Add-Result 'FFmpeg + ffprobe' 'Failed' 'winget install of Gyan.FFmpeg failed or winget is missing'
        return
    }
    Update-SessionPath
    $ffmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
    $ffprobe = Get-Command ffprobe -ErrorAction SilentlyContinue
    if ($ffmpeg -and $ffprobe) {
        Add-Result 'FFmpeg + ffprobe' 'Done' 'installed via winget; restart the terminal and Cutlist so the new PATH is picked up'
    }
    else {
        Add-Result 'FFmpeg + ffprobe' 'Failed' 'installed, but ffmpeg/ffprobe not on PATH in this session; open a new terminal and re-run'
    }
}

function Step-WhisperBinary {
    $existingExe = $null
    if (Test-Path -LiteralPath $script:WhisperExe) {
        $existingExe = $script:WhisperExe
    }
    elseif (Test-Path -LiteralPath $ToolsDir) {
        # A previous manual extract may nest the exe (e.g. under Release\).
        $nested = Get-ChildItem -Path $ToolsDir -Recurse -Filter 'whisper-cli.exe' -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($nested) { $existingExe = $nested.FullName }
    }
    if ($existingExe -and -not $Force) {
        $script:WhisperExe = $existingExe
        Add-Result 'whisper.cpp' 'Skipped' "already present at $existingExe"
        return
    }
    if ($script:DryRun) {
        if ($existingExe) {
            Add-Result 'whisper.cpp' 'Skipped' "would re-download (-Force) to $ToolsDir"
        }
        else {
            Add-Result 'whisper.cpp' 'Skipped' "missing; would download the Windows x64 binary from github.com/ggml-org/whisper.cpp releases to $ToolsDir"
        }
        return
    }

    $tempDir = Join-Path ([IO.Path]::GetTempPath()) ('cutlist-whisper-' + [Guid]::NewGuid().ToString('N'))
    try {
        New-Item -ItemType Directory -Path $ToolsDir -Force | Out-Null
        New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
        $url = Resolve-WhisperUrl
        $zip = Join-Path $tempDir 'whisper-bin-x64.zip'
        Write-Host "Downloading whisper.cpp from $url ..."
        Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
        Expand-Archive -LiteralPath $zip -DestinationPath $tempDir -Force
        $exe = Get-ChildItem -Path $tempDir -Recurse -Filter 'whisper-cli.exe' -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if (-not $exe) { throw 'whisper-cli.exe not found in the downloaded zip' }
        # Copy the exe and its sibling DLLs flat into the tools folder.
        Get-ChildItem -Path $exe.DirectoryName -File |
            Where-Object { $_.Extension -in @('.exe', '.dll') } |
            Copy-Item -Destination $ToolsDir -Force
        $script:WhisperExe = Join-Path $ToolsDir 'whisper-cli.exe'
        if (-not (Test-Path -LiteralPath $script:WhisperExe)) { throw 'whisper-cli.exe missing after copy' }
        Add-Result 'whisper.cpp' 'Done' "downloaded to $($script:WhisperExe)"
    }
    catch {
        Add-Result 'whisper.cpp' 'Failed' $_.Exception.Message
    }
    finally {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Step-WhisperModel {
    if (Test-Path -LiteralPath $script:ModelPath) {
        $hash = (Get-FileHash -LiteralPath $script:ModelPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -eq $ExpectedModelSha256) {
            Add-Result 'Whisper model (ggml-base.bin)' 'Skipped' "already present at $($script:ModelPath), SHA-256 verified"
            return
        }
        if ($script:DryRun) {
            Add-Result 'Whisper model (ggml-base.bin)' 'Skipped' 'existing file fails the recorded SHA-256; would re-download with -Force'
            return
        }
        if (-not $Force) {
            Add-Result 'Whisper model (ggml-base.bin)' 'Failed' 'existing file fails the recorded SHA-256; delete it or re-run with -Force'
            return
        }
    }
    elseif ($script:DryRun) {
        Add-Result 'Whisper model (ggml-base.bin)' 'Skipped' "missing; would download ggml-base.bin from $ModelUrl to $($script:ModelPath)"
        return
    }

    try {
        New-Item -ItemType Directory -Path $ToolsDir -Force | Out-Null
        Write-Host "Downloading ggml-base.bin (about 142 MB) from $ModelUrl ..."
        Invoke-WebRequest -Uri $ModelUrl -OutFile $script:ModelPath -UseBasicParsing
        $hash = (Get-FileHash -LiteralPath $script:ModelPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -ne $ExpectedModelSha256) {
            Remove-Item -LiteralPath $script:ModelPath -Force -ErrorAction SilentlyContinue
            Add-Result 'Whisper model (ggml-base.bin)' 'Failed' 'downloaded file failed SHA-256 verification; deleted it, re-run to retry'
            return
        }
        Add-Result 'Whisper model (ggml-base.bin)' 'Done' "downloaded to $($script:ModelPath), SHA-256 verified"
    }
    catch {
        Add-Result 'Whisper model (ggml-base.bin)' 'Failed' $_.Exception.Message
    }
}

function Set-SecretIfNeeded {
    param([string]$Key, [string]$Value)
    $step = "User secret $Key"
    $existing = Get-SecretValue $Key
    if ($existing -and (Test-Path -LiteralPath $existing) -and -not $Force) {
        if ($existing -eq $Value) {
            Add-Result $step 'Skipped' "already set to $existing"
        }
        else {
            Add-Result $step 'Skipped' "already set to existing file $existing; keeping it (use -Force to override)"
        }
        return
    }
    if ($script:DryRun) {
        Add-Result $step 'Skipped' "would set $Key = $Value in dotnet user-secrets for $ProjectPath"
        return
    }
    if (-not (Test-Path -LiteralPath $Value)) {
        Add-Result $step 'Failed' "target file $Value does not exist; not writing the secret"
        return
    }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Add-Result $step 'Failed' 'dotnet not found on PATH; cannot write user-secrets'
        return
    }
    & dotnet user-secrets set $Key $Value --project $ProjectPath
    if ($LASTEXITCODE -eq 0) {
        # Refresh the cached list so a later step does not read stale values.
        $script:SecretLines = $null
        Add-Result $step 'Done' "set $Key = $Value"
    }
    else {
        Add-Result $step 'Failed' "dotnet user-secrets set exited $LASTEXITCODE"
    }
}

function Step-Owner {
    $step = 'Owner account'
    if ($SkipOwner) {
        Add-Result $step 'Skipped' '-SkipOwner given'
        return
    }
    if ($script:DryRun) {
        Add-Result $step 'Skipped' 'would run: dotnet run --project src/RoughCut.Web -- create-owner <name> (the app prompts for a password)'
        return
    }
    if (-not $script:DotNetReady -or -not $script:SqlReady) {
        Add-Result $step 'Skipped' '.NET 10 SDK or SQL Server is not ready (see above); create the owner after fixing those steps'
        return
    }
    $name = $OwnerEmail
    if ([string]::IsNullOrWhiteSpace($name)) {
        $name = Read-Host 'Owner username/email to create (leave blank to skip)'
    }
    if ([string]::IsNullOrWhiteSpace($name)) {
        Add-Result $step 'Skipped' 'no owner name given'
        return
    }
    Push-Location $RepoRoot
    try {
        Write-Host "Creating owner '$name' (you will be prompted for a password)..."
        & dotnet run --project src/RoughCut.Web -- create-owner $name
        if ($LASTEXITCODE -eq 0) {
            Add-Result $step 'Done' "create-owner $name succeeded"
        }
        else {
            Add-Result $step 'Failed' "create-owner exited $LASTEXITCODE (the owner may already exist)"
        }
    }
    finally {
        Pop-Location
    }
}

Write-Host 'Cutlist setup'
Write-Host "Tools folder: $ToolsDir"
if ($script:DryRun) {
    Write-Host '(dry run: -CheckOnly/-WhatIf - nothing will be modified)' -ForegroundColor Yellow
}
Write-Host ''

Step-DotNetSdk
Step-SqlServer
Step-Ffmpeg
Step-WhisperBinary
Step-WhisperModel
Set-SecretIfNeeded 'LocalTools:WhisperCliPath' $script:WhisperExe
Set-SecretIfNeeded 'LocalTools:WhisperModelPath' $script:ModelPath
Step-Owner

Write-Host "`nSummary"
$script:Results | Format-Table -AutoSize -Wrap | Out-Host

$failed = @($script:Results | Where-Object { $_.Status -eq 'Failed' })
if ($failed.Count -gt 0) {
    Write-Host "$($failed.Count) step(s) failed. Fix the step(s) above and re-run; completed steps will be skipped."
    exit 1
}
Write-Host 'Done. Run the app with: dotnet run --project src/RoughCut.Web'
exit 0
