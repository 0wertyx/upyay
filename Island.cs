using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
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

    private readonly Timer timer = new Timer();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly Font main = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font small = new Font("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font tiny = new Font("Segoe UI", 10, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font large = new Font("Segoe UI", 26, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Color white = Color.FromArgb(245, 245, 245);
    private readonly Color muted = Color.FromArgb(156, 156, 156);
    private readonly Color accent = Color.FromArgb(232, 232, 232);
    private readonly Color border = Color.FromArgb(64, 64, 64);
    private readonly float scale;
    private const int LogicalWidth = 424;
    private const int MiniHeight = 56;
    private const int ExpandedHeight = 204;
    private bool expanded, manuallyHidden, autoHide = true;
    private ulong prevIdle, prevTotal;
    private double cpu, ramUsed, ramTotal;
    private int battery = -1;
    private bool plugged;
    private ToolStripMenuItem topItem, hideItem;

    public Island()
    {
        Text = "Violet Island";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.FromArgb(12, 12, 12);
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        menu.Items.Add("Expand / collapse", null, delegate { manuallyHidden = false; Show(); Toggle(); });
        topItem = new ToolStripMenuItem("Always on top");
        topItem.Checked = true;
        topItem.Click += delegate { TopMost = !TopMost; topItem.Checked = TopMost; };
        menu.Items.Add(topItem);
        hideItem = new ToolStripMenuItem("Hide during fullscreen");
        hideItem.Checked = true;
        hideItem.Click += delegate { autoHide = !autoHide; hideItem.Checked = autoHide; UpdateVisibility(); };
        menu.Items.Add(hideItem);
        menu.Items.Add("Show / hide island", null, delegate { manuallyHidden = !manuallyHidden; UpdateVisibility(); });
        menu.Items.Add("Task Manager", null, delegate { try { System.Diagnostics.Process.Start("taskmgr.exe"); } catch { } });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit Violet Island", null, delegate { Close(); });
        ContextMenuStrip = menu;
        tray.Icon = SystemIcons.Application;
        tray.Text = "Violet Island";
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.DoubleClick += delegate { manuallyHidden = !manuallyHidden; UpdateVisibility(); };
        MouseClick += delegate(object s, MouseEventArgs e) { if(e.Button == MouseButtons.Left) Toggle(); };
        Cursor = Cursors.Hand;
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape && expanded) Toggle(); };
        ApplySize();
        ReadStats();
        timer.Interval = 1000;
        timer.Tick += delegate { ReadStats(); UpdateVisibility(); if (Visible) Invalidate(); };
        timer.Start();
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    private void Toggle() { expanded = !expanded; ApplySize(); Invalidate(); }
    private void ApplySize()
    {
        Size = new Size((int)(LogicalWidth * scale), (int)((expanded ? ExpandedHeight : MiniHeight) * scale));
        Rectangle screen = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Top + (int)(10 * scale));
        var path = Round(new RectangleF(0, 0, Width, Height), 24 * scale);
        Region old = Region;
        Region = new Region(path);
        if (old != null) old.Dispose();
        path.Dispose();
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
                (int)Math.Round(p.BatteryLifePercent * 100);
            plugged = p.PowerLineStatus == PowerLineStatus.Online;
        } catch { battery = -1; }
    }
    private void UpdateVisibility()
    {
        bool full = false;
        if (autoHide) {
            IntPtr foreground = GetForegroundWindow();
            Rect r;
            Rectangle b = Screen.PrimaryScreen.Bounds;
            if (foreground != IntPtr.Zero && foreground != Handle &&
                foreground != GetShellWindow() && !IsZoomed(foreground) &&
                GetWindowRect(foreground, out r)) {
                full = r.Left <= b.Left + 2 && r.Top <= b.Top + 2 &&
                    r.Right >= b.Right - 2 && r.Bottom >= b.Bottom - 2;
            }
        }
        bool want = !manuallyHidden && !full;
        if (want && !Visible) Show();
        else if (!want && Visible) Hide();
    }
    private static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right-d, r.Y, d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure(); return p;
    }
    private void TextAt(Graphics g, string s, Font f, Color c, float x, float y) {
        using (var brush = new SolidBrush(c)) g.DrawString(s,f,brush,x,y);
    }
    private void FillRound(Graphics g, RectangleF r, float radius, Color c) {
        using(var p = Round(r,radius)) using(var b = new SolidBrush(c)) g.FillPath(b,p);
    }
    private void Divider(Graphics g, int x) {
        using(var p = new Pen(Color.FromArgb(54, 54, 54))) g.DrawLine(p,x,17,x,39);
    }
    private void Meter(Graphics g, string label, string value, double fraction, int x, int y) {
        TextAt(g,label,tiny,muted,x,y);
        TextAt(g,value,main,white,x,y+19);
        FillRound(g,new RectangleF(x,y+44,172,5),2.5f,Color.FromArgb(49,49,49));
        float fill = (float)(172*Math.Max(0,Math.Min(1,fraction)));
        if(fill>=5) FillRound(g,new RectangleF(x,y+44,fill,5),2.5f,accent);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        int h = expanded ? ExpandedHeight : MiniHeight;
        using(var p = Round(new RectangleF(0.6f,0.6f,LogicalWidth-1.2f,h-1.2f),23f))
        using(var b = new LinearGradientBrush(new RectangleF(0,0,LogicalWidth,h),
            Color.FromArgb(20,20,20),Color.FromArgb(7,7,7),32f))
        using(var pen = new Pen(border,1)) { g.FillPath(b,p); g.DrawPath(pen,p); }
        // A crescent-like original mark; no images or web assets.
        using(var b = new SolidBrush(accent)) {
            g.FillEllipse(b,17,20,16,16);
            using(var cut = new SolidBrush(Color.FromArgb(18,18,18))) g.FillEllipse(cut,24,17,13,13);
        }
        TextAt(g,"DESKTOP",tiny,muted,41,13);
        TextAt(g,"ISLAND",tiny,white,41,28);
        Divider(g,104);
        TextAt(g,DateTime.Now.ToString("HH:mm"),main,white,117,13);
        TextAt(g,DateTime.Now.ToString("ddd, dd MMM",CultureInfo.InvariantCulture),small,muted,116,31);
        Divider(g,205);
        TextAt(g,"RAM",tiny,muted,218,13);
        TextAt(g,ramUsed.ToString("0.0",CultureInfo.InvariantCulture)+" GB",main,white,216,28);
        Divider(g,296);
        TextAt(g,plugged?"AC":"BAT",tiny,muted,309,13);
        TextAt(g,battery<0?"—":battery+"%",main,white,308,28);
        using(var p = new Pen(accent,1.6f)) {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            float yy=expanded?31:25;
            g.DrawLines(p,new PointF[]{new PointF(393,yy),new PointF(398,expanded?26:30),new PointF(403,yy)});
        }
        if(expanded) {
            using(var p = new Pen(Color.FromArgb(48,48,48))) g.DrawLine(p,20,57,404,57);
            TextAt(g,"SYSTEM",tiny,accent,23,68);
            TextAt(g,"Live status",small,muted,307,68);
            Meter(g,"MEMORY",ramUsed.ToString("0.0",CultureInfo.InvariantCulture)+" / "+ramTotal.ToString("0.0",CultureInfo.InvariantCulture)+" GB",ramTotal>0?ramUsed/ramTotal:0,23,91);
            Meter(g,"PROCESSOR",Math.Round(cpu).ToString()+"%",cpu/100,229,91);
            FillRound(g,new RectangleF(22,155,380,31),12,Color.FromArgb(29,29,29));
            TextAt(g,DateTime.Now.ToString("dddd, dd MMMM",CultureInfo.InvariantCulture),small,white,32,164);
            TextAt(g,"Click to collapse",small,muted,280,164);
        }
    }
    protected override void Dispose(bool disposing) {
        if(disposing) {
            timer.Stop(); timer.Dispose(); tray.Visible=false; tray.Dispose();
            menu.Dispose(); main.Dispose(); small.Dispose(); tiny.Dispose(); large.Dispose();
        }
        base.Dispose(disposing);
    }
}
