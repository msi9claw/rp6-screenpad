param([Parameter(Mandatory=$true)][string]$Serial,[switch]$Restore,[switch]$Inspect,[switch]$Accessory)
$ErrorActionPreference='Stop'
if (![Environment]::Is64BitProcess -or $Serial -notmatch '^[a-zA-Z0-9]+$') { throw 'Expected x64 and USB serial' }
$id="USB\VID_18D1&PID_2D01\$Serial"
$device=Get-PnpDevice -InstanceId $id -PresentOnly
$current=(Get-PnpDeviceProperty -InstanceId $device.InstanceId -KeyName DEVPKEY_Device_DriverInfPath).Data
# The OEM driver that claimed the accessory (e.g. Samsung's on the development PC)
# differs per PC, so it is recorded on first replacement and read back for -Restore.
$record=Join-Path $env:ProgramData "RP6ScreenPad\composite-$Serial.txt"
$target='usb.inf'; $source=$current
if ($Restore) {
    if (!(Test-Path $record)) {throw 'No recorded original driver'}
    $target=(Get-Content $record -TotalCount 1).Trim(); $source='usb.inf'
    if ($target -notmatch '^oem\d+\.inf$') {throw "Unexpected recorded driver: $target"}
} elseif (!$Accessory) {
    if ($current -eq 'usb.inf') { 'Composite device already uses the Microsoft driver'; return }
    if ($current -notmatch '^oem\d+\.inf$') {throw "Unexpected binding: $current"}
    if (!$Inspect) { New-Item -ItemType Directory -Force (Split-Path $record) | Out-Null; Set-Content $record $current }
}
if ($Accessory) {
    if ($Restore -or $current -ne 'usb.inf') {throw 'Expected Microsoft composite parent'}
    $child=@(Get-PnpDevice -PresentOnly | Where-Object {
        $_.InstanceId -like 'USB\VID_18D1&PID_2D01&MI_00\*' -and
        (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName DEVPKEY_Device_Parent).Data -eq $id
    })
    if ($child.Count -ne 1) {throw 'Expected one AOA interface'}
    $id=$child[0].InstanceId
    $target='winusb.inf'
    $bound=(Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_DriverInfPath).Data
    if ($bound -eq $target) {
        if ($Inspect) { $child[0]; return }
        # Generic WinUSB has no application-specific discovery GUID.
        $key="HKLM:\SYSTEM\CurrentControlSet\Enum\$id\Device Parameters"
        if ((Get-Item $key).GetValueNames() -contains 'DeviceInterfaceGUIDs') {throw 'Existing interface registration'}
        New-ItemProperty -LiteralPath $key -Name DeviceInterfaceGUIDs -PropertyType MultiString -Value @('{C851B45E-EEF3-47FD-A237-96712AA19A90}') | Out-Null
        & "$env:windir\System32\pnputil.exe" /restart-device $id
        exit $LASTEXITCODE
    }
    if ($child[0].ConfigManagerErrorCode -ne 28) {throw 'Unexpected accessory driver'}
} elseif ($current -ne $source) {throw "Unexpected binding: $current"}
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public class CompositeSelection {
 [StructLayout(LayoutKind.Sequential)] struct Device { public int size; public Guid cls; public uint dev; public IntPtr reserved; }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Driver {
  public int size,type; public IntPtr reserved;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string description;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string manufacturer;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string provider;
  public long date,version;
 }
 [DllImport("setupapi.dll",SetLastError=true)] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr g,IntPtr window);
 [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool SetupDiOpenDeviceInfo(IntPtr set,string id,IntPtr window,uint flags,ref Device d);
 [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiBuildDriverInfoList(IntPtr set,ref Device d,int kind);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Params {
  public int size,flags,extended;
  public IntPtr parent,handler,context,queue,reserved;
  public int unused;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string path;
 }
 [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiBuildDriverInfoList(IntPtr set,IntPtr d,int kind);
 [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool SetupDiGetDeviceInstallParams(IntPtr set,IntPtr d,ref Params p);
 [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool SetupDiSetDeviceInstallParams(IntPtr set,IntPtr d,ref Params p);
 [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool SetupDiEnumDriverInfo(IntPtr set,ref Device d,int kind,int i,ref Driver driver);
 [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool SetupDiGetDriverInfoDetail(IntPtr set,ref Device d,ref Driver driver,IntPtr buffer,int bytes,out int needed);
 [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
 [DllImport("newdev.dll",SetLastError=true)] static extern bool DiInstallDevice(IntPtr window,IntPtr set,ref Device d,ref Driver driver,uint flags,out bool reboot);
 static void Check(bool ok) { if(!ok) throw new Win32Exception(Marshal.GetLastWin32Error()); }
 public static void Select(string id,string target,bool inspect) {
  IntPtr set=SetupDiCreateDeviceInfoList(IntPtr.Zero,IntPtr.Zero); Check(set!=new IntPtr(-1));
  IntPtr detail=Marshal.AllocHGlobal(65536);
  try {
   Device d=new Device{size=Marshal.SizeOf(typeof(Device))};
   int kind=2;
   if(target=="winusb.inf") {
    Params p=new Params{size=Marshal.SizeOf(typeof(Params))};
    Check(SetupDiGetDeviceInstallParams(set,IntPtr.Zero,ref p));
    p.flags|=0x10000; // DI_ENUMSINGLEINF
    p.extended|=0x800; // DI_FLAGSEX_ALLOWEXCLUDEDDRVS
    p.path=Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\INF\winusb.inf";
    Check(SetupDiSetDeviceInstallParams(set,IntPtr.Zero,ref p));
    kind=1; // manual model selection, not automatic compatible-ID matching
    Check(SetupDiBuildDriverInfoList(set,IntPtr.Zero,kind));
    Check(SetupDiOpenDeviceInfo(set,id,IntPtr.Zero,2,ref d)); // DIOD_INHERIT_CLASSDRVS
   } else {
    Check(SetupDiOpenDeviceInfo(set,id,IntPtr.Zero,0,ref d));
    Check(SetupDiBuildDriverInfoList(set,ref d,kind));
   }
   for(int i=0;;i++) {
    Driver drv=new Driver{size=Marshal.SizeOf(typeof(Driver))};
    Check(SetupDiEnumDriverInfo(set,ref d,kind,i,ref drv));
    // x64 SP_DRVINFO_DETAIL_DATA_W: fixed header, section[256], InfFileName[MAX_PATH].
    Marshal.WriteInt32(detail,1584); int needed;
    Check(SetupDiGetDriverInfoDetail(set,ref d,ref drv,detail,65536,out needed));
    string inf=Marshal.PtrToStringUni(IntPtr.Add(detail,544));
    Console.WriteLine(inf+" "+drv.provider+" "+drv.description);
    if(!String.Equals(inf,Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\INF\"+target,StringComparison.OrdinalIgnoreCase)) continue;
    if(target=="winusb.inf" && !String.Equals(Marshal.PtrToStringUni(IntPtr.Add(detail,32)),"WINUSB",StringComparison.OrdinalIgnoreCase)) continue;
    if((target=="usb.inf" || target=="winusb.inf") && drv.provider!="Microsoft") throw new Exception("Unexpected provider");
    if(inspect) return;
    bool reboot; Check(DiInstallDevice(IntPtr.Zero,set,ref d,ref drv,0,out reboot));
    Console.WriteLine("Reboot required: "+reboot); return;
   }
  } finally { Marshal.FreeHGlobal(detail); SetupDiDestroyDeviceInfoList(set); }
 }
}
'@
[CompositeSelection]::Select($id,$target,$Inspect.IsPresent)
