using System;
using System.Text.RegularExpressions;

// Only normalized navigation targets are kept. Connector returns are passed
// directly from Main after explicit selection and are never stored here.
internal enum Category { Invalid, Thread, Launch, Browser, Connector, Connections, Account, Plugin, Dot, Automations, Settings, McpApp }
internal enum Outcome {
    Prompt, Blocked, Cancelled, Denied, Expired, ProviderError, NoProfile,
    Dismissed, ProfileChanged, LaunchRequested, LaunchFailed,
    NavigationSent, CallbackSent, Unconfirmed, Unavailable
}

internal sealed class Handoff {
    internal readonly Category Category;
    internal readonly Intent Intent;
    internal readonly string Destination;
    internal readonly string Service;
    internal readonly Outcome Initial;
    internal bool RequiresRunning => Intent==Intent.Reconnect || Intent==Intent.Connections;
    internal Handoff(Category category,Intent intent=Intent.Browser,string destination=null,
                     Outcome initial=Outcome.Prompt,string service=null) {
        Category=category; Intent=intent; Destination=destination; Initial=initial; Service=service;
    }
    internal string Diagnostic(Outcome result,DateTime utc) =>
        utc.ToUniversalTime().ToString("o",System.Globalization.CultureInfo.InvariantCulture)+" "+Category+" "+result;
}

internal static class Links {
    const string Scheme="codex://";
    static Handoff Block(Category category=Category.Invalid) => new Handoff(category,initial:Outcome.Blocked);
    static Handoff Home() => new Handoff(Category.Browser);
    static Handoff Page(Category category,Intent intent,string path,string name=null) =>
        new Handoff(category,intent,Scheme+path,service:name);

    internal static Handoff Read(string raw) {
        if(string.IsNullOrEmpty(raw) || raw.Length>=30000 ||
           !raw.StartsWith(Scheme,StringComparison.OrdinalIgnoreCase) ||
           !Uri.TryCreate(raw,UriKind.Absolute,out var uri) || uri.Scheme!="codex" ||
           string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length!=0 || uri.Port!=-1)
            return Block();
        foreach(char c in raw)
            if(c=='"' || c=='\\' || char.IsWhiteSpace(c) || char.IsControl(c))return Block();
        string host=uri.Host.ToLowerInvariant();
        int end=raw.IndexOfAny(new[]{'/','?','#'},Scheme.Length);
        if(end<0)end=raw.Length;
        if(!raw.Substring(Scheme.Length,end-Scheme.Length).Equals(host,StringComparison.OrdinalIgnoreCase)
           || host.EndsWith(".",StringComparison.Ordinal))return Block();
        if(host=="threads" || host=="shared-thread" || host=="chatgpt" || host=="new")
            return Block(Category.Thread);
        int cut=raw.IndexOfAny(new[]{'?','#'},end);
        string path=raw.Substring(end,(cut<0?raw.Length:cut)-end);
        if(path.IndexOf('%')>=0 || path.Contains("//"))return Block();
        foreach(string part in path.Split('/'))if(part=="." || part=="..")return Block();
        if(host=="connector") {
            if(!raw.StartsWith("codex://connector/",StringComparison.Ordinal) ||
               !(path=="/oauth_callback" || path.StartsWith("/oauth_callback/",StringComparison.Ordinal)))return Block();
            return new Handoff(Category.Connector,Intent.Reconnect,initial:CallbackStatus(uri));
        }
        path=path.TrimEnd('/');
        if(host=="settings" && path=="/connections") {
            if(cut>=0)return Block();
            return Page(Category.Connections,Intent.Connections,"settings/connections");
        }
        if(host=="launch" && path=="" && cut<0)return new Handoff(Category.Launch,Intent.Open);
        // Reconstruct landing pages. Never copy a query, fragment, prompt, local
        // path, installation command, payment value or tool invocation to Desktop.
        if(host=="dots" && path=="")return Page(Category.Dot,Intent.Dot,"dots");
        if(host=="automations" && path=="")return Page(Category.Automations,Intent.Automations,"automations");
        if(host=="settings"){
            switch(path){
                case "/account":return Page(Category.Account,Intent.Account,"settings/account");
                case "": case "/keyboard-shortcuts": case "/browser-use": case "/connections/devices":
                case "/connections/computer": case "/connections/ssh": case "/chronicle":
                    return Page(Category.Settings,Intent.Settings,"settings"+path);
            }
        }
        string[] parts=path.TrimStart('/').Split('/');
        if(host=="plugins" && parts.Length==1)return Plugin(parts[0],false);
        if(host=="plugins" && parts.Length==3 && (parts[1]=="app" || parts[1]=="settings") && parts[2]!="")
            return Plugin(parts[0],true);
        if(host=="mcp-app" && parts.Length>=2)return Plugin(parts[0],true);
        if(host=="settings" && parts.Length>=3 && (parts[0]=="mcp-app" || parts[0]=="plugins"))
            return Plugin(parts[1],true);
        return Home();
    }

    static Handoff Plugin(string id,bool tool) {
        // A tool link lands at the plugin's information page. Only identifiers
        // accepted for plain plugin details are allowed, never install or tool paths.
        if(!Regex.IsMatch(id,@"\A(?:plugins_[0-9a-f]{32}|(?:plugins~)?Plugin_[0-9a-f]{32}|plugin_[A-Za-z0-9][A-Za-z0-9_-]{0,247}|[A-Za-z0-9][A-Za-z0-9_-]{0,247}@(?:openai-curated|openai-curated-remote|openai-primary-runtime))\z"))return Home();
        string service=null;
        switch(id) {
            case "google-drive@openai-curated-remote":service="Google Drive";break;
            case "supabase@openai-curated-remote":service="Supabase";break;
        }
        return Page(tool?Category.McpApp:Category.Plugin,tool?Intent.McpApp:Intent.Plugin,"plugins/"+id,service);
    }

    static Outcome CallbackStatus(Uri uri) {
        Outcome status=Outcome.Prompt;
        foreach(string fields in new[]{uri.Query,uri.Fragment}) {
            if(fields.Length<=1)continue;
            foreach(string field in fields.Substring(1).Split('&')) {
                int split=field.IndexOf('=');
                if(split<0)continue;
                string name=Uri.UnescapeDataString(field.Substring(0,split)).ToLowerInvariant();
                if(name=="thread_id" || name=="codex_thread_id" || name=="conversation_id")return Outcome.Blocked;
                if(name=="returnto" || name=="return_to"){
                    string target=Uri.UnescapeDataString(field.Substring(split+1));
                    // Only plain landing pages are allowed as nested codex links.
                    if(target=="codex://dots" || target=="codex://settings/connections" ||
                       target=="codex://launch" || target=="codex://settings/account")continue;
                    if(Regex.IsMatch(target,@"(?:^|[:/])(?:threads?|shared-thread|c|conversation|new)(?:[/?#]|$)|codex(?:-dev)?://|codex_thread_id|thread_id|conversation_id|%2[fF]",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                        return Outcome.Blocked;
                }
                if(name!="error")continue;
                if(status!=Outcome.Prompt)return Outcome.ProviderError;
                switch(Uri.UnescapeDataString(field.Substring(split+1)).ToLowerInvariant()) {
                    case "cancelled":case "canceled":case "user_cancelled":case "user_canceled":
                    case "authorization_cancelled":case "authorization_canceled":status=Outcome.Cancelled;break;
                    case "access_denied":case "denied":case "user_denied":status=Outcome.Denied;break;
                    case "expired":case "expired_token":case "expired_code":case "code_expired":
                    case "request_expired":case "session_expired":case "authorization_expired":status=Outcome.Expired;break;
                    default:status=Outcome.ProviderError;break;
                }
            }
        }
        return status;
    }
}
