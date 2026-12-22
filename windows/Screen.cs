using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;

partial class Probe {
    readonly byte[] chunk=new byte[16383];
    long writeTicks,ackTicks;
    void SendImage(string type,MemoryStream image,byte[] reply) {
        long start=Stopwatch.GetTimestamp();
        string nonce=Guid.NewGuid().ToString("N").Substring(0,24);
        byte[] header=Encoding.ASCII.GetBytes(type+":"+image.Length.ToString("x8")+nonce);
        uint n;
        Check(WinUsb_WritePipe(usb,output,header,37,out n,IntPtr.Zero),"Video header");
        if(n!=37) throw new IOException("Short header");
        image.Position=0;
        while(image.Position<image.Length) {
            int length=(int)Math.Min(image.Length-image.Position,chunk.Length);
            // AOA's larger pending read needs a short USB packet. Split exact
            // multiples of 64 (also covers 512/1024) without adding payload.
            if(length%64==0) length--;
            if(image.Read(chunk,0,length)!=length) throw new EndOfStreamException();
            Check(WinUsb_WritePipe(usb,output,chunk,(uint)length,out n,IntPtr.Zero),"Video data");
            if(n!=length) throw new IOException("Short video write");
        }
        long sent=Stopwatch.GetTimestamp();
        Check(WinUsb_ReadPipe(usb,input,reply,(uint)reply.Length,out n,IntPtr.Zero),"Video ACK bytes="+image.Length);
        writeTicks+=sent-start; ackTicks+=Stopwatch.GetTimestamp()-sent;
        if(n==37) reply[37]=0;
        if((n!=37 && n!=42) || Encoding.ASCII.GetString(reply,0,25)!="PAD1:"+nonce.Substring(0,20)) throw new IOException("Invalid frame acknowledgement");
    }
    void Times(int frames,long capture,long encode) {
        double ms=1000.0/Stopwatch.Frequency/frames;
        Say(String.Format("ms/frame: capture={0:F2} encode={1:F2} write={2:F2} ack={3:F2}",capture*ms,encode*ms,writeTicks*ms,ackTicks*ms));
        writeTicks=ackTicks=0;
    }
    static int RunScreen(string[] args) {
        if(args.Length==2 && args[1]=="auto") return RunAuto();
        int seconds=0;
        bool benchmark=args.Length>1 && args[1]=="encoder";
        bool avc=benchmark || (args.Length>1 && args[1]=="avc");
        int durationIndex=avc?2:1;
        if(args.Length>durationIndex+1 || (args.Length>durationIndex && (avc || (args[1]!="inspect" && args[1]!="monitor")) && (!int.TryParse(args[durationIndex],out seconds)||seconds<1))) throw new ArgumentException("--screen [avc|encoder] [seconds]");
        Console.CancelKeyPress+=(s,e)=>{e.Cancel=true; stop=true;};
        using(var monitor=new MonitorSession()) using(var link=new Probe()) {
            monitor.Open();
            if(args.Length==2 && args[1]=="inspect") return 0;
            if(args.Length==2 && args[1]=="monitor") {monitor.Add(); monitor.Ping(); return 0;}
            byte[] ack=new byte[16384];
            if(!benchmark) {
                link.Open(Accessory()); link.Configure(1500);
                link.Poll(ack);
            }
            monitor.Add();
            if(avc) { link.Avc(monitor,seconds,ack,benchmark); return 0; }
            using(var bitmap=new Bitmap(1280,720,PixelFormat.Format24bppRgb))
            using(var graphics=Graphics.FromImage(bitmap))
            using(var image=new MemoryStream(256*1024)) {
                var time=Stopwatch.StartNew(); long last=0,bytes=0,capture=0,encode=0; int frames=0;
                while(!stop && (seconds==0 || time.Elapsed.TotalSeconds<seconds)) {
                    long begin=time.ElapsedTicks;
                    var bounds=monitor.Bounds();
                    graphics.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);
                    long captured=time.ElapsedTicks;
                    image.SetLength(0); bitmap.Save(image,ImageFormat.Jpeg);
                    capture+=captured-begin; encode+=time.ElapsedTicks-captured;
                    link.SendImage("JPG1",image,ack); frames++; bytes+=image.Length;
                    long now=time.ElapsedMilliseconds;
                    if(now-last>=1000) {
                        monitor.Ping();
                        Say(String.Format("720p JPEG: {0} acknowledged, {1:F1} fps, {2:F2} Mbps",frames,1000.0*frames/(now-last),bytes*0.008/(now-last)));
                        link.Times(frames,capture,encode); capture=encode=0;
                        last=now; frames=0; bytes=0;
                    }
                }
            }
        }
        return 0;
    }
}
