using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

partial class Probe {
    // SudoVDA 0.2 control protocol, not a streaming service.
    sealed class MonitorSession : IDisposable {
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle h,uint code,byte[] input,int size,[Out] byte[] output,int capacity,out int count,IntPtr overlapped);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
        delegate bool Visitor(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,Visitor visitor,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,[In,Out] byte[] info);
        public IntPtr CaptureHandle { get; private set; }
        Dictionary<string,Rectangle> Screens(out string primary) {
            var result=new Dictionary<string,Rectangle>(); string main=null;
            bool ok=EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr m,IntPtr dc,IntPtr rect,IntPtr data) {
                byte[] b=new byte[104]; b[0]=104;
                if(!GetMonitorInfo(m,b)) return false;
                string name=Encoding.Unicode.GetString(b,40,64).TrimEnd('\0');
                if(name==display) CaptureHandle=m;
                result[name]=Rectangle.FromLTRB(BitConverter.ToInt32(b,4),BitConverter.ToInt32(b,8),BitConverter.ToInt32(b,12),BitConverter.ToInt32(b,16));
                if(b[36]==1) main=name;
                return true;
            },IntPtr.Zero);
            if(!ok || main==null) throw new IOException("Monitor enumeration failed");
            primary=main; return result;
        }
        SafeFileHandle handle;
        readonly Guid monitorId=new Guid("ea80a721-31d4-4192-8997-b17b22ba6531");
        bool added;
        string primary,display;
        Dictionary<string,Rectangle> original;
        byte[] Control(uint function,byte[] data,int size) {
            byte[] output=new byte[size]; int n;
            Check(DeviceIoControl(handle,0x220000u|(function<<2),data,data.Length,output,size,out n,IntPtr.Zero),"SudoVDA "+function.ToString("X"));
            if(function==0x800) added=true;
            if(n!=size) throw new IOException("Unexpected driver result size: "+n);
            return output;
        }
        public void Open() {
            SetProcessDpiAwarenessContext(new IntPtr(-4)); SetThreadDpiAwarenessContext(new IntPtr(-4)); original=Screens(out primary);
            Say("Primary: "+primary+" "+original[primary]);
            Guid g=new Guid("e5bcc234-1e0c-418a-a0d4-ef8b7501414d"); char[] paths=new char[4096];
            if(CM_Get_Device_Interface_ListW(ref g,null,paths,(uint)paths.Length,0)!=0 || paths[0]==0) throw new IOException("No SudoVDA interface");
            handle=CreateFile(new string(paths).Split('\0')[0],0xc0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
            Check(!handle.IsInvalid,"Open SudoVDA");
            byte[] version=Control(0x8ff,new byte[0],4);
            Say("SudoVDA protocol "+BitConverter.ToString(version));
            if(version[0]!=0 || version[1]!=2) throw new IOException("Unknown display protocol");
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device,int index,[In,Out] byte[] mode);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int ChangeDisplaySettingsEx(string device,byte[] mode,IntPtr hwnd,int flags,IntPtr param);
        void Set720p() {
            // DEVMODEW, dmSize, dmFields, dmPelsWidth and dmPelsHeight.
            byte[] mode=new byte[220]; mode[68]=220;
            if(!EnumDisplaySettings(display,-1,mode)) throw new IOException("Cannot query "+display);
            BitConverter.GetBytes(0x180000).CopyTo(mode,72);
            BitConverter.GetBytes(1280).CopyTo(mode,172);
            BitConverter.GetBytes(720).CopyTo(mode,176);
            int rc=ChangeDisplaySettingsEx(display,mode,IntPtr.Zero,0,IntPtr.Zero);
            if(rc!=0) throw new IOException("720p mode failed: "+rc);
        }
        public void Add() {
            byte[] request=new byte[56];
            BitConverter.GetBytes(1280).CopyTo(request,0); BitConverter.GetBytes(720).CopyTo(request,4);
            BitConverter.GetBytes(60000).CopyTo(request,8); monitorId.ToByteArray().CopyTo(request,12);
            Encoding.ASCII.GetBytes("RP6 Screen").CopyTo(request,28); Encoding.ASCII.GetBytes("RP6USB01").CopyTo(request,42);
            Control(0x800,request,12);
            bool resized=false; for(int i=0;i<50;i++) {
                Thread.Sleep(100); string main; var screens=Screens(out main);
                if(primary!=main) { if(i%10==0) Say("Main now "+main+" "+string.Join(" ",screens)); continue; }
                if(screens.Count!=original.Count+1) continue;
                foreach(string key in screens.Keys) if(!original.ContainsKey(key)) display=key;
                if(display!=null && screens.ContainsKey(display) && screens[display].Size!=new Size(1280,720)) {
                    if(i%10==0) Say(string.Join(" ",screens)); if(!resized) { Set720p(); resized=true; }
                    continue;
                }
                if(display!=null) { Say("Extended: "+display+" "+Bounds()); return; }
            }
            throw new IOException("No independent extended screen");
        }
        public Rectangle Bounds() {
            string main; var screens=Screens(out main);
            if(main!=primary || !screens.ContainsKey(display) || display==main || screens[display].Size!=new Size(1280,720) || screens[main].IntersectsWith(screens[display])) throw new IOException("Display topology changed");
            return screens[display];
        }
        public void Ping() { Control(0x888,new byte[0],0); }
        public void Dispose() {
            try { if(added) { Control(0x801,monitorId.ToByteArray(),0); Say("RP6 display removed"); } }
            finally { if(handle!=null) handle.Dispose(); }
        }
    }
}
