using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Wpf=System.Windows;
using WpfControls=System.Windows.Controls;
using WpfMedia=System.Windows.Media;

// User-session preview only. Never interacts with lock, credential, or system login UI.
internal sealed class WallpaperPreview : Form {
    readonly Panel surface;
    readonly Label state,dimLabel;
    readonly PillButton play;
    readonly System.Windows.Forms.Timer saveTimer=new System.Windows.Forms.Timer{Interval=300};
    ElementHost videoHost;
    WpfControls.MediaElement video;
    WpfControls.Border shade;
    GifCanvas gif;
    string selected="";
    int dim;
    bool paused,closing;
    internal static bool IsLocalSource(string path){
        if(String.IsNullOrWhiteSpace(path))return false;
        try{
            Uri uri;if(!Uri.TryCreate(path,UriKind.Absolute,out uri)||!uri.IsFile||uri.IsUnc)return false;
            string root=Path.GetPathRoot(path);if(String.IsNullOrEmpty(root)||root.Length<3||root[1]!=':')return false;
            switch(Path.GetExtension(path).ToLowerInvariant()){case ".mp4":case ".m4v":case ".wmv":case ".avi":case ".gif":return true;default:return false;}
        }catch{return false;}
    }
    internal static byte DimAlpha(int value){return (byte)Math.Round(Math.Max(0,Math.Min(100,value))*255/100.0);}
    internal WallpaperPreview(){
        Text="upyay · Live wallpaper preview";
        StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.Sizable;
        MinimumSize=new Size(650,420);ClientSize=new Size(860,550);BackColor=PillButton.Ink;ForeColor=PillButton.White;
        Font=new Font("Segoe UI",10);ShowInTaskbar=false;KeyPreview=true;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(16),BackColor=PillButton.Ink};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,35));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,82));Controls.Add(layout);
        var heading=new Label{Text="LIVE WALLPAPER   /   unlocked-session preview",Dock=DockStyle.Fill,ForeColor=Color.FromArgb(190,182,214),TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",11,FontStyle.Bold)};
        layout.Controls.Add(heading,0,0);
        surface=new Panel{Dock=DockStyle.Fill,BackColor=Color.Black,Margin=new Padding(0,4,0,8)};layout.Controls.Add(surface,0,1);
        var footer=new Panel{Dock=DockStyle.Fill,BackColor=PillButton.Ink};layout.Controls.Add(footer,0,2);
        var choose=new PillButton{Text="Choose MP4 / GIF",Selected=true};choose.SetBounds(0,4,170,36);choose.Click+=delegate{Choose();};footer.Controls.Add(choose);
        play=new PillButton{Text="Pause",Enabled=false};play.SetBounds(178,4,92,36);play.Click+=delegate{TogglePlay();};footer.Controls.Add(play);
        var close=new PillButton{Text="Close"};close.SetBounds(278,4,82,36);close.Click+=delegate{Close();};footer.Controls.Add(close);
        dimLabel=new Label{Text="Dim 0%",ForeColor=PillButton.White,TextAlign=ContentAlignment.MiddleLeft};dimLabel.SetBounds(372,4,88,36);footer.Controls.Add(dimLabel);
        ReadPreferences();
        var dimSlider=new PillSlider(0,80,dim);dimSlider.SetBounds(460,4,130,36);dimSlider.Changed+=delegate(int n){dim=n;UpdateDim();ScheduleSave();};footer.Controls.Add(dimSlider);
        state=new Label{Text="Choose a local video or GIF. Audio is muted.",ForeColor=Color.FromArgb(174,174,183),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top};state.SetBounds(0,47,footer.Width,30);footer.Controls.Add(state);
        footer.Resize+=delegate{state.Width=footer.ClientSize.Width;};
        UpdateDim();
        saveTimer.Tick+=delegate{saveTimer.Stop();SavePreferences();};
        Shown+=delegate{if(IsLocalSource(selected)&&File.Exists(selected))OpenSource(selected);else if(selected.Length>0)state.Text="Saved file is unavailable. Choose a local file.";};
        KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape){Close();e.Handled=true;}};
    }
    void ReadPreferences(){
        try{var lines=File.ReadAllLines(ProfileStorage.FileFor("wallpaper.txt"));if(lines.Length>0&&IsLocalSource(lines[0]))selected=lines[0];int n;if(lines.Length>1&&Int32.TryParse(lines[1],out n))dim=Math.Max(0,Math.Min(80,n));}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void ScheduleSave(){saveTimer.Stop();saveTimer.Start();}
    void SavePreferences(){if(!ProfileStorage.WriteLines(ProfileStorage.FileFor("wallpaper.txt"),new[]{selected,dim.ToString(System.Globalization.CultureInfo.InvariantCulture)}))state.Text="Could not save wallpaper preferences.";}
    void Choose(){
        using(var dialog=new OpenFileDialog{Title="Choose a local animated wallpaper",Filter="Video or GIF|*.mp4;*.m4v;*.wmv;*.avi;*.gif",CheckFileExists=true,Multiselect=false}){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            if(!IsLocalSource(dialog.FileName)){state.Text="Choose a supported file on a local disk.";return;}
            OpenSource(dialog.FileName);
        }
    }
    void OpenSource(string path){
        CloseSource();paused=false;play.Text="Pause";play.Enabled=false;
        if(!IsLocalSource(path)||!File.Exists(path)){state.Text="File is unavailable.";return;}
        selected=path;ScheduleSave();
        try{
            if(Path.GetExtension(path).Equals(".gif",StringComparison.OrdinalIgnoreCase)){
                gif=new GifCanvas(path){Dock=DockStyle.Fill};surface.Controls.Add(gif);gif.Dim=DimAlpha(dim);gif.Start();play.Enabled=gif.Animated;
                state.Text=Path.GetFileName(path)+(gif.Animated?" · GIF loop":" · Still GIF");
                return;
            }
            var m=new WpfControls.MediaElement{LoadedBehavior=WpfControls.MediaState.Manual,UnloadedBehavior=WpfControls.MediaState.Close,Volume=0,Stretch=WpfMedia.Stretch.UniformToFill};
            var grid=new WpfControls.Grid{Background=WpfMedia.Brushes.Black};
            shade=new WpfControls.Border{IsHitTestVisible=false};grid.Children.Add(m);grid.Children.Add(shade);
            videoHost=new ElementHost{Dock=DockStyle.Fill,Child=grid};video=m;
            m.MediaOpened+=delegate{if(video!=m||closing)return;state.Text=Path.GetFileName(path)+" · "+m.NaturalVideoWidth+" × "+m.NaturalVideoHeight+" · loop · muted";play.Enabled=true;};
            m.MediaEnded+=delegate{if(video==m&&!closing&&!paused){m.Position=TimeSpan.Zero;m.Play();}};
            m.MediaFailed+=delegate{if(video!=m||closing)return;play.Enabled=false;state.Text="Windows could not decode this video. Try H.264 MP4 or GIF.";};
            surface.Controls.Add(videoHost);UpdateDim();
            m.Source=new Uri(path,UriKind.Absolute);m.Play();state.Text="Opening "+Path.GetFileName(path)+"…";
        }catch(Exception){CloseSource();state.Text="Could not open this animation. Try another local file.";}
    }
    void TogglePlay(){
        if(video==null&&gif==null)return;paused=!paused;
        if(video!=null){if(paused)video.Pause();else video.Play();}
        if(gif!=null){if(paused)gif.Pause();else gif.Start();}
        play.Text=paused?"Resume":"Pause";
    }
    void UpdateDim(){
        dimLabel.Text="Dim "+dim+"%";byte alpha=DimAlpha(dim);
        if(shade!=null)shade.Background=new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(alpha,0,0,0));
        if(gif!=null)gif.Dim=alpha;
    }
    void CloseSource(){
        var old=video;video=null;if(old!=null)try{old.Stop();old.Close();old.Source=null;}catch{}
        shade=null;
        if(videoHost!=null){surface.Controls.Remove(videoHost);videoHost.Child=null;videoHost.Dispose();videoHost=null;}
        if(gif!=null){surface.Controls.Remove(gif);gif.Dispose();gif=null;}
    }
    protected override void OnFormClosed(FormClosedEventArgs e){closing=true;saveTimer.Stop();SavePreferences();CloseSource();base.OnFormClosed(e);}
    protected override void Dispose(bool disposing){if(disposing){closing=true;saveTimer.Dispose();CloseSource();}base.Dispose(disposing);}

    // GDI+ owns GIF frame composition; repaint is marshaled to the UI thread.
    sealed class GifCanvas : Control {
        Image frame;bool running;int queued;byte dim;
        internal GifCanvas(string path){
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            if(new FileInfo(path).Length>32L*1024*1024)throw new IOException("GIF is too large.");
            Image loaded=Image.FromFile(path);
            try{
                long pixels=(long)loaded.Width*loaded.Height;
                if(pixels<1||pixels>3840L*2160||pixels*Math.Max(1,loaded.GetFrameCount(System.Drawing.Imaging.FrameDimension.Time))>48L*1024*1024)throw new IOException("GIF frame budget exceeded.");
                frame=loaded;
            }catch{loaded.Dispose();throw;}
        }
        internal bool Animated{get{return frame!=null&&ImageAnimator.CanAnimate(frame);}}
        internal byte Dim{get{return dim;}set{dim=value;Invalidate();}}
        internal void Start(){if(!running&&Animated){running=true;ImageAnimator.Animate(frame,NextFrame);}Invalidate();}
        internal void Pause(){if(running&&frame!=null){running=false;ImageAnimator.StopAnimate(frame,NextFrame);}}
        void NextFrame(object sender,EventArgs e){
            if(!running||IsDisposed||!IsHandleCreated||Interlocked.Exchange(ref queued,1)!=0)return;
            try{BeginInvoke((Action)delegate{Interlocked.Exchange(ref queued,0);if(!IsDisposed&&running)Invalidate();});}catch(InvalidOperationException){Interlocked.Exchange(ref queued,0);}
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Color.Black);if(frame==null||Width<1||Height<1)return;
            if(running)ImageAnimator.UpdateFrames(frame);
            double f=Math.Max(Width/(double)frame.Width,Height/(double)frame.Height);
            int w=(int)Math.Ceiling(frame.Width*f),h=(int)Math.Ceiling(frame.Height*f);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(frame,new Rectangle((Width-w)/2,(Height-h)/2,w,h));
            if(dim>0)using(var brush=new SolidBrush(Color.FromArgb(dim,0,0,0)))g.FillRectangle(brush,ClientRectangle);
        }
        protected override void Dispose(bool disposing){if(disposing){Pause();if(frame!=null){frame.Dispose();frame=null;}}base.Dispose(disposing);}
    }
}
