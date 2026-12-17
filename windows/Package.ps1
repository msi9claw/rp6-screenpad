# Builds dist\RP6ScreenPad.zip: everything a target PC needs, in one flat folder.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dist=Join-Path $root 'dist'
$stage=Join-Path $dist 'RP6ScreenPad'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory $stage | Out-Null
$files=@(
    "$dist\RP6Pad.exe","$dist\RP6Minimap.exe","$dist\ffmpeg.exe","$dist\Nefarius.ViGEm.Client.dll","$dist\USBProbe.exe","$dist\RP6Probe.apk",
    "$PSScriptRoot\Setup.ps1","$PSScriptRoot\SelectComposite.ps1","$PSScriptRoot\Autostart.ps1",
    "$root\docs\LegionGo2-Setup.md")
foreach ($file in $files) { Copy-Item $file $stage }
# Third-party installers, downloaded from their GitHub releases and pinned by hash.
$pinned=@{
    'ViGEmBus_1.22.0_x64_x86_arm64.exe'='89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A'
    'Apollo-0.4.6.exe'='42B2AEFAACB3474511517A56B96EE9F0517F30AC38B5DD2FDA9FD5B478F5021A'
}
New-Item -ItemType Directory (Join-Path $stage 'prereq') | Out-Null
foreach ($name in $pinned.Keys) {
    $file=Join-Path $dist "prereq\$name"
    if ((Get-FileHash $file).Hash -ne $pinned[$name]) { throw "Unexpected installer: $name" }
    Copy-Item $file (Join-Path $stage 'prereq')
}
$zip=Join-Path $dist 'RP6ScreenPad.zip'
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$stage\*" -DestinationPath $zip -CompressionLevel Fastest
Remove-Item $stage -Recurse -Force
Get-Item $zip | Select-Object Name,Length,LastWriteTime
