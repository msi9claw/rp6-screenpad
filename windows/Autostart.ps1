param([switch]$Remove)
# Per-user logon autostart for the RP6 screen+pad sender. No admin rights, no service.
$ErrorActionPreference='Stop'
$link=Join-Path ([Environment]::GetFolderPath('Startup')) 'RP6 ScreenPad.lnk'
if ($Remove) {
    if (Test-Path $link) { Remove-Item $link }
    'Autostart removed'
    return
}
$exe=Join-Path $PSScriptRoot 'RP6Pad.exe'
if (!(Test-Path $exe)) { $exe=(Resolve-Path (Join-Path $PSScriptRoot '..\dist\RP6Pad.exe')).Path }
$shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
# conhost --headless runs the console program without showing a window.
$shortcut.TargetPath=Join-Path $env:windir 'System32\conhost.exe'
$shortcut.Arguments="--headless `"$exe`" --screen auto"
$shortcut.WorkingDirectory=Split-Path $exe
$shortcut.Save()
"Autostart installed: $link"
