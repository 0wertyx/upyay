using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal static class DisplayCadence {
    [DllImport("gdi32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateDC(string driver,string device,string output,IntPtr init);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc,int index);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    internal static int RefreshRate(Screen screen) {
        IntPtr dc=CreateDC("DISPLAY",screen.DeviceName,null,IntPtr.Zero);
        if(dc==IntPtr.Zero) return 60;
        try { int hz=GetDeviceCaps(dc,116); return hz>=24&&hz<=500?hz:60; }
        finally { DeleteDC(dc); }
    }
    internal static double PeriodMilliseconds(int hz) { return 1000.0/Math.Max(1,hz); }
}

// Active-only high-resolution waitable timer. One outstanding UI frame at most;
// rate is a target, not a guarantee of compositor presentation.
internal sealed class FramePump : IDisposable {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWaitableTimerEx(IntPtr attributes,string name,uint flags,uint access);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);
    readonly Control owner;
    readonly Action tick;
    readonly AutoResetEvent changed=new AutoResetEvent(false);
    readonly Thread worker;
    volatile bool disposed, running;
    volatile int hz=60;
    int pending;
    internal FramePump(Control owner, Action tick) {
        this.owner=owner; this.tick=tick;
        worker=new Thread(Run){IsBackground=true,Name="upyay animation"};
        worker.Start();
    }
    internal void Start() { Start(DisplayCadence.RefreshRate(Screen.FromControl(owner))); }
    internal void Start(int refreshRate) {
        refreshRate=Math.Max(24,Math.Min(500,refreshRate));
        if(running&&hz==refreshRate)return;
        hz=refreshRate; running=true; changed.Set();
    }
    internal void Stop() { if(running){running=false;changed.Set();} }
    internal bool Running {get{return running;}}
    private void Run() {
        EventWaitHandle timer=null;
        try {
            IntPtr handle=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x00100002u);
            if(handle!=IntPtr.Zero) {
                timer=new EventWaitHandle(false,EventResetMode.AutoReset);
                var oldHandle=timer.SafeWaitHandle;
                timer.SafeWaitHandle=new SafeWaitHandle(handle,true);
                oldHandle.Dispose();
            }
            WaitHandle[] handles=timer==null?null:new WaitHandle[]{changed,timer};
            double next=0;
            int lastHz=0;
            while(!disposed) {
                if(!running) { next=0; changed.WaitOne(); continue; }
                int rate=hz;
                double period=(double)Stopwatch.Frequency/rate;
                double now=Stopwatch.GetTimestamp();
                if(next==0||rate!=lastHz||next<now-period) next=now+period;
                lastHz=rate;
                double remaining=Math.Max(0,next-now);
                bool elapsed;
                long due=-Math.Max(1L,(long)Math.Ceiling(remaining*10000000.0/Stopwatch.Frequency));
                if(timer!=null && SetWaitableTimer(timer.SafeWaitHandle.DangerousGetHandle(),ref due,0,IntPtr.Zero,IntPtr.Zero,false))
                    elapsed=WaitHandle.WaitAny(handles)==1;
                else elapsed=!changed.WaitOne(Math.Max(1,(int)Math.Ceiling(remaining*1000.0/Stopwatch.Frequency)));
                if(!elapsed) { next=0; continue; }
                next+=period;
                double fired=Stopwatch.GetTimestamp();if(next<=fired)next=fired+period;
                if(disposed||!running||Interlocked.Exchange(ref pending,1)!=0)continue;
                try {
                    owner.BeginInvoke((Action)delegate {
                        try { if(!disposed&&running&&!owner.IsDisposed) tick(); }
                        finally { Interlocked.Exchange(ref pending,0); }
                    });
                } catch(InvalidOperationException) { Interlocked.Exchange(ref pending,0); }
            }
        } finally { if(timer!=null)timer.Dispose(); }
    }
    public void Dispose() {
        if(disposed)return;
        disposed=true;running=false;changed.Set();
        worker.Join();changed.Dispose();
    }
}
