using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Forms;

internal sealed class TranslationLanguage {
    internal readonly string Code,Name;
    internal TranslationLanguage(string code,string name){Code=code;Name=name;}
    public override string ToString(){return Name;}
}
internal static class TranslationService {
    internal static readonly TranslationLanguage[] Languages={
        new TranslationLanguage("auto","Auto detect"),new TranslationLanguage("en","English"),new TranslationLanguage("ru","Russian"),
        new TranslationLanguage("pl","Polish"),new TranslationLanguage("uk","Ukrainian"),new TranslationLanguage("de","German"),
        new TranslationLanguage("fr","French"),new TranslationLanguage("es","Spanish"),new TranslationLanguage("ja","Japanese"),
        new TranslationLanguage("ko","Korean"),new TranslationLanguage("zh-CN","Chinese"),new TranslationLanguage("it","Italian"),
        new TranslationLanguage("pt","Portuguese"),new TranslationLanguage("tr","Turkish"),new TranslationLanguage("ar","Arabic")
    };
    static readonly HttpClient online=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(15)};
    static Dictionary<string,object> Parse(string s){return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(s);}
    static Dictionary<string,object> Object(Dictionary<string,object> value,string key){
        object found;return value!=null&&value.TryGetValue(key,out found)?found as Dictionary<string,object>:null;
    }
    static string Value(Dictionary<string,object> value,string key){
        object found;return value!=null&&value.TryGetValue(key,out found)&&found!=null?Convert.ToString(found):null;
    }
    internal static string ParseOnline(string json){
        var response=Parse(json);string status=Value(response,"responseStatus");
        if(status!="200")throw new InvalidOperationException("Online translation refused the request or reached its usage limit.");
        string text=Value(Object(response,"responseData"),"translatedText");
        if(String.IsNullOrWhiteSpace(text))throw new InvalidOperationException("The online service returned no translation.");
        return WebUtility.HtmlDecode(text);
    }
    // MyMemory requires an explicit language pair. Auto is a best-effort local language guess.
    internal static string Detect(string text){
        string s=text.ToLowerInvariant();
        if(Regex.IsMatch(s,@"[\u3040-\u30ff]"))return "ja";
        if(Regex.IsMatch(s,@"[\uac00-\ud7af]"))return "ko";
        if(Regex.IsMatch(s,@"[\u4e00-\u9fff]"))return "zh-CN";
        if(Regex.IsMatch(s,@"[\u0600-\u06ff]"))return "ar";
        if(Regex.IsMatch(s,@"[\u0400-\u052f]"))return Regex.IsMatch(s,"[іїєґ]")||Regex.IsMatch(s,@"\b(це|що|він|вона|дякую)\b")?"uk":"ru";
        if(Regex.IsMatch(s,"[ąćęłńóśźż]"))return "pl";
        if(Regex.IsMatch(s,"[ğış]"))return "tr";
        if(Regex.IsMatch(s,"[äöüß]"))return "de";
        if(Regex.IsMatch(s,"[ñ¿¡]"))return "es";
        if(Regex.IsMatch(s,"[ãõ]"))return "pt";
        string[][] words={
            new[]{"pl","jest","nie","się","oraz","czy","tego","dla","mam","jak","ale","bardzo","moje","twoje"},
            new[]{"de","und","nicht","ist","ich","der","die","das","ein","eine","mit","auch","haben"},
            new[]{"fr","bonjour","avec","vous","nous","dans","sont","pour","mais","une","les","est"},
            new[]{"es","hola","que","los","las","una","pero","para","este","gracias","como"},
            new[]{"it","ciao","sono","che","della","delle","grazie","una","per","questo"},
            new[]{"pt","você","não","uma","obrigado","para","com","isso","também","são"},
            new[]{"tr","bir","ve","için","değil","merhaba","çok","ben","bu"},
            new[]{"en","the","and","you","are","is","this","that","with","for","your","have","hello","not"}
        };
        int best=0;string answer="en";foreach(var list in words){
            int score=0;for(int n=1;n<list.Length;n++)if(Regex.IsMatch(s,@"\b"+Regex.Escape(list[n])+@"\b"))score++;
            if(score>best||(score==best&&list[0]=="en")){best=score;answer=list[0];}
        }
        return answer;
    }
    internal static List<string> Chunks(string text){
        var chunks=new List<string>();int idx=0;
        while(idx<text.Length){
            int end=idx,used=0,lastSpace=-1;
            while(end<text.Length){
                int len=Char.IsHighSurrogate(text[end])&&end+1<text.Length&&Char.IsLowSurrogate(text[end+1])?2:1;
                int bytes=Encoding.UTF8.GetByteCount(text.Substring(end,len));
                if(used+bytes>500)break;
                used+=bytes;end+=len;if(Char.IsWhiteSpace(text[end-1]))lastSpace=end;
            }
            if(end<text.Length&&lastSpace>idx&&lastSpace>idx+(end-idx)/2)end=lastSpace;
            if(end==idx)break;chunks.Add(text.Substring(idx,end-idx));idx=end;
        }
        return chunks;
    }
    internal static string NormalizeStyledText(string text){
        var b=new StringBuilder(text.Length);
        for(int i=0;i<text.Length;i++){
            int length=Char.IsHighSurrogate(text[i])&&i+1<text.Length&&Char.IsLowSurrogate(text[i+1])?2:1;
            int code=length==2?Char.ConvertToUtf32(text,i):text[i];
            string value=text.Substring(i,length);
            // Compatibility mathematical bold/italic Latin and Greek letters, not ordinary punctuation.
            b.Append(code>=0x1d400&&code<=0x1d7ff?value.Normalize(NormalizationForm.FormKC):value);i+=length-1;
        }
        return b.ToString();
    }
    internal static async Task<string> Online(string text,TranslationLanguage from,TranslationLanguage to,CancellationToken token){
        text=NormalizeStyledText(text);
        string source=from.Code=="auto"?Detect(text):from.Code;
        if(source==to.Code)return text;
        var translated=new StringBuilder();
        foreach(string raw in Chunks(text)){
            token.ThrowIfCancellationRequested();string part=raw.Trim();
            if(part.Length==0){translated.Append(raw);continue;}
            int start=raw.IndexOf(part,StringComparison.Ordinal);
            if(start>0)translated.Append(raw.Substring(0,start));
            string uri="https://api.mymemory.translated.net/get?q="+Uri.EscapeDataString(part)+"&langpair="+Uri.EscapeDataString(source+"|"+to.Code);
            using(var response=await online.GetAsync(uri,token).ConfigureAwait(false)){
                response.EnsureSuccessStatusCode();translated.Append(ParseOnline(await response.Content.ReadAsStringAsync().ConfigureAwait(false)));
            }
            int end=start+part.Length;if(end<raw.Length)translated.Append(raw.Substring(end));
        }
        return translated.ToString();
    }
}
internal sealed class SelectedText {
    internal string Text;internal Rectangle Bounds;internal bool TooLong;internal int Fit;
}
internal static class ForegroundSelection {
    internal const int Limit=8000;
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flag);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    internal static bool External(IntPtr hwnd){uint pid;return hwnd!=IntPtr.Zero&&GetWindowThreadProcessId(hwnd,out pid)!=0&&pid!=GetCurrentProcessId();}
    static IntPtr Root(IntPtr hwnd){if(hwnd==IntPtr.Zero)return hwnd;IntPtr root=GetAncestor(hwnd,2);return root==IntPtr.Zero?hwnd:root;}
    internal static bool AtForeground(IntPtr hwnd,Point point){return External(hwnd)&&Root(WindowFromPoint(point))==Root(hwnd);}
    // Only ranges explicitly selected in the foreground app are eligible.
    internal static bool GestureMatches(Rectangle rect,Point start,Point end,bool fallback){
        if(rect.IsEmpty)return false;
        int low=Math.Min(start.Y,end.Y),high=Math.Max(start.Y,end.Y);
        if(rect.Top<low-32||rect.Bottom>high+32)return false;
        var near=rect;near.Inflate(fallback?22:35,fallback?18:24);
        if(!near.Contains(start)||!near.Contains(end))return false;
        if(fallback&&(rect.Height>200||rect.Width>1200))return false;
        if(Math.Abs(start.Y-end.Y)<22){
            int span=Math.Abs(start.X-end.X);
            if(rect.Width>Math.Max(180,span+95))return false;
        }
        return true;
    }
    internal static int FitScore(Rectangle rect,Point start,Point end){
        int dy=Math.Abs(start.Y-end.Y),dx=Math.Abs(start.X-end.X);
        int vertical=Math.Max(0,rect.Height-dy-24);
        int horizontal=dy<22?Math.Max(0,rect.Width-dx-26):0;
        return vertical*4+horizontal;
    }
    internal static SelectedText Better(SelectedText a,SelectedText b){
        if(a==null)return b;if(b==null)return a;
        if(Math.Abs(a.Fit-b.Fit)>35)return a.Fit<b.Fit?a:b;
        if(a.TooLong!=b.TooLong)return a.TooLong?b:a;
        if(a.Text.Length!=b.Text.Length)return a.Text.Length>b.Text.Length?a:b;
        return a;
    }
    static Rectangle Rect(System.Windows.Rect rect){
        if(rect.IsEmpty||Double.IsNaN(rect.X)||Double.IsNaN(rect.Y)||Double.IsInfinity(rect.X)||Double.IsInfinity(rect.Y)||rect.Width<=0||rect.Height<=0||Double.IsInfinity(rect.Width)||Double.IsInfinity(rect.Height))return Rectangle.Empty;
        return Rectangle.FromLTRB((int)Math.Floor(rect.Left),(int)Math.Floor(rect.Top),(int)Math.Ceiling(rect.Right),(int)Math.Ceiling(rect.Bottom));
    }
    static bool PasswordChain(AutomationElement element){
        for(int n=0;element!=null&&n<32;n++){if(element.Current.IsPassword)return true;element=TreeWalker.RawViewWalker.GetParent(element);}
        return false;
    }
    static bool ContainsInteractiveControl(System.Windows.Automation.Text.TextPatternRange range){
        try{
            foreach(var child in range.GetChildren()){
                var kind=child.Current.ControlType;
                if(kind==ControlType.Button||kind==ControlType.MenuItem||kind==ControlType.ToolBar||kind==ControlType.CheckBox||kind==ControlType.RadioButton||kind==ControlType.ComboBox)return true;
            }
        }catch(ElementNotAvailableException){return true;}catch(InvalidOperationException){return true;}catch(COMException){return true;}
        return false;
    }
    static SelectedText ReadProvider(AutomationElement current,Point start,Point end){
        try{
            object raw;if(!current.TryGetCurrentPattern(TextPattern.Pattern,out raw))return null;
            var ranges=((TextPattern)raw).GetSelection();if(ranges==null)return null;
            var text=new StringBuilder();Rectangle union=Rectangle.Empty;bool tooLong=false,fallback=false;
            foreach(var range in ranges){
                string part=range.GetText(Limit+1);if(String.IsNullOrWhiteSpace(part))continue;
                if(ContainsInteractiveControl(range))return null;
                part=part.Replace("\uFFFC","");if(String.IsNullOrWhiteSpace(part))continue;
                Rectangle bounds=Rectangle.Empty;
                try{foreach(var rawRect in range.GetBoundingRectangles()){var r=Rect(rawRect);if(!r.IsEmpty)bounds=bounds.IsEmpty?r:Rectangle.Union(bounds,r);}}
                catch(InvalidOperationException){}catch(COMException){}
                // Inline formatting providers can omit line rectangles; use only the selected range's narrow enclosing element.
                if(bounds.IsEmpty){
                    try{
                        var enclosing=range.GetEnclosingElement();
                        if(enclosing!=null&&!enclosing.Current.IsOffscreen&&!PasswordChain(enclosing)){
                            var candidate=Rect(enclosing.Current.BoundingRectangle);
                            if(GestureMatches(candidate,start,end,true)){bounds=candidate;fallback=true;}
                        }
                    }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
                }
                if(bounds.IsEmpty)continue;
                if(bounds.Top<Math.Min(start.Y,end.Y)-32||bounds.Bottom>Math.Max(start.Y,end.Y)+32)return null;
                if(part.Length>Limit||text.Length+part.Length+(text.Length>0?2:0)>Limit)tooLong=true;
                else{if(text.Length>0)text.AppendLine();text.Append(part);}
                union=union.IsEmpty?bounds:Rectangle.Union(union,bounds);
            }
            if((!tooLong&&text.Length==0)||!GestureMatches(union,start,end,fallback))return null;
            return new SelectedText{Text=text.ToString().Trim(),Bounds=union,TooLong=tooLong,Fit=FitScore(union,start,end)};
        }catch(ElementNotAvailableException){return null;}catch(InvalidOperationException){return null;}catch(COMException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    static SelectedText ReadElement(AutomationElement element,IntPtr hwnd,Point start,Point end,HashSet<AutomationElement> visited){
        try{
            var chain=new List<AutomationElement>();bool belongs=false;
            for(int n=0;element!=null&&n<32;n++){
                if(element.Current.IsPassword)return null;
                int native=element.Current.NativeWindowHandle;
                if(native!=0&&Root(new IntPtr(native))==Root(hwnd))belongs=true;
                chain.Add(element);element=TreeWalker.RawViewWalker.GetParent(element);
            }
            if(!belongs)return null;
            SelectedText best=null;
            // Do not stop at an inline bold/link provider if a parent has the complete selection.
            foreach(var current in chain)if(visited.Add(current))best=Better(best,ReadProvider(current,start,end));
            return best;
        }catch(ElementNotAvailableException){return null;}catch(InvalidOperationException){return null;}catch(COMException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    internal static SelectedText Read(IntPtr hwnd,Point start,Point end){
        if(!AtForeground(hwnd,end)||GetForegroundWindow()!=hwnd)return null;
        try{
            AutomationElement focus=null,at=null;
            try{focus=AutomationElement.FocusedElement;}catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
            try{at=AutomationElement.FromPoint(new System.Windows.Point(end.X,end.Y));}catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
            if(PasswordChain(at)||PasswordChain(focus))return null;
            var candidates=new List<AutomationElement>{at,focus};
            Point middle=new Point(start.X+(end.X-start.X)/2,start.Y+(end.Y-start.Y)/2);
            foreach(var p in new[]{start,middle}){
                if(p==end||!AtForeground(hwnd,p))continue;
                try{
                    var e=AutomationElement.FromPoint(new System.Windows.Point(p.X,p.Y));
                    if(PasswordChain(e))return null;
                    candidates.Add(e);
                }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
            }
            try{candidates.Add(AutomationElement.FromHandle(hwnd));}catch(InvalidOperationException){}catch(COMException){}
            SelectedText best=null;var visited=new HashSet<AutomationElement>();
            foreach(var candidate in candidates)if(candidate!=null)best=Better(best,ReadElement(candidate,hwnd,start,end,visited));
            return GetForegroundWindow()==hwnd?best:null;
        }catch(ElementNotAvailableException){return null;}catch(InvalidOperationException){return null;}catch(COMException){return null;}catch(UnauthorizedAccessException){return null;}
    }
}
internal sealed class SelectionPopup : PillWindow {
    readonly Label caption;
    readonly PillTextBox result;
    readonly PillButton copy;
    string translated;
    internal SelectionPopup():base("upyay · selected translation",new Size(430,158)){
        ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
        caption=LabelAt("ONLINE TRANSLATION",16,9,398,25,true);
        result=new PillTextBox{Multiline=true,ReadOnly=true,WordWrap=true,TabStop=false,BorderStyle=BorderStyle.None,BackColor=PillButton.Ink,ForeColor=PillButton.White,Font=new Font("Segoe UI",11)};
        result.Attach(this,16,39,398,75);
        copy=Pill("Copy",16,119,80,28,delegate{if(!String.IsNullOrEmpty(translated))try{Clipboard.SetText(translated);Hide();}catch{}});
        KeyPreview=false;
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80;return cp;}}
    internal static Rectangle Position(Rectangle anchor,Size size,Rectangle work){
        int x=Math.Max(work.Left,Math.Min(anchor.Left,work.Right-size.Width));
        int y=anchor.Top-size.Height-9;if(y<work.Top)y=anchor.Bottom+9;
        y=Math.Max(work.Top,Math.Min(y,work.Bottom-size.Height));
        return new Rectangle(x,y,size.Width,size.Height);
    }
    internal void Present(Rectangle anchor,string title,string text,bool canCopy){
        caption.Text=title;translated=canCopy?text:null;result.Text=text;copy.Visible=canCopy;
        int h=Math.Max(48,Math.Min(250,TextRenderer.MeasureText(text,result.Font,new Size(385,10000),TextFormatFlags.WordBreak|TextFormatFlags.NoPadding).Height+10));
        result.SetFrame(16,43,398,h);copy.Top=49+h;
        Size=new Size(430,Math.Min(342,59+h+(canCopy?28:0)));
        Bounds=Position(anchor,Size,Screen.FromRectangle(anchor).WorkingArea);
        if(!Visible)Show();Invalidate();
    }
}
internal sealed class SelectionBadge : PillWindow {
    internal readonly Label State;
    internal SelectionBadge(Action stop):base("upyay · Live select",new Size(228,54)){
        ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
        State=LabelAt("LIVE SELECT · ON",12,8,145,38,true);
        Pill("Stop",160,9,58,35,stop);
        var work=Screen.PrimaryScreen.WorkingArea;Location=new Point(work.Right-Width-10,work.Bottom-Height-68);
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80;return cp;}}
}
internal sealed class LiveSelectController:IDisposable {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=32};
    SelectionBadge badge;SelectionPopup popup;
    TranslationLanguage from,to;
    CancellationTokenSource request;
    bool down,reading,disposed;Point start,lastRelease,pendingPoint,pendingStart;
    IntPtr pendingWindow;int pendingRevision;
    long lastReleaseAt;int generation;string lastText,lastResult,lastPair;
    internal bool Enabled{get;private set;}
    internal TranslationLanguage Source{get{return from;}} internal TranslationLanguage Target{get{return to;}}
    internal event Action Changed;
    internal LiveSelectController(){timer.Tick+=delegate{Tick();};}
    internal void SetLanguages(TranslationLanguage source,TranslationLanguage target){
        if(source==null||target==null)return;from=source;to=target;lastText=lastResult=lastPair=null;generation++;pendingWindow=IntPtr.Zero;if(request!=null)request.Cancel();
    }
    internal void Start(TranslationLanguage source,TranslationLanguage target){
        if(disposed||Enabled)return;SetLanguages(source,target);Enabled=true;down=false;lastReleaseAt=0;
        badge=new SelectionBadge(Stop);badge.FormClosed+=delegate{if(Enabled)Stop();};badge.Show();timer.Start();Notify();
    }
    internal void Stop(){
        if(!Enabled)return;Enabled=false;generation++;pendingWindow=IntPtr.Zero;timer.Stop();if(request!=null)request.Cancel();
        lastText=lastResult=lastPair=null;
        if(popup!=null){popup.Close();popup.Dispose();popup=null;}
        if(badge!=null){var b=badge;badge=null;b.Close();b.Dispose();}
        Notify();
    }
    void Notify(){var callback=Changed;if(callback!=null)callback();}
    void Tick(){
        if(!Enabled)return;
        bool held=(GetAsyncKeyState(1)&0x8000)!=0;Point point=Cursor.Position;
        if(held&&!down){down=true;start=point;return;}
        if(held||!down)return;
        down=false;long now=DateTime.UtcNow.Ticks/TimeSpan.TicksPerMillisecond;
        bool drag=Math.Abs(point.X-start.X)>2||Math.Abs(point.Y-start.Y)>2;
        bool doubleClick=now-lastReleaseAt<=SystemInformation.DoubleClickTime&&Math.Abs(point.X-lastRelease.X)<=Math.Max(8,SystemInformation.DoubleClickSize.Width)&&Math.Abs(point.Y-lastRelease.Y)<=Math.Max(8,SystemInformation.DoubleClickSize.Height);
        lastReleaseAt=now;lastRelease=point;
        if(popup!=null&&popup.Visible&&!popup.Bounds.Contains(point))popup.Hide();
        var fg=ForegroundSelection.GetForegroundWindow();
        if(!ForegroundSelection.AtForeground(fg,point))return;
        if(popup!=null)popup.Hide();
        generation++;pendingWindow=IntPtr.Zero;if(request!=null)request.Cancel();
        if(!drag&&!doubleClick)return;
        if(!reading)Read(fg,start,point,generation);
        else{pendingWindow=fg;pendingStart=start;pendingPoint=point;pendingRevision=generation;}
    }
    async void Read(IntPtr fg,Point origin,Point point,int revision){
        reading=true;SelectedText selected=null;
        try{
            foreach(int delay in new[]{95,180}){
                await Task.Delay(delay);
                if(!Enabled||revision!=generation||ForegroundSelection.GetForegroundWindow()!=fg)break;
                selected=await Task.Run(()=>ForegroundSelection.Read(fg,origin,point));
                if(selected!=null)break;
            }
        }catch(Exception){}
        finally{
            reading=false;
            if(Enabled&&pendingWindow!=IntPtr.Zero){
                IntPtr next=pendingWindow;Point p=pendingPoint,o=pendingStart;int v=pendingRevision;pendingWindow=IntPtr.Zero;
                if(v==generation)Read(next,o,p,v);
            }
        }
        if(!Enabled||revision!=generation||ForegroundSelection.GetForegroundWindow()!=fg||selected==null)return;
        if(selected.TooLong){Show(selected.Bounds,"SELECTION TOO LONG","Select a smaller fragment (up to 8000 characters).",false);return;}
        if(String.IsNullOrWhiteSpace(selected.Text))return;
        string pair=from.Code+"|"+to.Code;
        if(selected.Text==lastText&&pair==lastPair&&lastResult!=null){Show(selected.Bounds,"ONLINE · "+to.Name,lastResult,true);return;}
        Show(selected.Bounds,"ONLINE · "+to.Name,"Translating…",false);
        var cts=new CancellationTokenSource();request=cts;
        var source=from;var target=to;
        try{
            string translated=await TranslationService.Online(selected.Text,source,target,cts.Token);
            if(Enabled&&revision==generation&&!cts.IsCancellationRequested&&ForegroundSelection.GetForegroundWindow()==fg){
                lastText=selected.Text;lastPair=pair;lastResult=translated;Show(selected.Bounds,"ONLINE · "+target.Name,translated,true);
            }
        }catch(OperationCanceledException){}
        catch(Exception ex){if(Enabled&&revision==generation&&ForegroundSelection.GetForegroundWindow()==fg)Show(selected.Bounds,"TRANSLATION UNAVAILABLE",ex is HttpRequestException?"Check your internet connection.":ex.Message,false);}
        finally{if(request==cts)request=null;cts.Dispose();}
    }
    void Show(Rectangle anchor,string title,string text,bool canCopy){
        if(!Enabled)return;if(popup==null||popup.IsDisposed)popup=new SelectionPopup();popup.Present(anchor,title,text,canCopy);
    }
    public void Dispose(){if(disposed)return;Stop();disposed=true;timer.Dispose();}
}
internal sealed class TranslatorWindow : PillWindow {
    readonly TextBox input,output;
    readonly PillChoice source,target;
    readonly Label status;
    readonly PillButton liveButton,autoButton;
    readonly LiveSelectController live;
    readonly System.Windows.Forms.Timer debounce=new System.Windows.Forms.Timer{Interval=600};
    CancellationTokenSource request;
    bool closed,auto,manualConsent;
    int version;
    internal TranslatorWindow(LiveSelectController live,Action openTyper):base("upyay · Online translator",new Size(700,535)){
        this.live=live;Header("Online translator",700);
        LabelAt("MyMemory · internet translation · no local model needed",20,59,660,25,true);
        source=Combo(20,99,236);target=Combo(330,99,236);
        foreach(var lang in TranslationService.Languages){source.Items.Add(lang);if(lang.Code!="auto")target.Items.Add(lang);}
        var saved=ProfileStorage.ReadChoices("translator.txt",0,1);
        source.SelectedIndex=live.Source==null?Math.Max(0,Math.Min(source.Items.Count-1,saved[0])):Math.Max(0,source.Items.IndexOf(live.Source));target.SelectedIndex=live.Target==null?Math.Max(0,Math.Min(target.Items.Count-1,saved[1])):Math.Max(0,target.Items.IndexOf(live.Target));
        Pill("Swap",264,95,58,36,Swap);Pill("Paste",574,95,106,36,PasteClipboard);
        LabelAt("Source text",20,140,320,25,true);LabelAt("Translation",360,140,320,25,true);
        input=Editor(20,170,320,202,false);output=Editor(360,170,320,202,true);
        Pill("Clear",20,382,80,34,delegate{input.Clear();output.Clear();});
        autoButton=Pill("Live typing: OFF",110,382,230,34,ToggleAuto);
        Pill("Copy result",360,382,130,34,CopyResult);
        Pill("Translate",500,382,180,34,delegate{Translate(true);},true);
        liveButton=Pill("",20,428,340,39,ToggleLive);
        Pill("Live Typer / T9 · Ctrl+Alt+Y",370,428,310,39,openTyper);
        status=LabelAt("Select text in other apps after enabling Live Select.",20,480,660,38,true);
        source.SelectedIndexChanged+=delegate{Change();live.SetLanguages(From,To);ProfileStorage.SaveChoices("translator.txt",source.SelectedIndex,target.SelectedIndex);};
        target.SelectedIndexChanged+=delegate{Change();live.SetLanguages(From,To);ProfileStorage.SaveChoices("translator.txt",source.SelectedIndex,target.SelectedIndex);};
        input.TextChanged+=delegate{Change();};
        debounce.Tick+=delegate{debounce.Stop();Translate(false);};
        live.Changed+=RefreshLive;RefreshLive();
        VisibleChanged+=delegate{if(!Visible){debounce.Stop();if(request!=null)request.Cancel();}};
    }
    PillChoice Combo(int x,int y,int w){var choice=new PillChoice();choice.SetBounds(x,y,w,34);Controls.Add(choice);return choice;}
    TextBox Editor(int x,int y,int w,int h,bool readOnly){
        var t=new PillTextBox{Multiline=true,ReadOnly=readOnly,WordWrap=true,MaxLength=8000,BorderStyle=BorderStyle.None,BackColor=PillButton.Surface,ForeColor=PillButton.White,Font=new Font("Segoe UI",11)};
        t.Attach(this,x,y,w,h);return t;
    }
    TranslationLanguage From{get{return source.SelectedItem as TranslationLanguage;}} TranslationLanguage To{get{return target.SelectedItem as TranslationLanguage;}}
    bool Consent(string description){
        using(var dialog=new PillWindow("Online translation",new Size(500,232))){
            dialog.Header("Online translation",500);
            dialog.LabelAt(description+" Text is sent to MyMemory. Avoid passwords and private information. No translation history is kept by upyay.",20,62,460,100,true);
            dialog.Pill("Cancel",20,174,220,38,dialog.Close);
            dialog.Pill("Enable",252,174,228,38,delegate{dialog.DialogResult=DialogResult.OK;dialog.Close();},true);
            return dialog.ShowDialog()==DialogResult.OK;
        }
    }
    void ToggleAuto(){
        if(!auto&&!Consent("Translate typed or pasted text automatically?"))return;
        auto=!auto;autoButton.Text="Live typing: "+(auto?"ON":"OFF");autoButton.Selected=auto;
        if(auto){manualConsent=true;Change();}else debounce.Stop();
    }
    void ToggleLive(){
        if(live.Enabled){live.Stop();return;}
        if(!Consent("Translate new mouse-selected text from the foreground app automatically? A visible Stop badge stays on screen."))return;
        live.Start(From,To);Hide();
    }
    void RefreshLive(){liveButton.Text="Live Select: "+(live.Enabled?"ON · Stop":"OFF · Enable");liveButton.Selected=live.Enabled;}
    internal void PasteClipboard(){
        try{if(Clipboard.ContainsText()){string text=Clipboard.GetText();input.Text=text.Length>8000?text.Substring(0,8000):text;}}
        catch(System.Runtime.InteropServices.ExternalException){status.Text="Clipboard is busy.";}
    }
    void CopyResult(){if(output.TextLength>0)try{Clipboard.SetText(output.Text);status.Text="Copied.";}catch{}}
    void Swap(){
        if(From==null||To==null||From.Code=="auto")return;
        string previous=output.Text;int fromIndex=source.SelectedIndex,toIndex=target.SelectedIndex;
        source.SelectedIndex=toIndex+1;target.SelectedIndex=fromIndex-1;if(previous.Length>0)input.Text=previous;
    }
    void Change(){version++;if(request!=null)request.Cancel();debounce.Stop();if(input.TextLength==0)output.Clear();else if(auto&&Visible)debounce.Start();}
    async void Translate(bool manual){
        debounce.Stop();if(closed||From==null||To==null||input.TextLength==0)return;
        if(manual&&!manualConsent){if(!Consent("Translate this text using the internet?"))return;manualConsent=true;}
        if(!manual&&!auto)return;
        version++;if(request!=null)request.Cancel();var cts=new CancellationTokenSource();request=cts;int revision=version;
        status.Text="Translating online…";
        try{string text=await TranslationService.Online(input.Text,From,To,cts.Token);if(!closed&&revision==version&&!cts.IsCancellationRequested){output.Text=text;status.Text="Online translation complete.";}}
        catch(OperationCanceledException){if(!closed&&revision==version&&!cts.IsCancellationRequested)status.Text="Translation timed out.";}
        catch(Exception ex){if(!closed&&revision==version)status.Text=ex is HttpRequestException?"Check your internet connection.":ex.Message;}
        finally{if(request==cts)request=null;cts.Dispose();}
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!closed){closed=true;live.Changed-=RefreshLive;debounce.Stop();debounce.Dispose();if(request!=null)request.Cancel();}
        base.Dispose(disposing);
    }
}


internal struct WordSpan {
    internal readonly int Start,Length;
    internal WordSpan(int start,int length){Start=start;Length=length;}
    internal string Read(string text){return text.Substring(Start,Length);}
    internal string Replace(string text,string replacement){return text.Substring(0,Start)+replacement+text.Substring(Start+Length);}
}
internal sealed class SpellingResult {
    internal bool Available;
    internal string[] Words=new string[0];
}
internal static class LocalSpelling {
    [ComImport,Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpellCheckerFactory {
        [PreserveSig] int GetSupportedLanguages(out System.Runtime.InteropServices.ComTypes.IEnumString languages);
        [PreserveSig] int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag,[MarshalAs(UnmanagedType.Bool)] out bool value);
        [PreserveSig] int CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string tag,out ISpellChecker checker);
    }
    [ComImport,Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISpellChecker {
        [PreserveSig] int GetLanguageTag(out IntPtr tag);
        [PreserveSig] int Check([MarshalAs(UnmanagedType.LPWStr)] string text,out IntPtr errors);
        [PreserveSig] int Suggest([MarshalAs(UnmanagedType.LPWStr)] string word,out System.Runtime.InteropServices.ComTypes.IEnumString values);
    }
    static bool WordChar(char c){
        var category=Char.GetUnicodeCategory(c);
        return Char.IsLetter(c)||category==System.Globalization.UnicodeCategory.NonSpacingMark||category==System.Globalization.UnicodeCategory.SpacingCombiningMark||c=='\''||c=='’';
    }
    internal static WordSpan At(string text,int caret){
        caret=Math.Max(0,Math.Min(text.Length,caret));int a=caret,b=caret;
        while(a>0&&WordChar(text[a-1]))a--;
        while(b<text.Length&&WordChar(text[b]))b++;
        return new WordSpan(a,b-a);
    }
    internal static string ResolveTag(string code,string text,System.Globalization.CultureInfo system){
        if(code=="system")return system.Name;
        if(code=="auto")code=TranslationService.Detect(text);
        switch(code){
            case "en":return "en-US";case "ru":return "ru-RU";case "pl":return "pl-PL";
            case "uk":return "uk-UA";case "de":return "de-DE";case "fr":return "fr-FR";
            case "es":return "es-ES";case "ja":return "ja-JP";case "ko":return "ko-KR";
            case "it":return "it-IT";case "pt":return "pt-PT";case "tr":return "tr-TR";case "ar":return "ar-SA";
            default:return code;
        }
    }
    static void Release(object value){if(value!=null&&Marshal.IsComObject(value))try{Marshal.ReleaseComObject(value);}catch(InvalidComObjectException){}}
    internal static SpellingResult Suggest(string tag,string word){
        var result=new SpellingResult();if(String.IsNullOrEmpty(tag)||word.Length<2||word.Length>80)return result;
        ISpellCheckerFactory factory=null;ISpellChecker checker=null;System.Runtime.InteropServices.ComTypes.IEnumString values=null;
        try{
            factory=(ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")));
            bool supported;if(factory.IsSupported(tag,out supported)<0||!supported)return result;
            if(factory.CreateSpellChecker(tag,out checker)<0||checker==null)return result;
            result.Available=true;
            if(checker.Suggest(word,out values)!=0||values==null)return result;
            var list=new List<string>();var one=new string[1];
            for(int i=0;i<32&&list.Count<4&&values.Next(1,one,IntPtr.Zero)==0;i++){
                string value=one[0];if(!String.IsNullOrWhiteSpace(value)&&value.Length<=80&&!String.Equals(value,word,StringComparison.Ordinal)&&!list.Contains(value))list.Add(value);
            }
            result.Words=list.ToArray();
        }catch(COMException){}catch(InvalidCastException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
        finally{Release(values);Release(checker);Release(factory);}
        return result;
    }
}

internal sealed class TyperDestination {
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flag);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    internal readonly IntPtr Window;
    internal readonly Rectangle Bounds;
    readonly int[] runtimeId;
    TyperDestination(IntPtr window,Rectangle bounds,int[] id){Window=window;Bounds=bounds;runtimeId=id;}
    static IntPtr Root(IntPtr hwnd){var r=GetAncestor(hwnd,2);return r==IntPtr.Zero?hwnd:r;}
    internal static bool SameId(int[] a,int[] b){
        if(a==null||b==null||a.Length==0||a.Length!=b.Length)return false;
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;
    }
    internal static TyperDestination Capture(IntPtr window){
        if(!ForegroundSelection.External(window)||ForegroundSelection.GetForegroundWindow()!=window)return null;
        try{
            var element=AutomationElement.FocusedElement;if(element==null||element.Current.IsPassword||!element.Current.IsKeyboardFocusable||!element.Current.IsEnabled)return null;
            var kind=element.Current.ControlType;
            if(kind!=ControlType.Edit&&kind!=ControlType.Document)return null;
            bool writable=false;object raw;
            if(element.TryGetCurrentPattern(ValuePattern.Pattern,out raw))writable=!((ValuePattern)raw).Current.IsReadOnly;
            else if(element.TryGetCurrentPattern(TextPattern.Pattern,out raw)){
                object readOnly=((TextPattern)raw).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
                writable=readOnly is bool&&!(bool)readOnly;
            }
            if(!writable)return null;
            bool belongs=false;var ancestor=element;
            for(int n=0;ancestor!=null&&n<32;n++){
                if(ancestor.Current.IsPassword)return null;
                int handle=ancestor.Current.NativeWindowHandle;
                if(handle!=0&&Root(new IntPtr(handle))==Root(window))belongs=true;
                ancestor=TreeWalker.RawViewWalker.GetParent(ancestor);
            }
            if(!belongs||ForegroundSelection.GetForegroundWindow()!=window)return null;
            var id=element.GetRuntimeId();if(id==null||id.Length==0)return null;
            var b=element.Current.BoundingRectangle;
            Rectangle bounds=Rectangle.Empty;
            if(!b.IsEmpty&&b.Width>0&&b.Height>0&&!Double.IsInfinity(b.Width)&&!Double.IsInfinity(b.Height)&&!Double.IsNaN(b.X)&&!Double.IsNaN(b.Y)&&!Double.IsInfinity(b.X)&&!Double.IsInfinity(b.Y))
                bounds=Rectangle.FromLTRB((int)Math.Floor(b.Left),(int)Math.Floor(b.Top),(int)Math.Ceiling(b.Right),(int)Math.Ceiling(b.Bottom));
            return new TyperDestination(window,bounds,id);
        }catch(ElementNotAvailableException){return null;}catch(InvalidOperationException){return null;}catch(COMException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    internal bool Focus(){return IsWindow(Window)&&(ForegroundSelection.GetForegroundWindow()==Window||SetForegroundWindow(Window));}
    internal bool Matches(){
        var current=Capture(Window);return current!=null&&SameId(runtimeId,current.runtimeId)&&ForegroundSelection.GetForegroundWindow()==Window;
    }
}
internal sealed class LiveTyperWindow : PillWindow {
    readonly TextBox input,output;
    readonly PillChoice source,target;
    readonly Label status,spellingStatus,outputLabel;
    readonly PillButton insertButton,copyButton,modeButton;
    readonly PillButton[] suggestions=new PillButton[4];
    readonly System.Windows.Forms.Timer spellingTimer=new System.Windows.Forms.Timer{Interval=170};
    readonly System.Globalization.CultureInfo system=System.Globalization.CultureInfo.CurrentUICulture;
    int mode=2,spellVersion;
    WordSpan currentSpan;string currentWord;
    string[] currentSuggestions=new string[0];
    readonly System.Windows.Forms.Timer debounce=new System.Windows.Forms.Timer{Interval=450};
    CancellationTokenSource request;
    TyperDestination destination;
    bool closed,inserting;
    int revision,readyRevision=-1;
    internal LiveTyperWindow():base("upyay · Live Typer",new Size(630,446)){
        TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        Header("Live Typer",630);
        LabelAt("LOCAL T9 / ONLINE TRANSLATION · draft only",20,59,365,24,true);
        modeButton=Pill("",390,58,220,30,CycleMode);
        source=Combo(20,94,260);target=Combo(350,94,260);
        source.Items.Add(new TranslationLanguage("system","System language"));
        foreach(var lang in TranslationService.Languages){source.Items.Add(lang);if(lang.Code!="auto")target.Items.Add(lang);}
        var saved=ProfileStorage.ReadChoices("typer.txt",0,0,2);source.SelectedIndex=Math.Max(0,Math.Min(source.Items.Count-1,saved[0]));target.SelectedIndex=Math.Max(0,Math.Min(target.Items.Count-1,saved[1]));mode=Math.Max(0,Math.Min(2,saved[2]));
        Pill("⇄",287,92,56,35,Swap);
        LabelAt("Type in your language",20,134,286,25,true);
        outputLabel=LabelAt("Translated draft",324,134,286,25,true);
        input=Editor(20,163,286,132,false);output=Editor(324,163,286,132,true);
        spellingStatus=LabelAt("",20,299,590,22,true);
        for(int i=0;i<suggestions.Length;i++){int index=i;suggestions[i]=Pill("",20+149*i,324,141,32,delegate{AcceptSuggestion(index);});suggestions[i].Visible=false;}
        status=LabelAt("",20,362,590,30,true);
        copyButton=Pill("Copy",20,400,125,36,Copy);
        Pill("Clear",155,400,100,36,delegate{input.Clear();input.Focus();});
        insertButton=Pill("Insert · Ctrl+Enter",365,400,245,36,delegate{Insert();},true);
        input.TextChanged+=delegate{Change();};
        source.SelectedIndexChanged+=delegate{SaveTyperChoices();Change();};target.SelectedIndexChanged+=delegate{SaveTyperChoices();Change();};
        debounce.Tick+=delegate{debounce.Stop();Translate();};
        spellingTimer.Tick+=delegate{spellingTimer.Stop();SpellTick();};
        input.KeyUp+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right||e.KeyCode==Keys.Up||e.KeyCode==Keys.Down||e.KeyCode==Keys.Home||e.KeyCode==Keys.End)ScheduleSpelling();};
        input.MouseUp+=delegate{ScheduleSpelling();};
        VisibleChanged+=delegate{if(!Visible){spellVersion++;spellingTimer.Stop();ClearSuggestions();if(!inserting){debounce.Stop();if(request!=null)request.Cancel();}}};
        UpdateMode();UpdateActions();
    }
    PillChoice Combo(int x,int y,int w){var choice=new PillChoice();choice.SetBounds(x,y,w,34);Controls.Add(choice);return choice;}
    TextBox Editor(int x,int y,int w,int h,bool readOnly){
        var box=new PillTextBox{Multiline=true,ReadOnly=readOnly,WordWrap=true,MaxLength=8000,BorderStyle=BorderStyle.None,BackColor=PillButton.Surface,ForeColor=PillButton.White,Font=new Font("Segoe UI",11)};
        box.Attach(this,x,y,w,h);return box;
    }
    TranslationLanguage Chosen{get{return source.SelectedItem as TranslationLanguage;}}
    TranslationLanguage From{get{
        var selected=Chosen;if(selected==null||selected.Code!="system")return selected;
        string code=system.TwoLetterISOLanguageName;
        foreach(var lang in TranslationService.Languages)if(lang.Code==code||(code=="zh"&&lang.Code=="zh-CN"))return lang;
        return TranslationService.Languages[0];
    }} TranslationLanguage To{get{return target.SelectedItem as TranslationLanguage;}}
    void SaveTyperChoices(){ProfileStorage.SaveChoices("typer.txt",source.SelectedIndex,target.SelectedIndex,mode);}
    void CycleMode(){mode=(mode+1)%3;SaveTyperChoices();UpdateMode();Change();input.Focus();}
    void UpdateMode(){
        modeButton.Text=mode==0?"Translate":mode==1?"T9 only · offline":"T9 + Translate";
        modeButton.Selected=mode!=0;target.Enabled=mode!=1;
        outputLabel.Text=mode==1?"Corrected draft":"Translated draft";
        spellingStatus.Text=mode==0?"T9 disabled":"Local spelling · type a word";
    }
    void ClearSuggestions(){
        currentSuggestions=new string[0];currentWord=null;
        foreach(var chip in suggestions){chip.Visible=false;chip.Text="";}
    }
    void ScheduleSpelling(){
        spellVersion++;spellingTimer.Stop();ClearSuggestions();
        if(closed||!Visible||mode==0||inserting||Chosen==null)return;
        var span=LocalSpelling.At(input.Text,input.SelectionStart);
        spellingStatus.Text=span.Length<2?"Local spelling · type a word":"Checking spelling…";
        if(span.Length>=2)spellingTimer.Start();
    }
    async void SpellTick(){
        if(closed||!Visible||mode==0||inserting||Chosen==null)return;
        int version=spellVersion;string text=input.Text;var span=LocalSpelling.At(text,input.SelectionStart);
        if(span.Length<2)return;string word=span.Read(text);
        string tag=LocalSpelling.ResolveTag(Chosen.Code,text,system);
        var result=await Task.Run(()=>LocalSpelling.Suggest(tag,word));
        if(closed||!Visible||version!=spellVersion||mode==0)return;
        if(!result.Available){spellingStatus.Text="No installed spelling dictionary for "+tag;return;}
        currentSpan=span;currentWord=word;currentSuggestions=result.Words;
        spellingStatus.Text=result.Words.Length==0?"Local spelling · no suggestions":"T9 suggestions · click or Tab to accept";
        for(int i=0;i<suggestions.Length;i++){
            suggestions[i].Visible=i<result.Words.Length;
            if(i<result.Words.Length)suggestions[i].Text=result.Words[i];
        }
    }
    void AcceptSuggestion(int index){
        if(index<0||index>=currentSuggestions.Length||currentWord==null||currentSpan.Start+currentSpan.Length>input.TextLength||currentSpan.Read(input.Text)!=currentWord)return;
        string replacement=currentSuggestions[index];int caret=currentSpan.Start+replacement.Length;
        input.Text=currentSpan.Replace(input.Text,replacement);input.SelectionStart=caret;input.Focus();ScheduleSpelling();
    }
    internal static bool Current(int current,int translated,string text){return current==translated&&!String.IsNullOrWhiteSpace(text);}
    bool Ready{get{return !inserting&&Current(revision,readyRevision,output.Text);}}
    void UpdateActions(){copyButton.Enabled=Ready;insertButton.Enabled=Ready;}
    internal void Resume(){if(!closed&&!inserting){Activate();input.Focus();}}
    internal void Open(TyperDestination targetField){
        if(closed||inserting)return;
        destination=targetField;
        if(!Visible){
            var area=targetField!=null&&!targetField.Bounds.IsEmpty?Screen.FromRectangle(targetField.Bounds).WorkingArea:Screen.FromPoint(Cursor.Position).WorkingArea;
            if(targetField!=null&&!targetField.Bounds.IsEmpty)Bounds=SelectionPopup.Position(targetField.Bounds,Size,area);
            else Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            Show();
        }
        Activate();input.Focus();
        status.Text=destination==null?"Type a draft. Copy result for use in another app.":"Type a draft. Insert returns it to the original input field.";
        if(input.TextLength>0&&!Ready)Change();else ScheduleSpelling();
    }
    void Change(){
        revision++;readyRevision=-1;debounce.Stop();if(request!=null)request.Cancel();
        output.Clear();UpdateActions();ScheduleSpelling();
        if(input.TextLength==0){status.Text="Start typing…";return;}
        if(mode==1){output.Text=input.Text;readyRevision=revision;status.Text="Local draft · review before inserting";UpdateActions();return;}
        if(Visible&&!inserting){status.Text="Waiting for typing to pause…";debounce.Start();}
    }
    async void Translate(){
        if(closed||!Visible||inserting||mode==1||From==null||To==null||String.IsNullOrWhiteSpace(input.Text))return;
        int current=revision;var cts=new CancellationTokenSource();if(request!=null)request.Cancel();request=cts;
        status.Text="Translating…";
        try{
            string result=await TranslationService.Online(input.Text,From,To,cts.Token);
            if(!closed&&Visible&&current==revision&&!cts.IsCancellationRequested){output.Text=result;readyRevision=current;status.Text="Ready · review before inserting";UpdateActions();}
        }catch(OperationCanceledException){if(!closed&&Visible&&current==revision&&!cts.IsCancellationRequested)status.Text="Translation timed out.";}
        catch(Exception ex){if(!closed&&Visible&&current==revision)status.Text=ex is HttpRequestException?"Check your internet connection.":ex.Message;}
        finally{if(request==cts)request=null;cts.Dispose();}
    }
    void Swap(){
        if(mode==1||From==null||To==null||From.Code=="auto")return;
        int a=target.Items.IndexOf(From),b=source.Items.IndexOf(To);if(a<0||b<0)return;
        string result=Ready?output.Text:null;
        source.SelectedIndex=b;target.SelectedIndex=a;if(result!=null)input.Text=result;input.Focus();
    }
    bool CopyText(){
        if(!Ready)return false;
        try{Clipboard.SetText(output.Text);return true;}
        catch(System.Runtime.InteropServices.ExternalException){status.Text="Clipboard is busy. Try again.";return false;}
    }
    void Copy(){if(CopyText())status.Text="Copied · paste wherever you want.";}
    async void Insert(){
        if(!Ready){status.Text="Wait for the current draft before inserting.";return;}
        if(!CopyText())return;
        var field=destination;
        if(field==null){status.Text="Copied. Open Live Typer from a text field with Ctrl+Alt+Y for direct insert.";return;}
        inserting=true;UpdateActions();Hide();
        bool pasted=false;
        try{
            if(field.Focus()){
                await Task.Delay(130);
                var verify=Task.Run(()=>field.Matches());
                if(await Task.WhenAny(verify,Task.Delay(400))==verify&&await verify&&!closed&&ForegroundSelection.GetForegroundWindow()==field.Window){
                    // Explicit insertion only; never press Enter or send the message.
                    SendKeys.SendWait("^v");pasted=true;
                }
            }
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        finally{
            inserting=false;destination=null;
            if(!closed){
                if(pasted){input.Clear();output.Clear();UpdateActions();}
                else{Show();Activate();status.Text="Copied. Original field could not be verified; paste manually.";UpdateActions();}
            }
        }
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        if(keyData==(Keys.Control|Keys.Enter)){Insert();return true;}
        if(keyData==Keys.Tab&&input.Focused&&currentSuggestions.Length>0){AcceptSuggestion(0);return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!closed){closed=true;spellVersion++;spellingTimer.Stop();spellingTimer.Dispose();debounce.Stop();debounce.Dispose();if(request!=null)request.Cancel();destination=null;}
        base.Dispose(disposing);
    }
}
