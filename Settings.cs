using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class AppearanceSettings {
    internal int Alignment=1, Radius=23, Opacity=100;
    internal bool AutoHide=true;
    internal Color Background=Color.FromArgb(19,19,19), Border=Color.FromArgb(63,63,63);
    private static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"upyay","appearance.txt"); } }
    internal static AppearanceSettings Load() {
        var settings=new AppearanceSettings();
        try { foreach(string line in File.ReadAllLines(FilePath)) {
            int split=line.IndexOf('='); if(split<0) continue;
            string key=line.Substring(0,split), value=line.Substring(split+1);
            int n; if(!int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)) continue;
            switch(key) {
                case "Alignment": settings.Alignment=Math.Max(0,Math.Min(2,n)); break;
                case "Radius": settings.Radius=Math.Max(4,Math.Min(26,n)); break;
                case "Opacity": settings.Opacity=Math.Max(55,Math.Min(100,n)); break;
                case "AutoHide": settings.AutoHide=n!=0; break;
                case "Background": settings.Background=Color.FromArgb(n); break;
                case "Border": settings.Border=Color.FromArgb(n); break;
            }
        } } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return settings;
    }
    internal bool Save() {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath,new[]{"Alignment="+Alignment,"Radius="+Radius,"Opacity="+Opacity,"AutoHide="+(AutoHide?1:0),"Background="+Background.ToArgb(),"Border="+Border.ToArgb()});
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
        data.Param=new IntPtr(2|(enabled?1:0)); // Preserve always-on-top, as required by modern Windows.
        SHAppBarMessage(10,ref data);
        return IsHidden()==enabled;
    }
}

internal sealed class AppearanceDialog : Form {
    private readonly Color ink=Color.FromArgb(15,15,17), card=Color.FromArgb(30,30,33);
    private readonly ComboBox alignment=new ComboBox();
    private readonly NumericUpDown radius=new NumericUpDown(), opacity=new NumericUpDown();
    private readonly CheckBox hide=new CheckBox();
    private readonly Label status=new Label();
    private readonly Button background=new Button(),border=new Button();
    private readonly Action<AppearanceSettings> apply;
    private Color bg,line;
    internal AppearanceDialog(AppearanceSettings settings,Action<AppearanceSettings> apply) {
        this.apply=apply;
        Text="upyay · Taskbar & appearance"; StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi; ClientSize=new Size(500,554);
        FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false;
        BackColor=ink; ForeColor=Color.White; Font=new Font("Segoe UI",10);
        var title=Caption("WINDOWS TASKBAR",16,18,468,29); title.Font=new Font(Font,FontStyle.Bold);
        AddButton("Toggle automatic hiding",16,53,468,40,ToggleTaskbar);
        AddButton("Taskbar alignment, icons and behaviors",16,102,468,40,delegate{Open("ms-settings:taskbar");});
        AddButton("Windows taskbar color and transparency",16,151,468,40,delegate{Open("ms-settings:colors");});
        status.SetBounds(16,202,468,40); status.ForeColor=Color.Silver; Controls.Add(status); RefreshStatus();
        var section=Caption("UPYAY TOP PANEL",16,252,468,29); section.Font=new Font(Font,FontStyle.Bold);
        Caption("Position",16,289,150,28);
        alignment.DropDownStyle=ComboBoxStyle.DropDownList; alignment.Items.AddRange(new object[]{"Left","Center","Right"});
        Place(alignment,174,289,310,28);
        Caption("Corner radius",16,326,150,28); radius.Minimum=4; radius.Maximum=26; Place(radius,174,326,100,28);
        Caption("Opacity (%)",290,326,97,28); opacity.Minimum=55; opacity.Maximum=100; Place(opacity,388,326,96,28);
        Style(background,"Background color",16,365,228,37); Style(border,"Border color",256,365,228,37);
        background.Click+=delegate { ChooseColor(true); }; border.Click+=delegate { ChooseColor(false); };
        hide.Text="Automatically hide top panel"; Place(hide,16,413,468,31);
        AddButton("Reset panel",16,465,170,41,delegate{Fill(new AppearanceSettings());});
        AddButton("Save & apply",196,465,288,41,Save);
        Caption("System changes use Windows settings; panel styles are saved locally.",16,516,468,30);
        Fill(settings);
        Activated+=delegate { RefreshStatus(); };
    }
    private Label Caption(string text,int x,int y,int w,int h) { var label=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft}; label.SetBounds(x,y,w,h); Controls.Add(label); return label; }
    private void Place(Control c,int x,int y,int w,int h) { c.SetBounds(x,y,w,h); c.ForeColor=Color.White; c.BackColor=card; Controls.Add(c); }
    private void Style(Button b,string text,int x,int y,int w,int h) { b.Text=text; b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderColor=Color.DimGray; b.UseVisualStyleBackColor=false; Place(b,x,y,w,h); }
    private void AddButton(string text,int x,int y,int w,int h,Action action) { var b=new Button(); Style(b,text,x,y,w,h); b.Click+=delegate{action();}; }
    private void Fill(AppearanceSettings s) {
        alignment.SelectedIndex=s.Alignment; radius.Value=s.Radius; opacity.Value=s.Opacity; hide.Checked=s.AutoHide; bg=s.Background; line=s.Border; ShowColors();
    }
    private void ShowColors() { background.BackColor=bg; border.BackColor=line; background.ForeColor=bg.GetBrightness()>0.5?Color.Black:Color.White; border.ForeColor=line.GetBrightness()>0.5?Color.Black:Color.White; }
    private void ChooseColor(bool isBackground) {
        using(var dialog=new ColorDialog{Color=isBackground?bg:line,FullOpen=true}) {
            if(dialog.ShowDialog(this)!=DialogResult.OK) return;
            Color color=dialog.Color;
            if(isBackground && color.GetBrightness()>0.45f) { MessageBox.Show(this,"Choose a darker background so white panel labels remain readable."); return; }
            if(isBackground) bg=color; else line=color; ShowColors();
        }
    }
    private void Save() {
        var settings=new AppearanceSettings{Alignment=alignment.SelectedIndex,Radius=(int)radius.Value,Opacity=(int)opacity.Value,AutoHide=hide.Checked,Background=bg,Border=line};
        if(!settings.Save()) { MessageBox.Show(this,"Unable to save settings to LocalAppData."); return; }
        apply(settings); Close();
    }
    private void RefreshStatus() { bool? hidden=WindowsTaskbar.IsHidden(); status.Text=hidden.HasValue?"Automatic hiding: "+(hidden.Value?"ON":"OFF"):"Windows taskbar unavailable."; }
    private void ToggleTaskbar() {
        bool? before=WindowsTaskbar.IsHidden();
        if(!before.HasValue || !WindowsTaskbar.SetAutoHide(!before.Value)) {
            MessageBox.Show(this,"Windows did not confirm the requested state. Use Taskbar settings.");
        }
        RefreshStatus();
    }
    private void Open(string uri) { try { Process.Start(new ProcessStartInfo(uri){UseShellExecute=true}); } catch(Exception ex) { MessageBox.Show(this,ex.Message); } }
}
