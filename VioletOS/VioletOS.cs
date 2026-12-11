using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace VioletOS {
    static class Program {
        internal static int SelfTest() {
            Rectangle bounds=new Rectangle(10,20,1000,620);
            for(int count=1;count<=4;count++){
                Rectangle[] tiles=Native.TileRects(bounds,count);
                if(tiles.Length!=count) return 1;
                for(int i=0;i<tiles.Length;i++){
                    if(!bounds.Contains(tiles[i])||tiles[i].Width<=0||tiles[i].Height<=0) return 2;
                    for(int j=0;j<i;j++) if(tiles[i].IntersectsWith(tiles[j])) return 3;
                }
            }
            foreach(int rate in new[]{60,120,144,165,240}) {
                double period=DisplayCadence.PeriodMilliseconds(rate);
                if(Math.Abs(period*rate-1000)>0.001) return 4;
            }
            using(var left=Island.FusionShape(408,205,60,23))
            using(var right=Island.FusionShape(408,205,0,23))
            using(var both=Island.FusionShape(468,205,60,23)){
                if(!left.IsVisible(30,27)||left.IsVisible(30,110)||!left.IsVisible(234,160))return 5;
                if(!right.IsVisible(378,27)||right.IsVisible(378,110)||!right.IsVisible(174,160))return 6;
                if(!both.IsVisible(30,27)||!both.IsVisible(438,27)||both.IsVisible(30,110)||both.IsVisible(438,110)||!both.IsVisible(234,160))return 7;
            }
            Rectangle work=new Rectangle(0,0,1920,1040),topIsland=new Rectangle(786,8,348,54),edge;
            var obstacles=new List<Rectangle>{topIsland,new Rectangle(120,978,100,54)};
            if(!DockEdgeLayout.TryPlace(work,128,54,850,true,8,obstacles,out edge)||edge.Y!=8||edge.IntersectsWith(topIsland))return 8;
            if(!DockEdgeLayout.TryPlace(work,128,54,140,false,8,obstacles,out edge)||edge.Y!=978||edge.IntersectsWith(obstacles[1]))return 9;
            if(!DockEdgeLayout.PreferTop(work,100)||DockEdgeLayout.PreferTop(work,900))return 10;
            var narrow=new Rectangle(0,0,200,100);if(DockEdgeLayout.TryPlace(narrow,220,54,0,true,8,new List<Rectangle>(),out edge))return 11;
            var offset=new Rectangle(-1920,150,1920,1000);
            if(!DockEdgeLayout.TryPlace(offset,90,54,-1850,true,8,new List<Rectangle>(),out edge)||edge.Top!=158||!offset.Contains(edge))return 12;
            Rectangle a=new Rectangle(50,400,120,54),b=new Rectangle(50,978,120,54);
            if(DockMotion.Duration(a,b)<=DockMotion.Duration(a,new Rectangle(50,410,120,54)))return 13;
            if(DockMotion.Interpolate(a,b,0)!=a||DockMotion.Interpolate(a,b,1)!=b)return 14;
            var middle=DockMotion.Interpolate(a,b,0.5);if(middle.Y<=a.Y||middle.Y>=b.Y||middle.Width!=a.Width)return 15;
            Rectangle header,extension;
            GlassGeometry.Split(new Rectangle(100,10,1000,205),326,348,54,10,out header,out extension);
            if(header.Height!=54||header.Width!=1000||extension.Width!=348||extension.Left!=426||extension.Bottom!=215||extension.Top!=54)return 16;
            GlassGeometry.Split(new Rectangle(100,10,1000,54),326,348,54,10,out header,out extension);
            if(!extension.IsEmpty||header.Height!=54)return 17;
            GlassGeometry.Split(new Rectangle(100,10,348,205),0,348,54,10,out header,out extension);
            if(!extension.IsEmpty||header.Height!=205)return 18;
            using(var pill=Island.FusionShape(1000,54,326,27)){
                if(pill.IsVisible(1,1)||pill.IsVisible(999,1)||!pill.IsVisible(1,27)||!pill.IsVisible(999,27)||!pill.IsVisible(500,1))return 19;
            }
            if(DockAppLayout.Width(2)>=DockAppLayout.Width(6)||DockAppLayout.Slots(8)!=7)return 20;
            foreach(int count in new[]{1,2,6,9})foreach(float factor in new[]{0.8f,1f,1.25f}){
                float w=DockAppLayout.Width(count)*factor;
                for(int slot=0;slot<DockAppLayout.Slots(count);slot++)if(DockAppLayout.Hit(DockAppLayout.Center(slot,count,w),count,w)!=slot)return 21;
                if(DockAppLayout.Hit(0,count,w)!=-1||DockAppLayout.Hit(w-1,count,w)!=-1)return 22;
            }
            GlassGeometry.Split(new Rectangle(100,10,1000,205),326,348,54,0,out header,out extension);
            if(header.Bottom!=extension.Top||header.IntersectsWith(extension))return 23;
            if(SystemGlyph.Battery(0,false)!=0xe850||SystemGlyph.Battery(100,false)!=0xe83f||SystemGlyph.Battery(90,true)!=0xe83e||SystemGlyph.Battery(100,true)!=0xea93||SystemGlyph.Battery(-1,false)!=0xe996)return 24;
            foreach(int code in new[]{SystemGlyph.Apps,SystemGlyph.Moon,SystemGlyph.VolumeDown,SystemGlyph.Mute,SystemGlyph.VolumeUp,SystemGlyph.Wifi,SystemGlyph.Previous,SystemGlyph.Next,SystemGlyph.Battery(80,true)})if(!SystemGlyph.HasInk(code))return 28;
            using(var image=new Bitmap(160,54,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(image))
            using(var pill=Island.Round(new RectangleF(0,0,160,54),27)){
                g.Clear(Color.Transparent);GlassSurface.Paint(g,pill,new RectangleF(0,0,160,54),Color.FromArgb(19,19,19),Color.Gray,100,true);
                if(image.GetPixel(0,0).A!=0||image.GetPixel(80,27).A<80)return 25;
                bool soft=false;
                for(int y=0;y<18;y++)for(int x=0;x<18;x++){int alpha=image.GetPixel(x,y).A;if(alpha>0&&alpha<65)soft=true;}
                if(!soft)return 26;
                if(image.GetPixel(80,1).A<=image.GetPixel(80,27).A)return 27;
            }
            var islandTheme=new AppearanceSettings{Background=Color.FromArgb(19,19,19),Opacity=100};
            var profile=new DockProfile(islandTheme){Alignment=2,Top=true,IconPercent=115,ShowIndicators=false};
            profile.Theme.Background=Color.FromArgb(35,22,54);profile.Theme.Opacity=75;profile.Theme.Glass=false;
            if(islandTheme.Opacity!=100||islandTheme.Background==profile.Theme.Background)return 29;
            var restored=new DockProfile(islandTheme);
            if(!restored.Read(profile.Serialize().Split(','))||restored.Serialize()!=profile.Serialize()||restored.Theme.Glass)return 30;
            if(restored.Read(new[]{"dock","bad"})||restored.Serialize()!=profile.Serialize())return 31;
            var monitor=new Rectangle(-1920,0,1920,1080);
            if(DockEdgeLayout.RowStart(monitor,600,8,0)!=-1912||DockEdgeLayout.RowStart(monitor,600,8,1)!=-1260||DockEdgeLayout.RowStart(monitor,600,8,2)!=-608)return 32;
            if(TranslationService.ParseOnline("{\"responseStatus\":200,\"responseData\":{\"translatedText\":\"A &amp; B\"}}")!="A & B")return 33;
            if(TranslationService.Detect("Привет, как дела?")!="ru"||TranslationService.Detect("Дякую, це добре")!="uk"||TranslationService.Detect("Dzień dobry, jak się masz?")!="pl"||TranslationService.Detect("Hello, how are you?")!="en")return 34;
            string longText=new string('Я',450)+" 😀 "+new string('a',1000);
            var chunks=TranslationService.Chunks(longText);
            if(String.Join("",chunks)!=longText)return 35;
            foreach(string chunk in chunks)if(System.Text.Encoding.UTF8.GetByteCount(chunk)>500)return 36;
            var above=SelectionPopup.Position(new Rectangle(200,350,240,70),new Size(430,160),new Rectangle(0,0,1920,1080));
            if(above.Left!=200||above.Bottom!=341)return 37;
            var below=SelectionPopup.Position(new Rectangle(1800,20,110,40),new Size(430,160),new Rectangle(0,0,1920,1080));
            if(below.Right!=1920||below.Top!=69)return 38;
            if(new DockItem(DockKind.Translator).Width!=60)return 39;
            var span=new Rectangle(200,100,150,25);
            if(!ForegroundSelection.GestureMatches(span,new Point(220,113),new Point(355,115),true))return 40;
            if(ForegroundSelection.GestureMatches(new Rectangle(0,0,1800,900),new Point(220,113),new Point(355,115),true))return 41;
            if(ForegroundSelection.GestureMatches(span,new Point(900,600),new Point(940,620),false))return 42;
            var partial=new SelectedText{Text="bold",Bounds=span};var full=new SelectedText{Text="complete bold selection",Bounds=span};
            if(ForegroundSelection.Better(partial,full)!=full)return 43;
            if(TranslationService.NormalizeStyledText("𝐇𝐞𝐥𝐥𝐨 𝑤𝑜𝑟𝑙𝑑")!="Hello world")return 44;
            if(!TyperDestination.SameId(new[]{1,2,3},new[]{1,2,3})||TyperDestination.SameId(new[]{1,2,3},new[]{1,2,4})||TyperDestination.SameId(null,new[]{1}))return 45;
            if(!LiveTyperWindow.Current(3,3,"translated")||LiveTyperWindow.Current(4,3,"old")||LiveTyperWindow.Current(3,3," "))return 46;
            if(ForegroundSelection.Limit!=8000)return 47;
            if(ForegroundSelection.GestureMatches(new Rectangle(200,100,150,125),new Point(220,113),new Point(355,115),false))return 48;
            var contaminated=new SelectedText{Text="reaction controls and unrelated text",Bounds=span,Fit=110,TooLong=true};
            if(ForegroundSelection.Better(contaminated,full)!=full)return 49;
            var word=LocalSpelling.At("Привет мир!",8);
            if(word.Read("Привет мир!")!="мир"||word.Replace("Привет мир!","world")!="Привет world!")return 50;
            var culture=new System.Globalization.CultureInfo("pl-PL");
            if(LocalSpelling.ResolveTag("system","",culture)!="pl-PL"||LocalSpelling.ResolveTag("ru","",culture)!="ru-RU")return 51;
            if(PillSlider.Map(8,116,0,100)!=0||PillSlider.Map(108,116,0,100)!=100||PillSlider.Map(58,116,0,100)!=50)return 52;
            if(PillSlider.Map(-10,116,55,100)!=55||PillSlider.Map(200,116,55,100)!=100)return 53;
            var countdown=new ClockState{Deadline=DateTime.UtcNow.AddSeconds(-1)};if(!countdown.Expired()||countdown.Deadline.HasValue)return 54;
            var belowDock=QuickPanel.Place(new Rectangle(960,8,72,54),new Size(400,430),new Rectangle(0,0,1920,1080));if(belowDock.Top!=65||belowDock.Left!=796)return 55;
            var aboveDock=QuickPanel.Place(new Rectangle(1880,1010,40,54),new Size(360,157),new Rectangle(0,0,1920,1080));if(aboveDock.Bottom!=1007||aboveDock.Right!=1920)return 56;
            if(UiMotion.Out(0)!=0||UiMotion.Out(1)!=1||UiMotion.In(0)!=0||UiMotion.In(1)!=1)return 57;
            if(UiMotion.Out(.5)<=.5||UiMotion.In(.5)>=.5||UiMotion.Mix(10,20,.5)!=15)return 58;
            var mixedColor=UiMotion.Mix(Color.Black,Color.White,.5);if(mixedColor.R!=128||mixedColor.G!=128||mixedColor.B!=128)return 59;
            if(Environment.UserInteractive){
                using(var window=new PillWindow("Animation smoke test",new Size(260,120))){
                    window.ShowInTaskbar=false;window.StartPosition=FormStartPosition.Manual;window.Location=new Point(80,80);
                    window.Pill("Test",20,20,110,35,delegate{});window.Show();
                    if(window.Opacity>.05)return 83;
                    int frames=0;bool finished=false;var key=new object();
                    UiMotion.Begin(window,key,160,t=>{frames++;},delegate{finished=true;});
                    var wait=Stopwatch.StartNew();
                    while((!finished||window.Opacity<.96)&&wait.ElapsedMilliseconds<2500){Application.DoEvents();System.Threading.Thread.Sleep(10);}
                    UiMotion.Cancel(key);
                    if(!finished||frames<2||window.Opacity<.96)return 60;
                    bool fullRepaint=false;window.Paint+=delegate(object sender,PaintEventArgs paint){if(paint.ClipRectangle.Contains(new Point(130,100)))fullRepaint=true;};
                    window.PresentResize(new Size(260,240));Application.DoEvents();
                    if(!fullRepaint||window.ClientSize.Height!=240)return 82;
                    window.PresentResize(new Size(260,120));Application.DoEvents();
                    window.Dismiss();wait.Restart();
                    while(!window.IsDisposed&&wait.ElapsedMilliseconds<2500){Application.DoEvents();System.Threading.Thread.Sleep(10);}
                    if(!window.IsDisposed)return 61;
                }
            }
            var bar=new Rectangle(0,1000,1920,48);
            var nativeControls=new List<Rectangle>{new Rectangle(500,1007,42,34),new Rectangle(550,1007,42,34),new Rectangle(600,1007,42,34),new Rectangle(1700,1007,42,34),new Rectangle(1750,1007,42,34),new Rectangle(1800,1007,90,34)};
            List<Rectangle> nativeRegions;
            if(!NativeTaskbarLayout.TryLayout(bar,nativeControls,out nativeRegions)||nativeRegions.Count!=2||nativeRegions[0].IntersectsWith(nativeRegions[1]))return 62;
            foreach(var nativeControl in nativeControls){var local=new Rectangle(nativeControl.X-bar.X,nativeControl.Y-bar.Y,nativeControl.Width,nativeControl.Height);if(!nativeRegions.Exists(r=>r.Contains(local)))return 63;}
            if(NativeTaskbarLayout.TryLayout(bar,new List<Rectangle>{new Rectangle(5,1000,1910,48)},out nativeRegions))return 64;
            if(!NativeTaskbarLayout.IsFullRegion(new Rectangle(0,0,1920,48),new Size(1920,48)))return 65;
            if(!NativeTaskbarLayout.IsFullRegion(new Rectangle(0,1,1920,47),new Size(1920,48)))return 66;
            if(NativeTaskbarLayout.IsFullRegion(new Rectangle(400,0,1000,48),new Size(1920,48)))return 67;
            if(NativeTaskbarLayout.IsFullRegion(new Rectangle(0,0,1920,20),new Size(1920,48)))return 68;
            string sha=new string('a',40);
            string feed="{\"workflow_runs\":[{\"id\":12,\"run_number\":20,\"head_branch\":\"main\",\"event\":\"push\",\"status\":\"completed\",\"conclusion\":\"success\",\"head_repository\":{\"full_name\":\"0wertyx/upyay\"},\"head_sha\":\""+sha+"\"},{\"id\":13,\"run_number\":21,\"head_branch\":\"main\",\"event\":\"pull_request\",\"status\":\"completed\",\"conclusion\":\"success\",\"head_repository\":{\"full_name\":\"0wertyx/upyay\"},\"head_sha\":\""+sha+"\"}]}";
            var offer=UpdateFeed.SelectRun(feed,19);
            if(offer==null||offer.RunId!=12||offer.RunNumber!=20||UpdateFeed.SelectRun(feed,20)!=null)return 69;
            if(UpdateFeed.ArtifactId("{\"artifacts\":[{\"id\":1,\"name\":\"upyay-windows-x64\",\"size_in_bytes\":12,\"expired\":true},{\"id\":2,\"name\":\"upyay-windows-x64\",\"size_in_bytes\":12,\"expired\":false}]}")!=2)return 70;
            if(UpdateFeed.SelectRun("invalid",0)!=null||UpdateFeed.ArtifactId("{}")!=0)return 71;
            var fullIsland=new Rectangle(460,8,1000,54);
            var hiddenIsland=IslandReveal.Frame(fullIsland,0,0);
            var halfIsland=IslandReveal.Frame(fullIsland,0,.5);
            if(IslandReveal.Frame(fullIsland,0,1)!=fullIsland||hiddenIsland.Bottom>=0)return 72;
            if(halfIsland.Width>=fullIsland.Width||halfIsland.Height>=fullIsland.Height||halfIsland.Width<=hiddenIsland.Width||Math.Abs((halfIsland.Left+halfIsland.Width/2)-(fullIsland.Left+fullIsland.Width/2))>1)return 73;
            if(IslandReveal.Frame(new Rectangle(-1200,108,700,252),100,0).Bottom>=100)return 74;
            if(IslandReveal.Alpha(0)!=0||IslandReveal.Alpha(1)!=255||IslandReveal.Alpha(.5)<=IslandReveal.Alpha(.25)||IslandReveal.Alpha(.5)>=IslandReveal.Alpha(.75))return 75;
            var rimSurface=NativeTaskbarLayout.RimSurface(new Rectangle(0,1032,1920,48));
            var rimOutline=NativeTaskbarLayout.RimOutline(new Rectangle(420,0,1000,48));
            if(rimSurface!=new Rectangle(-4,1028,1928,56)||rimOutline!=new RectangleF(424.5f,4.5f,999f,47f))return 76;
            if(!UpdateFeed.DescribeFailure(new System.Net.Http.HttpRequestException("request",new System.Net.WebException("private details",System.Net.WebExceptionStatus.TrustFailure))).Contains("certificate"))return 77;
            if(!UpdateFeed.DescribeFailure(new System.Net.WebException("private details",System.Net.WebExceptionStatus.NameResolutionFailure)).Contains("DNS"))return 78;
            if(!UpdateFeed.DescribeFailure(new System.Threading.Tasks.TaskCanceledException()).Contains("timed out"))return 79;
            if(!UpdateFeed.DescribeFailure(new System.Net.Http.HttpRequestException("GitHub HTTP 403 (access denied or rate limited).")).Contains("403"))return 80;
            if(GlassLayer.UsesSeparateBackdrop(false,true)||GlassLayer.UsesSeparateBackdrop(false,false)||GlassLayer.UsesSeparateBackdrop(true,false)||!GlassLayer.UsesSeparateBackdrop(true,true))return 84;
            if(!WallpaperPreview.IsLocalSource(@"C:\videos\sample.mp4")||!WallpaperPreview.IsLocalSource(@"D:\pictures\loop.gif")||WallpaperPreview.IsLocalSource("https://example.com/a.mp4")||WallpaperPreview.IsLocalSource(@"\\server\share\a.gif")||WallpaperPreview.IsLocalSource(@"C:\test.exe"))return 85;
            if(WallpaperPreview.DimAlpha(0)!=0||WallpaperPreview.DimAlpha(100)!=255||WallpaperPreview.DimAlpha(50)<127)return 86;
            string scratch=Path.Combine(Path.GetTempPath(),"upyay-test-"+Guid.NewGuid().ToString("N"));
            try{string sample=Path.Combine(scratch,"profile.txt");if(!ProfileStorage.WriteLines(sample,new[]{"first"})||!ProfileStorage.WriteLines(sample,new[]{"second"})||File.ReadAllText(sample).Trim()!="second")return 81;}finally{if(Directory.Exists(scratch))Directory.Delete(scratch,true);}
            return 0;
        }
        [STAThread] static int Main(string[] args) {
            if (args.Length > 0 && args[0] == "--self-test") return SelfTest();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var mutex = new System.Threading.Mutex(false, @"Local\VioletOSPreview")) {
                if (!mutex.WaitOne(0)) return 0;
                try { Application.Run(new Desktop()); } finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
    }

    static class Native {
        [StructLayout(LayoutKind.Sequential)] struct Memory {
            public uint Length, Load;
            public ulong Total, Available, PageTotal, PageAvailable, VirtualTotal, VirtualAvailable, VirtualExtended;
        }
        [StructLayout(LayoutKind.Sequential)] struct FileTime {
            public uint Low, High;
            public ulong Value { get { return ((ulong)High << 32) | Low; } }
        }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FileTime idle,out FileTime kernel,out FileTime user);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr window,int cmd);
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
        static ulong lastIdle,lastTotal;
        internal static string Ram() {
            var m = new Memory(); m.Length = (uint)Marshal.SizeOf(typeof(Memory));
            if (!GlobalMemoryStatusEx(ref m)) return "—";
            return String.Format("{0:0.0} / {1:0.0} GB",(m.Total-m.Available)/1073741824.0,m.Total/1073741824.0);
        }
        internal static string Cpu() {
            FileTime i,k,u;
            if (!GetSystemTimes(out i,out k,out u)) return "—";
            ulong total=k.Value+u.Value, idle=i.Value;
            string result="—";
            if(lastTotal!=0 && total>lastTotal && idle>=lastIdle) result=String.Format("{0:0}%",Math.Max(0,Math.Min(100,100.0*(1-(idle-lastIdle)/(double)(total-lastTotal)))));
            lastIdle=idle;lastTotal=total;return result;
        }
        internal static Rectangle[] TileRects(Rectangle a,int n) {
            if(n<1 || n>4) return new Rectangle[0];
            int cols=n==1 ? 1 : 2, rows=n<=2 ? 1 : 2, gap=10;
            var result=new Rectangle[n];
            for(int i=0;i<n;i++) {
                int col=i%cols,row=i/cols;
                int x=a.Left+(a.Width-gap)*col/cols+gap;
                int y=a.Top+(a.Height-gap)*row/rows+gap;
                int r=a.Left+(a.Width-gap)*(col+1)/cols;
                int b=a.Top+(a.Height-gap)*(row+1)/rows;
                result[i]=new Rectangle(x,y,Math.Max(1,r-x),Math.Max(1,b-y));
            }
            return result;
        }
    }

    sealed class Shortcut {
        internal string Name, Sub, Target, Glyph;
        internal Shortcut(string name,string sub,string target,string glyph){Name=name;Sub=sub;Target=target;Glyph=glyph;}
    }

    sealed class Desktop : Form {
        static readonly Color Ink=Color.FromArgb(12,12,15), Card=Color.FromArgb(22,22,27), Edge=Color.FromArgb(48,46,58), White=Color.FromArgb(234,232,240), Muted=Color.FromArgb(143,141,156), Accent=Color.FromArgb(179,155,248);
        readonly Timer clock=new Timer();
        readonly FramePump animation;
        readonly Stopwatch animationClock=new Stopwatch();
        double lastAnimation;
        readonly List<Hit> hits=new List<Hit>();
        readonly Shortcut[][] desks = {
            new[]{new Shortcut("Files","Windows Explorer","explorer.exe","F"),new Shortcut("Terminal","Command prompt","cmd.exe",">_"),new Shortcut("Browser","Default browser","https://www.google.com","W"),new Shortcut("Settings","Windows settings","ms-settings:","S")},
            new[]{new Shortcut("Editor","Notepad","notepad.exe","N"),new Shortcut("Terminal","Command prompt","cmd.exe",">_"),new Shortcut("Files","Windows Explorer","explorer.exe","F"),new Shortcut("Calculator","Calculator","calc.exe","C")},
            new[]{new Shortcut("Games","Installed apps","ms-settings:appsfeatures","G"),new Shortcut("Sound","Audio settings","ms-settings:sound","A"),new Shortcut("Display","Display settings","ms-settings:display","D"),new Shortcut("Network","Network settings","ms-settings:network","W")},
            new[]{new Shortcut("Startup","Startup apps","ms-settings:startupapps","S"),new Shortcut("Storage","Storage settings","ms-settings:storagesense","D"),new Shortcut("Apps","Installed apps","ms-settings:appsfeatures","A"),new Shortcut("Taskbar","upyay Control center","ms-settings:taskbar","T")}
        };
        readonly string[] names={"Home","Focus","Play","System"};
        string ram="—",cpu="—",status="Ready", query="";
        int desk=0, page=0;
        bool islandOpen, islandHover;
        float islandAmount;
        Point mouse=new Point(-100,-100);
        TextBox search;
        Rectangle islandBounds;
        readonly Font display=new Font("Segoe UI",32,FontStyle.Bold);
        readonly Font heading=new Font("Segoe UI",15,FontStyle.Bold);
        readonly Font normal=new Font("Segoe UI",11);
        readonly Font small=new Font("Segoe UI",9);
        readonly Font glyph=new Font("Consolas",14,FontStyle.Bold);

        sealed class Hit { internal Rectangle Rect; internal Action Click; internal Hit(Rectangle r,Action a){Rect=r;Click=a;} }
        readonly Action showAppearance;
        internal Desktop(Action showAppearance = null) {
            this.showAppearance=showAppearance;
            Text="upyay · Workspace"; BackColor=Ink; ForeColor=White;
            StartPosition=FormStartPosition.CenterScreen; Size=new Size(1200,780); MinimumSize=new Size(820,620);
            WindowState=FormWindowState.Maximized; FormBorderStyle=FormBorderStyle.Sizable;
            DoubleBuffered=true; KeyPreview=true; AutoScaleMode=AutoScaleMode.Dpi;
            search=new TextBox { BorderStyle=BorderStyle.None, BackColor=Card, ForeColor=White, Font=normal, Visible=false };
            search.TextChanged += delegate { query=search.Text; Invalidate(); };
            Controls.Add(search);
            clock.Interval=1000;clock.Tick+=delegate{if(WindowState!=FormWindowState.Minimized){ram=Native.Ram();cpu=Native.Cpu();Invalidate();}};
            ram=Native.Ram();cpu=Native.Cpu();clock.Start();
            animation=new FramePump(this,delegate {
                if(WindowState==FormWindowState.Minimized){animation.Stop();return;}
                double now=animationClock.Elapsed.TotalMilliseconds;
                double dt=Math.Max(0,Math.Min(100,now-lastAnimation));lastAnimation=now;
                float target=islandOpen||islandHover?1f:0f;
                islandAmount+=(target-islandAmount)*(float)(1-Math.Exp(-dt/86.0));
                if(Math.Abs(target-islandAmount)<0.01){islandAmount=target;animation.Stop();}
                Invalidate(new Rectangle(Math.Max(0,ClientSize.Width/2-210),0,420,102));
            });
            KeyDown+=delegate(object s,KeyEventArgs e){
                if(e.KeyCode==Keys.Escape){if(page!=0) SetPage(0);else if(islandOpen){islandOpen=false;StartAnimation();}else Close();e.Handled=true;}
                if(e.Alt && e.KeyCode==Keys.T){SetPage(3);e.Handled=true;}
                if(e.Alt && e.KeyCode==Keys.S){if(showAppearance!=null)showAppearance();else SetPage(2);e.Handled=true;}
                if(e.Control && e.KeyCode==Keys.K){SetPage(1);search.Focus();e.Handled=true;}
                if(e.Control && (int)e.KeyCode>=(int)Keys.D1 && (int)e.KeyCode<=(int)Keys.D4){desk=(int)e.KeyCode-(int)Keys.D1;SetPage(0);e.Handled=true;}
            };
            Resize+=delegate{PlaceSearch();Invalidate();};
        }
        void StartAnimation(){if(!animation.Running){animationClock.Restart();lastAnimation=0;}animation.Start();}
        protected override void Dispose(bool disposing) {
            if(disposing){clock.Dispose();if(animation!=null)animation.Dispose();display.Dispose();heading.Dispose();normal.Dispose();small.Dispose();glyph.Dispose();}
            base.Dispose(disposing);
        }
        void PlaceSearch(){if(search!=null){search.SetBounds(48,154,Math.Max(100,ClientSize.Width-96),32);}}
        void SetPage(int p){page=p;search.Visible=p==1;if(p!=1)search.Clear();PlaceSearch();Invalidate();}
        static GraphicsPath Rounded(Rectangle r,int radius){
            int d=Math.Max(2,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
            var p=new GraphicsPath();p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
        }
        void Fill(Graphics g,Rectangle r,Color c,int radius){if(r.Width<=0||r.Height<=0)return;using(var p=Rounded(r,radius))using(var b=new SolidBrush(c))g.FillPath(b,p);}
        void Outline(Graphics g,Rectangle r,Color c,int radius){if(r.Width<=0||r.Height<=0)return;using(var p=Rounded(r,radius))using(var b=new Pen(c))g.DrawPath(b,p);}
        void Txt(Graphics g,string s,Font f,Color c,Rectangle r,ContentAlignment align=ContentAlignment.MiddleLeft){
            TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
            flags|=align==ContentAlignment.MiddleCenter?TextFormatFlags.HorizontalCenter:align==ContentAlignment.MiddleRight?TextFormatFlags.Right:TextFormatFlags.Left;
            TextRenderer.DrawText(g,s,f,r,c,flags);
        }
        void Button(Graphics g,Rectangle r,string title,Action a,bool active=false){
            bool hover=r.Contains(mouse);
            Fill(g,r,active?Color.FromArgb(49,40,68):hover?Color.FromArgb(38,36,45):Card,r.Height/2);
            Outline(g,r,active?Accent:Edge,r.Height/2);Txt(g,title,small,active?Accent:White,r,ContentAlignment.MiddleCenter);hits.Add(new Hit(r,a));
        }
        void CardShortcut(Graphics g,Rectangle r,Shortcut item){
            Fill(g,r,r.Contains(mouse)?Color.FromArgb(34,31,42):Card,17);Outline(g,r,Edge,17);
            bool compact=r.Height<110;
            Rectangle icon=new Rectangle(r.X+14,r.Y+(compact?(r.Height-36)/2:15),compact?36:40,compact?36:40);Fill(g,icon,Color.FromArgb(41,34,56),12);
            Txt(g,item.Glyph,glyph,Accent,icon,ContentAlignment.MiddleCenter);
            Txt(g,item.Name,compact?normal:heading,White,compact?new Rectangle(r.X+58,r.Y+10,r.Width-66,26):new Rectangle(r.X+14,r.Y+62,r.Width-28,29));
            Txt(g,item.Sub,small,Muted,compact?new Rectangle(r.X+58,r.Y+36,r.Width-66,22):new Rectangle(r.X+14,r.Y+91,r.Width-28,23));hits.Add(new Hit(r,delegate{Launch(item.Target);}));
        }
        void Launch(string target){
            if((target=="ms-settings:taskbar" || target=="ms-settings:") && showAppearance!=null) { showAppearance(); return; }
            try{Process.Start(new ProcessStartInfo(target){UseShellExecute=true});status="Opened "+target;}
            catch(Exception ex){status=ex.Message;}
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);var previous=hits.FindLast(h=>h.Rect.Contains(mouse));mouse=e.Location;bool hover= islandBounds.Contains(mouse)|| (mouse.Y<=8&&Math.Abs(mouse.X-ClientSize.Width/2)<180);if(hover!=islandHover){islandHover=hover;StartAnimation();}var next=hits.FindLast(h=>h.Rect.Contains(mouse));Cursor=next!=null?Cursors.Hand:Cursors.Default;if(previous!=next){if(previous!=null)Invalidate(previous.Rect);if(next!=null)Invalidate(next.Rect);}}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);mouse=new Point(-100,-100);islandHover=false;StartAnimation();Invalidate();}
        protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);if(e.Button!=MouseButtons.Left)return;for(int i=hits.Count-1;i>=0;i--){if(hits[i].Rect.Contains(e.Location)){hits[i].Click();Invalidate();break;}}}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;hits.Clear();
            int w=ClientSize.Width,h=ClientSize.Height;
            if(w<1||h<1)return;
            using(var bg=new LinearGradientBrush(ClientRectangle,Ink,Color.FromArgb(23,17,31),65f))g.FillRectangle(bg,ClientRectangle);
            Txt(g,"◐  VIOLET",heading,White,new Rectangle(30,19,170,34));
            Txt(g,DateTime.Now.ToString("HH:mm"),heading,White,new Rectangle(w-190,19,155,34),ContentAlignment.MiddleRight);
            Txt(g,page==1?"Find an app":page==2?"System controls":page==3?"Arrange windows":names[desk],display,White,new Rectangle(42,75,w-84,65));
            Txt(g,page==0?"A quiet space for your work.":page==1?"Search the built-in shortcuts.":page==2?"Open native Windows settings; no services are disabled.":"Choose up to four open windows to arrange.",normal,Muted,new Rectangle(45,132,w-90,24));
            int start=page==1?200:188, width=Math.Max(120,(w-96-3*12)/4);
            if(page==0){for(int i=0;i<desks[desk].Length;i++)CardShortcut(g,new Rectangle(42+i*(width+12),start,width,126),desks[desk][i]);}
            else if(page==1){
                var seen=new HashSet<string>();int i=0;int height=Math.Max(64,Math.Min(126,(h-110-start-24)/3));
                foreach(var group in desks)foreach(var s in group){if(!seen.Add(s.Target)||(!String.IsNullOrEmpty(query)&&s.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0&&s.Sub.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0))continue;
                    int y=start+(i/4)*(height+12);if(y+height>h-102)break;CardShortcut(g,new Rectangle(42+(i%4)*(width+12),y,width,height),s);i++;}
            }else if(page==2){for(int i=0;i<desks[3].Length;i++)CardShortcut(g,new Rectangle(42+i*(width+12),start,width,126),desks[3][i]);
                Txt(g,"Windows Defender, updates, drivers and the page file remain untouched.",normal,Muted,new Rectangle(45,start+145,w-90,35));
            }else{
                Button(g,new Rectangle(42,start,Math.Min(280,w-84),52),"Choose windows",ShowTiler);
                Txt(g,"Windows keep their normal title bars and taskbar buttons.",normal,Muted,new Rectangle(44,start+65,w-88,36));
            }
            if(page==0&&h>610){
                Rectangle panel=new Rectangle(42,340,w-84,106);Fill(g,panel,Card,15);Outline(g,panel,Edge,15);
                string battery=SystemInformation.PowerStatus.BatteryLifePercent<0?"—":String.Format("{0:0}%",100*SystemInformation.PowerStatus.BatteryLifePercent);
                Txt(g,"MEMORY",small,Muted,new Rectangle(60,354,150,25));Txt(g,ram,heading,White,new Rectangle(60,380,210,38));
                Txt(g,"CPU",small,Muted,new Rectangle(w/3+30,354,150,25));Txt(g,cpu,heading,White,new Rectangle(w/3+30,380,150,38));
                Txt(g,"BATTERY",small,Muted,new Rectangle(2*w/3,354,150,25));Txt(g,battery,heading,White,new Rectangle(2*w/3,380,150,38));
            }
            int bottom=h-70;Rectangle bar=new Rectangle(24,bottom,w-48,54);Fill(g,bar,Color.FromArgb(15,15,18),16);Outline(g,bar,Edge,16);
            for(int i=0;i<4;i++){int index=i;Button(g,new Rectangle(35+i*62,bottom+8,56,38),(i+1).ToString("00"),delegate{desk=index;SetPage(0);},desk==i&&page==0);}
            int right=w-36;
            Button(g,new Rectangle(right-75,bottom+8,75,38),"Exit",Close);right-=83;
            Button(g,new Rectangle(right-85,bottom+8,85,38),"Settings",delegate{if(showAppearance!=null)showAppearance();else SetPage(2);},page==2);right-=93;
            Button(g,new Rectangle(right-72,bottom+8,72,38),"Tile",delegate{SetPage(3);},page==3);right-=80;
            Button(g,new Rectangle(right-85,bottom+8,85,38),"Search",delegate{SetPage(1);search.Focus();},page==1);
            Txt(g,status,small,Muted,new Rectangle(43,h-100,w-86,22));
            int iw=240+(int)(160*islandAmount),ih=36+(int)(56*islandAmount);
            islandBounds=new Rectangle((w-iw)/2,0,iw,ih);
            Fill(g,islandBounds,Color.FromArgb(8,8,10),18);Outline(g,islandBounds,Edge,18);
            Txt(g,"◐   "+DateTime.Now.ToString("HH:mm")+"    ·    "+cpu,normal,White,new Rectangle(islandBounds.X+8,2,iw-16,32),ContentAlignment.MiddleCenter);
            hits.Add(new Hit(new Rectangle(islandBounds.X,0,iw,35),delegate{islandOpen=!islandOpen;StartAnimation();}));
            if(islandAmount>0.82f){Txt(g,"RAM "+ram,small,Muted,new Rectangle(islandBounds.X+10,37,iw-20,22),ContentAlignment.MiddleCenter);Button(g,new Rectangle(islandBounds.X+12,61,iw-24,25),"Control center",delegate{islandOpen=false;StartAnimation();if(showAppearance!=null)showAppearance();else SetPage(2);});}
        }
        void ShowTiler(){
            using(var dialog=new PillWindow("Arrange windows",new Size(550,490))){
                dialog.Header("Arrange windows",550);
                var hint=dialog.LabelAt("Select 1–4 open windows.",20,64,510,30,true);
                var scroll=new Panel{AutoScroll=true,BackColor=PillButton.Ink};
                scroll.SetBounds(20,103,510,320);dialog.Controls.Add(scroll);
                var selected=new List<IntPtr>();int count=0;
                int ownId;using(Process own=Process.GetCurrentProcess())ownId=own.Id;
                foreach(Process process in Process.GetProcesses()){
                    using(process){try{
                        IntPtr handle=process.MainWindowHandle;string title=process.MainWindowTitle;
                        if(process.Id==ownId||handle==IntPtr.Zero||String.IsNullOrWhiteSpace(title))continue;
                        var pill=new PillButton{Text=title,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(8,0,8,0)};
                        pill.SetBounds(0,count*46,480,40);
                        pill.Click+=delegate{
                            if(selected.Contains(handle))selected.Remove(handle);
                            else if(selected.Count<4)selected.Add(handle);
                            else{hint.Text="Choose at most four windows.";return;}
                            pill.Selected=selected.Contains(handle);hint.Text=selected.Count+" selected (1–4)";
                        };
                        scroll.Controls.Add(pill);count++;
                    }catch{}}
                }
                if(count==0)hint.Text="No other open application windows.";
                dialog.Pill("Arrange selected",20,438,510,38,delegate{
                    if(selected.Count<1){hint.Text="Select at least one window.";return;}
                    Rectangle[] tiles=Native.TileRects(Screen.FromControl(this).WorkingArea,selected.Count);
                    int moved=0;
                    for(int i=0;i<selected.Count;i++){
                        IntPtr handle=selected[i];if(!Native.IsWindow(handle))continue;
                        if(Native.IsIconic(handle)||Native.IsZoomed(handle))Native.ShowWindowAsync(handle,9);
                        Rectangle r=tiles[i];if(Native.SetWindowPos(handle,IntPtr.Zero,r.X,r.Y,r.Width,r.Height,0x0004|0x0010))moved++;
                    }
                    status="Arranged "+moved+" of "+selected.Count+" windows";dialog.DialogResult=DialogResult.OK;
                },true);
                dialog.ShowDialog(this);
                if(dialog.DialogResult==DialogResult.OK)WindowState=FormWindowState.Minimized;
            }
        }
    }
}
