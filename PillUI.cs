using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// The glyphs are the installed Windows vector icon outlines, not bitmap assets.
internal static class SystemGlyph {
    internal const int Apps=0xe71d,Characters=0xe8c1,Moon=0xe708,VolumeDown=0xe993,Mute=0xe74f,VolumeUp=0xe995,
        Wifi=0xe701,Offline=0xe871,Ethernet=0xe839,Previous=0xe892,Next=0xe893,
        Play=0xe768,Pause=0xe769,More=0xe712,ChevronDown=0xe70d,ChevronUp=0xe70e;
    static readonly Dictionary<int,GraphicsPath> paths=new Dictionary<int,GraphicsPath>();
    static FontFamily family;
    static FontFamily Family(){
        if(family!=null)return family;
        foreach(string name in new[]{"Segoe Fluent Icons","Segoe MDL2 Assets"}){
            try{family=new FontFamily(name);return family;}catch(ArgumentException){}
        }
        family=new FontFamily("Segoe UI");return family;
    }
    static GraphicsPath Outline(int code){
        GraphicsPath p;if(paths.TryGetValue(code,out p))return p;
        p=new GraphicsPath();
        try{p.AddString(Char.ConvertFromUtf32(code),Family(),(int)FontStyle.Regular,100,new PointF(0,0),StringFormat.GenericTypographic);}
        catch(ArgumentException){}
        if(p.PointCount>0){
            RectangleF r=p.GetBounds();
            using(var m=new Matrix()){m.Translate(-r.X-r.Width/2,-r.Y-r.Height/2);p.Transform(m);}
        }
        paths[code]=p;return p;
    }
    internal static bool HasInk(int code){return Outline(code).PointCount>0;}
    internal static void Draw(Graphics g,int code,float x,float y,float width,float height,Color color){
        var p=Outline(code);if(p.PointCount==0)return;
        var r=p.GetBounds();if(r.Width<=0||r.Height<=0)return;
        var state=g.Save();
        g.TranslateTransform(x,y);float scale=Math.Min(width/r.Width,height/r.Height);g.ScaleTransform(scale,scale);
        using(var brush=new SolidBrush(color))g.FillPath(brush,p);
        g.Restore(state);
    }
    internal static int Battery(int percent,bool charging){
        if(percent<0)return 0xe996;
        int n=Math.Max(0,Math.Min(10,(int)Math.Round(percent/10.0,MidpointRounding.AwayFromZero)));
        if(charging)return n==10?0xea93:n==9?0xe83e:0xe85a+n;
        return n==10?0xe83f:0xe850+n;
    }
    internal static void Media(Graphics g,int action,float x,float y,float size,Color color){
        if(action==4){Draw(g,Play,x-size*.23f,y,size*.48f,size*.78f,color);Draw(g,Pause,x+size*.24f,y,size*.40f,size*.78f,color);return;}
        int code=action==0?VolumeDown:action==1?Mute:action==2?VolumeUp:action==3?Previous:Next;
        Draw(g,code,x,y,size,size,color);
    }
}
internal class PillButton : Button {
    internal static readonly Color Ink=Color.FromArgb(15,15,17);
    internal static readonly Color Surface=Color.FromArgb(29,29,32);
    internal static readonly Color Edge=Color.FromArgb(62,62,68);
    internal static readonly Color White=Color.FromArgb(244,244,246);
    internal Color? FillColor, TextColor;
    bool hover, down, selected;
    double hoverMotion,pressMotion,selectMotion;
    internal bool Selected {get{return selected;} set{if(selected==value)return;selected=value;AnimateState();}}
    internal PillButton() {
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; UseVisualStyleBackColor=false;
        BackColor=Ink; ForeColor=White; Cursor=Cursors.Hand;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    void AnimateState(){
        double a=hoverMotion,b=pressMotion,c=selectMotion,ha=hover?1:0,hb=down?1:0,hc=selected?1:0;
        UiMotion.Begin(this,this,down?85:150,t=>{double u=UiMotion.Out(t);hoverMotion=UiMotion.Mix(a,ha,u);pressMotion=UiMotion.Mix(b,hb,u);selectMotion=UiMotion.Mix(c,hc,u);Invalidate();});
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;AnimateState();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;AnimateState();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){down=true;AnimateState();}}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;AnimateState();}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(down&&!Capture){down=false;AnimateState();}}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void Dispose(bool disposing){if(disposing)UiMotion.Cancel(this);base.Dispose(disposing);}
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;g.Clear(Parent==null?Ink:Parent.BackColor); g.SmoothingMode=SmoothingMode.AntiAlias;
        if(Width<3||Height<3)return;
        float inset=(float)(1+pressMotion*1.6);var r=new RectangleF(inset,inset,Width-2*inset,Height-2*inset);
        if(r.Width<1||r.Height<1)return;
        bool flyout=Parent is QuickPanel;Color baseTint=Parent==null?Ink:Parent.BackColor;
        Color idle=flyout?UiMotion.Mix(baseTint,Color.White,.035):Surface;
        Color hovered=UiMotion.Mix(idle,Color.White,flyout ? .11 : .14);
        Color pressed=UiMotion.Mix(hovered,Color.White,.12);
        Color chosen=flyout?UiMotion.Mix(baseTint,Color.FromArgb(191,169,255),.30):Color.FromArgb(225,225,230);
        Color fill=FillColor??UiMotion.Mix(UiMotion.Mix(UiMotion.Mix(idle,hovered,hoverMotion),pressed,pressMotion),chosen,selectMotion);
        Color fg=TextColor??(flyout?White:UiMotion.Mix(White,Ink,selectMotion));
        Color rim=Focused?Color.FromArgb(190,190,200):UiMotion.Mix(flyout?UiMotion.Mix(baseTint,Color.White,.09):Edge,flyout?Color.FromArgb(170,148,235):Color.FromArgb(238,238,240),selectMotion);
        using(var path=Island.Round(r,r.Height/2))
        using(var brush=new SolidBrush(fill))
        using(var pen=new Pen(rim)) {
            g.FillPath(brush,path);if(!flyout||selectMotion>.005||hoverMotion>.005||pressMotion>.005||Focused||FillColor.HasValue)g.DrawPath(pen,path);
        }
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
        flags|=TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter;
        int iconWidth=Image==null?0:30;if(Image!=null)g.DrawImage(Image,new Rectangle(12,(Height-24)/2,24,24));
        var textBounds=new Rectangle(Padding.Left+5+iconWidth,1,Math.Max(1,Width-Padding.Horizontal-10-iconWidth),Height-2);
        TextRenderer.DrawText(g,Text,Font,textBounds,Enabled?fg:Color.Gray,flags);
    }
}
internal sealed class PillSlider : Control {
    readonly int min,max;int value;double displayValue;bool held;
    internal event Action<int> Changed;
    internal PillSlider(int min,int max,int value){this.min=min;this.max=max;this.value=Math.Max(min,Math.Min(max,value));displayValue=this.value;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);TabStop=true;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.Slider;}
    internal int Value{get{return value;}set{int n=Math.Max(min,Math.Min(max,value));if(n==this.value)return;this.value=n;if(held){UiMotion.Cancel(this);displayValue=n;Invalidate();}else{double old=displayValue;UiMotion.Begin(this,this,125,t=>{displayValue=UiMotion.Mix(old,n,UiMotion.Out(t));Invalidate();});}}}
    internal static int Map(int x,int width,int min,int max){double ratio=Math.Max(0.0,Math.Min(1.0,(x-8)/(double)Math.Max(1,width-16)));return min+(int)Math.Round((max-min)*ratio);}
    void SetUser(int n){int old=Value;Value=n;if(old!=Value&&Changed!=null)Changed(Value);}
    protected override bool IsInputKey(Keys key){return key==Keys.Left||key==Keys.Right||key==Keys.Home||key==Keys.End||base.IsInputKey(key);}
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Left)SetUser(Value-1);else if(e.KeyCode==Keys.Right)SetUser(Value+1);else if(e.KeyCode==Keys.Home)SetUser(min);else if(e.KeyCode==Keys.End)SetUser(max);else return;e.Handled=true;}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();held=true;Capture=true;SetUser(Map(e.X,Width,min,max));}}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(held)SetUser(Map(e.X,Width,min,max));}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);held=false;Capture=false;}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)held=false;}
    protected override void Dispose(bool disposing){if(disposing)UiMotion.Cancel(this);base.Dispose(disposing);}
    protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(Parent==null?PillButton.Ink:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;float w=Math.Max(1,Width-16),y=Height/2f,x=8+w*(float)(displayValue-min)/Math.Max(1f,max-min);
        using(var path=Island.Round(new RectangleF(8,y-4,w,8),4))using(var b=new SolidBrush(PillButton.Edge))g.FillPath(b,path);
        if(x>8)using(var path=Island.Round(new RectangleF(8,y-4,x-8,8),4))using(var b=new SolidBrush(Parent is QuickPanel?PillButton.White:Color.FromArgb(188,163,255)))g.FillPath(b,path);
        using(var b=new SolidBrush(PillButton.White))g.FillEllipse(b,x-6,y-6,12,12);
        if(Focused)using(var p=new Pen(Color.FromArgb(188,163,255)))g.DrawEllipse(p,x-7,y-7,14,14);
    }
}
internal sealed class PillChoice:PillButton {
    internal readonly List<object> Items=new List<object>();int index=-1;
    internal event EventHandler SelectedIndexChanged;
    internal object SelectedItem{get{return index>=0&&index<Items.Count?Items[index]:null;}}
    internal int SelectedIndex{get{return index;}set{int n=value>=0&&value<Items.Count?value:-1;if(n==index)return;index=n;Text=SelectedItem==null?"Select ›":SelectedItem.ToString()+"  ⌄";if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);}}
    internal PillChoice(){Click+=delegate{Choose();};TextAlign=ContentAlignment.MiddleLeft;Padding=new Padding(8,0,8,0);}
    void Choose(){
        int chosen=-1,page=Math.Max(0,index/7);var anchor=PointToScreen(new Point(Width/2,Height/2));
        using(var dialog=new QuickPanel("Language",new Size(300,416),anchor)){
            dialog.Attach(RectangleToScreen(ClientRectangle),AppearanceSettings.Load());
            var rows=new PillButton[7];Action update=delegate{for(int j=0;j<rows.Length;j++){int pos=page*7+j;rows[j].Visible=pos<Items.Count;if(pos<Items.Count){rows[j].Text=Items[pos].ToString();rows[j].Selected=pos==index;}}};
            for(int j=0;j<rows.Length;j++){int slot=j;rows[j]=dialog.Pill("",18,62+j*43,264,38,delegate{chosen=page*7+slot;dialog.DialogResult=DialogResult.OK;});}
            dialog.Pill("‹",18,370,125,34,delegate{page=Math.Max(0,page-1);update();});dialog.Pill("›",157,370,125,34,delegate{if((page+1)*7<Items.Count)page++;update();});
            update();if(dialog.ShowDialog(FindForm())==DialogResult.OK&&chosen>=0)SelectedIndex=chosen;
        }
    }
}
internal sealed class PillTextBox:TextBox {
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);
    Track track;
    int count=1,first,visibleLines=1;
    Rectangle frame;
    internal PillTextBox(){ScrollBars=ScrollBars.None;}
    internal void Attach(Control parent,int x,int y,int w,int h){
        track=new Track(this);parent.Controls.Add(this);parent.Controls.Add(track);SetFrame(x,y,w,h);
    }
    internal void SetFrame(int x,int y,int w,int h){frame=new Rectangle(x,y,w,h);SetBounds(x,y,Math.Max(1,w-13),h);if(track!=null){track.SetBounds(x+w-11,y,10,h);track.BackColor=BackColor;UpdateTrack();}}
    void UpdateTrack(){if(track==null||!IsHandleCreated)return;int n=Math.Max(1,SendMessage(Handle,0xBA,IntPtr.Zero,IntPtr.Zero).ToInt32());int f=Math.Max(0,SendMessage(Handle,0xCE,IntPtr.Zero,IntPtr.Zero).ToInt32());int v=Math.Max(1,(Height-3)/Math.Max(1,Font.Height));if(n==count&&f==first&&v==visibleLines)return;count=n;first=f;visibleLines=v;track.Invalidate();}
    void ScrollTo(int line){if(!IsHandleCreated)return;UpdateTrack();int delta=Math.Max(0,Math.Min(Math.Max(0,count-visibleLines),line))-first;if(delta!=0)SendMessage(Handle,0xB6,IntPtr.Zero,new IntPtr(delta));UpdateTrack();}
    protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);UpdateTrack();}
    protected override void OnMouseWheel(MouseEventArgs e){ScrollTo(first-3*Math.Sign(e.Delta));}
    protected override void WndProc(ref Message m){base.WndProc(ref m);if(m.Msg==0x0F||m.Msg==0x115||m.Msg==0x101||m.Msg==0x0202||m.Msg==0x020A)UpdateTrack();}
    protected override void Dispose(bool disposing){if(disposing&&track!=null){track.Dispose();track=null;}base.Dispose(disposing);}
    sealed class Track:Control{
        readonly PillTextBox owner;bool dragging;
        internal Track(PillTextBox owner){this.owner=owner;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);Cursor=Cursors.Hand;TabStop=false;}
        protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(BackColor);if(owner.count<=owner.visibleLines||Height<8)return;g.SmoothingMode=SmoothingMode.AntiAlias;float h=Math.Max(15,Height*owner.visibleLines/(float)owner.count),y=(Height-h)*owner.first/Math.Max(1,owner.count-owner.visibleLines);
            using(var path=Island.Round(new RectangleF(3,0,4,Height),2))using(var b=new SolidBrush(PillButton.Surface))g.FillPath(b,path);
            using(var path=Island.Round(new RectangleF(2,y,6,h),3))using(var b=new SolidBrush(Color.FromArgb(134,126,150)))g.FillPath(b,path);
        }
        void MoveTo(int y){owner.ScrollTo((int)Math.Round((owner.count-owner.visibleLines)*Math.Max(0,Math.Min(1,y/(double)Math.Max(1,Height)))));}
        protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){dragging=true;Capture=true;MoveTo(e.Y);}}
        protected override void OnMouseMove(MouseEventArgs e){if(dragging)MoveTo(e.Y);}
        protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;}
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)dragging=false;base.OnMouseCaptureChanged(e);}
        protected override void OnMouseWheel(MouseEventArgs e){owner.ScrollTo(owner.first-3*Math.Sign(e.Delta));}
    }
}
internal class PillWindow : Form {
    Point dragMouse,dragForm; bool dragging;
    int shapeWidth,shapeHeight;float shapeRadius;
    readonly object windowMotion=new object();Point resting;bool uiReady,transition,closingMotion,applyingMotion;int visibilityRevision;
    internal PillWindow(string caption,Size size) {
        Text=caption; FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.CenterScreen;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        AutoScaleMode=AutoScaleMode.Dpi; ClientSize=size; BackColor=PillButton.Ink; ForeColor=PillButton.White;
        Font=new Font("Segoe UI",10); DoubleBuffered=true; KeyPreview=true;
        Opacity=.98;uiReady=true;
        KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape){Dismiss();e.Handled=true;}};
    }
    protected virtual float WindowRadius{get{return 24;}}
    // Keep a single WS_EX_LAYERED HWND throughout its lifetime. Never toggle
    // native DWM acrylic under WinForms child windows or fade down to zero.
    const double PreparedOpacity=.02;
    protected virtual double RestOpacity{get{return .98;}}
    protected virtual int EntryOffset{get{return -12;}}
    protected virtual int EntryOffsetX{get{return 0;}}
    protected virtual int EntryDuration{get{return 220;}}
    protected override void SetVisibleCore(bool value){
        if(uiReady&&value&&!Visible)Opacity=PreparedOpacity;
        base.SetVisibleCore(value);
    }
    protected override void OnVisibleChanged(EventArgs e){
        base.OnVisibleChanged(e);if(!uiReady)return;int generation=++visibilityRevision;
        if(Visible&&IsHandleCreated){try{BeginInvoke((Action)delegate{if(generation==visibilityRevision&&Visible&&!IsDisposed&&!closingMotion)BeginOpen();});}catch(InvalidOperationException){}}
        else{UiMotion.Cancel(windowMotion);if(transition&&!closingMotion&&!IsDisposed){applyingMotion=true;try{Location=resting;}finally{applyingMotion=false;}}transition=false;closingMotion=false;}
    }
    void BeginOpen(){
        resting=Location;int dy=EntryOffset,dx=EntryOffsetX;double target=RestOpacity,start=PreparedOpacity;transition=true;closingMotion=false;
        Invalidate(true);Update(); // paint the entire layered surface before raising opacity
        UiMotion.Begin(this,windowMotion,EntryDuration,t=>{double u=UiMotion.Out(t);ApplyVisual(new Point(resting.X+(int)Math.Round(dx*(1-u)),resting.Y+(int)Math.Round(dy*(1-u))),UiMotion.Mix(start,target,u));},delegate{transition=false;});
    }
    void ApplyVisual(Point pos,double alpha){
        applyingMotion=true;try{if(Location!=pos)Location=pos;if(Math.Abs(Opacity-alpha)>.002)Opacity=alpha;}finally{applyingMotion=false;}
    }
    protected override void OnLocationChanged(EventArgs e){
        base.OnLocationChanged(e);if(transition&&!applyingMotion&&!closingMotion){UiMotion.Cancel(windowMotion);transition=false;resting=Location;Opacity=RestOpacity;}
    }
    internal void Dismiss(){
        if(IsDisposed||closingMotion)return;
        if(!Visible||!IsHandleCreated){Close();return;}
        UiMotion.Cancel(windowMotion);Point start=Location;double alpha=Opacity;int dy=EntryOffset/2,dx=EntryOffsetX;transition=true;closingMotion=true;
        UiMotion.Begin(this,windowMotion,EntryOffsetX!=0?250:145,t=>{double u=UiMotion.In(t);ApplyVisual(new Point(start.X+(int)Math.Round(dx*u),start.Y+(int)Math.Round(dy*u)),UiMotion.Mix(alpha,PreparedOpacity,u));},delegate{transition=false;Close();});
    }
    protected override void Dispose(bool disposing){if(disposing)UiMotion.Cancel(windowMotion);base.Dispose(disposing);}

    protected override void OnResize(EventArgs e){base.OnResize(e);ApplyWindowShape();Invalidate(true);}
    // Resize invalidates the entire backing surface, not just newly exposed strips.
    internal void PresentResize(Size size){if(ClientSize==size)return;ClientSize=size;Invalidate(true);if(Visible&&IsHandleCreated)Update();}
    protected void ApplyWindowShape(){
        if(Width<2||Height<2)return;float r=Math.Min(WindowRadius,Height/2f);
        if(Region!=null&&shapeWidth==Width&&shapeHeight==Height&&shapeRadius==r)return;
        using(var path=Island.Round(new RectangleF(0,0,Width,Height),r)){
            var old=Region;Region=new Region(path);if(old!=null)old.Dispose();
        }
        shapeWidth=Width;shapeHeight=Height;shapeRadius=r;
    }
    internal Label LabelAt(string text,int x,int y,int w,int h, bool muted=false) {
        var l=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,ForeColor=muted?Color.FromArgb(157,157,164):PillButton.White,AutoEllipsis=true};
        l.SetBounds(x,y,w,h);Controls.Add(l);return l;
    }
    internal PillButton Pill(string text,int x,int y,int w,int h,Action action,bool selected=false) {
        var button=new PillButton{Text=text,Selected=selected};button.SetBounds(x,y,w,h);
        button.Click+=delegate{action();};Controls.Add(button);return button;
    }
    internal PillSlider Slider(int x,int y,int w,int h,int min,int max,int value,Action<int> change){
        var slider=new PillSlider(min,max,value);slider.SetBounds(x,y,w,h);slider.Changed+=change;Controls.Add(slider);return slider;
    }
    internal void Header(string title,int width) {
        var label=LabelAt(title,20,13,width-100,44);label.Font=new Font(Font.FontFamily,15,FontStyle.Bold);
        label.MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left){dragging=true;dragMouse=Cursor.Position;dragForm=Location;label.Capture=true;}};
        label.MouseMove+=delegate{if(dragging){var p=Cursor.Position;Location=new Point(dragForm.X+p.X-dragMouse.X,dragForm.Y+p.Y-dragMouse.Y);}};
        label.MouseUp+=delegate{dragging=false;label.Capture=false;};
        label.MouseCaptureChanged+=delegate{dragging=false;};
        Pill("×",width-67,14,47,40,Dismiss);
    }
    protected override void OnPaint(PaintEventArgs e) {base.OnPaint(e);if(Width<3||Height<3)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var path=Island.Round(new RectangleF(0.7f,0.7f,Width-1.4f,Height-1.4f),23))using(var pen=new Pen(PillButton.Edge))e.Graphics.DrawPath(pen,path);}
}
internal sealed class PillNotice : PillWindow {
    private PillNotice(string title,string message):base(title,new Size(440,200)) {
        Header(title,440);LabelAt(message,20,61,400,72);Pill("OK",280,144,140,38,Close,true);
    }
    internal static void Show(string title,string message) {using(var dialog=new PillNotice(title,message))dialog.ShowDialog();}
}
