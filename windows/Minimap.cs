using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Shows a chosen region of the primary monitor (e.g. a game minimap), enlarged,
// on the secondary (RP6) display. Independent of the USB sender.
static class Native {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left,top,right,bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MAGTRANSFORM { [MarshalAs(UnmanagedType.ByValArray,SizeConst=9)] public float[] v; }
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("magnification.dll")] public static extern bool MagInitialize();
    [DllImport("magnification.dll")] public static extern bool MagUninitialize();
    [DllImport("magnification.dll")] public static extern bool MagSetWindowSource(IntPtr window,RECT source);
    [DllImport("magnification.dll")] public static extern bool MagSetWindowTransform(IntPtr window,ref MAGTRANSFORM transform);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    public static extern IntPtr CreateWindowEx(int ex,string cls,string name,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
}

// Full-screen snapshot of the primary monitor with a movable, resizable selection box.
sealed class Selector : Form {
    readonly Bitmap snapshot;
    Rectangle box;
    int mode;              // 0 none, 1 move, 2 resize, 3 new
    Point anchor,grab;
    const int Grip=26,Minimum=32;
    Selector(Rectangle? current) {
        Rectangle screen=Screen.PrimaryScreen.Bounds;
        snapshot=new Bitmap(screen.Width,screen.Height);
        using(Graphics g=Graphics.FromImage(snapshot)) g.CopyFromScreen(screen.Location,Point.Empty,screen.Size);
        FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual; Bounds=screen;
        TopMost=true; DoubleBuffered=true; KeyPreview=true; Cursor=Cursors.Cross; Text="RP6 미니맵 영역 선택";
        int side=Math.Min(320,screen.Height/3);
        box=current.HasValue ? new Rectangle(current.Value.X-screen.X,current.Value.Y-screen.Y,current.Value.Width,current.Value.Height)
                             : new Rectangle(screen.Width-side-24,24,side,side);
        box.Intersect(new Rectangle(Point.Empty,screen.Size));
        if(box.Width<Minimum || box.Height<Minimum) box=new Rectangle(screen.Width-side-24,24,side,side);
        var bar=new Panel {Size=new Size(380,72),BackColor=Color.FromArgb(32,32,32),Cursor=Cursors.Default};
        bar.Location=new Point((screen.Width-bar.Width)/2,(screen.Height-bar.Height)/2);
        var font=new Font("Malgun Gothic",14f,FontStyle.Bold,GraphicsUnit.Point);
        var ok=new Button {Text="선택",Font=font,Bounds=new Rectangle(8,8,178,56),BackColor=Color.FromArgb(0,150,136),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        var cancel=new Button {Text="취소",Font=font,Bounds=new Rectangle(194,8,178,56),BackColor=Color.FromArgb(90,90,90),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        ok.Click+=(s,e)=>{DialogResult=DialogResult.OK;};
        cancel.Click+=(s,e)=>{DialogResult=DialogResult.Cancel;};
        bar.Controls.Add(ok); bar.Controls.Add(cancel); Controls.Add(bar);
        KeyDown+=(s,e)=>{ if(e.KeyCode==Keys.Enter) DialogResult=DialogResult.OK; if(e.KeyCode==Keys.Escape) DialogResult=DialogResult.Cancel; };
    }
    Point[] Corners() { return new[]{box.Location,new Point(box.Right,box.Top),new Point(box.Left,box.Bottom),new Point(box.Right,box.Bottom)}; }
    protected override void OnMouseDown(MouseEventArgs e) {
        Point[] corners=Corners();
        for(int i=0;i<4;i++) if(Math.Abs(e.X-corners[i].X)<=Grip && Math.Abs(e.Y-corners[i].Y)<=Grip) { mode=2; anchor=corners[3-i]; return; }
        if(box.Contains(e.Location)) { mode=1; grab=new Point(e.X-box.X,e.Y-box.Y); }
        else { mode=3; anchor=e.Location; }
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        if(mode==0) return;
        int x=Math.Max(0,Math.Min(ClientSize.Width,e.X)),y=Math.Max(0,Math.Min(ClientSize.Height,e.Y));
        if(mode==1) {
            box.X=Math.Max(0,Math.Min(ClientSize.Width-box.Width,e.X-grab.X));
            box.Y=Math.Max(0,Math.Min(ClientSize.Height-box.Height,e.Y-grab.Y));
        } else {
            Rectangle next=Rectangle.FromLTRB(Math.Min(anchor.X,x),Math.Min(anchor.Y,y),Math.Max(anchor.X,x),Math.Max(anchor.Y,y));
            if(next.Width>=Minimum && next.Height>=Minimum) box=next;
        }
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) { mode=0; }
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g=e.Graphics;
        g.DrawImageUnscaled(snapshot,0,0);
        g.SetClip(box,CombineMode.Exclude);
        using(var dim=new SolidBrush(Color.FromArgb(150,0,0,0))) g.FillRectangle(dim,ClientRectangle);
        g.ResetClip();
        using(var pen=new Pen(Color.Cyan,3)) g.DrawRectangle(pen,box);
        foreach(Point corner in Corners()) g.FillRectangle(Brushes.Cyan,corner.X-Grip/2,corner.Y-Grip/2,Grip,Grip);
        using(var font=new Font("Malgun Gothic",12f,FontStyle.Bold,GraphicsUnit.Point)) {
            string hint="상자를 끌어 옮기고, 모서리를 끌어 크기를 조절하세요.  "+box.Width+" x "+box.Height;
            SizeF size=g.MeasureString(hint,font);
            float tx=(ClientSize.Width-size.Width)/2,ty=ClientSize.Height/2+48;
            g.FillRectangle(Brushes.Black,tx-8,ty-4,size.Width+16,size.Height+8);
            g.DrawString(hint,font,Brushes.White,tx,ty);
        }
    }
    protected override void Dispose(bool disposing) { if(disposing) snapshot.Dispose(); base.Dispose(disposing); }
    // The chosen region in screen coordinates, or null when cancelled.
    public static Rectangle? Pick(Rectangle? current) {
        using(var form=new Selector(current)) {
            if(form.ShowDialog()!=DialogResult.OK) return null;
            Rectangle chosen=form.box; chosen.Offset(Screen.PrimaryScreen.Bounds.Location);
            return chosen;
        }
    }
}

sealed class Minimap : Form {
    static readonly string Settings=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"minimap.txt");
    Rectangle region,placed;
    IntPtr magnifier;
    readonly Panel bar;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=15};
    readonly NotifyIcon tray;
    int ticks;
    Minimap(Rectangle area) {
        region=area;
        FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual; BackColor=Color.Black;
        TopMost=true; ShowInTaskbar=false; Text="RP6 미니맵";
        var font=new Font("Malgun Gothic",12f,FontStyle.Bold,GraphicsUnit.Point);
        bar=new Panel {Bounds=new Rectangle(12,12,372,60),BackColor=Color.FromArgb(32,32,32),Visible=false};
        var again=new Button {Text="영역 다시 선택",Font=font,Bounds=new Rectangle(6,6,200,48),BackColor=Color.FromArgb(0,150,136),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        var quit=new Button {Text="종료",Font=font,Bounds=new Rectangle(212,6,154,48),BackColor=Color.FromArgb(183,28,28),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        again.Click+=(s,e)=>Reselect();
        quit.Click+=(s,e)=>Close();
        bar.Controls.Add(again); bar.Controls.Add(quit); Controls.Add(bar);
        var menu=new ContextMenuStrip();
        menu.Items.Add("영역 다시 선택",null,(s,e)=>Reselect());
        menu.Items.Add("종료",null,(s,e)=>Close());
        tray=new NotifyIcon {Icon=SystemIcons.Application,Text="RP6 미니맵",ContextMenuStrip=menu,Visible=true};
        timer.Tick+=(s,e)=>Tick();
    }
    // Layered host is required by the magnifier control; no-activate keeps the game focused.
    protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle|=0x00080000|0x08000000; return p; } }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        Native.SetLayeredWindowAttributes(Handle,0,255,2);
        magnifier=Native.CreateWindowEx(0,"Magnifier","",0x40000000|0x10000000|0x04000000,0,0,16,16,Handle,IntPtr.Zero,Native.GetModuleHandle(null),IntPtr.Zero);
        if(magnifier==IntPtr.Zero) throw new InvalidOperationException("Magnifier control unavailable");
        placed=Rectangle.Empty;
    }
    protected override void SetVisibleCore(bool value) {
        // Stay hidden until the secondary display exists; Place() shows the window.
        base.SetVisibleCore(value && Target().HasValue);
        if(!timer.Enabled) { if(!IsHandleCreated) CreateHandle(); timer.Start(); }
    }
    static Rectangle? Target() {
        foreach(Screen screen in Screen.AllScreens) if(!screen.Primary) return screen.Bounds;
        return null;
    }
    void Place() {
        Rectangle? target=Target();
        if(!target.HasValue) { if(Visible) Hide(); placed=Rectangle.Empty; tray.Text="RP6 미니맵 (보조 화면 대기 중)"; return; }
        if(target.Value!=placed) {
            placed=target.Value; Bounds=placed;
            float scale=Math.Min((float)placed.Width/region.Width,(float)placed.Height/region.Height);
            int w=(int)(region.Width*scale),h=(int)(region.Height*scale);
            Native.SetWindowPos(magnifier,new IntPtr(1),(placed.Width-w)/2,(placed.Height-h)/2,w,h,0x0010);
            var transform=new Native.MAGTRANSFORM {v=new float[]{scale,0,0,0,scale,0,0,0,1}};
            Native.MagSetWindowTransform(magnifier,ref transform);
            tray.Text="RP6 미니맵";
        }
        if(!Visible) Show();
    }
    void Tick() {
        if(ticks++%60==0) Place();
        if(!Visible) return;
        Native.MagSetWindowSource(magnifier,new Native.RECT {left=region.Left,top=region.Top,right=region.Right,bottom=region.Bottom});
        bar.Visible=Bounds.Contains(Cursor.Position);
    }
    void Reselect() {
        timer.Stop(); Hide();
        Rectangle? pick=Selector.Pick(region);
        if(pick.HasValue) { region=pick.Value; Save(region); }
        placed=Rectangle.Empty; ticks=0; timer.Start();
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { timer.Stop(); tray.Visible=false; tray.Dispose(); base.OnFormClosed(e); }
    static void Save(Rectangle r) { File.WriteAllText(Settings,r.X+","+r.Y+","+r.Width+","+r.Height); }
    static Rectangle? Parse(string text) {
        string[] p=text.Trim().Split(','); int x,y,w,h;
        if(p.Length!=4 || !int.TryParse(p[0],out x) || !int.TryParse(p[1],out y) || !int.TryParse(p[2],out w) || !int.TryParse(p[3],out h) || w<8 || h<8) return null;
        return new Rectangle(x,y,w,h);
    }
    [STAThread]
    static int Main(string[] args) {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));   // per-monitor v2: work in real pixels
        Application.EnableVisualStyles();
        bool first;
        using(var single=new Mutex(true,@"Local\RP6Minimap",out first)) {
            if(!first) { MessageBox.Show("RP6 미니맵이 이미 실행 중입니다.","RP6 미니맵"); return 1; }
            Rectangle? region=File.Exists(Settings) ? Parse(File.ReadAllText(Settings)) : null;
            bool choose=!region.HasValue;
            for(int i=0;i<args.Length;i++) {
                if(args[i]=="--select") choose=true;
                else if(args[i]=="--region" && i+1<args.Length && (region=Parse(args[++i])).HasValue) { choose=false; Save(region.Value); }
                else { MessageBox.Show("사용법: RP6Minimap.exe [--select] [--region x,y,너비,높이]","RP6 미니맵"); return 1; }
            }
            if(choose) {
                region=Selector.Pick(region);
                if(!region.HasValue) return 0;
                Save(region.Value);
            }
            if(!Native.MagInitialize()) { MessageBox.Show("Windows 돋보기 기능을 시작하지 못했습니다.","RP6 미니맵"); return 1; }
            try { Application.Run(new Minimap(region.Value)); }
            finally { Native.MagUninitialize(); }
        }
        return 0;
    }
}
