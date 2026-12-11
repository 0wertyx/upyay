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

internal enum DockKind { Start, Apps, Sound, Network, Power, Clock, Translator }

internal sealed class DockItem {
    internal DockKind Kind;
    internal int Side; // 0 floating, -1 left of island, 1 right
    internal int X=int.MinValue,Y=int.MinValue;
    internal DockFloat Window;
    internal bool OwnStyle;
    internal int SizePercent=100,Radius=27,Opacity=100,AppCount=6;
    internal Color Background=Color.FromArgb(19,19,19),Border=Color.FromArgb(63,63,63);
    internal int Width {get{return (int)Math.Round(BaseWidth*SizePercent/100.0);}}
    internal int BaseWidth { get { switch(Kind){
        case DockKind.Start:return 60;case DockKind.Apps:return DockAppLayout.Width(AppCount);case DockKind.Sound:return 142;
        case DockKind.Network:return 76;case DockKind.Power:return 84;case DockKind.Translator:return 60;default:return 104;
    } } }
    internal DockItem(DockKind kind){Kind=kind;}
}
internal static class DockAppLayout {
    internal const int Limit=6, Slot=42, Padding=12;
    internal static int Slots(int count){return Math.Max(0,Math.Min(Limit,count))+(count>Limit?1:0);}
    internal static int Width(int count){return count<=0?108:Padding*2+Slots(count)*Slot;}
    internal static float Center(int slot,int count,float width){return (Padding+Slot*(slot+0.5f))*width/Width(count);}
    internal static int Hit(float x,int count,float width){
        if(width<=0||count<=0)return -1;
        float logical=x*Width(count)/width-Padding;
        if(logical<0||logical>=Slots(count)*Slot)return -1;
        return (int)(logical/Slot);
    }
}
internal sealed class DockWindowInfo { internal IntPtr Handle; internal string Title; }
internal sealed class DockApp {
    internal string Key,Name; internal Bitmap Icon;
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
    readonly Dictionary<string,Bitmap> icons=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
    internal List<DockApp> Apps=new List<DockApp>();
    internal OpenApps(){using(var p=Process.GetCurrentProcess())ownPid=p.Id;}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int SHDefExtractIconW(string file,int index,uint flags,out IntPtr large,IntPtr small,uint size);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    private static Bitmap LoadIcon(string path){
        if(!String.IsNullOrEmpty(path)){
            IntPtr handle=IntPtr.Zero;
            try{if(SHDefExtractIconW(path,0,0,out handle,IntPtr.Zero,96)==0&&handle!=IntPtr.Zero){using(var icon=Icon.FromHandle(handle))return icon.ToBitmap();}}catch{}finally{if(handle!=IntPtr.Zero)DestroyIcon(handle);}
            try{using(var icon=Icon.ExtractAssociatedIcon(path)){if(icon!=null)return icon.ToBitmap();}}catch{}
        }
        return SystemIcons.Application.ToBitmap();
    }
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
                Bitmap icon;
                if(!icons.TryGetValue(key,out icon)){icon=LoadIcon(info.Item2);icons[key]=icon;}
                app=new DockApp{Key=key,Name=info.Item1,Icon=icon};result[key]=app;
            }
            app.Windows.Add(new DockWindowInfo{Handle=hwnd,Title=title.ToString()});return true;
        },IntPtr.Zero);
        foreach(string key in new List<string>(icons.Keys))if(!result.ContainsKey(key)){if(icons[key]!=null)icons[key].Dispose();icons.Remove(key);}
        var next=new List<DockApp>();
        // Keep surviving slots in place; only newly opened apps are appended.
        foreach(var oldApp in Apps){DockApp app;if(result.TryGetValue(oldApp.Key,out app)){next.Add(app);result.Remove(oldApp.Key);}}
        var added=new List<DockApp>(result.Values);added.Sort(delegate(DockApp a,DockApp b){return StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);});next.AddRange(added);Apps=next;
    }
    internal static void Activate(IntPtr hwnd){if(!IsWindow(hwnd))return;if(IsIconic(hwnd))ShowWindowAsync(hwnd,9);SetForegroundWindow(hwnd);}
    public void Dispose(){foreach(Bitmap icon in icons.Values)if(icon!=null)icon.Dispose();icons.Clear();Apps.Clear();}
}

// Pure horizontal lane solver. Only two resting Y positions are valid.
internal static class DockEdgeLayout {
    internal static int RowStart(Rectangle bounds,int width,int gap,int alignment){
        int left=bounds.Left+gap,right=Math.Max(left,bounds.Right-gap-width);
        return alignment==0?left:alignment==2?right:Math.Max(left,Math.Min(right,bounds.Left+(bounds.Width-width)/2));
    }
    internal static bool PreferTop(Rectangle work,int pointerY){return pointerY-work.Top<work.Height/2;}
    internal static bool TryPlace(Rectangle work,int width,int height,int desiredX,bool top,int gap,List<Rectangle> obstacles,out Rectangle result){
        result=Rectangle.Empty;
        int min=work.Left+gap,max=work.Right-gap-width;
        if(max<min||work.Height<height+gap*2)return false;
        int y=top?work.Top+gap:work.Bottom-height-gap;
        var candidates=new List<int>{desiredX,min,max};
        foreach(var obstacle in obstacles){candidates.Add(obstacle.Left-gap-width);candidates.Add(obstacle.Right+gap);}
        long best=long.MaxValue;
        foreach(int position in candidates){
            int x=Math.Max(min,Math.Min(max,position));var rect=new Rectangle(x,y,width,height);
            bool collision=false;
            foreach(var obstacle in obstacles){var padded=obstacle;padded.Inflate(gap-1,gap-1);if(rect.IntersectsWith(padded)){collision=true;break;}}
            if(collision)continue;
            long score=Math.Abs((long)x-desiredX);
            if(score<best){best=score;result=rect;}
        }
        return !result.IsEmpty;
    }
}
internal static class DockMotion {
    internal static double Duration(Rectangle from,Rectangle to){
        double dx=(double)to.X-from.X,dy=(double)to.Y-from.Y;
        double distance=Math.Sqrt(dx*dx+dy*dy);
        return Math.Max(280,Math.Min(680,220+14*Math.Sqrt(distance)));
    }
    internal static Rectangle Interpolate(Rectangle a,Rectangle b,double t){
        t=Math.Max(0,Math.Min(1,t));
        return new Rectangle(a.X+(int)Math.Round((b.X-a.X)*t),a.Y+(int)Math.Round((b.Y-a.Y)*t),a.Width+(int)Math.Round((b.Width-a.Width)*t),a.Height+(int)Math.Round((b.Height-a.Height)*t));
    }
}
internal sealed class DockProfile {
    internal AppearanceSettings Theme;
    internal int Alignment=1,IconPercent=100;
    internal bool Top,ShowIndicators=true;
    internal DockProfile(AppearanceSettings initial){Theme=initial.Copy();}
    internal string Serialize(){
        return "dock,"+Alignment+","+(Top?1:0)+","+IconPercent+","+(ShowIndicators?1:0)+","+Theme.Radius+","+Theme.Opacity+","+(Theme.Glass?1:0)+","+(Theme.NativeAcrylic?1:0)+","+Theme.Background.ToArgb()+","+Theme.Border.ToArgb();
    }
    internal bool Read(string[] fields){
        if(fields.Length!=11||fields[0]!="dock")return false;
        int[] v=new int[10];for(int i=0;i<v.Length;i++)if(!int.TryParse(fields[i+1],out v[i]))return false;
        Alignment=Math.Max(0,Math.Min(2,v[0]));Top=v[1]!=0;IconPercent=Math.Max(75,Math.Min(125,v[2]));ShowIndicators=v[3]!=0;
        Theme.Radius=Math.Max(4,Math.Min(27,v[4]));Theme.Opacity=Math.Max(55,Math.Min(100,v[5]));Theme.Glass=v[6]!=0;Theme.NativeAcrylic=Theme.Glass&&v[7]!=0;
        Theme.Background=Color.FromArgb(v[8]);Theme.Border=Color.FromArgb(v[9]);return true;
    }
}
internal sealed class DockManager : IDisposable {
    internal const int Height=54;
    internal readonly DockItem[] Items={new DockItem(DockKind.Start),new DockItem(DockKind.Apps),new DockItem(DockKind.Sound),new DockItem(DockKind.Network),new DockItem(DockKind.Power),new DockItem(DockKind.Clock),new DockItem(DockKind.Translator)};
    readonly Island host;
    readonly float scale;
    readonly DockProfile profile;
    readonly OpenApps apps=new OpenApps();
    readonly Font text=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font tiny=new Font("Segoe UI",10,FontStyle.Regular,GraphicsUnit.Pixel);
    private bool enabled,disposed,network,networkWireless,fullscreen;
    private byte panelAlpha=255;
    internal byte PanelAlpha{get{return panelAlpha;}}
    private bool PanelVisible{get{return !fullscreen&&panelAlpha>0;}}
    private DockItem activeDrag;
    private DockItem hoveredAppItem;
    private int hoveredApp=-1;
    readonly double[] appHoverMotion=new double[DockAppLayout.Limit+1];readonly object appMotionKey=new object();
    private string layoutStamp;
    private readonly HashSet<DockFloat> animating=new HashSet<DockFloat>();
    private FramePump motionPump;
    private readonly List<DockFloat> motionScratch=new List<DockFloat>();
    internal void RegisterMotion(DockFloat window,Rectangle destination){
        animating.Add(window);
        if(motionPump==null)motionPump=new FramePump(host,AdvanceMotion);
        motionPump.Start(DisplayCadence.RefreshRate(Screen.FromRectangle(destination)));
    }
    internal void UnregisterMotion(DockFloat window){animating.Remove(window);if(animating.Count==0&&motionPump!=null)motionPump.Stop();}
    private void AdvanceMotion(){long now=Stopwatch.GetTimestamp();motionScratch.Clear();motionScratch.AddRange(animating);foreach(var window in motionScratch)if(animating.Contains(window))window.Animate(now);}
    private void StopMotion(){foreach(var window in new List<DockFloat>(animating))window.AbortSnap();if(motionPump!=null){motionPump.Dispose();motionPump=null;}animating.Clear();}
    private int battery=-1;
    private bool charging;
    internal bool Dragging {get{return activeDrag!=null;}}
    internal bool Enabled{get{return enabled;}}
    internal bool Attached(DockKind kind){return enabled&&Items[(int)kind].Side!=0;}
    internal int Volume{get;private set;}
    internal void UpdateVolume(){Volume=AudioControls.GetMaster();}
    internal float Scale{get{return scale;}}
    internal AppearanceSettings Theme{get{return profile.Theme;}}
    private static string PathName{get{return ProfileStorage.FileFor("modules.txt");}}
    internal DockManager(Island host,float scale){this.host=host;this.scale=scale;profile=new DockProfile(host.DockTheme);Load();}
    int Px(int n){return (int)Math.Round(n*scale);}
    internal int WidthOf(int side){int width=0;if(enabled)foreach(var m in Items)if(m.Side==side)width+=m.Width;return width;}
    internal int LeftWidth{get{return WidthOf(-1);}}
    internal int RightWidth{get{return WidthOf(1);}}
    internal int TotalWidth{get{return LeftWidth+348+RightWidth;}}
    internal void Start(){if(enabled){NormalizeAttached();Refresh();ShowFloating();Save();host.RelayoutDock();}}
    internal void Toggle(){SetEnabled(!enabled);}
    internal void SetEnabled(bool value){
        enabled=value;activeDrag=null;layoutStamp=null;
        if(!enabled){foreach(var m in Items)if(m.Window!=null){m.Window.AbortSnap();m.Window.Hide();}apps.Dispose();StopMotion();}
        else{NormalizeAttached();Refresh();ShowFloating();}
        Save();host.RelayoutDock();
    }
    internal void Reset(){
        activeDrag=null;ReleaseAttachedForMotion();
        foreach(var m in Items){m.Side=0;m.X=m.Y=int.MinValue;if(m.Window!=null)m.Window.AbortSnap();}
        if(enabled)ShowFloating(true);Save();host.RelayoutDock();
    }
    private void NormalizeAttached(){
        while(TotalWidth*scale>Screen.PrimaryScreen.Bounds.Width-16){
            DockItem item=null;foreach(var m in Items)if(m.Side!=0)item=m;
            if(item==null)break;item.Side=0;item.X=item.Y=int.MinValue;
        }
    }
    internal void ShowSettings(){
        using(var dialog=new PillWindow("Custom dock",new Size(520,634))){
            dialog.Header("Settings · Dock",520);
            dialog.LabelAt("Your own bar: drag pills to move or merge them. Layout is independent of the Windows taskbar.",20,64,480,48,true);
            PillButton toggle=null,top=null,bottom=null,indicator=null;Label iconValue=null;
            var alignment=new PillButton[3];
            Action refresh=delegate{
                toggle.Text=enabled?"Dock: ON":"Dock: OFF";toggle.Selected=enabled;
                top.Selected=profile.Top;bottom.Selected=!profile.Top;indicator.Text="Indicators: "+(profile.ShowIndicators?"ON":"OFF");indicator.Selected=profile.ShowIndicators;
                iconValue.Text=profile.IconPercent+"%";for(int n=0;n<3;n++)alignment[n].Selected=profile.Alignment==n;
            };
            toggle=dialog.Pill("",20,120,234,41,delegate{Toggle();refresh();});
            dialog.Pill("Reset positions",266,120,234,41,delegate{Reset();refresh();});
            dialog.LabelAt("Arrange dock at edge",20,170,480,25,true);
            top=dialog.Pill("Top",20,197,234,38,delegate{MoveAll(true);refresh();});
            bottom=dialog.Pill("Bottom",266,197,234,38,delegate{MoveAll(false);refresh();});
            dialog.LabelAt("Horizontal alignment",20,246,480,25,true);
            string[] labels={"Left","Center","Right"};
            for(int n=0;n<3;n++){int value=n;alignment[n]=dialog.Pill(labels[n],20+n*162,274,156,38,delegate{profile.Alignment=value;MoveAll(profile.Top);refresh();});}
            dialog.LabelAt("App icon size",20,324,111,35);
            iconValue=dialog.LabelAt("",266,324,55,34);
            dialog.Slider(132,324,130,34,75,125,profile.IconPercent,n=>{profile.IconPercent=n;Save();ForegroundChanged();host.Invalidate();refresh();});
            indicator=dialog.Pill("",325,324,175,34,delegate{profile.ShowIndicators=!profile.ShowIndicators;Save();ForegroundChanged();host.Invalidate();refresh();});
            dialog.LabelAt("Individual pill styles",20,371,480,24,true);
            for(int n=0;n<Items.Length;n++){var item=Items[n];dialog.Pill(item.Kind.ToString()+" · style",20+(n%3)*162,400+(n/3)*44,156,38,delegate{EditStyle(item);});}
            dialog.Pill("Dock color & glass",20,537,480,39,ShowDockAppearance);
            dialog.LabelAt("Attached pills share the island surface; detached pills use this dock profile.",20,583,480,38,true);
            refresh();dialog.ShowDialog();
        }
    }
    internal void ShowDockAppearance(){
        using(var dialog=new PillWindow("Dock appearance",new Size(510,410))){
            dialog.Header("Settings · Glass",510);
            dialog.LabelAt("Independent floating appearance, saved in the upyay profile.",20,64,470,40,true);
            var theme=profile.Theme.Copy();bool dirty=false,ready=false;var autosave=new Timer{Interval=300};Action schedule=delegate{if(!ready)return;dirty=true;autosave.Stop();autosave.Start();};PillButton glassButton=null;Label radiusLabel=null,opacityLabel=null;PillSlider radiusSlider=null,opacitySlider=null;
            Action refresh=delegate{
                glassButton.Text=!theme.Glass?"Glass: OFF":theme.NativeAcrylic?"Glass: Acrylic":"Glass: Stable pill";glassButton.Selected=theme.Glass;
                radiusSlider.Value=theme.Radius;opacitySlider.Value=theme.Opacity;radiusLabel.Text=theme.Glass&&!theme.NativeAcrylic?"Pill":theme.Radius+" px";
                opacityLabel.Text=theme.Opacity+"%";schedule();
            };
            glassButton=dialog.Pill("",20,112,470,39,delegate{if(!theme.Glass){theme.Glass=true;theme.NativeAcrylic=false;}else if(!theme.NativeAcrylic)theme.NativeAcrylic=true;else{theme.Glass=false;theme.NativeAcrylic=false;}refresh();});
            dialog.LabelAt("Corner radius",20,163,150,35);
            radiusLabel=dialog.LabelAt("",407,163,83,35);radiusSlider=dialog.Slider(175,163,222,35,4,27,theme.Radius,n=>{theme.Radius=n;refresh();});
            dialog.LabelAt("Opacity / tint",20,205,150,35);
            opacityLabel=dialog.LabelAt("",407,205,83,35);opacitySlider=dialog.Slider(175,205,222,35,55,100,theme.Opacity,n=>{theme.Opacity=n;refresh();});
            dialog.LabelAt("Background",20,249,150,35);dialog.LabelAt("Edge highlight",20,290,150,35);
            var bg=new TextBox{BorderStyle=BorderStyle.None,BackColor=PillButton.Surface,ForeColor=PillButton.White,TextAlign=HorizontalAlignment.Center,MaxLength=7,Text=Hex(theme.Background)};
            var line=new TextBox{BorderStyle=BorderStyle.None,BackColor=PillButton.Surface,ForeColor=PillButton.White,TextAlign=HorizontalAlignment.Center,MaxLength=7,Text=Hex(theme.Border)};
            bg.SetBounds(175,256,110,24);line.SetBounds(175,297,110,24);dialog.Controls.Add(bg);dialog.Controls.Add(line);
            Color[] back={Color.FromArgb(9,9,10),Color.FromArgb(35,35,38),Color.FromArgb(35,22,54)};
            Color[] edges={Color.FromArgb(63,63,63),Color.FromArgb(220,220,224),Color.FromArgb(156,119,255)};
            for(int n=0;n<3;n++){Color c=back[n],e=edges[n];var q=dialog.Pill("",298+n*54,249,46,35,delegate{bg.Text=Hex(c);});q.FillColor=c;var p=dialog.Pill("",298+n*54,290,46,35,delegate{line.Text=Hex(e);});p.FillColor=e;}
            var state=dialog.LabelAt("",20,329,470,28,true);
            dialog.Pill("Copy island theme",20,361,210,39,delegate{theme=host.DockTheme.Copy();bg.Text=Hex(theme.Background);line.Text=Hex(theme.Border);refresh();});
            Action save=delegate{
                Color nextBg,nextBorder;if(!ParseHex(bg.Text,out nextBg)||!ParseHex(line.Text,out nextBorder)||nextBg.GetBrightness()>0.45f){state.Text="Use a dark #RRGGBB background and valid edge color.";return;}
                theme.Background=nextBg;theme.Border=nextBorder;var previous=profile.Theme;profile.Theme=theme;
                if(!Save()){profile.Theme=previous;state.Text="Could not save dock settings.";return;}
                dirty=false;UpdateTheme();host.Invalidate();state.Text="Saved automatically.";
            };
            dialog.Pill("Done",240,361,250,39,delegate{if(dirty)save();dialog.Dismiss();},true);
            refresh();ready=true;bg.TextChanged+=delegate{schedule();};line.TextChanged+=delegate{schedule();};
            autosave.Tick+=delegate{autosave.Stop();if(dirty)save();};dialog.FormClosing+=delegate{if(dirty)save();autosave.Stop();};dialog.Disposed+=delegate{autosave.Dispose();};dialog.ShowDialog();
        }
    }
    private void Load(){
        try{foreach(string line in File.ReadAllLines(PathName)){
            var fields=line.Split(',');
            if(fields.Length==2&&fields[0]=="enabled"){enabled=fields[1]=="1";continue;}
            if(fields[0]=="dock"){profile.Read(fields);continue;}
            int kind,side,x,y;
            if(fields.Length<4||!int.TryParse(fields[0],out kind)||!int.TryParse(fields[1],out side)||!int.TryParse(fields[2],out x)||!int.TryParse(fields[3],out y)||kind<0||kind>=Items.Length)continue;
            var m=Items[kind];m.Side=Math.Max(-1,Math.Min(1,side));m.X=x;m.Y=y;
            if(fields.Length==10){int n;m.OwnStyle=fields[4]=="1";if(int.TryParse(fields[5],out n))m.SizePercent=Math.Max(80,Math.Min(125,n));if(int.TryParse(fields[6],out n))m.Radius=Math.Max(4,Math.Min(27,n));if(int.TryParse(fields[7],out n))m.Opacity=Math.Max(55,Math.Min(100,n));if(int.TryParse(fields[8],out n))m.Background=Color.FromArgb(n);if(int.TryParse(fields[9],out n))m.Border=Color.FromArgb(n);}
        }}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private bool Save(){
        try{Directory.CreateDirectory(Path.GetDirectoryName(PathName));var lines=new List<string>{"enabled,"+(enabled?"1":"0"),profile.Serialize()};
            foreach(var m in Items)lines.Add(((int)m.Kind)+","+m.Side+","+m.X+","+m.Y+","+(m.OwnStyle?"1":"0")+","+m.SizePercent+","+m.Radius+","+m.Opacity+","+m.Background.ToArgb()+","+m.Border.ToArgb());return ProfileStorage.WriteLines(PathName,lines.ToArray());
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    private Rectangle Initial(DockItem m){
        var work=Screen.PrimaryScreen.Bounds;int total=0,before=0;foreach(var item in Items){if((int)item.Kind<(int)m.Kind)before+=Px(item.Width)+EdgeGap;total+=Px(item.Width)+EdgeGap;}
        int x=DockEdgeLayout.RowStart(work,total-EdgeGap,EdgeGap,profile.Alignment)+before;
        return new Rectangle(x,profile.Top?work.Top+EdgeGap:work.Bottom-Px(Height)-EdgeGap,Px(m.Width),Px(Height));
    }
    private int EdgeGap{get{return Math.Max(3,Px(8));}}
    private Rectangle Preferred(DockItem item){
        if(item.X==int.MinValue)return Initial(item);
        return new Rectangle(item.X,item.Y,Px(item.Width),Px(Height));
    }
    private List<Rectangle> Obstacles(DockItem except){
        var list=new List<Rectangle>{host.DockTargetBounds};
        foreach(var item in Items)if(item!=except&&item.Side==0&&item.Window!=null&&!item.Window.IsDisposed&&item.X!=int.MinValue){
            // Saved resting coordinates, not transient animation coordinates.
            list.Add(new Rectangle(item.X,item.Y,Px(item.Width),Px(Height)));
        }
        return list;
    }
    private Rectangle Place(DockItem item,Rectangle desired,Screen screen,bool top,List<Rectangle> obstacles){
        Rectangle r;int w=Px(item.Width),h=Px(Height),gap=EdgeGap;
        if(DockEdgeLayout.TryPlace(screen.Bounds,w,h,desired.X,top,gap,obstacles,out r))return r;
        if(DockEdgeLayout.TryPlace(screen.Bounds,w,h,desired.X,!top,gap,obstacles,out r))return r;
        foreach(var other in Screen.AllScreens){if(other.DeviceName==screen.DeviceName)continue;int x=other.Bounds.Left+(other.Bounds.Width-w)/2;
            if(DockEdgeLayout.TryPlace(other.Bounds,w,h,x,top,gap,obstacles,out r)||DockEdgeLayout.TryPlace(other.Bounds,w,h,x,!top,gap,obstacles,out r))return r;
        }
        // Unusually tiny work areas cannot fit all modules. Still respect the edge.
        var area=screen.Bounds;int fallbackX=Math.Max(area.Left,Math.Min(desired.X,area.Right-w));
        return new Rectangle(fallbackX,top?area.Top:area.Bottom-h,w,h);
    }
    private DockFloat EnsureWindow(DockItem m){
        if(m.Window==null||m.Window.IsDisposed){m.Window=new DockFloat(this,m);m.Window.TopMost=host.TopMost;}
        return m.Window;
    }
    private void Remember(DockItem item,Rectangle bounds){item.X=bounds.X;item.Y=bounds.Y;}
    private string LayoutStamp(){
        var b=new StringBuilder();foreach(var display in Screen.AllScreens){b.Append(display.DeviceName).Append(display.Bounds);}
        b.Append(host.DockTargetBounds);return b.ToString();
    }
    private void ShowFloating(bool animate=false){
        var obstacles=new List<Rectangle>{host.DockTargetBounds};
        foreach(var m in Items){
            if(m.Side!=0){if(m.Window!=null)m.Window.Hide();continue;}
            var w=EnsureWindow(m);Rectangle desired=Preferred(m);var screen=Screen.FromRectangle(desired);
            bool top=DockEdgeLayout.PreferTop(screen.Bounds,desired.Top+desired.Height/2);
            Rectangle r=Place(m,desired,screen,top,obstacles);
            Remember(m,r);obstacles.Add(r);w.ApplyTheme();
            if(animate&&w.Visible&&!fullscreen&&w.Bounds!=r)w.Snap(r,null);
            else {w.AbortSnap();w.Bounds=r;}
            if(!PanelVisible)w.Hide();else if(!w.Visible)w.Show();
        }
        layoutStamp=LayoutStamp();
    }
    private void ReleaseAttachedForMotion(){
        if(!enabled)return;
        var starts=new Dictionary<DockItem,Rectangle>();var origin=host.Visible?host.Bounds:host.DockTargetBounds;
        foreach(var m in Items)if(m.Side!=0){var r=AttachedRect(m);starts[m]=new Rectangle(origin.Left+(int)Math.Round(r.X*scale),origin.Top+(int)Math.Round(r.Y*scale),Px(m.Width),Px(Height));}
        foreach(var entry in starts){var m=entry.Key;m.Side=0;var w=EnsureWindow(m);w.AbortSnap();w.Bounds=entry.Value;w.ApplyTheme();if(PanelVisible&&!w.Visible)w.Show();}
        if(starts.Count>0)host.RelayoutDock();
    }
    private void MoveAll(bool top){
        activeDrag=null;profile.Top=top;ReleaseAttachedForMotion();
        foreach(var m in Items){if(m.Window!=null)m.Window.AbortSnap();m.Side=0;var r=Initial(m);Remember(m,r);}
        if(enabled){ShowFloating(true);host.RelayoutDock();}Save();
    }
    internal void UpdateTheme(){if(!enabled)return;foreach(var m in Items)if(m.Window!=null&&!m.Window.IsDisposed)m.Window.ApplyTheme();}
    internal void SetFullscreen(bool hide){fullscreen=hide;SyncVisibility();}
    internal bool PointerOver(Point point){if(!enabled||!PanelVisible)return false;foreach(var m in Items)if(m.Side==0&&m.Window!=null&&m.Window.Visible&&m.Window.Bounds.Contains(point))return true;return false;}
    internal void SetPanelReveal(byte alpha){if(panelAlpha==alpha)return;bool was=PanelVisible;panelAlpha=alpha;if(was!=PanelVisible)SyncVisibility();if(enabled)foreach(var m in Items)if(m.Side==0&&m.Window!=null&&m.Window.Visible)m.Window.ApplyReveal();}
    private void SyncVisibility(){
        if(!enabled||Dragging)return;
        foreach(var m in Items)if(m.Side==0&&m.Window!=null&&!m.Window.IsDisposed){if(!PanelVisible)m.Window.Hide();else if(!m.Window.Visible){m.Window.ApplyReveal();m.Window.Show();}}
    }
    internal void ApplyTopMost(bool value){foreach(var m in Items)if(m.Window!=null&&!m.Window.IsDisposed)m.Window.SetTopMost(value);}
    internal void EnsureOrder(IntPtr foreground){foreach(var m in Items)if(m.Side==0&&m.Window!=null&&!m.Window.IsDisposed)m.Window.EnsureOrder(foreground);}
    internal void RefreshVisibleLayers(){foreach(var m in Items)if(m.Side==0&&m.Window!=null&&!m.Window.IsDisposed&&m.Window.Visible)m.Window.RefreshLayer();}
    internal void ForegroundChanged(){var m=Items[(int)DockKind.Apps];if(m.Window!=null&&m.Window.Visible)m.Window.Invalidate();}
    private bool PointerHeld(){if(host.DockPointerHeld||Dragging||animating.Count>0)return true;foreach(var m in Items)if(m.Window!=null&&m.Window.PointerHeld)return true;return false;}
    internal void HoverAttached(PointF p){var item=HitAttached(p);if(item!=null&&item.Kind==DockKind.Apps)Hover(item,p.X-AttachedRect(item).X);else ClearHover(null);}
    internal void Hover(DockItem item,float x){if(item.Kind!=DockKind.Apps)return;int n=DockAppLayout.Hit(x,apps.Apps.Count,item.Width);if(n==hoveredApp&&hoveredAppItem==item)return;hoveredAppItem=item;hoveredApp=n;AnimateAppHover(item,n);}
    internal void ClearHover(DockItem item){if(hoveredAppItem==null||(item!=null&&item!=hoveredAppItem))return;var old=hoveredAppItem;hoveredAppItem=null;hoveredApp=-1;AnimateAppHover(old,-1);}
    void AnimateAppHover(DockItem item,int target){
        var from=(double[])appHoverMotion.Clone();Control owner=item.Side!=0?(Control)host:item.Window;
        if(owner==null){Array.Clear(appHoverMotion,0,appHoverMotion.Length);return;}
        UiMotion.Begin(owner,appMotionKey,155,t=>{double u=UiMotion.Out(t);for(int j=0;j<appHoverMotion.Length;j++)appHoverMotion[j]=UiMotion.Mix(from[j],j==target?1:0,u);InvalidateApp(item);});
    }
    private void InvalidateApp(DockItem item){if(item.Side!=0)host.Invalidate();else if(item.Window!=null&&item.Window.Visible)item.Window.Invalidate();}
    internal void Refresh(){
        if(!enabled)return;
        UpdateVolume();
        if(!Dragging&&layoutStamp!=null&&layoutStamp!=LayoutStamp()){NormalizeAttached();ShowFloating(true);host.RelayoutDock();Save();}
        if(!PointerHeld()){
            apps.Refresh();
            var appItem=Items[(int)DockKind.Apps];int count=apps.Apps.Count,previousWidth=appItem.Width;
            appItem.AppCount=count;
            if(previousWidth!=appItem.Width){ClearHover(null);NormalizeAttached();ShowFloating(true);host.RelayoutDock();Save();}
        }
        try{
            network=NetworkInterface.GetIsNetworkAvailable();networkWireless=false;
            if(network)foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())if(nic.OperationalStatus==OperationalStatus.Up&&nic.NetworkInterfaceType==NetworkInterfaceType.Wireless80211){networkWireless=true;break;}
        }catch{network=false;networkWireless=false;}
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
    internal void BeginDrag(DockItem item){
        if(activeDrag!=null&&activeDrag!=item){var previous=activeDrag;if(previous.Window!=null)previous.Window.AbortSnap();CancelDrag(previous);}
        ClearHover(null);activeDrag=item;host.RevealForDock();
    }
    internal void DetachForDrag(DockItem m,Point cursor,Point grab){
        BeginDrag(m);m.Side=0;var w=EnsureWindow(m);
        w.Bounds=new Rectangle(cursor.X-grab.X,cursor.Y-grab.Y,Px(m.Width),Px(Height));w.ApplyTheme();if(!w.Visible)w.Show();
        host.RelayoutDock();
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
            w.Snap(destination,delegate{
                m.Side=side;w.Hide();activeDrag=null;host.RelayoutDock();
                ShowFloating(true);Save();SyncVisibility();
            });
        }else{
            var screen=Screen.FromPoint(cursor);bool top=DockEdgeLayout.PreferTop(screen.Bounds,cursor.Y);
            Rectangle destination=Place(m,w.Bounds,screen,top,Obstacles(m));
            w.Snap(destination,delegate{Remember(m,destination);activeDrag=null;layoutStamp=LayoutStamp();Save();host.RelayoutDock();SyncVisibility();});
        }
    }
    internal void CancelDrag(DockItem m){
        if(m.Window!=null){
            var bounds=m.Window.Bounds;var screen=Screen.FromRectangle(bounds);
            var position=Place(m,bounds,screen,DockEdgeLayout.PreferTop(screen.Bounds,bounds.Top+bounds.Height/2),Obstacles(m));
            m.Window.Bounds=position;Remember(m,position);
        }
        if(activeDrag==m)activeDrag=null;layoutStamp=LayoutStamp();Save();host.RelayoutDock();SyncVisibility();
    }
    internal void Menu(DockItem item,Point at){
        if(item.Side==0)return;
        var menu=new IslandMenu(scale,null);
        if(item.Side!=0)menu.Add("Detach module",false,delegate{item.Side=0;item.X=item.Y=int.MinValue;ShowFloating();Save();host.RelayoutDock();});
        menu.OpenAt(at,MenuTheme(item));
    }
    private void EditStyle(DockItem item){
        using(var dialog=new PillWindow(item.Kind+" · style",new Size(510,450))){
            dialog.Header(item.Kind+" · style",510);
            dialog.LabelAt("Floating appearance. Glass follows dock profile; attached pills inherit the island surface.",20,65,470,40,true);
            int size=item.SizePercent, radius=item.OwnStyle?item.Radius:Theme.Radius, opacity=item.OwnStyle?item.Opacity:Theme.Opacity;
            bool dirty=false;var autosave=new Timer{Interval=300};Action schedule=delegate{dirty=true;autosave.Stop();autosave.Start();};
            Color bg=item.OwnStyle?item.Background:Theme.Background,line=item.OwnStyle?item.Border:Theme.Border;
            var sizeLabel=dialog.LabelAt(size+"%",407,117,83,35);
            var radiusLabel=dialog.LabelAt(radius+" px",407,164,83,35);
            var opacityLabel=dialog.LabelAt(opacity+"%",407,211,83,35);
            dialog.LabelAt("Width",20,117,150,35);dialog.LabelAt("Corners",20,164,150,35);dialog.LabelAt("Opacity",20,211,150,35);
            dialog.Slider(175,117,222,35,80,125,size,n=>{size=n;sizeLabel.Text=n+"%";schedule();});
            dialog.Slider(175,164,222,35,4,27,radius,n=>{radius=n;radiusLabel.Text=n+" px";schedule();});
            dialog.Slider(175,211,222,35,55,100,opacity,n=>{opacity=n;opacityLabel.Text=n+"%";schedule();});
            dialog.LabelAt("Background",20,260,150,35);dialog.LabelAt("Border",20,307,150,35);
            var bgHex=new TextBox{BorderStyle=BorderStyle.None,BackColor=PillButton.Surface,ForeColor=PillButton.White,TextAlign=HorizontalAlignment.Center,MaxLength=7,Text=Hex(bg)};
            var lineHex=new TextBox{BorderStyle=BorderStyle.None,BackColor=PillButton.Surface,ForeColor=PillButton.White,TextAlign=HorizontalAlignment.Center,MaxLength=7,Text=Hex(line)};
            bgHex.SetBounds(175,267,110,24);lineHex.SetBounds(175,314,110,24);dialog.Controls.Add(bgHex);dialog.Controls.Add(lineHex);
            Color[] back={Color.FromArgb(9,9,10),Color.FromArgb(35,35,38),Color.FromArgb(35,22,54)};
            Color[] borders={Color.FromArgb(63,63,63),Color.FromArgb(200,200,200),Color.FromArgb(157,112,248)};
            for(int n=0;n<3;n++){Color c=back[n],b=borders[n];var a=dialog.Pill("",298+n*54,260,46,35,delegate{bgHex.Text=Hex(c);});a.FillColor=c;a.AccessibleName=Hex(c);var p=dialog.Pill("",298+n*54,307,46,35,delegate{lineHex.Text=Hex(b);});p.FillColor=b;p.AccessibleName=Hex(b);}
            var message=dialog.LabelAt("",20,351,470,27,true);
            dialog.Pill("Use dock theme",20,393,210,39,delegate{dirty=false;autosave.Stop();item.OwnStyle=false;item.SizePercent=100;ApplyStyle(item);dialog.Dismiss();});
            Action save=delegate{
                Color nextBg,nextBorder;
                if(!ParseHex(bgHex.Text,out nextBg)||!ParseHex(lineHex.Text,out nextBorder)||nextBg.GetBrightness()>0.45f){message.Text="Use valid #RRGGBB and a dark background.";return;}
                int width=(int)Math.Round(item.BaseWidth*size/100.0);
                if(enabled&&item.Side!=0&&(TotalWidth-item.Width+width)*scale>Screen.PrimaryScreen.Bounds.Width-16){message.Text="Not enough room on the island.";return;}
                item.OwnStyle=true;item.SizePercent=size;item.Radius=radius;item.Opacity=opacity;item.Background=nextBg;item.Border=nextBorder;dirty=false;ApplyStyle(item);message.Text="Saved automatically.";
            };
            dialog.Pill("Done",244,393,246,39,delegate{if(dirty)save();dialog.Dismiss();},true);
            bgHex.TextChanged+=delegate{schedule();};lineHex.TextChanged+=delegate{schedule();};autosave.Tick+=delegate{autosave.Stop();if(dirty)save();};dialog.FormClosing+=delegate{if(dirty)save();autosave.Stop();};dialog.Disposed+=delegate{autosave.Dispose();};dialog.ShowDialog();
        }
    }
    private static string Hex(Color c){return String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}
    private static bool ParseHex(string s,out Color color){int n;color=Color.Black;if(s.Length!=7||s[0]!='#'||!Int32.TryParse(s.Substring(1),System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out n))return false;color=Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255);return true;}
    private void ApplyStyle(DockItem item){
        if(enabled){NormalizeAttached();ShowFloating(true);host.RelayoutDock();}Save();
    }
    private static void DrawText(Graphics g,string s,Font f,Color color,RectangleF r){
        using(var b=new SolidBrush(color))using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})g.DrawString(s,f,b,r,format);
    }
    private static void Bubble(Graphics g,RectangleF r,Color color){using(var p=Island.Round(r,r.Height/2))using(var b=new SolidBrush(color))g.FillPath(b,p);}
    internal void Draw(Graphics g,DockItem item,RectangleF box){
        var state=g.Save();g.TranslateTransform(box.X,box.Y);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float width=box.Width,ratio=width/item.BaseWidth;
        Color white=Color.FromArgb(246,246,248), muted=Color.FromArgb(207,207,212),chip=Color.FromArgb(32,255,255,255);
        switch(item.Kind){
        case DockKind.Start:SystemGlyph.Draw(g,SystemGlyph.Apps,width/2,Height/2,21,21,white);break;
        case DockKind.Translator:SystemGlyph.Draw(g,SystemGlyph.Characters,width/2,Height/2,23,23,white);break;
        case DockKind.Apps:
            int count=Math.Min(DockAppLayout.Limit,apps.Apps.Count);IntPtr foreground=host.ActiveAppWindow;
            if(count==0)DrawText(g,"No open apps",tiny,muted,new RectangleF(4,0,width-8,Height));
            for(int i=0;i<DockAppLayout.Slots(apps.Apps.Count);i++){
                float center=DockAppLayout.Center(i,apps.Apps.Count,width),slotWidth=DockAppLayout.Slot*ratio;
                bool overflow=i>=count,active=!overflow&&apps.Apps[i].Windows.Exists(v=>v.Handle==foreground);
                float hover=(float)appHoverMotion[i];
                if(active||hover>.005f)Bubble(g,new RectangleF(center-slotWidth/2+2,5,slotWidth-4,44),Color.FromArgb(Math.Min(86,(active?50:0)+(int)(hover*36)),255,255,255));
                if(overflow){SystemGlyph.Draw(g,SystemGlyph.More,center,27,19,10,white);continue;}
                var app=apps.Apps[i];float size=Math.Min(30*profile.IconPercent/100f+hover*4,Math.Min(38,slotWidth-4));
                g.DrawImage(app.Icon,new RectangleF(center-size/2,23-size/2-hover*1.5f,size,size),new RectangleF(0,0,app.Icon.Width,app.Icon.Height),GraphicsUnit.Pixel);
                float indicator=active?17:app.Windows.Count>1?10:4;
                if(profile.ShowIndicators)Bubble(g,new RectangleF(center-indicator/2,43,indicator,active?3:2.5f),active?white:Color.FromArgb(195,195,200));
            }break;
        case DockKind.Sound:
            float track=width-55;Bubble(g,new RectangleF(9,24,track,6),Color.FromArgb(65,65,70));if(Volume>0)Bubble(g,new RectangleF(9,24,track*Volume/100f,6),white);DrawText(g,Volume<0?"—":Volume+"%",text,white,new RectangleF(width-43,3,39,35));SystemGlyph.Draw(g,SystemGlyph.ChevronDown,width/2,42,12,8,muted);break;
        case DockKind.Network:
            int icon=network?(networkWireless?SystemGlyph.Wifi:SystemGlyph.Ethernet):SystemGlyph.Offline;
            SystemGlyph.Draw(g,icon,width/2,19,23,21,network?white:muted);
            DrawText(g,network?"Connected":"Offline",tiny,network?white:muted,new RectangleF(2,34,width-4,15));break;
        case DockKind.Power:
            SystemGlyph.Draw(g,SystemGlyph.Battery(battery,charging),width/2,17,29,17,white);
            DrawText(g,battery<0?"—":battery+"%",text,white,new RectangleF(0,26,width,23));break;
        case DockKind.Clock:
            DrawText(g,DateTime.Now.ToString("HH:mm"),text,white,new RectangleF(0,5,width,25));DrawText(g,DateTime.Now.ToString("dd MMM"),tiny,muted,new RectangleF(0,28,width,20));break;
        }
        g.Restore(state);
    }
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    static void Key(byte key){keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);}
    static void Open(string uri){try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}catch{}}
    Rectangle MenuAnchor(DockItem item){if(item.Side==0&&item.Window!=null&&!item.Window.IsDisposed)return item.Window.Bounds;var r=AttachedRect(item);return host.DockAnchor(r);}
    AppearanceSettings MenuTheme(DockItem item){var skin=(item.Side==0?Theme:host.DockTheme).Copy();if(item.Side==0&&item.OwnStyle){skin.Background=item.Background;skin.Border=item.Border;skin.Opacity=item.Opacity;skin.Radius=item.Radius;}return skin;}
    internal void Click(DockItem m,float x){
        float rawX=x;x=x*m.BaseWidth/m.Width;
        switch(m.Kind){
        case DockKind.Start:host.ShowQuick(DockKind.Start,MenuAnchor(m),MenuTheme(m));break;
        case DockKind.Apps:
            int i=DockAppLayout.Hit(rawX,apps.Apps.Count,m.Width);
            if(i==DockAppLayout.Limit&&apps.Apps.Count>DockAppLayout.Limit){ShowApps(null,m);break;}
            if(i>=0&&i<Math.Min(DockAppLayout.Limit,apps.Apps.Count)){
                var group=apps.Apps[i];if(group.Windows.Count==1)OpenApps.Activate(group.Windows[0].Handle);else ShowApps(group,m);
            }break;
        case DockKind.Sound:host.ShowQuick(DockKind.Sound,MenuAnchor(m),MenuTheme(m));break;
        case DockKind.Network:host.ShowQuick(DockKind.Network,MenuAnchor(m),MenuTheme(m));break;
        case DockKind.Power:host.ShowQuick(DockKind.Power,MenuAnchor(m),MenuTheme(m));break;
        case DockKind.Clock:host.ShowQuick(DockKind.Clock,MenuAnchor(m),MenuTheme(m));break;
        case DockKind.Translator:host.ShowQuick(DockKind.Translator,MenuAnchor(m),MenuTheme(m));break;
        }
    }
    private void ShowApps(DockApp selected,DockItem item){
        var entries=new List<Tuple<string,IntPtr>>();
        foreach(var app in apps.Apps){if(selected!=null&&selected.Key!=app.Key)continue;foreach(var w in app.Windows)entries.Add(Tuple.Create(w.Title,w.Handle));}
        using(var dialog=new QuickPanel("Open windows",new Size(460,435),Cursor.Position)){
            dialog.Attach(MenuAnchor(item),MenuTheme(item));
            IntPtr target=IntPtr.Zero;int page=0;var rows=new PillButton[7];Action update=delegate{for(int j=0;j<rows.Length;j++){int pos=page*7+j;rows[j].Visible=pos<entries.Count;if(pos<entries.Count)rows[j].Text=entries[pos].Item1;}};
            for(int j=0;j<rows.Length;j++){int slot=j;rows[j]=dialog.Pill("",20,62+j*45,420,39,delegate{int pos=page*7+slot;if(pos<entries.Count){target=entries[pos].Item2;dialog.DialogResult=DialogResult.OK;}});rows[j].TextAlign=ContentAlignment.MiddleLeft;}
            dialog.Pill("‹ Previous",20,390,205,35,delegate{page=Math.Max(0,page-1);update();});dialog.Pill("Next ›",235,390,205,35,delegate{if((page+1)*7<entries.Count)page++;update();});update();
            if(dialog.ShowDialog()==DialogResult.OK&&target!=IntPtr.Zero)OpenApps.Activate(target);
        }
    }
    public void Dispose(){if(disposed)return;disposed=true;UiMotion.Cancel(appMotionKey);StopMotion();foreach(var m in Items)if(m.Window!=null)m.Window.Dispose();apps.Dispose();text.Dispose();tiny.Dispose();}
}

internal sealed class DockFloat:Form {
    readonly DockManager manager;readonly DockItem item;
    long motionStarted;double motionDuration;
    bool animating;
    private bool glassReady,applyingGlass;
    private GlassLayer glass;
    Point pressed,grab;bool held,drag;
    Rectangle start,target;Action done;
    internal DockFloat(DockManager manager,DockItem item){
        this.manager=manager;this.item=item;Text="upyay · "+item.Kind;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;Cursor=Cursors.Hand;
        BackColor=Color.FromArgb(15,15,15);
        Size=new Size((int)Math.Round(item.Width*manager.Scale),(int)Math.Round(DockManager.Height*manager.Scale));
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    internal bool PointerHeld{get{return held;}}
    internal void SetTopMost(bool value){TopMost=value;SyncGlass();}
    internal void EnsureOrder(IntPtr foreground){if(WindowOrder.Raise(this,foreground))SyncGlass();}
    internal void RefreshLayer(){if(!Visible||IsDisposed)return;if(glass!=null&&glass.Active){SyncGlass();RenderGlass();}else{Invalidate();Update();}}
    internal void ApplyTheme(){
        if(applyingGlass)return;applyingGlass=true;glassReady=true;
        try{if(glass==null)glass=new GlassLayer(this,UpdateShape);glass.Configure(manager.Theme.Glass,item.OwnStyle?item.Opacity:manager.Theme.Opacity,manager.Theme.NativeAcrylic);}
        finally{applyingGlass=false;}
        UpdateShape();ApplyReveal();
    }
    internal void ApplyReveal(){if(glass==null||!glass.Active)Opacity=(item.OwnStyle?item.Opacity:manager.Theme.Opacity)/100.0*manager.PanelAlpha/255.0;else if(!Visible)return;Invalidate();}
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(glassReady&&!applyingGlass)ApplyTheme();}
    protected override void OnPaintBackground(PaintEventArgs e){if(glass==null||!glass.Active)base.OnPaintBackground(e);}
    private void SyncGlass(){if(glass!=null)glass.Sync(Bounds,Rectangle.Empty,PanelRadius*manager.Scale,manager.PanelAlpha);}
    private void RenderGlass(){if(glass==null||!glass.Active)return;glass.Present(delegate(Graphics g){PaintDock(g,true,glass.Native);},manager.PanelAlpha);SyncGlass();}
    protected override void OnInvalidated(InvalidateEventArgs e){base.OnInvalidated(e);if(glass!=null)glass.Queue(RenderGlass);}
    protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);SyncGlass();}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(glass!=null&&glass.Active&&Visible)RenderGlass();else SyncGlass();}
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(Visible)WindowOrder.Raise(this,IntPtr.Zero);else if(manager!=null)manager.ClearHover(item);SyncGlass();if(glass!=null)glass.Queue(RenderGlass);}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
        if(glass!=null&&glass.Active){if(m.Msg==0x14){m.Result=new IntPtr(1);return;}if(m.Msg==0x0F){glass.ValidatePaint();RenderGlass();m.Result=IntPtr.Zero;return;}}
        base.WndProc(ref m);if(m.Msg==0x031E&&glassReady&&!applyingGlass)ApplyTheme();}
    protected override void OnResize(EventArgs e){base.OnResize(e);UpdateShape();}
    private float PanelRadius{get{return manager.Theme.Glass&&!manager.Theme.NativeAcrylic?DockManager.Height/2f:item.OwnStyle?item.Radius:manager.Theme.Radius;}}
    private void UpdateShape(){
        if(Width<3||Height<3||manager==null||item==null)return;
        var old=Region;
        if(glass!=null&&glass.Active){if(old!=null){Region=null;old.Dispose();}return;}
        using(var path=Island.Round(new RectangleF(0,0,Width,Height),PanelRadius*manager.Scale))Region=new Region(path);
        if(old!=null)old.Dispose();
    }
    protected override void OnPaint(PaintEventArgs e){
        if(glass!=null&&glass.Active){RenderGlass();return;}
        base.OnPaint(e);PaintDock(e.Graphics,false,false);
    }
    private void PaintDock(Graphics g,bool layered,bool native){
        g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.ScaleTransform(manager.Scale,manager.Scale);
        float logicalWidth=Width/manager.Scale;
        Color background=item.OwnStyle?item.Background:manager.Theme.Background,border=item.OwnStyle?item.Border:manager.Theme.Border;
        using(var path=Island.Round(new RectangleF(0.6f,0.6f,logicalWidth-1.2f,DockManager.Height-1.2f),PanelRadius)){
            int opacity=item.OwnStyle?item.Opacity:manager.Theme.Opacity;
            if(layered&&!manager.Theme.NativeAcrylic)GlassSurface.Paint(g,path,new RectangleF(.6f,.6f,logicalWidth-1.2f,DockManager.Height-1.2f),background,border,opacity,native);
            else{
                if(layered&&native){using(var hit=new SolidBrush(Color.FromArgb(2,background)))g.FillPath(hit,path);}
                else {int alpha=layered?Math.Min(224,opacity*255/100):255;using(var b=new LinearGradientBrush(new RectangleF(0,0,logicalWidth,DockManager.Height),Color.FromArgb(alpha,background),Color.FromArgb(alpha,ControlPaint.Dark(background,0.23f)),90f))g.FillPath(b,path);}
                using(var p=new Pen(layered?GlassEffect.Rim(border):border))g.DrawPath(p,path);
            }
        }
        manager.Draw(g,item,new RectangleF(0,0,logicalWidth,DockManager.Height));
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;bool interrupted=InterruptSnap();held=true;drag=interrupted;pressed=System.Windows.Forms.Cursor.Position;grab=e.Location;Capture=true;if(interrupted)manager.BeginDrag(item);}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(!held){manager.Hover(item,e.X/manager.Scale);return;}Point now=System.Windows.Forms.Cursor.Position;if(!drag&&(Math.Abs(now.X-pressed.X)>5||Math.Abs(now.Y-pressed.Y)>5)){drag=true;manager.BeginDrag(item);}if(drag)manager.Move(item,now,grab);}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);manager.ClearHover(item);}
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Right){manager.Menu(item,System.Windows.Forms.Cursor.Position);return;}
        if(!held||e.Button!=MouseButtons.Left)return;held=false;Capture=false;
        if(drag)manager.Drop(item,System.Windows.Forms.Cursor.Position);else manager.Click(item,e.X/manager.Scale);drag=false;
    }
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(held&&!Capture){held=false;if(drag)manager.CancelDrag(item);drag=false;}}
    internal void Snap(Rectangle destination,Action completed){
        AbortSnap();start=Bounds;target=destination;done=completed;
        if(start==target){var callback=done;done=null;if(callback!=null)callback();return;}
        motionStarted=Stopwatch.GetTimestamp();motionDuration=DockMotion.Duration(start,target);animating=true;
        manager.RegisterMotion(this,target);
    }
    internal void Animate(long now){
        if(!animating)return;
        double elapsed=(now-motionStarted)*1000.0/Stopwatch.Frequency;
        double t=Island.Smooth(elapsed/motionDuration);
        Rectangle next=DockMotion.Interpolate(start,target,t);
        if(next!=Bounds)Bounds=next;
        if(t>=1){var callback=done;done=null;AbortSnap();if(callback!=null)callback();}
    }
    private bool InterruptSnap(){if(!animating)return false;AbortSnap();return true;}
    internal void AbortSnap(){done=null;if(animating){animating=false;manager.UnregisterMotion(this);}}
    protected override void Dispose(bool disposing){if(disposing){AbortSnap();if(glass!=null){glass.Dispose();glass=null;}}base.Dispose(disposing);}
}
