param([string]$BinaryDirectory,[string]$OutputDirectory)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dist=Join-Path $root 'dist'
$bin=if ($BinaryDirectory) {$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BinaryDirectory)} else {$dist}
$out=if ($OutputDirectory) {$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)} else {Join-Path $dist 'release'}
New-Item -ItemType Directory -Force $out | Out-Null
$stage=Join-Path $dist ('package-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
try {
    $files=@(
        "$bin\RP6ScreenPad.exe","$bin\RP6Pad.exe","$bin\RP6Minimap.exe","$bin\Nefarius.ViGEm.Client.dll","$bin\RP6Touch.apk",
        "$PSScriptRoot\Start-RP6.cmd","$PSScriptRoot\Stop-RP6.cmd","$PSScriptRoot\Setup.ps1","$PSScriptRoot\GuiTask.ps1",
        "$PSScriptRoot\SelectComposite.ps1","$PSScriptRoot\Autostart.ps1",
        "$root\docs\LegionGo2-Setup.md","$root\LICENSE","$root\THIRD-PARTY-NOTICES.md")
    foreach ($file in $files) {Copy-Item -LiteralPath $file -Destination $stage}
    $zip=Join-Path $out 'RP6ScreenPad-windows.zip'
    Compress-Archive -Path "$stage\*" -DestinationPath $zip -CompressionLevel Optimal -Force
    Copy-Item -LiteralPath "$bin\RP6Touch.apk" -Destination $out -Force
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/resource:$zip,payload.zip" "/out:$out\RP6ScreenPad-Setup.exe" "$PSScriptRoot\Installer.cs" "$PSScriptRoot\DesktopIntegration.cs"
    if ($LASTEXITCODE) {throw 'Installer build failed'}
    $assets=@('RP6ScreenPad-Setup.exe','RP6ScreenPad-windows.zip','RP6Touch.apk')
    $assets | ForEach-Object {"$((Get-FileHash (Join-Path $out $_)).Hash.ToLowerInvariant())  $_"} | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
    $assets | ForEach-Object {Get-Item -LiteralPath (Join-Path $out $_)} | Select-Object Name,Length
} finally {
    $resolvedStage=[IO.Path]::GetFullPath($stage)
    $expectedPrefix=[IO.Path]::GetFullPath($dist).TrimEnd('\')+'\package-'
    if (!$resolvedStage.StartsWith($expectedPrefix,[StringComparison]::OrdinalIgnoreCase)) {throw 'Unexpected staging cleanup path'}
    if (Test-Path -LiteralPath $resolvedStage) {Remove-Item -LiteralPath $resolvedStage -Recurse -Force}
}
