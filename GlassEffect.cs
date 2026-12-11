using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Only applies a system compositor material to upyay-owned top-level windows.
// The fallback is ordinary translucent tint, not a software blur.
internal static class GlassEffect {
    [StructLayout(LayoutKind.Sequential)] struct Margins { public int Left,Right,Top,Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left,Top,Right,Bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
    [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int index);
    [DllImport("user32.dll")] static extern int FillRect(IntPtr hdc,ref NativeRect rect,IntPtr brush);
    internal static bool Apply(Form window,bool requested,int opacity){
        // Native system backdrops and layered whole-window opacity cannot be combined.
        if(requested){
            window.Opacity=1;window.AllowTransparency=false;
            try{
                IntPtr hwnd=window.Handle;
                int dark=1,acrylic=3;
                DwmSetWindowAttribute(hwnd,20,ref dark,4);
                var margins=new Margins{Left=-1,Right=-1,Top=-1,Bottom=-1};
                int frame=DwmExtendFrameIntoClientArea(hwnd,ref margins);
                int material=DwmSetWindowAttribute(hwnd,38,ref acrylic,4);
                if(frame==0&&material==0)return true;
            }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        if(window.IsHandleCreated){
            try{
                int none=1;var margins=new Margins();
                DwmSetWindowAttribute(window.Handle,38,ref none,4);
                DwmExtendFrameIntoClientArea(window.Handle,ref margins);
            }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        window.Opacity=(requested?Math.Min(opacity,84):opacity)/100.0;
        return false;
    }
    // Clear the extended client frame using a GDI black brush (zero-alpha black).
    // Foreground graphics are drawn afterwards; do not paint an opaque full-panel fill.
    internal static void Clear(Graphics graphics,Rectangle area){
        IntPtr dc=graphics.GetHdc();
        try{
            var rect=new NativeRect{Left=area.Left,Top=area.Top,Right=area.Right,Bottom=area.Bottom};
            FillRect(dc,ref rect,GetStockObject(4));
        }finally{graphics.ReleaseHdc(dc);}
    }
    internal static Color Rim(Color configured){return Color.FromArgb(Math.Max((int)configured.R,100),Math.Max((int)configured.G,100),Math.Max((int)configured.B,108));}
}
