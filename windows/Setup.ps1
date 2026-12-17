param([switch]$Bind,[switch]$FFmpeg)
# RP6 ScreenPad setup check for a Windows 11 PC. Without switches it only reports.
# -Bind attaches WinUSB to the RP6 accessory interface (asks for administrator rights).
# -FFmpeg downloads the verified FFmpeg build (gyan.dev, GPLv3) and puts ffmpeg.exe next to RP6Pad.exe.
$ErrorActionPreference='Stop'
$here=$PSScriptRoot
$bin=if (Test-Path (Join-Path $here 'RP6Pad.exe')) { $here } else { Join-Path $here '..\dist' }
$exe=Join-Path $bin 'RP6Pad.exe'
$select=Join-Path $here 'SelectComposite.ps1'
function Inf($id) { (Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_DriverInfPath).Data }
function Rp6 { @(Get-PnpDevice -PresentOnly | Where-Object InstanceId -like 'USB\VID_18D1&PID_*') }
function Accessory {
    $parent=@(Rp6 | Where-Object InstanceId -match '^USB\\VID_18D1&PID_2D01\\[^\\]+$')
    if ($parent.Count -ne 1) { return $null }
    $child=@(Rp6 | Where-Object { $_.InstanceId -like 'USB\VID_18D1&PID_2D01&MI_00\*' -and
        (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName DEVPKEY_Device_Parent).Data -eq $parent[0].InstanceId })
    [pscustomobject]@{ Serial=$parent[0].InstanceId.Split('\')[2]; ParentInf=(Inf $parent[0].InstanceId)
        Child=$(if ($child.Count -eq 1) { $child[0] }) }
}

$ffmpegUrl='https://github.com/GyanD/codexffmpeg/releases/download/8.1.2/ffmpeg-8.1.2-full_build.zip'
$ffmpegHash='B8CDEFAB5F50590A076C27C2B56B0294A0E6154FADED28BA1BA05EBC4F801F57'
$vigemUrl='https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0'
$apolloUrl='https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6'

if ($FFmpeg) {
    $zip=Join-Path $env:TEMP 'ffmpeg-8.1.2-full_build.zip'
    "Downloading $ffmpegUrl (about 270 MB)"
    $ProgressPreference='SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing $ffmpegUrl -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne $ffmpegHash) { Remove-Item $zip; throw 'Downloaded FFmpeg does not match the pinned SHA-256' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z=[IO.Compression.ZipFile]::OpenRead($zip)
    try { [IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry('ffmpeg-8.1.2-full_build/bin/ffmpeg.exe'),(Join-Path $bin 'ffmpeg.exe'),$true) }
    finally { $z.Dispose(); Remove-Item $zip }
    "ffmpeg.exe placed in $bin"
}

if ($Bind) {
    $admin=([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (!$admin) {
        $p=Start-Process "$PSHOME\powershell.exe" -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Bind"
        exit $p.ExitCode
    }
    try {
        $a=Accessory
        if (!$a) { throw 'RP6 is not in accessory mode. Start "RP6Pad.exe --screen auto", plug the RP6 in with USB debugging on, then run -Bind again.' }
        if ($a.ParentInf -ne 'usb.inf') {
            & $select -Serial $a.Serial
            'Composite driver replaced. Unplug the RP6, plug it back in, then run -Bind again.'
        } elseif (!$a.Child) { throw 'Accessory interface not found under the composite device.' }
        elseif ((Inf $a.Child.InstanceId) -ne 'winusb.inf') {
            & $select -Serial $a.Serial -Accessory     # attach in-box WinUSB
            & $select -Serial $a.Serial -Accessory     # register the interface GUID and restart the interface
            'Accessory interface bound to WinUSB.'
        } elseif (!(Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Enum\$($a.Child.InstanceId)\Device Parameters").DeviceInterfaceGUIDs) {
            & $select -Serial $a.Serial -Accessory
            'Accessory interface GUID registered.'
        } else { 'Nothing to do: accessory interface is already bound.' }
    } catch { "FAILED: $($_.Exception.Message)"; Read-Host 'Enter to close'; exit 1 }
    Read-Host 'Enter to close'
    exit 0
}

$rows=New-Object Collections.Generic.List[object]
function Row($item,$ok,$detail) { $rows.Add([pscustomobject]@{ Item=$item; State=$(if ($ok) {'OK'} else {'MISSING'}); Detail=$detail }) }

Row 'Windows x64' ([Environment]::Is64BitOperatingSystem) ([Environment]::OSVersion.Version.ToString())
Row 'RP6Pad.exe + ViGEm client DLL' ((Test-Path $exe) -and (Test-Path (Join-Path $bin 'Nefarius.ViGEm.Client.dll'))) $bin

$vigem=Get-CimInstance Win32_SystemDriver -Filter "Name='ViGEmBus'"
Row 'ViGEmBus driver (virtual Xbox pad)' ($vigem -and $vigem.State -eq 'Running') $(if ($vigem) { $vigem.State } else { "install ViGEmBus 1.22.0: $vigemUrl" })

$vda=@(Get-PnpDevice -PresentOnly -Class Display -ErrorAction SilentlyContinue | Where-Object FriendlyName -match 'SudoMaker Virtual Display')
Row 'SudoVDA driver (virtual monitor)' ($vda.Count -eq 1 -and $vda[0].Status -eq 'OK') $(if ($vda) { $vda[0].Status } else { "install Apollo 0.4.6 (includes SudoVDA): $apolloUrl" })

$ffmpegExe=Join-Path $bin 'ffmpeg.exe'
if (!(Test-Path $ffmpegExe)) { $found=Get-Command ffmpeg -ErrorAction SilentlyContinue; $ffmpegExe=if ($found) { $found.Source } }
$capture=$ffmpegExe -and ((& $ffmpegExe -hide_banner -filters 2>$null) -match 'gfxcapture')
Row 'FFmpeg with gfxcapture' ([bool]$capture) $(if ($ffmpegExe) { $ffmpegExe } else { 'run Setup.ps1 -FFmpeg' })
if ($capture -and (Test-Path $exe)) {
    $enc=(& $exe --encoder | Select-Object -Last 1)
    Row 'Hardware H.264 encoder' ($LASTEXITCODE -eq 0) $enc
} else { Row 'Hardware H.264 encoder' $false 'needs FFmpeg and RP6Pad.exe first' }

$a=Accessory
$usb=Rp6
if ($a) {
    $ready=$a.ParentInf -eq 'usb.inf' -and $a.Child -and (Inf $a.Child.InstanceId) -eq 'winusb.inf' -and $a.Child.Status -eq 'OK'
    Row 'RP6 accessory interface (WinUSB)' $ready $(if ($ready) { "serial $($a.Serial)" } else { 'run Setup.ps1 -Bind' })
} elseif ($usb | Where-Object { $_.InstanceId -match 'PID_4EE2&MI_01|PID_4E11\\' -and (Inf $_.InstanceId) -eq 'winusb.inf' }) {
    Row 'RP6 accessory interface (WinUSB)' $false 'RP6 found with USB debugging; start "RP6Pad.exe --screen auto", then run Setup.ps1 -Bind'
} elseif ($usb) {
    Row 'RP6 accessory interface (WinUSB)' $false 'RP6 found without a usable ADB interface; turn on USB debugging on the RP6'
} else { Row 'RP6 accessory interface (WinUSB)' $false 'RP6 not connected' }

$link=Join-Path ([Environment]::GetFolderPath('Startup')) 'RP6 ScreenPad.lnk'
$rows.Add([pscustomobject]@{ Item='Start at logon'; State=$(if (Test-Path $link) {'ON'} else {'OFF'}); Detail='Autostart.ps1 / Autostart.ps1 -Remove' })
$rows.Add([pscustomobject]@{ Item='Sender process'; State=$(if (Get-Process RP6Pad -ErrorAction SilentlyContinue) {'RUNNING'} else {'STOPPED'}); Detail='RP6Pad.exe --screen auto / --screen stop' })
$rows | Format-Table -AutoSize -Wrap
