[CmdletBinding()]
param([string]$DotNet = 'dotnet', [string]$OutputDirectory = 'artifacts/preview')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location (Join-Path $repo 'frontend')
try {
    & npm.cmd ci
    if ($LASTEXITCODE) { throw 'Installing frontend dependencies failed.' }
    & npm.cmd test
    if ($LASTEXITCODE) { throw 'Frontend tests failed.' }
    & npm.cmd run build
    if ($LASTEXITCODE) { throw 'Building the frontend failed.' }
} finally { Pop-Location }
Push-Location $repo
try {
    & $DotNet test HomeGallery.sln -c Release
    if ($LASTEXITCODE) { throw 'Backend tests failed.' }
    & $DotNet publish src/HomeGallery.Api -c Release -o $OutputDirectory
    if ($LASTEXITCODE) { throw 'Publishing the local preview failed.' }
} finally { Pop-Location }
