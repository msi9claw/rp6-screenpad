param([switch]$Remove)
# Open the control window at logon; USB stays untouched until Start is clicked.
$ErrorActionPreference='Stop'
$link=Join-Path ([Environment]::GetFolderPath('Startup')) 'RP6 ScreenPad.lnk'
if ($Remove) {
    if (Test-Path $link) { Remove-Item $link }
    'Autostart removed'
    return
}
$exe=Join-Path $PSScriptRoot 'RP6ScreenPad.exe'
if (!(Test-Path $exe)) { $exe=(Resolve-Path (Join-Path $PSScriptRoot '..\dist\RP6ScreenPad.exe')).Path }
$shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
$shortcut.TargetPath=$exe
$shortcut.Arguments=''
$shortcut.WorkingDirectory=Split-Path $exe
$shortcut.Save()
"Autostart installed: $link"
