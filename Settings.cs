using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class AppearanceSettings {
    internal int Alignment=1, Radius=27, Opacity=100;
    internal bool AutoHide=true, Glass=true, NativeAcrylic=false;
    internal Color Background=Color.FromArgb(19,19,19), Border=Color.FromArgb(63,63,63);
    internal AppearanceSettings Copy(){return (AppearanceSettings)MemberwiseClone();}
    private static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"upyay","appearance.txt"); } }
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
                case "Background": settings.Background=Color.FromArgb(n); break;
                case "Border": settings.Border=Color.FromArgb(n); break;
            }
        } } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return settings;
    }
    internal bool Save() {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath,new[]{"Alignment="+Alignment,"Radius="+Radius,"Opacity="+Opacity,"AutoHide="+(AutoHide?1:0),"Glass="+(Glass?1:0),"NativeAcrylic="+(NativeAcrylic?1:0),"Background="+Background.ToArgb(),"Border="+Border.ToArgb()});
            return true;
        } catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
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
    readonly PillButton topHide,glassButton,taskbarHide,taskbarAdmin,radiusValue,opacityValue;
    readonly TextBox backgroundHex,borderHex;
    int position,radius,opacity;
    bool hide,glass,nativeAcrylic;
    internal AppearanceDialog(AppearanceSettings settings,Action<AppearanceSettings> apply,Action showModules,Action showDockAppearance):base("upyay · Control center",new Size(570,654)) {
        this.apply=apply;
        Header("Control center",570);
        hz=LabelAt("",20,61,355,24,true);
        Pill("Dock settings",385,56,165,36,showModules);
        LabelAt("UPYAY TOP PANEL",20,94,530,25,true);
        LabelAt("Position",20,126,120,35);
        string[] labels={"Left","Center","Right"};
        for(int i=0;i<3;i++){int index=i;positions[i]=Pill(labels[i],148+i*136,126,130,35,delegate{position=index;RefreshPanel();});}
        LabelAt("Corner radius",20,174,120,34);
        Pill("−",148,174,51,34,delegate{radius=Math.Max(4,radius-1);RefreshPanel();});
        radiusValue=Pill("",205,174,80,34,delegate{},true);radiusValue.TabStop=false;radiusValue.Enabled=false;
        Pill("+",291,174,51,34,delegate{radius=Math.Min(27,radius+1);RefreshPanel();});
        LabelAt("Opacity / tint",20,218,120,34);
        Pill("−",148,218,51,34,delegate{opacity=Math.Max(55,opacity-5);RefreshPanel();});
        opacityValue=Pill("",205,218,80,34,delegate{},true);opacityValue.TabStop=false;opacityValue.Enabled=false;
        Pill("+",291,218,51,34,delegate{opacity=Math.Min(100,opacity+5);RefreshPanel();});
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
        LabelAt("UPYAY DOCK · INDEPENDENT",20,359,530,25,true);
        Pill("Layout & icons",20,390,255,41,showModules);
        Pill("Color & glass",285,390,265,41,showDockAppearance);
        LabelAt("WINDOWS TASKBAR · OPTIONAL",20,447,530,25,true);
        taskbarHide=Pill("Automatic hiding",20,477,304,41,delegate{ToggleTaskbar(false);});
        taskbarAdmin=Pill("Toggle via admin (UAC)",334,477,216,41,delegate{ToggleTaskbar(true);});
        LabelAt("Native bar remains recoverable. The admin helper changes only auto-hide.",20,523,530,37,true);
        state=LabelAt("",20,559,530,38,true);
        Pill("Reset panel",20,605,170,40,delegate{Fill(new AppearanceSettings());state.Text="Defaults selected; apply to save.";});
        Pill("Save & apply",200,605,350,40,Save,true);
        Fill(settings);
        RefreshStatus(); Activated+=delegate{RefreshStatus();};
    }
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
        radiusValue.Text=radius+" px";opacityValue.Text=opacity+"%";
        topHide.Text="Panel auto-hide: "+(hide?"ON":"OFF");topHide.Selected=hide;
        glassButton.Text=!glass?"Glass: OFF":nativeAcrylic?"Glass: Windows":"Glass: PILL";glassButton.Selected=glass;
    }
    private void Save() {
        Color bg,line;
        if(!ParseHex(backgroundHex.Text,out bg)||!ParseHex(borderHex.Text,out line)){state.Text="Use a color in #RRGGBB format.";return;}
        if(bg.GetBrightness()>0.45f){state.Text="Choose a darker background for readable white labels.";return;}
        var settings=new AppearanceSettings{Alignment=position,Radius=radius,Opacity=opacity,AutoHide=hide,Glass=glass,NativeAcrylic=nativeAcrylic,Background=bg,Border=line};
        if(!settings.Save()){state.Text="Unable to save settings to LocalAppData.";return;}
        apply(settings);state.Text=!glass?"Saved and applied.":nativeAcrylic?"Windows Acrylic uses OS corner radius.":"Pill shape: exact corners, tinted fallback if needed.";
    }
    private void RefreshStatus() {
        bool? hidden=WindowsTaskbar.IsHidden();
        taskbarHide.Text=hidden.HasValue?"Windows taskbar auto-hide: "+(hidden.Value?"ON":"OFF"):"Windows taskbar unavailable";
        taskbarHide.Selected=hidden==true;taskbarHide.Enabled=hidden.HasValue;taskbarAdmin.Enabled=hidden.HasValue;
        int refresh=DisplayCadence.RefreshRate(Screen.PrimaryScreen);
        hz.Text=String.Format("Display  ·  {0} Hz   /   animation target {0} FPS",refresh);
    }
    private void ToggleTaskbar(bool elevate) {
        bool? before=WindowsTaskbar.IsHidden();
        try{
            if(!before.HasValue||!(elevate?WindowsTaskbar.SetAutoHideWithAdmin(!before.Value):WindowsTaskbar.SetAutoHide(!before.Value)))state.Text="Windows did not confirm the requested state.";
            else state.Text="Windows taskbar updated.";
        }catch(System.ComponentModel.Win32Exception){state.Text="Administrator request cancelled or unavailable.";}
        catch(InvalidOperationException){state.Text="Administrator helper could not be started.";}
        RefreshStatus();
    }
}
