using System;
using System.Linq;

internal static class DispatchTests {
    static readonly Snapshot Closed=new Snapshot(ProfileStatus.Closed);
    static readonly Snapshot Busy=new Snapshot(ProfileStatus.Unavailable);
    static readonly Snapshot Running=new Snapshot(ProfileStatus.Running,"A");
    static readonly Snapshot Restarted=new Snapshot(ProfileStatus.Running,"B");
    sealed class Endpoint : IProfile {
        internal int launches,sends;
        internal string destination;
        internal Snapshot now=Running,after=Running;
        internal bool deliver=true,launch=true;
        public Snapshot Inspect()=>now;
        public bool Launch(){launches++;return launch;}
        public Snapshot WaitForOpen()=>after;
        public bool Forward(Snapshot expected,string target){
            sends++;
            destination=target;
            return expected.Same(launches==0?now:after) && deliver;
        }
    }
    static int count;
    static void Check(bool value,string description){
        count++;
        if(!value)throw new Exception("Handoff check failed: "+description);
    }
    internal static void Run(){
        var store=new Catalog(System.IO.Path.GetFullPath(System.IO.Path.Combine("artifacts","send-"+Guid.NewGuid().ToString("N"))));
        int deliveries=0;
        foreach(var last in new[]{Closed,Busy,Restarted,Running}){
            using var sent=DesktopProfile.StartDelivery(store,Running,()=>last,()=>{deliveries++;return null;});
            Check(deliveries==(last.Same(Running)?1:0),"final check before delivery");
        }
        const string connector="codex://connector/oauth_callback/example";
        const string sample=connector+"?code=placeholder&state=synthetic";
        const string settings="codex://settings/connections";
        const string account="codex://settings/account";
        const string plugin="codex://plugins/google-drive@openai-curated-remote";
        foreach(var spec in new[]{
            (sample,Intent.Reconnect,sample),(settings,Intent.Connections,settings),
            (account,Intent.Account,account),("codex://dots?prompt=synthetic",Intent.Dot,"codex://dots"),
            ("codex://automations?edit=true",Intent.Automations,"codex://automations"),
            ("codex://settings/keyboard-shortcuts",Intent.Settings,"codex://settings/keyboard-shortcuts"),
            (plugin+"?hostId=synthetic",Intent.Plugin,plugin),
            (plugin+"/app/view?path=synthetic",Intent.McpApp,plugin),
            ("codex://mcp-app/google-drive@openai-curated-remote/example",Intent.McpApp,plugin),
            ("codex://settings/mcp-app/google-drive@openai-curated-remote/example",Intent.McpApp,plugin)
        }){
            var link=Links.Read(spec.Item1);
            var target=new Endpoint();
            var status=Dispatch.Send(spec.Item1,Running,target);
            Check(link.Intent==spec.Item2 && target.sends==1 && target.launches==0 && target.destination==spec.Item3 &&
                status==(spec.Item2==Intent.Reconnect?Outcome.CallbackSent:Outcome.NavigationSent),"landing page");
            var closed=new Endpoint{now=Closed};
            var launch=Dispatch.Send(spec.Item1,Closed,closed);
            if(link.RequiresRunning)Check(launch==Outcome.Unavailable && closed.launches+closed.sends==0,"closed callback");
            else Check(launch==Outcome.NavigationSent && closed.launches==1 && closed.destination==spec.Item3,"navigation after isolated launch");
            var busy=new Endpoint{now=Busy};
            Dispatch.Send(spec.Item1,Running,busy);
            Check(busy.sends+busy.launches==0,"unavailable");
            string diagnostic=link.Diagnostic(status,DateTime.UtcNow);
            Check(diagnostic.Split(' ').Length==3 && !diagnostic.Contains("placeholder") &&
                !diagnostic.Contains("synthetic") && !diagnostic.Contains("codex://") && !diagnostic.Contains("@"),"private diagnostics");
        }
        string opaque="codex://plugins/app-"+new string('a',32)+"@openai-curated-remote";
        Check(Links.Read(opaque).Service==null && Links.Read(opaque).Destination==opaque,"unnamed app retains its destination");
        Check(Links.Read(plugin+"?name=synthetic").Service=="Google Drive" && Links.Read(sample).Service==null,"trusted local display names");
        foreach(string page in new[]{"dots","settings/connections","launch","settings/account"}){
            var ep=new Endpoint();
            string input=sample+"&returnTo="+Uri.EscapeDataString("codex://"+page);
            Check(Dispatch.Send(input,Running,ep)==Outcome.CallbackSent && ep.destination==input && ep.sends==1,"preserve safe return");
        }
        foreach(string url in new[]{sample,settings})foreach(var current in new[]{Closed,Busy,Restarted}){
            var ep=new Endpoint{now=current};
            Check(Dispatch.Send(url,Running,ep)==Outcome.ProfileChanged && ep.sends+ep.launches==0,"window changed");
        }
        foreach(string url in new[]{"codex://threads/new","codex://threads/wake/example","codex://new?prompt=test",
            "codex://shared-thread/example","codex://chatgpt/share/example",connector+"?returnTo=codex%3A%2F%2Fthreads%2Fexample",
            connector+"?returnTo=codex%3A%2F%2Fdots%3Fprompt%3Dtest",connector+"?returnTo=%2Fc%2Fexample",connector+"?thread_id=example","codex://connector/oauth_callback/../oauth_callback?test",
            "codex://settings/connections?activate=true","codex://threads./new","codex://connector@threads/new"}){
            var ep=new Endpoint();
            Check(Dispatch.Send(url,Running,ep)==Outcome.Blocked && ep.sends+ep.launches==0,"thread/invalid");
        }
        foreach(string url in new[]{"codex://browser?url=example","codex://plugins/install/example","codex://dot/meetings/start",
            "codex://settings/connections/remoteControl/add","codex://cloud?prompt=example","codex://unknown/extra"}){
            var ep=new Endpoint();
            Check(Dispatch.Send(url,Running,ep)==Outcome.LaunchRequested && ep.sends==0 && ep.launches==1,"no actionable fallback");
        }
        foreach(var error in new[]{("access_denied",Outcome.Denied),("cancelled",Outcome.Cancelled),("expired_token",Outcome.Expired),
            ("server_error",Outcome.ProviderError),("unknown",Outcome.ProviderError)}){
            var ep=new Endpoint();
            string url=connector+"?error="+error.Item1+"&error_description=synthetic";
            var result=Dispatch.Send(url,Running,ep);
            Check(result==error.Item2 && ep.sends+ep.launches==0 && Feedback.Describe(result,Intent.Reconnect,null,out string title,out string help) &&
                  !(title+help+Links.Read(url).Diagnostic(result,DateTime.UtcNow)).Contains("synthetic"),"provider result");
        }
        var failed=new Endpoint{deliver=false};
        Check(Dispatch.Send(sample,Running,failed)==Outcome.Unconfirmed && failed.sends==1 && failed.launches==0,"no retries");
        failed=new Endpoint{now=Closed,after=Busy};
        Check(Dispatch.Send(account,Closed,failed)==Outcome.Unconfirmed && failed.sends==0,"startup timeout");
        failed=new Endpoint{now=Closed,launch=false};
        Check(Dispatch.Send(account,Closed,failed)==Outcome.LaunchFailed && failed.sends==0,"launch failure");
        Console.WriteLine(count+" handoff, availability, failure and privacy checks passed.");
    }
}
