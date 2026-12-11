using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal enum DockKind { Start, Apps, Sound, Network, Power, Clock }

internal sealed class DockItem {
    internal DockKind Kind;
    internal int Side; // 0 floating, -1 left of island, 1 right
    internal int X=int.MinValue,Y=int.MinValue;
    internal DockFloat Window;
    internal int Width { get { switch(Kind){
        case DockKind.Start:return 60;case DockKind.Apps:return 294;case DockKind.Sound:return 126;
        case DockKind.Network:return 76;case DockKind.Power:return 84;default:return 104;
    } } }
    internal DockItem(DockKind kind){Kind=kind;}
}
internal sealed class DockWindowInfo { internal IntPtr Handle; internal string Title; }
internal sealed class DockApp {
    internal string Key,Name; internal Icon Icon;
    internal List<DockWindowInfo> Windows=new List<DockWindowInfo>();
}
internal sealed class OpenApps : IDisposable {
    delegate bool EnumProc(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
    readonly int ownPid;
    readonly Dictionary<string,Icon> icons=new Dictionary<string,Icon>(StringComparer.OrdinalIgnoreCase);
    internal List<DockApp> Apps=new List<DockApp>();
    internal OpenApps(){using(var p=Process.GetCurrentProcess())ownPid=p.Id;}
    internal void Refresh(){
        var result=new Dictionary<string,DockApp>(StringComparer.OrdinalIgnoreCase);
        var processes=new Dictionary<uint,Tuple<string,string>>();
        EnumWindows(delegate(IntPtr hwnd,IntPtr data){
            if(!IsWindowVisible(hwnd)||GetWindow(hwnd,4)!=IntPtr.Zero||(GetWindowLong(hwnd,-20)&0x80)!=0)return true;
            int cloaked;try{if(DwmGetWindowAttribute(hwnd,14,out cloaked,4)==0&&cloaked!=0)return true;}catch{}
            var title=new StringBuilder(512);if(GetWindowText(hwnd,title,title.Capacity)==0)return true;
            uint pid;GetWindowThreadProcessId(hwnd,out pid);if(pid==0||pid==ownPid)return true;
            Tuple<string,string> info;
            if(!processes.TryGetValue(pid,out info)){
                try{using(var p=Process.GetProcessById((int)pid)){
                    string path=null;
                    try{path=p.MainModule.FileName;}catch{}
                    info=Tuple.Create(p.ProcessName,path);processes[pid]=info;
                }}catch{return true;}
            }
            string key=info.Item2??info.Item1;
            DockApp app;
            if(!result.TryGetValue(key,out app)){
                Icon icon;
                if(!icons.TryGetValue(key,out icon)){
                    try{icon=info.Item2==null?null:Icon.ExtractAssociatedIcon(info.Item2);}catch{icon=null;}
                    icons[key]=icon;
                }
                app=new DockApp{Key=key,Name=info.Item1,Icon=icon??SystemIcons.Application};result[key]=app;
            }
            app.Windows.Add(new DockWindowInfo{Handle=hwnd,Title=title.ToString()});return true;
        },IntPtr.Zero);
        foreach(string key in new List<string>(icons.Keys))if(!result.ContainsKey(key)){if(icons[key]!=null)icons[key].Dispose();icons.Remove(key);}
        Apps=new List<DockApp>(result.Values);Apps.Sort(delegate(DockApp a,DockApp b){return StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);});
    }
    internal static void Activate(IntPtr hwnd){if(!IsWindow(hwnd))return;if(IsIconic(hwnd))ShowWindowAsync(hwnd,9);SetForegroundWindow(hwnd);}
    public void Dispose(){foreach(Icon icon in icons.Values)if(icon!=null)icon.Dispose();icons.Clear();Apps.Clear();}
}

internal sealed class DockManager : IDisposable {
    internal const int Height=54;
    internal readonly DockItem[] Items={new DockItem(DockKind.Start),new DockItem(DockKind.Apps),new DockItem(DockKind.Sound),new DockItem(DockKind.Network),new DockItem(DockKind.Power),new DockItem(DockKind.Clock)};
    readonly Island host;
    readonly float scale;
    readonly OpenApps apps=new OpenApps();
    readonly Font text=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font tiny=new Font("Segoe UI",10,FontStyle.Regular,GraphicsUnit.Pixel);
    private bool enabled,disposed,network;
    private int battery=-1;
    private bool charging;
    internal bool Dragging {get;private set;}
    internal bool Enabled{get{return enabled;}}
    internal float Scale{get{return scale;}}
    internal AppearanceSettings Theme{get{return host.DockTheme;}}
    private static string PathName{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"upyay","modules.txt");}}
    internal DockManager(Island host,float scale){this.host=host;this.scale=scale;Load();}
    int Px(int n){return (int)Math.Round(n*scale);}
    internal int WidthOf(int side){int width=0;if(enabled)foreach(var m in Items)if(m.Side==side)width+=m.Width;return width;}
    internal int LeftWidth{get{return WidthOf(-1);}}
    internal int RightWidth{get{return WidthOf(1);}}
    internal int TotalWidth{get{return LeftWidth+348+RightWidth;}}
    internal void Start(){if(enabled){NormalizeAttached();Refresh();ShowFloating();host.DockChanged();}}
    internal void Toggle(){SetEnabled(!enabled);}
    internal void SetEnabled(bool value){
        enabled=value;Dragging=false;
        if(!enabled){foreach(var m in Items)if(m.Window!=null){m.Window.AbortSnap();m.Window.Hide();}apps.Dispose();}
        else{NormalizeAttached();Refresh();ShowFloating();}
        Save();host.DockChanged();
    }
    internal void Reset(){
        foreach(var m in Items){m.Side=0;m.X=m.Y=int.MinValue;if(m.Window!=null)m.Window.AbortSnap();}
        if(enabled)ShowFloating();Save();host.DockChanged();
    }
    private void NormalizeAttached(){
        while(TotalWidth*scale>Screen.PrimaryScreen.Bounds.Width-16){
            DockItem item=null;foreach(var m in Items)if(m.Side!=0)item=m;
            if(item==null)break;item.Side=0;item.X=item.Y=int.MinValue;
        }
    }
    internal void ShowSettings(){
        using(var dialog=new PillWindow("Floating modules",new Size(520,305))){
            dialog.Header("Floating modules",520);
            dialog.LabelAt("Drag any module to move it. Drop near the top island to merge.",20,64,480,45,true);
            PillButton toggle=null;
            toggle=dialog.Pill(enabled?"Modules: ON":"Modules: OFF",20,122,480,42,delegate{Toggle();toggle.Text=enabled?"Modules: ON":"Modules: OFF";toggle.Selected=enabled;},enabled);
            dialog.Pill("Reset module positions",20,174,480,42,Reset);
            dialog.LabelAt("The Windows taskbar is kept intact. You can hide it separately in Control center.",20,228,480,52,true);
            dialog.ShowDialog();
        }
    }
    private void Load(){
        try{foreach(string line in File.ReadAllLines(PathName)){
            var fields=line.Split(',');
            if(fields.Length==2&&fields[0]=="enabled"){enabled=fields[1]=="1";continue;}
            int kind,side,x,y;
            if(fields.Length!=4||!int.TryParse(fields[0],out kind)||!int.TryParse(fields[1],out side)||!int.TryParse(fields[2],out x)||!int.TryParse(fields[3],out y)||kind<0||kind>=Items.Length)continue;
            var m=Items[kind];m.Side=Math.Max(-1,Math.Min(1,side));m.X=x;m.Y=y;
        }}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private void Save(){
        try{Directory.CreateDirectory(Path.GetDirectoryName(PathName));var lines=new List<string>{"enabled,"+(enabled?"1":"0")};
            foreach(var m in Items)lines.Add(((int)m.Kind)+","+m.Side+","+m.X+","+m.Y);File.WriteAllLines(PathName,lines.ToArray());
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private Rectangle Initial(DockItem m){
        var work=Screen.PrimaryScreen.WorkingArea;int total=0,before=0;foreach(var item in Items){if((int)item.Kind<(int)m.Kind)before+=Px(item.Width+8);total+=Px(item.Width+8);}
        int x=work.Left+(work.Width-total)/2+before;
        return Clamp(new Rectangle(x,work.Bottom-Px(Height+10),Px(m.Width),Px(Height)),work);
    }
    private Rectangle Clamp(Rectangle r,Rectangle area){
        r.X=Math.Max(area.Left,Math.Min(r.X,area.Right-r.Width));r.Y=Math.Max(area.Top,Math.Min(r.Y,area.Bottom-r.Height));return r;
    }
    private DockFloat EnsureWindow(DockItem m){
        if(m.Window==null||m.Window.IsDisposed)m.Window=new DockFloat(this,m);
        return m.Window;
    }
    private void ShowFloating(){
        foreach(var m in Items){
            if(m.Side!=0){if(m.Window!=null)m.Window.Hide();continue;}
            var w=EnsureWindow(m);
            Rectangle r=m.X==int.MinValue?Initial(m):new Rectangle(m.X,m.Y,Px(m.Width),Px(Height));
            if(m.X!=int.MinValue)r=Clamp(r,Screen.FromRectangle(r).WorkingArea);
            w.Bounds=r;w.ApplyTheme();if(!w.Visible)w.Show();
        }
    }
    internal void UpdateTheme(){if(!enabled)return;foreach(var m in Items)if(m.Window!=null&&!m.Window.IsDisposed)m.Window.ApplyTheme();}
    internal void SetFullscreen(bool hide){if(!enabled||Dragging)return;foreach(var m in Items)if(m.Side==0&&m.Window!=null&&!m.Window.IsDisposed){if(hide)m.Window.Hide();else if(!m.Window.Visible)m.Window.Show();}}
    internal void Refresh(){
        if(!enabled)return;apps.Refresh();
        try{network=NetworkInterface.GetIsNetworkAvailable();}catch{network=false;}
        try{PowerStatus p=SystemInformation.PowerStatus;battery=p.BatteryChargeStatus==BatteryChargeStatus.Unknown||(p.BatteryChargeStatus&BatteryChargeStatus.NoSystemBattery)!=0?-1:(int)Math.Round(p.BatteryLifePercent*100);charging=p.PowerLineStatus==PowerLineStatus.Online;}catch{battery=-1;charging=false;}
        foreach(var m in Items)if(m.Window!=null&&m.Window.Visible)m.Window.Invalidate();
        host.Invalidate();
    }
    internal RectangleF AttachedRect(DockItem item){
        if(!enabled||item.Side==0)return RectangleF.Empty;
        int x=item.Side<0?0:LeftWidth+348;
        foreach(var m in Items)if(m.Side==item.Side){if(m==item)return new RectangleF(x,0,m.Width,Height);x+=m.Width;}
        return RectangleF.Empty;
    }
    internal DockItem HitAttached(PointF p){
        if(!enabled)return null;foreach(var m in Items)if(m.Side!=0&&AttachedRect(m).Contains(p))return m;return null;
    }
    internal void DrawAttached(Graphics g){if(enabled)foreach(var m in Items)if(m.Side!=0){var r=AttachedRect(m);Draw(g,m,r);}}
    internal void BeginDrag(){Dragging=true;host.RevealForDock();}
    internal void DetachForDrag(DockItem m,Point cursor,Point grab){
        BeginDrag();m.Side=0;var w=EnsureWindow(m);
        w.Bounds=new Rectangle(cursor.X-grab.X,cursor.Y-grab.Y,Px(m.Width),Px(Height));w.ApplyTheme();if(!w.Visible)w.Show();
        host.DockChanged();
    }
    internal void Move(DockItem m,Point cursor,Point grab){
        var w=EnsureWindow(m);w.Location=new Point(cursor.X-grab.X,cursor.Y-grab.Y);
    }
    internal void Drop(DockItem m,Point cursor){
        var w=EnsureWindow(m);Rectangle target=host.DockTargetBounds;
        var near=target;near.Inflate(Px(86),Px(72));
        if(near.Contains(cursor)&&TotalWidth+m.Width<=(Screen.PrimaryScreen.Bounds.Width-16)/scale){
            int side=cursor.X<target.Left+target.Width/2?-1:1;
            Rectangle destination=host.PredictDockBounds(m,side);
            w.Snap(destination,delegate{m.Side=side;w.Hide();Dragging=false;Save();host.DockChanged();});
        }else{
            w.Bounds=Clamp(w.Bounds,Screen.FromPoint(cursor).WorkingArea);m.X=w.Left;m.Y=w.Top;Dragging=false;Save();host.DockChanged();
        }
    }
    internal void CancelDrag(DockItem m){
        if(m.Window!=null){m.Window.Bounds=Clamp(m.Window.Bounds,Screen.FromRectangle(m.Window.Bounds).WorkingArea);m.X=m.Window.Left;m.Y=m.Window.Top;}Dragging=false;Save();host.DockChanged();
    }
    internal void Menu(DockItem item,Point at){
        var menu=new IslandMenu(scale,null);
        menu.Add("Module: "+item.Kind,false,ShowSettings);
        if(item.Side!=0)menu.Add("Detach module",false,delegate{item.Side=0;item.X=item.Y=int.MinValue;ShowFloating();Save();host.DockChanged();});
        menu.Add("Reset positions",false,Reset);
        menu.OpenAt(at);
    }
    private static void DrawText(Graphics g,string s,Font f,Color color,RectangleF r){
        using(var b=new SolidBrush(color))using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})g.DrawString(s,f,b,r,format);
    }
    private static void Bubble(Graphics g,RectangleF r,Color color){using(var p=Island.Round(r,r.Height/2))using(var b=new SolidBrush(color))g.FillPath(b,p);}
    internal void Draw(Graphics g,DockItem item,RectangleF box){
        var state=g.Save();g.TranslateTransform(box.X,box.Y);
        Color white=Color.FromArgb(240,240,240), muted=Color.FromArgb(165,165,170),chip=Color.FromArgb(39,39,42);
        switch(item.Kind){
        case DockKind.Start: DrawText(g,"◈",text,white,new RectangleF(0,0,item.Width,Height));break;
        case DockKind.Apps:
            int count=Math.Min(6,apps.Apps.Count);IntPtr foreground=OpenApps.GetForegroundWindow();
            if(count==0)DrawText(g,"No open apps",tiny,muted,new RectangleF(4,0,item.Width-8,Height));
            for(int i=0;i<count;i++){
                var app=apps.Apps[i];float x=9+i*40;bool active=app.Windows.Exists(v=>v.Handle==foreground);
                if(active)Bubble(g,new RectangleF(x,7,36,39),chip);
                g.DrawIcon(app.Icon,new Rectangle((int)x+6,10,24,24));
                Bubble(g,new RectangleF(x+14,38,app.Windows.Count>1?12:6,3),active?white:muted);
            }
            if(apps.Apps.Count>6)DrawText(g,"···",text,white,new RectangleF(252,0,38,Height));break;
        case DockKind.Sound:
            for(int i=0;i<3;i++){float x=6+38*i;Bubble(g,new RectangleF(x,10,35,34),chip);DrawText(g,new[]{"−","♪","+"}[i],text,white,new RectangleF(x,10,35,34));}break;
        case DockKind.Network:
            DrawText(g,network?"● Link":"○ No link",tiny,network?white:muted,new RectangleF(0,0,item.Width,Height));break;
        case DockKind.Power:
            DrawText(g,battery<0?"—":(charging?"⚡ ":"")+battery+"%",text,white,new RectangleF(0,0,item.Width,Height));break;
        case DockKind.Clock:
            DrawText(g,DateTime.Now.ToString("HH:mm"),text,white,new RectangleF(0,5,item.Width,25));DrawText(g,DateTime.Now.ToString("dd MMM"),tiny,muted,new RectangleF(0,28,item.Width,20));break;
        }
        g.Restore(state);
    }
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    static void Key(byte key){keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);}
    static void Open(string uri){try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}catch{}}
    internal void Click(DockItem m,float x){
        switch(m.Kind){
        case DockKind.Start:Key(0x5B);break;
        case DockKind.Apps:
            if(x>=249&&apps.Apps.Count>6){ShowApps(null);break;}
            int i=(int)((x-9)/40);if(x>=9&&i>=0&&i<Math.Min(6,apps.Apps.Count)){
                var group=apps.Apps[i];if(group.Windows.Count==1)OpenApps.Activate(group.Windows[0].Handle);else ShowApps(group);
            }break;
        case DockKind.Sound:Key(x<44?(byte)0xAE:x<82?(byte)0xAD:(byte)0xAF);break;
        case DockKind.Network:Open("ms-settings:network");break;
        case DockKind.Power:Open("ms-settings:powersleep");break;
        case DockKind.Clock:Open("ms-settings:dateandtime");break;
        }
    }
    private void ShowApps(DockApp selected){
        var entries=new List<Tuple<string,IntPtr>>();
        foreach(var app in apps.Apps){if(selected!=null&&selected.Key!=app.Key)continue;foreach(var w in app.Windows)entries.Add(Tuple.Create(w.Title,w.Handle));}
        using(var dialog=new PillWindow("Open windows",new Size(500,410))){
            dialog.Header("Open windows",500);var scroll=new Panel{AutoScroll=true,BackColor=PillButton.Ink};scroll.SetBounds(18,70,464,320);dialog.Controls.Add(scroll);
            IntPtr target=IntPtr.Zero;int i=0;foreach(var entry in entries){
                var local=entry;var b=new PillButton{Text=local.Item1,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(8,0,8,0)};
                b.SetBounds(0,i++*44,436,38);b.Click+=delegate{target=local.Item2;dialog.DialogResult=DialogResult.OK;};scroll.Controls.Add(b);
            }
            if(dialog.ShowDialog()==DialogResult.OK&&target!=IntPtr.Zero)OpenApps.Activate(target);
        }
    }
    public void Dispose(){if(disposed)return;disposed=true;foreach(var m in Items)if(m.Window!=null)m.Window.Dispose();apps.Dispose();text.Dispose();tiny.Dispose();}
}

internal sealed class DockFloat:Form {
    readonly DockManager manager;readonly DockItem item;
    FramePump frames;readonly Stopwatch timer=new Stopwatch();
    Point pressed,grab;bool held,drag;
    Rectangle start,target;Action done;
    internal DockFloat(DockManager manager,DockItem item){
        this.manager=manager;this.item=item;Text="upyay · "+item.Kind;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;Cursor=Cursors.Hand;
        BackColor=Color.FromArgb(15,15,15);
        Size=new Size((int)Math.Round(item.Width*manager.Scale),(int)Math.Round(DockManager.Height*manager.Scale));
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    internal void ApplyTheme(){Opacity=manager.Theme.Opacity/100.0;Invalidate();}
    protected override void OnResize(EventArgs e){base.OnResize(e);if(Width<3||Height<3)return;using(var path=Island.Round(new RectangleF(0,0,Width,Height),Height/2f)){var old=Region;Region=new Region(path);if(old!=null)old.Dispose();}}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(manager.Scale,manager.Scale);
        using(var path=Island.Round(new RectangleF(0.5f,0.5f,item.Width-1,DockManager.Height-1),DockManager.Height/2f))
        using(var b=new SolidBrush(manager.Theme.Background))using(var p=new Pen(manager.Theme.Border)){g.FillPath(b,path);g.DrawPath(p,path);}
        manager.Draw(g,item,new RectangleF(0,0,item.Width,DockManager.Height));
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;CancelSnap();held=true;drag=false;pressed=System.Windows.Forms.Cursor.Position;grab=e.Location;Capture=true;}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(!held)return;Point now=System.Windows.Forms.Cursor.Position;if(!drag&&(Math.Abs(now.X-pressed.X)>5||Math.Abs(now.Y-pressed.Y)>5)){drag=true;manager.BeginDrag();}if(drag)manager.Move(item,now,grab);}
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Right){manager.Menu(item,System.Windows.Forms.Cursor.Position);return;}
        if(!held||e.Button!=MouseButtons.Left)return;held=false;Capture=false;
        if(drag)manager.Drop(item,System.Windows.Forms.Cursor.Position);else manager.Click(item,e.X/manager.Scale);drag=false;
    }
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(held&&!Capture){held=false;if(drag)manager.CancelDrag(item);drag=false;}}
    internal void Snap(Rectangle destination,Action completed){start=Bounds;target=destination;done=completed;timer.Restart();if(frames==null)frames=new FramePump(this,Animate);frames.Start();}
    private void Animate(){double t=Island.Smooth(timer.Elapsed.TotalMilliseconds/210);Bounds=new Rectangle(start.X+(int)Math.Round((target.X-start.X)*t),start.Y+(int)Math.Round((target.Y-start.Y)*t),start.Width,start.Height);if(t>=1){var callback=done;done=null;AbortSnap();if(callback!=null)callback();}}
    internal void CancelSnap(){if(done!=null){AbortSnap();manager.CancelDrag(item);}}
    internal void AbortSnap(){done=null;if(frames!=null){frames.Dispose();frames=null;}}
    protected override void Dispose(bool disposing){if(disposing)AbortSnap();base.Dispose(disposing);}
}
