using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal sealed class DesktopDock : Form
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] private struct ShellFileInfo {
        public IntPtr Icon; public int Index; public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=80)] public string TypeName;
    }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,UIntPtr wParam,IntPtr lParam,uint flags,uint timeout,out UIntPtr result);
    [DllImport("user32.dll", EntryPoint="GetClassLongPtrW")] private static extern UIntPtr GetClassLong64(IntPtr hwnd,int index);
    [DllImport("user32.dll", EntryPoint="GetClassLongW")] private static extern uint GetClassLong32(IntPtr hwnd,int index);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int bytes);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr SHGetFileInfo(string path,uint attributes,out ShellFileInfo info,uint size,uint flags);

    private sealed class Slot {
        public string Key, Name, Launch;
        public Icon Picture;
        public readonly List<IntPtr> Windows=new List<IntPtr>();
        public bool IsStart, Pinned;
    }
    private readonly List<Slot> pins=new List<Slot>();
    private readonly List<Slot> slots=new List<Slot>();
    private readonly List<string> runningOrder=new List<string>();
    private readonly Dictionary<string,Icon> iconCache=new Dictionary<string,Icon>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,double> hover=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
    private readonly Timer timer=new Timer();
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly ToolTip tips=new ToolTip();
    private readonly float scale;
    private readonly Icon appIcon;
    private readonly uint ownPid;
    private readonly Action exitApplication;
    private IslandMenu popup;
    private string hovered="", lastSignature="";
    private IntPtr activeWindow;
    private IntPtr lastAppWindow;
    private long lastRefresh, lastFrame;
    private bool disposed, hideFullscreen=true;
    public bool DockEnabled { get; private set; }
    private const int PaddingX=8, SlotWidth=47, DockHeight=58;

    public DesktopDock(float dpiScale,Icon icon,Action onExit)
    {
        scale=dpiScale; appIcon=icon; exitApplication=onExit;
        using(var p=Process.GetCurrentProcess()) ownPid=(uint)p.Id;
        Text="Island Dock"; FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual; ShowInTaskbar=false; TopMost=true;
        AutoScaleMode=AutoScaleMode.None; BackColor=Color.FromArgb(10,10,10);
        DoubleBuffered=true; if(icon!=null) Icon=icon;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        Cursor=Cursors.Hand;
        tips.InitialDelay=400; tips.ReshowDelay=150; tips.AutoPopDelay=5000;
        MouseMove+=delegate(object sender,MouseEventArgs e) { SetHover(Hit(e.Location)); };
        MouseLeave+=delegate { SetHover(null); };
        // Capture the last app before this dock receives activation.
        MouseDown+=delegate { IntPtr f=GetForegroundWindow(); if(f!=Handle&&!OwnWindow(f)) lastAppWindow=f; };
        MouseUp+=delegate(object sender,MouseEventArgs e) {
            Slot slot=Hit(e.Location);
            if(e.Button==MouseButtons.Left && slot!=null) ActivateSlot(slot);
            else if(e.Button==MouseButtons.Right) OpenMenu(slot,System.Windows.Forms.Cursor.Position);
        };
        LoadPins();
        timer.Interval=850; timer.Tick+=delegate { TickFrame(); };
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    // A dock should not steal keyboard focus from the app being used.
    protected override CreateParams CreateParams {
        get { CreateParams p=base.CreateParams; p.ExStyle|=0x08000000|0x80; return p; }
    }
    private bool OwnWindow(IntPtr hwnd) {
        if(hwnd==IntPtr.Zero) return false;
        uint pid; GetWindowThreadProcessId(hwnd,out pid); return pid==ownPid;
    }
    private int Px(float v) { return (int)Math.Round(v*scale); }
    private static string WindowText(IntPtr hwnd) {
        var text=new StringBuilder(512); GetWindowText(hwnd,text,text.Capacity); return text.ToString();
    }
    private static string ClassName(IntPtr hwnd) {
        var text=new StringBuilder(128); GetClassName(hwnd,text,text.Capacity); return text.ToString();
    }
    public void SetEnabled(bool enabled)
    {
        if(disposed) return;
        DockEnabled=enabled;
        if(!enabled) { timer.Stop(); Hide(); return; }
        RefreshWindows(); lastRefresh=clock.ElapsedMilliseconds; lastFrame=lastRefresh;
        PositionDock(); if(!IsFullscreen()) Show();
        timer.Interval=850; timer.Start(); Invalidate();
    }
    private Icon ShellIcon(string path)
    {
        try {
            ShellFileInfo info;
            IntPtr result=SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(ShellFileInfo)),0x100);
            if(result!=IntPtr.Zero && info.Icon!=IntPtr.Zero) {
                try { return (Icon)System.Drawing.Icon.FromHandle(info.Icon).Clone(); }
                finally { DestroyIcon(info.Icon); }
            }
        } catch { }
        return null;
    }
    private static string ShortcutTarget(object shell,string file)
    {
        object link=null;
        try {
            if(shell==null) return "";
            link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
            object value=link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null);
            return value as string ?? "";
        } catch { return ""; }
        finally { if(link!=null && Marshal.IsComObject(link)) Marshal.FinalReleaseComObject(link); }
    }
    private void LoadPins()
    {
        // Read existing shortcut files only. Nothing in Explorer is modified.
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        object shell=null;
        try {
            Type type=Type.GetTypeFromProgID("WScript.Shell");
            if(type!=null) shell=Activator.CreateInstance(type);
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if(Directory.Exists(folder)) {
                foreach(string path in Directory.GetFiles(folder,"*.lnk")) {
                    if(pins.Count>=22) break;
                    string target=ShortcutTarget(shell,path);
                    string name=Path.GetFileNameWithoutExtension(path);
                    string key=string.IsNullOrEmpty(target)?name:Path.GetFileNameWithoutExtension(target);
                    if(string.IsNullOrEmpty(key) || !seen.Add(key)) continue;
                    Icon picture=ShellIcon(path);
                    if(picture==null && !string.IsNullOrEmpty(target)) picture=ShellIcon(target);
                    pins.Add(new Slot { Key=key,Name=name,Launch=path,Picture=picture,Pinned=true });
                }
            }
        } catch { }
        finally { if(shell!=null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); }
        if(pins.Count==0) {
            AddFallbackPin("explorer","File Explorer",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"));
            AddFallbackPin("WindowsTerminal","Terminal","wt.exe");
            AddFallbackPin("SystemSettings","Settings","ms-settings:");
        }
    }
    private void AddFallbackPin(string key,string name,string command) {
        pins.Add(new Slot { Key=key,Name=name,Launch=command,Picture=ShellIcon(command),Pinned=true });
    }
    private bool IsTaskWindow(IntPtr hwnd)
    {
        if(!IsWindowVisible(hwnd) || hwnd==GetShellWindow() || OwnWindow(hwnd)) return false;
        int style=GetWindowLong(hwnd,-20);
        if((style&0x80)!=0 && (style&0x40000)==0) return false;
        if(GetWindow(hwnd,4)!=IntPtr.Zero && (style&0x40000)==0) return false;
        int cloaked;
        try { if(DwmGetWindowAttribute(hwnd,14,out cloaked,4)==0 && cloaked!=0) return false; } catch { }
        string c=ClassName(hwnd);
        return c!="Shell_TrayWnd" && c!="Shell_SecondaryTrayWnd" && c!="Progman" && c!="WorkerW" &&
            c!="ApplicationManager_DesktopShellWindow" && !string.IsNullOrWhiteSpace(WindowText(hwnd));
    }
    private Icon RunningIcon(string key,IntPtr hwnd,Process process)
    {
        Icon icon;
        if(iconCache.TryGetValue(key,out icon)) return icon;
        if(iconCache.Count>=120) return null;
        icon=null;
        try {
            UIntPtr result;
            // Query only once per app. Hung apps cannot block the dock indefinitely.
            for(uint size=2;size>0;size--) {
                if(SendMessageTimeout(hwnd,0x7F,new UIntPtr(size),IntPtr.Zero,2,45,out result)!=IntPtr.Zero && result!=UIntPtr.Zero) {
                    icon=(Icon)System.Drawing.Icon.FromHandle(new IntPtr(unchecked((long)result.ToUInt64()))).Clone(); break;
                }
            }
            if(icon==null) {
                UIntPtr value=IntPtr.Size==8?GetClassLong64(hwnd,-14):new UIntPtr(GetClassLong32(hwnd,-14));
                if(value!=UIntPtr.Zero) icon=(Icon)System.Drawing.Icon.FromHandle(new IntPtr(unchecked((long)value.ToUInt64()))).Clone();
            }
            if(icon==null) {
                string path=process.MainModule.FileName;
                if(File.Exists(path)) icon=System.Drawing.Icon.ExtractAssociatedIcon(path);
            }
        } catch { }
        iconCache[key]=icon;
        return icon;
    }
    private void RefreshWindows()
    {
        IntPtr fg=GetForegroundWindow();
        if(!OwnWindow(fg)) lastAppWindow=fg;
        activeWindow=OwnWindow(fg)?lastAppWindow:fg;
        var groups=new Dictionary<string,Slot>(StringComparer.OrdinalIgnoreCase);
        var running=new List<Slot>();
        foreach(var pin in pins) { pin.Windows.Clear(); groups[pin.Key]=pin; }
        EnumWindows(delegate(IntPtr hwnd,IntPtr ignored) {
            if(!IsTaskWindow(hwnd)) return true;
            uint pid; GetWindowThreadProcessId(hwnd,out pid);
            try { using(var proc=Process.GetProcessById((int)pid)) {
                string key=proc.ProcessName;
                // ApplicationFrameHost may host unrelated packaged apps.
                if(string.Equals(key,"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)) key += ":"+WindowText(hwnd);
                Slot slot;
                if(!groups.TryGetValue(key,out slot)) {
                    slot=new Slot { Key=key,Name=key.StartsWith("ApplicationFrameHost:")?WindowText(hwnd):proc.ProcessName,
                        Picture=RunningIcon(key,hwnd,proc) };
                    groups[key]=slot; running.Add(slot);
                }
                slot.Windows.Add(hwnd);
            } } catch { }
            return true;
        },IntPtr.Zero);
        var currentKeys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in running) currentKeys.Add(entry.Key);
        runningOrder.RemoveAll(delegate(string key){return !currentKeys.Contains(key);});
        foreach(var entry in running)
            if(!runningOrder.Exists(delegate(string key){return string.Equals(key,entry.Key,StringComparison.OrdinalIgnoreCase);}))
                runningOrder.Add(entry.Key);
        running.Sort(delegate(Slot a,Slot b) {
            return runningOrder.FindIndex(delegate(string key){return string.Equals(key,a.Key,StringComparison.OrdinalIgnoreCase);})
                .CompareTo(runningOrder.FindIndex(delegate(string key){return string.Equals(key,b.Key,StringComparison.OrdinalIgnoreCase);}));
        });
        slots.Clear();
        slots.Add(new Slot { Key="__start",Name="Start",IsStart=true });
        int max=Math.Max(3,(int)((Screen.PrimaryScreen.WorkingArea.Width/scale-2*PaddingX-28)/SlotWidth));
        int room=Math.Max(0,max-1);
        // Keep useful space for running apps; pinned shortcuts are read-only.
        int pinCount=Math.Min(pins.Count,Math.Max(0,room-Math.Min(running.Count,Math.Max(1,room/2))));
        for(int i=0;i<pinCount;i++) slots.Add(pins[i]);
        foreach(var entry in running) if(slots.Count<max) slots.Add(entry);
        // Show running apps whose original pins did not fit in the dock.
        for(int i=pinCount;i<pins.Count;i++)
            if(pins[i].Windows.Count>0 && slots.Count<max) slots.Add(pins[i]);
        var sig=new StringBuilder();
        foreach(var entry in slots) { sig.Append(entry.Key).Append(':'); foreach(var w in entry.Windows) sig.Append(w.ToInt64()).Append(','); sig.Append(';'); }
        sig.Append(activeWindow.ToInt64());
        string next=sig.ToString();
        if(next!=lastSignature) {
            lastSignature=next;
            if(!slots.Exists(delegate(Slot s){return s.Key==hovered;})) SetHover(null);
            PositionDock(); if(Visible) Invalidate();
        }
    }
    private void PositionDock()
    {
        Rectangle work=Screen.PrimaryScreen.WorkingArea;
        int width=Px(PaddingX*2+Math.Max(1,slots.Count)*SlotWidth);
        int height=Px(DockHeight);
        Rectangle next=new Rectangle(work.Left+(work.Width-width)/2,work.Bottom-height-Px(10),width,height);
        bool resized=Width!=width || Height!=height;
        if(Bounds!=next) Bounds=next;
        if(resized || Region==null) {
            using(var p=Island.Round(new RectangleF(0,0,width,height),20*scale)) {
                Region old=Region; Region=new Region(p); if(old!=null) old.Dispose();
            }
        }
    }
    private bool IsFullscreen()
    {
        if(!hideFullscreen || popup!=null) return false;
        IntPtr hwnd=GetForegroundWindow();
        if(hwnd==IntPtr.Zero || hwnd==GetShellWindow() || OwnWindow(hwnd) || IsZoomed(hwnd)) return false;
        string c=ClassName(hwnd);
        if(c=="WorkerW"||c=="Progman"||c=="Shell_TrayWnd") return false;
        Rect r; Rectangle b=Screen.PrimaryScreen.Bounds;
        return GetWindowRect(hwnd,out r)&&r.Left<=b.Left+2&&r.Top<=b.Top+2&&r.Right>=b.Right-2&&r.Bottom>=b.Bottom-2;
    }
    private void TickFrame()
    {
        if(disposed || !DockEnabled) return;
        long now=clock.ElapsedMilliseconds;
        double dt=Math.Max(1,Math.Min(100,now-lastFrame)); lastFrame=now;
        if(now-lastRefresh>=800) {
            lastRefresh=now; RefreshWindows(); PositionDock();
            bool show=!IsFullscreen();
            if(show&&!Visible) Show(); else if(!show&&Visible){ SetHover(null); Hide(); }
        }
        bool animating=false;
        foreach(var s in slots) {
            double value; hover.TryGetValue(s.Key,out value);
            double goal=s.Key==hovered?1:0;
            double next=goal+(value-goal)*Math.Exp(-dt/55.0);
            if(Math.Abs(goal-next)<0.012) next=goal;
            if(next!=value) { hover[s.Key]=next; animating=true; }
        }
        if(animating && Visible) Invalidate();
        int interval=animating?16:850; if(timer.Interval!=interval) timer.Interval=interval;
    }
    private Slot Hit(Point point)
    {
        int i=(int)Math.Floor((point.X/scale-PaddingX)/SlotWidth);
        return i>=0&&i<slots.Count?slots[i]:null;
    }
    private void SetHover(Slot slot)
    {
        string key=slot==null?"":slot.Key;
        if(key==hovered) return;
        hovered=key;
        string tip=slot==null?null:slot.Name;
        if(slot!=null && slot.Windows.Count>0) {
            string title=WindowText(slot.Windows[0]);
            if(!string.IsNullOrWhiteSpace(title)) tip=title;
            if(slot.Windows.Count>1) tip+=" ("+slot.Windows.Count+" windows)";
        }
        tips.SetToolTip(this,tip); timer.Interval=16; if(Visible) Invalidate();
    }
    private static void OpenStart()
    {
        keybd_event(0x11,0,0,UIntPtr.Zero); keybd_event(0x1B,0,0,UIntPtr.Zero);
        keybd_event(0x1B,0,2,UIntPtr.Zero); keybd_event(0x11,0,2,UIntPtr.Zero);
    }
    private static void Launch(Slot slot)
    {
        if(slot==null || string.IsNullOrEmpty(slot.Launch)) return;
        try { Process.Start(slot.Launch); }
        catch { if(slot.Launch=="wt.exe") { try { Process.Start("powershell.exe"); } catch { } } }
    }
    private void ActivateSlot(Slot slot)
    {
        if(slot.IsStart) { OpenStart(); return; }
        slot.Windows.RemoveAll(delegate(IntPtr hwnd){return !IsWindow(hwnd);});
        if(slot.Windows.Count==0) { Launch(slot); return; }
        IntPtr fg=GetForegroundWindow();
        if(OwnWindow(fg)) fg=lastAppWindow;
        int active=slot.Windows.IndexOf(fg);
        if(active>=0 && slot.Windows.Count==1 && !IsIconic(slot.Windows[0])) {
            ShowWindowAsync(slot.Windows[0],6);
        } else {
            IntPtr target=slot.Windows[(active+1)%slot.Windows.Count];
            if(IsIconic(target)) ShowWindowAsync(target,9);
            SetForegroundWindow(target);
        }
        lastRefresh=0; timer.Interval=16;
    }
    private void OpenMenu(Slot slot,Point point)
    {
        if(popup!=null) { popup.Close(); return; }
        popup=new IslandMenu(scale,appIcon);
        if(slot!=null && slot.Pinned) popup.Add("Launch new",false,delegate { Launch(slot); });
        popup.Add("Always on top",TopMost,delegate { TopMost=!TopMost; });
        popup.Add("Hide in fullscreen",hideFullscreen,delegate { hideFullscreen=!hideFullscreen; });
        popup.Add("Windows taskbar settings",false,delegate { try { Process.Start("ms-settings:taskbar"); } catch { } });
        popup.Add("Hide dock",false,delegate { SetEnabled(false); });
        popup.Add("Exit Island",false,exitApplication);
        popup.FormClosed+=delegate { popup=null; };
        popup.OpenAt(point);
    }
    private void FillRound(Graphics g,RectangleF r,float radius,Color color)
    {
        using(var p=Island.Round(r,radius)) using(var b=new SolidBrush(color)) g.FillPath(b,p);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g=e.Graphics; g.ScaleTransform(scale,scale); g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        float w=Width/scale;
        using(var p=Island.Round(new RectangleF(.6f,.6f,w-1.2f,DockHeight-1.2f),19))
        using(var b=new LinearGradientBrush(new RectangleF(0,0,w,DockHeight),Color.FromArgb(20,20,20),Color.FromArgb(6,6,6),30))
        using(var pen=new Pen(Color.FromArgb(61,61,61),1)) { g.FillPath(b,p);g.DrawPath(pen,p); }
        for(int i=0;i<slots.Count;i++) {
            Slot slot=slots[i]; float x=PaddingX+i*SlotWidth;
            double h; hover.TryGetValue(slot.Key,out h);
            bool active=slot.Windows.Contains(activeWindow), running=slot.Windows.Count>0;
            if(active || h>0.01) {
                int shade=active?36:18; shade+= (int)(h*20);
                FillRound(g,new RectangleF(x+3,5,SlotWidth-6,47),12,Color.FromArgb(shade,shade,shade));
            }
            float center=x+SlotWidth/2f, sz=(float)(26+4*h);
            if(slot.IsStart) {
                using(var pen=new Pen(Color.FromArgb(238,238,238),1.4f))
                    for(int a=0;a<2;a++) for(int b=0;b<2;b++)
                        using(var p=Island.Round(new RectangleF(center-10+a*11,17+b*11,8,8),2)) g.DrawPath(pen,p);
            } else if(slot.Picture!=null) {
                g.DrawIcon(slot.Picture,new Rectangle((int)(center-sz/2),(int)(27-sz/2),(int)sz,(int)sz));
            } else {
                using(var pen=new Pen(Color.FromArgb(220,220,220),1.5f))
                    using(var p=Island.Round(new RectangleF(center-10,17,20,18),4)) {
                        g.DrawPath(pen,p);g.DrawLine(pen,center-10,22,center+10,22);
                    }
            }
            if(running) {
                float width=active?19:5;
                FillRound(g,new RectangleF(center-width/2,48,width,3),1.5f,active?Color.White:Color.FromArgb(145,145,145));
            }
            if(i==0 || (i>0 && slot.Pinned && i+1<slots.Count && !slots[i+1].Pinned))
                using(var pen=new Pen(Color.FromArgb(55,55,55))) g.DrawLine(pen,x+SlotWidth,17,x+SlotWidth,41);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing&&!disposed) {
            disposed=true; timer.Stop(); timer.Dispose(); tips.Dispose();
            if(popup!=null){popup.Close();popup=null;}
            foreach(var pin in pins) if(pin.Picture!=null) pin.Picture.Dispose();
            foreach(var icon in iconCache.Values) if(icon!=null) icon.Dispose();
        }
        base.Dispose(disposing);
    }
}
