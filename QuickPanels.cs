
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class AudioControls {
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator {
        [PreserveSig] int EnumAudioEndpoints(int flow,int state,out IntPtr collection);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out Device device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {
        [PreserveSig] int Activate(ref Guid iid,int clsctx,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object value);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Endpoint {
        [PreserveSig] int Register(IntPtr value);[PreserveSig] int Unregister(IntPtr value);[PreserveSig] int GetChannelCount(out uint channels);
        [PreserveSig] int SetMasterVolumeLevel(float level,ref Guid context);[PreserveSig] int SetMasterVolumeLevelScalar(float level,ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);[PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    }
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Manager {
        [PreserveSig] int GetAudioSessionControl(ref Guid id,int flags,out IntPtr value);
        [PreserveSig] int GetSimpleAudioVolume(ref Guid id,int flags,out IntPtr value);
        [PreserveSig] int GetSessionEnumerator(out SessionEnum value);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SessionEnum {
        [PreserveSig] int GetCount(out int count);[PreserveSig] int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)] out object value);
    }
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SessionControl {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)]out string value);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid context);
        [PreserveSig] int GetIconPath(out IntPtr value);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid value);
        [PreserveSig] int SetGroupingParam(ref Guid value,ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr value);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr value);
        [PreserveSig] int GetSessionIdentifier(out IntPtr value);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr value);
        [PreserveSig] int GetProcessId(out uint pid);
    }
    [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SimpleVolume {
        [PreserveSig] int SetMasterVolume(float value,ref Guid context);
        [PreserveSig] int GetMasterVolume(out float value);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
    }
    static void Release(object value){if(value!=null&&Marshal.IsComObject(value))try{Marshal.ReleaseComObject(value);}catch{}}
    static object Open(Guid iid){
        Enumerator en=null;Device device=null;object value=null;
        try{en=(Enumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));if(en.GetDefaultAudioEndpoint(0,1,out device)<0||device==null)return null;if(device.Activate(ref iid,23,IntPtr.Zero,out value)<0){Release(value);return null;}return value;}
        catch{return null;}finally{Release(device);Release(en);}
    }
    internal static int GetMaster(){object raw=Open(typeof(Endpoint).GUID);try{float n;return raw!=null&&((Endpoint)raw).GetMasterVolumeLevelScalar(out n)>=0?(int)Math.Round(n*100):-1;}catch{return -1;}finally{Release(raw);}}
    internal static bool SetMaster(int percent){object raw=Open(typeof(Endpoint).GUID);try{Guid ctx=Guid.Empty;return raw!=null&&((Endpoint)raw).SetMasterVolumeLevelScalar(Math.Max(0,Math.Min(100,percent))/100f,ref ctx)>=0;}catch{return false;}finally{Release(raw);}}
    internal sealed class Session:IDisposable {
        internal readonly string Name;internal int Percent;object raw;
        internal Session(string name,int percent,object raw){Name=name;Percent=percent;this.raw=raw;}
        internal bool Set(int percent){try{Guid context=Guid.Empty;if(raw==null||((SimpleVolume)raw).SetMasterVolume(percent/100f,ref context)<0)return false;Percent=percent;return true;}catch{return false;}}
        public void Dispose(){Release(raw);raw=null;}
    }
    internal static List<Session> Sessions(){
        var result=new List<Session>();object raw=Open(typeof(Manager).GUID);SessionEnum values=null;
        try{
            if(raw==null||((Manager)raw).GetSessionEnumerator(out values)<0||values==null)return result;
            int count;if(values.GetCount(out count)<0)return result;
            for(int i=0;i<Math.Min(100,count);i++){object item=null;try{
                if(values.GetSession(i,out item)<0||item==null)continue;var control=(SessionControl)item;var volume=(SimpleVolume)item;
                int state;float level;uint pid;if(control.GetState(out state)<0||state==2||volume.GetMasterVolume(out level)<0)continue;
                string name;if(control.GetDisplayName(out name)<0)name=null;
                if(String.IsNullOrWhiteSpace(name)){name="System sounds";if(control.GetProcessId(out pid)>=0&&pid!=0){try{using(var p=Process.GetProcessById((int)pid))name=p.ProcessName;}catch{name="Application";}}}
                result.Add(new Session(name,(int)Math.Round(level*100),item));item=null;
            }catch{}finally{Release(item);}}
        }catch{}finally{Release(values);Release(raw);}return result;
    }
}

internal static class QuickLaunch {
    internal sealed class Entry{internal string Name,Path;internal Entry(string name,string path){Name=name;Path=path;}}
    internal static bool Launch(string path,bool admin=false){
        try{using(var p=Process.Start(new ProcessStartInfo(path){UseShellExecute=true,Verb=admin?"runas":""})){}return true;}
        catch(System.ComponentModel.Win32Exception){return false;}catch(InvalidOperationException){return false;}
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct ShellFileInfo{public IntPtr Icon;public int Index;public uint Attributes;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string Display;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string Type;}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path,uint attributes,out ShellFileInfo info,uint size,uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    internal static Bitmap IconFor(string path){
        ShellFileInfo info;
        try{if(SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(ShellFileInfo)),0x100|1)==IntPtr.Zero||info.Icon==IntPtr.Zero)return null;
            try{using(var icon=Icon.FromHandle(info.Icon))return icon.ToBitmap();}finally{DestroyIcon(info.Icon);}
        }catch{return null;}
    }
    internal static List<Entry> Apps(){
        var result=new List<Entry>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)}){
            if(String.IsNullOrEmpty(folder))continue;var pending=new Stack<string>();pending.Push(folder);int visited=0;
            while(pending.Count>0&&visited++<400&&result.Count<1500){var dir=pending.Pop();try{
                foreach(var file in Directory.GetFiles(dir,"*.lnk")){string name=Path.GetFileNameWithoutExtension(file);if(seen.Add(name))result.Add(new Entry(name,file));}
                foreach(var child in Directory.GetDirectories(dir))if((File.GetAttributes(child)&FileAttributes.ReparsePoint)==0)pending.Push(child);
            }catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        result.Sort((a,b)=>StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name));return result;
    }
}
internal sealed class ClockState {
    internal DateTime? Deadline;
    internal TimeSpan Remaining{get{return Deadline.HasValue?Deadline.Value-DateTime.UtcNow:TimeSpan.Zero;}}
    internal bool Expired(){if(Deadline.HasValue&&Remaining<=TimeSpan.Zero){Deadline=null;return true;}return false;}
    static string Folder{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"upyay","notes");}}
    static string PathFor(DateTime date){return Path.Combine(Folder,date.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)+".txt");}
    internal static string Read(DateTime date){try{return File.ReadAllText(PathFor(date));}catch{return "";}}
    internal static bool Save(DateTime date,string note){try{Directory.CreateDirectory(Folder);File.WriteAllText(PathFor(date),note);return true;}catch{return false;}}
}
// A dock flyout, not a desktop dialog. Keep the existing WinForms input controls
// over a compositor backdrop and match the selected pill's glass/tint profile.
internal class QuickPanel:PillWindow {
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    GlassBackdrop backdrop;
    AppearanceSettings skin;
    Rectangle anchor;
    FramePump motion;
    readonly Stopwatch animation=new Stopwatch();
    int slideOffset;
    bool opened,disposing,closing,placing;
    internal QuickPanel(string name,Size size,Point point):base(name,size){
        TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        // These are compact section captions, never draggable title bars.
        var caption=LabelAt(name.ToUpperInvariant(),20,9,size.Width-40,35,true);
        caption.Font=new Font(Font.FontFamily,10,FontStyle.Bold);
        caption.ForeColor=Color.FromArgb(218,218,226);
        Attach(new Rectangle(point.X,point.Y,1,1),AppearanceSettings.Load());
        Deactivate+=delegate{
            if(!opened||closing||disposing)return;
            try{BeginInvoke((Action)delegate{if(!IsDisposed&&Visible&&!ContainsFocus&&Form.ActiveForm!=this)Close();});}catch(InvalidOperationException){}
        };
        FormClosing+=delegate{closing=true;if(motion!=null)motion.Stop();if(backdrop!=null)backdrop.Hide();};
    }
    internal static Rectangle Place(Rectangle source,Size size,Rectangle work){
        int x=Math.Max(work.Left,Math.Min(source.Left+(source.Width-size.Width)/2,work.Right-size.Width));
        int gap=3;
        bool above=source.Top+source.Height/2>work.Top+work.Height/2;
        int y=above?source.Top-size.Height-gap:source.Bottom+gap;
        if(!above&&y+size.Height>work.Bottom&&source.Top-gap-size.Height>=work.Top)y=source.Top-gap-size.Height;
        else if(above&&y<work.Top&&source.Bottom+gap+size.Height<=work.Bottom)y=source.Bottom+gap;
        y=Math.Max(work.Top,Math.Min(y,work.Bottom-size.Height));
        return new Rectangle(x,y,size.Width,size.Height);
    }
    internal void Attach(Rectangle source,AppearanceSettings theme){
        anchor=source;skin=theme.Copy();BackColor=skin.Background;
        // The tint is stable from the first frame; never fade the foreground to zero.
        Opacity=skin.Glass?Math.Max(.70,Math.Min(.84,.60+skin.Opacity*.0024)):1;
        Reposition();Shape();
    }
    void Shape(){
        if(skin==null||Width<3||Height<3)return;
        float radius=skin.Glass&&!skin.NativeAcrylic?27:skin.Radius;
        using(var path=Island.Round(new RectangleF(0,0,Width,Height),Math.Min(radius,Height/2f))){var old=Region;Region=new Region(path);if(old!=null)old.Dispose();}
    }
    Rectangle Destination(){return Place(anchor,Size,Screen.FromRectangle(anchor).WorkingArea);}
    void Reposition(){
        if(placing||skin==null||anchor.IsEmpty)return;
        placing=true;try{Rectangle dest=Destination();Location=new Point(dest.X,dest.Y+slideOffset);}finally{placing=false;}
    }
    void SyncBackdrop(){
        if(disposing||closing||skin==null||backdrop==null||!Visible||!IsHandleCreated)return;
        float radius=skin.Glass&&!skin.NativeAcrylic?27:skin.Radius;
        if(!backdrop.Shape(Bounds,Rectangle.Empty,radius)){backdrop.Dispose();backdrop=null;Opacity=1;return;}
        if(!backdrop.Visible){backdrop.Bounds=Bounds;backdrop.Show();}
        SetWindowPos(backdrop.Handle,Handle,Left,Top,Width,Height,0x10|0x40);
    }
    protected override void OnShown(EventArgs e){
        base.OnShown(e);opened=true;
        if(skin!=null&&skin.Glass){
            try{backdrop=new GlassBackdrop(skin.NativeAcrylic);if(!backdrop.Prepare()){backdrop.Dispose();backdrop=null;Opacity=1;}else SyncBackdrop();}
            catch{if(backdrop!=null){backdrop.Dispose();backdrop=null;}Opacity=1;}
        }
        // Short translation, not a distracting fade. Content is visible throughout.
        Rectangle dest=Destination();slideOffset=dest.Top>=anchor.Bottom?-8:8;Reposition();SyncBackdrop();
        animation.Restart();motion=new FramePump(this,delegate{
            double t=Math.Min(1,animation.Elapsed.TotalMilliseconds/155.0);
            slideOffset=(int)Math.Round((dest.Top>=anchor.Bottom?-8:8)*(1-Island.Smooth(t)));
            Reposition();if(t>=1)motion.Stop();
        });motion.Start();
    }
    protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);SyncBackdrop();}
    protected override void OnResize(EventArgs e){base.OnResize(e);if(skin!=null){Shape();Reposition();SyncBackdrop();}}
    protected override void OnPaint(PaintEventArgs e){
        // Paint just the optical edge and compact separator; child controls use the same tint.
        if(Width<3||Height<3)return;var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        Color rim=skin==null?PillButton.Edge:skin.Border;
        float radius=skin==null?27:skin.Glass&&!skin.NativeAcrylic?27:skin.Radius;
        var rect=new RectangleF(.8f,.8f,Width-1.6f,Height-1.6f);
        using(var path=Island.Round(rect,Math.Min(radius,Height/2f)))
        using(var brush=new LinearGradientBrush(rect,Color.FromArgb(210,GlassEffect.Rim(rim)),Color.FromArgb(95,rim),90f))
        using(var pen=new Pen(brush,1.1f))g.DrawPath(pen,path);
        if(Width>44&&Height>53)using(var pen=new Pen(Color.FromArgb(52,255,255,255)))g.DrawLine(pen,20,49,Width-20,49);
    }
    internal TextBox Field(int x,int y,int w,int h,string text,bool multiline=false){
        var field=new PillTextBox{BorderStyle=BorderStyle.None,BackColor=Color.FromArgb(34,34,39),ForeColor=PillButton.White,Font=new Font("Segoe UI",11),Text=text,Multiline=multiline,MaxLength=8000};
        if(multiline)field.Attach(this,x,y,w,h);else{field.SetBounds(x,y,w,h);Controls.Add(field);}return field;
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!this.disposing){this.disposing=true;if(motion!=null){motion.Dispose();motion=null;}if(backdrop!=null){backdrop.Dispose();backdrop=null;}}base.Dispose(disposing);
    }
}
internal sealed class LauncherPanel:QuickPanel {
    readonly TextBox search;readonly Label state;readonly PillButton[] rows=new PillButton[7];
    List<QuickLaunch.Entry> all=new List<QuickLaunch.Entry>(),filtered=new List<QuickLaunch.Entry>();int page;
    internal LauncherPanel(Point anchor):base("Application launcher",new Size(410,523),anchor){
        search=Field(20,66,370,30,"");search.AccessibleName="Search applications";state=LabelAt("Indexing installed shortcuts…",20,101,370,25,true);
        for(int i=0;i<rows.Length;i++){int index=i;rows[i]=Pill("",20,132+i*44,370,39,delegate{Launch(index);});rows[i].TextAlign=ContentAlignment.MiddleLeft;rows[i].Visible=false;}
        Pill("‹ Previous",20,451,180,34,delegate{page=Math.Max(0,page-1);Render();});Pill("Next ›",210,451,180,34,delegate{if((page+1)*7<filtered.Count)page++;Render();});
        LabelAt("Type a name to search · Enter opens first result",20,490,370,20,true);
        search.TextChanged+=delegate{Filter();};Shown+=async delegate{search.Focus();var list=await Task.Run(()=>QuickLaunch.Apps());if(IsDisposed)return;all=list;Filter();};
        search.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter&&filtered.Count>0){Launch(0);e.SuppressKeyPress=true;}};
    }
    void Filter(){page=0;filtered=all.FindAll(a=>a.Name.IndexOf(search.Text,StringComparison.CurrentCultureIgnoreCase)>=0);Render();}
    void Render(){state.Text=filtered.Count+" apps · page "+(page+1)+"/"+Math.Max(1,(filtered.Count+6)/7);for(int i=0;i<rows.Length;i++){int pos=page*7+i;rows[i].Visible=pos<filtered.Count;var old=rows[i].Image;rows[i].Image=null;if(old!=null)old.Dispose();if(pos<filtered.Count){rows[i].Text=filtered[pos].Name;rows[i].Image=QuickLaunch.IconFor(filtered[pos].Path);}}}
    void Launch(int index){int pos=page*7+index;if(pos>=filtered.Count)return;if(QuickLaunch.Launch(filtered[pos].Path))Close();else state.Text="Application could not be opened.";}
    protected override void Dispose(bool disposing){if(disposing)foreach(var row in rows){if(row!=null&&row.Image!=null){var icon=row.Image;row.Image=null;icon.Dispose();}}base.Dispose(disposing);}
}
internal sealed class SoundPanel:QuickPanel {
    readonly List<AudioControls.Session> sessions=new List<AudioControls.Session>();
    readonly Label state,master;readonly PillSlider volume;
    readonly Label[] names=new Label[5],percents=new Label[5];readonly PillSlider[] sliders=new PillSlider[5];
    int page;bool expanded;
    internal SoundPanel(Point anchor,Action changed):base("Volume",new Size(360,157),anchor){
        int n=AudioControls.GetMaster();master=LabelAt(n<0?"—":n+"%",284,61,55,33);volume=Slider(20,61,260,33,0,100,Math.Max(0,n),v=>{if(AudioControls.SetMaster(v)){master.Text=v+"%";changed();}});volume.Enabled=n>=0;
        var expand=Pill("⌄  Application mixer",20,103,320,36,delegate{expanded=!expanded;ClientSize=new Size(360,expanded?451:157);RefreshRows();});
        state=LabelAt("",20,147,320,24,true);for(int i=0;i<names.Length;i++){int index=i;names[i]=LabelAt("",20,176+i*45,125,34);percents[i]=LabelAt("",293,176+i*45,47,34);
            sliders[i]=Slider(147,176+i*45,143,34,0,100,0,v=>{int pos=page*5+index;if(pos<sessions.Count&&sessions[pos].Set(v))percents[index].Text=v+"%";});
        }
        Pill("‹",20,406,65,35,delegate{page=Math.Max(0,page-1);RefreshRows();});Pill("Refresh",94,406,172,35,Reload);Pill("›",275,406,65,35,delegate{if((page+1)*5<sessions.Count)page++;RefreshRows();});
        expand.Click+=delegate{if(expanded)Reload();};RefreshRows();
    }
    void Reload(){foreach(var s in sessions)s.Dispose();sessions.Clear();sessions.AddRange(AudioControls.Sessions());page=0;RefreshRows();}
    void RefreshRows(){state.Visible=expanded;state.Text=sessions.Count==0?"No audio sessions on default output":sessions.Count+" sessions · page "+(page+1);for(int i=0;i<names.Length;i++){int pos=page*5+i;bool show=expanded&&pos<sessions.Count;names[i].Visible=percents[i].Visible=sliders[i].Visible=show;if(show){names[i].Text=sessions[pos].Name;percents[i].Text=sessions[pos].Percent+"%";sliders[i].Value=sessions[pos].Percent;}}}
    protected override void Dispose(bool disposing){if(disposing)foreach(var s in sessions)s.Dispose();base.Dispose(disposing);}
}
internal sealed class CalendarPanel:QuickPanel {
    readonly ClockState state;readonly Label clock,month,noteDate,timerStatus;readonly TextBox note,minutes;readonly PillButton[] days=new PillButton[42];readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=250};
    DateTime selected=DateTime.Today,view=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
    internal CalendarPanel(Point anchor,ClockState state):base("Date & time",new Size(380,550),anchor){
        this.state=state;clock=LabelAt("",20,56,340,50);clock.Font=new Font("Segoe UI",26,FontStyle.Bold);month=LabelAt("",80,111,220,32);
        Pill("‹",20,111,50,32,delegate{view=view.AddMonths(-1);Render();});Pill("›",310,111,50,32,delegate{view=view.AddMonths(1);Render();});
        string[] labels={"M","T","W","T","F","S","S"};for(int i=0;i<7;i++)LabelAt(labels[i],25+i*48,147,38,22,true);
        for(int i=0;i<42;i++){int index=i;days[i]=Pill("",20+(i%7)*48,171+(i/7)*31,43,29,delegate{var date=First().AddDays(index);selected=date;view=new DateTime(date.Year,date.Month,1);Render();LoadNote();});}
        noteDate=LabelAt("",20,365,340,28,true);note=Field(20,396,340,56,"",true);Pill("Save note",20,459,148,34,delegate{noteDate.Text=ClockState.Save(selected,note.Text)?"Saved · "+selected.ToString("D"):"Could not save note";});
        minutes=Field(20,508,57,25,"5");minutes.AccessibleName="Timer minutes";Pill("Start",84,502,78,35,delegate{int n;if(Int32.TryParse(minutes.Text,out n)&&n>=1&&n<=1440){state.Deadline=DateTime.UtcNow.AddMinutes(n);UpdateTime();}else timerStatus.Text="1–1440 min";});Pill("Stop",170,502,68,35,delegate{state.Deadline=null;UpdateTime();});
        timerStatus=LabelAt("",246,502,114,35,true);tick.Tick+=delegate{UpdateTime();};Render();LoadNote();UpdateTime();tick.Start();
    }
    DateTime First(){return view.AddDays(-(((int)view.DayOfWeek+6)%7));}
    void Render(){month.Text=view.ToString("MMMM yyyy");for(int i=0;i<42;i++){DateTime date=First().AddDays(i);days[i].Text=date.Day.ToString();days[i].Selected=date==selected;days[i].TextColor=date.Month==view.Month?(Color?)null:Color.Gray;}}
    void LoadNote(){noteDate.Text="Note · "+selected.ToString("D");note.Text=ClockState.Read(selected);}
    void UpdateTime(){clock.Text=DateTime.Now.ToString("HH:mm:ss");timerStatus.Text=state.Deadline.HasValue?(state.Remaining>TimeSpan.Zero?state.Remaining.ToString(@"hh\:mm\:ss"):"Finished"):"Timer off";}
    protected override void Dispose(bool disposing){if(disposing)tick.Dispose();base.Dispose(disposing);}
}
internal sealed class NetworkPanel:QuickPanel {
    readonly Label state;readonly PillButton[] rows=new PillButton[5];List<WifiNetworks.Entry> networks=new List<WifiNetworks.Entry>();int page;bool loading;
    internal NetworkPanel(Point anchor):base("Network",new Size(400,430),anchor){
        state=LabelAt("Checking network…",20,61,360,62,true);
        for(int i=0;i<rows.Length;i++){int index=i;rows[i]=Pill("",20,129+i*47,360,41,delegate{int pos=page*5+index;if(pos>=networks.Count)return;var entry=networks[pos];if(entry.Connected){if(WifiNetworks.Change(entry,false))state.Text="Disconnect requested";}else if(!String.IsNullOrEmpty(entry.Profile)){if(WifiNetworks.Change(entry,true))state.Text="Connection requested";else state.Text="Windows refused connection";}else state.Text="New Wi-Fi profiles must be created in Windows first.";});rows[i].TextAlign=ContentAlignment.MiddleLeft;}
        Pill("‹",20,370,65,36,delegate{page=Math.Max(0,page-1);Render();});Pill("Refresh",95,370,210,36,Reload);Pill("›",315,370,65,36,delegate{if((page+1)*5<networks.Count)page++;Render();});
        Shown+=delegate{Reload();};
    }
    async void Reload(){if(loading)return;loading=true;state.Text="Reading nearby Wi-Fi networks…";var result=await Task.Run(()=>WifiNetworks.Read());if(IsDisposed)return;loading=false;networks=result;page=0;
        var labels=new List<string>();try{foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())if(nic.OperationalStatus==OperationalStatus.Up&&nic.NetworkInterfaceType!=NetworkInterfaceType.Loopback)labels.Add(nic.Name);}catch{}
        state.Text=(NetworkInterface.GetIsNetworkAvailable()?"Connected":"Offline")+(labels.Count>0?" · "+String.Join(", ",labels.ToArray()):"")+"\n"+(networks.Count==0?"No Wi-Fi list available":"Nearby Wi-Fi · choose a saved profile to connect");Render();}
    void Render(){for(int i=0;i<rows.Length;i++){int pos=page*5+i;rows[i].Visible=pos<networks.Count;if(pos<networks.Count){var n=networks[pos];rows[i].Selected=n.Connected;rows[i].Text=n.Name+"  ·  "+n.Signal+"%"+(n.Secure?"  ·  Locked":"")+(n.Connected?"  ·  Disconnect":String.IsNullOrEmpty(n.Profile)?"  ·  New":"  ·  Connect");}}}
}

internal static class WifiNetworks {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct InterfaceInfo{public Guid Id;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Description;public int State;}
    [StructLayout(LayoutKind.Sequential)] struct Ssid{public uint Length;[MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] Bytes;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct AvailableNetwork{
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Profile;
        public Ssid Ssid;public int BssType;public uint Bssids;public int Connectable;public uint Reason,PhyCount;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=8)]public int[] Phy;public int MorePhy;public uint Signal;public int Security,Auth,Cipher;public uint Flags,Reserved;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Params{
        public int Mode;[MarshalAs(UnmanagedType.LPWStr)]public string Profile;public IntPtr Ssid,Bssid;public int BssType;public uint Flags;
    }
    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version,IntPtr reserved,out uint negotiated,out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle,IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(IntPtr handle,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")] static extern uint WlanGetAvailableNetworkList(IntPtr handle,ref Guid id,uint flags,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")] static extern uint WlanConnect(IntPtr handle,ref Guid id,ref Params parameters,IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanDisconnect(IntPtr handle,ref Guid id,IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr ptr);
    internal sealed class Entry{internal Guid Id;internal string Name,Profile;internal int Signal;internal bool Secure,Connected;}
    internal static List<Entry> Read(){
        var result=new List<Entry>();IntPtr handle=IntPtr.Zero,interfaces=IntPtr.Zero;uint negotiated;
        try{
            if(WlanOpenHandle(2,IntPtr.Zero,out negotiated,out handle)!=0||WlanEnumInterfaces(handle,IntPtr.Zero,out interfaces)!=0||interfaces==IntPtr.Zero)return result;
            int count=Math.Max(0,Math.Min(16,Marshal.ReadInt32(interfaces))),size=Marshal.SizeOf(typeof(InterfaceInfo)),networkSize=Marshal.SizeOf(typeof(AvailableNetwork));
            for(int i=0;i<count;i++){var info=(InterfaceInfo)Marshal.PtrToStructure(IntPtr.Add(interfaces,8+i*size),typeof(InterfaceInfo));IntPtr list=IntPtr.Zero;
                try{if(WlanGetAvailableNetworkList(handle,ref info.Id,0,IntPtr.Zero,out list)!=0||list==IntPtr.Zero)continue;int n=Math.Max(0,Math.Min(250,Marshal.ReadInt32(list)));
                    for(int j=0;j<n;j++){var item=(AvailableNetwork)Marshal.PtrToStructure(IntPtr.Add(list,8+j*networkSize),typeof(AvailableNetwork));if(item.Ssid.Length==0||item.Ssid.Length>32)continue;
                        string name=Encoding.UTF8.GetString(item.Ssid.Bytes,0,(int)item.Ssid.Length);result.Add(new Entry{Id=info.Id,Name=name,Profile=item.Profile,Signal=(int)Math.Min(100U,item.Signal),Secure=item.Security!=0,Connected=(item.Flags&1)!=0});}
                }finally{if(list!=IntPtr.Zero)WlanFreeMemory(list);}
            }
        }catch{}finally{if(interfaces!=IntPtr.Zero)WlanFreeMemory(interfaces);if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);}
        result.Sort((a,b)=>a.Connected!=b.Connected?(a.Connected?-1:1):b.Signal.CompareTo(a.Signal));return result;
    }
    internal static bool Change(Entry entry,bool connect){
        IntPtr handle=IntPtr.Zero;uint version;
        try{if(WlanOpenHandle(2,IntPtr.Zero,out version,out handle)!=0)return false;Guid id=entry.Id;if(!connect)return WlanDisconnect(handle,ref id,IntPtr.Zero)==0;
            if(String.IsNullOrEmpty(entry.Profile))return false;var p=new Params{Mode=0,Profile=entry.Profile,BssType=3};return WlanConnect(handle,ref id,ref p,IntPtr.Zero)==0;
        }catch{return false;}finally{if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);}
    }
}
