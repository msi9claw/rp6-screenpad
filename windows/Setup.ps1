param([switch]$Bind,[switch]$Install,[switch]$Gui,[switch]$Json)
# RP6 ScreenPad setup check for a Windows 11 PC. Without switches it only reports.
# -Install downloads whatever is missing of ViGEmBus, Apollo (SudoVDA) and FFmpeg from their publishers,
#   checks the pinned SHA-256 and runs the installers (each shows its own setup and license screens).
# -Bind attaches WinUSB to the RP6 accessory interface (asks for administrator rights).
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

function Vigem { Get-CimInstance Win32_SystemDriver -Filter "Name='ViGEmBus'" }
function Vda { @(Get-PnpDevice -PresentOnly -Class Display -ErrorAction SilentlyContinue | Where-Object FriendlyName -match 'SudoMaker Virtual Display') }
function FindFFmpeg {
    $local=Join-Path $bin 'ffmpeg.exe'
    if (Test-Path $local) { return $local }
    $found=Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($found) { $found.Source }
}
# Third-party downloads, fetched from the publishers' GitHub releases and pinned by SHA-256.
$vigemPage='https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0'
$apolloPage='https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6'
$downloads=@{
    ViGEmBus=@{ Url='https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe'; Hash='89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A' }
    Apollo=@{ Url='https://github.com/ClassicOldSong/Apollo/releases/download/v0.4.6/Apollo-0.4.6.exe'; Hash='42B2AEFAACB3474511517A56B96EE9F0517F30AC38B5DD2FDA9FD5B478F5021A' }
    FFmpeg=@{ Url='https://github.com/GyanD/codexffmpeg/releases/download/8.1.2/ffmpeg-8.1.2-full_build.zip'; Hash='B8CDEFAB5F50590A076C27C2B56B0294A0E6154FADED28BA1BA05EBC4F801F57' }
}
function Fetch($name) {
    $d=$downloads[$name]
    $file=Join-Path $env:TEMP ([IO.Path]::GetFileName($d.Url))
    Write-Host "Downloading $($d.Url)"
    $ProgressPreference='SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing $d.Url -OutFile $file
    if ((Get-FileHash $file).Hash -ne $d.Hash) { Remove-Item $file; throw "$name download does not match the pinned SHA-256" }
    $file
}
function RunInstaller($name) {
    $file=Fetch $name
    "Running the $name installer. Follow its screens."
    $p=Start-Process $file -Wait -PassThru
    Remove-Item $file
    if ($p.ExitCode -eq 3010) { "$name installed. Restart Windows to finish." }
    elseif ($p.ExitCode) { throw "$name installer exited with code $($p.ExitCode)" }
}

if ($Install) {
    if (!(Vigem)) { RunInstaller ViGEmBus } else { 'ViGEmBus already installed.' }
    if (!(Vda)) { RunInstaller Apollo } else { 'SudoVDA already installed.' }
    if (!(FindFFmpeg)) {
        $zip=Fetch FFmpeg
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $z=[IO.Compression.ZipFile]::OpenRead($zip)
        try { [IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry('ffmpeg-8.1.2-full_build/bin/ffmpeg.exe'),(Join-Path $bin 'ffmpeg.exe'),$true) }
        finally { $z.Dispose(); Remove-Item $zip }
        "ffmpeg.exe placed in $bin"
    } else { 'FFmpeg already available.' }
    ''
}

if ($Bind) {
    $admin=([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (!$admin) {
        if ($Gui) { throw 'USB 설정에는 관리자 권한이 필요합니다. 앱에서 다시 실행하고 권한 요청을 허용하세요.' }
        $p=Start-Process "$PSHOME\powershell.exe" -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Bind"
        exit $p.ExitCode
    }
    try {
        $a=Accessory
        if (!$a) { throw 'RP6가 액세서리 모드가 아닙니다. 앱에서 시작을 누르고 USB 디버깅을 켠 RP6를 연결한 뒤 USB 설정을 다시 실행하세요.' }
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
    } catch { if ($Gui) { throw }; "FAILED: $($_.Exception.Message)"; Read-Host 'Enter to close'; exit 1 }
    if ($Gui) { return }
    Read-Host 'Enter to close'
    exit 0
}

$rows=New-Object Collections.Generic.List[object]
function Row($item,$ok,$detail) { $rows.Add([pscustomobject]@{ Item=$item; State=$(if ($ok) {'OK'} else {'MISSING'}); Detail=$detail }) }

Row 'Windows x64' ([Environment]::Is64BitOperatingSystem) ([Environment]::OSVersion.Version.ToString())
Row 'RP6Pad.exe + ViGEm client DLL' ((Test-Path $exe) -and (Test-Path (Join-Path $bin 'Nefarius.ViGEm.Client.dll'))) $bin

$vigem=Vigem
Row 'ViGEmBus driver (virtual Xbox pad)' ($vigem -and $vigem.State -eq 'Running') $(if ($vigem) { $vigem.State } else { "run Setup.ps1 -Install, or get it from $vigemPage" })

$vda=@(Vda)
Row 'SudoVDA driver (virtual monitor)' ($vda.Count -eq 1 -and $vda[0].Status -eq 'OK') $(if ($vda) { $vda[0].Status } else { "run Setup.ps1 -Install, or get Apollo (includes SudoVDA) from $apolloPage" })

$ffmpegExe=FindFFmpeg
$capture=$ffmpegExe -and ((& $ffmpegExe -hide_banner -filters 2>$null) -match 'gfxcapture')
Row 'FFmpeg with gfxcapture' ([bool]$capture) $(if ($ffmpegExe) { $ffmpegExe } else { 'run Setup.ps1 -Install' })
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
$startupState='OFF'
if (Test-Path $link) {
    $startupShortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $startupState=if ([IO.Path]::GetFileName($startupShortcut.TargetPath) -eq 'RP6ScreenPad.exe' -and !$startupShortcut.Arguments) {'APP WINDOW'} else {'LEGACY AUTO-CONNECT'}
}
$rows.Add([pscustomobject]@{ Item='Start at logon'; State=$startupState; Detail='Run Autostart.ps1 to install/update the idle app shortcut; -Remove to disable' })
$rows.Add([pscustomobject]@{ Item='Sender process'; State=$(if (Get-Process RP6Pad -ErrorAction SilentlyContinue) {'RUNNING'} else {'STOPPED'}); Detail='RP6ScreenPad.exe: Start / Stop; Stop-RP6.cmd' })
if ($Json) { ConvertTo-Json -InputObject @($rows.ToArray()) -Depth 3 }
else { $rows | Format-Table -AutoSize -Wrap }
