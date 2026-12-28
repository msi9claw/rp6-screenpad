using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

partial class Probe : IDisposable {
    [StructLayout(LayoutKind.Sequential, Pack=1)]
    struct Setup { public byte type, request; public ushort value, index, length; }
    [StructLayout(LayoutKind.Sequential)]
    struct Pipe { public int type; public byte id; public ushort packet; public byte interval; }
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string id, [Out] char[] list, uint length, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_Initialize(SafeFileHandle file,out IntPtr usb);
    [DllImport("winusb.dll")] static extern bool WinUsb_Free(IntPtr usb);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_ControlTransfer(IntPtr usb,Setup setup,[In,Out] byte[] data,uint size,out uint count,IntPtr asyncPtr);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_QueryInterfaceSettings(IntPtr usb,byte alt,[Out] byte[] descriptor);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_QueryPipe(IntPtr usb,byte alt,byte index,out Pipe pipe);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_SetPipePolicy(IntPtr usb,byte pipe,uint policy,uint size,ref uint value);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_WritePipe(IntPtr usb,byte pipe,byte[] data,uint size,out uint count,IntPtr asyncPtr);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_ReadPipe(IntPtr usb,byte pipe,[Out] byte[] data,uint size,out uint count,IntPtr asyncPtr);
    SafeFileHandle file;
    IntPtr usb;
    static StreamWriter log;
    static void Say(string text) { Console.WriteLine(text); if(log!=null) log.WriteLine(DateTimeOffset.Now.ToString("o")+" "+text); }
    static void Check(bool ok,string step) { if(!ok) throw new Win32Exception(Marshal.GetLastWin32Error(),step+" Win32="+Marshal.GetLastWin32Error()); }
    public void Dispose() { if(usb!=IntPtr.Zero) WinUsb_Free(usb); if(file!=null) file.Dispose(); }
    void Open(string id) {
        string key=@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\"+id+@"\Device Parameters";
        var guids=new List<string>();
        foreach(string name in new[]{"DeviceInterfaceGUIDs","DeviceInterfaceGUID"}) {
            object v=Registry.GetValue(key,name,null);
            if(v is string[]) guids.AddRange((string[])v);
            if(v is string) guids.Add((string)v);
        }
        guids.Add("A5DCBF10-6530-11D2-901F-00C04FB951ED");
        foreach(string s in guids) {
            Guid g; if(!Guid.TryParse(s,out g)) continue;
            char[] paths=new char[8192];
            if(CM_Get_Device_Interface_ListW(ref g,id,paths,(uint)paths.Length,0)!=0) continue;
            foreach(string path in new string(paths).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries)) {
                file=CreateFile(path,0xc0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
                if(!file.IsInvalid && WinUsb_Initialize(file,out usb)) { Say("OPEN OK"); return; }
                Say("OPEN Win32="+Marshal.GetLastWin32Error()); file.Dispose(); usb=IntPtr.Zero;
            }
        }
        throw new IOException("OPEN: no usable WinUSB interface path");
    }
    void Control(byte request,ushort index,byte[] data) {
        Setup setup=new Setup { type=(byte)(request==51?0xc0:0x40),request=request,index=index,length=(ushort)data.Length };
        uint n; string step="CONTROL "+request+":"+index;
        Check(WinUsb_ControlTransfer(usb,setup,data,setup.length,out n,IntPtr.Zero),step);
        if(n!=data.Length) throw new IOException(step+" short transfer: "+n);
        Say(step+" OK");
    }
    static byte[] Identity(int index) { return Encoding.UTF8.GetBytes(new[]{"RP6Lab","ScreenPadProbe","USB diagnostic","1"}[index]+"\0"); }
    void Start() {
        byte[] version=new byte[2]; Control(51,0,version);
        int v=BitConverter.ToUInt16(version,0); Say("AOA version="+v);
        if(v==0) throw new IOException("AOA version zero");
        for(ushort i=0;i<4;i++) Control(52,i,Identity(i));
        Control(53,0,new byte[0]);
        Say("Check Android permission, then run again and select the new 18D1:2D00/2D01 accessory.");
    }
    static bool Valid(string token,byte[] reply,uint n) { return n==37 && Encoding.ASCII.GetString(reply,0,37)=="PONG:"+token; }
    byte input,output;
    void Configure(uint timeout) {
        byte[] d=new byte[9]; Check(WinUsb_QueryInterfaceSettings(usb,0,d),"DESCRIPTOR");
        if(d[2]!=0 || d[5]!=255 || d[6]!=255 || d[7]!=0) throw new IOException("Not AOA interface 0 FF/FF/00");
        for(byte i=0;i<d[4];i++) {
            Pipe p; Check(WinUsb_QueryPipe(usb,0,i,out p),"PIPE");
            if(p.type!=2) continue;
            if(p.id>=128) input=p.id; else output=p.id;
        }
        if(input==0 || output==0) throw new IOException("Missing bulk pair");
        foreach(byte pipe in new[]{input,output}) Check(WinUsb_SetPipePolicy(usb,pipe,3,4,ref timeout),"TIMEOUT");
    }
    uint Exchange(byte[] ping,byte[] reply) {
        uint n;
        Check(WinUsb_WritePipe(usb,output,ping,(uint)ping.Length,out n,IntPtr.Zero),"OUT");
        if(n!=ping.Length) throw new IOException("Short OUT");
        Check(WinUsb_ReadPipe(usb,input,reply,(uint)reply.Length,out n,IntPtr.Zero),"IN");
        return n;
    }
    void Echo() {
        Configure(10000);
        string token=Guid.NewGuid().ToString("N"); byte[] ping=Encoding.ASCII.GetBytes("PING:"+token),reply=new byte[16384];
        uint n=Exchange(ping,reply);
        Say("OUT PING:"+token);
        if(!Valid(token,reply,n)) throw new IOException("Invalid PONG, bytes="+n);
        Say("USB ROUNDTRIP PASS PONG:"+token);
    }
    static int Run(string[] args) {
#if PAD
        if(args.Length>0 && args[0]=="--pad") return RunPad(args);
        if(args.Length>0 && args[0]=="--screen") return RunScreen(args);
#endif
        if(args.Length==1 && args[0]=="--selftest") {
            string t=Guid.NewGuid().ToString("N"); byte[] b=Encoding.ASCII.GetBytes("PONG:"+t);
            if(!Valid(t,b,37)||Valid(t,b,36)||Valid(t,b,38)||Valid("bad",b,37)||Encoding.UTF8.GetString(Identity(1))!="ScreenPadProbe\0"||Marshal.SizeOf(typeof(Setup))!=8||Marshal.SizeOf(typeof(Pipe))!=12) throw new Exception("protocol/layout");
            Say("SELFTEST PASS (no USB)"); return 0;
        }
        var ids=new List<string>(); var services=new List<string>();
        using(var query=new ManagementObjectSearcher("SELECT * FROM Win32_PnPEntity WHERE Present=True"))
        foreach(ManagementObject dev in query.Get()) {
            string id=(string)dev["DeviceID"];
            if(id==null || !id.StartsWith(@"USB\VID_")) continue;
            ids.Add(id); services.Add((string)dev["Service"]);
            Say(ids.Count+" "+id.Split('\\')[1]+" "+dev["Name"]+" service="+dev["Service"]+" problem="+dev["ConfigManagerErrorCode"]);
        }
        Say("USB VID entries: "+ids.Count);
        if(args.Length==1 && args[0]=="--list" || ids.Count==0) return 0;
        Console.Write("Select ONLY confirmed RP6 device number (Enter exits): ");
        int number; string answer=Console.ReadLine(); if(String.IsNullOrEmpty(answer)) return 0;
        if(!int.TryParse(answer,out number)||number<1||number>ids.Count) throw new Exception("Invalid number");
        string selected=ids[number-1]; string hw=selected.Split('\\')[1]; Say("Selected "+hw);
        if(!String.Equals(services[number-1],"WinUSB",StringComparison.OrdinalIgnoreCase)) throw new IOException("BINDING: not WinUSB; no USB request sent");
        bool aoa=Regex.IsMatch(hw,"^VID_18D1&PID_2D0[01](&|$)");
        if(aoa && hw.Contains("&MI_") && !hw.EndsWith("&MI_00")) throw new IOException("Not accessory interface");
        if(!aoa) { Console.Write("Type RP6 to request AOA mode on "+hw+": "); if(Console.ReadLine()!="RP6") return 1; }
        using(var probe=new Probe()) { probe.Open(selected); if(aoa) probe.Echo(); else probe.Start(); }
        return 0;
    }
    static int Main(string[] args) {
#if PAD
        // Own the sender before opening its log or resetting its stop event.
        if(args.Length==2 && args[0]=="--screen" && args[1]=="auto") {
            bool created;
            using(var instance=new System.Threading.Mutex(true,@"Local\RP6ScreenPadSender",out created)) {
                if(!created) { Console.Error.WriteLine("RP6 sender already running"); return 1; }
                try { return MainCore(args); }
                finally { instance.ReleaseMutex(); }
            }
        }
#endif
        return MainCore(args);
    }
    static int MainCore(string[] args) {
#if PAD
        // The running instance owns screen.log, so stop must not open it.
        if(args.Length==2 && args[0]=="--screen" && args[1]=="stop") return StopAuto();
        if(args.Length==1 && args[0]=="--encoder") { try { Encoder(); return 0; } catch(Exception e) { Console.WriteLine(e.Message); return 1; } }
#endif
        try {
            string name=args.Length>0 && args[0]=="--screen" ? "screen.log" : "probe.log";
            using(log=new StreamWriter(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name),true)) {
                log.AutoFlush=true;
                try { return Run(args); } catch(Exception e) { Say("STOP: "+e.Message); return 1; }
            }
        } catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        finally { if(args.Length==0) { Console.WriteLine("Enter to close"); Console.ReadLine(); } }
    }
}
