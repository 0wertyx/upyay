using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static class Program
{
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [STAThread] static void Main()
    {
        try { SetProcessDPIAware(); } catch { }
        bool first;
        using (var mutex = new System.Threading.Mutex(true, "Local\\VioletIslandDesktop", out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Island());
        }
    }
}
internal sealed class Island : Form
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime { public uint Low, High; public ulong Value { get { return ((ulong)High << 32) | Low; } } }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);

    private readonly Timer timer = new Timer();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly Font main = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font small = new Font("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font tiny = new Font("Segoe UI", 10, FontStyle.Bold, GraphicsUnit.Pixel);
    private static readonly Color White = Color.FromArgb(245,245,245);
    private static readonly Color Muted = Color.FromArgb(156,156,156);
    private static readonly Color Accent = Color.FromArgb(232,232,232);
    private readonly float scale;
    private const int LogicalWidth = 348, MiniHeight = 54, ExpandedHeight = 154;
    private bool expanded, manuallyHidden, edgeHide = true, fullscreenHide = true, fullscreen;
    private double reveal = 1, growth;
    private long lastFrame, lastSample, lastFullscreenCheck, hoverUntil = 1800;
    private ulong prevIdle, prevTotal;
    private double cpu, ramUsed, ramTotal;
    private int battery = -1;
    private bool plugged;
    private IslandMenu popup;
    private System.Drawing.Icon ownedIcon;
    private bool shuttingDown;

    public Island()
    {
        Text = "Island";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.FromArgb(10,10,10);
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        using (Graphics g = CreateGraphics()) scale = Math.Max(0.75f,g.DpiX / 96f);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Island.ico")) {
            if (stream != null) using (var original = new System.Drawing.Icon(stream))
                ownedIcon = (System.Drawing.Icon)original.Clone();
        }
        if(ownedIcon != null) Icon = ownedIcon;
        tray.Icon = ownedIcon ?? SystemIcons.Application;
        tray.Text = "Island";
        tray.Visible = true;
        tray.MouseUp += delegate(object s, MouseEventArgs e) {
            if(e.Button==MouseButtons.Right) ShowMenu(System.Windows.Forms.Cursor.Position);
            else if(e.Button==MouseButtons.Left) {
                manuallyHidden = false;
                hoverUntil = clock.ElapsedMilliseconds + 1800;
                TickFrame();
            }
        };
        MouseUp += delegate(object s, MouseEventArgs e) {
            if(e.Button == MouseButtons.Left) Toggle();
            else if(e.Button == MouseButtons.Right) ShowMenu(System.Windows.Forms.Cursor.Position);
        };
        Cursor = Cursors.Hand;
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e) {
            if(e.KeyCode==Keys.Escape && expanded) Toggle();
        };
        LayoutFrame();
        ReadStats();
        timer.Interval = 16;
        timer.Tick += delegate { TickFrame(); };
        timer.Start();
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    private void Toggle() { expanded = !expanded; hoverUntil = clock.ElapsedMilliseconds + 500; }
    private void ShowMenu(Point anchor)
    {
        if(popup != null) { popup.Close(); return; }
        popup = new IslandMenu(scale, ownedIcon);
        popup.Add(expanded ? "Collapse" : "Expand", false, delegate {
            manuallyHidden = false; hoverUntil = clock.ElapsedMilliseconds + 1200; Toggle();
        });
        popup.Add("Auto-hide at top edge", edgeHide, delegate {
            edgeHide = !edgeHide; manuallyHidden = false;
            hoverUntil = clock.ElapsedMilliseconds + 800;
        });
        popup.Add("Always on top", TopMost, delegate { TopMost = !TopMost; });
        popup.Add("Hide in fullscreen", fullscreenHide, delegate { fullscreenHide = !fullscreenHide; fullscreen = false; });
        popup.Add(manuallyHidden ? "Show island" : "Hide until tray click", false, delegate {
            manuallyHidden = !manuallyHidden;
            if(!manuallyHidden) hoverUntil = clock.ElapsedMilliseconds + 1600;
        });
        popup.Add("Task Manager", false, delegate { try { Process.Start("taskmgr.exe"); } catch { } });
        popup.Add("Exit", false, delegate { Close(); });
        popup.FormClosed += delegate { popup = null; hoverUntil = Math.Max(hoverUntil,clock.ElapsedMilliseconds+350); };
        popup.OpenAt(anchor);
    }
    private static double Approach(double current, double target, double dt, double speed)
    {
        double next = target + (current-target)*Math.Exp(-dt/speed);
        return Math.Abs(target-next)<0.004 ? target : next;
    }
    private void TickFrame()
    {
        if(shuttingDown) return;
        long now = clock.ElapsedMilliseconds;
        double dt = Math.Max(1,Math.Min(100,now-lastFrame));
        lastFrame = now;
        if(now-lastSample>=1000) { ReadStats(); lastSample=now; if(Visible) Invalidate(); }
        if(now-lastFullscreenCheck>=150) { fullscreen=fullscreenHide && IsFullscreen(); lastFullscreenCheck=now; }
        Rectangle screen = Screen.PrimaryScreen.Bounds;
        Point p = System.Windows.Forms.Cursor.Position;
        int half = (int)(LogicalWidth*scale/2);
        int center = screen.Left+screen.Width/2;
        bool overX = Math.Abs(p.X-center)<=half+8;
        bool atEdge = overX && p.Y>=screen.Top && p.Y<=screen.Top+Math.Max(3,(int)(4*scale));
        bool overIsland = reveal>0.05 && overX && p.Y>=screen.Top &&
            p.Y<=screen.Top+(int)((MiniHeight+(ExpandedHeight-MiniHeight)*growth+12)*scale);
        if(atEdge || overIsland || popup!=null) hoverUntil=now+520;
        bool show = !manuallyHidden && !fullscreen && (!edgeHide || now<hoverUntil);
        if(popup!=null && !manuallyHidden) show=true;
        double oldR=reveal, oldG=growth;
        reveal=Approach(reveal,show?1:0,dt,55);
        growth=Approach(growth,expanded?1:0,dt,44);
        bool moving = reveal!=oldR || growth!=oldG;
        if(moving || reveal>0) LayoutFrame();
        if(reveal>0 && !Visible) Show();
        if(reveal==0 && Visible) Hide();
        if(growth!=oldG && Visible) Invalidate();
        // 60 Hz only while moving; an inexpensive edge check when resting.
        int interval = moving ? 16 : (reveal>0 ? 40 : 60);
        if(timer.Interval!=interval) timer.Interval=interval;
    }
    private void LayoutFrame()
    {
        Rectangle screen = Screen.PrimaryScreen.Bounds;
        int w=(int)Math.Round(LogicalWidth*scale);
        int h=(int)Math.Round((MiniHeight+(ExpandedHeight-MiniHeight)*growth)*scale);
        int y=screen.Top+(int)Math.Round((8*scale)*reveal-(h+3)*(1-reveal));
        Rectangle next=new Rectangle(screen.Left+(screen.Width-w)/2,y,w,h);
        bool resized=Width!=w || Height!=h;
        if(Bounds!=next) Bounds=next;
        if(resized || Region==null) {
            using(var path=Round(new RectangleF(0,0,w,h),23*scale)) {
                Region previous=Region; Region=new Region(path); if(previous!=null) previous.Dispose();
            }
        }
    }
    private void ReadStats()
    {
        var mem = new MemoryStatus();
        mem.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
        if (GlobalMemoryStatusEx(ref mem)) {
            ramTotal = mem.TotalPhys / 1073741824.0;
            ramUsed = (mem.TotalPhys - mem.AvailPhys) / 1073741824.0;
        }
        FileTime i,k,u;
        if (GetSystemTimes(out i,out k,out u)) {
            ulong total = k.Value + u.Value;
            if (prevTotal != 0 && total > prevTotal && i.Value >= prevIdle) {
                double delta = total - prevTotal;
                cpu = Math.Max(0, Math.Min(100, 100.0 * (delta - (i.Value - prevIdle)) / delta));
            }
            prevTotal = total; prevIdle = i.Value;
        }
        try {
            PowerStatus p = SystemInformation.PowerStatus;
            battery = p.BatteryChargeStatus == BatteryChargeStatus.Unknown ||
                (p.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 ? -1 :
                Math.Max(0,Math.Min(100,(int)Math.Round(p.BatteryLifePercent*100)));
            plugged = p.PowerLineStatus == PowerLineStatus.Online;
        } catch { battery = -1; }
    }
    private bool IsFullscreen()
    {
        IntPtr foreground=GetForegroundWindow();
        if(foreground==IntPtr.Zero || foreground==Handle || foreground==GetShellWindow() ||
            (popup!=null && foreground==popup.Handle) || IsZoomed(foreground)) return false;
        var className=new StringBuilder(128);
        GetClassName(foreground,className,className.Capacity);
        if(className.ToString()=="WorkerW" || className.ToString()=="Progman" || className.ToString()=="Shell_TrayWnd") return false;
        Rect r; Rectangle b=Screen.PrimaryScreen.Bounds;
        return GetWindowRect(foreground,out r) && r.Left<=b.Left+2 && r.Top<=b.Top+2 &&
            r.Right>=b.Right-2 && r.Bottom>=b.Bottom-2;
    }
    internal static GraphicsPath Round(RectangleF r,float radius)
    {
        float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        var p=new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure(); return p;
    }
    private void TextAt(Graphics g,string s,Font f,Color c,float x,float y) {
        using(var b=new SolidBrush(c)) g.DrawString(s,f,b,x,y);
    }
    private void FillRound(Graphics g,RectangleF r,float radius,Color c) {
        using(var p=Round(r,radius)) using(var b=new SolidBrush(c)) g.FillPath(b,p);
    }
    private void Divider(Graphics g,int x) {
        using(var p=new Pen(Color.FromArgb(48,48,48))) g.DrawLine(p,x,17,x,37);
    }
    private void Meter(Graphics g,string label,string value,double fraction,int x,int y) {
        TextAt(g,label,tiny,Muted,x,y); TextAt(g,value,main,White,x,y+17);
        FillRound(g,new RectangleF(x,y+43,135,5),2.5f,Color.FromArgb(49,49,49));
        float fill=(float)(135*Math.Max(0,Math.Min(1,fraction)));
        if(fill>=5) FillRound(g,new RectangleF(x,y+43,fill,5),2.5f,Accent);
    }
    private void Moon(Graphics g,float x,float y)
    {
        using(var p=new GraphicsPath()) using(var pen=new Pen(Accent,1.7f)) {
            pen.LineJoin=LineJoin.Round;
            p.AddBezier(x+12,y+1,x+4,y+1,x+0,y+7,x+2,y+14);
            p.AddBezier(x+2,y+14,x+4,y+21,x+13,y+24,x+19,y+18);
            p.AddBezier(x+19,y+18,x+21,y+16,x+22,y+14,x+22,y+11);
            p.AddBezier(x+22,y+11,x+16,y+15,x+10,y+11,x+10,y+6);
            p.AddBezier(x+10,y+6,x+10,y+4,x+11,y+2,x+12,y+1);
            p.CloseFigure(); g.DrawPath(pen,p);
        }
    }
    private void MemoryIcon(Graphics g,float x,float y)
    {
        using(var pen=new Pen(Muted,1.2f)) {
            g.DrawRectangle(pen,x,y,15,10);
            g.DrawLine(pen,x+3,y+3,x+3,y+7);
            g.DrawLine(pen,x+7,y+3,x+7,y+7);
            g.DrawLine(pen,x+11,y+3,x+11,y+7);
            for(int n=0;n<4;n++) g.DrawLine(pen,x+2+n*3,y+10,x+2+n*3,y+12);
        }
    }
    private void BatteryIcon(Graphics g,float x,float y)
    {
        using(var pen=new Pen(Muted,1.2f)) {
            using(var p=Round(new RectangleF(x,y,17,10),2)) g.DrawPath(pen,p);
            g.DrawLine(pen,x+19,y+3,x+19,y+7);
            if(battery>=0) {
                float fill=13*battery/100f;
                using(var b=new SolidBrush(plugged?White:Muted)) g.FillRectangle(b,x+2,y+2,fill,6);
            }
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float h=Height/scale;
        using(var p=Round(new RectangleF(.6f,.6f,LogicalWidth-1.2f,h-1.2f),23f))
        using(var b=new LinearGradientBrush(new RectangleF(0,0,LogicalWidth,h),Color.FromArgb(19,19,19),Color.FromArgb(7,7,7),35f))
        using(var pen=new Pen(Color.FromArgb(63,63,63),1)) { g.FillPath(b,p); g.DrawPath(pen,p); }
        Moon(g,15,16);
        Divider(g,49);
        TextAt(g,DateTime.Now.ToString("HH:mm"),main,White,61,10);
        TextAt(g,DateTime.Now.ToString("dd MMM",CultureInfo.InvariantCulture),small,Muted,61,30);
        Divider(g,134);
        MemoryIcon(g,146,20);
        TextAt(g,ramUsed.ToString("0.0",CultureInfo.InvariantCulture)+" GB",main,White,166,16);
        Divider(g,232);
        BatteryIcon(g,244,21);
        TextAt(g,battery<0?"—":battery+"%",main,White,267,16);
        using(var p=new Pen(Accent,1.5f)) {
            p.StartCap=LineCap.Round; p.EndCap=LineCap.Round;
            float dy=(float)(3-6*growth);
            g.DrawLines(p,new PointF[]{new PointF(323,27-dy),new PointF(328,27+dy),new PointF(333,27-dy)});
        }
        if(growth>0.02) {
            using(var clip=Round(new RectangleF(0,0,LogicalWidth,h),23f)) g.SetClip(clip,CombineMode.Intersect);
            using(var p=new Pen(Color.FromArgb(49,49,49))) g.DrawLine(p,18,54,330,54);
            Meter(g,"RAM",ramUsed.ToString("0.0",CultureInfo.InvariantCulture)+" / "+ramTotal.ToString("0.0",CultureInfo.InvariantCulture)+" GB",ramTotal>0?ramUsed/ramTotal:0,21,70);
            Meter(g,"CPU",Math.Round(cpu).ToString()+"%",cpu/100,190,70);
        }
    }
    protected override void Dispose(bool disposing) {
        if(disposing && !shuttingDown) {
            shuttingDown=true;
            timer.Stop(); timer.Dispose();
            if(popup!=null) { popup.Close(); popup=null; }
            tray.Visible=false; tray.Dispose();
            main.Dispose(); small.Dispose(); tiny.Dispose();
            if(ownedIcon!=null) ownedIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
internal sealed class IslandMenu : Form
{
    private readonly float scale;
    private readonly Timer fade = new Timer();
    private readonly Font itemFont = new Font("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
    private int count;
    private bool closing;
    public IslandMenu(float scale,System.Drawing.Icon icon)
    {
        this.scale=scale;
        FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false; TopMost=true; BackColor=Color.FromArgb(15,15,15);
        if(icon!=null) Icon=icon;
        AutoScaleMode=AutoScaleMode.None;
        KeyPreview=true; Opacity=0.12;
        KeyDown+=delegate(object s,KeyEventArgs e){ if(e.KeyCode==Keys.Escape) Close(); };
        Deactivate+=delegate { if(!closing) Close(); };
        fade.Interval=16;
        fade.Tick+=delegate { Opacity=Math.Min(1,Opacity+0.14); if(Opacity>=1) fade.Stop(); };
    }
    private int Px(float n) { return (int)Math.Round(n*scale); }
    public void Add(string label,bool selected,Action action)
    {
        var b=new Button();
        b.Text=(selected?"✓   ":"     ")+label;
        b.Font=itemFont; b.TextAlign=ContentAlignment.MiddleLeft; b.Padding=new Padding(Px(9),0,0,0);
        b.ForeColor=Color.FromArgb(232,232,232); b.BackColor=Color.FromArgb(15,15,15);
        b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderSize=0;
        b.FlatAppearance.MouseOverBackColor=Color.FromArgb(38,38,38);
        b.FlatAppearance.MouseDownBackColor=Color.FromArgb(55,55,55);
        b.UseVisualStyleBackColor=false;
        b.Bounds=new Rectangle(Px(6),Px(6+count*33),Px(218),Px(31));
        b.Click+=delegate { Close(); action(); };
        Controls.Add(b); count++;
    }
    public void OpenAt(Point point)
    {
        Size=new Size(Px(230),Px(12+count*33));
        var work=Screen.FromPoint(point).WorkingArea;
        Location=new Point(Math.Max(work.Left,Math.Min(point.X,work.Right-Width)),
            Math.Max(work.Top,Math.Min(point.Y+Px(7),work.Bottom-Height)));
        using(var p=Island.Round(new RectangleF(0,0,Width,Height),13*scale)) Region=new Region(p);
        Show(); Activate(); fade.Start();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var p=Island.Round(new RectangleF(.5f,.5f,Width-1,Height-1),13*scale))
        using(var pen=new Pen(Color.FromArgb(64,64,64))) e.Graphics.DrawPath(pen,p);
    }
    protected override void OnFormClosing(FormClosingEventArgs e) { closing=true; base.OnFormClosing(e); }
    protected override void Dispose(bool disposing) {
        if(disposing){ fade.Stop(); fade.Dispose(); itemFont.Dispose(); }
        base.Dispose(disposing);
    }
}
