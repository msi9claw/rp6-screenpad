using System;
using System.Diagnostics;
using System.Threading;

partial class Probe {
    const string StopEvent=@"Local\RP6ScreenPadStop";
    static string lastNote;
    // Waiting states repeat every second; log each distinct one once.
    static void Note(string text) { if(text!=lastNote) { lastNote=text; Say(text); } }
    static void Pause(int ms) { for(int i=0;i<ms && !stop;i+=50) Thread.Sleep(50); }
    // True once the RP6 is present in accessory mode. A freshly plugged RP6 shows
    // up with its ADB interface; the adb server holds that interface open, so it
    // is stopped before the accessory request (decision: this PC's ADB is expendable).
    static bool EnterAccessory() {
        const string accessory0=@"USB\VID_18D1&PID_2D01&MI_00\",accessory1=@"USB\VID_18D1&PID_2D00\";
        if(Device(accessory0,accessory1)!=null) return true;
        // 4EE2 = file transfer + ADB (interface 1), 4E11 = ADB only (RP6 USB mode "no data transfer").
        string adb=Device(@"USB\VID_18D1&PID_4EE2&MI_01\",@"USB\VID_18D1&PID_4E11\");
        if(adb==null) return false;
        foreach(var server in Process.GetProcessesByName("adb")) using(server) { try { server.Kill(); server.WaitForExit(2000); } catch(Exception) {} }
        Note("RP6 connected; requesting accessory mode");
        using(var device=new Probe()) { device.Open(adb); device.Start(); }
        for(int i=0;i<40 && !stop;i++) { Thread.Sleep(250); if(Device(accessory0,accessory1)!=null) return true; }
        return false;
    }
    static int RunAuto() {
        Console.CancelKeyPress+=(s,e)=>{e.Cancel=true; stop=true;};
        using(var signal=new EventWaitHandle(false,EventResetMode.ManualReset,StopEvent)) {
            signal.Reset();
            new Thread(()=>{ signal.WaitOne(); stop=true; }) {IsBackground=true}.Start();
            byte[] ack=new byte[16384];
            while(!stop) {
                try {
                    if(!EnterAccessory()) { Note("Waiting for RP6"); Pause(1000); continue; }
                    if(stop) break;
                    using(var monitor=new MonitorSession()) using(var link=new Probe()) {
                        link.Open(Accessory()); link.Configure(1500);
                        link.Poll(ack);
                        if(stop) break;
                        lastNote=null;
                        monitor.Open(); monitor.Add();
                        link.Avc(monitor,0,ack,false);
                    }
                } catch(Exception e) { Note("Session ended: "+e.Message); Pause(1000); }
            }
        }
        Say("Stopped");
        return 0;
    }
    static int StopAuto() {
        EventWaitHandle signal;
        if(!EventWaitHandle.TryOpenExisting(StopEvent,out signal)) { Console.WriteLine("Not running"); return 1; }
        using(signal) signal.Set();
        return 0;
    }
}
