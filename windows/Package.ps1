# Builds the release assets in dist\release:
#   RP6ScreenPad-windows.zip  everything this project builds, plus the MIT-licensed ViGEm client DLL
#   RP6Touch.apk              the RP6 app (also inside the zip)
# Third-party drivers and FFmpeg are not redistributed; Setup.ps1 links or downloads them.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dist=Join-Path $root 'dist'
$out=Join-Path $dist 'release'
$stage=Join-Path $dist 'RP6ScreenPad'
foreach ($dir in $stage,$out) { if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }; New-Item -ItemType Directory $dir | Out-Null }
$files=@(
    "$dist\RP6ScreenPad.exe",
    "$dist\RP6Pad.exe","$dist\RP6Minimap.exe","$dist\Nefarius.ViGEm.Client.dll","$PSScriptRoot\Start-RP6.cmd","$PSScriptRoot\Stop-RP6.cmd","$dist\RP6Touch.apk",
    "$PSScriptRoot\Setup.ps1","$PSScriptRoot\SelectComposite.ps1","$PSScriptRoot\Autostart.ps1",
    "$root\docs\LegionGo2-Setup.md","$root\LICENSE","$root\THIRD-PARTY-NOTICES.md")
foreach ($file in $files) { Copy-Item $file $stage }
Compress-Archive -Path "$stage\*" -DestinationPath (Join-Path $out 'RP6ScreenPad-windows.zip') -CompressionLevel Optimal
Copy-Item "$dist\RP6Touch.apk" $out
Remove-Item $stage -Recurse -Force
Get-ChildItem $out | ForEach-Object { [pscustomobject]@{ Name=$_.Name; Length=$_.Length; SHA256=(Get-FileHash $_.FullName).Hash } }
