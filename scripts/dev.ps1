<#
.SYNOPSIS
  Runs Journey Studio for development.
.EXAMPLE
  ./scripts/dev.ps1            # API + Vite in your browser (hot reload)
  ./scripts/dev.ps1 tauri      # same, inside the desktop window
  ./scripts/dev.ps1 sidecar    # full desktop app: builds the sidecar, tauri dev launches it
#>
param([ValidateSet('browser', 'tauri', 'sidecar')][string]$Mode = 'browser')
$ErrorActionPreference = 'Stop'
& node (Join-Path $PSScriptRoot 'dev.mjs') $Mode
exit $LASTEXITCODE
