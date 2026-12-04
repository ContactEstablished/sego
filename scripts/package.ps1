<#
.SYNOPSIS
  Builds an unsigned installer for this computer's OS and copies it to dist/.
.EXAMPLE
  ./scripts/package.ps1
  ./scripts/package.ps1 -Target aarch64-pc-windows-msvc
#>
param([string]$Target, [switch]$DebugBuild)
$ErrorActionPreference = 'Stop'
$nodeArgs = @((Join-Path $PSScriptRoot 'package.mjs'))
if ($Target) { $nodeArgs += @('--target', $Target) }
if ($DebugBuild) { $nodeArgs += '--debug' }
& node @nodeArgs
exit $LASTEXITCODE
