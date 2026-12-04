<#
.SYNOPSIS
  Sets up a Windows machine to develop Journey Studio. Safe to run again at any time.

.DESCRIPTION
  Checks for and (with winget) installs: .NET 10 SDK, Node.js LTS (>= 22.12), Rust (rustup),
  the Visual Studio C++ build tools, and the WebView2 runtime. Then restores .NET tools and
  packages, npm packages, Rust crates and the Playwright browser. Prints a summary at the end.

.PARAMETER CheckOnly
  Only report what is missing; install nothing.

.PARAMETER SkipPlaywright
  Don't download the Playwright Chromium browser (needed only for end-to-end tests).

.EXAMPLE
  ./scripts/bootstrap.ps1
#>
[CmdletBinding()]
param(
    [switch]$CheckOnly,
    [switch]$SkipPlaywright
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$summary = [System.Collections.Generic.List[object]]::new()
$failed = $false

function Add-Result([string]$Item, [string]$Status, [string]$Detail = '') {
    $summary.Add([pscustomobject]@{ Item = $Item; Status = $Status; Detail = $Detail })
}

function Update-SessionPath {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = "$machine;$user;$env:USERPROFILE\.cargo\bin"
}

function Test-Command([string]$Name) { [bool](Get-Command $Name -ErrorAction SilentlyContinue) }

function Install-WithWinget([string]$Id, [string[]]$Extra = @()) {
    Write-Host "  Installing $Id with winget..." -ForegroundColor Cyan
    $wingetArgs = @('install', '--id', $Id, '--exact', '--silent', '--accept-package-agreements', '--accept-source-agreements') + $Extra
    & winget @wingetArgs
    # 0 = installed; -1978335189 = already installed / no applicable upgrade.
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne -1978335189) {
        throw "winget could not install $Id (exit code $LASTEXITCODE)."
    }
    Update-SessionPath
}

function Ensure-Tool([string]$Item, [scriptblock]$IsPresent, [scriptblock]$Version, [scriptblock]$Install) {
    Write-Host "Checking $Item..."
    try {
        if (& $IsPresent) {
            Add-Result $Item 'already installed' (& $Version)
            return
        }
        if ($CheckOnly) {
            Add-Result $Item 'MISSING' 'run without -CheckOnly to install'
            $script:failed = $true
            return
        }
        & $Install
        if (& $IsPresent) {
            Add-Result $Item 'installed' (& $Version)
        } else {
            Add-Result $Item 'FAILED' 'installed but not found on PATH; open a new terminal and run this script again'
            $script:failed = $true
        }
    } catch {
        Add-Result $Item 'FAILED' $_.Exception.Message
        $script:failed = $true
    }
}

function Invoke-Step([string]$Item, [scriptblock]$Action) {
    if ($CheckOnly) { return }
    Write-Host "Running: $Item..."
    try {
        Push-Location $repo
        & $Action
        if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "exit code $LASTEXITCODE" }
        Add-Result $Item 'done'
    } catch {
        Add-Result $Item 'FAILED' $_.Exception.Message
        $script:failed = $true
    } finally {
        Pop-Location
    }
}

if (-not (Test-Command 'winget') -and -not $CheckOnly) {
    Write-Host 'winget (App Installer) is required. Install "App Installer" from the Microsoft Store, then run this script again.' -ForegroundColor Red
    exit 1
}

Update-SessionPath

# --- .NET 10 SDK -------------------------------------------------------------------------------
Ensure-Tool '.NET 10 SDK' `
    { (Test-Command 'dotnet') -and ((& dotnet --list-sdks) -match '^10\.') } `
    { ((& dotnet --list-sdks) -match '^10\.' | Select-Object -Last 1) -replace ' \[.*$', '' } `
    { Install-WithWinget 'Microsoft.DotNet.SDK.10' }

# --- Node.js LTS (>= 22.12) --------------------------------------------------------------------
$nodeOk = {
    if (-not (Test-Command 'node')) { return $false }
    $v = [version]((& node -v).TrimStart('v'))
    return $v -ge [version]'22.12.0'
}
Ensure-Tool 'Node.js LTS' $nodeOk { & node -v } {
    if (Test-Command 'node') {
        Write-Host "  Node $(& node -v) is too old (need 22.12 or newer); upgrading to the current LTS."
        & winget upgrade --id OpenJS.NodeJS.LTS --exact --silent --accept-package-agreements --accept-source-agreements
        if ($LASTEXITCODE -ne 0) { Install-WithWinget 'OpenJS.NodeJS.LTS' @('--force') } else { Update-SessionPath }
    } else {
        Install-WithWinget 'OpenJS.NodeJS.LTS'
    }
}

# --- Rust (rustup) -----------------------------------------------------------------------------
Ensure-Tool 'Rust (rustup)' { Test-Command 'cargo' } { & rustc -V } {
    Install-WithWinget 'Rustlang.Rustup'
    & rustup default stable
}

# --- Visual Studio C++ build tools (needed by Rust on Windows) ----------------------------------
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$hasVcTools = {
    (Test-Path $vswhere) -and
    [bool](& $vswhere -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)
}
Ensure-Tool 'C++ build tools (MSVC)' $hasVcTools {
    (& $vswhere -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property displayName | Select-Object -First 1)
} {
    Install-WithWinget 'Microsoft.VisualStudio.BuildTools' @(
        '--override', '--wait --passive --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended')
}

# --- WebView2 runtime (ships with Windows 11; fallback install) ---------------------------------
$webview2Keys = @(
    'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'HKCU:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
)
$webview2Version = { foreach ($k in $webview2Keys) { $v = (Get-ItemProperty $k -ErrorAction SilentlyContinue).pv; if ($v) { return $v } } }
Ensure-Tool 'WebView2 runtime' { [bool](& $webview2Version) } $webview2Version { Install-WithWinget 'Microsoft.EdgeWebView2Runtime' }

# --- Project dependencies ----------------------------------------------------------------------
if (-not $failed) {
    Invoke-Step 'dotnet tool restore' { dotnet tool restore }
    Invoke-Step 'dotnet restore' { dotnet restore apps/api/Journey.slnx }
    Invoke-Step 'npm ci' { npm ci }
    Invoke-Step 'cargo fetch' { Push-Location apps/desktop/src-tauri; try { cargo fetch } finally { Pop-Location } }
    if (-not $SkipPlaywright) {
        Invoke-Step 'Playwright Chromium' { npx playwright install chromium }
    }
    Invoke-Step 'sync app.config.json' { node scripts/sync-config.mjs }
}

# --- Summary -----------------------------------------------------------------------------------
Write-Host ''
Write-Host 'Bootstrap summary' -ForegroundColor Green
$summary | Format-Table -AutoSize | Out-String | Write-Host
if ($failed) {
    Write-Host 'Some steps did not finish. Fix the items marked MISSING or FAILED above, then run this script again.' -ForegroundColor Yellow
    Write-Host 'If tools were just installed, open a new terminal first so PATH changes take effect.' -ForegroundColor Yellow
    exit 1
}
Write-Host 'All set. Next: ./scripts/dev.ps1' -ForegroundColor Green
