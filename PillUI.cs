using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class PillButton : Button {
    internal static readonly Color Ink=Color.FromArgb(15,15,17);
    internal static readonly Color Surface=Color.FromArgb(29,29,32);
    internal static readonly Color Edge=Color.FromArgb(62,62,68);
    internal static readonly Color White=Color.FromArgb(244,244,246);
    internal Color? FillColor, TextColor;
    bool hover, down, selected;
    internal bool Selected {get{return selected;} set{selected=value;Invalidate();}}
    internal PillButton() {
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; UseVisualStyleBackColor=false;
        BackColor=Ink; ForeColor=White; Cursor=Cursors.Hand;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;g.Clear(Parent==null?Ink:Parent.BackColor); g.SmoothingMode=SmoothingMode.AntiAlias;
        if(Width<3||Height<3)return;
        var r=new RectangleF(1,1,Width-2,Height-2);
        Color fill=FillColor??(selected?Color.FromArgb(225,225,230):down?Color.FromArgb(67,67,72):hover?Color.FromArgb(47,47,51):Surface);
        Color fg=TextColor??(selected?Ink:White);
        using(var path=Island.Round(r,r.Height/2))
        using(var brush=new SolidBrush(fill))
        using(var pen=new Pen(Focused?White:selected?Color.FromArgb(238,238,240):Edge)) {
            g.FillPath(brush,path);g.DrawPath(pen,path);
        }
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
        flags|=TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter;
        var textBounds=new Rectangle(Padding.Left+5,1,Math.Max(1,Width-Padding.Horizontal-10),Height-2);
        TextRenderer.DrawText(g,Text,Font,textBounds,Enabled?fg:selected?Ink:Color.Gray,flags);
    }
}
internal class PillWindow : Form {
    readonly FramePump fade;
    readonly Stopwatch animationClock=new Stopwatch();
    Point dragMouse,dragForm; bool dragging;
    internal PillWindow(string caption,Size size) {
        Text=caption; FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi; ClientSize=size; BackColor=PillButton.Ink; ForeColor=PillButton.White;
        Font=new Font("Segoe UI",10); DoubleBuffered=true; KeyPreview=true;
        Opacity=0.02;
        fade=new FramePump(this,delegate{Opacity=0.02+0.98*Island.Smooth(animationClock.Elapsed.TotalMilliseconds/180);if(Opacity>=1)fade.Stop();});
        Shown+=delegate{animationClock.Restart();fade.Start();};
        KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape){Close();e.Handled=true;}};
    }
    protected override void OnResize(EventArgs e) {
        base.OnResize(e);if(Width<2||Height<2)return;
        using(var path=Island.Round(new RectangleF(0,0,Width,Height),Math.Min(24,Height/2))) {
            var old=Region;Region=new Region(path);if(old!=null)old.Dispose();
        }
    }
    internal Label LabelAt(string text,int x,int y,int w,int h, bool muted=false) {
        var l=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,ForeColor=muted?Color.FromArgb(157,157,164):PillButton.White,AutoEllipsis=true};
        l.SetBounds(x,y,w,h);Controls.Add(l);return l;
    }
    internal PillButton Pill(string text,int x,int y,int w,int h,Action action,bool selected=false) {
        var button=new PillButton{Text=text,Selected=selected};button.SetBounds(x,y,w,h);
        button.Click+=delegate{action();};Controls.Add(button);return button;
    }
    internal void Header(string title,int width) {
        var label=LabelAt(title,20,13,width-100,44);label.Font=new Font(Font.FontFamily,15,FontStyle.Bold);
        label.MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left){dragging=true;dragMouse=Cursor.Position;dragForm=Location;label.Capture=true;}};
        label.MouseMove+=delegate{if(dragging){var p=Cursor.Position;Location=new Point(dragForm.X+p.X-dragMouse.X,dragForm.Y+p.Y-dragMouse.Y);}};
        label.MouseUp+=delegate{dragging=false;label.Capture=false;};
        label.MouseCaptureChanged+=delegate{dragging=false;};
        Pill("×",width-67,14,47,40,Close);
    }
    protected override void OnPaint(PaintEventArgs e) {base.OnPaint(e);if(Width<3||Height<3)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var path=Island.Round(new RectangleF(0.7f,0.7f,Width-1.4f,Height-1.4f),23))using(var pen=new Pen(PillButton.Edge))e.Graphics.DrawPath(pen,path);}
    protected override void Dispose(bool disposing) {if(disposing&&fade!=null)fade.Dispose();base.Dispose(disposing);}
}
internal sealed class PillNotice : PillWindow {
    private PillNotice(string title,string message):base(title,new Size(440,200)) {
        Header(title,440);LabelAt(message,20,61,400,72);Pill("OK",280,144,140,38,Close,true);
    }
    internal static void Show(string title,string message) {using(var dialog=new PillNotice(title,message))dialog.ShowDialog();}
}
