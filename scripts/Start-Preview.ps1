[CmdletBinding()]
param(
    [int]$Port = 8111,
    [string]$DemoDirectory = (Join-Path $env:LOCALAPPDATA 'HomeGallery/Demo'),
    [string]$DotNet = 'dotnet',
    [switch]$SetPassword
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
& (Join-Path $PSScriptRoot 'New-DemoLibrary.ps1') -DemoDirectory $DemoDirectory
$api = Join-Path $repo 'artifacts/preview/HomeGallery.Api.dll'
if (-not (Test-Path -LiteralPath $api)) { throw 'Build the preview with scripts/Build.ps1 first.' }
$env:Gallery__Mode = 'Demo'
$env:Gallery__Port = [string]$Port
$env:Gallery__Root = Join-Path $DemoDirectory 'library'
$env:Gallery__State = Join-Path $DemoDirectory 'state'
$env:Tagging__Enabled = 'false'
if ($SetPassword) {
    & $DotNet $api setup-password
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
& $DotNet $api
exit $LASTEXITCODE
