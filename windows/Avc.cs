using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

partial class Probe {
    static string EncoderPath() {
        // A copy shipped next to the program wins over whatever is in PATH.
        string bundled=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
        if(File.Exists(bundled)) return bundled;
        foreach(string entry in Environment.GetEnvironmentVariable("PATH").Split(';')) {
            string dir=entry.Trim('"');
            if(!Path.IsPathRooted(dir)) continue;
            string file=Path.Combine(dir,"ffmpeg.exe");
            if(File.Exists(file)) return file;
        }
        throw new FileNotFoundException("FFmpeg with gfxcapture and Intel QSV is required");
    }
    // Hardware H.264 encoders in preference order: name, FFmpeg arguments.
    // Only QSV has run on real hardware so far; AMF and NVENC arguments are unverified.
    static readonly string[,] Encoders={
        {"QSV","-c:v h264_qsv -preset veryfast -async_depth 1 -bf 0 -g 30 -b:v 10M -maxrate 14M -bufsize 1M -bsf:v h264_metadata=aud=insert"},
        {"AMF","-c:v h264_amf -usage ultralowlatency -quality speed -bf 0 -g 30 -b:v 10M -maxrate 14M -bufsize 1M -bsf:v dump_extra=freq=keyframe,h264_metadata=aud=insert"},
        {"NVENC","-c:v h264_nvenc -preset p1 -tune ull -zerolatency 1 -bf 0 -g 30 -b:v 10M -maxrate 14M -bufsize 1M -bsf:v dump_extra=freq=keyframe,h264_metadata=aud=insert"}};
    static int chosen=-1;
    // First encoder that actually encodes a few 720p frames on this machine.
    static int Encoder() {
        if(chosen>=0) return chosen;
        string ffmpeg=EncoderPath();
        for(int i=0;i<Encoders.GetLength(0);i++) {
            var info=new ProcessStartInfo(ffmpeg,"-nostdin -hide_banner -loglevel error -f lavfi -i testsrc2=size=1280x720:rate=60 -frames:v 5 -pix_fmt nv12 "+Encoders[i,1]+" -f null -") {UseShellExecute=false,CreateNoWindow=true};
            using(var test=Process.Start(info)) {
                if(!test.WaitForExit(15000)) { test.Kill(); continue; }
                if(test.ExitCode==0) { Say("Encoder: "+Encoders[i,0]); return chosen=i; }
            }
        }
        throw new IOException("No working hardware H.264 encoder (QSV, AMF, NVENC)");
    }
    static ProcessStartInfo CaptureInfo(IntPtr handle) {
        if(handle==IntPtr.Zero) throw new IOException("Missing extended display handle");
        // framecrc emits the size before the corresponding Annex B packet. No
        // lookahead to the next frame is needed, even on a static desktop.
        string args="-nostdin -hide_banner -loglevel error -filter_complex \"gfxcapture=hmonitor="+handle.ToInt64()+
            ":capture_cursor=1:max_framerate=120,hwdownload,format=bgra,format=nv12[v]\" -map \"[v]\" "+
            "-fps_mode passthrough "+Encoders[Encoder(),1]+" -f tee \"[f=framecrc:flush_packets=1]pipe:2|[f=h264:flush_packets=1]pipe:1\"";
        return new ProcessStartInfo(EncoderPath(),args) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
    }
    static int PacketSize(string line) {
        string[] fields=line.Split(','); int size;
        if(fields.Length<6 || fields[0].Trim()!="0" || !int.TryParse(fields[4],out size) || size<6 || size>2097152)
            throw new IOException("FFmpeg: "+line);
        return size;
    }
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    [StructLayout(LayoutKind.Sequential)] struct Throttle { public uint Version,ControlMask,StateMask; }
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetProcessInformation(IntPtr process,int kind,ref Throttle info,int size);
    // Video and pad share one USB exchange loop: every video ACK and every idle
    // poll carries the current pad state, so input never waits behind video.
    void Avc(MonitorSession monitor,int seconds,byte[] ack,bool benchmark) {
        IntPtr target=monitor.CaptureHandle;
        using(var pad=benchmark?null:new PadSession())
        using(var encoder=Process.Start(CaptureInfo(target)))
        using(var packet=new MemoryStream(256*1024)) {
            timeBeginPeriod(1);
            // Windows 11 ignores the 1 ms timer request once the console window is
            // hidden or covered, which drops pad polling to the 64 Hz system tick.
            var throttle=new Throttle{Version=1,ControlMask=4,StateMask=0};
            if(!SetProcessInformation(Process.GetCurrentProcess().Handle,4,ref throttle,12)) Say("Timer resolution opt-out failed: "+Marshal.GetLastWin32Error());
            try {
                if(pad!=null) pad.Start();
                byte[] state=new byte[16]; int updates=0,seen=0;
                var clock=Stopwatch.StartNew(); long last=0,bytes=0,heartbeat=0; int frames=0,total=0;
                var stream=encoder.StandardOutput.BaseStream;
                Task<string> pending=null;
                while(!stop && (seconds==0 || clock.Elapsed.TotalSeconds<seconds)) {
                    long now=clock.ElapsedMilliseconds;
                    if(now-heartbeat>=500) {
                        monitor.Bounds(); monitor.Ping();
                        if(target!=monitor.CaptureHandle) throw new IOException("Extended display changed");
                        heartbeat=now;
                    }
                    if(now-last>=1000 && (frames>0 || updates>0)) {
                        double ms=1000.0/Stopwatch.Frequency/Math.Max(frames,1);
                        Say(String.Format("720p "+Encoders[chosen,0]+" {0}: {1:F1} fps, {2:F2} Mbps; write={3:F2} ack={4:F2} ms; pad {5:F0}/s seen={6:X4}",benchmark?"encoded":"acknowledged",1000.0*frames/(now-last),bytes*0.008/(now-last),writeTicks*ms,ackTicks*ms,1000.0*updates/(now-last),seen));
                        last=now; bytes=writeTicks=ackTicks=0; frames=0; updates=0;
                    }
                    if(pending==null) pending=encoder.StandardError.ReadLineAsync();
                    if(!pending.Wait(4)) {
                        if(pad!=null) { Poll(ack); pad.Submit(ack); updates++; if(pad.Read(state)) seen|=BitConverter.ToUInt16(state,4); }
                        if(total==0 && now>8000) throw new IOException("No capture frames");
                        continue;
                    }
                    string line=pending.Result; pending=null;
                    if(line==null) throw new IOException("FFmpeg stopped");
                    if(line.StartsWith("#")) continue;
                    int count=PacketSize(line);
                    packet.SetLength(count); byte[] data=packet.GetBuffer();
                    for(int offset=0;offset<count;) {
                        int read=stream.Read(data,offset,count-offset);
                        if(read==0) throw new EndOfStreamException("Truncated AVC packet");
                        offset+=read;
                    }
                    if(data[0]!=0 || data[1]!=0 || data[2]!=0 || data[3]!=1 || (data[4]&31)!=9) throw new IOException("Invalid AVC boundary");
                    if(pad!=null) { SendImage("AVC1",packet,ack); pad.Submit(ack); updates++; if(pad.Read(state)) seen|=BitConverter.ToUInt16(state,4); }
                    frames++; total++; bytes+=count;
                }
                if(total==0 && !stop) throw new IOException("No frames");
                Say("AVC frames="+total);
            } finally {
                timeEndPeriod(1);
                if(!encoder.HasExited) encoder.Kill();
                encoder.WaitForExit();
            }
        }
    }
}
