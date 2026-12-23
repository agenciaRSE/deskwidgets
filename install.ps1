# Per-user install (no admin): builds, copies to %LOCALAPPDATA%\Programs\DeskWidgets,
# adds a Start menu shortcut, starts with Windows and launches it.
# Uninstall: .\install.ps1 -Uninstall
param([switch]$Uninstall, [switch]$AutoUpdate, [switch]$TodayButton)
$ErrorActionPreference = 'Stop'

# Same language rule as the app (src\Lang.cs): Spanish on a Spanish, Catalan, Galician or Basque Windows.
$es = 'es', 'ca', 'gl', 'eu' -contains (Get-UICulture).TwoLetterISOLanguageName
function T($en, $esText) { if ($es) { $esText } else { $en } }

$dir = Join-Path $env:LOCALAPPDATA 'Programs\DeskWidgets'
$lnks = 'Programs', 'Desktop' | ForEach-Object { Join-Path ([Environment]::GetFolderPath($_)) 'DeskWidgets.lnk' }
$todayLink = Join-Path ([Environment]::GetFolderPath('Programs')) (T 'DeskWidgets - Today.lnk' 'DeskWidgets - Hoy.lnk')
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$ps = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
$psArgs = "-NoProfile -Sta -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$dir\DeskWidgets.ps1`""
# Windows 11 hosts consoles in Windows Terminal, which ignores -WindowStyle Hidden: the app's tab stays
# open and closing it kills the widgets. A headless conhost never creates a window.
$conhost = Join-Path $env:WINDIR 'System32\conhost.exe'
$hostArgs = "--headless `"$ps`" $psArgs"

# Compile before stopping a working installation. Only stop this user's actual
# installed launcher and child, never a shell inspecting files or running tests.
if (!$Uninstall) {
    & (Join-Path $PSScriptRoot 'build.ps1')
    if ($LASTEXITCODE -ne 0) { throw (T 'The build failed.' 'La compilación falló.') }
}
$launcher = [regex]::Escape((Join-Path $dir 'DeskWidgets.ps1'))
$pattern = '\s-File\s+"?' + $launcher + '"?(?:\s+-(?:Child|Today))*\s*$'
Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" |
    Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -match $pattern } |
    Sort-Object { $_.CommandLine -match '\s-Child\b' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Start-Sleep -Milliseconds 500

if ($Uninstall) {
    Remove-ItemProperty -Path $run -Name DeskWidgets -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $todayLink -Force -ErrorAction SilentlyContinue
    Remove-Item ($lnks + $dir) -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host (T 'DeskWidgets uninstalled. The settings are still in %APPDATA%\DeskWidgets.' 'DeskWidgets desinstalado. Los ajustes siguen en %APPDATA%\DeskWidgets.')
    return
}

New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'DeskWidgets.dll'), (Join-Path $PSScriptRoot 'DeskWidgets.ps1') $dir -Force

# Shortcut icon, drawn by the app itself (loaded from bytes, like DeskWidgets.ps1 does).
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $dir 'DeskWidgets.dll')))
$asm.GetType('Program').GetMethod('SaveIcon').Invoke($null, [object[]]@([string](Join-Path $dir 'DeskWidgets.ico')))

# Start menu and desktop. Opening either while it runs brings hidden widgets back.
$shell = New-Object -ComObject WScript.Shell
foreach ($lnk in $lnks) {
    $s = $shell.CreateShortcut($lnk)
    $s.TargetPath = $conhost
    $s.Arguments = $hostArgs
    $s.WorkingDirectory = $dir
    $s.WindowStyle = 7
    $s.IconLocation = Join-Path $dir 'DeskWidgets.ico'
    $s.Description = T 'Network, system, CPU, memory, Codex, Claude, Antigravity and Kimi widgets' 'Widgets de red, rendimiento, CPU, memoria, Codex, Claude, Antigravity y Kimi'
    $s.Save()
}

# Separate shortcut, so opening Today's board never unhides desktop widgets.
$s = $shell.CreateShortcut($todayLink)
$s.TargetPath = $conhost
$s.Arguments = "$hostArgs -Today"
$s.WorkingDirectory = $dir
$s.WindowStyle = 7
$s.IconLocation = Join-Path $dir 'DeskWidgets.ico'
$s.Description = T 'Today - mail, sessions and news' 'Hoy - correo, sesiones y noticias'
$s.Save()

Set-ItemProperty -Path $run -Name DeskWidgets -Value "`"$conhost`" $hostArgs"
# Only opt in explicitly. A regular upgrade preserves the user's choice.
if ($AutoUpdate -or $TodayButton) {
    $settingsDir = Join-Path $env:APPDATA 'DeskWidgets'
    New-Item -ItemType Directory -Force $settingsDir | Out-Null
    $ini = Join-Path $settingsDir 'settings.ini'
    $lines = @()
    if (Test-Path $ini) { $lines = @([IO.File]::ReadAllLines($ini)) }
    if ($AutoUpdate) { $lines = @($lines -notmatch '^updates\.auto=') + 'updates.auto=1' }
    if ($TodayButton) { $lines = @($lines -notmatch '^today\.taskbar=') + 'today.taskbar=1' }
    [IO.File]::WriteAllLines($ini, [string[]]$lines)
}
Start-Process $conhost $hostArgs -WindowStyle Hidden
Write-Host (T "Installed in $dir (starts with Windows)." "Instalado en $dir (inicia con Windows).")
