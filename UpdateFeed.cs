using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class UpdateOffer {
    internal long RunId,RunNumber,ArtifactId;
    internal string Commit;
    internal string DownloadUrl{get{return "https://github.com/0wertyx/upyay/actions/runs/"+RunId+"/artifacts/"+ArtifactId;}}
    internal string ShortCommit{get{return String.IsNullOrEmpty(Commit)?"":Commit.Substring(0,Math.Min(8,Commit.Length));}}
}

internal sealed class UpdateCheckResult {
    internal UpdateOffer Offer;
    internal string Error;
}

// Read only build metadata; never store an account token or execute a downloaded file.
internal static class UpdateFeed {
    const string Api="https://api.github.com/repos/0wertyx/upyay/";
    const string Builds="https://github.com/0wertyx/upyay/actions/workflows/windows-build.yml";
    // The executable is compiled by the legacy framework compiler. Opt in to the
    // Windows TLS defaults before any HttpClient is constructed; never bypass trust checks.
    internal static void ConfigureNetwork(){
        AppContext.SetSwitch("Switch.System.Net.DontEnableSchUseStrongCrypto",false);
        AppContext.SetSwitch("Switch.System.Net.DontEnableSystemDefaultTlsVersions",false);
        try{ServicePointManager.SecurityProtocol=(SecurityProtocolType)0;}
        catch(ArgumentException){ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;}
        catch(NotSupportedException){ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;}
    }
    internal static string DescribeFailure(Exception error){
        for(Exception ex=error;ex!=null;ex=ex.InnerException){
            if(ex is TaskCanceledException||ex is TimeoutException)return "Connection timed out.";
            if(ex is AuthenticationException)return "TLS negotiation failed.";
            var web=ex as WebException;
            if(web!=null){switch(web.Status){
                case WebExceptionStatus.NameResolutionFailure:return "DNS lookup failed (api.github.com).";
                case WebExceptionStatus.ProxyNameResolutionFailure:return "Configured proxy DNS lookup failed.";
                case WebExceptionStatus.TrustFailure:return "HTTPS certificate validation failed.";
                case WebExceptionStatus.SecureChannelFailure:return "TLS negotiation failed.";
                case WebExceptionStatus.ConnectFailure:return "TCP connection failed.";
                case WebExceptionStatus.Timeout:return "Connection timed out.";
                case WebExceptionStatus.ReceiveFailure:return "Connection interrupted while receiving data.";
                case WebExceptionStatus.SendFailure:return "Connection interrupted while sending data.";
            }}
            var socket=ex as SocketException;
            if(socket!=null)return "Socket: "+socket.SocketErrorCode+" ("+socket.ErrorCode+").";
        }
        if(error is HttpRequestException&&error.Message.StartsWith("GitHub HTTP ",StringComparison.Ordinal))return error.Message;
        return "Request failed ("+error.GetType().Name+").";
    }
    internal static void OpenBuilds(){try{Process.Start(new ProcessStartInfo(Builds){UseShellExecute=true});}catch{PillNotice.Show("Update","Could not open GitHub in your browser.");}}
    static Dictionary<string,object> Dict(object value){return value as Dictionary<string,object>;}
    static object Value(Dictionary<string,object> d,string key){object v;return d!=null&&d.TryGetValue(key,out v)?v:null;}
    static string Str(Dictionary<string,object> d,string key){return Value(d,key) as string??"";}
    static long Number(Dictionary<string,object> d,string key){long n;return Int64.TryParse(Convert.ToString(Value(d,key),System.Globalization.CultureInfo.InvariantCulture),out n)?n:0;}
    static object[] Array(Dictionary<string,object> d,string key){return Value(d,key) as object[]??new object[0];}
    static Dictionary<string,object> Fetch(HttpClient client,string path){
        using(var response=client.GetAsync(Api+path).GetAwaiter().GetResult()){
            if(!response.IsSuccessStatusCode)throw new HttpRequestException("GitHub HTTP "+(int)response.StatusCode+((int)response.StatusCode==403||(int)response.StatusCode==429?" (access denied or rate limited).":"."));
            string json=response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            var parser=new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=32};
            var result=Dict(parser.DeserializeObject(json));
            if(result==null)throw new InvalidOperationException("Invalid GitHub response.");
            return result;
        }
    }
    internal static UpdateOffer SelectRun(string json,long installed){
        try{
            var parser=new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=32};
            return SelectRun(Dict(parser.DeserializeObject(json)),installed);
        }catch{return null;}
    }
    static UpdateOffer SelectRun(Dictionary<string,object> root,long installed){
        UpdateOffer best=null;
        foreach(var row in Array(root,"workflow_runs")){
            var run=Dict(row);
            if(Str(run,"head_branch")!="main"||Str(run,"event")!="push"||Str(run,"status")!="completed"||Str(run,"conclusion")!="success")continue;
            var repo=Dict(Value(run,"head_repository"));
            if(!String.Equals(Str(repo,"full_name"),"0wertyx/upyay",StringComparison.OrdinalIgnoreCase))continue;
            long number=Number(run,"run_number"),id=Number(run,"id");string sha=Str(run,"head_sha");
            if(id<=0||number<=installed||sha.Length!=40)continue;
            bool valid=true;foreach(char c in sha)if(!Uri.IsHexDigit(c)){valid=false;break;}if(!valid)continue;
            if(best==null||number>best.RunNumber)best=new UpdateOffer{RunId=id,RunNumber=number,Commit=sha};
        }return best;
    }
    internal static long ArtifactId(string json){
        try{var parser=new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=32};return ArtifactId(Dict(parser.DeserializeObject(json)));}catch{return 0;}
    }
    static long ArtifactId(Dictionary<string,object> root){
        foreach(var row in Array(root,"artifacts")){
            var artifact=Dict(row);object expired=Value(artifact,"expired");
            if(Str(artifact,"name")=="upyay-windows-x64"&&expired is bool&&!(bool)expired&&Number(artifact,"size_in_bytes")>0&&Number(artifact,"id")>0)return Number(artifact,"id");
        }return 0;
    }
    internal static UpdateCheckResult Check(){
        string stage="Build list";
        try{
            using(var handler=new HttpClientHandler{AllowAutoRedirect=false})
            using(var client=new HttpClient(handler)){
                client.Timeout=TimeSpan.FromSeconds(15);client.MaxResponseContentBufferSize=512*1024;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("upyay-update-check/1.0");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                var runs=Fetch(client,"actions/workflows/windows-build.yml/runs?branch=main&event=push&status=success&per_page=5");
                if(!(Value(runs,"workflow_runs") is object[]))return new UpdateCheckResult{Error="Build list: GitHub returned unexpected metadata."};
                var run=SelectRun(runs,BuildInfo.RunNumber);
                if(run==null)return new UpdateCheckResult();
                stage="Artifact list";
                run.ArtifactId=ArtifactId(Fetch(client,"actions/runs/"+run.RunId+"/artifacts?per_page=10"));
                if(run.ArtifactId<=0)return new UpdateCheckResult{Error="No current artifact for the latest successful build."};
                return new UpdateCheckResult{Offer=run};
            }
        }catch(Exception ex){return new UpdateCheckResult{Error=stage+": "+DescribeFailure(ex)};}
    }
}
internal sealed class UpdatePanel:QuickPanel {
    internal UpdatePanel(UpdateOffer offer,Point anchor):base("upyay · Update available",new Size(390,227),anchor){
        LabelAt("A new build is ready",20,64,350,28);
        LabelAt("Build #"+offer.RunNumber+" · "+offer.ShortCommit,20,96,350,24,true);
        LabelAt("GitHub download · review the build before installing.",20,123,350,38,true);
        Pill("Later",20,170,102,40,Dismiss);
        Pill("Download from GitHub",131,170,239,40,delegate{
            try{Process.Start(new ProcessStartInfo(offer.DownloadUrl){UseShellExecute=true});Dismiss();}
            catch{PillNotice.Show("Update","Could not open GitHub in your browser.");}
        },true);
    }
    protected override bool ShowWithoutActivation{get{return true;}}
}

internal sealed class UpdateErrorPanel:QuickPanel {
    internal UpdateErrorPanel(string error,Point anchor):base("upyay · Update check",new Size(440,230),anchor){
        LabelAt("Could not check GitHub",20,53,400,29);
        LabelAt(error,20,87,400,64,true);
        Pill("Close",20,174,122,38,Dismiss);
        Pill("Open GitHub builds",154,174,266,38,delegate{UpdateFeed.OpenBuilds();Dismiss();},true);
    }
}
