using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program
{
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [STAThread] static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--self-test") return VioletOS.Program.SelfTest();
        if(args.Length>0&&args[0]=="--taskbar-auto-hide"){
            if(args.Length!=2||(args[1]!="on"&&args[1]!="off"))return 2;
            return WindowsTaskbar.SetAutoHide(args[1]=="on")?0:1;
        }
        try { SetProcessDPIAware(); } catch { }
        bool first;
        using (var mutex = new System.Threading.Mutex(true, "Local\\VioletIslandDesktop", out first))
        {
            if (!first) return 0;
            if(args.Length>0&&args[0]=="--restore-native-taskbar")return NativeTaskbarStyle.Recover()?0:1;
            NativeTaskbarStyle.Recover();
            UpdateFeed.ConfigureNetwork();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Island());
        }
        return 0;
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
    [DllImport("user32.dll",SetLastError=true)] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    private const int TranslatorHotkey=0x5A12,TyperHotkey=0x5A13;
    private bool translatorHotkeyRegistered,typerHotkeyRegistered;
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);

    private readonly Timer timer = new Timer();
    private readonly FramePump frames;
    private int refreshRate=60;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly Font main = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font small = new Font("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font tiny = new Font("Segoe UI", 10, FontStyle.Bold, GraphicsUnit.Pixel);
    private static readonly Color White = Color.FromArgb(245,245,245);
    private static readonly Color Muted = Color.FromArgb(207,207,212);
    private static readonly Color Accent = Color.FromArgb(232,232,232);
    private readonly float scale;
    private const int LogicalWidth = 348, MiniHeight = 54, ExpandedHeight = 252;
    private static readonly byte[] MediaKeys = { 0xAE, 0xAD, 0xAF, 0xB1, 0xB3, 0xB0 };
    private static readonly string[] ActionNames = { "Volume down", "Mute / unmute", "Volume up", "Previous track", "Play / pause", "Next track" };
    private int hoveredAction = -1;
    private readonly double[] buttonGlow = new double[6];
    private readonly Tween slide = new Tween(1);
    private readonly Tween stretch = new Tween(0);
    private bool expanded, manuallyHidden, edgeHide = true, fullscreenHide = true, fullscreen;
    private double reveal = 1, growth;
    private long lastFrame, lastSample, lastFullscreenCheck, hoverUntil = 2000;
    private IntPtr lastExternalForeground;
    internal bool DockPointerHeld{get{return pressedModule!=null;}}
    internal IntPtr ActiveAppWindow{get{return lastExternalForeground;}}
    private ulong prevIdle, prevTotal;
    private double cpu, ramUsed, ramTotal;
    private int battery = -1;
    private bool plugged;
    private IslandMenu popup;
    private QuickPanel quickPanel;private DockKind? quickKind;
    private readonly ClockState clockState=new ClockState();
    private bool OpeningPanel {get{return settingsOpen||quickPanel!=null||(translator!=null&&!translator.IsDisposed&&translator.Visible)||(typer!=null&&!typer.IsDisposed&&typer.Visible);}}
    private readonly DockManager modules;
    private readonly NativeTaskbarStyle nativeTaskbar=new NativeTaskbarStyle();
    private Task<UpdateCheckResult> updateCheck;
    private UpdateOffer availableUpdate;
    private UpdatePanel updatePanel;
    private long nextUpdateCheck=2000,lastOfferedUpdate;
    private bool manualUpdateCheck;
    private DockItem pressedModule;
    private Point modulePressed, moduleGrab;
    private bool moduleDragging;
    private int CoreOffset {get{return modules==null?0:modules.LeftWidth;}}
    private int CompositeWidth {get{return modules==null?LogicalWidth:modules.TotalWidth;}}
    private float PanelRadius {get{return appearance.Glass&&!appearance.NativeAcrylic?MiniHeight/2f:appearance.Radius;}}
    private float LogicalHeight{get{return (float)(MiniHeight+(ExpandedHeight-MiniHeight)*growth);}}
    private float VisualScaleX{get{return Math.Max(.01f,Width/(float)CompositeWidth);}}
    private float VisualScaleY{get{return Math.Max(.01f,Height/LogicalHeight);}}
    internal AppearanceSettings DockTheme {get{return appearance;}}
    private VioletOS.Desktop workspace;
    private TranslatorWindow translator;
    private LiveSelectController liveSelect;
    private LiveTyperWindow typer;
    private bool typerOpening,typerConsent;
    private AppearanceSettings appearance = AppearanceSettings.Load();
    private System.Drawing.Icon ownedIcon;
    private bool shuttingDown;
    private bool glassReady,applyingGlass;
    private GlassLayer glass;

    public Island()
    {
        Text = "upyay";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = appearance.AlwaysOnTop;
        fullscreenHide=appearance.FullscreenHide;
        BackColor = Color.FromArgb(10,10,10);
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        using (Graphics g = CreateGraphics()) scale = Math.Max(0.75f,g.DpiX / 96f);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Island.ico")) {
            if (stream != null) using (var original = new System.Drawing.Icon(stream))
                ownedIcon = (System.Drawing.Icon)original.Clone();
        }
        if(ownedIcon != null) Icon = ownedIcon;
        tray.Icon = ownedIcon ?? SystemIcons.Application;
        tray.Text = "upyay";
        tray.Visible = true;
        frames=new FramePump(this,TickFrame);
        modules=new DockManager(this,scale);
        Shown+=delegate{modules.Start();if(appearance.NativeTaskbar)nativeTaskbar.Toggle();nativePreferenceReady=true;SyncNativePreference();};
        refreshRate=DisplayCadence.RefreshRate(Screen.PrimaryScreen);
        tray.MouseUp += delegate(object s, MouseEventArgs e) {
            if(e.Button==MouseButtons.Right) ShowMenu(System.Windows.Forms.Cursor.Position);
            else if(e.Button==MouseButtons.Left) {
                manuallyHidden = false;
                hoverUntil = clock.ElapsedMilliseconds + 1800;
                TickFrame();
            }
        };
        MouseDown += delegate(object s,MouseEventArgs e) {
            if(e.Button!=MouseButtons.Left)return;
            pressedModule=modules.HitAttached(new PointF(e.X/VisualScaleX,e.Y/VisualScaleY));
            if(pressedModule!=null){
                var r=modules.AttachedRect(pressedModule);
                modulePressed=System.Windows.Forms.Cursor.Position;moduleGrab=new Point((int)((e.X/VisualScaleX-r.X)*scale),(int)(e.Y/VisualScaleY*scale));
                moduleDragging=false;Capture=true;
            }
        };
        MouseMove += delegate(object s, MouseEventArgs e) {
            if(pressedModule!=null){
                Point now=System.Windows.Forms.Cursor.Position;
                if(!moduleDragging&&(Math.Abs(now.X-modulePressed.X)>5||Math.Abs(now.Y-modulePressed.Y)>5)){
                    moduleDragging=true;modules.DetachForDrag(pressedModule,now,moduleGrab);
                }
                if(moduleDragging)modules.Move(pressedModule,now,moduleGrab);
                return;
            }
            modules.HoverAttached(new PointF(e.X/VisualScaleX,e.Y/VisualScaleY)); SetHovered(HitAction(e.Location)); if(!frames.Running) TickFrame();
        };
        MouseLeave += delegate { modules.ClearHover(null); SetHovered(-1); if(!frames.Running) TickFrame(); };
        MouseCaptureChanged+=delegate{if(pressedModule!=null&&!Capture){var item=pressedModule;pressedModule=null;if(moduleDragging)modules.CancelDrag(item);moduleDragging=false;}};
        MouseUp += delegate(object s, MouseEventArgs e) {
            if(e.Button==MouseButtons.Left && pressedModule!=null){
                var item=pressedModule;pressedModule=null;Capture=false;
                if(moduleDragging)modules.Drop(item,System.Windows.Forms.Cursor.Position);
                else modules.Click(item,e.X/VisualScaleX-modules.AttachedRect(item).X);
                moduleDragging=false;return;
            }
            if(e.Button == MouseButtons.Left) {
                int action=HitAction(e.Location);
                if(action>=0) InvokeMedia(action); else {float x=e.X/VisualScaleX-CoreOffset,y=e.Y/VisualScaleY;if(expanded&&growth>.91&&y>=204&&y<=245){int tool=(int)((x-20)/104);if(x>=20&&x<328&&tool>=0&&tool<3)LaunchTool(tool);}else if(x>=0&&x<49&&y<54)ShowAppearance();else if(x>=49&&x<134&&y<54)ShowQuick(modules.Attached(DockKind.Clock)?DockKind.Start:DockKind.Clock,CoreAnchor(49,85),appearance);else if(x>=232&&x<310&&y<54)ShowQuick(DockKind.Power,CoreAnchor(232,78),appearance);else Toggle();}
            }
            else if(e.Button == MouseButtons.Right){
                var item=modules.HitAttached(new PointF(e.X/VisualScaleX,e.Y/VisualScaleY));
                if(item!=null)modules.Menu(item,System.Windows.Forms.Cursor.Position);else ShowMenu(System.Windows.Forms.Cursor.Position);
            }
        };
        Cursor = Cursors.Hand;
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e) {
            if(e.KeyCode==Keys.Escape && expanded) Toggle();
        };
        ApplyAppearance(appearance);
        LayoutFrame();
        ReadStats();
        timer.Interval = 60;
        timer.Tick += delegate { TickFrame(); };
        timer.Start();
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    private void CheckForUpdates(){
        manualUpdateCheck=true;if(updateCheck==null)nextUpdateCheck=0;TickUpdates(clock.ElapsedMilliseconds);
    }
    private void TickUpdates(long now){
        if(updateCheck!=null&&updateCheck.IsCompleted){
            var result=updateCheck.Status==TaskStatus.RanToCompletion?updateCheck.Result:new UpdateCheckResult{Error="Update check failed."};updateCheck=null;
            if(result.Error==null)availableUpdate=result.Offer;
            if(manualUpdateCheck){manualUpdateCheck=false;if(result.Offer!=null)ShowUpdate();else if(result.Error!=null)ShowUpdateError(result.Error);else PillNotice.Show("upyay · Updates","You are on the latest successful build (#"+BuildInfo.RunNumber+").");}
        }
        if(updateCheck==null&&now>=nextUpdateCheck){nextUpdateCheck=now+3*60*1000;updateCheck=Task.Run(()=>UpdateFeed.Check());}
        if(availableUpdate!=null&&availableUpdate.RunNumber>lastOfferedUpdate&&!fullscreen&&!manuallyHidden&&!OpeningPanel&&popup==null)ShowUpdate();
        if(fullscreen&&updatePanel!=null&&!updatePanel.IsDisposed)updatePanel.Close();
    }
    private void ShowUpdateError(string error){
        var work=Screen.PrimaryScreen.WorkingArea;
        Rectangle anchor=Visible?new Rectangle(Left,Top,Width,(int)Math.Round(MiniHeight*VisualScaleY)):new Rectangle(work.Left+work.Width/2,work.Top+6,1,1);
        using(var panel=new UpdateErrorPanel(error,new Point(anchor.Left+anchor.Width/2,anchor.Top))){panel.Attach(anchor,appearance);panel.ShowDialog();}
    }
    private void ShowUpdate(){
        if(availableUpdate==null||shuttingDown||fullscreen)return;
        if(updatePanel!=null&&!updatePanel.IsDisposed){updatePanel.Activate();return;}
        var work=Screen.PrimaryScreen.WorkingArea;
        Rectangle anchor=Visible?new Rectangle(Left,Top,Width,(int)Math.Round(MiniHeight*VisualScaleY)):new Rectangle(work.Left+work.Width/2,work.Top+6,1,1);
        var panel=new UpdatePanel(availableUpdate,new Point(anchor.Left+anchor.Width/2,anchor.Top));
        panel.Attach(anchor,appearance);updatePanel=panel;lastOfferedUpdate=availableUpdate.RunNumber;
        panel.FormClosed+=delegate{if(updatePanel==panel)updatePanel=null;};panel.Show();
    }
    private void Toggle() { expanded = !expanded; hoverUntil = clock.ElapsedMilliseconds + 500; if(!frames.Running) TickFrame(); }
    private void ShowMenu(Point anchor)
    {
        if(popup != null) { popup.Dismiss(); return; }
        popup = new IslandMenu(scale, ownedIcon);
        popup.Add(availableUpdate!=null?"Update available · #"+availableUpdate.RunNumber:"Check for updates",availableUpdate!=null,CheckForUpdates);
        popup.Add("Translator · Ctrl+Alt+T",false,ShowTranslator);
        popup.Add("Live Typer / T9 · Ctrl+Alt+Y",false,ShowTyper);
        popup.Add(expanded ? "Collapse" : "Expand", false, delegate {
            manuallyHidden = false; hoverUntil = clock.ElapsedMilliseconds + 1200; Toggle();
        });
        popup.Add("Workspace", false, ShowWorkspace);
        popup.Add(manuallyHidden ? "Show island" : "Hide until tray click", false, delegate {
            manuallyHidden = !manuallyHidden;
            if(!manuallyHidden) hoverUntil = clock.ElapsedMilliseconds + 1600;
        });
        popup.Add("Applications", false, delegate{ShowQuick(DockKind.Start);});
        popup.Add("Task Manager", false, delegate{LaunchTool(0);});
        popup.Add("Terminal", false, delegate{LaunchTool(1);});
        popup.Add("PowerShell · Administrator", false, delegate{LaunchTool(2);});
        popup.Add("Exit", false, delegate { Close(); });
        popup.FormClosed += delegate { popup = null; hoverUntil = Math.Max(hoverUntil,clock.ElapsedMilliseconds+350); };
        popup.OpenAt(anchor,appearance);
    }
    private void LaunchTool(int tool){
        if(tool==0){QuickLaunch.Launch(System.IO.Path.Combine(Environment.SystemDirectory,"taskmgr.exe"));return;}
        if(tool==1){if(!QuickLaunch.Launch("wt.exe"))QuickLaunch.Launch(System.IO.Path.Combine(Environment.SystemDirectory,"cmd.exe"));return;}
        if(tool==2)QuickLaunch.Launch(System.IO.Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe"),true);
    }
    internal Rectangle DockAnchor(RectangleF r){return new Rectangle(Left+(int)Math.Round(r.X*VisualScaleX),Top+(int)Math.Round(r.Y*VisualScaleY),Math.Max(1,(int)Math.Round(r.Width*VisualScaleX)),Math.Max(1,(int)Math.Round(r.Height*VisualScaleY)));}
    private Rectangle CoreAnchor(int x,int w){return DockAnchor(new RectangleF(CoreOffset+x,0,w,MiniHeight));}
    internal void ShowQuick(DockKind kind){Point point=Cursor.Position;ShowQuick(kind,new Rectangle(point.X,point.Y,1,1),appearance);}
    internal void ShowQuick(DockKind kind,Rectangle anchor,AppearanceSettings theme){
        if(shuttingDown)return;
        if(quickPanel!=null&&!quickPanel.IsDisposed){bool same=quickKind==kind;if(same){quickPanel.Dismiss();RefreshDockVisuals();return;}quickPanel.Close();}
        Point at=new Point(anchor.Left+anchor.Width/2,anchor.Top+anchor.Height/2);QuickPanel panel=null;
        switch(kind){
            case DockKind.Start:panel=new LauncherPanel(at);break;
            case DockKind.Sound:panel=new SoundPanel(at,delegate{modules.UpdateVolume();Invalidate();});break;
            case DockKind.Network:panel=new NetworkPanel(at);break;
            case DockKind.Clock:panel=new CalendarPanel(at,clockState);break;
            case DockKind.Power:
                panel=new QuickPanel("Battery",new Size(330,177),at);
                panel.LabelAt(battery<0?"No battery information":battery+"% · "+(plugged?"Charging / plugged in":"On battery"),20,60,290,38);
                if(battery>=0){var bar=panel.Slider(20,106,290,34,0,100,battery,delegate{});bar.Enabled=false;}break;
            case DockKind.Translator:
                panel=new QuickPanel("Translation",new Size(340,234),at);
                var p=panel;
                p.LabelAt("Online translation · Local T9",20,59,300,25,true);
                p.Pill("Open translator & Live Select",20,92,300,40,delegate{p.Close();ShowTranslator();});
                p.Pill("Live Typer / T9",20,139,300,40,delegate{p.Close();ShowTyper();},true);
                p.LabelAt("Ctrl+Alt+T  ·  Ctrl+Alt+Y",20,187,300,30,true);break;
        }
        if(panel==null)return;
        panel.Attach(anchor,theme);quickPanel=panel;quickKind=kind;panel.FormClosed+=delegate{if(quickPanel==panel){quickPanel=null;quickKind=null;}hoverUntil=clock.ElapsedMilliseconds+1200;RefreshDockVisuals();};
        RevealForDock();panel.Show(this);panel.Activate();RefreshDockVisuals();
        if(IsHandleCreated)BeginInvoke((Action)delegate{if(!shuttingDown)RefreshDockVisuals();});
    }
    private void RefreshDockVisuals(){
        if(shuttingDown||!Visible||IsDisposed)return;
        if(glass!=null&&glass.Active){SyncGlass();RenderGlass();}else{Invalidate();Update();}
        if(modules!=null)modules.RefreshVisibleLayers();
    }
    private void ShowWorkspace()
    {
        if(workspace == null || workspace.IsDisposed) {
            workspace = new VioletOS.Desktop(null);
            workspace.FormClosed += delegate { workspace = null; };
            workspace.Show();
        }
        if(workspace.WindowState == FormWindowState.Minimized) workspace.WindowState = FormWindowState.Normal;
        workspace.Activate();
    }
    internal void ShowTranslator(){OpenTranslator(false);}
    private void OpenTranslator(bool paste){
        if(shuttingDown)return;
        if(translator==null||translator.IsDisposed){
            if(liveSelect==null)liveSelect=new LiveSelectController();
            translator=new TranslatorWindow(liveSelect,ShowTyper);
            translator.FormClosed+=delegate{translator=null;};
            translator.Show();
        }
        if(translator.WindowState==FormWindowState.Minimized)translator.WindowState=FormWindowState.Normal;
        if(!translator.Visible)translator.Show();
        if(paste)translator.PasteClipboard();
        translator.Activate();
    }
    internal async void ShowTyper(){
        if(shuttingDown||typerOpening)return;
        IntPtr fg=GetForegroundWindow();
        if(!ForegroundSelection.External(fg)&&typer!=null&&!typer.IsDisposed&&typer.Visible){typer.Resume();return;}
        typerOpening=true;
        try{
            TyperDestination destination=null;
            if(ForegroundSelection.External(fg)){
                var capture=Task.Run(()=>TyperDestination.Capture(fg));
                if(await Task.WhenAny(capture,Task.Delay(450))==capture)destination=await capture;
            }
            if(shuttingDown)return;
            if(!typerConsent){
                using(var dialog=new PillWindow("Live Typer",new Size(500,233))){
                    dialog.Header("Live Typer / T9",500);
                    dialog.LabelAt("T9 uses local Windows spelling dictionaries. Translation modes send only the draft typed here to MyMemory. No other keyboard input is read. Insert is explicit and never sends a message.",20,62,460,100,true);
                    dialog.Pill("Cancel",20,174,220,38,dialog.Close);
                    dialog.Pill("Enable",252,174,228,38,delegate{dialog.DialogResult=DialogResult.OK;dialog.Close();},true);
                    if(dialog.ShowDialog()!=DialogResult.OK)return;
                }
                typerConsent=true;
            }
            if(typer==null||typer.IsDisposed){typer=new LiveTyperWindow();typer.FormClosed+=delegate{typer=null;};}
            typer.Open(destination);
        }catch(Exception){PillNotice.Show("Live Typer","Unable to open the composer.");}
        finally{typerOpening=false;}
    }
    private SettingsCenter settingsCenter;
    private bool nativePreferenceReady;
    private bool settingsOpen{get{return settingsCenter!=null&&!settingsCenter.IsDisposed;}}
    private void SaveProfile(){if(!appearance.Save())PillNotice.Show("Settings","Could not save your profile.");}
    private void SyncNativePreference(){if(!nativePreferenceReady)return;if(appearance.NativeTaskbar!=nativeTaskbar.Enabled){appearance.NativeTaskbar=nativeTaskbar.Enabled;SaveProfile();if(settingsOpen)settingsCenter.RefreshCards();}}
    private void ToggleNativeStyle(){nativeTaskbar.Toggle();SyncNativePreference();}
    private void ToggleAlwaysOnTop(){TopMost=!TopMost;appearance.AlwaysOnTop=TopMost;modules.ApplyTopMost(TopMost);SyncGlass();SaveProfile();}
    private void ToggleFullscreenPreference(){fullscreenHide=!fullscreenHide;appearance.FullscreenHide=fullscreenHide;fullscreen=false;if(!fullscreenHide){modules.SetFullscreen(false);nativeTaskbar.SetFullscreen(false);}SaveProfile();}
    private void ShowAppearance(){
        if(settingsOpen){settingsCenter.Dismiss();return;}
        var center=new SettingsCenter(()=>appearance,delegate{using(var dialog=new AppearanceDialog(()=>appearance,ApplyAppearance))dialog.ShowDialog(centerOwner());},()=>modules.Enabled,modules.Toggle,modules.ShowSettings,modules.ShowDockAppearance,()=>nativeTaskbar.Enabled,ToggleNativeStyle,ToggleAlwaysOnTop,ToggleFullscreenPreference,ShowTranslator,ShowTyper,ShowWallpaperPreview,CheckForUpdates);
        settingsCenter=center;center.FormClosed+=delegate{if(settingsCenter==center)settingsCenter=null;};RevealForDock();center.Show();center.Activate();
    }
    private Form centerOwner(){return settingsCenter;}
    private void ShowWallpaperPreview(){using(var preview=new WallpaperPreview())preview.ShowDialog(centerOwner());}
    private int CompositeLeft(Rectangle screen,int total,int leftWing){
        int coreWidth=(int)Math.Round(LogicalWidth*scale),w=(int)Math.Round(total*scale),margin=(int)Math.Round(16*scale);
        int coreLeft=appearance.Alignment==0?screen.Left+margin:appearance.Alignment==2?screen.Right-coreWidth-margin:screen.Left+(screen.Width-coreWidth)/2;
        return Math.Max(screen.Left,Math.Min(coreLeft-(int)Math.Round(leftWing*scale),screen.Right-w));
    }
    private int IslandCenter(Rectangle screen){return CompositeLeft(screen,CompositeWidth,CoreOffset)+(int)Math.Round(CompositeWidth*scale)/2;}
    private void ApplyAppearance(AppearanceSettings value)
    {
        appearance=value;
        nativeTaskbar.SetTheme(appearance.Border);
        ApplyGlass();
        edgeHide=value.AutoHide;
        manuallyHidden=false;
        hoverUntil=clock.ElapsedMilliseconds+1600;
        if(glass==null||!glass.Active){Region old=Region; Region=null; if(old!=null) old.Dispose();}
        LayoutFrame();
        if(modules!=null)modules.UpdateTheme();
        if(Visible&&glass!=null&&glass.Active)RenderGlass();Invalidate();
    }
    private void ApplyGlass(){
        if(applyingGlass)return;glassReady=true;applyingGlass=true;
        try{if(glass==null)glass=new GlassLayer(this,UpdateShape);glass.Configure(appearance.Glass,appearance.Opacity,appearance.NativeAcrylic);}
        finally{applyingGlass=false;}
        Invalidate();
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);translatorHotkeyRegistered=RegisterHotKey(Handle,TranslatorHotkey,0x4003,0x54);typerHotkeyRegistered=RegisterHotKey(Handle,TyperHotkey,0x4003,0x59);if(glassReady&&!applyingGlass)ApplyGlass();}
    protected override void OnHandleDestroyed(EventArgs e){if(translatorHotkeyRegistered){UnregisterHotKey(Handle,TranslatorHotkey);translatorHotkeyRegistered=false;}if(typerHotkeyRegistered){UnregisterHotKey(Handle,TyperHotkey);typerHotkeyRegistered=false;}base.OnHandleDestroyed(e);}
    protected override void OnPaintBackground(PaintEventArgs e){if(glass==null||!glass.Active)base.OnPaintBackground(e);}
    private void SyncGlass(){
        if(glass==null||!glass.Active)return;
        Rectangle header,body;GlassGeometry.Split(Bounds,(int)Math.Round(CoreOffset*VisualScaleX),(int)Math.Round(LogicalWidth*VisualScaleX),(int)Math.Round(MiniHeight*VisualScaleY),appearance.NativeAcrylic?(int)Math.Round(10*VisualScaleY):0,out header,out body);
        glass.Sync(header,body,PanelRadius*Math.Min(VisualScaleX,VisualScaleY),IslandReveal.Alpha(reveal));
    }
    private void RenderGlass(){if(glass==null||!glass.Active)return;glass.Present(delegate(Graphics g){PaintIsland(g,true,glass.Native);},IslandReveal.Alpha(reveal));SyncGlass();}
    protected override void OnInvalidated(InvalidateEventArgs e){base.OnInvalidated(e);if(glass!=null)glass.Queue(RenderGlass);}
    protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);SyncGlass();}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(glass!=null&&glass.Active&&Visible)RenderGlass();else SyncGlass();}
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(Visible)WindowOrder.Raise(this,IntPtr.Zero);SyncGlass();if(glass!=null)glass.Queue(RenderGlass);}
    protected override void WndProc(ref Message m){
        // A dock click must not steal focus before its flyout receives the toggle.
        if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
        if(m.Msg==0x0312&&m.WParam.ToInt32()==TranslatorHotkey){OpenTranslator(true);m.Result=IntPtr.Zero;return;}
        if(m.Msg==0x0312&&m.WParam.ToInt32()==TyperHotkey){ShowTyper();m.Result=IntPtr.Zero;return;}
        if(glass!=null&&glass.Active){if(m.Msg==0x14){m.Result=new IntPtr(1);return;}if(m.Msg==0x0F){glass.ValidatePaint();RenderGlass();m.Result=IntPtr.Zero;return;}}
        base.WndProc(ref m);if(m.Msg==0x031E&&glassReady&&!applyingGlass)ApplyGlass();}
    internal Rectangle DockTargetBounds {get{
        Rectangle screen=Screen.PrimaryScreen.Bounds;int w=(int)Math.Round(CompositeWidth*scale);
        return new Rectangle(CompositeLeft(screen,CompositeWidth,CoreOffset),screen.Top+(int)Math.Round(8*scale),w,(int)Math.Round(MiniHeight*scale));
    }}
    internal Rectangle PredictDockBounds(DockItem item,int side){
        int total=CompositeWidth+item.Width,left=CoreOffset+(side<0?item.Width:0);
        int x=side<0?0:left+LogicalWidth;
        foreach(var m in modules.Items){if(m==item)break;if(m.Side==side)x+=m.Width;}
        var screen=Screen.PrimaryScreen.Bounds;int w=(int)Math.Round(total*scale);
        return new Rectangle(CompositeLeft(screen,total,left)+(int)Math.Round(x*scale),screen.Top+(int)Math.Round(8*scale),(int)Math.Round(item.Width*scale),(int)Math.Round(MiniHeight*scale));
    }
    internal void RevealForDock(){manuallyHidden=false;hoverUntil=clock.ElapsedMilliseconds+1600;if(!frames.Running)TickFrame();}
    internal void RelayoutDock(){
        Region previous=Region;Region=null;if(previous!=null)previous.Dispose();LayoutFrame();Invalidate();
    }
    internal static double Smooth(double t)
    {
        t=Math.Max(0,Math.Min(1,t));
        // Quintic easing: zero velocity and acceleration at both ends.
        return t*t*t*(t*(t*6-15)+10);
    }
    private sealed class Tween
    {
        private double start, target, value;
        private long started;
        private int duration;
        public Tween(double initial) { start=target=value=initial; }
        public double Step(double goal,long now,int milliseconds)
        {
            value=Sample(now);
            if(goal!=target) { start=value; target=goal; started=now; duration=milliseconds; }
            return value=Sample(now);
        }
        private double Sample(long now)
        {
            if(duration==0 || now>=started+duration) return target;
            return start+(target-start)*Smooth((now-started)/(double)duration);
        }
    }
    private RectangleF ActionRect(int index) { return new RectangleF(17+53*index,145,47,39); }
    private int HitAction(Point point)
    {
        if(!expanded || growth<0.91) return -1;
        for(int i=0;i<MediaKeys.Length;i++)
            if(ActionRect(i).Contains(point.X/VisualScaleX-CoreOffset,point.Y/VisualScaleY)) return i;
        return -1;
    }
    private void SetHovered(int index)
    {
        if(index==hoveredAction) return;
        hoveredAction=index;
        if(Visible) Invalidate();
    }
    private void InvokeMedia(int index)
    {
        if(index<0 || index>=MediaKeys.Length) return;
        // Standard Windows multimedia keys; no player-specific integration.
        byte key=MediaKeys[index];
        keybd_event(key,0,0,UIntPtr.Zero);
        keybd_event(key,0,2,UIntPtr.Zero);
        hoverUntil=clock.ElapsedMilliseconds+900;
    }
    private void TickFrame()
    {
        if(shuttingDown) return;
        long now = clock.ElapsedMilliseconds;
        double dt = Math.Max(1,Math.Min(100,now-lastFrame));
        lastFrame = now;
        if(clockState.Expired()){System.Media.SystemSounds.Asterisk.Play();tray.ShowBalloonTip(3500,"upyay timer","Time is up.",ToolTipIcon.Info);}
        if(now-lastSample>=1000) { ReadStats(); if(!fullscreen)modules.Refresh();nativeTaskbar.Tick();SyncNativePreference();TickUpdates(now);refreshRate=DisplayCadence.RefreshRate(Screen.PrimaryScreen); lastSample=now; if(Visible) { LayoutFrame(); Invalidate(); } }
        if(now-lastFullscreenCheck>=150) {
            bool previous=fullscreen;fullscreen=fullscreenHide && IsFullscreen(); if(fullscreen!=previous){modules.SetFullscreen(fullscreen);nativeTaskbar.SetFullscreen(fullscreen);}
            IntPtr fg=GetForegroundWindow();
            if(WindowOrder.External(fg)){
                bool changed=fg!=lastExternalForeground;lastExternalForeground=fg;
                if(!fullscreen){if(WindowOrder.Raise(this,fg))SyncGlass();modules.EnsureOrder(fg);}
                if(changed){modules.ForegroundChanged();if(Visible)Invalidate();}
            }
            lastFullscreenCheck=now;
        }
        Rectangle screen = Screen.PrimaryScreen.Bounds;
        Point p = System.Windows.Forms.Cursor.Position;
        int half = (int)(CompositeWidth*scale/2);
        int center = IslandCenter(screen);
        bool overX = Math.Abs(p.X-center)<=half+8;
        bool atEdge = overX && p.Y>=screen.Top && p.Y<=screen.Top+Math.Max(3,(int)(4*scale));
        bool overIsland = Visible&&reveal>0.05&&Bounds.Contains(p);
        if(atEdge || overIsland || modules.PointerOver(p) || popup!=null || OpeningPanel || modules.Dragging) hoverUntil=now+700;
        bool show = !manuallyHidden && !fullscreen && (!edgeHide || now<hoverUntil);
        if((popup!=null || OpeningPanel || modules.Dragging) && !manuallyHidden) show=true;
        double oldR=reveal, oldG=growth;
        reveal=slide.Step(show?1:0,now,show?440:530);
        growth=stretch.Step(expanded?1:0,now,420);
        bool moving=reveal!=oldR || growth!=oldG;
        bool glowMoving=false;
        if(!expanded || !show) SetHovered(-1);
        for(int i=0;i<buttonGlow.Length;i++) {
            double goal=i==hoveredAction?1:0;
            double old=buttonGlow[i];
            buttonGlow[i]=goal+(old-goal)*Math.Exp(-dt/65.0);
            if(Math.Abs(goal-buttonGlow[i])<0.01) buttonGlow[i]=goal;
            if(old!=buttonGlow[i]) glowMoving=true;
        }
        if(moving) LayoutFrame();
        if(reveal!=oldR){modules.SetPanelReveal(IslandReveal.Alpha(reveal));if(glass==null||!glass.Active)Opacity=appearance.Opacity/100.0*IslandReveal.Alpha(reveal)/255.0;}
        if(reveal>0 && !Visible) Show();
        if(reveal==0 && Visible) Hide();
        if((moving || glowMoving) && Visible) Invalidate();
        // Keep the fast timer running on the very first tick of a tween,
        // even if both values still equal their starting values.
        bool targetPending=reveal!=(show?1:0) || growth!=(expanded?1:0);
        if(targetPending || glowMoving) {
            timer.Stop(); frames.Start(refreshRate);
        } else {
            frames.Stop(); if(!timer.Enabled) timer.Start();
        }
    }
    private void LayoutFrame()
    {
        Rectangle screen = Screen.PrimaryScreen.Bounds;
        int w=(int)Math.Round(CompositeWidth*scale);
        int h=(int)Math.Round(LogicalHeight*scale);
        Rectangle full=new Rectangle(CompositeLeft(screen,CompositeWidth,CoreOffset),screen.Top+(int)Math.Round(8*scale),w,h);
        Rectangle next=IslandReveal.Frame(full,screen.Top,reveal);
        bool resized=Size!=next.Size;
        if(Bounds!=next) Bounds=next;
        if(resized || (glass!=null&&glass.Active?Region!=null:Region==null))UpdateShape();
    }
    private void UpdateShape(){
        if(scale<=0||Width<3||Height<3)return;
        Region previous=Region;
        // A layered window already uses pixel alpha for visual shape and mouse hit testing.
        // SetWindowRgn is a binary mask and discards the smooth edge pixels.
        if(glass!=null&&glass.Active){if(previous!=null){Region=null;previous.Dispose();}return;}
        using(var path=FusionShape(CompositeWidth,LogicalHeight,CoreOffset,PanelRadius))
        using(var matrix=new Matrix()){
            matrix.Scale(VisualScaleX,VisualScaleY);path.Transform(matrix);Region=new Region(path);
        }
        if(previous!=null)previous.Dispose();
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
                Math.Max(0,Math.Min(100,(int)Math.Round(p.BatteryLifePercent*100)));
            plugged = p.PowerLineStatus == PowerLineStatus.Online;
        } catch { battery = -1; }
    }
    private bool IsFullscreen()
    {
        IntPtr foreground=GetForegroundWindow();
        if(foreground==IntPtr.Zero || foreground==Handle || foreground==GetShellWindow() ||
            (popup!=null && foreground==popup.Handle) || IsZoomed(foreground)) return false;
        var className=new StringBuilder(128);
        GetClassName(foreground,className,className.Capacity);
        if(className.ToString()=="WorkerW" || className.ToString()=="Progman" || className.ToString()=="Shell_TrayWnd") return false;
        Rect r; Rectangle b=Screen.PrimaryScreen.Bounds;
        return GetWindowRect(foreground,out r) && r.Left<=b.Left+2 && r.Top<=b.Top+2 &&
            r.Right>=b.Right-2 && r.Bottom>=b.Bottom-2;
    }
    // A single outline; attached pills become part of the top row instead of being overlaid.
    internal static GraphicsPath FusionShape(float w,float h,float left,float radius){
        float right=left+LogicalWidth,wingRight=w-right,top=MiniHeight;
        if(w<=LogicalWidth || h<=top+2)return Round(new RectangleF(0,0,w,h),radius);
        float r=Math.Min(radius,top/2),bottom=Math.Min(r,Math.Max(1,(h-top)/2));
        float ls=left>0?Math.Min(14,Math.Min(left-r-1,(h-top)/2)):0;
        float rs=wingRight>0?Math.Min(14,Math.Min(wingRight-r-1,(h-top)/2)):0;
        ls=Math.Max(0,ls);rs=Math.Max(0,rs);
        var p=new GraphicsPath();
        p.StartFigure();p.AddArc(0,0,2*r,2*r,180,90);
        p.AddLine(r,0,w-r,0);p.AddArc(w-2*r,0,2*r,2*r,270,90);
        if(wingRight>0){
            p.AddLine(w,r,w,top-r);p.AddArc(w-2*r,top-2*r,2*r,2*r,0,90);
            p.AddLine(w-r,top,right+rs,top);
            p.AddBezier(right+rs,top,right+rs*.35f,top,right,top+rs*.35f,right,top+rs);
            p.AddLine(right,top+rs,right,h-bottom);
        }else p.AddLine(right,r,right,h-bottom);
        p.AddArc(right-2*bottom,h-2*bottom,2*bottom,2*bottom,0,90);
        p.AddLine(right-bottom,h,left+bottom,h);
        p.AddArc(left,h-2*bottom,2*bottom,2*bottom,90,90);
        if(left>0){
            p.AddLine(left,h-bottom,left,top+ls);
            p.AddBezier(left,top+ls,left,top+ls*.35f,left-ls*.35f,top,left-ls,top);
            p.AddLine(left-ls,top,r,top);
            p.AddArc(0,top-2*r,2*r,2*r,90,90);
            p.AddLine(0,top-r,0,r);
        }else p.AddLine(0,h-bottom,0,r);
        p.CloseFigure();return p;
    }
    internal static GraphicsPath Round(RectangleF r,float radius)
    {
        float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        var p=new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure(); return p;
    }
    private void TextAt(Graphics g,string s,Font f,Color c,float x,float y) {
        using(var b=new SolidBrush(c)) g.DrawString(s,f,b,x,y);
    }
    private void FillRound(Graphics g,RectangleF r,float radius,Color c) {
        using(var p=Round(r,radius)) using(var b=new SolidBrush(c)) g.FillPath(b,p);
    }
    private void Divider(Graphics g,int x) {
        using(var p=new Pen(Color.FromArgb(65,255,255,255))) g.DrawLine(p,x,17,x,37);
    }
    private void Meter(Graphics g,string label,string value,double fraction,int x,int y) {
        TextAt(g,label,tiny,Muted,x,y); TextAt(g,value,main,White,x,y+17);
        FillRound(g,new RectangleF(x,y+43,135,5),2.5f,Color.FromArgb(49,49,49));
        float fill=(float)(135*Math.Max(0,Math.Min(1,fraction)));
        if(fill>=5) FillRound(g,new RectangleF(x,y+43,fill,5),2.5f,Accent);
    }
    private void DrawAction(Graphics g,int index)
    {
        RectangleF r=ActionRect(index);
        FillRound(g,r,r.Height/2,Color.FromArgb(32+(int)(buttonGlow[index]*48),255,255,255));
        SystemGlyph.Media(g,index,r.X+r.Width/2,r.Y+r.Height/2,21,White);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(glass!=null&&glass.Active){RenderGlass();return;}
        base.OnPaint(e);PaintIsland(e.Graphics,false,false);
    }
    private void PaintIsland(Graphics g,bool layered,bool native){
        g.ScaleTransform(VisualScaleX,VisualScaleY);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        float h=LogicalHeight;
        using(var p=FusionShape(CompositeWidth,h,CoreOffset,PanelRadius)){
            if(layered&&!appearance.NativeAcrylic)GlassSurface.Paint(g,p,new RectangleF(0,0,CompositeWidth,h),appearance.Background,appearance.Border,appearance.Opacity,native);
            else{
                if(layered&&native){using(var hit=new SolidBrush(Color.FromArgb(2,appearance.Background)))g.FillPath(hit,p);}
                else {int alpha=layered?Math.Min(224,appearance.Opacity*255/100):255;using(var b=new LinearGradientBrush(new RectangleF(0,0,CompositeWidth,h),Color.FromArgb(alpha,appearance.Background),Color.FromArgb(alpha,ControlPaint.Dark(appearance.Background,0.2f)),35f))g.FillPath(b,p);}
                using(var pen=new Pen(layered?GlassEffect.Rim(appearance.Border):appearance.Border,1))g.DrawPath(pen,p);
            }
        }
        modules.DrawAttached(g);
        g.TranslateTransform(CoreOffset,0);
        SystemGlyph.Draw(g,SystemGlyph.Moon,26,27,22,22,White);
        Divider(g,49);
        if(modules.Attached(DockKind.Clock)){TextAt(g,"Apps",main,White,61,10);TextAt(g,"Launcher",small,Muted,61,30);}else{TextAt(g,DateTime.Now.ToString("HH:mm"),main,White,61,10);TextAt(g,DateTime.Now.ToString("dd MMM",CultureInfo.InvariantCulture),small,Muted,61,30);}
        Divider(g,134);
        TextAt(g,"RAM",tiny,Muted,144,21);
        TextAt(g,ramUsed.ToString("0.0",CultureInfo.InvariantCulture)+" GB",main,White,171,16);
        Divider(g,232);
        if(!modules.Attached(DockKind.Power)){SystemGlyph.Draw(g,SystemGlyph.Battery(battery,plugged),254,27,21,15,White);TextAt(g,battery<0?"—":battery+"%",main,White,267,16);}else TextAt(g,"Power",main,White,243,16);
        SystemGlyph.Draw(g,growth>.5?SystemGlyph.ChevronUp:SystemGlyph.ChevronDown,328,27,12,10,White);
        if(growth>0.02) {
            using(var clip=Round(new RectangleF(0,0,LogicalWidth,h),PanelRadius)) g.SetClip(clip,CombineMode.Intersect);
            using(var p=new Pen(Color.FromArgb(49,49,49))) g.DrawLine(p,18,54,330,54);
            Meter(g,"RAM",ramUsed.ToString("0.0",CultureInfo.InvariantCulture)+" / "+ramTotal.ToString("0.0",CultureInfo.InvariantCulture)+" GB",ramTotal>0?ramUsed/ramTotal:0,21,70);
            Meter(g,"CPU",Math.Round(cpu).ToString()+"%",cpu/100,190,70);
            using(var p=new Pen(Color.FromArgb(49,49,49))) g.DrawLine(p,18,132,330,132);
            for(int i=0;i<MediaKeys.Length;i++) DrawAction(g,i);
            string[] tools={"Task mgr","Terminal","PS admin"};for(int n=0;n<3;n++){var rect=new RectangleF(20+n*104,205,100,36);FillRound(g,rect,18,Color.FromArgb(35,255,255,255));float tw=g.MeasureString(tools[n],small).Width;TextAt(g,tools[n],small,White,rect.X+(rect.Width-tw)/2,rect.Y+11);}
            if(growth>0.95 && hoveredAction>=0){string name=ActionNames[hoveredAction];float width=g.MeasureString(name,tiny).Width;TextAt(g,name,tiny,Muted,(LogicalWidth-width)/2,187);}
        }
    }
    protected override void Dispose(bool disposing) {
        if(disposing && !shuttingDown) {
            shuttingDown=true;
            timer.Stop(); timer.Dispose(); if(frames!=null) frames.Dispose();
            if(glass!=null){glass.Dispose();glass=null;}
            if(popup!=null) { popup.Close(); popup=null; }
            if(quickPanel!=null){quickPanel.Close();quickPanel=null;}
            if(updatePanel!=null){updatePanel.Close();updatePanel=null;}
            if(settingsOpen)settingsCenter.Close();
            nativeTaskbar.Dispose();
            if(modules!=null)modules.Dispose();
            if(workspace!=null && !workspace.IsDisposed) workspace.Close();
            if(translator!=null&&!translator.IsDisposed)translator.Close();
            if(typer!=null&&!typer.IsDisposed)typer.Close();
            if(liveSelect!=null){liveSelect.Dispose();liveSelect=null;}
            tray.Visible=false; tray.Dispose();
            main.Dispose(); small.Dispose(); tiny.Dispose();
            if(ownedIcon!=null) ownedIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
// Context menus use the same anchored flyout treatment as the dock modules.
internal sealed class IslandMenu : QuickPanel {
    int count;
    internal IslandMenu(float scale,System.Drawing.Icon icon):base("Quick actions",new Size(292,140),Cursor.Position){if(icon!=null)Icon=icon;}
    public void Add(string label,bool selected,Action action){
        var b=Pill(label,10,57+count*35,272,32,delegate{Close();action();},selected);
        b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(8,0,8,0);count++;
    }
    public void OpenAt(Point point){OpenAt(point,AppearanceSettings.Load());}
    internal void OpenAt(Point point,AppearanceSettings theme){
        ClientSize=new Size(292,66+count*35);Attach(new Rectangle(point.X,point.Y,1,1),theme);Show();Activate();
    }
}
