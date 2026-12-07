[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishDirectory,
    [string]$LauncherDirectory = (Join-Path $env:LOCALAPPDATA 'HomeGallery\launcher'),
    [string]$TaskName = 'Home Gallery',
    [ValidateRange(1, 65535)][int]$Port = 8091
)
$ErrorActionPreference = 'Stop'
$publish = (Get-Item -LiteralPath $PublishDirectory).FullName
$hostExe = Join-Path $publish 'HomeGallery.Api.exe'
if (!(Test-Path -LiteralPath $hostExe -PathType Leaf)) { throw 'Choose the Windows publish directory containing HomeGallery.Api.exe.' }
if (!$TaskName.Trim() -or $TaskName.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or [Management.Automation.WildcardPattern]::ContainsWildcardCharacters($TaskName)) { throw 'Choose a valid Windows task and shortcut name.' }

$launcher = [IO.Path]::GetFullPath($LauncherDirectory)
$quiet = Join-Path $launcher 'RunQuiet.exe'
$run = '"' + (Join-Path $launcher 'Run-Standalone.ps1') + '"'
$open = '"' + (Join-Path $launcher 'Open-Standalone.ps1') + '"'
$programs = [Environment]::GetFolderPath('Programs')
$shortcutPath = Join-Path $programs ($TaskName + '.lnk')
$shell = New-Object -ComObject WScript.Shell
$task = Get-ScheduledTask -TaskName $TaskName -TaskPath '\' -ErrorAction SilentlyContinue
if ($task -and ($task.Actions.Count -ne 1 -or $task.Actions[0].Execute -ne $quiet -or $task.Actions[0].Arguments -ne $run)) {
    throw "A different task named '$TaskName' already exists. Keep that installation or choose a different -TaskName."
}
$link = $shell.CreateShortcut($shortcutPath)
if ((Test-Path -LiteralPath $shortcutPath) -and ($link.TargetPath -ne $quiet -or $link.Arguments -ne $open)) {
    throw "A different shortcut already uses '$shortcutPath'. Choose a different -TaskName."
}

$settingsPath = Join-Path $launcher 'settings.json'
if (Test-Path -LiteralPath $settingsPath) {
    $settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
    if ($settings.AppId -ne 'home-gallery' -or $settings.TaskName -ne $TaskName) { throw 'That launcher directory belongs to a different installation.' }
} else {
    if ((Test-Path -LiteralPath $launcher) -and (Get-ChildItem -LiteralPath $launcher -Force | Select-Object -First 1)) {
        throw 'Choose an empty directory for the new launcher.'
    }
    $settings = [pscustomobject]@{ AppId = 'home-gallery'; TaskName = $TaskName; PublishDirectory = $publish; Port = $Port; StartPath = '/' }
}
$previousHost = Join-Path $settings.PublishDirectory 'HomeGallery.Api.exe'
$settings.PublishDirectory = $publish
if ($PSBoundParameters.ContainsKey('Port')) { $settings.Port = $Port }

[void][IO.Directory]::CreateDirectory($launcher)
$settings | ConvertTo-Json | Set-Content -LiteralPath $settingsPath -Encoding UTF8
$compiler = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $framework = if ([Environment]::Is64BitOperatingSystem) { 'Framework64' } else { 'Framework' }
    $compiler = Join-Path $env:WINDIR "Microsoft.NET\$framework\v4.0.30319\csc.exe"
}
if (!(Test-Path -LiteralPath $quiet)) {
    & $compiler /nologo /target:winexe /optimize+ "/out:$quiet" (Join-Path $PSScriptRoot 'RunQuiet.cs')
    if ($LASTEXITCODE) { throw 'Could not compile the Windows launcher.' }
}
foreach ($script in 'Open-Standalone.ps1','Run-Standalone.ps1') {
    $destination = Join-Path $launcher $script
    if (!(Test-Path -LiteralPath $destination)) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $script) -Destination $destination
    }
}

if (!$task) {
    $action = New-ScheduledTaskAction -Execute $quiet -Argument $run -WorkingDirectory $launcher
    $options = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([timespan]::Zero) -MultipleInstances IgnoreNew
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName $TaskName -TaskPath '\' -Action $action -Settings $options -Principal $principal | Out-Null
}
$link.TargetPath = $quiet
$link.Arguments = $open
$link.WorkingDirectory = $launcher
$link.Description = "Start and open $TaskName"
$link.Save()

# Setting or recovering the password deliberately opens an interactive prompt.
$passwordShortcut = Join-Path $programs ("Set $TaskName Password.lnk")
$passwordLink = $shell.CreateShortcut($passwordShortcut)
if (!(Test-Path -LiteralPath $passwordShortcut) -or ($passwordLink.TargetPath -eq $previousHost -and $passwordLink.Arguments -eq 'set-password')) {
    $passwordLink.TargetPath = $hostExe
    $passwordLink.Arguments = 'set-password'
    $passwordLink.WorkingDirectory = $publish
    $passwordLink.Save()
}
Write-Output "Open $TaskName from the Windows Start menu."
