using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Native Acrylic is confined to our own rectangular background windows.
// All interactive foreground pixels are composited independently in premultiplied ARGB.
internal static class GlassEffect {
    [StructLayout(LayoutKind.Sequential)] struct Margins { public int Left,Right,Top,Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left,Top,Right,Bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
    [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int index);
    [DllImport("user32.dll")] static extern int FillRect(IntPtr hdc,ref NativeRect rect,IntPtr brush);
    internal static bool TryBackdrop(IntPtr hwnd){
        try{
            int dark=1,acrylic=3,round=2,border=unchecked((int)0xfffffffe);
            DwmSetWindowAttribute(hwnd,20,ref dark,4);
            DwmSetWindowAttribute(hwnd,33,ref round,4);
            DwmSetWindowAttribute(hwnd,34,ref border,4);
            var margins=new Margins{Left=-1,Right=-1,Top=-1,Bottom=-1};
            return DwmExtendFrameIntoClientArea(hwnd,ref margins)==0&&DwmSetWindowAttribute(hwnd,38,ref acrylic,4)==0;
        }catch(DllNotFoundException){return false;}catch(EntryPointNotFoundException){return false;}
    }
    internal static void Clear(Graphics graphics,Rectangle area){
        IntPtr dc=graphics.GetHdc();try{var rect=new NativeRect{Left=area.Left,Top=area.Top,Right=area.Right,Bottom=area.Bottom};FillRect(dc,ref rect,GetStockObject(4));}finally{graphics.ReleaseHdc(dc);}
    }
    internal static Color Rim(Color c){return Color.FromArgb(Math.Max((int)c.R,100),Math.Max((int)c.G,100),Math.Max((int)c.B,108));}
}
internal static class GlassGeometry {
    internal static void Split(Rectangle outer,int coreOffset,int coreWidth,int collapsedHeight,int overlap,out Rectangle header,out Rectangle body){
        header=outer;body=Rectangle.Empty;
        if(outer.Width<=coreWidth||outer.Height<=collapsedHeight)return;
        int cap=Math.Min(collapsedHeight,outer.Height);header.Height=cap;
        int y=outer.Top+cap-Math.Min(overlap,cap);
        body=new Rectangle(outer.Left+coreOffset,y,Math.Min(coreWidth,outer.Width-coreOffset),outer.Bottom-y);
    }
}
internal sealed class GlassBackdrop:Form {
    internal GlassBackdrop(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        BackColor=Color.Black;AutoScaleMode=AutoScaleMode.None;TopMost=true;
    }
    protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x20;cp.Style|=0x00040000;return cp;}}
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override void OnPaintBackground(PaintEventArgs e){GlassEffect.Clear(e.Graphics,ClientRectangle);}
    protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}if(m.Msg==0x83){m.Result=IntPtr.Zero;return;}base.WndProc(ref m);if(m.Msg==0x031E&&IsHandleCreated)GlassEffect.TryBackdrop(Handle);}
}
internal sealed class GlassLayer:IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct PointNative {public int X,Y;internal PointNative(int x,int y){X=x;Y=y;}}
    [StructLayout(LayoutKind.Sequential)] struct SizeNative {public int W,H;internal SizeNative(int w,int h){W=w;H=h;}}
    [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte Operation,Flags,Opacity,Alpha;}
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo {public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,SizeImage;public int XPels,YPels;public uint Used,Important;}
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dst,ref PointNative position,ref SizeNative size,IntPtr src,ref PointNative source,uint key,ref Blend blend,uint flags);
    [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr hwnd,IntPtr rect);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    readonly Form owner;
    GlassBackdrop header,body;
    IntPtr installed,dc,dib,old,bits;
    Bitmap bitmap;
    int width,height;
    bool queued,rendering,disposed;
    internal bool Active{get;private set;}
    internal bool Native{get;private set;}
    internal GlassLayer(Form owner){this.owner=owner;}
    private void SetLayered(bool enabled){
        if(!owner.IsHandleCreated)return;
        IntPtr hwnd=owner.Handle;int style=GetWindowLong(hwnd,-20);
        int next=enabled?(style|0x80000):(style&~0x80000);
        if(next!=style)SetWindowLong(hwnd,-20,next);
    }
    internal void Configure(bool requested,int opacity){
        if(disposed)return;
        if(!requested){Disable();owner.Opacity=opacity/100.0;return;}
        if(Active&&owner.IsHandleCreated&&installed==owner.Handle)return;
        Disable();
        owner.Opacity=1;owner.AllowTransparency=false;installed=owner.Handle;
        // Clear legacy uniform opacity first; ULW requires a fresh layered style.
        SetLayered(false);SetLayered(true);Active=true;
        header=new GlassBackdrop();
        Native=GlassEffect.TryBackdrop(header.Handle);
        if(!Native){header.Dispose();header=null;}
    }
    private void Disable(){
        bool wasLayered=Active||installed!=IntPtr.Zero;Active=false;Native=false;installed=IntPtr.Zero;
        if(header!=null){header.Dispose();header=null;}if(body!=null){body.Dispose();body=null;}
        FreeBuffer();if(wasLayered)SetLayered(false);
    }
    private void FreeBuffer(){
        if(bitmap!=null){bitmap.Dispose();bitmap=null;}
        if(dc!=IntPtr.Zero&&old!=IntPtr.Zero)SelectObject(dc,old);
        if(dib!=IntPtr.Zero)DeleteObject(dib);
        if(dc!=IntPtr.Zero)DeleteDC(dc);
        dc=dib=old=bits=IntPtr.Zero;width=height=0;
    }
    private bool Buffer(int w,int h){
        if(bitmap!=null&&w<=width&&h<=height)return true;
        if(w<1||h<1)return false;
        w=Math.Max(width,((w+63)/64)*64);h=Math.Max(height,((h+63)/64)*64);
        FreeBuffer();
        dc=CreateCompatibleDC(IntPtr.Zero);if(dc==IntPtr.Zero)return false;
        var info=new BitmapInfo{Size=40,Width=w,Height=-h,Planes=1,BitCount=32};
        dib=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
        if(dib==IntPtr.Zero||bits==IntPtr.Zero){FreeBuffer();return false;}
        old=SelectObject(dc,dib);
        bitmap=new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,bits);width=w;height=h;return true;
    }
    internal void Sync(Rectangle top,Rectangle extension){
        if(!Active||!Native||!owner.Visible){HideBackdrops();return;}
        if(header==null)return;
        if(!extension.IsEmpty&&body==null){body=new GlassBackdrop();if(!GlassEffect.TryBackdrop(body.Handle)){body.Dispose();body=null;Native=false;HideBackdrops();return;}}
        if(header.TopMost!=owner.TopMost)header.TopMost=owner.TopMost;
        if(!header.Visible){header.Bounds=top;header.Show();}
        SetWindowPos(header.Handle,owner.Handle,top.X,top.Y,top.Width,top.Height,0x10|0x40);
        if(body!=null){
            if(extension.IsEmpty)body.Hide();else{
                if(body.TopMost!=owner.TopMost)body.TopMost=owner.TopMost;
                if(!body.Visible){body.Bounds=extension;body.Show();}
                SetWindowPos(body.Handle,header.Handle,extension.X,extension.Y,extension.Width,extension.Height,0x10|0x40);
            }
        }
    }
    internal void HideBackdrops(){if(header!=null&&header.Visible)header.Hide();if(body!=null&&body.Visible)body.Hide();}
    internal void Queue(Action render){
        if(!Active||queued||disposed||!owner.IsHandleCreated)return;
        queued=true;try{owner.BeginInvoke((Action)delegate{queued=false;if(Active&&!disposed&&owner.Visible)render();});}catch(InvalidOperationException){queued=false;}
    }
    internal void Present(Action<Graphics> paint){
        if(!Active||rendering||disposed||!owner.Visible||owner.Width<1||owner.Height<1)return;
        rendering=true;
        try{
            if(!Buffer(owner.Width,owner.Height)){Fail();return;}
            using(var g=Graphics.FromImage(bitmap)){g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;g.Clear(Color.Transparent);g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceOver;paint(g);}
            var position=new PointNative(owner.Left,owner.Top);var size=new SizeNative(owner.Width,owner.Height);var source=new PointNative(0,0);
            var blend=new Blend{Opacity=255,Alpha=1};
            if(!UpdateLayeredWindow(owner.Handle,IntPtr.Zero,ref position,ref size,dc,ref source,0,ref blend,2)){Fail();}
        }finally{rendering=false;}
    }
    internal void ValidatePaint(){if(owner.IsHandleCreated)ValidateRect(owner.Handle,IntPtr.Zero);}
    private void Fail(){Disable();owner.Opacity=0.84;owner.Invalidate();}
    public void Dispose(){if(disposed)return;disposed=true;Disable();}
}
