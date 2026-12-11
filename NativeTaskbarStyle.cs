using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

// Experimental region-only style of the original Explorer taskbar.
// No DLL injection, replacement icons, shell hooks, or elevated process.
internal static class NativeTaskbarLayout {
    internal static bool TryLayout(Rectangle bar,List<Rectangle> controls,out List<Rectangle> regions){
        regions=new List<Rectangle>();
        if(bar.Height<28||bar.Height>100||bar.Width<650||controls.Count<4)return false;
        int pad=Math.Max(6,bar.Height/7),gap=Math.Max(42,bar.Height);
        var sorted=new List<Rectangle>(controls);
        sorted.Sort((a,b)=>a.Left.CompareTo(b.Left));
        int left=-1,right=-1;
        foreach(var c in sorted){
            if(!bar.Contains(c)||c.Width<2||c.Height<2||c.Width>bar.Width/2)return false;
            int x=c.Left-bar.Left,end=c.Right-bar.Left;
            if(left<0){left=x;right=end;continue;}
            if(x-right<=gap){right=Math.Max(right,end);continue;}
            regions.Add(Expand(left,right,bar,pad));left=x;right=end;
        }
        if(left>=0)regions.Add(Expand(left,right,bar,pad));
        // A genuine split is necessary. Keep all detected controls and any left widgets.
        if(regions.Count<2||regions.Count>4||regions[regions.Count-1].Right<bar.Width*.85||regions[0].Left>bar.Width*.75){regions.Clear();return false;}
        return true;
    }
    internal static bool IsFullRegion(Rectangle original,Size bar){
        return original.Width>0&&original.Height>0&&Math.Abs((long)original.Left)<=2&&Math.Abs((long)original.Top)<=2&&Math.Abs((long)original.Right-bar.Width)<=2&&Math.Abs((long)original.Bottom-bar.Height)<=2;
    }
    internal const int RimPadding=4;
    internal static Rectangle RimSurface(Rectangle bar){bar.Inflate(RimPadding,RimPadding);return bar;}
    internal static RectangleF RimOutline(Rectangle r){return new RectangleF(r.X+RimPadding+.5f,r.Y+RimPadding+.5f,r.Width-1f,r.Height-1f);}
    static Rectangle Expand(int left,int right,Rectangle bar,int pad){
        int x=Math.Max(0,left-pad),end=Math.Min(bar.Width,right+pad);
        return new Rectangle(x,0,end-x,bar.Height);
    }
}
internal sealed class NativeTaskbarStyle : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct NativeRect{internal int Left,Top,Right,Bottom;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out NativeRect rect);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int left,int top,int right,int bottom,int width,int height);
    [DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr dest,IntPtr a,IntPtr b,int mode);
    [DllImport("gdi32.dll")] static extern int GetRgnBox(IntPtr region,out NativeRect bounds);
    [DllImport("gdi32.dll")] static extern bool EqualRgn(IntPtr a,IntPtr b);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    sealed class Sample {internal IntPtr Window;internal uint Pid;internal Rectangle Bar;internal List<Rectangle> Regions;internal Rectangle? Original;internal int? OriginalBackdrop;internal string Failure;}
    Task<Sample> pending;
    Sample current;
    bool enabled,disposed,announced,fullscreen;
    NativeTaskbarRim rim;
    Color rimColor=Color.FromArgb(63,63,63);
    long next;
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    internal bool Enabled{get{return enabled;}}
    static string Marker {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"upyay","native-taskbar-region.txt");}}
    static Rectangle Bounds(IntPtr window){
        NativeRect r;if(!GetWindowRect(window,out r))return Rectangle.Empty;
        return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
    }
    static uint Pid(IntPtr window){uint id;GetWindowThreadProcessId(window,out id);return id;}
    static bool IsCurrent(Sample s){return s!=null&&s.Window!=IntPtr.Zero&&FindWindow("Shell_TrayWnd",null)==s.Window&&Pid(s.Window)==s.Pid;}
    static bool NativeVisible(){return WindowsTaskbar.IsHidden()==false;}
    static Sample Fail(string reason){return new Sample{Failure=reason};}
    static Sample Inspect(){
        try{
            if(!NativeVisible())return Fail("N01: Windows taskbar auto-hide is enabled or unavailable.");
            IntPtr hwnd=FindWindow("Shell_TrayWnd",null);if(hwnd==IntPtr.Zero)return Fail("N02: Windows taskbar window was not found.");
            Rectangle bar=Bounds(hwnd);
            if(bar.Width<650||bar.Height<28||bar.Height>100)return Fail("N03: Unsupported taskbar size: "+bar.Width+" × "+bar.Height+" px.");
            var root=AutomationElement.FromHandle(hwnd);
            if(root==null)return Fail("N04: Windows accessibility provider is unavailable.");
            var controls=new List<Rectangle>();bool start=false;
            var cache=new CacheRequest();
            cache.Add(AutomationElement.BoundingRectangleProperty);cache.Add(AutomationElement.IsOffscreenProperty);
            cache.Add(AutomationElement.AutomationIdProperty);cache.Add(AutomationElement.ClassNameProperty);
            cache.Add(AutomationElement.ControlTypeProperty);cache.Add(AutomationElement.NameProperty);
            var condition=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.SplitButton),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.CheckBox),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.RadioButton),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Hyperlink));
            using(cache.Activate()){
                var items=root.FindAll(TreeScope.Descendants,condition);
                if(items.Count>350)return Fail("N05: Too many accessibility elements ("+items.Count+").");
                foreach(AutomationElement item in items){
                    if(item.Cached.IsOffscreen)continue;
                    var r=item.Cached.BoundingRectangle;
                    if(r.IsEmpty||Double.IsInfinity(r.X)||Double.IsInfinity(r.Y)||Double.IsInfinity(r.Width)||Double.IsInfinity(r.Height))continue;
                    if(r.Width<2||r.Height<2)continue;
                    var rect=Rectangle.FromLTRB((int)Math.Floor(r.Left),(int)Math.Floor(r.Top),(int)Math.Ceiling(r.Right),(int)Math.Ceiling(r.Bottom));
                    if(!bar.IntersectsWith(rect))continue;
                    // If a reported actionable control crosses the bar boundary, do not risk clipping it.
                    if(!bar.Contains(rect)){
                        Rectangle tolerance=bar;tolerance.Inflate(2,2);
                        if(!tolerance.Contains(rect))return Fail("N06: A control extends outside the taskbar ("+rect.Width+" × "+rect.Height+" px).");
                        rect.Intersect(bar);
                    }
                    string id=item.Cached.AutomationId??"",cls=item.Cached.ClassName??"";
                    if(id.Equals("Start",StringComparison.OrdinalIgnoreCase)||id.IndexOf("StartButton",StringComparison.OrdinalIgnoreCase)>=0||cls.IndexOf("StartButton",StringComparison.OrdinalIgnoreCase)>=0)start=true;
                    else if(item.Cached.ControlType==ControlType.Button){string name=item.Cached.Name??"";if(name=="Start"||name=="Пуск"||name=="Початок"||name=="Start menu"||name=="Menu Start")start=true;}
                    controls.Add(rect);
                }
            }
            List<Rectangle> regions;
            if(!start)return Fail("N07: Start button was not identified. Controls detected: "+controls.Count+".");
            if(!NativeTaskbarLayout.TryLayout(bar,controls,out regions))return Fail("N08: App/tray groups could not be separated. Controls detected: "+controls.Count+".");
            return new Sample{Window=hwnd,Pid=Pid(hwnd),Bar=bar,Regions=regions};
        }catch(Exception ex){return Fail("N09: Accessibility query failed ("+ex.GetType().Name+").");}
    }
    static IntPtr RegionFor(Sample sample){
        IntPtr full=CreateRectRgn(0,0,0,0);if(full==IntPtr.Zero)return IntPtr.Zero;
        foreach(var r in sample.Regions){
            int radius=Math.Min(r.Height,Math.Max(8,r.Width/2));
            IntPtr part=CreateRoundRectRgn(r.Left,r.Top,r.Right+1,r.Bottom+1,radius,radius);
            if(part==IntPtr.Zero){DeleteObject(full);return IntPtr.Zero;}
            int ok=CombineRgn(full,full,part,2);DeleteObject(part);
            if(ok==0){DeleteObject(full);return IntPtr.Zero;}
        }
        if(sample.Original.HasValue){
            var r=sample.Original.Value;IntPtr original=CreateRectRgn(r.Left,r.Top,r.Right,r.Bottom);
            if(original==IntPtr.Zero){DeleteObject(full);return IntPtr.Zero;}
            int ok=CombineRgn(full,full,original,1);DeleteObject(original);
            if(ok==0||ok==1){DeleteObject(full);return IntPtr.Zero;}
        }
        return full;
    }
    static bool Matches(Sample s){
        if(!IsCurrent(s))return false;
        IntPtr actual=CreateRectRgn(0,0,0,0),expected=RegionFor(s);
        try{return actual!=IntPtr.Zero&&expected!=IntPtr.Zero&&GetWindowRgn(s.Window,actual)!=0&&EqualRgn(actual,expected);}
        finally{if(actual!=IntPtr.Zero)DeleteObject(actual);if(expected!=IntPtr.Zero)DeleteObject(expected);}
    }
    static bool CaptureOriginal(Sample sample,out string error){
        error=null;IntPtr region=CreateRectRgn(0,0,0,0);
        if(region==IntPtr.Zero){error="N13: Could not inspect the existing taskbar region.";return false;}
        try{
            int kind=GetWindowRgn(sample.Window,region);
            if(kind==0){sample.Original=null;return true;}
            NativeRect bounds;
            if(kind!=2||GetRgnBox(region,out bounds)!=2){error="N13: Existing region is not a single rectangle (type "+kind+"). Left unchanged.";return false;}
            Rectangle original=Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom);
            if(!NativeTaskbarLayout.IsFullRegion(original,sample.Bar.Size)){error="N13: Existing region is already clipped ("+original.Width+" × "+original.Height+" px). Left unchanged.";return false;}
            sample.Original=original;return true;
        }finally{DeleteObject(region);}
    }
    const int BackdropAttribute=38,DesktopAcrylic=3;
    static int? ReadBackdrop(IntPtr hwnd){try{int value;if(DwmGetWindowAttribute(hwnd,BackdropAttribute,out value,4)==0&&value>=0&&value<=4)return value;}catch{}return null;}
    static bool WriteBackdrop(IntPtr hwnd,int value){try{return DwmSetWindowAttribute(hwnd,BackdropAttribute,ref value,4)==0;}catch{return false;}}
    static void CaptureBackdrop(Sample sample){var original=ReadBackdrop(sample.Window);if(original.HasValue&&original.Value!=DesktopAcrylic)sample.OriginalBackdrop=original;}
    static void RestoreBackdrop(Sample sample){if(IsCurrent(sample)&&sample.OriginalBackdrop.HasValue&&ReadBackdrop(sample.Window)==DesktopAcrylic)WriteBackdrop(sample.Window,sample.OriginalBackdrop.Value);}
    static bool RestoreOriginal(Sample sample){
        RestoreBackdrop(sample);
        if(!sample.Original.HasValue)return SetWindowRgn(sample.Window,IntPtr.Zero,true)!=0;
        var r=sample.Original.Value;IntPtr original=CreateRectRgn(r.Left,r.Top,r.Right,r.Bottom);
        if(original==IntPtr.Zero)return false;
        if(SetWindowRgn(sample.Window,original,true)!=0)return true;
        DeleteObject(original);return false;
    }
    static string Encode(Sample s){
        var pieces=new List<string>{s.Window.ToInt64().ToString(CultureInfo.InvariantCulture),s.Pid.ToString(CultureInfo.InvariantCulture)};
        if(s.Original.HasValue){var o=s.Original.Value;pieces.Add("base="+o.X+","+o.Y+","+o.Width+","+o.Height);}
        if(s.OriginalBackdrop.HasValue)pieces.Add("dwm="+s.OriginalBackdrop.Value);
        foreach(var r in s.Regions)pieces.Add(r.X+","+r.Y+","+r.Width+","+r.Height);
        return String.Join(";",pieces.ToArray());
    }
    static Sample Decode(string value){
        try{
            string[] parts=value.Split(';');if(parts.Length<4||parts.Length>8)return null;
            var sample=new Sample{Window=new IntPtr(Int64.Parse(parts[0],CultureInfo.InvariantCulture)),Pid=UInt32.Parse(parts[1],CultureInfo.InvariantCulture),Regions=new List<Rectangle>()};
            int offset=2;
            if(parts[2].StartsWith("base=",StringComparison.Ordinal)){
                string[] b=parts[2].Substring(5).Split(',');if(b.Length!=4)return null;
                int x=Int32.Parse(b[0]),y=Int32.Parse(b[1]),w=Int32.Parse(b[2]),h=Int32.Parse(b[3]);
                if(x<-2||x>2||y<-2||y>2||w<1||w>16386||h<24||h>104)return null;
                sample.Original=new Rectangle(x,y,w,h);offset++;
            }
            if(offset<parts.Length&&parts[offset].StartsWith("dwm=",StringComparison.Ordinal)){int material;if(!Int32.TryParse(parts[offset].Substring(4),out material)||material<0||material>4)return null;sample.OriginalBackdrop=material;offset++;}
            if(parts.Length-offset<2||parts.Length-offset>4)return null;
            for(int i=offset;i<parts.Length;i++){string[] v=parts[i].Split(',');if(v.Length!=4)return null;int x=Int32.Parse(v[0]),y=Int32.Parse(v[1]),w=Int32.Parse(v[2]),h=Int32.Parse(v[3]);if(x<0||x>16384||y!=0||w<1||w>16384||h<28||h>100)return null;sample.Regions.Add(new Rectangle(x,y,w,h));}
            return sample;
        }catch{return null;}
    }
    static bool Mark(Sample old,Sample next){
        try{Directory.CreateDirectory(Path.GetDirectoryName(Marker));var rows=new List<string>();if(old!=null)rows.Add(Encode(old));rows.Add(Encode(next));File.WriteAllLines(Marker,rows.ToArray());return true;}catch{return false;}
    }
    static void ClearMarker(){try{File.Delete(Marker);}catch{}}
    internal static bool Recover(){
        try{
            if(!File.Exists(Marker))return true;
            foreach(string line in File.ReadAllLines(Marker)){
                var saved=Decode(line);if(saved==null||!Matches(saved))continue;
                if(!RestoreOriginal(saved))return false;
                break;
            }
            ClearMarker();return true;
        }catch{return false;}
    }
    void HideRim(bool fade=false){if(rim==null)return;if(fade){rim.FadeOut();return;}rim.Dispose();rim=null;}
    void UpdateRim(){if(fullscreen||current==null||!enabled){HideRim();return;}if(rim==null)rim=new NativeTaskbarRim();rim.Display(current.Bar,current.Regions,rimColor);}
    internal void SetTheme(Color color){if(rimColor==color)return;rimColor=color;UpdateRim();}
    internal void SetFullscreen(bool value){fullscreen=value;UpdateRim();}
    void Restore(bool fade=false){
        HideRim(fade);if(current==null)return;
        if(Matches(current)){if(!RestoreOriginal(current))return;}
        else RestoreBackdrop(current);
        current=null;ClearMarker();
    }
    static bool SameRegions(Sample a,Sample b){
        if(a==null||a.Window!=b.Window||a.Pid!=b.Pid||a.Regions.Count!=b.Regions.Count)return false;
        for(int i=0;i<a.Regions.Count;i++)if(a.Regions[i]!=b.Regions[i])return false;
        return true;
    }
    string applyFailure;
    bool Apply(Sample sample){
        applyFailure=null;
        if(!IsCurrent(sample)||Bounds(sample.Window)!=sample.Bar||!NativeVisible()){applyFailure="N10: Taskbar changed during inspection.";return false;}
        if(current!=null){
            if(!IsCurrent(current)){Restore();applyFailure="N11: Explorer taskbar restarted.";return false;}
            if(!Matches(current)){HideRim();RestoreBackdrop(current);current=null;ClearMarker();applyFailure="N12: Taskbar shape changed externally.";return false;}
            sample.Original=current.Original;sample.OriginalBackdrop=current.OriginalBackdrop;
            if(SameRegions(current,sample))return true;
        }else {if(!CaptureOriginal(sample,out applyFailure))return false;CaptureBackdrop(sample);}
        IntPtr region=RegionFor(sample);if(region==IntPtr.Zero){applyFailure="N14: Windows could not create the region.";return false;}
        if(!Mark(current,sample)){DeleteObject(region);applyFailure="N15: Recovery data could not be saved.";return false;}
        if(SetWindowRgn(sample.Window,region,true)==0){DeleteObject(region);if(current==null)ClearMarker();applyFailure="N16: Windows rejected the new taskbar shape.";return false;}
        bool first=current==null;current=sample;
        if(first&&sample.OriginalBackdrop.HasValue&&ReadBackdrop(sample.Window)==sample.OriginalBackdrop.Value)WriteBackdrop(sample.Window,DesktopAcrylic);
        UpdateRim();return true;
    }
    internal void Toggle(){
        if(enabled){enabled=false;Restore(true);return;}
        if(!NativeVisible()){PillNotice.Show("Native taskbar","Turn off Windows taskbar auto-hide before trying this style.");return;}
        enabled=true;announced=false;next=0;Tick();
    }
    internal void Tick(){
        if(disposed)return;
        if(pending!=null&&pending.IsCompleted){
            var task=pending;pending=null;
            if(enabled){
                Sample sample=task.Status==TaskStatus.RanToCompletion?task.Result:null;
                if(sample==null||sample.Failure!=null||!Apply(sample)){
                    string reason=sample==null?"N17: Inspection did not complete.":sample.Failure??applyFailure??"N18: Unknown error.";
                    enabled=false;Restore();PillNotice.Show("Native taskbar",reason+"\nNative style was stopped. Send this code for diagnosis.");
                }
                else if(!announced){announced=true;PillNotice.Show("Native taskbar","Native capsule style is active. Acrylic was requested where supported; toggle again to restore.");}
            }
        }
        if(enabled&&current!=null&&(!IsCurrent(current)||!NativeVisible()||Bounds(current.Window)!=current.Bar)){Restore();}
        if(!enabled||pending!=null||clock.ElapsedMilliseconds<next)return;
        next=clock.ElapsedMilliseconds+1600;
        pending=Task.Factory.StartNew<Sample>(Inspect,TaskCreationOptions.LongRunning);
    }
    public void Dispose(){disposed=true;enabled=false;Restore();}
}


// Transparent edge-only decoration: never draws replacement icons, never intercepts input.
internal sealed class NativeTaskbarRim : Form {
    GlassLayer layer;
    List<Rectangle> outlines;
    Color rimColor;
    bool failed,fading;
    byte alpha;
    internal NativeTaskbarRim(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x20|0x80|0x08000000;return p;}}
    internal void Display(Rectangle bar,List<Rectangle> regions,Color color){
        if(failed)return;rimColor=color;outlines=new List<Rectangle>(regions);Bounds=NativeTaskbarLayout.RimSurface(bar);
        if(layer==null){layer=new GlassLayer(this,delegate{});layer.Configure(true,100,false,false);}
        if(!Visible||fading){fading=false;Show();byte from=alpha;UiMotion.Begin(this,this,280,t=>{alpha=(byte)Math.Round(UiMotion.Mix(from,255,UiMotion.Out(t)));Render();});}
        else Render();
        if(!layer.Active){failed=true;Hide();}
    }
    internal void FadeOut(){if(fading||!Visible)return;fading=true;byte from=alpha;UiMotion.Begin(this,this,260,t=>{alpha=(byte)Math.Round(UiMotion.Mix(from,0,UiMotion.Out(t)));Render();},delegate{Hide();fading=false;});}
    void Render(){
        if(layer==null||!layer.Active||outlines==null)return;
        layer.Present(delegate(Graphics g){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            foreach(var r in outlines){
                var rect=NativeTaskbarLayout.RimOutline(r);
                if(rect.Width<4||rect.Height<4)continue;
                // Match the native silhouette rather than drawing a second inset capsule.
                // The feather straddles the binary GDI boundary and extends outside it.
                using(var path=Island.Round(rect,rect.Height/2f)){
                    using(var pen=new Pen(Color.FromArgb(22,16,16,19),5f){LineJoin=LineJoin.Round})g.DrawPath(pen,path);
                    using(var pen=new Pen(Color.FromArgb(48,24,24,28),3f){LineJoin=LineJoin.Round})g.DrawPath(pen,path);
                    using(var pen=new Pen(Color.FromArgb(100,38,38,42),1.6f){LineJoin=LineJoin.Round})g.DrawPath(pen,path);
                    Color highlight=Color.FromArgb((rimColor.R+2*255)/3,(rimColor.G+2*255)/3,(rimColor.B+2*255)/3);
                    using(var brush=new LinearGradientBrush(rect,Color.FromArgb(88,highlight),Color.FromArgb(18,highlight),90f))
                    using(var pen=new Pen(brush,.85f){LineJoin=LineJoin.Round})g.DrawPath(pen,path);
                }
            }
        },alpha);
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void WndProc(ref Message m){
        if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
        if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
        if(layer!=null&&layer.Active){if(m.Msg==0x14){m.Result=new IntPtr(1);return;}if(m.Msg==0x0F){layer.ValidatePaint();Render();m.Result=IntPtr.Zero;return;}}
        base.WndProc(ref m);
    }
    protected override void Dispose(bool disposing){if(disposing){UiMotion.Cancel(this);if(layer!=null){layer.Dispose();layer=null;}}base.Dispose(disposing);}
}
