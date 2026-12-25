<#
.SYNOPSIS
  Dev tool for zone dumps: installs or removes the QuestCodex.OpenMaps server mod, which opens every map
  from the map screen. Restart the SPT server after either one. Not part of the release zip.

.USAGE
  .\tools\open-maps\open-maps.ps1            build and install
  .\tools\open-maps\open-maps.ps1 -Remove    remove it again when the dumps are done
  .\tools\open-maps\open-maps.ps1 -SptRuntimeDir "D:\Other\SPT_Runtime"
#>

param(
    [switch]$Remove,
    [string]$SptRuntimeDir = "F:\SPT5.0\SPT_Runtime"
)

$ErrorActionPreference = "Stop"

$ModsDir = Join-Path $SptRuntimeDir "user\mods"
$ModDir  = Join-Path $ModsDir "QuestCodex.OpenMaps"
if (-not (Test-Path $ModsDir)) { throw "SPT mods folder not found: $ModsDir" }

if ($Remove) {
    if (Test-Path $ModDir) {
        Remove-Item $ModDir -Recurse -Force
        Write-Host "Removed $ModDir"
    } else {
        Write-Host "Not installed: $ModDir"
    }
} else {
    dotnet build $PSScriptRoot -c Release
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
    New-Item -ItemType Directory -Force $ModDir | Out-Null
    Copy-Item (Join-Path $PSScriptRoot "bin\Release\QuestCodex.OpenMaps.dll") $ModDir -Force
    Write-Host "Installed to $ModDir"
}
Write-Host "Restart the SPT server for this to take effect."
