using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

partial class Probe {
    [DllImport("xinput1_4.dll")]
    static extern uint XInputGetState(uint slot,[Out] byte[] state);
    static volatile bool stop;
    static string Accessory() {
        string found=Device(@"USB\VID_18D1&PID_2D01&MI_00\",@"USB\VID_18D1&PID_2D00\");
        if(found==null) throw new IOException("No AOA WinUSB interface");
        return found;
    }
    // The single present WinUSB device whose instance ID starts with one of the prefixes, or null.
    static string Device(params string[] prefixes) {
        string found=null;
        using(var query=new ManagementObjectSearcher("SELECT DeviceID FROM Win32_PnPEntity WHERE Present=True AND Service='WINUSB'"))
        foreach(ManagementObject dev in query.Get()) {
            string id=(string)dev["DeviceID"];
            if(!Array.Exists(prefixes,p=>id.StartsWith(p,StringComparison.OrdinalIgnoreCase))) continue;
            if(found!=null) throw new IOException("Multiple matching USB devices");
            found=id;
        }
        return found;
    }
    static void Submit(IXbox360Controller pad,byte[] b) {
        pad.SetButtonsFull(BitConverter.ToUInt16(b,25));
        pad.SetSliderValue(Xbox360Slider.LeftTrigger,b[27]);
        pad.SetSliderValue(Xbox360Slider.RightTrigger,b[28]);
        pad.SetAxisValue(Xbox360Axis.LeftThumbX,BitConverter.ToInt16(b,29));
        pad.SetAxisValue(Xbox360Axis.LeftThumbY,BitConverter.ToInt16(b,31));
        pad.SetAxisValue(Xbox360Axis.RightThumbX,BitConverter.ToInt16(b,33));
        pad.SetAxisValue(Xbox360Axis.RightThumbY,BitConverter.ToInt16(b,35));
        pad.SubmitReport();
    }
    void Poll(byte[] reply) {
        string nonce=Guid.NewGuid().ToString("N");
        uint count=Exchange(Encoding.ASCII.GetBytes("POLL:"+nonce),reply);
        if(count==37) reply[37]=0;
        if((count!=37 && count!=42) || Encoding.ASCII.GetString(reply,0,25)!="PAD1:"+nonce.Substring(0,20))
            throw new IOException("Invalid or stale pad frame");
    }
    // One virtual Xbox 360 pad. Dispose always returns it to neutral before unplugging.
    sealed class PadSession : IDisposable {
        readonly ViGEmClient client=new ViGEmClient();
        IXbox360Controller pad;
        bool connected;
        public uint Slot=4;
        public void Start() {
            byte[] state=new byte[16];
            pad=client.CreateXbox360Controller();
            pad.AutoSubmitReport=false;
            pad.Connect(); connected=true;
            pad.ResetReport(); pad.SubmitReport();
            var startup=Stopwatch.StartNew();
            while(startup.ElapsedMilliseconds<3000) {
                try { Slot=(uint)pad.UserIndex; }
                catch(Nefarius.ViGEm.Client.Targets.Xbox360.Exceptions.Xbox360UserIndexNotReportedException) {}
                if(Slot<4 && XInputGetState(Slot,state)==0) break;
                Thread.Sleep(25);
            }
            if(Slot>3) throw new IOException("Invalid XInput slot");
            // ViGEm can discard an initial all-zero report while XInput still
            // exposes startup offsets. Force a one-unit transition inside the dead zone.
            if(BitConverter.ToInt64(state,8)!=0) {
                pad.SetAxisValue(Xbox360Axis.LeftThumbX,1);
                pad.SubmitReport();
                pad.ResetReport();
                pad.SubmitReport();
            }
            Say("RP6 XInput slot="+Slot+"; Ctrl+C to stop");
        }
        public void Submit(byte[] frame) { Probe.Submit(pad,frame); }
        public bool Read(byte[] state) { return XInputGetState(Slot,state)==0; }
        public void Dispose() {
            try {
                if(!connected) return;
                try {
                    pad.ResetReport(); pad.SubmitReport();
                    Thread.Sleep(25);
                    byte[] neutral=new byte[16];
                    if(Slot<4 && Read(neutral) && BitConverter.ToInt64(neutral,4)==0 && BitConverter.ToInt32(neutral,12)==0) Say("XInput neutral verified");
                    else Say("WARNING: neutral not confirmed");
                } finally { pad.Disconnect(); }
            } finally { client.Dispose(); }
        }
    }
    static int RunPad(string[] args) {
        int seconds=0;
        if(args.Length>2 || (args.Length==2 && (!int.TryParse(args[1],out seconds)||seconds<1))) throw new ArgumentException("--pad [seconds]");
        Console.CancelKeyPress+=(s,e)=>{e.Cancel=true; stop=true;};
        using(var usb=new Probe()) {
            usb.Open(Accessory()); usb.Configure(150);
            byte[] frame=new byte[16384],state=new byte[16];
            usb.Poll(frame);
            using(var pad=new PadSession()) {
                pad.Start();
                {
                    var clock=Stopwatch.StartNew(); long next=0; int frames=0,matched=0;
                    int buttons=0,left=0,right=0; bool ltPartial=false,rtPartial=false;
                    int[] low=new int[4],high=new int[4];
                    while(!stop && (seconds==0 || clock.Elapsed.TotalSeconds<seconds)) {
                        usb.Poll(frame); pad.Submit(frame); frames++;
                        Thread.Sleep(4);
                        if(!pad.Read(state)) throw new IOException("XInput disconnected");
                        if(frames==1) Say("USB="+BitConverter.ToString(frame,25,12)+" XInput="+BitConverter.ToString(state,4,12));
                        bool same=true;
                        for(int i=0;i<12;i++) if(state[4+i]!=frame[25+i]) same=false;
                        if(same) matched++;
                        buttons|=BitConverter.ToUInt16(state,4);
                        left=Math.Max(left,(int)state[6]); right=Math.Max(right,(int)state[7]);
                        ltPartial|=state[6]>0 && state[6]<255; rtPartial|=state[7]>0 && state[7]<255;
                        for(int i=0;i<4;i++) {
                            int value=BitConverter.ToInt16(state,8+i*2);
                            low[i]=Math.Min(low[i],value); high[i]=Math.Max(high[i],value);
                        }
                        if(clock.ElapsedMilliseconds>=next) {
                            Say(String.Format("XInput {0}/{1} matches; seen={2:X4} LT/RT max={3}/{4} partial={5}/{6} min={7} max={8}",matched,frames,buttons,left,right,ltPartial,rtPartial,String.Join(",",low),String.Join(",",high)));
                            next=clock.ElapsedMilliseconds+1000;
                        }
                    }
                    if(matched==0) throw new IOException("No matching XInput readback");
                    Say("Frames="+frames+" matching="+matched);
                }
            }
        }
        return 0;
    }
}
