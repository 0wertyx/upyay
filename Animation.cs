using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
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

// One shared active-only UI scheduler for menu entrances, dismissals and
// control feedback. No timer/thread per button and no work while idle.
internal static class UiMotion {
    sealed class Job {
        internal Control Owner;internal object Key;internal long Started;
        internal int Duration;internal Action<double> Frame;internal Action Done;
    }
    static readonly Dictionary<object,Job> jobs=new Dictionary<object,Job>();
    static readonly List<Job> scratch=new List<Job>();
    static Control dispatcher;
    static FramePump pump;
    static int hz;static string lastDisplay;
    static bool shuttingDown;
    internal static double Clamp(double t){return Math.Max(0,Math.Min(1,t));}
    internal static double Out(double t){t=1-Clamp(t);return 1-t*t*t;}
    internal static double In(double t){t=Clamp(t);return t*t;}
    internal static double Mix(double from,double to,double t){return from+(to-from)*Clamp(t);}
    internal static Color Mix(Color a,Color b,double t){
        return Color.FromArgb((int)Math.Round(Mix(a.A,b.A,t)),(int)Math.Round(Mix(a.R,b.R,t)),(int)Math.Round(Mix(a.G,b.G,t)),(int)Math.Round(Mix(a.B,b.B,t)));
    }
    static void Ensure(){
        if(pump!=null)return;
        dispatcher=new Control();var handle=dispatcher.Handle;
        pump=new FramePump(dispatcher,Tick);
        Application.ApplicationExit+=delegate{
            shuttingDown=true;jobs.Clear();if(pump!=null){pump.Dispose();pump=null;}
            if(dispatcher!=null){dispatcher.Dispose();dispatcher=null;}
        };
    }
    internal static void Begin(Control owner,object key,int duration,Action<double> frame,Action done=null){
        if(shuttingDown||owner==null||owner.IsDisposed||owner.Disposing){Cancel(key);return;}
        if(!owner.Visible||!owner.IsHandleCreated){Cancel(key);frame(1);if(done!=null)done();return;}
        Ensure();
        var job=new Job{Owner=owner,Key=key,Started=Stopwatch.GetTimestamp(),Duration=Math.Max(1,duration),Frame=frame,Done=done};
        jobs[key]=job;frame(0);
        var screen=Screen.FromControl(owner);bool idle=!pump.Running;
        if(idle||screen.DeviceName!=lastDisplay){int target=DisplayCadence.RefreshRate(screen);lastDisplay=screen.DeviceName;if(idle||target>hz){hz=target;pump.Start(hz);}}
    }
    internal static void Cancel(object key){jobs.Remove(key);if(jobs.Count==0&&pump!=null)pump.Stop();}
    static void Tick(){
        if(shuttingDown)return;long now=Stopwatch.GetTimestamp();
        scratch.Clear();scratch.AddRange(jobs.Values);
        foreach(var job in scratch){
            Job current;if(!jobs.TryGetValue(job.Key,out current)||!Object.ReferenceEquals(current,job))continue;
            if(job.Owner.IsDisposed||job.Owner.Disposing||!job.Owner.IsHandleCreated||!job.Owner.Visible){jobs.Remove(job.Key);continue;}
            double t=Clamp((now-job.Started)*1000.0/Stopwatch.Frequency/job.Duration);
            job.Frame(t);
            if(t>=1&&jobs.TryGetValue(job.Key,out current)&&Object.ReferenceEquals(current,job)){
                jobs.Remove(job.Key);if(job.Done!=null)job.Done();
            }
        }
        scratch.Clear();if(jobs.Count==0&&pump!=null)pump.Stop();
    }
}


// The floating island contracts about its own center while easing into the screen edge.
// Geometry is pure so animation, hit-testing and glass bounds agree at any DPI.
internal static class IslandReveal {
    internal static byte Alpha(double amount){amount=UiMotion.Clamp(amount);return (byte)Math.Round(255*amount*amount*(3-2*amount));}
    internal static Rectangle Frame(Rectangle full,int screenTop,double amount){
        amount=Math.Max(0,Math.Min(1,amount));
        if(amount>=1)return full;
        double factor=.30+.70*(1-Math.Pow(1-amount,1.55));
        int w=Math.Max(3,(int)Math.Round(full.Width*factor)),h=Math.Max(3,(int)Math.Round(full.Height*factor));
        int gap=full.Top-screenTop;
        int y=screenTop+(int)Math.Round(gap*amount-(h+3)*Math.Pow(1-amount,1.7));
        return new Rectangle(full.Left+(full.Width-w)/2,y,w,h);
    }
}
