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
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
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
    internal string Text;internal Rectangle Bounds;internal bool TooLong;
}
internal static class ForegroundSelection {
    internal const int Limit=3000;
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
        var near=rect;near.Inflate(fallback?30:90,fallback?26:65);
        if(fallback)return near.Contains(start)&&near.Contains(end)&&rect.Height<=260&&rect.Width<=1800;
        var gesture=Rectangle.FromLTRB(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),Math.Max(start.X,end.X)+1,Math.Max(start.Y,end.Y)+1);
        return (near.Contains(start)||near.Contains(end))&&near.IntersectsWith(gesture);
    }
    internal static SelectedText Better(SelectedText a,SelectedText b){
        if(a==null)return b;if(b==null)return a;
        if(a.TooLong!=b.TooLong)return a.TooLong?a:b;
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
    static SelectedText ReadProvider(AutomationElement current,Point start,Point end){
        try{
            object raw;if(!current.TryGetCurrentPattern(TextPattern.Pattern,out raw))return null;
            var ranges=((TextPattern)raw).GetSelection();if(ranges==null)return null;
            var text=new StringBuilder();Rectangle union=Rectangle.Empty;bool tooLong=false,fallback=false;
            foreach(var range in ranges){
                string part=range.GetText(Limit+1);if(String.IsNullOrWhiteSpace(part))continue;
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
                if(part.Length>Limit||text.Length+part.Length+(text.Length>0?2:0)>Limit)tooLong=true;
                else{if(text.Length>0)text.AppendLine();text.Append(part);}
                union=union.IsEmpty?bounds:Rectangle.Union(union,bounds);
            }
            if((!tooLong&&text.Length==0)||!GestureMatches(union,start,end,fallback))return null;
            return new SelectedText{Text=text.ToString().Trim(),Bounds=union,TooLong=tooLong};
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
    readonly Label caption,result;
    readonly PillButton close,copy;
    string translated;
    internal SelectionPopup():base("upyay · selected translation",new Size(430,158)){
        ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
        caption=LabelAt("ONLINE TRANSLATION",16,7,310,25,true);
        close=Pill("×",386,7,30,26,Hide);
        result=LabelAt("",16,34,398,80,false);result.Font=new Font("Segoe UI",11);result.AutoEllipsis=false;
        copy=Pill("Copy",16,119,80,28,delegate{if(!String.IsNullOrEmpty(translated))try{Clipboard.SetText(translated);}catch{}});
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
        int h=Math.Max(54,Math.Min(260,TextRenderer.MeasureText(text,result.Font,new Size(398,10000),TextFormatFlags.WordBreak|TextFormatFlags.NoPadding).Height+10));
        result.SetBounds(16,34,398,h);copy.Top=39+h;
        Size=new Size(430,Math.Min(340,49+h+(canCopy?28:0)));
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
        if(selected.TooLong){Show(selected.Bounds,"SELECTION TOO LONG","Select a smaller fragment (up to 3000 characters).",false);return;}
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
    readonly ComboBox source,target;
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
        source.SelectedIndex=live.Source==null?0:Math.Max(0,source.Items.IndexOf(live.Source));target.SelectedIndex=live.Target==null?1:Math.Max(0,target.Items.IndexOf(live.Target));
        Pill("Swap",264,95,58,36,Swap);Pill("Paste",574,95,106,36,PasteClipboard);
        LabelAt("Source text",20,140,320,25,true);LabelAt("Translation",360,140,320,25,true);
        input=Editor(20,170,320,202,false);output=Editor(360,170,320,202,true);
        Pill("Clear",20,382,80,34,delegate{input.Clear();output.Clear();});
        autoButton=Pill("Live typing: OFF",110,382,230,34,ToggleAuto);
        Pill("Copy result",360,382,130,34,CopyResult);
        Pill("Translate",500,382,180,34,delegate{Translate(true);},true);
        liveButton=Pill("",20,428,340,39,ToggleLive);
        Pill("Live Typer · Ctrl+Alt+Y",370,428,310,39,openTyper);
        status=LabelAt("Select text in other apps after enabling Live Select.",20,480,660,38,true);
        source.SelectedIndexChanged+=delegate{Change();live.SetLanguages(From,To);};
        target.SelectedIndexChanged+=delegate{Change();live.SetLanguages(From,To);};
        input.TextChanged+=delegate{Change();};
        debounce.Tick+=delegate{debounce.Stop();Translate(false);};
        live.Changed+=RefreshLive;RefreshLive();
        VisibleChanged+=delegate{if(!Visible){debounce.Stop();if(request!=null)request.Cancel();}};
    }
    ComboBox Combo(int x,int y,int w){
        var c=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=PillButton.Surface,ForeColor=PillButton.White,IntegralHeight=false,DropDownHeight=210};
        c.SetBounds(x,y,w,30);Controls.Add(c);return c;
    }
    TextBox Editor(int x,int y,int w,int h,bool readOnly){
        var t=new TextBox{Multiline=true,ReadOnly=readOnly,WordWrap=true,ScrollBars=ScrollBars.Vertical,MaxLength=8000,BorderStyle=BorderStyle.FixedSingle,BackColor=PillButton.Surface,ForeColor=PillButton.White,Font=new Font("Segoe UI",11)};
        t.SetBounds(x,y,w,h);Controls.Add(t);return t;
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
    readonly ComboBox source,target;
    readonly Label status;
    readonly PillButton insertButton,copyButton;
    readonly System.Windows.Forms.Timer debounce=new System.Windows.Forms.Timer{Interval=450};
    CancellationTokenSource request;
    TyperDestination destination;
    bool closed,inserting;
    int revision,readyRevision=-1;
    internal LiveTyperWindow():base("upyay · Live Typer",new Size(630,382)){
        TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        Header("Live Typer",630);
        LabelAt("ONLINE · only the text you type here is sent for translation",20,59,590,24,true);
        source=Combo(20,94,260);target=Combo(350,94,260);
        foreach(var lang in TranslationService.Languages){source.Items.Add(lang);if(lang.Code!="auto")target.Items.Add(lang);}
        source.SelectedIndex=2;target.SelectedIndex=0;
        Pill("⇄",287,92,56,35,Swap);
        LabelAt("Type in your language",20,134,286,25,true);
        LabelAt("Translated draft",324,134,286,25,true);
        input=Editor(20,163,286,132,false);output=Editor(324,163,286,132,true);
        status=LabelAt("",20,299,590,29,true);
        copyButton=Pill("Copy",20,336,125,36,Copy);
        Pill("Clear",155,336,100,36,delegate{input.Clear();input.Focus();});
        insertButton=Pill("Insert · Ctrl+Enter",365,336,245,36,delegate{Insert();},true);
        input.TextChanged+=delegate{Change();};
        source.SelectedIndexChanged+=delegate{Change();};target.SelectedIndexChanged+=delegate{Change();};
        debounce.Tick+=delegate{debounce.Stop();Translate();};
        VisibleChanged+=delegate{if(!Visible&&!inserting){debounce.Stop();if(request!=null)request.Cancel();}};
        UpdateActions();
    }
    ComboBox Combo(int x,int y,int width){
        var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=PillButton.Surface,ForeColor=PillButton.White,IntegralHeight=false,DropDownHeight=210};
        box.SetBounds(x,y,width,30);Controls.Add(box);return box;
    }
    TextBox Editor(int x,int y,int w,int h,bool readOnly){
        var box=new TextBox{Multiline=true,ReadOnly=readOnly,WordWrap=true,ScrollBars=ScrollBars.Vertical,MaxLength=8000,BorderStyle=BorderStyle.FixedSingle,BackColor=PillButton.Surface,ForeColor=PillButton.White,Font=new Font("Segoe UI",11)};
        box.SetBounds(x,y,w,h);Controls.Add(box);return box;
    }
    TranslationLanguage From{get{return source.SelectedItem as TranslationLanguage;}} TranslationLanguage To{get{return target.SelectedItem as TranslationLanguage;}}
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
        if(input.TextLength>0&&!Ready)Change();
    }
    void Change(){
        revision++;readyRevision=-1;debounce.Stop();if(request!=null)request.Cancel();
        output.Clear();UpdateActions();
        if(input.TextLength==0){status.Text="Start typing…";return;}
        if(Visible&&!inserting){status.Text="Waiting for typing to pause…";debounce.Start();}
    }
    async void Translate(){
        if(closed||!Visible||inserting||From==null||To==null||String.IsNullOrWhiteSpace(input.Text))return;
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
        if(From==null||To==null||From.Code=="auto")return;
        int a=source.SelectedIndex,b=target.SelectedIndex;string result=Ready?output.Text:null;
        source.SelectedIndex=b+1;target.SelectedIndex=a-1;if(result!=null)input.Text=result;input.Focus();
    }
    bool CopyText(){
        if(!Ready)return false;
        try{Clipboard.SetText(output.Text);return true;}
        catch(System.Runtime.InteropServices.ExternalException){status.Text="Clipboard is busy. Try again.";return false;}
    }
    void Copy(){if(CopyText())status.Text="Copied · paste wherever you want.";}
    async void Insert(){
        if(!Ready){status.Text="Wait for the latest translation before inserting.";return;}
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
        if(keyData==(Keys.Control|Keys.Enter)){Insert();return true;}return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!closed){closed=true;debounce.Stop();debounce.Dispose();if(request!=null)request.Cancel();destination=null;}
        base.Dispose(disposing);
    }
}
