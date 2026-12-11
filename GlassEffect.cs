using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Native Acrylic is confined to our own rectangular background windows.
// All interactive foreground pixels are composited independently in premultiplied ARGB.
internal static class WindowOrder {
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    [StructLayout(LayoutKind.Sequential)] struct R {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out R rect);
    internal static bool External(IntPtr hwnd){uint pid;return hwnd!=IntPtr.Zero&&GetWindowThreadProcessId(hwnd,out pid)!=0&&pid!=GetCurrentProcessId();}
    internal static bool Raise(Form form,IntPtr foreground){
        if(!form.Visible||!form.TopMost||!form.IsHandleCreated)return false;
        // Don't disturb other topmost panels unless the foreground actually sits above ours.
        if(foreground!=IntPtr.Zero){R r;if(GetWindowRect(foreground,out r)&&!form.Bounds.IntersectsWith(Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom)))return false;int limit=1024;for(IntPtr w=foreground;w!=IntPtr.Zero&&limit-->0;w=GetWindow(w,3))if(w==form.Handle)return false;}
        return SetWindowPos(form.Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0200);
    }
}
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
    internal static void ResetBackdrop(IntPtr hwnd){
        try{int none=1;DwmSetWindowAttribute(hwnd,38,ref none,4);var margins=new Margins();DwmExtendFrameIntoClientArea(hwnd,ref margins);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
    }
    internal static bool EnableHostBrush(IntPtr hwnd){try{int enabled=1;return DwmSetWindowAttribute(hwnd,17,ref enabled,4)==0;}catch{return false;}}
    internal static void Clear(Graphics graphics,Rectangle area){
        IntPtr dc=graphics.GetHdc();try{var rect=new NativeRect{Left=area.Left,Top=area.Top,Right=area.Right,Bottom=area.Bottom};FillRect(dc,ref rect,GetStockObject(4));}finally{graphics.ReleaseHdc(dc);}
    }
    internal static Color Rim(Color c){return Color.FromArgb(Math.Max((int)c.R,100),Math.Max((int)c.G,100),Math.Max((int)c.B,108));}
}
// Lightweight optical treatment over the actual compositor backdrop. No desktop capture.
internal static class GlassSurface {
    static GraphicsPath Inset(GraphicsPath source,RectangleF rect,float inset){
        var p=(GraphicsPath)source.Clone();
        if(rect.Width>inset*2&&rect.Height>inset*2){
            float sx=(rect.Width-inset*2)/rect.Width,sy=(rect.Height-inset*2)/rect.Height;
            using(var m=new Matrix(sx,0,0,sy,rect.X*(1-sx)+inset,rect.Y*(1-sy)+inset))p.Transform(m);
        }
        return p;
    }
    internal static void Paint(Graphics g,GraphicsPath shape,RectangleF rect,Color background,Color rim,int opacity,bool native){
        if(rect.Width<3||rect.Height<3)return;
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        int top=native?Math.Max(55,(int)(96*opacity/100f)):Math.Max(115,Math.Min(201,opacity*202/100));
        int bottom=native?Math.Max(top,(int)(126*opacity/100f)):Math.Min(220,top+14);
        using(var b=new LinearGradientBrush(rect,Color.FromArgb(top,background),Color.FromArgb(bottom,ControlPaint.Dark(background,.12f)),90f))g.FillPath(b,shape);
        PaintOptics(g,shape,rect,rim);
        g.Restore(state);
    }
    internal static void PaintOptics(Graphics g,GraphicsPath shape,RectangleF rect,Color rim,float strength=1f){
        if(rect.Width<3||rect.Height<3)return;
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        // Gentle top reflection; the material stays transparent and the icons remain opaque.
        using(var b=new LinearGradientBrush(rect,Color.Transparent,Color.Transparent,90f)){
            b.InterpolationColors=new ColorBlend{Positions=new[]{0f,.12f,.42f,1f},Colors=new[]{Color.FromArgb((int)Math.Round(25*strength),255,255,255),Color.FromArgb((int)Math.Round(8*strength),255,255,255),Color.Transparent,Color.Transparent}};
            g.FillPath(b,shape);
        }
        // Stroke lies fully inside the antialiased silhouette instead of being clipped by the HWND.
        Color highlight=Color.FromArgb((rim.R+3*255)/4,(rim.G+3*255)/4,(rim.B+3*255)/4);
        using(var outline=Inset(shape,rect,.75f))
        using(var b=new LinearGradientBrush(rect,Color.Transparent,Color.Transparent,90f)){
            b.InterpolationColors=new ColorBlend{Positions=new[]{0f,.18f,.48f,.78f,1f},Colors=new[]{Color.FromArgb((int)Math.Round(155*strength),highlight),Color.FromArgb((int)Math.Round(78*strength),highlight),Color.FromArgb((int)Math.Round(23*strength),highlight),Color.FromArgb((int)Math.Round(42*strength),highlight),Color.FromArgb((int)Math.Round(100*strength),highlight)}};
            using(var p=new Pen(b,1.05f){LineJoin=LineJoin.Round})g.DrawPath(p,outline);
        }
        using(var inner=Inset(shape,rect,1.8f))
        using(var p=new Pen(Color.FromArgb((int)Math.Round(22*strength),255,255,255),.75f){LineJoin=LineJoin.Round})g.DrawPath(p,inner);
        g.Restore(state);
    }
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
// Windows Composition uses the host backdrop as a brush, clipped by our own geometry.
// No screen capture and no dependency on an installed SDK at runtime.
internal sealed class PillComposition:IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct QueueOptions {public int Size,ThreadType,ApartmentType;}
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr controller);
    [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopInterop {void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)] bool topmost,out IntPtr target);}
    [ComImport,Guid("A1BEA8BA-D726-4663-8129-6B5E7927FFA6"),InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    interface ITarget {
        object Root { [return:MarshalAs(UnmanagedType.IInspectable)] get; [param:MarshalAs(UnmanagedType.IInspectable)] set; }
    }
    static IntPtr queue;
    static object compositor;
    static Type compositorType,visualType,geometryType,spriteType;
    ITarget target;
    object sprite,geometry,clip,brush,root,bodySprite,bodyClip;
    Rectangle previousTop,previousBody;float radius;byte opacity=255;
    static Type WinType(string name){return Type.GetType("Windows.UI.Composition."+name+", Windows, ContentType=WindowsRuntime",true);}
    static object Invoke(Type type,object instance,string method,params object[] args){
        foreach(var m in type.GetMethods()){if(m.Name==method&&m.GetParameters().Length==args.Length)return m.Invoke(instance,args);}
        throw new MissingMethodException(type.FullName,method);
    }
    static void Set(Type type,object instance,string property,object value){type.GetProperty(property).SetValue(instance,value,null);}
    static void SetVector(Type type,object instance,string property,float x,float y){
        var p=type.GetProperty(property);object vector=Activator.CreateInstance(p.PropertyType,new object[]{x,y});p.SetValue(instance,vector,null);
    }
    private static void Initialize(){
        if(compositor!=null)return;
        if(queue==IntPtr.Zero){
            var options=new QueueOptions{Size=12,ThreadType=2,ApartmentType=2};
            int hr=CreateDispatcherQueueController(options,out queue);if(hr<0&&queue==IntPtr.Zero)Marshal.ThrowExceptionForHR(hr);
        }
        compositorType=WinType("Compositor");visualType=WinType("Visual");spriteType=WinType("SpriteVisual");geometryType=WinType("CompositionRoundedRectangleGeometry");
        compositor=Activator.CreateInstance(compositorType);
    }
    internal static PillComposition TryCreate(IntPtr hwnd){
        var p=new PillComposition();
        try{
            if(!GlassEffect.EnableHostBrush(hwnd))return null;
            Initialize();
            var interop=(IDesktopInterop)compositor;IntPtr raw;
            interop.CreateDesktopWindowTarget(hwnd,true,out raw);
            if(raw==IntPtr.Zero)return null;
            try{p.target=(ITarget)Marshal.GetObjectForIUnknown(raw);}finally{Marshal.Release(raw);}
            p.sprite=Invoke(compositorType,compositor,"CreateSpriteVisual");
            p.brush=Invoke(compositorType,compositor,"CreateHostBackdropBrush");
            p.geometry=Invoke(compositorType,compositor,"CreateRoundedRectangleGeometry");
            p.clip=Invoke(compositorType,compositor,"CreateGeometricClip",p.geometry);
            Set(spriteType,p.sprite,"Brush",p.brush);Set(visualType,p.sprite,"Clip",p.clip);
            p.root=Invoke(compositorType,compositor,"CreateContainerVisual");
            var children=WinType("ContainerVisual").GetProperty("Children").GetValue(p.root,null);
            Invoke(WinType("VisualCollection"),children,"InsertAtTop",p.sprite);
            p.target.Root=p.root;
            return p;
        }catch{p.Dispose();return null;}
    }
    internal bool Resize(Rectangle top,Rectangle body,float r){
        if(top==previousTop&&body==previousBody&&r==radius)return true;
        try{
            float topRadius=Math.Min(r,Math.Min(top.Width,top.Height)/2f);
            SetVector(visualType,sprite,"Size",top.Width,top.Height);
            SetVector(geometryType,geometry,"Size",top.Width,top.Height);
            SetVector(geometryType,geometry,"CornerRadius",topRadius,topRadius);
            var extent=body.IsEmpty?top:Rectangle.Union(top,body);
            SetVector(visualType,root,"Size",extent.Width,extent.Height);
            if(!body.IsEmpty){
                if(bodySprite==null){
                    bodySprite=Invoke(compositorType,compositor,"CreateSpriteVisual");
                    bodyClip=Invoke(compositorType,compositor,"CreateRectangleClip");
                    Set(spriteType,bodySprite,"Brush",brush);Set(visualType,bodySprite,"Clip",bodyClip);
                    var children=WinType("ContainerVisual").GetProperty("Children").GetValue(root,null);
                    Invoke(WinType("VisualCollection"),children,"InsertAtBottom",bodySprite);
                }
                var offset=visualType.GetProperty("Offset");
                offset.SetValue(bodySprite,Activator.CreateInstance(offset.PropertyType,new object[]{(float)(body.X-top.X),(float)(body.Y-top.Y),0f}),null);
                SetVector(visualType,bodySprite,"Size",body.Width,body.Height);
                var rectType=WinType("RectangleClip");
                float br=Math.Min(r,Math.Min(body.Width/2f,body.Height));
                SetVector(rectType,bodyClip,"BottomLeftRadius",br,br);
                SetVector(rectType,bodyClip,"BottomRightRadius",br,br);
                Set(visualType,bodySprite,"IsVisible",true);
            }else if(bodySprite!=null)Set(visualType,bodySprite,"IsVisible",false);
            previousTop=top;previousBody=body;radius=r;return true;
        }catch{return false;}
    }
    internal void SetOpacity(byte value){if(opacity==value)return;try{Set(visualType,root,"Opacity",value/255f);opacity=value;}catch{}}
    private static void Close(object obj){try{var d=obj as IDisposable;if(d!=null)d.Dispose();}catch{}}
    public void Dispose(){try{if(target!=null)target.Root=null;}catch{}Close(bodyClip);Close(bodySprite);Close(clip);Close(geometry);Close(brush);Close(sprite);Close(root);target=null;clip=geometry=brush=sprite=root=bodyClip=bodySprite=null;}
}
internal sealed class GlassBackdrop:Form {
    readonly bool system;
    PillComposition composition;
    internal GlassBackdrop(bool system){
        this.system=system;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        BackColor=Color.Black;AutoScaleMode=AutoScaleMode.None;TopMost=true;
    }
    internal bool Prepare(){if(system)return GlassEffect.TryBackdrop(Handle);composition=PillComposition.TryCreate(Handle);return composition!=null;}
    internal void SetReveal(byte alpha){if(composition!=null)composition.SetOpacity(alpha);}
    internal bool Shape(Rectangle top,Rectangle body,float radius){return system||(composition!=null&&composition.Resize(top,body,radius));}
    protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x20;if(system)cp.Style|=0x00040000;else cp.ExStyle|=0x00200000;return cp;}}
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override void OnPaintBackground(PaintEventArgs e){if(system)GlassEffect.Clear(e.Graphics,ClientRectangle);}
    protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}if(m.Msg==0x83){m.Result=IntPtr.Zero;return;}base.WndProc(ref m);if(system&&m.Msg==0x031E&&IsHandleCreated)GlassEffect.TryBackdrop(Handle);}
    protected override void Dispose(bool disposing){if(disposing&&composition!=null){composition.Dispose();composition=null;}base.Dispose(disposing);}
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
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    readonly Form owner;
    readonly Action updateShape;
    GlassBackdrop header,body;
    IntPtr installed,dc,dib,old,bits;
    Bitmap bitmap;
    int width,height;
    bool queued,rendering,disposed,systemAcrylic,drawBackdrop=true;
    internal bool Active{get;private set;}
    internal bool Native{get;private set;}
    internal GlassLayer(Form owner,Action updateShape){this.owner=owner;this.updateShape=updateShape;}
    private void SetLayered(bool enabled){
        if(!owner.IsHandleCreated)return;
        IntPtr hwnd=owner.Handle;int style=GetWindowLong(hwnd,-20);
        int next=enabled?(style|0x80000):(style&~0x80000);
        if(next!=style)SetWindowLong(hwnd,-20,next);
    }
    // The default pill is a single premultiplied surface: its optical tint and
    // foreground cannot be separated by a compositor z-order change.
    internal static bool UsesSeparateBackdrop(bool system,bool backdrop){return system&&backdrop;}
    internal void Configure(bool requested,int opacity,bool system,bool backdrop=true){
        if(disposed)return;
        if(!requested){Disable();owner.Opacity=opacity/100.0;updateShape();return;}
        if(Active&&owner.IsHandleCreated&&installed==owner.Handle&&systemAcrylic==system&&drawBackdrop==backdrop)return;
        Disable();systemAcrylic=system;drawBackdrop=backdrop;
        owner.Opacity=1;owner.AllowTransparency=false;installed=owner.Handle;
        // Clear legacy uniform opacity first; ULW requires a fresh layered style.
        SetLayered(false);SetLayered(true);Active=true;updateShape();
        if(!UsesSeparateBackdrop(systemAcrylic,drawBackdrop))return;
        header=new GlassBackdrop(systemAcrylic);
        Native=header.Prepare();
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
    // Do not reorder or resize a native surface on unchanged animation frames.
    bool PositionBackdrop(GlassBackdrop window,IntPtr after,Rectangle bounds){
        if(window.TopMost!=owner.TopMost)window.TopMost=owner.TopMost;
        if(!window.Visible){window.Bounds=bounds;window.Show();}
        bool geometry=window.Bounds!=bounds,order=GetWindow(after,2)!=window.Handle;
        if(!geometry&&!order)return true;
        uint flags=0x10|0x40;if(!geometry)flags|=0x1|0x2;if(!order)flags|=0x4;
        return SetWindowPos(window.Handle,after,bounds.X,bounds.Y,bounds.Width,bounds.Height,flags)&&GetWindow(after,2)==window.Handle;
    }
    internal void Sync(Rectangle top,Rectangle extension,float radius,byte alpha=255){
        if(!Active||!Native||!owner.Visible||alpha==0){HideBackdrops();return;}
        if(header==null)return;
        header.SetReveal(alpha);
        if(systemAcrylic&&!extension.IsEmpty&&body==null){body=new GlassBackdrop(systemAcrylic);if(!body.Prepare()){body.Dispose();body=null;Native=false;HideBackdrops();return;}}
        if(!systemAcrylic){
            if(!header.Shape(top,extension,radius)){Native=false;HideBackdrops();return;}
            // One host backdrop window, two disjoint clips: no overlapping glass surfaces.
            Rectangle all=extension.IsEmpty?top:Rectangle.Union(top,extension);
            if(!PositionBackdrop(header,owner.Handle,all))FallbackBackdrop();
            return;
        }
        if(!header.Shape(top,Rectangle.Empty,radius)||(!extension.IsEmpty&&!body.Shape(extension,Rectangle.Empty,radius))){Native=false;HideBackdrops();return;}
        if(!PositionBackdrop(header,owner.Handle,top)){FallbackBackdrop();return;}
        if(body!=null){
            if(extension.IsEmpty)body.Hide();else{
                if(!PositionBackdrop(body,header.Handle,extension))FallbackBackdrop();
            }
        }
    }
    private void FallbackBackdrop(){Native=false;HideBackdrops();if(owner.Visible)owner.Invalidate();}
    internal void HideBackdrops(){if(header!=null&&header.Visible)header.Hide();if(body!=null&&body.Visible)body.Hide();}
    internal void Queue(Action render){
        if(!Active||queued||disposed||!owner.IsHandleCreated)return;
        queued=true;try{owner.BeginInvoke((Action)delegate{queued=false;if(Active&&!disposed&&owner.Visible)render();});}catch(InvalidOperationException){queued=false;}
    }
    internal void Present(Action<Graphics> paint,byte alpha=255){
        if(!Active||rendering||disposed||!owner.Visible||owner.Width<1||owner.Height<1)return;
        rendering=true;
        try{
            if(!Buffer(owner.Width,owner.Height)){Fail();return;}
            using(var g=Graphics.FromImage(bitmap)){g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;g.Clear(Color.Transparent);g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceOver;paint(g);}
            var position=new PointNative(owner.Left,owner.Top);var size=new SizeNative(owner.Width,owner.Height);var source=new PointNative(0,0);
            var blend=new Blend{Opacity=alpha,Alpha=1};
            if(!UpdateLayeredWindow(owner.Handle,IntPtr.Zero,ref position,ref size,dc,ref source,0,ref blend,2)){Fail();}
        }finally{rendering=false;}
    }
    internal void ValidatePaint(){if(owner.IsHandleCreated)ValidateRect(owner.Handle,IntPtr.Zero);}
    private void Fail(){Disable();if(!drawBackdrop){owner.Hide();return;}owner.Opacity=0.84;updateShape();owner.Invalidate();}
    public void Dispose(){if(disposed)return;disposed=true;Disable();}
}
