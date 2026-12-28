param([string]$OutputDirectory)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dist=Join-Path $root 'dist'
if ($OutputDirectory) { $dist=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory) }
New-Item -ItemType Directory -Force $dist | Out-Null
$pkg='Nefarius.ViGEm.Client.1.21.256.nupkg'
$file=Join-Path $root $pkg
if (!(Test-Path $file)) {
    Invoke-WebRequest -UseBasicParsing "https://api.nuget.org/v3-flatcontainer/nefarius.vigem.client/1.21.256/$($pkg.ToLowerInvariant())" -OutFile $file
}
if ((Get-FileHash $file).Hash -ne 'FF460031B33E0882CD1166FE2D072D0FE97578480C61ED85DCCFA6C930FDB55E') {throw 'Unexpected ViGEm client package'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z=[IO.Compression.ZipFile]::OpenRead($file)
$dll=Join-Path $dist 'Nefarius.ViGEm.Client.dll'
try { [IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry('lib/netstandard2.0/Nefarius.ViGEm.Client.dll'),$dll,$true) } finally { $z.Dispose() }
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "/out:$dist\RP6ScreenPad.exe" "$PSScriptRoot\Launcher.cs" "$PSScriptRoot\DesktopIntegration.cs"
if ($LASTEXITCODE) {throw 'RP6ScreenPad build failed'}
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$dist\RP6Minimap.exe" "$PSScriptRoot\Minimap.cs"
if ($LASTEXITCODE) {throw 'RP6Minimap build failed'}
& "$fx\csc.exe" /nologo /platform:x64 /define:PAD /r:System.Management.dll /r:System.Drawing.dll "/r:$fx\netstandard.dll" "/r:$dll" "/out:$dist\RP6Pad.exe" "$PSScriptRoot\Probe.cs" "$PSScriptRoot\Pad.cs" "$PSScriptRoot\Monitor.cs" "$PSScriptRoot\Screen.cs" "$PSScriptRoot\Avc.cs" "$PSScriptRoot\Auto.cs"
if ($LASTEXITCODE) {throw 'RP6Pad build failed'}
