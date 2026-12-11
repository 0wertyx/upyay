using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A separate pair of ordinary, non-activating windows; Explorer is not modified.
internal static class SplitDockLayout {
    internal const int Slot=50, Padding=10, StatusWidth=254, Height=54;
    internal static int Capacity(int width){return Math.Max(0,(width-Padding*2)/Slot-1);}
    internal static bool Place(Rectangle work,float scale,int count,out Rectangle apps,out Rectangle status){
        apps=status=Rectangle.Empty;
        int gutter=(int)Math.Ceiling(10*scale),height=(int)Math.Round(Height*scale);
        int rightWidth=(int)Math.Round(StatusWidth*scale);
        int slot=(int)Math.Ceiling(Slot*scale),pad=(int)Math.Ceiling(Padding*scale);
        int available=work.Width-rightWidth-gutter*3;
        if(available<2*pad+slot*3||work.Height<height+gutter)return false;
        int width=Math.Min(available,2*pad+slot*(1+Math.Max(0,count)));
        width=(int)Math.Round((Padding*2+Slot*Math.Max(1,(width-2*pad)/slot))*scale);
        int y=work.Bottom-height-gutter;
        status=new Rectangle(work.Right-gutter-rightWidth,y,rightWidth,height);
        int x=Math.Max(work.Left+gutter,Math.Min(work.Left+(work.Width-width)/2,status.Left-gutter-width));
        apps=new Rectangle(x,y,width,height);
        return true;
    }
}

internal sealed class SplitDock : IDisposable {
    readonly Island host;
    readonly DockManager modules;
    readonly float scale;
    readonly List<string> pins=new List<string>();
    readonly Dictionary<string,string> targets=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Bitmap> icons=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
    readonly Font text=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font tiny=new Font("Segoe UI",10,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly StringFormat center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter};
    readonly Color white=Color.FromArgb(245,245,249),muted=Color.FromArgb(193,193,201);
    SplitDockWindow appsWindow,statusWindow;
    IslandMenu menu;
    bool enabled,fullscreen,loadedPins;
    string language="—";
    int page;
    internal bool Enabled{get{return enabled;}}
    internal float Scale{get{return scale;}}
    internal AppearanceSettings Theme{get{return modules.Theme;}}
    static string Folder{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"upyay");}}
    static string Config{get{return Path.Combine(Folder,"split-dock.txt");}}
    internal SplitDock(Island host,DockManager modules,float scale){
        this.host=host;this.modules=modules;this.scale=scale;
        enabled=true;
        try{if(File.Exists(Config)){var lines=File.ReadAllLines(Config);enabled=lines.Length>0&&lines[0]=="on";loadedPins=true;for(int i=1;i<lines.Length;i++)AddPin(lines[i]);}}catch{}
        modules.SetSplitActive(enabled);
    }
    static bool ValidPin(string file){
        if(String.IsNullOrEmpty(file)||!Path.IsPathRooted(file)||!File.Exists(file))return false;
        string ext=Path.GetExtension(file);return ext.Equals(".lnk",StringComparison.OrdinalIgnoreCase)||ext.Equals(".exe",StringComparison.OrdinalIgnoreCase);
    }
    // Read shortcut target only, without modifying or executing the shortcut.
    static string Target(string path){
        if(!path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return path;
        object shell=null,link=null;
        try{
            Type t=Type.GetTypeFromProgID("WScript.Shell");if(t==null)return path;
            shell=Activator.CreateInstance(t);
            link=t.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
            string target=link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null) as string;
            return String.IsNullOrEmpty(target)?path:target;
        }catch{return path;}finally{if(link!=null&&Marshal.IsComObject(link))Marshal.ReleaseComObject(link);if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
    }
    void AddPin(string path){
        try{if(pins.Count>=64||!ValidPin(path)||pins.Exists(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase)))return;
            pins.Add(path);targets[path]=Target(path);
        }catch{}
    }
    void ImportPins(){
        if(loadedPins)return;loadedPins=true;
        try{
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if(Directory.Exists(folder)){var files=Directory.GetFiles(folder,"*.lnk");Array.Sort(files,StringComparer.OrdinalIgnoreCase);foreach(var file in files)AddPin(file);}
        }catch{}
        Save();
    }
    void Save(){try{Directory.CreateDirectory(Folder);var lines=new List<string>{enabled?"on":"off"};lines.AddRange(pins);File.WriteAllLines(Config,lines.ToArray());}catch{}}
    internal void Start(){if(enabled){ImportPins();modules.Refresh();Refresh();}}
    internal void Toggle(){enabled=!enabled;modules.SetSplitActive(enabled);if(enabled){ImportPins();modules.Refresh();Refresh();}else{CloseMenu();Hide();ReleaseIcons();}Save();}
    internal void SetFullscreen(bool value){fullscreen=value;if(value){CloseMenu();Hide();}else if(enabled)Refresh();}
    void Hide(){if(appsWindow!=null)appsWindow.Hide();if(statusWindow!=null)statusWindow.Hide();}
    void CloseMenu(){if(menu!=null&&!menu.IsDisposed)menu.Close();}
    internal void ApplyTopMost(bool value){if(appsWindow!=null)appsWindow.SetTopMost(value);if(statusWindow!=null)statusWindow.SetTopMost(value);}
    internal void EnsureOrder(IntPtr foreground){if(appsWindow!=null&&appsWindow.Visible)appsWindow.EnsureOrder(foreground);if(statusWindow!=null&&statusWindow.Visible)statusWindow.EnsureOrder(foreground);}
    internal void UpdateTheme(){if(appsWindow!=null)appsWindow.ApplyTheme();if(statusWindow!=null)statusWindow.ApplyTheme();}
    internal void ForegroundChanged(){if(appsWindow!=null&&appsWindow.Visible)appsWindow.Invalidate();}
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    string KeyboardLanguage(){
        try{uint pid;uint thread=GetWindowThreadProcessId(host.ActiveAppWindow,out pid);if(thread==0)return "—";int id=(int)(GetKeyboardLayout(thread).ToInt64()&0xffff);return CultureInfo.GetCultureInfo(id).TwoLetterISOLanguageName.ToUpperInvariant();}catch{return "—";}
    }
    sealed class Entry {
        internal string Path,Name;
        internal DockApp Running;
    }
    List<Entry> Entries(){
        var result=new List<Entry>();var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string pin in pins){
            string target;targets.TryGetValue(pin,out target);var running=modules.RunningApps.Find(a=>String.Equals(a.Key,target,StringComparison.OrdinalIgnoreCase));
            if(running!=null&&!used.Add(running.Key))continue;
            result.Add(new Entry{Path=pin,Name=Path.GetFileNameWithoutExtension(pin),Running=running});
        }
        foreach(var app in modules.RunningApps)if(used.Add(app.Key))result.Add(new Entry{Path=app.Key,Name=app.Name,Running=app});
        return result;
    }
    Bitmap IconFor(Entry entry){
        if(entry.Running!=null)return entry.Running.Icon;
        Bitmap bmp;if(!icons.TryGetValue(entry.Path,out bmp)){
            string target;targets.TryGetValue(entry.Path,out target);
            string iconPath=String.IsNullOrEmpty(target)?entry.Path:target;
            bmp=iconPath.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?OpenApps.LoadIcon(iconPath):QuickLaunch.IconFor(entry.Path);
            if(bmp==null)bmp=SystemIcons.Application.ToBitmap();icons[entry.Path]=bmp;
        }
        return bmp;
    }
    void ReleaseIcons(){foreach(var icon in icons.Values)icon.Dispose();icons.Clear();}
    internal void Refresh(){
        if(!enabled||fullscreen)return;
        var entries=Entries();
        Rectangle a,b;
        if(!SplitDockLayout.Place(Screen.PrimaryScreen.WorkingArea,scale,entries.Count,out a,out b)){Hide();return;}
        language=KeyboardLanguage();
        if(appsWindow==null){appsWindow=new SplitDockWindow(this,false);statusWindow=new SplitDockWindow(this,true);}
        Position(appsWindow,a);Position(statusWindow,b);
    }
    void Position(SplitDockWindow window,Rectangle place){
        if(window.Bounds!=place)window.Bounds=place;
        if(!window.Visible){window.TopMost=host.TopMost;window.ApplyTheme();window.Show();}
        window.Invalidate();
    }
    void Label(Graphics g,string value,Font font,Color color,RectangleF rect){using(var b=new SolidBrush(color))g.DrawString(value,font,b,rect,center);}
    static void Bubble(Graphics g,RectangleF rect,Color color){using(var p=Island.Round(rect,Math.Min(rect.Width,rect.Height)/2f))using(var b=new SolidBrush(color))g.FillPath(b,p);}
    int Slots(float width){return Math.Max(1,(int)Math.Round((width-SplitDockLayout.Padding*2)/SplitDockLayout.Slot));}
    int PageSize(int count,int slots){return Math.Max(1,slots-1-(count>slots-1?1:0));}
    float X(int slot){return SplitDockLayout.Padding+SplitDockLayout.Slot*(slot+.5f);}
    internal void Draw(Graphics g,bool status,float width,int hover,double glow){
        if(status){
            float[] bounds={8,47,90,135,180,246};
            for(int i=0;i<5;i++)if(i==hover&&glow>0)Bubble(g,new RectangleF(bounds[i]+1,5,bounds[i+1]-bounds[i]-2,44),Color.FromArgb((int)(glow*40),255,255,255));
            Label(g,language,text,muted,new RectangleF(8,0,39,54));
            SystemGlyph.Draw(g,modules.Connected?(modules.Wireless?SystemGlyph.Wifi:SystemGlyph.Ethernet):SystemGlyph.Offline,68.5f,27,21,21,white);
            SystemGlyph.Draw(g,modules.Volume==0?SystemGlyph.Mute:SystemGlyph.VolumeUp,112.5f,19,21,19,white);
            Label(g,modules.Volume<0?"—":modules.Volume+"%",tiny,muted,new RectangleF(90,31,45,17));
            SystemGlyph.Draw(g,SystemGlyph.Battery(modules.BatteryPercent,modules.Charging),157.5f,18,26,15,white);
            Label(g,modules.BatteryPercent<0?"—":modules.BatteryPercent+"%",tiny,muted,new RectangleF(135,30,45,18));
            Label(g,DateTime.Now.ToString("HH:mm"),text,white,new RectangleF(180,7,66,23));
            Label(g,DateTime.Now.ToString("dd MMM"),tiny,muted,new RectangleF(180,29,66,16));return;
        }
        var entries=Entries();int slots=Slots(width),size=PageSize(entries.Count,slots);
        bool overflow=entries.Count>slots-1;int maxPage=Math.Max(0,(entries.Count-1)/size);page=Math.Min(page,maxPage);
        SystemGlyph.Draw(g,SystemGlyph.Apps,X(0),27,21,21,white);
        if(hover==0&&glow>0)Bubble(g,new RectangleF(X(0)-20,5,40,44),Color.FromArgb((int)(glow*35),255,255,255));
        int begin=page*size;
        for(int i=0;i<size&&i+begin<entries.Count&&i+1<slots-(overflow?1:0);i++){
            var entry=entries[i+begin];float x=X(i+1);bool active=entry.Running!=null&&entry.Running.Windows.Exists(w=>w.Handle==host.ActiveAppWindow);
            double h=hover==i+1?glow:0;
            if(active||h>0)Bubble(g,new RectangleF(x-19,4,38,46),Color.FromArgb(Math.Min(88,(active?45:0)+(int)(40*h)),255,255,255));
            var bmp=IconFor(entry);float pixels=30+(float)(h*5);
            if(bmp!=null)g.DrawImage(bmp,new RectangleF(x-pixels/2,24-pixels/2-(float)h,pixels,pixels));
            if(entry.Running!=null){float dot=active?17:entry.Running.Windows.Count>1?10:4;Bubble(g,new RectangleF(x-dot/2,44,dot,3),active?white:muted);}
        }
        if(overflow&&slots>1){float x=X(slots-1);if(hover==slots-1&&glow>0)Bubble(g,new RectangleF(x-19,5,38,44),Color.FromArgb((int)(glow*40),255,255,255));SystemGlyph.Draw(g,SystemGlyph.More,x,27,20,10,white);}
    }
    internal int Hit(bool status,float x,float width){
        if(status){if(x<8||x>=246)return -1;return x<47?0:x<90?1:x<135?2:x<180?3:4;}
        int slot=(int)Math.Floor((x-SplitDockLayout.Padding)/SplitDockLayout.Slot);return slot>=0&&slot<Slots(width)?slot:-1;
    }
    internal void Click(SplitDockWindow window,bool status,int hit,MouseButtons button){
        if(hit<0)return;
        if(status){if(button!=MouseButtons.Left)return;
            int[] edges={8,47,90,135,180,246};
            var anchor=new Rectangle(window.Left+(int)Math.Round(edges[hit]*scale),window.Top,(int)Math.Round((edges[hit+1]-edges[hit])*scale),window.Height);
            if(hit==1)host.ShowQuick(DockKind.Network,anchor,Theme);
            else if(hit==2)host.ShowQuick(DockKind.Sound,anchor,Theme);
            else if(hit==3)host.ShowQuick(DockKind.Power,anchor,Theme);
            else if(hit==4)host.ShowQuick(DockKind.Clock,anchor,Theme);
            return;
        }
        var entries=Entries();int slots=Slots(window.Width/scale),size=PageSize(entries.Count,slots);
        if(hit==0){if(button==MouseButtons.Left)host.ShowQuick(DockKind.Start,window.Bounds,Theme);else OpenMenu(m=>m.Add("Disable split dock",false,Toggle));return;}
        if(entries.Count>slots-1&&hit==slots-1){page=(page+1)%Math.Max(1,(entries.Count+size-1)/size);window.Invalidate();return;}
        int index=page*size+hit-1;if(index<0||index>=entries.Count)return;var entry=entries[index];
        if(button==MouseButtons.Right){
            string pin=pins.Find(p=>String.Equals(p,entry.Path,StringComparison.OrdinalIgnoreCase));
            OpenMenu(m=>{
                if(pin!=null)m.Add("Unpin from dock",false,delegate{pins.Remove(pin);targets.Remove(pin);Bitmap bmp;if(icons.TryGetValue(pin,out bmp)){bmp.Dispose();icons.Remove(pin);}Save();Refresh();});
                else if(ValidPin(entry.Path))m.Add("Pin to dock",false,delegate{AddPin(entry.Path);Save();Refresh();});
                if(entry.Running!=null)foreach(var w in entry.Running.Windows.GetRange(0,Math.Min(8,entry.Running.Windows.Count))){var handle=w.Handle;m.Add(w.Title,false,delegate{OpenApps.Activate(handle);});}
            });
        }else if(button==MouseButtons.Left){
            if(entry.Running==null){if(ValidPin(entry.Path))QuickLaunch.Launch(entry.Path);}
            else if(entry.Running.Windows.Count==1)OpenApps.Activate(entry.Running.Windows[0].Handle);
            else OpenMenu(m=>{foreach(var w in entry.Running.Windows.GetRange(0,Math.Min(10,entry.Running.Windows.Count))){var handle=w.Handle;m.Add(w.Title,false,delegate{OpenApps.Activate(handle);});}});
        }
    }
    void OpenMenu(Action<IslandMenu> populate){
        CloseMenu();var m=new IslandMenu(scale,null);menu=m;populate(m);
        m.FormClosed+=delegate{if(menu==m)menu=null;};m.OpenAt(Cursor.Position,Theme);
    }
    public void Dispose(){CloseMenu();if(appsWindow!=null)appsWindow.Dispose();if(statusWindow!=null)statusWindow.Dispose();ReleaseIcons();text.Dispose();tiny.Dispose();center.Dispose();}
}

internal sealed class SplitDockWindow:Form {
    readonly SplitDock dock;readonly bool status;
    GlassLayer glass;bool applying,ready;
    int hover=-1,hoverTarget=-1;double glow;
    readonly object hoverKey=new object();
    internal SplitDockWindow(SplitDock dock,bool status){
        this.dock=dock;this.status=status;Text=status?"upyay · Status":"upyay · Apps";
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Color.FromArgb(19,19,19);
        Cursor=Cursors.Hand;
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    internal void SetTopMost(bool value){TopMost=value;SyncGlass();}
    internal void EnsureOrder(IntPtr foreground){if(WindowOrder.Raise(this,foreground))SyncGlass();}
    internal void ApplyTheme(){
        if(applying)return;applying=true;ready=true;
        try{if(glass==null)glass=new GlassLayer(this,Shape);glass.Configure(dock.Theme.Glass,dock.Theme.Opacity,dock.Theme.NativeAcrylic);}finally{applying=false;}
        Shape();if(Visible)RenderGlass();Invalidate();
    }
    float Radius{get{return 27*dock.Scale;}}
    void Shape(){
        if(dock==null||Width<3||Height<3)return;var old=Region;
        if(glass!=null&&glass.Active){if(old!=null){Region=null;old.Dispose();}return;}
        using(var path=Island.Round(new RectangleF(0,0,Width,Height),Radius))Region=new Region(path);
        if(old!=null)old.Dispose();
    }
    void SyncGlass(){if(glass!=null)glass.Sync(Bounds,Rectangle.Empty,Radius);}
    void RenderGlass(){if(glass==null||!glass.Active)return;glass.Present(g=>Draw(g,true,glass.Native));SyncGlass();}
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(ready&&!applying)ApplyTheme();}
    protected override void OnPaintBackground(PaintEventArgs e){if(glass==null||!glass.Active)base.OnPaintBackground(e);}
    protected override void OnInvalidated(InvalidateEventArgs e){base.OnInvalidated(e);if(glass!=null)glass.Queue(RenderGlass);}
    protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);SyncGlass();}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Shape();if(Visible)RenderGlass();}
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(Visible)WindowOrder.Raise(this,IntPtr.Zero);else{UiMotion.Cancel(hoverKey);hover=hoverTarget=-1;glow=0;}SyncGlass();if(glass!=null)glass.Queue(RenderGlass);}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
        if(glass!=null&&glass.Active){if(m.Msg==0x14){m.Result=new IntPtr(1);return;}if(m.Msg==0x0F){glass.ValidatePaint();RenderGlass();m.Result=IntPtr.Zero;return;}}
        base.WndProc(ref m);if(m.Msg==0x031E&&ready&&!applying)ApplyTheme();
    }
    protected override void OnPaint(PaintEventArgs e){if(glass!=null&&glass.Active){RenderGlass();return;}base.OnPaint(e);Draw(e.Graphics,false,false);}
    void Draw(Graphics g,bool layered,bool native){
        g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.ScaleTransform(dock.Scale,dock.Scale);
        float width=Width/dock.Scale,height=Height/dock.Scale;var theme=dock.Theme;
        var rect=new RectangleF(.6f,.6f,width-1.2f,height-1.2f);
        using(var path=Island.Round(rect,27)){
            if(layered&&!theme.NativeAcrylic)GlassSurface.Paint(g,path,rect,theme.Background,theme.Border,theme.Opacity,native);
            else{using(var b=new SolidBrush(layered&&native?Color.FromArgb(2,theme.Background):theme.Background))g.FillPath(b,path);using(var p=new Pen(layered?GlassEffect.Rim(theme.Border):theme.Border))g.DrawPath(p,path);}
        }
        dock.Draw(g,status,width,hover,glow);
    }
    void Hover(int next){
        if(next==hoverTarget)return;hoverTarget=next;UiMotion.Cancel(hoverKey);int old=hover;double from=glow;
        if(next>=0&&next!=hover){hover=next;from=0;glow=0;}
        UiMotion.Begin(this,hoverKey,150,t=>{glow=UiMotion.Mix(from,next<0?0:1,UiMotion.Out(t));Invalidate();},delegate{if(next<0&&hover==old)hover=-1;});
    }
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);Hover(dock.Hit(status,e.X/dock.Scale,Width/dock.Scale));}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hover(-1);}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dock.Click(this,status,dock.Hit(status,e.X/dock.Scale,Width/dock.Scale),e.Button);}
    protected override void Dispose(bool disposing){if(disposing){UiMotion.Cancel(hoverKey);if(glass!=null){glass.Dispose();glass=null;}}base.Dispose(disposing);}
}
