using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Portable data belongs to the installation, never the temporary working directory.
internal static class ProfileStorage {
    static readonly string legacy=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"upyay");
    static readonly string desired=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"settings");
    internal static readonly string Root=ChooseRoot();
    static string ChooseRoot(){
        try{
            Directory.CreateDirectory(desired);
            string probe=Path.Combine(desired,".write-"+Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe,"");File.Delete(probe);
            foreach(string name in new[]{"appearance.txt","modules.txt","translator.txt","typer.txt"})Migrate(Path.Combine(legacy,name),Path.Combine(desired,name));
            string notes=Path.Combine(legacy,"notes");
            if(Directory.Exists(notes))foreach(string file in Directory.GetFiles(notes,"*.txt"))Migrate(file,Path.Combine(desired,"notes",Path.GetFileName(file)));
            return desired;
        }catch(IOException){return legacy;}catch(UnauthorizedAccessException){return legacy;}
    }
    static void Migrate(string from,string to){
        if(!File.Exists(from)||File.Exists(to))return;Directory.CreateDirectory(Path.GetDirectoryName(to));File.Copy(from,to,false);
    }
    internal static bool Portable{get{return String.Equals(Root,desired,StringComparison.OrdinalIgnoreCase);}}
    internal static string FileFor(string name){return Path.Combine(Root,name);}
    internal static bool WriteLines(string path,string[] contents){
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllLines(temp,contents);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);return true;}
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
    }
    internal static int[] ReadChoices(string name,params int[] defaults){
        try{var lines=File.ReadAllLines(FileFor(name));for(int n=0;n<defaults.Length&&n<lines.Length;n++){int value;if(Int32.TryParse(lines[n],out value))defaults[n]=value;}}catch(IOException){}catch(UnauthorizedAccessException){}
        return defaults;
    }
    internal static void SaveChoices(string name,params int[] choices){
        var lines=new string[choices.Length];for(int n=0;n<choices.Length;n++)lines[n]=choices[n].ToString(CultureInfo.InvariantCulture);WriteLines(FileFor(name),lines);
    }
}

internal sealed class AppearanceSettings {
    internal int Alignment=1, Radius=27, Opacity=100;
    internal bool AutoHide=true, Glass=true, NativeAcrylic=false, AlwaysOnTop=true, FullscreenHide=true, NativeTaskbar=false;
    internal Color Background=Color.FromArgb(19,19,19), Border=Color.FromArgb(63,63,63);
    internal AppearanceSettings Copy(){return (AppearanceSettings)MemberwiseClone();}
    private static string FilePath { get { return ProfileStorage.FileFor("appearance.txt"); } }
    internal static AppearanceSettings Load() {
        var settings=new AppearanceSettings();
        try { foreach(string line in File.ReadAllLines(FilePath)) {
            int split=line.IndexOf('='); if(split<0) continue;
            string key=line.Substring(0,split), value=line.Substring(split+1);
            int n; if(!int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)) continue;
            switch(key) {
                case "Alignment": settings.Alignment=Math.Max(0,Math.Min(2,n)); break;
                case "Radius": settings.Radius=Math.Max(4,Math.Min(27,n)); break;
                case "Opacity": settings.Opacity=Math.Max(55,Math.Min(100,n)); break;
                case "AutoHide": settings.AutoHide=n!=0; break;
                case "Glass": settings.Glass=n!=0; break;
                case "NativeAcrylic": settings.NativeAcrylic=n!=0; break;
                case "AlwaysOnTop": settings.AlwaysOnTop=n!=0; break;
                case "FullscreenHide": settings.FullscreenHide=n!=0; break;
                case "NativeTaskbar": settings.NativeTaskbar=n!=0; break;
                case "Background": settings.Background=Color.FromArgb(n); break;
                case "Border": settings.Border=Color.FromArgb(n); break;
            }
        } } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return settings;
    }
    internal bool Save() {
        return ProfileStorage.WriteLines(FilePath,new[]{"Alignment="+Alignment,"Radius="+Radius,"Opacity="+Opacity,"AutoHide="+(AutoHide?1:0),"Glass="+(Glass?1:0),"NativeAcrylic="+(NativeAcrylic?1:0),"Background="+Background.ToArgb(),"Border="+Border.ToArgb(),"AlwaysOnTop="+(AlwaysOnTop?1:0),"FullscreenHide="+(FullscreenHide?1:0),"NativeTaskbar="+(NativeTaskbar?1:0)});
    }
}

internal static class WindowsTaskbar {
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct AppBarData {
        public uint Size; public IntPtr Window; public uint Callback,Edge; public Rect Rect; public IntPtr Param;
    }
    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message,ref AppBarData data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr FindWindow(string className,string title);
    private static AppBarData Data() {
        return new AppBarData { Size=(uint)Marshal.SizeOf(typeof(AppBarData)),Window=FindWindow("Shell_TrayWnd",null) };
    }
    internal static bool? IsHidden() {
        AppBarData data=Data(); if(data.Window==IntPtr.Zero) return null;
        return (SHAppBarMessage(4,ref data).ToUInt64() & 1)!=0;
    }
    internal static bool SetAutoHide(bool enabled) {
        AppBarData data=Data(); if(data.Window==IntPtr.Zero) return false;
        data.Param=new IntPtr(2|(enabled?1:0));
        SHAppBarMessage(10,ref data);
        return IsHidden()==enabled;
    }
    // Only the explicit taskbar-state helper is elevated; the actual dock and app launchers remain at normal privileges.
    internal static bool SetAutoHideWithAdmin(bool enabled){
        using(var process=Process.Start(new ProcessStartInfo(Application.ExecutablePath){
            UseShellExecute=true,Verb="runas",Arguments="--taskbar-auto-hide "+(enabled?"on":"off")
        })){
            return process!=null&&process.WaitForExit(6000)&&process.ExitCode==0&&IsHidden()==enabled;
        }
    }
}

internal sealed class AppearanceDialog : PillWindow {
    readonly Action<AppearanceSettings> apply;
    readonly PillButton[] positions=new PillButton[3];
    readonly Label state,hz;
    readonly PillButton topHide,glassButton;
    readonly Func<AppearanceSettings> current;
    readonly Timer autosave=new Timer{Interval=300};bool ready,dirty;
    readonly Label radiusValue,opacityValue;readonly PillSlider radiusSlider,opacitySlider;
    readonly TextBox backgroundHex,borderHex;
    int position,radius,opacity;
    bool hide,glass,nativeAcrylic;
    internal AppearanceDialog(Func<AppearanceSettings> current,Action<AppearanceSettings> apply):base("upyay · Top panel",new Size(570,452)) {
        this.apply=apply;this.current=current;var settings=current();
        Header("Top panel · appearance",570);
        hz=LabelAt("",20,61,355,24,true);
        LabelAt("01  /  TOP PANEL",20,94,530,25,true);
        LabelAt("Position",20,126,120,35);
        string[] labels={"Left","Center","Right"};
        for(int i=0;i<3;i++){int index=i;positions[i]=Pill(labels[i],148+i*136,126,130,35,delegate{position=index;RefreshPanel();});}
        LabelAt("Corner radius",20,174,120,34);
        radiusValue=LabelAt("",297,174,61,34);radiusSlider=Slider(148,174,145,34,4,27,settings.Radius,n=>{radius=n;RefreshPanel();});
        LabelAt("Opacity / tint",20,218,120,34);
        opacityValue=LabelAt("",297,218,61,34);opacitySlider=Slider(148,218,145,34,55,100,settings.Opacity,n=>{opacity=n;RefreshPanel();});
        topHide=Pill("",364,174,186,34,delegate{hide=!hide;RefreshPanel();});
        glassButton=Pill("",364,218,186,34,delegate{if(!glass){glass=true;nativeAcrylic=false;}else if(!nativeAcrylic){nativeAcrylic=true;}else{glass=false;nativeAcrylic=false;}RefreshPanel();});
        LabelAt("Background",20,266,120,34);
        backgroundHex=HexField(148,266);
        AddSwatch(backgroundHex,264,266,Color.FromArgb(8,8,8));
        AddSwatch(backgroundHex,311,266,Color.FromArgb(27,27,30));
        AddSwatch(backgroundHex,358,266,Color.FromArgb(30,20,45));
        AddSwatch(backgroundHex,405,266,Color.FromArgb(18,34,42));
        LabelAt("Border",20,310,120,34);
        borderHex=HexField(148,310);
        AddSwatch(borderHex,264,310,Color.FromArgb(63,63,63));
        AddSwatch(borderHex,311,310,Color.FromArgb(220,220,224));
        AddSwatch(borderHex,358,310,Color.FromArgb(156,119,255));
        AddSwatch(borderHex,405,310,Color.FromArgb(92,166,183));
        state=LabelAt("Changes are saved automatically.",20,354,530,36,true);
        Pill("Reset panel",20,398,170,40,delegate{Fill(new AppearanceSettings());ScheduleSave();});
        Pill("Done",200,398,350,40,delegate{if(dirty)Save();Dismiss();},true);
        Fill(settings);
        int refresh=DisplayCadence.RefreshRate(Screen.PrimaryScreen);hz.Text=String.Format("Display · {0} Hz / animation {0} FPS",refresh);
        ready=true;backgroundHex.TextChanged+=delegate{ScheduleSave();};borderHex.TextChanged+=delegate{ScheduleSave();};
        autosave.Tick+=delegate{autosave.Stop();if(dirty)Save();};
        FormClosing+=delegate{if(dirty)Save();autosave.Stop();};
        Disposed+=delegate{autosave.Dispose();};
    }
    private void ScheduleSave(){if(!ready)return;dirty=true;autosave.Stop();autosave.Start();}
    private TextBox HexField(int x,int y) {
        var container=new Panel{BackColor=PillButton.Surface};
        container.SetBounds(x,y,108,34);
        using(var path=Island.Round(new RectangleF(0,0,108,34),17))container.Region=new Region(path);
        Controls.Add(container);
        var field=new TextBox{BorderStyle=BorderStyle.None,BackColor=PillButton.Surface,ForeColor=PillButton.White,TextAlign=HorizontalAlignment.Center,MaxLength=7,CharacterCasing=CharacterCasing.Upper};
        field.SetBounds(8,8,92,22);container.Controls.Add(field);return field;
    }
    private void AddSwatch(TextBox target,int x,int y,Color color) {
        var p=Pill("",x,y,40,34,delegate{target.Text=Hex(color);});
        p.FillColor=color;p.AccessibleName="Color "+Hex(color);
    }
    private static string Hex(Color c){return String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}
    private static bool ParseHex(string s,out Color color) {
        int n;color=Color.Black;
        if(s.Length!=7||s[0]!='#'||!Int32.TryParse(s.Substring(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out n))return false;
        color=Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255);return true;
    }
    private void Fill(AppearanceSettings s) {
        position=s.Alignment;radius=s.Radius;opacity=s.Opacity;hide=s.AutoHide;glass=s.Glass;nativeAcrylic=s.NativeAcrylic;backgroundHex.Text=Hex(s.Background);borderHex.Text=Hex(s.Border);RefreshPanel();
    }
    private void RefreshPanel(){
        for(int i=0;i<3;i++)positions[i].Selected=i==position;
        radiusSlider.Value=radius;opacitySlider.Value=opacity;radiusValue.Text=radius+" px";opacityValue.Text=opacity+"%";
        topHide.Text="Panel auto-hide: "+(hide?"ON":"OFF");topHide.Selected=hide;
        glassButton.Text=!glass?"Glass: OFF":nativeAcrylic?"Glass: Acrylic":"Glass: Stable pill";glassButton.Selected=glass;ScheduleSave();
    }
    private void Save() {
        Color bg,line;
        if(!ParseHex(backgroundHex.Text,out bg)||!ParseHex(borderHex.Text,out line)){state.Text="Use a color in #RRGGBB format.";return;}
        if(bg.GetBrightness()>0.45f){state.Text="Choose a darker background for readable white labels.";return;}
        var settings=current().Copy();settings.Alignment=position;settings.Radius=radius;settings.Opacity=opacity;settings.AutoHide=hide;settings.Glass=glass;settings.NativeAcrylic=nativeAcrylic;settings.Background=bg;settings.Border=line;
        if(!settings.Save()){state.Text="Unable to save settings to profile.";return;}
        dirty=false;apply(settings);state.Text=!glass?"Saved and applied.":nativeAcrylic?"Windows Acrylic uses OS corner radius.":"Stable pill: one tinted layer, no separate blur window.";
    }
}

internal sealed class SettingsPreview : Control {
    readonly int kind;readonly Func<bool> enabled;
    internal SettingsPreview(int kind,Func<bool> enabled){this.kind=kind;this.enabled=enabled;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=PillButton.Ink;}
    static void Shape(Graphics g,RectangleF r,float radius,Color fill,Color edge){using(var path=Island.Round(r,radius)){using(var brush=new SolidBrush(fill))g.FillPath(brush,path);using(var pen=new Pen(edge,1))g.DrawPath(pen,path);}}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        float w=Width,h=Height;if(w<10||h<10)return;
        var screen=new RectangleF(1,1,w-2,h-2);
        using(var path=Island.Round(screen,12))using(var b=new LinearGradientBrush(screen,Color.FromArgb(52,42,80),Color.FromArgb(29,35,48),28f))g.FillPath(b,path);
        var dark=Color.FromArgb(220,18,18,24);var edge=Color.FromArgb(125,181,173,205);var accent=Color.FromArgb(200,185,158,255);
        Shape(g,new RectangleF(w*.16f,h*.24f,w*.68f,h*.49f),8,Color.FromArgb(62,59,76),Color.FromArgb(70,115,110,135));
        float y=kind==0?7:h-19;
        bool on=enabled();
        if(kind==1&&!on){Shape(g,new RectangleF(5,y,w-10,13),2,dark,edge);}
        else if(kind==1){Shape(g,new RectangleF(w*.17f,y,w*.52f,13),6.5f,dark,edge);Shape(g,new RectangleF(w*.76f,y,w*.19f,13),6.5f,dark,edge);}
        else {Shape(g,new RectangleF(w*.17f,y,w*.66f,14),7,dark,edge);if(kind==2){Shape(g,new RectangleF(9,8,w*.17f,12),6,dark,edge);Shape(g,new RectangleF(w*.78f,8,w*.17f,12),6,dark,edge);}}
        if(kind!=2||on)for(int n=0;n<5;n++)Shape(g,new RectangleF(w*.25f+n*w*.075f,y+4,6,6),2,n%2==0?accent:Color.FromArgb(145,155,185,200),Color.Transparent);
    }
}

internal sealed class SettingsCenter : PillWindow {
    readonly Action refresh;
    internal SettingsCenter(Func<AppearanceSettings> theme,Action editTop,Func<bool> modulesEnabled,Action toggleModules,Action editModules,Action editDock,Func<bool> nativeEnabled,Action toggleNative,Action toggleTop,Action toggleFullscreen,Action editTranslator,Action editTyper,Action editWallpaper,Action checkUpdates):base("upyay · Settings",new Size(520,700)){
        ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
        var work=Screen.PrimaryScreen.WorkingArea;Location=new Point(work.Left+12,Math.Max(work.Top+8,work.Top+(work.Height-Height)/2));
        BackColor=theme().Background;var title=LabelAt("upyay  /  Settings",22,13,425,42);title.Font=new Font(Font.FontFamily,18,FontStyle.Bold);
        LabelAt("01  /  DESKTOP APPEARANCE",22,59,475,23,true);
        var top=new SettingsPreview(0,()=>true);top.SetBounds(22,87,224,78);Controls.Add(top);
        var bottom=new SettingsPreview(1,nativeEnabled);bottom.SetBounds(264,87,234,78);Controls.Add(bottom);
        Pill("Top panel",22,174,224,36,editTop);
        PillButton native=null;native=Pill("",264,174,234,36,delegate{toggleNative();RefreshCards();});
        LabelAt("02  /  FLOATING MODULES",22,223,476,25,true);
        var floating=new SettingsPreview(2,modulesEnabled);floating.SetBounds(22,253,224,74);Controls.Add(floating);
        PillButton floatingButton=null;floatingButton=Pill("",264,253,234,34,delegate{toggleModules();RefreshCards();});
        Pill("Layout & individual styles",264,292,234,35,editModules);
        Pill("Floating colors & glass",22,337,476,36,editDock);
        LabelAt("03  /  BEHAVIOR",22,385,476,24,true);
        PillButton onTop=null,full=null;
        onTop=Pill("",22,413,224,37,delegate{toggleTop();RefreshCards();});
        full=Pill("",264,413,234,37,delegate{toggleFullscreen();RefreshCards();});
        PillButton nativeHide=null;nativeHide=Pill("",22,458,476,36,delegate{bool? before=WindowsTaskbar.IsHidden();if(before.HasValue&&!WindowsTaskbar.SetAutoHide(!before.Value))PillNotice.Show("Taskbar","Windows did not confirm the requested state.");RefreshCards();});
        LabelAt("04  /  UTILITIES",22,508,476,24,true);
        Pill("Translator",22,538,224,37,editTranslator);Pill("Live Typer / T9",264,538,234,37,editTyper);
        Pill("Live wallpaper preview",22,584,224,36,editWallpaper);
        Pill("Check for updates",264,584,234,36,checkUpdates);
        LabelAt(ProfileStorage.Portable?"Saved automatically · settings folder beside upyay.exe":"Profile saved in LocalAppData · installation folder is not writable",22,632,476,48,true);
        refresh=delegate{
            native.Text=nativeEnabled()?"Native bottom dock: ON":"Native bottom dock: OFF";native.Selected=nativeEnabled();
            floatingButton.Text=modulesEnabled()?"Floating modules: ON":"Floating modules: OFF";floatingButton.Selected=modulesEnabled();
            onTop.Text="Always on top: "+(theme().AlwaysOnTop?"ON":"OFF");onTop.Selected=theme().AlwaysOnTop;
            full.Text="Hide in fullscreen: "+(theme().FullscreenHide?"ON":"OFF");full.Selected=theme().FullscreenHide;
            bool? hide=WindowsTaskbar.IsHidden();nativeHide.Text="Windows taskbar auto-hide: "+(!hide.HasValue?"Unavailable":hide.Value?"ON":"OFF");nativeHide.Selected=hide==true;nativeHide.Enabled=hide.HasValue;
            bottom.Invalidate();floating.Invalidate();
        };
        RefreshCards();Activated+=delegate{RefreshCards();};
    }
    internal void RefreshCards(){if(refresh!=null)refresh();}
    protected override int EntryOffset{get{return 0;}}
    protected override int EntryOffsetX{get{return -Width-16;}}
    protected override int EntryDuration{get{return 340;}}
}
