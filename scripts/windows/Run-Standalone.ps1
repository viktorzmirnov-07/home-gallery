$settings = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'settings.json') -Raw -ErrorAction Stop | ConvertFrom-Json
Set-Location -LiteralPath $settings.PublishDirectory -ErrorAction Stop
& (Join-Path $settings.PublishDirectory 'HomeGallery.Api.exe') --Gallery:Port $settings.Port >> (Join-Path $PSScriptRoot 'standalone.log') 2>&1
exit $LASTEXITCODE
